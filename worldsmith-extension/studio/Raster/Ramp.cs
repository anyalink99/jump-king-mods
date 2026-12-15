using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WorldsmithExtension.Studio
{
    internal sealed class RampShape
    {
        public readonly int Width, Height, Step, Color;
        readonly bool[] selection;
        readonly int swatch;
        public List<Point> Vertices = new List<Point>();
        public bool Filled = true;
        public int Current;
        public RampShape(Document source, Raster brush)
        {
            var d = source.Data;
            Width = d.W;
            Height = d.H;
            if (Width < 2 || Height < 2)
                throw new InvalidOperationException("Use a canvas at least two pixels wide and high.");
            Color = brush.Color;
            swatch = brush.Swatch;
            Step = d.Layer.Role == "Collision" && source.Map ? source.Project.Step : 1;
            selection = source.Selection;
            var bounds = Raster.Bounds(d, selection);
            if (bounds.Width < 2 || bounds.Height < 2)
                bounds = new Int32Rect(0, 0, Width, Height);
            int x = bounds.X, y = bounds.Y, w = bounds.Width, h = bounds.Height;
            if (selection == null)
            {
                x += w / 4;
                y += h / 3;
                w -= 2 * (w / 4);
                h -= 2 * (h / 3);
                h = Math.Max(2, h);
            }

            Vertices.Add(new Point(x, y + h - 1));
            Vertices.Add(new Point(x + w - 1, y));
            Vertices.Add(new Point(x + w - 1, y + h - 1));
        }

        public bool Valid
        {
            get
            {
                if (Vertices.Count < 3 || Vertices.Count != Vertices.Distinct().Count())
                    return false;
                Vector line = Vertices[1] - Vertices[0];
                return Vertices.Skip(2).Any(p => Vector.CrossProduct(line, p - Vertices[0]) != 0);
            }
        }

        public string Coordinates
        {
            get
            {
                return string.Join(";", Vertices.Select(p => ((int)p.X) + "," + ((int)p.Y)));
            }
        }

        public bool Parse(string text)
        {
            var next = new List<Point>();
            foreach (string item in text.Split(';'))
            {
                var parts = item.Split(',');
                int x, y;
                if (parts.Length != 2 || !int.TryParse(parts[0], out x) || !int.TryParse(parts[1], out y) || x < 0 || y < 0 || x >= Width || y >= Height)
                    return false;
                next.Add(new Point(x, y));
            }

            if (next.Count < 3)
                return false;
            Vertices = next;
            Current = Math.Min(Current, next.Count - 1);
            return true;
        }

        public Point Pixel(Point p, bool snap)
        {
            int grid = snap ? Step : 1;
            return new Point(Math.Floor(Math.Max(0, Math.Min(Width - 1, p.X)) / grid) * grid, Math.Floor(Math.Max(0, Math.Min(Height - 1, p.Y)) / grid) * grid);
        }

        public void Add(Point p)
        {
            double nearest = double.MaxValue;
            int edge = 0;
            for (int i = 0; i < Vertices.Count; i++)
            {
                var a = Vertices[i];
                var v = Vertices[(i + 1) % Vertices.Count] - a;
                double t = Math.Max(0, Math.Min(1, Vector.Multiply(p - a, v) / Math.Max(1, v.LengthSquared)));
                double distance = (p - (a + t * v)).LengthSquared;
                if (distance < nearest)
                {
                    nearest = distance;
                    edge = i;
                }
            }

            Current = edge + 1;
            Vertices.Insert(Current, Pixel(p, false));
        }

        public void Remove()
        {
            if (Vertices.Count <= 3)
                return;
            Vertices.RemoveAt(Current);
            Current = Math.Min(Current, Vertices.Count - 1);
        }

        public void Paint(Drawing target)
        {
            if (!Valid)
                throw new InvalidOperationException("Use at least three distinct corners.");
            if (target.W != Width || target.H != Height)
                throw new InvalidOperationException("The canvas changed.");
            var brush = new Raster
            {
                Color = Color,
                Swatch = swatch
            };
            brush.Start(target, selection, Step);
            // match the lasso's integer scan lines, then close every edge with the pencil
            if (Filled)
            {
                var crossings = new List<double>();
                int bottom = (int)Vertices.Max(p => p.Y);
                for (int y = (int)Vertices.Min(p => p.Y); y < bottom; y++)
                {
                    crossings.Clear();
                    for (int i = 0, j = Vertices.Count - 1; i < Vertices.Count; j = i++)
                    {
                        var p = Vertices[i];
                        var q = Vertices[j];
                        if ((p.Y > y) != (q.Y > y))
                            crossings.Add((q.X - p.X) * (y - p.Y) / (q.Y - p.Y) + p.X);
                    }

                    crossings.Sort();
                    for (int i = 1; i < crossings.Count; i += 2)
                        for (int x = (int)Math.Ceiling(crossings[i - 1]); x < crossings[i]; x++)
                            brush.Dot(x, y, Color);
                }
            }

            for (int i = 0; i < Vertices.Count; i++)
            {
                var a = Vertices[i];
                var b = Vertices[(i + 1) % Vertices.Count];
                Raster.Line((int)a.X, (int)a.Y, (int)b.X, (int)b.Y, brush.Brush);
            }
        }

        public Drawing Preview(Drawing source)
        {
            var draft = source.Snapshot();
            Paint(draft);
            return draft;
        }
    }

    internal sealed class RampEditor : FrameworkElement
    {
        readonly Document doc;
        readonly Drawing basis;
        public readonly RampShape Shape;
        readonly TextBox coords = Ui.Entry("");
        readonly TextBox x = Ui.Entry("", 62), y = Ui.Entry("", 62);
        readonly TextBlock status = Ui.Label("", Ui.Muted);
        Button filled, outline, remove, snap, apply;
        bool updating, drag, pan, snapping, hide;
        int hover = -1;
        double scale;
        Vector shift;
        Point anchor;
        BitmapSource artwork, preview;
        bool needsPreview = true;
        public RampEditor(Document source, Raster brush)
        {
            doc = source;
            basis = source.Data;
            Shape = new RampShape(source, brush);
            ClipToBounds = true;
            Focusable = true;
            Cursor = Cursors.Cross;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
            SizeChanged += (s, e) => Fit();
        }

        public bool Edit(Window owner)
        {
            var shell = Ui.Grid("*", "36 * 38 38");
            var top = Ui.Put(shell, Ui.Row(), 0, 0);
            top.Children.Add(filled = Ui.Button("Filled", () => Mode(true)));
            top.Children.Add(outline = Ui.Button("Outline", () => Mode(false)));
            top.Children.Add(Ui.Button("Fit", Fit, "Wheel to zoom, middle-drag to pan"));
            if (Shape.Step > 1)
                top.Children.Add(snap = Ui.Button("Snap " + Shape.Step, () =>
                {
                    snapping = !snapping;
                    Sync();
                }, "Snap dragged corners to cell origins"));
            top.Children.Add(Ui.Button("Flip X", () => Flip(true)));
            top.Children.Add(Ui.Button("Flip Y", () => Flip(false)));
            top.Children.Add(Ui.Button("Handles", () =>
            {
                hide = !hide;
                InvalidateVisual();
            }, "Show or hide the construction lines"));
            Ui.Put(shell, this, 0, 1);
            var lower = Ui.Put(shell, Ui.Grid("Auto * Auto", "*"), 0, 2);
            var picked = Ui.Put(lower, Ui.Row(), 0, 0);
            picked.Children.Add(Ui.Label("X"));
            picked.Children.Add(x);
            picked.Children.Add(Ui.Label("Y"));
            picked.Children.Add(y);
            picked.Children.Add(remove = Ui.Button("Delete", Delete, "Delete the selected corner"));
            Ui.Put(lower, coords, 1, 0);
            coords.ToolTip = "All corners in order  ·  x,y;x,y;x,y";
            var chip = Ui.Box(Ui.Label(Ui.Hex(Shape.Color)), Ui.Dark, 5);
            chip.BorderThickness = new Thickness(10, 0, 0, 0);
            chip.BorderBrush = Ui.Brush(Ui.Hex(Shape.Color));
            Ui.Put(lower, chip, 2, 0);
            var bottom = Ui.Put(shell, Ui.Grid("* Auto Auto", "*"), 0, 3);
            status.VerticalAlignment = VerticalAlignment.Center;
            Ui.Put(bottom, status, 0, 0);
            var dialog = Ui.Dialog(owner, "Polygon or ramp", shell, 1024, 820);
            dialog.MinWidth = Math.Min(620, SystemParameters.WorkArea.Width);
            dialog.MinHeight = Math.Min(370, SystemParameters.WorkArea.Height);
            Ui.Put(bottom, Ui.Button("Cancel", () => dialog.DialogResult = false), 1, 0).IsCancel = true;
            apply = Ui.Put(bottom, Ui.Button("Apply", () => dialog.DialogResult = true, "Apply as one edit", Ui.Active), 2, 0);
            apply.IsDefault = true;
            x.TextChanged += Coordinate;
            y.TextChanged += Coordinate;
            coords.TextChanged += (s, e) =>
            {
                if (updating)
                    return;
                if (Shape.Parse(coords.Text))
                    Sync(coords);
                else
                    Invalid("Use x,y pairs separated by semicolons inside the canvas.");
            };
            Sync();
            dialog.Loaded += (s, e) => Focus();
            if (dialog.ShowDialog() != true)
                return false;
            if (doc.Data != basis)
                throw new InvalidOperationException("The drawing changed while editing the polygon. Reopen it before applying.");
            return true;
        }

        void Coordinate(object sender, TextChangedEventArgs e)
        {
            if (updating)
                return;
            int a, b;
            if (!int.TryParse(x.Text, out a) || !int.TryParse(y.Text, out b) || a < 0 || b < 0 || a >= Shape.Width || b >= Shape.Height)
            {
                Invalid("X 0–" + (Shape.Width - 1) + "    Y 0–" + (Shape.Height - 1));
                return;
            }

            Shape.Vertices[Shape.Current] = new Point(a, b);
            Sync((TextBox)sender);
        }

        void Invalid(string text)
        {
            status.Text = text;
            status.Foreground = Ui.Brush("#FFD086");
            apply.IsEnabled = false;
        }

        void Sync(TextBox active = null)
        {
            updating = true;
            var p = Shape.Vertices[Shape.Current];
            if (active != x)
                x.Text = ((int)p.X).ToString();
            if (active != y)
                y.Text = ((int)p.Y).ToString();
            if (active != coords)
                coords.Text = Shape.Coordinates;
            filled.Background = Ui.Brush(Shape.Filled ? Ui.Active : "#343841");
            outline.Background = Ui.Brush(Shape.Filled ? "#343841" : Ui.Active);
            if (snap != null)
                snap.Background = Ui.Brush(snapping ? Ui.Active : "#343841");
            remove.IsEnabled = Shape.Vertices.Count > 3;
            apply.IsEnabled = Shape.Valid;
            status.Text = (Shape.Current + 1) + " / " + Shape.Vertices.Count + "    Click to add  ·  Right-click to remove";
            status.Foreground = Ui.Brush(Ui.Muted);
            if (!apply.IsEnabled)
                Invalid("Use distinct corners that form an area.");
            updating = false;
            needsPreview = true;
            InvalidateVisual();
        }

        void Mode(bool solid)
        {
            Shape.Filled = solid;
            Sync();
        }

        void Delete()
        {
            Shape.Remove();
            hover = -1;
            Sync();
        }

        void Flip(bool horizontal)
        {
            var points = Shape.Vertices;
            double sum = horizontal ? points.Min(p => p.X) + points.Max(p => p.X) : points.Min(p => p.Y) + points.Max(p => p.Y);
            for (int i = 0; i < points.Count; i++)
                points[i] = horizontal ? new Point(sum - points[i].X, points[i].Y) : new Point(points[i].X, sum - points[i].Y);
            Sync();
        }

        void Fit()
        {
            scale = Math.Max(.001, Math.Min((ActualWidth - 28) / Shape.Width, (ActualHeight - 28) / Shape.Height));
            shift = new Vector(Math.Floor((ActualWidth - scale * Shape.Width) / 2), Math.Floor((ActualHeight - scale * Shape.Height) / 2));
            InvalidateVisual();
        }

        Point Pixel(Point p)
        {
            return new Point((p.X - shift.X) / scale, (p.Y - shift.Y) / scale);
        }

        Point Screen(Point p)
        {
            return new Point(shift.X + (p.X + .5) * scale, shift.Y + (p.Y + .5) * scale);
        }

        int Near(Point p)
        {
            double nearest = 81;
            int result = -1;
            for (int i = 0; i < Shape.Vertices.Count; i++)
            {
                double d = (Screen(Shape.Vertices[i]) - p).LengthSquared;
                if (d < nearest)
                {
                    nearest = d;
                    result = i;
                }
            }

            return result;
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            Focus();
            Point p = e.GetPosition(this);
            if (e.ChangedButton == MouseButton.Middle)
            {
                pan = true;
                anchor = p;
                CaptureMouse();
                return;
            }

            if (hide)
                return;
            int next = Near(p);
            if (e.ChangedButton == MouseButton.Right)
            {
                if (next >= 0)
                {
                    Shape.Current = next;
                    Delete();
                }

                return;
            }

            if (e.ChangedButton != MouseButton.Left)
                return;
            if (next >= 0)
                Shape.Current = next;
            else
            {
                var raw = Pixel(p);
                if (raw.X < 0 || raw.Y < 0 || raw.X >= Shape.Width || raw.Y >= Shape.Height)
                    return;
                Shape.Add(Shape.Pixel(raw, snapping));
            }

            anchor = Screen(Shape.Vertices[Shape.Current]);
            shiftDrag = anchor - p;
            drag = true;
            CaptureMouse();
            Sync();
        }

        Vector shiftDrag;
        protected override void OnMouseMove(MouseEventArgs e)
        {
            Point p = e.GetPosition(this);
            if (pan)
            {
                shift += p - anchor;
                anchor = p;
                InvalidateVisual();
                return;
            }

            if (!drag)
            {
                int index = Near(p);
                if (index != hover)
                {
                    hover = index;
                    InvalidateVisual();
                }

                return;
            }

            var next = Shape.Pixel(Pixel(p + shiftDrag), snapping);
            if (next == Shape.Vertices[Shape.Current])
                return;
            Shape.Vertices[Shape.Current] = next;
            Sync();
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (IsMouseCaptured)
                ReleaseMouseCapture();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            drag = pan = false;
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (scale <= 0 || drag)
                return;
            var mouse = e.GetPosition(this);
            var p = Pixel(mouse);
            scale = Math.Min(128, Math.Max(.001, scale * Math.Pow(1.25, e.Delta / 120.0)));
            shift = new Vector(mouse.X - p.X * scale, mouse.Y - p.Y * scale);
            InvalidateVisual();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Delete)
            {
                Delete();
                e.Handled = true;
                return;
            }

            int dx = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0, dy = e.Key == Key.Up ? -1 : e.Key == Key.Down ? 1 : 0;
            if (dx == 0 && dy == 0)
                return;
            int step = snapping || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Shape.Step : 1;
            Shape.Vertices[Shape.Current] = Shape.Pixel(Shape.Vertices[Shape.Current] + new Vector(dx * step, dy * step), snapping);
            Sync();
            e.Handled = true;
        }

        void UpdateImage()
        {
            bool collision = basis.Layer.Role == "Collision";
            Drawing visible = Shape.Valid ? Shape.Preview(basis) : basis.Snapshot();
            foreach (var layer in visible.Layers)
                layer.Visible = layer == visible.Layer || doc.IsVisible(layer);
            if (collision)
            {
                if (artwork == null)
                    artwork = Storage.Bitmap(visible.W, visible.H, visible.Art(visible.Frame));
                string aliases;
                visible.Texts.TryGetValue(MapProject.Slopes, out aliases);
                preview = Storage.Bitmap(visible.W, visible.H, TerrainInk.Build(visible.Pixels, Shape.Step, "Overlay", aliases, null));
            }
            else
                preview = Storage.Bitmap(visible.W, visible.H, visible.Art(visible.Frame));
            needsPreview = false;
        }

        protected override void OnRender(DrawingContext g)
        {
            g.DrawRectangle(Ui.Brush("#14171C"), null, new Rect(RenderSize));
            if (scale <= 0)
                return;
            if (needsPreview)
                UpdateImage();
            var board = new Rect(shift.X, shift.Y, scale * Shape.Width, scale * Shape.Height);
            g.DrawRectangle(Ui.Brush("#323842"), null, board);
            if (artwork != null)
            {
                g.PushOpacity(.58);
                g.DrawImage(artwork, board);
                g.Pop();
            }

            g.DrawImage(preview, board);
            if (hide)
                return;
            if (Shape.Step * scale >= 11)
            {
                var grid = new Pen(Ui.Brush("#348997A2"), .8);
                for (int x = 0; x <= Shape.Width; x += Shape.Step)
                {
                    double u = board.X + x * scale;
                    if (u >= 0 && u < ActualWidth)
                        g.DrawLine(grid, new Point(u, board.Y), new Point(u, board.Bottom));
                }

                for (int y = 0; y <= Shape.Height; y += Shape.Step)
                {
                    double v = board.Y + y * scale;
                    if (v >= 0 && v < ActualHeight)
                        g.DrawLine(grid, new Point(board.X, v), new Point(board.Right, v));
                }
            }

            for (int i = 0; i < Shape.Vertices.Count; i++)
            {
                var a = Screen(Shape.Vertices[i]);
                var b = Screen(Shape.Vertices[(i + 1) % Shape.Vertices.Count]);
                g.DrawLine(new Pen(Ui.Brush("#BB0A131D"), 2.8), a, b);
                g.DrawLine(new Pen(Ui.Brush("#FFF2BE"), 1), a, b);
            }

            for (int i = 0; i < Shape.Vertices.Count; i++)
            {
                bool active = i == Shape.Current;
                var point = Screen(Shape.Vertices[i]);
                int size = active ? 6 : 5;
                g.DrawEllipse(Ui.Brush(active ? "#FFE093" : i == hover ? "#87ECDF" : "#F3F8FF"), new Pen(Ui.Brush("#12202D"), 1.8), point, size, size);
            }
        }
    }
}
