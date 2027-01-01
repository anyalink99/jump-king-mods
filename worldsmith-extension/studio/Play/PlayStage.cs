using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;

namespace WorldsmithExtension.Studio
{
    // a draft can replace native XML or a small set of compiled outputs in a leased test
    internal sealed class PlayXml
    {
        const string Original = "studio-xml-original";
        readonly Dictionary<string, byte[]> changes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, byte[]> images = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, byte[]> compiled = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        string originals;
        int rooms;
        internal readonly HashSet<string> Paths = new HashSet<string>(StringComparer.Ordinal);
        internal bool HasStart { get { return changes.ContainsKey("level_settings.xml"); } }
        internal bool HasXml { get { return changes.Count > 0; } }
        internal byte[] CollisionPng { get { byte[] data; return images.TryGetValue("level.png", out data) ? data : null; } }

        static bool Layer(string stem, int count)
        {
            if (stem == "level") return true;
            var m = System.Text.RegularExpressions.Regex.Match(stem,
                @"\Ascreens/(?:background/bg|foreground/fg|midground/)([1-9][0-9]{0,3})\z");
            return m.Success && Int32.Parse(m.Groups[1].Value) <= count;
        }

        static bool Native(string relative, int rooms)
        {
            switch (relative)
            {
                case "level_settings.xml":
                case "language.xml":
                case "gui/location_settings.xml":
                case "gui/earthquake_settings.xml":
                case "particles/weather.xml":
                case "audio/background/data/values.xml":
                case "audio/music/event_music/events.xml":
                case "props/textures/prop_settings.xml":
                    return true;
            }
            if (System.Text.RegularExpressions.Regex.IsMatch(relative, @"\AswitchBlocksMod/(?:blocks|(?:auto|basic|countdown|jump|group|sand|sequence|threshold)/(?:levers|singleUses|platforms|conveyors|sands)[1-9][0-9]*)\.xml\z")) return true;
            var match = System.Text.RegularExpressions.Regex.Match(relative, @"\A(?:props/prop|screens/scrolling/scroll)([1-9][0-9]{0,3})\.xml\z");
            return match.Success && Int32.Parse(match.Groups[1].Value) <= rooms;
        }

        internal static PlayXml Select(MapProject map, IDictionary<string, byte[]> drafts)
        {
            var overlay = new PlayXml { originals = map.Images, rooms = map.Count };
            bool other = false;
            foreach (var pair in drafts)
            {
                string root = pair.Key.StartsWith(map.Images + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? map.Images : map.Root;
                string relative = Files.Relative(root, pair.Key).Replace('\\', '/');
                bool image = !map.Provider && root == map.Images && relative.EndsWith(".png", StringComparison.Ordinal) &&
                    Layer(relative.Substring(0, relative.Length - 4), map.Count);
                if (pair.Value == null || !image && !Native(relative, map.Count))
                {
                    if (BuildInputs.Include(relative) || relative == BuildMods.FileName) other = true;
                    continue;
                }
                var target = image ? overlay.images : overlay.changes;
                if (target.ContainsKey(relative)) return null;
                target.Add(relative, pair.Value);
                overlay.Paths.Add(pair.Key);
            }
            if (overlay.images.Count > 8 || overlay.images.Count > 0 && other) return null;
            return overlay.Paths.Count == 0 ? null : overlay;
        }

        internal bool Compatible(string source, string content, CancellationToken token)
        {
            foreach (var pair in changes)
            {
                token.ThrowIfCancellationRequested();
                string input = BuildInputs.Inside(source, pair.Key);
                string output = BuildInputs.Inside(content, pair.Key);
                if (!File.Exists(input) || !File.Exists(output) || Files.Hash(input) != Files.Hash(output)) return false;
                try
                {
                    var existing = Files.Xml(input).Root;
                    using (var stream = new MemoryStream(pair.Value, false))
                    using (var reader = System.Xml.XmlReader.Create(stream, new System.Xml.XmlReaderSettings
                        { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null }))
                    {
                        var edited = System.Xml.Linq.XDocument.Load(reader).Root;
                        if (existing.Name != edited.Name) throw new BuildIssue(pair.Key, 0, "Expected " + existing.Name + ".");
                        if (existing.DescendantsAndSelf().Concat(edited.DescendantsAndSelf()).Any(node =>
                            node.Name.LocalName == "Include" || node.Name.LocalName == "MappingFragment" ||
                            node.Name.LocalName == "MappingSettings" || node.Name.LocalName == "Recipe")) return false;
                    }
                }
                catch (System.Xml.XmlException error)
                {
                    throw new BuildIssue(pair.Key, 0, error.Message, error.LineNumber, error.LinePosition);
                }
            }
            if (images.Count == 0) return true;
            try { return CompileImages(source, content, token); }
            catch (InvalidDataException) { return false; }
            catch (ArgumentException) { return false; }
            catch (System.Runtime.InteropServices.ExternalException) { return false; }
        }

        bool CompileImages(string source, string content, CancellationToken token)
        {
            compiled.Clear();
            string working = Path.GetDirectoryName(content);
            if (!File.Exists(BuildInputs.Inside(working, "atlas-play")) || !File.Exists(BuildInputs.Inside(source, "level.png")) ||
                !PlayLayout.Candidate(source) ||
                !PlayLayout.Validated(content)) return false;
            var layout = Layout.Read(source, rooms);
            if (!layout.Pixel || layout.Image != "level" || layout.Screens != rooms) return false;
            // validating the new atlas must happen before any of the checked outputs move
            string scratch = BuildInputs.Inside(working, Guid.NewGuid().ToString("N"));
            string metadata = Path.Combine(scratch, "mapping_settings.xml"), png = Path.Combine(scratch, "level.png");
            Directory.CreateDirectory(scratch);
            try
            {
                foreach (var pair in images)
                {
                    token.ThrowIfCancellationRequested();
                    string key = Path.ChangeExtension(pair.Key, ".xnb").Replace('\\','/');
                    string output = BuildInputs.Inside(content, key);
                    // PlayBatch intentionally omits the original screen PNG from both private trees
                    if (!File.Exists(BuildInputs.Inside(originals, pair.Key)) || !File.Exists(output) ||
                        BuildLedger.SharedFile(output) || File.Exists(BuildInputs.Inside(content, pair.Key)) ||
                        File.Exists(BuildInputs.Inside(originals, key))) return false;
                    bool terrain = key == "level.xnb";
                    string file = Path.Combine(scratch, terrain ? key : "image.xnb");
                    try
                    {
                        if (terrain)
                        {
                            File.Copy(BuildInputs.Inside(content, "mapping_settings.xml"), metadata);
                            using (var stream = new FileStream(png, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                                stream.Write(pair.Value, 0, pair.Value.Length);
                            Collision.PixelXnb(png, file, layout);
                            if (!PlayLayout.Validated(scratch)) return false;
                        }
                        else using (var stream = new MemoryStream(pair.Value, false))
                        {
                            int w, h;
                            if (!PlayPng.Dimensions(stream, out w, out h) || w != 480 || h != 360) return false;
                            stream.Position = 0;
                            if (!PlayPng.Write(stream, file, null)) return false;
                        }
                        compiled.Add(key, File.ReadAllBytes(file));
                    }
                    finally { if (File.Exists(file)) File.Delete(file); }
                }
                return true;
            }
            finally
            {
                if (File.Exists(metadata)) File.Delete(metadata);
                if (File.Exists(png)) File.Delete(png);
                Directory.Delete(scratch, false);
            }
        }

        internal void Apply(string working, string content, CancellationToken token)
        {
            if (compiled.Count != images.Count) throw new IOException("Recheck image drafts before testing.");
            string backup = BuildInputs.Inside(working, Original);
            foreach (var pair in changes.Concat(compiled))
            {
                token.ThrowIfCancellationRequested();
                string output = BuildInputs.Inside(content, pair.Key);
                string original = BuildInputs.Inside(backup, pair.Key);
                if (File.Exists(original) || BuildLedger.SharedFile(output))
                    throw new IOException("Cannot safely apply the draft for " + pair.Key + ".");
                Directory.CreateDirectory(Path.GetDirectoryName(original));
                string pending = Path.Combine(working, Guid.NewGuid().ToString("N") + ".temp");
                try
                {
                    using (var file = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        file.Write(pair.Value, 0, pair.Value.Length);
                    // the original appears in the recovery folder as part of the same swap
                    File.Replace(pending, output, original);
                }
                finally { if (File.Exists(pending)) File.Delete(pending); }
            }
        }

        internal static void Restore(string working, string content, Action<string> retire, CancellationToken token)
        {
            string backup = BuildInputs.Inside(working, Original);
            if (!Directory.Exists(backup)) return;
            foreach (string original in Files.Sources(backup).ToArray())
            {
                token.ThrowIfCancellationRequested();
                string key = Files.Relative(backup, original).Replace('\\', '/');
                bool image = key.EndsWith(".xnb", StringComparison.Ordinal) && Layer(key.Substring(0, key.Length - 4), 4096) &&
                    File.Exists(BuildInputs.Inside(working, "atlas-play"));
                if ((!Native(key, 4096) && !image) || BuildLedger.SharedFile(original))
                    throw new IOException("Unexpected file in test recovery: " + key);
                string output = BuildInputs.Inside(content, key);
                if (File.Exists(output)) retire(output);
                File.Move(original, output);
            }
        }
    }

    // only a play build is ever handed to the game. a Workshop tree has its own key and lease.
    internal static class PlayStage
    {
        const string Settings = "level_settings.xml", Backup = "studio-start.xml", Manifest = ".studio-ambience";
        internal const string Marker = "play-mode", Handoff = ".studio-handoff";

        internal static bool Generated(DirectoryInfo folder)
        {
            Guid id;
            return folder.Name.StartsWith("build-", StringComparison.Ordinal) &&
                Guid.TryParseExact(folder.Name.Substring(6), "N", out id) &&
                (folder.Attributes & FileAttributes.ReparsePoint) == 0;
        }

        static bool Pending(string path)
        {
            return File.Exists(path) && File.GetLastWriteTimeUtc(path) > DateTime.UtcNow.AddSeconds(-120);
        }

        internal static bool Busy(string history)
        {
            try
            {
                var games = Process.GetProcessesByName("JumpKing");
                foreach (var game in games) game.Dispose();
                if (games.Length > 0) return true;
                // the editor may have closed after asking Steam to launch but before the game appeared
                foreach (var folder in new DirectoryInfo(history).EnumerateDirectories("build-*").Where(Generated))
                {
                    string path = BuildInputs.Inside(folder.FullName, "play/" + Handoff);
                    if (Pending(path)) return true;
                }
                return false;
            }
            catch (Exception e)
            {
                if (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException ||
                    e is System.ComponentModel.Win32Exception || e is System.Security.SecurityException) return true;
                throw;
            }
        }

        internal static bool IsPlay(string folder)
        {
            return File.Exists(BuildInputs.Inside(folder, Marker));
        }

        internal static string Working(string folder)
        {
            return IsPlay(folder) ? BuildInputs.Inside(folder, "play") : folder;
        }

        internal static string Key(string input, bool play, bool stock)
        {
            if (!play) return input;
            return BuildLedger.Digest(Encoding.UTF8.GetBytes((stock ? "studio-play-stock-v1/" : "studio-play-private-v1/") + input));
        }

        internal static bool Eligible(BuildInputs.Dependency asset)
        {
            if (!asset.FromGame) return false;
            string name = Path.GetFileName(asset.Relative);
            return name.Length > 4 && name.Length <= 255 && name.EndsWith(".xnb", StringComparison.Ordinal) &&
                name.IndexOf('.') == name.Length - 4 && !name.Any(Char.IsControl) &&
                asset.Relative.Replace('\\', '/') == "audio/background/" + name;
        }

        internal static bool Enabled(string worker, string game, string steam, HashSet<string> subscriptions,
            BuildSnapshot snapshot, Action<string> log, CancellationToken token)
        {
            var tracks = snapshot.Dependencies.Where(Eligible).Select(d => Path.GetFileName(d.Relative)).ToArray();
            if (tracks.Length == 0) return false;
            if (tracks.Length > 512 || tracks.Sum(t => Encoding.UTF8.GetByteCount(t) + 2) > 65536) return false;
            try
            {
                string launch = SteamInstallations.Find(steam, "Jump King", "JumpKing.exe");
                if (launch == null || !String.Equals(Path.GetFullPath(Path.Combine(launch, "Content")), Path.GetFullPath(game),
                    StringComparison.OrdinalIgnoreCase)) return false;
                string adapter = BuildInputs.Inside(Path.GetDirectoryName(worker), "mapping/StudioLive.jkmod");
                var name = File.Exists(adapter) ? AssemblyName.GetAssemblyName(adapter) : null;
                if (name != null && name.Name == "StudioLive" && name.Version >= new Version(1, 1) &&
                    MapRequirements.SupportsAmbience(game, steam, subscriptions, token)) return true;
            }
            catch (Exception e)
            {
                if (e is OperationCanceledException) throw;
                log("Checking live audio · " + e.Message);
            }
            log("Preparing independent audio files · compatible live adapter unavailable");
            return false;
        }

        internal static HashSet<string> Stock(string content, IEnumerable<BuildInputs.Dependency> dependencies, CancellationToken token)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            var candidates = dependencies.Where(Eligible).ToArray();
            if (BuildLedger.Current != null) BuildLedger.Current.Prefetch(candidates.Select(a => a.Origin));
            var paths = new BuildInputs.DependencyPaths();
            foreach (var asset in candidates)
            {
                token.ThrowIfCancellationRequested();
                // a local edit can compile a replacement for an otherwise built-in track
                bool present;
                paths.Inside(content, asset.Relative, out present);
                if (present) continue;
                paths.Check(asset.Origin);
                if (!String.Equals(Files.Hash(asset.Origin), asset.Hash, StringComparison.OrdinalIgnoreCase))
                    throw new BuildIssue(asset.Relative, 0, "Installed sound changed since export. Restore it or regenerate the project.");
                names.Add(Path.GetFileName(asset.Relative));
            }
            paths.Verify();
            return names;
        }

        internal static void Record(string working, string content, ISet<string> names)
        {
            if (names != null && names.Count > 0)
                File.WriteAllLines(BuildInputs.Inside(working, Manifest), names.OrderBy(n => n, StringComparer.Ordinal), new UTF8Encoding(false));
            // remember which empty parents actually came from the author before Begin installs its module
            int depth = Directory.Exists(BuildInputs.Inside(content, "jk-runtime/modules")) ? 2 :
                Directory.Exists(BuildInputs.Inside(content, "jk-runtime")) ? 1 : 0;
            File.WriteAllText(BuildInputs.Inside(working, "studio-layout"), depth.ToString());
        }

        internal static void Verify(string working, ISet<string> names)
        {
            string path = BuildInputs.Inside(working, Manifest);
            if (names == null || names.Count == 0)
            {
                if (!File.Exists(path)) return;
            }
            else if (File.Exists(path) && new FileInfo(path).Length <= 65536 &&
                File.ReadAllLines(path).SequenceEqual(names.OrderBy(n => n, StringComparer.Ordinal))) return;
            throw new IOException("The test audio list changed.");
        }

        internal static void RememberStart(string working, string content)
        {
            string path = BuildInputs.Inside(content, Settings);
            if (BuildLedger.SharedFile(path)) throw new IOException("Linked test settings are not writable.");
            File.Copy(path, BuildInputs.Inside(working, Backup));
        }

        // move only known changes from a previous launch. a changed payload still fails the full receipt check
        internal static void Reset(string folder, CancellationToken token)
        {
            string working = BuildInputs.Inside(folder, "play");
            string content = BuildInputs.Inside(working, "content");
            string history = Path.GetDirectoryName(folder);
            string quarantine = Path.Combine(history, "previous-" + Guid.NewGuid().ToString("N"));
            Action<string> retire = path =>
            {
                token.ThrowIfCancellationRequested();
                Files.RequirePhysicalPath(path);
                string target = BuildInputs.Inside(quarantine, Files.Relative(working, path));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (Directory.Exists(path)) Directory.Move(path, target);
                else File.Move(path, target);
            };

            string layout = BuildInputs.Inside(working, "studio-layout");
            int depth;
            if (new FileInfo(layout).Length > 4 || !Int32.TryParse(File.ReadAllText(layout), out depth) || depth < 0 || depth > 2)
                throw new IOException("Missing original test layout.");
            string handoff = BuildInputs.Inside(working, Handoff);
            if (Pending(handoff)) throw new IOException("Steam may still be starting this test.");
            if (File.Exists(handoff)) retire(handoff);
            string marker = BuildInputs.Inside(working, ".studio-live");
            if (File.Exists(marker)) retire(marker);
            string live = BuildInputs.Inside(content, "jk-runtime/modules/studio-live");
            if (Directory.Exists(live))
            {
                retire(live);
                for (int i = 2; i > depth; i--)
                {
                    live = Path.GetDirectoryName(live);
                    if (Directory.EnumerateFileSystemEntries(live).Any()) break;
                    Directory.Delete(live, false);
                }
            }
            string original = BuildInputs.Inside(working, Backup);
            if (File.Exists(original))
            {
                string current = BuildInputs.Inside(content, Settings);
                if (File.Exists(current)) retire(current);
                File.Move(original, current);
            }
            PlayXml.Restore(working, content, retire, token);
            foreach (string path in Directory.EnumerateFileSystemEntries(content).ToArray())
            {
                string name = Path.GetFileName(path).ToLowerInvariant();
                if (name == "saves" || name == "savesperma" || name == "replays" || name.EndsWith(".sav") || name.EndsWith(".jkr"))
                    retire(path);
            }
            if (Directory.Exists(quarantine))
                GeneratedHistory.Prune(Directory.GetParent(history).FullName, "tests", "previous-", 1, DateTime.UtcNow, true);
            if (BuildLedger.Current != null)
            {
                BuildLedger.Current.RequirePrivate(content);
                return;
            }
            foreach (string path in Files.Sources(content))
            {
                token.ThrowIfCancellationRequested();
                if (BuildLedger.SharedFile(path)) throw new IOException("A cached test file is linked elsewhere.");
            }
        }
    }
}
