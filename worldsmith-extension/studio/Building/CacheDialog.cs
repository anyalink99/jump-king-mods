using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        static string CacheSize(long size)
        {
            if (size == 0) return "0 B";
            if (size < 1000000) return (size / 1000d).ToString("0.#") + " kB";
            if (size < StudioCache.GB) return (size / 1000000d).ToString("0.#") + " MB";
            return (size / (double)StudioCache.GB).ToString("0.###") + " GB";
        }

        void CacheDialog()
        {
            string home = Storage.Home;
            var settings = StudioCache.Read(home);
            var grid = Ui.Grid("*", "36 8 32 * 38 38 32 32 42 38");
            var window = Ui.Dialog(this, "Build storage", grid, 636, 488);
            window.MinWidth = Math.Min(506, window.Width);
            window.MinHeight = Math.Min(442, window.Height);
            var total = Ui.Put(grid, Ui.Label("Measuring shared storage…", Ui.Text, 15, true), 0, 0);
            var bar = Ui.Grid("*", "*");
            bar.Background = Ui.Brush(Ui.Dark);
            var fill = Ui.Put(bar, new Border { Background = Ui.Brush(Ui.Active), HorizontalAlignment = HorizontalAlignment.Left }, 0, 0);
            Ui.Put(grid, bar, 0, 1);
            double ratio = 0;
            bar.SizeChanged += (sender, e) => fill.Width = bar.ActualWidth * ratio;
            var detail = Ui.Put(grid, Ui.Label("", Ui.Muted), 0, 2);
            var rows = new StackPanel();
            Ui.Put(grid, Ui.Scroll(rows), 0, 3);

            var pathRow = Ui.Put(grid, Ui.Grid("112 * Auto Auto", "*"), 0, 4);
            Ui.Put(pathRow, Ui.Label("New builds", Ui.Muted), 0, 0);
            var path = Ui.Put(pathRow, Ui.Entry(settings.Active), 1, 0);
            Ui.Put(pathRow, Ui.Button("Browse…", () =>
            {
                string parent = DirectoryPicker("Choose a drive or folder for the Studio build cache");
                if (parent == null) return;
                path.Text = string.Equals(Path.GetFileName(parent), "Worldsmith Studio Cache", StringComparison.OrdinalIgnoreCase)
                    ? parent : Path.Combine(parent, "Worldsmith Studio Cache");
            }, "Studio creates a separate cache folder here."), 2, 0);
            Ui.Put(pathRow, Ui.Button("Default", () => path.Text = home), 3, 0);

            var limitRow = Ui.Put(grid, Ui.Grid("112 75 *", "*"), 0, 5);
            Ui.Put(limitRow, Ui.Label("Shared limit", Ui.Muted), 0, 0);
            var limit = Ui.Put(limitRow, Ui.Entry(settings.Limit.ToString()), 1, 0);
            Ui.Put(limitRow, Ui.Label("GB   ·   1–4 GB including temporary test builds", Ui.Muted), 2, 0);
            var prepare = Ui.Put(grid, new CheckBox
            {
                Content = "Prepare Play when I open a compatible map", IsChecked = settings.PrepareOnOpen,
                Foreground = Ui.Brush(Ui.Text), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0),
                ToolTip = "Build one local test copy in the background. No Steam or game launch."
            }, 0, 6);
            var legacy = Ui.Put(grid, new CheckBox
            {
                Content = "Include older Studio and Worldsmith builds", Foreground = Ui.Brush(Ui.Text),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0)
            }, 0, 7);
            var note = Ui.Put(grid, Ui.Label("", Ui.Muted), 0, 8);
            note.TextWrapping = TextWrapping.Wrap;
            var end = Ui.Put(grid, Ui.Grid("Auto Auto * Auto Auto", "*"), 0, 9);
            var clean = Ui.Put(end, Ui.Button("Clear compiled files…", () => { }), 0, 0);
            var refresh = Ui.Put(end, Ui.Button("Refresh", () => { }), 1, 0);
            var close = Ui.Put(end, Ui.Button("Close", () => window.Close()), 3, 0);
            close.IsCancel = true;
            var save = Ui.Put(end, Ui.Button("Apply", () => { }, "Use these settings for new builds", Ui.Active), 4, 0);
            bool busy = false;
            Action<bool> lockUi = value =>
            {
                busy = value;
                pathRow.IsEnabled = limitRow.IsEnabled = refresh.IsEnabled = clean.IsEnabled = legacy.IsEnabled = prepare.IsEnabled = save.IsEnabled = !value;
            };
            Action<StudioCache.Usage> display = use =>
            {
                var cap = settings.Limit * StudioCache.GB;
                ratio = Math.Min(1, use.Used / (double)cap);
                fill.Width = bar.ActualWidth * ratio;
                fill.Background = Ui.Brush(use.Used > cap - StudioBudget.Reserve ? "#bf8848" : "#388985");
                total.Text = CacheSize(use.Used) + " used  /  " + settings.Limit + " GB";
                detail.Text = CacheSize(use.Compiled) + " compiled assets    ·    " +
                    CacheSize(use.Used - use.Compiled) + " snapshots and other files" +
                    (use.Skipped > 0 ? "    ·    " + use.Skipped + " protected or unavailable" : "");
                rows.Children.Clear();
                foreach (var item in use.Sizes.OrderByDescending(x => string.Equals(x.Key, settings.Active, StringComparison.OrdinalIgnoreCase)))
                {
                    var row = Ui.Grid("* Auto", "28");
                    string name = settings.Roots.Contains(item.Key) ? item.Key :
                        String.Equals(item.Key, System.IO.Path.GetDirectoryName(settings.Home), StringComparison.OrdinalIgnoreCase)
                        ? "Worldsmith Extension data" : "Editor files";
                    var label = Ui.Put(row, Ui.Label(name), 0, 0);
                    label.ToolTip = item.Key;
                    label.TextTrimming = TextTrimming.CharacterEllipsis;
                    Ui.Put(row, Ui.Label(CacheSize(item.Value), Ui.Muted), 1, 0);
                    rows.Children.Add(row);
                }
                legacy.Content = "Include older Studio and Worldsmith builds  (" + CacheSize(use.Legacy) + ")";
                legacy.Visibility = use.Legacy > 0 ? Visibility.Visible : Visibility.Hidden;
                if (use.Legacy == 0) legacy.IsChecked = false;
                note.Text = use.Used > cap ? "Over limit. Clear compiled files or review older Worldsmith data before testing." :
                    "Studio reserves 8 MiB for settings and can clear verified compiled assets, including the latest test. Recovery data and saves stay put.";
            };
            Func<bool, bool, Task> update = async (apply, clear) =>
            {
                if (busy) return;
                lockUi(true);
                try
                {
                    if (apply || clear) await DrainIdleTest(true);
                    if (apply)
                    {
                        int value;
                        if (!int.TryParse(limit.Text, out value)) throw new IOException("Enter a whole number from 1 to 4 GB.");
                        string target = path.Text.Trim();
                        var projects = docs.Where(d => d.Map).Select(d => d.Project.Root).ToArray();
                        bool auto = prepare.IsChecked == true;
                        settings = await Task.Run(() => StudioCache.Save(home, target, value, projects, auto));
                        if (auto && !clear) idleOwner = null;
                        path.Text = settings.Active;
                    }
                    bool include = clear && legacy.IsChecked == true;
                    note.Text = clear ? "Checking and clearing compiled files…" : "Measuring shared storage…";
                    StudioCache.Usage cleaned = null;
                    if (apply || clear) cleaned = await Task.Run(() => StudioCache.Clean(settings, clear ? 0 : StudioCache.GB * settings.Limit, include));
                    var use = await Task.Run(() => StudioCache.Inspect(settings));
                    if (!window.IsVisible) return;
                    display(use);
                    if (cleaned != null)
                    {
                        note.Text = (apply ? "Settings saved. " : "") + (cleaned.Running ? "Close Jump King before clearing files." :
                            "Freed " + CacheSize(cleaned.Released) + "." + (cleaned.Skipped > 0 ? " Active, protected or modified files were kept." : "") +
                            (use.Used > StudioCache.GB * settings.Limit ? " Usage is still above the limit." : ""));
                    }
                }
                catch (Exception e)
                {
                    total.Text = "Storage could not be verified";
                    note.Text = e.GetBaseException().Message;
                    note.ToolTip = note.Text;
                }
                finally { lockUi(false); }
            };
            refresh.Click += async (sender, e) => await update(false, false);
            clean.Click += async (sender, e) =>
            {
                string what = legacy.IsChecked == true ? "current and older Studio builds and Worldsmith Extension builds" : "current Studio builds";
                if (MessageBox.Show(window, "Remove verified compiled XNB files from " + what +
                    "? The next test may take longer.", "Clear compiled files", MessageBoxButton.YesNo,
                    MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                    await update(false, true);
            };
            save.Click += async (sender, e) => await update(true, false);
            window.Loaded += async (sender, e) => await update(false, false);
            window.ShowDialog();
        }
    }
}
