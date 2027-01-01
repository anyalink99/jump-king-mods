using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        const string Eye = "M1,10 Q10,-2 19,10 Q10,22 1,10 Z M7,10 A3,3 0 1 1 13,10 A3,3 0 1 1 7,10";
        const string ClosedEye = "M2,8 Q10,18 18,8 M4,11 L2,14 M10,13 L10,16 M16,11 L18,14";
        const string FolderIcon = "M2,5 H8 L10,7 H18 V16 H2 Z M2,9 H18";
        const string Picture = "M2,4 H18 V16 H2 Z M3,14 L7,10 10,13 13,9 18,14 M6,7 H7";
        const string Padlock = "M5,9 H15 V17 H5 Z M7,9 V6 A3,3 0 0 1 13,6 V9 M10,12 V14";
        const string Unlocked = "M4,9 H14 V17 H4 Z M12,9 V6 A3,3 0 0 1 18,6 V8";
        const string StackIcon = "M2,6 L10,2 18,6 10,10 Z M2,10 L10,14 18,10 M2,14 L10,18 18,14";
        const string DropFormat = "WorldsmithStudio.Layer";
        Popup layerPopup;

        void CloseLayerPopup()
        {
            if (layerPopup != null) layerPopup.IsOpen = false;
        }

        void PlayLayers()
        {
            CloseLayerPopup();
            var content = new StackPanel { Width = 280 };
            layerPopup = new Popup { PlacementTarget = editLayer, Placement = PlacementMode.Bottom,
                StaysOpen = false, Child = Ui.Box(content, Ui.Body, 5) };
            LayerBrowser(content, true);
            layerPopup.IsOpen = true;
        }

        void LayerBrowser(StackPanel host, bool popup = false)
        {
            var owner = Doc;
            var display = owner.Display;
            var head = Ui.Grid("* Auto Auto", "29");
            host.Children.Add(head);
            Ui.Put(head, Ui.Label("LAYERS", Ui.Muted, 11, true), 0, 0);
            var tree = new StackPanel();
            var scroll = Ui.Scroll(tree);
            scroll.MaxHeight = popup ? 420 : mode == "Scene" ? 280 : Math.Max(234, Math.Min(500, ActualHeight - 560));
            host.Children.Add(scroll);
            Action redraw = null;
            Action after = () =>
            {
                if (popup && layerPopup != null && layerPopup.IsOpen && owner == Doc) redraw();
            };
            Action update = () =>
            {
                View.RefreshLayers();
                UpdateListener();
                Inspector();
                after();
            };
            Action<string> toggle = key => { display.Toggle(key); update(); };
            Action<string> fold = key =>
            {
                if (!display.Fold.Add(key)) display.Fold.Remove(key);
                redraw();
            };
            Action reset = () => { ResetLayers(); after(); };
            var all = Ui.Put(head, LayerButton("Objects", () => { View.ShowObjects = !View.ShowObjects; update(); },
                "Show or hide all scene objects and effects in the editor"), 1, 0);
            Ui.Put(head, LayerButton("Reset", reset, "Restore preview visibility for this project"), 2, 0);
            redraw = () =>
            {
                all.Foreground = Ui.Brush(View.ShowObjects ? Ui.Accent : Ui.Muted);
                all.Background = Ui.Brush(View.ShowObjects ? Ui.Active : "#00000000");
                tree.Children.Clear();
                Action<string,bool,Action> guide = (name, visible, change) =>
                {
                    Action flip = () => { change(); SaveGuides(); update(); };
                    var g = LayerRow(tree, visible, flip, false);
                    Ui.Put(g, LayerTitle(0, name, null, null, false, visible, flip, name), 1, 0);
                    if (name == "Player guide")
                        Ui.Put(g, LayerButton(Ui.Icon(View.LockGuide ? Padlock : Unlocked, Ui.Muted),
                            () => { View.LockGuide = !View.LockGuide; SaveGuides(); update(); }, "Lock guide position"), 2, 0);
                };
                var foldGuides = !display.Fold.Contains("Guides");
                var guides = Ui.Grid("*", "26");
                tree.Children.Add(guides);
                Ui.Put(guides, LayerTitle(0, "Guides", FolderIcon, !foldGuides, true, true, () => fold("Guides"), "Editor overlays"), 0, 0);
                if (!foldGuides)
                {
                    guide("Player guide", View.ShowGuide, () => View.ShowGuide = !View.ShowGuide);
                    guide("Spawn point", View.ShowSpawn, () => View.ShowSpawn = !View.ShowSpawn);
                    guide("Live player", View.ShowLive, () => View.ShowLive = !View.ShowLive);
                    guide("Hitboxes", GuideSilhouette.ShowBox, () => GuideSilhouette.ShowBox = !GuideSilhouette.ShowBox);
                }
                var scene = View.CurrentScene;
                var items = scene.LayerItems.ToLookup(i => i.Role);
                foreach (var layer in D.Layers.Where(l => l.Role == "Collision" || l.Role == "Reference").Reverse())
                    ArtRow(tree, layer, 0, after);

                foreach (string role in MapProject.Roles.Reverse())
                {
                    bool open = !display.Fold.Contains(role);
                    var row = LayerRow(tree, display.On(role), () => toggle(role), false, true);
                    var title = LayerTitle(0, role, FolderIcon, open, true, display.On(role), () => fold(role),
                        role + "   ·   Artwork is combined into one image. Objects stay separate.");
                    Ui.Put(row, title, 1, 0);
                    var add = LayerButton("+", () =>
                    {
                        CloseLayerPopup();
                        Editable();
                        if (mode != "Draw") Mode("Draw");
                        display.Fold.Remove(role);
                        display.Hidden.Remove(role);
                        Change(d => d.InsertArt(role));
                    }, "New artwork layer in " + role);
                    add.IsEnabled = !Doc.Project.Provider;
                    Ui.Put(row, add, 2, 0);
                    LayerDrop(row, role, null);
                    if (!open) continue;

                    foreach (var group in items[role].GroupBy(i => i.Category).OrderBy(g => g.Key))
                    {
                        string key = role + "/" + group.Key;
                        bool expanded = display.Fold.Contains(key);
                        bool shown = View.ShowObjects && display.On(role) && display.On(key);
                        var category = LayerRow(tree, display.On(key), () => toggle(key), false);
                        Ui.Put(category, LayerTitle(1, group.Key, StackIcon, expanded, false, shown, () => fold(key),
                            group.Key + "   ·   Toggle this category in " + role + " across all rooms"), 1, 0);
                        Ui.Put(category, Ui.Label(group.Count().ToString(), Ui.Muted, 11), 2, 0);
                        if (!expanded) continue;
                        foreach (var entry in group)
                        {
                            string path = owner.Project.Screen + "/" + entry.Key;
                            bool selected = entry.Item != null && View.Selected.Any(s => s.Key == entry.Item.Key);
                            var child = LayerRow(tree, display.On(path), () => toggle(path), selected);
                            Action pick = () =>
                            {
                                if (entry.Item == null) { toggle(path); return; }
                                CloseLayerPopup();
                                if (mode != "Scene" || View.Placement != "Inspect") Mode("Scene");
                                View.Select(entry.Item, false);
                            };
                            var button = LayerTitle(2, entry.Label, null, null, selected, shown && display.On(path), pick, entry.Label);
                            if (!shown || !display.On(path)) button.ToolTip=entry.Label+" · Hidden in editor";
                            Ui.Put(child, button, 1, 0, 2);
                        }
                    }
                    foreach (var art in D.Layers.Where(l => l.Role == role).Reverse()) ArtRow(tree, art, 1, after);
                }
            };
            redraw();
            scroll.Loaded += (s, e) => scroll.ScrollToVerticalOffset(display.Scroll);
            scroll.PreviewMouseWheel += (s, e) =>
            {
                if (popup) return;
                // let the outer inspector keep scrolling at either end of the layer list
                if (e.Delta > 0 ? scroll.VerticalOffset <= 0 : scroll.VerticalOffset >= scroll.ScrollableHeight)
                {
                    if (e.Delta > 0) right.LineUp(); else right.LineDown();
                    e.Handled = true;
                }
            };
            scroll.ScrollChanged += (s, e) =>
            {
                if (scroll.IsLoaded && e.VerticalChange != 0) display.Scroll = scroll.VerticalOffset;
            };
        }

        Button LayerButton(object content, Action action, string tip)
        {
            var button = Ui.Button(content, () => Try(() =>
            {
                if (!View.Busy) action();
            }), tip, "#00000000");
            button.Padding = new Thickness(3, 0, 3, 0);
            button.Margin = new Thickness(0);
            button.MinHeight = 22;
            return button;
        }

        Grid LayerRow(StackPanel tree, bool on, Action eye, bool selected, bool folder = false)
        {
            var row = Ui.Grid("27 * 29", folder ? "29" : "26");
            row.Background = Ui.Brush(selected ? Ui.Active : folder ? "#30353D" : "#1C2026");
            tree.Children.Add(row);
            var icon = Ui.Icon(on ? Eye : ClosedEye, on ? Ui.Text : Ui.Muted);
            icon.RenderTransform = new ScaleTransform(.81, .81, 10, 10);
            Ui.Put(row, LayerButton(icon, eye, on ? "Hide in preview" : "Show in preview"), 0, 0);
            return row;
        }

        Button LayerTitle(int depth, string text, string icon, bool? open, bool strong, bool shown, Action action, string hint)
        {
            var body = Ui.Grid("Auto Auto *", "*");
            if (open.HasValue)
                Ui.Put(body, Ui.Label(open.Value ? "▾" : "▸", Ui.Muted, 11), 0, 0);
            if (icon != null)
            {
                var image = Ui.Icon(icon, strong ? Ui.Accent : Ui.Muted);
                image.RenderTransform = new ScaleTransform(.83, .83, 10, 10);
                Ui.Put(body, image, 1, 0);
            }
            Ui.Put(body, Ui.Label(text, Ui.Text, 12, strong), 2, 0);
            if (!shown) body.Opacity = .48;
            var result = LayerButton(body, action, hint);
            result.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            result.Margin = new Thickness(depth * 12, 0, 0, 0);
            return result;
        }

        void ArtRow(StackPanel tree, Plane layer, int depth, Action after)
        {
            bool collision = layer.Role == "Collision";
            bool on = collision ? View.CollisionMode != "Off" : Doc.LayerOn(layer);
            bool selected = layer == D.Layer && mode != "Scene";
            var row = LayerRow(tree, on, () => { ToggleLayer(layer); after(); }, selected);
            row.DataContext = layer;
            string label = layer.Name == layer.Role && depth > 0 ? "Base art" : layer.Name;
            if (layer.Group != "" && layer.Group != "@surface") label = layer.Group + " / " + label;
            if (layer.Mask != null) label += "  ◩";
            if (!collision && !layer.Visible) label += "   ·   Draft";
            Action select = () =>
            {
                CloseLayerPopup();
                SelectLayer(D.Layers.IndexOf(layer));
            };
            var name = LayerTitle(depth, label, Picture, null, selected, on && Doc.Display.On(layer.Role), select,
                layer.Name + "   ·   " + layer.Mode + "   " + layer.Opacity * 100 / 255 + "%" +
                (layer.Visible || collision ? "" : "   ·   Excluded from export"));
            Ui.Put(row, name, 1, 0);
            var locked = Ui.Icon(layer.Locked ? Padlock : Unlocked, layer.Locked ? Ui.Accent : "#717B88");
            locked.RenderTransform = new ScaleTransform(.8, .8, 10, 10);
            var padlock = LayerButton(locked, () =>
            {
                int index = D.Layers.IndexOf(layer);
                Change(d => d.Layers[index].Locked = !layer.Locked);
                after();
            }, layer.Locked ? "Unlock pixels" : "Lock pixels");
            padlock.IsEnabled = !Doc.Project.Provider && !(collision && Doc.Project.LegacyCollision);
            Ui.Put(row, padlock, 2, 0);
            if (Doc.Project.Provider || collision) return;
            var menu = new ContextMenu();
            Action<string, Action> option = (title, action) =>
            {
                var item = new MenuItem { Header = title };
                item.Click += (s, e) => Try(() => { select(); action(); });
                menu.Items.Add(item);
            };
            option("Layer properties…", LayerSettings);
            option("Duplicate", () => AddLayer(true));
            option("Move up", () => Order(1));
            option("Move down", () => Order(-1));
            if (depth > 0)
            {
                option(layer.Visible ? "Exclude from export" : "Include in export", () =>
                {
                    Doc.Toggle.Remove(layer.ViewKey);
                    Change(d => d.Layer.Visible = !layer.Visible);
                });
                LayerDrop(row, layer.Role, layer);
                if (!layer.Locked && layer.Group != "@surface")
                {
                    foreach (var role in MapProject.Roles.Where(p => p != layer.Role))
                        option("Move to " + role, () => MoveArtLayer(layer, role, null));
                    Point start = new Point();
                    name.PreviewMouseLeftButtonDown += (s, e) => start = e.GetPosition(name);
                    name.PreviewMouseMove += (s, e) =>
                    {
                        if (name.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed &&
                            (e.GetPosition(name) - start).Length > SystemParameters.MinimumVerticalDragDistance)
                        {
                            name.ReleaseMouseCapture();
                            DragDrop.DoDragDrop(name, new DataObject(DropFormat, layer.ViewKey), DragDropEffects.Move);
                        }
                    };
                }
            }
            option("Merge down", Merge);
            option("Delete", RemoveLayer);
            name.ContextMenu = menu;
        }

        void LayerDrop(Grid row, string role, Plane above)
        {
            row.AllowDrop = true;
            row.DragOver += (s, e) =>
            {
                if (!e.Data.GetDataPresent(DropFormat)) return;
                e.Handled = true;
                e.Effects = DragDropEffects.Move;
                row.Opacity = .65;
            };
            row.DragLeave += (s, e) => row.Opacity = 1;
            row.Drop += (s, e) =>
            {
                row.Opacity = 1;
                if (!e.Data.GetDataPresent(DropFormat)) return;
                e.Handled = true;
                string key = e.Data.GetData(DropFormat) as string;
                var layer = D.Layers.FirstOrDefault(l => l.ViewKey == key);
                bool below = above != null && e.GetPosition(row).Y > row.ActualHeight / 2;
                if (layer != null && layer != above) Try(() => MoveArtLayer(layer, role, above, below));
            };
        }

        void MoveArtLayer(Plane layer, string role, Plane above, bool below = false)
        {
            CloseLayerPopup();
            Editable();
            if (mode != "Draw") Mode("Draw");
            Doc.Display.Fold.Remove(role);
            int index = D.Layers.IndexOf(layer), target = D.Layers.IndexOf(above);
            Change(d => d.MoveArt(index, role, target, below));
        }
    }
}
