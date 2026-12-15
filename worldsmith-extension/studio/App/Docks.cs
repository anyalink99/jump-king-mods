using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        bool docked;
        Document Asset(string path)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            return docs.FirstOrDefault(d => !d.Map && string.Equals(d.SheetSource != null ? d.SheetSource.Image : d.Path, path, StringComparison.OrdinalIgnoreCase) && d.Dirty);
        }

        Dictionary<string, byte[]> DraftFiles()
        {
            RequireMap();
            Document guard;
            var files = Doc.Session.Collect(out guard);
            ModuleOutputs(files);
            if (Doc.Project.Provider && files.Keys.Any(k => !k.StartsWith(Doc.Project.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                throw new IOException("Generated inputs changed. Save and run Regenerate map before testing.");
            foreach (var d in docs.Where(d => !d.Map && d.Dirty))
            {
                string name = d.SheetSource == null ? d.Path : d.SheetSource.Image;
                if (name == null || !name.StartsWith(Doc.Project.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !name.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (d.Revisions.ContainsKey(name) && Storage.Hash(name) != d.Revisions[name])
                    throw new IOException("Image changed on disk. " + name);
                byte[] metadata;
                if (d.SheetSource != null && d.Data.Count != d.SheetSource.Columns * d.SheetSource.Rows)
                    throw new IOException("The frame count changed. Update the prop first.");
                files[name] = d.SheetSource == null ? Storage.Png(d.Data.W, d.Data.H, d.Data.Art(0)) : Animation.Sheet(d.Data, d.SheetSource.Columns, 0, out metadata);
            }

            return files;
        }

        void Dock(string title, FrameworkElement content, int height = 250)
        {
            if (docked)
                CloseDock();
            docked = true;
            timeline.Children.Clear();
            var bar = Ui.Grid("* Auto", "*");
            Ui.Put(bar, Ui.Label(title, Ui.Accent, 12, true), 0, 0);
            Ui.Put(bar, B("×", CloseDock, "Close panel"), 1, 0);
            Ui.Put(timeline, bar, 0, 0);
            Ui.Put(timeline, content, 0, 1);
            frame.RowDefinitions[5].Height = new GridLength(Math.Min(height, Math.Max(192, ActualHeight - 410)));
        }

        void CloseDock()
        {
            if (!docked)
                return;
            docked = false;

            listenerChanged = null;
            monitor.Close();
            frame.RowDefinitions[5].Height = new GridLength(Doc.Map || miniature ? 35 : 144);
            Timeline();
            View.Focus();
        }

        void SourcePane(string title, string text, Action<string> apply)
        {
            var grid = Ui.Grid("* Auto", "*");
            var box = Ui.Entry(text);
            box.AcceptsReturn = box.AcceptsTab = true;
            box.FontFamily = new FontFamily("Consolas");
            box.FontSize = 13;
            box.VerticalContentAlignment = VerticalAlignment.Top;
            box.IsReadOnly = apply == null;
            box.HorizontalScrollBarVisibility = box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            Ui.Put(grid, box, 0, 0);
            if (apply != null)
            {
                var button = B("Apply", () =>
                {
                    apply(box.Text);
                    CloseDock();
                }, "Apply to draft", true);
                button.VerticalAlignment = VerticalAlignment.Top;
                Ui.Put(grid, button, 1, 0);
            }

            Dock(title, grid, 288);
            FocusBuildIssue(title, box);
        }

        void EnsureSource(string relative, string fallback = null)
        {
            var map = Doc.Project;
            if (map.Xml.ContainsKey(relative))
                return;
            string file = map.FileAt(relative);
            string value = File.Exists(file) ? File.ReadAllText(file) : fallback;
            if (value == null)
                throw new FileNotFoundException(relative);
            MapProject.Parse(value);
            Doc.Watch(file);
            map.Xml[relative] = file;
            Doc.Saved.Texts[relative] = value;
            Doc.Data.Texts[relative] = Doc.Session.Loaded.Where(d => d != Doc && d.Data.Texts.ContainsKey(relative)).Select(d => d.Data.Texts[relative]).FirstOrDefault() ?? value;
        }

        void MapSettings()
        {
            RequireMap();
            if (Doc.Project.Provider) ProviderTool("metadata");
            else LevelSettingsPanel();
        }

        void OpenXml(string relative)
        {
            relative = relative.Replace('\\', '/');
            EnsureSource(relative);
            Xml(relative);
        }

        void JumpToIssue(string relative, int room)
        {
            RequireMap();
            if (room > 0 && room <= Doc.Project.Count)
                Screen(room);
            if (string.IsNullOrEmpty(relative))
                return;
            if (Path.IsPathRooted(relative))
            {
                if (!relative.StartsWith(Doc.Project.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    return;
                relative = Files.Relative(Doc.Project.Root, relative);
            }

            if (relative.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && File.Exists(Doc.Project.FileAt(relative)))
                OpenXml(relative);
        }

        void Changes()
        {
            RequireMap();
            var draft = Doc.Session;
            var entries = new StackPanel();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string, Document, Action, Action<Drawing>> add = (name, doc, inspect, revert) =>
            {
                if (!visited.Add(name))
                    return;
                var row = Ui.Grid("85 * 86", "30");
                Ui.Put(row, B("Room " + doc.Project.Screen, () => Screen(doc.Project.Screen)), 0, 0);
                var b = B(name, inspect, "Compare");
                b.HorizontalContentAlignment = HorizontalAlignment.Left;
                Ui.Put(row, b, 1, 0);
                Ui.Put(row, B("Revert", () =>
                {
                    doc.Edit(revert);
                    Update();
                    Changes();
                }), 2, 0);
                entries.Children.Add(row);
            };
            foreach (var doc in draft.Changed)
            {
                var map = doc.Project;
                var current = doc.Data;
                var prior = doc.Saved;
                foreach (var k in current.Texts.Keys.Where(k => !k.StartsWith("@provider/") && prior.Texts.ContainsKey(k) && prior.Texts[k] != current.Texts[k]))
                {
                    string key = k;
                    add(key, doc, () =>
                    {
                        var pair = Ui.Grid("* *", "*");
                        int n = 0;
                        foreach (var text in new[]
                        {
                            prior.Texts[key],
                            current.Texts[key]
                        }

                        )
                        {
                            var v = Ui.Entry(text);
                            v.IsReadOnly = true;
                            v.AcceptsReturn = true;
                            v.FontFamily = new FontFamily("Consolas");
                            v.VerticalContentAlignment = VerticalAlignment.Top;
                            v.VerticalScrollBarVisibility = v.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
                            Ui.Put(pair, v, n++, 0);
                        }

                        Dock("Saved   /   Draft      " + key, pair);
                    }, d => d.Texts[key] = prior.Texts[key]);
                }

                foreach (var path in current.Files.Keys.Where(k => !prior.Files.ContainsKey(k) || current.Files[k] != prior.Files[k]))
                {
                    string name = path;
                    string key = null;
                    if (doc.Project.Provider)
                        doc.Project.ProviderInfo.Patches.TryGetValue(name, out key);
                    add(name, doc, () => SourcePane(name, key == null ? current.Files[name].Length + " bytes" : PrettyJson(current.Texts[key]), null), d =>
                    {
                        if (prior.Files.ContainsKey(name))
                            d.Files[name] = prior.Files[name];
                        else
                            d.Files.Remove(name);
                        if (key != null && prior.Texts.ContainsKey(key))
                            d.Texts[key] = prior.Texts[key];
                    });
                }

                foreach (var role in new[]
                {
                    "Artwork",
                    "Collision"
                }

                )
                {
                    bool collision = role == "Collision";
                    if (collision ? !current.Layers.Any(l => l.Role == "Collision") || current.Layers.Single(l => l.Role == "Collision").Cels[0].SequenceEqual(prior.Layers.Single(l => l.Role == "Collision").Cels[0]) : current.Same(prior, true))
                        continue;
                    Func<Drawing, int[]> pixels = d => collision ? d.Layers.Single(l => l.Role == "Collision").Cels[0] : d.Art(0);
                    add(role + "   /   " + map.Screen, doc, () =>
                    {
                        var pair = Ui.Grid("* *", "*");
                        int i = 0;
                        foreach (var d in new[]
                        {
                            prior,
                            current
                        }

                        )
                            Ui.Put(pair, new Image { Source = Storage.Bitmap(480, 360, pixels(d)), Stretch = Stretch.Uniform }, i++, 0);
                        Dock("Saved   /   Draft      " + role + " " + map.Screen, pair);
                    }, d =>
                    {
                        if (collision)
                            d.Layers.Single(l => l.Role == "Collision").Cels[0] = pixels(prior);
                        else
                        {
                            var terrain = d.Layers.FirstOrDefault(l => l.Role == "Collision");
                            d.Layers = prior.Layers.Where(l => l.Role != "Collision").Select(l => l.Copy()).ToList();
                            if (terrain != null)
                                d.Layers.Add(terrain);
                            d.Palette = new List<int>(prior.Palette);
                            d.Recipe = prior.Recipe;
                            d.Seed = prior.Seed;
                            d.Current = Math.Min(d.Current, d.Layers.Count - 1);
                        }
                    });
                }
            }

            Dock("Changes   ·   " + visited.Count, Ui.Scroll(entries));
        }

        bool ObjectPanel()
        {
            if (View.InObjectFocus)
                side.Children.Add(B("‹  Done", () => View.HandleObjectFocus(Key.Escape), "Return to the previous selection   Esc"));
            if (View.Selected.Count == 0)
            {
                if (!View.InObjectFocus)
                    return false;
                foreach (var child in View.Inspectable)
                    side.Children.Add(B(child.ToString(), () => View.Select(child, false)));
                return true;
            }

            // ordinal selectors count hidden siblings too
            var available = View.CurrentScene.Items;
            if (View.Selected.Count == 0)
                return false;
            var selected = View.Selected.GroupBy(o => o.Key).Select(g => g.First()).ToArray();
            var selection = Ui.Row();
            side.Children.Add(selection);
            selection.Children.Add(B(View.InObjectFocus ? "Group" : "‹  Objects", () =>
            {
                View.Selected.Clear();
                Inspector();
                View.InvalidateVisual();
            }));
            if (!View.InObjectFocus || View.Inspectable.Count() > selected.Length)
                selection.Children.Add(B("Focus", () =>
                {
                    View.HandleObjectFocus(Key.Enter);
                    View.Focus();
                }, "Edit selection in place   Enter"));
            if (selected.Length > 1)
            {
                Section(side, selected.Length + " OBJECTS");
                foreach (var child in selected)
                    side.Children.Add(B(child.ToString(), () => View.Select(child, false)));
                return true;
            }

            var item = selected[0];
            if (item.Source.StartsWith(MapContent.People,StringComparison.OrdinalIgnoreCase))
            {
                var links=new WrapPanel();
                string kind=item.Source.Contains("/merchant/") ? "Merchants" : "NPCs";
                links.Children.Add(B("Placement",()=>CharacterTools(kind,item.Source)));
                links.Children.Add(B("Animation",()=>CharacterTools(kind,item.Source,-1,true)));
                links.Children.Add(B("Dialogue",()=>CharacterTools("Dialogue",item.Source)));
                side.Children.Add(links);
            }
            if (item.Source.StartsWith(MapContent.Messages,StringComparison.OrdinalIgnoreCase))
                side.Children.Add(B("Message",()=>ScreenFiles(false,item.Source)));
            Section(side, item.ToString());
            LinkedObjects(item);
            if (SchemaProperties(item)) return true;
            RefreshObjects();
            var matches = Doc.Project.Objects.Where(o => o.Name == item.Id && o.File == item.Source);
            int ordinal = available.TakeWhile(o => o != item).Count(o => o.Id == item.Id && o.Source == item.Source);
            var native = matches.Skip(ordinal).FirstOrDefault();
            if (native != null)
            {
                var controls = Ui.Row();
                side.Children.Add(controls);
                if (native.Image != null && native.Animation)
                    controls.Children.Add(B("Animate", () => Control(native, "Edit animation")));
                if (native.Image != null)
                    controls.Children.Add(B("Art", () => Control(native, "Open artwork")));
                controls.Children.Add(B("Control", () => Control(native, "Add controller")));
                if (native.Animation)
                    side.Children.Add(B("Play once on entry", () => PlayOnEntry(native)));
            }

            if (item.Kind == "Platform" && item.Element.Name == "Platform")
                PathPanel(item);
            if (item.Pose != null && item.Pose != item.Element)
            {
                var transform=(string)item.Pose.Attribute("id");
                var dependents=Doc.Project.Index(D).Uses(transform).ToList();
                side.Children.Add(B("Transform · "+dependents.Count+" uses", () => {
                    var target=Doc.Project.Index(D).Records.FirstOrDefault(r=>r.Id==transform && r.Item.Source==item.PoseSource);
                    if(target!=null){RememberObject();RevealRecord(target,false);}
                    else OpenObjectSource(new CanvasObject { Source = item.PoseSource, Element = item.Pose, Id = transform });
                },string.Join("\n",dependents.Select(r=>r.ToString()))));
            }

            var original=D.Texts.ContainsKey(item.Source)?D.Texts[item.Source]:null;
            var recipes = Doc.Project.Index(D).Recipes;
            string recipe = (string)item.Element.Attribute("recipe");
            if (recipe != null && recipes.ContainsKey(recipe))
                side.Children.Add(B("Recipe", () => OpenXml(recipes[recipe]), recipe));
            var draft = PropertyDraft(item);
            Action<string, string, Action<string>> add = (key, value, set) =>
            {
                var row = Ui.Grid("88 *", "31");
                Ui.Put(row, Ui.Label(key, Ui.Muted), 0, 0);
                var entry = Ui.Entry(value);
                Ui.Put(row, entry, 1, 0);
                entry.TextChanged+=(s,e)=>set(entry.Text);
                side.Children.Add(row);
            };
            foreach (var node in draft.DescendantsAndSelf())
            {
                if (!node.HasElements && !node.HasAttributes)
                    add(node.Name.LocalName, node.Value, v => node.Value = v);
                bool named = (node.Name == "Value" || node.Name == "Arg") && node.Attribute("name") != null;
                foreach (var a in node.Attributes().Where(a => !a.IsNamespaceDeclaration && !(named && a.Name == "name") && a.Name != "kind"))
                    add(named && a.Name == "value" ? (string)node.Attribute("name") : a.Name.LocalName, a.Value, v => a.Value = v);
            }

            Action<XElement> write = value =>
            {
                if (!D.Texts.ContainsKey(item.Source))
                    throw new InvalidOperationException("This object belongs to a generated source.");
                if (D.Texts[item.Source]!=original)throw new IOException("The source changed. Reselect the object.");
                if (value != null && XNode.DeepEquals(value, item.Element))
                    return;
                if(item.Element.Name=="Component" && item.Kind=="transform")
                {
                    var uses=Doc.Project.Index(D).Uses(item.Id).ToArray();
                    if(uses.Length>1 && MessageBox.Show(this,string.Join("\n",uses.Select(u=>u.ToString())),"Edit shared transform?",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
                }
                Change(d =>
                {
                    item.Replace(d, value);
                    if (item.Source == MegaMappingExpansion.MovingPlatformPlan.PathName)
                        MegaMappingExpansion.MovingPlatformPlan.Parse(d.Texts[item.Source], Doc.Project.Count);
                });
                if (value == null)
                {
                    View.ClearObjectFocus();
                    View.Selected.Clear();
                    Inspector();
                }
            };
            side.Children.Add(B("Apply", () =>
            {
                write(draft);
            }, "Apply properties", true));
            if (item.Element.Name == "PropData" || item.Element.Name == "Layer" && item.Element.Element("texture") != null)
            {
                side.Children.Add(B("Make unique", () =>
                {
                    var name = Ui.Ask(this, "Copy prop", "Type", (string)item.Element.Element(item.Element.Name == "Layer" ? "texture" : "type") + "_copy");
                    if (name != null)
                    {
                        View.MakeUnique(item, name[0]);
                        Update();
                    }
                }));
            }

            if (item.Source == MapProject.Scene)
            {
                var entries = ScenePlacements.Items(D.Texts[MapProject.Scene], Doc.Project.Screen);
                int index = Array.FindIndex(entries, e => new CanvasObject { Source = item.Source, Element = e }.Key == item.Key);
                if (index >= 0 && entries[index].Parent.Name == "Screen")
                    side.Children.Add(B("Copy to rooms", () => CopyObjects(new[] { index })));
                side.Children.Add(B("References", () => SourcePane(item.Id, string.Join(Environment.NewLine, ScenePlacements.Dependencies(D.Texts[MapProject.Scene], item.Element)), null)));
            }

            if (item.CanRemove) side.Children.Add(B("Remove", () => write(null)));
            return true;
        }

        void Structure(bool platforms)
        {
            RequireMap();
            string path = "screens/mega-mapping-expansion/" + (platforms ? "moving-platforms" : "transitions") + ".xml";
            EnsureSource(path, platforms ? "<MovingPlatforms version=\"1\" />" : "<Transitions version=\"1\" />");
            var owner = Doc;
            string previousText = D.Texts[path];
            var root = MapProject.Parse(previousText).Root;
            var list = new StackPanel();
            Action commit = () =>
            {
                if (owner.Data.Texts[path] != previousText)
                    throw new IOException("Reopen this panel to include newer edits.");
                var updated = root.Document.ToString(SaveOptions.DisableFormatting);
                if (platforms)
                    MegaMappingExpansion.MovingPlatformPlan.Parse(updated, owner.Project.Count);
                owner.Edit(d => d.Texts[path] = updated);
                Update();
                Structure(platforms);
            };
            var bar = Ui.Row();
            list.Children.Add(bar);
            bar.Children.Add(B("Source", () => OpenXml(path)));
            bar.Children.Add(B(platforms ? "+ Lift" : "+ Link", () =>
            {
                int n = Doc.Project.Screen;
                if (!platforms)
                {
                    var a = Ui.Ask(this, "Side link", "Side", "right|left", "Target", Math.Min(n + 1, Doc.Project.Count).ToString());
                    if (a == null)
                        return;
                    int dest = Ui.Int(a[1], 1, Doc.Project.Count);
                    if (root.Elements("SideLink").Any(el => (int? )el.Attribute("screen") == n && (string)el.Attribute("side") == a[0]))
                        throw new InvalidDataException("Edit the existing link first.");
                    root.Add(new XElement("SideLink", new XAttribute("screen", n), new XAttribute("side", a[0]), new XAttribute("target", dest)));
                }
                else
                {
                    var fields = Ui.Ask(this, "New platform", "ID", "lift" + n, "Rectangle", "24,320,48,8", "Axis", "vertical|horizontal", "Distance", "-96", "Speed", "40");
                    if (fields == null)
                        return;
                    string id = fields[0];
                    if (string.IsNullOrWhiteSpace(id) || root.Elements().Any(el => (string)el.Attribute("id") == id))
                        throw new InvalidDataException("Choose a unique platform ID.");
                    var rect = fields[1].Split(',');
                    if (rect.Length != 4)
                        throw new InvalidDataException("Use x,y,width,height.");
                    for (int i = 0; i < 4; i++)
                        Ui.Int(rect[i], i < 2 ? 0 : 1, i % 2 == 0 ? 480 : 360);
                    root.Add(new XElement("Motion", new XAttribute("id", id), new XAttribute("axis", fields[2]), new XAttribute("distance", Ui.Int(fields[3], -8192, 8192)), new XAttribute("speed", Ui.Int(fields[4], 1, 600)), new XAttribute("onBlocked", "reverse")), new XElement("Profile", new XAttribute("id", id), new XAttribute("motion", id)), new XElement("Platform", new XAttribute("id", id), new XAttribute("profile", id), new XAttribute("screen", n), new XAttribute("rect", fields[1])));
                }

                commit();
            }));
            foreach (var node in root.Elements())
            {
                var row = Ui.Row();
                list.Children.Add(row);
                if (node.Name == "Platform" && (int? )node.Attribute("screen") == owner.Project.Screen)
                    row.Children.Add(B("Path", () =>
                    {
                        var platform = View.Objects.FirstOrDefault(o => o.Kind == "Platform" && o.Id == (string)node.Attribute("id"));
                        if (platform == null)
                            throw new InvalidDataException("Check the platform definition first.");
                        CloseDock();
                        Mode("Scene");
                        View.Placement = "Inspect";
                        View.Select(platform, false);
                    }, "Select on canvas"));
                else
                    row.Children.Add(Ui.Label(node.Name.LocalName, Ui.Accent));
                var updates = new List<Action>();
                foreach (var a in node.Attributes())
                {
                    row.Children.Add(Ui.Label(a.Name.LocalName, Ui.Muted));
                    var entry = Ui.Entry(a.Value, Math.Max(48, Math.Min(184, a.Value.Length * 8 + 27)));
                    row.Children.Add(entry);
                    if (a.Name=="target" && !platforms || a.Name=="screen")
                    {
                        row.Children.Add(B("…",()=>{string pick=RoomChoice();if(pick!=null)entry.Text=pick;},"Pick a room"));
                        row.Children.Add(B("Preview",()=>RoomPreview(Ui.Int(entry.Text,1,owner.Project.Count)),RoomTitle((int?)a??0)));
                    }
                    if(platforms && (a.Name=="motion" || a.Name=="profile"))
                    {
                        var choices=root.Elements(a.Name=="motion"?"Motion":"Profile").ToDictionary(n=>(string)n.Attribute("id"));
                        row.Children.Add(B("…",()=>{string pick=Pick("Choose "+a.Name,choices.Keys);if(pick!=null)entry.Text=pick;}));
                        row.Children.Add(B("↗",()=>{if(choices.ContainsKey(entry.Text))SourceView(entry.Text,choices[entry.Text].ToString());},"Show source"));
                    }
                    updates.Add(() => a.Value = entry.Text);
                }

                row.Children.Add(B("Apply", () =>
                {
                    foreach (var update in updates)
                        update();
                    commit();
                }));
                row.Children.Add(B("×", () =>
                {
                    node.Remove();
                    commit();
                }, "Remove"));
            }

            var scroll = Ui.Scroll(list);
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            Dock(platforms ? "Moving platforms" : "Transitions", scroll);
        }
    }
}
