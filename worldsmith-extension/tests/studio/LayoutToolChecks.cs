using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;

namespace WorldsmithExtension.Studio
{
    internal static class LayoutToolChecks
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new InvalidOperationException(step);
        }

        static void Deny(Action attempt)
        {
            try { attempt(); }
            catch (IOException) { return; }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Accepted unsafe layout conversion.");
        }

        internal static void Run(string root)
        {
            var token = CancellationToken.None;
            string source = Path.Combine(root, "resize-map");
            string copy = Path.Combine(root, "resize-pixel");
            string converted = Path.Combine(root, "resize-native");
            string layers = Path.Combine(".worldsmith-extension", "studio", "authored.txt");
            string receipt = Path.Combine(".worldsmith-extension", "workshop.xml");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(source, layers)));
            Files.Text(Path.Combine(source, layers), "working layers");
            Files.Text(Path.Combine(source, receipt), "1234");
            string scene = Path.Combine("props", "mega-mapping-expansion", "scene.xml");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(source, scene)));
            Files.Text(Path.Combine(source, scene), "<Scene><Options expectedScreens='2'/></Scene>");
            Files.Text(Layout.Metadata(source), "<MappingSettings version='1'>" +
                "<MapLayout version='2' source='native' screens='2'/></MappingSettings>");
            using (var strip = new Bitmap(60, 135))
            {
                strip.SetPixel(4, 92, Color.Green);
                strip.SetPixel(2, 51, Color.Blue);
                Collision.Png(strip, Path.Combine(source, "visual_level.png"));
            }
            string before = Files.ContentFingerprint(source);
            var plan = new LayoutCopy("MME atlas", 3, 120, 2, 2, "1 60x45", "1 right 3");
            Deny(() => plan.Create(source, Path.Combine(source, "nested"), token));
            plan.Create(source, copy, token);
            Check(before == Files.ContentFingerprint(source) && File.Exists(Path.Combine(copy, layers)) &&
                !File.Exists(Path.Combine(copy, receipt)), "Keep layers but leave the original map and Workshop ID alone.");
            var layout = Layout.Read(copy, 1);
            Check(layout.Screens == 3 && layout.Resolutions[0] == 60 && layout.Links.Single().Item3 == 3 &&
                (int)Files.Xml(Path.Combine(copy, scene)).Root.Element("Options").Attribute("expectedScreens") == 3, "MME metadata.");
            string image = Path.Combine(copy, "level+.png");
            using (var bitmap = Collision.Read(image))
                Check(bitmap.GetPixel(9, 5).ToArgb() == Color.Green.ToArgb() && bitmap.GetPixel(4, 102).ToArgb() == Color.Blue.ToArgb() &&
                    bitmap.GetPixel(120, 0).A == 0, "Room order and spare strip cell.");
            var native = new LayoutCopy("Native atlas", 2, 60, 1, 1, "", "");
            native.Create(copy, converted, token);
            using (var bitmap = Collision.Read(Path.Combine(converted, "level.png")))
                Check(bitmap.GetPixel(4, 2).ToArgb() == Color.Green.ToArgb() && bitmap.GetPixel(2, 51).ToArgb() == Color.Blue.ToArgb() &&
                    Layout.Read(converted, 1).Links.Count == 0, "Native atlas round trip.");
            using (var bitmap = new Bitmap(240, 180))
            {
                bitmap.SetPixel(1, 90, Color.Coral);
                Collision.Png(bitmap, image);
            }
            string lost = Path.Combine(root, "resize-lost");
            Deny(() => native.Create(copy, lost, token));
            Check(!Directory.Exists(lost), "Never leave a partial copy after a lossy conversion.");
            Deny(() => new LayoutCopy("MME atlas", 3, 120, 1, 2, "", ""));
            Deny(() => new LayoutCopy("MME strip", 2, 120, 1, 2, "", "1 right 3"));

            string legacy = Directory.CreateDirectory(Path.Combine(root, "resize-mbs")).FullName;
            string larger = Path.Combine(root, "resize-larger");
            using (var atlas = new Bitmap(120, 90))
            {
                atlas.SetPixel(60, 0, Color.Black);
                Collision.Png(atlas, Path.Combine(legacy, "level+.png"));
                atlas.SetPixel(60, 0, Color.FromArgb(255, 17, 5, 4));
                Collision.Png(atlas, Path.Combine(legacy, "sizes.png"));
            }
            layout = Layout.Read(legacy, 1);
            Check(Collision.LegacyLayout(legacy, layout) && layout.Screens == 4, "Legacy screen count.");
            var expanded = LayoutCopy.LegacyRoom(legacy, layout, 2);
            Check(expanded[2 * 480 + 1] == Color.Black.ToArgb() && expanded.Count(v => v != 0) == 20, "Legacy packed offsets.");
            var doc = MapProject.Open(legacy, 3);
            var layer = doc.Data.Layers.Single(l => l.Role == "Collision");
            Check(doc.Project.LegacyCollision && layer.Locked && layer.Cels[0].SequenceEqual(expanded), "Legacy preview in Studio.");
            new LayoutCopy("Legacy level+", 6, 60, 3, 3, "", "").Create(legacy, larger, token);
            layout = Layout.Read(larger, 1);
            Check(Collision.LegacyLayout(larger, layout) && layout.Screens == 6 &&
                LayoutCopy.LegacyRoom(larger, layout, 2).SequenceEqual(expanded), "Legacy sizes follow the new grid.");
            string pixels = Path.Combine(root, "resize-mbs-strip");
            new LayoutCopy("MME strip", 4, 480, 1, 4, "", "").Create(larger, pixels, token);
            using (var strip = Collision.Read(Path.Combine(pixels, "level+.png")))
                Check(strip.GetPixel(1, 362).ToArgb() == Color.Black.ToArgb() && strip.GetPixel(0, 362).A == 0, "Legacy to MME strip.");
        }
    }
}
