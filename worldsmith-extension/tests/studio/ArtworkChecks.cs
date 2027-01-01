using System;
using System.Collections.Generic;
using System.IO;
using WorldsmithExtension.Live;
using Wire = WorldsmithExtension.Live.LiveChannel;

namespace WorldsmithExtension.Studio
{
    internal static partial class LiveLink
    {
        private static void CheckArt(bool ok, string detail)
        {
            if (!ok) throw new Exception("Live artwork: " + detail);
        }

        internal static void TestArtwork()
        {
            var start = new Drawing(480, 360);
            start.Layers.Clear();
            foreach (var role in MapProject.Roles) start.Add(role, role);
            start.Add("Blocks", "Collision");
            var room = new Document(start, null) { Project = new MapProject { Screen = 48 } };
            var targets = new Dictionary<int, int[]> { { 48, start.Layer.Cels[0] } };
            var terrain = new List<Request> { new Request { Room = 48, Step = 8, Bytes = new byte[Wire.Pixels], Needs = Capabilities.Terrain } };
            try
            {
                var art = start.Snapshot();
                room.Data = art;
                art.Write()[0] = unchecked((int)0xff000000);
                art.Add("Guides", "Reference").Cels[0][7] = -1;
                CheckArt(!RememberArtwork(room, start) && !ArtworkPending, "guides and collision shouldn't replace art");
                art.Current = 1;
                int[] pixels = art.Write();
                pixels[0] = unchecked((int)0xff000000);
                pixels[1] = unchecked((int)0xffdd8942);
                pixels[2] = unchecked((int)0xffff00ff);
                pixels[3] = unchecked((int)0x80ffc438);
                art.Add("Light", "Foreground").Cels[0][124] = -1;
                CheckArt(!RememberArtwork(room, start) && ArtworkPending, "art can be applied");
                var send = PrepareArtwork(terrain, targets);
                CheckArt(send.Changes == targets && send.Art[48] == art && send.Action == Command.Artwork &&
                    send.Needs == (Capabilities.Artwork | Capabilities.Terrain), "combined edit");
                using (var input = new BinaryReader(new MemoryStream(send.Bytes)))
                {
                    CheckArt(input.ReadInt32() == 1 && input.ReadInt32() == 48 && input.ReadInt32() == 8, "terrain header");
                    input.BaseStream.Position += Wire.Pixels;
                    CheckArt(input.ReadInt32() == 48 && input.ReadInt32() == 1 && input.ReadInt32() == Wire.Pixels * 4, "midground");
                    CheckArt(input.ReadUInt32() == 0xff000000 && input.ReadUInt32() == 0xff4289dd &&
                        input.ReadUInt32() == 0 && input.ReadUInt32() == 0x801c6280, "black, RGBA, magenta and premultiplication");
                    input.BaseStream.Position += Wire.Pixels * 4 - 16;
                    CheckArt(input.ReadInt32() == 48 && input.ReadInt32() == 2 && input.ReadInt32() == Wire.Pixels * 4, "foreground");
                    input.BaseStream.Position += 124 * 4;
                    CheckArt(input.ReadInt32() == -1, "flattened visible layers");
                }
                room.Data = start;
                RememberArtwork(room, start);
                AcceptArtwork(send);
                CheckArt(ArtworkPending, "an undo during flight still needs sending");
                var undo = PrepareArtwork(new List<Request>(), new Dictionary<int, int[]>());
                CheckArt(undo.Bytes.Length == 28 && BitConverter.ToInt32(undo.Bytes, 12) == 0 &&
                    BitConverter.ToInt32(undo.Bytes, 24) == 0, "restore both native references");
                AcceptArtwork(undo);
                CheckArt(!ArtworkPending, "acknowledged undo");
            }
            finally { ResetArtwork(); }
        }

        internal static void TestSavedRooms()
        {
            string root = Path.Combine(Storage.Home, "quick-save");
            string map = Path.Combine(root, "map"), stage = Path.Combine(root, "play", "content");
            Directory.CreateDirectory(stage);
            MapProject.Create(map, "Quick save", 3, 480);
            var first = MapProject.Open(map, 1);
            bool auto = AutoApply;
            try
            {
                Begin(first, stage, -1, -1);
                AutoApply = false;
                var data = wire.Data;
                data.Write(Wire.ProcessId, data.ReadInt32(Wire.HostId));
                data.Write(Wire.Start, data.ReadInt64(Wire.HostStart));
                data.Write(Wire.PeerIdentity, data.ReadInt64(Wire.Identity));
                data.Write(Wire.Attempt, 1);
                data.Write(Wire.Ready, 1);
                data.Write(Wire.Features, (int)(Capabilities.Terrain | Capabilities.Artwork));
                data.Write(Wire.Screen, 1);
                Action refresh = () =>
                {
                    data.Write(Wire.GameTime, Wire.Now);
                    data.Write(Wire.PoseTime, Wire.Now);
                    Poll(first);
                };
                var second = first.Session.Room(2);
                refresh();
                CheckArt(Connected && !Pending, "visiting a room changed collision");
                // the third room loads and saves between polls
                foreach (var room in new[] { second, first.Session.Room(3) })
                {
                    room.Edit(d =>
                    {
                        d.Current = 0;
                        d.Write()[30] = -1;
                        d.Current = 1;
                        d.Write()[30] = -1;
                        d.Current = d.Layers.FindIndex(p => p.Role == "Collision");
                        d.Write()[30] = Tile.Color(Tile.Solid);
                    });
                }
                first.Session.Save();
                refresh();
                CheckArt(!first.Dirty && OfferEdits, "save shouldn't apply edits to the running game");
                first.Edit(d =>
                {
                    for (int layer = 0; layer < 3; layer++)
                    {
                        d.Current = layer;
                        d.Write()[30] = -1;
                    }
                });
                refresh();
                bool refused = false;
                try { Apply(first); }
                catch (InvalidOperationException) { refused = true; }
                CheckArt(refused && OfferRestart && !OfferEdits && ArtworkPending && Sent == 0,
                    "oversize edit should offer restart without sending partial changes");
                first.Undo(false);
                refresh();
                CheckArt(!OfferRestart && OfferEdits, "undo should offer Apply again");
                Apply(first);
                CheckArt(inFlight.Art.Count == 2 && inFlight.Art.ContainsKey(2) && inFlight.Art.ContainsKey(3),
                    "saved art lost before Apply");
                CheckArt(data.ReadInt32(Wire.Payload) == 2 && data.ReadByte(Wire.Payload + 12 + 30) == Tile.Solid &&
                    data.ReadByte(Wire.Payload + 12 + Wire.Pixels + 8 + 30) == Tile.Solid,
                    "saving advanced the live collision baseline");
            }
            finally { AutoApply = auto; Disconnect(); }
        }
    }

    internal static class ArtworkChecks
    {
        internal static void Run()
        {
            LiveLink.TestArtwork();
            LiveLink.TestSavedRooms();
            Console.WriteLine("[OK] Live artwork, mixed-room save, batch size, layer composition and in-flight undo");
        }
    }
}
