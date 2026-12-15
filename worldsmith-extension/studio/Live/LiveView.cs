using System;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WorldsmithExtension.Live;
using Wire = WorldsmithExtension.Live.LiveChannel;

namespace WorldsmithExtension.Studio
{
    internal static partial class LiveLink
    {
        private static long identity, started, checkAt, sentAt, digest, shownAt, resumeAfter;
        private static bool watching, scenePending, terrainPending, queried;
        private static int commandId, alphaVersion, shownRoom, shownRevision;
        private static HashSet<int> lastRooms;
        private static readonly Dictionary<int, int> appliedRooms = new Dictionary<int, int>();
        private static string health = "";
        private static long reportAt;
        private static WriteableBitmap image, spare;
        private static long sampleStart;
        private static int acceptedFrames, editorRate;
        private static readonly int[] pixels = new int[Wire.Pixels];
        private static readonly float[] charts = new float[24], nextCharts = new float[24];
        internal static bool ProcessAlive, WorldReady, Paused, Stopping, StopAcknowledged, Grounded, FacingLeft;
        internal static int Attempt, Visible, Rejected, FrameNumber, CheckpointRoom, CheckpointX, CheckpointY;
        internal static int ConflictRoom, ConflictX, ConflictY, ConflictSize;
        static int retryAttempt, retryRevision;
        internal static bool RetryWaiting { get { return retryRevision > 0; } }
        internal static float VelocityX, VelocityY;
        internal static int AlphaX, AlphaY, AlphaWidth, AlphaHeight;
        internal static byte[] PlayerAlpha;

        internal static bool NeedsRestart { get { return restartPending || (Active && wire.Data.ReadInt32(Wire.Unsafe) != 0); } }
        internal static bool Pending { get { return inFlight != null || scenePending || terrainPending || ArtworkPending || mapPending || NeedsRestart || Draft != Acknowledged; } }
        internal static bool PoseFresh
        {
            get
            {
                if (!Connected || !WorldReady || Stopping || Screen <= 0)
                    return false;
                var data = wire.Data;
                return data.ReadInt32(Wire.Ready) != 0 && data.ReadInt32(Wire.Attempt) == Attempt &&
                    data.ReadInt32(Wire.Unsafe) == 0 && Wire.Age(data.ReadInt64(Wire.PoseTime)) < 500;
            }
        }
        internal static bool HasFrames { get { return Connected && (features & Capabilities.Frames) != 0 && wire.Data.ReadInt32(Wire.FrameError) == 0; } }
        internal static bool FrameFresh { get { return PoseFresh && watching && FrameNumber != 0 && Wire.Age(shownAt) < 400; } }
        internal static bool CanControl { get { return PoseFresh && FrameFresh && HasFrames && (features & Capabilities.Input) != 0 && wire.Data.ReadInt32(Wire.InputError) == 0; } }
        internal static bool InputOpen { get { return CanControl && wire.Capturing && Wire.LiveCapture(wire.Data, Attempt); } }
        internal static bool Controlling { get { return InputOpen && wire.Data.ReadInt32(Wire.Captured) == wire.Data.ReadInt32(Wire.KeySession); } }
        internal static bool CanPoint { get { return PoseFresh && FrameFresh && HasFrames && shownRoom == Screen && shownRevision == Acknowledged &&
            inFlight == null && (features & Capabilities.Position) != 0; } }

        internal static bool OfferEdits { get { return (terrainPending || ArtworkPending) && !oversized && !NeedsRestart && inFlight == null; } }
        internal static bool OfferScene { get { return scenePending && !mapPending && !NeedsRestart && inFlight == null; } }

        internal static string PendingCaption
        {
            get
            {
                if (NeedsRestart) return "Restart game";
                if (oversized) return BatchLimit;
                if (RetryWaiting) return "Retry after r" + retryRevision;
                if (inFlight != null || note.StartsWith("Pending", StringComparison.Ordinal)) return note;
                if (mapPending) return "Reload map";
                if (terrainPending || ArtworkPending || scenePending) return note;
                if (Acknowledged > 0) return (Visible == Acknowledged ? "Visible" : "Applied") + " · r" + Acknowledged;
                return "";
            }
        }

        internal static void Trace(string detail)
        {
            PlayTrace.Event("Live", detail, Screen);
        }

        private static string Age(int field)
        {
            int age = Wire.Age(wire.Data.ReadInt64(field));
            return age == int.MaxValue ? "—" : age + " ms";
        }

        internal static string Diagnosis
        {
            get
            {
                if (!Active) return note;
                var data = wire.Data;
                if (data.ReadInt32(Wire.Unsafe) != 0) return "Rollback or world failure. Restart the test.";
                if (Stopping) return note;
                if (!Connected) return note;
                if (!WorldReady) return "Adapter connected. Waiting for the player.";
                if (!PoseFresh) return "Game updates stalled. Check the game window.";
                if (data.ReadInt32(Wire.FrameError) != 0) return "Frame capture failed. Use the external game window or retry.";
                if (data.ReadInt32(Wire.InputError) != 0) return "Input adapter unavailable. Use the external game window.";
                if (watching && !FrameFresh) return "Waiting for a fresh frame.";
                return Paused ? "Game paused" : "Simulation active";
            }
        }

        internal static string Details
        {
            get
            {
                if (!Active) return note;
                var data = wire.Data;
                return Diagnosis + Environment.NewLine + health + Environment.NewLine + "Adapter v" + Wire.Version + " · PID " + ProcessId + " · attempt " + Attempt +
                    " · " + features + " · stock ambience " + data.ReadInt32(Wire.StockTracks) + Environment.NewLine +
                    "Studio heartbeat " + Age(Wire.OwnerTime) + " · game " + Age(Wire.GameTime) +
                    " · update " + Age(Wire.TickTime) + " · player " + Age(Wire.PoseTime) + Environment.NewLine +
                    "Frame " + FrameNumber + " · " + Age(Wire.FrameTime) + " · " +
                    (data.ReadInt32(Wire.FrameMode) == 3 ? "D3D11 native 480 × 360" :
                        data.ReadInt32(Wire.FrameMode) == 2 ? "D3D11 staging" : data.ReadInt32(Wire.FrameMode) == 1 ? "MonoGame" : "external") +
                    " · " + data.ReadInt32(Wire.FrameCost) + " µs · dropped " + data.ReadInt32(Wire.Dropped) +
                    Environment.NewLine + FrameRates(data) +
                    Environment.NewLine + "Draft " + Draft + " · sent " + Sent + " · accepted " + Acknowledged +
                    " · rejected " + Rejected + " · visible " + Visible + " · command " + commandId +
                    (inFlight == null ? "" : " waiting " + Wire.Age(sentAt) + " ms") + Environment.NewLine + Status +
                    (appliedRooms.Count == 0 ? "" : Environment.NewLine + "Room edits · " +
                        string.Join(", ", appliedRooms.OrderBy(p => p.Key).Select(p => "room " + p.Key + " r" + p.Value +
                            (lastRooms != null && lastRooms.Contains(p.Key) ? " applied" : " visible"))));
            }
        }

        private static string FrameRates(MemoryMappedViewAccessor data)
        {
            int timing = data.ReadInt32(Wire.SleepSuppressed);
            return "Frames/s · game " + data.ReadInt32(Wire.DrawRate) + " · capture " + data.ReadInt32(Wire.CaptureRate) +
                " · editor " + (FrameFresh ? editorRate : 0) +
                " · inactive sleep " + (timing == 0 ? "normal" : "suppressed") +
                " · output " + (timing == 2 ? "Studio only" : "native");
        }

        private static void Report(MemoryMappedViewAccessor data)
        {
            if (Wire.Now < reportAt && data.ReadInt32(Wire.Unsafe) == 0)
                return;
            var status = Wire.Diagnostics(data);
            if (status != health)
            {
                health = status;
                Trace(status);
            }
            if (Wire.Now >= reportAt)
            {
                string rates = FrameRates(data);
                Trace("Heartbeat · host " + Age(Wire.OwnerTime) + " · game " + Age(Wire.GameTime) + " · simulation " +
                    Age(Wire.TickTime) + " · frame " + Age(Wire.FrameTime) + " · input " + (Controlling ? "game" : "editor") +
                    " · " + rates);
                if (watching && WorldReady && FrameNumber != 0)
                    PlayTrace.Performance(rates, data.ReadInt32(Wire.FrameMode), data.ReadInt32(Wire.FrameCost),
                        data.ReadInt32(Wire.Dropped), Wire.Age(data.ReadInt64(Wire.FrameTime)), Controlling);
                reportAt = Wire.Now + (reportAt == 0 ? 2 : 5) * TimeSpan.TicksPerSecond;
            }
        }

        internal static void Reconnect()
        {
            if (!Active || Stopping)
                return;
            checkAt = 0;
            if (inFlight != null)
                wire.Data.Write(Wire.Query, commandId);
            wire.Data.Write(Wire.Watch, Wire.Now);
            Trace("Checking same process and last accepted command");
        }

        internal static void Key(int code, bool down)
        {
            if (InputOpen) wire.Key(code, down);
        }

        internal static void Input(bool capture)
        {
            if (!Active) return;
            var data = wire.Data;
            if (!capture || !CanControl || data.ReadInt64(Wire.DockWindow) == 0 || (wire.Capturing && !InputOpen))
            {
                data.Write(Wire.Actions, 0);
                data.Write(Wire.InputTime, 0L);
                wire.PublishKeys(false);
                ResetPointer();
                return;
            }
            wire.PublishKeys(true);
            data.Write(Wire.InputGeneration, Attempt);
            data.Write(Wire.Actions, Wire.Capture);
            data.Write(Wire.InputTime, Wire.Now);
        }

        private static void ExternalGeometry(MemoryMappedViewAccessor data)
        {
            FrameW = data.ReadInt32(Wire.FrameW);
            FrameH = data.ReadInt32(Wire.FrameH);
            CameraX = data.ReadSingle(Wire.CameraX);
            CameraY = data.ReadSingle(Wire.CameraY);
            GameX = data.ReadInt32(Wire.GameX);
            GameY = data.ReadInt32(Wire.GameY);
            GameW = data.ReadInt32(Wire.GameW);
            GameH = data.ReadInt32(Wire.GameH);
        }

        internal static void Dock(IntPtr window)
        {
            if (Active) wire.Data.Write(Wire.DockWindow, window.ToInt64());
        }

        internal static bool WindowParked { get { return Active && wire.Data.ReadInt32(Wire.WindowParked) != 0; } }

        internal static void ExternalView()
        {
            SuspendView();
            Dock(IntPtr.Zero);
        }

        internal static void SuspendView()
        {
            watching = false;
            ResetRate();
            shownAt = 0;
            resumeAfter = Wire.Now;
            Input(false);
            if (Active)
            {
                wire.Data.Write(Wire.Watch, 0L);
                ExternalGeometry(wire.Data);
            }
        }

        private static void ResetRate()
        {
            sampleStart = 0;
            editorRate = acceptedFrames = 0;
        }

        private static void CountFrame()
        {
            long now = Wire.Now;
            long ticks = now - sampleStart;
            if (sampleStart == 0 || ticks > 2 * TimeSpan.TicksPerSecond)
            {
                sampleStart = now;
                editorRate = acceptedFrames = 0;
                return;
            }
            acceptedFrames++;
            if (ticks < TimeSpan.TicksPerSecond) return;
            editorRate = (int)Math.Round(acceptedFrames * (double)TimeSpan.TicksPerSecond / ticks);
            sampleStart = now;
            acceptedFrames = 0;
        }

        internal static bool TryFrame(out BitmapSource result)
        {
            result = null;
            if (!Active || Stopping)
                return false;
            var data = wire.Data;
            data.Write(Wire.Watch, Wire.Now);
            watching = true;
            if (!PoseFresh)
                return false;
            int id = data.ReadInt32(Wire.Frame);
            if (id <= 0 || (id == FrameNumber && shownAt != 0))
                return false;
            int slot = Wire.Frames + (id & 1) * Wire.Slot;
            if (data.ReadInt32(slot) != id)
                return false;
            Thread.MemoryBarrier();
            int attempt = data.ReadInt32(slot + 4), room = data.ReadInt32(slot + 8), revision = data.ReadInt32(slot + 12);
            long when = data.ReadInt64(slot + 16);
            if (attempt != Attempt || when <= resumeAfter || Wire.Age(when) > 400 || revision != Acknowledged)
                return false;
            data.ReadArray(slot + 64, nextCharts, 0, nextCharts.Length);
            Wire.CopyFrame(data, slot, pixels, false);
            Thread.MemoryBarrier();
            if (data.ReadInt32(slot) != id)
                return false;
            if (image == null)
                image = new WriteableBitmap(480, 360, 96, 96, PixelFormats.Bgra32, null);
            if (!image.TryLock(new Duration(TimeSpan.Zero)))
            {
                // the compositor can still be uploading the last frame. never wait on it with input queued
                if (spare == null) spare = new WriteableBitmap(480, 360, 96, 96, PixelFormats.Bgra32, null);
                if (!spare.TryLock(new Duration(TimeSpan.Zero))) return false;
                var previous = image;
                image = spare;
                spare = previous;
            }
            try
            {
                System.Runtime.InteropServices.Marshal.Copy(pixels, 0, image.BackBuffer, pixels.Length);
                image.AddDirtyRect(new Int32Rect(0, 0, 480, 360));
            }
            finally { image.Unlock(); }
            if (FrameNumber == 0)
                Trace("First embedded frame " + id);
            FrameNumber = id;
            CountFrame();
            data.Write(Wire.Consumed, id);
            shownAt = when;
            shownRoom = room;
            shownRevision = revision;
            nextCharts.CopyTo(charts, 0);
            FrameW = GameW = 480;
            FrameH = GameH = 360;
            GameX = GameY = 0;
            CameraX = charts[1] - 240;
            CameraY = charts[2] - 180;
            if (lastRooms != null)
            {
                lastRooms.Remove(room);
                if (lastRooms.Count == 0)
                    lastRooms = null;
            }
            if (lastRooms == null && revision > Visible)
            {
                Visible = revision;
                Trace("Presented r" + revision + " on frame " + id);
            }
            result = image;
            return true;
        }

        internal static bool Unproject(double sx, double sy, out int x, out int y)
        {
            int room;
            return Unproject(sx, sy, out room, out x, out y) && room == Screen;
        }

        internal static bool Unproject(double sx, double sy, out int room, out int x, out int y)
        {
            room = x = y = 0;
            if (!CanPoint || sx < 0 || sx >= 480 || sy < 0 || sy >= 360)
                return false;
            for (int i = 0; i < charts.Length; i += 8)
            {
                if (charts[i] <= 0) continue;
                double det = charts[i + 3] * charts[i + 6] - charts[i + 4] * charts[i + 5];
                if (Math.Abs(det) < .001) continue;
                double dx = sx - charts[i + 1], dy = sy - charts[i + 2];
                double u = 240 + (dx * charts[i + 6] - dy * charts[i + 5]) / det;
                double v = 180 + (dy * charts[i + 3] - dx * charts[i + 4]) / det;
                if (!(u >= 0 && u < 480 && v >= 0 && v < 360))
                    continue;
                room = (int)charts[i];
                x = (int)u;
                y = (int)v;
                return true;
            }
            return false;
        }

        static partial void ClearJump();

        private static void ClearPose()
        {
            ResetRate();
            ClearJump();
            retryRevision = ConflictRoom = 0;
            Input(false);
            PlayerX = PlayerY = PlayerWidth = PlayerHeight = Screen = 0;
            FrameW = FrameH = GameX = GameY = GameW = GameH = FrameNumber = 0;
            AlphaX = AlphaY = AlphaWidth = AlphaHeight = 0;
            CameraX = CameraY = VelocityX = VelocityY = 0;
            CheckpointRoom = CheckpointX = CheckpointY = 0;
            Collision = null;
            PlayerAlpha = null;
            alphaVersion = maskVersion = -1;
            shownAt = 0;
            resumeAfter = Wire.Now;
            Paused = Grounded = FacingLeft = false;
            features = Capabilities.None;
        }

        private static void ClearLive(string detail)
        {
            // a stale frame or heartbeat doesn't grant native input to a parked game
            if (detail != note || Connected)
                Trace(detail);
            note = detail;
            Connected = WorldReady = false;
            ClearPose();
        }

        private static void ResetTransport()
        {
            ClearPose();
            Dock(IntPtr.Zero);
            if (wire != null)
            {
                wire.StopPulse();
                wire.Data.Write(Wire.Watch, 0L);
                wire.Data.Write(Wire.OwnerTime, 0L);
            }
            image = spare = null;
            resumeAfter = 0;
            reportAt = 0;
            health = "";
            lastRooms = null;
            appliedRooms.Clear();
            Attempt = commandId = Visible = Rejected = 0;
            started = identity = checkAt = 0;
            scenePending = terrainPending = queried = watching = false;
            ProcessAlive = WorldReady = Stopping = StopAcknowledged = false;
        }
    }
}
