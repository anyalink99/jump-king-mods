using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal static class BuildAudit
    {
        const string Settings = "level_settings.xml", Ambience = "audio/background/data/values.xml", Events = "audio/music/event_music/events.xml";
        static readonly string[] Endings =
        {
            "ending_screen",
            "ending_screen_second",
            "ending_screen_third"
        };
        internal static XElement Read(string root, string key)
        {
            string path = BuildInputs.Inside(root, key);
            if (!File.Exists(path))
                return new XElement("empty");
            try
            {
                using (var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                    return XDocument.Load(reader, LoadOptions.SetLineInfo).Root;
            }
            catch (XmlException e)
            {
                throw new BuildIssue(key, 0, e.Message, e.LineNumber, e.LinePosition);
            }
        }

        static int Number(XElement e, int fallback = 0)
        {
            int value;
            return int.TryParse((string)e, out value) ? value : fallback;
        }

        // one lookup per folder and one decode per sheet in this checked build
        sealed class Assets
        {
            readonly Dictionary<string, HashSet<string>> names = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string, System.Drawing.Size> sheets = new Dictionary<string, System.Drawing.Size>(StringComparer.OrdinalIgnoreCase);

            internal string Find(string root, string folder, string name)
            {
                string key = Path.Combine(root, folder);
                HashSet<string> files;
                if (!names.TryGetValue(key, out files))
                {
                    string physical = BuildInputs.Inside(root, folder);
                    files = new HashSet<string>(StringComparer.Ordinal);
                    if (Directory.Exists(physical))
                        foreach (var file in new DirectoryInfo(physical).EnumerateFiles("*.xnb"))
                            if ((file.Attributes & FileAttributes.ReparsePoint) == 0) files.Add(file.Name);
                    names[key] = files;
                }
                return files.Contains(name) ? Path.Combine(key, name) : null;
            }

            internal System.Drawing.Size Size(string root, string path)
            {
                System.Drawing.Size size;
                if (sheets.TryGetValue(path, out size)) return size;
                string image = BuildInputs.Inside(root, path + ".png");
                if (File.Exists(image))
                    using (var bitmap = System.Drawing.Image.FromFile(image)) size = bitmap.Size;
                sheets[path] = size;
                return size;
            }
        }

        static void Required(Assets assets, List<BuildIssue> issues, string root, string key, int room, XElement origin, string name, string folder)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Split('/', '\\').Any(s => String.IsNullOrWhiteSpace(s) || s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || s.EndsWith(".") || s != s.Trim()))
            {
                issues.Add(new BuildIssue(key, room, "Missing or invalid asset name.", origin));
                return;
            }

            string relative = (folder + "/" + name + ".xnb").Replace('\\', '/');
            int split = relative.LastIndexOf('/');
            string file = assets.Find(root, relative.Substring(0, split), relative.Substring(split + 1));
            if (file != null)
            {
                using (var stream = File.OpenRead(file))
                using (var reader = new BinaryReader(stream))
                    if (stream.Length >= 10 && reader.ReadByte() == 'X' && reader.ReadByte() == 'N' && reader.ReadByte() == 'B' && reader.ReadBytes(3).Length == 3 && reader.ReadUInt32() == stream.Length)
                        return;
            }

            issues.Add(new BuildIssue(key, room, "Missing or invalid " + folder + "/" + name + ".xnb. Check spelling and case.", origin));
        }

        internal static void Audio(string root, int rooms, Action<string> log)
        {
            var issues = new List<BuildIssue>();
            Audio(root, rooms, log, issues, null, new Assets());
            BuildIssue.ThrowIfAny(issues);
        }

        static void Audio(string root, int rooms, Action<string> log, List<BuildIssue> issues, string game, Assets assets, ISet<string> stock = null)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            string directory = BuildInputs.Inside(root, "audio/background");
            if (Directory.Exists(directory))
                foreach (string file in Directory.EnumerateFiles(directory, "*.xnb"))
                {
                    // Jump King's audio loader takes everything before the first dot
                    string key = Path.GetFileName(file).Split('.')[0];
                    if (!keys.Add(key) || key != Path.GetFileNameWithoutExtension(file))
                        issues.Add(new BuildIssue(Files.Relative(root, file), 0, "Ambiguous ambience key " + key + ". Use one dot before xnb."));
                }

            int next = 1;
            foreach (var section in Read(root, Ambience).Descendants("AmbienceSave"))
            {
                int span = Number(section.Element("screens"));
                if (span < 1 || span > 4096 || next > 4096 - span + 1)
                {
                    issues.Add(new BuildIssue(Ambience, next, "Invalid section length.", section.Element("screens") ?? section));
                    continue;
                }

                foreach (var entry in section.Descendants("Ambience"))
                {
                    string name = (string)entry.Element("name");
                    if (names.Add(name))
                    {
                        string owner = stock != null && stock.Contains(name + ".xnb") ? game : root;
                        Required(assets, issues, owner, Ambience, next, entry.Element("name") ?? entry, name, "audio/background");
                    }
                }

                next += span;
            }

            if (next != 1 && next != rooms + 1)
                log("Check " + Ambience + " · " + (next - 1) + " rooms covered for " + rooms + " rooms.");
            // Music.LoadInternal adds game SFX to the map's event dictionary. duplicate keys throw.
            const string jingles = "audio/music/event_music", effects = "audio/event_sfx";
            var native = new HashSet<string>(StringComparer.Ordinal);
            if (!String.IsNullOrEmpty(game))
            {
                string sounds = BuildInputs.Inside(game, effects);
                if (Directory.Exists(sounds))
                    foreach (string file in Directory.EnumerateFiles(sounds, "*.xnb"))
                        native.Add(Path.GetFileNameWithoutExtension(file));
                string custom = BuildInputs.Inside(root, jingles);
                if (Directory.Exists(custom))
                    foreach (string file in Directory.EnumerateFiles(custom, "*.xnb"))
                        if (native.Contains(Path.GetFileNameWithoutExtension(file)))
                            issues.Add(new BuildIssue(Events, 0, "Rename " + Files.Relative(root, file) + ". It duplicates a built-in event sound."));
                foreach (string track in new[]
                {
                    "menu loop/menu_intro",
                    "opening theme",
                    "ending",
                    "ending2",
                    "ending3"
                }

                )
                {
                    string folder = File.Exists(BuildInputs.Inside(root, "audio/music/" + track + ".xnb")) ? root : game;
                    Required(assets, issues, folder, Settings, 0, null, track, "audio/music");
                }
            }

            int events = 0;
            foreach (var item in Read(root, Events).Descendants("Event"))
            {
                int room = Number(item.Element("screen"));
                if (room < 1 || room > rooms)
                    log("Check " + Events + " · event outside map at " + room);
                string name = (string)item.Element("song_name");
                bool builtin = native.Contains(name);
                Required(assets, issues, builtin ? game : root, Events, room, item.Element("song_name") ?? item, name, builtin ? effects : jingles);
                events++;
            }

            log(names.Count + " ambience tracks · " + events + " audio events");
        }

        static XElement About(string root)
        {
            var about = Read(root, Settings).Element("About");
            if (about == null)
                throw new BuildIssue(Settings, 0, "Missing About.");
            return about;
        }

        static IEnumerable<XElement> Placements(string root, string key, string kind)
        {
            // most rooms don't have both files. skip the parent walk for missing ones
            return File.Exists(Path.Combine(root, key)) ? Read(root, key).Descendants(kind) : Enumerable.Empty<XElement>();
        }

        internal static void Check(string root, int rooms, Action<string> log, CancellationToken token, string game = null,
            ISet<string> stock = null, bool validatedPlacements = false)
        {
            var issues = new List<BuildIssue>();
            var assets = new Assets();
            var about = About(root);
            foreach (string key in Endings)
            {
                if (about.Element(key) == null)
                    continue;
                int n = Number(about.Element(key));
                // some generators park unused endings just past the last screen.
                if (n > rooms || n < 1)
                    log(Settings + " · " + key + " = " + n + " outside rooms 1–" + rooms + " (inactive)");
            }

            foreach (var section in about.Parent.Elements("EndingLines").Elements("Credit"))
            {
                var first = section.Elements("people").Elements("string").FirstOrDefault();
                if (first == null || String.IsNullOrWhiteSpace(first.Value))
                    issues.Add(new BuildIssue(Settings, 0, "Enter a first name in the credits section.", section));
            }
            foreach (var family in new[] { "Group", "Sequence" })
            {
                var key = SwitchMap.SeedPath(family);
                if (!File.Exists(BuildInputs.Inside(root,key))) continue;
                var seeds = Read(root,key);
                try { SwitchMap.CheckSeeds(seeds,rooms); }
                catch (InvalidDataException e) { issues.Add(new BuildIssue(key,0,e.Message,seeds)); }
            }
            if (File.Exists(BuildInputs.Inside(root,GameText.FileName)))
            {
                var translations = Read(root,GameText.FileName);
                try { GameText.Validate(translations); }
                catch (IOException e) { issues.Add(new BuildIssue(GameText.FileName,0,e.Message,translations)); }
            }
            var ending = about.Parent.Element("Ending");
            if (ending != null)
                foreach (var item in ending.Descendants().Where(x => x.Name == "image" || x.Name.LocalName.EndsWith("Babe")))
                    if (!String.IsNullOrWhiteSpace(item.Value))
                        Required(assets, issues, root, Settings, 0, item, item.Value, "ending");
            Audio(root, rooms, log, issues, game, assets, stock);
            // the content receipt covers every prop, sheet and scrolling image. installed audio can still change
            if (validatedPlacements)
            {
                BuildIssue.ThrowIfAny(issues);
                log("Reused checked native placements · " + rooms + " rooms");
                return;
            }
            var settings = Read(root, "props/textures/prop_settings.xml").Descendants("PropSetting").ToLookup(p => (string)p.Element("name"));
            int objects = 0;
            var checkedProps = new HashSet<string>();
            var checkedScrolling = new HashSet<string>();
            for (int room = 1; room <= rooms; room++)
            {
                token.ThrowIfCancellationRequested();
                string props = "props/prop" + room + ".xml", scroll = "screens/scrolling/scroll" + room + ".xml";
                foreach (var value in Placements(root, props, "PropData"))
                {
                    string name = (string)value.Element("type");
                    int before = issues.Count;
                    if (!checkedProps.Contains(name))
                    {
                        Required(assets, issues, root, props, room, value.Element("type") ?? value, name, "props/textures");
                        if (before == issues.Count) checkedProps.Add(name);
                    }
                    if (issues.Count != before)
                        continue;
                    if (settings[name].Count() > 1)
                        issues.Add(new BuildIssue("props/textures/prop_settings.xml", room, "Duplicate prop setting for " + name, settings[name].Skip(1).First()));
                    Sheet(assets, issues, root, "props/textures/prop_settings.xml", room, settings[name].FirstOrDefault(), "props/textures/" + name);
                    objects++;
                }

                foreach (var layer in Placements(root, scroll, "Layer"))
                {
                    string name = (string)layer.Element("texture");
                    int before = issues.Count;
                    if (!checkedScrolling.Contains(name))
                    {
                        Required(assets, issues, root, scroll, room, layer.Element("texture") ?? layer, name, "screens/scrolling/textures");
                        if (before == issues.Count) checkedScrolling.Add(name);
                    }
                    if (issues.Count != before)
                        continue;
                    Sheet(assets, issues, root, scroll, room, layer.Element("animation"), "screens/scrolling/textures/" + name);
                    objects++;
                }
            }

            log(objects + " native placements · " + rooms + " rooms");
            BuildIssue.ThrowIfAny(issues);
        }

        static void Sheet(Assets assets, List<BuildIssue> issues, string root, string key, int room, XElement settings, string path)
        {
            if (settings == null)
                return;
            var grid = settings.Element("sheet_cells") ?? settings.Element("sprite_cells");
            if (grid == null)
                return;
            int x = Number(grid.Element("X")), y = Number(grid.Element("Y"));
            if (x < 1 || y < 1 || x > 256 || y > 256)
            {
                issues.Add(new BuildIssue(key, room, "Invalid sheet grid for " + path, grid));
                return;
            }

            var size = assets.Size(root, path);
            if (!size.IsEmpty && (size.Width < x || size.Height < y))
                issues.Add(new BuildIssue(key, room, "Too many cells in " + path, grid));
        }

        internal static void Spawn(string stage, int rooms, int here, int x, int y, Action<string> log)
        {
            SpawnTo(stage, stage, rooms, here, x, y, log);
        }

        internal static void SpawnTo(string stage, string session, int rooms, int here, int x, int y, Action<string> log, bool sessionSettings = false, byte[] collisionPng = null)
        {
            bool overrideStart = here > 0;
            var about = About(sessionSettings ? session : stage);
            var body = KingBody.From(about.Parent);
            var data = about.Element("StartData");
            var point = data == null ? null : data.Element("Position");
            if (here > 0)
            {
                if (data == null)
                {
                    data = new XElement("StartData");
                    about.Add(data);
                }

                if (point == null)
                {
                    point = new XElement("Position");
                    data.Add(point);
                }

                x -= body.Half;
                y -= body.Height;
                point.SetElementValue("X", x);
                point.SetElementValue("Y", y - (here - 1) * 360);
                if (data.Element("Velocity") == null)
                    data.Add(new XElement("Velocity"));
                // Worldsmith marks unused spawn fields as nil. XmlSerializer ignores children until that's cleared
                foreach (var field in new[] { data, point, data.Element("Velocity") })
                    field.SetAttributeValue(XName.Get("nil", "http://www.w3.org/2001/XMLSchema-instance"), null);
                data.Element("Velocity").SetElementValue("X", 0);
                data.Element("Velocity").SetElementValue("Y", 0);
            }
            else
            {
                if (point == null)
                {
                    log("Using the native default spawn.");
                    return;
                }

                x = Number(point.Element("X"), -1);
                y = Number(point.Element("Y"), 360);
                if (y < -4096 * 360)
                    throw new BuildIssue(Settings, 0, "Invalid spawn height.", point.Element("Y") ?? point);
                int feetY = y + body.Height;
                here = feetY <= 0 ? 1 + (360 - feetY) / 360 : 1;
                y += (here - 1) * 360;
            }

            if (x < -body.Half || x > 480-body.Half || y < -body.Height || y > 360-body.Height || here < 1 || here > rooms)
                throw new BuildIssue(Settings, here, "The player’s foot position is outside the room.", point);
            var layout = Layout.Read(stage, rooms);
            string collision = layout.Pixel ? layout.Image + ".png" : layout.Source == "atlas" ? "level.png" : "visual_level.png";
            string path = BuildInputs.Inside(stage, collision);
            if (!File.Exists(path))
                throw new BuildIssue(collision, here, "Missing collision image.");
            if (collisionPng != null && (!layout.Pixel || collision != "level.png" || !sessionSettings))
                throw new BuildIssue(collision, here, "The collision draft requires a checked test atlas.");
            using (var draft = collisionPng == null ? null : new MemoryStream(collisionPng, false))
            using (var image = draft == null ? Collision.Read(path) : new System.Drawing.Bitmap(draft))
            {
                int a = 0, b = 0, width = 60, i = here - 1;
                if (layout.Pixel)
                {
                    var format = layout.PixelLayout();
                    format.ValidateAtlas(image.Width, image.Height);
                    format.Origin(i, out a, out b);
                    width = format.CellWidth;
                }
                else if (layout.Source == "strip")
                    b = image.Height - here * 45;
                else
                {
                    int rows = image.Height / 45;
                    if (rows == 0)
                        throw new BuildIssue(collision, here, "Invalid collision image height.");
                    a = i / rows * 60;
                    b = i % rows * 45;
                }

                for (int v = Math.Max(0,y); v < y + body.Height; v++)
                    for (int u = Math.Max(0,x); u < Math.Min(480,x + body.Width); u++)
                    {
                        var color = image.GetPixel(a + u * width / 480, b + v * width / 480);
                        int rgb = color.ToArgb() & 0xffffff;
                        if (color.A > 0 && (rgb == 0 || rgb == 0x00ffff || rgb == 0xffff00 || rgb == 0xff0000))
                            throw new BuildIssue(collision, here, "Player overlaps terrain at " + u + ", " + v + ". Choose a clear space for the feet.");
                    }
            }

            log("Spawn · room " + here + " · " + x + ", " + y);
            var destination = BuildInputs.Inside(session, Settings);
            if (overrideStart)
            {
                File.SetAttributes(destination, FileAttributes.Normal);
                about.Document.Save(destination);
            }
        }
    }
}
