using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Viewport
    {
        internal Action ZoomChanged = delegate { };
        internal Action<int?> Swatch = delegate { };
        internal bool PixelSteps, WheelPan, ReverseWheel, CenterZoom;
        internal double WheelFactor = 1.15;
        double remainder;
        bool sampling, eraseShape, strokePan;
        MouseButton gestureButton;
        Document sampled;
        int sampledFrame;
        int[] sampleArt;
        readonly Dictionary<string, bool> fill = new Dictionary<string, bool>();
        string FillKey { get { return (Doc != null && D.Layer.Role == "Collision" ? "Terrain." : "Art.") + Paint.Tool; } }
        public bool Filled
        {
            get
            {
                bool value;
                return fill.TryGetValue(FillKey, out value) ? value : FillKey == "Terrain.Rectangle";
            }
            set { fill[FillKey] = value; }
        }

        internal double WheelScale(double zoom, int delta)
        {
            if (!PixelSteps) return zoom * Math.Pow(WheelFactor, delta / 120.0);
            remainder += delta;
            int detents = (int)(remainder / 120);
            remainder -= detents * 120;
            for (int i = 0; i < Math.Abs(detents); ++i)
                zoom = detents > 0 ? (zoom < 1 ? Math.Min(1, zoom * 2) : Math.Floor(zoom) + 1)
                                   : (zoom <= 1 ? zoom * .5 : Math.Ceiling(zoom) - 1);
            return zoom;
        }

        void Wheel(Point p, RoomPane other, double z, int delta, ModifierKeys mods)
        {
            if (ReverseWheel) delta = -delta;
            bool separate = other != null && !SyncViews;
            bool horizontal = mods.HasFlag(ModifierKeys.Shift);
            if (horizontal || WheelPan && !mods.HasFlag(ModifierKeys.Control))
            {
                double d = delta * .4;
                if (separate)
                {
                    if (splitZoom == 0) SplitZoom(other, p, other.Z);
                    if (horizontal) splitX += d;
                    else splitY += d;
                }
                else
                {
                    Doc.AutoFit = false;
                    if (horizontal) Doc.PanX += d;
                    else Doc.PanY += d;
                }
                InvalidateVisual();
                return;
            }
            if (CenterZoom)
                p = other != null ? new Point(other.Clip.X + other.Clip.Width / 2, other.Clip.Y + other.Clip.Height / 2) :
                    new Point(PaneWidth / 2, PaneHeight / 2);
            double next = WheelScale(z, delta);
            if (separate) SplitZoom(other, p, next);
            else Zoom(next, other == null ? p : new Point(p.X - other.Clip.X, p.Y - other.Clip.Y));
        }

        internal void CenterOnZoom(double amount)
        {
            Zoom(amount, new Point(PaneWidth / 2, PaneHeight / 2));
        }

        internal bool CanSample()
        {
            if (Placement == "Inspect" || Keyboard.IsKeyDown(Key.RightAlt) && Keyboard.IsKeyDown(Key.LeftCtrl)) return false;
            if (Jump != null) return true;
            return Paint.Tool != "Select" && Paint.Tool != "Lasso" && Paint.Tool != "Oval select" && Paint.Tool != "Wand";
        }

        bool SampleTool()
        {
            return Jump == null && Placement == "" && Paint.Tool == "Pick" || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) && CanSample();
        }

        void PanTo(Point pos)
        {
            if (independent != null)
            {
                splitX += pos.X - pan.X;
                splitY += pos.Y - pan.Y;
            }
            else
            {
                Doc.AutoFit = false;
                Doc.PanX += pos.X - pan.X;
                Doc.PanY += pos.Y - pan.Y;
            }
            pan = pos;
            InvalidateVisual();
        }

        internal void StrokePan(bool down, Point pos)
        {
            if (Doc == null || panning || sampling || strokePan == down || down && !Busy) return;
            strokePan = down;
            if (down)
            {
                pan = pos;
                independent = null;
                Cursor = CanvasCursors.Closed;
                return;
            }
            PanTo(pos);
            Cursor = Cursors.Cross;
            if (previous == null || selecting || tool == "Move" || tool == "Rectangle" || tool == "Ellipse" ||
                tool == "Line" || tool == "Curve" || tool == "Gradient") return;
            // continuing a freehand stroke after a pan shouldn't bridge two distant samples
            path.Clear();
            path.Add(last = Pixel(pos));
        }

        internal void UpdateCursor(bool clear = false)
        {
            if (Doc == null || clear) { Cursor = Cursors.Cross; Swatch(null); return; }
            if (Busy && !sampling) return;
            bool hand = !sampling && (Jump == null && Paint.Tool == "Hand" || Keyboard.IsKeyDown(Key.Space));
            bool pick = !hand && (SampleTool() || sampling);
            Cursor = hand ? CanvasCursors.Open : pick ? CanvasCursors.Pick : Cursors.Cross;
            if (pick && IsMouseOver) SampleAt(Mouse.GetPosition(this), false);
            else Swatch(null);
        }

        void SampleAt(Point p, bool select)
        {
            if (Doc == null || Z <= 0) return;
            var room = Doc.Map ? At(p) : null;
            var at = room == null ? new Point(Math.Floor((p.X - Left) / Z), Math.Floor((p.Y - Top) / Z)) : room.Pixel(p, 1);
            if (!Inside(at) || Doc.Map && room == null) { Swatch(null); return; }
            var data = room == null ? D : room.Doc.Data;
            int index = (int)at.Y * data.W + (int)at.X;
            bool terrain = D.Layer.Role == "Collision";
            bool layer = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            int color;
            if (terrain && room != null)
            {
                int[] raw = TerrainOf(room);
                if (raw == null) { Swatch(null); return; }
                color = raw[index];
            }
            else if (layer)
            {
                var current = data.Layers.FirstOrDefault(l => l.Name == D.Layer.Name && l.Role == D.Layer.Role);
                if (current == null) { Swatch(null); return; }
                color = data.Resolve(data.Aligned(current, data.Frame)[index]);
            }
            else
            {
                var document = room == null ? Doc : room.Doc;
                if (sampled != document || sampledFrame != data.Frame || sampleArt == null)
                {
                    if (document.Filtered)
                    {
                        data = data.Snapshot();
                        foreach (var plane in data.Layers) plane.Visible = document.IsVisible(plane);
                    }
                    sampleArt = data.Art(data.Frame);
                    sampled = document;
                    sampledFrame = data.Frame;
                }
                color = sampleArt[index];
            }
            Swatch(color);
            Status(Ui.Hex(color) + (terrain && room != null ? "   " + TerrainInk.Describe(color) + "   Cell " + (int)at.X / room.Doc.Project.Step + ", " + (int)at.Y / room.Doc.Project.Step : layer ? "   Active layer" : "   Visible artwork"));
            if (select && (Paint.Color != color || Paint.Swatch != -1)) ColorPicked(color);
        }
    }

    internal sealed partial class Shell
    {
        TextBox zoomText;
        readonly Border sampleColor = new Border { Width = 19, Height = 19, Margin = new Thickness(5), Visibility = Visibility.Collapsed };
        string CanvasSettings { get { return Path.Combine(Storage.Home, "canvas.txt"); } }

        void SetupCanvasCommands()
        {
            View.ZoomChanged = UpdateZoom;
            View.Swatch = value =>
            {
                sampleColor.Visibility = value.HasValue ? Visibility.Visible : Visibility.Collapsed;
                if (value.HasValue) sampleColor.Background = Ui.Brush(Ui.Hex(value.Value));
            };
            View.MouseEnter += (s, e) => View.UpdateCursor();
            View.MouseLeave += (s, e) => { if (!View.Busy) View.UpdateCursor(true); };
            PreviewKeyUp += (s, e) => { if (!inputActive) CanvasModifier(e, false); };
            Deactivated += (s, e) => { if (View.Busy) View.Cancel(); View.UpdateCursor(true); };
            try
            {
                var guides=Path.Combine(Storage.Home,"guides.txt");
                if(File.Exists(guides))
                {
                    var choices=File.ReadAllLines(guides);
                    View.ShowGuide=choices.Contains("player"); View.LockGuide=choices.Contains("lock");
                    View.ShowLive=choices.Contains("live"); View.ShowSpawn=choices.Contains("start");
                    GuideSilhouette.ShowBox=choices.Contains("box");
                }
                if (!File.Exists(CanvasSettings)) return;
                string[] fields = File.ReadAllLines(CanvasSettings);
                double speed;
                if (fields.Length != 5 || !double.TryParse(fields[0], NumberStyles.Float, CultureInfo.InvariantCulture, out speed) || !(speed >= 1.01 && speed <= 2)) return;
                View.WheelFactor = speed;
                View.PixelSteps = fields[1] == "1";
                View.WheelPan = fields[2] == "1";
                View.ReverseWheel = fields[3] == "1";
                View.CenterZoom = fields[4] == "1";
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void SaveGuides()
        {
            Directory.CreateDirectory(Storage.Home);
            File.WriteAllLines(Path.Combine(Storage.Home,"guides.txt"),new[]{
                View.ShowGuide?"player":"",View.LockGuide?"lock":"",View.ShowLive?"live":"",
                View.ShowSpawn?"start":"",GuideSilhouette.ShowBox?"box":""});
        }

        bool CanvasModifier(KeyEventArgs e, bool down)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key != Key.Space && key != Key.LeftAlt && key != Key.RightAlt && key != Key.LeftCtrl && key != Key.RightCtrl) return false;
            if (!View.IsMouseOver && !View.IsKeyboardFocused || Keyboard.FocusedElement is TextBox ||
                Keyboard.FocusedElement is ComboBox || Keyboard.FocusedElement is Slider) return false;
            if (key == Key.RightAlt && Keyboard.IsKeyDown(Key.LeftCtrl)) return false;
            if (down && !View.Busy && View.IsMouseOver) View.Focus();
            if (key == Key.Space) View.StrokePan(down, Mouse.GetPosition(View));
            View.UpdateCursor();
            if (key == Key.LeftCtrl || key == Key.RightCtrl) return false;
            e.Handled = true;
            return true;
        }

        Border ZoomBar()
        {
            var row = Ui.Row();
            row.Children.Add(sampleColor);
            row.Children.Add(B("Fit", () => View.Fit(), "Fit canvas    F"));
            row.Children.Add(B("1:1", () => View.CenterOnZoom(1), "Actual size"));
            zoomText = Ui.Entry("100%");
            zoomText.Width = 69;
            zoomText.TextAlignment = TextAlignment.Center;
            zoomText.ToolTip = "Zoom · 6.25 to 12800%";
            zoomText.GotKeyboardFocus += (s,e) => zoomText.SelectAll();
            zoomText.LostKeyboardFocus += (s,e) => UpdateZoom();
            zoomText.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter) return;
                double n;
                if (!double.TryParse(zoomText.Text.Trim().TrimEnd('%').Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out n) || !(n >= 6.25 && n <= 12800))
                {
                    status.Text = "Enter a zoom between 6.25% and 12800%.";
                    zoomText.SelectAll();
                }
                else { View.CenterOnZoom(n / 100); View.Focus(); }
                e.Handled = true;
            };
            row.Children.Add(zoomText);
            Button presets = null;
            presets = B("▾", () =>
            {
                var menuList = new ContextMenu { PlacementTarget = presets };
                foreach (int n in new[] { 25, 50, 100, 150, 200, 300, 400, 800, 1600 })
                {
                    var item = new MenuItem { Header = n + "%" };
                    item.Click += (s, e) => View.CenterOnZoom(n / 100.0);
                    menuList.Items.Add(item);
                }
                var prefs = new MenuItem { Header = "Canvas preferences…" };
                prefs.Click += (s, e) => CanvasPreferences();
                menuList.Items.Add(prefs);
                menuList.IsOpen = true;
            }, "Zoom and wheel preferences");
            row.Children.Add(presets);
            return Ui.Box(row, Ui.Body, 2);
        }

        void UpdateZoom()
        {
            if (zoomText != null && Doc != null && !zoomText.IsKeyboardFocused)
                zoomText.Text = (Doc.Zoom * 100).ToString("0.##") + "%";
        }

        void CanvasPreferences()
        {
            var box = new StackPanel();
            var speed = Ui.Label("", Ui.Accent);
            var slider = new Slider { Minimum = 1, Maximum = 100, TickFrequency = 1, IsSnapToTickEnabled = true, Value = Math.Round((View.WheelFactor - 1) * 100), Margin = new Thickness(5, 6, 5, 12) };
            Action update = () => speed.Text = "Zoom per wheel step   " + slider.Value.ToString("0") + "%";
            slider.ValueChanged += (s,e) => update();
            update();
            box.Children.Add(speed);
            box.Children.Add(slider);
            Func<string,bool,CheckBox> option = (label, active) =>
            {
                var check = new CheckBox { Content = label, IsChecked = active, Foreground = Ui.Brush(Ui.Text), Margin = new Thickness(5,8,2,8) };
                box.Children.Add(check);
                return check;
            };
            var steps = option("Use integer pixel steps", View.PixelSteps);
            var scroll = option("Scroll with wheel · Ctrl to zoom", View.WheelPan);
            var reverse = option("Reverse wheel direction", View.ReverseWheel);
            var center = option("Zoom at center instead of pointer", View.CenterZoom);
            var actions = Ui.Row();
            actions.Children.Add(B("Apply", () =>
            {
                View.WheelFactor = 1 + slider.Value / 100;
                View.PixelSteps = steps.IsChecked == true;
                View.WheelPan = scroll.IsChecked == true;
                View.ReverseWheel = reverse.IsChecked == true;
                View.CenterZoom = center.IsChecked == true;
                Directory.CreateDirectory(Storage.Home);
                File.WriteAllLines(CanvasSettings, new[] {View.WheelFactor.ToString(CultureInfo.InvariantCulture), View.PixelSteps ? "1" : "0", View.WheelPan ? "1" : "0", View.ReverseWheel ? "1" : "0", View.CenterZoom ? "1" : "0"});
                HideInspector();
            }, "", true));
            actions.Children.Add(B("Reset", () =>
            {
                slider.Value = 15;
                steps.IsChecked = scroll.IsChecked = reverse.IsChecked = center.IsChecked = false;
            }));
            box.Children.Add(actions);
            ShowInspector("Canvas preferences", Ui.Scroll(box));
        }
    }
}
