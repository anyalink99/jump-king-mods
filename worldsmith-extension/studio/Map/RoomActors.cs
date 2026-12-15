using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal static partial class MapContent
    {
        internal static int ItemRoomOffset(int worldY)
        {
            return (int)(Math.Max(0,359L - worldY) / 360);
        }

        internal static XElement Message(int room)
        {
            var root = XElement.Parse(@"<RattmanSettings>
              <screen/><hitbox_center><X>0.5</X><Y>1</Y></hitbox_center>
              <hitbox><X>240</X><Y>320</Y><Width>48</Width><Height>36</Height></hitbox>
              <font>Default</font><text_anchor><X>240</X><Y>270</Y></text_anchor>
              <bubble_format><direction>Right</direction><anchor><X>Left</X><Y>Down</Y></anchor><width>160</width></bubble_format>
              <text><lines><string>Message</string></lines></text>
            </RattmanSettings>");
            root.SetElementValue("screen",room);
            return root;
        }

        internal static XElement RavenStop(int room)
        {
            return new XElement("RavenPosition",new XElement("screen",room),
                new XElement("position",new XElement("X",240),new XElement("Y",200)),
                new XElement("treasure",false),new XElement("look_direction","Right"),new XElement("fly_direction","Right"));
        }

        internal static XElement Raven(int room, string name)
        {
            return new XElement("RavenSettings",new XElement("name",name),new XElement("texture",name),
                new XElement("fly_sfx","bird_fly"), new XElement("item","GoldRing"),new XElement("positions",RavenStop(room)));
        }

        internal static void CheckMessage(XElement message, int count)
        {
            Require(message,"screen",1,count);
            foreach (var axis in new[] {"X","Y"})
            {
                Require(message,"hitbox/"+axis,int.MinValue+1,int.MaxValue);
                if (Find(message,"hitbox_center/"+axis) != null)
                    DecimalField(message,"hitbox_center/"+axis,float.MinValue,float.MaxValue);
                Require(message,"text_anchor/"+axis,int.MinValue+1,int.MaxValue);
            }
            Require(message,"hitbox/Width",1,int.MaxValue);
            Require(message,"hitbox/Height",1,int.MaxValue);
            Require(message,"bubble_format/width",1,int.MaxValue);
            if (!message.Elements("text").Elements("lines").Elements("string").Any(x => !String.IsNullOrWhiteSpace(x.Value)))
                throw new InvalidDataException("Enter at least one line of message text.");
        }

        internal static void CheckRaven(XElement settings, int count)
        {
            if (String.IsNullOrWhiteSpace(Read(settings,"texture"))) throw new InvalidDataException("Enter a raven texture.");
            var positions = settings.Elements("positions").Elements("RavenPosition").ToArray();
            if (positions.Length == 0) throw new InvalidDataException("Add a raven position.");
            foreach (var entry in positions)
            {
                Require(entry,"screen",1,count);
                Require(entry,"position/X",int.MinValue+1,int.MaxValue);
                Require(entry,"position/Y",int.MinValue+1,int.MaxValue);
                if (Read(entry,"trigger_distance") != "") DecimalField(entry,"trigger_distance",0,float.MaxValue);
            }
        }
    }

    internal sealed partial class Shell
    {
        void PlaceActor(ContentPage page, XElement record, string pathX, string pathY, bool message)
        {
            TextBox x = null, y = null, textX = null, textY = null;
            var anchor = new CheckBox { Content = "Place text anchor", Foreground = Ui.Brush(Ui.Text), Margin = new Thickness(5) };
            if (message) page.Fields.Children.Add(anchor);
            var canvas = page.Preview((a,b) =>
            {
                var point = anchor.IsChecked == true;
                if (pathY == "_y" && MapContent.Number(record,"screen") == 0)
                    b = checked(b - 360 * MapContent.ItemRoomOffset(MapContent.Number(record,pathY)));
                (point ? textX : x).Text = a.ToString();
                (point ? textY : y).Text = b.ToString();
            });
            page.ScreenField("Room",record,"screen");
            x = page.Field("X",record,pathX);
            y = page.Field("Y",record,pathY);
            if (message)
            {
                page.Field("Width",record,"hitbox/Width");
                page.Field("Height",record,"hitbox/Height");
                page.Field("Pivot X",record,"hitbox_center/X","0");
                page.Field("Pivot Y",record,"hitbox_center/Y","0");
                textX = page.Field("Text X",record,"text_anchor/X");
                textY = page.Field("Text Y",record,"text_anchor/Y");
            }
            Action draw = () =>
            {
                int room = MapContent.Number(record,"screen");
                int a = MapContent.Number(record,pathX), b = MapContent.Number(record,pathY);
                if (room == 0 && pathY == "_y")
                {
                    room = 1 + MapContent.ItemRoomOffset(b);
                    b = (int)(b + (room-1)*360L);
                }
                page.DrawRoom(canvas,room);
                if (!message) ContentPage.Box(canvas,a-5,b-5,10,10);
                else
                {
                    int w = MapContent.Number(record,"hitbox/Width"), h = MapContent.Number(record,"hitbox/Height");
                    float pivotX,pivotY;
                    float.TryParse(MapContent.Read(record,"hitbox_center/X"),NumberStyles.Float,CultureInfo.InvariantCulture,out pivotX);
                    float.TryParse(MapContent.Read(record,"hitbox_center/Y"),NumberStyles.Float,CultureInfo.InvariantCulture,out pivotY);
                    ContentPage.Box(canvas,a-(int)(pivotX*w),b-(int)(pivotY*h),w,h);
                    ContentPage.Box(canvas,MapContent.Number(record,"text_anchor/X")-3,MapContent.Number(record,"text_anchor/Y")-3,6,6);
                }
            };
            foreach (var box in page.Fields.Children.OfType<Grid>().SelectMany(g => g.Children.OfType<TextBox>()))
                box.TextChanged += (s,e) => Try(draw);
            draw();
        }

        void WorldItemsPanel()
        {
            RequireMap();
            var page = new ContentPage(this);
            var root = page.Xml(MapContent.WorldItems,"<WorldItemsSave><items/></WorldItemsSave>");
            int here = Doc.Project.Screen;
            page.Records(root,"items","WorldItemState",() => new XElement("WorldItemState",new XElement("item","Cap"),
                new XElement("screen",here),new XElement("_x",240),new XElement("_y",240)),
                entry => MapContent.Read(entry,"screen") + "   " + MapContent.Read(entry,"item"),entry =>
                {
                    page.Select("Item",entry,"item",MapContent.Items);
                    PlaceActor(page,entry,"_x","_y",false);
                },root.Elements("items").Elements("WorldItemState").FirstOrDefault(e => MapContent.Number(e,"screen") == here));
            page.Show("World items",MapContent.WorldItems,xml =>
            {
                foreach (var entry in xml.Elements("items").Elements("WorldItemState"))
                {
                    MapContent.Require(entry,"screen",0,page.Owner.Project.Count);
                    MapContent.Require(entry,"_x",int.MinValue+1,int.MaxValue);
                    MapContent.Require(entry,"_y",int.MinValue+1,int.MaxValue);
                }
            });
        }

        void ScreenFiles(bool raven, string targetFile = null, int lineNumber = -1)
        {
            RequireMap();
            var owner = Doc;
            int room = owner.Project.Screen;
            string folder = raven ? MapContent.Ravens : MapContent.Messages;
            string ext = raven ? ".ravset" : ".xml";
            string directory = owner.Project.FileAt(folder);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(directory))
                foreach (string file in Directory.GetFiles(directory,"*" + ext))
                    names.Add(folder + Path.GetFileName(file));
            foreach (var doc in owner.Session.Loaded)
                foreach (string key in doc.Data.Texts.Keys)
                    if (key.StartsWith(folder,StringComparison.OrdinalIgnoreCase) && key.EndsWith(ext,StringComparison.OrdinalIgnoreCase) &&
                        doc.Data.Texts[key] != doc.Saved.Texts[key]) names.Add(key);
            var files = new List<string>();
            var invalid = new List<string>();
            string selected = null;
            string kind = raven ? "RavenSettings" : "RattmanSettings";
            foreach (string file in names.OrderBy(n => n))
            {
                var other = owner.Session.Loaded.FirstOrDefault(d => d.Data.Texts.ContainsKey(file));
                var text = other == null ? File.ReadAllText(owner.Project.FileAt(file)) : other.Data.Texts[file];
                try
                {
                    var xml = MapProject.Parse(text);
                    if (xml.Root.Name != kind) { invalid.Add(file); continue; }
                    files.Add(file);
                    if (selected == null && xml.Descendants("screen").Any(n => n.Value == room.ToString()))
                        selected = file;
                }
                catch (System.Xml.XmlException) { invalid.Add(file); }
            }
            if (targetFile!=null && files.Contains(targetFile)) selected=targetFile;
            Action<string,XElement> open = null;
            open = (file,created) =>
            {
                if (owner != Doc) throw new IOException("Reopen the tool in this room.");
                var page = new ContentPage(this);
                var choose = new ComboBox { ItemsSource = files.Select(n => Path.GetFileNameWithoutExtension(n)).ToArray(),
                    SelectedIndex = files.IndexOf(file), Margin = new Thickness(2), MaxWidth = 210, MinWidth = 140,
                    VerticalContentAlignment = VerticalAlignment.Center };
                page.Top.Children.Add(choose);
                choose.SelectionChanged += (s,e) =>
                {
                    int next = choose.SelectedIndex;
                    if (next < 0 || files[next] == file) return;
                    if (page.Pending)
                    {
                        choose.SelectedIndex = files.IndexOf(file);
                        status.Text = "Apply or cancel the current edits first.";
                        return;
                    }
                    Try(() => open(files[next],null));
                };
                page.Top.Children.Add(B(raven ? "+ Raven" : "+ Message",() =>
                {
                    if (page.Pending) throw new IOException("Apply or cancel the current edits first.");
                    var result = Ui.Ask(this,raven ? "New raven" : "New message","File name",raven ? "raven" : "room"+room);
                    if (result == null) return;
                    string name = result[0].Trim();
                    if (name.EndsWith(ext,StringComparison.OrdinalIgnoreCase)) name = Path.GetFileNameWithoutExtension(name);
                    if (String.IsNullOrEmpty(name) || name.EndsWith(".") || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                        throw new InvalidDataException("Choose a simple file name.");
                    string key = folder + name + ext;
                    if (files.Contains(key,StringComparer.OrdinalIgnoreCase) || File.Exists(owner.Project.FileAt(key)))
                        throw new IOException("Choose a unique file name.");
                    files.Add(key);
                    open(key,raven ? MapContent.Raven(room,name) : MapContent.Message(room));
                }));
                if (invalid.Count > 0)
                {
                    var warning = Ui.Label("Skipped " + invalid.Count + " invalid files",Ui.Muted);
                    warning.ToolTip = String.Join(Environment.NewLine,invalid);
                    page.Top.Children.Add(warning);
                }
                if (file != null)
                {
                    var item = page.Xml(file,created == null ? null : new XElement(created.Name).ToString());
                    if (created != null) page.Changes[file] = item = created;
                    if (item.Name != kind)
                        throw new InvalidDataException("Unexpected root in " + file);
                    if (raven)
                    {
                        page.Records(item,"positions","RavenPosition",() => MapContent.RavenStop(room),
                            p => "Room " + MapContent.Read(p,"screen") + "   " + MapContent.Read(p,"position/X") + ", " + MapContent.Read(p,"position/Y"),
                            p =>
                            {
                                PlaceActor(page,p,"position/X","position/Y",false);
                                page.Flag("Carries treasure",p,"treasure");
                                page.Select("Look",p,"look_direction","Left Right");
                                page.Select("Fly",p,"fly_direction","Left Right");
                                page.Field("Trigger radius",MapContent.Read(p,"trigger_distance"),v =>
                                {
                                    if (String.IsNullOrWhiteSpace(v)) p.SetElementValue("trigger_distance",null);
                                    else MapContent.Find(p,"trigger_distance",true).Value = v;
                                });
                                page.Group("RAVEN");
                                page.Field("Name",item,"name");
                                page.Field("Texture",item,"texture");
                                page.Field("Flight sound",item,"fly_sfx");
                                page.Select("Item",item,"item",MapContent.Items);
                            },item.Elements("positions").Elements("RavenPosition").FirstOrDefault(p => MapContent.Number(p,"screen") == room));
                    }
                    else
                    {
                        var lines = item.Elements("text").Elements("lines").FirstOrDefault();
                        if (lines != null) LineRows(page,lines,lineNumber);
                        PlaceActor(page,item,"hitbox/X","hitbox/Y",true);
                        page.Select("Font",item,"font","Default Gargoyle");
                        page.Select("Bubble",item,"bubble_format/direction","Left Right");
                        page.Select("Anchor X",item,"bubble_format/anchor/X","Left Right");
                        page.Select("Anchor Y",item,"bubble_format/anchor/Y","Down Up");
                        page.Field("Bubble width",item,"bubble_format/width");
                    }
                }
                page.Show(raven ? "Raven" : "Messages",file,item =>
                {
                    if (raven) MapContent.CheckRaven(item,owner.Project.Count);
                    else MapContent.CheckMessage(item,owner.Project.Count);
                });
            };
            open(selected ?? files.FirstOrDefault(),null);
        }
    }
}
