using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace WorldsmithExtension.Studio
{
    // take this before the project lock. another Studio process can use a different cache drive
    internal sealed class StudioBudget : IDisposable
    {
        // keep space for settings, journals and metadata written between checks
        internal const long Reserve = 8L * 1024 * 1024;

        internal sealed class Insufficient : IOException
        {
            public readonly long Required;

            public Insufficient(int limit, long used, long required)
                : base(string.Format("Studio's {0} GB limit would be exceeded. {1:0.###} GB in use, {2:0.###} GB needed. " +
                    "Open Build storage to check locations and clear compiled files.",
                    limit, used / (double)StudioCache.GB, (required + (double)Reserve) / StudioCache.GB))
            {
                Required = required;
            }
        }

        readonly FileStream guard;
        readonly StudioCache.Settings settings;
        readonly CancellationToken token;
        long baseline;

        StudioBudget(FileStream guard, StudioCache.Settings settings, CancellationToken token)
        {
            this.guard = guard;
            this.settings = settings;
            this.token = token;
            baseline = Measure(settings, token).Used;
        }

        internal static FileStream Lock(string home, CancellationToken token, bool idle)
        {
            token.ThrowIfCancellationRequested();
            string path = Path.Combine(home, "budget.lock");
            Files.RequirePhysicalPath(path);
            Directory.CreateDirectory(home);
            var elapsed = Stopwatch.StartNew();
            for (;;)
            {
                token.ThrowIfCancellationRequested();
                try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException e)
                {
                    if ((e.HResult & 65535) != 32) throw;
                    if (idle || elapsed.ElapsedMilliseconds >= 2000)
                        throw new IOException("Studio storage is busy. Wait for the current operation to finish.");
                    token.WaitHandle.WaitOne(25);
                }
            }
        }

        internal static StudioBudget Acquire(string storage, long bytes, CancellationToken token, bool idle = false)
        {
            string home = StudioCache.Home(storage);
            var guard = Lock(home, token, idle);
            try
            {
                var settings = StudioCache.Read(home);
                if (!settings.Roots.Contains(Path.GetFullPath(storage).TrimEnd('\\', '/')))
                    throw new IOException("Build storage changed. Try again.");
                var budget = new StudioBudget(guard, settings, token);
                budget.Ensure(bytes);
                return budget;
            }
            catch { guard.Dispose(); throw; }
        }

        // required includes the original reservation. don't count partial outputs twice
        internal void Ensure(long required)
        {
            token.ThrowIfCancellationRequested();
            if (required < 0) throw new ArgumentOutOfRangeException("required");
            long available = settings.Limit * StudioCache.GB - Reserve - required;
            if (baseline <= available) return;
            // the caller can retry outside its project lock so even the last build is eligible
            if (BuildLedger.Current == null && available >= 0)
            {
                StudioCache.CleanLocked(settings, available, false, token);
                baseline = Measure(settings, token).Used;
                if (baseline <= available) return;
            }
            throw new Insufficient(settings.Limit, baseline, required);
        }

        public void Dispose() { guard.Dispose(); }

        // FileIdBothDirectoryInfo gives size and NTFS identity together. no per-asset opens
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string path, uint access, FileShare share, IntPtr security,
            FileMode mode, uint attributes, IntPtr template);

        [DllImport("kernel32", SetLastError = true)]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int type, IntPtr data, int bytes);

        const int BufferSize = 65536;
        const int DirectoryInfoClass = 10;
        const int NameOffset = 104;

        sealed class Meter
        {
            readonly CancellationToken token;
            readonly Dictionary<string, HashSet<long>> volumes = new Dictionary<string, HashSet<long>>(StringComparer.OrdinalIgnoreCase);
            readonly StudioCache.Usage usage = new StudioCache.Usage();

            internal Meter(CancellationToken token)
            {
                this.token = token;
            }

            sealed class Tree
            {
                public string Root, Location;
                public readonly List<KeyValuePair<long, long>> Files = new List<KeyValuePair<long, long>>();
            }

            void Scan(Tree tree)
            {
                IntPtr buffer = Marshal.AllocHGlobal(BufferSize);
                try { Scan(tree, buffer); }
                finally { Marshal.FreeHGlobal(buffer); }
            }

            void Scan(Tree tree, IntPtr buffer)
            {
                var folders = new Stack<string>();
                folders.Push(tree.Root);
                while (folders.Count != 0)
                {
                    token.ThrowIfCancellationRequested();
                    string folder = folders.Pop();
                    using (var handle = CreateFile(@"\\?\" + folder, 1, FileShare.ReadWrite | FileShare.Delete,
                        IntPtr.Zero, FileMode.Open, 0x02200000, IntPtr.Zero))
                    {
                        if (handle.IsInvalid) throw new IOException("Can't measure Studio storage at " + folder);
                        while (GetFileInformationByHandleEx(handle, DirectoryInfoClass, buffer, BufferSize))
                        {
                            token.ThrowIfCancellationRequested();
                            int offset = 0;
                            for (;;)
                            {
                                int next = Marshal.ReadInt32(buffer, offset);
                                int attributes = Marshal.ReadInt32(buffer, offset + 56);
                                int length = Marshal.ReadInt32(buffer, offset + 60);
                                if (length <= 0 || length > BufferSize - offset - NameOffset ||
                                    next != 0 && (next < NameOffset + length || next > BufferSize - offset - NameOffset))
                                    throw new IOException("Invalid storage metadata in " + folder);
                                if ((attributes & (int)FileAttributes.ReparsePoint) != 0)
                                    throw new IOException("Can't measure linked files in " + folder);
                                if ((attributes & (int)FileAttributes.Directory) != 0)
                                {
                                    string name = Marshal.PtrToStringUni(IntPtr.Add(buffer, offset + NameOffset), length / 2);
                                    if (name != "." && name != "..") folders.Push(folder + "\\" + name);
                                }
                                else
                                {
                                    long id = Marshal.ReadInt64(buffer, offset + 96);
                                    long size = Marshal.ReadInt64(buffer, offset + 40);
                                    long allocation = Marshal.ReadInt64(buffer, offset + 48);
                                    long charge = Math.Max(allocation, checked(size + 4095) & ~4095L);
                                    tree.Files.Add(new KeyValuePair<long, long>(id, charge));
                                }
                                if (next == 0) break;
                                offset += next;
                            }
                        }
                        if (Marshal.GetLastWin32Error() != 18) throw new IOException("Can't read Studio storage at " + folder);
                    }
                }
            }

            void Record(string folder, long bytes)
            {
                usage.Used = checked(usage.Used + bytes);
                long previous;
                usage.Sizes.TryGetValue(folder, out previous);
                usage.Sizes[folder] = checked(previous + bytes);
            }

            internal StudioCache.Usage Read(StudioCache.Settings settings)
            {
                var trees = new List<Tree>();
                foreach (string folder in settings.Roots)
                {
                    StudioCache.ValidateRoot(settings, folder, false);
                    trees.Add(new Tree { Root = folder, Location = folder });
                }
                // standalone tools have their own storage. don't reach out to a real installation
                if (settings.Home.EndsWith(@"\WorldsmithExtension\Studio", StringComparison.OrdinalIgnoreCase))
                    Classic(Path.GetDirectoryName(settings.Home), trees);
                try
                {
                    if (trees.Count == 1) Scan(trees[0]);
                    else Parallel.ForEach(trees, new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = 4 }, Scan);
                }
                catch (AggregateException e)
                {
                    token.ThrowIfCancellationRequested();
                    throw new IOException("Unable to measure all Studio storage locations.", e.GetBaseException());
                }
                foreach (var tree in trees)
                {
                    string drive = Path.GetPathRoot(tree.Root);
                    HashSet<long> ids;
                    if (!volumes.TryGetValue(drive, out ids))
                    {
                        ids = new DriveInfo(drive).DriveFormat == "NTFS" ? new HashSet<long>() : null;
                        volumes.Add(drive, ids);
                    }
                    long bytes = 0;
                    foreach (var file in tree.Files)
                        if (ids == null || file.Key == 0 || ids.Add(file.Key))
                            bytes = checked(bytes + file.Value);
                    Record(tree.Location, bytes);
                }
                return usage;
            }

            void Classic(string classic, List<Tree> trees)
            {
                long extra = 0;
                foreach (var item in new DirectoryInfo(classic).EnumerateFileSystemInfos())
                {
                    string name = item.Name.ToLowerInvariant();
                    bool folder = item is DirectoryInfo;
                    if (folder ? name != "builds" && name != "tests" && name != "news" && name != "updates" && name != "test-backups" :
                        name != "extension.log" && name != "host.txt" && name != "host.txt.worldsmith-backup" &&
                        name != "workshop-library.xml" && name != "workshop-library.xml.worldsmith-backup") continue;
                    if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Can't measure linked files in " + classic);
                    if (folder) trees.Add(new Tree { Root = item.FullName, Location = classic });
                    else checked { extra += (((FileInfo)item).Length + 4095) & ~4095L; }
                }
                Record(classic, extra);
                string bundle = Path.GetDirectoryName(typeof(StudioBudget).Assembly.Location);
                if (!trees.Exists(t => (bundle + "\\").StartsWith(t.Root + "\\", StringComparison.OrdinalIgnoreCase)))
                {
                    long bytes = BundleBytes(bundle);
                    if (bytes > 0) Record(bundle, bytes);
                }
            }
        }

        // the portable folder may be the user's Downloads folder. count only the release manifest
        internal static long BundleBytes(string bundle)
        {
            string path = Path.Combine(bundle, "package-manifest.xml");
            if (!File.Exists(path)) return 0;
            long total = (new FileInfo(path).Length + 4095) & ~4095L;
            foreach (var item in Files.Xml(path).Root.Elements("File"))
            {
                long size = (long)item.Attribute("size");
                if (size < 0) throw new IOException("Invalid application size in " + path);
                total = checked(total + ((size + 4095) & ~4095L));
            }
            return total;
        }

        internal static StudioCache.Usage Measure(StudioCache.Settings settings, CancellationToken token)
        {
            return new Meter(token).Read(settings);
        }
    }
}
