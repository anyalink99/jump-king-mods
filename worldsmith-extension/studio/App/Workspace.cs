using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        static string Recents
        {
            get
            {
                return Path.Combine(Storage.Home, "recent.txt");
            }
        }

        string[] History()
        {
            return File.Exists(Recents) ? File.ReadAllLines(Recents).Where(s => s.Contains("\t")).ToArray() : new string[0];
        }

        internal void Resume(string path)
        {
            path = Path.GetFullPath(path);
            if (Directory.Exists(path) && !File.Exists(Path.Combine(path, "project.toml")))
            {
                string kind = ContentTools.Category(path);
                if (kind != null && (kind != "Level" || !ContentTools.EditableMap(path)))
                {
                    ContentProject(path, kind);
                    return;
                }
            }
            string key = Path.GetFileName(path).Equals("level_settings.xml", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(path).Equals("mapping_settings.xml", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(path) : path;
            var open = docs.FirstOrDefault(d => d.Map && string.Equals(d.Project.Manifest ?? d.Project.Root, key, StringComparison.OrdinalIgnoreCase));
            if (open != null)
            {
                Switch(open);
                return;
            }

            int room = 1;
            try
            {
                string line = History().FirstOrDefault(p => p.StartsWith(key + "\t", StringComparison.OrdinalIgnoreCase));
                if (line != null && (!int.TryParse(line.Split('\t')[1], out room) || room < 1 || room > 4096))
                    room = 1;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            Open(path, room, true);
        }

        void Remember(Document current = null)
        {
            var owner = current ?? Doc;
            string path = owner.Map ? owner.Project.Manifest ?? owner.Project.Root : owner.Path;
            if (path == null)
                return;
            try
            {
                Directory.CreateDirectory(Storage.Home);
                string entry = path + "\t" + (owner.Map ? owner.Project.Screen : 1);
                File.WriteAllLines(Recents, new[] { entry }.Concat(History().Where(line => !line.StartsWith(path + "\t", StringComparison.OrdinalIgnoreCase))).Take(16));
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        void Recent()
        {
            var entries = History();
            if (entries.Length == 0)
            {
                Browse();
                return;
            }

            string selected = Pick("Recent documents", entries.Select(line => line.Split('\t')[0]));
            if (selected == null)
                return;
            int n;
            int.TryParse(entries.First(line => line.StartsWith(selected + "\t")).Split('\t')[1], out n);
            Open(selected, Math.Max(1, n));
        }

        void Preset()
        {
            string file = Path.Combine(Storage.Home, "brushes.txt");
            var list = File.Exists(file) ? File.ReadAllLines(file).Where(s => s.Split('\t').Length == 7).ToList() : new List<string>();
            string choice = Pick("Brush presets", new[] { "Save current brush…" }.Concat(list.Select(s => s.Split('\t')[0])));
            if (choice == null)
                return;
            if (choice == "Save current brush…")
            {
                string[] name = Ui.Ask(this, "Save brush", "Name", Paint.Tool + " " + Paint.Size + "px");
                if (name == null)
                    return;
                list.RemoveAll(line => line.StartsWith(name[0] + "\t"));
                list.Add(string.Join("\t", name[0], Paint.Tool, Paint.Size, Paint.Opacity, Paint.Round, Paint.Perfect, Paint.Color));
                Directory.CreateDirectory(Storage.Home);
                File.WriteAllLines(file, list);
            }
            else
            {
                var row = list.First(p => p.StartsWith(choice + "\t")).Split('\t');
                Paint.Size = Ui.Int(row[2], 1, 128);
                Paint.Opacity = Ui.Int(row[3], 0, 255);
                Paint.Round = bool.Parse(row[4]);
                Paint.Perfect = bool.Parse(row[5]);
                SetColor(int.Parse(row[6]));
                Tool(row[1]);
            }
        }

        Window pinned;
        Document pin;
        Image previewImage;
        Viewport pinnedRoom;
        void SplitPreview()
        {
            if (pinned != null)
            {
                pinned.Close();
                return;
            }

            pin = Doc;
            var grid = new DockPanel();
            var actions = Ui.Row();
            DockPanel.SetDock(actions, System.Windows.Controls.Dock.Top);
            grid.Children.Add(actions);
            previewImage = new Image
            {
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(previewImage, BitmapScalingMode.NearestNeighbor);
            var scroll = new ScrollViewer
            {
                Content = previewImage,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            if (pin.Map)
            {
                pinnedRoom = new Viewport
                {
                    IsHitTestVisible = false,
                    Width = 480,
                    Height = 360,
                    Asset = Asset,
                    PlayerRoom = View.PlayerRoom,
                    PlayerX = View.PlayerX,
                    PlayerY = View.PlayerY
                };
                pinnedRoom.Set(new Document(pin.Data, null) { Project = pin.Project, Zoom = 1 });
                pinnedRoom.Clock = View.Clock;
                pinnedRoom.Monitor = View;
                scroll.Content = new Viewbox
                {
                    Child = pinnedRoom
                };
            }

            grid.Children.Add(scroll);
            var zoom = Ui.Label("Fit", Ui.Muted);
            Action<int> scale = n =>
            {
                scroll.HorizontalScrollBarVisibility = scroll.VerticalScrollBarVisibility = n == 0 ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
                previewImage.Width = n == 0 ? double.NaN : n * pin.Data.W;
                previewImage.Height = n == 0 ? double.NaN : n * pin.Data.H;
                if (pinnedRoom != null)
                {
                    ((Viewbox)scroll.Content).Width = previewImage.Width;
                    ((Viewbox)scroll.Content).Height = previewImage.Height;
                }

                zoom.Text = n == 0 ? "Fit" : (n * 100) + "%";
            };
            foreach (int n in new[]
            {
                0,
                1,
                2,
                4,
                8
            }

            )
                actions.Children.Add(B(n == 0 ? "Fit" : n + "×", () => scale(n)));
            actions.Children.Add(zoom);
            actions.Children.Add(B("Unpin", () => pinned.Close()));
            pinned = Ui.Dialog(this, "Preview    /    " + pin.Caption, grid, 520, 480);
            pinned.Closed += (s, e) =>
            {
                pinned = null;
                pin = null;
                previewImage = null;
                pinnedRoom = null;
            };
            RefreshPin();
            pinned.Show();
        }

        void RefreshPin()
        {
            if (pin == null)
                return;
            if (!docs.Contains(pin) && (!pin.Map || !docs.Any(d => d.Session == pin.Session)))
            {
                pinned.Close();
                return;
            }

            if (pinnedRoom != null)
            {
                pinnedRoom.Doc.Data = pin.Session.Room(pin.Project.Screen).Data;
                pinnedRoom.Refresh();
                return;
            }

            var drawing = pin.Data;
            previewImage.Source = Storage.Bitmap(drawing.W, drawing.H, drawing.Art(drawing.Frame));
        }

        void Guides()
        {
            var v = Ui.Ask(this, "Canvas guides", "X positions", string.Join(",", View.GuideX), "Y positions", string.Join(",", View.GuideY));
            if (v == null)
                return;
            View.GuideX = v[0].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(n => Ui.Int(n, 0, D.W)).ToArray();
            View.GuideY = v[1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(n => Ui.Int(n, 0, D.H)).ToArray();
            View.InvalidateVisual();
        }

        void Player()
        {
            RequireMap();
            var v = Ui.Ask(this, "Player guide", "Left", View.PlayerX.ToString(), "Top", View.PlayerY.ToString(), "Display", View.ShowGuide ? "Show|Hide" : "Hide|Show");
            if (v == null)
                return;
            View.ShowGuide = v[2] == "Show";
            SaveGuides();
            var size=KingBody.For(Doc);
            if (!(LiveLink.Connected && LiveLink.Matches(Doc)))
                View.Player = new Rect(Ui.Int(v[0], -size.Half, 480-size.Half), Ui.Int(v[1], -size.Height, 360-size.Height), size.Width,size.Height);
            Inspector();
            View.InvalidateVisual();
        }

        void PresetTile()
        {
            if (Paint.Stamp == null)
                throw new InvalidOperationException("Make a brush from a selection first.");
            string transform = Pick("Transform stamp", new[] { "Flip X", "Flip Y", "Rotate clockwise" });
            if (transform == null)
                return;
            var old = Paint.Stamp;
            int w = Paint.StampW, h = Paint.StampH;
            Paint.Stamp = new int[old.Length];
            if (transform.StartsWith("Rotate"))
            {
                Paint.StampW = h;
                Paint.StampH = w;
            }

            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int dest = transform == "Flip X" ? y * w + w - 1 - x : transform == "Flip Y" ? (h - 1 - y) * w + x : x * h + h - 1 - y;
                    Paint.Stamp[dest] = old[y * w + x];
                }

            Tool("Stamp");
        }
    }
}
