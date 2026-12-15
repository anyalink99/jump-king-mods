using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Xml;
using System.Xml.Linq;
using System.Windows.Media.Imaging;
using System.Windows.Media;

namespace WorldsmithExtension.Studio
{
    internal sealed class MapProject
    {
        public const string Slopes = "screens/mega-mapping-expansion/collision-shapes.xml";
        SceneIndex index;
        public SceneIndex Index(Drawing d)
        {
            if (index == null || !index.Current(d))
                index = new SceneIndex(d, Screen,index);
            return index;
        }

        public const string Scene = "mapping_settings.xml";
        public static readonly string[] Roles =
        {
            "Background",
            "Midground",
            "Foreground"
        };
        public string Title, Root, Manifest, Images, CollisionPath, Source;
        public int Screen, Count, Step = 8;
        public bool Provider
        {
            get
            {
                return Manifest != null;
            }
        }

        public Layout Layout;
        public bool ExtraArtwork { get { return !Provider && Layout != null && Count > Layout.Screens; } }
        public string LayoutWarning
        {
            get { return "Artwork reaches room " + Count + ", but collision ends at " + Layout.Screens +
                ". Use Map → Screen count and resolution to create a copy with blank collision for the extra rooms."; }
        }
        public bool LegacyCollision
        {
            get { return !Layout.Pixel && String.Equals(Path.GetFileName(CollisionPath), "level+.png", StringComparison.OrdinalIgnoreCase); }
        }
        public List<string> Generated = new List<string>();
        public List<NativeObject> Objects;
        public Dictionary<string, string> Paths = new Dictionary<string, string>();
        public Dictionary<string, string> Xml = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string Props
        {
            get
            {
                return "props/prop" + Screen + ".xml";
            }
        }

        public string Settings = "props/textures/prop_settings.xml";
        public ProviderInfo ProviderInfo;
        static string Child(string root, string relative)
        {
            if (Path.IsPathRooted(relative) || relative.Contains(":") || relative.Split('/', '\\').Contains(".."))
                throw new InvalidDataException("Expected a project-relative path.");
            var path = Path.GetFullPath(Path.Combine(root, relative));
            for (string p = path; p != null && !string.Equals(root, p, StringComparison.OrdinalIgnoreCase); p = Path.GetDirectoryName(p))
                if ((Directory.Exists(p) || File.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Project links aren't editable in Studio. " + p);
            return path;
        }

        public string FileAt(string relative)
        {
            return Child(Root, relative);
        }

        public static Document Open(string input, int number, ProjectSession session = null, bool resume = false)
        {
            var map = new MapProject();
            map.Screen = number;
            string root = Directory.Exists(input) ? input : Path.GetDirectoryName(input);
            root = Path.GetFullPath(root).TrimEnd('\\');
            if (session != null)
            {
                var source = session.Map;
                map.Manifest = source.Manifest;
                map.ProviderInfo = source.ProviderInfo;
                map.Images = source.Images;
                map.Root = source.Root;
                map.Count = source.Count;
                map.Layout = source.Layout;
                map.Title = source.Title;
            }
            else
            {
                if (File.Exists(Path.Combine(root, "project.toml")))
                {
                    map.Manifest = Path.Combine(root, "project.toml");
                    var descriptor = ProviderInfo.Describe(map.Manifest);
                    map.ProviderInfo = descriptor;
                    map.Title = descriptor.name;
                    map.Images = descriptor.images;
                    map.Root = descriptor.root;
                    map.Count = descriptor.count;
                    if (map.Images == map.Root)
                        throw new InvalidDataException("The generated map and editable overlay must be separate.");
                }
                else
                {
                    map.Root = map.Images = root;
                    if (!File.Exists(map.FileAt("level_settings.xml")) && !File.Exists(map.FileAt(Scene)) && !File.Exists(map.FileAt("level.png")) && !File.Exists(map.FileAt("visual_level.png")) && !File.Exists(map.FileAt("level+.png")))
                        throw new InvalidDataException("Choose a map folder containing level_settings.xml, mapping_settings.xml or project.toml.");
                }

                int fallback = CountRooms(map.Images);
                map.Layout = Layout.Read(map.Images, fallback > 0 ? fallback : Math.Max(1, map.Count));
                if (!map.Provider) Collision.LegacyLayout(map.Images, map.Layout);
                map.Count = map.Provider ? Math.Max(1, map.Count) : map.Layout.Screens;
                // older projects can have a stock atlas and many more numbered screens
                if (!map.Provider && MegaMappingExpansion.MappingFiles.SettingsLayout(map.Root) == null)
                    map.Count = Math.Max(map.Count, LastArtwork(map.Root));
                string level = Path.Combine(map.Images, "level_settings.xml");
                if (File.Exists(level))
                    map.Title = (string)Parse(File.ReadAllText(level)).Root.Elements("About").Elements("title").FirstOrDefault() ?? map.Title;
                if (string.IsNullOrWhiteSpace(map.Title))
                    map.Title = Path.GetFileName(root);
            }

            if (resume && number > map.Count)
                map.Screen = number = 1;
            if (number < 1 || number > map.Count || map.Count > 4096)
                throw new InvalidDataException("Screen outside map.");
            var drawing = new Drawing(480, 360);
            drawing.Layers.Clear();
            var doc = new Document(drawing, null)
            {
                Project = map,
                Title = map.Title
            };
            map.Source = map.FileAt(".worldsmith-extension/studio/room-" + number + ".wss");
            doc.Watch(map.Source);
            foreach (string role in Roles)
            {
                string prefix = role == "Background" ? "bg" : role == "Foreground" ? "fg" : "";
                string rel = "screens/" + role.ToLowerInvariant() + "/" + prefix + number + ".png";
                var path = Child(map.Images, rel);
                map.Paths[role] = path;
                doc.Watch(path);
                var l = drawing.Add(role, role);
                l.Locked = map.Provider;
                if (File.Exists(path))
                {
                    var src = Storage.Open(path);
                    if (src.W != 480 || src.H != 360)
                        throw new InvalidDataException("Expected 480 x 360 in " + path);
                    l.Cels[0] = src.Pixels;
                }
            }

            if (!map.Provider && File.Exists(map.Source))
            {
                var layers = Storage.Open(map.Source);
                if (layers.Indexed || Roles.Any(role => !layers.Layers.Any(layer => layer.Role == role)) || layers.W != 480 || layers.H != 360 || layers.Count != 1 || layers.Layers.Any(l => !Roles.Contains(l.Role) && l.Role != "Reference"))
                    throw new InvalidDataException("Invalid room layer document.");
                foreach (var role in Roles)
                {
                    if (!drawing.Layers.First(l => l.Role == role).Cels[0].Select(c => c >> 24 == 0 ? 0 : c).SequenceEqual(layers.Render(0, l => l.Role == role)))
                        throw new IOException(role + " changed outside Studio. Back up or move the layer file before importing the updated PNG.\n" + map.Source);
                }

                drawing = layers;
                drawing.Texts.Clear();
                doc.Data = doc.Saved = drawing;
            }

            var layout = map.Layout;
            map.CollisionPath = Child(map.Images, layout.Pixel ? layout.Image + ".png" : layout.Source == "atlas" ? "level.png" : "visual_level.png");
            bool legacyImage = !layout.Pixel && File.Exists(Child(map.Images, "level+.png"));
            if (legacyImage) map.CollisionPath = Child(map.Images, "level+.png");
            bool hasCell = !map.ExtraArtwork || number <= layout.Screens;
            if (hasCell && legacyImage)
            {
                var legacy = drawing.Add("Collision", "Collision");
                legacy.Cels[0] = map.ReadTerrain();
                legacy.Visible = false;
                legacy.Locked = true;
                map.Generated.Add("Legacy level+ · use Screen count and resolution for an editable copy");
            }
            else if (hasCell && File.Exists(map.CollisionPath))
            {
                doc.Watch(map.CollisionPath);
                var collision = drawing.Add("Collision", "Collision");
                collision.Locked = map.Provider;
                collision.Cels[0] = map.ReadTerrain();
                collision.Visible = false;
            }

            drawing.Current = Math.Max(0, drawing.Layers.FindLastIndex(l => l.Role == "Midground"));
            map.LoadXml(doc, Scene, new ScenePlacements(map.Root).Text);
            if (layout.Pixel)
                map.LoadXml(doc, Slopes, "<CollisionShapes version=\"1\" />");
            map.LoadXml(doc, map.Props, "<PropCollection><Props /></PropCollection>");
            map.LoadXml(doc, map.Settings, "<PropSettings><settings /></PropSettings>");
            foreach (string name in new[]
            {
                "level_settings.xml",
                "screens/scrolling/scroll" + number + ".xml",
                "gui/location_settings.xml",
                "language.xml",
                ChargeProfile.FileName,
                SwitchMap.Config,
                SwitchMap.Prefix+"seeds_group.sav",
                SwitchMap.Prefix+"seeds_sequence.sav",
                "gui/earthquake_settings.xml",
                "particles/weather.xml"
            }

            )
                if (File.Exists(map.FileAt(name)))
                    map.LoadXml(doc, name, null);
            map.LoadXml(doc, "screens/mega-mapping-expansion/moving-platforms.xml", "<MovingPlatforms version=\"1\" />");
            map.LoadXml(doc, "screens/mega-mapping-expansion/transitions.xml", "<Transitions version=\"1\" />");
            map.Objects = NativeObjects.Scan(map.Root, number);
            foreach (var file in map.Objects.Select(o => o.File).Distinct())
                map.LoadXml(doc, file, null);
            foreach (var marker in NativeObjects.RoomMarkers(map.Root, number))
                map.LoadXml(doc, marker, null);
            if (session == null)
                new ProjectSession(doc);
            return doc;
        }

        public static XDocument Parse(string text)
        {
            using (var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 16 * 1024 * 1024 }))
                return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }

        internal static string Include(string file, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains(":"))
                throw new InvalidDataException("Expected a relative scene include.");
            var parts = new List<string>();
            foreach (string part in Path.Combine(Path.GetDirectoryName(file) ?? "", relative).Replace((char)92, '/').Split('/'))
            {
                if (part == "" || part == ".")
                    continue;
                if (part != "..")
                {
                    parts.Add(part);
                    continue;
                }

                if (parts.Count == 0)
                    throw new InvalidDataException("Scene include outside the project.");
                parts.RemoveAt(parts.Count - 1);
            }

            return string.Join("/", parts);
        }

        void LoadXml(Document doc, string relative, string fallback)
        {
            relative = relative.Replace('\\', '/');
            if (Xml.ContainsKey(relative))
                return;
            if (Xml.Count >= 512)
                throw new InvalidDataException("Too many linked documents.");
            string path = FileAt(relative);
            bool raven = relative.StartsWith(MapContent.Ravens, StringComparison.OrdinalIgnoreCase) && relative.EndsWith(".ravset", StringComparison.OrdinalIgnoreCase);
            if (!relative.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !raven && !SwitchMap.Definition(relative))
                throw new InvalidDataException("Expected XML.");
            if (Provider && fallback == null && !File.Exists(path))
            {
                Generated.Add(relative);
                return;
            }

            string value = File.Exists(path) ? File.ReadAllText(path) : fallback;
            if (value == null)
                throw new FileNotFoundException(relative);
            XElement root;
            try { root=Parse(value).Root; }
            catch (XmlException)
            {
                if (relative!=GameText.FileName) throw;
                root=null;
            }
            doc.Watch(path);
            Xml[relative] = path;
            doc.Data.Texts[relative] = value;
            if (root==null) return;
            if (root.Name == "MappingSettings" || root.Name == "MappingFragment")
                foreach (var include in root.Elements("Include").Attributes("src"))
                    try { LoadXml(doc, Include(relative, include.Value), null); }
                    catch (Exception ex)
                    {
                        if (!(ex is IOException || ex is XmlException || ex is InvalidDataException)) throw;
                        System.Diagnostics.Trace.WriteLine(ex.Message);
                    }
        }

        public void SceneEdit(Drawing d, Action<ScenePlacements> action)
        {
            var draft = ScenePlacements.FromText(d.Texts[Scene]);
            action(draft);
            d.Texts[Scene] = draft.Text;
        }

        public void PlaceProp(Drawing d, string type, int x, int y)
        {
            if (!Regex.IsMatch(type, @"^[a-zA-Z0-9 _.-]+$") || !File.Exists(FileAt("props/textures/" + type + ".png")))
                throw new InvalidDataException("Choose a PNG from props/textures first.");
            var data = Parse(d.Texts[Props]);
            var props = data.Root.Element("Props");
            if (props == null)
                throw new InvalidDataException("Missing Props element.");
            props.Add(new XElement("PropData", new XElement("type", type), new XElement("Position", new XElement("X", x), new XElement("Y", y))));
            d.Texts[Props] = data.ToString(SaveOptions.DisableFormatting);
        }

        static int LastArtwork(string root)
        {
            int last = 0;
            Action<string, string, string> scan = (directory, prefix, extension) =>
            {
                string path = Child(root, directory);
                if (!Directory.Exists(path)) return;
                foreach (string file in Directory.EnumerateFiles(path, prefix + "*" + extension))
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    int number;
                    if (name.Length <= prefix.Length || name.Length > prefix.Length + 4 ||
                        !int.TryParse(name.Substring(prefix.Length), out number) || number <= last || number > 4096) continue;
                    if (String.Equals(Path.GetFileName(file), prefix + number + extension, StringComparison.OrdinalIgnoreCase))
                        last = number;
                }
            };
            scan("screens/background", "bg", ".png");
            scan("screens/midground", "", ".png");
            scan("screens/foreground", "fg", ".png");
            scan("screens/scrolling", "scroll", ".xml");
            scan("props", "prop", ".xml");
            scan("props/hidden_walls", "hidden_wall", ".xml");
            scan(".worldsmith-extension/studio", "room-", ".wss");
            return last;
        }

        static int CountRooms(string root)
        {
            var declared = Layout.DeclaredPixelLayout(root);
            if (declared != null)
                return declared.Screens;
            bool atlas = Layout.CollisionSource(root) == "atlas";
            string path = Path.Combine(root, atlas ? "level.png" : "visual_level.png");
            if (!File.Exists(path))
                return 0;
            using (var file = File.OpenRead(path))
            {
                var frame = BitmapDecoder.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None).Frames[0];
                return (atlas ? frame.PixelWidth / 60 : 1) * (frame.PixelHeight / 45);
            }
        }

        void Cell(int width, int height, out int x, out int y, out int w, out int h)
        {
            int i = Screen - 1;
            w = 60;
            h = 45;
            x = y = 0;
            if (Layout.Pixel)
            {
                var format = Layout.PixelLayout();
                format.ValidateAtlas(width, height);
                format.Origin(i, out x, out y);
                w = format.CellWidth;
                h = format.CellHeight;
                Step = 480 / format.Width(i);
            }
            else if (Layout.Source == "strip")
                y = height - (i + 1) * 45;
            else
            {
                int rows = height / 45;
                x = (i / rows) * 60;
                y = (i % rows) * 45;
            }

            if (x < 0 || y < 0 || x + w > width || y + h > height)
                throw new InvalidDataException("Room extends beyond the collision image.");
        }

        internal int[] ReadTerrain()
        {
            if (LegacyCollision) return LayoutCopy.LegacyRoom(Images, Layout, Screen - 1);
            using (var file = File.OpenRead(CollisionPath))
            {
                var frame = BitmapDecoder.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None).Frames[0];
                int x, y, w, h;
                Cell(frame.PixelWidth, frame.PixelHeight, out x, out y, out w, out h);
                var region = new CroppedBitmap(frame, new Int32Rect(x, y, w, h));
                var raw = new int[w * h];
                new FormatConvertedBitmap(region, PixelFormats.Bgra32, null, 0).CopyPixels(raw, w * 4, 0);
                if (w == 480)
                    return raw;
                var result = new int[480 * 360];
                int scale = 480 / w;
                for (int j = 0; j < 360; ++j)
                    for (int i = 0; i < 480; ++i)
                        result[j * 480 + i] = raw[(j / scale) * w + i / scale];
                return result;
            }
        }

        public static void WriteTerrain(List<Document> terrain, Dictionary<string, byte[]> files, Document guard)
        {
            if (terrain.Count == 0)
                return;
            var first = terrain[0].Project;
            string path = first.CollisionPath;
            if (first.LegacyCollision)
                throw new IOException("Convert legacy collision to an MME layout before editing it.");
            string revision = Storage.Hash(path);
            using (var source = Collision.Read(path))
            {
                foreach (var doc in terrain)
                {
                    var map = doc.Project;
                    var before = doc.Saved.Layers.Single(p => p.Role == "Collision").Cels[0];
                    var write = doc.Data.Layers.Single(p => p.Role == "Collision").Cels[0];
                    int x, y, w, h;
                    map.Cell(source.Width, source.Height, out x, out y, out w, out h);
                    int scale = 480 / w;
                    for (int j = 0; j < h; ++j)
                        for (int i = 0; i < w; ++i)
                        {
                            int pos = j * scale * 480 + i * scale;
                            if (write[pos] == before[pos])
                                continue;
                            int disk = source.GetPixel(x + i, y + j).ToArgb();
                            if (disk != before[pos] && disk != write[pos])
                                throw new IOException("Terrain conflict in room " + map.Screen + " at " + i * scale + ", " + j * scale + ". The draft and disk are intact.");
                            source.SetPixel(x + i, y + j, System.Drawing.Color.FromArgb(write[pos]));
                        }
                }

                if (first.Layout.Pixel)
                    Collision.ValidatePixel(source, first.Layout);
                using (var output = new MemoryStream())
                {
                    source.Save(output, System.Drawing.Imaging.ImageFormat.Png);
                    files[path] = output.ToArray();
                }
            }

            guard.Revisions[path] = revision;
        }

        public static void Texture(Drawing d, string recipe, int seed, int primary, int shadow, int edge)
        {
            SurfaceRecipe.Paint(d, new SurfaceRecipe { Pattern = recipe, Seed = seed, Base = primary, Shadow = shadow, Edge = edge }, 1, null, null);
        }

        public void Save(Document doc)
        {
            doc.Session.Save();
        }

        internal void Collect(Document doc, Dictionary<string, byte[]> files, List<Document> terrain, Document guard)
        {
            var d = doc.Data;
            var old = doc.Saved;
            foreach (var pair in Xml)
            {
                string value = d.Texts[pair.Key];
                if (value == old.Texts[pair.Key] || files.ContainsKey(pair.Value))
                    continue;
                var xml = Parse(value);
                if (pair.Key == Scene)
                {
                    ScenePlacements.Parse(value);
                    if (!XNode.DeepEquals(Parse(old.Texts[pair.Key]).Root.Element("MapLayout"), xml.Root.Element("MapLayout")))
                        throw new InvalidDataException("Use Map → Screen count and resolution to keep collision coordinates consistent.");
                }

                if (xml.Declaration != null && !string.IsNullOrEmpty(xml.Declaration.Encoding) && !xml.Declaration.Encoding.Equals("utf-8", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Convert " + pair.Key + " to UTF-8 before editing.");
                if (!files.ContainsKey(pair.Value))
                {
                    string rev = Storage.Hash(pair.Value);
                    if (rev != doc.Revisions[pair.Value])
                    {
                        value = MergeText(old.Texts[pair.Key], value, File.ReadAllText(pair.Value), pair.Key);
                        guard.Revisions[pair.Value] = rev;
                    }

                    files[pair.Value] = Encoding.UTF8.GetBytes(value);
                }
            }

            if (!Provider)
            {
                var l = d.Layers.FirstOrDefault(p => p.Role == "Collision");
                if (l != null && (WorldsmithExtension.Layout.CollisionSource(Root) != Layout.Source || Storage.Hash(FileAt(Scene)) != doc.Revisions[FileAt(Scene)] && !SameLayout(old.Texts[Scene])))
                    throw new IOException("Project settings changed outside this room. Reopen the room before saving.");
                if (l != null && !l.Cels[0].SequenceEqual(old.Layers.Single(p => p.Role == "Collision").Cels[0]))
                {
                    for (int i = 0; i < d.Size; i++)
                    {
                        int x = i % 480, y = i / 480;
                        if (l.Cels[0][i] != l.Cels[0][y / Step * Step * 480 + x / Step * Step])
                            throw new InvalidDataException("Partial collision cell. Undo the last transform.");
                    }

                    terrain.Add(doc);
                }

                if (d.Same(old, true))
                    return;
                var source = d.Snapshot();
                source.Layers.RemoveAll(p => p.Role == "Collision");
                source.Current = Math.Min(source.Current, source.Layers.Count - 1);
                source.Texts.Clear();
                foreach (string role in Roles)
                {
                    var pixels = d.Render(0, p => p.Role == role);
                    string path = Paths[role];
                    if (!pixels.SequenceEqual(old.Render(0, p => p.Role == role)))
                        files.Add(path, Storage.Png(480, 360, pixels));
                    else if (Storage.Hash(path) != doc.Revisions[path])
                        throw new IOException("External changes to " + path);
                }

                files.Add(Source, Storage.Encode(source));
            }
        }

        bool SameLayout(string old)
        {
            return File.Exists(FileAt(Scene)) && XNode.DeepEquals(Parse(old).Root.Element("MapLayout"), Parse(File.ReadAllText(FileAt(Scene))).Root.Element("MapLayout"));
        }

        internal static string MergeText(string old, string local, string external, string key)
        {
            if (local == external || old == external)
                return local;
            if (local == old)
                return external;
            var original = Parse(old);
            var changes = Parse(local);
            var disk = Parse(external);
            Action fail = () =>
            {
                throw new IOException("Conflicting edits in " + key + ". Both versions have been kept.");
            };
            MergeElement(original.Root, changes.Root, disk.Root, fail);
            return (disk.Declaration == null ? "" : disk.Declaration.ToString()) + disk.ToString(SaveOptions.DisableFormatting);
        }

        static string ElementKey(XElement element)
        {
            var id = element.Attribute("id") ?? element.Attribute("name");
            return element.Name + "|" + (id == null ? "" : id.Name + "=" + id.Value);
        }

        static Dictionary<string, XElement> Children(XElement element, Action fail)
        {
            var children = new Dictionary<string, XElement>();
            foreach (var group in element.Elements().GroupBy(ElementKey))
            {
                // repeated unnamed placements have no stable identity to merge on
                if (group.Count() != 1)
                    fail();
                children[group.Key] = group.First();
            }

            return children;
        }

        static void MergeElement(XElement original, XElement draft, XElement disk, Action fail)
        {
            if (XNode.DeepEquals(original, draft) || XNode.DeepEquals(draft, disk))
                return;
            if (original.Name != draft.Name || draft.Name != disk.Name)
                fail();
            if (XNode.DeepEquals(original, disk))
            {
                disk.ReplaceAttributes(draft.Attributes().ToArray());
                disk.ReplaceNodes(draft.Nodes().ToArray());
                return;
            }

            foreach (var name in original.Attributes().Concat(draft.Attributes()).Select(x => x.Name).Distinct())
            {
                string prior = (string)original.Attribute(name), value = (string)draft.Attribute(name), current = (string)disk.Attribute(name);
                if (prior == value)
                    continue;
                if (prior != current && current != value)
                    fail();
                disk.SetAttributeValue(name, value);
            }

            var before = original.Nodes().Where(n => !(n is XElement)).Select(n => n.ToString()).ToArray();
            var after = draft.Nodes().Where(n => !(n is XElement)).Select(n => n.ToString()).ToArray();
            if (!original.HasElements && !draft.HasElements && !disk.HasElements)
            {
                var current = disk.Nodes().Select(n => n.ToString()).ToArray();
                if (!before.SequenceEqual(after) && !current.SequenceEqual(after))
                {
                    if (!before.SequenceEqual(current))
                        fail();
                    disk.ReplaceNodes(draft.Nodes().ToArray());
                }

                return;
            }

            if (!before.Where(s => !string.IsNullOrWhiteSpace(s)).SequenceEqual(after.Where(s => !string.IsNullOrWhiteSpace(s))))
                fail();
            if (XNode.DeepEquals(new XElement("items", original.Elements()), new XElement("items", draft.Elements())))
                return;
            var old = Children(original, fail);
            var local = Children(draft, fail);
            var output = Children(disk, fail);
            if (!original.Elements().Select(ElementKey).Where(local.ContainsKey).SequenceEqual(draft.Elements().Select(ElementKey).Where(old.ContainsKey)))
                fail();
            foreach (var pair in old)
            {
                XElement desired, current;
                local.TryGetValue(pair.Key, out desired);
                output.TryGetValue(pair.Key, out current);
                if (desired != null && current != null)
                    MergeElement(pair.Value, desired, current, fail);
                else if (desired == null && current != null)
                {
                    if (!XNode.DeepEquals(pair.Value, current))
                        fail();
                    current.Remove();
                }
                else if (desired != null && !XNode.DeepEquals(pair.Value, desired))
                    fail();
            }

            XElement following = null;
            foreach (var child in draft.Elements().Reverse())
            {
                var id = ElementKey(child);
                XElement existing;
                if (output.TryGetValue(id, out existing))
                {
                    if (!old.ContainsKey(id) && !XNode.DeepEquals(child, existing))
                        fail();
                    following = existing;
                }
                else if (!old.ContainsKey(id))
                {
                    var copy = new XElement(child);
                    if (following == null)
                        disk.Add(copy);
                    else
                        following.AddBeforeSelf(copy);
                    following = copy;
                }
            }
        }

        public static void Create(string root, string title, int screens, int width)
        {
            if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
                throw new IOException("Choose an empty directory.");
            if (screens < 1 || screens > 4096 || !new[]
            {
                60,
                120,
                240,
                480
            }.Contains(width))
                throw new InvalidDataException("Use 1–4096 screens and a width of 60, 120, 240 or 480.");
            var level = new XElement("LevelSettings", new XElement("About", new XElement("title", title), new XElement("ending_screen", screens), new XElement("ending_screen_second", screens + 1), new XElement("ending_screen_third", screens + 2), XElement.Parse("<StartData><Position><X>231</X><Y>310</Y></Position><Velocity><X>0</X><Y>0</Y></Velocity></StartData>")));
            int side = width == 60 ? Layout.AtlasSide(screens) : (int)Math.Ceiling(Math.Sqrt(screens)), w = side * width, h = side * width * 3 / 4;
            Drawing.Check(w, h, 1);
            var files = new Dictionary<string, byte[]>();
            Action<string, string> add = (p, v) => files.Add(Path.Combine(root, p), Encoding.UTF8.GetBytes(v));
            add("level_settings.xml", level.ToString());
            add("props/textures/prop_settings.xml", "<PropSettings><settings /></PropSettings>");
            add("gui/location_settings.xml", "<LocationSettings><locations /></LocationSettings>");
            add("gui/earthquake_settings.xml", "<EarthquakeSettings><screens /></EarthquakeSettings>");
            add("particles/weather.xml", "<WeatherEffect><weathers /></WeatherEffect>");
            files.Add(Path.Combine(root, width == 60 ? "level.png" : "level+.png"), Storage.Png(w, h, Enumerable.Repeat(unchecked((int)0xffff00ff), w * h).ToArray()));
            var doc = new Document(new Drawing(1, 1), null);
            foreach (string key in files.Keys)
                doc.Watch(key);
            Storage.Save(doc, files);
            var layout = new Layout
            {
                Source = "atlas",
                Side = side,
                Screens = screens,
                Columns = side,
                Rows = side,
                Version = width == 60 ? 1 : 2,
                CellWidth = width,
                CellHeight = width * 3 / 4
            };
            layout.Save(root);
        }
    }
}
