using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace WorldsmithExtension.Live
{
    internal enum Command
    {
        Terrain = 1,
        Go,
        Retry,
        Scene,
        Batch,
        Artwork
    }

    [Flags]
    internal enum Capabilities
    {
        None = 0,
        Terrain = 1,
        Position = 2,
        Scene = 4,
        Materials = 8,
        Slopes = 16,
        Frames = 32,
        Input = 64,
        Batch = 128,
        Artwork = 256,
        Pointer = 512
    }

    // one byte per changed pixel. the high nibble is a precondition on the native block
    internal static class Tile
    {
        internal const byte Empty = 0, Solid = 1, Ice = 2, Snow = 3, Sand = 4, Water = 5, NoWind = 6, Quark = 7;
        internal const byte TopLeft = 8, TopRight = 9, BottomLeft = 10, BottomRight = 11, Foreign = 14, Overlap = 15;
        private static readonly int[] colors =
        {
            0xff00ff,
            0,
            0x00ffff,
            0xffff00,
            0xff6a00,
            0x00aaaa,
            0xffffff,
            0xb6ff00,
            0xff0000
        };
        internal static bool Slope(int code)
        {
            return code >= TopLeft && code <= BottomRight;
        }

        internal static byte Parse(int argb)
        {
            if ((argb >> 24) == 0)
                return Empty;
            int index = Array.IndexOf(colors, argb & 0xffffff);
            return index < 0 || (argb >> 24) != -1 ? Foreign : (byte)index;
        }

        internal static int Color(byte code)
        {
            if (code == Empty)
                return 0;
            return unchecked((int)0xff000000) | (code > BottomRight ? 0xeba642 : colors[Slope(code) ? TopLeft : code]);
        }

        internal static Capabilities Requires(int code)
        {
            if (code < Empty || code > BottomRight)
                throw new InvalidDataException("Reload the map for custom collision.");
            return Capabilities.Terrain | (Slope(code) ? Capabilities.Slopes : code > Solid ? Capabilities.Materials : 0);
        }
    }

    // one producer in each direction, no queue to replay after the game disconnects
    internal sealed class LiveChannel : IDisposable
    {
        internal const int Pixels = 480 * 360, Capacity = 4 * 1024 * 1024;
        internal const int Version = 7, Schema = 0, OwnerTime = 8, GameTime = 16, ProcessId = 24, Features = 28;
        internal const int Sent = 32, Base = 36, Action = 40, Room = 44, X = 48, Y = 52, Step = 56, Length = 60;
        internal const int Answer = 64, Applied = 68, Screen = 72, Left = 76, Top = 80, Width = 84, Height = 88;
        internal const int MaskVersion = 92, Stop = 96, ErrorLength = 100, Error = 1024, Mask = 4096, Payload = Mask + Pixels;
        internal const int FrameW = 104, FrameH = 108, GameX = 112, GameY = 116, GameW = 120, GameH = 124;
        internal const int CameraX = 128, CameraY = 132;
        internal const int HostId = 136, HostStart = 144, Start = 152, Identity = 160, PeerIdentity = 168;
        internal const int Attempt = 176, Ready = 180, Paused = 184, Unsafe = 188, Failure = 192, StopAck = 196;
        internal const int TickTime = 200, Deadline = 208, Target = 216, Revision = 220, Digest = 224, Receipt = 232;
        internal const int Query = 240, Replied = 244, CheckRoom = 248, CheckX = 252, CheckY = 256, Facing = 260;
        internal const int Grounded = 264, VelocityX = 268, VelocityY = 272, AlphaX = 276, AlphaY = 280, AlphaW = 284;
        internal const int AlphaH = 288, AlphaVersion = 292, Frame = 296, Dropped = 300, FrameTime = 304;
        internal const int Watch = 312, InputTime = 320, Actions = 328, Captured = 332, FrameCost = 336;
        internal const int FrameError = 340, StopAttempt = 344, PoseTime = 352, Build = 360, InputError = 368;
        internal const int StopTime = 376, ProcessTime = 384, AppliedTime = 392, InputGeneration = 400, InputRevoked = 404, FrameMode = 408, Consumed = 412;
        internal const int ConflictRoom = 416, ConflictX = 420, ConflictY = 424, ConflictSize = 428;
        internal const int StockTracks = 432, WindowParked = 436, DockWindow = 440, Health = 512;
        internal const int PointerSeq = 448, PointerX = 452, PointerY = 456, PointerButtons = 460;
        internal const int PointerWheel = 464, PointerGeneration = 468, PointerPress = 472;
        internal const int DrawRate = 480, CaptureRate = 484, SleepSuppressed = 488;
        internal const int PointerLocalX = 492, PointerLocalY = 496, PointerPressX = 500, PointerPressY = 504, PointerRightPress = 508;
        internal const int Jump = Payload + Capacity, Alpha = Jump + 131072, AlphaCapacity = 256 * 256;
        // shared byte layout for the Jump section read by Studio and written by StudioLive
        internal const int JumpWatch = Jump + 4, JumpAttempt = Jump + 8, JumpRevision = Jump + 12;
        internal const int JumpSerial = Jump + 16, JumpCount = Jump + 20, JumpEstimate = Jump + 24, JumpFrames = Jump + 28;
        internal const int JumpCode = Jump + 32, JumpHeld = Jump + 36, JumpFeet = Jump + 40;
        internal const int JumpHistory = Jump + 64, JumpFlags = Jump + 68, JumpLastScreen = Jump + 72, JumpTicks = Jump + 76;
        internal const int JumpTimer = Jump + 80, JumpAirTime = Jump + 84, JumpVx = Jump + 88, JumpVy = Jump + 92;
        internal const int JumpActual = Jump + 128, JumpMaxPoints = 512, JumpPointStride = 24;
        internal const int JumpForecast = JumpActual + JumpMaxPoints * JumpPointStride;
        internal const int Frames = Alpha + AlphaCapacity, Image = 256, Slot = Image + Pixels * 4;
        internal const int KeySeq = Frames + Slot * 2, KeySession = KeySeq + 4, KeyState = KeySeq + 8;
        internal const int KeyCount = 256, EdgeHead = KeyState + KeyCount, Edges = EdgeHead+8, Slots=64, Size = Edges+Slots*16;
        private readonly long[] edges = new long[Slots*2];
        private int head;
        internal const int Capture = 1;
        private readonly byte[] keys = new byte[KeyCount];
        private bool capturing, keyChange;
        private int keySession;
        internal bool Capturing { get { return capturing; } }

        internal static bool LiveCapture(MemoryMappedViewAccessor data, int attempt)
        {
            int session = data.ReadInt32(KeySession);
            return (session & 1) != 0 && session != data.ReadInt32(InputRevoked) &&
                (data.ReadInt32(Actions) & Capture) != 0 && data.ReadInt32(InputGeneration) == attempt &&
                data.ReadInt64(DockWindow) != 0 && Age(data.ReadInt64(InputTime)) <= 250;
        }
        internal readonly MemoryMappedViewAccessor Data;
        internal readonly EventWaitHandle FrameReady;
        private readonly MemoryMappedFile memory;
        private readonly Mutex gate;
        private volatile bool disposed;
        private Timer pulse;
        internal volatile bool Overdue;

        internal void Key(int code, bool down)
        {
            if (!capturing || code <= 0 || code >= KeyCount || (keys[code] % 2 == 1) == down) return;
            // odd means held. a whole tap between two game polls still changes the counter
            int slot=(head++ & (Slots-1))*2;
            edges[slot] = Stopwatch.GetTimestamp();
            edges[slot+1] = down ? code : -code;
            keys[code] = unchecked((byte)(keys[code] + 1));
            keyChange = true;
        }

        internal void PublishKeys(bool capture)
        {
            if (capturing != capture)
            {
                capturing = capture;
                Array.Clear(keys, 0, keys.Length);
                head=0;
                Array.Clear(edges,0,edges.Length);
                // odd sessions start a new capture, even sessions invalidate every previous gesture
                keySession = unchecked(keySession + 1);
                keyChange = true;
            }
            if (!keyChange) return;
            int seq = (Data.ReadInt32(KeySeq) + 1) | 1;
            Data.Write(KeySeq, seq);
            Thread.MemoryBarrier();
            Data.Write(KeySession, keySession);
            Data.WriteArray(KeyState, keys, 0, keys.Length);
            Data.Write(EdgeHead,head);
            Data.WriteArray(Edges,edges,0,edges.Length);
            Thread.MemoryBarrier();
            Data.Write(KeySeq, seq + 1);
            keyChange = false;
        }

        // desktop CLR copies WriteArray one element at a time. keep the view pinned for one full frame
        internal static void CopyFrame(MemoryMappedViewAccessor data, int slot, int[] pixels, bool publish)
        {
            if ((slot != Frames && slot != Frames + Slot) || pixels.Length != Pixels ||
                data.Capacity < slot + Slot || (publish ? !data.CanWrite : !data.CanRead))
                throw new InvalidDataException("Invalid Studio frame buffer.");
            var handle = data.SafeMemoryMappedViewHandle;
            bool held = false;
            try
            {
                handle.DangerousAddRef(ref held);
                var address = IntPtr.Add(handle.DangerousGetHandle(), checked((int)data.PointerOffset + slot + Image));
                if (publish) Marshal.Copy(pixels, 0, address, Pixels);
                else Marshal.Copy(address, pixels, 0, Pixels);
            }
            finally { if (held) handle.DangerousRelease(); }
        }

        internal void StartPulse(bool host)
        {
            if (pulse != null)
                return;
            pulse = new Timer(delegate
            {
                if (disposed)
                    return;
                long now = Now;
                Data.Write(host ? OwnerTime : GameTime, now);
                if (host)
                {
                    int sent = Data.ReadInt32(Sent);
                    long deadline = Data.ReadInt64(Deadline);
                    Overdue = sent != Data.ReadInt32(Answer) && deadline > 0 && now > deadline;
                    if (Overdue)
                        Data.Write(Query, sent);
                }
            }, null, 0, 250);
        }

        internal void StopPulse()
        {
            if (pulse == null)
                return;
            using (var ended = new ManualResetEvent(false))
                if (pulse.Dispose(ended))
                    ended.WaitOne();
            pulse = null;
        }
        internal LiveChannel(Guid id, bool create)
        {
            string name = @"Local\WorldsmithStudio." + id.ToString("N");
            try
            {
                memory = create ? MemoryMappedFile.CreateNew(name, Size) : MemoryMappedFile.OpenExisting(name);
                gate = create ? new Mutex(false, name + ".gate") : Mutex.OpenExisting(name + ".gate");
                Data = memory.CreateViewAccessor(0, Size);
                if (create)
                {
                    Data.Write(Schema, Version);
                    using (var host = Process.GetCurrentProcess())
                    {
                        Data.Write(HostId, host.Id);
                        Data.Write(HostStart, host.StartTime.ToUniversalTime().Ticks);
                    }
                    Data.Write(OwnerTime, Now);
                }
                else if (Data.ReadInt32(Schema) != Version)
                    throw new InvalidDataException("Incompatible Studio link. Restart Studio and rebuild the test.");
                FrameReady = create ? new EventWaitHandle(false, EventResetMode.AutoReset, name + ".frame") :
                    EventWaitHandle.OpenExisting(name + ".frame");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // never wait on the other process from the gameplay loop
        internal bool Try(Action<MemoryMappedViewAccessor> action, int timeout = 0)
        {
            if (disposed)
                return false;
            try
            {
                if (!gate.WaitOne(timeout))
                    return false;
            }
            catch (AbandonedMutexException)
            {
                gate.ReleaseMutex();
                throw new IOException("Studio link lost during an update.");
            }

            try
            {
                action(Data);
                return true;
            }
            finally
            {
                gate.ReleaseMutex();
            }
        }

        // stopwatch uses the shared Windows performance counter, unaffected by clock adjustments
        internal static long Now { get { return (long)(Stopwatch.GetTimestamp() * ((double)TimeSpan.TicksPerSecond / Stopwatch.Frequency)); } }
        internal static int Age(long time)
        {
            long elapsed = Now - time;
            return time <= 0 || elapsed < 0 ? int.MaxValue : (int)Math.Min(int.MaxValue, elapsed / TimeSpan.TicksPerMillisecond);
        }

        internal static bool Alive(int id, long started)
        {
            if (id <= 0 || started <= 0)
                return false;
            try
            {
                using (var p = Process.GetProcessById(id))
                    return !p.HasExited && p.StartTime.ToUniversalTime().Ticks == started;
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }

        internal static long Hash(byte[] bytes)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToInt64(hash.ComputeHash(bytes), 0);
        }

        internal static long Fingerprint(string root, long build)
        {
            string path = Path.GetFullPath(root).TrimEnd('\\', '/').ToUpperInvariant();
            string map = Path.Combine(root, "level_settings.xml");
            long settings = File.Exists(map) ? Hash(File.ReadAllBytes(map)) : 0;
            return Hash(Encoding.UTF8.GetBytes(path + "|" + build.ToString("x16") + "|" + settings.ToString("x16")));
        }

        internal static long CommandHash(MemoryMappedViewAccessor data, int id, byte[] payload)
        {
            unchecked
            {
                long code = data.ReadInt64(Identity) ^ id;
                foreach (int field in new[] { Target, Base, Revision, Action, Room, X, Y, Step, Length })
                    code = code * 1000003 ^ data.ReadInt32(field);
                return code * 1000003 ^ (payload == null ? 0 : Hash(payload));
            }
        }

        internal static void Submit(MemoryMappedViewAccessor data, int id, int attempt, int revision, byte[] payload)
        {
            int length = payload == null ? 0 : payload.Length;
            if (length > Capacity)
                throw new InvalidDataException("Change exceeds the live buffer. Rebuild the test.");
            data.Write(Target, attempt);
            data.Write(Revision, revision);
            data.Write(Length, length);
            if (length != 0)
                data.WriteArray(Payload, payload, 0, length);
            data.Write(Digest, CommandHash(data, id, payload));
            data.Write(Deadline, Now + 4 * TimeSpan.TicksPerSecond);
            data.Write(Sent, id);
        }

        internal static bool Fresh(long ticks, int seconds)
        {
            long now = Now;
            return ticks > 0 && ticks <= now && ticks > now - seconds * TimeSpan.TicksPerSecond;
        }

        internal static bool StopValid(MemoryMappedViewAccessor data)
        {
            // Steam may still be starting the game when the user cancels
            return Fresh(data.ReadInt64(StopTime), data.ReadInt32(StopAttempt) == 0 ? 90 : 15);
        }

        internal static void Diagnostics(MemoryMappedViewAccessor data, string message)
        {
            var bytes = Encoding.UTF8.GetBytes(message);
            int length = Math.Min(bytes.Length, Error - Health);
            data.WriteArray(Health, bytes, 0, length);
            data.Write(Failure, length);
        }

        internal static string Diagnostics(MemoryMappedViewAccessor data)
        {
            int length = data.ReadInt32(Failure);
            if (length <= 0 || length > Error - Health)
                return "";
            byte[] bytes = new byte[length];
            data.ReadArray(Health, bytes, 0, length);
            return Encoding.UTF8.GetString(bytes);
        }

        internal static void Message(MemoryMappedViewAccessor data, string message)
        {
            byte[] text = Encoding.UTF8.GetBytes(message ?? "");
            int count = Math.Min(Mask - Error, text.Length);
            data.WriteArray(Error, text, 0, count);
            data.Write(ErrorLength, count);
        }

        internal static string Message(MemoryMappedViewAccessor data)
        {
            int length = data.ReadInt32(ErrorLength);
            if (length < 0 || length > Mask - Error)
                throw new InvalidDataException("Invalid Studio message.");
            byte[] text = new byte[length];
            data.ReadArray(Error, text, 0, length);
            return Encoding.UTF8.GetString(text);
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            StopPulse();
            if (FrameReady != null)
                FrameReady.Dispose();
            if (Data != null)
                Data.Dispose();
            if (memory != null)
                memory.Dispose();
            if (gate != null)
                gate.Dispose();
        }
    }
}
