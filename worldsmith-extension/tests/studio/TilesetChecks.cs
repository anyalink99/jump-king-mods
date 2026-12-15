using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace WorldsmithExtension.Studio
{
    internal static class TilesetChecks
    {
        static void Check(bool success, string detail)
        {
            if (!success) throw new InvalidOperationException("Tilesets: " + detail);
        }

        internal static void Run()
        {
            var root = Path.Combine(Storage.Home, "tileset-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var image = Path.Combine(root, "tileset.png");
            var settings = Path.Combine(root, "tileset_settings.xml");
            var pixels = new int[24 * 16];
            pixels[8 + 8 * 24] = Ui.Rgb("#aa9934");
            pixels[23 + 15 * 24] = Ui.Rgb("#39617c");
            File.WriteAllBytes(image, Storage.Png(24, 16, pixels));
            StudioTileset.CreateSettings(root);
            Check(Files.Xml(settings).Root.Name == "TilesetSettings", "native settings");
            File.WriteAllText(settings, "<TilesetSettings><Tags><string>Old</string></Tags><Tiles>" +
                "<TileInfo><TagsIndexes><int>0</int></TagsIndexes><Column>1</Column><Row>1</Row></TileInfo></Tiles>" +
                "<TileGroups><TileGroup><Tiles><int>0</int></Tiles><Name>Original</Name></TileGroup></TileGroups></TilesetSettings>");
            var sheet = new StudioTileset(root);
            var selection = new Int32Rect(1, 1, 2, 1);
            Check(sheet.Columns == 3 && sheet.Rows == 2, "native eight-pixel cells");
            sheet.Tag(selection, "Bricks", true);
            sheet.Tag(selection, "bricks", true);
            sheet.Tag(new Int32Rect(2, 1, 1, 1), "Bricks", false);
            sheet = new StudioTileset(root);
            Check(sheet.Find("brick").Single() == 4 && sheet.Tags(4).SequenceEqual(new[] { "Old", "Bricks" }) &&
                Files.Xml(settings).Descendants("Name").Single().Value == "Original", "tag indices and existing groups");
            var stamp = new Raster { Stamp = sheet.Stamp(selection), StampW = 16, StampH = 8, Tool = "Stamp" };
            var sample = sheet.Sandbox();
            Check(sample.Layer.Name == "Midground" && sample.W == 480 && sample.H == 360, "sandbox");
            stamp.Start(sample, null, 1);
            stamp.Brush(18, 19);
            var copy = Storage.Decode(Storage.Encode(sample));
            Check(copy.Pixels[16 + 16 * 480] == pixels[8 + 8 * 24] && copy.Pixels[31 + 23 * 480] == pixels.Last(),
                "multi-tile stamp and sample round trip");
            File.WriteAllText(settings, "<external/>");
            bool refused = false;
            try { sheet.Tag(selection, "New", true); }
            catch (IOException) { refused = true; }
            Check(refused && File.ReadAllText(settings) == "<external/>", "protect an external edit");
            File.WriteAllBytes(image, Storage.Png(12, 8, new int[96]));
            refused = false;
            try { new StudioTileset(root); }
            catch (InvalidDataException) { refused = true; }
            Check(refused, "reject partial cells");
            File.Delete(image);
            File.Delete(settings);
            Directory.Delete(root);
            Console.WriteLine("[OK] Tileset atlas, native tags, group retention, stamp and sample save");
        }
    }
}
