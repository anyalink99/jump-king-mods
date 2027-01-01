using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace WorldsmithExtension.Studio
{
    internal static class LayerChecks
    {
        static void Check(bool ok, string error)
        {
            if (!ok) throw new InvalidOperationException(error);
        }

        public static void Run(string root)
        {
            var path = Path.Combine(root, "layer-map");
            MapProject.Create(path, "Layers", 2, 60);
            var doc = MapProject.Open(path, 1);
            var view = new Viewport();
            view.Set(doc);
            int blue = Ui.Rgb("#17304F"), amber = Ui.Rgb("#F9A342");
            doc.Edit(d =>
            {
                var art = d.Layers.Single(l => l.Role == "Midground");
                art.Cels[0] = new int[d.Size];
                art.Cels[0][7] = art.Cels[0][8] = blue;
                d.InsertArt("Midground");
                d.Layer.Name = art.Name;
                d.Layer.Opacity = 150;
                d.Pixels[7] = amber;
                d.InsertArt("Foreground");
                d.Pixels[4] = blue;
                d.Layer.Visible = false;
                doc.Project.SceneEdit(d, s => s.Place(1, "Light", 161, 80, 212, 80, null));
            });
            var mid = doc.Data.Layers.Where(l => l.Role == "Midground").ToArray();
            doc.Toggle.Add(mid[1].ViewKey);
            Check(doc.IsVisible(mid[0]) && !doc.IsVisible(mid[1]), "Independent visibility for equally named art");
            var light = view.CurrentScene.LayerItems.First(l => l.Category == "Lights");
            view.Select(light.Item, false);
            var display = doc.Display;
            display.Toggle("1/" + light.Key);
            view.RefreshLayers();
            Check(!view.Objects.Contains(light.Item) && view.Selected.Count == 0 && display.Filter(2)(light), "A hidden placement cannot be picked");
            display.Toggle("1/" + light.Key);
            display.Toggle(light.Role + "/" + light.Category);
            Check(!display.Filter(2)(light), "Shared category switch");
            display.Toggle("Midground");
            Check(!doc.IsVisible(mid[0]) && !doc.Session.Room(2).IsVisible(doc.Session.Room(2).Data.Layer), "Shared artwork folder switch");
            doc.Session.Save();
            var image = Storage.Open(doc.Project.Paths["Midground"]).Pixels;
            Check(image[7] == Drawing.Mix(blue, amber, 150, "Normal") && image[8] == blue &&
                image.Count(c => c != 0) == 2 && !File.Exists(doc.Project.Paths["Foreground"]), "Only the included artwork reaches the native image");
            display.Hidden.Clear();
            doc.Toggle.Clear();
            Check(!doc.Dirty && view.Objects.Contains(light.Item), "Resetting the preview leaves the map clean");
            doc = MapProject.Open(path, 1);
            Check(doc.Data.Layers.Count(l => l.Role == "Midground") == 2 &&
                doc.Data.Layers.Any(l => l.Role == "Foreground" && !l.Visible && l.Cels[0][4] == blue), "Reopen editable layers and excluded pixels");
            doc.Edit(d => d.MoveArt(d.Layers.FindLastIndex(l => l.Role == "Midground"), "Midground"));
            Check(!doc.Dirty, "Dropping the top layer on its own folder keeps the order");
            doc.Edit(d => d.MoveArt(d.Layers.FindLastIndex(l => l.Role == "Midground"), "Midground",
                d.Layers.FindIndex(l => l.Role == "Midground"), true));
            Check(doc.Data.Render(0, l => l.Role == "Midground")[7] == blue, "Drop below another drawing");
            doc.Undo(false);
            doc.Edit(d => d.MoveArt(d.Layers.FindLastIndex(l => l.Role == "Midground"), "Background"));
            doc.Edit(d => d.MoveArt(d.Layers.FindIndex(l => l.Role == "Midground"), "Foreground"));
            doc.Undo(false);
            Check(doc.Data.Layers.Single(l => l.Role == "Midground").Cels[0][7] == blue, "Undo a cross-folder move");
            doc.Undo(true);
            doc.Session.Save();
            Check(Storage.Open(doc.Project.Paths["Midground"]).Pixels.All(c => c == 0) &&
                Storage.Open(doc.Project.Paths["Foreground"]).Pixels[8] == blue, "Moving the last image clears the old pass");
            Check(MapProject.Open(path, 1).Data.Layers.Any(l => l.Role == "Midground"), "Empty pass reopens");

            string old = Path.Combine(root, "older-map");
            Directory.CreateDirectory(Path.Combine(old, "screens", "midground"));
            File.WriteAllBytes(Path.Combine(old, "level.png"), Storage.Png(780, 585, new int[780 * 585]));
            File.WriteAllBytes(Path.Combine(old, "screens", "midground", "288.png"), Storage.Png(480, 360, image));
            Files.Text(Path.Combine(old, "screens", "midground", "999.png.bak"), "unrelated");
            var extra = MapProject.Open(old, 288);
            Check(extra.Project.Count == 288 && extra.Project.Layout.Screens == 169 && !extra.Data.Layers.Any(l => l.Role == "Collision") &&
                extra.Session.Room(169).Data.Layers.Any(l => l.Role == "Collision"), "Artwork beyond stock collision stays editable");
            extra.Edit(d => { d.InsertArt("Midground"); d.Pixels[9] = amber; });
            extra.Session.Save();
            string expanded = Path.Combine(root, "expanded");
            new LayoutCopy("Native atlas", 288, 60, 1, 1, "", "").Create(old, expanded, CancellationToken.None);
            var copy = MapProject.Open(expanded, 288);
            Check(!copy.Project.ExtraArtwork && copy.Data.Layers.Any(l => l.Role == "Collision") &&
                copy.Data.Render(0, l => l.Role == "Midground")[9] == amber, "Layout copy retains room artwork and adds collision");
            new Layout { Screens = 2, Source = "atlas" }.Save(old);
            Check(MapProject.Open(old, 1).Project.Count == 2, "Explicit authored length wins over spare images");
        }
    }
}
