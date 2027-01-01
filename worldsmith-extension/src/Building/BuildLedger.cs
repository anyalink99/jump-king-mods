using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace WorldsmithExtension
{
    // a speedup for private test stages only. export and Steam still read every delivered byte
    internal sealed class BuildLedger : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Basic
        {
            public long Created, Access, Write, Changed;
            public uint Attributes;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct FileInfo
        {
            public uint Attributes, Created1, Created2, Read1, Read2, Write1, Write2;
            public uint Volume, High, Low, Links, IdHigh, IdLow;
        }

        [DllImport("kernel32")]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int type, out Basic data, int bytes);
        [DllImport("kernel32")]
        static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfo data);

        struct Record
        {
            public long Created, Write, Changed, Length;
            public uint Serial, High, Low;
            public string Hash;

            public bool Same(Record other)
            {
                return Changed != 0 && other.Changed == Changed && other.Write == Write && other.Created == Created &&
                    other.Serial == Serial && other.High == High && other.Low == Low && other.Length == Length;
            }
        }

        [ThreadStatic] internal static BuildLedger Current;
        readonly Dictionary<string, Record> records = new Dictionary<string, Record>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<ulong, Record> assets = new Dictionary<ulong, Record>();
        readonly HashSet<string> uncertain = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly CancellationToken token;
        readonly byte[] buffer = new byte[256 * 1024];
        public int Copied, Hashed, Hits, Shared;
        public long CopyBytes, HashBytes;
        internal BuildLedger(CancellationToken token)
        {
            if (Current != null || Files.IndexedHash != null) throw new InvalidOperationException("Nested test build.");
            this.token = token;
            Current = this;
            Files.IndexedHash = Hash;
            Files.PrefetchHashes = Prefetch;
        }

        public void Dispose()
        {
            Files.IndexedHash = null;
            Files.PrefetchHashes = null;
            Current = null;
        }

        internal string Stats()
        {
            return "Files · SHA-256 " + Hashed + " (" + HashBytes + " B) · copied " + Copied + " (" + CopyBytes +
                " B) · unchanged " + Hits + " · shared cache assets " + Shared;
        }

        static string Hex(byte[] value) { return BitConverter.ToString(value).Replace("-", ""); }

        internal static string Digest(byte[] bytes)
        {
            using (var h = new SHA256Cng()) return Hex(h.ComputeHash(bytes));
        }

        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        static extern bool CreateHardLink(string created, string existing, IntPtr reserved);

        static string Generation(string file)
        {
            if (!file.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase)) return null;
            int index = file.LastIndexOf(@"\tests\build-", StringComparison.OrdinalIgnoreCase);
            if (index < 0) return null;
            int name = index + 13, end = name + 32;
            Guid id;
            if (file.Length <= end + 9 || !Guid.TryParseExact(file.Substring(name, 32), "N", out id) ||
                !file.Substring(end).StartsWith(@"\content\", StringComparison.OrdinalIgnoreCase)) return null;
            return file.Substring(0, end);
        }

        internal static bool SharedFile(string file)
        {
            FileInfo info;
            using (var stream = File.OpenRead(file))
                return !GetFileInformationByHandle(stream.SafeFileHandle, out info) || info.Links != 1;
        }

        // only immutable XNBs under two sibling build IDs. source, play and export paths must never match
        internal bool Share(string from, string to, string expected)
        {
            token.ThrowIfCancellationRequested();
            from = Path.GetFullPath(from);
            to = Path.GetFullPath(to);
            string left = Generation(from), right = Generation(to);
            if (left == null || right == null || left == right || Path.GetDirectoryName(left) != Path.GetDirectoryName(right) ||
                !String.Equals(from.Substring(left.Length), to.Substring(right.Length), StringComparison.OrdinalIgnoreCase) || !File.Exists(from))
                return false;
            Files.RequirePhysicalPath(from);
            Files.RequirePhysicalPath(to);
            using (var original = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                var old = Identity(original);
                if (old.Changed == 0 || !String.Equals(Files.Hash(from), expected, StringComparison.OrdinalIgnoreCase)) return false;
                if (!CreateHardLink(to, from, IntPtr.Zero)) return false;
                using (var added = File.OpenRead(to))
                {
                    var copy = Identity(added);
                    if (copy.Created != old.Created || copy.Length != old.Length || copy.Write != old.Write ||
                        copy.Serial != old.Serial || copy.High != old.High || copy.Low != old.Low || !copy.Same(Identity(original)))
                        throw new IOException("Cached asset changed while preparing " + Path.GetFileName(from));
                    copy.Hash = expected.ToUpperInvariant();
                    records[original.Name] = records[added.Name] = copy;
                }
            }
            Shared++;
            return true;
        }

        string privateContent;

        internal void RequirePrivate(string content)
        {
            privateContent = Path.GetFullPath(content).TrimEnd('\\','/') + Path.DirectorySeparatorChar;
        }

        Record Identity(FileStream file)
        {
            FileInfo info;
            Basic basic;
            bool inspected = GetFileInformationByHandle(file.SafeFileHandle, out info);
            if ((!inspected || info.Links != 1) && privateContent != null &&
                file.Name.StartsWith(privateContent,StringComparison.OrdinalIgnoreCase))
                throw new IOException("A cached test file is linked elsewhere or could not be verified.");
            if (!inspected || (info.Links != 1 && Generation(file.Name) == null) ||
                !GetFileInformationByHandleEx(file.SafeFileHandle, 0, out basic, Marshal.SizeOf(typeof(Basic))) ||
                (basic.Attributes & (uint)FileAttributes.ReparsePoint) != 0)
                return new Record();
            string root = Path.GetPathRoot(file.Name);
            if (String.IsNullOrEmpty(root) || root.Length != 3 || root[1] != ':') return new Record();
            lock (local)
            {
                if (uncertain.Contains(root)) return new Record();
                if (!local.Contains(root))
                {
                    var volume = new DriveInfo(root);
                    if (volume.DriveType != DriveType.Fixed || volume.DriveFormat != "NTFS")
                    {
                        uncertain.Add(root);
                        return new Record();
                    }
                    local.Add(root);
                }
            }
            return new Record
            {
                Created = basic.Created, Write = basic.Write, Changed = basic.Changed,
                Length = file.Length, Serial = info.Volume, High = info.IdHigh, Low = info.IdLow
            };
        }

        readonly HashSet<string> local = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string Transfer(FileStream input, FileStream output, byte[] block = null)
        {
            if (block == null) block = buffer;
            using (var sha = new SHA256Cng())
            {
                int n;
                while ((n = input.Read(block, 0, block.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    sha.TransformBlock(block, 0, n, null, 0);
                    if (output != null) output.Write(block, 0, n);
                }
                sha.TransformFinalBlock(block, 0, 0);
                Interlocked.Add(ref HashBytes,input.Length);
                Interlocked.Increment(ref Hashed);
                return Hex(sha.Hash);
            }
        }

        // only prime cold reads. Hash still checks each open handle before using its cached value
        internal void Prefetch(IEnumerable<string> paths)
        {
            token.ThrowIfCancellationRequested();
            string[] pending = paths.Where(p => !records.ContainsKey(p)).ToArray();
            if (pending.Length < 8) return;
            Merge(pending, ReadHashes(pending));
        }

        // only the owner thread reads or updates records. background reads keep their own handles
        internal void DuringPrefetch(IEnumerable<string> paths, Action prepare)
        {
            string[] pending = paths.Where(p => !records.ContainsKey(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (pending.Length < 8) { prepare(); return; }
            var job = System.Threading.Tasks.Task.Run(() => ReadHashes(pending), token);
            try { prepare(); }
            catch
            {
                try { job.GetAwaiter().GetResult(); }
                catch (Exception) { }
                throw;
            }
            Merge(pending, job.GetAwaiter().GetResult());
        }

        Record[] ReadHashes(string[] pending)
        {
            var ready = new Record[pending.Length];
            var options = new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token };
            try
            {
                System.Threading.Tasks.Parallel.For(0, pending.Length, options, () => new byte[256 * 1024],
                    (i, state, block) =>
                    {
                        // these can be gigabytes of one-shot audio. don't evict the project and worker during the scan
                        using (var file = new FileStream(pending[i], FileMode.Open, FileAccess.Read, FileShare.Read,
                            4096, pending[i].IndexOf(@"\audio\", StringComparison.OrdinalIgnoreCase) >= 0
                                ? FileOptions.SequentialScan : FileOptions.None))
                        {
                            var id = Identity(file);
                            if (id.Changed == 0) return block;
                            id.Hash = Transfer(file, null, block);
                            ready[i] = id;
                        }
                        return block;
                    }, block => { });
            }
            catch (AggregateException e) { throw e.Flatten().InnerExceptions[0]; }
            return ready;
        }

        void Merge(string[] pending, Record[] ready)
        {
            for (int i = 0; i < ready.Length; i++)
                if (ready[i].Changed != 0) records[pending[i]] = ready[i];
        }

        string Hash(string path)
        {
            token.ThrowIfCancellationRequested();
            using (var file = File.OpenRead(path))
            {
                var identity = Identity(file);
                Record saved;
                if (records.TryGetValue(file.Name, out saved) && identity.Same(saved))
                {
                    Hits++;
                    return saved.Hash;
                }
                // adding a second immutable link changes the first name's NTFS stamp
                // the later generation already verified this exact file ID and change time
                if (Generation(file.Name) != null && assets.TryGetValue(((ulong)identity.High << 32) | identity.Low, out saved) &&
                    identity.Same(saved))
                {
                    Hits++;
                    records[file.Name] = saved;
                    return saved.Hash;
                }
                identity.Hash = Transfer(file, null);
                records[file.Name] = identity;
                return identity.Hash;
            }
        }

        internal void Moved(string source, string destination)
        {
            string prefix = source + Path.DirectorySeparatorChar;
            foreach (var key in records.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray())
            {
                records[destination + key.Substring(source.Length)] = records[key];
                records.Remove(key);
            }
        }

        internal void CopySmall(List<KeyValuePair<string,string>> files, Func<string,string,byte[],string,bool> stage = null)
        {
            // each job owns a new path. keep the name index on the caller's thread
            string[] hashes = files.Select(entry => Hash(entry.Key)).ToArray();
            var ready = new Record[files.Count];
            try
            {
                System.Threading.Tasks.Parallel.For(0, files.Count,
                    new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 6, CancellationToken = token },
                    () => new byte[128 * 1024], (index, state, block) =>
                    {
                        var entry = files[index];
                        if (stage == null)
                        {
                            using (var input = File.OpenRead(entry.Key))
                            using (var output = new FileStream(entry.Value, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                                if (Transfer(input, output, block) != hashes[index]) throw new IOException("Asset changed during copy · " + entry.Key);
                        }
                        else
                        {
                            byte[] bytes;
                            using (var input = File.OpenRead(entry.Key))
                            {
                                if (input.Length >= 4194304) throw new IOException("Asset changed during copy · " + entry.Key);
                                using (var reader = new BinaryReader(input)) bytes = reader.ReadBytes((int)input.Length);
                            }
                            if (Digest(bytes) != hashes[index]) throw new IOException("Asset changed during copy · " + entry.Key);
                            Interlocked.Increment(ref Hashed);
                            Interlocked.Add(ref HashBytes, bytes.Length);
                            if (stage(entry.Key, entry.Value, bytes, hashes[index])) return block;
                            using (var output = new FileStream(entry.Value, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                                output.Write(bytes, 0, bytes.Length);
                        }
                        if (entry.Key.EndsWith(".png",StringComparison.OrdinalIgnoreCase))
                            File.SetLastWriteTimeUtc(entry.Value,File.GetLastWriteTimeUtc(entry.Key));
                        using (var file = File.OpenRead(entry.Value))
                        {
                            var id = Identity(file);
                            id.Hash = Transfer(file,null,block);
                            if (id.Hash != hashes[index]) throw new IOException("Snapshot copy failed · " + entry.Key);
                            ready[index] = id;
                        }
                        return block;
                    }, block => { });
            }
            catch (AggregateException e)
            {
                token.ThrowIfCancellationRequested();
                throw new IOException("Snapshot copy failed. " + e.GetBaseException().Message, e);
            }
            for (int i = 0; i < files.Count; i++)
            {
                var entry = files[i];
                if (ready[i].Hash == null) continue;
                records[Path.GetFullPath(entry.Value)] = ready[i];
                CopyBytes += ready[i].Changed != 0 ? ready[i].Length : new System.IO.FileInfo(entry.Value).Length;
                Copied++;
            }
        }

        void RememberCopy(string path, string digest)
        {
            using (var copied = File.OpenRead(path))
            {
                var identity = Identity(copied);
                identity.Hash = digest;
                records[copied.Name] = identity;
                Copied++;
                CopyBytes += copied.Length;
            }
        }

        internal string Copy(string from, string to)
        {
            token.ThrowIfCancellationRequested();
            using (var input = File.OpenRead(from))
            {
                Record original = Identity(input), saved;
                bool known = records.TryGetValue(input.Name, out saved) && original.Same(saved);
                if (known && input.Length < 64L * 1024 * 1024)
                {
                    // let Windows copy known files, then check the actual destination
                    File.Copy(input.Name, to);
                    if ((File.GetAttributes(to) & FileAttributes.ReadOnly) != 0) File.SetAttributes(to, FileAttributes.Normal);
                    original.Hash = Hash(to);
                    Copied++;
                    CopyBytes += input.Length;
                }
                else
                {
                    using (var output = new FileStream(to, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        original.Hash = Transfer(input, output);
                    if (String.Equals(Path.GetExtension(to), ".png", StringComparison.OrdinalIgnoreCase))
                        File.SetLastWriteTimeUtc(to, File.GetLastWriteTimeUtc(input.Name));
                    RememberCopy(to, original.Hash);
                }
                if (known && original.Hash != saved.Hash) throw new IOException("Asset changed during copy · " + from);
                records[input.Name] = original;
                return original.Hash;
            }
        }

        const string SoundIndex = "verified-audio";

        static bool AudioEntry(string key, Record row)
        {
            return row.Changed != 0 && key.Length <= 260 && key.IndexOf(@"\tests\build-",StringComparison.OrdinalIgnoreCase) < 0 &&
                key.EndsWith(".xnb",StringComparison.OrdinalIgnoreCase) &&
                (key.IndexOf(@"\Content\audio\",StringComparison.OrdinalIgnoreCase) >= 0 ||
                 key.IndexOf(@"\UPLOAD_TO_WORKSHOP\audio\",StringComparison.OrdinalIgnoreCase) >= 0);
        }

        internal void ReadAudio(string storage)
        {
            Load(Path.Combine(storage,"tests"), SoundIndex);
        }

        internal void RememberAudio(string storage)
        {
            // one bounded index per drive location. game files are still opened and checked on every use
            var items = records.Where(pair => AudioEntry(pair.Key,pair.Value))
                .OrderByDescending(pair => pair.Value.Length).Take(2048).ToArray();
            if (items.Length == 0) return;
            string directory = Path.Combine(storage,"tests");
            Files.RequirePhysicalPath(directory);
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory,SoundIndex+".idx");
            Files.RequirePhysicalPath(path);
            Files.RequirePhysicalPath(path+".sha256");
            Files.RequirePhysicalPath(path+".lock");
            using (var guard = new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose))
                WriteIndex(path,items);
        }

        internal bool Load(string folder, string name = "files")
        {
            if (folder == "-") return false;
            string file = Path.Combine(folder, name + ".idx");
            try
            {
                Files.RequirePhysicalPath(file);
                Files.RequirePhysicalPath(file + ".sha256");
                if (!File.Exists(file) || !File.Exists(file + ".sha256") || new System.IO.FileInfo(file).Length > 64000000) return false;
                var bytes = File.ReadAllBytes(file);
                if (new System.IO.FileInfo(file + ".sha256").Length > 70 || Digest(bytes) != File.ReadAllText(file + ".sha256")) return false;
                var found = new Dictionary<string, Record>(StringComparer.OrdinalIgnoreCase);
                using (var r = new BinaryReader(new MemoryStream(bytes)))
                {
                    if (r.ReadInt32() != 1) return false;
                    int count = r.ReadInt32();
                    if (count < 0 || count > (name == SoundIndex ? 2048 : 100000)) return false;
                    for (int i = 0; i < count; i++)
                    {
                        string key = r.ReadString();
                        var rec = new Record
                        {
                            Created = r.ReadInt64(), Write = r.ReadInt64(), Changed = r.ReadInt64(), Length = r.ReadInt64(),
                            Serial = r.ReadUInt32(), High = r.ReadUInt32(), Low = r.ReadUInt32(), Hash = r.ReadString()
                        };
                        if (rec.Hash.Length != 64 || found.ContainsKey(key)) return false;
                        if (name == SoundIndex && !AudioEntry(key,rec)) return false;
                        found.Add(key, rec);
                    }
                    if (r.BaseStream.Position != bytes.Length) return false;
                }
                foreach (var pair in found)
                {
                    records[pair.Key] = pair.Value;
                    if (Generation(pair.Key) == null) continue;
                    ulong id = ((ulong)pair.Value.High << 32) | pair.Value.Low;
                    Record current;
                    if (!assets.TryGetValue(id, out current) || current.Changed < pair.Value.Changed)
                        assets[id] = pair.Value;
                }
                return true;
            }
            catch (IOException) { return false; }
            catch (FormatException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        internal void Rotate(string content, Action prune)
        {
            // NTFS updates ChangeTime when an older generation drops a link. deny writes
            // during that unlink so the next Play can still trust this verified file ID
            string prefix = Path.GetFullPath(content) + Path.DirectorySeparatorChar;
            var pinned = new List<FileStream>();
            try
            {
                foreach (var item in records.OrderByDescending(pair => pair.Value.Length))
                {
                    if (pinned.Count >= 2048) break;
                    if (!item.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || Generation(item.Key) == null) continue;
                    FileStream handle = null;
                    try
                    {
                        handle = new FileStream(item.Key, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                        if (!Identity(handle).Same(item.Value)) continue;
                        pinned.Add(handle);
                        handle = null;
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    finally { if (handle != null) handle.Dispose(); }
                }
                prune();
                foreach (var file in pinned)
                {
                    var before = records[file.Name];
                    var now = Identity(file);
                    before.Changed = now.Changed;
                    if (before.Same(now)) records[file.Name] = before;
                }
            }
            finally { foreach (var file in pinned) file.Dispose(); }
        }

        internal Dictionary<string,string> CachedOutputs(string content)
        {
            string root = Path.GetFullPath(content) + Path.DirectorySeparatorChar;
            return records.Where(p => p.Key.StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
                p.Key.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase)).ToDictionary(p => p.Key,
                    p => p.Value.Hash, StringComparer.OrdinalIgnoreCase);
        }

        internal void Save(string folder, string name = "files")
        {
            string file = Path.Combine(folder, name + ".idx");
            Files.RequirePhysicalPath(file);
            Files.RequirePhysicalPath(file + ".sha256");
            string parent = Path.GetDirectoryName(folder);
            if (String.Equals(Path.GetFileName(folder), "play", StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(parent).StartsWith("build-", StringComparison.OrdinalIgnoreCase))
                parent = Path.GetDirectoryName(parent);
            string history = parent + Path.DirectorySeparatorChar, here = folder + Path.DirectorySeparatorChar;
            var items = records.Where(pair => !pair.Key.StartsWith(history, StringComparison.OrdinalIgnoreCase) ||
                pair.Key.StartsWith(here, StringComparison.OrdinalIgnoreCase)).ToArray();
            WriteIndex(file,items);
        }

        static void WriteIndex(string file, KeyValuePair<string,Record>[] items)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(1);
                writer.Write(items.Length);
                foreach (var pair in items)
                {
                    var r = pair.Value;
                    writer.Write(pair.Key);
                    writer.Write(r.Created); writer.Write(r.Write); writer.Write(r.Changed); writer.Write(r.Length);
                    writer.Write(r.Serial); writer.Write(r.High); writer.Write(r.Low); writer.Write(r.Hash);
                }
                byte[] bytes = stream.ToArray();
                Files.Atomic(file, s => s.Write(bytes, 0, bytes.Length));
                Files.Text(file + ".sha256", Digest(bytes));
            }
        }
    }
}
