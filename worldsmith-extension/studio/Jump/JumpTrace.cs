using System;
using System.IO.MemoryMappedFiles;
using System.Threading;
using Wire = WorldsmithExtension.Live.LiveChannel;

namespace WorldsmithExtension.Studio
{
    internal static partial class LiveLink
    {
        internal static bool WatchJump;
        internal static JumpPath LastJump, ShadowJump;
        internal static int JumpHeld, JumpRevision, JumpSerial;
        internal static long JumpIdentity, JumpBuild;
        internal static int JumpAttempt;
        internal static JumpPoint CurrentFeet;
        internal static JumpStart CurrentStart;
        internal static string JumpWarning = "";
        static partial void ClearJump()
        {
            LastJump = ShadowJump = null;
            CurrentFeet = default(JumpPoint);
            CurrentStart = default(JumpStart);
            JumpHeld = JumpRevision = JumpSerial = JumpAttempt = 0;
            JumpIdentity = JumpBuild = 0;
            JumpWarning = "";
        }

        static JumpPoint ReadPose(MemoryMappedViewAccessor data, int address)
        {
            return new JumpPoint
            {
                Room = data.ReadInt32(address),
                X = data.ReadSingle(address + 4),
                Y = data.ReadSingle(address + 8),
                VX = data.ReadSingle(address + 12),
                VY = data.ReadSingle(address + 16),
                Flags = (JumpEvent)data.ReadInt32(address + 20)
            };
        }

        static JumpPath ReadTrace(MemoryMappedViewAccessor data, int start, int count, int held)
        {
            if (count <= 0 || count > Wire.JumpMaxPoints)
                return null;
            var path = new JumpPath
            {
                F = held,
                Launch = 0
            };
            for (int i = 0; i < count; i++)
            {
                var point = ReadPose(data, start + i * Wire.JumpPointStride);
                if (point.Is(JumpEvent.Landing) && path.Impact < 0)
                    path.Impact = i;
                path.Points.Add(point);
            }

            path.Stable = path.Impact >= 0 && count - path.Impact > 3;
            for (int i = path.Impact; path.Stable && i < count; i++)
                path.Stable = path.Points[i].Is(JumpEvent.Supported);
            return path;
        }

        static partial void ReadJump(MemoryMappedViewAccessor data, int attempt)
        {
            data.Write(Wire.JumpWatch, WatchJump ? 1 : 0);
            long identity = data.ReadInt64(Wire.Identity), build = data.ReadInt64(Wire.Build);
            int revision = data.ReadInt32(Wire.Applied);
            if (JumpIdentity != identity || JumpBuild != build || JumpAttempt != attempt || JumpRevision != revision)
            {
                LastJump = ShadowJump = null;
                CurrentFeet = default(JumpPoint);
                JumpHeld = JumpSerial = 0;
                JumpIdentity = identity;
                JumpBuild = build;
                JumpAttempt = attempt;
                JumpRevision = revision;
            }

            int v = data.ReadInt32(Wire.Jump);
            Thread.MemoryBarrier();
            if ((v & 1) != 0 || v == 0 || data.ReadInt32(Wire.JumpAttempt) != attempt || data.ReadInt32(Wire.JumpRevision) != revision)
                return;
            int serial = data.ReadInt32(Wire.JumpSerial), count = data.ReadInt32(Wire.JumpCount), estimate = data.ReadInt32(Wire.JumpEstimate), frames = data.ReadInt32(Wire.JumpFrames);
            var feet = ReadPose(data, Wire.JumpFeet);
            int held = data.ReadInt32(Wire.JumpHeld), code = data.ReadInt32(Wire.JumpCode);
            var start = new JumpStart
            {
                Held = held,
                History = data.ReadInt32(Wire.JumpHistory),
                Flags = data.ReadInt32(Wire.JumpFlags),
                LastScreen = data.ReadInt32(Wire.JumpLastScreen),
                Ticks = data.ReadInt32(Wire.JumpTicks),
                Timer = data.ReadSingle(Wire.JumpTimer),
                AirTime = data.ReadSingle(Wire.JumpAirTime),
                VX = data.ReadSingle(Wire.JumpVx),
                VY = data.ReadSingle(Wire.JumpVy)
            };
            bool same = serial == JumpSerial;
            var actual = same && LastJump != null && LastJump.Points.Count == count ? LastJump : ReadTrace(data, Wire.JumpActual, count, frames);
            var check = same && ShadowJump != null && ShadowJump.Points.Count == estimate ? ShadowJump : ReadTrace(data, Wire.JumpForecast, estimate, frames);
            Thread.MemoryBarrier();
            if (v != data.ReadInt32(Wire.Jump))
                return;
            JumpSerial = serial;
            CurrentFeet = feet;
            CurrentStart = start;
            JumpHeld = held;
            LastJump = actual;
            ShadowJump = check;
            JumpWarning = code == 1 ? "Unsupported native blocks or pose" : code == 2 ? "Native forecast interrupted" : "";
        }
    }
}
