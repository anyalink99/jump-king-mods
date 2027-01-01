using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class BuildSnapshot
    {
        internal string TextureRevision()
        {
            return Fingerprint(files.Where(p => p.Key == "format" || p.Key.StartsWith("game/", StringComparison.Ordinal) ||
                p.Key.StartsWith("studio/", StringComparison.Ordinal) || p.Key.StartsWith("compiler/", StringComparison.Ordinal)));
        }

        // the compact copy omits most PNGs. keep their original hashes even after saving a draft
        internal void SaveInputs(string working, string key, string contentHash)
        {
            if (Drafts.Length != 0 || !File.Exists(Path.Combine(working, "atlas-play"))) return;
            var compiled = BuildLedger.Current.CachedOutputs(Path.Combine(working, "content"));
            var rows = new List<string> { "atlas-2", key, contentHash, TextureRevision() };
            foreach (var item in files)
            {
                if (!item.Key.StartsWith("source/", StringComparison.Ordinal) || item.Value.Length != 64) continue;
                string path = item.Key.Substring(7);
                if (Path.IsPathRooted(path)) continue;
                string hash;
                compiled.TryGetValue(Path.Combine(working, "content", Path.ChangeExtension(path, ".xnb")), out hash);
                rows.Add(item.Value + "|" + hash + "|" + path);
            }
            string text = String.Join("\n", rows);
            if (text.Length > 2000000) return;
            File.WriteAllText(Path.Combine(working, "play-inputs"), BuildLedger.Digest(Encoding.UTF8.GetBytes(text)) + "\n" + text);
        }

        internal PlayXml SavedChanges(PlayInputs prior, MapProject map, IDictionary<string,byte[]> drafts,
            bool stock, CancellationToken token)
        {
            if (prior == null || map.Provider) return null;
            var original = new SortedDictionary<string,string>(files, StringComparer.Ordinal);
            var changed = drafts.Where(pair => files.ContainsKey("draft/" + pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
            long total = 0;
            bool diskChanged = false;
            foreach (var pair in prior.Sources)
            {
                string name = "source/" + pair.Key, current;
                if (!files.TryGetValue(name, out current)) return null;
                if (current == pair.Value) continue;
                token.ThrowIfCancellationRequested();
                diskChanged = true;
                original[name] = pair.Value;
                // paths always come from this project's physical walk, never an arbitrary cache entry
                string path = BuildInputs.Inside(map.Images, pair.Key);
                if (changed.ContainsKey(path)) continue;
                var input = new FileInfo(path);
                if (changed.Count >= 12 || !input.Exists || (total += input.Length) > 16 * 1024 * 1024) return null;
                byte[] bytes = File.ReadAllBytes(path);
                if (BuildLedger.Digest(bytes) != current) throw new IOException("Asset changed during Play preparation: " + pair.Key);
                changed.Add(path, bytes);
            }
            if (!diskChanged) return null;
            var patch = PlayXml.Select(map, changed);
            if (patch == null || patch.Paths.Count != changed.Count) return null;
            foreach (var path in drafts.Keys) original.Remove("draft/" + path);
            // the rest of the map, game, tools, layout and dependencies must still match exactly
            return PlayStage.Key(Fingerprint(original), true, stock) == prior.Key ? patch : null;
        }
    }

    internal sealed class PlayInputs
    {
        internal readonly Dictionary<string,string> Sources = new Dictionary<string,string>(StringComparer.Ordinal);
        readonly Dictionary<string,string> outputs = new Dictionary<string,string>(StringComparer.Ordinal);
        internal string Key, Folder, TextureRevision;

        internal static PlayInputs Read(string folder)
        {
            if (folder == null) return null;
            try
            {
                string path = BuildInputs.Inside(folder, "play/play-inputs");
                if (!File.Exists(path) || new FileInfo(path).Length > 6000100) return null;
                string text = File.ReadAllText(path);
                if (text.Length < 200 || text[64] != '\n' || BuildLedger.Digest(Encoding.UTF8.GetBytes(text.Substring(65))) != text.Substring(0, 64))
                    return null;
                string[] lines = text.Split('\n');
                if (lines.Length < 6 || lines[1] != "atlas-2" || lines[2].Length != 64 || lines[4].Length != 64 ||
                    lines[3] != File.ReadAllText(BuildInputs.Inside(folder, "accepted.txt"))) return null;
                var result = new PlayInputs { Key = lines[2], Folder = folder, TextureRevision = lines[4] };
                foreach (string row in lines.Skip(5))
                {
                    var parts = row.Split('|');
                    if (parts.Length != 3 || parts[0].Length != 64 || result.Sources.ContainsKey(parts[2])) return null;
                    result.Sources.Add(parts[2], parts[0]);
                    if (parts[1].Length == 64) result.outputs.Add(parts[2], parts[1]);
                }
                return result;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        internal byte[] Texture(string path, string digest)
        {
            string input, expected;
            if (!Sources.TryGetValue(path, out input) || input != digest || !outputs.TryGetValue(path, out expected)) return null;
            try
            {
                string asset = BuildInputs.Inside(Folder, "play/content/" + Path.ChangeExtension(path, ".xnb"));
                if (!File.Exists(asset) || new FileInfo(asset).Length > 4 * 1024 * 1024) return null;
                byte[] bytes = File.ReadAllBytes(asset);
                return BuildLedger.Digest(bytes) == expected ? bytes : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
    }
}
