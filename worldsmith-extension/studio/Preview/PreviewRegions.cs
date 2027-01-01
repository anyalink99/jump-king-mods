using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WorldsmithExtension.Studio
{
    // an open stroke changes pixels in place. keep the last displayed values to catch those writes as well as undo
    internal sealed class PreviewRegions
    {
        const int W = 480, H = 360, Tile = 16;
        sealed class Layer
        {
            public int[] Buffer;
            public int[] Old;
            public int Alpha;
            public string Mode;
            public CelStyle Style;
            public bool[] Mask;
        }

        readonly List<Layer> layers = new List<Layer>();
        public WriteableBitmap Bitmap { get; private set; }

        readonly int[] pixels = new int[W * H];
        readonly bool[] dirty = new bool[(H + Tile - 1) / Tile * (W / Tile)];
        public int Uploaded { get; private set; }

        public bool Refresh;
        public void Replace(int[] ink)
        {
            Refresh = true;
            Update(null, null, ink);
        }

        public void Update(Drawing drawing, IList<Plane> planes, int[] ink = null)
        {
            int count = ink == null ? planes.Count : 1;
            bool rebuild = layers.Count != count || Bitmap == null;
            bool changed = false;
            Uploaded = 0;
            if (rebuild)
            {
                layers.Clear();
                for (int i = 0; i < count; i++)
                    layers.Add(new Layer());
            }

            for (int i = 0; i < count; i++)
            {
                var old = layers[i];
                var next = ink == null ? planes[i] : null;
                var buffer = next == null ? ink : next.Cels[0];
                var style = next == null ? new CelStyle() : next.Styles[0];
                int alpha = next == null ? 255 : next.Opacity;
                string mode = next == null ? "Normal" : next.Mode;
                bool[] mask = next == null ? null : next.Mask;
                if (!rebuild && !Refresh && old.Buffer == buffer && old.Alpha == alpha && old.Mode == mode && old.Style.Equals(style) && old.Mask == mask)
                    continue;
                var source = ink ?? drawing.Display(next, 0);
                if (old.Alpha != alpha || old.Mode != mode)
                    rebuild = true;
                old.Buffer = buffer;
                old.Mode = mode;
                old.Alpha = alpha;
                old.Style = style;
                old.Mask = mask;
                if (old.Old == null)
                    old.Old = new int[W * H];
                if (rebuild)
                    Array.Copy(source, old.Old, W * H);
                else
                    for (int y = 0; y < H; y++)
                    {
                        int start = y * W;
                        for (int x = 0; x < W; x++)
                        {
                            int index = start + x;
                            if (old.Old[index] == source[index])
                                continue;
                            changed = true;
                            dirty[y / Tile * (W / Tile) + x / Tile] = true;
                            old.Old[index] = source[index];
                        }
                    }
            }

            Refresh = false;
            if (!rebuild && !changed)
                return;
            if (Bitmap == null)
                Bitmap = new WriteableBitmap(W, H, 96, 96, PixelFormats.Bgra32, null);
            if (rebuild)
            {
                Upload(new Int32Rect(0, 0, W, H));
                Array.Clear(dirty, 0, dirty.Length);
                return;
            }

            for (int y = 0; y < H; y += Tile)
                for (int x = 0; x < W; x += Tile)
                {
                    int n = y / Tile * (W / Tile) + x / Tile;
                    if (!dirty[n])
                        continue;
                    int first = x;
                    while (x < W && dirty[n])
                    {
                        dirty[n++] = false;
                        x += Tile;
                    }

                    Upload(new Int32Rect(first, y, x - first, Math.Min(Tile, H - y)));
                }
        }

        void Upload(Int32Rect area)
        {
            for (int y = area.Y; y < area.Y + area.Height; y++)
                for (int x = area.X; x < area.X + area.Width; x++)
                {
                    int i = y * W + x;
                    if (layers.Count == 1 && layers[0].Alpha == 255)
                    {
                        pixels[i] = layers[0].Old[i];
                        continue;
                    }

                    int value = 0;
                    for (int l = 0; l < layers.Count; l++)
                    {
                        var layer = layers[l];
                        int source = layer.Old[i];
                        if (source != 0)
                            value = Drawing.Mix(value, source, layer.Alpha, layer.Mode);
                    }

                    pixels[i] = value;
                }

            Bitmap.WritePixels(area, pixels, W * 4, area.X, area.Y);
            Uploaded += area.Width * area.Height;
        }
    }
}
