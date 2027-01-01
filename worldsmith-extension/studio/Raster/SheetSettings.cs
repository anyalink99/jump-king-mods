using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        sealed class SheetProfile
        {
            public int Columns;
            public int Padding;
            public bool Trim;
        }

        SheetProfile SheetSettings()
        {
            string file = Path.Combine(Storage.Home, "sheets.txt");
            var items = (File.Exists(file) ? File.ReadAllLines(file) : new string[0]).Select(s => s.Split('\t')).Where(p => p.Length == 4).ToList();
            var grid = Ui.Grid("128 *", "38 38 38 36 38 46");
            var window = Ui.Dialog(this, "Sprite sheet", grid, 402, 310);
            var preset = new ComboBox
            {
                Margin = new Thickness(2, 5, 2, 5),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            var columns = Ui.Entry(Math.Ceiling(Math.Sqrt(D.Count)).ToString());
            var padding = Ui.Entry("0");
            var trim = new CheckBox
            {
                Content = "Trim all frames together",
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Ui.Brush(Ui.Text)
            };
            var save = Ui.Entry("");
            preset.Items.Add("Custom");
            foreach (var p in items)
                preset.Items.Add(p[0]);
            preset.SelectedIndex = 0;
            preset.SelectionChanged += (sender, eventArgs) =>
            {
                if (preset.SelectedIndex <= 0)
                    return;
                var entry = items[preset.SelectedIndex - 1];
                int value;
                if (int.TryParse(entry[1], out value))
                    columns.Text = Math.Min(D.Count, value).ToString();
                padding.Text = entry[2];
                trim.IsChecked = entry[3] == "1";
            };
            string[] labels =
            {
                "Preset",
                "Columns",
                "Padding (px)",
                "",
                "Save preset as"
            };
            Control[] controls =
            {
                preset,
                columns,
                padding,
                trim,
                save
            };
            for (int i = 0; i < controls.Length; i++)
            {
                Ui.Put(grid, Ui.Label(labels[i], Ui.Muted), 0, i);
                Ui.Put(grid, controls[i], 1, i);
            }

            var end = Ui.Row();
            end.HorizontalAlignment = HorizontalAlignment.Right;
            var cancel = Ui.Button("Cancel", () => window.DialogResult = false);
            cancel.IsCancel = true;
            var export = Ui.Button("Export", () => window.DialogResult = true, "", Ui.Active);
            export.IsDefault = true;
            end.Children.Add(cancel);
            end.Children.Add(export);
            Ui.Put(grid, end, 1, 5);
            if (window.ShowDialog() != true)
                return null;
            var options = new SheetProfile
            {
                Columns = Ui.Int(columns.Text, 1, D.Count),
                Padding = Ui.Int(padding.Text, 0, 1024),
                Trim = trim.IsChecked == true
            };
            string name = save.Text.Trim();
            if (name.Length > 0)
            {
                if (name.Any(char.IsControl) || name == "Custom")
                    throw new InvalidDataException("Choose a different preset name.");
                Directory.CreateDirectory(Storage.Home);
                var updated = items.Where(p => !p[0].Equals(name, StringComparison.OrdinalIgnoreCase)).Select(p => string.Join("\t", p));
                File.WriteAllLines(file, new[] { string.Join("\t", name, options.Columns, options.Padding, options.Trim ? 1 : 0) }.Concat(updated));
            }

            return options;
        }
    }
}
