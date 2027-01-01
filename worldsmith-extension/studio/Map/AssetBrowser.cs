using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed class AssetUse
    {
        internal int Room;
        internal string Source, Key, Name;
        public override string ToString()
        {
            return (Room > 0 ? Room + "   " : "") + Name;
        }
    }

    internal sealed class AssetCatalog
    {
        internal readonly Dictionary<string, List<AssetUse>> Items = new Dictionary<string, List<AssetUse>>(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string, string> Texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        internal readonly HashSet<string> Favorites = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly string root, bookmarks;
        readonly int count;
        internal int Unreadable;
        static readonly Regex paths = new Regex(@"^(?:props/prop|props/hidden_walls/hidden_wall|screens/scrolling/scroll|screens/(?:background/bg|foreground/fg|midground/))(\d+)\.(?:png|xml)$", RegexOptions.IgnoreCase);
        internal AssetCatalog(Document doc, IEnumerable<Document> tabs)
        {
            root = doc.Project.Root;
            count = doc.Project.Count;
            using (var hash = SHA256.Create())
            {
                string key = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(root.ToUpperInvariant()))).Replace("-", "");
                bookmarks = Path.Combine(Storage.Home, "Assets", key + ".txt");
            }

            if (File.Exists(bookmarks))
                Favorites.UnionWith(File.ReadAllLines(bookmarks));
            foreach (var room in doc.Session.Loaded.OrderBy(d => d == doc))
            {
                foreach (var pair in room.Data.Texts)
                    if (pair.Key.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !pair.Key.StartsWith("@"))
                    {
                        Texts[pair.Key] = pair.Value;
                        Add(pair.Key);
                    }

                foreach (string file in room.Data.Files.Keys)
                    AddDraft(file);
            }

            foreach (var extra in tabs.Where(d => !d.Map))
                AddDraft(extra.SheetSource == null ? extra.Path : extra.SheetSource.Image);
        }

        void AddDraft(string file)
        {
            if (file != null && file.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                Add(Files.Relative(root, file).Replace('\\', '/'));
        }

        void Add(string name)
        {
            if (!Items.ContainsKey(name) && new[]
            {
                ".png",
                ".gif",
                ".wss",
                ".xml",
                ".wav",
                ".mp3"
            }.Contains(Path.GetExtension(name).ToLowerInvariant()))
                Items[name] = new List<AssetUse>();
        }

        internal void Star(string name)
        {
            if (!Favorites.Add(name))
                Favorites.Remove(name);
            Directory.CreateDirectory(Path.GetDirectoryName(bookmarks));
            File.WriteAllLines(bookmarks, Favorites.OrderBy(x => x));
        }

        internal IEnumerable<string> Filter(string query, bool starred)
        {
            var words = query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return Items.Keys.Where(p => (!starred || Favorites.Contains(p)) && words.All(w => p.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).OrderByDescending(Favorites.Contains).ThenBy(p => p, StringComparer.OrdinalIgnoreCase);
        }

        internal void Scan(CancellationToken token)
        {
            foreach (string path in Files.Sources(root))
            {
                token.ThrowIfCancellationRequested();
                Add(Files.Relative(root, path).Replace('\\', '/'));
            }

            var sources = new List<KeyValuePair<string, XElement>>();
            var assets = new Dictionary<string, string>();
            var transforms = new Dictionary<string, string>();
            foreach (var pair in Items)
            {
                token.ThrowIfCancellationRequested();
                string path = pair.Key;
                int room;
                if (int.TryParse(paths.Match(path).Groups[1].Value, out room) && room >= 1 && room <= count)
                    pair.Value.Add(new AssetUse { Room = room, Name = "Room artwork or source" });
                if (!path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                    continue;
                try
                {
                    string xml;
                    if (!Texts.TryGetValue(path, out xml))
                    {
                        string file = new MapProject
                        {
                            Root = root
                        }.FileAt(path);
                        if (new FileInfo(file).Length > 16 * 1024 * 1024)
                        {
                            Unreadable++;
                            continue;
                        }

                        xml = File.ReadAllText(file);
                    }

                    var source = MapProject.Parse(xml).Root;
                    sources.Add(new KeyValuePair<string, XElement>(path, source));
                    foreach (var e in source.Descendants("Asset").Where(e => e.Attribute("id") != null && e.Attribute("path") != null))
                        assets[(string)e.Attribute("id")] = (string)e.Attribute("path");
                    foreach (var e in source.Descendants("Component").Where(e => (string)e.Attribute("kind") == "transform" && e.Attribute("id") != null))
                        transforms[(string)e.Attribute("id")] = SceneObject.Field(e, "screen");
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is System.Xml.XmlException || ex is UnauthorizedAccessException))
                        throw;
                    Unreadable++;
                }
            }

            foreach (var pair in sources)
            {
                token.ThrowIfCancellationRequested();
                int nativeRoom;
                int.TryParse(paths.Match(pair.Key).Groups[1].Value, out nativeRoom);
                foreach (var e in pair.Value.DescendantsAndSelf())
                {
                    string file = (string)e.Attribute("path") ?? (string)e.Attribute("src");
                    string label = (string)e.Attribute("id") ?? e.Name.LocalName;
                    if (e.Name == "PropData" || e.Name == "Layer" && e.Element("texture") != null || e.Name == "RaymanData")
                    {
                        bool prop = e.Name == "PropData", scroll = e.Name == "Layer";
                        label = (string)e.Element(prop ? "type" : scroll ? "texture" : "texture_name");
                        file = (prop ? "props/textures/" : scroll ? "screens/scrolling/textures/" : "props/hidden_walls/textures/") + label + ".png";
                    }

                    if (e.Name == "Profile")
                        file = (string)e.Attribute("texture");
                    if (file == null)
                    {
                        string key = SceneObject.Field(e, "asset") ?? SceneObject.Field(e, "texture");
                        if (key == null || !assets.TryGetValue(key, out file))
                            continue;
                    }

                    List<AssetUse> uses;
                    if (string.IsNullOrEmpty(file) || !Items.TryGetValue(file.Replace('\\', '/'), out uses))
                        continue;
                    var group = e.AncestorsAndSelf().FirstOrDefault(n => n.Name == "Screen" || n.Name == "Screens");
                    string rooms = SceneObject.Field(e, "screen") ?? (group == null ? null : (string)group.Attribute("number") ?? (string)group.Attribute("numbers"));
                    if (rooms == null)
                        transforms.TryGetValue(SceneObject.Field(e, "transform") ?? "", out rooms);
                    var item = new CanvasObject
                    {
                        Source = pair.Key,
                        Element = e
                    };
                    foreach (var id in Rooms(rooms, nativeRoom))
                        uses.Add(new AssetUse { Room = id, Source = pair.Key, Key = item.Key, Name = label + "   " + pair.Key });
                }
            }
        }

        IEnumerable<int> Rooms(string value, int fallback)
        {
            bool any = false;
            foreach (var part in (value ?? "").Split(',', ';'))
            {
                int first, last;
                var parts = part.Split('-');
                if (!int.TryParse(parts[0], out first) || !int.TryParse(parts.Last(), out last))
                    continue;
                for (int n = Math.Max(first, 1); n <= Math.Min(last, count); n++)
                {
                    any = true;
                    yield return n;
                }
            }

            if (!any)
                yield return fallback <= count ? fallback : 0;
        }
    }

    internal sealed partial class Shell
    {
        void BrowseAssets() { BrowseAssets(""); }

        async void BrowseAssets(string query)
        {
            var owner = Doc;
            var map = Doc.Project;
            var catalog = new AssetCatalog(owner, docs);
            var view = Ui.Grid("4* 3* 3*", "34 *");
            var filterBox = Ui.Entry(query);
            filterBox.ToolTip = "Search filenames and folders";
            Ui.Put(view, filterBox, 0, 0);
            var bar = Ui.Row();
            Ui.Put(view, bar, 1, 0);
            var preview = new Border
            {
                Background = Ui.Brush(Ui.Dark),
                ClipToBounds = true
            };
            Ui.Put(view, preview, 1, 1);
            var files = new ListBox
            {
                Background = Ui.Brush(Ui.Dark),
                Foreground = Ui.Brush(Ui.Text)
            };
            var usages = new ListBox
            {
                Background = Ui.Brush(Ui.Dark),
                Foreground = Ui.Brush(Ui.Text)
            };
            var heading = Ui.Label("Used by", Ui.Muted);
            Ui.Put(view, files, 0, 1);
            Ui.Put(view, heading, 2, 0);
            Ui.Put(view, usages, 2, 1);
            var cancel = new CancellationTokenSource();
            var token = cancel.Token;
            view.Unloaded += (s, e) => cancel.Cancel();
            Dock("Project files", view, 324);
            filterBox.Focus();
            try
            {
                await Task.Run(() => catalog.Scan(token), token);
                if (token.IsCancellationRequested || Doc.Session != owner.Session)
                    return;
                var textures = new PreviewTextures();
                var only = new CheckBox
                {
                    Content = "Favorites",
                    Foreground = Ui.Brush(Ui.Text),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Action refresh = () =>
                {
                    string prior = files.SelectedItem as string;
                    files.ItemsSource = catalog.Filter(filterBox.Text, only.IsChecked == true).ToArray();
                    if (prior != null && files.Items.Contains(prior))
                        files.SelectedItem = prior;
                    else if (files.Items.Count != 0)
                        files.SelectedIndex = 0;
                };
                Action open = () =>
                {
                    var name = files.SelectedItem as string;
                    if (name == null || Doc.Session != owner.Session)
                        return;
                    string path = map.FileAt(name);
                    string ext = Path.GetExtension(name).ToLowerInvariant();
                    if (ext == ".xml")
                        OpenXml(name);
                    else if (ext == ".wav" || ext == ".mp3")
                        AudioPane();
                    else
                    {
                        var tab = docs.FirstOrDefault(d => !d.Map && string.Equals(d.SheetSource == null ? d.Path : d.SheetSource.Image, path, StringComparison.OrdinalIgnoreCase));
                        var data = PreviewTextures.Staged(owner, path);
                        CloseDock();
                        if (tab != null)
                            Switch(tab);
                        else if (data != null)
                            Add(new Document(PreviewTextures.Open(data), null) { Title = name, SheetSource = new NativeObject { Name = Path.GetFileNameWithoutExtension(path), Image = path } });
                        else
                            Open(path, 1);
                    }
                };
                bar.Children.Add(B("Open", open));
                var star = B("☆", () =>
                {
                    string name = files.SelectedItem as string;
                    if (name == null)
                        return;
                    catalog.Star(name);
                    refresh();
                }, "Toggle favorite");
                bar.Children.Add(star);
                bar.Children.Add(only);
                bar.Children.Add(B("↻", BrowseAssets, "Refresh project files"));
                only.Click += (s, e) => refresh();
                filterBox.TextChanged += (s, e) => refresh();
                files.MouseDoubleClick += (s, e) => Try(open);
                view.PreviewKeyDown += (s, e) =>
                {
                    if (e.Key == Key.Enter && (filterBox.IsKeyboardFocused || files.IsKeyboardFocusWithin))
                    {
                        e.Handled = true;
                        Try(open);
                    }
                };
                Action visit = () =>
                {
                    var use = usages.SelectedItem as AssetUse;
                    if (use == null || Doc.Session != owner.Session)
                        return;
                    CloseDock();
                    if (use.Room != 0)
                        Screen(use.Room);
                    if (use.Source == null)
                        return;
                    var item = View.Objects.FirstOrDefault(o => o.Key == use.Key);
                    if (item == null)
                        OpenXml(use.Source);
                    else
                    {
                        Mode("Scene");
                        View.Select(item, false);
                        View.Focus();
                    }
                };
                usages.MouseDoubleClick += (s, e) => Try(visit);
                usages.PreviewKeyDown += (s, e) =>
                {
                    if (e.Key == Key.Enter)
                    {
                        e.Handled = true;
                        Try(visit);
                    }
                };
                usages.ToolTip = "Double-click or press Enter to visit";
                files.SelectionChanged += async (s, e) =>
                {
                    monitor.Close();
                    string name = files.SelectedItem as string;
                    preview.Child = null;
                    usages.ItemsSource = null;
                    if (name == null)
                        return;
                    star.Content = catalog.Favorites.Contains(name) ? "★" : "☆";
                    usages.ItemsSource = catalog.Items[name];
                    heading.Text = "Used by   " + usages.Items.Count;
                    await Task.Delay(90);
                    if (token.IsCancellationRequested || files.SelectedItem as string != name)
                        return;
                    try
                    {
                        string path = map.FileAt(name);
                        string ext = Path.GetExtension(path).ToLowerInvariant();
                        if (ext == ".xml")
                        {
                            string xml;
                            if (!catalog.Texts.TryGetValue(name, out xml))
                                using (var reader = File.OpenText(path))
                                {
                                    var chars = new char[16384];
                                    xml = new string (chars, 0, reader.ReadBlock(chars, 0, chars.Length));
                                }

                            var box = Ui.Entry(xml.Substring(0, Math.Min(xml.Length, 16384)));
                            box.IsReadOnly = box.AcceptsReturn = true;
                            box.VerticalScrollBarVisibility = box.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
                            preview.Child = box;
                        }
                        else if (ext == ".wav" || ext == ".mp3")
                        {
                            var row = Ui.Row();
                            var volume = new Slider
                            {
                                Minimum = 0,
                                Maximum = 1,
                                Value = 0,
                                Width = 84,
                                ToolTip = "Preview volume"
                            };
                            row.Children.Add(volume);
                            volume.ValueChanged += (a, b) => monitor.Volume = volume.Value;
                            row.Children.Add(B("Play", () =>
                            {
                                monitor.Open(new Uri(path));
                                monitor.IsMuted = false;
                                monitor.Volume = volume.Value;
                                monitor.Play();
                            }));
                            row.Children.Add(B("Stop", monitor.Close));
                            preview.Child = row;
                        }
                        else
                        {
                            var image = new Image
                            {
                                Source = textures.Sheet(owner, path, 0xffffff, Asset),
                                Stretch = Stretch.Uniform
                            };
                            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
                            preview.Child = image;
                        }
                    }
                    catch (Exception ex)
                    {
                        preview.Child = Ui.Label(ex.Message, Ui.Muted);
                    }
                };
                refresh();
                if (catalog.Unreadable > 0)
                    status.Text = catalog.Unreadable + " XML files skipped while finding references.";
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception error)
            {
                Error(error);
            }
        }
    }
}
