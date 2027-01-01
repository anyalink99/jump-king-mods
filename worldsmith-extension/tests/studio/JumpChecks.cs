using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        private void CheckJumpPreview(Action<string, int, int> render, string expectedJump)
        {
            if (Doc.Project.Screen != 48)
                throw new InvalidOperationException("Expected room 48.");
            var oldContext = System.Threading.SynchronizationContext.Current;
            var pose = View.Player;
            int playerRoom = View.PlayerRoom;
            bool fit = Doc.AutoFit;
            double x = Doc.PanX, y = Doc.PanY, zoom = Doc.Zoom;
            var style = View.CollisionMode;
            var timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(20)
            };
            try
            {
                System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher));
                JumpDock();
                View.Player = Rect.Empty;
                var jump = View.Jump;
                int[] cells = Viewport.JumpPixels(Doc);
                string reason;
                var floor = JumpLedge.Find(48, Doc.Project.Step, cells, 320, 272, true, out reason);
                jump.Target = JumpLedge.Find(48, Doc.Project.Step, cells, 133, 200, false, out reason);
                if (floor == null || jump.Target == null)
                    throw new InvalidOperationException("Missing snow platforms in room 48. " + reason);
                jump.Pin = new JumpPoint
                {
                    Room = 48,
                    X = 320,
                    Y = floor.Y - 47 * 360
                };
                jump.F = 31;
                jump.Direction = -1;
                jump.Sensitive = true;
                var frame = new DispatcherFrame();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                timer.Tick += (sender, e) =>
                {
                    if (!jump.Working || watch.ElapsedMilliseconds > 18000)
                        frame.Continue = false;
                };
                View.AnalyzeJump();
                timer.Start();
                Dispatcher.PushFrame(frame);
                if (jump.Working || !jump.Target.Hit(jump.Path) || jump.Paths.Count(p => p.Offset == 0) != 35)
                    throw new InvalidOperationException("Room 48 jump scan failed. " + jump.Error + " " + JumpTool.Outcome(jump.Path));
                var hits = jump.Paths.Where(p => p.Offset == 0 && jump.Target.Hit(p));
                var interval = JumpLedge.Intervals(hits.Select(p => p.F));
                if (interval != expectedJump)
                    throw new InvalidOperationException("Snow landing moved to " + interval + "F");
                var workspace = (FrameworkElement)Content;
                workspace.Measure(new Size(1600, 900));
                workspace.Arrange(new Rect(0, 0, 1600, 900));
                workspace.UpdateLayout();
                Doc.PanX = Doc.PanY = 0;
                View.CenterOnZoom(Math.Min((View.ActualWidth - 28) / 480, (View.ActualHeight - 28) / 360));
                render("jump-room", 1600, 900);
                long sweep = watch.ElapsedMilliseconds;
                var landedAt = jump.Path.Points[jump.Path.Impact].X;
                timer.Stop();
                jump.Target = null;
                jump.Sensitive = false;
                var renderTarget = new System.Windows.Media.Imaging.RenderTargetBitmap(
                    (int)View.ActualWidth, (int)View.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                foreach (var range in new[] { false, true })
                {
                    jump.Range = range;
                    var times = new List<double>();
                    var refreshTimes = new List<double>();
                    for (int i = 0; i < 20; ++i)
                    {
                        jump.F = 10 + i;
                        var cycle = new DispatcherFrame();
                        var refresh = jump.Update;
                        jump.Update = () => { refresh(); if (!jump.Working) cycle.Continue = false; };
                        var guard = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                        guard.Tick += (s,e) => cycle.Continue = false;
                        guard.Start();
                        watch.Restart();
                        View.AnalyzeJump();
                        if (jump.Working) Dispatcher.PushFrame(cycle);
                        jump.Update = refresh;
                        guard.Stop();
                        if (jump.Working || jump.Path == null || jump.Paths.Count != (range ? 7 : 1))
                            throw new InvalidOperationException("Failed to refresh the F preview. " + jump.Error);
                        View.UpdateLayout();
                        refreshTimes.Add(watch.Elapsed.TotalMilliseconds);
                        renderTarget.Clear();
                        renderTarget.Render(View.JumpOverlay);
                        times.Add(watch.Elapsed.TotalMilliseconds);
                    }
                    times.Sort();
                    refreshTimes.Sort();
                    Console.WriteLine("[OK] Warm jump through WPF layout · " + (range ? "±3F" : "one F") +
                        " x20 · median " + ((refreshTimes[9]+refreshTimes[10])/2).ToString("F2") + " ms · p95 " + refreshTimes[18].ToString("F2") + " ms");
                    Console.WriteLine("[OK] Warm jump through WPF jump overlay paint · " + (range ? "±3F" : "one F") +
                        " x20 · median " + ((times[9]+times[10])/2).ToString("F2") + " ms · p95 " + times[18].ToString("F2") + " ms");
                }
                Console.WriteLine("[OK] Room 48 · 31F to x " + landedAt + " · " + interval + "F · " + sweep + " ms");
            }
            finally
            {
                timer.Stop();
                EndJump();
                Doc.AutoFit = fit;
                Doc.Zoom = zoom;
                Doc.PanX = x;
                Doc.PanY = y;
                View.Player = pose;
                View.PlayerRoom = playerRoom;
                View.CollisionMode = style;
                UpdateZoom();
                View.InvalidateVisual();
                System.Threading.SynchronizationContext.SetSynchronizationContext(oldContext);
            }
        }
    }

    internal static class JumpChecks
    {
        static void Check(bool success, string title)
        {
            if (!success)
                throw new InvalidOperationException("Jump · " + title);
        }

        internal static void Run()
        {
            var mask = new KingAlpha(new byte[] { 255, 0, 180, 255 }, 2, 2, -13, -31);
            Check(mask.Covers(-13, -31) && !mask.Covers(-12, -31) && mask.Covers(-12, -30), "mask origin, hole and carried gear");
            GuideSilhouette.Select(false, false);
            var body = new Rect(100, 50, 18, 26);
            var facing = new List<bool>();
            for (int y = 28; y < 76; y++)
                for (int x = 85; x < 133; x++)
                    facing.Add(GuideSilhouette.Inside(body, x, y));
            Check(facing.Any(v => v) && facing.Any(v => !v), "installed idle alpha");
            GuideSilhouette.Select(false, true);
            for (int y = 28; y < 76; y++)
                for (int x = 85; x < 133; x++)
                    Check(GuideSilhouette.Inside(body, x, y) == facing[(y - 28) * 48 + 132 - x], "left pose");
            Check(JumpLedge.Intervals(new[] { 16, 18, 19, 22, 23, 24 }) == "16, 18–19, 22–24", "separate intervals");
            var pixels = new int[480 * 360];
            for (int y = 320; y < 328; y++)
                for (int x = 0; x < 408; x++)
                    pixels[y * 480 + x] = unchecked((int)0xff000000);
            string reason;
            var ledge = JumpLedge.Find(1, 8, pixels, 125, 302, true, out reason);
            Check(ledge != null && ledge.Y == 320 && ledge.Right == 408, "snap to surface");
            var edge = JumpLedge.Find(1,8,pixels,416,320,true,out reason);
            Check(edge != null && edge.Support == 1 && JumpLedge.Find(1,8,pixels,417,320,true,out reason) == null, "last foot pixel");
            var sand = (int[])pixels.Clone();
            for (int k = 276; k < 320; k++) sand[k*480+125] = unchecked((int)0xffff6a00);
            Check(JumpLedge.Find(1,8,sand,125,298,true,out reason).Depth == 22, "sand depth");
            var fractional = new JumpTool { F = 17.375, Subframe = true, Interval = 2.125 };
            Check(fractional.Effective == 17.375, "eighth frame");
            fractional.Interval = 4.25;
            Check(fractional.Effective == 17.5 && fractional.F == 17.375, "quantize without changing requested hold");
            var timing = "<Mechanics version='1'><Mechanic id='subframe-charge.timing'><Screens from='1' mode='local'>" +
                "<Parameter name='substep-ms' value='8.5'/></Screens><Zone screen='1' x='120' y='300' width='10' height='12'>" +
                "<Parameter name='substep-ms' value='0.7'/></Zone></Mechanic></Mechanics>";
            var feet = new JumpPoint { Room = 1, X = 125, Y = 320 };
            Check(ChargeProfile.Read(feet,18,26,pixels,null,timing,null) == .7, "charge zone at body center");
            feet.X = 140;
            Check(ChargeProfile.Read(feet,18,26,pixels,null,timing,null) == 0, "native outside charge zone");
            var prefs = "<Settings><Enabled>true</Enabled><QuarterStepCharge>true</QuarterStepCharge><ChargeStep>Millisecond</ChargeStep></Settings>";
            Check(ChargeProfile.Read(feet,18,26,pixels,null,null,prefs) == 1, "saved timing");
            pixels[0] = unchecked((int)0xffad6bd3);
            Check(ChargeProfile.Read(feet,18,26,pixels,null,null,prefs) == 17, "authored on uses ordinary correction");
            pixels[0] = 0;
            var extension = ledge.Resize(pixels, false, 416);
            Check(extension[320 * 480 + 415] != 0 && pixels[320 * 480 + 415] == 0 && extension[328 * 480 + 415] == 0, "resize stages one native row");
            pixels[315 * 480 + 125] = unchecked((int)0xff000000);
            Check(JumpLedge.Find(1, 8, pixels, 125, 318, true, out reason) == null, "head clearance");
            pixels[315 * 480 + 125] = 0;
            var seed = new JumpSeed
            {
                Count = 2,
                Direction = 1,
                Feet = new JumpPoint
                {
                    Room = 1,
                    X = 125,
                    Y = 320
                }
            };
            seed.Rooms.Add(JumpAtlas.Make(1, 8, pixels, null, null));
            seed.Rooms.Add(JumpAtlas.Make(2, 8, new int[480 * 360], null, null));
            var requests = JumpClient.Requests(17, 8, 35, false, true, false, false);
            Check(requests.First().Item1 == 17 && requests.Count() == 5, "selected before sensitivity");
            var completed = new List<JumpPath>();
            string error = "Timeout";
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(8)
            };
            timer.Tick += (s, e) => frame.Continue = false;
            using (var client = new JumpClient())
            {
                timer.Start();
                client.Schedule(seed, requests, completed.Add, why =>
                {
                    error = why;
                    frame.Continue = false;
                });
                Dispatcher.PushFrame(frame);
                timer.Stop();
            }

            Check(error == "" && completed.Count == 5, "worker returned paths: " + error);
            var first = completed[0];
            Check(first.Launch == 18 && Math.Abs(first.Strength - .5f) < .00001 && ledge.Hit(first) && first.Points.Count >= first.Impact + 4, "release tick, level landing and support");
            Check(JumpTool.Divergence(first, first) == -1 && JumpTool.Divergence(first, completed[1]) == 0, "compare launch and first divergence");
            var other = new JumpSeed
            {
                Count = seed.Count,
                Direction = seed.Direction,
                Feet = seed.Feet
            };
            var edited = JumpAtlas.Make(1, 8, pixels, null, null);
            other.Rooms.Add(edited);
            other.Rooms.Add(seed.Rooms[1]);
            edited.Cells[0] = 1;
            Check(JumpClient.Reusable(seed, other, first), "a distant edit keeps the cached flight");
            other.Width = seed.Width = 51;
            edited.Cells[39 * 60 + 12] = 1;
            Check(!JumpClient.Reusable(seed, other, first), "a wide body's left edge invalidates the cached flight");
            edited.Cells[39 * 60 + 12] = 0;
            other.Width = seed.Width = 18;
            edited.Cells[40 * 60 + (int)first.Points[first.Impact].X / 8] = 0;
            Check(!JumpClient.Reusable(seed, other, first), "a removed landing invalidates the cached flight");
            pixels[0] = unchecked((int)0xffd0ff00);
            pixels[472] = unchecked((int)0xff0200ff);
            var metadata = JumpAtlas.Make(1, 8, pixels, null, null);
            Check(metadata.Wind && metadata.WindDirection == -1 && metadata.Intensity == 1 && metadata.Right == 2, "native wind direction and teleport markers");
            Console.WriteLine("[OK] Studio jump · native sheet, alpha, snapping, edge drag, worker, 17F and sensitivity");
        }
    }
}
