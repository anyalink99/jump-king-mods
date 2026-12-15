using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Linq;
using System.IO;
using System.Xml.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        void RequireMap()
        {
            if (!Doc.Map)
                throw new InvalidOperationException("Open a map folder or a source project first.");
        }

        void CreateMap()
        {
            var v = Ui.Ask(this, "Create map", "Map title", "New map", "Screen count", "10", "Collision width", "60|120|240|480");
            if (v == null)
                return;
            string root = DirectoryPicker("Choose an empty project folder");
            if (root == null)
                return;
            MapProject.Create(root, v[0], Ui.Int(v[1], 1, 4096), int.Parse(v[2]));
            Open(root, 1);
        }

        void ProjectFiles()
        {
            RequireMap();
            BrowseAssets();
        }

        void RefreshObjects()
        {
            var map = Doc.Project;
            try
            {
                map.Objects = NativeObjects.ScanDraft(map.Root, map.Screen, D.Texts, path => PreviewTextures.Staged(Doc, path) != null);
            }
            catch (InvalidDataException ex)
            {
                status.Text = ex.Message;
            }
        }

        void ScenePanel()
        {
            ObjectBrowser();
        }

        void Place(string kind, int x, int y, int x2, int y2)
        {
            RequireMap();
            var map = Doc.Project;
            if (kind=="Catalog") { DropCatalog(x,y,x2,y2); return; }
            if (kind == "Inspect")
            {
                DragObject(x, y, x2 - x, y2 - y);
                return;
            }

            if (kind == "Prop" || kind == "Sound")
            {
                string root = kind == "Prop" ? map.FileAt("props/textures") : map.Root;
                if (!Directory.Exists(root))
                    throw new InvalidOperationException("Create a native prop first.");
                var paths = Files.Sources(root).Where(p => kind == "Prop" ? p.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(p) == root : p.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase)).Select(p => Files.Relative(root, p).Replace('\\', '/'));
                string selected = Pick("Place " + kind, paths);
                if (selected == null)
                    return;
                Change(d =>
                {
                    if (kind == "Prop")
                        map.PlaceProp(d, Path.GetFileNameWithoutExtension(selected), x, y);
                    else
                        map.SceneEdit(d, a => a.Place(map.Screen, kind, x, y, x2, y2, selected));
                });
            }
            else
                Change(d => map.SceneEdit(d, a => a.Place(map.Screen, kind, x, y, x2, y2, "")));
        }

        void DragObject(int x, int y, int dx, int dy)
        {
            var map = Doc.Project;
            var items = ScenePlacements.Items(D.Texts[MapProject.Scene], map.Screen);
            for (int i = items.Length - 1; i >= 0; i--)
            {
                var e = items[i].Element("Reveal") ?? items[i];
                int a, b, w, h;
                var p = ((string)e.Attribute("position") ?? (string)e.Attribute("rect") ?? "").Split(',');
                if (p.Length < 2 || !int.TryParse(p[0], out a) || !int.TryParse(p[1], out b))
                    continue;
                if (p.Length == 4 && int.TryParse(p[2], out w) && int.TryParse(p[3], out h) ? x >= a && x < a + w && y >= b && y < b + h : Math.Abs(x - a) < 10 && Math.Abs(y - b) < 10)
                {
                    Change(d => map.SceneEdit(d, scene => scene.Change(map.Screen, new[] { i }, item => ScenePlacements.Translate(item, dx, dy))));
                    return;
                }
            }

            var document = MapProject.Parse(D.Texts[map.Props]);
            foreach (var prop in document.Descendants("PropData").Reverse())
            {
                var pos = prop.Element("Position");
                if (pos == null)
                    continue;
                int a = (int)pos.Element("X"), b = (int)pos.Element("Y");
                var obj = map.Objects.FirstOrDefault(o => o.Kind == "Prop" && o.Name == (string)prop.Element("type") && o.Position == a + "," + b);
                int width = 12, height = 12;
                if (obj != null && File.Exists(obj.Image))
                {
                    var src = Storage.Open(obj.Image);
                    width = src.W / obj.Columns;
                    height = src.H / obj.Rows;
                }

                if (x < a || y < b || x >= a + width || y >= b + height)
                    continue;
                var xml = MapProject.Parse(D.Texts[MapProject.Scene]);
                var linked = xml.Descendants("Screen").Where(s => (int? )s.Attribute("number") == map.Screen).Elements("Prop").Where(e => (string)e.Attribute("type") == (string)prop.Element("type") && (string)e.Attribute("position") == a + "," + b).ToArray();
                if (linked.Length > 0 && (obj == null || obj.Duplicate))
                    throw new InvalidOperationException("Resolve duplicate controller positions before moving this prop.");
                foreach (var e in linked)
                    e.SetAttributeValue("position", (a + dx) + "," + (b + dy));
                pos.SetElementValue("X", a + dx);
                pos.SetElementValue("Y", b + dy);
                Change(d =>
                {
                    d.Texts[map.Props] = document.ToString(SaveOptions.DisableFormatting);
                    if (linked.Length > 0)
                        d.Texts[MapProject.Scene] = xml.ToString(SaveOptions.DisableFormatting);
                });
                return;
            }

            status.Text = "Drag a direct placement or prop. Edit shared transforms in Linked objects.";
        }

        void Hit(int x, int y)
        {
            var items = ScenePlacements.Items(D.Texts[MapProject.Scene], Doc.Project.Screen);
            for (int i = items.Length - 1; i >= 0; i--)
            {
                var e = items[i].Element("Reveal") ?? items[i];
                int a, b, w, h;
                var p = ((string)e.Attribute("position") ?? (string)e.Attribute("rect") ?? "").Split(',');
                if (p.Length < 2 || !int.TryParse(p[0], out a) || !int.TryParse(p[1], out b))
                    continue;
                if (p.Length == 4 && int.TryParse(p[2], out w) && int.TryParse(p[3], out h) ? x >= a && x < a + w && y >= b && y < b + h : Math.Abs(x - a) < 10 && Math.Abs(y - b) < 10)
                {
                    Inspect(i);
                    return;
                }
            }

            foreach (var obj in Doc.Project.Index(D).Items)
            {
                int a, b;
                string[] p = ((string)obj.Guide.Attribute("position") ?? "").Split(',');
                if (p.Length == 2 && int.TryParse(p[0], out a) && int.TryParse(p[1], out b) && Math.Abs(x - a) < 10 && Math.Abs(y - b) < 10)
                {
                    SourceItem(obj);
                    return;
                }
            }
        }

        void Inspect(int index)
        {
            var map = Doc.Project;
            var item = ScenePlacements.Items(D.Texts[MapProject.Scene], map.Screen)[index];
            var direct = new CanvasObject
            {
                Source = MapProject.Scene,
                Element = item,
                Kind = item.Name.LocalName,
                Id = (string)item.Attribute("id")
            };
            var model = View.Objects.FirstOrDefault(o => o.Key == direct.Key);
            if (model != null)
                View.Select(model, false);
            else
                PlacementFields(direct, index);
        }

        void CopyObjects(int[] indices)
        {
            var map = Doc.Project;
            var v = Ui.Ask(this, "Copy " + indices.Length + " placement(s)", "First screen", "1", "Last screen", map.Count.ToString());
            if (v == null)
                return;
            int first = Ui.Int(v[0], 1, map.Count), last = Ui.Int(v[1], first, map.Count);
            Change(d =>
            {
                for (int n = first; n <= last; n++)
                    if (n != map.Screen)
                        map.SceneEdit(d, a => a.CopyTo(map.Screen, indices, n));
            });
        }

        CanvasObject NativePlacement(NativeObject obj)
        {
            var map = Doc.Project;
            var same = map.Objects.Where(o => o.Name == obj.Name && o.File == obj.File).ToList();
            int index = same.FindIndex(o => o.Position == obj.Position && o.Index == obj.Index);
            if (index < 0)
                throw new InvalidOperationException("The placement changed. Reopen Native objects.");
            return View.CurrentScene.Items.Where(i => i.Source == obj.File && i.Id == obj.Name).Skip(index).FirstOrDefault();
        }

        void PlayOnEntry(NativeObject obj)
        {
            var placement = NativePlacement(obj);
            Change(d => ObjectActions.OnEnter(Doc.Project, d, obj, placement == null ? null : placement.Selector));
            status.Text = obj.Name + "   ·   Play once on entry";
            View.Enter(obj.Screen);
            View.Refresh();
        }

        void Native()
        {
            RequireMap();
            var map = Doc.Project;
            RefreshObjects();
            var items = new StackPanel();
            foreach (var obj in map.Objects)
            {
                var row = Ui.Grid("* Auto Auto Auto Auto", "32");
                if (obj.Animation)
                    Ui.Put(row, B("Play once on entry", () => PlayOnEntry(obj)), 4, 0);
                Ui.Put(row, Ui.Label(obj.ToString()), 0, 0);
                if (obj.Image != null)
                {
                    if (obj.Animation)
                        Ui.Put(row, B("Animate", () => Control(obj, "Edit animation")), 1, 0);
                    Ui.Put(row, B("Artwork", () => Control(obj, "Open artwork")), 2, 0);
                }

                Ui.Put(row, B("Controller", () => Control(obj, "Add controller")), 3, 0);
                items.Children.Add(row);
            }

            if (items.Children.Count == 0)
                items.Children.Add(Ui.Label("No native objects on this screen.", Ui.Muted));
            Dock("Native objects   /   " + map.Screen, Ui.Scroll(items));
        }

        void Control(NativeObject obj, string choice = null)
        {
            var map = Doc.Project;
            if (map.Screen != obj.Screen)
                throw new IOException("Reopen Native objects for this room.");
            if (choice == null)
            {
                var selected = NativePlacement(obj);
                if (selected != null)
                {
                    View.Select(selected, false);
                    return;
                }

                choice = "Add controller";
            }

            if (choice == "Edit placement file")
            {
                Xml(obj.File);
                return;
            }

            if (choice == "Open artwork" || choice == "Edit animation")
            {
                byte[] staged = obj.Image == null ? null : PreviewTextures.Staged(Doc, obj.Image);
                if (staged == null && !File.Exists(obj.Image))
                    throw new InvalidOperationException("No editable PNG for this object.");
                if (choice == "Open artwork")
                {
                    if (staged == null)
                        Open(obj.Image, 1);
                    else
                        Add(new Document(PreviewTextures.Open(staged), null) { Title = obj.Name, SheetSource = new NativeObject { Image = obj.Image, Name = obj.Name } });
                    return;
                }

                var existing = docs.FirstOrDefault(d => d.SheetSource != null && d.SheetSource.Image == obj.Image);
                if (existing != null)
                {
                    Switch(existing);
                    return;
                }

                var sprite = Animation.Split(staged == null ? Storage.Open(obj.Image) : PreviewTextures.Open(staged), obj.Columns, obj.Rows);
                if (obj.Seconds != null)
                    for (int f = 0; f < Math.Min(sprite.Count, obj.Seconds.Length); f++)
                        sprite.Times[f] = Math.Max(1, Math.Min(60000, (int)Math.Round(obj.Seconds[f] * 1000)));
                var tab = new Document(sprite, null)
                {
                    Title = obj.Name + "   /   animation",
                    SheetSource = obj
                };
                tab.Watch(obj.Image);
                Add(tab);
                return;
            }

            var placement = NativePlacement(obj);
            if (placement != null && placement.Selector != null)
            {
                OpenObjectSource(placement.Selector);
                return;
            }

            var fields = new SceneFields();
            fields.Field("ID", ObjectActions.FreeId(D.Texts[MapProject.Scene], "control" + map.Screen + "_" + (map.Objects.IndexOf(obj) + 1)));
            if (obj.Animation)
            {
                fields.Field("Start on", "screenEnter|load|firstEnter|event");
                fields.Field("Playback", "once|loop|pingpong|manual");
                fields.Field("Pass", "native|background|midground|world|behindProps|aboveProps|behindPlayer|abovePlayer|surface|foreground|composite");
                fields.Field("Speed", "1");
                fields.Field("Blend", "normal|alpha|add|multiply|screen");
                if (obj.Kind == "ScrollingImage")
                    fields.Field("Reset scrolling", "Yes|No");
            }

            if (obj.Animation || obj.Kind == "Npc")
            {
                fields.Field("Tint", "#ffffff");
                fields.Field("Offset", "0,0");
            }

            if (obj.Kind != "Item")
                fields.Field("Opacity", "1");
            FieldsDock("Controller   /   " + obj.Name, fields, () =>
            {
                var node = obj.Controller(fields.Read("ID"), fields.Read("Start on"), fields.Read("Playback"), fields.Read("Pass"), fields.Read("Tint"), fields.Read("Opacity"), fields.Read("Speed"), fields.Read("Offset"), fields.Read("Blend"), fields.Read("Reset scrolling") == "Yes");
                Change(d => map.SceneEdit(d, a => a.InsertNative(node)));
            });
        }

        void Xml(string key)
        {
            RequireMap();
            if (!Doc.Project.Xml.ContainsKey(key))
                throw new InvalidOperationException("This file is not part of the current draft. Open it through Project files.");
            var owner = Doc;
            string original = D.Texts[key];
            SourcePane(key, original, value =>
            {
                if (MapProject.Parse(value).Root.Name != MapProject.Parse(D.Texts[key]).Root.Name)
                    throw new InvalidDataException("Keep the original root element.");
                if (key == MapProject.Scene)
                    ScenePlacements.Parse(value);
                if (owner.Data.Texts[key] != original)
                    throw new IOException("The draft changed. Reopen this source.");
                owner.Edit(d => d.Texts[key] = value);
                Update();
            });
        }

        void TextDialog(string title, string text, Action<string> apply)
        {
            var dock = new DockPanel();
            var actions = Ui.Row();
            DockPanel.SetDock(actions, System.Windows.Controls.Dock.Bottom);
            dock.Children.Add(actions);
            var box = Ui.Entry(text);
            box.AcceptsReturn = box.AcceptsTab = true;
            box.IsReadOnly = apply == null;
            box.VerticalContentAlignment = VerticalAlignment.Top;
            box.FontFamily = new FontFamily("Consolas");
            box.FontSize = 14;
            box.VerticalScrollBarVisibility = box.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            dock.Children.Add(box);
            var dialog = Ui.Dialog(this, title, dock, 930, 680);
            actions.Children.Add(B("Close", () => dialog.Close()));
            if (apply != null)
                actions.Children.Add(B("Apply", () =>
                {
                    apply(box.Text);
                    dialog.DialogResult = true;
                }, "", true));
            dialog.ShowDialog();
        }

        void Surface()
        {
            RequireMap();
            Editable();
            SurfaceDock(Doc);
        }

        void Polygon()
        {
            Editable();
            if (D.Layer.Locked)
                throw new InvalidOperationException("Unlock the active layer before painting.");
            if (!Doc.Map)
                Stop();
            var ramp = new RampEditor(Doc, Paint);
            if (ramp.Edit(this))
                Change(ramp.Shape.Paint);
        }

        static readonly Lazy<string[]> library = new Lazy<string[]>(() =>
        {
            using (var file = new StreamReader(typeof(Shell).Assembly.GetManifestResourceStream("Studio.Registry")))
            {
                dynamic data = new JavaScriptSerializer
                {
                    MaxJsonLength = 16000000
                }.DeserializeObject(file.ReadToEnd());
                var colors = new Dictionary<int, List<string>>();
                Action<int, string> add = (color, name) =>
                {
                    if (!colors.ContainsKey(color))
                        colors[color] = new List<string>();
                    colors[color].Add(name);
                };
                foreach (dynamic item in data["factories"])
                    foreach (dynamic range in item["rgb_ranges"])
                        for (int b = range[2]; b <= range[3]; b++)
                            add((range[0] << 16) | (range[1] << 8) | b, BlockNames.Describe((range[0] << 16) | (range[1] << 8) | b, (string)item["factory"]) + "   " + item["owner"]);
                foreach (dynamic item in data["reservations"])
                {
                    dynamic c = item["rgb"];
                    add((c[0] << 16) | (c[1] << 8) | c[2], item["name"] + "   " + item["owner"]);
                }

                return colors.Select(pair => Ui.Hex(pair.Key) + "   " + string.Join(" / ", pair.Value)).ToArray();
            }
        });
    }
}
