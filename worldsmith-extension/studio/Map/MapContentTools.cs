using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Microsoft.Win32;

namespace WorldsmithExtension.Studio
{
    internal static partial class MapContent
    {
        internal const string People = "props/textures/old_man/", Level = "level_settings.xml", Snow = "particles/snow_settings.xml";
        internal const string Items = "Crown Shoes GoldRing CrownNBP Ruby SnakeRing GiantBoots Silver Cap GnomeHat Tunic YellowShoes CrownOwl CapeOwl BabeGhostItem GhostFragment Shroom BugNote NULL";
        internal static readonly XName Nil = XName.Get("nil", "http://www.w3.org/2001/XMLSchema-instance");

        internal static XElement Find(XElement parent, string path, bool create = false)
        {
            if (path.Length == 0) return parent;
            foreach (string part in path.Split('/'))
            {
                if (parent == null) return null;
                if (create && parent.Element(part) == null) parent.Add(new XElement(part));
                parent = parent.Element(part);
                if (create) parent.SetAttributeValue(Nil, null);
            }
            return parent;
        }

        internal static string Read(XElement root, string path, string fallback = "")
        {
            var e = Find(root, path);
            return e == null || (bool?)e.Attribute(Nil) == true ? fallback : e.Value;
        }

        internal static int Number(XElement root, string path, int fallback = 0)
        {
            int value;
            return int.TryParse(Read(root, path), out value) ? value : fallback;
        }

        internal static int Require(XElement root, string path, int min, int max)
        {
            int value = Number(root, path, int.MinValue);
            if (value < min || value > max) throw new InvalidDataException(path + " must be between " + min + " and " + max + ".");
            return value;
        }

        internal static XElement Quote(string text)
        {
            return new XElement("OldManQuote", new XElement("lines", new XElement("string", text)));
        }

        internal static XElement NewPerson(string name, bool merchant, int room, int columns, int rows)
        {
            var person = XElement.Parse(@"<OldManSettings>
              <name/><sprite_cells/><random_count>1</random_count>
              <position><X>240</X><Y>300</Y></position>
              <home_screen/><talk_animation/><busy_animation/>
              <bubble_format><direction>Left</direction><anchor><X>Right</X><Y>Down</Y></anchor><width>120</width></bubble_format>
              <trigger_box><center_x>0.5</center_x><center_y>0.8</center_y><width>96</width><height>52</height></trigger_box>
              <talk_delay>1</talk_delay><talking_speed>0.09</talking_speed>
              <achievements/><screens/><looping_lines/><flag_quotes/><falls/><items/>
            </OldManSettings>");
            person.SetElementValue("name", name);
            person.SetElementValue("home_screen", room);
            person.Element("sprite_cells").SetElementValue("X", columns);
            person.Element("sprite_cells").SetElementValue("Y", rows);
            foreach (string animation in new[] { "talk_animation", "busy_animation" })
                person.Element(animation).Add(XElement.Parse("<frames><AnimationFrame><sprite_index>0</sprite_index><duration>0.5</duration></AnimationFrame></frames>"));
            if (!merchant)
            {
                person.Element("looping_lines").Add(Quote("Hello!"));
                return person;
            }
            person.Name = "settings";
            return new XElement("MerchantSettings", new XElement("sale_item", "Shoes"), new XElement("currency_type", "GoldRing"),
                new XElement("base_price", 1), new XElement("price_increase", 1), new XElement("sale_achievements"),
                new XElement("sale_lines", Quote("Interested?")), new XElement("sell_quote", Quote("Deal!").Element("lines")),
                new XElement("sold_lines", Quote("Sold.")), new XElement("no_gold_lines", Quote("Come back later.")), person);
        }

        internal static XElement Actor(XElement root) { return root.Name == "MerchantSettings" ? root.Element("settings") : root; }

        internal static void CheckActor(XElement root, int rooms, int width, int height)
        {
            var actor = Actor(root);
            Require(actor, "home_screen", 1, rooms);
            Require(actor, "position/X", -32768, 32767);
            Require(actor, "position/Y", -32768, 32767);
            int cols = Require(actor, "sprite_cells/X", 1, width), rows = Require(actor, "sprite_cells/Y", 1, height);
            int cells = checked(cols * rows);
            Require(actor, "random_count", 1, cells);
            foreach (var frame in actor.Descendants("AnimationFrame"))
            {
                Require(frame, "sprite_index", 0, cells - 1);
                DecimalValue(frame,"duration",true);
            }
            foreach (string field in new[] {"talk_delay","talking_speed","trigger_box/center_x","trigger_box/center_y"})
                if (Find(actor,field) != null) DecimalValue(actor,field,false);
            foreach (string field in new[] {"trigger_box/width","trigger_box/height","trigger_box/screen_rect/Width",
                "trigger_box/screen_rect/Height","bubble_format/width"})
                if (Find(actor,field) != null) Require(actor,field,0,32767);
            foreach (string field in new[] {"trigger_box/screen_rect/X","trigger_box/screen_rect/Y"})
                if (Find(actor,field) != null) Require(actor,field,-32768,32767);
            foreach (var screen in actor.Descendants("OldManScreen")) Require(screen,"screen",0,int.MaxValue);
            foreach (var fall in actor.Descendants("OldManFall"))
            {
                Require(fall,"fallStart",0,int.MaxValue);
                Require(fall,"fallEnd",0,int.MaxValue);
            }
            foreach (var list in root.Descendants("lines"))
                if (!list.Elements("string").Any() && list.Parent.Name != "OldManQuote")
                    throw new InvalidDataException("Enter dialogue or remove the empty quote.");
            if (actor != root)
            {
                if (root.Element("base_price") != null) Require(root, "base_price", 0, int.MaxValue);
                if (root.Element("price_increase") != null) Require(root, "price_increase", 0, int.MaxValue);
            }
        }

        static void DecimalValue(XElement actor, string field, bool positive)
        {
            float value;
            if (!float.TryParse(Read(actor,field),NumberStyles.Float,CultureInfo.InvariantCulture,out value) ||
                float.IsNaN(value) || float.IsInfinity(value) || positive && value <= 0)
                throw new InvalidDataException("Invalid " + field + ". Use a decimal point.");
        }

        // saves store the top left even when the map resizes the body
        internal static void Start(XElement about, int room, int x, int y, float vx, float vy)
        {
            if (room < 1 || x < 0 || x > 480 || y < 0 || y > 360)
                throw new InvalidDataException("The player's feet must fit at X 0–480 and Y 0–360.");
            XElement point = Find(about, "StartData/Position", true), velocity = Find(about, "StartData/Velocity", true);
            var size=KingBody.From(about.Parent);
            point.SetElementValue("X", x - size.Half);
            point.SetElementValue("Y", checked(y - size.Height - (room - 1) * 360));
            velocity.SetElementValue("X", vx);
            velocity.SetElementValue("Y", vy);
        }

        internal static void CheckSpans(XElement root, int count = 4)
        {
            foreach (var span in root.Descendants("SpriteSpan"))
            {
                int start = Require(span, "start", 1, int.MaxValue);
                Require(span, "end", start, int.MaxValue);
                Require(span, "sprite", 0, count - 1);
            }
        }
    }

    internal sealed partial class Shell
    {
        // keep the work in the same project history as an ordinary canvas edit
        sealed partial class ContentPage
        {
            internal readonly Shell Host;
            internal readonly Document Owner;
            internal readonly Grid Body = Ui.Grid("*", "Auto * Auto");
            internal readonly WrapPanel Top = new WrapPanel(), Bottom = new WrapPanel();
            internal readonly StackPanel Fields = new StackPanel();
            internal readonly PreviewTextures Textures = new PreviewTextures();
            internal readonly Dictionary<string,byte[]> Imports = new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string,string> originals = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            internal readonly Dictionary<string,XElement> Changes = new Dictionary<string,XElement>(StringComparer.OrdinalIgnoreCase);
            internal ContentPage(Shell host)
            {
                Host = host;
                Owner = host.Doc;
                Ui.Put(Body, Top, 0, 0);
                Ui.Put(Body, Ui.Scroll(Fields), 0, 1);
                Ui.Put(Body, Bottom, 0, 2);
            }

            internal XElement Xml(string file, string empty)
            {
                if (!Changes.ContainsKey(file))
                {
                    RequireOwner();
                    if (empty == null)
                    {
                        var other = Owner.Session.Loaded.FirstOrDefault(d => d.Data.Texts.ContainsKey(file));
                        if (other != null) empty = other.Saved.Texts[file];
                    }
                    Host.EnsureSource(file, empty);
                    originals[file] = Owner.Data.Texts[file];
                    Changes[file] = MapProject.Parse(originals[file]).Root;
                }
                return Changes[file];
            }

            internal void RequireOwner()
            {
                if (Owner != Host.Doc) throw new IOException("Reopen the tool in this room.");
            }

            internal void Apply(Action<string,XElement> check)
            {
                RequireOwner();
                WriteScreens();
                var changed = new Dictionary<string,string>();
                foreach (var pair in Changes)
                {
                    string file = pair.Key;
                    bool edited = !XNode.DeepEquals(MapProject.Parse(originals[file]).Root, pair.Value);
                    if (Owner.Data.Texts[file] != originals[file]) throw new IOException("Reopen the tool. Another edit changed " + file);
                    if (!edited && (file != MapContent.Level || Imports.Count == 0)) continue;
                    if (file == GameText.FileName) GameText.Validate(pair.Value);
                    else check(file, pair.Value);
                    if (edited) changed[file] = MapContent.Rewrite(originals[file], pair.Value);
                }
                if (changed.Count > 0 || Imports.Count > 0) Owner.Edit(d =>
                {
                    foreach (var p in changed) d.Texts[p.Key] = p.Value;
                    foreach (var p in Imports)
                    {
                        if (Changes.ContainsKey(MapContent.Level) && !Changes[MapContent.Level].Descendants()
                            .Any(e => (e.Name == "image" || e.Name.LocalName.EndsWith("Babe")) &&
                                String.Equals(e.Value,Path.GetFileNameWithoutExtension(p.Key),StringComparison.OrdinalIgnoreCase))) continue;
                        if (File.Exists(p.Key) || PreviewTextures.Staged(Owner,p.Key) != null)
                            throw new IOException("A file already exists at " + p.Key);
                        Owner.Session.Stage(Owner, d, p.Key, p.Value);
                    }
                });
                Host.HideInspector();
                Host.Update();
            }

            internal BitmapSource Image(string key)
            {
                string file = Owner.Project.FileAt(key);
                byte[] imported;
                if (!Imports.TryGetValue(file, out imported)) return Textures.Sheet(Owner, file, -1, Host.View.Asset);
                var d = PreviewTextures.Open(imported);
                return Storage.Bitmap(d.W, d.H, d.Art(0));
            }

            internal TextBox Field(string caption, string initial, Action<string> write)
            {
                var row = Ui.Grid("114 *", "31");
                Ui.Put(row, Ui.Label(caption, Ui.Muted), 0, 0);
                var input = Ui.Put(row, Ui.Entry(initial), 1, 0);
                input.TextChanged += (s,e) => write(input.Text);
                Fields.Children.Add(row);
                return input;
            }

            internal TextBox Field(string caption, XElement item, string key, string fallback = "")
            {
                return Field(caption, MapContent.Read(item,key,fallback), v => MapContent.Find(item,key,true).Value = v);
            }

            internal void Select(string caption, XElement item, string key, string options)
            {
                var row = Ui.Grid("114 *", "31");
                Ui.Put(row, Ui.Label(caption, Ui.Muted), 0, 0);
                var names = options.Split(' ');
                var combo = Ui.Put(row, new ComboBox { ItemsSource = names, SelectedItem = MapContent.Read(item,key,names[0]),
                    VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(2) }, 1, 0);
                combo.SelectionChanged += (s,e) => MapContent.Find(item,key,true).Value = (string)combo.SelectedItem;
                Fields.Children.Add(row);
            }

            internal void Group(string name) { Host.Section(Fields, name); }

            internal Canvas Preview(Action<int,int> point)
            {
                var canvas = new Canvas { Width = 480, Height = 360, Background = Brushes.Black, ClipToBounds = true };
                RenderOptions.SetBitmapScalingMode(canvas, BitmapScalingMode.NearestNeighbor);
                canvas.MouseLeftButtonDown += (s,e) =>
                {
                    var p = e.GetPosition(canvas);
                    Host.Try(() => point((int)p.X, (int)p.Y));
                };
                canvas.ToolTip = "Click to place";
                Fields.Children.Add(new Viewbox { Child = canvas, Stretch = Stretch.Uniform, MaxHeight = 280 });
                return canvas;
            }

            int shown;
            BitmapSource picture;
            internal void DrawRoom(Canvas canvas, int room)
            {
                canvas.Children.Clear();
                if (room < 1 || room > Owner.Project.Count) return;
                if (shown != room || picture == null)
                {
                    var d = Owner.Session.Room(room).Data;
                    picture = Storage.Bitmap(d.W,d.H,d.Art(0));
                    shown = room;
                }
                Draw(canvas,picture,0,0);
            }

            internal static void Draw(Canvas canvas, BitmapSource bitmap, double x, double y)
            {
                var item = new Image { Source = bitmap, Width = bitmap.PixelWidth, Height = bitmap.PixelHeight };
                Canvas.SetLeft(item,x);
                Canvas.SetTop(item,y);
                canvas.Children.Add(item);
            }

            internal static void Box(Canvas canvas, int x, int y, int width, int height)
            {
                if (width <= 0 || height <= 0) return;
                var box = new Border { Width = width, Height = height, BorderBrush = Ui.Brush(Ui.Accent), BorderThickness = new Thickness(2) };
                Canvas.SetLeft(box,x);
                Canvas.SetTop(box,y);
                canvas.Children.Add(box);
            }
        }

        void CharacterTools(string kind, string targetFile = null, int lineNumber = -1, bool animation = false)
        {
            RequireMap();
            var page = new ContentPage(this);
            var map = Doc.Project;
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string folder in new[] { "lines", "merchant" })
            {
                string prefix = MapContent.People + folder + "/";
                string path = map.FileAt(prefix);
                var keys = Doc.Session.Loaded.SelectMany(d => d.Data.Texts.Keys)
                    .Where(k => k.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)).ToList();
                if (Directory.Exists(path)) keys.AddRange(Directory.GetFiles(path,"*.xml").Select(p => prefix + Path.GetFileName(p)));
                foreach (string key in keys.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var existing = Doc.Session.Loaded.FirstOrDefault(d => d.Data.Texts.ContainsKey(key));
                    string text = existing == null ? File.ReadAllText(map.FileAt(key)) : existing.Data.Texts[key];
                    XElement person;
                    try { person = MapContent.Actor(MapProject.Parse(text).Root); }
                    catch (System.Xml.XmlException) { continue; }
                    if(person==null)continue;
                    string name = MapContent.Read(person,"name");
                    if (String.IsNullOrEmpty(name)) continue;
                    names.Add(name);
                    if (kind != "Dialogue" && (folder == "merchant") != (kind == "Merchants")) continue;
                    files.Add(key, "Room " + MapContent.Read(person,"home_screen") + "   /   " + name);
                }
            }

            var picker = new ComboBox { MinWidth = 162, MaxWidth = 278, Margin = new Thickness(2), VerticalContentAlignment = VerticalAlignment.Center };
            page.Top.Children.Add(picker);
            string active = null;
            bool dialogue = kind == "Dialogue";
            Action refresh = null;
            refresh = () =>
            {
                page.Fields.Children.Clear();
                if (active == null)
                {
                    page.Fields.Children.Add(Ui.Label("Choose a PNG to add the first character.",Ui.Muted));
                    return;
                }
                var root = page.Xml(active,null);
                var bar = Ui.Row();
                bar.Children.Add(B("Placement", () => { dialogue = false; refresh(); }, "", !dialogue));
                bar.Children.Add(B("Animation", () => { dialogue = false; animation = true; refresh(); }));
                bar.Children.Add(B("Dialogue", () => { dialogue = true; refresh(); }, "", dialogue));
                page.Fields.Children.Add(bar);
                if (dialogue) EditQuotes(page, root,lineNumber);
                else
                {
                    EditPerson(page, root);
                    if (animation) ScrollField(page.Fields.Children.OfType<TextBlock>().FirstOrDefault(t=>t.Text.Contains("SPRITE SHEET")));
                    else ((ScrollViewer)page.Body.Children[1]).ScrollToTop();
                    animation=false;
                }
                lineNumber=-1;
            };
            var ordered = files.Keys.OrderByDescending(key => files[key].StartsWith("Room " + map.Screen + "   /")).ToList();
            picker.SelectionChanged += (s,e) =>
            {
                if (picker.SelectedIndex < 0) return;
                active = ordered[picker.SelectedIndex];
                picker.ToolTip = active;
                Try(refresh);
            };
            Action<bool> add = merchant =>
            {
                page.RequireOwner();
                var dialog = new OpenFileDialog { Filter = "Character sheet|*.png", Title = "Choose character sheet" };
                string folder = map.FileAt(MapContent.People);
                if (Directory.Exists(folder)) dialog.InitialDirectory = folder;
                if (dialog.ShowDialog(this) != true) return;
                string file = dialog.FileName, suggested = Path.GetFileNameWithoutExtension(file);
                if (file.StartsWith(folder.TrimEnd('\\') + "\\",StringComparison.OrdinalIgnoreCase))
                    suggested = Path.ChangeExtension(Files.Relative(folder,file),null).Replace('\\','/');
                var fields = Ui.Ask(this,merchant ? "New merchant" : "New NPC","Name",suggested,"Columns","1","Rows","1");
                if (fields == null) return;
                string name = fields[0].Trim().Replace('\\','/');
                if (name.Split('/').Any(piece => String.IsNullOrWhiteSpace(piece) || piece == "." || piece == ".." ||
                    piece.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || piece.EndsWith(".") || piece.Trim() != piece))
                    throw new IOException("Enter an image name without the extension.");
                string key = MapContent.People + (merchant ? "merchant/" : "lines/") + name.Replace('/','_') + "_quotes.xml";
                string image = map.FileAt(MapContent.People + name + ".png");
                if (names.Contains(name) || files.ContainsKey(key) || File.Exists(map.FileAt(key)))
                    throw new IOException("Choose a unique character name.");
                var actor = MapContent.NewPerson(name, merchant, map.Screen, Ui.Int(fields[1],1,4096), Ui.Int(fields[2],1,4096));
                byte[] png = File.ReadAllBytes(file);
                var sheet = PreviewTextures.Open(png);
                MapContent.CheckActor(actor, map.Count, sheet.W, sheet.H);
                if (!String.Equals(image,file,StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(image) || PreviewTextures.Staged(Doc,image) != null)
                        throw new IOException("This image already exists. Choose the existing file or another name.");
                    page.Imports.Add(image,png);
                }
                page.Xml(key,merchant ? "<MerchantSettings/>" : "<OldManSettings/>");
                page.Changes[key] = actor;
                names.Add(name);
                files.Add(key, "Room " + map.Screen + "   /   " + name);
                dialogue = kind == "Dialogue";
                ordered.Add(key);
                picker.ItemsSource = ordered.Select(k => files[k]).ToArray();
                picker.SelectedIndex = files.Count-1;
            };
            if (kind != "Merchants") page.Top.Children.Add(B("+ NPC", () => add(false)));
            if (kind != "NPCs") page.Top.Children.Add(B("+ Merchant", () => add(true)));
            page.Bottom.Children.Add(B("Apply", () => page.Apply((file,root) =>
            {
                var person = MapContent.Actor(root);
                var image = page.Image(MapContent.People + MapContent.Read(person,"name") + ".png");
                if (image == null) throw new IOException("Missing NPC sheet for " + file);
                MapContent.CheckActor(root, map.Count, image.PixelWidth, image.PixelHeight);
            }),"Apply as one draft edit",true));
            page.Bottom.Children.Add(B("Cancel",HideInspector));
            picker.ItemsSource = ordered.Select(k => files[k]).ToArray();
            if (files.Count > 0) picker.SelectedIndex = Math.Max(0, ordered.FindIndex(p=>String.Equals(p,targetFile,StringComparison.OrdinalIgnoreCase)));
            else refresh();
            ShowInspector(kind,page.Body);
        }

        void EditPerson(ContentPage page, XElement root)
        {
            var actor = MapContent.Actor(root);
            var map = page.Owner.Project;
            string name = MapContent.Read(actor,"name");
            var sheet = page.Image(MapContent.People + name + ".png");
            TextBox x = null, y = null;
            var canvas = page.Preview((a,b) => { x.Text = a.ToString(); y.Text = b.ToString(); });
            var room = page.Field("Room",actor,"home_screen");
            page.Fields.Children.Add(B("Place in room " + map.Screen, () => room.Text = map.Screen.ToString()));
            x = page.Field("Feet X",actor,"position/X");
            y = page.Field("Feet Y",actor,"position/Y");
            page.Select("Sprite layer",actor,"oldman_layer","Default Foreground Midground");
            page.Select("Text layer",actor,"text_layer","Foreground Midground");
            if (actor != root)
            {
                page.Group("TRADE");
                page.Select("For sale",root,"sale_item",MapContent.Items);
                page.Select("Currency",root,"currency_type",MapContent.Items);
                page.Field("Base price",root,"base_price","1");
                page.Field("Price step",root,"price_increase","1");
            }
            page.Group("SPRITE SHEET");
            AssetLink(page.Fields,()=>MapContent.People+name+".png",()=>page.Pending);
            var cols = page.Field("Columns",actor,"sprite_cells/X");
            var rows = page.Field("Rows",actor,"sprite_cells/Y");
            page.Field("Random cells",actor,"random_count");
            int cell = 0;
            Action draw = () =>
            {
                page.DrawRoom(canvas,MapContent.Number(actor,"home_screen"));
                int px = MapContent.Number(actor,"position/X"), py = MapContent.Number(actor,"position/Y");
                int w = MapContent.Number(actor,"sprite_cells/X"), h = MapContent.Number(actor,"sprite_cells/Y");
                if (sheet != null && w > 0 && h > 0 && w <= sheet.PixelWidth && h <= sheet.PixelHeight)
                {
                    int cw = sheet.PixelWidth/w, ch = sheet.PixelHeight/h;
                    int i = cell >= 0 && cell < (long)w * h ? cell : 0;
                    var sprite = new CroppedBitmap(sheet,new Int32Rect(i%w*cw, i/w*ch, cw, ch));
                    ContentPage.Draw(canvas,sprite,px - cw/2,py-ch);
                }
                ContentPage.Box(canvas,px-2,py-2,5,5);
            };
            var display = page.Field("Preview cell","0", v => Int32.TryParse(v,out cell));
            foreach (var input in new[] { room,x,y,cols,rows,display }) input.TextChanged += (s,e) => Try(draw);
            draw();
            Action reload = () =>
            {
                while (page.Fields.Children.Count > 1) page.Fields.Children.RemoveAt(1);
                EditPerson(page,root);
            };
            foreach (string key in new[] { "talk_animation", "busy_animation" })
            {
                page.Group(key == "talk_animation" ? "TALK" : "IDLE");
                var frames = actor.Descendants(key).Elements("frames").Elements("AnimationFrame").ToArray();
                foreach (var frame in frames)
                {
                    var row = Ui.Grid("Auto * Auto * 30","30");
                    Ui.Put(row,B("Cell", () => display.Text = MapContent.Read(frame,"sprite_index"),"Show this cell"),0,0);
                    var index = Ui.Put(row,Ui.Entry(MapContent.Read(frame,"sprite_index")),1,0);
                    Ui.Put(row,Ui.Label("Seconds",Ui.Muted),2,0);
                    var duration = Ui.Put(row,Ui.Entry(MapContent.Read(frame,"duration")),3,0);
                    index.TextChanged += (s,e) => { frame.SetElementValue("sprite_index",index.Text); display.Text = index.Text; };
                    duration.TextChanged += (s,e) => frame.SetElementValue("duration",duration.Text);
                    Ui.Put(row,B("×", () => { frame.Remove(); reload(); },"Remove frame"),4,0).IsEnabled = frames.Length > 1;
                    page.Fields.Children.Add(row);
                }
                page.Fields.Children.Add(B("+ Frame", () =>
                {
                    MapContent.Find(actor,key + "/frames",true).Add(new XElement("AnimationFrame",
                        new XElement("sprite_index",cell),new XElement("duration","0.5")));
                    reload();
                }));
            }
            page.Group("TRIGGER");
            if (MapContent.Number(actor,"trigger_box/screen_rect/Width") > 0)
                foreach (string key in new[] {"X","Y","Width","Height"}) page.Field(key,actor,"trigger_box/screen_rect/" + key);
            else foreach (string key in new[] {"width","height","center_x","center_y"}) page.Field(key.Replace('_',' '),actor,"trigger_box/" + key);
            page.Group("SPEECH");
            page.Select("Font",actor,"font","Default Gargoyle");
            page.Select("Bubble",actor,"bubble_format/direction","Left Right");
            page.Select("Anchor X",actor,"bubble_format/anchor/X","Left Right");
            page.Select("Anchor Y",actor,"bubble_format/anchor/Y","Down Up");
            page.Field("Width",actor,"bubble_format/width");
            page.Field("Delay",actor,"talk_delay");
            page.Field("Speed",actor,"talking_speed");
        }

        void EditQuotes(ContentPage page, XElement root, int lineNumber)
        {
            var actor = MapContent.Actor(root);
            Action redraw = null;
            redraw = () =>
            {
                while (page.Fields.Children.Count > 1) page.Fields.Children.RemoveAt(1);
                var actions = new WrapPanel();
                page.Fields.Children.Add(actions);
                Action<string,XElement,string> add = (title, parent, key) =>
                {
                    bool single = key == "sell_quote" || key == "intro_quote";
                    if (single && parent.Element(key) != null) return;
                    actions.Children.Add(B("+ " + title, () =>
                    {
                        var section = MapContent.Find(parent,key,true);
                        var quote = MapContent.Quote("Hello!");
                        if (single) section.Add(quote.Element("lines"));
                        else if (key == "screens")
                            section.Add(new XElement("OldManScreen",new XElement("screen",page.Owner.Project.Screen),new XElement("quotes",quote)));
                        else if (key == "falls")
                            section.Add(new XElement("OldManFall",new XElement("fallStart",2),new XElement("fallEnd",1),new XElement("quotes",quote)));
                        else if (key == "items")
                            section.Add(new XElement("OldManItem",new XElement("item","Crown"),new XElement("quotes",quote)));
                        else if (key == "flag_quotes")
                            section.Add(new XElement("OldManFlagQuote",new XElement("flag","CompletedNormalGame"),new XElement("quotes",quote)));
                        else section.Add(quote);
                        redraw();
                    }));
                };
                if (actor == root)
                {
                    add("Intro",actor,"intro_quote"); add("Loop",actor,"looping_lines"); add("Screen",actor,"screens");
                    add("Fall",actor,"falls"); add("Item",actor,"items"); add("Flag",actor,"flag_quotes");
                }
                else
                {
                    add("Offer",root,"sale_lines"); add("Sell",root,"sell_quote");
                    add("Sold",root,"sold_lines"); add("No funds",root,"no_gold_lines");
                }
                foreach (var lines in root.Descendants("lines").ToArray())
                {
                    var quote = lines.Parent;
                    var group = quote.Name == "OldManQuote" ? quote.Parent : quote;
                    var rule = group.Name == "quotes" ? group.Parent : group;
                    if (lines == rule.Descendants("lines").First())
                    {
                        page.Group(rule.Name.LocalName.Replace("OldMan","").Replace('_',' ').ToUpperInvariant());
                        foreach (var key in new[] {"screen","fallStart","fallEnd"})
                            if (rule.Element(key) != null) page.Field(key,rule,key);
                        if (rule.Element("flag") != null) page.Select("Flag",rule,"flag","CompletedNormalGame CompletedNBP StartedNBP CompletedGhost StartedGhost");
                        if (rule.Element("item") != null) page.Select("Item",rule,"item",MapContent.Items);
                    }
                    LineRows(page,lines,lineNumber);
                    var bar = Ui.Row();
                    if (quote.Name == "OldManQuote")
                        bar.Children.Add(B("+ Quote", () => { quote.AddAfterSelf(MapContent.Quote("Hello!")); redraw(); }));
                    if (actor == root || group.Elements("OldManQuote").Count() > 1)
                        bar.Children.Add(B("Remove", () =>
                        {
                            if (group.Name == "quotes" && group.Elements("OldManQuote").Count() == 1) rule.Remove();
                            else quote.Remove();
                            redraw();
                        }));
                    page.Fields.Children.Add(bar);
                }
            };
            redraw();
        }

        static float ContentNumber(string text)
        {
            float value;
            if (!float.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out value) || float.IsNaN(value) || float.IsInfinity(value))
                throw new IOException("Enter a number using a decimal point.");
            return value;
        }

        void StartAndBabe()
        {
            StartAndBabe(0);
        }

        void StartAndBabe(int tab)
        {
            RequireMap();
            var page = new ContentPage(this);
            var map = Doc.Project;
            var settings = page.Xml(MapContent.Level,null);
            var about = settings.Element("About");
            if (about == null) throw new InvalidDataException("Missing About in level_settings.xml.");
            var size=KingBody.From(settings);
            var initial = MapContent.Find(about,"StartData/Position");
            var active = new CheckBox { Content = "Custom start", IsChecked = initial != null && (bool?)initial.Attribute(MapContent.Nil) != true,
                Foreground = Ui.Brush(Ui.Text), Margin = new Thickness(5) };
            var tabs = new ComboBox { ItemsSource = new[] { "Start", "Main ending", "Second ending", "Third ending" },
                MinWidth = 153, Margin = new Thickness(2), VerticalContentAlignment = VerticalAlignment.Center };
            page.Top.Children.Add(tabs);
            page.Fields.Children.Add(active);
            bool changed = false;
            TextBox x = null, y = null;
            var canvas = page.Preview((a,b) =>
            {
                x.Text = Math.Max(0, Math.Min(480,a)).ToString();
                y.Text = Math.Max(0, Math.Min(360,b)).ToString();
                active.IsChecked = true;
            });
            int worldY = MapContent.Number(initial,"Y",302);
            int start = worldY + size.Height <= 0 ? 1 + (360-worldY-size.Height)/360 : 1;
            Action<string> touch = v => { changed = true; active.IsChecked = true; };
            var room = page.Field("Room",start.ToString(),touch);
            x = page.Field("Feet X",(MapContent.Number(initial,"X",240-size.Half)+size.Half).ToString(),touch);
            y = page.Field("Feet Y",(worldY+size.Height+(start-1)*360).ToString(),touch);
            var vx = page.Field("Velocity X",MapContent.Read(about,"StartData/Velocity/X","0"),touch);
            var vy = page.Field("Velocity Y",MapContent.Read(about,"StartData/Velocity/Y","0"),touch);
            Action draw = () =>
            {
                int n, a,b;
                int.TryParse(room.Text,out n);
                page.DrawRoom(canvas,n);
                if (active.IsChecked == true && int.TryParse(x.Text,out a) && int.TryParse(y.Text,out b))
                    ContentPage.Box(canvas,a-size.Half,b-size.Height,size.Width,size.Height);
            };
            foreach (var input in new[] { room,x,y }) input.TextChanged += (s,e) => Try(draw);
            active.Checked += (s,e) => { changed = true; Try(draw); };
            active.Unchecked += (s,e) => { changed = true; Try(draw); };
            draw();
            page.Fields.Children.Add(B("Use room " + map.Screen, () => { room.Text = map.Screen.ToString(); touch(""); }));
            var starts = new List<int> { 0 };
            var slots = new[] { "Main", "Second", "Third" };
            foreach (string slot in slots)
            {
                starts.Add(page.Fields.Children.Count);
                string key = "ending_screen" + (slot == "Main" ? "" : "_" + slot.ToLowerInvariant());
                var screen = page.Field("Room",MapContent.Read(about,key),value =>
                {
                    if (slot != "Main" && String.IsNullOrWhiteSpace(value))
                    {
                        var entry = about.Element(key);
                        if (entry == null) return;
                        entry.Value = "";
                        entry.SetAttributeValue(MapContent.Nil,true);
                    }
                    else MapContent.Find(about,key,true).Value = value;
                });
                var bar = Ui.Row();
                RoomLinks(page,screen);
                bar.Children.Add(B("Room " + map.Screen,() => screen.Text = map.Screen.ToString()));
                bar.Children.Add(B("Disable", () =>
                {
                    screen.Text = slot == "Main" ? (map.Count+1).ToString() : "";
                }));
                page.Fields.Children.Add(bar);
                page.Select("Reward",settings,"Ending/"+slot+"Item/item",MapContent.Items);
                foreach (string role in new[] {"Babe","Reward"})
                {
                    string path = "Ending/" + slot + (role == "Babe" ? "Babe" : "Item/image");
                    var input = page.Field(role+" image",settings,path);
                    var thumb = new Image { Height = 62, Stretch = Stretch.Uniform };
                    RenderOptions.SetBitmapScalingMode(thumb,BitmapScalingMode.NearestNeighbor);
                    Action preview = () =>
                    {
                        thumb.Source = String.IsNullOrWhiteSpace(input.Text) ? null : page.Image("ending/"+input.Text+".png");
                        thumb.Visibility = thumb.Source == null ? Visibility.Collapsed : Visibility.Visible;
                    };
                    var artwork = Ui.Grid("* 94","Auto");
                    Ui.Put(artwork,thumb,0,0);
                    Ui.Put(artwork,B("Choose PNG", () =>
                    {
                        var picker = new OpenFileDialog { Filter = "Ending image|*.png",InitialDirectory = map.FileAt("ending") };
                        if (picker.ShowDialog(this) != true) return;
                        string name = Path.GetFileNameWithoutExtension(picker.FileName);
                        string dest = map.FileAt("ending/"+name+".png");
                        if (!String.Equals(dest,picker.FileName,StringComparison.OrdinalIgnoreCase))
                        {
                            if (File.Exists(dest) || PreviewTextures.Staged(Doc,dest) != null || page.Imports.ContainsKey(dest))
                                throw new IOException("Choose a different image name.");
                            var bytes = File.ReadAllBytes(picker.FileName);
                            PreviewTextures.Open(bytes);
                            page.Imports[dest] = bytes;
                        }
                        input.Text = name;
                        preview();
                    }),1,0);
                    page.Fields.Children.Add(artwork);
                    input.LostFocus += (s,e) => Try(preview);
                    preview();
                }
            }
            starts.Add(page.Fields.Children.Count);
            tabs.SelectionChanged += (sender,args) =>
            {
                int which = tabs.SelectedIndex;
                if (which < 0) return;
                for (int i = 0; i < page.Fields.Children.Count; i++)
                    page.Fields.Children[i].Visibility = i >= starts[which] && i < starts[which+1] ? Visibility.Visible : Visibility.Collapsed;
                ((ScrollViewer)page.Body.Children[1]).ScrollToTop();
            };
            tabs.SelectedIndex = tab;
            page.Bottom.Children.Add(B("Apply", () =>
            {
                if (changed)
                {
                    if (active.IsChecked == true) MapContent.Start(about, Ui.Int(room.Text,1,map.Count), Ui.Int(x.Text,0,480),
                        Ui.Int(y.Text,0,360), ContentNumber(vx.Text),ContentNumber(vy.Text));
                    else about.SetElementValue("StartData",null);
                }
                page.Apply((file,root) =>
                {
                    foreach (string key in new[] {"ending_screen","ending_screen_second","ending_screen_third"})
                        if (about.Element(key) != null && (bool?)about.Element(key).Attribute(MapContent.Nil) != true)
                            MapContent.Require(about,key,0,int.MaxValue);
                });
            },"Apply as one draft edit",true));
            page.Bottom.Children.Add(B("Cancel",HideInspector));
            ShowInspector("Start and endings",page.Body);
        }

        void HitboxTools()
        {
            RequireMap();
            Mode("Terrain");
            var page = new ContentPage(this);
            var spans = page.Xml(MapContent.Snow,"<SnowSettings><sprite_spans/></SnowSettings>");
            page.Top.Children.Add(B("Overlay", () => SetOverlay("Overlay")));
            page.Top.Children.Add(B("Only", () => SetOverlay("Only")));
            page.Top.Children.Add(B("Contact", () => SetOverlay("Contact")));
            page.Top.Children.Add(B("Blocks", BlockLibrary));
            var snow = page.Image("particles/snow_jump_particle.png");
            int sprites = snow == null ? 4 : Math.Max(1, snow.PixelHeight / 108);
            Action render = null;
            render = () =>
            {
                page.Fields.Children.Clear();
                page.Group("SNOW SPRITES");
                if (snow != null && snow.PixelWidth >= 144 && snow.PixelHeight >= 108)
                {
                    // each style occupies a separate 4 × 3 sheet of 36 px cells
                    var strip = new WrapPanel();
                    for (int i=0;i<sprites;i++)
                    {
                        var cell = Ui.Grid("68","54 22");
                        var image = Ui.Put(cell,new Image { Source = new CroppedBitmap(snow,new Int32Rect(0,i*108,36,36)), Stretch = Stretch.Uniform },0,0);
                        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.NearestNeighbor);
                        Ui.Put(cell,Ui.Label(i.ToString()),0,1).HorizontalAlignment = HorizontalAlignment.Center;
                        strip.Children.Add(cell);
                    }
                    page.Fields.Children.Add(strip);
                }
                var head = Ui.Grid("* * * 32","28");
                Ui.Put(head,Ui.Label("First"),0,0);
                Ui.Put(head,Ui.Label("Last"),1,0);
                Ui.Put(head,Ui.Label("Sprite"),2,0);
                page.Fields.Children.Add(head);
                foreach (var span in spans.Descendants("SpriteSpan").ToArray())
                {
                    var row = Ui.Grid("* * * 32","32");
                    int at = 0;
                    foreach (var field in new[] {"start","end","sprite"})
                    {
                        var box = Ui.Put(row,Ui.Entry(MapContent.Read(span,field)),at++,0);
                        box.TextChanged += (s,e) => span.SetElementValue(field,box.Text);
                    }
                    Ui.Put(row,B("×", () => { span.Remove(); render(); },"Remove span"),3,0);
                    page.Fields.Children.Add(row);
                }
                page.Fields.Children.Add(B("+ Span",() =>
                {
                    int n = page.Owner.Project.Screen;
                    MapContent.Find(spans,"sprite_spans",true).Add(new XElement("SpriteSpan",new XElement("start",n),new XElement("end",n),new XElement("sprite",0)));
                    render();
                }));
            };
            render();
            page.Bottom.Children.Add(B("Apply spans", () => page.Apply((file,root) => MapContent.CheckSpans(root,sprites)), "", true));
            page.Bottom.Children.Add(B("Close",HideInspector));
            ShowInspector("Hitboxes and snow spans",page.Body);
        }
    }
}
