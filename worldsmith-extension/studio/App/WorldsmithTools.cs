using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        readonly Dictionary<string,List<string>> toolGroups = new Dictionary<string,List<string>>();

        void RegisterMapTools()
        {
            Action<string,string,Action> add = (section, name, action) =>
            {
                if (!toolGroups.ContainsKey(section)) toolGroups.Add(section, new List<string>());
                toolGroups[section].Add(name);
                if (action != null) commands[name] = action;
            };
            Action<string, string> alias = (section, names) =>
            {
                foreach (string name in names.Split('|')) add(section, name, null);
            };
            alias("Project", "Map settings|Areas|Credits|Endings|Screen count and resolution…|Project files|World overview|Review changes");
            alias("Project", "Map mods|Text & languages|Switch Blocks|Switch visuals");
            commands["Locations"] = AreaNames;
            add("Project", "Wardrobe", WardrobePanel);
            add("Project", "Ending artwork", () => BrowseAssets("ending/"));
            add("Project", "Fonts", () => BrowseAssets("font/"));
            add("Screens", "Hitboxes", () => Mode("Terrain"));
            foreach (string role in new[] { "Background", "Midground", "Foreground" })
                add("Screens", role, () =>
                {
                    int i = D.Layers.FindIndex(l => l.Role == role);
                    if (i < 0) throw new InvalidOperationException("No " + role + " in this room.");
                    SelectLayer(i);
                });
            add("Screens", "Masks", () => BrowseAssets("screens/masks/"));
            add("Screens", "Props", () => RecordPanel("Props", Doc.Project.Props, "PropData",
                "<PropData><type>prop</type><Position><X>0</X><Y>0</Y></Position><flipped>false</flipped></PropData>"));
            add("Screens", "Prop definitions", () => RecordPanel("Prop definitions", Doc.Project.Settings, "PropSetting", null));
            add("Screens", "Scrolling images", () => RecordPanel("Scrolling images", "screens/scrolling/scroll" + Doc.Project.Screen + ".xml", "Layer",
                "<Layer><texture>image</texture><position>0</position><scroll_multiplier>1</scroll_multiplier></Layer>",
                "<ScrollingBGdata><scroll_speed>1</scroll_speed><layers/></ScrollingBGdata>"));
            add("Screens", "Hidden walls", () => RecordPanel("Hidden walls", "props/hidden_walls/hidden_wall" + Doc.Project.Screen + ".xml", "RaymanData",
                "<RaymanData><texture_name>wall</texture_name><use_screen_coords>true</use_screen_coords><Position><X>0</X><Y>0</Y></Position><hitboxes><Rectangle><X>0</X><Y>0</Y><Width>16</Width><Height>16</Height></Rectangle></hitboxes></RaymanData>",
                "<RaymanCollection><walls/></RaymanCollection>"));
            foreach (var kind in new[] { "NPCs", "Dialogue", "Merchants" })
                add("Screens", kind, () => CharacterTools(kind));
            add("Screens", "Babe and start data", StartAndBabe);
            add("Screens", "Hitboxes and snow spans", HitboxTools);
            add("Screens", "Messages", () => ScreenFiles(false));
            add("Screens", "Raven", () => ScreenFiles(true));
            add("Screens", "World items", WorldItemsPanel);
            alias("Atmosphere", "Weather|Earthquakes|Background sounds|Music events|Audio");
            add("Atmosphere", "Sound settings", SoundProperties);
            add("Atmosphere", "Particles", ParticlePanel);
            alias("Terrain and tiles", "Block library|MME slope brush|Surface recipe|Link matching tiles|Fill with linked tile|Make tiles unique|Update matching tiles|Transform stamp");
            add("Terrain and tiles", "Tileset files", () => BrowseAssets("tile"));
            alias("Scene", "Native objects|Scene logic|Add…|Repeat in rooms…|Mapping XML|Transitions|Moving platforms");
            alias("Play and build", "Play from spawn|Play from here|Jump preview|Game view|Session details|Prepare test copy|Build storage|Check map|Build log|Build to folder|Build / Workshop");
            alias("Extensions", "Project modules|Project metadata|Source platforms|Art provider|Check source project|Regenerate map");
            alias("Projects", "Projects…|New project…|Open project folder…|Project workspace|Tileset manager|Test tileset|Studio settings");
            alias("Workshop", "My Workshop items…|Workshop levels|Workshop skins|Workshop sets|Workshop mods");
        }

        void OpenOtherProject()
        {
            string path = DirectoryPicker("Open a map, skin, set, tileset or mod");
            if (path != null) Resume(path);
        }

        void MapTools()
        {
            var root = Ui.Grid("*", "36 *");
            var query = Ui.Entry("");
            query.ToolTip = "Filter tools";
            var find = Ui.Grid("Auto *", "*");
            Ui.Put(find, Ui.Label("Find", Ui.Muted), 0, 0);
            Ui.Put(find, query, 1, 0);
            Ui.Put(root, find, 0, 0);
            var results = new StackPanel();
            Ui.Put(root, Ui.Scroll(results), 0, 1);
            Action filterTools = () =>
            {
                results.Children.Clear();
                foreach (var category in toolGroups)
                {
                    if (!Doc.Map && category.Key != "Projects" && category.Key != "Workshop") continue;
                    var items = category.Value.Where(k => (category.Key + " " + k).IndexOf(query.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
                    if (items.Length == 0) continue;
                    Section(results, category.Key.ToUpperInvariant());
                    var cells = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
                    foreach (string name in items)
                    {
                        var button = B(name, () => { HideInspector(); Run(name); }, name);
                        button.Content = new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                        button.MinHeight = 32;
                        button.HorizontalContentAlignment = HorizontalAlignment.Left;
                        button.IsEnabled = category.Key != "Extensions" || name == "Project modules" || Doc.Project.Provider;
                        cells.Children.Add(button);
                    }
                    results.Children.Add(cells);
                }
            };
            query.TextChanged += (s,e) => filterTools();
            filterTools();
            ShowInspector("Tools", root);
            query.Focus();
        }

        void RecordPanel(string name, string file, string tag, string prototype, string empty = null)
        {
            RequireMap();
            if (!Doc.Project.Xml.ContainsKey(file) && !File.Exists(Doc.Project.FileAt(file)) && empty == null)
            {
                BrowseAssets(Path.GetDirectoryName(file).Replace('\\','/'));
                status.Text = "No " + file + " in this map.";
                return;
            }
            EnsureSource(file, empty);
            var owner = Doc;
            string initial = D.Texts[file];
            var source = MapProject.Parse(initial);
            var group = source.Root.Elements().FirstOrDefault(n => n.Name != "scroll_speed");
            var pane = Ui.Grid("*", "Auto Auto * Auto");
            var records = new ComboBox { Margin = new Thickness(2, 4, 2, 4) };
            Ui.Put(pane, records, 0, 0);
            var bar = new WrapPanel();
            Ui.Put(pane, bar, 0, 1);
            var fields = new StackPanel();
            Ui.Put(pane, Ui.Scroll(fields), 0, 2);
            var footer = Ui.Row();
            Ui.Put(pane, footer, 0, 3);
            var elements = source.Root.DescendantsAndSelf(tag).ToList();
            if (elements.Any()) group = elements[0].Parent;
            if (elements.Count == 0 && prototype == null)
            {
                OpenXml(file);
                return;
            }
            bool changing = false;
            Action draw = () =>
            {
                if (changing) return;
                fields.Children.Clear();
                int index = records.SelectedIndex;
                if (index < 0) return;
                var entry = elements[index];
                var values = entry.DescendantsAndSelf().Where(n => !n.HasElements);
                if (tag == "Layer") values = source.Root.Elements("scroll_speed").Concat(values);
                foreach (var item in values)
                {
                    string caption = string.Join(" / ", item.AncestorsAndSelf().Reverse().SkipWhile(n => n != entry).Skip(1).Select(n => n.Name.LocalName));
                    if (caption.Length == 0) caption = item.Name.LocalName;
                    var label = Ui.Label(caption.Replace('_',' '), Ui.Muted);
                    label.ToolTip = caption;
                    label.Margin = new Thickness(5, 6, 2, 1);
                    fields.Children.Add(label);
                    bool flag;
                    if (bool.TryParse(item.Value, out flag))
                    {
                        var check = new CheckBox { IsChecked = flag, Margin = new Thickness(6,3,2,6) };
                        check.Click += (s,e) => item.Value = check.IsChecked == true ? "true" : "false";
                        fields.Children.Add(check);
                    }
                    else
                    {
                        var input = Ui.Entry(item.Value);
                        input.TextChanged += (s,e) => { if (input.Text != item.Value) item.Value = input.Text; };
                        fields.Children.Add(input);
                    }
                }
            };
            Action<int> refresh = index =>
            {
                changing = true;
                records.ItemsSource = elements.Select((x,i) => (i+1) + "   " + ((string)x.Element("name") ?? (string)x.Element("type") ?? (string)x.Element("texture") ?? (string)x.Element("texture_name") ?? (string)x.Element("item") ?? (x.HasElements ? tag : x.Value))).ToArray();
                records.SelectedIndex = Math.Min(index, elements.Count-1);
                changing = false;
                draw();
            };
            records.SelectionChanged += (s,e) => draw();
            if (prototype != null && group != null)
                bar.Children.Add(B("Add", () =>
                {
                    var record = XElement.Parse(prototype);
                    group.Add(record);
                    elements.Add(record);
                    refresh(elements.Count-1);
                }));
            if (tag != "About" && !elements.Contains(source.Root))
            {
                bar.Children.Add(B("Duplicate", () =>
                {
                    if (records.SelectedIndex < 0) return;
                    var original = elements[records.SelectedIndex];
                    var copy = new XElement(original);
                    original.Parent.Add(copy);
                    elements.Add(copy);
                    refresh(elements.Count-1);
                }));
                bar.Children.Add(B("Remove", () =>
                {
                    int i = records.SelectedIndex;
                    if (i < 0) return;
                    elements[i].Remove();
                    elements.RemoveAt(i);
                    refresh(i);
                }));
            }
            footer.Children.Add(B("Apply", () =>
            {
                if (owner != Doc || owner.Data.Texts[file] != initial) throw new IOException("The draft changed. Reopen " + name + ".");
                if (!XNode.DeepEquals(source.Root, MapProject.Parse(initial).Root))
                {
                    string xml = source.ToString(SaveOptions.DisableFormatting);
                    MapProject.Parse(xml);
                    owner.Edit(d => d.Texts[file] = xml);
                }
                HideInspector();
                Update();
            }, "Apply as one draft edit", true));
            footer.Children.Add(B("Source", () => OpenXml(file)));
            refresh(0);
            ShowInspector(name + "   /   " + Doc.Project.Screen, pane);
        }
    }
}
