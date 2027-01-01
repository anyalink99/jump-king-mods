using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WorldsmithExtension.Live;
using Wire = WorldsmithExtension.Live.LiveChannel;

namespace WorldsmithExtension.Studio
{
    internal static partial class LiveLink
    {
        private sealed class ArtRoom
        {
            public Drawing Start, Accepted, Draft;
            public int Pending;
        }

        private static readonly Dictionary<int, ArtRoom> artwork = new Dictionary<int, ArtRoom>();
        private static bool ArtworkPending { get { return artwork.Values.Any(a => a.Pending != 0); } }
        private static void ResetArtwork() { artwork.Clear(); }

        // the eye in the play bar only affects the editor. use the same visible planes as map export
        private static bool SamePlane(Plane a, Plane b)
        {
            return a.Opacity == b.Opacity && a.Mode == b.Mode && a.Styles[0].Equals(b.Styles[0]) &&
                (a.Mask == b.Mask || a.Mask != null && b.Mask != null && a.Mask.SequenceEqual(b.Mask)) &&
                (a.Cels[0] == b.Cels[0] || a.Cels[0].SequenceEqual(b.Cels[0]));
        }

        private static bool SameRole(Drawing a, Drawing b, string role)
        {
            if (a == b) return true;
            int j = 0;
            foreach (var plane in a.Layers)
            {
                if (!plane.Visible || plane.Role != role) continue;
                while (j < b.Layers.Count && (!b.Layers[j].Visible || b.Layers[j].Role != role)) j++;
                if (j == b.Layers.Count || !SamePlane(plane, b.Layers[j++])) return false;
            }
            for (; j < b.Layers.Count; j++)
                if (b.Layers[j].Visible && b.Layers[j].Role == role) return false;
            return true;
        }

        private static int ChangedArt(ArtRoom room)
        {
            if (room.Draft == null) return 0;
            int mask = 0;
            for (int i = 0; i < MapProject.Roles.Length; i++)
                if (!SameRole(room.Accepted, room.Draft, MapProject.Roles[i])) mask |= 1 << i;
            return mask;
        }

        private static bool RememberArtwork(Document document, Drawing start)
        {
            var drawing = document.Data;
            int id = document.Project.Screen;
            ArtRoom room;
            if (!artwork.TryGetValue(id, out room))
                artwork.Add(id, room = new ArtRoom { Start = start, Accepted = start });
            if (drawing.W != 480 || drawing.H != 360 || start.W != 480 || start.H != 360 ||
                drawing.Count != 1 || start.Count != 1 || drawing.Indexed || start.Indexed)
            {
                room.Draft = null;
                room.Pending = 0;
                return !drawing.Same(start, true);
            }
            room.Draft = drawing;
            room.Pending = ChangedArt(room);
            return false;
        }

        private static void AcceptArtwork(Request item)
        {
            foreach (var pair in item.Art)
            {
                var room = artwork[pair.Key];
                room.Accepted = pair.Value;
                // a second stroke or an undo can arrive while the first one is in flight
                room.Pending = ChangedArt(room);
            }
        }

        private static void PackArt(Drawing drawing, string role, byte[] output)
        {
            // match the native texture processor, including its opaque magenta key
            var pixels = drawing.Render(0, p => p.Role == role);
            for (int i = 0, j = 0; i < pixels.Length; i++, j += 4)
            {
                int argb = pixels[i];
                int a = argb == unchecked((int)0xffff00ff) ? 0 : (int)((uint)argb >> 24);
                output[j] = (byte)(((argb >> 16) & 255) * a / 255);
                output[j + 1] = (byte)(((argb >> 8) & 255) * a / 255);
                output[j + 2] = (byte)((argb & 255) * a / 255);
                output[j + 3] = (byte)a;
            }
        }

        private static Request PrepareArtwork(List<Request> patches, Dictionary<int, int[]> targets)
        {
            if (!ArtworkPending) return null;
            var request = new Request { Action = Command.Artwork, Needs = Capabilities.Artwork,
                Changes = targets, Art = new Dictionary<int, Drawing>() };
            using (var buffer = new MemoryStream())
            using (var output = new BinaryWriter(buffer))
            {
                output.Write(patches.Count);
                foreach (var patch in patches)
                {
                    output.Write(patch.Room);
                    output.Write(patch.Step);
                    output.Write(patch.Bytes);
                    request.Needs |= patch.Needs;
                }
                byte[] pixels = null;
                foreach (var pair in artwork)
                {
                    var room = pair.Value;
                    if (room.Pending == 0) continue;
                    request.Art.Add(pair.Key, room.Draft);
                    for (int i = 0; i < MapProject.Roles.Length; i++)
                    {
                        if ((room.Pending & (1 << i)) == 0) continue;
                        string role = MapProject.Roles[i];
                        bool restore = SameRole(room.Start, room.Draft, role);
                        int size = restore ? 0 : Wire.Pixels * 4;
                        if (buffer.Length + 12 + size > Wire.Capacity)
                            throw BatchTooLarge();
                        output.Write(pair.Key);
                        output.Write(i);
                        output.Write(size);
                        if (restore) continue;
                        if (pixels == null) pixels = new byte[size];
                        PackArt(room.Draft, role, pixels);
                        output.Write(pixels);
                    }
                }
                request.Bytes = buffer.ToArray();
            }
            return request;
        }
    }
}
