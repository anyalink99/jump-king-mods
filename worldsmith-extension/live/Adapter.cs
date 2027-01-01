using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml;
using JKRuntime;
using JKRuntime.Gameplay;
using JKRuntime.Modules;
using JumpKing;
using JumpKing.API;
using JumpKing.BodyCompBehaviours;
using JumpKing.Controller;
using JumpKing.GameManager;
using JumpKing.Level;
using Microsoft.Xna.Framework;
using WorldsmithExtension.Live;
using Wire = WorldsmithExtension.Live.LiveChannel;

// StudioLive carries its own protocol version (>= 1.1 required by LiveLink), independent of Worldsmith Extension's release version
[assembly: AssemblyVersion("1.6.1.0")]
namespace God
{
    [RuntimeModule("studio.live", "Worldsmith Studio test")]
    public static partial class Entry
    {
        internal static string Status;
        private static Session current;
        private static JumpKing.Player.PlayerEntity player;
        private static readonly Marker marker = new Marker();
        private sealed class Marker : IBodyCompBehaviour
        {
            public bool ExecuteBehaviour(BehaviourContext context)
            {
                return true;
            }
        }

        private static bool TestPath(out string root)
        {
            root = Path.GetFullPath(Game1.instance.contentManager.root).TrimEnd('\\', '/');
            var args = Environment.GetCommandLineArgs();
            int debug = Array.FindIndex(args, a => a.Equals("-debug", StringComparison.OrdinalIgnoreCase));
            return debug >= 0 && debug + 1 < args.Length && string.Equals(root, Path.GetFullPath(args[debug + 1]).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }

        private static bool TestToken(string root, out Guid id)
        {
            id = Guid.Empty;
            string markerPath = Path.Combine(root, "..", ".studio-live");
            return File.Exists(markerPath) && new FileInfo(markerPath).Length <= 80 && Guid.TryParseExact(File.ReadAllText(markerPath), "N", out id);
        }

        [OnWorldReady]
        public static void Prepare(RuntimeScope scope)
        {
            string root;
            Guid id;
            if (!TestPath(out root))
                return;
            InstallAmbience(scope, root);
            if (!TestToken(root, out id))
                return;
            try
            {
                var channel = scope.Own(new Wire(id, false));
                if (!Wire.Fresh(channel.Data.ReadInt64(Wire.OwnerTime), 15))
                    return;
                current = scope.Own(new Session(root, channel, false));
                scope.Defer(delegate
                {
                    End();
                    current = null;
                });
                var patches = scope.Own(new OwnedPatches("studio.live"));
                patches.Add(typeof(Game1).GetMethod("Update", OwnedPatches.Members), prefix: Patch("CheckExit"), priority: 800);
                patches.Add(typeof(ControllerManager).GetMethod("Update"), postfix: typeof(Entry).GetMethod("Tick", OwnedPatches.Members), priority: 0);
                InstallView(patches);
                current.MaintainView();
                InstallPointer(patches);
            }
            catch (Exception error)
            {
                if (current != null)
                    current.Fault(error);
                Console.WriteLine("[Studio] Link unavailable: " + error.GetBaseException().Message);
            }
        }

        [OnLevelStart]
        public static void Start(ModuleContext context)
        {
            if (current == null || !current.Available || GameLoop.m_player == null)
                return;
            if (ReferenceEquals(player, GameLoop.m_player))
                return;
            End();
            player = GameLoop.m_player;
            try
            {
                current.Begin();
                RunModifiers.Register(player.m_body, marker);
                context.Track(new Attempt { Owner = player, Link = current, Generation = current.Generation });
            }
            catch (Exception error)
            {
                current.Fault(error);
                End();
                throw;
            }
        }

        private sealed class Attempt : IDisposable
        {
            internal JumpKing.Player.PlayerEntity Owner;
            internal Session Link;
            internal int Generation;

            public void Dispose()
            {
                if (ReferenceEquals(Owner, player) && ReferenceEquals(Link, current) && Generation == Link.Generation)
                    End();
            }
        }

        [OnLevelEnd]
        public static void End()
        {
            var leaving = player;
            player = null;
            if (current != null)
                current.End();
            if (leaving != null)
                RunModifiers.Remove(leaving.m_body, marker);
        }

        private static void CheckExit()
        {
            if (current == null)
                return;
            try { current.CheckExit(); current.MaintainView(); }
            catch (Exception error) { current.Fault(error); }
        }

        private static void Tick()
        {
            if (current == null)
                return;
            try
            {
                if (player != null && !ReferenceEquals(player, GameLoop.m_player))
                    End();
                current.Tick();
            }
            catch (Exception error)
            {
                current.Fault(error);
            }
        }
    }

    internal sealed partial class Session : IDisposable
    {
        private readonly LiveTerrain terrain = new LiveTerrain();
        private readonly LiveArtwork artwork = new LiveArtwork();
        private readonly Wire wire;
        private readonly string root;
        private readonly int pid, host;
        private readonly long identity, started, hostStarted;
        private readonly MethodInfo reload;
        private int applied, sequence, checkpointRoom, checkpointX, checkpointY;
        private int maskRoom, maskVersion, attempt;
        internal int Generation { get { return attempt; } }
        internal bool Available { get { return !invalid && !closing; } }
        private IBlock[] maskBlocks;
        private bool closing, ready, invalid, paused;
        private long publishAt, diagnosticsAt;
        private string lastMessage;
        private CellConflict conflict;
        private long lastDigest;

        internal Session(string root, Wire wire, bool active = true)
        {
            this.root = root;
            this.wire = wire;
            using (var process = Process.GetCurrentProcess())
            {
                pid = process.Id;
                started = process.StartTime.ToUniversalTime().Ticks;
            }
            host = wire.Data.ReadInt32(Wire.HostId);
            hostStarted = wire.Data.ReadInt64(Wire.HostStart);
            identity = Wire.Fingerprint(root, wire.Data.ReadInt64(Wire.Build));
            if (!Wire.Alive(host, hostStarted) || identity != wire.Data.ReadInt64(Wire.Identity))
                throw new InvalidDataException("Stale Studio process or map. Rebuild the test.");
            var mme = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("MegaMappingExpansion.ModEntry", false)).FirstOrDefault(t => t != null);
            if (mme != null)
                reload = mme.GetMethod("Reload", BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(string) }, null);
            if (!wire.Try(data =>
            {
                if (data.ReadInt32(Wire.ProcessId) != 0 && !Owned(data))
                    throw new InvalidDataException("Another process owns this Studio test.");
                data.Write(Wire.ProcessId, pid);
                data.Write(Wire.Start, started);
                data.Write(Wire.PeerIdentity, identity);
                attempt = data.ReadInt32(Wire.Attempt);
                sequence = data.ReadInt32(Wire.Answer);
                if (data.ReadInt32(Wire.Applied) != 0 || data.ReadInt32(Wire.Unsafe) != 0)
                    Fault(new InvalidOperationException("The previous world was unloaded. Restart the test."));
                data.Write(Wire.Ready, 0);
                data.Write(Wire.PoseTime, 0L);
                data.Write(Wire.FrameTime, 0L);
                data.Write(Wire.WindowParked, 0);
                data.Write(Wire.Frame, 0);
                data.Write(Wire.Consumed, 0);
                data.Write(Wire.GameTime, Wire.Now);
            }, 200))
                throw new IOException("Studio is busy. Restart the test.");
            wire.StartPulse(false);
            if (active)
                Begin();
        }

        private bool Owned(MemoryMappedViewAccessor data)
        {
            return data.ReadInt32(Wire.Schema) == Wire.Version && data.ReadInt32(Wire.ProcessId) == pid &&
                data.ReadInt64(Wire.Start) == started && data.ReadInt64(Wire.Identity) == identity &&
                data.ReadInt32(Wire.HostId) == host && data.ReadInt64(Wire.HostStart) == hostStarted;
        }

        internal void Begin()
        {
            if (ready)
                End();
            checkpointRoom = 0;
            maskBlocks = null;
            publishAt = diagnosticsAt = 0;
            attempt++;
            ready = true;
            wire.Data.Write(Wire.Attempt, attempt);
        }

        internal void End()
        {
            if (ready) firstUpdate = firstDraw = null;
            ready = false;
            wire.Data.Write(Wire.Ready, 0);
            wire.Data.Write(Wire.PoseTime, 0L);
            wire.Data.Write(Wire.Features, 0);
            wire.Data.Write(Wire.FrameTime, 0L);
            readback.Reset();
            Release();
        }

        internal void Fault(Exception error)
        {
            if (invalid)
                return;
            invalid = true;
            UpdateWindow(IntPtr.Zero, IntPtr.Zero);
            Release();
            wire.Data.Write(Wire.Unsafe, 1);
            Wire.Diagnostics(wire.Data, "Adapter failure · " + error.GetBaseException().GetType().Name);
            wire.Data.Write(Wire.Ready, 0);
            Console.WriteLine("[Studio] Needs restart: " + error.GetBaseException().Message);
        }

        partial void SampleJump(MemoryMappedViewAccessor data, int attempt);

        // the controller can stop ticking during teardown and while there isn't a player
        internal bool CheckExit()
        {
            var data = wire.Data;
            if (!closing && data.ReadInt32(Wire.Stop) == 1 && data.ReadInt32(Wire.StopAck) == 0 &&
                Owned(data) && Wire.Fresh(data.ReadInt64(Wire.OwnerTime), 5))
            {
                int target = data.ReadInt32(Wire.StopAttempt);
                if ((target == attempt || (target == 0 && attempt == 1)) && Wire.StopValid(data) &&
                    Wire.Alive(host, hostStarted))
                {
                    Release();
                    closing = true;
                    data.Write(Wire.Ready, 0);
                    data.Write(Wire.StopAck, 1);
                    if (Game1.instance != null)
                        Game1.instance.Exit();
                    return true;
                }
                data.Write(Wire.StopAck, -1);
            }
            return closing;
        }

        internal void Tick()
        {
            var data = wire.Data;
            if (CheckExit() || !Owned(data) || !Wire.Fresh(data.ReadInt64(Wire.OwnerTime), 5))
            {
                Release();
                return;
            }
            data.Write(Wire.TickTime, Wire.Now);
            paused = Game1.instance != null && (NativePause.IsPaused || JKRuntime.UI.UIApi.IsOpen);
            data.Write(Wire.Paused, paused ? 1 : 0);
            if (!ready || invalid || GameLoop.m_player == null)
                return;
            if (data.ReadInt32(Wire.Sent) != sequence || data.ReadInt32(Wire.Query) != data.ReadInt32(Wire.Replied) || Wire.Now >= publishAt)
                wire.Try(Exchange);
            if (!invalid)
                SampleJump(data, attempt);
        }

        private void Exchange(MemoryMappedViewAccessor data)
        {
            long start = Wire.Now;
            if (Game1.instance != null && Wire.Now >= diagnosticsAt)
            {
                // keep module health separate from the transport. never send paths or full exception text
                string status = "JK Runtime " + RuntimeApi.Version + " · " + RuntimeApi.State;
                if (RuntimeApi.State != "active")
                    foreach (var module in RuntimeApi.GetModules().Where(m => m.State == "rejected" || m.State == "cleanup-failed"))
                        status += " · " + module.Id + " " + module.State;
                Wire.Diagnostics(data, status);
                diagnosticsAt = Wire.Now + TimeSpan.TicksPerSecond;
            }
            var body = GameLoop.m_player.m_body;
            if (checkpointRoom == 0)
            {
                var initial = body.GetHitbox();
                checkpointRoom = Camera.CurrentScreen + 1;
                checkpointX = initial.Center.X;
                checkpointY = initial.Bottom + (checkpointRoom - 1) * 360;
            }

            var features = Capabilities.Position | Capabilities.Terrain | Capabilities.Materials | Capabilities.Slopes |
                Capabilities.Batch | Capabilities.Artwork;
            if (reload != null)
                features |= Capabilities.Scene;
            if (JKRuntime.World.WorldControl.Owner != null)
                features = Capabilities.None;
            else if (inputEnabled)
                features |= Capabilities.Input | (pointerEnabled ? Capabilities.Pointer : Capabilities.None);
            if (framesEnabled)
                features |= Capabilities.Frames;
            data.Write(Wire.Ready, 1);
            data.Write(Wire.Features, (int)features);
            int sent = data.ReadInt32(Wire.Sent);
            if (sent > sequence)
            {
                lastDigest = data.ReadInt64(Wire.Digest);
                lastMessage = "";
                conflict = null;
                try
                {
                    if (data.ReadInt32(Wire.Target) != attempt || data.ReadInt32(Wire.Base) != applied)
                        throw new InvalidOperationException("Stale attempt or revision. Check the current room and retry.");
                    if (data.ReadInt64(Wire.Deadline) < Wire.Now)
                        throw new InvalidOperationException("Command expired without applying. Retry when the game responds.");
                    if (!Wire.Alive(host, hostStarted))
                        throw new InvalidOperationException("Studio closed before this command reached the game.");
                    if ((features & Capabilities.Position) == 0)
                        throw new InvalidOperationException("Leave world synchronization or replay before editing.");
                    int length = data.ReadInt32(Wire.Length);
                    if (length < 0 || length > Wire.Capacity)
                        throw new InvalidDataException("Invalid Studio payload.");
                    byte[] bytes = length == 0 ? null : new byte[length];
                    if (length > 0)
                        data.ReadArray(Wire.Payload, bytes, 0, length);
                    var action = (Command)data.ReadInt32(Wire.Action);
                    int revision = data.ReadInt32(Wire.Revision);
                    bool changes = action == Command.Terrain || action == Command.Batch || action == Command.Scene || action == Command.Artwork;
                    if (Wire.CommandHash(data, sent, bytes) != lastDigest || (changes && revision <= applied))
                        throw new InvalidDataException("Stale or corrupt Studio command.");
                    Execute(action, data, bytes);
                    if (changes)
                        applied = revision;
                }
                catch (Exception error)
                {
                    conflict = error as CellConflict;
                    lastMessage = error.GetBaseException().Message;
                    if (error is TargetInvocationException || terrain.Unsafe || File.Exists(Path.Combine(root, "mapping_settings.xml.studio-previous")))
                        Fault(error);
                }
                sequence = sent;
                data.Write(Wire.AppliedTime, Wire.Now);
                Receipt(data);
            }
            if (sent == sequence && sequence > 0 && data.ReadInt32(Wire.Answer) != sequence &&
                lastDigest == data.ReadInt64(Wire.Digest))
                Receipt(data);
            int query = data.ReadInt32(Wire.Query);
            if (query != data.ReadInt32(Wire.Replied))
            {
                if (query == sequence)
                    Receipt(data);
                data.Write(Wire.Replied, query);
            }

            var box = body.GetHitbox();
            int room = Camera.CurrentScreen + 1;
            data.Write(Wire.Screen, room);
            data.Write(Wire.Left, box.Left);
            data.Write(Wire.Top, box.Top + (room - 1) * 360);
            data.Write(Wire.Width, box.Width);
            data.Write(Wire.Height, box.Height);
            data.Write(Wire.CheckRoom, checkpointRoom);
            data.Write(Wire.CheckX, checkpointX);
            data.Write(Wire.CheckY, checkpointY);
            data.Write(Wire.Grounded, body.IsOnGround ? 1 : 0);
            data.Write(Wire.VelocityX, body.Velocity.X);
            data.Write(Wire.VelocityY, body.Velocity.Y);
            if (Game1.instance != null && !invalid)
                Appearance(data, room);
            var blocks = terrain.Blocks(room);
            if (room != maskRoom || !ReferenceEquals(maskBlocks, blocks))
            {
                var mask = LiveTerrain.Mask(room, blocks, true);
                data.WriteArray(Wire.Mask, mask, 0, mask.Length);
                data.Write(Wire.MaskVersion, ++maskVersion);
                maskRoom = room;
                maskBlocks = blocks;
            }
            data.Write(Wire.PoseTime, Wire.Now);
            // let a slightly early tick through instead of waiting a whole extra game update
            long period = TimeSpan.TicksPerSecond / (viewing ? 60 : 30);
            publishAt = start + period * 3 / 4;
        }

        private void Receipt(MemoryMappedViewAccessor data)
        {
            Wire.Message(data, lastMessage);
            data.Write(Wire.ConflictRoom, conflict == null ? 0 : conflict.Room);
            if (conflict != null)
            {
                data.Write(Wire.ConflictX, conflict.X);
                data.Write(Wire.ConflictY, conflict.Y);
                data.Write(Wire.ConflictSize, conflict.Size);
            }
            data.Write(Wire.Receipt, lastDigest);
            data.Write(Wire.Applied, applied);
            data.Write(Wire.Answer, sequence);
        }

        private LiveTerrain.Change Stage(int room, int step, byte[] delta)
        {
            var box = GameLoop.m_player.m_body.GetHitbox();
            var checkpoint = room == checkpointRoom
                ? new Rectangle(checkpointX - box.Width / 2, checkpointY - box.Height, box.Width, box.Height)
                : Rectangle.Empty;
            return terrain.Stage(room, step, delta, checkpoint);
        }

        private void Execute(Command action, MemoryMappedViewAccessor data, byte[] bytes)
        {
            int room = data.ReadInt32(Wire.Room), length = data.ReadInt32(Wire.Length);
            switch (action)
            {
                case Command.Terrain:
                case Command.Batch:
                case Command.Artwork:
                    if (artwork.Apply(terrain, Stage, action, room, data.ReadInt32(Wire.Step), bytes))
                        maskBlocks = null;
                    break;
                case Command.Go:
                    Go(room, data.ReadInt32(Wire.X), data.ReadInt32(Wire.Y));
                    break;
                case Command.Retry:
                    Go(checkpointRoom, checkpointX, checkpointY);
                    break;
                case Command.Scene:
                    if (reload == null || length < 1)
                        throw new InvalidDataException("No compatible MME scene.");
                    ReplaceScene(root, bytes, () => (bool)reload.Invoke(null, new object[] { root }));
                    maskBlocks = null;
                    break;
                default:
                    throw new InvalidDataException("Unknown Studio operation.");
            }
        }

        private void Go(int room, int x, int y)
        {
            var body = GameLoop.m_player.m_body;
            var current = body.GetHitbox();
            var target = terrain.Destination(room, x, y, current.Width, current.Height);
            var before = body.Position;
            var speed = body.Velocity;
            try
            {
                body.Position = new Vector2(target.Left, target.Top);
                body.Velocity = Vector2.Zero;
                Camera.UpdateCamera(body.GetHitbox().Center);
                GameplayEvents.NotifyTeleport("studio.live", body.Position, body.Velocity, Camera.CurrentScreen);
                checkpointRoom = room;
                checkpointX = x;
                checkpointY = y;
            }
            catch
            {
                body.Position = before;
                body.Velocity = speed;
                Camera.UpdateCamera(current.Center);
                throw;
            }
        }

        internal static void ReplaceScene(string root, byte[] xml, Func<bool> validate)
        {
            var source = JKRuntime.World.MapFiles.FindSingle(root, "MappingSettings", "mapping_settings.xml");
            if (source != null && source.Embedded)
                throw new InvalidOperationException("Live scene reload requires a standalone MappingSettings file (not embedded inside MapConfig).");
            string file = source != null ? source.FilePath : Path.Combine(root, "mapping_settings.xml");
            if (!File.Exists(file) || (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Adding a scene requires a fresh test.");
            using (var reader = XmlReader.Create(new MemoryStream(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = Wire.Capacity }))
                while (reader.Read())
                {
                }

            string staged = file + ".studio-next-" + Guid.NewGuid().ToString("N"), previous = file + ".studio-previous";
            if (File.Exists(previous))
                throw new IOException("Unfinished scene rollback. Restart the test.");
            try
            {
                using (var stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    stream.Write(xml, 0, xml.Length);
                File.Replace(staged, file, previous);
            }
            finally
            {
                if (File.Exists(staged))
                    File.Delete(staged);
            }
            try
            {
                if (!validate())
                    throw new InvalidOperationException("MME rejected the change. Check the game log or reload the map.");
            }
            catch
            {
                File.Replace(previous, file, null);
                throw;
            }

            try
            {
                File.Delete(previous);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        public void Dispose()
        {
            try
            {
                wire.StopPulse();
                if (Owned(wire.Data))
                {
                    End();
                    wire.Data.Write(Wire.GameTime, 0L);
                }
            }
            finally
            {
                UpdateWindow(IntPtr.Zero, IntPtr.Zero);
                ReleaseSleep();
                readback.Reset();
                try { artwork.Dispose(); }
                finally { terrain.Dispose(); }
            }
        }
    }
}
