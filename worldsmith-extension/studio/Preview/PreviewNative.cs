using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class ScenePreview
    {
        const string WeatherFile = "particles/weather.xml", QuakeFile = "gui/earthquake_settings.xml";
        static readonly Lazy<string> gameContent = new Lazy<string>(() =>
        {
            string game = GuideSilhouette.Game();
            return string.IsNullOrEmpty(game) ? null : Path.Combine(game, "Content");
        });
        PreviewSpec earthquake;
        int weatherDrafts = -1;

        static string GameAsset(string relative)
        {
            if (gameContent.Value == null) return null;
            return new MapProject { Root = gameContent.Value }.FileAt(relative);
        }

        string LocalImage(string relative, bool stock)
        {
            string png = Image(relative + ".png");
            if (File.Exists(png) || PreviewTextures.Staged(owner, png) != null) return png;
            string compiled = Image(relative + ".xnb");
            if (File.Exists(compiled)) return compiled;
            if (stock)
            {
                string path = GameAsset(relative + ".xnb");
                if (File.Exists(path)) return path;
            }
            return png;
        }

        static string ItemSprite(string name)
        {
            switch (name)
            {
                case "GiantBoots": return "shoes_iron";
                case "GnomeHat": return "gnome_hat";
                case "Silver": return "silver_coin";
                case "YellowShoes": return "yellow_shoes";
                case "GoldRing": return "gold_ring";
                case "GhostFragment": return "ghost_fragment";
                case "BugNote": return "bug_note";
                default: return name.ToLowerInvariant();
            }
        }

        void Actors()
        {
            foreach (var root in roots.Values)
            {
                bool merchant = root.Name == "MerchantSettings";
                if (!merchant && root.Name != "OldManSettings") continue;
                var actor = MapContent.Actor(root);
                if (actor == null || MapContent.Number(actor, "home_screen") != map.Screen) continue;
                string name = MapContent.Read(actor, "name");
                if (name == "") continue;
                bool front = !merchant && MapContent.Read(actor, "oldman_layer") == "Foreground";
                var s = NativeObject(merchant ? "Merchant" : "Npc", name, actor, MapContent.People, front ? 66 : 26);
                s.Native = new Point(MapContent.Number(actor, "position/X"), MapContent.Number(actor, "position/Y"));
                s.Flipped = MapContent.Read(actor, "bubble_format/direction", "Left") == "Left";
            }

            XElement items;
            if (!roots.TryGetValue("props/worlditems/worlditems.xml", out items)) return;
            foreach (var node in items.Descendants("WorldItemState"))
            {
                var y = NativeObjects.ItemY(node, map.Screen);
                if (!y.HasValue) continue;
                string name = MapContent.Read(node, "item");
                if (name == "" || name == "NULL") continue;
                var s = NativeObject("Item", name, node, "props/worlditems/", 28);
                s.Native = new Point(MapContent.Number(node, "_x"), y.Value);
                if (name == "BabeGhostItem")
                {
                    s.Path = LocalImage("props/textures/babeghost", true);
                    s.Columns = 2;
                    s.Rows = 3;
                    s.AnimationCells = new[] { 3 };
                }
                else s.Path = LocalImage("props/worlditems/" + ItemSprite(name), true);
            }
        }

        static void ActorFrames(PreviewSpec spec)
        {
            var actor = spec.Item.Element;
            Sheet(spec, actor);
            string mode = spec.Flag("animate", true) ? spec.Text("animation", "native") : "native";
            if (mode == "manual")
            {
                spec.Values["playback"] = "manual";
                return;
            }
            // dialogue needs the game. preview the authored busy loop for native poses
            string clip = mode == "talk" ? "talk_animation" : "busy_animation";
            var frames = actor.Elements(clip).Elements("frames").Elements("AnimationFrame").Take(4096).ToList();
            if (mode == "idle" || frames.Count == 0)
            {
                spec.Frames = Math.Max(1, Math.Min(spec.Frames, MapContent.Number(actor, "random_count", 1)));
                spec.Fps = 2;
                return;
            }
            spec.AnimationCells = frames.Select(f => Math.Max(0, Math.Min(spec.Columns * spec.Rows - 1, MapContent.Number(f, "sprite_index")))).ToArray();
            spec.Seconds = frames.Select(f => Math.Max(.001, PreviewSpec.Number(MapContent.Read(f, "duration"), .2))).ToArray();
            spec.Frames = frames.Count;
        }

        void Markers()
        {
            foreach (var root in roots.Values)
            {
                if (root.Name == "RavenSettings")
                {
                    string sprite = MapContent.Read(root, "texture");
                    if (sprite.Length == 0) continue;
                    foreach (var point in root.Elements("positions").Elements("RavenPosition"))
                    {
                        if (MapContent.Number(point, "screen") != map.Screen) continue;
                        var bird = NativeObject("Raven", sprite, point, MapContent.Ravens, 29);
                        bird.Path = LocalImage(MapContent.Ravens + sprite, true);
                        bird.Native = new Point(MapContent.Number(point, "position/X"), MapContent.Number(point, "position/Y"));
                        bird.Flipped = MapContent.Read(point, "look_direction") != "Right";
                        // idle and blink occupy the top two rows. flight uses a different cell size below
                        int first = MapContent.Read(point, "treasure") == "true" ? 4 : 0;
                        bird.AnimationCells = new[] { first, first + 1, first, first + 2, first + 3, first + 2 };
                        bird.Seconds = new[] { 1.05, .1, .2, .5, .2, .5 };
                        bird.Frames = bird.AnimationCells.Length;
                        bird.Columns = 4;
                        bird.Rows = 2;
                    }
                }
                else if (root.Name == "RattmanSettings" && MapContent.Number(root, "screen") == map.Screen)
                {
                    string file = Source(root);
                    var message = new PreviewSpec
                    {
                        Item = new CanvasObject { Kind = "Message", Id = Path.GetFileNameWithoutExtension(file), Source = file, Element = root },
                        Pass = 69
                    };
                    int w = Math.Max(1, MapContent.Number(root, "hitbox/Width")), h = Math.Max(1, MapContent.Number(root, "hitbox/Height"));
                    int x = MapContent.Number(root, "hitbox/X") - (int)(w * PreviewSpec.Number(MapContent.Read(root, "hitbox_center/X")));
                    int y = MapContent.Number(root, "hitbox/Y") - (int)(h * PreviewSpec.Number(MapContent.Read(root, "hitbox_center/Y")));
                    message.Values["rect"] = string.Join(",", x, y, w, h);
                    message.Native = new Point(MapContent.Number(root, "text_anchor/X"), MapContent.Number(root, "text_anchor/Y"));
                    objects.Add(message);
                }
            }
        }

        bool IncludesRoom(XElement node)
        {
            return node.Elements("screens").Elements("int").Any(x => PreviewSpec.Number(x.Value) == map.Screen);
        }

        void Atmosphere()
        {
            XElement root;
            if (roots.TryGetValue(QuakeFile, out root) && IncludesRoom(root))
            {
                earthquake = new PreviewSpec
                {
                    Pass = 80, Item = new CanvasObject { Kind = "Earthquake", Id = "Earthquake", Element = root, Source = QuakeFile }
                };
                objects.Add(earthquake);
            }
            if (!roots.TryGetValue(WeatherFile, out root)) return;
            // WeatherManager takes the first matching entry. the rear pass runs just before FG
            var weather = root.Elements("weathers").Elements("Weather").FirstOrDefault(IncludesRoom);
            if (weather == null) return;
            string name = MapContent.Read(weather, "name");
            if (string.IsNullOrWhiteSpace(name)) return;
            var spec = new PreviewSpec
            {
                Item = new CanvasObject { Kind = "Weather", Id = name, Source = WeatherFile, Element = weather },
                Pass = String.Equals(MapContent.Read(weather, "foreground"), "true", StringComparison.OrdinalIgnoreCase) ? 68 : 58,
                Fps = Math.Max(0, MapContent.Number(weather, "fps", 12))
            };
            spec.FramesOnDisk = WeatherFrames(name);
            spec.Frames = Math.Max(1, spec.FramesOnDisk.Length);
            spec.MaskPath = LocalImage("screens/masks/" + name + "mask" + map.Screen, false);
            // a room control replaces the map-wide weather defaults
            var control = selectors.Where(c => c.Kind == "weather").OrderBy(c =>
                c.N("screen") != 0 || c.Item.Element.Name == "Weather" ? 1 : 0).LastOrDefault();
            if (control != null) ApplySelector(spec, control);
            objects.Add(spec);
        }

        string[] WeatherFrames(string name)
        {
            string relative = "particles/" + name;
            string folder = map.FileAt(relative);
            weatherDrafts = owner.Data.Files.Count;
            var staged = owner.Data.Files.Keys.Where(k => String.Equals(Path.GetDirectoryName(k), folder, StringComparison.OrdinalIgnoreCase)).ToList();
            if (staged.Count == 0 && !Directory.Exists(folder) && map.Provider)
                folder = new MapProject { Root = map.Images }.FileAt(relative);
            if (staged.Count == 0 && !Directory.Exists(folder)) folder = GameAsset(relative);
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var disk = Directory.Exists(folder) ? Directory.EnumerateFiles(folder) : Enumerable.Empty<string>();
            foreach (string file in disk.Concat(staged))
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext != ".png" && ext != ".xnb") continue;
                if (File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue;
                string key = Path.GetFileNameWithoutExtension(file);
                if (ext == ".png" || !files.ContainsKey(key)) files[key] = file;
                if (files.Count > 4096) throw new InvalidDataException("Too many weather frames.");
            }
            return files.OrderBy(f => f.Key, StringComparer.OrdinalIgnoreCase).Select(f => f.Value).ToArray();
        }

        void DrawWeather(DrawingContext g, PreviewSpec s, PreviewTextures textures, Func<string, Document> asset, PreviewClock clock)
        {
            if (s.FramesOnDisk.Length == 0)
            {
                Notes.Add("Missing weather frames / " + s.Id);
                return;
            }
            int frame = s.Fps <= 0 ? 0 : (int)(Math.Max(0, clock.Now) * s.Fps % s.FramesOnDisk.Length);
            var image = textures.Sheet(owner, s.FramesOnDisk[frame], 0xffffff, asset);
            if (image == null) return;
            var mask = textures.Sheet(owner, s.MaskPath, 0xffffff, asset);
            g.PushOpacity(Opacity(s));
            if (mask != null) g.PushOpacityMask(new ImageBrush(mask) { Stretch = Stretch.Fill });
            try
            {
                // MaskShader repeats small weather frames across the room
                int columns = Math.Max(1, 480 / image.PixelWidth), rows = Math.Max(1, 360 / image.PixelHeight);
                if (columns == 1 && rows == 1) g.DrawImage(image, room);
                else g.DrawRectangle(new ImageBrush(image) { ViewportUnits = BrushMappingMode.Absolute,
                    Viewport = new Rect(0, 0, 480d / columns, 360d / rows), TileMode = TileMode.Tile }, null, room);
            }
            finally
            {
                if (mask != null) g.Pop();
                g.Pop();
            }
        }

        // the game randomizes each burst. use the middle of its timing ranges for repeatable scrubbing
        internal static double QuakeOffset(double seconds)
        {
            double elapsed = Math.Max(0, seconds) % 5.25;
            if (elapsed < 7d / 60 || elapsed >= 2.25) return 0;
            return (int)(elapsed * 60 / 7) % 2 == 0 ? 2 : -2;
        }
    }
}
