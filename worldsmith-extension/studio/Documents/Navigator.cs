using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        sealed class RoomRow
        {
            public int Number;
            public string Name, Key = "";
            public bool Favorite, ArtOnly;
            public override string ToString()
            {
                return (Favorite ? "★  " : "") + Number.ToString("00") + (ArtOnly ? "   Art only   " : "    ") + Name;
            }
        }

        readonly StackPanel currentArea = new StackPanel();
        readonly ListBox navigator = new ListBox();
        readonly TextBox filter = Ui.Entry("");
        readonly TextBlock location = Ui.Label("", Ui.Muted, 11, true);
        readonly Grid browser = Ui.Grid("* 5", "30 33 * 32 32 Auto");
        Button extendLayout;
        string areaListing, languageListing;
        RoomRow[] entries;
        ProjectSession listing;
        bool routing, starred;
        Point dragStart;
        int previousRoom;
        double navWidth = 184;
        readonly Dictionary<string, Action> brushes = new Dictionary<string, Action>();
        void SetupNavigator()
        {
            browser.Background = Ui.Brush("#1F2228");
            var header = Ui.Grid("* 27 27 27", "*");
            Ui.Put(browser, header, 0, 0);
            Ui.Put(header, location, 0, 0);
            Ui.Put(header, B("‹", () => Back(-1), "Back   Alt+Left"), 1, 0);
            Ui.Put(header, B("›", () => Back(1), "Forward   Alt+Right"), 2, 0);
            Ui.Put(header, B("★", Favorite, "Bookmark this screen   Ctrl+Shift+D"), 3, 0);
            var find = Ui.Grid("* 30", "*");
            Ui.Put(browser, find, 0, 1);
            filter.ToolTip = "Screen number or area    Ctrl+L";
            Ui.Put(find, filter, 0, 0);
            var prompt = Ui.Label("Find screen", Ui.Muted);
            prompt.IsHitTestVisible = false;
            Ui.Put(find, prompt, 0, 0);
            filter.TextChanged += (s, e) => prompt.Visibility = filter.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            filter.TextChanged += (s, e) =>
            {
                if (!routing)
                    Filter();
            };
            filter.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    filter.Clear();
                    View.Focus();
                    e.Handled = true;
                }

                if (e.Key == Key.Enter || e.Key == Key.Down)
                {
                    int n;
                    int.TryParse(filter.Text, out n);
                    var row = navigator.Items.Cast<RoomRow>().FirstOrDefault(q => q.Number == n) ?? navigator.Items.Cast<RoomRow>().FirstOrDefault();
                    if (row != null)
                        Try(() =>
                        {
                            filter.Clear();
                            Navigate(row.Number);
                            View.Focus();
                        });
                    e.Handled = true;
                }
            };
            var stars = B("☆", () =>
            {
            }, "Show bookmarks");
            stars.Click += (s, e) =>
            {
                starred = !starred;
                stars.Content = starred ? "★" : "☆";
                Filter();
            };
            Ui.Put(find, stars, 1, 0);
            navigator.Background = Brushes.Transparent;
            navigator.BorderThickness = new Thickness(0);
            navigator.Foreground = Ui.Brush(Ui.Text);
            navigator.Padding = new Thickness(0, 3, 0, 3);
            navigator.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
            navigator.SetValue(ScrollViewer.CanContentScrollProperty, true);
            VirtualizingPanel.SetIsVirtualizing(navigator, true);
            VirtualizingPanel.SetVirtualizationMode(navigator, VirtualizationMode.Recycling);
            var style = new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(System.Windows.Controls.Control.HeightProperty, 28.0));
            style.Setters.Add(new Setter(System.Windows.Controls.Control.PaddingProperty, new Thickness(9, 0, 2, 0)));
            style.Setters.Add(new Setter(System.Windows.Controls.Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            style.Setters.Add(new Setter(System.Windows.Controls.Control.ForegroundProperty, Ui.Brush(Ui.Text)));
            var root = new FrameworkElementFactory(typeof(Border));
            root.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            var label = new FrameworkElementFactory(typeof(TextBlock));
            label.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("."));
            label.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            label.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 0, 2, 0));
            label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            root.AppendChild(label);
            style.Setters.Add(new Setter(System.Windows.Controls.Control.TemplateProperty, new ControlTemplate(typeof(ListBoxItem)) { VisualTree = root }));
            style.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, Brushes.Transparent));
            var hover = new Trigger
            {
                Property = UIElement.IsMouseOverProperty,
                Value = true
            };
            hover.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, Ui.Brush(Ui.Line)));
            style.Triggers.Add(hover);
            var active = new Trigger
            {
                Property = ListBoxItem.IsSelectedProperty,
                Value = true
            };
            active.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, Ui.Brush(Ui.Active)));
            active.Setters.Add(new Setter(System.Windows.Controls.Control.ForegroundProperty, Ui.Brush(Ui.Accent)));
            style.Triggers.Add(active);
            navigator.ItemContainerStyle = style;
            var rooms = Ui.Grid("*","Auto *");
            Ui.Put(rooms,currentArea,0,0);
            Ui.Put(rooms,navigator,0,1);
            Ui.Put(browser,rooms,0,2);
            navigator.Loaded += (s, e) =>
            {
                if (Doc.Map && navigator.SelectedItem != null)
                    navigator.ScrollIntoView(navigator.SelectedItem);
            };
            navigator.SelectionChanged += (s, e) =>
            {
                var row = navigator.SelectedItem as RoomRow;
                if (row != null && !routing && Doc.Map && !View.Busy)
                    Try(() => Navigate(row.Number));
            };
            // dragging a room into the canvas shouldn't navigate first
            RoomRow candidate = null;
            navigator.PreviewMouseLeftButtonDown += (s, e) =>
            {
                var item = ItemsControl.ContainerFromElement(navigator, e.OriginalSource as DependencyObject) as ListBoxItem;
                candidate = item == null ? null : item.Content as RoomRow;
                if (candidate == null)
                    return;
                if (e.ClickCount == 2)
                {
                    int room = candidate.Number;
                    candidate = null;
                    e.Handled = true;
                    Try(() => RenameArea(room));
                    return;
                }
                dragStart = e.GetPosition(navigator);
                e.Handled = true;
                navigator.Focus();
            };
            navigator.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if (candidate == null)
                    return;
                var row = candidate;
                candidate = null;
                Try(() => Navigate(row.Number));
                e.Handled = true;
            };
            navigator.PreviewMouseMove += (s, e) =>
            {
                if (candidate == null || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(navigator) - dragStart).Length < 6)
                    return;
                var row = candidate;
                candidate = null;
                DragDrop.DoDragDrop(navigator, new DataObject("Studio.Screen", row.Number), DragDropEffects.Link);
            };
            View.AllowDrop = true;
            View.DragOver += (s, e) =>
            {
                if (e.Data.GetDataPresent("Studio.Screen"))
                {
                    e.Effects = DragDropEffects.Link;
                    e.Handled = true;
                }
            };
            View.Drop += (s, e) =>
            {
                if (!e.Data.GetDataPresent("Studio.Screen"))
                    return;
                Point p = e.GetPosition(View);
                bool vertical = Math.Abs(p.Y / View.ActualHeight - .5) > Math.Abs(p.X / View.ActualWidth - .5);
                Try(() => Compare((int)e.Data.GetData("Studio.Screen"), vertical));
                e.Handled = true;
            };
            var kinds = new UniformGrid
            {
                Columns = 3
            };
            Ui.Put(browser, kinds, 0, 3);
            kinds.Children.Add(B("Room", () => LayoutView("Single"), "One screen"));
            kinds.Children.Add(B("Tower", () => LayoutView("Tower"), "Continuous stack"));
            kinds.Children.Add(B("World", () => LayoutView("World"), "Authored layout"));
            var pair = new UniformGrid
            {
                Columns = 3
            };
            Ui.Put(browser, pair, 0, 4);
            var across = B("", () => Compare(0, false), "Side by side");
            across.Content = Ui.Icon("M1,3 H8 V17 H1 Z M12,3 H19 V17 H12 Z");
            var stack = B("", () => Compare(0, true), "Above and below");
            stack.Content = Ui.Icon("M3,1 H17 V8 H3 Z M3,12 H17 V19 H3 Z");
            pair.Children.Add(across);
            pair.Children.Add(stack);
            pair.Children.Add(B("Atlas", World, "Overview"));
            var grip = new Border
            {
                Background = Ui.Brush(Ui.Dark),
                Cursor = Cursors.SizeWE
            };
            Point start = new Point();
            grip.MouseLeftButtonDown += (s, e) =>
            {
                start = e.GetPosition(work);
                grip.CaptureMouse();
            };
            grip.MouseMove += (s, e) =>
            {
                if (!grip.IsMouseCaptured)
                    return;
                var p = e.GetPosition(work);
                navWidth = Math.Min(400, Math.Max(148, navWidth + p.X - start.X));
                start = p;
                ArrangePanels();
            };
            grip.MouseLeftButtonUp += (s, e) => grip.ReleaseMouseCapture();
            Ui.Put(browser, grip, 1, 0);
            Grid.SetRowSpan(grip, 6);
            extendLayout = B("", MapLayoutTools);
            extendLayout.Visibility = Visibility.Collapsed;
            Ui.Put(browser, extendLayout, 0, 5);
        }

        void Favorite()
        {
            RequireMap();
            var set = Doc.Session.Favorites;
            int id = Doc.Project.Screen;
            if (!set.Add(id))
                set.Remove(id);
            entries[id - 1].Favorite = set.Contains(id);
            Filter();
        }

        void Back(int by)
        {
            RequireMap();
            var session = Doc.Session;
            int pos = session.At + by;
            if (pos < 0 || pos >= session.Trail.Count)
                return;
            session.At = pos;
            Screen(session.Trail[pos]);
        }

        void Filter()
        {
            if (entries == null)
                return;
            string term = filter.Text.Trim();
            routing = true;
            navigator.ItemsSource = entries.Where(r => (!starred || r.Favorite) && (r.Number.ToString().StartsWith(term) || r.Key.IndexOf(term,StringComparison.OrdinalIgnoreCase) >= 0 || r.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
            if (Doc.Map)
                navigator.SelectedItem = entries[Doc.Project.Screen - 1];
            routing = false;
        }

        void ProjectPanel()
        {
            if (!Doc.Map)
                return;
            int here = Doc.Project.Screen;
            string xml;
            D.Texts.TryGetValue("gui/location_settings.xml", out xml);
            if (Doc.Session != listing || areaListing != xml || languageListing != (D.Texts.ContainsKey(GameText.FileName) ? D.Texts[GameText.FileName] : null))
            {
                bool changedProject = Doc.Session != listing;
                listing = Doc.Session;
                areaListing = xml;
                languageListing = D.Texts.ContainsKey(GameText.FileName) ? D.Texts[GameText.FileName] : null;
                var language = GameText.Dictionary(Doc);
                entries = Enumerable.Range(1, Doc.Project.Count).Select(n => new RoomRow { Number = n, Name = "",
                    Favorite = listing.Favorites.Contains(n), ArtOnly = Doc.Project.ExtraArtwork && n > Doc.Project.Layout.Screens }).ToArray();
                if (!String.IsNullOrEmpty(xml))
                    foreach (var locationInfo in MapProject.Parse(xml).Descendants("Location"))
                    {
                        int from, to;
                        if (!int.TryParse((string)locationInfo.Element("start"), out from) || !int.TryParse((string)locationInfo.Element("end"), out to))
                            continue;
                        string name = (string)locationInfo.Element("name") ?? "";
                        string displayName = GameText.Resolve(name,language,listing.PreviewLocale);
                        for (int n = Math.Max(from, 1); n <= Math.Min(to, entries.Length); n++)
                            {
                                var row=entries[n-1];
                                row.Key+=(row.Key.Length==0?"":" / ")+name;
                                row.Name+=(row.Name.Length==0?"":" / ")+displayName;
                            }
                    }

                extendLayout.Visibility = Doc.Project.ExtraArtwork ? Visibility.Visible : Visibility.Collapsed;
                if (Doc.Project.ExtraArtwork)
                {
                    extendLayout.Content = "Collision 1–" + Doc.Project.Layout.Screens + "   ·   Extend…";
                    extendLayout.ToolTip = Doc.Project.LayoutWarning;
                }
                if (changedProject) filter.Clear();
                previousRoom = 0;
                Filter();
            }

            location.Text = here + " / " + entries.Length;
            if (previousRoom == here)
                return;
            previousRoom = here;
            AreaHeader(here);
            routing = true;
            navigator.SelectedItem = entries[here - 1];
            if (navigator.SelectedItem != null)
            {
                navigator.UpdateLayout();
                navigator.ScrollIntoView(navigator.SelectedItem);
                var center = FindScroll(navigator);
                int position = navigator.SelectedIndex;
                if (center != null && (position < center.VerticalOffset || position + 1 > center.VerticalOffset + center.ViewportHeight))
                    center.ScrollToVerticalOffset(Math.Max(0, position - Math.Floor(center.ViewportHeight / 2)));
            }

            routing = false;
        }

        static ScrollViewer FindScroll(DependencyObject node)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); ++i)
            {
                var child = VisualTreeHelper.GetChild(node, i);
                var scroll = child as ScrollViewer ?? FindScroll(child);
                if (scroll != null)
                    return scroll;
            }

            return null;
        }

        void LayoutView(string name)
        {
            RequireMap();
            bool split = View.LayoutMode == "Compare" || View.LayoutMode == "Vertical";
            View.LayoutMode = Doc.Session.LayoutMode = name;
            if (split && name != "Compare" && name != "Vertical")
                View.Fit();
            View.Refresh();
            Options();
        }

        void Compare(int id, bool vertical)
        {
            RequireMap();
            if (id == 0)
            {
                var a = Ui.Ask(this, "Compare screens", "Pin screen", Math.Min(Doc.Project.Count, Doc.Project.Screen + 1).ToString());
                if (a == null)
                    return;
                id = Ui.Int(a[0], 1, Doc.Project.Count);
            }

            View.CompareRoom = Doc.Session.Compare = id;
            LayoutView(vertical ? "Vertical" : "Compare");
            View.Fit();
        }

        void SaveBrush()
        {
            if (Doc == null || mode == "Scene")
                return;
            int color = Paint.Color, second = Paint.Secondary, size = Paint.Size, opacity = Paint.Opacity, swatch = Paint.Swatch, spacing = D.Grid;
            string tool = Paint.Tool;
            bool snap = View.Snap, grid = View.Grid, round = Paint.Round, soft = Paint.Soft, perfect = Paint.Perfect;
            brushes[mode] = () =>
            {
                Paint.Color = color;
                Paint.Secondary = second;
                Paint.Size = size;
                Paint.Opacity = opacity;
                Paint.Swatch = swatch;
                Paint.Tool = tool;
                View.Snap = snap;
                View.Grid = grid;
                D.Grid = spacing;
                Paint.Round = round;
                Paint.Soft = soft;
                Paint.Perfect = perfect;
            };
        }

        void RestoreBrush(string target)
        {
            Action restore;
            if (brushes.TryGetValue(target, out restore))
                restore();
            else if (target == "Terrain")
            {
                Paint.Color = unchecked((int)0xff000000);
                Paint.Size = 1;
                Paint.Tool = "Pencil";
                Paint.Swatch = -1;
                Paint.Soft = false;
                Paint.Opacity = 255;
            }
        }

        void Mode(string next)
        {
            EndJump();
            RequireMap();
            if (next != mode)
                SaveBrush();
            if (next == "Terrain")
            {
                int index = D.Layers.FindIndex(p => p.Role == "Collision");
                if (index < 0 && Doc.Project.ExtraArtwork)
                    throw new InvalidOperationException(Doc.Project.LayoutWarning);
                if (index < 0)
                    throw new InvalidOperationException("No collision in this room.");
                if (D.Layer.Role != "Collision")
                    Doc.LastArt = D.Layer.Name;
                D.Current = index;
                if (View.CollisionMode == "Off")
                    SetOverlay("Overlay");
                Viewport.Align(Doc.Selection, Doc.Project.Step);
            }
            else if (D.Layer.Role == "Collision")
            {
                int art = D.Layers.FindIndex(l => l.Name == Doc.LastArt && l.Role != "Collision");
                D.Current = art < 0 ? Math.Max(0, D.Layers.FindLastIndex(l => l.Role == "Midground")) : art;
            }

            if (next != mode)
                RestoreBrush(next);
            Doc.Target = mode = next;
            View.Placement = next == "Scene" ? "Inspect" : "";
            Update();
            right.ScrollToTop();
            View.Focus();
        }

        int navigation;
        async void Navigate(int number)
        {
            var owner = Doc;
            int request = ++navigation;
            Func<bool> current = () => navigation == request && Doc == owner;
            try
            {
                if (await owner.Session.ReadRoom(number, current) != null && current() && !View.Busy)
                    Screen(number);
                else if (current())
                    ResetNavigator();
            }
            catch (Exception error)
            {
                if (!current())
                    return;
                ResetNavigator();
                Error(error);
            }
        }

        void ResetNavigator()
        {
            previousRoom = 0;
            ProjectPanel();
        }

        void Screen(int number)
        {
            ++navigation;
            RequireMap();
            if (number < 1 || number > Doc.Project.Count || number == Doc.Project.Screen)
                return;
            if (followPlayer && LiveLink.Matches(Doc) && LiveLink.PoseFresh && number != LiveLink.Screen)
                followPlayer = false;
            var session = Doc.Session;
            var target = session.Room(number);
            session.Visit(number);
            target.AutoFit = Doc.AutoFit;
            target.Zoom = Doc.Zoom;
            target.PanX = Doc.PanX;
            target.PanY = Doc.PanY;
            target.Target = mode;
            if (mode == "Draw")
            {
                int next = target.Data.Layers.FindIndex(p => p.Name == D.Layer.Name && p.Role == D.Layer.Role);
                if (next >= 0)
                    target.Data.Current = next;
            }

            target.Data.Grid = D.Grid;
            var placement = View.Placement;
            int slot = docs.IndexOf(Doc);
            docs[slot] = Doc = target;
            View.Set(target);
            if (mode == "Terrain" && !D.Layers.Any(l => l.Role == "Collision"))
                mode = "Draw";
            if (mode == "Terrain")
                D.Current = D.Layers.FindIndex(l => l.Role == "Collision");
            else if (D.Layer.Role == "Collision")
                D.Current = Math.Max(0, D.Layers.FindLastIndex(l => l.Role == "Midground"));
            View.Placement = placement;
            Update();
        }
    }
}
