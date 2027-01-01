using System;
using System.IO;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;

namespace WorldsmithExtension.Studio
{
    // a plain atlas needs no scene compiler. feed each checked snapshot stream straight to the PNG encoder
    internal sealed class PlayBatch
    {
        readonly string source, content;
        readonly bool pack;
        sealed class ImageSource
        {
            public string Original, Target, Hash;
        }

        readonly ConcurrentBag<ImageSource> omitted = new ConcurrentBag<ImageSource>();
        volatile bool unsupported;
        int textures, reused;
        internal PlayInputs Previous;

        PlayBatch(string source, string content, bool pack)
        {
            this.source = source;
            this.content = content;
            this.pack = pack;
        }

        internal static bool CanPrepare(MapProject map, CancellationToken token)
        {
            if (map.Provider || !PlayLayout.Candidate(map.Images) ||
                File.Exists(BuildInputs.Inside(map.Images, BuildMods.FileName))) return false;
            long total = 0, decoded = 0;
            int count = 0;
            foreach (string file in Files.Sources(map.Images))
            {
                token.ThrowIfCancellationRequested();
                long size = new FileInfo(file).Length;
                if (size >= 4194304 || ++count > 4096 || (total += size) > 67108864 || !Supported(file)) return false;
                if (!file.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;
                if (Path.GetFileName(file).Equals("visual_level.png", StringComparison.OrdinalIgnoreCase)) continue;
                using (var stream = File.OpenRead(file))
                {
                    int w, h;
                    if (!PlayPng.Dimensions(stream, out w, out h) || (decoded += w * (long)h * 4) > 448L * 1024 * 1024)
                        return false;
                }
            }
            return count != 0;
        }

        internal static bool Bounded(BuildSnapshot snapshot, bool stock)
        {
            long staged = 0, read = 0;
            foreach (var dep in snapshot.Dependencies)
            {
                if (!dep.FromGame || !dep.Relative.Replace('\\','/').StartsWith("audio/", StringComparison.OrdinalIgnoreCase)) return false;
                long size = new FileInfo(dep.Origin).Length;
                if ((read += size) > 2 * StudioCache.GiB) return false;
                if ((!stock || !PlayStage.Eligible(dep)) && (staged += size) > 67108864) return false;
            }
            return true;
        }

        static bool Supported(string file)
        {
            switch (Path.GetExtension(file).ToLowerInvariant())
            {
                case ".wav": case ".mp3": case ".bmp": case ".xnb": case ".dll": case ".jkmod":
                    return false;
            }
            return true;
        }

        internal static PlayBatch Start(string root, string source, string content, string game, BuildSnapshot snapshot, Action<string> log)
        {
            if (!PlayLayout.Candidate(root) || !File.Exists(Path.Combine(root, "level.png")) ||
                snapshot.Dependencies.Any(d => !d.FromGame || !d.Relative.Replace('\\','/').StartsWith("audio/", StringComparison.OrdinalIgnoreCase)))
                return null;
            if (Files.Sources(root).Any(file => !Supported(file))) return null;
            // other versions still get ordinary Texture2D payloads
            string runtime = String.IsNullOrEmpty(game) ? null : Path.Combine(Path.GetDirectoryName(game), "MonoGame.Framework.dll");
            bool pack = File.Exists(runtime) && Files.Hash(runtime) == "95F10EEF03DBE6C0F318FDB8930A1CBFCB8E7F5A8AF4C6146DBD5C873B0359A7";
            Files.PrepareOutput(root, content);
            Directory.CreateDirectory(content);
            foreach (var directory in Files.SourceDirectories(root))
            {
                string key = Files.Relative(root, directory);
                if (BuildInputs.Include(key + "/data"))
                    Directory.CreateDirectory(BuildInputs.Inside(content, key));
            }
            log("Preparing atlas and textures during snapshot");
            return new PlayBatch(source, content, pack);
        }

        internal void UseWorker() { unsupported = true; }

        internal bool Stage(string original, string path, byte[] bytes, string digest)
        {
            if (unsupported) return false;
            string key = Files.Relative(source, path);
            string output = Path.Combine(content, key);
            switch (key.ToLowerInvariant())
            {
                case "level.png": case "visual_level.png": case "mapping_settings.xml": return false;
            }
            switch (Path.GetExtension(key).ToLowerInvariant())
            {
                case ".wav": case ".mp3": case ".bmp": case ".xnb": case ".dll": case ".jkmod":
                    unsupported = true;
                    return false;
                case ".png":
                    byte[] cached = Previous == null ? null : Previous.Texture(key, digest);
                    if (cached != null && cached.Length >= 10 && (pack || (cached[5] & 0xc0) == 0))
                    {
                        Write(Path.ChangeExtension(output, ".xnb"), cached);
                        Interlocked.Increment(ref reused);
                    }
                    else
                    {
                        using (var input = new MemoryStream(bytes, false))
                            if (!PlayPng.Write(input, Path.ChangeExtension(output, ".xnb"), pack ? key : null))
                            {
                                unsupported = true;
                                return false;
                            }
                        Interlocked.Increment(ref textures);
                    }
                    // grid validation reads prop and scrolling PNGs. screen layers only need one file per stem
                    if (key.StartsWith(@"props\textures\", StringComparison.OrdinalIgnoreCase) ||
                        key.StartsWith(@"screens\scrolling\textures\", StringComparison.OrdinalIgnoreCase))
                        Write(output, bytes);
                    omitted.Add(new ImageSource { Original = original, Target = path, Hash = digest });
                    return true;
            }
            Write(output, bytes);
            return false;
        }

        static void Write(string path, byte[] bytes)
        {
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                file.Write(bytes, 0, bytes.Length);
        }

        internal bool Complete(Action<string> log, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!unsupported && PlayLayout.Candidate(source))
            {
                var layout = Layout.Read(source, Collision.SourceScreens(source));
                string atlas = Path.Combine(content, "level.xnb");
                Collision.PixelXnb(Path.Combine(source, "level.png"), atlas, layout);
                layout.SaveMetadata(content);
                if (PlayLayout.Validated(content))
                {
                    foreach (string required in new[] { "level_settings.xml", "gui/location_settings.xml", "gui/earthquake_settings.xml",
                        "props/textures/prop_settings.xml", "particles/weather.xml" })
                        if (!File.Exists(Path.Combine(content, required))) throw new InvalidDataException("Missing required map file: " + required);
                    Files.MapDirectories(content);
                    log("Compiled " + textures + " PNG textures during snapshot · " + reused + " verified textures reused" + (pack ? " · packed screen layers" : ""));
                    return true;
                }
            }

            log("Preparing with the full compiler");
            // discard only our partial output. the worker starts in a fresh directory
            foreach (var file in Files.Sources(content)) File.Delete(file);
            foreach (var folder in Files.SourceDirectories(content).Reverse()) Directory.Delete(folder, false);
            Directory.Delete(content, false);
            foreach (var image in omitted)
            {
                token.ThrowIfCancellationRequested();
                Files.RequirePhysicalPath(image.Original);
                BuildInputs.CopyAsset(image.Original, image.Target, token);
                if (Files.Hash(image.Target) != image.Hash)
                    throw new IOException("Changed during preparation · " + image.Original);
            }
            return false;
        }
    }
}
