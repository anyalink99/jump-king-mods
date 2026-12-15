using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal static class PlacementImport
    {
        sealed class Frame
        {
            public int x { get; set; }
            public int y { get; set; }
            public int width { get; set; }
            public int height { get; set; }
            public int w { get; set; }
            public int h { get; set; }
            public int duration { get; set; }
            public string tag { get; set; }
            public bool rotated { get; set; }
            public Frame frame { get; set; }
            public Frame spriteSourceSize { get; set; }
            public Frame sourceSize { get; set; }

            internal int Width
            {
                get
                {
                    return width == 0 ? w : width;
                }
            }

            internal int Height
            {
                get
                {
                    return height == 0 ? h : height;
                }
            }
        }

        sealed class Manifest
        {
            public Frame[] frames { get; set; }
            public Frame source { get; set; }
        }

        internal static Drawing Unpack(Drawing image, string metadata)
        {
            Files.RequirePhysicalPath(metadata);
            if (new FileInfo(metadata).Length > 4 * 1024 * 1024)
                throw new InvalidDataException("Sheet metadata exceeds 4 MiB.");
            var sheet = new JavaScriptSerializer
            {
                MaxJsonLength = 4194304,
                RecursionLimit = 12
            }.Deserialize<Manifest>(File.ReadAllText(metadata));
            if (sheet == null || sheet.frames == null || sheet.frames.Length == 0 || sheet.frames.Any(f => f == null))
                throw new InvalidDataException("Expected a sheet with a frames array.");
            var first = sheet.frames[0];
            var size = sheet.source ?? first.sourceSize ?? first.frame ?? first;
            int width = size.Width, height = size.Height;
            Drawing.Check(width, height, sheet.frames.Length);
            var result = new Drawing(width, height);
            var pixels = image.Art(0);
            for (int i = 0; i < sheet.frames.Length; i++)
            {
                var entry = sheet.frames[i];
                var rect = entry.frame ?? entry;
                var origin = sheet.source ?? entry.spriteSourceSize;
                int x = origin == null ? 0 : origin.x, y = origin == null ? 0 : origin.y;
                if (entry.rotated || rect.Width < 1 || rect.Height < 1 || rect.x < 0 || rect.y < 0 || rect.x > image.W - rect.Width || rect.y > image.H - rect.Height || x < 0 || y < 0 || x > width - rect.Width || y > height - rect.Height || entry.duration < 0 || entry.duration > 60000 || entry.sourceSize != null && (entry.sourceSize.Width != width || entry.sourceSize.Height != height))
                    throw new InvalidDataException("Check frame " + (i + 1) + " bounds, rotation and duration.");
                if (i > 0)
                    result.InsertFrame(0);
                for (int row = 0; row < rect.Height; row++)
                    Array.Copy(pixels, (rect.y + row) * image.W + rect.x, result.Pixels, (y + row) * width + x, rect.Width);
                result.Times[i] = entry.duration == 0 ? 120 : entry.duration;
                result.Tags[i] = entry.tag ?? "";
            }

            result.Frame = 0;
            return result;
        }

        internal static void Artwork(Document target, Drawing sprite, int frame, string name, string role, int x, int y)
        {
            if (target.Project.Provider)
                throw new InvalidOperationException("Open an editable room export to add artwork.");
            if (!new[]
            {
                "Background",
                "Midground",
                "Foreground"
            }.Contains(role) || x < 0 || y < 0 || x > target.Data.W - sprite.W || y > target.Data.H - sprite.H)
                throw new InvalidDataException("Place the entire image inside the room.");
            var pixels = sprite.Art(frame);
            target.Edit(d =>
            {
                var layer = d.Add(name, role);
                for (int row = 0; row < sprite.H; row++)
                    Array.Copy(pixels, row * sprite.W, layer.Cels[0], (y + row) * d.W + x, sprite.W);
                d.Layers.Remove(layer);
                d.Current = d.Layers.FindLastIndex(l => l.Role == role) + 1;
                d.Layers.Insert(d.Current, layer);
            });
        }

        internal static void Install(Drawing sprite, Document target, string name, int x, int y, string direction = null, string layer = "Background", double multiplier = 1)
        {
            bool scroll = direction != null;
            if (!Regex.IsMatch(name, @"\A[a-zA-Z0-9_-]{1,100}\z") || Regex.IsMatch(name, @"^(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", RegexOptions.IgnoreCase))
                throw new InvalidDataException("Choose a new texture name using letters, digits, hyphens and underscores.");
            if (scroll && ((direction != "Horizontal" && direction != "Vertical") || (layer != "Background" && layer != "Foreground") || double.IsNaN(multiplier) || Math.Abs(multiplier) > 10000))
                throw new InvalidDataException("Invalid scroll axis, layer or multiplier.");
            var map = target.Project;
            string relative = (scroll ? "screens/scrolling/textures/" : "props/textures/") + name;
            foreach (string ext in new[]
            {
                ".png",
                ".bmp",
                ".xnb"
            }

            )
            {
                string candidate = map.FileAt(relative + ext);
                if (File.Exists(candidate) || File.Exists(BuildInputs.Inside(map.Images, relative + ext)) || target.Session.Loaded.Any(doc => doc.Data.Files.Keys.Any(file => string.Equals(file, candidate, StringComparison.OrdinalIgnoreCase))))
                    throw new IOException("That texture already exists. Choose a new name.");
            }

            string png = map.FileAt(relative + ".png");
            int columns = Math.Min(256, sprite.Count);
            while (columns > 0 && (sprite.Count % columns != 0 || sprite.W * columns > 16384 || sprite.Count / columns > 256 || sprite.H * (sprite.Count / columns) > 16384))
                columns--;
            if (columns == 0)
                throw new InvalidDataException("These frames won't fit a native sheet.");
            int rows = sprite.Count / columns;
            byte[] metadata;
            var image = Animation.Sheet(sprite, columns, 0, out metadata);
            var animation = new XElement("animation", new XElement("fps", 1000.0 / sprite.Times[0]), new XElement("sheet_cells", new XElement("X", columns), new XElement("Y", rows)));
            if (sprite.Times.Distinct().Count() > 1)
                animation.Add(new XElement("frames", sprite.Times.Select(ms => new XElement("float", ms / 1000.0))));
            string key = scroll ? "screens/scrolling/scroll" + map.Screen + ".xml" : map.Props;
            string value;
            if (!target.Data.Texts.TryGetValue(key, out value))
            {
                string path = map.FileAt(key);
                if (File.Exists(path) || File.Exists(BuildInputs.Inside(map.Images, key)))
                    throw new IOException("Reopen the editable room to load the existing scrolling layers.");
                value = "<ScrollingBGdata><scroll_speed>8</scroll_speed><layers/></ScrollingBGdata>";
                target.Watch(path);
                map.Xml[key] = path;
                target.Saved.Texts[key] = target.Data.Texts[key] = value;
            }

            var objects = MapProject.Parse(value);
            XDocument settings = null;
            if (scroll)
            {
                if (objects.Root.Name != "ScrollingBGdata")
                    throw new InvalidDataException("Expected ScrollingBGdata.");
                var list = objects.Root.Element("layers");
                if (list == null)
                    objects.Root.Add(list = new XElement("layers"));
                list.Add(new XElement("Layer", new XElement("texture", name), new XElement("position", direction == "Vertical" ? x : y), new XElement("scroll_multiplier", multiplier), new XElement("direction", direction), new XElement("layer_mode", layer), sprite.Count > 1 ? animation : null));
            }
            else
            {
                settings = MapProject.Parse(target.Data.Texts[map.Settings]);
                var list = settings.Root.Element("settings");
                if (list == null)
                    settings.Root.Add(list = new XElement("settings"));
                if (list.Elements("PropSetting").Any(e => string.Equals((string)e.Element("name"), name, StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("That prop already exists. Choose a new type.");
                list.Add(new XElement("PropSetting", new XElement("name", name), animation.Elements()));
                var placements = objects.Root.Element("Props");
                if (placements == null)
                    throw new InvalidDataException("Missing Props.");
                placements.Add(new XElement("PropData", new XElement("type", name), new XElement("Position", new XElement("X", x), new XElement("Y", y)), new XElement("flipped", false)));
            }

            target.Edit(draft =>
            {
                target.Session.Stage(target, draft, png, image);
                if (settings != null)
                    draft.Texts[map.Settings] = settings.ToString();
                draft.Texts[key] = objects.ToString();
            });
        }
    }

    internal sealed partial class Viewport
    {
        internal RoomPane DropRoom(Point position)
        {
            return At(position);
        }
    }

    internal sealed partial class Shell
    {
        void MakeScrolling()
        {
            Sprite();
            var targets = docs.Where(d => d.Map).ToList();
            if (targets.Count == 0)
                throw new InvalidOperationException("Open a room in another tab first.");
            string selected = Pick("Place in room", targets.Select(m => m.Title));
            if (selected == null)
                return;
            var target = targets.First(t => t.Title == selected);
            if (!PlaceScroll(target, D, "mist", 240, 180))
                return;
            Switch(target);
            Mode("Scene");
        }

        bool PlaceScroll(Document target, Drawing sprite, string name, int x, int y)
        {
            var values = Ui.Ask(this, "Scrolling image · room " + target.Project.Screen, "Texture", name, "Direction", "Horizontal|Vertical", "Right edge X", x.ToString(), "Bottom edge Y", y.ToString(), "Layer", "Background|Foreground", "Speed multiplier", "1");
            if (values == null)
                return false;
            double multiplier;
            if (!double.TryParse(values[5].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out multiplier))
                throw new InvalidDataException("Enter a numeric speed multiplier.");
            PlacementImport.Install(sprite, target, values[0], Ui.Int(values[2], 0, 480), Ui.Int(values[3], 0, 360), values[1], values[4], multiplier);
            return true;
        }

        bool ImportDrop(string path, Point viewPosition)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (!Doc.Map || (ext != ".png" && ext != ".gif" && ext != ".json"))
                return false;
            var pane = View.DropRoom(viewPosition);
            if (pane == null || pane.Candidate)
                return false;
            var target = pane.Doc;
            var pixel = pane.Pixel(viewPosition, 1);
            string metadata = Path.ChangeExtension(path, ".json");
            bool manifest = ext != ".gif" && File.Exists(metadata);
            var options = new List<string>
            {
                "Native prop",
                "Scrolling image"
            };
            if (!target.Project.Provider)
                options.Add("Artwork layer");
            options.Add("Open in tab");
            string use = Pick("Room " + target.Project.Screen + " · " + Path.GetFileName(path), options);
            if (use == null)
                return true;
            if (use == "Open in tab" && ext != ".json")
                return false;
            if (ext == ".json")
                path = Path.ChangeExtension(path, ".png");
            var tab = docs.FirstOrDefault(d => !d.Map && string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase));
            var sprite = tab == null ? Storage.Open(path) : tab.Data;
            if (manifest && sprite.Count == 1)
            {
                string choice = ext == ".json" ? "Sheet" : Pick("Read PNG", new[] { "Sheet", "Single image", "Split grid" });
                if (choice == null)
                    return true;
                if (choice == "Sheet")
                    sprite = PlacementImport.Unpack(sprite, metadata);
                else if (choice == "Split grid")
                    sprite = DropGrid(sprite);
            }
            else if (ext == ".png" && sprite.Count == 1)
                sprite = DropGrid(sprite);
            if (sprite == null)
                return true;
            if (use == "Open in tab")
            {
                Add(new Document(sprite, null) { Title = Path.GetFileNameWithoutExtension(path) });
                return true;
            }

            int x = Math.Min(479, Math.Max(0, (int)pixel.X)), y = Math.Min(359, Math.Max(0, (int)pixel.Y));
            string name = Regex.Replace(Path.GetFileNameWithoutExtension(path), @"[^a-zA-Z0-9_-]+", "_");
            if (use == "Scrolling image")
            {
                if (!PlaceScroll(target, sprite, name, x, y))
                    return true;
            }
            else if (use == "Artwork layer")
            {
                var v = Ui.Ask(this, "Place artwork", "Layer", "Midground|Background|Foreground", "X", Math.Min(x, Math.Max(0, 480 - sprite.W)).ToString(), "Y", Math.Min(y, Math.Max(0, 360 - sprite.H)).ToString(), "Frame (1–" + sprite.Count + ")", "1");
                if (v == null)
                    return true;
                PlacementImport.Artwork(target, sprite, Ui.Int(v[3], 1, sprite.Count) - 1, name, v[0], Ui.Int(v[1], 0, 479), Ui.Int(v[2], 0, 359));
            }
            else
            {
                var v = Ui.Ask(this, "Place prop", "New type", name, "X", x.ToString(), "Y", y.ToString());
                if (v == null)
                    return true;
                InstallProp(sprite, target, v[0], Ui.Int(v[1], 0, 479), Ui.Int(v[2], 0, 359));
            }

            if (Doc != target)
                Screen(target.Project.Screen);
            Mode(use == "Artwork layer" ? "Draw" : "Scene");
            Update();
            return true;
        }

        Drawing DropGrid(Drawing image)
        {
            var values = Ui.Ask(this, "PNG · 1 × 1 for a single image", "Columns", "1", "Rows", "1", "Frame (ms)", "120");
            if (values == null)
                return null;
            int columns = Ui.Int(values[0], 1, 256), rows = Ui.Int(values[1], 1, 256);
            if (columns == 1 && rows == 1)
                return image;
            var frames = Animation.Split(image, columns, rows);
            int ms = Ui.Int(values[2], 1, 60000);
            for (int i = 0; i < frames.Count; i++)
                frames.Times[i] = ms;
            return frames;
        }
    }
}
