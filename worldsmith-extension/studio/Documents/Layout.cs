using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        bool mirrored, preferRooms;
        double inspectorWidth = 250;
        readonly Dictionary<string, string> originalKeys = new Dictionary<string, string>();
        string LayoutPath
        {
            get
            {
                return Path.Combine(Storage.Home, "layout.txt");
            }
        }

        string KeysPath
        {
            get
            {
                return Path.Combine(Storage.Home, "keys.txt");
            }
        }

        void ArrangePanels()
        {
            double w = work.ActualWidth > 0 ? work.ActualWidth : (frame.ActualWidth > 0 ? frame.ActualWidth : Width);
            double h = frame.ActualHeight > 0 ? frame.ActualHeight : Height;
            bool detail = detailHost.Child != null;
            bool list = !detail && Doc != null && Doc.Map && !hidePanels;
            bool single = list && w < 785;
            bool inspect = detail || !hidePanels && (!single || !preferRooms);
            bool playingMap = gamePane != null && Doc != null && Doc.Map;
            double toolsWidth = playingMap ? 74 : hidePanels || w < 600 && inspect ? 0 : 74;
            double available = w - toolsWidth - 5 - 230;
            double nav = list && (!single || preferRooms) ? Math.Min(navWidth, Math.Max(148, available - (inspect ? 222 : 0))) : 0;
            var col = work.ColumnDefinitions;
            col[0].Width = new GridLength(toolsWidth);
            col[1].Width = new GridLength(nav);
            col[3].Width = new GridLength(inspect ? 5 : 0);
            col[4].MinWidth = inspect ? Math.Min(222, Math.Max(0, available)) : 0;
            col[4].Width = new GridLength(inspect ? Math.Max(0, Math.Min(available - nav, detail ? detailWidth : inspectorWidth)) : 0);
            foreach (UIElement c in work.Children)
            {
                int i = Grid.GetColumn(c);
                if (i != 2)
                    c.Visibility = col[i].Width.Value > 0 ? Visibility.Visible : Visibility.Collapsed;
            }

            detailHost.Visibility = detail ? Visibility.Visible : Visibility.Collapsed;
            if (sideBox != null && detail) sideBox.Visibility = Visibility.Collapsed;
            ArrangePlayEdits();
            work.FlowDirection = mirrored ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            foreach (FrameworkElement c in work.Children)
                if (!(c is GridSplitter))
                    c.FlowDirection = FlowDirection.LeftToRight;
            frame.RowDefinitions[3].MinHeight = h < 570 ? 100 : 210;
            frame.RowDefinitions[5].MaxHeight = Math.Max(35, h - 127 - frame.RowDefinitions[3].MinHeight);
        }

        void ReadLayout()
        {
            try
            {
                if (!File.Exists(LayoutPath))
                    return;
                var parts = File.ReadAllLines(LayoutPath);
                int nav, sideWidth;
                if (parts.Length != 3 || !int.TryParse(parts[0], out nav) || !int.TryParse(parts[1], out sideWidth))
                    return;
                navWidth = Math.Max(148, Math.Min(400, nav));
                inspectorWidth = Math.Max(222, Math.Min(440, sideWidth));
                mirrored = parts[2] == "left";
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        void WriteLayout()
        {
            try
            {
                Directory.CreateDirectory(Storage.Home);
                File.WriteAllLines(LayoutPath, new[] { Math.Round(navWidth).ToString(), Math.Round(inspectorWidth).ToString(), mirrored ? "left" : "right" });
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        void CycleTab(int step)
        {
            if (docs.Count > 1)
                Switch(docs[(docs.IndexOf(Doc) + docs.Count + step) % docs.Count]);
            View.Focus();
        }

        static string CanonicalKey(string combo)
        {
            var fields = combo.Split('+').Select(q => q.Trim()).ToArray();
            Key key;
            if (!Enum.TryParse<Key>(fields.Last(), true, out key) || key == Key.None || !Enum.IsDefined(typeof(Key), key))
                throw new FormatException("Choose a key such as Ctrl+J.");
            string result = "";
            var modifiers = fields.Take(fields.Length - 1).ToList();
            foreach (string prefix in new[]
            {
                "Ctrl",
                "Shift",
                "Alt"
            }

            )
            {
                int i = modifiers.FindIndex(q => q.Equals(prefix, StringComparison.OrdinalIgnoreCase));
                if (i < 0)
                    continue;
                result += prefix + "+";
                modifiers.RemoveAt(i);
            }

            if (modifiers.Count != 0 || result == "Alt+" && key == Key.F4)
                throw new FormatException("Choose a different keyboard shortcut.");
            return result + key;
        }

        void ReadKeys(string path)
        {
            var keys = new Dictionary<string, string>(originalKeys);
            var lines = File.ReadAllLines(path);
            if (lines.FirstOrDefault() == "[Studio keys 1]")
                keys.Clear();
            foreach (string line in lines)
            {
                var kv = line.Split('=');
                if (kv.Length == 2 && commands.ContainsKey(kv[1]))
                    keys[CanonicalKey(kv[0])] = kv[1];
            }

            if (keys.Count == 0)
                throw new FormatException("No Studio commands in this file.");
            ReplaceKeys(keys);
        }

        void ReplaceKeys(Dictionary<string, string> keys)
        {
            hotkeys.Clear();
            foreach (var pair in keys)
                hotkeys[pair.Key] = pair.Value;
        }

        void SaveKeys(string path)
        {
            Directory.CreateDirectory(Storage.Home);
            File.WriteAllLines(path, new[] { "[Studio keys 1]" }.Concat(hotkeys.OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value)));
        }

        void Profiles()
        {
            var choice = Pick("Shortcut profiles", new[] { "Export profile", "Import profile", "Restore defaults" });
            var filter = "Studio shortcuts|*.keys";
            if (choice == "Export profile")
            {
                var save = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = filter,
                    FileName = "Studio.keys"
                };
                if (save.ShowDialog(this) == true)
                    SaveKeys(save.FileName);
                return;
            }

            if (choice == "Import profile")
            {
                var open = new Microsoft.Win32.OpenFileDialog
                {
                    Filter = filter
                };
                if (open.ShowDialog(this) != true)
                    return;
                ReadKeys(open.FileName);
            }
            else if (choice == "Restore defaults")
                ReplaceKeys(originalKeys);
            else
                return;
            SaveKeys(KeysPath);
        }
    }
}
