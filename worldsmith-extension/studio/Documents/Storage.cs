using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Web.Script.Serialization;

namespace WorldsmithExtension.Studio
{
    internal static class Storage
    {
        public static string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WorldsmithExtension", "Studio");
        public static string Hash(string path)
        {
            if (!File.Exists(path))
                return "-";
            using (var file = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(file));
        }

        static string Digest(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes));
        }

        public static void Checkpoints(IDictionary<string, Drawing> snapshots)
        {
            var guard = new Document(new Drawing(1, 1), null);
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var snapshot in snapshots)
            {
                guard.Watch(snapshot.Key);
                files.Add(snapshot.Key, Encode(snapshot.Value));
            }
            Save(guard, files, true);
        }

        static long Rounded(long size)
        {
            return checked((size + 65535) / 65536 * 65536);
        }

        // stage on the destination volume. keep the journal until every rename is done
        public static void Save(Document document, Dictionary<string, byte[]> files, bool recovery = false)
        {
            if (files.Count == 0)
                return;
            string id = Guid.NewGuid().ToString("N"), journal = Path.Combine(Home, "Pending", id);
            var rows = new List<string[]>();
            foreach (var pair in files)
            {
                string p = pair.Key, before;
                if (!document.Revisions.TryGetValue(p, out before) || before != Hash(p))
                    throw new IOException("The file changed outside this tab. Reopen it before saving.\n" + p);
                string after = Digest(pair.Value);
                if (before != after)
                    rows.Add(new[] { p, before, after, p + "." + id + ".tmp", p + "." + id + ".bak" });
            }

            if (rows.Count == 0)
                return;
            string manifest = new JavaScriptSerializer().Serialize(rows);
            // leave the same headroom as a build for settings, favorites and the recovery folders
            long bytes = Rounded(Encoding.UTF8.GetByteCount(manifest));
            string home = Path.GetFullPath(Home).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            foreach (var row in rows)
            {
                // the new temp becomes the user's file and the old original becomes our backup.
                // old checkpoints inside Studio are already in the measured total
                long stage = files[row[0]].LongLength;
                if (row[1] != "-" && !Path.GetFullPath(row[0]).StartsWith(home, StringComparison.OrdinalIgnoreCase))
                    stage = Math.Max(stage, new FileInfo(row[0]).Length);
                bytes = checked(bytes + Rounded(stage));
            }
            using (StudioBudget.Acquire(Home, bytes, System.Threading.CancellationToken.None, recovery))
                Commit(document, files, rows, journal, manifest);
        }

        static void Commit(Document document, Dictionary<string, byte[]> files, List<string[]> rows, string journal, string manifest)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(journal));
            using (var gate = new System.Threading.Mutex(false, @"Local\WorldsmithStudioSave"))
            {
                try
                {
                    if (!gate.WaitOne(0))
                        throw new IOException("Another save is finishing. Retry in a moment.");
                }
                catch (System.Threading.AbandonedMutexException)
                {
                }

                try
                {
                    File.WriteAllText(journal, manifest);
                    foreach (var row in rows)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(row[0]));
                        using (var output = new FileStream(row[3], FileMode.CreateNew, FileAccess.Write))
                        {
                            var bytes = files[row[0]];
                            output.Write(bytes, 0, bytes.Length);
                            output.Flush(true);
                        }
                    }

                    foreach (var row in rows)
                    {
                        if (Hash(row[0]) != row[1])
                            throw new IOException("Concurrent change to " + row[0]);
                        if (row[1] == "-")
                            File.Move(row[3], row[0]);
                        else
                            File.Replace(row[3], row[0], row[4]);
                    }

                    File.Delete(journal);
                    foreach (var row in rows)
                        document.Revisions[row[0]] = row[2];
                }
                catch
                {
                    Rollback(journal, rows);
                    throw;
                }
                finally
                {
                    gate.ReleaseMutex();
                }
            }

            foreach (var row in rows)
                try
                {
                    File.Delete(row[4]);
                }
                catch (IOException)
                {
                }
        }

        static void Rollback(string journal, IEnumerable<string[]> rows)
        {
            foreach (var r in rows.Reverse())
            {
                if (File.Exists(r[4]))
                {
                    if (Hash(r[0]) != r[2] || Hash(r[4]) != r[1])
                        throw new IOException("Keep both versions and inspect " + journal);
                    File.Replace(r[4], r[0], null);
                }
                else if (r[1] == "-" && !File.Exists(r[3]) && Hash(r[0]) == r[2])
                    File.Delete(r[0]);
                File.Delete(r[3]);
            }

            File.Delete(journal);
        }

        public static void Recover()
        {
            string pending = Path.Combine(Home, "Pending");
            if (!Directory.Exists(pending))
                return;
            using (var gate = new System.Threading.Mutex(false, @"Local\WorldsmithStudioSave"))
            {
                try
                {
                    gate.WaitOne();
                }
                catch (System.Threading.AbandonedMutexException)
                {
                }

                try
                {
                    foreach (var file in Directory.GetFiles(pending))
                    {
                        var rows = new JavaScriptSerializer().Deserialize<string[][]>(File.ReadAllText(file));
                        Guid id;
                        if (!Guid.TryParseExact(Path.GetFileName(file), "N", out id) || rows.Any(r => r.Length != 5 || r[3] != r[0] + "." + id.ToString("N") + ".tmp" || r[4] != r[0] + "." + id.ToString("N") + ".bak"))
                            throw new IOException("Invalid save journal " + file);
                        Rollback(file, rows);
                    }
                }
                finally
                {
                    gate.ReleaseMutex();
                }
            }
        }

        public static BitmapSource Bitmap(int w, int h, int[] pixels)
        {
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
            b.Freeze();
            return b;
        }

        public static int[] Pixels(BitmapSource b)
        {
            Drawing.Check(b.PixelWidth, b.PixelHeight, 1);
            if (b.Format != PixelFormats.Bgra32)
                b = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
            var pixels = new int[b.PixelWidth * b.PixelHeight];
            b.CopyPixels(pixels, b.PixelWidth * 4, 0);
            return pixels;
        }

        public static byte[] Png(int w, int h, int[] pixels)
        {
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(Bitmap(w, h, pixels)));
            using (var buffer = new MemoryStream())
            {
                png.Save(buffer);
                return buffer.ToArray();
            }
        }

        public static Drawing Open(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".wss")
                return Decode(File.ReadAllBytes(path));
            if (ext == ".ase" || ext == ".aseprite")
                return Ase.Read(path);
            if (ext == ".gif")
                return Animation.Gif(path);
            using (var file = File.OpenRead(path))
            {
                var image = BitmapFrame.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var d = new Drawing(image.PixelWidth, image.PixelHeight);
                d.Layer.Cels[0] = Pixels(image);
                return d;
            }
        }

        public static byte[] Encode(Drawing d)
        {
            using (var buffer = new MemoryStream())
            {
                using (var writer = new BinaryWriter(new DeflateStream(buffer, CompressionMode.Compress, true)))
                {
                    writer.Write("Studio/3");
                    writer.Write(d.Indexed);
                    writer.Write(d.W);
                    writer.Write(d.H);
                    writer.Write(d.Grid);
                    writer.Write(d.Current);
                    writer.Write(d.Frame);
                    writer.Write(d.Count);
                    writer.Write(d.Layers.Count);
                    writer.Write(d.Recipe);
                    writer.Write(d.Seed);
                    for (int i = 0; i < d.Count; i++)
                    {
                        writer.Write(d.Times[i]);
                        writer.Write(d.Tags[i]);
                    }

                    writer.Write(d.Palette.Count);
                    foreach (int c in d.Palette)
                        writer.Write(c);
                    foreach (var layer in d.Layers)
                    {
                        writer.Write(layer.Name);
                        writer.Write(layer.Role);
                        writer.Write(layer.Mode);
                        writer.Write(layer.Group);
                        writer.Write(layer.Visible);
                        writer.Write(layer.AlphaLock);
                        writer.Write(layer.Locked);
                        writer.Write(layer.Opacity);
                        foreach (var style in layer.Styles)
                        {
                            writer.Write((short)style.X);
                            writer.Write((short)style.Y);
                            writer.Write((byte)(255 - style.Fade));
                        }

                        writer.Write(layer.Tiles != null);
                        if (layer.Tiles != null)
                            layer.Tiles.Save(writer);
                        writer.Write(layer.Mask != null);
                        if (layer.Mask != null)
                            foreach (bool bit in layer.Mask)
                                writer.Write(bit);
                        var ids = new Dictionary<int[], int>();
                        foreach (var pixels in layer.Cels)
                        {
                            int id;
                            if (ids.TryGetValue(pixels, out id))
                            {
                                writer.Write(id);
                                continue;
                            }

                            writer.Write(-1);
                            ids[pixels] = ids.Count;
                            var bytes = new byte[d.Size * 4];
                            Buffer.BlockCopy(pixels, 0, bytes, 0, bytes.Length);
                            writer.Write(bytes);
                        }
                    }

                    writer.Write(d.Texts.Count);
                    foreach (var pair in d.Texts)
                    {
                        writer.Write(pair.Key);
                        writer.Write(pair.Value);
                    }
                }

                return buffer.ToArray();
            }
        }

        static int Number(BinaryReader r, int min, int max)
        {
            int value = r.ReadInt32();
            if (value < min || value > max)
                throw new InvalidDataException("Invalid document field.");
            return value;
        }

        public static Drawing Decode(byte[] encoded)
        {
            using (var input = new BinaryReader(new DeflateStream(new MemoryStream(encoded), CompressionMode.Decompress)))
            {
                string version = input.ReadString();
                if (version != "Studio/1" && version != "Studio/2" && version != "Studio/3")
                    throw new InvalidDataException("Unsupported Studio document.");
                bool indexed = version != "Studio/1" && input.ReadBoolean();
                var d = new Drawing(input.ReadInt32(), input.ReadInt32())
                {
                    Indexed = indexed
                };
                d.Layers.Clear();
                d.Grid = Number(input, 1, 16384);
                int current = input.ReadInt32();
                d.Frame = input.ReadInt32();
                int count = Number(input, 1, 16384), layers = Number(input, 1, 16384);
                Drawing.Check(d.W, d.H, count * layers);
                if (current < 0 || current >= layers || d.Frame < 0 || d.Frame >= count)
                    throw new InvalidDataException();
                d.Recipe = input.ReadString();
                d.Seed = input.ReadInt32();
                d.Times.Clear();
                d.Tags.Clear();
                for (int i = 0; i < count; i++)
                {
                    d.Times.Add(Number(input, 1, 60000));
                    d.Tags.Add(input.ReadString());
                }

                int n = Number(input, indexed ? 2 : 0, indexed ? 256 : 65536);
                while (n-- > 0)
                    d.Palette.Add(input.ReadInt32());
                if (indexed && d.Palette[0] != 0)
                    throw new InvalidDataException("Index zero must be transparent.");
                for (int i = 0; i < layers; i++)
                {
                    var l = d.Add(input.ReadString(), input.ReadString());
                    l.Mode = input.ReadString();
                    l.Group = input.ReadString();
                    l.Visible = input.ReadBoolean();
                    l.AlphaLock = input.ReadBoolean();
                    l.Locked = input.ReadBoolean();
                    l.Opacity = Number(input, 0, 255);
                    if (version == "Studio/3")
                    {
                        for (int j = 0; j < count; ++j)
                            l.Styles[j] = new CelStyle(input.ReadInt16(), input.ReadInt16(), input.ReadByte());
                        if (input.ReadBoolean())
                            l.Tiles = TileLinks.Read(input, d);
                        if (l.Role == "Collision" && (l.Tiles != null || l.Styles.Any(style => !style.Plain)))
                            throw new InvalidDataException("Collision layers don't take tile or cel transforms.");
                    }

                    if (version != "Studio/1" && input.ReadBoolean())
                    {
                        l.Mask = new bool[d.Size];
                        for (int j = 0; j < d.Size; j++)
                            l.Mask[j] = input.ReadBoolean();
                    }

                    var links = new List<int[]>();
                    for (int f = 0; f < count; f++)
                    {
                        int id = Number(input, -1, links.Count - 1);
                        if (id >= 0)
                        {
                            l.Cels[f] = links[id];
                            continue;
                        }

                        var raw = input.ReadBytes(d.Size * 4);
                        if (raw.Length != d.Size * 4)
                            throw new EndOfStreamException();
                        Buffer.BlockCopy(raw, 0, l.Cels[f], 0, raw.Length);
                        if (indexed && l.Cels[f].Any(p => p < 0 || p >= d.Palette.Count))
                            throw new InvalidDataException("Invalid palette index.");
                        links.Add(l.Cels[f]);
                    }
                }

                d.Current = current;
                n = Number(input, 0, 8192);
                while (n-- > 0)
                    d.Texts.Add(input.ReadString(), input.ReadString());
                return d;
            }
        }
    }
}
