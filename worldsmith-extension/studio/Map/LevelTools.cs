using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        void LevelSettingsPanel()
        {
            RequireMap();
            var page = new ContentPage(this);
            var xml = page.Xml(MapContent.Level,null);
            var about = xml.Element("About");
            if (about == null) throw new InvalidDataException("Missing About in level_settings.xml.");
            page.Field("Map title",about,"title");
            page.Lines("MAP TAGS   ·   ONE PER LINE",xml,"Tags",84);
            page.Group("PROJECT");
            Action<string,string,Action> link = (caption,value,open) =>
            {
                var row = Ui.Grid("145 *","33");
                Ui.Put(row,B(caption,() =>
                {
                    if (page.Pending) throw new IOException("Apply or cancel these settings before switching tools.");
                    open();
                }),0,0);
                Ui.Put(row,Ui.Label(value,Ui.Muted),1,0);
                page.Fields.Children.Add(row);
            };
            var map = Doc.Project;
            link("Screens",map.Count + " rooms",MapLayoutTools);
            link("Areas",RoomTitle(map.Screen),AreaNames);
            link("Text & languages",Locale,TextLanguages);
            link("Credits",xml.Elements("EndingLines").Elements("Credit").Count() + " sections",CreditsPanel);
            page.Group("START AND ENDINGS");
            var position = MapContent.Find(about,"StartData/Position");
            link("Start",position == null || (bool?)position.Attribute(MapContent.Nil) == true ? "Default" :
                "Room " + (1 + Math.Max(0,359 - MapContent.Number(position,"Y"))/360),StartAndBabe);
            var slots = new[] { "Main", "Second", "Third" };
            for (int i = 0; i < slots.Length; i++)
            {
                int index = i + 1;
                string key = i == 0 ? "ending_screen" : "ending_screen_" + slots[i].ToLowerInvariant();
                int n = MapContent.Number(about,key);
                link(slots[i]+" ending", n < 1 || n > map.Count ? "Inactive" : RoomTitle(n), () => StartAndBabe(index));
            }
            page.Show("Map settings",MapContent.Level,root =>
            {
                if (String.IsNullOrWhiteSpace(MapContent.Read(root,"About/title")))
                    throw new InvalidDataException("Enter a map title.");
            });
        }

        void AreaNames() { EditArea(-1,false); }

        void EditArea(int index,bool add,int room=0)
        {
            RequireMap();
            var page = new ContentPage(this);
            var root = page.Xml(MapContent.Areas,"<LocationSettings><locations/></LocationSettings>");
            int here = room==0 ? Doc.Project.Screen : room;
            Func<XElement[]> areas = () => root.Elements("locations").Elements("Location").ToArray();
            if (add)
            {
                if (root.Element("locations")==null) root.Add(new XElement("locations"));
                index=areas().Length;
                root.Element("locations").Add(new XElement("Location",new XElement("name","Area "+here),
                    new XElement("start",here),new XElement("end",here),new XElement("unlock",here)));
            }
            page.Records(root,"locations","Location",() => new XElement("Location",new XElement("name","Area " + here),
                new XElement("start",here),new XElement("end",here),new XElement("unlock",here)),
                entry => MapContent.Read(entry,"start") + "–" + MapContent.Read(entry,"end") + "   " + AreaCaption(entry,PageLanguage(page)),
                entry =>
                {
                    var name = entry.Element("name");
                    if (name!=null) TextRow(page,page.Fields,name,()=>page.RefreshRecords(entry));
                    else page.Field("Name",entry,"name");
                    page.ScreenField("First room",entry,"start");
                    page.ScreenField("Last room",entry,"end");
                    page.ScreenField("Unlock room",entry,"unlock");
                    var line = Ui.Label("",Ui.Muted);
                    line.Margin = new Thickness(5,9,5,4);
                    line.TextWrapping = TextWrapping.Wrap;
                    page.Fields.Children.Add(line);
                    Action update = () =>
                    {
                        int first = MapContent.Number(entry,"start"), last = MapContent.Number(entry,"end");
                        int count = areas().Count(e => e != entry && MapContent.Number(e,"end") >= first && MapContent.Number(e,"start") <= last);
                        line.Text = last < first || first <= 0 ? "" : (last - first + 1) + " rooms" +
                            (MapContent.InArea(entry,here) ? "   ·   Includes room " + here : "") +
                            (count > 0 ? "   ·   Overlaps " + count + (count > 1 ? " areas" : " area") : "");
                    };
                    foreach (var box in page.Fields.Children.OfType<Grid>().SelectMany(g => g.Children.OfType<TextBox>()))
                        box.TextChanged += (s,e) => update();
                    update();
                },index>=0 ? areas().ElementAt(index) : areas().FirstOrDefault(e => MapContent.InArea(e,here)));
            page.Show("Area names",MapContent.Areas,xml =>
            {
                foreach (var entry in areas()) MapContent.CheckArea(entry,page.Owner.Project.Count);
            });
        }

        void CreditsPanel()
        {
            RequireMap();
            var page = new ContentPage(this);
            var root = page.Xml(MapContent.Level,null);
            page.Records(root,"EndingLines","Credit",() => new XElement("Credit",new XElement("header","New section"),new XElement("people")),
                entry => MapContent.Read(entry,"header") + "   ·   " + entry.Elements("people").Elements("string").Count(),
                entry =>
                {
                    var heading = page.Field("Heading",entry,"header");
                    var names = page.Lines("NAMES   ·   ONE PER LINE",entry,"people",178);
                    var title = Ui.Label("",Ui.Accent,15,true);
                    var people = Ui.Label("",Ui.Text,14);
                    title.TextAlignment = people.TextAlignment = TextAlignment.Center;
                    title.TextWrapping = people.TextWrapping = TextWrapping.Wrap;
                    Action preview = () => { title.Text = heading.Text; people.Text = names.Text; };
                    heading.TextChanged += (s,e) => preview();
                    names.TextChanged += (s,e) => preview();
                    preview();
                    page.Fields.Children.Add(title);
                    page.Fields.Children.Add(people);
                });
            page.Show("Credits",MapContent.Level,xml =>
            {
                foreach (var entry in xml.Elements("EndingLines").Elements("Credit"))
                    if (String.IsNullOrWhiteSpace((string)entry.Element("header")) ||
                        String.IsNullOrWhiteSpace((string)entry.Elements("people").Elements("string").FirstOrDefault()))
                        throw new IOException("Each credit section needs a heading and at least one name.");
            });
        }

        void EarthquakesPanel()
        {
            RequireMap();
            var page = new ContentPage(this);
            var root = page.Xml(MapContent.Earthquakes,"<EarthquakeSettings><screens/></EarthquakeSettings>");
            page.ScreenSet(root);
            page.Show("Earthquakes",MapContent.Earthquakes,xml => {});
        }

        void WardrobePanel()
        {
            RequireMap();
            const string file = "king/skin_settings.xml";
            var page = new ContentPage(this);
            var root = page.Xml(file,"<SkinSettings><skins/></SkinSettings>");
            page.Records(root,"skins","Skin",() => XElement.Parse("<Skin><item>Crown</item><texture>crown</texture><layers><SkinLayer>Hat</SkinLayer></layers></Skin>"),
                entry => MapContent.Read(entry,"item") + "   " + MapContent.Read(entry,"texture"),entry =>
                {
                    page.Select("Item",entry,"item",MapContent.Items);
                    var texture = page.Field("Texture",entry,"texture");
                    page.Group("LAYERS");
                    var flags = new WrapPanel();
                    foreach (string name in new[] {"Hat","Boots","SnakeRing","Shirt","Cape"})
                    {
                        var box = new CheckBox { Content = name, Foreground = Ui.Brush(Ui.Text), Margin = new Thickness(5),
                            IsChecked = entry.Elements("layers").Elements("SkinLayer").Any(n => n.Value == name) };
                        box.Click += (s,e) =>
                        {
                            var layers = MapContent.Find(entry,"layers",true);
                            if (box.IsChecked == true) layers.Add(new XElement("SkinLayer",name));
                            else layers.Elements("SkinLayer").Where(n => n.Value == name).Remove();
                        };
                        flags.Children.Add(box);
                    }
                    page.Fields.Children.Add(flags);
                    var sheet = new Image { Stretch = Stretch.Uniform, MaxHeight = 250, Margin = new Thickness(2,8,2,2) };
                    RenderOptions.SetBitmapScalingMode(sheet,BitmapScalingMode.NearestNeighbor);
                    Action preview = () => sheet.Source = String.IsNullOrWhiteSpace(texture.Text) ? null : page.Image("king/"+texture.Text+".png");
                    texture.LostFocus += (s,e) => Try(preview);
                    preview();
                    page.Fields.Children.Add(sheet);
                });
            page.Show("Wardrobe",file,xml =>
            {
                foreach (var skin in xml.Elements("skins").Elements("Skin"))
                    if (String.IsNullOrWhiteSpace(MapContent.Read(skin,"texture")) || !skin.Elements("layers").Elements("SkinLayer").Any())
                        throw new InvalidDataException("Choose a texture and at least one layer for " + MapContent.Read(skin,"item") + ".");
            });
        }

        void WeatherPanel() { WeatherPanel(null); }
        void WeatherPanel(string selected)
        {
            RequireMap();
            var page = new ContentPage(this);
            var root = page.Xml(MapContent.Weather,"<WeatherEffect><weathers/></WeatherEffect>");
            int here = Doc.Project.Screen;
            var weathers = root.Elements("weathers").Elements("Weather");
            var first = weathers.FirstOrDefault(w => selected == null ? w.Elements("screens").Elements("int").Any(n => (int)n == here) :
                MapContent.Read(w,"name") == selected);
            page.Records(root,"weathers","Weather",() => new XElement("Weather",new XElement("name",selected ?? "rain"),new XElement("fps",12),
                new XElement("screens",new XElement("int",here))), entry => MapContent.Read(entry,"name"),entry =>
                {
                    var path = page.Field("Particle folder",entry,"name");
                    path.ToolTip = "Folder under particles";
                    AssetLink(page.Fields,()=>"particles/"+path.Text,()=>page.Pending);
                    page.Field("FPS",entry,"fps");
                    page.Flag("Foreground",entry,"foreground");
                    page.ScreenSet(entry);
                    var folder = page.Owner.Project.FileAt("particles");
                    if (!Directory.Exists(folder)) return;
                    var names = Directory.GetDirectories(folder).Select(p => Path.GetFileName(p))
                        .OrderBy(n => n).ToArray();
                    if (names.Length == 0) return;
                    page.Group("PARTICLE SETS");
                    var list = new WrapPanel();
                    foreach (string name in names)
                        list.Children.Add(B(name, () => path.Text = name));
                    page.Fields.Children.Add(list);
                },first);
            page.Show("Weather",MapContent.Weather,xml =>
            {
                foreach (var weather in xml.Elements("weathers").Elements("Weather"))
                {
                    MapContent.Require(weather,"fps",1,int.MaxValue);
                    string name = MapContent.Read(weather,"name");
                    if (String.IsNullOrWhiteSpace(name)) throw new InvalidDataException("Choose a particle folder.");
                    page.Owner.Project.FileAt("particles/"+name);
                }
            });
        }

        void ParticlePanel()
        {
            RequireMap();
            var page = new ContentPage(this);
            var timer = new DispatcherTimer();
            var weather = page.Xml(MapContent.Weather,"<WeatherEffect><weathers/></WeatherEffect>");
            string current = null;
            page.Top.Children.Add(B("Weather",() => WeatherPanel(current)));
            page.Top.Children.Add(B("Snow spans",HitboxTools));
            page.Top.Children.Add(B("Files",() => BrowseAssets("particles/")));
            var folder = page.Owner.Project.FileAt("particles");
            var player = new Image { Stretch = Stretch.Uniform, MaxHeight = 208 };
            RenderOptions.SetBitmapScalingMode(player,BitmapScalingMode.NearestNeighbor);
            var selected = Ui.Label("",Ui.Muted);
            var bar = Ui.Grid("60 * 78","34");
            var seek = Ui.Put(bar,new Slider { Minimum = 0, Maximum = 0, IsSnapToTickEnabled = true, TickFrequency = 1,
                VerticalAlignment = VerticalAlignment.Center },1,0);
            string[] frames = new string[0];
            var toggle = Ui.Put(bar,B("Play",() => timer.IsEnabled = !timer.IsEnabled),0,0);
            Ui.Put(bar,B("Edit PNG",() =>
            {
                page.RequireOwner();
                string path = page.Owner.Project.FileAt(frames[(int)seek.Value]);
                HideInspector();
                var existing = docs.FirstOrDefault(d => !d.Map && string.Equals(d.Path,path,StringComparison.OrdinalIgnoreCase));
                if (existing == null) Open(path,1); else Switch(existing);
            }),2,0);
            toggle.Click += (s,e) => toggle.Content = timer.IsEnabled ? "Pause" : "Play";
            page.Fields.Children.Add(player);
            page.Fields.Children.Add(selected);
            page.Fields.Children.Add(bar);
            bar.Visibility = Visibility.Collapsed;
            Action draw = () =>
            {
                string frame = frames[(int)seek.Value];
                player.Source = page.Image(frame);
                selected.Text = ((int)seek.Value + 1) + " / " + frames.Length + "   ·   " + Path.GetFileName(frame);
            };
            seek.ValueChanged += (s,e) =>
            {
                try { draw(); }
                catch (Exception ex) { timer.Stop(); toggle.Content = "Play"; selected.Text = ex.Message; }
            };
            timer.Tick += (s,e) =>
            {
                if (!page.Body.IsVisible || page.Owner != Doc) { timer.Stop(); toggle.Content = "Play"; return; }
                seek.Value = (seek.Value + 1) % frames.Length;
            };
            if (Directory.Exists(folder))
                foreach (string dir in Directory.GetDirectories(folder).OrderBy(n => n))
                {
                    string name = Path.GetFileName(dir);
                    string prefix = "particles/" + name + "/";
                    var images = Directory.GetFiles(page.Owner.Project.FileAt(prefix),"*.png").OrderBy(p => p)
                        .Select(p => prefix + Path.GetFileName(p)).ToArray();
                    if (images.Length == 0) continue;
                    var row = Ui.Grid("* 94","36");
                    Action pick = () =>
                    {
                        timer.Stop();
                        toggle.Content = "Play";
                        toggle.IsEnabled = images.Length > 1;
                        bar.Visibility = Visibility.Visible;
                        current = name;
                        var effect = weather.Elements("weathers").Elements("Weather").FirstOrDefault(w => MapContent.Read(w,"name") == name);
                        int fps = Math.Max(1,Math.Min(60,MapContent.Number(effect,"fps",12)));
                        timer.Interval = TimeSpan.FromSeconds(1.0 / fps);
                        frames = images;
                        seek.Maximum = frames.Length - 1;
                        seek.Value = 0;
                        draw();
                    };
                    Ui.Put(row,B(name,pick),0,0);
                    Ui.Put(row,Ui.Label(images.Length + " frames",Ui.Muted),1,0);
                    page.Fields.Children.Add(row);
                    if (current == null) pick();
                }
            if (current == null) selected.Text = "No particle PNGs";
            ShowInspector("Particles",page.Body,timer.Stop);
        }
    }
}
