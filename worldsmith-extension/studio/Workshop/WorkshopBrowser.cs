using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        void WorkshopLibrary() { WorkshopLibrary("All"); }

        void WorkshopLibrary(string category)
        {
            var surface = Ui.Grid("*", "Auto * Auto");
            var top = Ui.Put(surface, Ui.Grid("Auto * 100 Auto Auto Auto", "36"), 0, 0);
            Ui.Put(top, Ui.Label("Find", Ui.Muted), 0, 0);
            var find = Ui.Put(top, Ui.Entry(""), 1, 0);
            find.ToolTip = "Search title, ID, visibility or tags";
            var filter = Ui.Put(top, new ComboBox { ItemsSource = new[] { "All", "Level", "Skin", "Set", "Mod" },
                SelectedItem = category, Margin = new Thickness(4) }, 2, 0);
            var split = Ui.Put(surface, Ui.Grid("5* 4*", "*"), 0, 1);
            var list = Ui.Put(split, new ListBox { Background = Ui.Brush(Ui.Dark), BorderThickness = new Thickness(0),
                Margin = new Thickness(2, 6, 8, 6), HorizontalContentAlignment = HorizontalAlignment.Stretch }, 0, 0);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            var details = new StackPanel();
            Ui.Put(split, Ui.Scroll(details), 1, 0);
            var bottom = Ui.Put(surface, Ui.Grid("* Auto", "Auto"), 0, 2);
            var note = Ui.Put(bottom, Ui.Label("", Ui.Muted), 0, 0);
            note.TextWrapping = TextWrapping.Wrap;
            note.MaxHeight = 68;
            var modal = Ui.Dialog(this, "My Workshop items", surface, 870, 545);
            modal.MinWidth = Math.Min(650, modal.Width);
            modal.MinHeight = Math.Min(350, modal.Height);
            Ui.Put(bottom, B("Close", modal.Close), 1, 0).IsCancel = true;
            var cancellation = new CancellationTokenSource();
            var token = cancellation.Token;
            PublishedItems shelf = null;
            Func<WorkshopEntry> selected = () => list.SelectedItem == null ? null : (WorkshopEntry)((ListBoxItem)list.SelectedItem).Tag;
            Action<Action> go = action => { modal.Close(); action(); };
            Action inspect = () =>
            {
                details.Children.Clear();
                var item = selected();
                if (item == null) return;
                string path = shelf.Folder(item.Id);
                bool present = Directory.Exists(path);
                var title = Ui.Label(item.Title, Ui.Text, 16, true);
                title.TextWrapping = TextWrapping.Wrap;
                title.Margin = new Thickness(6, 8, 6, 4);
                details.Children.Add(title);
                DateTime date;
                details.Children.Add(Ui.Label(item.Category + "   ·   " + item.Id + "   ·   " + BuildPackage.Visibility(item.Visibility), Ui.Accent));
                if (shelf.Updated.TryGetValue(item.Id, out date)) details.Children.Add(Ui.Label("Updated " + date.ToString("g"), Ui.Muted));
                if (shelf.Account == 0) details.Children.Add(Ui.Label("Saved for Steam " + item.Owner, Ui.Muted));
                var source = Ui.Label(path == null ? "No project linked" : (present ? "" : "Folder unavailable\n") + path);
                source.TextWrapping = TextWrapping.Wrap;
                source.Margin = new Thickness(6, 16, 6, 5);
                source.ToolTip = path;
                details.Children.Add(source);
                var actions = new WrapPanel();
                details.Children.Add(actions);
                actions.Children.Add(B("Update…", () => go(() => WorkshopItem(item, path, true)), "Review an update before upload", true));
                actions.Children.Add(B("Open project", () => go(() => WorkshopItem(item, path, false))));
                if (Doc.Map && item.Category == "Level")
                    actions.Children.Add(B("Link open map…", () => go(() => LinkLevel(Doc.Session, PublishedItems.Receipt(Doc.Project.Root), item.Id, false, item.Owner)), Doc.Project.Title));
                actions.Children.Add(B("Choose folder…", () => go(() => WorkshopItem(item, null, false, true))));
                if (present) actions.Children.Add(B("Open folder", () => Process.Start("explorer.exe", WorkerProcess.Quote(path))));
                string installed;
                if (shelf.Installed.TryGetValue(item.Id, out installed))
                    actions.Children.Add(B("Installed files", () => Process.Start("explorer.exe", WorkerProcess.Quote(installed)), installed));
                actions.Children.Add(B("Steam page", () => Process.Start(WorkshopURL(item.Id))));
                actions.Children.Add(B("Copy ID", () => Clipboard.SetText(item.Id.ToString())));
                var tags = Ui.Label(String.Join("  ·  ", item.Tags), Ui.Muted);
                tags.TextWrapping = TextWrapping.Wrap;
                tags.Margin = new Thickness(6, 14, 6, 6);
                details.Children.Add(tags);
                var description = Ui.Label(item.Description ?? "");
                description.TextWrapping = TextWrapping.Wrap;
                details.Children.Add(description);
            };
            Action filterItems = () =>
            {
                if (shelf == null) return;
                var before = selected();
                list.Items.Clear();
                string kind = (string)filter.SelectedItem ?? "All";
                foreach (var item in shelf.Filter(kind, find.Text))
                {
                    var row = Ui.Grid("* Auto", "Auto Auto");
                    Ui.Put(row, Ui.Label(item.Title, Ui.Text, 13, true), 0, 0, 2);
                    Ui.Put(row, Ui.Label(item.Category + "  ·  " + item.Id, Ui.Muted), 0, 1);
                    Ui.Put(row, Ui.Label(BuildPackage.Visibility(item.Visibility), Ui.Muted), 1, 1);
                    var entry = new ListBoxItem { Content = row, Tag = item, ToolTip = item.Title };
                    list.Items.Add(entry);
                    if (before != null && item.Id == before.Id) list.SelectedItem = entry;
                }
                if (list.SelectedIndex < 0 && list.Items.Count != 0) list.SelectedIndex = 0;
                if (list.Items.Count == 0)
                {
                    details.Children.Clear();
                    details.Children.Add(Ui.Label("No matching items", Ui.Muted));
                }
                note.Text = (shelf.Account == 0 ? "Saved list" : "Steam " + shelf.Account) +
                    "    ·    " + list.Items.Count + " of " + shelf.Entries.Count + (shelf.Warning == null ? "" : "\n" + shelf.Warning);
            };
            Func<bool,Task> load = async offline =>
            {
                top.IsEnabled = split.IsEnabled = false;
                note.Text = offline ? "Reading saved items…" : "Checking your published items on Steam…";
                try
                {
                    var roots = docs.Where(d => d.Map).Select(d => d.Project.Root).Concat(ProjectPaths(ContentHistory))
                        .Concat(History().Select(line => line.Split('\t')[0])).Distinct().ToArray();
                    var worker = offline ? "" : Bundle("WorldsmithExtension.Worker.exe");
                    var entries = await Task.Run(() => PublishedItems.Read(worker, offline, roots, token), token);
                    if (token.IsCancellationRequested) return;
                    shelf = entries;
                    filterItems();
                }
                catch (Exception e)
                {
                    if (token.IsCancellationRequested) return;
                    note.Text = e.GetBaseException().Message;
                    note.ToolTip = note.Text;
                    if (shelf != null) { shelf.Account = 0; shelf.Warning = note.Text; }
                }
                finally { top.IsEnabled = split.IsEnabled = true; }
            };
            Ui.Put(top, B("Refresh", async () => await load(false)), 3, 0);
            Ui.Put(top, B("Saved list", async () => await load(true), "Read this computer's Workshop library without contacting Steam"), 4, 0);
            Ui.Put(top, B("Publish new…", () => go(() => NewWorkshopItem((string)filter.SelectedItem))), 5, 0);
            find.TextChanged += (s,e) => filterItems();
            filter.SelectionChanged += (s,e) => filterItems();
            list.SelectionChanged += (s,e) => inspect();
            list.MouseDoubleClick += (s,e) =>
            {
                var item = selected();
                if (item != null) Try(() => go(() => WorkshopItem(item, shelf.Folder(item.Id), false)));
            };
            modal.Loaded += async (s,e) => { await load(false); if (modal.IsVisible) find.Focus(); };
            modal.Closed += (s,e) => cancellation.Cancel();
            try { modal.ShowDialog(); }
            finally { cancellation.Dispose(); }
        }

        static bool EditableLevel(string root)
        {
            return ContentTools.EditableMap(root) || File.Exists(Path.Combine(root, "project.toml"));
        }

        void NewWorkshopItem(string category)
        {
            if (category == "All" || category == null)
            {
                var values = Ui.Ask(this, "Publish new item", "Category", "Level|Skin|Set|Mod");
                if (values == null) return;
                category = values[0];
            }
            if (category == "Level" && Doc.Map && WorkshopIdentity.Linked(PublishedItems.Receipt(Doc.Project.Root)) == 0)
            {
                var which = Ui.Ask(this, "Publish new level", "Source", "Current map|Choose a project folder");
                if (which == null) return;
                if (which[0].StartsWith("Current"))
                {
                    ReviewDestination(PublishedItems.Receipt(Doc.Project.Root), 0);
                    return;
                }
            }
            var root = DirectoryPicker("Choose the " + category + " project or release folder");
            if (root == null) return;
            if (category == "Level" && EditableLevel(root))
            {
                Open(root, 1, true);
                ReviewDestination(PublishedItems.Receipt(Doc.Project.Root), 0);
            }
            else WorkshopPackage(root, category, null, false, true);
        }

        void WorkshopItem(WorkshopEntry item, string path, bool update, bool link = false)
        {
            if (!Directory.Exists(path)) path = DirectoryPicker("Select a " + item.Category + " project or release folder for " + item.Title);
            if (path == null) return;
            if (item.Category == "Level" && EditableLevel(path))
            {
                Open(path, 1, true);
                if (update || link)
                    LinkLevel(Doc.Session, PublishedItems.Receipt(Doc.Project.Root), item.Id, update, item.Owner);
            }
            else if (update || link) WorkshopPackage(path, item.Category, item, link, false);
            else ContentProject(path, item.Category);
        }

        bool ConfirmWorkshopLink(string root, string receipt, XElement target, ulong owner, string provider = null)
        {
            ulong id = (ulong)target.Attribute("id");
            WorkshopIdentity.Guard(receipt, id);
            if (!File.Exists(receipt) && MessageBox.Show(this, "Link this folder to " + BuildPackage.Description(target) +
                "?\n\n" + (provider ?? root) + "\n\nThis only saves the local link.", "Link Workshop item", MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
            PublishedItems.Link(root, receipt, target, owner, provider);
            return true;
        }
    }
}
