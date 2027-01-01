using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace WorldsmithExtension.Studio
{
    internal static class ArtistChecks
    {
        static void Expect(bool ok, string message)
        {
            if (!ok)
                throw new Exception(message);
        }

        public static void Run(string root)
        {
            Expect(Viewport.PressureSize(16, .25) == 4 && Viewport.PressureSize(16, 0) == 1 && Viewport.PressureSize(16, 1) == 16, "stylus pressure");
            var art = new Drawing(16, 16);
            int blue = Ui.Rgb("3355BB"), white = Ui.Rgb("FFFFFF");
            art.Pixels[2] = blue;
            art.InsertFrame(2);
            art.Layer.Styles[1] = new CelStyle(-2, 1, 128);
            var brush = new Raster();
            brush.Start(art, null, 1);
            brush.Dot(0, 1, white);
            Expect(art.Art(0)[2] == white && (uint)art.Art(1)[16] >> 24 == 128 && art.Art(1)[2] == 0, "offset brush and linked opacity");
            var sprite = Path.Combine(root, "offset.aseprite");
            File.WriteAllBytes(sprite, Ase.Write(art));
            foreach (var loaded in new[]
            {
                Ase.Read(sprite),
                Storage.Decode(Storage.Encode(art))
            }

            )
            {
                Expect(loaded.Layer.Cels[0] == loaded.Layer.Cels[1] && loaded.Layer.Styles[1].X == -2 && loaded.Layer.Styles[1].Fade == 127, "linked positions");
                Expect(loaded.Art(1).SequenceEqual(art.Art(1)), "frame pixels");
            }

            byte[] meta;
            var trimmed = Animation.Sheet(art, 2, 1, out meta, true);
            var summary = new JavaScriptSerializer().Deserialize<Row>(System.Text.Encoding.UTF8.GetString(meta));
            var area = (Row)summary["source"];
            using (var bmp = new System.Drawing.Bitmap(new MemoryStream(trimmed)))
                Expect((int)area["width"] == 16 && bmp.Width == 8 && bmp.Height == 3 && bmp.GetPixel(2, 0).A == 255 && bmp.GetPixel(4, 1).A == 128, "trim uses one shared origin for all frames");
            var tile = new Drawing(32, 32);
            tile.Pixels[0] = tile.Pixels[8] = blue;
            tile.Layer.Tiles = TileLinks.Group(tile, 8, 8);
            tile.InsertFrame(1);
            var doc = new Document(Storage.Decode(Storage.Encode(tile)), null);
            doc.Edit(d => d.Write()[1] = white);
            Expect(doc.Data.Layer.Cels.All(p => p[9] == white && p[1] == white), "linked tiles after reopen");
            doc.Edit(d => d.Layer.Tiles = d.Layer.Tiles.Place(d, new Int32Rect(8, 0, 8, 8), 0));
            doc.Edit(d => d.Write()[9] = blue);
            Expect(doc.Data.Pixels[1] == white && doc.Data.Layer.Cels[0][9] == white, "independent tile");
            doc.Undo(false);
            doc.Undo(false);
            doc.Undo(false);
            Expect(!doc.Dirty, "undo tile revisions");
            doc.Edit(d => d.Layer.Tiles = d.Layer.Tiles.Place(d, new Int32Rect(8, 8, 16, 8), 1));
            Expect(doc.Data.Pixels[264] == blue && doc.Data.Pixels[272] == blue, "place linked tiles");
            Console.WriteLine("[OK] linked ASE and WSS offsets, alpha, tile propagation, placement, detach, undo");
        }
    }
}
