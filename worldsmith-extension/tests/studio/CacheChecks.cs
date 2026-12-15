using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace WorldsmithExtension.Studio
{
    internal static class CacheChecks
    {
        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        static extern bool CreateHardLink(string link, string target, IntPtr reserved);

        static void Expect(bool value, string reason)
        {
            if (!value) throw new InvalidOperationException("Build storage · " + reason);
        }

        static string Build(string root, string map, bool play = false, bool legacy = false)
        {
            string key = TestBuild.ProjectDirectory(root, map, "Studio");
            string folder = Path.Combine(key, "tests", "build-" + Guid.NewGuid().ToString("N"));
            string stage = play ? Path.Combine(folder, "play") : folder;
            string source = Path.Combine(stage, "source"), content = Path.Combine(stage, "content");
            Directory.CreateDirectory(content);
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(key, "prepare.lock"), "");
            if (play) File.WriteAllText(Path.Combine(folder, "play-mode"), "");
            File.WriteAllText(Path.Combine(source, "draft.xml"), "<draft/>");
            File.WriteAllText(Path.Combine(content, "settings.xml"), "<level/>");
            string asset = Path.Combine(content, "texture.xnb");
            File.WriteAllBytes(asset, new byte[32768]);
            using (var ledger = new BuildLedger(CancellationToken.None))
            {
                BuildReceipt.Save(source, content, Files.Fingerprint(source));
                File.WriteAllText(Path.Combine(folder, "accepted.txt"), Files.ContentFingerprint(content));
                if (!legacy) StudioCache.Accepted(root, folder);
            }
            return folder;
        }

        static string Asset(string folder)
        {
            return Path.Combine(folder, "content", "texture.xnb");
        }

        static void Budget(string work)
        {
            string bundle = Directory.CreateDirectory(Path.Combine(work, "portable")).FullName;
            File.WriteAllText(Path.Combine(bundle, "package-manifest.xml"),
                "<Package><File name=\"Editor.exe\" size=\"4097\"/></Package>");
            File.WriteAllBytes(Path.Combine(bundle, "personal.png"), new byte[16384]);
            Expect(StudioBudget.BundleBytes(bundle) == 12288, "only count the portable release and manifest");
            string classic = Path.Combine(work, "WorldsmithExtension");
            string home = Path.Combine(classic, "Studio");
            string drive = Path.Combine(work, "extra");
            Directory.CreateDirectory(home);
            File.WriteAllText(Path.Combine(home, "build-cache.xml"),
                new System.Xml.Linq.XElement("StudioCache", new System.Xml.Linq.XAttribute("folder", home),
                    new System.Xml.Linq.XAttribute("limitGiB", 600), new System.Xml.Linq.XAttribute("prepareOnOpen", false)).ToString());
            var old = StudioCache.Read(home);
            Expect(old.Limit == 4 && !old.PrepareOnOpen, "clamp old limits without changing Play preferences");
            bool refused = false;
            try { StudioCache.Save(home, drive, 5, new string[0]); }
            catch (IOException) { refused = true; }
            Expect(refused, "hard 4 GB ceiling");
            var settings = StudioCache.Save(home, drive, 1, new string[0]);
            string root = StudioCache.Root(home);
            var baseline = StudioBudget.Measure(settings, CancellationToken.None);
            foreach (string folder in new[] { Path.Combine(home, "Recovery"), Path.Combine(home, "Pending"),
                Path.Combine(classic, "builds"), Path.Combine(classic, "tests"), Path.Combine(drive, "previous-project") })
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "draft.xml"), "retain");
            }
            File.WriteAllText(Path.Combine(drive, "audio.idx"), "audio");
            File.WriteAllText(Path.Combine(classic, "extension.log"), "log");
            var total = StudioBudget.Measure(settings, CancellationToken.None);
            Expect(total.Used >= baseline.Used + 7 * 4096 && total.Sizes[classic] >= 3 * 4096, "shared roots and rounded metadata");
            File.WriteAllBytes(Path.Combine(classic, "unrelated.png"), new byte[16384]);
            long available = 1000000000L - StudioBudget.Reserve - total.Used;
            using (var budget = StudioBudget.Acquire(root, 1, CancellationToken.None))
            {
                budget.Ensure(available);
                refused = false;
                try { using (StudioBudget.Acquire(home, 1, CancellationToken.None, true)) { } }
                catch (IOException) { refused = true; }
                Expect(refused, "global lock across settings home and active drive");
                using (var ledger = new BuildLedger(CancellationToken.None))
                {
                    refused = false;
                    try { budget.Ensure(available + 1); }
                    catch (StudioBudget.Insufficient e) { refused = e.Required == available + 1; }
                    Expect(refused, "retry outside the project lock with full required bytes");
                }
            }
            refused = false;
            try { using (StudioBudget.Acquire(root, available + 1, CancellationToken.None)) { } }
            catch (StudioBudget.Insufficient) { refused = true; }
            Expect(refused && File.Exists(Path.Combine(home, "Pending", "draft.xml")), "deny before writes and preserve pending data");
            refused = false;
            try { using (StudioBudget.Acquire(root, 0, new CancellationToken(true))) { } }
            catch (OperationCanceledException) { refused = true; }
            Expect(refused, "cancel before acquisition");
            string previous = Path.Combine(classic, "tests", Guid.NewGuid().ToString("N"), "current");
            string input = Directory.CreateDirectory(Path.Combine(previous, "input")).FullName;
            string content = Directory.CreateDirectory(Path.Combine(previous, "content")).FullName;
            File.WriteAllText(Path.Combine(input, "draft.xml"), "<map/>");
            File.WriteAllBytes(Asset(previous), new byte[32768]);
            using (var ledger = new BuildLedger(CancellationToken.None))
                BuildReceipt.Save(input, content, Files.Fingerprint(input));
            if (!StudioCache.Clean(settings, 0, false).Running)
            {
                Expect(File.Exists(Asset(previous)), "classic builds need explicit cleanup");
                File.WriteAllText(Path.Combine(content, "extra.xml"), "<changed/>");
                StudioCache.Clean(settings, 0, true);
                Expect(File.Exists(Asset(previous)), "a changed classic build must survive");
                File.Delete(Path.Combine(content, "extra.xml"));
                StudioCache.Clean(settings, 0, true);
                Expect(!File.Exists(Asset(previous)) && File.Exists(Path.Combine(input, "draft.xml")),
                    "remove only verified classic outputs");
            }
            StudioCache.Save(home, home, 4, new string[0]);
            Directory.Move(drive, drive + "-offline");
            refused = false;
            try { using (StudioBudget.Acquire(home, 0, CancellationToken.None)) { } }
            catch (IOException) { refused = true; }
            Expect(refused, "offline historical roots still count");
        }

        internal static void Run(string work)
        {
            Budget(work);
            string home = Path.Combine(work, "cache");
            string alternate = Path.Combine(work, "drive");
            string project = Path.Combine(work, "cache-project");
            string root = StudioCache.Root(home);
            var prefs = StudioCache.Read(home);
            Expect(root == home && prefs.Limit == 4, "default drive");
            string manual = Build(root, project, false, true), first = Build(root, project);
            string preserved = Path.Combine(home, "Recovery", "draft.wss");
            Directory.CreateDirectory(Path.GetDirectoryName(preserved));
            File.WriteAllText(preserved, "not cache");
            var before = StudioCache.Inspect(prefs);
            string alias = Path.Combine(manual, "play", "content");
            Directory.CreateDirectory(alias);
            if (CreateHardLink(Path.Combine(alias, "texture.xnb"), Asset(manual), IntPtr.Zero))
                Expect(StudioCache.Inspect(prefs).Compiled == before.Compiled, "shared asset counted once");
            bool refused = false;
            try { StudioCache.Save(home, Path.Combine(project, "cache"), 1, new[] { project }); }
            catch (IOException) { refused = true; }
            Expect(refused, "cache in open map");
            refused = false;
            try { StudioCache.Save(home, alternate, 0, new string[0]); }
            catch (IOException) { refused = true; }
            Expect(refused, "zero budget");
            refused = false;
            try { StudioCache.Save(home, Path.Combine(work, new string('s', 113)), 1, new string[0]); }
            catch (IOException) { refused = true; }
            Expect(refused, "path longer than the compiler can use");
            StudioCache.Save(home, alternate, 3, new[] { project });
            root = StudioCache.Root(home);
            prefs = StudioCache.Read(home);
            Expect(root == alternate && prefs.Limit == 3 && prefs.Roots.Count == 2, "location history and budget");
            refused = false;
            try { StudioCache.Root(home, Path.Combine(alternate, "map")); }
            catch (IOException) { refused = true; }
            Expect(refused, "prevent opening a cached copy as the next build source");
            string second = Build(root, project + "-2", true);
            string active = Build(root, project + "-3");
            string save = Build(root, project + "-4");
            string altered = Build(root, project + "-5");
            string failed = Build(root, project + "-6");
            string marker = Path.Combine(save, "savesperma");
            Directory.CreateDirectory(marker);
            File.WriteAllText(Path.Combine(marker, "record"), "keep");
            File.WriteAllText(Asset(altered), "an unrelated edit");
            File.Delete(Path.Combine(failed, "accepted.txt"));
            Directory.SetLastWriteTimeUtc(first, DateTime.UtcNow.AddDays(-1));
            using (GeneratedHistory.Lease(active))
            {
                long bytes = StudioCache.Inspect(prefs).Used;
                var clean = StudioCache.Clean(prefs, bytes - 1, false);
                if (clean.Running)
                {
                    Console.WriteLine("[SKIP] Build cache deletion while Jump King runs");
                    return;
                }
                Expect(!File.Exists(Asset(first)) && File.Exists(Asset(Path.Combine(second, "play"))) && clean.Released >= 32768,
                    "least recently used across maps and drives");
                Expect(File.Exists(Path.Combine(first, "source", "draft.xml")) && File.Exists(Path.Combine(first, "content", "settings.xml")) &&
                    !File.Exists(Path.Combine(first, "accepted.txt")), "retire before trim and preserve snapshots");
                Directory.SetLastWriteTimeUtc(second, DateTime.UtcNow.AddMinutes(1));
                long remaining = StudioCache.Inspect(prefs).Used;
                using (StudioBudget.Acquire(root, prefs.Limit * StudioCache.GB - StudioBudget.Reserve - remaining + 1, CancellationToken.None))
                    Expect(!File.Exists(Asset(Path.Combine(second, "play"))), "even the newest build must yield space under pressure");
                StudioCache.Clean(prefs, 0, false);
                Expect(!File.Exists(Asset(Path.Combine(second, "play"))) && File.Exists(Asset(manual)), "single-tree play and legacy opt-in");
                StudioCache.Clean(prefs, 0, true);
                Expect(!File.Exists(Asset(manual)) && File.Exists(Asset(active)) && File.Exists(Asset(failed)) &&
                    File.Exists(Asset(save)) && File.ReadAllText(Asset(altered)) == "an unrelated edit" && File.Exists(preserved),
                    "active, failed, changed, recovery and save data");
            }
            string orphan = Build(root, project + "-7");
            File.Move(Path.Combine(orphan, "accepted.txt"), Path.Combine(orphan, "retired.txt"));
            StudioCache.Clean(prefs, 0, false);
            Expect(!File.Exists(Asset(orphan)) && !File.Exists(Asset(active)), "resume interrupted cleanup");
            Console.WriteLine("[OK] Shared build storage, allocated bytes, protected data and release");
        }
    }
}
