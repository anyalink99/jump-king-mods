using System;
using System.Collections.Generic;

namespace WorldsmithExtension.Studio
{
    // room cels have one frame. keep runs of changed pixels, including both ends for redo
    internal sealed class RoomDelta
    {
        readonly List<int> runs = new List<int>();
        int[] oldPixels, newPixels;
        public long Bytes
        {
            get
            {
                return 4L * runs.Capacity + 8L * oldPixels.Length;
            }
        }

        public RoomDelta(Drawing before, Drawing after)
        {
            int length = 0;
            for (int layer = 0; layer < before.Layers.Count; ++layer)
            {
                var old = before.Layers[layer].Cels[0];
                var next = after.Layers[layer].Cels[0];
                if (old == next)
                    continue;
                for (int i = 0; i < old.Length;)
                {
                    if (old[i] == next[i])
                    {
                        ++i;
                        continue;
                    }

                    int start = i++;
                    while (i < old.Length && old[i] != next[i])
                        ++i;
                    runs.Add(layer);
                    runs.Add(start);
                    runs.Add(i - start);
                    length += i - start;
                }
            }

            oldPixels = new int[length];
            newPixels = new int[length];
            int pos = 0;
            for (int j = 0; j < runs.Count; j += 3)
            {
                int layer = runs[j], start = runs[j + 1], n = runs[j + 2];
                Array.Copy(before.Layers[layer].Cels[0], start, oldPixels, pos, n);
                Array.Copy(after.Layers[layer].Cels[0], start, newPixels, pos, n);
                pos += n;
            }
        }

        public static Drawing Metadata(Drawing source)
        {
            var result = source.Snapshot();
            foreach (var layer in result.Layers)
                layer.Cels.Clear();
            return result;
        }

        public void Replay(Drawing current, Drawing target, bool redo)
        {
            for (int i = 0; i < current.Layers.Count; ++i)
                target.Layers[i].Cels.Add(current.Layers[i].Cels[0]);
            int previous = -1, pos = 0;
            for (int j = 0; j < runs.Count; j += 3)
            {
                int layer = runs[j], start = runs[j + 1], n = runs[j + 2];
                var dest = target.Layers[layer].Cels;
                if (layer != previous)
                    dest[0] = (int[])dest[0].Clone();
                Array.Copy(redo ? newPixels : oldPixels, pos, dest[0], start, n);
                pos += n;
                previous = layer;
            }
        }
    }
}
