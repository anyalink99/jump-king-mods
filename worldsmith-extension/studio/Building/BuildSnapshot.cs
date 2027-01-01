using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class BuildSnapshot
    {
        readonly SortedDictionary<string,string> files = new SortedDictionary<string,string>(StringComparer.Ordinal);
        internal readonly List<BuildInputs.Dependency> Dependencies = new List<BuildInputs.Dependency>();
        internal string Key;
        internal bool Deferred { get { return Key == null; } }
        internal string[] Drafts;
        internal readonly List<string> Excluded = new List<string>();

        void Add(string group, string path)
        {
            Files.RequirePhysicalPath(path);
            files[group + "/" + Path.GetFullPath(path)] = File.Exists(path) ? Files.Hash(path) : "-";
        }

        void Source(string group, string path, CancellationToken token)
        {
            Files.RequirePhysicalPath(path);
            foreach (string folder in Files.SourceDirectories(path))
            {
                token.ThrowIfCancellationRequested();
                string relative = Files.Relative(path, folder);
                if (BuildInputs.Include(relative + "/data")) files[group + "/" + relative] = "directory";
                else Excluded.Add(relative + "/");
            }
            string prefix = Path.GetFullPath(path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var sources = new List<KeyValuePair<string,string>>();
            foreach (var file in Files.Sources(path))
            {
                token.ThrowIfCancellationRequested();
                // the physical walk already returns full names. avoid resolving both paths twice per asset
                string key = file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? file.Substring(prefix.Length) : Files.Relative(path, file);
                if (BuildInputs.Include(key)) sources.Add(new KeyValuePair<string,string>(file, group + "/" + key));
                else Excluded.Add(key);
            }
            if (BuildLedger.Current != null && BuildLedger.Current.Hits == 0) BuildLedger.Current.Prefetch(sources.Select(p => p.Key));
            foreach (var item in sources)
            {
                token.ThrowIfCancellationRequested();
                files[item.Value] = Files.Hash(item.Key);
            }
            foreach (string item in Directory.EnumerateDirectories(path).Where(p => Files.IgnoredDirectory(Path.GetFileName(p))))
                Excluded.Add(Path.GetFileName(item) + "/");
            if (File.Exists(Path.Combine(path, "level.png")) && File.Exists(Path.Combine(path, "visual_level.png")))
                files[group + "/@collision"] = Layout.CollisionSource(path);
            Add(group, BuildInputs.Inside(path, "worldsmith-extension.xml"));
            Add(group, BuildInputs.Inside(path, BuildMods.FileName));
        }

        void Tools(string bundle, string worker, string game, string steam)
        {
            Add("compiler", worker);
            Add("studio", typeof(BuildSnapshot).Assembly.Location);
            foreach (string key in new[] { "worldsmith-path.txt", "game-path.txt", "WorldsmithExtension.Core.dll", "WorldsmithExtension.Classic.dll",
                "WorldsmithExtension.Worker.exe.config", "mapping/SceneCacheCompiler.exe", "mapping/MegaMappingApi.dll" })
                Add("compiler", Path.Combine(bundle, key));
            string remembered = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WorldsmithExtension", "host.txt");
            var roots = new List<string> { bundle };
            foreach (var config in new[] { Path.Combine(bundle, "worldsmith-path.txt"), remembered })
                if (File.Exists(config))
                {
                    Add("location", config);
                    string path = File.ReadAllText(config).Trim();
                    if (Path.IsPathRooted(path)) roots.Add(path);
                }
            roots.AddRange(SteamInstallations.Libraries(steam).Select(p => Path.Combine(p, "steamapps", "common", "Jump King Workshop")));
            foreach (var path in roots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string exe = Path.Combine(path, "JKWorldsmith.exe");
                if (!File.Exists(exe)) continue;
                Add("compiler", exe);
                Add("compiler", Path.Combine(path, "Steamworks.NET.dll"));
                Add("compiler", Path.Combine(path, "steam_api64.dll"));
                foreach (string pipeline in Directory.EnumerateFiles(path, "*Pipeline*.dll")) Add("compiler", pipeline);
            }
            if (!String.IsNullOrEmpty(game))
            {
                Add("game", Path.Combine(Path.GetDirectoryName(game), "JumpKing.exe"));
                Add("game", Path.Combine(Path.GetDirectoryName(game), "MonoGame.Framework.dll"));
            }
        }

        internal static BuildSnapshot Capture(MapProject map, IDictionary<string, byte[]> drafts, string worker, string game,
            string steam, Action<string> log, CancellationToken token, bool deferDependencyHashes = false, bool deferLegacy = false)
        {
            var entry = new BuildSnapshot();
            entry.files["format"] = "studio-test-v3";
            entry.files["map"] = map.Images + "|" + map.Root + "|" + map.Count;
            entry.Source("source", map.Images, token);
            if (map.Provider)
            {
                entry.Add("manifest", map.Manifest);
                if (Directory.Exists(map.Root) && !String.Equals(map.Root, Path.GetDirectoryName(map.Manifest), StringComparison.OrdinalIgnoreCase))
                    entry.Source("overlay", map.Root, token);
            }
            if (deferDependencyHashes) log("Checking compiler and game files");
            entry.Tools(Path.GetDirectoryName(worker), worker, game, steam);
            string receipt = BuildInputs.Inside(map.Images, ".worldsmith-extension/assets.json");
            entry.Add("receipt", receipt);
            var parent = Directory.GetParent(map.Images);
            if (!File.Exists(receipt) && parent != null && Path.GetFileName(map.Images).Equals("EDITABLE_SOURCE", StringComparison.OrdinalIgnoreCase))
                entry.Add("release", Path.Combine(parent.FullName, "REPORTS", "release.json"));
            if (deferDependencyHashes) log("Resolving compiled dependencies");
            BuildInputs.Resolve(map, map.Images, game, entry.Dependencies, log, token, deferDependencyHashes && deferLegacy);
            foreach (var dep in entry.Dependencies)
            {
                token.ThrowIfCancellationRequested();
                if (dep.LegacyFile != null) continue;
                if (!deferDependencyHashes && !String.Equals(Files.Hash(dep.Origin), dep.Hash, StringComparison.OrdinalIgnoreCase))
                    throw new BuildIssue(dep.Relative, 0, "Compiled resource changed since export. Restore it or regenerate the project.");
                entry.files["dependency/" + dep.Relative] = dep.Origin + " " + dep.Hash;
            }
            var included = new List<string>();
            foreach (var pair in drafts)
            {
                token.ThrowIfCancellationRequested();
                string root = pair.Key.StartsWith(map.Images + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? map.Images : map.Root;
                string relative = Files.Relative(root, pair.Key).Replace('\\', '/');
                if (!BuildInputs.Include(relative) && !String.Equals(relative, BuildMods.FileName, StringComparison.OrdinalIgnoreCase))
                {
                    entry.Excluded.Add(relative);
                    continue;
                }
                entry.files["draft/" + pair.Key] = pair.Value == null ? "-" : BuildLedger.Digest(pair.Value);
                included.Add(relative + (pair.Value == null ? " (remove)" : ""));
            }
            entry.Drafts = included.OrderBy(p => p).ToArray();
            if (!entry.Dependencies.Any(d => d.LegacyFile != null)) entry.Key = entry.WithoutDrafts(null);
            return entry;
        }

        // only a first build has no key to look up. hash both sides of the old export while the worker builds the art
        internal void FinishLegacy(IEnumerable<BuildInputs.Dependency> frozen, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!Deferred) return;
            var staged = frozen.ToDictionary(d => d.Relative, StringComparer.OrdinalIgnoreCase);
            if (staged.Count != Dependencies.Count) throw new IOException("Audio dependencies changed during preparation.");
            var paths = new BuildInputs.DependencyPaths();
            foreach (var dep in Dependencies)
            {
                BuildInputs.Dependency item;
                if (dep.LegacyFile == null || !staged.TryGetValue(dep.Relative, out item) ||
                    item.Origin != dep.Origin || item.LegacyFile != dep.LegacyFile)
                    throw new BuildIssue(dep.Relative, 0, "Audio dependency changed during preparation.");
                paths.Check(dep.LegacyFile);
                paths.Check(dep.Origin);
            }
            if (BuildLedger.Current != null)
                BuildLedger.Current.Prefetch(Dependencies.SelectMany(d => new[] { d.LegacyFile, d.Origin }));
            foreach (var dep in Dependencies)
            {
                token.ThrowIfCancellationRequested();
                string hash = Files.Hash(dep.LegacyFile);
                if (!String.Equals(hash, Files.Hash(dep.Origin), StringComparison.OrdinalIgnoreCase))
                    throw new BuildIssue(dep.Relative, 0, "Compiled resource changed since export. Restore it or regenerate the project.");
                staged[dep.Relative].Hash = dep.Hash = hash;
                files["dependency/" + dep.Relative] = dep.Origin + " " + hash;
            }
            paths.Verify();
            Key = WithoutDrafts(null);
        }

        internal string WithoutDrafts(ISet<string> paths)
        {
            if (Dependencies.Any(d => d.Hash == null)) throw new IOException("Unverified audio dependencies.");
            var included = files.Where(p => paths == null || !p.Key.StartsWith("draft/", StringComparison.Ordinal) ||
                !paths.Contains(p.Key.Substring(6)));
            return Fingerprint(included);
        }

        static string Fingerprint(IEnumerable<KeyValuePair<string,string>> included)
        {
            return BuildLedger.Digest(Encoding.UTF8.GetBytes(String.Join("\n", included.Select(p => p.Key.Length + ":" + p.Key + "=" + p.Value))));
        }

        internal void Verify(BuildSnapshot other)
        {
            if (Deferred || other.Deferred) throw new IOException("Unverified build inputs.");
            if (Key == other.Key) return;
            foreach (string key in files.Keys.Union(other.files.Keys))
            {
                string left, right;
                if (!files.TryGetValue(key, out left) || !other.files.TryGetValue(key, out right) || left != right)
                {
                    string path = key.Substring(key.IndexOf('/') + 1);
                    if (Path.IsPathRooted(path)) throw new IOException("Input changed during preparation · " + path);
                    throw new BuildIssue(path, 0, "Changed during preparation. Run the check again.");
                }
            }
            throw new IOException("Inputs changed during preparation.");
        }
    }
}
