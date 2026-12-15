using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Xml;

namespace WorldsmithExtension.Studio
{
    // reserve the uncompressed build, even when a previous generation could supply hard links
    internal sealed class BuildEstimate
    {
        const long MiB = 1024L * 1024;
        readonly Dictionary<string, Asset> current = new Dictionary<string, Asset>(StringComparer.OrdinalIgnoreCase);
        readonly CancellationToken token;
        long source, peak, metadata, soundScratch;

        sealed class Asset
        {
            internal string File;
            internal byte[] Draft;
            internal long Size;
            internal Stream Open()
            {
                if (Draft != null) return new MemoryStream(Draft, false);
                return new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
            }
        }

        BuildEstimate(CancellationToken token) { this.token = token; }

        internal static IDisposable Update(long size)
        {
            return StudioBudget.Acquire(Storage.Home, size, CancellationToken.None);
        }

        // the classic editor asks the bundled Studio for a lease before starting its private worker
        internal static IDisposable Classic(string root, string category)
        {
            long required;
            if (category == "Mod")
            {
                required = 64 * MiB;
                foreach (var file in Files.Sources(root))
                    required = checked(required + 2 * Disk(new FileInfo(file).Length) + 16384);
            }
            else required = Bytes(new MapProject { Root = root, Images = root }, new Dictionary<string, byte[]>(),
                new BuildSnapshot(), false, false, false, CancellationToken.None);
            return StudioBudget.Acquire(Storage.Home, required, CancellationToken.None);
        }

        static long Disk(long bytes) { return checked((bytes + 4095) & ~4095L); }

        void Stage(string key, string path, byte[] draft)
        {
            token.ThrowIfCancellationRequested();
            key = key.Replace('\\', '/');
            if (!BuildInputs.Include(key)) return;
            Asset old;
            if (current.TryGetValue(key, out old)) source -= Disk(old.Size);
            if (path == null && draft == null) { current.Remove(key); return; }
            long size = path == null ? draft.LongLength : new FileInfo(path).Length;
            current[key] = new Asset { File = path, Draft = draft, Size = size };
            source = checked(source + Disk(size));
            peak = Math.Max(peak, source);
            // indices for input/output hashes, worker receipts and pipeline metadata
            metadata = checked(metadata + 16384);
        }

        void Tree(string root)
        {
            foreach (string dir in Files.SourceDirectories(root))
            {
                token.ThrowIfCancellationRequested();
                metadata = checked(metadata + 8192);
            }
            foreach (string file in Files.Sources(root))
                Stage(Files.Relative(root, file), file, null);
        }

        internal static long Bytes(MapProject map, IDictionary<string,byte[]> drafts, BuildSnapshot snapshot,
            bool play, bool stock, bool compact, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var build = new BuildEstimate(token);
            build.Tree(map.Images);
            string config = BuildInputs.Inside(map.Images, "worldsmith-extension.xml");
            if (File.Exists(config)) build.Stage("worldsmith-extension.xml", config, null);
            if (map.Provider && Directory.Exists(map.Root) &&
                !String.Equals(map.Root, Path.GetDirectoryName(map.Manifest), StringComparison.OrdinalIgnoreCase))
                build.Tree(map.Root);
            foreach (var draft in drafts)
            {
                string root = draft.Key.StartsWith(map.Images + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    ? map.Images : map.Root;
                build.Stage(Files.Relative(root, draft.Key), null, draft.Value);
            }

            checked
            {
                long payload = 0;
                foreach (var pair in build.current)
                {
                    token.ThrowIfCancellationRequested();
                    payload += build.Output(pair.Key, pair.Value, play);
                }
                foreach (var asset in snapshot.Dependencies)
                {
                    token.ThrowIfCancellationRequested();
                    build.metadata += 16384;
                    if (play && stock && PlayStage.Eligible(asset)) continue;
                    Files.RequirePhysicalPath(asset.Origin);
                    payload += Disk(new FileInfo(asset.Origin).Length);
                }

                // a strip or legacy map can produce a padded 64 by 64 collision atlas
                bool plain = compact && play && !map.Provider && drafts.Count == 0 && PlayLayout.Candidate(map.Images);
                if (!plain && (build.current.ContainsKey("level.png") || build.current.ContainsKey("visual_level.png") ||
                    build.current.ContainsKey("level+.png"))) payload += Disk(64L * 64 * 60 * 45 * 4 + 128);
                // setup files, atomic receipt replacements, live module and handoff
                long reserve = (play ? 16 : 8) * MiB;
                return reserve + build.metadata + Math.Max(build.peak, build.source + payload + build.soundScratch);
            }
        }

        long Output(string key, Asset file, bool play)
        {
            checked
            {
                long copy = Disk(file.Size);
                switch (Path.GetExtension(key).ToLowerInvariant())
                {
                    case ".bmp":
                    case ".png":
                        // the full worker keeps the source image too. a compact build can fall back to it
                        using (var stream = file.Open())
                            return copy + Disk(Texture(key, stream) + 128) + 8192;
                    case ".wav":
                    case ".mp3":
                        using (var stream = file.Open())
                        {
                            long pcm = Sound(key, stream);
                            // native sound compilation is serial. one decoder job can use scratch at a time
                            soundScratch = Math.Max(soundScratch, copy + 3 * Disk(pcm) + MiB);
                            return copy + Disk(pcm + 65536);
                        }
                    case ".xml":
                        // these files can be backed up and reserialized with indentation
                        switch (key.ToLowerInvariant())
                        {
                            case "mapping_settings.xml":
                            case MegaMappingExpansion.MappingFiles.Transitions:
                            case "level_settings.xml":
                                return copy * (play ? 8 : 6) + Indentation(file);
                        }
                        break;
                }
                return copy;
            }
        }

        long Indentation(Asset file)
        {
            long extra = 0;
            try
            {
                using (var stream = file.Open())
                using (var xml = XmlReader.Create(stream, new XmlReaderSettings
                    { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                {
                    while (xml.Read())
                    {
                        token.ThrowIfCancellationRequested();
                        // compact nested XML can grow quadratically when saved with indentation
                        extra = checked(extra + 4L * (xml.Depth + 1));
                    }
                }
            }
            catch (XmlException) { return 0; } // the compiler reports the line and won't save invalid XML
            return Disk(extra);
        }

        static InvalidDataException Unknown(string key)
        {
            return new InvalidDataException("Can't reserve workspace for " + key +
                ". Check the file format. Use PNG or BMP for images and PCM WAV or MP3 for audio.");
        }

        static long Texture(string key, Stream stream)
        {
            byte[] b = new byte[26];
            if (stream.Read(b, 0, b.Length) != b.Length) throw Unknown(key);
            int w, h;
            if (BitConverter.ToUInt32(b, 0) == 0x474e5089 && BitConverter.ToUInt32(b, 4) == 0x0a1a0a0d &&
                BitConverter.ToUInt32(b, 8) == 0x0d000000 && BitConverter.ToUInt32(b, 12) == 0x52444849)
            {
                w = System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(b, 16));
                h = System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(b, 20));
            }
            else if (b[0] == 'B' && b[1] == 'M')
            {
                uint header = BitConverter.ToUInt32(b, 14);
                if (header != 12 && header < 40) throw Unknown(key);
                w = header == 12 ? BitConverter.ToUInt16(b, 18) : BitConverter.ToInt32(b, 18);
                h = header == 12 ? BitConverter.ToUInt16(b, 20) : BitConverter.ToInt32(b, 22);
                if (h < 0 && h != Int32.MinValue) h = -h;
            }
            else throw Unknown(key);
            if (w <= 0 || h <= 0 || (long)w * h > Int32.MaxValue / 4) throw Unknown(key);
            return 4L * w * h;
        }

        long Sound(string key, Stream stream)
        {
            using (var reader = new BinaryReader(stream))
            {
                if (stream.Length < 12) throw Unknown(key);
                if (key.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)) return Mp3(key, reader);
                if (reader.ReadUInt32() != 0x46464952) throw Unknown(key);
                reader.ReadUInt32();
                if (reader.ReadUInt32() != 0x45564157) throw Unknown(key);
                while (stream.Position + 8 <= stream.Length)
                {
                    token.ThrowIfCancellationRequested();
                    uint name = reader.ReadUInt32(), length = reader.ReadUInt32();
                    if (stream.Position + length > stream.Length) throw Unknown(key);
                    if (name != 0x20746d66) { stream.Position += (long)length + (length & 1); continue; }
                    if (length < 16) throw Unknown(key);
                    int format = reader.ReadUInt16(), channels = reader.ReadUInt16();
                    uint rate = reader.ReadUInt32(), speed = reader.ReadUInt32();
                    int align = reader.ReadUInt16(), bits = reader.ReadUInt16();
                    if (format == 65534 && length >= 40)
                    {
                        stream.Position += 8;
                        format = reader.ReadUInt16();
                    }
                    if ((format != 1 && format != 3) || channels < 1 || channels > 2 ||
                        (bits != 8 && bits != 16 && bits != 24 && bits != 32) || align != channels * bits / 8 ||
                        rate < 8000 || rate > 192000 || speed != rate * align)
                        throw Unknown(key);
                    return checked(stream.Length * Math.Max(1, 16 / bits));
                }
                throw Unknown(key);
            }
        }

        static readonly int[] Rates = { 44100, 48000, 32000 };
        static readonly int[] Mpeg1 = { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320 };
        static readonly int[] Mpeg2 = { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160 };

        long Mp3(string key, BinaryReader reader)
        {
            // VBR tracks can expand far beyond the size suggested by the first frame
            Stream stream = reader.BaseStream;
            byte[] tag = reader.ReadBytes(10);
            long start = 0, pcm = 0;
            if (tag[0] == 'I' && tag[1] == 'D' && tag[2] == '3')
            {
                for (int i = 6; i < 10; i++)
                {
                    if (tag[i] > 127) throw Unknown(key);
                    start = start * 128 + tag[i];
                }
                start += 10 + (tag[3] == 4 && (tag[5] & 16) != 0 ? 10 : 0);
            }
            while (start + 4 <= stream.Length)
            {
                token.ThrowIfCancellationRequested();
                stream.Position = start;
                uint header = reader.ReadUInt32();
                if (stream.Length - start == 128 && (header & 0xffffff) == 0x474154) { start += 128; break; }
                int version = (int)(header >> 11) & 3, rate = (int)(header >> 18) & 3, bitrate = (int)(header >> 20) & 15;
                if ((header & 0xe6ff) != 0xe2ff || version == 1 || rate == 3 || bitrate == 0 || bitrate == 15)
                    throw Unknown(key);
                int hz = Rates[rate] / (version == 3 ? 1 : version == 2 ? 2 : 4);
                int kbps = (version == 3 ? Mpeg1 : Mpeg2)[bitrate];
                start += (version == 3 ? 144000 : 72000) * kbps / hz + (int)(header >> 17 & 1);
                pcm = checked(pcm + (version == 3 ? 1152 : 576) * 4);
            }
            if (start != stream.Length || pcm == 0) throw Unknown(key);
            return pcm;
        }
    }
}
