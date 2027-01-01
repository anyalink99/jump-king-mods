using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Xml.Linq;
using Microsoft.Win32.SafeHandles;

namespace WorldsmithExtension.Studio
{
    internal static class StudioCache
    {
        internal const long GiB = 1024L * 1024 * 1024;
        internal const long GB = 1000000000L;
        internal const int Maximum = 4;
        const string Options = "build-cache.xml", Owner = ".studio-build-cache", Index = "compiled-assets.txt", Retired = "retired.txt";
        static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
        static readonly Dictionary<string, string> owners = new Dictionary<string, string>(Names);
        static readonly Dictionary<string, string> fresh = new Dictionary<string, string>(Names);
        static readonly Dictionary<string, string> queues = new Dictionary<string, string>(Names);

        internal sealed class Settings
        {
            public string Home, Active;
            public int Limit = Maximum;
            public bool PrepareOnOpen = true;
            public readonly HashSet<string> Roots = new HashSet<string>(Names);
        }

        static string Normal(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder) || folder.Length < 3 || folder[1] != ':' || folder[2] != '\\' && folder[2] != '/')
                throw new IOException("Choose a local folder with a drive letter.");
            string full = Path.GetFullPath(folder);
            if (full.Length <= 3) throw new IOException("Choose a cache folder on the drive.");
            return full.TrimEnd('\\', '/');
        }

        internal static Settings Read(string home)
        {
            home = Normal(home);
            var result = new Settings { Home = home, Active = home };
            result.Roots.Add(home);
            string file = Path.Combine(home, Options);
            Files.RequirePhysicalPath(file);
            if (!File.Exists(file)) return result;
            var root = Files.Xml(file).Root;
            int value;
            if (root == null || root.Name != "StudioCache" ||
                !int.TryParse((string)(root.Attribute("limitGB") ?? root.Attribute("limitGiB")), out value) || value < 1)
                throw new IOException("Invalid cache settings. Check " + file);
            result.Active = Normal((string)root.Attribute("folder"));
            result.Limit = Math.Min(Maximum, value);
            result.PrepareOnOpen = (bool?)root.Attribute("prepareOnOpen") ?? true;
            foreach (var item in root.Elements("Location")) result.Roots.Add(Normal(item.Value));
            result.Roots.Add(result.Active);
            return result;
        }

        internal static void ValidateRoot(Settings settings, string folder, bool create)
        {
            Files.RequirePhysicalPath(folder);
            if (Names.Equals(folder, settings.Home)) return;
            if (new DriveInfo(Path.GetPathRoot(folder)).DriveType != DriveType.Fixed)
                throw new IOException("Choose a drive on this computer.");
            string marker = Path.Combine(folder, Owner);
            Files.RequirePhysicalPath(marker);
            if (create && !File.Exists(marker))
            {
                if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
                    throw new IOException("Choose an empty folder or an existing Studio cache.");
                Directory.CreateDirectory(folder);
                using (var stream = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream)) writer.Write(settings.Home);
            }
            if (!File.Exists(marker) || !Names.Equals(File.ReadAllText(marker), settings.Home))
                throw new IOException("Cache unavailable. Check the drive or choose a new location in Play → Build storage.");
        }

        static bool Within(string path, string folder)
        {
            return Names.Equals(path, folder) || path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase);
        }

        static void OutsideProject(string folder, string project)
        {
            if (string.IsNullOrWhiteSpace(project)) return;
            string map = Path.GetFullPath(project).TrimEnd('\\', '/');
            if (Within(folder, map) || Within(map, folder))
                throw new IOException("Choose a build storage folder outside the open projects.");
        }

        internal static Settings Save(string home, string folder, int limit, IEnumerable<string> projects, bool? prepare = null)
        {
            using (StudioBudget.Lock(home, CancellationToken.None, false))
                return SaveLocked(home, folder, limit, projects, prepare);
        }

        static Settings SaveLocked(string home, string folder, int limit, IEnumerable<string> projects, bool? prepare)
        {
            var result = Read(home);
            folder = Normal(folder);
            if (limit < 1 || limit > Maximum) throw new IOException("Enter a whole number from 1 to 4 GB.");
            // leave room for both build IDs, play, the hash index and an atomic temp suffix
            if (!Names.Equals(folder, result.Home) && folder.Length > 112)
                throw new IOException(@"Choose a shorter path (112 characters at most). Try D:\StudioCache.");
            foreach (string project in projects) OutsideProject(folder, project);
            foreach (string other in result.Roots)
                if (!Names.Equals(folder, other) && (Within(folder, other) || Within(other, folder)))
                    throw new IOException("Keep cache folders separate.");
            ValidateRoot(result, folder, true);
            result.Active = folder;
            result.Roots.Add(folder);
            result.Limit = limit;
            if (prepare.HasValue) result.PrepareOnOpen = prepare.Value;
            var xml = new XElement("StudioCache", new XAttribute("folder", folder), new XAttribute("limitGB", limit), new XAttribute("prepareOnOpen", result.PrepareOnOpen),
                result.Roots.Select(path => new XElement("Location", path)));
            Files.Text(Path.Combine(result.Home, Options), xml.ToString());
            return result;
        }

        internal static string Root(string home, string project = null, string images = null)
        {
            var options = Read(home);
            OutsideProject(options.Active, project);
            OutsideProject(options.Active, images);
            ValidateRoot(options, options.Active, false);
            lock (owners) owners[options.Active] = options.Home;
            return options.Active;
        }

        internal static string Home(string storage)
        {
            storage = Normal(storage);
            string home;
            lock (owners) return owners.TryGetValue(storage, out home) ? home : storage;
        }

        static string Stage(string folder)
        {
            return PlayStage.Working(folder);
        }

        static bool Recoverable(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is System.Xml.XmlException ||
                error is ArgumentException || error is InvalidOperationException || error is System.ComponentModel.Win32Exception ||
                error is System.Security.SecurityException || error is System.Security.Cryptography.CryptographicException;
        }

        internal static void Accepted(string storage, string folder)
        {
            // only register interactive builds. standalone checks own their own retention
            string home;
            lock (owners) if (!owners.TryGetValue(storage, out home)) return;
            try
            {
                string index = Path.Combine(folder, Index);
                Files.RequirePhysicalPath(index);
                if (File.Exists(index) || BuildLedger.Current == null) return;
                lock (owners) fresh[folder] = home;
                string content = Path.Combine(Stage(folder), "content");
                var assets = BuildLedger.Current.CachedOutputs(content);
                if (assets.Count == 0) return;
                var lines = assets.Select(pair => pair.Value + "|" + Files.Relative(content, pair.Key));
                Files.Text(index, File.ReadAllText(Path.Combine(folder, "accepted.txt")) + "\n" + string.Join("\n", lines));
            }
            catch (Exception e) { if (!Recoverable(e)) throw; }
        }

        internal static void Released(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return;
            string home;
            lock (owners)
            {
                if (!fresh.TryGetValue(folder, out home)) return;
                fresh.Remove(folder);
            }
            Schedule(home);
        }

        static void Schedule(string home)
        {
            lock (queues)
            {
                bool started = queues.ContainsKey(home);
                queues[home] = "pending";
                if (started) return;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                for (;;)
                {
                    lock (queues) queues[home] = "";
                    try
                    {
                        var settings = Read(home);
                        Clean(settings, settings.Limit * GB, false);
                    }
                    catch (Exception e)
                    {
                        if (!Recoverable(e)) Trace.WriteLine("Studio cache maintenance skipped. " + e.Message);
                    }
                    lock (queues)
                    {
                        if (queues[home] == "pending") continue;
                        queues.Remove(home);
                        return;
                    }
                }
            });
        }

        [StructLayout(LayoutKind.Sequential)]
        struct NativeInfo
        {
            public uint Attributes, Created1, Created2, Read1, Read2, Write1, Write2;
            public uint Volume, High, Low, Links, IdHigh, IdLow;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Allocation
        {
            public long Allocated, Size;
            public uint Links;
            public byte Pending, Directory;
        }

        [DllImport("kernel32")]
        static extern bool GetFileInformationByHandle(SafeFileHandle file, out NativeInfo info);
        [DllImport("kernel32")]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int type, out Allocation data, int bytes);
        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFile(string path, uint permissions, FileShare share, IntPtr security,
            FileMode mode, uint attributes, IntPtr template);

        internal sealed class Usage
        {
            public long Used, Compiled, Legacy, Released;
            public int Skipped, Removed;
            public bool Running;
            internal readonly List<Entry> Candidates = new List<Entry>();
            internal readonly Dictionary<string, long> Sizes = new Dictionary<string, long>(Names);
        }

        internal sealed class Entry
        {
            public string Folder;
            public DateTime Age;
            public bool Legacy, Classic, Previous;
        }

        static bool Id(string text, string prefix)
        {
            Guid id;
            return text.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(text.Substring(prefix.Length), "N", out id);
        }

        static bool Protected(string path)
        {
            string name = Path.GetFileName(path).ToLowerInvariant();
            return name == ".keep" || name == ".studio-live" || name == "saves" || name == "savesperma" ||
                name == "replays" || name == "pending" || name == "recovery" || name.EndsWith(".sav") || name.EndsWith(".jkr");
        }

        static long Size(string path, HashSet<Tuple<uint, uint, uint>> seen)
        {
            // metadata only. opening audio for read makes a usage check as slow as a cold build
            using (var handle = CreateFile(path, 0, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero))
            {
                NativeInfo info;
                Allocation data;
                if (handle.IsInvalid || !GetFileInformationByHandle(handle, out info)) throw new IOException("File identity unavailable.");
                if (info.Links > 1 && !seen.Add(Tuple.Create(info.Volume, info.IdHigh, info.IdLow))) return 0;
                if (GetFileInformationByHandleEx(handle, 1, out data, Marshal.SizeOf(typeof(Allocation))))
                    return data.Allocated;
                return ((long)info.High << 32) | info.Low;
            }
        }

        static void Scan(DirectoryInfo folder, Usage usage, HashSet<Tuple<uint, uint, uint>> seen, bool classic = false)
        {
            try
            {
                bool accepted = Id(folder.Name, "build-") && (File.Exists(Path.Combine(folder.FullName, "accepted.txt")) ||
                    File.Exists(Path.Combine(folder.FullName, Retired)));
                bool previous = !classic && Id(folder.Name, "previous-") &&
                    File.Exists(Path.Combine(folder.FullName, "compiler.sha256")) && Directory.Exists(Path.Combine(folder.FullName, "source"));
                if (previous || classic)
                    accepted = File.Exists(Path.Combine(folder.FullName, "ready.xml")) && Directory.Exists(Path.Combine(folder.FullName, "content"));
                bool legacy = previous || classic || !File.Exists(Path.Combine(folder.FullName, Index));
                bool safe = accepted;
                string content = Path.Combine(folder.FullName, "content");
                string play = Path.Combine(folder.FullName, "play", "content");
                foreach (string path in Files.ContentEntries(folder.FullName))
                {
                    if (Protected(path)) safe = false;
                    if (accepted && path.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase) && (Within(path, content) || Within(path, play)))
                    {
                        if ((File.GetAttributes(path) & FileAttributes.Directory) != 0) continue;
                        long size = Size(path, seen);
                        usage.Compiled += size;
                        if (legacy) usage.Legacy += size;
                    }
                }
                if (safe)
                    usage.Candidates.Add(new Entry { Folder = folder.FullName, Legacy = legacy, Age = folder.LastWriteTimeUtc, Classic = classic, Previous = previous });
                else if (accepted) usage.Skipped++;
            }
            catch (Exception e) { if (!Recoverable(e)) throw; usage.Skipped++; }
        }

        internal static Usage Inspect(Settings settings, CancellationToken token = default(CancellationToken))
        {
            var usage = StudioBudget.Measure(settings, token);
            var seen = new HashSet<Tuple<uint, uint, uint>>();
            foreach (string root in settings.Roots)
            {
                try
                {
                    ValidateRoot(settings, root, false);
                    var tests = new DirectoryInfo(Path.Combine(root, "tests"));
                    if (!tests.Exists) continue;
                    Files.RequirePhysicalPath(tests.FullName);
                    foreach (var project in tests.GetDirectories().Where(p => Id(p.Name, "")))
                    {
                        var history = new DirectoryInfo(Path.Combine(project.FullName, "tests"));
                        if (!history.Exists) continue;
                        Files.RequirePhysicalPath(history.FullName);
                        foreach (var generation in history.GetDirectories())
                            if (Id(generation.Name, "build-") || Id(generation.Name, "previous-")) Scan(generation, usage, seen);
                    }
                }
                catch (Exception e) { if (!Recoverable(e)) throw; usage.Skipped++; }
            }
            if (settings.Home.EndsWith(@"\WorldsmithExtension\Studio", StringComparison.OrdinalIgnoreCase))
            {
                string classic = Path.GetDirectoryName(settings.Home);
                foreach (string area in new[] { "builds", "tests" })
                {
                    var path = new DirectoryInfo(Path.Combine(classic, area));
                    if (!path.Exists) continue;
                    Files.RequirePhysicalPath(path.FullName);
                    foreach (var project in path.GetDirectories().Where(p => Id(p.Name, "")))
                    {
                        token.ThrowIfCancellationRequested();
                        Files.RequirePhysicalPath(project.FullName);
                        var current = new DirectoryInfo(Path.Combine(project.FullName, "current"));
                        var folder = area == "tests" && current.Exists ? current : project;
                        if (Directory.Exists(Path.Combine(folder.FullName, "input"))) Scan(folder, usage, seen, true);
                    }
                }
            }
            return usage;
        }

        static bool GameRunning()
        {
            var games = Process.GetProcessesByName("JumpKing");
            foreach (var game in games) game.Dispose();
            return games.Length > 0;
        }

        static bool Digest(string hash)
        {
            return hash != null && hash.Length == 64 && hash.All(Uri.IsHexDigit);
        }

        static Dictionary<string, string> Inventory(string folder, string stage, string hash, bool legacy, bool standalone = false)
        {
            var list = new Dictionary<string, string>(Names);
            string content = Path.Combine(stage, "content");
            var receipt = Files.Xml(Path.Combine(stage, "ready.xml")).Root;
            if (receipt == null || receipt.Name != "Build" || !Digest(hash) || (string)receipt.Attribute("contentHash") != hash ||
                (!standalone && !Names.Equals((string)receipt.Attribute("source"), Path.Combine(stage, "source")))) return null;
            if (legacy)
            {
                // old tests lack our file list. trust the matching checked build only
                string actual = Files.ContentFingerprint(content, CancellationToken.None, (path, digest) =>
                {
                    if (path.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase)) list.Add(Files.Relative(content, path), digest);
                });
                return actual == hash ? list : null;
            }
            var index = new FileInfo(Path.Combine(folder, Index));
            if (!index.Exists || index.Length > 64000000) return null;
            var lines = File.ReadAllLines(index.FullName);
            if (lines.Length < 2 || lines[0] != hash) return null;
            foreach (var line in lines.Skip(1))
            {
                int split = line.IndexOf('|');
                if (split != 64 || !Digest(line.Substring(0, split))) return null;
                list.Add(line.Substring(split + 1), line.Substring(0, split));
            }
            return list;
        }

        static bool Remove(Entry item, Usage usage, CancellationToken token)
        {
            string folder = item.Folder;
            bool standalone = item.Classic || item.Previous;
            var project = Directory.GetParent(folder).Parent.FullName;
            if (item.Classic) project = Path.GetFileName(folder) == "current" ? Path.GetDirectoryName(folder) : folder;
            string guard = Path.Combine(project, "prepare.lock"), pin = folder + ".active";
            Files.RequirePhysicalPath(guard);
            Files.RequirePhysicalPath(pin);
            Files.RequirePhysicalPath(folder);
            using (var projectLock = item.Classic && !File.Exists(guard) ? null :
                new FileStream(guard, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            using (var lease = new FileStream(pin, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose))
            using (var ledger = new BuildLedger(token))
            {
                if ((PlayStage.IsPlay(folder) || Directory.Exists(Path.Combine(folder, "play"))) &&
                    PlayStage.Busy(Path.GetDirectoryName(folder))) return false;
                if (Directory.GetLastWriteTimeUtc(folder) != item.Age || Files.ContentEntries(folder).Any(Protected)) return false;
                string accepted = Path.Combine(folder, "accepted.txt"), retired = Path.Combine(folder, Retired);
                bool pending = File.Exists(retired);
                if (standalone && (pending || File.Exists(accepted))) return false;
                if (!standalone && pending == File.Exists(accepted)) return false;
                string stage = standalone ? folder : Stage(folder);
                string hash = standalone ? (string)Files.Xml(Path.Combine(folder, "ready.xml")).Root.Attribute("contentHash") :
                    File.ReadAllText(pending ? retired : accepted);
                // old tests and Classic packages lack per-file receipts. verify the entire payload from disk
                if (!item.Legacy) ledger.Load(stage);
                var inventory = Inventory(folder, stage, hash, item.Legacy, standalone);
                if (inventory == null || inventory.Count == 0) return false;
                bool removed = false;
                // a receipt supplies digests only. paths come from the physical tree, never the receipt
                var outputs = new[] { Path.Combine(folder, "content"), Path.Combine(folder, "play", "content") };
                foreach (string content in outputs.Where(Directory.Exists))
                {
                    Files.RequirePhysicalPath(content);
                    foreach (string path in Files.ContentEntries(content).Where(p => p.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase)).ToArray())
                    {
                        token.ThrowIfCancellationRequested();
                        string expected;
                        if (!inventory.TryGetValue(Files.Relative(content, path), out expected)) continue;
                        Files.RequirePhysicalPath(path);
                        using (var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                        {
                            NativeInfo info;
                            Allocation size;
                            if (!GetFileInformationByHandle(held.SafeFileHandle, out info) ||
                                !GetFileInformationByHandleEx(held.SafeFileHandle, 1, out size, Marshal.SizeOf(typeof(Allocation)))) continue;
                            if (!string.Equals(Files.Hash(path), expected, StringComparison.OrdinalIgnoreCase)) continue;
                            if (!pending && !standalone)
                            {
                                // invalidate before the first deletion. a crash can't leave a reusable partial build
                                File.Move(accepted, retired);
                                Directory.SetLastWriteTimeUtc(folder, item.Age);
                                // the retired build is no longer a compiler input. keep its own pin as we finish
                                projectLock.Dispose();
                                pending = true;
                            }
                            File.Delete(path);
                            if (info.Links == 1) usage.Released += size.Allocated;
                            removed = true;
                        }
                    }
                }
                return removed;
            }
        }

        internal static Usage Clean(Settings settings, long target, bool includeLegacy)
        {
            using (StudioBudget.Lock(settings.Home, CancellationToken.None, false))
                return CleanLocked(settings, target, includeLegacy, CancellationToken.None);
        }

        internal static Usage CleanLocked(Settings settings, long target, bool includeLegacy, CancellationToken token)
        {
            foreach (var root in settings.Roots)
            {
                token.ThrowIfCancellationRequested();
                if (!Directory.Exists(root)) continue;
                ValidateRoot(settings, root, false);
                GeneratedHistory.RecoverWorkshopStages(root, DateTime.UtcNow);
            }
            if (target > 0)
            {
                var current = StudioBudget.Measure(settings, token);
                if (current.Used <= target) return current;
            }
            var usage = Inspect(settings, token);
            if (usage.Used <= target) return usage;
            if (GameRunning()) { usage.Running = true; return usage; }
            foreach (var item in usage.Candidates.OrderBy(e => e.Age))
            {
                token.ThrowIfCancellationRequested();
                if (usage.Used - usage.Released <= target) break;
                if (item.Legacy && !includeLegacy) continue;
                try
                {
                    if (Remove(item, usage, token)) usage.Removed++;
                    else usage.Skipped++;
                }
                catch (Exception e) { if (!Recoverable(e)) throw; usage.Skipped++; }
            }
            return usage;
        }
    }
}
