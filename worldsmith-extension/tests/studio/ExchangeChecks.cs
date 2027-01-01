using System;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace WorldsmithExtension.Studio
{
    internal static class ExchangeChecks
    {
        static void Check(bool ok, string step)
        {
            if (!ok)
                throw new InvalidOperationException(step);
        }

        static void Reject(string path)
        {
            try
            {
                Ase.Read(path);
            }
            catch (InvalidDataException)
            {
                return;
            }

            throw new InvalidOperationException("Accepted a damaged ASE.");
        }

        static byte[] Gray(bool compressed)
        {
            var bytes = Ase.Write(new Drawing(2, 1));
            int layer = 144, cel = layer + BitConverter.ToInt32(bytes, layer), start = cel + 26;
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream))
            {
                w.Write(bytes, 0, start);
                byte[] gray =
                {
                    17,
                    128,
                    200,
                    255
                };
                if (compressed)
                {
                    w.Write((byte)0x78);
                    w.Write((byte)0x9c);
                    using (var z = new DeflateStream(stream, CompressionMode.Compress, true))
                        z.Write(gray, 0, gray.Length);
                    int a = 1, b = 0;
                    foreach (var value in gray)
                    {
                        a += value;
                        b += a;
                    }

                    w.Write((byte)(b >> 8));
                    w.Write((byte)b);
                    w.Write((byte)(a >> 8));
                    w.Write((byte)a);
                }
                else
                    w.Write(gray);
                int chunk = (int)stream.Position;
                w.Write(8);
                w.Write((ushort)0x9999);
                w.Write((ushort)0);
                stream.Position = 0;
                w.Write((int)stream.Length);
                stream.Position = 12;
                w.Write((ushort)16);
                stream.Position = 128;
                w.Write((int)stream.Length - 128);
                stream.Position = 134;
                w.Write((ushort)3);
                stream.Position = 140;
                w.Write(3);
                stream.Position = cel;
                w.Write(chunk - cel);
                stream.Position = cel + 13;
                w.Write((ushort)(compressed ? 2 : 0));
                return stream.ToArray();
            }
        }

        internal static void Run(string root)
        {
            string path = Path.Combine(root, "exchange.aseprite");
            var d = new Drawing(3, 1);
            d.Palette.Add(unchecked((int)0x80AABBCC));
            d.Palette.Add(unchecked((int)0x80AABBCC));
            d.ColorMode(true);
            d.Pixels[1] = 2;
            d.Pixels[2] = 1;
            d.Layer.Opacity = 145;
            d.InsertFrame(2);
            d.Layer.Styles[1] = new CelStyle(-1, 0, 130);
            d.Tags[1] = "Step";
            d.Times[1] = 182;
            var bytes = Ase.Write(d);
            File.WriteAllBytes(path, bytes);
            var indexed = Ase.Read(path);
            Check(indexed.Indexed && indexed.Palette.SequenceEqual(d.Palette) && indexed.Layer.Cels[0].SequenceEqual(d.Layer.Cels[0]) && indexed.Layer.Cels[0] == indexed.Layer.Cels[1] && indexed.Layer.Styles[1].X == -1 && indexed.Layer.Opacity == 145 && indexed.Art(1).SequenceEqual(d.Art(1)) && indexed.Tags[1] == "Step" && indexed.Times[1] == 182 && String.IsNullOrEmpty(indexed.AseReport), "Indexed ASE round trip.");
            var broken = (byte[])bytes.Clone();
            int layer = 144 + BitConverter.ToInt32(broken, 144);
            broken[layer + 8] = 1;
            File.WriteAllBytes(path, broken);
            Reject(path);
            broken = (byte[])bytes.Clone();
            broken[broken.Length - 2] = 1;
            File.WriteAllBytes(path, broken);
            Reject(path);
            broken = (byte[])bytes.Clone();
            int firstEnd = 128 + BitConverter.ToInt32(broken, 128);
            broken[firstEnd - 1] = 200;
            File.WriteAllBytes(path, broken);
            Reject(path);
            bytes[28] = 2;
            File.WriteAllBytes(path, bytes);
            var swapped = Ase.Read(path);
            Check(swapped.Pixels.SequenceEqual(new[] { 2, 0, 1 }) && swapped.AseReport.Contains("index 0"), "Non-zero transparency index.");
            foreach (bool compressed in new[]
            {
                false,
                true
            }

            )
            {
                bytes = Gray(compressed);
                File.WriteAllBytes(path, bytes);
                var gray = Ase.Read(path);
                Check(!gray.Indexed && gray.Pixels[0] == unchecked((int)0x80111111) && gray.Pixels[1] == unchecked((int)0xFFC8C8C8) && gray.AseReport.Contains("0x9999") && File.ReadAllBytes(path).SequenceEqual(bytes), "Gray-alpha and unknown ASE chunks.");
                bytes[bytes.Length - (compressed ? 9 : 8)] ^= 1;
                File.WriteAllBytes(path, bytes);
                Reject(path);
            }

            Console.WriteLine("[OK] ASE indexed swatches, transparency, links, grayscale, compressed checksums and import report");
            Placement(root);
        }

        static void Placement(string root)
        {
            string map = Path.Combine(root, "dropped"), meta = Path.Combine(root, "sheet.json");
            Directory.CreateDirectory(map);
            MapProject.Create(map, "Placement", 2, 60);
            var room = MapProject.Open(map, 1);
            var animation = new Drawing(5, 6);
            animation.Pixels[12] = unchecked((int)0xffff0000);
            animation.InsertFrame(0);
            animation.Pixels[17] = unchecked((int)0xff00ff00);
            animation.Times[1] = 330;
            byte[] metadata;
            var png = Animation.Sheet(animation, 2, 2, out metadata, true);
            File.WriteAllBytes(meta, metadata);
            var sprite = PlacementImport.Unpack(PreviewTextures.Open(png), meta);
            Check(sprite.Times.SequenceEqual(animation.Times) && sprite.Art(1).SequenceEqual(animation.Art(1)), "Reconstruct a trimmed, padded sheet.");
            PlacementImport.Install(sprite, room, "flag", 120, 40);
            PlacementImport.Install(sprite, room, "mist", 7, 86, "Horizontal", "Foreground", -0.5);
            string scroll = "screens/scrolling/scroll1.xml";
            var layers = MapProject.Parse(room.Data.Texts[scroll]);
            Check((int)layers.Descendants("position").Single() == 86 && (double)layers.Descendants("float").Last() == 0.33 && (double)layers.Descendants("scroll_multiplier").Single() == -0.5 && room.Data.Files.Count == 2 && !File.Exists(room.Project.FileAt(scroll)), "Scrolling axis, native timing and draft files.");
            bool duplicate = false;
            try
            {
                PlacementImport.Install(sprite, room, "MIST", 0, 0, "Vertical");
            }
            catch (IOException)
            {
                duplicate = true;
            }

            Check(duplicate, "A second drop can't replace a staged sheet.");
            PlacementImport.Artwork(room, sprite, 1, "Bird", "Foreground", 30, 60);
            Check(room.Data.Layer.Name == "Bird" && room.Data.Pixels[63 * 480 + 32] == unchecked((int)0xff00ff00), "Place a frame in an artwork layer.");
            room.Undo(false);
            room.Undo(false);
            Check(room.Data.Files.Count == 1 && !room.Data.Texts[scroll].Contains("mist"), "Undo placement and texture together.");
            room.Undo(true);
            room.Session.Save();
            var reopened = MapProject.Open(map, 1);
            Check(reopened.Project.Objects.Count(o => o.Name == "flag" || o.Name == "mist") == 2, "Native placements survive reopen.");
            Console.WriteLine("[OK] room drop, variable timing, trimmed sheet, artwork, conflict rejection, undo and save");
        }
    }
}
