using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace WorldsmithExtension.Studio
{
    // tile ids belong to a layer. pixel buffers stay readable by ordinary tools and exporters
    internal sealed class TileLinks
    {
        public readonly int Width, Height, Cols, Count;
        readonly int[][] ids;
        public TileLinks(Drawing d, int w, int h)
        {
            if (w <= 0 || h <= 0 || w > d.W || h > d.H)
                throw new InvalidDataException("Tile size exceeds the canvas.");
            Width = w;
            Height = h;
            Cols = d.W / w;
            Count = Cols * (d.H / h);
            ids = Enumerable.Range(0, d.Count).Select(f => new int[Count]).ToArray();
        }

        TileLinks(TileLinks previous, int[][] frames)
        {
            Width = previous.Width;
            Height = previous.Height;
            Count = previous.Count;
            Cols = previous.Cols;
            ids = frames;
        }

        public TileLinks FrameChange(int frame, int kind)
        {
            var next = ids.ToList();
            if (kind < 0)
                next.RemoveAt(frame);
            else
                next.Insert(frame + 1, kind == 0 ? new int[Count] : ids[frame]);
            return new TileLinks(this, next.ToArray());
        }

        public static bool Same(TileLinks a, TileLinks b)
        {
            return a == b || a != null && b != null && a.Width == b.Width && a.Height == b.Height && a.ids.Length == b.ids.Length && a.ids.Zip(b.ids, (x, y) => x == y || x.SequenceEqual(y)).All(x => x);
        }

        public void Save(BinaryWriter writer)
        {
            writer.Write(Width);
            writer.Write(Height);
            foreach (var frame in ids)
                foreach (int value in frame)
                    writer.Write(value);
        }

        public static TileLinks Read(BinaryReader reader, Drawing d)
        {
            var map = new TileLinks(d, reader.ReadInt32(), reader.ReadInt32());
            foreach (var frame in map.ids)
                for (int i = 0; i < frame.Length; ++i)
                    if ((frame[i] = reader.ReadInt32()) < 0)
                        throw new InvalidDataException("Invalid tile id.");
            return map;
        }

        int Offset(int index, int stride)
        {
            return index / Cols * Height * stride + index % Cols * Width;
        }

        bool Equal(int[] src, int a, int[] dst, int b, int stride)
        {
            for (int y = 0; y < Height; ++y, a += stride, b += stride)
                for (int x = 0; x < Width; x++)
                    if (src[a + x] != dst[b + x])
                        return false;
            return true;
        }

        void Copy(int[] src, int a, int[] dst, int b, int stride)
        {
            for (int y = 0; y < Height; ++y, a += stride, b += stride)
                Array.Copy(src, a, dst, b, Width);
        }

        public static TileLinks Group(Drawing d, int w, int h)
        {
            var layer = d.Layer;
            if (layer.Role == "Collision" || layer.Locked || layer.Styles.Any(s => s.X != 0 || s.Y != 0))
                throw new InvalidOperationException("Use an unlocked artwork layer without cel offsets.");
            var grid = new TileLinks(d, w, h);
            var variants = new Dictionary<long, List<int>>();
            int serial = 0;
            for (int f = 0; f < d.Count; ++f)
                for (int i = 0; i < grid.Count; ++i)
                {
                    var pixels = layer.Cels[f];
                    int p = grid.Offset(i, d.W);
                    long hash = 17;
                    bool filled = false;
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                        {
                            int color = pixels[p + d.W * y + x];
                            filled |= d.Resolve(color) >> 24 != 0;
                            hash = unchecked(hash * 16777619 ^ color);
                        }

                    if (!filled)
                        continue;
                    List<int> candidates;
                    if (!variants.TryGetValue(hash, out candidates))
                        variants[hash] = candidates = new List<int>();
                    foreach (int previous in candidates)
                    {
                        int frame = previous / grid.Count, tile = previous % grid.Count;
                        if (!grid.Equal(pixels, p, layer.Cels[frame], grid.Offset(tile, d.W), d.W))
                            continue;
                        grid.ids[f][i] = grid.ids[frame][tile];
                        break;
                    }

                    if (grid.ids[f][i] == 0)
                    {
                        candidates.Add(f * grid.Count + i);
                        grid.ids[f][i] = ++serial;
                    }
                }

            return grid;
        }

        public int At(int f, int x, int y)
        {
            if (x < 0 || y < 0 || x >= Cols * Width || y >= Count / Cols * Height)
                return -1;
            return ids[f][y / Height * Cols + x / Width];
        }

        public TileLinks Place(Drawing d, Int32Rect area, int source)
        {
            if (area.X % Width != 0 || area.Y % Height != 0 || area.Width % Width != 0 || area.Height % Height != 0)
                throw new InvalidOperationException("Select whole aligned tiles.");
            if (d.Layer.Locked)
                throw new InvalidOperationException("Unlock the active layer first.");
            int[] art = null;
            int start = 0;
            if (source > 0)
            {
                for (int f = 0; f < ids.Length; ++f)
                {
                    int slot = Array.IndexOf(ids[f], source);
                    if (slot < 0)
                        continue;
                    art = d.Layer.Cels[f];
                    start = Offset(slot, d.W);
                    break;
                }

                if (art == null)
                    throw new InvalidOperationException("Pick an existing tile number.");
            }

            var frames = (int[][])ids.Clone();
            var active = (int[])ids[d.Frame].Clone();
            var before = d.Pixels;
            for (int f = 0; f < ids.Length; f++)
                if (d.Layer.Cels[f] == before)
                    frames[f] = active;
            var target = source > 0 ? d.Write() : null;
            for (int y = area.Y; y < area.Y + area.Height; y += Height)
                for (int x = area.X; x < area.X + area.Width; x += Width)
                {
                    int i = y / Height * Cols + x / Width;
                    active[i] = source;
                    if (art != null)
                        Copy(art, start, target, Offset(i, d.W), d.W);
                }

            return new TileLinks(this, frames);
        }

        public static void Propagate(Drawing old, Drawing d)
        {
            if (old == null || old.W != d.W || old.H != d.H || old.Layers.Count != d.Layers.Count || old.Count != d.Count)
                return;
            for (int k = 0; k < d.Layers.Count; k++)
            {
                var layer = d.Layers[k];
                if (layer.Tiles != null && layer.Tiles == old.Layers[k].Tiles)
                    layer.Tiles.ApplyChanges(old.Layers[k], layer, d.W);
            }
        }

        void ApplyChanges(Plane before, Plane after, int stride)
        {
            var edited = new Dictionary<int, int>();
            var divergent = new HashSet<int>();
            for (int f = 0; f < ids.Length; f++)
            {
                if (before.Cels[f] == after.Cels[f])
                    continue;
                for (int i = 0; i < Count; i++)
                {
                    int id = ids[f][i], pos = Offset(i, stride), first;
                    if (id == 0 || Equal(before.Cels[f], pos, after.Cels[f], pos, stride))
                        continue;
                    if (!edited.TryGetValue(id, out first))
                        edited[id] = f * Count + i;
                    else if (!Equal(after.Cels[first / Count], Offset(first % Count, stride), after.Cels[f], pos, stride))
                        divergent.Add(id);
                }
            }

            if (edited.Count == 0)
                return;
            var frames = (int[][])ids.Clone();
            var clones = new Dictionary<int[], int[]>();
            for (int f = 0; f < ids.Length; f++)
            {
                var dest = after.Cels[f];
                int[] next = null;
                for (int i = 0; i < Count; ++i)
                {
                    int id = ids[f][i], first;
                    if (!edited.TryGetValue(id, out first))
                        continue;
                    int pos = Offset(i, stride), start = Offset(first % Count, stride);
                    var src = after.Cels[first / Count];
                    // a multi-tile stroke may give two instances different pixels. keep both edits
                    if (divergent.Contains(id))
                    {
                        if (Equal(before.Cels[f], pos, dest, pos, stride))
                            continue;
                        if (frames[f] == ids[f])
                            frames[f] = (int[])ids[f].Clone();
                        frames[f][i] = 0;
                        continue;
                    }

                    if (Equal(src, start, dest, pos, stride))
                        continue;
                    if (next == null && !clones.TryGetValue(dest, out next))
                        clones[dest] = next = (int[])dest.Clone();
                    Copy(src, start, next, pos, stride);
                }

                if (next != null)
                    after.Cels[f] = next;
            }

            if (divergent.Count > 0)
                after.Tiles = new TileLinks(this, frames);
        }
    }

    internal sealed partial class Shell
    {
        void LinkTiles()
        {
            ArtOnly();
            var bounds = Raster.Bounds(D, Doc.Selection);
            int w = Doc.Selection == null ? D.Grid : bounds.Width, h = Doc.Selection == null ? D.Grid : bounds.Height;
            var v = Ui.Ask(this, "Link matching tiles", "Width", w.ToString(), "Height", h.ToString());
            if (v == null)
                return;
            Change(d => d.Layer.Tiles = TileLinks.Group(d, Ui.Int(v[0], 1, d.W), Ui.Int(v[1], 1, d.H)));
        }

        void PlaceTile(bool detach)
        {
            ArtOnly();
            var grid = D.Layer.Tiles;
            if (grid == null || Doc.Selection == null)
                throw new InvalidOperationException("Link matching tiles, then select at least one full tile.");
            int source = 0;
            if (!detach)
            {
                var v = Ui.Ask(this, "Fill with linked tile", "Tile number", "1");
                if (v == null)
                    return;
                source = Ui.Int(v[0], 1, int.MaxValue);
            }

            var area = Raster.Bounds(D, Doc.Selection);
            Change(d => d.Layer.Tiles = grid.Place(d, area, source));
        }
    }
}
