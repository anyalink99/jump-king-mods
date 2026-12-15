using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Threading;
using JKRuntime.Geometry;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using God;
using D3D = SharpDX.Direct3D11;
using JumpKing;
using JumpKing.GameManager;
using JumpKing.Level;
using JumpKing.Player;
using Microsoft.Xna.Framework;
using WorldsmithExtension.Live;
using Wire = WorldsmithExtension.Live.LiveChannel;

internal static class StudioLiveChecks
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
        catch (Exception)
        {
            return;
        }

        throw new Exception("Expected rejection.");
    }

    private static byte[] Cell(int x, int y, int size, byte action)
    {
        var data = new byte[Wire.Pixels];
        for (int i = 0; i < size; i++)
            for (int j = 0; j < size; j++)
                data[(y + j) * 480 + x + i] = action;
        return data;
    }

    private static void TerrainChanges(LevelScreen screen)
    {
        using (var terrain = new LiveTerrain())
        {
            var original = terrain.Blocks(1);
            Reject(() => terrain.Apply(1, 8, Cell(80, 200, 8, 1)));
            Reject(() => terrain.Apply(1, 8, Cell(8, 8, 1, 1)));
            Reject(() => terrain.Apply(1, 8, Cell(32, 32, 8, 2)));
            Reject(() => terrain.Apply(1, 8, Cell(48, 48, 8, 2)));
            Check(ReferenceEquals(original, terrain.Blocks(1)), "rejected patches leave the native array untouched");
            Check(LiveTerrain.Mask(1, original, true).Count(p => p == Tile.TopLeft) == 36, "native slope contour");
            terrain.Apply(1, 8, Cell(16, 8, 8, 1));
            Check(terrain.Blocks(1).Any(b => b.GetRect().Contains(16, 8)), "native solid insertion");
            Reject(() => terrain.Destination(1, 24, 16, 18, 12));
            Check(terrain.Destination(1, 25, 8, 16, 8).Bottom == 8, "feet can touch, without intersecting");
            terrain.Apply(1, 8, Cell(16, 8, 8, 16));
            Check(ReferenceEquals(original, terrain.Blocks(1)), "undo restores original native blocks");
            terrain.Apply(1, 1, Cell(16, 16, 1, 16));
            Check(!terrain.Blocks(1).Any(b => b.GetRect().Contains(16, 16)), "single pixel cut");
            terrain.Apply(1, 1, Cell(16, 16, 1, 1));
            Check(ReferenceEquals(original, terrain.Blocks(1)), "undo restores original material");
            var foreign = (IBlock[])original.Clone();
            ScreenEdit.Blocks.SetValue(screen, foreign);
            Reject(() => terrain.Apply(1, 8, Cell(16, 8, 8, 1)));
            Check(ReferenceEquals(foreign, terrain.Blocks(1)), "foreign ownership is preserved");
            ScreenEdit.Blocks.SetValue(screen, original);
        }
    }

    private sealed class CustomBlock : BoxBlock
    {
        public CustomBlock(Rectangle r) : base(r)
        {
        }
    }

    private static void Materials(LevelScreen[] screens)
    {
        var player = GameLoop.m_player.m_body;
        player.Velocity = new Vector2(1.25f, -.75f);
        var position = player.Position;
        var velocity = player.Velocity;
        int camera = Camera.CurrentScreen;
        var original = (IBlock[])ScreenEdit.Blocks.GetValue(screens[1]);
        using (var terrain = new LiveTerrain())
        {
            Reject(() => terrain.Apply(2, 8, Cell(80, 80, 8, 16)));
            Reject(() => terrain.Apply(2, 8, Cell(80, 80, 8, Tile.Ice)));
            Reject(() => terrain.Apply(1, 8, Cell(80, 200, 8, Tile.Water)));
            Reject(() => terrain.Apply(1, 4, Cell(32, 32, 4, Tile.TopLeft << 4)));
            Reject(() => terrain.Apply(1, 8, Cell(48, 48, 8, 16)));
            for (byte code = Tile.Ice; code <= Tile.BottomRight; code++)
            {
                foreach (int grid in new[]
                {
                    1,
                    2,
                    4,
                    8
                }

                )
                {
                    string label = "type " + code + " grid " + grid;
                    var patch = Cell(40, 40, grid, code);
                    terrain.Apply(2, grid, patch);
                    var block = terrain.Blocks(2).Single(b => b.GetRect().Contains(40, -320));
                    Check(block.GetRect() == new Rectangle(40, -320, grid, grid) && LiveTerrain.Code(block) == code, label);
                    int count = LiveTerrain.Mask(2, terrain.Blocks(2), true).Count(p => p == code);
                    Check(count == (Tile.Slope(code) ? grid * (grid + 1) / 2 : grid * grid), "visible shape " + label + ": " + count);
                    if (Tile.Slope(code))
                    {
                        var lines = new VisualShape(NativeWorldGeometry.ReadSlopeVertices((SlopeBlock)block));
                        var mask = LiveTerrain.Mask(2, terrain.Blocks(2), true);
                        for (int v = 0; v < grid; v++)
                            for (int u = 0; u < grid; u++)
                                Check((mask[(40 + v) * 480 + 40 + u] == code) == lines.Contains(new Vector2(40.5f + u, -319.5f + v)), "actual loaded slope " + label);
                    }

                    terrain.Apply(2, grid, Cell(40, 40, grid, (byte)(code << 4)));
                    Check(ReferenceEquals(terrain.Blocks(2), original), "undo " + label);
                }
            }

            terrain.Apply(2, 8, Cell(120, 352, 8, Tile.Ice));
            var touching = new Rectangle(122, 0, 3, 5);
            var crossing = new Rectangle(122, -1, 3, 5);
            Rectangle overlap;
            AdvCollisionInfo info;
            Check(!screens[1].TryCollision(touching, out overlap, out info) && screens[1].TryCollision(crossing, out overlap, out info), "native contact at the seam");
            Check(!MapTopology.IsBlocked(screens, touching) && MapTopology.IsBlocked(screens, crossing), "query through neighboring room");
            bool fault = false;
            Reject(() => terrain.Apply(2, 8, Cell(120, 352, 8, Tile.Ice << 4), delegate
            {
                fault = !MapTopology.IsBlocked(screens, crossing);
                throw new IOException("post-commit check failed");
            }));
            Check(fault && MapTopology.IsBlocked(screens, crossing), "rollback restores the accepted spatial query");
            terrain.Apply(2, 8, Cell(120, 352, 8, Tile.Ice << 4));
            Check(!MapTopology.IsBlocked(screens, crossing), "query invalidated after undo");
            terrain.Apply(2, 8, Cell(128, 112, 8, Tile.TopRight));
            terrain.Apply(2, 8, Cell(136, 112, 8, Tile.TopRight));
            terrain.Apply(2, 4, Cell(144, 112, 4, Tile.TopRight));
            Check(terrain.Blocks(2).OfType<SlopeBlock>().Count() == 3, "mixed grid keeps slope contacts separate");
            Check(terrain.Blocks(2).Any(b => ReferenceEquals(b, original[0])), "custom block preserved");
            terrain.Apply(1, 8, Cell(32, 32, 8, (Tile.TopLeft << 4) | Tile.Ice));
            terrain.Apply(1, 8, Cell(32, 32, 8, (Tile.Ice << 4) | Tile.TopLeft));
            Check(player.Position == position && player.Velocity == velocity && camera == Camera.CurrentScreen, "player and camera unchanged");
        }

        Check(ReferenceEquals(ScreenEdit.Blocks.GetValue(screens[1]), original), "dispose restores mixed edits");
    }

    private static Wire Open(Guid id, string root)
    {
        var owner = new Wire(id, true);
        owner.Data.Write(Wire.Identity, Wire.Fingerprint(root, 0));
        return owner;
    }

    // reserved header bytes used only by the two-process soak fixture
    // this fixture doesn't present frames. keep its barrier out of the input and telemetry area
    private const int Phase = Wire.Frames + 200, PhaseAck = Wire.Frames + 204;

    private static void SoakPeer(Session session, Wire channel)
    {
        var data = channel.Data;
        int phase = 0;
        var player = GameLoop.m_player;
        var pauseType = typeof(Game1).Assembly.GetType("JumpKing.PauseMenu.PauseManager", true);
        var manager = FormatterServices.GetUninitializedObject(pauseType);
        var game = (Game1)FormatterServices.GetUninitializedObject(typeof(Game1));
        GC.SuppressFinalize(manager);
        GC.SuppressFinalize(game);
        var instance = typeof(Game1).GetField("_instance", JKRuntime.OwnedPatches.Members);
        var nativePause = pauseType.GetField("instance", JKRuntime.OwnedPatches.Members);
        try
        {
            while (Wire.Fresh(data.ReadInt64(Wire.OwnerTime), 5) && data.ReadInt32(Wire.StopAck) == 0)
            {
                int next = data.ReadInt32(Phase);
                if (next != phase)
                {
                    if (next == 1)
                    {
                        session.inputEnabled = session.controls = true;
                        session.keyboard.Read(data);
                        Check(session.keyboard.Buttons.Length == 2, "held keys reached the game");
                        data.Write(Wire.Captured, 1);
                    }
                    if (next == 2)
                    {
                        session.End();
                        GameLoop.m_player = null;
                        instance.SetValue(null, game);
                        nativePause.SetValue(null, manager);
                        pauseType.GetField("_paused", JKRuntime.OwnedPatches.Members).SetValue(manager, true);
                    }
                    if (next == 3)
                    {
                        nativePause.SetValue(null, null);
                        instance.SetValue(null, null);
                        GameLoop.m_player = player;
                        session.Begin();
                    }
                    phase = next;
                }
                if (phase == 1 && session.controls && Wire.Age(data.ReadInt64(Wire.InputTime)) >= 300)
                {
                    session.Input(true);
                    Check(!session.controls && session.keyboard.Buttons.Length == 0, "stale input lease released");
                }
                session.Tick();
                data.Write(PhaseAck, phase);
                Thread.Sleep(12);
            }
        }
        finally
        {
            nativePause.SetValue(null, null);
            instance.SetValue(null, null);
            GameLoop.m_player = player;
        }
    }

    private static void Soak(string root)
    {
        var token = Guid.NewGuid();
        using (var owner = Open(token, root))
        using (var child = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "soak " + token.ToString("N"))
            { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = root }))
        {
            var data = owner.Data;
            owner.StartPulse(true);
            try
            {
                Check(SpinWait.SpinUntil(() => child.HasExited || data.ReadInt32(Wire.Ready) == 1, 10000) && !child.HasExited, "soak peer handshake");
                Check(owner.Try(state =>
                {
                    state.Write(Wire.Action, (int)Command.Go);
                    state.Write(Wire.Room, 1);
                    state.Write(Wire.X, 160);
                    state.Write(Wire.Y, 180);
                    owner.PublishKeys(true);
                    owner.Key(37, true);
                    owner.Key(32, true);
                    owner.PublishKeys(true);
                    state.Write(Wire.Actions, Wire.Capture);
                    state.Write(Wire.InputTime, Wire.Now);
                    state.Write(Wire.InputGeneration, 1);
                    state.Write(Phase, 1);
                    Wire.Submit(state, 1, 1, 0, null);
                }, 1000), "launch during gesture");
                Thread.Sleep(15000);
                Check(!child.HasExited && Wire.Fresh(data.ReadInt64(Wire.GameTime), 2) && Wire.Fresh(data.ReadInt64(Wire.OwnerTime), 2) &&
                    Wire.Age(data.ReadInt64(Wire.PoseTime)) <= 1000 && data.ReadInt32(Wire.Answer) == 1 && data.ReadInt32(Wire.Captured) == 0 &&
                    data.ReadInt32(Wire.Left) == 151, "heartbeat, ACK and release survive 15 s UI stall");
                Console.WriteLine("[SOAK] 15 s blocked host with active game, expired held actions, one teleport");
                data.Write(Phase, 2);
                Check(SpinWait.SpinUntil(() => child.HasExited || data.ReadInt32(PhaseAck) == 2, 5000) && !child.HasExited, "enter pause");
                Check(data.ReadInt32(Wire.Paused) == 1 && data.ReadInt32(Wire.Ready) == 0 && data.ReadInt64(Wire.PoseTime) == 0, "paused with no player");
                data.Write(Wire.X, 212);
                Wire.Submit(data, 2, 1, 0, null);
                Thread.Sleep(120000);
                Check(!child.HasExited && Wire.Fresh(data.ReadInt64(Wire.GameTime), 2) && Wire.Fresh(data.ReadInt64(Wire.OwnerTime), 2) &&
                    Wire.Age(data.ReadInt64(Wire.TickTime)) <= 1000 && data.ReadInt32(Wire.Paused) == 1 && owner.Overdue &&
                    data.ReadInt32(Wire.Query) == 2 && data.ReadInt32(Wire.Answer) == 1, "transport and deadline survive 2 min with no player");
                data.Write(Phase, 3);
                Check(SpinWait.SpinUntil(() => child.HasExited || data.ReadInt32(PhaseAck) == 3, 5000) && !child.HasExited, "resume");
                Check(data.ReadInt32(Wire.Attempt) == 2 && data.ReadInt32(Wire.Left) == 151 && data.ReadInt32(Wire.Answer) == 2 &&
                    data.ReadInt32(Wire.Replied) == 2 && Wire.Message(data).Contains("Stale"), "do not replay stale command");
                data.Write(Wire.Action, (int)Command.Terrain);
                data.Write(Wire.Step, 8);
                Wire.Submit(data, 3, 2, 1, Cell(80, 120, 8, Tile.Snow));
                Check(SpinWait.SpinUntil(() => child.HasExited || data.ReadInt32(Wire.Answer) == 3, 5000) &&
                    !child.HasExited && data.ReadInt32(Wire.Applied) == 1, "live terrain after long pause");
                data.Write(Wire.StopTime, Wire.Now);
                data.Write(Wire.StopAttempt, 2);
                data.Write(Wire.Stop, 1);
                Check(child.WaitForExit(5000) && child.ExitCode == 0 && data.ReadInt32(Wire.StopAck) == 1 &&
                    !Wire.Alive(child.Id, data.ReadInt64(Wire.Start)), "owned process exit after acknowledgement");
                Console.WriteLine("[SOAK] 120 s native pause state, no player, query, new attempt, stale Go rejected, terrain accepted, stop ACK and process exit");
            }
            finally
            {
                owner.StopPulse();
                data.Write(Wire.OwnerTime, 0L);
                if (!child.HasExited) child.WaitForExit(5000);
            }
        }
    }

    private static void AcrossProcesses(string root)
    {
        Guid id = Guid.NewGuid();
        using (var owner = Open(id, root))
        using (var child = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "peer " + id.ToString("N")) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = root }))
        {
            try
            {
                var timer = Stopwatch.StartNew();
                while ((owner.Data.ReadInt32(Wire.ProcessId) != child.Id || owner.Data.ReadInt64(Wire.GameTime) == 0) && !child.HasExited && timer.ElapsedMilliseconds < 10000)
                    Thread.Sleep(2);
                Check(!child.HasExited && owner.Data.ReadInt32(Wire.ProcessId) == child.Id, "headless native peer handshake");
                var samples = new List<double>();
                for (int i = 1; i <= 21; i++)
                {
                    byte[] patch = Cell(160, 88, 8, (byte)((i & 1) == 1 ? Tile.Snow : Tile.Snow << 4));
                    timer.Restart();
                    Check(owner.Try(data =>
                    {
                        data.Write(Wire.OwnerTime, Wire.Now);
                        data.Write(Wire.Action, (int)Command.Terrain);
                        data.Write(Wire.Step, 8);
                        data.Write(Wire.Room, 1);
                        data.Write(Wire.Length, patch.Length);
                        data.WriteArray(Wire.Payload, patch, 0, patch.Length);
                        data.Write(Wire.Base, i - 1);
                        Wire.Submit(data, i, 1, i, patch);
                    }, 1000), "peer lock");
                    bool done = false;
                    while (!done && !child.HasExited && timer.ElapsedMilliseconds < 5000)
                    {
                        owner.Try(data => done = data.ReadInt32(Wire.Answer) == i);
                        if (!done)
                            Thread.Sleep(1);
                    }

                    Check(done && owner.Data.ReadInt32(Wire.Applied) == i, "peer reply " + i + " " + Wire.Message(owner.Data));
                    if (i > 1)
                        samples.Add(timer.Elapsed.TotalMilliseconds);
                }

                samples.Sort();
                Console.WriteLine("[OK] 20 warm process round trips (8 px snow, native apply + readback), p50 {0:F2} ms, p95 {1:F2} ms", samples[9], samples[18]);
                if (Environment.GetEnvironmentVariable("STUDIO_LINK_BENCH") == "1")
                {
                    samples.Clear();
                    for (int i = 22; i < 44; i++)
                    {
                        timer.Restart();
                        Check(owner.Try(data =>
                        {
                            data.Write(Wire.OwnerTime, Wire.Now);
                            data.Write(Wire.Action, (int)((i & 1) == 0 ? Command.Go : Command.Retry));
                            data.Write(Wire.X, 160 + i);
                            data.Write(Wire.Y, 180);
                            data.Write(Wire.Base, 21);
                            Wire.Submit(data, i, 1, 21, null);
                        }, 1000), "position command");
                        bool done = false;
                        while (!done && !child.HasExited && timer.ElapsedMilliseconds < 5000)
                        {
                            owner.Try(data => done = data.ReadInt32(Wire.Answer) == i);
                            if (!done)
                                Thread.Sleep(1);
                        }
                        Check(done && owner.Data.ReadInt32(Wire.Applied) == 21 && Wire.Message(owner.Data) == "" &&
                            owner.Data.ReadInt32(Wire.Left) == 151 + (i & ~1), "verified checkpoint response");
                        if (i >= 24) samples.Add(timer.Elapsed.TotalMilliseconds);
                    }
                    samples.Sort();
                    Console.WriteLine("[OK] 20 warm process round trips (alternating Here and Retry), p50 {0:F2} ms, p95 {1:F2} ms", samples[9], samples[18]);
                }
                owner.Data.Write(Wire.OwnerTime, 0L);
                Check(child.WaitForExit(3000) && child.ExitCode == 0 && owner.Data.ReadInt64(Wire.GameTime) == 0, "peer shutdown");
            }
            finally
            {
                if (!child.HasExited)
                {
                    owner.Data.Write(Wire.OwnerTime, 0L);
                    child.WaitForExit(5000);
                }
            }
        }
    }

    private static void Protocol(string root)
    {
        Guid id = Guid.NewGuid();
        using (var owner = Open(id, root))
        using (var client = new Wire(id, false))
        using (var session = new Session(root, client))
        {
            var data = owner.Data;
            byte[] changes = Cell(16, 8, 8, 1);
            data.Write(Wire.Action, (int)Command.Terrain);
            data.Write(Wire.Step, 8);
            data.Write(Wire.Room, 1);
            data.Write(Wire.Length, changes.Length);
            data.WriteArray(Wire.Payload, changes, 0, changes.Length);
            Wire.Submit(data, 1, 1, 1, changes);
            session.Tick();
            var flags = (Capabilities)data.ReadInt32(Wire.Features);
            Check((flags & Capabilities.Materials) != 0 && (flags & Capabilities.Slopes) != 0, "negotiated collision capabilities");
            Check(data.ReadInt32(Wire.Applied) == 1, "initial patch: " + Wire.Message(data));
            Check(data.ReadByte(Wire.Mask + 8 * 480 + 16) == 1, "overlay matches geometry");
            Wire.Submit(data, 2, 1, 2, changes);
            session.Tick();
            Check(data.ReadInt32(Wire.Answer) == 2 && data.ReadInt32(Wire.Applied) == 1 && Wire.Message(data).Contains("Stale"), "stale revision");
            data.Write(Wire.Base, 1);
            data.Write(Wire.Action, 99);
            Wire.Submit(data, 3, 1, 1, null);
            session.Tick();
            Check(data.ReadInt32(Wire.Applied) == 1 && Wire.Message(data).Contains("Unknown"), "no arbitrary commands");
            data.Write(Wire.Action, (int)Command.Go);
            data.Write(Wire.X, 160);
            data.Write(Wire.Y, 180);
            Wire.Submit(data, 4, 1, 1, null);
            session.Tick();
            Check(data.ReadInt32(Wire.Applied) == 1 && GameLoop.m_player.m_body.Position == new Vector2(151, 154), "play from feet: " + Wire.Message(data));
            GameLoop.m_player.m_body.Position = new Vector2(200, 180);
            data.Write(Wire.Action, (int)Command.Retry);
            data.Write(Wire.Base, 1);
            Wire.Submit(data, 5, 1, 1, null);
            session.Tick();
            Check(GameLoop.m_player.m_body.Position == new Vector2(151, 154), "retry checkpoint");
            data.Write(Wire.OwnerTime, 0L);
            Wire.Submit(data, 6, 1, 1, null);
            session.Tick();
            Check(data.ReadInt32(Wire.Answer) == 5, "no edits after the host expires");
            data.Write(Wire.Base, 1);
            data.Write(Wire.OwnerTime, Wire.Now);
            session.Tick();
            Check(data.ReadInt32(Wire.Answer) == 6 && data.ReadInt32(Wire.Applied) == 1, "same owner reconnects without acknowledging terrain");
            data.Write(Wire.Answer, 0);
            data.Write(Wire.Query, 6);
            GameLoop.m_player.m_body.Position = new Vector2(220, 180);
            session.Tick();
            Check(data.ReadInt32(Wire.Answer) == 6 && GameLoop.m_player.m_body.Position.X == 220, "lost ACK recovered without replaying retry");
            Wire.Submit(data, 7, 1, 1, null);
            session.End();
            session.Tick();
            Check(data.ReadInt32(Wire.Ready) == 0 && data.ReadInt32(Wire.Answer) == 6, "no player, no mutation");
            session.Begin();
            session.Tick();
            Check(data.ReadInt32(Wire.Attempt) == 2 && Wire.Message(data).Contains("Stale") && GameLoop.m_player.m_body.Position.X == 220, "attempt boundary drops teleport");
            Wire.Submit(data, 8, 2, 1, null);
            data.Write(Wire.Deadline, Wire.Now - 1);
            session.Tick();
            Check(Wire.Message(data).Contains("expired"), "expired command rejected");
            data.Write(Wire.Action, (int)Command.Terrain);
            Wire.Submit(data, 9, 2, 2, changes);
            data.Write(Wire.Payload, (byte)241);
            session.Tick();
            Check(Wire.Message(data).Contains("corrupt"), "tampered payload rejected");
            data.Write(Wire.StopTime, Wire.Now);
            data.Write(Wire.StopAttempt, 1);
            data.Write(Wire.Stop, 1);
            session.Tick();
            Check(data.ReadInt32(Wire.StopAck) == -1, "stop does not cross attempts");
            data.Write(Wire.StopAttempt, 2);
            data.Write(Wire.StopAck, 0);
            session.End();
            Check(session.CheckExit() && data.ReadInt32(Wire.StopAck) == 1 && data.ReadInt32(Wire.Ready) == 0, "stop during teardown without controller polling");
        }
    }

    private static void Batch()
    {
        using (var terrain = new LiveTerrain())
        {
            var a = terrain.Blocks(1);
            var b = terrain.Blocks(2);
            var cells = Cell(240, 144, 8, Tile.Snow);
            Reject(() => terrain.Stage(1, 8, cells, new Rectangle(244, 142, 18, 26)));
            var first = terrain.Stage(1, 8, cells, Rectangle.Empty);
            var second = terrain.Stage(2, 8, cells, Rectangle.Empty);
            Check(a == terrain.Blocks(1) && b == terrain.Blocks(2), "batch preflight has not mutated the world");
            Reject(() => terrain.Publish(new[] { first, second }, () => { throw new IOException("rollback"); }));
            Check(a == terrain.Blocks(1) && b == terrain.Blocks(2) && !terrain.Unsafe, "batch verified rollback");
            terrain.Publish(new[] { first, second });
            Check(a != terrain.Blocks(1) && b != terrain.Blocks(2), "batch commits both rooms");
        }
    }

    private static void Ambience(string scratch, string installation)
    {
        const BindingFlags all = JKRuntime.OwnedPatches.Members;
        string folder = Path.Combine(Path.GetFullPath(scratch), "sound-" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(folder, "play", "content");
        string audioPath = Path.Combine(root, "audio", "background");
        string stockPath = Path.GetFullPath(Path.Combine(installation, "Content", "audio", "background"));
        var files = new DirectoryInfo(stockPath).GetFiles("*.xnb").OrderBy(f => f.Name).ToArray();
        Check(files.Length > 1, "installed stock ambience");
        var game = (Game1)FormatterServices.GetUninitializedObject(typeof(Game1));
        GC.SuppressFinalize(game);
        var manager = (JKContentManager)FormatterServices.GetUninitializedObject(typeof(JKContentManager));
        GC.SuppressFinalize(manager);
        var audio = new JKContentManager.Audio();
        var thread = new JumpKing.JKMemory.ManagedAssets.ThreadLube.ContentThread();
        var nativeGame = typeof(Game1).GetField("_instance", all);
        var nativeAudio = typeof(JumpKing.Program).GetField("content", all);
        var assetLease = typeof(Entry).GetField("ambience", all);
        object previousGame = nativeGame.GetValue(null), previousAudio = nativeAudio.GetValue(null);
        var loader = typeof(JKContentManager.Audio).GetMethod("LoadAmbience", all);
        var wrapped = typeof(JumpKing.JKMemory.ManagedAssets.ThreadLube.LubedSound).GetProperty("Wrapped", all);
        Func<string, JumpKing.JKMemory.ManagedAssets.ManagedSound> sound = key =>
            (JumpKing.JKMemory.ManagedAssets.ManagedSound)wrapped.GetValue(audio.Ambience[key].lube, null);
        try
        {
            Directory.CreateDirectory(Path.Combine(audioPath, "data"));
            string first = Path.GetFileNameWithoutExtension(files[0].Name);
            string second = Path.GetFileNameWithoutExtension(files[1].Name);
            var xml = "<AmbienceSaveValues><special_info><AmbienceInfo><name>" + System.Security.SecurityElement.Escape(first) +
                "</name><type>Music</type><fade_in_length>0.42</fade_in_length><fade_out_length>0.81</fade_out_length>" +
                "</AmbienceInfo></special_info></AmbienceSaveValues>";
            File.WriteAllText(Path.Combine(audioPath, "data", "values.xml"), xml);
            File.WriteAllBytes(Path.Combine(audioPath, files[1].Name), new byte[] { 1 });
            File.WriteAllBytes(Path.Combine(audioPath, "Studio-only.xnb"), new byte[] { 1 });
            var manifest = StockAmbience.Manifest(root);
            File.WriteAllText(manifest, "../" + files[0].Name);
            Reject(() => StockAmbience.Read(root, installation));
            File.WriteAllText(manifest, "missing-track.xnb");
            Reject(() => StockAmbience.Read(root, installation));
            File.WriteAllLines(manifest, files.Select(file => file.Name));
            Check(!StockAmbience.Staged(root), "manifest outside a staged play build");
            File.WriteAllText(Path.Combine(folder, "play-mode"), "1");
            Check(StockAmbience.Staged(root), "audio survives disconnect while Steam is launching");
            var stock = StockAmbience.Read(root, installation);
            Check(stock.Matches(root) && !stock.Matches(installation), "binding belongs to test root only");
            Guid token = Guid.NewGuid();
            File.WriteAllText(Path.Combine(folder, "play", ".studio-live"), token.ToString("N"));
            using (var owner = Open(token, root))
            {
                var data = owner.Data;
                data.Write(Wire.ConflictRoom, 121);
                Check(Entry.ReportAmbience(root, stock.Count) && data.ReadInt32(Wire.StockTracks) == files.Length &&
                    data.ReadInt32(Wire.ConflictRoom) == 121, "stock count is independent of geometry diagnostics");
                Check(Entry.ReportAmbience(root, -1) && data.ReadInt32(Wire.Unsafe) != 0 &&
                    Wire.Diagnostics(data).Contains("Stock ambience"), "missing tracks report an actionable failure before the link");
            }
            Check(!Entry.ReportAmbience(root, 1), "detached test doesn't acquire a link");
            nativeGame.SetValue(null, game);
            nativeAudio.SetValue(null, thread);
            typeof(Game1).GetField("contentManager", all).SetValue(game, manager);
            typeof(JKContentManager).GetField("audio", all).SetValue(manager, audio);
            manager.root = root;
            using (var content = new Microsoft.Xna.Framework.Content.ContentManager(new GameServiceContainer()))
            using (var scope = new JKRuntime.RuntimeScope())
            {
                loader.Invoke(audio, new object[] { content });
                Check(audio.Ambience.Count == 2 && !audio.Ambience.ContainsKey(first), "native audio enumerates just local tracks");
                var local = audio.Ambience[second];
                stock.Register(audio, thread);
                Check(audio.Ambience.Count == files.Length + 1 && audio.Ambience[second].lube == local.lube &&
                    audio.Ambience.ContainsKey("Studio-only"), "all stock keys and existing map overrides survive");
                Check(Path.GetFullPath(sound(first).Content.Path + ".xnb") == files[0].FullName &&
                    Path.GetFullPath(sound(second).Content.Path + ".xnb") == Path.Combine(audioPath, files[1].Name), "stock and map lookup paths");
                var native = sound(first);
                var stream = typeof(Microsoft.Xna.Framework.Content.ContentManager).GetMethod("OpenStream", all);
                using (var source = (Stream)stream.Invoke(content, new object[] { native.Content.Path }))
                    Check(source.Length == files[0].Length && source.ReadByte() == 'X' && source.ReadByte() == 'N' &&
                        source.ReadByte() == 'B', "native loader can open the installed XNB without a local copy");
                Check(!native.IsLoaded() && native.GetType().GetField("m_type", all).GetValue(native).ToString() == "Music",
                    "lazy native sound registration preserves the map's sound type");
                var fade = audio.Ambience[first].volume_fade;
                Check((float)fade.GetType().GetField("m_fade_in_time", all).GetValue(fade) == .42f &&
                    (float)fade.GetType().GetField("m_fade_out_time", all).GetValue(fade) == .81f, "map ambience fades preserved");
                assetLease.SetValue(null, stock);
                Entry.InstallAmbience(scope, root);
                Check(sound(first) == native, "initial handoff doesn't re-register stock sounds");
                audio.Ambience.Clear();
                loader.Invoke(audio, new object[] { content });
                Check(audio.Ambience.Count == files.Length + 1 && sound(first) != native, "native debug reload restores the stock keys");
            }
            Check(assetLease.GetValue(null) == null, "stock audio scope released");
            Console.WriteLine("[OK] Native ambience loader, {0} lazy stock keys, overrides, fades, reload and isolation", files.Length);
        }
        finally
        {
            nativeGame.SetValue(null, previousGame);
            nativeAudio.SetValue(null, previousAudio);
            assetLease.SetValue(null, null);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    private static void ReloadedWorld(string root)
    {
        Guid id = Guid.NewGuid();
        using (var owner = Open(id, root))
        using (var peer = new Wire(id, false))
        {
            owner.Data.Write(Wire.Applied, 7);
            owner.Data.Write(Wire.Frame, 19);
            owner.Data.Write(Wire.PoseTime, Wire.Now);
            using (var session = new Session(root, peer, false))
            {
                session.Tick();
                Check(!session.Available && owner.Data.ReadInt32(Wire.Unsafe) == 1 &&
                    owner.Data.ReadInt32(Wire.Ready) == 0 && owner.Data.ReadInt32(Wire.Frame) == 0 &&
                    owner.Data.ReadInt64(Wire.PoseTime) == 0, "don't claim the previous world's edits survived a reload");
                owner.Data.Write(Wire.StopTime, Wire.Now);
                owner.Data.Write(Wire.Stop, 1);
                Check(session.CheckExit(), "the original host can stop an unsafe session");
            }
        }
    }

    // no swapchain or window. opt in on a box with a DX11 adapter
    private static void GraphicsProbe()
    {
        var readback = new Readback();
        using (var device = new D3D.Device(SharpDX.Direct3D.DriverType.Hardware, D3D.DeviceCreationFlags.BgraSupport))
        using (var peer = new D3D.Device(SharpDX.Direct3D.DriverType.Hardware, D3D.DeviceCreationFlags.BgraSupport))
        using (var context = device.ImmediateContext)
        {
            try
            {
                foreach (int scale in new[] { 1, 2, 4 })
                {
                    int width = 480 * scale, height = 360 * scale;
                    var desc = new D3D.Texture2DDescription
                    {
                        Width = width, Height = height, ArraySize = 1, MipLevels = 1,
                        Format = SharpDX.DXGI.Format.B8G8R8A8_UNorm, Usage = D3D.ResourceUsage.Default,
                        BindFlags = D3D.BindFlags.RenderTarget | D3D.BindFlags.ShaderResource,
                        SampleDescription = new SharpDX.DXGI.SampleDescription(1, 0), OptionFlags = D3D.ResourceOptionFlags.Shared
                    };
                    using (var source = new D3D.Texture2D(device, desc))
                    using (var rtv = new D3D.RenderTargetView(device, source))
                    using (var resource = source.QueryInterface<SharpDX.DXGI.Resource>())
                    using (var copy = peer.OpenSharedResource<D3D.Texture2D>(resource.SharedHandle))
                    {
                        Check(copy.Description.Width == width, "shared GPU surface");
                        context.ClearRenderTargetView(rtv, new SharpDX.Mathematics.Interop.RawColor4(1, 0, 0, 1));
                        int count = 0, skipped = 0;
                        var samples = new List<double>();
                        var timer = Stopwatch.StartNew();
                        while (count < 60 && timer.ElapsedMilliseconds < 5000)
                        {
                            var frame = new Readback.Stamp { Room = scale, When = Wire.Now, Area = new Rectangle(0, 0, width, height) };
                            long start = Stopwatch.GetTimestamp();
                            bool submitted = readback.Stage(device, context, source, width, height, frame, (pose, pixels) =>
                            {
                                Check(pose.Room == scale && pixels[0] == unchecked((int)0xffff0000) && pixels[Wire.Pixels - 1] == pixels[0], "staged pixels and paired metadata");
                                count++;
                            });
                            if (submitted)
                                samples.Add((Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency);
                            else
                                skipped++;
                            context.Flush();
                            Thread.Sleep(1);
                        }
                        Check(count == 60, "staging timeout");
                        samples.Sort();
                        Console.WriteLine("[GPU] Shared DX11 {0}x{1} staged readback p50 {2:F2} ms p95 {3:F2} ms skipped {4}", width, height, samples[30], samples[57], skipped);
                    }
                }
            }
            finally { readback.Reset(); }
        }
    }

    private static void Presentation()
    {
        var alpha = new byte[2];
        Session.Composite(alpha, 2, 0, 0, 2, 1, new[] { Color.White, Color.Transparent }, Microsoft.Xna.Framework.Graphics.SpriteEffects.FlipHorizontally, 192);
        Check(alpha[0] == 0 && alpha[1] == 192, "native sprite flip and opacity");
        var result = new int[Wire.Pixels];
        var frame = new int[960 * 720];
        frame[961] = 0xff;
        Readback.Scale(new Rectangle(0,0,960,720), 960,720,true,frame,null,IntPtr.Zero,0,result);
        Check(result[0] == unchecked((int)0xffff0000) && result[1] == unchecked((int)0xff000000), "native color order");
        Readback.Scale(new Rectangle(-2,-2,960,720), 960,720,true,frame,null,IntPtr.Zero,0,result);
        Check(result[0] == unchecked((int)0xff000000) && result[481] == unchecked((int)0xffff0000), "shake crop and clipping");
        var plain = JKRuntime.FrameStyle.Default;
        Check(Readback.SimpleBlit(1, 1, false, plain) && !Readback.SimpleBlit(2, 1, false, plain) &&
            !Readback.SimpleBlit(1, 2, false, plain) && !Readback.SimpleBlit(1, 1, true, plain) &&
            !Readback.SimpleBlit(1, 1, false, new JKRuntime.FrameStyle(Color.Red, Microsoft.Xna.Framework.Graphics.SpriteEffects.None)),
            "capture the actual viewport for camera, HUD and tint passes");
        int[] source = new int[Wire.Pixels];
        source[0] = 0xff;
        source[Wire.Pixels-1] = 0x336699;
        Readback.Scale(new Rectangle(0,0,480,360), 480,360,true,source,null,IntPtr.Zero,0,result);
        Check(result[0] == unchecked((int)0xffff0000) && result[Wire.Pixels-1] == unchecked((int)0xff996633), "native-size RGBA");
        using (var wire = new Wire(Guid.NewGuid(), true))
        {
            foreach (int slot in new[] { Wire.Frames, Wire.Frames + Wire.Slot })
            {
                wire.Data.Write(slot, 19);
                Wire.CopyFrame(wire.Data, slot, result, true);
                Wire.CopyFrame(wire.Data, slot, source, false);
                Check(source.SequenceEqual(result) && wire.Data.ReadInt32(slot) == 19 &&
                    wire.Data.ReadInt32(slot + Wire.Image) == result[0], "mapped frame and intact metadata");
            }
            Reject(() => Wire.CopyFrame(wire.Data, Wire.Frames + 4, result, true));
            Reject(() => Wire.CopyFrame(wire.Data, Wire.Frames, frame, false));
        }
        var patch = new HarmonyLib.Harmony("studio.live.probe");
        var original = typeof(GameLoop).GetMethod("MyRun", JKRuntime.OwnedPatches.Members);
        var poll = typeof(JumpKing.Controller.PadInstance).GetMethod("GetPadState", JKRuntime.OwnedPatches.Members);
        var blit = typeof(Game1).GetMethod("DrawRenderTarget", JKRuntime.OwnedPatches.Members);
        var draw = typeof(Game1).GetMethod("Draw", JKRuntime.OwnedPatches.Members);
        try
        {
            patch.Patch(original, transpiler: new HarmonyLib.HarmonyMethod(typeof(Entry), "GameFocus"));
            patch.Patch(poll, transpiler: new HarmonyLib.HarmonyMethod(typeof(Entry), "PadFocus"));
            patch.Patch(draw, prefix: new HarmonyLib.HarmonyMethod(typeof(Entry), "BeforeFrame"),
                postfix: new HarmonyLib.HarmonyMethod(typeof(Entry), "Presented"));
            patch.Patch(blit, prefix: new HarmonyLib.HarmonyMethod(typeof(Entry), "BeforeBlit"));
        }
        finally
        {
            patch.Unpatch(original, HarmonyLib.HarmonyPatchType.All, patch.Id);
            patch.Unpatch(poll, HarmonyLib.HarmonyPatchType.All, patch.Id);
            patch.Unpatch(draw, HarmonyLib.HarmonyPatchType.All, patch.Id);
            patch.Unpatch(blit, HarmonyLib.HarmonyPatchType.All, patch.Id);
        }
        Console.WriteLine("[OK] Native focus contracts, gameplay input, sprite mask and frame sampling");
    }

    private static int Main(string[] args)
    {
        try
        {
            var player = (PlayerEntity)FormatterServices.GetUninitializedObject(typeof(PlayerEntity));
            typeof(EntityComponent.Entity).GetField("m_components", JKRuntime.OwnedPatches.Members).SetValue(player, new List<EntityComponent.Component>());
            player.m_body = new BodyComp(new Vector2(80, 200), 18, 26);
            player.AddComponents(player.m_body);
            GameLoop.m_player = player;
            var screen = new LevelScreen(0, new IBlock[] { new BoxBlock(new Rectangle(16, 16, 8, 8)), new SlopeBlock(new Rectangle(32, 32, 8, 8), SlopeType.TopLeft), new BoxBlock(new Rectangle(48, 48, 8, 8)), new BoxBlock(new Rectangle(48, 48, 8, 8)) }, new LevelScreen.Graphics(), false, new TeleportLink[0], 0, null);
            var neighbor = new LevelScreen(1, new IBlock[] { new CustomBlock(new Rectangle(80, -280, 8, 8)) }, new LevelScreen.Graphics(), false, new TeleportLink[0], 0, null);
            var screens = new[]
            {
                screen,
                neighbor
            };
            ScreenEdit.Screens.SetValue(null, screens);
            typeof(LevelManager).GetField("_total_screens", JKRuntime.OwnedPatches.Members).SetValue(null, 2);
            if (args.Length == 2 && args[0] == "soak")
            {
                using (var channel = new Wire(Guid.ParseExact(args[1], "N"), false))
                using (var session = new Session(Environment.CurrentDirectory, channel))
                    SoakPeer(session, channel);
                return 0;
            }
            if (args.Length == 2 && args[0] == "peer")
            {
                using (var channel = new Wire(Guid.ParseExact(args[1], "N"), false))
                using (var session = new Session(Environment.CurrentDirectory, channel))
                    while (Wire.Fresh(channel.Data.ReadInt64(Wire.OwnerTime), 10))
                    {
                        session.Tick();
                        Thread.Sleep(2);
                    }

                return 0;
            }

            if (Environment.GetEnvironmentVariable("STUDIO_GPU_PROBE") == "1")
                GraphicsProbe();
            if (Environment.GetEnvironmentVariable("STUDIO_LINK_SOAK") == "1")
                Soak(args[0]);
            Presentation();
            FocusChecks.Run();
            KeyboardChecks.Run();
            WindowChecks.Run();
            PointerChecks.Run();
            if (args.Length > 1) Ambience(args[0], args[1]);
            ReloadedWorld(args[0]);
            LiveTextureChecks.Run(screens);
            Batch();
            Materials(screens);
            AcrossProcesses(args[0]);
            TerrainChanges(screen);
            Protocol(args[0]);
            string file = Path.Combine(args[0], "mapping_settings.xml");
            File.WriteAllText(file, "<old/>");
            byte[] xml = Encoding.UTF8.GetBytes("<candidate/>");
            Reject(() => Session.ReplaceScene(args[0], xml, () => false));
            Check(File.ReadAllText(file) == "<old/>", "scene rollback");
            Reject(() => Session.ReplaceScene(args[0], xml, delegate
            {
                throw new IOException("candidate initialization failed");
            }));
            Reject(() => Session.ReplaceScene(args[0], Encoding.UTF8.GetBytes("<invalid"), () => true));
            Check(File.ReadAllText(file) == "<old/>" && !File.Exists(file + ".studio-previous"), "exception and malformed scene preserve last accepted scene");
            Session.ReplaceScene(args[0], xml, () => true);
            Check(File.ReadAllText(file) == "<candidate/>", "scene accepted");
            Reject(() => Session.ReplaceScene(args[0], Encoding.UTF8.GetBytes("<bad/>"), () => false));
            Check(File.ReadAllText(file) == "<candidate/>", "second rejection retains latest accepted scene");
            Session.ReplaceScene(args[0], Encoding.UTF8.GetBytes("<fixed/>"), () => true);
            Check(File.ReadAllText(file) == "<fixed/>", "scene retry succeeds");
            Console.WriteLine("[OK] Studio test adapter, native geometry, checkpoint, revision checks and scene rollback");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}
