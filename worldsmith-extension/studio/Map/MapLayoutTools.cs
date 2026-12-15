using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using Bitmap = System.Drawing.Bitmap;
using Rectangle = System.Drawing.Rectangle;
using System.Drawing.Imaging;
using AtlasLayout = MegaMappingExpansion.MapLayout;

namespace WorldsmithExtension.Studio
{
    internal sealed class LayoutCopy
    {
        internal readonly Layout Target;
        internal readonly bool Legacy;
        internal readonly string FileName;

        internal LayoutCopy(string format, int screens, int width, int columns, int rows, string resolutions, string links,
            string image = "level+")
        {
            Legacy = format == "Legacy level+";
            bool pixel = format == "MME atlas" || format == "MME strip";
            bool strip = format == "Native strip" || format == "MME strip";
            if (!Legacy && !pixel && format != "Native strip" && format != "Native atlas") throw new IOException("Unknown collision layout.");
            int side = Layout.AtlasSide(screens);
            if (!pixel) width = 60;
            Target = new Layout { Version = pixel ? 2 : 1, Screens = screens, Side = Legacy ? columns : side,
                Columns = strip ? 1 : pixel || Legacy ? columns : side, Rows = strip ? screens : pixel || Legacy ? rows : side,
                Image = pixel ? image : "level+", CellWidth = width, CellHeight = width * 3 / 4, Source = strip ? "strip" : "atlas" };
            if (Legacy && (rows != columns || rows < 1)) throw new IOException("Use a square grid for legacy level+.");
            if (pixel && image != "level" && image != "level+") throw new IOException("Choose level or level+.");
            FileName = Legacy || pixel ? Target.Image + ".png" : strip ? "visual_level.png" : "level.png";
            if (pixel)
                foreach (string line in Lines(resolutions))
                {
                    var fields = Words(line.Replace('x', ' ').Replace('×', ' '));
                    int room, w, h;
                    if (fields.Length != 3 || !Int32.TryParse(fields[0], out room) || !Int32.TryParse(fields[1], out w) ||
                        !Int32.TryParse(fields[2], out h) || w * 3L != h * 4L || Target.Resolutions.ContainsKey(room - 1))
                        throw new IOException("Use one resolution per line, for example 3 120x90.");
                    Target.Resolutions.Add(room - 1, w);
                }
            foreach (string line in Lines(links))
            {
                var fields = Words(line);
                int from, to;
                if (fields.Length != 3 || !Int32.TryParse(fields[0], out from) || !Int32.TryParse(fields[2], out to))
                    throw new IOException("Use one link per line, for example 3 right 5.");
                Target.Links.Add(Tuple.Create(from, fields[1], to));
            }
            Target.Validate();
        }

        static string[] Lines(string text) { return text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Where(t => !String.IsNullOrWhiteSpace(t)).ToArray(); }
        static string[] Words(string line) { return line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); }

        // old square atlases and native strips can have spare cells. use the image to find the first room
        static AtlasLayout Grid(Layout layout, Bitmap image, bool legacy)
        {
            var grid = layout.PixelLayout();
            if (layout.Pixel)
            {
                Collision.ValidatePixel(image, layout);
                return grid;
            }
            if (legacy) grid.Source = "atlas";
            grid.Columns = image.Width / 60;
            grid.Rows = image.Height / 45;
            if (image.Width % 60 != 0 || image.Height % 45 != 0 || (long)grid.Columns * grid.Rows < grid.Screens ||
                grid.Source == "strip" && grid.Columns != 1)
                throw new IOException("Collision must contain a complete 60 × 45 cell for every room.");
            if (grid.Source == "strip") grid.Screens = grid.Rows;
            return grid;
        }

        static void Transfer(Bitmap image, Rectangle region, int[] pixels, bool write)
        {
            var data = image.LockBits(region, write ? ImageLockMode.WriteOnly : ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < region.Height; y++)
                {
                    var line = IntPtr.Add(data.Scan0, y * data.Stride);
                    if (write) Marshal.Copy(pixels, y * region.Width, line, region.Width);
                    else Marshal.Copy(line, pixels, y * region.Width, region.Width);
                }
            }
            finally { image.UnlockBits(data); }
        }

        static int[] ReadCell(Bitmap map, AtlasLayout layout, int room, Bitmap sizes)
        {
            int x, y;
            layout.Origin(room, out x, out y);
            var pixels = new int[layout.CellWidth * layout.CellHeight];
            Transfer(map, new Rectangle(x, y, layout.CellWidth, layout.CellHeight), pixels, false);
            if (sizes == null) return pixels;
            var expanded = new int[480 * 360];
            using (var sample = new Bitmap(62, 47, PixelFormat.Format32bppArgb))
            {
                Transfer(sample, new Rectangle(1, 1, 60, 45), pixels, true);
                foreach (var cell in LegacyCollision.LegacyCells(sample, sizes, x, y))
                    for (int j = cell.Bounds.Top; j < cell.Bounds.Bottom; j++)
                        for (int i = cell.Bounds.Left; i < cell.Bounds.Right; i++)
                            expanded[j * 480 + i] = cell.Colour.ToArgb();
            }
            return expanded;
        }

        static int[] Resize(int[] raw, int from, int width, int logical, int room)
        {
            // decimation must preserve every block, even with a per-room override
            int step = from / logical;
            if (step > 1)
                for (int y = 0; y < from * 3 / 4; y++)
                    for (int x = 0; x < from; x++)
                    {
                        int a = raw[y * from + x], b = raw[(y / step * step) * from + x / step * step];
                        if (a != b && MegaMappingExpansion.CollisionXnb.Colour((uint)a) != MegaMappingExpansion.CollisionXnb.Colour((uint)b))
                            throw new IOException("Room " + (room + 1) + " loses collision at " + x * 480 / from + ", " + y * 480 / from +
                                ". Choose a finer resolution or remove its override.");
                    }
            if (from == width) return raw;
            var output = new int[width * width * 3 / 4];
            for (int y = 0; y < width * 3 / 4; y++)
                for (int x = 0; x < width; x++)
                    output[y * width + x] = raw[(y * from / width) * from + x * from / width];
            return output;
        }

        internal static int[] LegacyRoom(string root, Layout layout, int room)
        {
            string path = Path.Combine(root, "sizes.png");
            using (var image = new Bitmap(Path.Combine(root, "level+.png")))
            using (var sizes = File.Exists(path) ? new Bitmap(path) : null)
            {
                var pixels = ReadCell(image, Grid(layout, image, true), room, sizes);
                return Resize(pixels, sizes == null ? 60 : 480, 480, 480, room);
            }
        }

        void Repack(string output, Bitmap source, AtlasLayout input, Bitmap sizes, int count, CancellationToken token)
        {
            var grid = Target.PixelLayout();
            using (var result = new Bitmap(grid.ImageWidth, grid.ImageHeight, PixelFormat.Format32bppArgb))
            {
                for (int room = 0; room < Math.Min(count, grid.Screens); ++room)
                {
                    token.ThrowIfCancellationRequested();
                    var raw = ReadCell(source, input, room, sizes);
                    var cell = Resize(raw, sizes == null ? input.CellWidth : 480, grid.CellWidth, grid.Width(room), room);
                    int x, y;
                    grid.Origin(room, out x, out y);
                    Transfer(result, new Rectangle(x, y, grid.CellWidth, grid.CellHeight), cell, true);
                }
                if (Target.Pixel) Collision.ValidatePixel(result, Target);
                Collision.Png(result, output);
            }
        }

        static bool Replaced(string file, bool legacy)
        {
            string name = file.ToLowerInvariant();
            return legacy && (name == "sizes.png" || name == "sizes.xnb") ||
                new[] { "level.png", "visual_level.png", "level+.png", "level.xnb", "visual_level.xnb", "level+.xnb" }.Contains(name);
        }

        static string Layers(string root) { return Path.Combine(root, ".worldsmith-extension", "studio"); }

        static string Revision(string root, CancellationToken token)
        {
            string layers = Layers(root);
            Files.RequirePhysicalPath(layers);
            return Files.SourceFingerprint(root, token) + (Directory.Exists(layers) ? Files.ContentFingerprint(layers, token) : "");
        }

        static void CopyFiles(string root, string stage, bool legacy, CancellationToken token)
        {
            foreach (string folder in Files.SourceDirectories(root))
                if (BuildInputs.Include(Files.Relative(root, folder) + "/asset.png"))
                    Directory.CreateDirectory(BuildInputs.Inside(stage, Files.Relative(root, folder)));
            var files = Files.Sources(root).Where(f => !Replaced(Files.Relative(root, f), legacy) && BuildInputs.Include(Files.Relative(root, f)));
            string layers = Layers(root);
            if (Directory.Exists(layers)) files = files.Concat(Files.Sources(layers));
            foreach (string file in files)
            {
                token.ThrowIfCancellationRequested();
                string path = BuildInputs.Inside(stage, Files.Relative(root, file));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.Copy(file, path);
                if (Files.Hash(path) != Files.Hash(file)) throw new IOException("A map file changed during copying. Retry.");
            }
        }

        void WriteMetadata(string root, string stage, int oldCount)
        {
            string config = Path.Combine(root, "worldsmith-extension.xml");
            var editor = File.Exists(config) ? Files.Xml(config) : new XDocument(new XElement("WorldsmithExtension"));
            editor.Root.SetAttributeValue("collisionSource", Target.Source);
            Files.Text(Path.Combine(stage, "worldsmith-extension.xml"), editor.ToString());
            string settings = Path.Combine(stage, "props", "mega-mapping-expansion", "scene.xml");
            if (File.Exists(settings))
            {
                var xml = Files.Xml(settings);
                var options = xml.Root.Element("Options");
                if (options != null && (int?)options.Attribute("expectedScreens") == oldCount && oldCount != Target.Screens)
                {
                    options.SetAttributeValue("expectedScreens", Target.Screens);
                    Files.Text(settings, xml.ToString());
                }
            }
            Target.SaveMetadata(stage);
            var checkedLayout = Layout.Read(stage, Target.Screens);
            if (Collision.LegacyLayout(stage, checkedLayout, false) != Legacy || checkedLayout.Screens != Target.Screens ||
                checkedLayout.Pixel != Target.Pixel || checkedLayout.Source != Target.Source)
                throw new IOException("The converted layout failed to reopen.");
        }

        internal void Create(string root, string destination, CancellationToken token)
        {
            string output = Path.GetFullPath(destination).TrimEnd('\\');
            Files.PrepareOutput(root, output);
            if (File.Exists(output) || Directory.Exists(output)) throw new IOException("Choose a new folder for the converted map.");
            token.ThrowIfCancellationRequested();
            string revision = Revision(root, token);
            int fallback = Collision.SourceScreens(root);
            var original = Layout.Read(root, fallback == 0 ? 1 : fallback);
            bool legacy = Collision.LegacyLayout(root, original);
            if (Legacy && !legacy) throw new IOException("Keep legacy sizes only on an existing More Block Sizes map.");
            string name = legacy || original.Pixel ? original.Image + ".png" : original.Source == "atlas" ? "level.png" : "visual_level.png";
            string source = Path.Combine(root, name);
            string sizes = Path.Combine(root, "sizes.png");
            if (legacy && !File.Exists(sizes) && File.Exists(Path.Combine(root, "sizes.xnb")))
                throw new IOException("Recover sizes.png in a working copy before converting this map.");
            string shapes = Path.Combine(root, MapProject.Slopes);
            if (!Target.Pixel && original.Pixel && File.Exists(shapes) && Files.Xml(shapes).Root.HasElements)
                throw new IOException("This map has MME slope shapes. Choose an MME layout to keep them.");
            string parent = Path.GetDirectoryName(output);
            string id = ".studio-layout-" + Guid.NewGuid().ToString("N");
            string stage = Path.Combine(parent, id);
            Files.PrepareOutput(root, stage);
            if (Directory.Exists(stage)) throw new IOException("The temporary folder is already in use.");
            Directory.CreateDirectory(stage);
            try
            {
                using (var bitmap = File.Exists(source) ? new Bitmap(source) : null)
                using (var legacySizes = legacy && File.Exists(sizes) ? new Bitmap(sizes) : null)
                {
                    if (bitmap == null && Directory.EnumerateFiles(root).Any(f => Replaced(Path.GetFileName(f), true)))
                        throw new IOException("Restore the selected collision source before changing layout.");
                    var input = bitmap == null ? null : Grid(original, bitmap, legacy);
                    Repack(Path.Combine(stage, FileName), bitmap, input, Legacy ? null : legacySizes, bitmap == null ? 0 : original.Screens, token);
                    if (Legacy)
                    {
                        if (legacySizes != null) Repack(Path.Combine(stage, "sizes.png"), legacySizes, input, null, original.Screens, token);
                        // the original game looks for level.png before the legacy mod reads level+
                        using (var blank = new Bitmap(Target.Side * 60, Target.Side * 45)) Collision.Png(blank, Path.Combine(stage, "level.png"));
                    }
                }
                CopyFiles(root, stage, legacy, token);
                WriteMetadata(root, stage, original.Screens);
                if (revision != Revision(root, token)) throw new IOException("Map changed during conversion. Retry with the saved project.");
                token.ThrowIfCancellationRequested();
                Files.RequirePhysicalPath(stage);
                Files.RequirePhysicalPath(output);
                Directory.Move(stage, output);
            }
            finally
            {
                if (Directory.Exists(stage) && String.Equals(Path.GetDirectoryName(Path.GetFullPath(stage)), parent, StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(stage) == id)
                {
                    Files.RequirePhysicalPath(stage);
                    Files.ContentEntries(stage).ToArray();
                    Directory.Delete(stage, true);
                }
            }
        }
    }

    internal sealed partial class Shell
    {
        void MapLayoutTools()
        {
            RequireMap();
            var doc = Doc;
            var map = doc.Project;
            if (map.Provider) throw new IOException("Open an EDITABLE_SOURCE copy to change the collision layout.");
            if (doc.Session.Dirty) throw new IOException("Save your map before copying the collision layout.");
            RequireSavedContent(map.Root);
            var original = map.Layout;
            bool legacy = map.LegacyCollision;
            string start = legacy ? "MME atlas" : (original.Pixel ? "MME " : "Native ") + original.Source;
            var kinds = new List<string> { "Native atlas", "Native strip", "MME atlas", "MME strip" };
            var form = Ui.Grid("145 *", "Auto 34 34 34 34 * * 36 Auto Auto");
            Ui.Put(form, Ui.Label(map.Title + "   ·   " + map.Count + " rooms   ·   " + Path.GetFileName(map.CollisionPath), Ui.Accent, 13, true), 0, 0, 2);
            Ui.Put(form, Ui.Label("Screens"), 0, 1);
            var screens = Ui.Put(form, Ui.Entry(map.Count.ToString()), 1, 1);
            Ui.Put(form, Ui.Label("Collision layout"), 0, 2);
            var format = Ui.Put(form, new ComboBox { ItemsSource = kinds, SelectedItem = start, Margin = new Thickness(2) }, 1, 2);
            Ui.Put(form, Ui.Label("Pixels per room"), 0, 3);
            var cell = Ui.Put(form, new ComboBox { ItemsSource = new[] { "60 × 45", "120 × 90", "240 × 180", "480 × 360" },
                SelectedIndex = Array.IndexOf(new[] { 60, 120, 240, 480 }, legacy ? 480 : original.CellWidth), Margin = new Thickness(2) }, 1, 3);
            Ui.Put(form, Ui.Label("Columns × rows"), 0, 4);
            var dimensions = Ui.Put(form, Ui.Grid("* Auto * Auto", "*"), 1, 4);
            int gridWidth = original.Pixel ? original.Columns : original.Side;
            int gridHeight = original.Pixel ? original.Rows : original.Side;
            if (map.Count > gridWidth * gridHeight && (legacy || original.Pixel && original.Source == "atlas"))
            {
                if (legacy) gridWidth = gridHeight = (int)Math.Ceiling(Math.Sqrt(map.Count));
                else gridHeight = (map.Count + gridWidth - 1) / gridWidth;
            }
            var columns = Ui.Put(dimensions, Ui.Entry(gridWidth.ToString()), 0, 0);
            Ui.Put(dimensions, Ui.Label("×"), 1, 0);
            var rows = Ui.Put(dimensions, Ui.Entry(gridHeight.ToString()), 2, 0);
            Ui.Put(dimensions, B("Fit", () =>
            {
                int count = Ui.Int(screens.Text, 1, 4096);
                int side = (int)Math.Ceiling(Math.Sqrt(count));
                columns.Text = side.ToString();
                rows.Text = ((string)format.SelectedItem == "Legacy level+" ? side : (count + side - 1) / side).ToString();
            }), 3, 0);
            Ui.Put(form, Ui.Label("Room overrides\n3 120x90"), 0, 5);
            var resolutions = Ui.Put(form, Ui.Entry(String.Join("\n", original.Resolutions.OrderBy(p => p.Key)
                .Select(p => (p.Key + 1) + " " + p.Value + "x" + p.Value * 3 / 4))), 1, 5);
            Ui.Put(form, Ui.Label("Side links\n3 right 5"), 0, 6);
            var links = Ui.Put(form, Ui.Entry(String.Join("\n", original.Links.Select(l => l.Item1 + " " + l.Item2 + " " + l.Item3))), 1, 6);
            foreach (var box in new[] { resolutions, links })
            {
                box.AcceptsReturn = true;
                box.VerticalContentAlignment = VerticalAlignment.Top;
                box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            }
            Ui.Put(form, Ui.Label("New folder name"), 0, 7);
            var name = Ui.Put(form, Ui.Entry(Path.GetFileName(map.Root) + "-layout"), 1, 7);
            var message = Ui.Put(form, Ui.Label("", Ui.Muted), 0, 8, 2);
            message.TextWrapping = TextWrapping.Wrap;
            message.Margin = new Thickness(6, 8, 6, 8);
            var actions = Ui.Put(form, Ui.Row(), 1, 9);
            var modal = Ui.Dialog(this, "Screen count and resolution", form, 570, 522);
            modal.MinHeight = Math.Min(445, modal.Height);
            var cancellation = new CancellationTokenSource();
            var token = cancellation.Token;
            bool running = false;
            string completed = null;
            LayoutCopy plan = null;
            actions.Children.Add(B("Cancel", () => { if (running) cancellation.Cancel(); else modal.Close(); }));
            var submit = B("Create copy…", async () =>
            {
                if (running || plan == null) return;
                running = true;
                try
                {
                    if (doc.Session.Dirty) throw new IOException("Save all changes before copying the project.");
                    string parent = DirectoryPicker("Choose where to create " + name.Text);
                    if (parent == null) return;
                    string path = Path.Combine(parent, name.Text);
                    if (plan.Target.Screens < map.Count && MessageBox.Show(modal,
                        "The copy will only include collision for rooms 1–" + plan.Target.Screens + ". Review your scene and ending references afterwards.",
                        "Reduce screen count?", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
                    foreach (UIElement element in form.Children)
                        if (element != actions && element != message) element.IsEnabled = false;
                    message.Text = "Checking the saved map and copying room data…";
                    await DrainIdleTest(true, token);
                    await Task.Run(() => plan.Create(map.Root, path, token), token);
                    completed = path;
                }
                catch (OperationCanceledException) { message.Text = "Cancelled"; }
                catch (Exception e) { message.Text = e.GetBaseException().Message; }
                finally
                {
                    foreach (UIElement element in form.Children) element.IsEnabled = true;
                    dimensions.IsEnabled = (string)format.SelectedItem == "MME atlas" || (string)format.SelectedItem == "Legacy level+";
                    resolutions.IsEnabled = cell.IsEnabled = ((string)format.SelectedItem).StartsWith("MME");
                    running = false;
                    if (completed != null || token.IsCancellationRequested) modal.Close();
                }
            }, "Copy the saved project and open the new layout", true);
            actions.Children.Add(submit);
            Action preview = () =>
            {
                try
                {
                    string kind = (string)format.SelectedItem;
                    bool mme = kind.StartsWith("MME");
                    dimensions.IsEnabled = kind == "MME atlas" || kind == "Legacy level+";
                    cell.IsEnabled = resolutions.IsEnabled = mme;
                    int count = Ui.Int(screens.Text, 1, 4096);
                    string folder = name.Text;
                    if (String.IsNullOrWhiteSpace(folder) || folder.EndsWith(".") || folder.Trim() != folder ||
                        folder.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new IOException("Enter a new folder name.");
                    plan = new LayoutCopy(kind, count, 60 << cell.SelectedIndex, dimensions.IsEnabled ? Ui.Int(columns.Text, 1, 4096) : 1,
                        dimensions.IsEnabled ? Ui.Int(rows.Text, 1, 4096) : count, resolutions.Text, links.Text, original.Image);
                    var target = plan.Target.PixelLayout();
                    message.Text = plan.FileName + "   ·   " + target.ImageWidth + " × " + target.ImageHeight + "   ·   " +
                        (plan.Legacy ? "Keeps More Block Sizes" : legacy ? "Converts legacy cells to pixels. Check slopes in play." :
                        !File.Exists(map.CollisionPath) ? "Creates a blank collision image" : "Original map stays in place");
                    if (count > original.Screens)
                        message.Text += "\nRooms " + (original.Screens + 1) + "–" + count + " start with empty collision.";
                    if (count < map.Count)
                        message.Text += "\nRooms above " + count + " won't have collision in the copy.";
                    submit.IsEnabled = true;
                }
                catch (Exception e) { plan = null; submit.IsEnabled = false; message.Text = e.Message; }
            };
            foreach (var field in new[] { screens, columns, rows, resolutions, links, name }) field.TextChanged += (s,e) => preview();
            format.SelectionChanged += (s,e) => preview();
            cell.SelectionChanged += (s,e) => preview();
            modal.Closing += (s,e) => { if (running) { e.Cancel = true; cancellation.Cancel(); } };
            preview();
            using (cancellation) modal.ShowDialog();
            if (completed != null) Open(completed, Math.Min(map.Screen, plan.Target.Screens));
        }
    }
}
