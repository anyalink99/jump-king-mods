using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;
using WorldsmithExtension.Live;
using Wire = WorldsmithExtension.Live.LiveChannel;

namespace WorldsmithExtension.Studio
{
    internal static class LinkChecks
    {
        private static void Check(bool success, string message)
        {
            if (!success)
                throw new Exception(message);
        }

        private static void Reject(Action action)
        {
            try
            {
                action();
            }
            catch (InvalidOperationException)
            {
                return;
            }
            catch (InvalidDataException)
            {
                return;
            }

            throw new Exception("Expected an unavailable live edit.");
        }

        private sealed class MirrorProbe : LiveMirror
        {
            public bool Lost, Closed, Minimized, Disabled;
            public IntPtr Game = new IntPtr(10), Focused;
            public int Released, Registered;
            protected override IntPtr FindWindow(int pid)
            {
                if (Closed)
                    throw new ArgumentException();
                return Game;
            }

            protected override Size ClientSize(IntPtr window)
            {
                return Minimized ? new Size() : new Size(960, 720);
            }

            protected override bool Draw(IntPtr handle, Rect picture)
            {
                return !Lost;
            }

            protected override IntPtr Register(IntPtr host, IntPtr source)
            {
                return Disabled ? IntPtr.Zero : new IntPtr(++Registered);
            }

            protected override void Release(IntPtr handle)
            {
                Released++;
            }

            protected override bool Activate(IntPtr window)
            {
                Focused = window;
                return true;
            }
        }

        private static void Viewport()
        {
            var probe = new MirrorProbe();
            var host = new IntPtr(2);
            var area = new Rect(0, 0, 480, 360);
            Check(probe.Present(1, host, area) == null && probe.Focus() && probe.Focused == probe.Game, "focus belongs to native game");
            probe.Minimized = true;
            Check(probe.Present(1, host, area) != null && probe.Picture.IsEmpty && !probe.Focus(), "release minimized source");
            probe.Minimized = false;
            probe.Lost = true;
            Check(probe.Present(1, host, area) != null && probe.Picture.IsEmpty && probe.Focus(), "external fallback on compositor loss");
            probe.Lost = false;
            Check(probe.Present(1, host, area) == null && probe.Picture == area, "reacquire source");
            probe.Game = new IntPtr(23);
            Check(probe.Present(1, host, area) == null && probe.Focus() && probe.Focused == probe.Game, "handle replacement");
            probe.Closed = true;
            Check(probe.Present(1, host, area) != null && !probe.Focus() && probe.Registered == probe.Released, "game process disappeared");
            probe.Closed = false;
            probe.Disabled = true;
            Check(probe.Present(1, host, area) != null && probe.Focus() && probe.Picture.IsEmpty, "no DWM keeps external input");
            probe.Close();
            LiveLink.FrameW = 1920;
            LiveLink.FrameH = 1080;
            LiveLink.GameX = 240;
            LiveLink.GameY = 0;
            LiveLink.GameW = 1440;
            LiveLink.GameH = 1080;
            LiveLink.CameraX = 10;
            LiveLink.CameraY = -25;
            int x, y;
            foreach (double dpi in new[]
            {
                1,
                1.25,
                1.5,
                2
            }

            )
            {
                var fit = LiveViewport.Fit(new Point(120 * dpi, 250 * dpi), 800 * dpi, 600 * dpi, 1920, 1080);
                var center = new Point(fit.X + fit.Width / 2, fit.Y + fit.Height / 2);
                Check(LiveViewport.Map(center, fit, out x, out y) && x == 230 && y == 205, "camera and DPI mapping");
                Check(!LiveViewport.Map(new Point(fit.X + 1, center.Y), fit, out x, out y), "game letterbox");
                Check(!LiveViewport.Map(new Point(center.X, fit.Y - 1), fit, out x, out y), "dock letterbox");
            }

            var minimized = LiveViewport.Fit(new Point(), 0, 300, 480, 360);
            Check(minimized.IsEmpty && !LiveViewport.Map(new Point(), minimized, out x, out y), "minimized dock");
            Check(!LiveViewport.Fit(new Point(), 320, 500, 480, 360).IsEmpty, "resize after restore");
        }

        private static void Changes()
        {
            var empty = new int[Wire.Pixels];
            var pixels = new int[Wire.Pixels];
            Capabilities needs;
            for (byte code = Tile.Solid; code <= Tile.Quark; ++code)
            {
                pixels[0] = Tile.Color(code);
                var result = LiveLink.Difference(empty, pixels, 1, out needs);
                Check(result[0] == code && needs == Tile.Requires(code), "native material encoding");
            }

            Reject(() => LiveLink.Difference(empty, pixels, 8, out needs));
            pixels[0] = unchecked((int)0xff808080);
            Reject(() => LiveLink.Difference(empty, pixels, 1, out needs));
            int i = 480 * 30 + 30;
            for (byte code = Tile.TopLeft; code <= Tile.BottomRight; code++)
            {
                Array.Clear(pixels, 0, pixels.Length);
                pixels[i] = Tile.Color(code);
                Reject(() => LiveLink.Difference(empty, pixels, 1, out needs));
                bool top = code == Tile.TopLeft || code == Tile.TopRight;
                bool left = code == Tile.TopLeft || code == Tile.BottomLeft;
                pixels[i + (top ? 480 : -480)] = Tile.Color(Tile.Solid);
                pixels[i + (left ? 1 : -1)] = Tile.Color(Tile.Ice);
                var result = LiveLink.Difference(empty, pixels, 1, out needs);
                Check(result[i] == code && needs == (Capabilities.Terrain | Capabilities.Slopes | Capabilities.Materials), "slope encoding");
                var flipped = (int[])pixels.Clone();
                flipped[i + (left ? 1 : -1)] = 0;
                flipped[i + (left ? -1 : 1)] = Tile.Color(Tile.Ice);
                result = LiveLink.Difference(pixels, flipped, 1, out needs);
                Check(result[i] == ((code << 4) | (code ^ 1)), "changed neighbor rotates stationary red tile");
            }
        }

        private static void FrameWakeup(Wire game)
        {
            bool bench = Environment.GetEnvironmentVariable("STUDIO_LINK_BENCH") == "1";
            int count = bench ? 120 : 1, delivered = 0;
            var data = game.Data;
            var dispatcher = Dispatcher.CurrentDispatcher;
            var loop = new DispatcherFrame();
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            timeout.Tick += (s, e) => loop.Continue = false;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var pixels = new int[Wire.Pixels];
            using (var pump = new FramePump(LiveLink.FrameSignal, dispatcher, () =>
            {
                System.Windows.Media.Imaging.BitmapSource image;
                if (!LiveLink.TryFrame(out image)) return;
                delivered++;
                if (LiveLink.FrameNumber == count + 1) loop.Continue = false;
            }))
            {
                var producer = new Thread(() =>
                {
                    for (int id = 2; id <= count + 1; id++)
                    {
                        double due = (id - 2) * 1000.0 / 60;
                        while (clock.Elapsed.TotalMilliseconds < due) Thread.Sleep(1);
                        int slot = Wire.Frames + (id & 1) * Wire.Slot;
                        data.Write(slot, -id);
                        data.Write(slot + 4, 1);
                        data.Write(slot + 8, 2);
                        data.Write(slot + 16, Wire.Now);
                        data.Write(Wire.PoseTime, Wire.Now);
                        data.Write(Wire.GameTime, Wire.Now);
                        Wire.CopyFrame(data, slot, pixels, true);
                        Thread.MemoryBarrier();
                        data.Write(slot, id);
                        data.Write(Wire.Frame, id);
                        game.FrameReady.Set();
                    }
                });
                timeout.Start();
                producer.Start();
                try { Dispatcher.PushFrame(loop); }
                finally { timeout.Stop(); producer.Join(); }
            }
            Check(delivered > 0 && data.ReadInt32(Wire.Consumed) == count + 1, "frame wakes an idle dispatcher without a WPF render tick");
            if (bench) Console.WriteLine("[FRAME] {0}/{1} frames in {2} ms from a 60 Hz producer to WPF bitmap", delivered, count, clock.ElapsedMilliseconds);
            LiveLink.ExternalView();
        }

        private static void TestFrame(Wire game)
        {
            var data = game.Data;
            int slot = Wire.Frames + Wire.Slot;
            data.Write(Wire.Frame, 1);
            data.Write(slot, -1);
            data.Write(slot + 4, 1);
            data.Write(slot + 8, 2);
            data.Write(slot + 16, Wire.Now);
            var charts = new float[] { 2, 240, 360, 1, 0, 0, 1, 0, 3, 240, 0, 1, 0, 0, 1, 0 };
            data.WriteArray(slot + 64, charts, 0, charts.Length);
            System.Windows.Media.Imaging.BitmapSource image;
            Check(!LiveLink.TryFrame(out image), "reject torn frame");
            data.Write(slot, 1);
            Check(LiveLink.TryFrame(out image) && image.PixelWidth == 480, "embedded frame delivered");
            int room, x, y;
            Check(LiveLink.Unproject(110, 340, out room, out x, out y) && room == 2 && x == 110 && y == 160, "camera halfway");
            Check(LiveLink.Unproject(110, 40, out room, out x, out y) && room == 3 && x == 110 && y == 220, "visible neighbor");
            Check(!LiveLink.Unproject(110, 40, out x, out y), "same-room click cannot target neighbor");
            Check(!LiveLink.Unproject(-1, 170, out room, out x, out y), "reject letterbox");
            LiveLink.Dock(new IntPtr(1234));
            Check(Shell.PictureAction(false, 0, false) == Shell.PictureGesture.Ignore &&
                Shell.PictureAction(false, 1, false) == Shell.PictureGesture.Activate &&
                Shell.PictureAction(false, 1, true) == Shell.PictureGesture.Activate &&
                Shell.PictureAction(false, 2, false) == Shell.PictureGesture.Activate &&
                Shell.PictureAction(true, 1, true) == Shell.PictureGesture.Place &&
                Shell.PictureAction(true, 0, false) == Shell.PictureGesture.Relay &&
                Shell.PictureAction(true, 2, false) == Shell.PictureGesture.Relay, "a click only focuses an idle game, the wheel never takes focus");
            LiveLink.Key(32, true);
            LiveLink.Point(110, 40, 1, 0, 120);
            Check(!LiveLink.InputOpen && data.ReadInt32(Wire.PointerSeq) == 0 && data.ReadInt32(Wire.Actions) == 0, "passive view is read only");
            LiveLink.Input(true);
            LiveLink.Point(110, 40, 0, 1, 0);
            Check(LiveLink.InputOpen && data.ReadInt32(Wire.PointerSeq) == 0 && data.ReadByte(Wire.KeyState + 32) == 0,
                "activation mouse-up and earlier keys never reach the game");
            LiveLink.Key(37, true);
            LiveLink.Key(27, true);
            LiveLink.Key(27, false);
            LiveLink.Input(true);
            Check(data.ReadInt32(Wire.Actions) == Wire.Capture && data.ReadByte(Wire.KeyState + 37) == 1 &&
                data.ReadByte(Wire.KeyState + 27) == 2, "leased controls and short Escape tap");
            double u, v;
            var size = new System.Windows.Size(777.6, 583.2);
            Check(!LiveLink.ImagePoint(new System.Windows.Point(size.Width, 0), size, out u, out v) &&
                !LiveLink.ImagePoint(new System.Windows.Point(-0.1, 0), size, out u, out v), "pointer outside bitmap");
            Check(LiveLink.ImagePoint(new System.Windows.Point(110.5 * 1.62, 40.5 * 1.62), size, out u, out v), "fractional image size");
            LiveLink.Point(u, v, 1, 0, 60);
            int generation = data.ReadInt32(Wire.PointerGeneration);
            Check(generation != 0 && data.ReadInt32(Wire.PointerButtons) == 9 && data.ReadInt32(Wire.PointerX) == 110 &&
                data.ReadInt32(Wire.PointerY) == -500 && data.ReadInt32(Wire.PointerLocalY) == 40, "native debug center in neighbor");
            LiveLink.Point(20, 340, 0, 1, 60);
            Check(data.ReadInt32(Wire.PointerButtons) == 8 && data.ReadInt32(Wire.PointerWheel) == 120 &&
                data.ReadInt32(Wire.PointerPress) == 1 && data.ReadInt32(Wire.PointerPressX) == 110 &&
                data.ReadInt32(Wire.PointerPressY) == -500 && data.ReadInt32(Wire.PointerY) == -200, "wheel and quick press survive mouse up");
            LiveLink.ResetPointer();
            Check(data.ReadInt32(Wire.PointerButtons) == 0, "pointer leave releases drag");
            LiveLink.Point(20, 340, 2, 0, -120);
            Check(data.ReadInt32(Wire.PointerGeneration) != generation && data.ReadInt32(Wire.PointerWheel) == -120 &&
                data.ReadInt32(Wire.PointerPress) == 0 && data.ReadInt32(Wire.PointerRightPress) == 1 &&
                (data.ReadInt32(Wire.PointerSeq) & 1) == 0, "reentry starts a fresh wheel and click sequence");
            int revoked = data.ReadInt32(Wire.KeySession);
            data.Write(Wire.InputRevoked, revoked);
            LiveLink.Point(20, 340, 1, 0, 120);
            LiveLink.Input(true);
            Check(!LiveLink.InputOpen && data.ReadInt32(Wire.Actions) == 0 && data.ReadInt32(Wire.PointerWheel) == 0 &&
                data.ReadInt32(Wire.PointerRightPress) == 0 && data.ReadByte(Wire.KeyState + 37) == 0,
                "a withdrawn capture can't be renewed by a frame callback");
            LiveLink.Input(true);
            Check(LiveLink.InputOpen && data.ReadInt32(Wire.KeySession) != revoked, "explicit recapture starts neutral");
            data.Write(Wire.InputTime, Wire.Now - TimeSpan.TicksPerSecond);
            LiveLink.Input(true);
            Check(!LiveLink.InputOpen && data.ReadInt32(Wire.Actions) == 0, "a stalled host can't revive held controls");
            data.Write(Wire.Attempt, 2);
            Check(!LiveLink.PoseFresh && !LiveLink.CanControl && !LiveLink.CanPoint, "attempt boundary drops controls before the next host poll");
            data.Write(Wire.Attempt, 1);
            LiveLink.SuspendView();
            Check(data.ReadInt64(Wire.DockWindow) == 1234 && data.ReadInt64(Wire.Watch) == 0,
                "minimizing Studio releases frame demand without undocking the game");
            LiveLink.ExternalView();
            Check(data.ReadInt64(Wire.DockWindow) == 0 && data.ReadInt32(Wire.Actions) == 0 && data.ReadByte(Wire.KeyState + 37) == 0 &&
                data.ReadInt32(Wire.PointerButtons) == 0 && !LiveLink.CanPoint, "release controls and old transform");
            Check(!LiveLink.TryFrame(out image), "return from mirror waits for a new frame");
            data.Write(slot + 16, Wire.Now - TimeSpan.TicksPerSecond);
            Check(!LiveLink.TryFrame(out image), "reject stale frame");
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

        // unloadable AppDomain keeps LoadFrom from holding a file lock on the temp root
        public sealed class AdapterLoadProbe : MarshalByRefObject
        {
            public bool Blocked(string path)
            {
                try
                {
                    Assembly.LoadFrom(path);
                    return false;
                }
                catch (FileLoadException e)
                {
                    return e.InnerException is NotSupportedException;
                }
            }

            public bool LoadsManifest(string path)
            {
                var shell = Assembly.LoadFrom(path);
                using (var manifest = shell.GetManifestResourceStream("JKRuntime.Manifest"))
                    return shell.GetName().Name == "StudioLive" && manifest != null;
            }
        }

        private static void DownloadedAdapter(string root)
        {
            string bundle = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "mapping", "StudioLive.jkmod");
            string folder = Path.Combine(root, "motw-adapter");
            Directory.CreateDirectory(folder);
            string marked = Path.Combine(folder, "marked.jkmod");
            string staged = Path.Combine(folder, "staged.jkmod");
            File.Copy(bundle, marked);
            byte[] zone = Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n");
            using (var handle = CreateFile(marked + ":Zone.Identifier", 0x40000000u, 0, IntPtr.Zero, 2, 0x80, IntPtr.Zero))
            {
                Check(!handle.IsInvalid, "mark test adapter with Zone.Identifier");
                using (var stream = new FileStream(handle, FileAccess.Write))
                    stream.Write(zone, 0, zone.Length);
            }
            LiveLink.CopyAdapter(marked, staged);
            Check(File.ReadAllBytes(marked).SequenceEqual(File.ReadAllBytes(staged)), "staged adapter bytes match source");
            using (var checkZone = CreateFile(staged + ":Zone.Identifier", 0x80000000u, 1, IntPtr.Zero, 3, 0x80, IntPtr.Zero))
                Check(checkZone.IsInvalid, "staged adapter must drop Zone.Identifier");
            bool overwritten = false;
            try { LiveLink.CopyAdapter(marked, staged); overwritten = true; }
            catch (IOException) { }
            Check(!overwritten, "staging refuses to overwrite an existing adapter");
            // Fusion caches a failed LoadFrom per AppDomain by assembly identity, so probe each file in its own domain
            var markedDomain = AppDomain.CreateDomain("StudioLiveZoneBlocked");
            try
            {
                var probe = (AdapterLoadProbe)markedDomain.CreateInstanceAndUnwrap(typeof(AdapterLoadProbe).Assembly.FullName, typeof(AdapterLoadProbe).FullName);
                Check(probe.Blocked(marked), "Internet-marked adapter must reproduce 0x80131515 in a default AppDomain");
            }
            finally
            {
                AppDomain.Unload(markedDomain);
            }
            var stagedDomain = AppDomain.CreateDomain("StudioLiveZoneStaged");
            try
            {
                var probe = (AdapterLoadProbe)stagedDomain.CreateInstanceAndUnwrap(typeof(AdapterLoadProbe).Assembly.FullName, typeof(AdapterLoadProbe).FullName);
                Check(probe.LoadsManifest(staged), "staged adapter loads cleanly via Assembly.LoadFrom");
            }
            finally
            {
                AppDomain.Unload(stagedDomain);
            }
        }

        public static void Run(string root)
        {
            Changes();
            Viewport();
            DownloadedAdapter(root);
            string stage = Path.Combine(root, "throwaway", "content");
            Directory.CreateDirectory(stage);
            string marker = Path.Combine(root, "throwaway", ".studio-live");
            var drawing = new Drawing(480, 360);
            drawing.Add("Collision", "Collision");
            var doc = new Document(drawing, null)
            {
                Project = new MapProject
                {
                    Root = root,
                    Images = root,
                    Screen = 2,
                    Count = 2,
                    Step = 1
                }
            };
            new ProjectSession(doc);
            try
            {
                LiveLink.Begin(doc, stage, -1, -1);
                Check(File.Exists(Path.Combine(stage, "jk-runtime", "modules", "studio-live", "StudioLive.jkmod")), "test-only module");
                Check(!Directory.Exists(Path.Combine(root, "jk-runtime")), "no project installation");
                using (var game = new Wire(Guid.ParseExact(File.ReadAllText(marker), "N"), false))
                {
                    var data = game.Data;
                    data.Write(Wire.ProcessId, data.ReadInt32(Wire.HostId));
                    data.Write(Wire.Start, data.ReadInt64(Wire.HostStart));
                    data.Write(Wire.PeerIdentity, data.ReadInt64(Wire.Identity));
                    data.Write(Wire.Attempt, 1);
                    data.Write(Wire.Ready, 1);
                    data.Write(Wire.PoseTime, Wire.Now);
                    data.Write(Wire.Features, (int)(Capabilities.Terrain | Capabilities.Position | Capabilities.Frames | Capabilities.Input | Capabilities.Pointer));
                    data.Write(Wire.Screen, 2);
                    data.Write(Wire.GameTime, Wire.Now);
                    data.Write(Wire.MaskVersion, 1);
                    data.Write(Wire.Mask + 12, (byte)1);
                    LiveLink.AutoApply = false;
                    LiveLink.Poll(doc);
                    Check(LiveLink.Connected && LiveLink.Collision.Count(p => p != 0) == 1, "read-only native mask");
                    TestFrame(game);
                    FrameWakeup(game);
                    data.Write(Wire.PoseTime, Wire.Now);
                    doc.Edit(d => d.Write()[30] = unchecked((int)0xff000000));
                    LiveLink.Poll(doc, false);
                    Check(LiveLink.Draft == 0 && LiveLink.Sent == 0, "drag stays local");
                    LiveLink.Poll(doc);
                    Check(LiveLink.Draft > 0 && LiveLink.Sent == 0, "offline draft until explicit apply");
                    doc.Undo(false);
                    LiveLink.Poll(doc);
                    Check(LiveLink.Draft == 0 && !LiveLink.Status.Contains("pending"), "undo before applying stays local");
                    doc.Undo(true);
                    LiveLink.Poll(doc);
                    LiveLink.Apply(doc);
                    int sent = LiveLink.Sent;
                    Check(data.ReadByte(Wire.Payload + 30) == 1 && data.ReadInt32(Wire.Room) == 2, "solid patch");
                    LiveLink.Retry();
                    Check(LiveLink.RetryWaiting, "retry waits on a pending terrain edit");
                    LiveLink.AutoApply = true;
                    doc.Undo(false);
                    LiveLink.Poll(doc);
                    Check(!LiveLink.RetryWaiting && LiveLink.Draft > sent && LiveLink.Sent == sent && LiveLink.Acknowledged == 0, "undo cancels a stale retry");
                    data.Write(Wire.Applied, sent);
                    data.Write(Wire.Receipt, data.ReadInt64(Wire.Digest));
                    data.Write(Wire.Answer, data.ReadInt32(Wire.Sent));
                    LiveLink.Poll(doc);
                    Check(LiveLink.Acknowledged == sent && LiveLink.Sent > sent && data.ReadByte(Wire.Payload + 30) == 16, "inverse patch after acknowledgement");
                    LiveLink.Retry();
                    Wire.Message(data, "changed owner");
                    data.Write(Wire.ConflictRoom, 2);
                    data.Write(Wire.ConflictX, 30);
                    data.Write(Wire.ConflictY, 0);
                    data.Write(Wire.ConflictSize, 1);
                    data.Write(Wire.Receipt, data.ReadInt64(Wire.Digest));
                    data.Write(Wire.Answer, data.ReadInt32(Wire.Sent));
                    LiveLink.Poll(doc);
                    Check(LiveLink.Acknowledged == sent && LiveLink.Status.Contains("changed owner"), "rejection remains pending");
                    Check(!LiveLink.RetryWaiting && LiveLink.ConflictRoom == 2 && LiveLink.ConflictX == 30, "refusal locates the cell and cancels retry");
                    data.Write(Wire.GameTime, 0L);
                    LiveLink.Poll(doc);
                    Check(!LiveLink.Connected && LiveLink.Collision == null && LiveLink.Acknowledged == sent, "disconnect clears stale mask and preserves draft");
                    data.Write(Wire.GameTime, Wire.Now);
                    LiveLink.Poll(doc);
                    Check(LiveLink.Connected && LiveLink.Collision[12] == Tile.Color(Tile.Solid), "restore mask on reconnect");
                    data.Write(Wire.ProcessId, 0);
                    LiveLink.Poll(doc);
                    Check(!LiveLink.Connected && !LiveLink.PoseFresh && LiveLink.Collision == null, "detached peer clears live data");
                    data.Write(Wire.ProcessId, data.ReadInt32(Wire.HostId));
                    data.Write(Wire.PoseTime, Wire.Now);
                    LiveLink.Poll(doc);
                    Check(LiveLink.Connected && LiveLink.PoseFresh, "same owner reattached");
                    doc.Edit(d => d.Write()[30] = Tile.Color(Tile.Ice));
                    Reject(() => LiveLink.Apply(doc));
                    data.Write(Wire.Features, (int)(Capabilities.Terrain | Capabilities.Materials));
                    LiveLink.Poll(doc);
                    LiveLink.Apply(doc);
                    Check(data.ReadByte(Wire.Payload + 30) == (Tile.Solid << 4 | Tile.Ice), "negotiated material patch");
                    Check(data.ReadInt32(Wire.Base) == sent, "retry uses last accepted geometry");
                    data.Write(Wire.ProcessId, 422);
                    LiveLink.Poll(doc);
                    Check(!LiveLink.Connected && LiveLink.Collision == null && LiveLink.Acknowledged == sent, "reject a different process");
                    data.Write(Wire.ProcessId, data.ReadInt32(Wire.HostId));
                    data.Write(Wire.GameTime, Wire.Now);
                    data.Write(Wire.Receipt, data.ReadInt64(Wire.Digest));
                    data.Write(Wire.Answer, data.ReadInt32(Wire.Sent));
                    data.Write(Wire.Applied, LiveLink.Sent);
                    Wire.Message(data, "");
                    LiveLink.Poll(doc);
                    Check(LiveLink.Connected && LiveLink.Acknowledged == LiveLink.Sent, "recover in-flight acknowledgement without resending");
                    int accepted = LiveLink.Acknowledged;
                    data.Write(Wire.Features, (int)(Capabilities.Terrain | Capabilities.Position));
                    LiveLink.Poll(doc);
                    LiveLink.Go(doc, 30, 80);
                    Check(LiveLink.Sent == accepted && LiveLink.Acknowledged == accepted, "teleport is not a geometry revision");
                    data.Write(Wire.Receipt, data.ReadInt64(Wire.Digest));
                    data.Write(Wire.Answer, data.ReadInt32(Wire.Sent));
                    LiveLink.Poll(doc);
                    Check(!LiveLink.Pending && LiveLink.Visible == 0, "accepted edit needs a matching frame");
                    data.Write(Wire.Ready, 0);
                    LiveLink.Poll(doc);
                    Check(!LiveLink.WorldReady && !LiveLink.PoseFresh && LiveLink.Collision == null, "between attempts");
                    data.Write(Wire.Attempt, 2);
                    data.Write(Wire.Ready, 1);
                    LiveLink.Poll(doc);
                    Check(LiveLink.WorldReady && LiveLink.Attempt == 2, "fresh attempt");
                    LiveLink.Stop();
                    Check(!LiveLink.Connected && LiveLink.Active && data.ReadInt32(Wire.Stop) == 1 && File.Exists(marker), "stop keeps ownership through acknowledgement");
                    data.Write(Wire.StopTime, Wire.Now - 16 * TimeSpan.TicksPerSecond);
                    LiveLink.Poll(doc);
                    Check(!LiveLink.Stopping && data.ReadInt32(Wire.Stop) == 0 && LiveLink.Active, "unconfirmed stop expires without orphaning the peer");
                    data.Write(Wire.PoseTime, Wire.Now);
                    LiveLink.Poll(doc);
                    Check(LiveLink.Connected, "reconnect to the same process after an expired stop");
                    LiveLink.Stop();
                    data.Write(Wire.StopAck, 1);
                    LiveLink.Poll(doc);
                    Check(LiveLink.StopAcknowledged && LiveLink.Active, "wait for process exit after ack");
                    LiveLink.Disconnect();
                    Check(!File.Exists(marker), "disconnect retires the token");
                }
                string closing = Path.Combine(root, "closing", "content");
                Directory.CreateDirectory(closing);
                LiveLink.Begin(doc, closing, -1, -1);
                string token = Path.Combine(closing, "..", ".studio-live");
                using (var game = new Wire(Guid.ParseExact(File.ReadAllText(token), "N"), false))
                {
                    var data = game.Data;
                    data.Write(Wire.ProcessId, data.ReadInt32(Wire.HostId));
                    data.Write(Wire.Start, data.ReadInt64(Wire.HostStart));
                    data.Write(Wire.PeerIdentity, data.ReadInt64(Wire.Identity));
                    data.Write(Wire.Attempt, 3);
                    bool received = false;
                    var peer = new Thread(() =>
                    {
                        if (!SpinWait.SpinUntil(() => data.ReadInt32(Wire.Stop) == 1, 2000)) return;
                        received = data.ReadInt32(Wire.StopAttempt) == 3 && Wire.StopValid(data) &&
                            Wire.Fresh(data.ReadInt64(Wire.OwnerTime), 5) && File.Exists(token);
                        data.Write(Wire.StopAck, 1);
                    });
                    peer.Start();
                    LiveLink.CloseTest();
                    peer.Join();
                    Check(received && !LiveLink.Active && !File.Exists(token), "close requests stop before releasing the session");
                }
                string audio = Path.Combine(root, "sparse", "play", "content");
                Directory.CreateDirectory(audio);
                File.WriteAllText(Path.Combine(audio, "..", ".studio-ambience"), "Afloat.xnb");
                LiveLink.Begin(doc, audio, -1, -1);
                using (var game = new Wire(Guid.ParseExact(File.ReadAllText(Path.Combine(audio, "..", ".studio-live")), "N"), false))
                {
                    var data = game.Data;
                    data.Write(Wire.PeerIdentity, data.ReadInt64(Wire.Identity));
                    data.Write(Wire.StockTracks, -1);
                    Wire.Diagnostics(data, "Stock ambience unavailable.");
                    data.Write(Wire.Unsafe, 1);
                    LiveLink.Poll(doc);
                    Check(!LiveLink.Active && LiveLink.Status.Contains("Stock ambience"), "preserve a startup failure after game exit");
                }
            }
            finally
            {
                LiveLink.AutoApply = true;
                LiveLink.Disconnect();
            }
        }
    }
}
