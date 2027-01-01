using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        void EndJump()
        {
            if (View.Jump != null)
                HideInspector();
        }

        void PollJump()
        {
            var j = View.Jump;
            if (j == null)
                return;
            bool live = LiveLink.Connected && LiveLink.Matches(Doc) && LiveLink.PoseFresh;
            var old = j.Actual;
            j.Actual = live ? LiveLink.LastJump : null;
            j.Shadow = live ? LiveLink.ShadowJump : null;
            if (j.Follow)
            {
                if (!live || LiveLink.CurrentFeet.Room == 0)
                {
                    if (j.Valid)
                    {
                        j.Clear();
                        j.Error = "Waiting for live player";
                        j.Update();
                        View.InvalidateVisual();
                    }

                    return;
                }

                var feet = LiveLink.CurrentFeet;
                if (LiveLink.PlayerWidth < 1 || LiveLink.PlayerWidth > 480 || LiveLink.PlayerHeight < 1 || LiveLink.PlayerHeight > 360 || LiveLink.JumpHeld > 0 && !LiveLink.CurrentStart.Active)
                {
                    j.Clear();
                    j.Error = LiveLink.JumpHeld > 0 ? "Charging · " + LiveLink.JumpHeld + "F" : "Unsupported live body dimensions";
                    j.Update();
                    View.InvalidateVisual();
                    return;
                }

                if (!feet.Equals(j.Pin) || LiveLink.JumpHeld != j.Start.Held || !j.Valid && !j.Working)
                {
                    j.Start = LiveLink.CurrentStart;
                    j.Pin = feet;
                    j.Air = !feet.Is(JumpEvent.Supported) && j.Start.Held == 0;
                    View.AnalyzeJump();
                    return;
                }
            }

            if (View.StaleJump() || live && j.Valid && !j.Dragging && (j.Attempt != LiveLink.JumpAttempt || j.Identity != LiveLink.JumpIdentity || j.Revision != LiveLink.JumpRevision))
                View.AnalyzeJump();
            else if (old != j.Actual || live)
            {
                j.Update();
                View.InvalidateVisual();
            }
        }

        static string Sensitivity(JumpTool j)
        {
            if (!j.Sensitive || j.Air)
                return "";
            return string.Join("\n", j.Paths.Where(p => p.Offset != 0 || Math.Abs(Math.Abs(p.Frames-j.Effective)-j.Increment)<.000001).Select(p => (p.Offset == 0 ? p.Frames.ToString("0.#####") + "F" : p.Offset < 0 ? "−1 cell" : "+1 cell") + "   " + (j.Target != null ? (j.Target.Hit(p) ? "hit" : "miss") + "   " : "") + (p.Impact < 0 ? p.Note : "room " + p.Points[p.Impact].Room + ", x " + p.Points[p.Impact].X.ToString("0.#"))));
        }

        void JumpDock()
        {
            RequireMap();
            if (View.Jump != null)
            {
                EndJump();
                return;
            }

            if (View.Busy)
                return;
            Mode("Terrain");
            var j = new JumpTool();
            var content = new StackPanel();
            var source = Ui.Label("", Ui.Text, 13, true);
            var outcome = Ui.Label("", Ui.Text, 13);
            var report = Ui.Label("", Ui.Muted);
            var detail = Ui.Label("", Ui.Text);
            var comparison = Ui.Label("", Ui.Muted);
            var note = Ui.Label("", Ui.Muted);
            var statusLine = Ui.Label("", Ui.Accent, 12, true);
            foreach (var text in new[]
            {
                source,
                outcome,
                report,
                detail,
                comparison,
                note,
                statusLine
            }

            )
            {
                text.TextWrapping = TextWrapping.Wrap;
                text.TextTrimming = TextTrimming.None;
                text.Margin = new Thickness(5, 5, 4, 3);
            }

            var profile = Ui.Grid("* * *", "31");
            Action<int> turn = direction =>
            {
                j.Direction = direction;
                View.AnalyzeJump();
            };
            var left = Ui.Put(profile, B("←", () => turn(-1), "Left"), 0, 0);
            var up = Ui.Put(profile, B("↑", () => turn(0), "Straight up"), 1, 0);
            var right = Ui.Put(profile, B("→", () => turn(1), "Right"), 2, 0);
            var holds = Ui.Grid("36 * 28 72 28", "34");
            var gauge = new Slider
            {
                Minimum = 1,
                Maximum = 35,
                Value = 17,
                TickFrequency = 1,
                SmallChange = 1,
                LargeChange = 5,
                IsSnapToTickEnabled = true,
                VerticalAlignment = VerticalAlignment.Center
            };
            var count = Ui.Entry("17", 70);
            bool millis = false;
            Func<string> value = () => (j.F*(millis ? 17 : 1)).ToString("0.#########");
            bool changing = false;
            Action<double> hold = n =>
            {
                if (changing)
                    return;
                n = Math.Max(1, Math.Min(j.Max, n));
                if (Math.Abs(n-Math.Round(n)) > 1e-8 && !j.Subframe && !j.FromMap) { j.Subframe = true; j.Interval = 0; }
                count.Text = (n*(millis ? 17 : 1)).ToString("0.#########");
                if (n == j.F)
                {
                    j.Update();
                    return;
                }

                j.F = n;
                View.AnalyzeJump();
            };
            gauge.ValueChanged += (s, e) => hold(e.NewValue);
            count.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Up || e.Key == Key.Down)
                {
                    hold(j.F + (e.Key == Key.Up ? j.Increment : -j.Increment));
                    e.Handled = true;
                }

                if (e.Key == Key.Enter)
                {
                    double n;
                    if (JumpTool.Number(count.Text, out n))
                        hold(n/(millis ? 17 : 1));
                    else
                        j.Update();
                    e.Handled = true;
                }
            };
            count.LostKeyboardFocus += (s, e) =>
            {
                double n;
                if (JumpTool.Number(count.Text, out n))
                    hold(n/(millis ? 17 : 1));
                else
                    j.Update();
            };
            holds.PreviewMouseWheel += (s, e) =>
            {
                hold(j.F + Math.Sign(e.Delta)*j.Increment);
                e.Handled = true;
            };
            var unit = B("F", () => {}, "Switch between frames and milliseconds");
            unit.Click += (sender,args) => { millis = !millis; unit.Content = millis ? "ms" : "F"; count.Text = value(); };
            Ui.Put(holds, unit, 0, 0);
            Ui.Put(holds, gauge, 1, 0);
            Ui.Put(holds, B("−", () => hold(j.F - j.Increment), "One step less"), 2, 0);
            Ui.Put(holds, count, 3, 0);
            Ui.Put(holds, B("+", () => hold(j.F + j.Increment), "One step more"), 4, 0);
            var locations = Ui.Grid("* * *", "30");
            var pin = Ui.Put(locations, B("Pin", () =>
            {
                j.Follow = j.PickTarget = j.Air = false;
                j.Pin = default(JumpPoint);
                j.Clear();
                j.Update();
                View.InvalidateVisual();
            }, "Drag on level ground"), 0, 0);
            var player = Ui.Put(locations, B("Player", () =>
            {
                j.Follow = true;
                j.Clear();
                j.Update();
                PollJump();
            }, "Follow current body position and motion"), 1, 0);
            var checkpoint = Ui.Put(locations, B("Checkpoint", () =>
            {
                j.Follow = j.Air = false;
                j.SandDepth = -1;
                j.Contact = "";
                j.Pin = new JumpPoint
                {
                    Room = LiveLink.CheckpointRoom,
                    X = LiveLink.CheckpointX,
                    Y = LiveLink.CheckpointY - (LiveLink.CheckpointRoom - 1) * 360
                };
                View.AnalyzeJump();
            }), 2, 0);
            var targetRow = Ui.Grid("* Auto", "30");
            var target = Ui.Put(targetRow, B("Pick target", () =>
            {
                j.PickTarget = !j.PickTarget;
                j.Update();
                View.Focus();
            }, "Right-click a ledge, then drag an end to resize it"), 0, 0);
            var reset = Ui.Put(targetRow, B("Clear", () =>
            {
                j.Target = null;
                j.PickTarget = false;
                View.AnalyzeJump();
            }), 1, 0);
            var tools = Ui.Grid("* *", "30 30");
            var range = Ui.Put(tools, B("Range ±3F", () =>
            {
                j.Range = !j.Range;
                View.AnalyzeJump();
            }), 0, 0);
            var test = Ui.Put(tools, B("Sensitivity", () =>
            {
                j.Sensitive = !j.Sensitive;
                View.AnalyzeJump();
            }, "±1F, ±1 cell"), 1, 0);
            var reference = Ui.Put(tools, B("Lock path", () =>
            {
                j.Reference = j.Reference == null ? j.Path : null;
                j.Update();
                View.InvalidateVisual();
            }), 0, 1);
            var outline = Ui.Put(tools, B("Hitbox", () =>
            {
                GuideSilhouette.ShowBox = !GuideSilhouette.ShowBox;
                j.Update();
                View.InvalidateVisual();
            }), 1, 1);
            var compare = Ui.Grid("* *", "31");
            var play = Ui.Put(compare, B("Test from pin", () => TestFromPin((int)j.Pin.X, (int)j.Pin.LocalY)), 0, 0);
            var actual = Ui.Put(compare, B("Last jump", () =>
            {
                j.ShowActual = !j.ShowActual;
                j.Update();
                View.InvalidateVisual();
            }, "Read-only trace of the previous jump"), 1, 0);
            var advanced = new StackPanel();
            var quantize = B("Substep…", () =>
            {
                var form = Ui.Ask(this,"Charge interval", "Step", "Free|Half|Quarter|Eighth|1 ms|17 ms|Custom", "Custom (ms)", (j.Interval > 0 ? j.Interval : 1).ToString());
                if (form == null) return;
                double n;
                if (form[0] == "Custom")
                {
                    if (!JumpTool.Number(form[1],out n) || n < .1 || n > 17)
                        throw new InvalidOperationException("Choose 0.1 to 17 ms.");
                }
                else n = form[0] == "Half" ? 8.5 : form[0] == "Quarter" ? 4.25 : form[0] == "Eighth" ? 2.125 : form[0] == "1 ms" ? 1 : form[0] == "17 ms" ? 17 : 0;
                j.FromMap = false;
                j.Subframe = true;
                j.Interval = n;
                View.AnalyzeJump();
            }, "Preview the selected timing without changing game settings");
            var natural = B("Native input", () =>
            {
                j.FromMap = false;
                j.Subframe = false;
                View.AnalyzeJump();
            });
            var config = Ui.Grid("* *", "30");
            Ui.Put(config, natural, 0, 0);
            Ui.Put(config, quantize, 1, 0);
            advanced.Children.Add(config);
            var automatic = B("Use map timing", () =>
            {
                j.Preferences = MapRequirements.ChargeSettings();
                j.FromMap = true;
                View.AnalyzeJump();
            }, "Read charge markers, zones and saved Subframe Charge preferences at the pin");
            advanced.Children.Add(automatic);
            var sandDepth = B("Sand depth…", () =>
            {
                var form = Ui.Ask(this, "Sand placement", "Depth (px)", j.SandDepth.ToString(),
                    "Start", "At depth|Surface", "Advance before hold (ticks)", j.Settle.ToString());
                if (form == null) return;
                int depth = form[1] == "Surface" ? 0 : Ui.Int(form[0], 0, 360);
                int ticks = Ui.Int(form[2], 0, 480);
                int y = (int)j.Pin.LocalY - j.SandDepth + depth;
                string why;
                var exact = JumpLedge.Find(j.Pin.Room, Doc.Project.Step, Viewport.JumpPixels(Doc),
                    (int)j.Pin.X, y, true, out why, j.Width, j.Height, true);
                if (exact == null || exact.Depth != depth || exact.Support == 0)
                    throw new InvalidOperationException("This depth isn't clear in the selected sand column.");
                j.Pin.Y = y - (j.Pin.Room - 1) * 360;
                j.SandDepth = depth;
                j.Contact = "Sand · " + depth + " px deep";
                j.Settle = ticks;
                View.AnalyzeJump();
            }, "Keep the same X and change the depth below the sand surface");
            advanced.Children.Add(sandDepth);
            advanced.Children.Add(B("Placement and handles…", () =>
            {
                var form = Ui.Ask(this,"Jump controls","Placement",j.Free ? "Free|Snap" : "Snap|Free",
                    "Before hold (ticks)",j.Settle.ToString(),"Direction", j.HoldDirection ? "Locked|Drag" : "Drag|Locked",
                    "Platform edges",j.ResizeEnabled ? "Resize|Locked" : "Locked|Resize");
                if (form == null) return;
                j.Settle = Ui.Int(form[1],0,480);
                j.Free = form[0] == "Free";
                j.HoldDirection = form[2] == "Locked";
                j.ResizeEnabled = form[3] == "Resize";
                View.AnalyzeJump();
            }));
            var wind = Ui.Grid("* Auto", "32");
            Ui.Put(wind, Ui.Label("Wind start tick", Ui.Muted), 0, 0);
            var phase = Ui.Put(wind, Ui.Entry("0", 86), 1, 0);
            Action setPhase = () =>
            {
                int n;
                if (int.TryParse(phase.Text, out n) && n >= 0 && n < int.MaxValue - 1024 && n != j.WindTicks)
                {
                    j.WindTicks = n;
                    View.AnalyzeJump();
                }

                phase.Text = j.WindTicks.ToString();
            };
            phase.LostKeyboardFocus += (s, e) => setPhase();
            phase.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    setPhase();
                    e.Handled = true;
                }
            };
            advanced.Children.Add(wind);
            foreach (var control in new FrameworkElement[]
            {
                locations,
                source,
                profile,
                holds,
                tools,
                targetRow,
                report,
                statusLine,
                outcome,
                note,
                detail,
                compare,
                comparison,
                advanced
            }

            )
                content.Children.Add(control);
            Action<Button, bool> light = (button, active) => button.Background = Ui.Brush(active ? Ui.Active : "#343841");
            j.Update = () =>
            {
                if (changing)
                    return;
                changing = true;
                try
                {
                    bool live = LiveLink.Connected && LiveLink.Matches(Doc) && LiveLink.PoseFresh;
                    source.Text = j.PickTarget ? "Select the landing ledge" : j.Pin.Room == 0 ? "Place the feet on a ledge" : "Room " + j.Pin.Room + "    ·    " + j.Pin.X.ToString("0.#") + ", " + j.Pin.LocalY.ToString("0.#") + (j.Air ? "   ·   airborne" : "");
                    light(pin, !j.Follow);
                    light(player, j.Follow);
                    light(target, j.PickTarget);
                    light(left, j.Direction < 0);
                    light(up, j.Direction == 0);
                    light(right, j.Direction > 0);
                    light(range, j.Range);
                    light(test, j.Sensitive);
                    light(outline, GuideSilhouette.ShowBox);
                    light(actual, j.ShowActual && j.Actual != null);
                    light(reference, j.Reference != null);
                    sandDepth.Visibility = !j.Follow && j.Pin.Room == Doc.Project.Screen && j.SandDepth >= 0 ? Visibility.Visible : Visibility.Collapsed;
                    light(automatic, j.FromMap);
                    light(quantize, !j.FromMap && j.Subframe);
                    light(natural, !j.FromMap && !j.Subframe);
                    quantize.Content = !j.Subframe ? "Substep…" : j.Interval == 0 ? "Free" : j.Interval.ToString("0.###") + " ms";
                    gauge.IsSnapToTickEnabled = !j.Subframe;
                    gauge.TickFrequency = gauge.SmallChange = j.Increment;
                    gauge.Maximum = j.Max;
                    gauge.Minimum = j.Follow ? Math.Max(1, Math.Min(j.Max, j.Start.Held)) : 1;
                    gauge.Value = j.F;
                    if (!count.IsKeyboardFocused)
                        count.Text = value();
                    wind.Visibility = j.Cache.Values.Any(a => a.Room.Wind) ? Visibility.Visible : Visibility.Collapsed;
                    player.IsEnabled = live;
                    checkpoint.IsEnabled = live && LiveLink.CheckpointRoom > 0;
                    reference.Content = j.Reference == null ? "Lock path" : "Unlock path";
                    reference.IsEnabled = j.Reference != null || j.Path != null;
                    actual.IsEnabled = j.Actual != null;
                    reset.IsEnabled = j.Target != null;
                    holds.IsEnabled = profile.IsEnabled = test.IsEnabled = range.IsEnabled = !j.Air;
                    target.Content = j.Target == null ? "Pick target" : "Room " + j.Target.Room + "    ·    " + j.Target.Left + "–" + j.Target.Right;
                    play.IsEnabled = j.Pin.Room == Doc.Project.Screen && !j.Air && j.Pin.X >= 0 && j.Pin.X <= 480 && j.Pin.LocalY >= 0 && j.Pin.LocalY <= 360 && j.Path != null && j.Path.Launch >= 0;
                    report.Text = j.Target == null || j.Air ? "" : j.Target.Ranges(j.Paths);
                    statusLine.Text = j.Error != "" ? "Unavailable" : j.Pin.Room == 0 ? "" : j.Path == null ? "Tracing…" : j.Path.Launch < 0 ? "Unavailable" : j.Checked ? "Game checked" : j.Risk != "" ? "Approximate" : "Draft";
                    if (j.Working && j.Path != null)
                        statusLine.Text += "    ·    " + j.Paths.Count + " sampled";
                    outcome.Text = j.Error != "" ? j.Error : j.Path == null ? "" : JumpTool.Outcome(j.Path);
                    var labels = new List<string>();
                    if (j.Path != null && j.Path.Launch >= 0)
                    {
                        if (!j.Air)
                            labels.Add(j.Path.Strength.ToString("0.#%") + " power");
                        if (j.Path.Points.Any(p => p.Is(JumpEvent.Wall)))
                            labels.Add("Wall");
                        if (j.Path.Points.Any(p => p.Is(JumpEvent.Ceiling)))
                            labels.Add("Ceiling");
                        if (j.Path.Points.Any(p => p.Is(JumpEvent.Crossing)))
                            labels.Add("Transition");
                    }

                    if (!j.Follow && j.Contact != "") labels.Add(j.Contact);
                    if (j.FromMap || j.Subframe || Math.Abs(j.F-j.Effective) > .000001)
                        labels.Add(j.Effective.ToString("0.######") + " F · " + (j.Effective*17).ToString("0.####") + " ms");
                    if (j.Adjusting && j.ArcDistance < double.MaxValue) labels.Add(j.ArcDistance.ToString("0.#") + " px away");
                    if (j.Risk != "")
                        labels.Add(j.Risk);
                    note.Text = string.Join("    ·    ", labels);
                    detail.Text = Sensitivity(j);
                    comparison.Text = j.Compare();
                    foreach (var text in new[]
                    {
                        note,
                        detail,
                        comparison,
                        report,
                        outcome,
                        statusLine
                    }

                    )
                        text.Visibility = text.Text == "" ? Visibility.Collapsed : Visibility.Visible;
                }
                finally
                {
                    changing = false;
                }
            };
            ShowInspector("Jump", Ui.Scroll(content), () =>
            {
                View.JumpCancel();
                View.Jump = null;
                View.PaintJumpOverlay();
                LiveLink.WatchJump = false;
                j.Dispose();
                View.InvalidateVisual();
            });
            View.Jump = j;
            LiveLink.WatchJump = true;
            j.Update();
            View.Focus();
            PollJump();
        }
    }

    internal sealed partial class Viewport
    {
        internal readonly DrawingVisual JumpOverlay = new DrawingVisual();
        bool drawnJump;

        internal void PaintJumpOverlay()
        {
            if (Jump == null && !drawnJump) return;
            // keep the room artwork retained while the author scrubs F
            using (var context = JumpOverlay.RenderOpen())
            {
                drawnJump = Jump != null && Doc != null && Doc.Map;
                if (!drawnJump) return;
                foreach (var pane in panes)
                {
                    if (pane.Z <= 0 || !pane.Clip.IntersectsWith(pane.Bounds)) continue;
                    context.PushClip(new RectangleGeometry(Rect.Intersect(pane.Clip, pane.Bounds)));
                    context.PushTransform(new MatrixTransform(pane.Z, 0, 0, pane.Z, pane.Bounds.Left, pane.Bounds.Top));
                    DrawJump(context, pane);
                    context.Pop();
                    context.Pop();
                }
            }
        }

        void CurveJump(DrawingContext g, RoomPane room, JumpPath path, string color, double size, bool pins)
        {
            if (path == null || path.Points.Count == 0)
                return;
            int n = room.Doc.Project.Screen;
            double z = room.Z;
            Func<JumpPoint, Point> local = p => new Point(p.X, p.Y + (n - 1) * 360);
            int start = Math.Max(0, path.Launch);
            var shape = new StreamGeometry();
            var apex = path.Points[start];
            using (var ctx = shape.Open())
            {
                var old = apex;
                ctx.BeginFigure(local(old), false, false);
                for (int i = start + 1; i < path.Points.Count; i++)
                {
                    var p = path.Points[i];
                    if (p.Y < apex.Y)
                        apex = p;
                    if (Math.Abs(p.X - old.X) > 240 || Math.Abs(p.Y - old.Y) > 180)
                        ctx.BeginFigure(local(p), false, false);
                    else
                        ctx.LineTo(local(p), true, false);
                    old = p;
                }
            }

            var ink = Ui.Brush(color);
            var edge = Ui.Brush("#D2111924");
            if (pins)
                g.DrawGeometry(null, new Pen(edge, (size + 2) / z), shape);
            g.DrawGeometry(null, new Pen(ink, size / z), shape);
            if (!pins)
                return;
            var rim = new Pen(edge, 1.3 / z);
            g.DrawEllipse(ink, rim, local(apex), 3.7 / z, 3.7 / z);
            if (path.Launch >= 0)
            {
                g.PushOpacity(.32);
                GuideSilhouette.Pose(g, local(apex), ink, apex.VX < 0, 2);
                g.Pop();
            }

            foreach (var p in path.Points.Where(v => v.Is(JumpEvent.Wall | JumpEvent.Ceiling | JumpEvent.Crossing)))
                g.DrawEllipse(Ui.Brush("#FFBF6B"), rim, local(p), 4 / z, 4 / z);
            if (path.Impact >= 0)
            {
                var p = path.Points[path.Impact];
                var feet = local(p);
                var a = new Point(feet.X - Jump.Width/2, feet.Y);
                var b = new Point(feet.X - Jump.Width/2 + Jump.Width, feet.Y);
                g.DrawLine(new Pen(edge, 5 / z), a, b);
                g.DrawLine(new Pen(ink, 3 / z), a, b);
                g.PushOpacity(.5);
                GuideSilhouette.Pose(g, feet, ink, p.VX < 0, p.Is(JumpEvent.Splat) ? 4 : 0);
                g.Pop();
            }
        }

        internal void DrawJump(DrawingContext g, RoomPane room)
        {
            var j = Jump;
            if (j == null)
                return;
            int n = room.Doc.Project.Screen;
            double z = room.Z;
            if (j.Target != null && j.Target.Room == n)
            {
                var t = j.Target;
                var color = Ui.Brush("#FFD883");
                var a = new Point(t.Left, t.Y);
                var b = new Point(t.Right, t.Y);
                if (j.Resize)
                    g.DrawRectangle(Ui.Brush("#52FFD883"), null, new Rect(t.Left, t.Y, t.Right - t.Left, t.Step));
                g.DrawLine(new Pen(Ui.Brush("#131A22"), 5 / z), a, b);
                g.DrawLine(new Pen(color, 2 / z), a, b);
                foreach (var p in new[]
                {
                    a,
                    b
                }

                )
                    if (j.ResizeEnabled) g.DrawRectangle(color, new Pen(Ui.Brush("#131A22"), 1 / z), new Rect(p.X - 4 / z, p.Y - 4 / z, 8 / z, 8 / z));
            }

            CurveJump(g, room, j.Reference, "#C5CCFF", 1.3, false);
            if (j.ShowActual)
                CurveJump(g, room, j.Actual, "#FBAF75", 2, false);
            if (j.Pin.Room == 0)
                return;
            if (!StaleJump())
            {
                foreach (var p in j.Paths.Where(p => p != j.Path && (j.Range && Math.Abs(j.Effective - p.Frames) <= 3 || j.Sensitive && (p.Offset != 0 || Math.Abs(Math.Abs(j.Effective-p.Frames)-j.Increment)<.000001))))
                    CurveJump(g, room, p, j.Target != null && j.Target.Hit(p) ? "#A4B8E5FF" : "#769DB6CF", 1, false);
                CurveJump(g, room, j.Path, j.Risk == "" ? "#8DE5FE" : "#FFC375", 2.3, true);
            }

            var foot = new Point(j.Pin.X, j.Pin.Y + 360 * (n - 1));
            bool invalid = j.Error != "" || j.Path != null && j.Path.Launch < 0;
            var ink = Ui.Brush(invalid ? "#FF806E" : "#B4F7E0");
            g.PushOpacity(.72);
            GuideSilhouette.Pose(g, foot, ink, j.Direction < 0, j.Air ? (j.Pin.VY < 0 ? 2 : 3) : 1);
            g.Pop();
            if (invalid || GuideSilhouette.ShowBox)
                g.DrawRectangle(null, new Pen(ink, 1 / z), new Rect(foot.X - j.Width/2, foot.Y - j.Height, j.Width, j.Height));
            g.DrawEllipse(ink, new Pen(Ui.Brush("#131A22"), 1 / z), foot, 4 / z, 4 / z);
        }
    }
}
