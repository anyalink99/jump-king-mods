using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using System.Globalization;
using System.IO;
using System.Windows;
using MegaMappingExpansion;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class ScenePreview
    {
        public readonly List<CanvasObject> Items = new List<CanvasObject>();
        public readonly HashSet<string> Notes = new HashSet<string>();
        readonly List<PreviewSpec> objects = new List<PreviewSpec>();
        readonly Dictionary<string, string> xml;
        readonly Dictionary<string, XElement> roots = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, XElement> definitions = new Dictionary<string, XElement>();
        readonly Dictionary<XElement, string> sources = new Dictionary<XElement, string>();
        readonly Dictionary<PreviewSpec, PlatformMotion> motions = new Dictionary<PreviewSpec, PlatformMotion>();
        readonly List<PreviewSpec> selectors = new List<PreviewSpec>();
        readonly Dictionary<string, PreviewSpec> controls = new Dictionary<string, PreviewSpec>(StringComparer.OrdinalIgnoreCase);
        readonly Document owner;
        readonly MapProject map;
        int[] platformPixels;
        public bool Matches(Drawing d)
        {
            if (platformPixels != null && Terrain(d) != platformPixels) return false;
            if (weatherDrafts >= 0 && weatherDrafts != d.Files.Count) return false;
            return d.Texts.Count == xml.Count && d.Texts.All(p => xml.ContainsKey(p.Key) && p.Value == xml[p.Key]);
        }

        readonly List<string> startupNotes = new List<string>();
        public void ClearTransient()
        {
            Notes.Clear();
            Notes.UnionWith(startupNotes);
        }

        internal static void Includes(string path, HashSet<string> reached, HashSet<string> active, Dictionary<string,XElement> roots, HashSet<string> Notes)
        {
            if (active.Count > 16 || active.Contains(path))
            {
                Notes.Add("Cyclic or deep include / " + path);
                return;
            }

            if (!reached.Add(path))
                return;
            XElement node;
            if (!roots.TryGetValue(path, out node))
            {
                Notes.Add("Missing scene include / " + path);
                return;
            }

            active.Add(path);
            foreach (var entry in node.Elements("Include"))
                try
                {
                    Includes(MapProject.Include(path, (string)entry.Attribute("src")), reached, active,roots,Notes);
                }
                catch (Exception ex)
                {
                    Notes.Add(path + " / " + ex.Message);
                }

            active.Remove(path);
        }

        public ScenePreview(Document doc, ScenePreview previous = null)
        {
            owner = doc;
            map = doc.Project;
            xml = new Dictionary<string, string>(doc.Data.Texts, StringComparer.OrdinalIgnoreCase);
            foreach (var recipe in library)
                definitions["Recipe/" + (string)recipe.Attribute("id")] = recipe;
            foreach (var p in xml)
            {
                if (!p.Value.Contains("<Mapping") && !p.Key.StartsWith("props/", StringComparison.OrdinalIgnoreCase) &&
                    p.Key != MovingPlatformPlan.PathName && !p.Key.StartsWith("screens/scrolling/", StringComparison.OrdinalIgnoreCase) &&
                    p.Key != WeatherFile && p.Key != QuakeFile)
                    continue;
                try
                {
                    XElement root;
                    if (previous == null || !previous.roots.TryGetValue(p.Key, out root) || previous.xml[p.Key] != p.Value)
                        root = MapProject.Parse(p.Value).Root;
                    roots[p.Key] = root;
                    sources[root] = p.Key;
                }
                catch (Exception ex)
                {
                    Notes.Add(p.Key + " · " + ex.Message);
                }
            }

            var reached = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (roots.ContainsKey(MapProject.Scene))
                Includes(MapProject.Scene, reached, new HashSet<string>(StringComparer.OrdinalIgnoreCase),roots,Notes);
            foreach (var pair in roots.Where(p => p.Value.Name == "MappingSettings" || p.Value.Name == "MappingFragment").ToArray())
            {
                if (!reached.Contains(pair.Key))
                {
                    roots.Remove(pair.Key);
                    continue;
                }

                foreach (var node in pair.Value.Descendants().Where(n => n.Attribute("id") != null && !n.Ancestors("Recipe").Any()))
                {
                    string tag = node.Parent.Name == "Presets" ? "preset/" + node.Name + "/" : node.Name.LocalName + "/";
                    definitions[tag + (string)node.Attribute("id")] = node;
                }
            }

            foreach (var instance in roots.Values.SelectMany(r => r.Elements("Instances").Elements("Instance")))
                try
                {
                    Expand(instance, 0);
                }
                catch (Exception ex)
                {
                    Notes.Add(Source(instance) + " / " + ex.Message);
                }

            foreach (var root in roots.Values.Where(r => r.Name == "MappingSettings" || r.Name == "MappingFragment").Concat(expanded))
                try
                {
                    Mapping(root);
                }
                catch (Exception ex)
                {
                    Notes.Add((sources.ContainsKey(root) ? sources[root] : "Recipe " + (string)root.Attribute("id")) + " / " + ex.Message);
                }

            try
            {
                Native();
            }
            catch (Exception ex)
            {
                Notes.Add("Native image · " + ex.Message);
            }

            try
            {
                Platforms();
            }
            catch (Exception ex)
            {
                Notes.Add("Moving platform · " + ex.Message);
            }

            Bindings();
            BuildOverrides();
            foreach (var node in roots.Values.SelectMany(r => r.Elements().Where(Motion)))
            {
                var parts = ((string)node.Attribute("target") ?? "").Split('/');
                if (parts.Length == 2)
                    foreach (var s in objects.Where(s => s.Id == parts[0] || s.Text("eventId") == parts[0] || s.Text("transform") == parts[0] || s.Text("material") == parts[0]))
                        Track(s, parts[1], node);
            }

            objects = objects.OrderBy(v => v.Pass).ThenBy(v => v.N("z")).ToList();
            IndexLayers();
            foreach (var obj in objects)
                foreach (var k in (obj.Text("occluders") + ";" + obj.Text("selection")).Split(';'))
                    if (k != "" && (!k.StartsWith("actor:") || k.StartsWith("actor:npc.")) && !k.StartsWith("collision:"))
                        required.Add(k);
            var unique = new HashSet<string>();
            foreach (var s in objects)
                if (s.Layer.Item != null && unique.Add(s.Item.Key))
                    Items.Add(s.Item);
            if (previous != null && previous.beams.Count != 0)
            {
                var old = previous.beams.GroupBy(pair => pair.Key.Item.Key + "#" + pair.Key.Id).ToDictionary(group => group.Key, group => group.First().Value);
                foreach (var obj in objects)
                {
                    PreviewLight beam;
                    if (old.TryGetValue(obj.Item.Key + "#" + obj.Id, out beam))
                        beams[obj] = beam;
                }
            }

            startupNotes.AddRange(Notes);
        }

        static int Pass(string layer, int native)
        {
            switch (layer.ToLowerInvariant())
            {
                case "background":
                    return 12;
                case "midground":
                    return 21;
                case "behindprops":
                    return 23;
                case "aboveprops":
                    return 27;
                case "world":
                    return 30;
                case "behindplayer":
                    return 35;
                case "aboveplayer":
                    return 45;
                case "surface":
                    return 50;
                case "foreground":
                    return 70;
                case "ending":
                    return 75;
                case "composite":
                    return 80;
                case "hud":
                    return 90;
                default:
                    return native;
            }
        }

        bool OnScreen(string text)
        {
            if (string.IsNullOrEmpty(text) || text == "0")
                return true;
            foreach (string part in text.Split(',', ';'))
            {
                var range = part.Split('-');
                int a, b;
                if (int.TryParse(range[0], out a) && (a == map.Screen || range.Length == 2 && int.TryParse(range[1], out b) && map.Screen >= a && map.Screen <= b))
                    return true;
            }

            return false;
        }

        string Source(XElement e)
        {
            return sources[e.AncestorsAndSelf().Last()];
        }

        static void Fields(PreviewSpec spec, XElement e, Dictionary<string, string> parameters = null)
        {
            if (e == null)
                return;
            foreach (var a in e.Attributes())
                spec.Values[a.Name.LocalName] = a.Value;
            foreach (var value in e.Elements().Where(x => x.Name == "Value" || x.Name == "Arg"))
            {
                var key = (string)value.Attribute("name");
                if (key == null)
                    continue;
                string val = (string)value.Attribute("value") ?? value.Value;
                if (parameters != null)
                    foreach (var pair in parameters)
                        val = val.Replace("$" + "{" + pair.Key + "}", pair.Value);
                spec.Values[key] = val;
            }
        }

        void Preset(PreviewSpec s, XElement e)
        {
            string key = (string)e.Attribute("preset");
            var list = new Stack<XElement>();
            var seen = new HashSet<string>();
            while (!string.IsNullOrEmpty(key) && seen.Add(key))
            {
                XElement preset;
                if (!definitions.TryGetValue("preset/" + e.Name + "/" + key, out preset) && ((preset = MegaMappingExpansion.Construction.PlacementCompiler.FindPreset(key)) == null || preset.Name != e.Name))
                {
                    Notes.Add("Unknown " + e.Name + " preset " + key);
                    break;
                }

                list.Push(preset);
                key = (string)preset.Attribute("extends");
            }

            foreach (var p in list)
                Fields(s, p);
        }

        static bool Motion(XElement node)
        {
            switch (node.Name.LocalName)
            {
                case "Animate":
                case "Spin":
                case "Oscillate":
                case "Pulse":
                case "Noise":
                case "Orbit":
                case "FollowPath":
                    return true;
                default:
                    return false;
            }
        }

        void Track(PreviewSpec s, string property, XElement animate)
        {
            XElement track = animate;
            var key = (string)animate.Attribute("track") ?? (string)animate.Attribute("path");
            if (key != null && !definitions.TryGetValue("KeyframeTrack/" + key, out track) && !definitions.TryGetValue("Path/" + key, out track))
            {
                Notes.Add("Unknown animation track " + key);
                return;
            }

            if (property == null)
                property = animate.Name == "Spin" ? "rotation" : animate.Name == "Pulse" ? "intensity" : "position";
            if (animate.Attribute("preset") != null)
            {
                var spec = new PreviewSpec();
                Preset(spec, animate);
                Fields(spec, animate);
                var copy = new XElement(animate);
                foreach (var field in spec.Values)
                    copy.SetAttributeValue(field.Key, field.Value);
                animate = copy;
            }

            if (!string.IsNullOrEmpty(property))
                s.Tracks.Add(new PreviewTrack(s, property, track, animate));
        }

        void Mapping(XElement root)
        {
            foreach (var group in root.Elements().Where(x => x.Name == "Screen" || x.Name == "Screens"))
            {
                if (!OnScreen((string)group.Attribute("numbers") ?? (string)group.Attribute("number")))
                    continue;
                foreach (var e in Placements(group))
                {
                    var spec = new PreviewSpec();
                    Preset(spec, e);
                    Fields(spec, e);
                    foreach (var reveal in e.Elements("Reveal"))
                    {
                        var mask = new PreviewSpec();
                        Preset(mask, reveal);
                        Fields(mask, reveal);
                        spec.Reveals.Add(mask);
                    }

                    Register(spec, e, e.Name.LocalName);
                }
            }

            foreach (var component in root.Elements("Components").Elements("Component"))
            {
                string kind = (string)component.Attribute("kind") ?? "";
                if (kind == "transform" || kind == "material" || kind == "field" || kind == "deformation" || kind == "capture" || kind == "waveField")
                    continue;
                XElement pose = null;
                var spec = new PreviewSpec();
                definitions.TryGetValue("Component/" + Resolve(SceneObject.Field(component, "transform")), out pose);
                XElement material;
                if (definitions.TryGetValue("Component/" + Resolve(SceneObject.Field(component, "material")), out material))
                {
                    XElement capture;
                    if (definitions.TryGetValue("Component/" + SceneObject.Field(material, "capture"), out capture))
                    {
                        spec.Values["selection"] = SceneObject.Field(capture, "selection") ?? "";
                        spec.Values["exclude"] = SceneObject.Field(capture, "exclude") ?? "";
                    }

                    Fields(spec, material);
                }

                Fields(spec, pose);
                if (pose != null && !spec.Values.ContainsKey("screen"))
                    spec.Values["screen"] = "1";
                Fields(spec, component);
                if (!OnScreen(spec.Text("screen")) && !roots.Values.SelectMany(r => r.Elements("Bindings").Elements("Bind")).Any(b => (string)b.Attribute("target") == spec.Text("transform") + "/screen"))
                    continue;
                if (kind == "receiver")
                {
                    kind = spec.Text("mode") == "occlusion" ? "occlusion" : spec.Text("mode") == "shadow" ? "shadow" : "water";
                    var outline = spec.Text("outline").Split(';').Select(v => PreviewSpec.Pair(v)).ToList();
                    if (outline.Count > 2)
                    {
                        var origin = spec.XY("position");
                        spec.Values["rect"] = string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}", origin.X + outline.Min(q => q.X), origin.Y + outline.Min(q => q.Y), outline.Max(q => q.X) - outline.Min(q => q.X), outline.Max(q => q.Y) - outline.Min(q => q.Y));
                    }
                }

                Register(spec, component, kind, pose);
                var seen = new HashSet<XElement>();
                for (var node = pose; node != null && seen.Add(node);)
                {
                    XElement parent;
                    if (!definitions.TryGetValue("Component/" + Resolve(SceneObject.Field(node, "parent")), out parent))
                        break;
                    var parentSpec = new PreviewSpec
                    {
                        Item = spec.Item
                    };
                    Fields(parentSpec, parent);
                    spec.Parents.Add(parentSpec);
                    node = parent;
                }

                if (kind == "mesh")
                {
                    XElement deformation, field;
                    if (definitions.TryGetValue("Component/" + spec.Text("deformation"), out deformation) && definitions.TryGetValue("Component/" + SceneObject.Field(deformation, "field"), out field))
                    {
                        spec.Values["field"] = (string)field.Attribute("id");
                        spec.Values["amplitude"] = SceneObject.Field(field, "amplitude") ?? "0,0";
                        spec.Values["frequency"] = SceneObject.Field(field, "frequency") ?? "0,0";
                    }
                }
            }

            if (root.Elements("Rules").Any() || root.Elements("Timeline").Any())
                Notes.Add("Interactive rules and timelines need the game.");
        }

        void Register(PreviewSpec s, XElement e, string kind, XElement pose = null)
        {
            if (kind == "hiddenWall") kind = "wall";
            XElement origin;
            bool generated = origins.TryGetValue(e, out origin);
            if (!generated)
                origin = e;
            if (generated)
                pose = null;
            s.Item = new CanvasObject
            {
                Kind = kind,
                Part = generated ? (string)e.Attribute("id") : null,
                Id = (string)origin.Attribute("id") ?? (string)e.Attribute("id") ?? s.Text("preset", kind),
                Source = Source(origin),
                Element = origin,
                Pose = pose,
                PoseSource = pose == null ? null : Source(pose)
            };
            if (s.Kind == "occlusion")
            {
                blockers.Add(s);
                return;
            }

            if (s.Kind == "flashlight")
            {
                s.Values["direction"] = "player.facing";
                s.Values["follow"] = "actor:player.hand";
            }

            foreach (var animation in e.Elements().Where(Motion))
                Track(s, (string)animation.Attribute("property"), animation);
            if (s.Kind == "prop" || s.Kind == "scrollingimage" || s.Kind == "wall" || s.Kind == "npc" || s.Kind == "item" || s.Kind == "weather")
            {
                selectors.Add(s);
                return;
            }

            if (s.Kind == "layer")
            {
                controls[s.Text("name")] = s;
                return;
            }

            if (s.Kind == "sprite" || s.Kind == "mesh")
            {
                XElement asset;
                if (definitions.TryGetValue("Asset/" + s.Text("asset"), out asset))
                {
                    s.Path = Image((string)asset.Attribute("path"));
                    s.Columns = Dimension(asset.Attribute("columns"));
                    s.Rows = Dimension(asset.Attribute("rows"));
                    s.Frames = Math.Max(1, Math.Min(s.Columns * s.Rows, (int)PreviewSpec.Number((string)asset.Attribute("frames"), s.Columns * s.Rows)));
                    s.Fps = PreviewSpec.Number((string)asset.Attribute("fps"));
                }
            }

            s.Pass = Pass(s.Text("layer"), s.Kind == "view" || s.Kind == "flashlight" || s.Kind == "darkness" ? 80 : s.Kind == "water" || s.Kind == "puddle" || s.Kind == "shadow" ? 50 : 30);
            objects.Add(s);
        }

        string Image(string relative)
        {
            if (string.IsNullOrWhiteSpace(relative))
                return null;
            string path = map.FileAt(relative);
            if (map.Provider && !File.Exists(path))
            {
                var generated = new MapProject
                {
                    Root = map.Images
                };
                return generated.FileAt(relative);
            }

            return path;
        }

        static int Dimension(XObject x)
        {
            string value = x is XAttribute ? (string)(XAttribute)x : (string)(XElement)x;
            return Math.Max(1, Math.Min(256, (int)PreviewSpec.Number(value, 1)));
        }

        static void Sheet(PreviewSpec s, XElement settings)
        {
            if (settings == null)
                return;
            var grid = settings.Element("sheet_cells") ?? settings.Element("sprite_cells");
            if (grid != null)
            {
                s.Columns = Dimension(grid.Element("X"));
                s.Rows = Dimension(grid.Element("Y"));
            }

            s.Frames = s.Columns * s.Rows;
            s.Fps = PreviewSpec.Number((string)settings.Element("fps"));
            s.Random = (string)settings.Element("random_offset") == "true";
            var times = settings.Element("frames");
            if (times == null || !times.HasElements)
                return;
            s.Seconds = times.Elements().Take(65536).Select(x => Math.Max(0.0001, PreviewSpec.Number(x.Value, 1))).ToArray();
            s.Frames = s.Seconds.Length;
        }

        void Native()
        {
            XElement settings, props, scroll, walls;
            roots.TryGetValue(map.Settings, out settings);
            if (roots.TryGetValue(map.Props, out props))
                foreach (var p in props.Descendants("PropData"))
                {
                    string type = (string)p.Element("type");
                    var s = NativeObject("Prop", type, p, "props/textures/", 25);
                    Sheet(s, settings == null ? null : settings.Descendants("PropSetting").FirstOrDefault(c => (string)c.Element("name") == type));
                    s.Flipped = (string)p.Element("flipped") == "true";
                }

            if (roots.TryGetValue("screens/scrolling/scroll" + map.Screen + ".xml", out scroll))
                foreach (var p in scroll.Descendants("Layer"))
                {
                    string mode = (string)p.Element("layer_mode");
                    bool front = mode == "Foreground";
                    var s = NativeObject("ScrollingImage", (string)p.Element("texture"), p, "screens/scrolling/textures/", front ? 65 : 10);
                    s.Vertical = (string)p.Element("direction") == "Vertical";
                    s.Strip = PreviewSpec.Number((string)p.Element("position"));
                    s.Rate = PreviewSpec.Number((string)scroll.Element("scroll_speed")) * PreviewSpec.Number((string)p.Element("scroll_multiplier"), 1);
                    Sheet(s, p.Element("animation"));
                    if (!front && mode != "Background" && (string)scroll.Element("foreground") == "true" && s.Pass == 10)
                    {
                        s.Values["alsoForeground"] = "true";
                    }
                }

            if (roots.TryGetValue("props/hidden_walls/hidden_wall" + map.Screen + ".xml", out walls))
                foreach (var p in walls.Descendants("RaymanData"))
                    NativeObject("Wall", (string)p.Element("texture_name"), p, "props/hidden_walls/textures/", 46);
            Actors();
            Markers();
            Atmosphere();
            foreach (var selector in selectors.Where(o => o.Kind != "weather"))
            {
                string field = selector.Kind == "prop" ? "type" : selector.Kind == "npc" || selector.Kind == "item" ? "name" : "texture";
                var matches = objects.Where(o => (o.Kind == selector.Kind || o.Kind == "merchant" && selector.Kind == "npc") &&
                    o.Item.Id == selector.Text(field) && (!selector.Values.ContainsKey("position") ||
                    (o.Kind == "scrollingimage" ? o.Strip == selector.N("position") : o.Native == selector.XY("position")))).ToList();
                int index = (int)selector.N("index");
                if (matches.Count == 0 || index > matches.Count || index == 0 && matches.Count > 1 && !selector.Flag("all"))
                {
                    Notes.Add("Check selector for " + selector.Id);
                    continue;
                }

                foreach (var target in matches.Where((o, i) => index == 0 || index == i + 1))
                {
                    ApplySelector(target, selector);
                    target.Pass = Pass(target.Text("layer"), target.Pass);
                    if (target.Text("blend", "normal") != "normal" && target.Text("blend") != "alpha" && target.Text("blend") != "add")
                        Notes.Add(target.Id + " · blend needs the game.");
                }
            }
            foreach (var actor in objects.Where(s => s.Kind == "npc" || s.Kind == "merchant"))
                ActorFrames(actor);
        }

        static void ApplySelector(PreviewSpec target, PreviewSpec selector)
        {
            foreach (var value in selector.Values)
                target.Values[value.Key] = value.Value;
            target.Tracks.AddRange(selector.Tracks);
            target.Values["eventId"] = selector.Id;
            target.Item.Selector = selector.Item;
        }

        PreviewSpec NativeObject(string kind, string type, XElement node, string folder, int pass)
        {
            var position = node.Element("Position");
            var item = new CanvasObject
            {
                Source = Source(node),
                Element = node,
                Id = type ?? kind,
                Kind = kind
            };
            var s = new PreviewSpec
            {
                Item = item,
                Path = LocalImage(folder + type, false),
                Pass = pass
            };
            if (position != null)
                s.Native = new Point(PreviewSpec.Number((string)position.Element("X")), PreviewSpec.Number((string)position.Element("Y")));
            objects.Add(s);
            return s;
        }

        static int[] Terrain(Drawing drawing)
        {
            var collision = drawing.Layers.FirstOrDefault(l => l.Role == "Collision");
            return collision == null ? null : collision.Cels[0];
        }

        void PaintedPlatforms(MovingPlatformPlan plan)
        {
            if (plan.Paint.Count == 0 || map.Step < 1 || map.Step > 8) return;
            platformPixels = Terrain(owner.Data);
            if (platformPixels == null || platformPixels.Length != 480 * 360) return;
            // Studio expands each collision cell into a square. feed one room to the same scan as the builder
            int step = map.Step;
            var layout = new MapLayout { Screens = 1, Columns = 1, Rows = 1, CellWidth = 480 / step, CellHeight = 360 / step };
            var cells = PlatformImageScan.Collect(plan, layout, (x, y) => unchecked((uint)platformPixels[step * (y * 480 + x)]));
            if (cells.Count == 0) return;
            foreach (var cell in cells) cell.Screen = map.Screen;
            int count = plan.Platforms.Count;
            try { plan.AddPainted(cells); }
            catch (InvalidDataException ex)
            {
                // a half-painted range shouldn't hide the rest of the room
                plan.Platforms.RemoveRange(count, plan.Platforms.Count - count);
                Notes.Add("Platform paint · " + ex.Message);
            }
        }

        void Platforms()
        {
            XElement root;
            if (!roots.TryGetValue(MovingPlatformPlan.PathName, out root))
                return;
            bool defaults = xml[MovingPlatformPlan.PathName] == "<MovingPlatforms version=\"1\" />" &&
                !File.Exists(map.FileAt(MovingPlatformPlan.PathName));
            var plan = defaults ? MovingPlatformPlan.Defaults() : MovingPlatformPlan.Parse(xml[MovingPlatformPlan.PathName], map.Count);
            PaintedPlatforms(plan);
            foreach (var p in plan.Platforms)
            {
                var profile = plan.Profiles[p.Profile];
                var motion = plan.Motions[profile.Motion];
                int offset = (map.Screen - p.Screen) * 360;
                double minY = motion.Points.Min(pt => pt.Position.Y), maxY = motion.Points.Max(pt => pt.Position.Y);
                var node = root.Elements("Platform").FirstOrDefault(n => (string)n.Attribute("id") == p.Id);
                bool local = node != null && offset == 0;
                if (node == null) node = new XElement("Platform", new XAttribute("id", p.Id));
                foreach (var rect in p.Parts)
                {
                    if (offset != 0 && (rect.Y + offset + minY >= 360 || rect.Y + rect.Height + offset + maxY <= 0))
                        continue;
                    var spec = new PreviewSpec
                    {
                        Item = new CanvasObject
                        {
                            Kind = "Platform",
                            Id = p.Id,
                            Source = MovingPlatformPlan.PathName,
                            Element = node
                        },
                        Path = profile.Texture == "none" ? null : profile.Texture == "" ?
                            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets/platforms/default.png") : Image(profile.Texture),
                        Columns = profile.Columns,
                        Rows = profile.Rows,
                        Frames = profile.Frames,
                        Fps = profile.Fps,
                        // MME draws before LevelScreen.DrawForeground, just ahead of rear weather
                        Pass = 57
                    };
                    spec.Values["rect"] = string.Join(",", rect.X, rect.Y + offset, rect.Width, rect.Height);
                    spec.Values["fit"] = profile.Fit;
                    if (!local) spec.Values["previewOnly"] = "true";
                    if (profile.Texture == "none") spec.Values["invisiblePlatform"] = "true";
                    motions[spec] = motion;
                    objects.Add(spec);
                }
            }
        }
    }
}
