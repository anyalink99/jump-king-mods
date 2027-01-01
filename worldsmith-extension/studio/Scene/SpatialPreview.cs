using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class ScenePreview
    {
        public IEnumerable<PreviewSpec> Sounds
        {
            get
            {
                return objects.Where(s => (s.Kind == "audio" || s.Kind == "sound" || s.Kind == "audiozone" || s.Kind == "surfacesound") && Visible(s));
            }
        }

        public Point Listen(PreviewSpec source, PreviewClock time, Rect player)
        {
            sceneClock = time;
            if (links.Count > 0)
                SampleGraph(time, player);
            foreach (var track in source.Tracks)
                track.Apply(source, time.Elapsed(map.Screen, track.Playback));
            return Position(source, player);
        }
    }

    internal sealed partial class Viewport
    {
        internal ScenePreview AudioScene()
        {
            return CurrentScene;
        }

        internal Point SoundPosition(PreviewSpec source)
        {
            var scene = AudioScene();
            return scene.Listen(source, timeline, Player);
        }
    }

    // gain and pan stay independent so a pan-only preview doesn't fade at the edges
    internal struct SpatialMix
    {
        public double Volume, Pan, Distance;
        static double Clamp(double x, double low = 0)
        {
            return Math.Min(1, Math.Max(low, x));
        }

        static double Custom(string curve, double t)
        {
            var keys = curve.Split(';');
            if (keys.Length < 2 || keys.Length > 128)
                throw new InvalidDataException("A custom falloff needs 2 to 128 keys.");
            double x = 0, y = 0, result = 0;
            for (int i = 0; i < keys.Length; i++)
            {
                string[] pair = keys[i].Split(':');
                double u, v;
                if (pair.Length != 2 || !double.TryParse(pair[0], NumberStyles.Float, CultureInfo.InvariantCulture, out u) || !double.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v) || !(Math.Abs(u) < 1e8 && Math.Abs(v) < 1e8) || i > 0 && u <= x)
                    throw new InvalidDataException("Use increasing position:value pairs in the sound curve.");
                if (i == 0)
                    result = v;
                else if (t > x)
                    result = y + (v - y) * Math.Min(1, (t - x) / (u - x));
                x = u;
                y = v;
            }

            return Clamp(result);
        }

        internal static SpatialMix Evaluate(PreviewSpec s, int screen, Point source, int listenerRoom, Point listener)
        {
            if (s == null)
                return new SpatialMix
                {
                    Volume = 1
                };
            string mode = s.Text("spatial", s.Kind == "sound" ? "stereo" : "global");
            int gap = s.Text("screen") == "0" ? 0 : screen - listenerRoom;
            double dx = source.X - listener.X, dy = source.Y - listener.Y - 360 * gap;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            double volume = Clamp(s.N("volume", 1)), pan = s.N("pan");
            if (s.Kind == "audiozone")
            {
                var size = s.XY("size");
                if (gap != 0 || Math.Abs(dx) > size.X / 2 || Math.Abs(dy) > size.Y / 2)
                    volume = 0;
            }

            if (mode != "global")
            {
                if (!s.Flag("visible", true) || listenerRoom == 0 || gap != 0 && !s.Flag("crossScreen"))
                    volume = 0;
                if (mode != "pan")
                {
                    double inner = s.N("innerRadius"), outer = s.N("radius", 180);
                    if (inner >= outer)
                        throw new InvalidDataException("The outer sound radius must be larger than the inner radius.");
                    double f = (distance - inner) / (outer - inner);
                    string falloff = s.Text("attenuation", "smooth");
                    double floor = Clamp(s.N("minVolume"));
                    volume *= falloff == "custom" ? floor + (1 - floor) * Custom(s.Text("curve"), f) : MegaMappingExpansion.Construction.ScenicMath.Attenuation(distance, inner, outer, floor, falloff);
                }

                if (mode != "distance")
                    pan += Clamp(dx / Math.Max(.01, s.N("panRange", 120)), -1) * s.N("panStrength", .65) * (mode == "ambient" ? .35 : 1);
            }

            return new SpatialMix
            {
                Volume = Clamp(volume),
                Pan = Clamp(pan, -1),
                Distance = distance
            };
        }
    }

    internal sealed partial class Shell
    {
        Action listenerChanged;
        void UpdateListener()
        {
            if (listenerChanged != null)
                listenerChanged();
        }

        static bool AudioFile(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".wav":
                case ".mp3":
                case ".wma":
                    return true;
                default:
                    return false;
            }
        }

        static string SoundFile(MapProject map, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative))
                return null;
            var path = map.FileAt(relative);
            if (!File.Exists(path) && map.Provider)
                path = new MapProject
                {
                    Root = map.Images
                }.FileAt(relative);
            return File.Exists(path) && AudioFile(path) ? path : null;
        }

        void AudioPane()
        {
            RequireMap();
            var doc = Doc;
            var panel = Ui.Grid("*", "36 *");
            var actions = Ui.Grid("Auto 142 Auto Auto *", "*");
            var columns = Ui.Grid("* *", "*");
            Ui.Put(panel, actions, 0, 0);
            Ui.Put(panel, columns, 0, 1);
            var volume = new Slider
            {
                Minimum = 0,
                Maximum = 1,
                Value = 0,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Preview volume"
            };
            var meter = Ui.Label("", Ui.Muted);
            var repeat = new CheckBox
            {
                Content = "Loop",
                Foreground = Ui.Brush(Ui.Text),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 10, 0)
            };
            var placed = new StackPanel();
            var library = new StackPanel();
            Ui.Put(columns, Ui.Scroll(placed), 0, 0);
            Ui.Put(columns, Ui.Scroll(library), 1, 0);
            string active = null, key = null;
            bool opened = false;
            Action stop = () =>
            {
                opened = false;
                active = key = null;
                monitor.Close();
                // Close resets both controls to WPF's defaults
                monitor.IsMuted = true;
                monitor.Volume = 0;
                meter.Text = "";
            };
            Action update = () =>
            {
                if (active == null)
                    return;
                if (!docked || doc != Doc)
                {
                    stop();
                    return;
                }

                try
                {
                    PreviewSpec sound = null;
                    SpatialMix mix = new SpatialMix
                    {
                        Volume = 1
                    };
                    if (key != null)
                    {
                        sound = View.AudioScene().Sounds.FirstOrDefault(o => o.Layer.Key + "/" + o.Id == key);
                        if (sound == null)
                        {
                            stop();
                            return;
                        }

                        bool camera = sound.Text("listener") == "camera";
                        int room = camera ? doc.Project.Screen : View.PlayerRoom;
                        var listener = camera ? new Point(240 - doc.PanX / Math.Max(.0625, doc.Zoom), 180 - doc.PanY / Math.Max(.0625, doc.Zoom)) : new Point(View.PlayerX + 9, View.PlayerY + 13);
                        mix = SpatialMix.Evaluate(sound, doc.Project.Screen, View.SoundPosition(sound), room, listener);
                    }

                    double level = mix.Volume * volume.Value;
                    bool starting = !opened && level > 0;
                    if (starting)
                    {
                        monitor.Open(new Uri(active, UriKind.Absolute));
                        opened = true;
                    }

                    monitor.Volume = level;
                    monitor.Balance = mix.Pan;
                    monitor.IsMuted = level <= 0;
                    meter.Text = (sound == null ? Path.GetFileName(active) : sound.Id + "    " + Math.Round(mix.Distance) + " px") + "    " + (volume.Value == 0 ? "Muted" : Math.Round(level * 100) + "%") + (Math.Abs(mix.Pan) < .005 ? "" : "    " + (mix.Pan < 0 ? "L " : "R ") + Math.Round(Math.Abs(mix.Pan) * 100) + "%");
                    if (starting)
                        monitor.Play();
                }
                catch (Exception ex)
                {
                    stop();
                    meter.Text = ex.Message;
                }
            };
            Action<string, PreviewSpec> play = (file, spec) =>
            {
                stop();
                active = file;
                if (spec != null)
                {
                    key = spec.Layer.Key + "/" + spec.Id;
                    repeat.IsChecked = spec.Flag("loop") || spec.Kind == "audiozone";
                }

                update();
            };
            Ui.Put(actions, Ui.Label("Volume"), 0, 0);
            Ui.Put(actions, volume, 1, 0);
            Ui.Put(actions, repeat, 2, 0);
            Ui.Put(actions, B("Stop", stop), 3, 0);
            Ui.Put(actions, meter, 4, 0);
            volume.ValueChanged += (s, e) => update();
            foreach (var sound in View.AudioScene().Sounds)
            {
                string relative = sound.Text("path"), file = null;
                try
                {
                    file = SoundFile(doc.Project, relative);
                }
                catch (Exception ex)
                {
                    relative = ex.Message;
                }

                var item = sound;
                var button = B(sound.Id + "   ·   " + (file == null ? "Source unavailable" : sound.Text("spatial", sound.Kind == "sound" ? "stereo" : "global")), () => play(file, item), relative);
                button.IsEnabled = file != null;
                placed.Children.Add(button);
            }

            if (placed.Children.Count == 0)
                placed.Children.Add(Ui.Label("No sound placements on this screen", Ui.Muted));
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var roots = doc.Project.Provider ? new[]
            {
                doc.Project.Root,
                doc.Project.Images
            }

            : new[]
            {
                doc.Project.Root
            };
            foreach (string root in roots)
            {
                if (!Directory.Exists(root))
                    continue;
                foreach (string file in Files.Sources(root))
                {
                    bool audio = AudioFile(file);
                    if (!audio && (root != doc.Project.Root || !file.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
                        continue;
                    string relative = Files.Relative(root, file).Replace('\\', '/');
                    if (!found.Add(relative))
                        continue;
                    if (audio)
                    {
                        string local = file;
                        library.Children.Add(B(relative, () => play(local, null), relative));
                    }
                    else if (relative.StartsWith("audio/", StringComparison.OrdinalIgnoreCase))
                        library.Children.Add(B(relative, () => OpenXml(relative)));
                }
            }

            Dock("Audio", panel);
            stop();
            listenerChanged = update;
            EventHandler ended = (s, e) =>
            {
                if (active == null || !opened)
                    return;
                if (repeat.IsChecked == true)
                {
                    monitor.Position = TimeSpan.Zero;
                    monitor.Play();
                }
                else
                    stop();
            };
            EventHandler<ExceptionEventArgs> failed = (s, e) =>
            {
                if (active == null)
                    return;
                stop();
                meter.Text = e.ErrorException.Message;
            };
            monitor.MediaEnded += ended;
            monitor.MediaFailed += failed;
            panel.Unloaded += (s, e) =>
            {
                monitor.MediaEnded -= ended;
                monitor.MediaFailed -= failed;
                if (listenerChanged == update)
                {
                    listenerChanged = null;
                    stop();
                }
            };
        }
    }
}
