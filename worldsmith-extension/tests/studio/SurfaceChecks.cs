using System;
using System.IO;
using System.Linq;

namespace WorldsmithExtension.Studio
{
    internal static class SurfaceChecks
    {
        private static void Check(bool success, string message)
        {
            if (!success)
                throw new Exception(message);
        }

        private static void Paint(Document room, int index, int color, string role = "Collision")
        {
            room.Edit(d =>
            {
                d.Current = d.Layers.FindIndex(l => l.Role == role && l.Group != "@surface");
                d.Write()[index] = color;
            });
        }

        public static void Run(string root)
        {
            string path = Path.Combine(root, "surface");
            MapProject.Create(path, "Surface", 3, 480);
            var first = MapProject.Open(path, 1);
            var second = first.Session.Room(2);
            var third = first.Session.Room(3);
            int solid = Ui.Rgb("#000000"), cyan = Ui.Rgb("#00FFFF"), red = Ui.Rgb("#EE3333");
            int bottom = 359 * 480 + 17;
            Paint(first, 17, solid);
            Paint(first, 18, cyan);
            Paint(first, 17, red, "Midground");
            var rule = new SurfaceRecipe
            {
                Pattern = "Flat",
                Color = 0,
                Seed = 80
            };
            var paint = new SurfacePreview(first, rule, "Room");
            Check(SurfaceRecipe.Generated(first.Data) == null, "preview doesn't mutate the room");
            paint.Apply();
            Check(SurfaceRecipe.Generated(first.Data).Cels[0][17] == rule.Edge && first.Data.Art(0)[17] == red, "hand-painted retouch survives");
            Check(SurfaceRecipe.Generated(first.Data).Cels[0][18] == 0, "source RGB filter");
            Paint(second, bottom, solid);
            var preview = new SurfacePreview(second, rule, "Seams");
            Check(preview.Rooms.Count == 2, "edited room and lower edge");
            preview.Apply();
            Check(SurfaceRecipe.Generated(first.Data).Cels[0][17] == rule.Base, "top rim continues into room above");
            first.Undo(false);
            Check(SurfaceRecipe.Generated(first.Data).Cels[0][17] == rule.Edge && SurfaceRecipe.Generated(second.Data) == null, "one undo across both rooms");
            first.Undo(true);
            Check(SurfaceRecipe.Generated(second.Data) != null, "one redo across both rooms");
            var ice = new SurfaceRecipe
            {
                Pattern = "Panel",
                Color = 0x00ffff,
                Edge = cyan
            };
            new SurfacePreview(first, ice, "Room").Apply();
            Check(SurfaceRecipe.Generated(first.Data).Cels[0][18] == cyan && SurfaceRecipe.Generated(first.Data).Cels[0][17] == rule.Base, "independent material rules");
            long revision = first.Session.Revision;
            new SurfacePreview(first, rule, "Room").Apply();
            Check(first.Session.Revision == revision, "reapplying an unchanged rule leaves undo untouched");
            first.Session.Save();
            var restored = MapProject.Open(path, 1);
            Check(SurfaceRecipe.Read(restored.Data).Count == 2 && SurfaceRecipe.Read(restored.Data)[0].Seed == 80, "material settings reopen");
            Check(restored.Data.Art(0)[17] == red && SurfaceRecipe.Generated(restored.Data).Locked, "retouch remains editable on its own layer");
            var stale = new SurfacePreview(first, rule, "Room");
            Paint(third, 71, solid);
            bool rejected = false;
            try
            {
                stale.Apply();
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }

            Check(rejected, "stale preview can't overwrite a newer draft");
            var ramp = new Drawing(480, 360);
            ramp.Add("Collision", "Collision");
            for (int y = 8; y < 16; y++)
                for (int x = 8; x < 16; x++)
                {
                    int i = y * 480 + x;
                    ramp.Pixels[i] = Ui.Rgb("#FF0000");
                    ramp.Pixels[i + 8] = ramp.Pixels[i + 480 * 8] = solid;
                }

            SurfaceRecipe.Paint(ramp, new SurfaceRecipe { Color = 0xff0000 }, 1, null, null, 8);
            Check(SurfaceRecipe.Generated(ramp).Cels[0].Count(c => c != 0) == 36, "generated ramp matches the contact preview");
        }
    }
}
