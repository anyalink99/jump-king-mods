using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MegaMappingExpansion.Construction;

namespace WorldsmithExtension.Studio
{
    // use the game's 193 rays and twelve rings. a software strip avoids a WPF geometry per triangle
    internal sealed class PreviewLight
    {
        struct Vertex
        {
            internal double X, Y, Gain;
            internal Vertex(double x, double y, double gain)
            {
                X = x;
                Y = y;
                Gain = gain;
            }
        }

        public int X, Y, W, H;
        public float[] Gain;
        public BitmapSource Bitmap;
        public string Key;
        public void Allocate(int x, int y, int right, int bottom)
        {
            X = x;
            Y = y;
            W = right - x;
            H = bottom - y;
            if (W <= 0 || H <= 0)
                return;
            if (Gain == null || Gain.Length != W * H)
                Gain = new float[W * H];
            else
                Array.Clear(Gain, 0, Gain.Length);
        }

        void Strip(Vertex a, Vertex b, Vertex c)
        {
            if (a.Y > b.Y)
            {
                var tmp = b;
                b = a;
                a = tmp;
            }

            if (b.Y > c.Y)
            {
                var tmp = c;
                c = b;
                b = tmp;
            }

            if (a.Y > b.Y)
            {
                var tmp = b;
                b = a;
                a = tmp;
            }

            int y0 = Math.Max(Y, (int)Math.Ceiling(a.Y - .5)), y1 = Math.Min(Y + H, (int)Math.Ceiling(c.Y - .5));
            if (y1 <= y0)
                return;
            double s = 1 / (c.Y - a.Y);
            for (int y = y0; y < y1; y++)
            {
                double scan = y + .5;
                bool upper = scan < b.Y;
                var start = upper ? a : b;
                var end = upper ? b : c;
                double u = (scan - a.Y) * s, v = (scan - start.Y) / (end.Y - start.Y);
                double l = a.X + (c.X - a.X) * u, r = start.X + (end.X - start.X) * v;
                double f = a.Gain + (c.Gain - a.Gain) * u, g = start.Gain + (end.Gain - start.Gain) * v;
                if (l > r)
                {
                    double t = l;
                    l = r;
                    r = t;
                    t = f;
                    f = g;
                    g = t;
                }

                int first = Math.Max(X, (int)Math.Ceiling(l - .5)), last = Math.Min(X + W, (int)Math.Ceiling(r - .5));
                if (first >= last)
                    continue;
                double step = (g - f) / (r - l);
                double gain = f + (first + .5 - l) * step;
                int index = (y - Y) * W + first - X;
                for (int x = first; x < last; x++, gain += step)
                    Gain[index++] += (float)gain;
            }
        }

        static double Cast(double x, double y, double dx, double dy, double limit, Rect actor, IList<Point[]> contours, Func<int, int, bool> mask)
        {
            foreach (var points in contours)
                for (int i = 0; i < points.Length; i++)
                {
                    Point a = points[i], b = points[(i + 1) % points.Length];
                    double ex = b.X - a.X, ey = b.Y - a.Y, den = dx * ey - dy * ex;
                    if (Math.Abs(den) < 1e-10)
                        continue;
                    double distance = ((a.X - x) * ey - (a.Y - y) * ex) / den, along = ((a.X - x) * dy - (a.Y - y) * dx) / den;
                    if (distance >= 0 && distance < limit && along >= 0 && along <= 1)
                        limit = distance;
                }

            if (actor.IsEmpty && mask == null)
                return limit;
            int sx = dx < 0 ? -1 : 1, sy = dy < 0 ? -1 : 1;
            double ix = Math.Abs(dx) < 1e-10 ? double.PositiveInfinity : Math.Abs(1 / dx), iy = Math.Abs(dy) < 1e-10 ? double.PositiveInfinity : Math.Abs(1 / dy);
            int px = (int)Math.Floor(x + dx * 1e-8), py = (int)Math.Floor(y + dy * 1e-8);
            double nx = double.IsInfinity(ix) ? ix : (px + (sx > 0 ? 1 : 0) - x) / dx, ny = double.IsInfinity(iy) ? iy : (py + (sy > 0 ? 1 : 0) - y) / dy;
            for (double d = 0; d < limit;)
            {
                if (px >= 0 && px < 480 && py >= 0 && py < 360 && (GuideSilhouette.Inside(actor, px, py) || mask != null && mask(px, py)))
                    return d;
                d = Math.Min(nx, ny);
                if (d == nx)
                {
                    nx += ix;
                    px += sx;
                }

                if (d == ny)
                {
                    ny += iy;
                    py += sy;
                }
            }

            return limit;
        }

        static bool Contains(Point[] points, double x, double y)
        {
            bool inside = false;
            for (int i = 0; i < points.Length; i++)
            {
                Point a = points[i], b = points[(i + 1) % points.Length];
                if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
                    inside = !inside;
            }

            return inside;
        }

        internal void Beam(PreviewSpec s, Point p, double angle, double radius, double scale, double time, Rect actor, IList<Point[]> contours, Func<int, int, bool> mask, bool torch)
        {
            double phase = s.N("phase");
            double intensity = s.N("intensity", 1) + s.N("pulse") * Math.Sin((time / Math.Max(.001, s.N("period", 4)) + phase) * 2 * Math.PI);
            intensity *= 1 - s.N("flicker") * ScenicMath.Noise(time * s.N("flickerRate", 10) + phase);
            double clip = s.N("nearClip") * scale;
            if (intensity <= 0 || clip >= radius)
                return;
            double cone = Math.Min(360, Math.Max(.1, s.N("cone", torch ? 50 : 360))) * Math.PI / 180, axis = angle * Math.PI / 180;
            double softness = s.N("softness", torch ? .3 : .5), edge = s.N("edgeSoftness", -1), shadow = s.N("shadowSoftness", -1);
            if (edge < 0)
                edge = softness;
            if (shadow < 0)
                shadow = softness;
            bool blocked = !actor.IsEmpty || contours.Count > 0 || mask != null;
            double opacity = blocked ? ScenicMath.Unit(s.N("shadowOpacity", 1)) : 1, width = s.N("sourceWidth") * scale;
            double scatter = s.N("scatter") + (1 - opacity) * 10;
            int samples = width > 0 ? 8 : (!blocked || shadow == 0) ? 1 : 4;
            int steps = Math.Max(2, Math.Min(64, (int)s.N("steps", 4)));
            string style = s.Text("style", "current");
            double falloff = Math.Max(.05, s.N("falloff", 1));
            var previous = new Vertex[13];
            var current = new Vertex[13];
            for (int sample = scatter > 0 ? -1 : 0; sample < samples; sample++)
            {
                double jitter = sample < 0 ? 0 : radius * .025 * shadow, turn = sample * Math.PI / 2;
                double drift = sample < 0 ? 0 : width * ((sample + .5) / samples - .5);
                double x = p.X + Math.Cos(turn) * jitter - Math.Sin(axis) * drift, y = p.Y + Math.Sin(turn) * jitter + Math.Cos(axis) * drift;
                if (sample >= 0 && contours.Any(c => Contains(c, x, y)))
                    continue;
                double plane = clip - jitter * Math.Cos(turn - axis);
                double gain = intensity * (sample < 0 ? scatter * .1 : opacity / samples);
                for (int i = 0; i <= 192; i++)
                {
                    double a = axis + cone * (i / 192.0 - .5), dx = Math.Cos(a), dy = Math.Sin(a);
                    double limit = sample < 0 ? radius : Cast(x, y, dx, dy, radius, actor, contours, mask);
                    double value = cone >= Math.PI * 2 - .001 ? gain : gain * Math.Min(1, Math.Min(i, 192 - i) / (1 + edge * 16));
                    double start = 0, advance = Math.Cos(a - axis);
                    if (clip > 0)
                    {
                        if (advance > 1e-10)
                            start = Math.Max(0, plane / advance);
                        else if (advance < -1e-10)
                            limit = Math.Min(limit, plane / advance);
                        else if (plane > 0)
                            limit = 0;
                    }

                    if (start >= limit)
                    {
                        double tip = Math.Max(0, limit), shift = clip > 0 ? plane - tip * advance : 0;
                        var point = new Vertex(x + dx * tip + Math.Cos(axis) * shift, y + dy * tip + Math.Sin(axis) * shift, 0);
                        for (int j = 0; j <= 12; j++)
                            current[j] = point;
                    }
                    else
                        for (int j = 0; j <= 12; j++)
                        {
                            double distance = start + (limit - start) * j / 12;
                            double profile = j == 12 && style != "pixel" && style != "toon" ? 0 : ScenicMath.Profile(distance / Math.Max(1, radius), style, softness, falloff, steps);
                            current[j] = new Vertex(x + dx * distance, y + dy * distance, profile * value);
                        }

                    if (i > 0)
                        for (int j = 0; j < 12; j++)
                        {
                            Strip(previous[j], current[j], previous[j + 1]);
                            Strip(current[j], current[j + 1], previous[j + 1]);
                        }

                    var temp = previous;
                    previous = current;
                    current = temp;
                }
            }
        }

        internal void Finish(Color color, bool shade, Rect actor, double amount, double actorAmount)
        {
            var pixels = new int[W * H];
            for (int i = 0; i < pixels.Length; i++)
            {
                double v = Math.Max(0, Gain[i]);
                if (shade)
                {
                    double dark = actorAmount >= 0 && GuideSilhouette.Inside(actor, i % W + X, i / W + Y) ? actorAmount : amount * (1 - ScenicMath.Unit(v));
                    pixels[i] = (int)Math.Round(255 * ScenicMath.Unit(dark)) << 24;
                }
                else
                {
                    // premultiplied zero alpha preserves the destination and adds emitted RGB
                    pixels[i] = (int)Math.Min(255, color.R * v) << 16 | (int)Math.Min(255, color.G * v) << 8 | (int)Math.Min(255, color.B * v);
                }
            }

            Bitmap = BitmapSource.Create(W, H, 96, 96, PixelFormats.Pbgra32, null, pixels, W * 4);
            Bitmap.Freeze();
        }
    }
}
