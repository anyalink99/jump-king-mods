using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Microsoft.Win32;

namespace WorldsmithExtension.Studio
{
    internal sealed class StudioTileset
    {
        internal const int Size = 8;
        internal readonly string Root, ImagePath, SettingsPath;
        internal readonly int Columns, Rows;
        internal readonly int[] Pixels;
        internal readonly bool Workshop;
        readonly Document guard = new Document(new Drawing(1, 1), null);
        XDocument metadata;
        Dictionary<int, XElement> entries;
        string[] names;

        static XDocument Empty()
        {
            return new XDocument(new XElement("TilesetSettings", new XElement("Tags"), new XElement("Tiles")));
        }

        internal static void CreateSettings(string folder)
        {
            var file = Path.Combine(folder, "tileset_settings.xml");
            Files.RequirePhysicalPath(file);
            if (File.Exists(file)) return;
            using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                Empty().Save(stream);
        }

        internal StudioTileset(string folder, Drawing draft = null)
        {
            Root = Path.GetFullPath(folder);
            ImagePath = Path.Combine(Root, "tileset.png");
            SettingsPath = Path.Combine(Root, "tileset_settings.xml");
            Workshop = ImagePath.IndexOf(@"\workshop\content\1061090\", StringComparison.OrdinalIgnoreCase) >= 0;
            Files.RequirePhysicalPath(ImagePath);
            Files.RequirePhysicalPath(SettingsPath);
            if (!File.Exists(ImagePath)) throw new IOException("Choose a folder containing tileset.png.");
            guard.Watch(ImagePath);
            guard.Watch(SettingsPath);
            var drawing = draft ?? Storage.Open(ImagePath);
            if (drawing.W % Size != 0 || drawing.H % Size != 0 || drawing.Count != 1)
                throw new InvalidDataException("Use one tileset.png frame with both dimensions divisible by 8.");
            Columns = drawing.W / Size;
            Rows = drawing.H / Size;
            Pixels = draft == null ? drawing.Pixels : drawing.Art(0);
            metadata = File.Exists(SettingsPath) ? Files.Xml(SettingsPath) : Empty();
            Read();
        }

        static Dictionary<int, XElement> Index(XElement tiles, int columns, int rows)
        {
            var result = new Dictionary<int, XElement>();
            foreach (var tile in tiles.Elements("TileInfo"))
            {
                int col = (int?)tile.Element("Column") ?? 0;
                int row = (int?)tile.Element("Row") ?? 0;
                int key = row * columns + col;
                if (col < 0 || row < 0 || col >= columns || row >= rows || result.ContainsKey(key))
                    throw new InvalidDataException("Check duplicate or out-of-range tile coordinates in tileset_settings.xml.");
                result.Add(key, tile);
            }
            return result;
        }

        void Read()
        {
            var root = metadata.Root;
            if (root == null || root.Name != "TilesetSettings") throw new InvalidDataException("Expected TilesetSettings in tileset_settings.xml.");
            if (root.Element("Tags") == null) root.AddFirst(new XElement("Tags"));
            if (root.Element("Tiles") == null) root.Add(new XElement("Tiles"));
            names = root.Element("Tags").Elements("string").Select(t => t.Value).ToArray();
            entries = Index(root.Element("Tiles"), Columns, Rows);
            if (entries.Values.Any(t => t.Elements("TagsIndexes").Elements("int").Any(i => (int)i < 0 || (int)i >= names.Length)))
                throw new InvalidDataException("A tile refers to a missing tag in tileset_settings.xml.");
        }

        internal IEnumerable<string> Tags(int index)
        {
            XElement tile;
            if (!entries.TryGetValue(index, out tile)) return Enumerable.Empty<string>();
            return tile.Elements("TagsIndexes").Elements("int").Select(i => names[(int)i]);
        }

        internal IEnumerable<int> Find(string query)
        {
            return entries.Keys.Where(index => Tags(index).Any(s => s.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)).OrderBy(i => i);
        }

        internal IEnumerable<int> Selection(Int32Rect area)
        {
            if (area.X < 0 || area.Y < 0 || area.Width <= 0 || area.Height <= 0 ||
                area.Width > Columns - area.X || area.Height > Rows - area.Y)
                throw new InvalidOperationException("Keep the selection inside the atlas.");
            for (int y = area.Y; y < area.Y + area.Height; y++)
                for (int x = area.X; x < area.X + area.Width; x++)
                    yield return y * Columns + x;
        }

        internal void Tag(Int32Rect area, string value, bool add)
        {
            if (Workshop) throw new InvalidOperationException("Open a local copy to edit Workshop tags.");
            value = value.Trim();
            if (value.Length == 0 || value.Length > 120) throw new InvalidOperationException("Enter a tag of 1–120 characters.");
            if (Storage.Hash(ImagePath) != guard.Revisions[ImagePath]) throw new IOException("The sheet changed. Refresh the tileset.");
            var edit = new XDocument(metadata);
            var tiles = edit.Root.Element("Tiles");
            var index = Index(tiles, Columns, Rows);
            int tag = Array.FindIndex(names, name => string.Equals(name, value, StringComparison.OrdinalIgnoreCase));
            if (tag < 0)
            {
                if (!add) return;
                tag = names.Length;
                edit.Root.Element("Tags").Add(new XElement("string", value));
            }
            // retain tile order, unused tags, groups and custom fields. other tools can refer to these by index
            foreach (int i in Selection(area))
            {
                XElement tile;
                if (!index.TryGetValue(i, out tile))
                {
                    if (!add) continue;
                    tile = new XElement("TileInfo", new XElement("Column", i % Columns), new XElement("Row", i / Columns));
                    tiles.Add(tile);
                }
                var ids = tile.Element("TagsIndexes");
                if (ids == null) tile.AddFirst(ids = new XElement("TagsIndexes"));
                var found = ids.Elements("int").Where(n => (int)n == tag);
                if (!add) found.Remove();
                else if (!found.Any()) ids.Add(new XElement("int", tag));
            }
            Files.RequirePhysicalPath(SettingsPath);
            Storage.Save(guard, new Dictionary<string, byte[]> { { SettingsPath, Encoding.UTF8.GetBytes(edit.ToString()) } });
            metadata = edit;
            Read();
        }

        internal int[] Stamp(Int32Rect area)
        {
            int start = Selection(area).First();
            int w = area.Width * Size, h = area.Height * Size, stride = Columns * Size;
            var pixels = new int[w * h];
            int offset = (start / Columns * stride + start % Columns) * Size;
            for (int y = 0; y < h; y++) Array.Copy(Pixels, offset + y * stride, pixels, y * w, w);
            return pixels;
        }

        internal Drawing Sandbox()
        {
            var drawing = new Drawing(480, 360) { Grid = Size };
            drawing.Layers.Clear();
            foreach (string role in MapProject.Roles) drawing.Add(role, "");
            drawing.Current = 1;
            return drawing;
        }
    }

    // a single image and overlay, even on a sheet with thousands of cells
    internal sealed class TilePicker : FrameworkElement
    {
        readonly StudioTileset sheet;
        readonly BitmapSource image;
        int left, top;
        internal int Scale { get; private set; }
        internal Int32Rect Area = new Int32Rect(0, 0, 1, 1);
        internal Action<bool> Selected;
        internal int Step { get { return StudioTileset.Size * Scale; } }

        internal TilePicker(StudioTileset sheet)
        {
            this.sheet = sheet;
            image = Storage.Bitmap(sheet.Columns * 8, sheet.Rows * 8, sheet.Pixels);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
            Cursor = Cursors.Cross;
            Zoom(sheet.Columns <= 4 ? 8 : sheet.Columns <= 9 ? 4 : 2);
            MouseLeftButtonDown += (s, e) =>
            {
                var p = e.GetPosition(this);
                left = Math.Max(0, Math.Min(sheet.Columns - 1, (int)p.X / Step));
                top = Math.Max(0, Math.Min(sheet.Rows - 1, (int)p.Y / Step));
                CaptureMouse();
                Select(p);
            };
            MouseMove += (s, e) => { if (IsMouseCaptured) Select(e.GetPosition(this)); };
            MouseLeftButtonUp += (s, e) =>
            {
                if (!IsMouseCaptured) return;
                Select(e.GetPosition(this));
                ReleaseMouseCapture();
                Selected(true);
            };
        }

        internal void Zoom(int scale)
        {
            Scale = Math.Max(1, Math.Min(16, scale));
            Width = Step * sheet.Columns;
            Height = Step * sheet.Rows;
            InvalidateVisual();
        }

        void Select(Point point)
        {
            int x = Math.Max(0, Math.Min(sheet.Columns - 1, (int)point.X / Step));
            int y = Math.Max(0, Math.Min(sheet.Rows - 1, (int)point.Y / Step));
            Area = new Int32Rect(Math.Min(x, left), Math.Min(y, top), Math.Abs(x - left) + 1, Math.Abs(y - top) + 1);
            InvalidateVisual();
            Selected(false);
        }

        protected override void OnRender(DrawingContext dc)
        {
            var bounds = new Rect(0, 0, Width, Height);
            dc.DrawRectangle(Ui.Brush("#373B44"), null, bounds);
            dc.DrawImage(image, bounds);
            var pen = new Pen(Ui.Brush("#60373844"), 1);
            for (int x = Step; x < Width; x += Step) dc.DrawLine(pen, new Point(x + .5, 0), new Point(x + .5, Height));
            for (int y = Step; y < Height; y += Step) dc.DrawLine(pen, new Point(0, y + .5), new Point(Width, y + .5));
            var rect = new Rect(Area.X * Step + 1, Area.Y * Step + 1, Area.Width * Step - 2, Area.Height * Step - 2);
            dc.DrawRectangle(null, new Pen(Ui.Brush("#102F32"), 3), rect);
            dc.DrawRectangle(null, new Pen(Ui.Brush(Ui.Accent), 2), rect);
        }
    }

    internal sealed partial class Shell
    {
        string recentTileset;

        static IEnumerable<string> InstalledTilesets()
        {
            string steam = (string)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
            foreach (string library in SteamInstallations.Libraries(steam))
            {
                string path = Path.Combine(library, "steamapps", "workshop", "content", "1061090");
                if (!Directory.Exists(path)) continue;
                foreach (string folder in Directory.EnumerateDirectories(path))
                    if (File.Exists(Path.Combine(folder, "tileset.png"))) yield return folder;
            }
        }

        void SetTileStamp(StudioTileset sheet, Int32Rect area)
        {
            Editable();
            if (string.Equals(Doc.Path, sheet.ImagePath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Choose Test to try the tiles on a separate canvas.");
            if (D.Layer.Role == "Collision" || D.Layer.Role == "Reference")
            {
                int mid = D.Layers.FindLastIndex(l => l.Role == "Midground" && !l.Locked);
                if (mid < 0) throw new InvalidOperationException("Choose an unlocked artwork layer.");
                SelectLayer(mid);
            }
            if (D.Layer.Locked) throw new InvalidOperationException("Choose an unlocked artwork layer.");
            if (area.Width * 8 > D.W || area.Height * 8 > D.H)
                throw new InvalidOperationException("Choose a smaller stamp or a larger canvas.");
            Tool("Stamp");
            Paint.Stamp = sheet.Stamp(area);
            Paint.StampW = area.Width * 8;
            Paint.StampH = area.Height * 8;
            status.Text = "Stamp   " + Paint.StampW + " × " + Paint.StampH + "   ·   " + D.Layer.Name;
        }

        void TilesetManager(string folder = null, bool test = false)
        {
            if (folder == null)
            {
                if (string.Equals(Path.GetFileName(Doc.Path), "tileset.png", StringComparison.OrdinalIgnoreCase))
                    folder = Path.GetDirectoryName(Doc.Path);
                else if (recentTileset != null && File.Exists(Path.Combine(recentTileset, "tileset.png"))) folder = recentTileset;
                else folder = ProjectPaths(ContentHistory).FirstOrDefault(p => File.Exists(Path.Combine(p, "tileset.png")));
            }
            if (folder == null)
            {
                folder = DirectoryPicker("Choose a tileset folder containing tileset.png");
                if (folder == null) return;
            }
            folder = Path.GetFullPath(folder);
            string imagePath = Path.Combine(folder, "tileset.png");
            if (!File.Exists(imagePath) && File.Exists(Path.Combine(folder, "tileset.xnb")))
            {
                ContentBuild(folder, "Tileset", "recover");
                return;
            }
            var sheet = ReadTileset(folder);
            if (test)
                Add(new Document(sheet.Sandbox(), null) { Title = "Test · " + Path.GetFileName(folder) });
            ShowTileset(sheet, new Int32Rect(0, 0, 1, 1), test);
        }

        StudioTileset ReadTileset(string folder)
        {
            string path = Path.Combine(folder, "tileset.png");
            var tab = docs.FirstOrDefault(d => string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase));
            var sheet = new StudioTileset(folder, tab != null && tab.Dirty ? tab.Data : null);
            recentTileset = folder;
            return sheet;
        }

        void ShowTileset(StudioTileset sheet, Int32Rect selected, bool sandbox)
        {
            string folder = sheet.Root;
            var pane = Ui.Grid("*", "Auto 30 * Auto");
            var top = Ui.Put(pane, new WrapPanel(), 0, 0);
            top.Children.Add(B("Open…", () =>
            {
                string other = DirectoryPicker("Choose a tileset folder containing tileset.png");
                if (other != null) ContentProject(other, "Tileset");
            }));
            top.Children.Add(B("Installed…", () =>
            {
                var options = InstalledTilesets().ToArray();
                if (options.Length == 0) throw new IOException("No installed Workshop items contain tileset.png.");
                string choice = Pick("Installed tilesets", options);
                if (choice != null) ContentProject(choice, "Tileset");
            }, "Use installed Workshop tiles as stamps"));
            top.Children.Add(B("New…", () => NewContentProject("Tileset")));
            var zoom = Ui.Put(pane, Ui.Grid("* Auto Auto Auto", "*"), 0, 1);
            var title = Ui.Put(zoom, Ui.Label(Path.GetFileName(folder), Ui.Text, 12, true), 0, 0);
            title.ToolTip = folder;
            var picker = new TilePicker(sheet)
            {
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Area = selected, ToolTip = "Click a tile or drag a rectangle to select a stamp"
            };
            var scale = Ui.Put(zoom, Ui.Label(picker.Scale + "×", Ui.Muted), 2, 0);
            bool manual = false;
            Ui.Put(zoom, B("−", () => { manual = true; picker.Zoom(picker.Scale / 2); scale.Text = picker.Scale + "×"; }), 1, 0);
            Ui.Put(zoom, B("+", () => { manual = true; picker.Zoom(picker.Scale * 2); scale.Text = picker.Scale + "×"; }), 3, 0);
            Action reload = () =>
            {
                var latest = ReadTileset(folder);
                var area = picker.Area;
                if (area.X + area.Width > latest.Columns || area.Y + area.Height > latest.Rows)
                    area = new Int32Rect(0, 0, 1, 1);
                ShowTileset(latest, area, sandbox);
            };
            top.Children.Add(B("Refresh", reload));
            var viewport = Ui.Put(pane, Ui.Scroll(picker), 0, 2);
            viewport.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            viewport.Background = Ui.Brush(Ui.Dark);
            viewport.MinHeight = 68;
            viewport.SizeChanged += (s, e) =>
            {
                if (manual) return;
                int fit = 8;
                while (fit > 2 && (sheet.Columns * 8 * fit > viewport.ActualWidth ||
                    sheet.Rows * 8 * fit > viewport.ActualHeight)) fit /= 2;
                if (fit == picker.Scale) return;
                picker.Zoom(fit);
                scale.Text = picker.Scale + "×";
            };
            var tools = new StackPanel();
            var lower = Ui.Put(pane, Ui.Scroll(tools), 0, 3);
            lower.MaxHeight = 246;
            pane.SizeChanged += (s, e) => lower.MaxHeight = Math.Max(56, Math.Min(246, pane.ActualHeight - 138));
            var label = Ui.Label("", Ui.Muted);
            label.Height = 26;
            tools.Children.Add(label);
            var action = new WrapPanel();
            tools.Children.Add(action);
            action.Children.Add(B("Use stamp", () => SetTileStamp(sheet, picker.Area), "Paint the selection on the current layer", true));
            action.Children.Add(B("Layer…", () =>
            {
                var choices = Enumerable.Range(0, D.Layers.Count)
                    .Where(i => D.Layers[i].Role != "Collision" && D.Layers[i].Role != "Reference" && !D.Layers[i].Locked)
                    .ToDictionary(i => (i + 1) + "   " + D.Layers[i].Name);
                if (choices.Count == 0) throw new InvalidOperationException("Choose a drawing with an unlocked artwork layer.");
                string target = Pick("Stamp on layer", choices.Keys);
                if (target == null) return;
                SelectLayer(choices[target]);
                SetTileStamp(sheet, picker.Area);
            }));
            if (sandbox)
            {
                action.Children.Add(B("Save…", () => Save(Doc, true), "Save a layered sample"));
                action.Children.Add(B("PNG…", () => Export("png")));
            }
            else action.Children.Add(B("Test", () =>
            {
                Add(new Document(sheet.Sandbox(), null) { Title = "Test · " + Path.GetFileName(folder) });
                ShowTileset(sheet, picker.Area, true);
            }, "Try this selection on a separate 480 × 360 canvas"));
            var edit = new WrapPanel();
            tools.Children.Add(edit);
            if (!sheet.Workshop)
            {
                edit.Children.Add(B("Edit PNG", () => Open(sheet.ImagePath, 1), "Draw on the source atlas"));
                edit.Children.Add(B("Build…", () => ContentBuild(folder, "Tileset", "export")));
                if (!File.Exists(sheet.SettingsPath)) edit.Children.Add(B("Create settings", () =>
                {
                    StudioTileset.CreateSettings(folder);
                    reload();
                }));
                else edit.Children.Add(B("XML", () => EditContentFile(sheet.SettingsPath)));
            }
            var tags = Ui.Grid("* Auto Auto", "*");
            tools.Children.Add(tags);
            var tag = Ui.Put(tags, Ui.Entry(""), 0, 0);
            tag.ToolTip = "Type a tag to find matching tiles or apply it to the selection";
            var chips = new WrapPanel();
            tools.Children.Add(chips);
            Action refresh = null;
            refresh = () =>
            {
                chips.Children.Clear();
                foreach (string name in sheet.Selection(picker.Area).SelectMany(sheet.Tags).Distinct())
                {
                    if (sheet.Workshop) chips.Children.Add(Ui.Label(name));
                    else chips.Children.Add(B(name + "   ×", () =>
                    {
                        sheet.Tag(picker.Area, name, false);
                        refresh();
                    }, "Remove from selected tiles"));
                }
            };
            picker.Selected = commit =>
            {
                var r = picker.Area;
                label.Text = "Tile " + (r.X + 1) + ", " + (r.Y + 1) + "    ·    " + r.Width * 8 + " × " + r.Height * 8 + " px";
                if (!commit) return;
                refresh();
                if (!string.Equals(Doc.Path, sheet.ImagePath, StringComparison.OrdinalIgnoreCase) && (!Doc.Map || !Doc.Project.Provider))
                    Try(() => SetTileStamp(sheet, picker.Area));
            };
            Ui.Put(tags, B("Find", () =>
            {
                int after = picker.Area.Y * sheet.Columns + picker.Area.X;
                var matches = sheet.Find(tag.Text.Trim()).ToArray();
                if (matches.Length == 0) { status.Text = "No matching tile tags"; return; }
                int index = matches.FirstOrDefault(i => i > after);
                if (index <= after) index = matches[0];
                picker.Area = new Int32Rect(index % sheet.Columns, index / sheet.Columns, 1, 1);
                picker.InvalidateVisual();
                viewport.ScrollToHorizontalOffset(picker.Area.X * picker.Step);
                viewport.ScrollToVerticalOffset(picker.Area.Y * picker.Step);
                picker.Selected(true);
            }, "Find next tagged tile"), 1, 0);
            if (!sheet.Workshop) Ui.Put(tags, B("Add tag", () =>
            {
                sheet.Tag(picker.Area, tag.Text, true);
                tag.Text = "";
                refresh();
            }, "Save this tag on the selected tiles"), 2, 0);
            picker.Selected(false);
            refresh();
            ShowInspector(sandbox ? "Test tileset" : "Tileset manager", pane);
            if (sandbox && picker.Area.Width <= 60 && picker.Area.Height <= 45) SetTileStamp(sheet, picker.Area);
        }
    }
}
