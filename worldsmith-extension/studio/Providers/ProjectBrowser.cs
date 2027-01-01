using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;
using Microsoft.Win32;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        Button projectButton;

        void NewContentProject(string kind)
        {
            if (kind == null)
            {
                string choice = Pick("Create project", new[] { "Map", "Skin", "Set", "Tileset", "Mod" });
                if (choice == null) return;
                if (choice == "Map") { CreateMap(); return; }
                kind = choice;
            }
            var args = kind == "Mod" ? Ui.Ask(this, "New mod", "C# project", "MyMod", "Author ID", "Author") : new[] {"", ""};
            if (args == null) return;
            string folder = DirectoryPicker("Choose an empty folder for the new " + kind.ToLowerInvariant());
            if (folder == null) return;
            ContentTools.Create(folder, kind, args[0].Trim(), args[1].Trim());
            ContentProject(folder, kind);
        }

        string ContentHistory { get { return Path.Combine(Storage.Home, "projects.txt"); } }
        string StarredProjects { get { return Path.Combine(Storage.Home, "pinned-projects.txt"); } }

        static string[] ProjectPaths(string file)
        {
            return File.Exists(file) ? File.ReadAllLines(file).Where(s => !String.IsNullOrWhiteSpace(s)).ToArray() : new string[0];
        }

        void ProjectBrowser()
        {
            var pane = Ui.Grid("*", "Auto 36 * Auto");
            var actions = Ui.Put(pane, new WrapPanel(), 0, 0);
            actions.Children.Add(B("New…", () => NewContentProject(null), "Map, skin, set, tileset or mod", true));
            actions.Children.Add(B("Open…", OpenOtherProject));
            actions.Children.Add(B("My items", WorkshopLibrary));
            var search = Ui.Put(pane, Ui.Entry(""), 0, 1);
            search.ToolTip = "Search project names and paths";
            var list = Ui.Put(pane, new ListBox { Background = Ui.Brush(Ui.Dark), Foreground = Ui.Brush(Ui.Text),
                BorderThickness = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch }, 0, 2);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            var older = new List<string>();
            string host = ContentTools.Host();
            if (host != null)
            foreach (string file in new[] { "favorites.xml", "recents.xml" })
            {
                string path = Path.Combine(host, "Data", file);
                if (!File.Exists(path)) continue;
                try { older.AddRange(Files.Xml(path).Descendants("Project").Select(p => (string)p.Element("Directory")).Where(p => p != null)); }
                catch (Exception ex) { status.Text = "Couldn't read " + file + " · " + ex.Message; }
            }
            var pins = ProjectPaths(StarredProjects).ToList();
            var bar = Ui.Put(pane, new WrapPanel(), 0, 3);
            Func<string> selected = () => list.SelectedItem == null ? null : (string)((ListBoxItem)list.SelectedItem).Tag;
            Action open = () => { string path = selected(); if (path != null) { HideInspector(); Resume(path); } };
            var pin = B("Pin", () => { });
            Action render = () =>
            {
                string previous = selected();
                list.Items.Clear();
                foreach (string root in pins.Concat(ProjectPaths(ContentHistory)).Concat(History().Select(row => row.Split('\t')[0]))
                    .Concat(older).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (root.IndexOf(search.Text.Trim(), StringComparison.OrdinalIgnoreCase) < 0 ||
                        !Directory.Exists(root) && !(File.Exists(root) && Path.GetFileName(root) == "project.toml")) continue;
                    bool favorite = pins.Contains(root, StringComparer.OrdinalIgnoreCase);
                    var item = new StackPanel { Margin = new Thickness(1,5,1,5) };
                    item.Children.Add(Ui.Label((favorite ? "★   " : "") + Path.GetFileName(root.TrimEnd('\\')), favorite ? Ui.Accent : Ui.Text, 13, true));
                    item.Children.Add(Ui.Label(root, Ui.Muted, 11));
                    var row = new ListBoxItem { Content = item, Tag = root, ToolTip = root };
                    list.Items.Add(row);
                    if (root == previous) list.SelectedItem = row;
                }
                if (list.SelectedIndex < 0 && list.Items.Count != 0) list.SelectedIndex = 0;
            };
            pin.Click += (s,e) => Try(() =>
            {
                string path = selected();
                if (path == null) return;
                if (pins.RemoveAll(x => String.Equals(x, path, StringComparison.OrdinalIgnoreCase)) == 0) pins.Insert(0,path);
                Files.Text(StarredProjects, String.Join(Environment.NewLine, pins.Take(256)));
                render();
            });
            bar.Children.Add(B("Open", open, "", true));
            bar.Children.Add(pin);
            bar.Children.Add(B("Settings", StudioSettings));
            search.TextChanged += (s,e) => render();
            list.SelectionChanged += (s,e) => pin.Content = pins.Contains(selected(), StringComparer.OrdinalIgnoreCase) ? "Unpin" : "Pin";
            list.MouseDoubleClick += (s,e) => Try(open);
            search.KeyDown += (s,e) => { if (e.Key == Key.Enter) Try(open); };
            render();
            ShowInspector("Projects", pane);
            search.Focus();
        }

        void StudioSettings()
        {
            var panel = new StackPanel();
            Section(panel,"INSTALLATIONS");
            Action<string,string,string,string> choose = (label, current, expected, config) =>
            {
                panel.Children.Add(Ui.Label(label, Ui.Muted));
                var path = Ui.Entry(current ?? "");
                path.IsReadOnly = true;
                path.ToolTip = current;
                panel.Children.Add(path);
                panel.Children.Add(B("Locate " + expected + "…", () =>
                {
                    var dialog = new OpenFileDialog { Filter = expected + "|" + expected, CheckFileExists = true };
                    if (dialog.ShowDialog(this) != true) return;
                    if (!Path.GetFileName(dialog.FileName).Equals(expected, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Choose " + expected);
                    Files.RequirePhysicalPath(dialog.FileName);
                    string folder = Path.GetDirectoryName(dialog.FileName);
                    Files.Text(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, config), folder);
                    path.Text = folder;
                    path.ToolTip = folder;
                }));
            };
            string game = PreparedMap.Game(AppDomain.CurrentDomain.BaseDirectory);
            choose("Jump King", game == null ? null : Path.GetDirectoryName(game), "JumpKing.exe", "game-path.txt");
            choose("Compiler and templates", ContentTools.Host(), "JKWorldsmith.exe", "worldsmith-path.txt");
            Section(panel, "EDITOR");
            panel.Children.Add(B("Build storage", CacheDialog));
            panel.Children.Add(B("Keyboard shortcuts", Shortcuts));
            panel.Children.Add(B("Reset layout", () => Run("Reset layout")));
            ShowInspector("Studio settings", Ui.Scroll(panel));
        }

        void ProjectWorkspace()
        {
            if (Doc.Map) { MapTools(); return; }
            if (Doc.PackageFolder == null) { ProjectBrowser(); return; }
            ContentProject(Doc.PackageFolder, Doc.PackageKind);
        }

        void ContentProject(string root, string category)
        {
            root = Path.GetFullPath(root).TrimEnd('\\','/');
            Files.RequirePhysicalPath(root);
            if (ContentTools.Category(root) != category) throw new IOException("Choose a valid " + category + " folder.");
            var history = ProjectPaths(ContentHistory);
            if (history.FirstOrDefault() != root) Files.Text(ContentHistory, String.Join(Environment.NewLine, new[] { root }.Concat(history)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(48)));
            if (category == "Tileset" && File.Exists(Path.Combine(root, "tileset.png"))) { TilesetManager(root); return; }
            if (category == "Level" && ContentTools.EditableMap(root)) { Resume(root); return; }
            if (Doc.PackageFolder != root)
            {
                var existing = docs.FirstOrDefault(d => String.Equals(d.PackageFolder, root, StringComparison.OrdinalIgnoreCase));
                if (existing != null) Switch(existing);
                else
                {
                    // select a project tab before enabling F5. a previously open map mustn't own the test
                    var png = Directory.EnumerateFiles(root, "*.png").OrderBy(p => Path.GetFileName(p) == "base.png" ? 0 : 1)
                        .FirstOrDefault(p => !Path.GetFileName(p).Contains("preview"));
                    if (png != null && (category == "Skin" || category == "Set")) Open(png,1);
                    else Add(new Document(new Drawing(64,64), null) { Title = Path.GetFileName(root) });
                    Doc.PackageFolder = root;
                    Doc.PackageKind = category;
                    Update();
                }
            }
            var pane = Ui.Grid("*", "Auto Auto Auto 36 * Auto");
            var caption = Ui.Put(pane, Ui.Label(Path.GetFileName(root), Ui.Text, 14, true), 0, 0);
            caption.ToolTip = root;
            var actions = Ui.Put(pane, new WrapPanel(), 0, 1);
            actions.Children.Add(B("Test", () => ContentBuild(root, category, "test"), "Test in Jump King", true));
            actions.Children.Add(B("Build…", () => ContentBuild(root, category, "export")));
            if (category != "Tileset") actions.Children.Add(B("Workshop…", () =>
            {
                RequireSavedContent(root);
                WorkshopPackage(root, category);
            }));
            var edit = Ui.Put(pane, new WrapPanel(), 0, 2);
            string settings = ContentTools.Settings(category);
            if (settings != null && File.Exists(Path.Combine(root, settings)))
                edit.Children.Add(B("Settings", () => EditContentFile(Path.Combine(root,settings))));
            if (category != "Mod")
                edit.Children.Add(B("Recover copy…", () => ContentBuild(root, category, "recover"), "Extract supported PNG and WAV assets into a new folder"));
            edit.Children.Add(B("Import…", () => ImportContentFile(root, category)));
            var query = Ui.Put(pane, Ui.Entry(""), 0, 3);
            query.ToolTip = "Filter files";
            var list = Ui.Put(pane, new ListBox { Background = Ui.Brush(Ui.Dark), Foreground = Ui.Brush(Ui.Text), BorderThickness = new Thickness(0) }, 0, 4);
            var items = Files.Sources(root).Select(p => Files.Relative(root,p)).OrderBy(p => p).ToArray();
            Action filter = () =>
            {
                list.ItemsSource = items.Where(s => s.IndexOf(query.Text, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
                if (list.Items.Count > 0) list.SelectedIndex = 0;
            };
            filter();
            query.TextChanged += (s,e) => filter();
            Action open = () =>
            {
                var file = list.SelectedItem as string;
                if (file == null) return;
                string path = BuildInputs.Inside(root, file);
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (new[] {".png",".gif",".bmp",".ase",".aseprite",".wss"}.Contains(ext))
                {
                    Open(path,1);
                    Doc.PackageFolder = root;
                    Doc.PackageKind = category;
                    Update();
                    ContentProject(root,category);
                    return;
                }
                if (new[] {".xml",".cs",".csproj",".json",".txt",".md",".config",".ini",".toml"}.Contains(ext))
                { EditContentFile(path); return; }
                status.Text = ext == ".xnb" ? "Choose Recover copy to edit a compiled asset." : "This binary belongs to the build.";
            };
            list.MouseDoubleClick += (s,e) => Try(open);
            list.KeyDown += (s,e) => { if (e.Key == Key.Enter) Try(open); };
            var bottom = Ui.Put(pane, new WrapPanel(), 0, 5);
            bottom.Children.Add(B("Edit", open));
            bottom.Children.Add(B("Refresh", () => ContentProject(root,category)));
            bottom.Children.Add(B("Projects", Home));
            ShowInspector(category, pane);
        }
    }
}
