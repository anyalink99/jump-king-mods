using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace WorldsmithExtension.Studio
{
    internal sealed class Raster
    {
        public int Swatch = -1;
        public int Color, Secondary, Size = 1, Opacity = 255, Step = 1, Tolerance;
        public bool Soft, Round, MirrorX, MirrorY, Tile, Dither, Perfect, Global;
        public bool[] Mask;
        public int[] Stamp;
        public int StampW, StampH;
        public string Tool = "Pencil";
        public Drawing D;
        public int[] Original, Image;
        readonly Random random = new Random();
        readonly HashSet<int> painted = new HashSet<int>();
        bool clearShape;
        public static int Channel(int v)
        {
            return Math.Max(0, Math.Min(255, v));
        }

        public static int Lerp(int a, int b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            int value = 0;
            for (int i = 0; i < 32; i += 8)
                value |= (int)Math.Round(((a >> i) & 255) * (1 - t) + ((b >> i) & 255) * t) << i;
            return value;
        }

        public void Start(Drawing d, bool[] selection, int step)
        {
            D = d;
            Step = step;
            Mask = selection;
            Original = D.Pixels;
            Image = D.Write();
            painted.Clear();
        }

        public void Reset()
        {
            Array.Copy(Original, Image, D.Size);
            painted.Clear();
        }

        public bool Collision
        {
            get
            {
                return D.Layer.Role == "Collision";
            }
        }

        public void Dot(int x, int y, int c)
        {
            Plot(x, y, c);
            if (MirrorX)
                Plot(D.W - x - 1, y, c);
            if (MirrorY)
                Plot(x, D.H - y - 1, c);
            if (MirrorX && MirrorY)
                Plot(D.W - x - 1, D.H - y - 1, c);
        }

        void Plot(int x, int y, int c)
        {
            if (Tile)
            {
                x = (x % D.W + D.W) % D.W;
                y = (y % D.H + D.H) % D.H;
            }

            if (x < 0 || y < 0 || x >= D.W || y >= D.H)
                return;
            int index = y * D.W + x;
            if (Mask != null && !Mask[index])
                return;
            if (Collision)
            {
                int first = (y / Step * Step) * D.W + x / Step * Step;
                if (!painted.Add(first))
                    return;
                bool clear = clearShape || Tool == "Eraser" || TerrainInk.Empty(c);
                for (int v = 0; v < Step; v++)
                    for (int u = 0; u < Step; u++)
                    {
                        int target = first + v * D.W + u;
                        if (!clear || !TerrainInk.Empty(Image[target]))
                            Image[target] = clear ? unchecked((int)0xffff00ff) : c | unchecked((int)0xff000000);
                    }
                return;
            }

            index = D.LocalIndex(index);
            if (index < 0)
                return;
            int prev = Original[index];
            if (Tool == "Shade")
            {
                int idx = D.Indexed ? prev : D.Palette.IndexOf(prev);
                if (idx < 0)
                    return;
                c = D.Palette[Math.Min(idx + 1, D.Palette.Count - 1)];
            }

            if (D.Indexed)
            {
                if (D.Layer.AlphaLock && prev == 0)
                    return;
                Image[index] = Tool == "Eraser" ? 0 : Swatch > 0 && Swatch < D.Palette.Count && D.Palette[Swatch] == c ? Swatch : D.Closest(c);
                return;
            }

            int next = Tool == "Eraser" ? Lerp(prev, prev & 0xffffff, Opacity / 255.0) : Drawing.Mix(prev, c, Opacity, "Normal");
            if (D.Layer.AlphaLock)
                next = (prev & unchecked((int)0xff000000)) | (next & 0xffffff);
            Image[index] = next;
        }

        public void Brush(int x, int y)
        {
            if (Tool == "Stamp" && Stamp != null)
            {
                int sx = x / StampW * StampW, sy = y / StampH * StampH;
                for (int v = 0; v < StampH; v++)
                    for (int u = 0; u < StampW; u++)
                    {
                        int p = Stamp[v * StampW + u];
                        if (p >> 24 != 0)
                            Dot(sx + u, sy + v, p);
                    }

                return;
            }

            if (Tool == "Spray")
            {
                int radius = Math.Max(2, Size);
                for (int n = 0; n < radius; n++)
                {
                    int i = random.Next(-radius, radius + 1), j = random.Next(-radius, radius + 1);
                    if (i * i + j * j <= radius * radius)
                        Dot(x + i, y + j, Color);
                }

                return;
            }

            int s = Size;
            for (int i = 0; i < s; i++)
                for (int j = 0; j < s; j++)
                {
                    double dx = i - (s - 1) * .5, dy = j - (s - 1) * .5;
                    if (Soft && !Collision && !D.Indexed)
                    {
                        double amount = Math.Min(1, Math.Max(0, 1 - Math.Sqrt(dx * dx + dy * dy) * 2 / s));
                        int alpha = (int)((uint)Color >> 24);
                        int c = (Color & 0xffffff) | ((int)(amount * alpha) << 24);
                        if (amount > 0)
                            Dot(x + i - s / 2, y + j - s / 2, c);
                    }
                    else if (!Round || dx * dx + dy * dy <= s * s * .25)
                        Dot(x + i * Step - (s / 2) * Step, y + j * Step - (s / 2) * Step, Color);
                }
        }

        public static void Line(int x, int y, int toX, int toY, Action<int, int> brush)
        {
            int dx = Math.Abs(toX - x), sx = x < toX ? 1 : -1, dy = -Math.Abs(toY - y), sy = y < toY ? 1 : -1, err = dx + dy;
            for (;;)
            {
                brush(x, y);
                if (x == toX && y == toY)
                    break;
                int e = err * 2;
                if (e >= dy)
                {
                    err += dy;
                    x += sx;
                }

                if (e <= dx)
                {
                    err += dx;
                    y += sy;
                }
            }
        }

        public void Stroke(List<Point> path)
        {
            int last = path.Count - 1;
            var a = path[Math.Max(0, last - 1)];
            var b = path[last];
            Line((int)a.X, (int)a.Y, (int)b.X, (int)b.Y, Brush);
            if (!Perfect || Size != 1 || Collision || last < 2 || Tool != "Pencil")
                return;
            var p = path[last - 2];
            if ((p - a).Length == 1 && (a - b).Length == 1 && (p - b).LengthSquared == 2)
            {
                int i = (int)a.Y * D.W + (int)a.X;
                if (a.X >= 0 && a.Y >= 0 && a.X < D.W && a.Y < D.H)
                {
                    int local = D.LocalIndex(i);
                    if (local >= 0)
                        Image[local] = Original[local];
                }

                path.RemoveAt(last - 1);
            }
        }

        public static bool Ellipse(double x, double y, double rx, double ry)
        {
            return x * x / (rx * rx) + y * y / (ry * ry) <= 1;
        }

        public void Shape(int ax, int ay, int bx, int by, bool filled, bool erase = false)
        {
            clearShape = erase && Collision;
            try { ShapeCore(ax, ay, bx, by, filled); }
            finally { clearShape = false; }
        }

        void ShapeCore(int ax, int ay, int bx, int by, bool filled)
        {
            int left = Math.Min(ax, bx), top = Math.Min(ay, by), right = Math.Max(ax, bx), bottom = Math.Max(ay, by);
            double rx = (right - left + 1) * .5, ry = (bottom - top + 1) * .5, cx = (right + left) * .5, cy = (top + bottom) * .5;
            if (Tool == "Line")
            {
                Line(ax, ay, bx, by, Brush);
                return;
            }

            if (Tool == "Rectangle" && !filled)
            {
                Line(ax, ay, bx, ay, Brush);
                Line(bx, ay, bx, by, Brush);
                Line(bx, by, ax, by, Brush);
                Line(ax, by, ax, ay, Brush);
                return;
            }

            if (Tool == "Gradient")
            {
                double dx = bx - ax, dy = by - ay, len = Math.Max(1, dx * dx + dy * dy);
                for (int y = 0; y < D.H; y++)
                    for (int x = 0; x < D.W; x++)
                    {
                        double t = ((x - ax) * dx + (y - ay) * dy) / len;
                        if (Dither)
                            t = Math.Floor(t * 5 + ((x % 2) * 2 + (x + y) % 2) / 4.0) / 5;
                        Dot(x, y, Lerp(Color, Secondary, t));
                    }

                return;
            }

            for (int y = top; y <= bottom; y++)
                for (int x = left; x <= right; x++)
                {
                    if (Tool == "Ellipse")
                    {
                        double dx = Math.Abs(x - cx), dy = Math.Abs(y - cy);
                        if (!Ellipse(dx, dy, rx, ry))
                            continue;
                        if (!filled && Ellipse(dx + 1, dy, rx, ry) && Ellipse(dx, dy + 1, rx, ry))
                            continue;
                    }

                    if (filled)
                        Dot(x, y, Color);
                    else
                        Brush(x, y);
                }
        }

        public void Curve(Point a, Point control, Point b)
        {
            Point prev = a;
            int n = (int)((control - a).Length + (b - control).Length) * 2 + 1;
            for (int i = 1; i <= n; i++)
            {
                double t = (double)i / n;
                Point p = a + 2 * t * (1 - t) * (control - a) + t * t * (b - a);
                Line((int)prev.X, (int)prev.Y, (int)p.X, (int)p.Y, Brush);
                prev = p;
            }
        }

        public bool[] Flood(int x, int y, int[] source, bool[] mask)
        {
            int start = y * D.W + x, target = source[start];
            var seen = new bool[D.Size];
            var todo = new Queue<int>();
            Action<int> add = i =>
            {
                if (seen[i] || (mask != null && !mask[i]))
                    return;
                int c = source[i];
                if (D.Indexed && c != target)
                    return;
                if (!D.Indexed && ((c >> 24) != 0 || (target >> 24) != 0))
                    for (int j = 0; j < 32; j += 8)
                        if (Math.Abs(((c >> j) & 255) - ((target >> j) & 255)) > Tolerance)
                            return;
                seen[i] = true;
                if (!Global)
                    todo.Enqueue(i);
            };
            if (Global)
            {
                for (int i = 0; i < D.Size; i++)
                    add(i);
            }
            else
                add(start);
            while (todo.Count > 0)
            {
                int i = todo.Dequeue();
                if (i % D.W > 0)
                    add(i - 1);
                if (i % D.W < D.W - 1)
                    add(i + 1);
                if (i >= D.W)
                    add(i - D.W);
                if (i + D.W < D.Size)
                    add(i + D.W);
            }

            return seen;
        }

        public static bool[] Select(Drawing d, List<Point> path, string tool)
        {
            var a = path[0];
            var b = path.Last();
            var mask = new bool[d.Size];
            int x0 = (int)Math.Max(0, path.Min(p => p.X)), y0 = (int)Math.Max(0, path.Min(p => p.Y));
            int x1 = (int)Math.Min(d.W - 1, path.Max(p => p.X)), y1 = (int)Math.Min(d.H - 1, path.Max(p => p.Y));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    bool inside = tool == "Select";
                    if (tool == "Oval select")
                        inside = Ellipse(2 * x - a.X - b.X, 2 * y - a.Y - b.Y, Math.Abs(a.X - b.X) + 1, Math.Abs(a.Y - b.Y) + 1);
                    if (tool == "Lasso")
                        for (int i = 0, j = path.Count - 1; i < path.Count; j = i++)
                        {
                            Point p = path[i], q = path[j];
                            if ((p.Y > y) != (q.Y > y) && x < (q.X - p.X) * (y - p.Y) / (q.Y - p.Y) + p.X)
                                inside = !inside;
                        }

                    mask[y * d.W + x] = inside;
                }

            return mask;
        }

        public static Int32Rect Bounds(Drawing d, bool[] mask)
        {
            if (mask == null)
                return new Int32Rect(0, 0, d.W, d.H);
            int x0 = d.W, y0 = d.H, x1 = -1, y1 = -1;
            for (int i = 0; i < mask.Length; i++)
                if (mask[i])
                {
                    x0 = Math.Min(x0, i % d.W);
                    y0 = Math.Min(y0, i / d.W);
                    x1 = Math.Max(x1, i % d.W);
                    y1 = Math.Max(y1, i / d.W);
                }

            if (x1 < 0)
                throw new InvalidOperationException("The selection is empty.");
            return new Int32Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        }

        public static bool[] Transform(Drawing d, bool[] mask, int dx, int dy, string operation)
        {
            bool terrain = d.Layer.Role == "Collision";
            var bounds = Bounds(d, mask);
            var source = d.Pixels;
            var pixels = d.Write();
            var moved = new bool[d.Size];
            for (int i = 0; i < d.Size; i++)
                if (mask == null || mask[i])
                {
                    int local = d.LocalIndex(i);
                    if (local >= 0)
                        pixels[local] = terrain ? unchecked((int)0xffff00ff) : 0;
                }

            for (int i = 0; i < d.Size; i++)
                if (mask == null || mask[i])
                {
                    int x = i % d.W, y = i / d.W;
                    if (operation == "Flip X")
                        x = 2 * bounds.X + bounds.Width - 1 - x;
                    if (operation == "Flip Y")
                        y = 2 * bounds.Y + bounds.Height - 1 - y;
                    if (operation == "Rotate")
                    {
                        int old = x;
                        x = bounds.X + bounds.Height - 1 - y + bounds.Y;
                        y = bounds.Y + old - bounds.X;
                    }

                    x += dx;
                    y += dy;
                    if (x < 0 || y < 0 || x >= d.W || y >= d.H)
                        continue;
                    int dest = d.LocalIndex(y * d.W + x), origin = d.LocalIndex(i);
                    if (dest < 0 || origin < 0)
                        continue;
                    pixels[dest] = terrain ? source[origin] : d.Indexed ? (source[origin] == 0 ? pixels[dest] : source[origin]) : Drawing.Mix(pixels[dest], source[origin], 255, "Normal");
                    moved[y * d.W + x] = true;
                }

            return mask == null ? null : moved;
        }

        public static bool[] Grow(Drawing d, bool[] mask, bool expand)
        {
            if (mask == null)
                throw new InvalidOperationException("Make a selection first.");
            var result = (bool[])mask.Clone();
            for (int i = 0; i < d.Size; i++)
                if (mask[i] == expand)
                {
                    if (i % d.W > 0)
                        result[i - 1] = expand;
                    if (i % d.W < d.W - 1)
                        result[i + 1] = expand;
                    if (i >= d.W)
                        result[i - d.W] = expand;
                    if (i + d.W < d.Size)
                        result[i + d.W] = expand;
                }

            return result;
        }
    }
}
