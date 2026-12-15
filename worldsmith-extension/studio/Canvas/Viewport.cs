using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Viewport : FrameworkElement
    {
        public Document Doc;
        public readonly Raster Paint = new Raster
        {
            Color = unchecked((int)0xff30445a),
            Secondary = -1
        };
        public bool Grid, Onion, Snap, Repeat, PixelGrid = true;
        public bool ShowObjects
        {
            get { return Doc == null || Doc.Display == null || Doc.Display.ShowObjects; }
            set { if (Doc != null && Doc.Display != null) Doc.Display.ShowObjects = value; }
        }
        public int[] GuideX = new int[0], GuideY = new int[0];
        bool hidePlayer;
        internal bool ShowGuide, LockGuide, ShowSpawn, ShowLive;
        Vector? guideGrab;
        public Rect Player
        {
            get
            {
                if (hidePlayer || PlayerRoom <= 0 && !Markers) return Rect.Empty;
                bool game = Doc != null && LiveLink.PoseFresh && LiveLink.Matches(Doc);
                var size=KingBody.For(Doc);
                return new Rect(PlayerX, PlayerY, game ? LiveLink.PlayerWidth : size.Width, game ? LiveLink.PlayerHeight : size.Height);
            }

            set
            {
                hidePlayer = value.IsEmpty;
                if (!hidePlayer)
                {
                    PlayerX = (int)value.X;
                    PlayerY = (int)value.Y;
                    if (Doc != null && Doc.Map)
                        PlayerRoom = Doc.Project.Screen;
                }
            }
        }

        public bool Markers;
        string placement = "";
        public string Placement
        {
            get
            {
                return placement;
            }

            set
            {
                if (value != "Inspect")
                    ClearObjectFocus();
                placement = value;
            }
        }

        public Action<string> Status;
        public Action Changed;
        public Action<int> ColorPicked;
        public Action<string, int, int, int, int> Place;
        public Action<Exception> Error;
        public Action<BitmapSource> Preview;
        public Action<int, int> Hit;
        public bool Busy
        {
            get
            {
                return previous != null || IsMouseCaptured;
            }
        }

        Drawing D
        {
            get
            {
                return Doc.Data;
            }
        }

        double Z
        {
            get
            {
                return Doc.Zoom;
            }
        }

        double Left
        {
            get
            {
                return Math.Floor((PaneWidth - D.W * Z) * .5 + Doc.PanX);
            }
        }

        double Top
        {
            get
            {
                return Math.Floor((PaneHeight - D.H * Z) * .5 + Doc.PanY);
            }
        }

        Drawing previous;
        bool[] oldMask;
        Point anchor, last, pan;
        readonly List<Point> path = new List<Point>();
        string tool;
        public bool Pressure;
        internal static int PressureSize(int size, double pressure)
        {
            return Math.Max(1, (int)Math.Round(size * Math.Max(0, Math.Min(1, pressure))));
        }

        bool panning, selecting;
        BitmapSource bitmap;
        readonly DrawingBrush checks;
        static Pen PenOf(string hex)
        {
            var p = new Pen(Ui.Brush(hex), 1);
            p.Freeze();
            return p;
        }

        protected override int VisualChildrenCount { get { return 1; } }

        protected override Visual GetVisualChild(int index)
        {
            if (index != 0) throw new ArgumentOutOfRangeException("index");
            return JumpOverlay;
        }

        public Viewport()
        {
            AddVisualChild(JumpOverlay);
            ClipToBounds = true;
            Focusable = true;
            Cursor = Cursors.Cross;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
            var pattern = new DrawingGroup();
            using (var g = pattern.Open())
            {
                g.DrawRectangle(Ui.Brush("#CDD1D5"), null, new Rect(0, 0, 16, 16));
                g.DrawRectangle(Ui.Brush("#B8BEC4"), null, new Rect(0, 0, 8, 8));
                g.DrawRectangle(Ui.Brush("#B8BEC4"), null, new Rect(8, 8, 8, 8));
            }

            checks = new DrawingBrush(pattern)
            {
                TileMode = TileMode.Tile,
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, 16, 16)
            };
            checks.Freeze();
            SizeChanged += (s, e) =>
            {
                if (Doc != null && Doc.Zoom == 0)
                    Fit();
            };
        }

        public void Fit()
        {
            if (ActualWidth < 2 || ActualHeight < 2)
                return;
            splitZoom = 0;
            double fit = Math.Min((PaneWidth - 48) / D.W, (PaneHeight - 48) / D.H);
            Doc.Zoom = Math.Max(.0625, fit < 1 ? fit : Math.Min(64, Math.Floor(fit)));
            Doc.PanX = Doc.PanY = 0;
            Doc.AutoFit = true;
            ZoomChanged();
            Status(Info());
            InvalidateVisual();
        }

        public void Set(Document doc)
        {
            Cancel();
            if (Doc == null || !Doc.Map || !doc.Map || Doc.Project.Root != doc.Project.Root)
                ClearCache();
            else
                Selected.Clear();
            if (Doc != doc) FootRoom = 0;
            Doc = doc;
            Placement = "";
            if (Z == 0 || Doc.AutoFit)
                Fit();
            Refresh();
        }

        public void Refresh()
        {
            sampled = null;
            sampleArt = null;
            bitmap = null;
            DirtyPlanes();
            InvalidateVisual();
        }

        public void Zoom(double factor, Point p)
        {
            double z = Math.Max(.0625, Math.Min(128, factor)), dx = p.X - PaneWidth / 2, dy = p.Y - PaneHeight / 2;
            Doc.PanX = dx - (dx - Doc.PanX) * z / Z;
            Doc.PanY = dy - (dy - Doc.PanY) * z / Z;
            Doc.Zoom = z;
            Doc.AutoFit = false;
            ZoomChanged();
            InvalidateVisual();
            Status(Info());
        }

        public string Info()
        {
            return D.W + " × " + D.H + " px     " + Math.Round(Z * 100) + "%     " + D.Layer.Name + (D.Layer.Cels.Count(p => p == D.Pixels) > 1 ? "    Linked cel" : "");
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (Doc == null || Z <= 0)
                return;
            Point p = e.GetPosition(this);
            if (Jump != null && !Jump.Air && !Jump.Follow && !Busy)
            {
                var pane = At(p);
                if (pane != null && GrabArc(Jump, pane, pane.Pixel(p,1)))
                {
                    Jump.F = Math.Max(1,Math.Min(Jump.Max,Jump.F+Jump.Increment*Math.Sign(e.Delta)));
                    AnalyzeJump();
                    e.Handled = true;
                    return;
                }
            }
            var side = Split ? panes.LastOrDefault(r => r.Doc != Doc && r.Clip.Contains(p)) : null;
            double z = side != null && !SyncViews ? side.Z : Z;
            if (!Busy) Wheel(p, side, z, e.Delta, Keyboard.Modifiers);
            e.Handled = true;
        }

        Point Pixel(Point p)
        {
            int step = D.Layer.Role == "Collision" ? Doc.Project.Step : Snap ? D.Grid : 1;
            return new Point(Math.Floor((p.X - Left) / Z / step) * step, Math.Floor((p.Y - Top) / Z / step) * step);
        }

        bool Inside(Point p)
        {
            return p.X >= 0 && p.X < D.W && p.Y >= 0 && p.Y < D.H;
        }

        int PenSize(MouseEventArgs e)
        {
            if (!Pressure || e.StylusDevice == null || D.Layer.Role == "Collision")
                return Paint.Size;
            var points = e.StylusDevice.GetStylusPoints(this);
            return points.Count == 0 ? Paint.Size : PressureSize(Paint.Size, points[points.Count - 1].PressureFactor);
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (Busy || Doc == null || Z <= 0)
                return;
            Focus();
            gestureButton = e.ChangedButton;
            Point p = e.GetPosition(this);
            anchor = last = Pixel(p);
            if (e.ChangedButton == MouseButton.Middle || Keyboard.IsKeyDown(Key.Space) || Jump == null && Paint.Tool == "Hand")
            {
                independent = Split && !SyncViews ? panes.LastOrDefault(r => r.Doc != Doc && r.Clip.Contains(p)) : null;
                if (independent != null)
                    SplitZoom(independent, p, independent.Z);
                panning = true;
                pan = p;
                Cursor = CanvasCursors.Closed;
                CaptureMouse();
                return;
            }

            if (SampleTool())
            {
                sampling = true;
                CaptureMouse();
                SampleAt(p, true);
                return;
            }
            if (JumpDown(p, e.ChangedButton)) return;
            if (Doc.Map && ShowGuide && !LockGuide && e.ChangedButton == MouseButton.Left &&
                PlayerRoom == Doc.Project.Screen && !(LiveLink.Connected && LiveLink.Matches(Doc)))
            {
                var pane = At(p);
                if (pane != null && pane.Doc == Doc && Player.Contains(pane.Pixel(p, 1)))
                {
                    guideGrab = pane.Pixel(p, 1) - Player.TopLeft;
                    CaptureMouse();
                    return;
                }
            }
            try
            {
                if (Doc.Map)
                {
                    var r = At(p);
                    if (r == null)
                        return;
                    if (r.Doc != Doc)
                    {
                        FocusNeighbor(r);
                        if (r.Candidate || r.Doc != Doc || Split)
                            return;
                        anchor = last = Pixel(p);
                    }
                }

                if (!Inside(anchor))
                    return;
                int x = (int)anchor.X, y = (int)anchor.Y;
                tool = Placement == "" ? Paint.Tool : "Place";


                if (tool == "Place" && Placement == "Inspect")
                {
                    if (e.ClickCount == 2)
                    {
                        OpenInspected(anchor);
                        return;
                    }

                    BeginInspect(anchor);
                    CaptureMouse();
                    return;
                }

                if (tool == "Place")
                {
                    CaptureMouse();
                    return;
                }

                eraseShape = e.ChangedButton == MouseButton.Right && D.Layer.Role == "Collision" && (tool == "Rectangle" || tool == "Ellipse");
                if (!eraseShape && e.ChangedButton == MouseButton.Right)
                    tool = "Secondary";
                path.Clear();
                path.Add(anchor);
                oldMask = Doc.Selection;
                selecting = new[]
                {
                    "Select",
                    "Oval select",
                    "Lasso",
                    "Wand"
                }.Contains(tool);
                Paint.D = D;
                BeginSeams();
                if (tool == "Wand")
                {
                    if (!FloodSeams(x, y, true))
                        Combine(Paint.Flood(x, y, D.Aligned(D.Layer, D.Frame), null));
                    edits.Clear();
                    InvalidateVisual();
                    return;
                }

                if (selecting)
                {
                    CaptureMouse();
                    return;
                }

                if (D.Layer.Locked)
                    throw new InvalidOperationException("The selected layer is locked.");
                if (Doc.Map && D.Layer.Role != "Collision" && !Doc.IsVisible(D.Layer))
                    throw new InvalidOperationException("Show the selected layer and its folder before painting.");
                if (D.Layer.Role == "Collision" && new[]
                {
                    "Gradient",
                    "Shade",
                    "Stamp"
                }.Contains(tool))
                    throw new InvalidOperationException("Choose a terrain brush or an artwork layer.");
                previous = D;
                Doc.Data = D.Snapshot();
                if (tool != "Move")
                {
                    Paint.Start(D, oldMask, D.Layer.Role == "Collision" ? Doc.Project.Step : 1);
                    if (tool == "Fill")
                    {
                        if (FloodSeams(x, y, false))
                        {
                            Finish();
                            return;
                        }

                        var region = Paint.Flood(x, y, previous.Aligned(previous.Layer, previous.Frame), oldMask);
                        for (int i = 0; i < region.Length; i++)
                            if (region[i])
                                Paint.Dot(i % D.W, i / D.W, Paint.Color);
                        Finish();
                        return;
                    }

                    int baseSize = Paint.Size;
                    try
                    {
                        Paint.Size = PenSize(e);
                        Apply(anchor);
                    }
                    finally
                    {
                        Paint.Size = baseSize;
                    }
                }

                CaptureMouse();
                Refresh();
            }
            catch (Exception ex)
            {
                Cancel();
                Error(ex);
            }
        }

        void Combine(bool[] mask)
        {
            var keys = Keyboard.Modifiers;
            bool add = keys.HasFlag(ModifierKeys.Shift), remove = keys.HasFlag(ModifierKeys.Alt);
            if (oldMask != null && (add || remove))
                for (int i = 0; i < mask.Length; i++)
                    mask[i] = add && remove ? oldMask[i] && mask[i] : add ? oldMask[i] || mask[i] : oldMask[i] && !mask[i];
            if (D.Layer.Role == "Collision")
                Align(mask, Doc.Project.Step);
            Doc.Selection = mask.Any(x => x) ? mask : null;
        }

        public static void Align(bool[] mask, int step)
        {
            if (mask == null || step == 1)
                return;
            for (int y = 0; y < 360; y += step)
                for (int x = 0; x < 480; x += step)
                {
                    bool any = false;
                    for (int v = 0; v < step && !any; v++)
                        for (int u = 0; u < step; u++)
                            if (mask[(y + v) * 480 + x + u])
                            {
                                any = true;
                                break;
                            }

                    if (any)
                        for (int v = 0; v < step; v++)
                            for (int u = 0; u < step; u++)
                                mask[(y + v) * 480 + x + u] = true;
                }
        }

        void Apply(Point p)
        {
            if (tool == "Place" && Placement == "Inspect")
            {
                DragInspect(p);
                InvalidateVisual();
                return;
            }

            if (tool == "Move" && MoveSeams((int)(p.X - anchor.X), (int)(p.Y - anchor.Y)))
                return;
            ApplyHere(p);
            if (tool != "Place" && tool != "Move")
                ApplySeams(p);
        }

        void ApplyHere(Point p)
        {
            int x = (int)p.X, y = (int)p.Y, ax = (int)anchor.X, ay = (int)anchor.Y;
            if (tool == "Place")
            {
                InvalidateVisual();
                return;
            }

            if (selecting)
            {
                Combine(Raster.Select(D, tool == "Lasso" ? path : new List<Point> { anchor, p }, tool));
                InvalidateVisual();
                return;
            }

            if (tool == "Move")
            {
                Doc.Data = previous.Snapshot();
                int step = D.Layer.Role == "Collision" ? Doc.Project.Step : 1;
                Doc.Selection = Raster.Transform(D, oldMask, (x - ax) / step * step, (y - ay) / step * step, "Move");
                return;
            }

            if (tool == "Curve")
            {
                Paint.Reset();
                Paint.Curve(anchor, path[path.Count / 2], p);
                return;
            }

            if (new[]
            {
                "Rectangle",
                "Ellipse",
                "Line",
                "Gradient"
            }.Contains(tool))
            {
                Paint.Reset();
                Paint.Shape(ax, ay, x, y, Filled, eraseShape);
                return;
            }

            int color = Paint.Color;
            string brush = Paint.Tool;
            if (tool == "Secondary")
            {
                Paint.Color = Paint.Secondary;
                Paint.Tool = "Pencil";
            }

            try
            {
                Paint.Stroke(path);
            }
            finally
            {
                Paint.Color = color;
                Paint.Tool = brush;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (Doc == null || Z <= 0)
                return;
            var pos = e.GetPosition(this);
            Point p = Pixel(pos);
            if (panning || strokePan)
            {
                PanTo(pos);
                return;
            }

            if (sampling || !Busy && SampleTool() && !Keyboard.IsKeyDown(Key.Space))
            {
                SampleAt(pos, sampling);
                return;
            }
            if (guideGrab.HasValue)
            {
                var pane = At(pos);
                if (pane != null && pane.Doc == Doc)
                {
                    var q = pane.Pixel(pos, 1) - guideGrab.Value;
                    var size=KingBody.For(Doc);
                    PlayerX = Math.Max(-size.Half, Math.Min(480-size.Half, (int)q.X));
                    PlayerY = Math.Max(-size.Height, Math.Min(360-size.Height, (int)q.Y));
                    InvalidateVisual();
                }
                return;
            }
            if (JumpMove(pos)) return;
            RoomPane room = Doc.Map ? At(pos) : null;
            Point at = room == null ? p : room.Pixel(pos, 1);
            CursorX = (int)at.X;
            CursorY = (int)at.Y;
            string tile = D.Layer.Tiles == null || !Inside(at) ? "" : "    Tile " + Math.Max(0, D.Layer.Tiles.At(D.Frame, CursorX, CursorY));
            if (room != null && Inside(at))
            {
                var map = room.Doc.Project;
                // keep the last valid room point while moving up to the Here button
                FootRoom = room.Candidate ? 0 : map.Screen;
                FootX = CursorX;
                FootY = CursorY;
                string detail = "";
                if (D.Layer.Role == "Collision" || CollisionMode != "Off")
                {
                    var cells = TerrainOf(room);
                    if (cells != null)
                    {
                        int c = cells[CursorY * 480 + CursorX];
                        detail = "     cell " + CursorX / map.Step + "," + CursorY / map.Step + "    " + Ui.Hex(c) + "   " + TerrainInk.Describe(c);
                    }
                }

                Status("Room " + map.Screen + (room.Candidate ? "   link preview" : "") + "     " + Math.Round(room.Z * 100) + "%    " + D.Layer.Name + "     " + CursorX + ", " + CursorY + "    world Y " + (CursorY - (map.Screen - 1) * 360) + detail + tile);
            }
            else
                Status(Info() + (Inside(p) ? "      X  " + p.X + "     Y  " + p.Y + tile : ""));
            if (Placement=="Catalog") InvalidateVisual();
            if (!IsMouseCaptured || last == p)
                return;
            p.X = Math.Max(-D.W, Math.Min(D.W * 2, p.X));
            p.Y = Math.Max(-D.H, Math.Min(D.H * 2, p.Y));
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && !selecting)
            {
                if (tool == "Line")
                {
                    double angle = Math.Round(Math.Atan2(p.Y - anchor.Y, p.X - anchor.X) * 4 / Math.PI) * Math.PI / 4, length = (p - anchor).Length;
                    p = anchor + new Vector(Math.Round(Math.Cos(angle) * length), Math.Round(Math.Sin(angle) * length));
                }
                else if (tool == "Rectangle" || tool == "Ellipse")
                {
                    double len = Math.Max(Math.Abs(p.X - anchor.X), Math.Abs(p.Y - anchor.Y));
                    p = anchor + new Vector(Math.Sign(p.X - anchor.X) * len, Math.Sign(p.Y - anchor.Y) * len);
                }
            }

            int baseSize = Paint.Size;
            try
            {
                Paint.Size = PenSize(e);
                last = p;
                path.Add(p);
                Apply(p);
                if (tool == "Rectangle" && D.Layer.Role == "Collision")
                {
                    int step = Doc.Project.Step, w = (int)Math.Abs(p.X - anchor.X) / step + 1, h = (int)Math.Abs(p.Y - anchor.Y) / step + 1;
                    Status(w + " × " + h + " cells    " + w * step + " × " + h * step + " px");
                }
                if (tool != "Place")
                    Refresh();
            }
            catch (Exception ex)
            {
                Cancel();
                Error(ex);
            }
            finally
            {
                Paint.Size = baseSize;
            }
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (IsMouseCaptured && gestureButton != e.ChangedButton) return;
            if (guideGrab.HasValue) { guideGrab = null; ReleaseMouseCapture(); return; }
            if (strokePan) StrokePan(false, e.GetPosition(this));
            if (panning)
            {
                PanTo(e.GetPosition(this));
                panning = false;
                independent = null;
                ReleaseMouseCapture();
                UpdateCursor();
                return;
            }
            if (sampling)
            {
                sampling = false;
                ReleaseMouseCapture();
                UpdateCursor();
                return;
            }
            if (!panning && JumpUp(e.GetPosition(this))) return;
            if (!IsMouseCaptured)
                return;
            bool place = !panning && tool == "Place";
            if (selecting && last == anchor)
            {
                Doc.Selection = null;
                foreach (var other in edits.Keys)
                    other.Selection = null;
            }

            try
            {
                if (place && Placement == "Inspect")
                {
                    EndInspect();
                    place = false;
                }

                Finish();
            }
            catch (Exception ex)
            {
                Cancel();
                Error(ex);
                return;
            }

            if (place)
                try
                {
                    Place(Placement, (int)anchor.X, (int)anchor.Y, (int)Math.Max(0, Math.Min(479, last.X)), (int)Math.Max(0, Math.Min(359, last.Y)));
                }
                catch (Exception ex)
                {
                    Error(ex);
                }
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            guideGrab = null;
            JumpCancel();
            if (previous != null || panning || selecting || inspecting || sampling)
                Cancel();
        }

        void Finish()
        {
            if (previous != null)
            {
                using (Doc.Session == null ? null : Doc.Session.Gesture())
                {
                    Doc.Commit(previous);
                    foreach (var e in edits.Values)
                        if (e.Before != null)
                        {
                            e.Room.Doc.Data.Current = e.Before.Current;
                            e.Room.Doc.Commit(e.Before);
                        }
                }
            }

            edits.Clear();
            inspecting = false;
            previous = null;
            strokePan = eraseShape = panning = selecting = false;
            Cursor = Cursors.Cross;
            ReleaseMouseCapture();
            UpdateCursor();
            Refresh();
            Changed();
        }

        public void Cancel()
        {
            guideGrab = null;
            JumpCancel();
            independent = null;
            strokePan = eraseShape = false;
            sampling = false;
            inspecting = false;
            foreach (var e in edits.Values)
            {
                if (e.Before != null)
                    e.Room.Doc.Data = e.Before;
                e.Room.Doc.Selection = e.Old;
            }

            edits.Clear();
            if (previous != null)
                Doc.Data = previous;
            if (previous != null || selecting)
                Doc.Selection = oldMask;
            previous = null;
            panning = selecting = false;
            Cursor = Cursors.Cross;
            if (IsMouseCaptured)
                ReleaseMouseCapture();
            Refresh();
        }

        BitmapSource Render()
        {
            var visible = D;
            if (Doc.Filtered)
            {
                visible = D.Snapshot();
                foreach (var layer in visible.Layers)
                    layer.Visible = Doc.IsVisible(layer);
            }

            int[] art = visible.Art(D.Frame);
            foreach (var l in D.Layers.Where(l => Doc.IsVisible(l) && l.Role == "Reference"))
            {
                var pixels = D.Display(l, D.Frame);
                for (int i = 0; i < D.Size; i++)
                    art[i] = Drawing.Mix(art[i], pixels[i], l.Opacity, l.Mode);
            }

            if (Onion && D.Count > 1)
            {
                for (int n = -1; n <= 1; n += 2)
                {
                    int f = D.Frame + n;
                    if (f < 0 || f >= D.Count)
                        continue;
                    var cel = visible.Art(f);
                    for (int i = 0; i < D.Size; i++)
                        if (cel[i] >> 24 != 0)
                            art[i] = Drawing.Mix(Drawing.Mix(0, (cel[i] & unchecked((int)0xff000000)) | (n < 0 ? 0xff7357 : 0x53bcff), 90, "Normal"), art[i], 255, "Normal");
                }
            }

            var bitmap = Storage.Bitmap(D.W, D.H, art);
            Preview(bitmap);
            return bitmap;
        }

        protected override void OnRender(DrawingContext g)
        {
            g.DrawRectangle(Ui.Brush("#15171B"), null, new Rect(RenderSize));
            if (Doc == null || Z == 0)
                return;
            var bounds = new Rect(Left, Top, D.W * Z, D.H * Z);
            if (Doc.Map)
            {
                RenderWorld(g);
                PaintJumpOverlay();
            }
            else
            {
                if (bitmap == null)
                    bitmap = Render();
                if (Repeat)
                {
                    g.PushOpacity(.48);
                    for (int j = -1; j < 2; j++)
                        for (int i = -1; i < 2; i++)
                            if (i != 0 || j != 0)
                                g.DrawImage(bitmap, new Rect(Left + i * bounds.Width, Top + j * bounds.Height, bounds.Width, bounds.Height));
                    g.Pop();
                }

                g.DrawRectangle(checks, PenOf("#101114"), bounds);
                g.DrawImage(bitmap, bounds);
                var sprite = new RoomPane
                {
                    Doc = Doc,
                    Bounds = bounds,
                    Z = Z
                };
                if (PixelGrid && Z >= 10)
                    Lines(g, sprite, 1, "#30000000");
                if (Grid)
                    Lines(g, sprite, D.Grid, "#806DA6E4");
                if (Doc.Selection != null)
                    Selection(g, sprite);
            }

            if (Split)
                g.PushClip(new RectangleGeometry(new Rect(0, 0, PaneWidth, PaneHeight)));
            if (Paint.MirrorX || Paint.MirrorY)
            {
                var pen = PenOf("#FDCD63");
                if (Paint.MirrorX)
                    g.DrawLine(pen, new Point(Left + bounds.Width / 2, Top), new Point(Left + bounds.Width / 2, bounds.Bottom));
                if (Paint.MirrorY)
                    g.DrawLine(pen, new Point(Left, Top + bounds.Height / 2), new Point(bounds.Right, Top + bounds.Height / 2));
            }

            foreach (int x in GuideX)
                g.DrawLine(PenOf("#68E0E4"), new Point(Left + x * Z, Top), new Point(Left + x * Z, bounds.Bottom));
            foreach (int y in GuideY)
                g.DrawLine(PenOf("#68E0E4"), new Point(Left, Top + y * Z), new Point(bounds.Right, Top + y * Z));
            DrawPlacement(g);
            if (Placement!="Catalog" && IsMouseCaptured && tool == "Place" && !panning && !inspecting && !sampling)
                g.DrawRectangle(null, PenOf("#FFE287"), new Rect(new Point(Left + anchor.X * Z, Top + anchor.Y * Z), new Point(Left + last.X * Z, Top + last.Y * Z)));
            if (Split)
                g.Pop();
        }

        void Selection(DrawingContext g, RoomPane pane)
        {
            double Left = pane.Bounds.Left, Top = pane.Bounds.Top, Z = pane.Z;
            {
                var pen = new Pen(Brushes.White, 1)
                {
                    DashStyle = DashStyles.Dash
                };
                var black = new Pen(Brushes.Black, 1);
                Action<Point, Point> draw = (a, b) =>
                {
                    g.DrawLine(black, a, b);
                    g.DrawLine(pen, a, b);
                };
                var mask = pane.Doc.Selection;
                for (int i = 0; i < D.Size; i++)
                    if (mask[i])
                    {
                        int x = i % D.W, y = i / D.W;
                        double u = Left + x * Z, v = Top + y * Z;
                        if (u + Z < 0 || u > ActualWidth || v + Z < 0 || v > ActualHeight)
                            continue;
                        if (x == 0 || !mask[i - 1])
                            draw(new Point(u, v), new Point(u, v + Z));
                        if (x == D.W - 1 || !mask[i + 1])
                            draw(new Point(u + Z, v), new Point(u + Z, v + Z));
                        if (y == 0 || !mask[i - D.W])
                            draw(new Point(u, v), new Point(u + Z, v));
                        if (y == D.H - 1 || !mask[i + D.W])
                            draw(new Point(u, v + Z), new Point(u + Z, v + Z));
                    }
            }
        }

        void Lines(DrawingContext g, RoomPane pane, int step, string color)
        {
            double Left = pane.Bounds.Left, Top = pane.Bounds.Top, Z = pane.Z;
            if (Z * step < 3)
                return;
            var pen = PenOf(color);
            for (double x = Left; x <= Left + D.W * Z; x += step * Z)
                if (x >= 0 && x <= ActualWidth)
                    g.DrawLine(pen, new Point(x + .5, Top), new Point(x + .5, Top + D.H * Z));
            for (double y = Top; y <= Top + D.H * Z; y += step * Z)
                if (y >= 0 && y <= ActualHeight)
                    g.DrawLine(pen, new Point(Left, y + .5), new Point(Left + D.W * Z, y + .5));
        }
    }
}
