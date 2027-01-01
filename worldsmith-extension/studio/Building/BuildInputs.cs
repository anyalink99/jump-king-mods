using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Xml;
using System.Xml.Linq;
using MegaMappingExpansion;

namespace WorldsmithExtension.Studio
{
    internal sealed class BuildIssue : IOException
    {
        internal readonly string Relative;
        internal readonly int Room, Line, Column;
        internal readonly string Element;
        internal BuildIssue[] Related;
        internal static void ThrowIfAny(List<BuildIssue> issues)
        {
            if (issues.Count == 0)
                return;
            var first = issues[0];
            first.Related = issues.Skip(1).ToArray();
            throw first;
        }

        internal static void FromCompiler(string source, WorkerProcessFailure error, CancellationToken token)
        {
            var issues = new List<BuildIssue>();
            string[] lines = error.ToString().Replace('\\', '/').Split('\n').Select(x => x.Trim()).Where(x => x.Length != 0 && !x.StartsWith("at ") && !x.StartsWith("Building ") && !x.StartsWith("Arguments:") && !x.StartsWith("[OK]") && !x.StartsWith("Executable:") && !x.StartsWith("Working directory:")).Distinct().ToArray();
            var files = Files.Sources(source).Select(f => Files.Relative(source, f).Replace('\\', '/')).ToArray();
            foreach (string line in lines)
            {
                token.ThrowIfCancellationRequested();
                if (line.Length > 4096)
                    continue;
                string key = files.Where(f => line.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0).OrderByDescending(f => f.Length).FirstOrDefault();
                if (key == null)
                    continue;
                var location = Regex.Match(line, @"(?i)(?:\bline\s+|\.xml\s*[:(]\s*)(\d+)\s*(?:[:,]\s*(?:(?:column|position)\s+)?(\d+))?");
                int row, col, room;
                int.TryParse(location.Groups[1].Value, out row);
                int.TryParse(location.Groups[2].Value, out col);
                int.TryParse(Regex.Match(key + " " + line, @"(?i)(?:prop|scroll|room|screen)[ #=]*(\d+)\b").Groups[1].Value, out room);
                if (issues.Any(i => i.Relative == key && i.Line == row && i.Room == room))
                    continue;
                string message = line.Replace(source.Replace('\\', '/') + "/", "");
                issues.Add(new BuildIssue(key, room, message, row, col));
            }

            if (issues.All(i => i.Line == 0) && lines.Any(line => line.Contains("MegaMapping") || line.Contains("expectedScreens")))
            {
                string first = lines.FirstOrDefault(line => !line.Contains("Worker exit code") && line.Contains("Exception:")) ?? error.Message;
                var location = FindObject(source, first, token);
                if (location != null)
                    issues.Insert(0, location);
            }

            ThrowIfAny(issues);
        }

        static BuildIssue FindObject(string source, string message, CancellationToken token)
        {
            // MME can report just the object ID. only select an unambiguous match in the active include tree.
            var pending = new Queue<string>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var words = new HashSet<string>(Regex.Matches(message, @"[\w.-]+").Cast<Match>().Select(m => m.Value.TrimEnd('.')));
            int best = 0;
            BuildIssue selected = null;
            pending.Enqueue(MappingFiles.Settings);
            while (pending.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                string file = pending.Dequeue();
                if (!visited.Add(file))
                    continue;
                var root = BuildAudit.Read(source, file);
                foreach (var include in root.Elements("Include"))
                {
                    string value = (string)include.Attribute("src");
                    if (String.IsNullOrEmpty(value) || Path.IsPathRooted(value))
                        continue;
                    string next = Path.GetFullPath(Path.Combine(source, Path.GetDirectoryName(file), value));
                    pending.Enqueue(Files.Relative(source, next).Replace('\\', '/'));
                }

                foreach (var element in root.DescendantsAndSelf())
                {
                    int score = words.Contains(element.Name.LocalName) ? 1 : 0;
                    foreach (var attr in element.Attributes())
                    {
                        if (words.Contains(attr.Name.LocalName))
                            score++;
                        if (attr.Name == "id" && words.Contains(attr.Value))
                            score += 12;
                        if ((attr.Name == "recipe" || attr.Name == "preset" || attr.Name == "source" || attr.Name == "target") && words.Contains(attr.Value))
                            score += 6;
                    }

                    if (score == 0 || score < best)
                        continue;
                    if (score == best)
                    {
                        selected = null;
                        continue;
                    }

                    best = score;
                    int room = 0;
                    foreach (var parent in element.AncestorsAndSelf())
                    {
                        string value = (string)parent.Attribute("screen") ?? (parent.Name == "Screen" ? (string)parent.Attribute("number") : null);
                        var param = parent.Elements().FirstOrDefault(e => (string)e.Attribute("name") == "screen");
                        if (param != null)
                            value = (string)param.Attribute("value") ?? param.Value;
                        if (Int32.TryParse(value, out room) && room > 0)
                            break;
                    }

                    selected = new BuildIssue(file, room, message, element);
                }
            }

            if (selected != null)
                return selected;
            return File.Exists(Path.Combine(source, MappingFiles.Settings)) ? new BuildIssue(MappingFiles.Settings, 0, message) : null;
        }

        internal BuildIssue(string relative, int room, string reason, XObject location = null) : this(relative, room, reason, location == null ? 0 : ((IXmlLineInfo)location).LineNumber, location == null ? 0 : ((IXmlLineInfo)location).LinePosition)
        {
            if (location is XElement)
                Element = ((XElement)location).Name.LocalName;
        }

        internal BuildIssue(string relative, int room, string reason, int line, int column) : base(relative + (line > 0 ? " (" + line + ", " + column + ")" : "") + (room > 0 ? " · room " + room : "") + " — " + reason)
        {
            Relative = relative;
            Room = room;
            Line = line;
            Column = column;
        }

        internal bool Locate(string text, out int start, out int length)
        {
            start = length = 0;
            if (Line <= 0)
                return false;
            for (int i = 1; i < Line; i++)
            {
                int next = text.IndexOf('\n', start);
                if (next < 0)
                    return false;
                start = next + 1;
            }

            start = Math.Min(text.Length, start + Math.Max(0, Column - 1));
            if (start > 0 && text[start - 1] == '<')
                start--;
            length = Math.Min(text.Length - start, 1);
            if (String.IsNullOrEmpty(Element))
                return true;
            if (text.IndexOf("<" + Element, start, StringComparison.Ordinal) != start)
                return false;
            int close = text.IndexOf('>', start);
            if (close < 0)
                return true;
            length = close + 1 - start;
            int end = text.IndexOf('<', close + 1);
            if (text[close - 1] != '/' && end > close + 1 && !String.IsNullOrWhiteSpace(text.Substring(close + 1, end - close - 1)))
            {
                start = close + 1;
                length = end - start;
            }

            return true;
        }
    }

    // the editor keeps absolute paths. the worker sees only this frozen copy.
    internal static class BuildInputs
    {
        sealed class Asset
        {
            public string path { get; set; }
            public string owner { get; set; }
            public string sha256 { get; set; }
        }

        sealed class Receipt
        {
            public int format { get; set; }
            public string project { get; set; }
            public string version { get; set; }
            public Asset[] assets { get; set; }
            public Asset[] providers { get; set; }
        }

        sealed class Identity
        {
            public string id { get; set; }
            public string version { get; set; }
            public string name { get; set; }
        }

        sealed class Release
        {
            public int release_api { get; set; }
            public bool ready { get; set; }
            public string editable_source_dir { get; set; }
            public string workshop_upload_dir { get; set; }
            public Identity project { get; set; }
            public Asset[] files { get; set; }
            public string map_sha256 { get; set; }
        }

        static string CheckedPath(string root, string relative)
        {
            if (string.IsNullOrEmpty(relative) || Path.IsPathRooted(relative) || relative.Split('/', '\\').Any(name => string.IsNullOrWhiteSpace(name) || name.Trim() != name || name.EndsWith(".") || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
                throw new InvalidDataException("Invalid relative asset path: " + relative);
            string file = Path.GetFullPath(Path.Combine(root, relative));
            Files.Relative(root, file);
            return file;
        }

        internal static string Inside(string root, string relative)
        {
            string file = CheckedPath(root, relative);
            Files.RequirePhysicalPath(file);
            return file;
        }

        // walk each shared parent at both ends of a resolution pass. always inspect the actual leaf
        internal sealed class DependencyPaths
        {
            readonly HashSet<string> parents = new HashSet<string>(StringComparer.Ordinal);
            readonly Dictionary<string,HashSet<string>> siblings = new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);

            internal string Inside(string root, string relative, out bool exists)
            {
                string path = CheckedPath(root, relative);
                exists = Check(path);
                return path;
            }

            internal bool Check(string file)
            {
                string parent = Path.GetDirectoryName(file);
                if (parents.Add(parent)) Files.RequirePhysicalPath(parent);
                var attributes = new FileInfo(file).Attributes;
                if (attributes == (FileAttributes)(-1)) return false;
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked project paths are not supported: " + file);
                return (attributes & FileAttributes.Directory) == 0;
            }

            internal bool HasSource(string root, string file)
            {
                string folder = Path.GetDirectoryName(file);
                string name = Path.GetFileNameWithoutExtension(file);
                // level can use visual_level.png and NTFS short names might be aliases
                if (name.IndexOf('~') >= 0 || Equal(name, "level")) return Files.CompiledHasSource(file, root);
                HashSet<string> stems;
                if (!siblings.TryGetValue(folder, out stems))
                {
                    stems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (Directory.Exists(folder))
                        foreach (var item in new DirectoryInfo(folder).EnumerateFiles())
                            if (!Equal(item.Extension, ".xnb")) stems.Add(Path.GetFileNameWithoutExtension(item.Name));
                    siblings.Add(folder, stems);
                }
                return stems.Contains(name) && Files.CompiledHasSource(file, root);
            }

            internal void Verify()
            {
                foreach (string parent in parents) Files.RequirePhysicalPath(parent);
            }
        }

        sealed class ParsedReceipt
        {
            internal string File, Hash;
            internal object Model;
        }

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BuildLedger, ParsedReceipt> receipts =
            new System.Runtime.CompilerServices.ConditionalWeakTable<BuildLedger, ParsedReceipt>();

        static T Read<T>(string file)
        {
            Files.RequirePhysicalPath(file);
            if (new FileInfo(file).Length > 32000000)
                throw new InvalidDataException("Asset receipt is too large: " + file);
            // key the parsed data by the exact bytes we're about to parse, never a timestamp
            byte[] bytes = File.ReadAllBytes(file);
            string hash = BuildLedger.Digest(bytes);
            var ledger = BuildLedger.Current;
            var parsed = ledger == null ? null : receipts.GetValue(ledger, _ => new ParsedReceipt());
            if (parsed != null && parsed.File == file && parsed.Hash == hash && parsed.Model is T)
                return (T)parsed.Model;
            T value;
            using (var stream = new MemoryStream(bytes, false))
            using (var text = new StreamReader(stream))
                value = new JavaScriptSerializer { MaxJsonLength = 32000000 }.Deserialize<T>(text.ReadToEnd());
            if (parsed != null)
            {
                parsed.File = file;
                parsed.Hash = hash;
                parsed.Model = value;
            }
            return value;
        }

        static string Property(string file, string key)
        {
            return Regex.Match(File.ReadAllText(file), "(?m)^\\s*" + key + "\\s*=\\s*['\"]([^'\"]+)").Groups[1].Value;
        }

        static bool Equal(string a, string b)
        {
            return String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        static void ValidateProvider(MapProject map, string id, string version)
        {
            if (map.Provider && (Property(map.Manifest, "id") != id || Property(map.Manifest, "version") != version))
                throw new IOException("This build belongs to a different project or version. Rebuild the source project.");
        }

        internal sealed class Dependency
        {
            public string Relative, Origin, Hash;
            internal bool FromGame;
            internal string LegacyFile;

            public void Restore(string stage, CancellationToken token = default(CancellationToken), string previous = null)
            {
                if (Hash == null) throw new IOException("Unverified build dependency: " + Relative);
                string path = Inside(stage, Relative);
                if (File.Exists(path))
                    return;
                Files.RequirePhysicalPath(Origin);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                if (previous != null && previous != "-" && BuildLedger.Current != null &&
                    BuildLedger.Current.Share(Inside(Path.Combine(previous, "content"), Relative), path, Hash)) return;
                CopyAsset(Origin, path, token);
                if (!Equal(Files.Hash(path), Hash))
                    throw new BuildIssue(Relative, 0, "Compiled asset differs from the export. Restore the matching version or rebuild.");
            }
        }

        internal static void Resolve(MapProject map, string stage, string game, List<Dependency> dependencies, Action<string> log,
            CancellationToken token, bool deferLegacy = false)
        {
            string root = map.Images;
            string receipt = Inside(root, ".worldsmith-extension/assets.json");
            var parent = Directory.GetParent(root);
            string upload = parent == null ? null : Path.Combine(parent.FullName, "UPLOAD_TO_WORKSHOP");
            var assets = new List<Asset>();
            // never accept an absent hash from an assets.json entry
            var legacyTracks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var paths = new DependencyPaths();
            if (File.Exists(receipt))
            {
                var data = Read<Receipt>(receipt);
                if (data == null || data.format != 1 || data.assets == null || String.IsNullOrWhiteSpace(data.project) || String.IsNullOrWhiteSpace(data.version))
                    throw new InvalidDataException("Invalid asset manifest: " + receipt);
                ValidateProvider(map, data.project, data.version);
                if (map.Provider)
                    foreach (var provider in data.providers ?? new Asset[0])
                    {
                        string path = Inside(Path.GetDirectoryName(map.Manifest), provider.path);
                        if (!File.Exists(path) || !Equal(Files.Hash(path), provider.sha256))
                            throw new IOException("Rebuild the source project after editing " + provider.path + ".");
                    }

                log(data.project + " " + data.version + " · " + data.assets.Length + " dependencies");
                assets.AddRange(data.assets);
            }
            else if (parent != null && Equal(Path.GetFileName(root), "EDITABLE_SOURCE") && File.Exists(Path.Combine(parent.FullName, "REPORTS", "release.json")))
            {
                // old exports have no compiled hashes. only take matching installed game audio.
                var release = Read<Release>(Path.Combine(parent.FullName, "REPORTS", "release.json"));
                if (release == null || release.release_api != 2 || !release.ready || release.files == null || release.project == null || !Equal(release.editable_source_dir, root) || !Equal(release.workshop_upload_dir, upload))
                    throw new IOException("Stale release.json. Rebuild the project or supply a matching assets.json.");
                ValidateProvider(map, release.project.id, release.project.version);
                if (map.Provider)
                {
                    string path = Inside(Path.GetDirectoryName(map.Manifest), Property(map.Manifest, "map"));
                    if (!File.Exists(path) || !Equal(Files.Hash(path), release.map_sha256))
                        throw new IOException("Rebuild the source project after editing its map.");
                }

                foreach (var row in release.files.Where(r => r.path == "level_settings.xml" || r.path.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) && r.path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
                {
                    bool exists;
                    string original = paths.Inside(upload, row.path, out exists);
                    if (!exists || !Equal(row.sha256, Files.Hash(original)))
                        throw new IOException("The Workshop build no longer matches release.json: " + row.path);
                }

                string audio = Inside(upload, "audio");
                if (Directory.Exists(audio))
                {
                    var tracks = Files.Sources(audio).Where(f => f.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (!deferLegacy && BuildLedger.Current != null) BuildLedger.Current.Prefetch(tracks);
                    foreach (string file in tracks)
                    {
                        token.ThrowIfCancellationRequested();
                        string key = Files.Relative(upload, file);
                        legacyTracks.Add(key, file);
                        assets.Add(new Asset { path = key, owner = "game" });
                    }
                }

                log(release.project.name + " " + release.project.version + " · legacy project export");
            }
            else if (map.Provider)
                throw new IOException("Build this source project before testing. Open its EDITABLE_SOURCE to edit an independent copy.");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var asset in assets)
            {
                token.ThrowIfCancellationRequested();
                string path = asset.path;
                bool exists;
                string output = paths.Inside(stage, path, out exists);
                string legacy;
                legacyTracks.TryGetValue(path, out legacy);
                if (!path.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase) || !seen.Add(output) || Files.IgnoredPath(path) ||
                    (legacy == null && !Regex.IsMatch(asset.sha256 ?? "", "^[a-fA-F0-9]{64}$")) || !new[]
                {
                    "game",
                    "compiled",
                    "required-mod",
                    "optional-mod"
                }.Contains(asset.owner))
                    throw new InvalidDataException("Bad asset receipt entry: " + path);
                if (legacy != null && exists || paths.HasSource(stage, output))
                    continue;
                if (exists)
                {
                    if (!Equal(Files.Hash(output), asset.sha256))
                        throw new IOException("Compiled asset differs from its manifest: " + path);
                    continue;
                }

                string origin = asset.owner == "game" ? game : upload;
                bool available = false;
                string input = String.IsNullOrEmpty(origin) ? null : paths.Inside(origin, path, out available);
                if (!available && asset.owner == "optional-mod")
                {
                    log("Optional mod asset absent: " + path);
                    continue;
                }

                if (!available)
                    throw new BuildIssue(path, 0, "Missing or changed " + asset.owner + " asset. Rebuild or restore the matching dependency.");
                if (legacy != null && new FileInfo(legacy).Length != new FileInfo(input).Length)
                    throw new BuildIssue(path, 0, "Compiled resource changed since export. Restore it or regenerate the project.");
                string hash = legacy != null && !deferLegacy ? Files.Hash(legacy) : asset.sha256;
                dependencies.Add(new Dependency { Relative = path, Origin = input, Hash = hash, FromGame = asset.owner == "game",
                    LegacyFile = deferLegacy ? legacy : null });
            }
            paths.Verify();
        }

        internal static bool Include(string relative)
        {
            string key = relative.Replace('\\', '/');
            // Switch Blocks stores map wiring next to the player's save. only copy map definitions
            if (SwitchMap.Definition(key)) return true;
            if (key.StartsWith("jk-runtime/modules/studio-live/", StringComparison.OrdinalIgnoreCase) ||
                key.Split('/').Any(part => new[] { "saves", "savesperma", "replays", ".studio-live", ".worldsmith-studio" }.Contains(part, StringComparer.OrdinalIgnoreCase))) return false;
            string name = Path.GetFileName(relative);
            return !Files.IgnoredPath(relative) && !name.EndsWith(".log", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".sav", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".jkr", StringComparison.OrdinalIgnoreCase) && !new[]
            {
                ".studio-live",
                ".studio-ambience",
                ".studio-handoff",
                "StudioLive.jkmod",
                "StudioLive.dll",
                "workshop-pending.xml",
                "workshop.xml",
                "workshop_id.txt",
                "steam_appid.txt",
                "project.toml"
            }.Contains(name, StringComparer.OrdinalIgnoreCase);
        }

        internal static void CopyAsset(string source, string destination, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (BuildLedger.Current != null)
            {
                BuildLedger.Current.Copy(source, destination);
                return;
            }
            if (new FileInfo(source).Length < 1048576)
            {
                File.Copy(source, destination, false);
                return;
            }

            byte[] buffer = new byte[131072];
            using (var input = File.OpenRead(source))
            using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                int count;
                while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    output.Write(buffer, 0, count);
                }
            }

            // vanilla maps can choose their collision image by timestamp
            File.SetLastWriteTimeUtc(destination, File.GetLastWriteTimeUtc(source));
        }

        static void Copy(string root, string stage, CancellationToken token, PlayBatch batch)
        {
            Files.PrepareOutput(root, stage);
            Directory.CreateDirectory(stage);
            foreach (string directory in Files.SourceDirectories(root))
            {
                string key = Files.Relative(root, directory);
                if (Include(key + "/data") || String.Equals(key.Replace('\\', '/')+"/",SwitchMap.Prefix,StringComparison.OrdinalIgnoreCase))
                    Directory.CreateDirectory(Inside(stage, key));
            }
            var small = new List<KeyValuePair<string,string>>();
            foreach (string source in Files.Sources(root))
            {
                token.ThrowIfCancellationRequested();
                string relative = Files.Relative(root, source);
                if (!Include(relative)) continue;
                string target = Path.Combine(stage, relative);
                if (BuildLedger.Current != null && new FileInfo(source).Length < 4194304)
                    small.Add(new KeyValuePair<string,string>(source, target));
                else
                {
                    CopyAsset(source, target, token);
                    if (batch != null) batch.UseWorker();
                }
            }
            if (small.Count > 0) BuildLedger.Current.CopySmall(small, batch == null ? null : new Func<string,string,byte[],string,bool>(batch.Stage));

            string config = Inside(root, "worldsmith-extension.xml");
            if (File.Exists(config))
                File.Copy(config, Path.Combine(stage, "worldsmith-extension.xml"));
        }

        static void Apply(string stage, string relative, byte[] bytes)
        {
            if (!Include(relative))
                return;
            string target = Inside(stage, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            if (File.Exists(target))
                File.SetAttributes(target, FileAttributes.Normal);
            if (bytes == null)
                File.Delete(target);
            else
                File.WriteAllBytes(target, bytes);
        }

        internal static void Freeze(MapProject map, IDictionary<string, byte[]> drafts, string stage, string game,
            List<Dependency> dependencies, Action<string> log, CancellationToken token, bool deferLegacy = false, PlayBatch batch = null)
        {
            if (!File.Exists(Inside(map.Images, "level_settings.xml")))
                throw new IOException("No complete map in " + map.Images + ". Build the provider first.");
            string baseline = Files.SourceFingerprint(map.Images, token);
            Copy(map.Images, stage, token, batch);
            Resolve(map, stage, game, dependencies, log, token, deferLegacy);
            if (map.Provider && Directory.Exists(map.Root) && !Equal(map.Root, Path.GetDirectoryName(map.Manifest)))
            {
                string overlay = Files.SourceFingerprint(map.Root, token);
                foreach (string file in Files.Sources(map.Root))
                {
                    token.ThrowIfCancellationRequested();
                    Apply(stage, Files.Relative(map.Root, file), File.ReadAllBytes(file));
                }

                if (overlay != Files.SourceFingerprint(map.Root, token))
                    throw new IOException("Overlay changed during preparation. Try again.");
            }

            if (baseline != Files.SourceFingerprint(map.Images, token))
                throw new IOException("Map changed during preparation. Try again.");
            foreach (var pair in drafts)
            {
                token.ThrowIfCancellationRequested();
                string root = pair.Key.StartsWith(map.Images + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? map.Images : map.Root;
                Apply(stage, Files.Relative(root, pair.Key), pair.Value);
            }

            var sources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in Files.Sources(stage))
                if (new[]
                {
                    ".png",
                    ".bmp",
                    ".wav",
                    ".mp3"
                }.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase) && !sources.Add(Path.ChangeExtension(file, ".xnb")))
                    throw new BuildIssue(Files.Relative(stage, file), 0, "More than one source builds the same XNB.");
        }
    }
}
