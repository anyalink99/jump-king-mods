using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        readonly StackPanel liveEdits = Ui.Row();
        readonly Border colorChip = new Border
        {
            Width = 15, Height = 15, BorderBrush = Ui.Brush(Ui.Muted), BorderThickness = new Thickness(1)
        };
        readonly TextBlock materialName = Ui.Label(""), layerName = Ui.Label("");
        Button editLayer, editPaint, editSide, followEdit, autoEdit, compactInspector, undoEdit, redoEdit;

        FrameworkElement PlayEditBar()
        {
            liveEdits.Visibility = Visibility.Collapsed;
            editLayer = B("", PlayLayers, "Layers · choose a layer or toggle its visibility");
            var layers = Ui.Row();
            layers.Children.Add(Ui.Icon("M1,6 L10,1 19,6 10,11 Z M1,10 L10,15 19,10 M1,14 L10,19 19,14", Ui.Accent));
            layerName.MaxWidth = 130;
            layers.Children.Add(layerName);
            layers.Children.Add(Ui.Label("▾"));
            editLayer.Content = layers;
            editPaint = B("", () => PlayPalette().IsOpen = true);
            var swatch = Ui.Row();
            swatch.Children.Add(colorChip);
            swatch.Children.Add(materialName);
            swatch.Children.Add(Ui.Label("▾"));
            editPaint.Content = swatch;
            editSide = B("Inspector", TogglePlaySide, "Show or hide full tools and layer settings");
            followEdit = B("Follow", ToggleFollowEdit, "Follow the player between rooms. Browsing away turns this off.");
            autoEdit = B("Auto apply", ToggleAutoEdit, "Send completed strokes, terrain edits, undo and redo to the running game");
            foreach (var b in new[] {editLayer, editPaint, editSide, followEdit, autoEdit})
                liveEdits.Children.Add(b);
            liveEdits.Margin = new Thickness(5, 0, 3, 0);
            liveEdits.PreviewMouseDown += (s, e) => ReleaseGameInput();
            return liveEdits;
        }

        void ToggleAutoEdit()
        {
            LiveLink.AutoApply = !LiveLink.AutoApply;
            ArrangePlayEdits();
            View.Focus();
        }

        void ToggleFollowEdit()
        {
            followPlayer = !followPlayer;
            ArrangePlayEdits();
            View.Focus();
        }

        void TogglePlaySide()
        {
            ReleaseGameInput();
            bool visible = detailHost.Child == null && !hidePanels && !preferRooms;
            HideInspector();
            preferRooms = false;
            showEditor = true;
            hidePanels = visible;
            ArrangeDesk();
            right.ScrollToTop();
            View.Focus();
        }

        void ArrangePlayEdits()
        {
            if (compactInspector != null)
                compactInspector.Visibility = gamePane == null && Doc != null && Doc.Map ? Visibility.Visible : Visibility.Collapsed;
            if (gamePane == null || Doc == null || !Doc.Map) return;
            double width = frame.ActualWidth > 0 ? frame.ActualWidth : Width;
            followEdit.Visibility = autoEdit.Visibility = width < 800 ? Visibility.Collapsed : Visibility.Visible;
            layerName.Visibility = materialName.Visibility = width < 870 ? Visibility.Collapsed : Visibility.Visible;
            editSide.Background = Ui.Brush(!hidePanels && !preferRooms && detailHost.Child == null ? Ui.Active : Ui.Body);
            followEdit.Background = Ui.Brush(followPlayer ? Ui.Active : Ui.Body);
            autoEdit.Background = Ui.Brush(LiveLink.AutoApply ? Ui.Active : Ui.Body);
        }

        void RefreshPlayEdits()
        {
            liveEdits.Visibility = gamePane != null && Doc.Map ? Visibility.Visible : Visibility.Collapsed;
            if (liveEdits.Visibility == Visibility.Collapsed) return;
            layerName.Text = D.Layer.Name;
            editLayer.ToolTip = "Layers · " + D.Layer.Name + "    Select layer or toggle visibility";
            editPaint.Visibility = mode == "Scene" ? Visibility.Collapsed : Visibility.Visible;
            RefreshPlayColor();
            ArrangePlayEdits();
        }

        void RefreshPlayColor()
        {
            if (gamePane == null || !Doc.Map) return;
            string hex = Ui.Hex(Paint.Color);
            var known = mode == "Terrain" ? blocks.FirstOrDefault(b => "#" + b.Substring(0, 6) == hex) : null;
            materialName.Text = known == null ? hex : known.Substring(7);
            colorChip.Background = Ui.Brush(hex);
            editPaint.ToolTip = (mode == "Terrain" ? "Block · " : "Paint color · ") + materialName.Text;
        }

        static ContextMenu EditMenu(Button target)
        {
            return new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom, MinWidth = 196 };
        }

        ContextMenu PlayPalette()
        {
            var menu = EditMenu(editPaint);
            if (mode == "Terrain")
            {
                foreach (string item in blocks)
                {
                    string hex = "#" + item.Substring(0, 6);
                    var row = Ui.Row();
                    row.Children.Add(new Border { Width = 14, Height = 14, Background = Ui.Brush(hex), BorderBrush = Ui.Brush(Ui.Muted), BorderThickness = new Thickness(1) });
                    row.Children.Add(Ui.Label(item.Substring(7)));
                    var block = new MenuItem { Header = row, ToolTip = hex, IsChecked = hex == Ui.Hex(Paint.Color) };
                    block.Click += (s, e) => { SetColor(Ui.Rgb(hex)); View.Focus(); };
                    menu.Items.Add(block);
                }
                menu.Items.Add(new Separator());
                var all = new MenuItem { Header = "Mod blocks and custom RGB…" };
                all.Click += (s, e) => Try(BlockLibrary);
                menu.Items.Add(all);
            }
            else
            {
                var swatches = new UniformGrid { Columns = 8 };
                int index = 0;
                foreach (int c in (D.Palette.Count == 0 ? defaults.Select(Ui.Rgb) : D.Palette.AsEnumerable()).Take(64))
                {
                    int slot = index++;
                    var b = Ui.Button("", () =>
                    {
                        menu.IsOpen = false;
                        SetColor(c);
                        Paint.Swatch = slot;
                        View.Focus();
                    }, Ui.Hex(c), Ui.Hex(c));
                    b.Width = b.Height = 25;
                    b.Padding = new Thickness(0);
                    swatches.Children.Add(b);
                }
                menu.Items.Add(new MenuItem { Header = swatches, StaysOpenOnClick = true });
                var color = new MenuItem { Header = "Color picker and full palette…" };
                color.Click += (s, e) =>
                {
                    if (hidePanels || preferRooms || detailHost.Child != null) TogglePlaySide();
                    right.ScrollToTop();
                };
                menu.Items.Add(color);
            }
            return menu;
        }
    }
}
