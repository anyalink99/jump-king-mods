using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Text;
using WorldsmithExtension.Live;
using Wire = WorldsmithExtension.Live.LiveChannel;

namespace WorldsmithExtension.Studio
{
    internal static partial class LiveLink
    {
        private sealed class Request
        {
            public Command Action;
            public Capabilities Needs;
            public int Room, X, Y, Step;
            public Dictionary<int, int[]> Changes;
            public Dictionary<int, Drawing> Art;
            public int Revision;
            public string Scene;
            public byte[] Bytes;
        }

        private static Wire wire;
        private static string source, marker, token, acceptedScene, note = "Offline";
        private static long opened;
        private static int maskVersion, counter;
        private static int artTried;
        private static long changedAt;
        private static bool mapPending, restartPending, oversized;
        private const string BatchLimit = "Too many layers or rooms for one live edit. Restart from spawn to include all changes.";
        internal static bool OfferRestart { get { return NeedsRestart || mapPending || oversized; } }
        private static Capabilities features;
        private static Request inFlight, initial;
        private static ProjectSession session;
        private static readonly Dictionary<int, int[]> accepted = new Dictionary<int, int[]>();
        private static readonly Dictionary<int, Tuple<int[], int[]>> compared = new Dictionary<int, Tuple<int[], int[]>>();
        private static readonly Dictionary<int, int[]> attempted = new Dictionary<int, int[]>();
        private static readonly Dictionary<int, Drawing> baseline = new Dictionary<int, Drawing>();
        private static readonly Dictionary<int, Drawing> observed = new Dictionary<int, Drawing>();
        private static readonly HashSet<int> rebuild = new HashSet<int>(), restart = new HashSet<int>();
        private static readonly byte[] mask = new byte[Wire.Pixels];
        public static bool Active
        {
            get
            {
                return wire != null;
            }
        }

        public static bool Connected { get; private set; }

        public static bool AutoApply = true;
        public static int PlayerX, PlayerY, PlayerWidth, PlayerHeight, Screen, ProcessId;
        public static int[] Collision { get; private set; }
        public static int Draft { get; private set; }
        public static int Sent { get; private set; }
        public static int Acknowledged { get; private set; }

        public static int FrameW, FrameH, GameX, GameY, GameW, GameH;
        public static float CameraX, CameraY;
        public static string SupportedChanges
        {
            get
            {
                if (!Connected)
                    return "Start a linked test to edit screen artwork and native collision.";
                if ((features & Capabilities.Terrain) == 0)
                    return "Live collision unavailable. Leave replay or synchronization first.";
                return ((features & Capabilities.Artwork) != 0 ? "Background, midground and foreground. " : "") +
                    "Solid, erase" + ((features & Capabilities.Materials) == 0 ? "" : ", ice, snow, sand, water, no wind, quark") + ((features & Capabilities.Slopes) == 0 ? "" : ", native slopes") + ". Complete cells only.";
            }
        }

        public static string Status
        {
            get
            {
                return note + (restartPending ? " · Restart game" : mapPending ? " · Reload map" : "");
            }
        }

        public static bool Matches(Document doc)
        {
            return Active && doc != null && doc.Map && doc.Session == session && string.Equals(source, doc.Project.Root, StringComparison.OrdinalIgnoreCase);
        }

        private static int[] Cells(Drawing d)
        {
            var layer = d.Layers.FirstOrDefault(l => l.Role == "Collision");
            return layer == null ? null : layer.Cels[0];
        }

        private static IEnumerable<Document> Rooms(Document doc)
        {
            if (doc.Session == null)
                return new[]
                {
                    doc
                };
            return doc.Session.Loaded;
        }

        // stream bytes instead of File.Copy so a downloaded ZIP's Zone.Identifier
        // doesn't ride along and break Jump King's Assembly.LoadFrom with 0x80131515
        internal static void CopyAdapter(string source, string destination)
        {
            using (var input = File.OpenRead(source))
            using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                input.CopyTo(output);
        }

        public static void Begin(Document doc, string testRoot, int x, int y, string build = null)
        {
            Disconnect();
            if (doc == null || !doc.Map)
                throw new InvalidOperationException("Open a map before running a test.");
            var folder = new DirectoryInfo(testRoot);
            if (!folder.Exists || folder.Parent == null || !folder.Name.Equals("content", StringComparison.OrdinalIgnoreCase) || string.Equals(folder.FullName, doc.Project.Root, StringComparison.OrdinalIgnoreCase) || string.Equals(folder.FullName, doc.Project.Images, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Live editing requires an isolated test folder.");
            string bundle = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "mapping", "StudioLive.jkmod");
            if (File.Exists(Path.Combine(folder.Parent.FullName, ".studio-ambience")))
            {
                var name = File.Exists(bundle) ? System.Reflection.AssemblyName.GetAssemblyName(bundle) : null;
                if (name == null || name.Name != "StudioLive" || name.Version < new Version(1, 1))
                    throw new IOException("This test needs StudioLive 1.1 for stock audio. Prepare the map again.");
            }
            if (!File.Exists(bundle))
            {
                note = "External play. StudioLive.jkmod is unavailable.";
                return;
            }

            string destination = Path.Combine(folder.FullName, "jk-runtime", "modules", "studio-live");
            Files.RequirePhysicalPath(destination);
            if (Directory.Exists(destination))
                throw new IOException("A studio-live module already exists in this map.");
            try
            {
                Guid id = Guid.NewGuid();
                string path = Path.Combine(folder.Parent.FullName, ".studio-live");
                token = id.ToString("N");
                wire = new Wire(id, true);
                long buildId = Wire.Hash(Encoding.UTF8.GetBytes(build ?? ""));
                identity = Wire.Fingerprint(testRoot, buildId);
                wire.Data.Write(Wire.Build, buildId);
                wire.Data.Write(Wire.Identity, identity);
                wire.StartPulse(true);
                Directory.CreateDirectory(destination);
                CopyAdapter(bundle, Path.Combine(destination, "StudioLive.jkmod"));
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream))
                    writer.Write(token);
                marker = path;
                source = doc.Project.Root;
                session = doc.Session;
                opened = Wire.Now;
                doc.Data.Texts.TryGetValue(MapProject.Scene, out acceptedScene);
                foreach (var room in Rooms(doc))
                {
                    var cells = Cells(room.Data);
                    if (cells != null)
                        accepted[room.Project.Screen] = cells;
                    baseline[room.Project.Screen] = observed[room.Project.Screen] = room.Data;
                }

                if (x != -1 || y != -1)
                    initial = Position(doc, x, y);
                note = "Waiting for Jump King";
                Trace("Waiting for adapter v" + Wire.Version);
            }
            catch
            {
                Disconnect();
                throw;
            }
        }

        // a room can open, get a stroke and save before the first poll sees it
        internal static void BeforeSave(Document room)
        {
            if (Matches(room) && room.Saved != room.Data && !baseline.ContainsKey(room.Project.Screen))
                baseline[room.Project.Screen] = room.Saved;
        }

        private static void Observe(Document doc)
        {
            foreach (var room in Rooms(doc))
            {
                int id = room.Project.Screen;
                Drawing start, prior;
                if (!baseline.TryGetValue(id, out start))
                    baseline[id] = start = room.Saved;
                if (!observed.TryGetValue(id, out prior))
                    observed[id] = prior = start;
                var now = room.Data;
                if (prior == now)
                    continue;
                observed[id] = now;
                Draft = ++counter;
                changedAt = Wire.Now;
                retryRevision = ConflictRoom = 0;
                if (oversized)
                {
                    oversized = false;
                    attempted.Clear();
                    if (note == BatchLimit) note = "Live · r" + Acknowledged;
                }
                restart.Remove(id);
                rebuild.Remove(id);
                bool unsupported = RememberArtwork(room, start);
                if (start == now)
                    continue;
                if (unsupported || now.Files.Count != start.Files.Count || now.Files.Any(f => !start.Files.ContainsKey(f.Key) || start.Files[f.Key] != f.Value) || now.Texts.Count != start.Texts.Count || now.Texts.Any(p => p.Key != MapProject.Scene && (!start.Texts.ContainsKey(p.Key) || start.Texts[p.Key] != p.Value)))
                    rebuild.Add(id);
                if (now.Files.Any(f => (f.Key.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.Key.EndsWith(".jkmod", StringComparison.OrdinalIgnoreCase)) && (!start.Files.ContainsKey(f.Key) || start.Files[f.Key] != f.Value)))
                    restart.Add(id);
            }

            restartPending = restart.Count != 0;
            mapPending = rebuild.Count != 0;
        }

        public static void Poll(Document doc, bool allowChanges = true)
        {
            if (!Active)
                return;
            try
            {
                if (Matches(doc) && allowChanges)
                    Observe(doc);
                var data = wire.Data;
                long now = Wire.Now;
                if (data.ReadInt32(Wire.Schema) != Wire.Version || data.ReadInt64(Wire.Identity) != identity)
                {
                    ClearLive("Incompatible adapter. Rebuild the test.");
                    return;
                }
                int owner = data.ReadInt32(Wire.ProcessId);
                if (data.ReadInt32(Wire.StockTracks) < 0 && data.ReadInt32(Wire.Unsafe) != 0 &&
                    data.ReadInt64(Wire.PeerIdentity) == identity)
                {
                    string reason = Wire.Diagnostics(data);
                    Trace(reason);
                    Disconnect();
                    note = reason;
                    return;
                }
                if (owner == 0)
                {
                    if (ProcessId != 0)
                    {
                        ClearLive("Game detached. Reconnect or start a new test.");
                        if (!Wire.Alive(ProcessId, started))
                        {
                            Disconnect();
                            note = "Game closed";
                        }
                        return;
                    }
                    if (Wire.Age(opened) > 90000)
                    {
                        Disconnect();
                        note = "No adapter. Check JK Runtime and Harmony 2.";
                    }
                    return;
                }
                long start = data.ReadInt64(Wire.Start);
                if ((ProcessId != 0 && (owner != ProcessId || started != start)) || data.ReadInt64(Wire.PeerIdentity) != identity)
                {
                    ClearLive("Game or map changed. Start a new test.");
                    return;
                }
                if (ProcessId == 0 || now >= checkAt)
                {
                    checkAt = now + TimeSpan.TicksPerSecond / 4;
                    ProcessAlive = Wire.Alive(owner, start);
                    if (!ProcessAlive)
                    {
                        if (ProcessId != 0)
                        {
                            Trace("Game process exited");
                            Disconnect();
                            note = "Game closed";
                        }
                        else
                            ClearLive("Unverified game process. Rebuild the test.");
                        return;
                    }
                    ProcessId = owner;
                    started = start;
                }
                if (Stopping)
                {
                    int ack = data.ReadInt32(Wire.StopAck);
                    if (ack == 1 && !StopAcknowledged)
                    {
                        StopAcknowledged = true;
                        Trace("Stop acknowledged");
                    }
                    if (ack < 0 || (ack == 0 && !Wire.StopValid(data)))
                    {
                        Stopping = false;
                        data.Write(Wire.Stop, 0);
                        note = "Stop expired. Check the current attempt.";
                        Trace(note);
                    }
                    else if (Wire.Age(data.ReadInt64(Wire.StopTime)) > 5000)
                        note = StopAcknowledged ? "Waiting for game exit" : "Stop unconfirmed. Check the game window.";
                    return;
                }
                if (data.ReadInt32(Wire.Unsafe) != 0 && !Connected)
                {
                    Report(data);
                    ClearLive("Game state changed. Restart the test.");
                    return;
                }
                if (!Wire.Fresh(data.ReadInt64(Wire.GameTime), 2))
                {
                    ClearLive("Adapter not responding");
                    return;
                }
                if (wire.Overdue && inFlight != null && !queried)
                {
                    queried = true;
                    note = "Checking command " + commandId;
                    Trace(note);
                }
                if (!wire.Try(Read))
                    return;
                if (!Connected || !WorldReady || !PoseFresh || inFlight != null)
                    return;
                ReadJump(data, Attempt);
                if (initial != null)
                {
                    Request startHere = initial;
                    initial = null;
                    Send(startHere);
                    return;
                }
                if (!Matches(doc) || !allowChanges)
                    return;
                var rooms = PendingRooms(doc);
                bool pending = rooms.Count != 0;
                string text;
                doc.Data.Texts.TryGetValue(MapProject.Scene, out text);
                scenePending = text != acceptedScene;
                terrainPending = pending;
                if (!pending && !ArtworkPending && !scenePending && !mapPending && !restartPending)
                {
                    Draft = Acknowledged;
                    ConflictRoom = 0;
                    if (RetryWaiting)
                    {
                        bool same = Acknowledged == retryRevision && Attempt == retryAttempt;
                        retryRevision = 0;
                        if (same) { Retry(); return; }
                    }
                    if (note.StartsWith("Collision pending", StringComparison.Ordinal) || note.StartsWith("Artwork pending", StringComparison.Ordinal) || note.StartsWith("Pending · ", StringComparison.Ordinal) || note == "Scene pending · Reload scene")
                        note = "Live · r" + Acknowledged;
                }
                else if (ArtworkPending)
                {
                    // group fast pencil strokes and send both kinds of edit at the same revision
                    if (AutoApply && artTried != Draft && Wire.Age(changedAt) >= 100)
                        ApplyRooms(rooms);
                    else if (note.StartsWith("Live", StringComparison.Ordinal))
                        note = "Artwork pending · Apply";
                }
                else if (pending)
                {
                    if (AutoApply && !oversized && (attempted.Count != rooms.Count || rooms.Any(r => !attempted.ContainsKey(r.Project.Screen) || attempted[r.Project.Screen] != Cells(r.Data))))
                        ApplyRooms(rooms);
                    else if (note.StartsWith("Live", StringComparison.Ordinal))
                        note = "Collision pending · Apply";
                }
                else if (scenePending && note.StartsWith("Live", StringComparison.Ordinal))
                    note = "Scene pending · Reload scene";
            }
            catch (Exception error)
            {
                string reason = error.GetBaseException().Message;
                if (reason != note)
                    Trace(reason);
                note = reason;
            }
        }

        static partial void ReadJump(MemoryMappedViewAccessor data, int attempt);

        private static List<Document> PendingRooms(Document doc)
        {
            var pending = new List<Document>();
            foreach (var room in Rooms(doc))
            {
                int number = room.Project.Screen;
                int[] cells = Cells(room.Data), prior;
                if (!accepted.TryGetValue(number, out prior))
                    prior = Cells(baseline[number]);
                if (cells == null || prior == null)
                    continue;
                Tuple<int[], int[]> pair;
                if (cells != prior && (!compared.TryGetValue(number, out pair) || pair.Item1 != prior || pair.Item2 != cells))
                {
                    if (cells.SequenceEqual(prior))
                        accepted[number] = prior = cells;
                    else
                    {
                        accepted[number] = prior;
                        compared[number] = Tuple.Create(prior, cells);
                    }
                }
                if (cells == prior)
                {
                    compared.Remove(number);
                    if (attempted.Remove(number))
                        attempted.Clear();
                }
                else
                    pending.Add(room);
            }
            return pending;
        }

        private static void Read(MemoryMappedViewAccessor data)
        {
            if (!Connected)
            {
                Connected = true;
                note = "Live · r" + Acknowledged;
                Trace("Connected to process " + ProcessId);
            }
            Report(data);
            int next = data.ReadInt32(Wire.Attempt);
            if (next != Attempt)
            {
                if (Attempt > 0)
                {
                    initial = null;
                    ClearPose();
                }
                Attempt = next;
                Trace("Attempt " + Attempt);
            }
            if (inFlight != null && data.ReadInt32(Wire.Answer) == commandId)
            {
                if (data.ReadInt64(Wire.Receipt) != digest)
                {
                    ClearLive("Reply mismatch. Rebuild the test.");
                    return;
                }
                string error = Wire.Message(data);
                if (error == "" && data.ReadInt32(Wire.Applied) == inFlight.Revision)
                {
                    if (inFlight.Changes != null)
                        foreach (var pair in inFlight.Changes)
                        {
                            accepted[pair.Key] = pair.Value;
                            appliedRooms[pair.Key] = inFlight.Revision;
                        }
                    if (inFlight.Action == Command.Scene)
                        acceptedScene = inFlight.Scene;
                    if (inFlight.Art != null)
                    {
                        AcceptArtwork(inFlight);
                        foreach (int id in inFlight.Art.Keys) appliedRooms[id] = inFlight.Revision;
                    }
                    if (inFlight.Revision != Acknowledged)
                    {
                        if (inFlight.Changes != null)
                        {
                            if (lastRooms == null) lastRooms = new HashSet<int>();
                            lastRooms.UnionWith(inFlight.Changes.Keys);
                            if (inFlight.Art != null) lastRooms.UnionWith(inFlight.Art.Keys);
                        }
                        Acknowledged = inFlight.Revision;
                    }
                    ConflictRoom = 0;
                    note = "Live · r" + Acknowledged;
                    Trace("Accepted " + commandId + " " + inFlight.Action + " r" + Acknowledged + " in " + Wire.Age(sentAt) + " ms");
                }
                else
                {
                    if (inFlight.Changes != null || inFlight.Action == Command.Scene)
                        Rejected = inFlight.Revision;
                    retryRevision = 0;
                    if (inFlight.Changes != null)
                    {
                        int room = data.ReadInt32(Wire.ConflictRoom);
                        ConflictX = data.ReadInt32(Wire.ConflictX);
                        ConflictY = data.ReadInt32(Wire.ConflictY);
                        ConflictSize = data.ReadInt32(Wire.ConflictSize);
                        ConflictRoom = Attempt > 0 && inFlight.Changes.ContainsKey(room) &&
                            (ConflictSize == 1 || ConflictSize == 2 || ConflictSize == 4 || ConflictSize == 8) &&
                            ConflictX >= 0 && ConflictX <= 480 - ConflictSize && ConflictY >= 0 && ConflictY <= 360 - ConflictSize ? room : 0;
                    }
                    note = "Pending · " + (error == "" ? "Revision mismatch" : error);
                    Trace("Rejected " + commandId + " " + note);
                }
                inFlight = null;
            }
            if (data.ReadInt32(Wire.Unsafe) != 0 || data.ReadInt32(Wire.Applied) != Acknowledged)
            {
                restartPending = true;
                ClearLive("Game state changed. Restart the test.");
                return;
            }
            bool wasReady = WorldReady;
            WorldReady = data.ReadInt32(Wire.Ready) != 0 && Attempt > 0;
            if (wasReady != WorldReady)
                Trace(WorldReady ? "World ready" : "World unloaded");
            if (!WorldReady || Wire.Age(data.ReadInt64(Wire.PoseTime)) > 500)
            {
                ClearPose();
                note = WorldReady ? "Simulation stalled" : "Waiting for the world";
                return;
            }
            if (note == "Simulation stalled" || note == "Waiting for the world")
                note = "Live · r" + Acknowledged;
            bool pause = data.ReadInt32(Wire.Paused) != 0;
            if (Paused != pause)
                Trace(pause ? "Paused" : "Resumed");
            Paused = pause;
            features = (Capabilities)data.ReadInt32(Wire.Features);
            PlayerX = data.ReadInt32(Wire.Left);
            PlayerY = data.ReadInt32(Wire.Top);
            PlayerWidth = data.ReadInt32(Wire.Width);
            PlayerHeight = data.ReadInt32(Wire.Height);
            Screen = data.ReadInt32(Wire.Screen);
            CheckpointRoom = data.ReadInt32(Wire.CheckRoom);
            CheckpointX = data.ReadInt32(Wire.CheckX);
            CheckpointY = data.ReadInt32(Wire.CheckY);
            FacingLeft = data.ReadInt32(Wire.Facing) != 0;
            Grounded = data.ReadInt32(Wire.Grounded) != 0;
            VelocityX = data.ReadSingle(Wire.VelocityX);
            VelocityY = data.ReadSingle(Wire.VelocityY);
            AlphaX = data.ReadInt32(Wire.AlphaX);
            AlphaY = data.ReadInt32(Wire.AlphaY);
            AlphaWidth = data.ReadInt32(Wire.AlphaW);
            AlphaHeight = data.ReadInt32(Wire.AlphaH);
            if (AlphaWidth <= 0 || AlphaWidth > 256 || AlphaHeight <= 0 || AlphaHeight > 256)
                PlayerAlpha = null;
            else if (PlayerAlpha == null || alphaVersion != data.ReadInt32(Wire.AlphaVersion))
            {
                PlayerAlpha = new byte[AlphaWidth * AlphaHeight];
                data.ReadArray(Wire.Alpha, PlayerAlpha, 0, PlayerAlpha.Length);
                alphaVersion = data.ReadInt32(Wire.AlphaVersion);
            }
            int version = data.ReadInt32(Wire.MaskVersion);
            if (version != maskVersion)
            {
                data.ReadArray(Wire.Mask, mask, 0, mask.Length);
                var pixels = new int[mask.Length];
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = Tile.Color(mask[i]);
                Collision = pixels;
                maskVersion = version;
            }
            if (!watching)
                ExternalGeometry(data);
        }

        private static void Require(Document doc)
        {
            if (!Connected || !WorldReady || !PoseFresh || Stopping || (doc != null && !Matches(doc)))
                throw new InvalidOperationException("Connect this map to a ready live test first.");
            if (inFlight != null)
                throw new InvalidOperationException("Waiting for the previous command.");
        }

        private static void Send(Request item)
        {
            Require(null);
            var needed = item.Changes != null ? item.Needs : item.Action == Command.Scene ? Capabilities.Scene : Capabilities.Position;
            if ((features & needed) != needed)
                throw new InvalidOperationException("The running game doesn't support this action.");
            if (!wire.Try(data =>
            {
                if (data.ReadInt32(Wire.Attempt) != Attempt || data.ReadInt32(Wire.Ready) == 0 || data.ReadInt32(Wire.Applied) != Acknowledged)
                    throw new InvalidOperationException("The game changed. Wait for the next update.");
                bool edit = item.Changes != null || item.Action == Command.Scene;
                if (edit)
                {
                    if (Draft <= Sent)
                        Draft = ++counter;
                    Sent = Draft;
                }
                item.Revision = edit ? Sent : Acknowledged;
                data.Write(Wire.Base, Acknowledged);
                data.Write(Wire.Action, (int)item.Action);
                data.Write(Wire.Room, item.Room);
                data.Write(Wire.X, item.X);
                data.Write(Wire.Y, item.Y);
                data.Write(Wire.Step, item.Step);
                Wire.Submit(data, ++commandId, Attempt, item.Revision, item.Bytes);
                digest = data.ReadInt64(Wire.Digest);
                sentAt = Wire.Now;
                queried = false;
                inFlight = item;
                note = edit ? "Sending r" + Sent : "Sending " + item.Action;
                Trace("Command " + commandId + " " + item.Action + " r" + item.Revision +
                    (item.Changes == null ? "" : " rooms " + string.Join(", ", item.Changes.Keys)));
            }))
                throw new IOException("The game is busy. Try again.");
        }

        public static void Apply(Document doc)
        {
            Require(doc);
            Observe(doc);
            ApplyRooms(PendingRooms(doc));
        }

        private static InvalidOperationException BatchTooLarge()
        {
            oversized = true;
            return new InvalidOperationException(BatchLimit);
        }

        private static void ApplyRooms(List<Document> rooms)
        {
            if (ArtworkPending) artTried = Draft;
            if (rooms.Count > Wire.Capacity / (Wire.Pixels + 8))
                throw BatchTooLarge();
            var patches = new List<Request>();
            var targets = new Dictionary<int, int[]>();
            foreach (var room in rooms)
                attempted[room.Project.Screen] = Cells(room.Data);
            foreach (var room in rooms)
            {
                int id = room.Project.Screen;
                int[] cells = Cells(room.Data);
                Capabilities needed;
                byte[] changes = Difference(accepted[id], cells, room.Project.Step, out needed);
                if (changes == null)
                    accepted[id] = cells;
                else
                {
                    targets[id] = cells;
                    patches.Add(new Request { Action = Command.Terrain, Room = id, Step = room.Project.Step, Bytes = changes, Needs = needed });
                }
            }
            if (ArtworkPending)
            {
                var art = PrepareArtwork(patches, targets);
                if (art != null)
                {
                    try { Send(art); }
                    catch (IOException)
                    {
                        artTried = 0;
                        changedAt = Wire.Now;
                        throw;
                    }
                    return;
                }
            }
            if (patches.Count == 0)
                return;
            var request = patches[0];
            if (patches.Count > 1)
            {
                request = new Request { Action = Command.Batch, Needs = Capabilities.Batch };
                using (var buffer = new MemoryStream())
                using (var writer = new BinaryWriter(buffer))
                {
                    foreach (var patch in patches)
                    {
                        writer.Write(patch.Room);
                        writer.Write(patch.Step);
                        writer.Write(patch.Bytes);
                        request.Needs |= patch.Needs;
                    }
                    request.Bytes = buffer.ToArray();
                }
            }
            request.Changes = targets;
            try { Send(request); }
            catch (IOException)
            {
                foreach (int id in targets.Keys)
                    attempted.Remove(id);
                throw;
            }
        }

        private static int Neighbors(int[] cells, int i, int step)
        {
            int x = i % 480, y = i / 480;
            return (x < step || TerrainInk.SlopeNeighbor(cells[i - step]) ? 1 : 0) | (x + step >= 480 || TerrainInk.SlopeNeighbor(cells[i + step]) ? 2 : 0) | (y >= step && TerrainInk.SlopeNeighbor(cells[i - 480 * step]) ? 4 : 0) | (y + step < 360 && TerrainInk.SlopeNeighbor(cells[i + 480 * step]) ? 8 : 0);
        }

        private static byte NativeSlope(int neighbors, int i, int step)
        {
            if (i / 480 >= step && i / 480 + step < 360)
            {
                switch (neighbors)
                {
                    case 2 | 8:
                        return Tile.TopLeft;
                    case 1 | 8:
                        return Tile.TopRight;
                    case 2 | 4:
                        return Tile.BottomLeft;
                    case 1 | 4:
                        return Tile.BottomRight;
                }
            }

            throw new InvalidOperationException("Reload the map for ambiguous or cross-room slopes.");
        }

        internal static byte[] Difference(int[] before, int[] after, int step, out Capabilities needs)
        {
            needs = Capabilities.Terrain;
            if (before.Length != Wire.Pixels || after.Length != Wire.Pixels || (step != 1 && step != 2 && step != 4 && step != 8))
                throw new InvalidDataException("Unexpected collision size.");
            byte[] changes = null;
            for (int y = 0; y < 360; y += step)
                for (int x = 0; x < 480; x += step)
                {
                    int i = y * 480 + x;
                    bool changed = false;
                    for (int v = 0; v < step && !changed; v++)
                        for (int u = 0; u < step; u++)
                            if (before[i + v * 480 + u] != after[i + v * 480 + u])
                            {
                                changed = true;
                                break;
                            }

                    if (!changed && ((before[i] & 0xffffff) != 0xff0000 || Neighbors(before, i, step) == Neighbors(after, i, step)))
                        continue;
                    byte a = Tile.Parse(before[i]), b = Tile.Parse(after[i]);
                    for (int v = 0; v < step; v++)
                        for (int u = 0; u < step; u++)
                        {
                            int at = i + v * 480 + u;
                            if (Tile.Parse(before[at]) != a || Tile.Parse(after[at]) != b)
                                throw new InvalidOperationException("Use complete collision cells for live edits.");
                        }

                    if (Tile.Slope(a))
                        a = NativeSlope(Neighbors(before, i, step), i, step);
                    if (Tile.Slope(b))
                        b = NativeSlope(Neighbors(after, i, step), i, step);
                    needs |= Tile.Requires(a) | Tile.Requires(b);
                    if (a == b)
                        continue;
                    if (changes == null)
                        changes = new byte[Wire.Pixels];
                    for (int v = 0; v < step; v++)
                        for (int u = 0; u < step; u++)
                            changes[i + v * 480 + u] = (byte)((a << 4) | b);
                }

            return changes;
        }

        private static Request Position(Document doc, int x, int y)
        {
            if (x < 0 || x >= 480 || y < 0 || y > 360)
                throw new ArgumentOutOfRangeException("Choose a point in the room.");
            return new Request
            {
                Action = Command.Go,
                Room = doc.Project.Screen,
                X = x,
                Y = y
            };
        }

        public static void Go(Document doc, int x, int y)
        {
            Require(doc);
            Send(Position(doc, x, y));
        }

        public static void Retry(bool useAccepted = false)
        {
            if (!useAccepted && inFlight != null && inFlight.Revision > Acknowledged &&
                !mapPending && !NeedsRestart && !(scenePending && inFlight.Action != Command.Scene) &&
                !(terrainPending && inFlight.Changes == null) && !(ArtworkPending && inFlight.Art == null) &&
                inFlight.Revision == Draft && Attempt > 0)
            {
                retryRevision = inFlight.Revision;
                retryAttempt = Attempt;
                Trace("Retry waiting for r" + retryRevision);
                return;
            }
            if (!useAccepted && Pending)
                throw new InvalidOperationException("Apply the draft first or retry the accepted test.");
            Send(new Request { Action = Command.Retry });
        }

        public static void ReloadScene(Document doc)
        {
            Require(doc);
            string text;
            if (!doc.Data.Texts.TryGetValue(MapProject.Scene, out text))
                throw new InvalidDataException("No mapping_settings.xml to reload.");
            MapProject.Parse(text);
            Send(new Request { Action = Command.Scene, Bytes = Encoding.UTF8.GetBytes(text), Scene = text });
        }

        public static void Stop()
        {
            if (!Active || Stopping)
                return;
            RequestStop(Attempt);
        }

        private static void RequestStop(int attempt)
        {
            Stopping = true;
            var data = wire.Data;
            data.Write(Wire.StopAttempt, attempt);
            data.Write(Wire.StopTime, Wire.Now);
            data.Write(Wire.StopAck, 0);
            data.Write(Wire.Stop, 1);
            ClearLive("Stopping game");
        }

        internal static void CloseTest()
        {
            if (!Active) return;
            try
            {
                var data = wire.Data;
                if (data.ReadInt32(Wire.Schema) != Wire.Version || data.ReadInt64(Wire.Identity) != identity) return;
                int peer = data.ReadInt32(Wire.ProcessId);
                if (peer != 0 && (data.ReadInt64(Wire.PeerIdentity) != identity ||
                    ProcessId != 0 && (peer != ProcessId || data.ReadInt64(Wire.Start) != started))) return;
                if (!Stopping || data.ReadInt32(Wire.StopAck) < 0)
                    RequestStop(data.ReadInt32(Wire.Attempt));
                // the adapter checks both the owner's heartbeat and process before accepting stop
                bool answered = System.Threading.SpinWait.SpinUntil(() => data.ReadInt32(Wire.StopAck) != 0,
                    peer == 0 ? 3000 : 1200);
                Trace(answered && data.ReadInt32(Wire.StopAck) == 1 ? "Exit acknowledged" : "Exit unconfirmed · releasing game window");
            }
            finally { Disconnect(); }
        }

        public static void Disconnect()
        {
            ResetTransport();
            if (wire != null)
                wire.Dispose();
            wire = null;
            if (marker != null)
            {
                try
                {
                    if (File.Exists(marker) && File.ReadAllText(marker) == token)
                        File.Delete(marker);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }

            source = marker = token = acceptedScene = null;
            session = null;
            Connected = false;
            ProcessId = PlayerX = PlayerY = PlayerWidth = PlayerHeight = Screen = 0;
            maskVersion = counter = Draft = Sent = Acknowledged = 0;
            Collision = null;
            initial = inFlight = null;
            accepted.Clear();
            attempted.Clear();
            compared.Clear();
            baseline.Clear();
            observed.Clear();
            ResetArtwork();
            artTried = 0;
            changedAt = 0;
            rebuild.Clear();
            restart.Clear();
            mapPending = restartPending = oversized = false;
            note = "Offline";
        }
    }
}
