using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        internal static IEnumerable<string> RegisteredBlocks
        {
            get
            {
                return library.Value;
            }
        }
    }

    // the display palette never enters the editable buffer, even for the eyedropper
    internal static class TerrainInk
    {
        static readonly Lazy<Dictionary<int, string>> owners = new Lazy<Dictionary<int, string>>(() => Shell.RegisteredBlocks.ToDictionary(s => Ui.Rgb(s.Substring(0, 7)) & 0xffffff, s => s.Substring(7).Trim()));
        internal static bool Empty(int c)
        {
            return c >> 24 == 0 || (c & 0xffffff) == 0xff00ff;
        }

        internal static bool SlopeNeighbor(int c)
        {
            if (Empty(c))
                return false;
            int rgb = c & 0xffffff;
            return rgb != 0x00aaaa && rgb != 0xffffff && rgb != 0xb6ff00;
        }

        public static string Describe(int c)
        {
            if (Empty(c))
                return "Empty";
            string label;
            switch (c & 0xffffff)
            {
                case 0:
                    return "Solid";
                case 0xff0000:
                    return "Slope (estimated)";
                case 0x00ffff:
                    return "Ice";
                case 0xffff00:
                    return "Snow";
                case 0xff6a00:
                    return "Sand";
                case 0x00aaaa:
                    return "Water";
                case 0x808080:
                    return "Fake";
                case 0xffffff:
                    return "No wind";
                case 0xb6ff00:
                    return "Quark";
                default:
                    return !owners.Value.TryGetValue(c & 0xffffff, out label) ? "Unknown" : label.Contains(" / ") ? "Multiple providers" : label.Split(' ')[0];
            }
        }

        static int Style(int c, int x, int y)
        {
            switch (c & 0xffffff)
            {
                case 0:
                    return (x + y) % 8 == 0 ? 0x67e3e1 : 0x17aebc;
                case 0xff0000:
                    return 0xff794a;
                case 0x00ffff:
                    return (x + y) % 5 == 0 ? 0xffffff : 0x80d4ff;
                case 0xffff00:
                    return (x + y * 3) % 7 == 0 ? 0xffc246 : 0xffeb9f;
                case 0xff6a00:
                    return (x * 5 + y * 3) % 7 == 0 ? 0x975134 : 0xf6bc7e;
                case 0x00aaaa:
                    return (y + ((x / 3) & 1)) % 5 == 0 ? 0x95e3ff : 0x287ce8;
                case 0x808080:
                    return ((x / 3 + y / 3) & 1) == 0 ? 0x7d6994 : 0xbda2df;
                case 0xffffff:
                    return x % 4 == 0 ? 0xe7dffd : 0x8e88a4;
                case 0xb6ff00:
                    return 0xccf94a;
                default:
                    string label;
                    if (!owners.Value.TryGetValue(c & 0xffffff, out label))
                        return (x + y) % 5 == 0 ? 0x341e41 : 0xff6bd1;
                    if (label.Contains(" / "))
                        return (x + y) % 6 < 3 ? 0xff5233 : 0xffec50;
                    return (c & 0xfefefe) / 2 + 0x756476;
            }
        }

        static bool NativeSolid(int rgb)
        {
            return rgb == 0 || rgb == 0xff0000 || rgb == 0x00ffff || rgb == 0xffff00 || rgb == 0xff6a00;
        }

        static string Face(bool left, bool right, bool up, bool down)
        {
            return right && down ? "TopLeft" : left && down ? "TopRight" : right && up ? "BottomLeft" : left && up ? "BottomRight" : null;
        }

        static void Segment(StreamGeometryContext pen, int x, int y, int u, int v)
        {
            pen.BeginFigure(new Point(x, y), false, false);
            pen.LineTo(new Point(u, v), true, false);
        }

        internal static Geometry Contacts(int[] pixels, int step, string shapes, Func<int, int, bool> adjacent, out bool approximate, out bool lower)
        {
            var aliases = new Dictionary<int, string>();
            var sources = new Dictionary<int, int>();
            if (!string.IsNullOrEmpty(shapes))
                foreach (var e in MapProject.Parse(shapes).Descendants("Slope"))
                {
                    int key = Ui.Rgb((string)e.Attribute("color") ?? "") & 0xffffff;
                    aliases[key] = (string)e.Attribute("shape");
                    sources[key] = Ui.Rgb((string)e.Attribute("source") ?? "#ffffff") & 0xffffff;
                }

            int width = 480 / step, height = 360 / step;
            var sides = new byte[width * height];
            bool foreign = false;
            Func<int, int, bool> edge = (x, y) =>
            {
                if (x < 0 || x >= 480)
                    return true;
                if (y < 0 || y >= 360)
                    return adjacent != null && adjacent(x, y);
                int color = pixels[y * 480 + x];
                if (Empty(color))
                    return false;
                int rgb = color & 0xffffff;
                if (sources.ContainsKey(rgb))
                    rgb = sources[rgb];
                if (!NativeSolid(rgb) && rgb != 0x808080 && SlopeNeighbor(color))
                    foreign = true;
                return NativeSolid(rgb) || rgb == 0x808080;
            };
            var result = new StreamGeometry();
            lower = false;
            using (var contour = result.Open())
            {
                for (int y = 0; y < 360; y += step)
                    for (int x = 0; x < 480; x += step)
                    {
                        int color = pixels[y * 480 + x];
                        if (Empty(color))
                            continue;
                        int rgb = color & 0xffffff;
                        string face;
                        aliases.TryGetValue(rgb, out face);
                        if (sources.ContainsKey(rgb))
                            rgb = sources[rgb];
                        if (!NativeSolid(rgb))
                        {
                            if (face != null || rgb != 0x808080 && SlopeNeighbor(color))
                                foreign = true;
                            continue;
                        }

                        if (rgb == 0xff0000 && face == null)
                        {
                            face = Face(edge(x - step, y), edge(x + step, y), edge(x, y - step), edge(x, y + step));
                            if (face == null)
                            {
                                foreign = true;
                                continue;
                            }
                        }

                        int i = y / step * width + x / step;
                        switch (face)
                        {
                            case "TopLeft":
                                sides[i] = 2 | 8;
                                Segment(contour, x + step, y, x, y + step);
                                break;
                            case "TopRight":
                                sides[i] = 1 | 8;
                                Segment(contour, x, y, x + step, y + step);
                                break;
                            // MakeLines shares this diagonal for both lower faces. the normals still differ
                            case "BottomLeft":
                            case "BottomRight":
                                lower = true;
                                sides[i] = 1 | 4;
                                Segment(contour, x + step, y, x, y + step);
                                break;
                            default:
                                sides[i] = 15;
                                break;
                        }
                    }

                for (int y = 0; y <= height; y++)
                {
                    int start = -1;
                    for (int x = 0; x <= width; x++)
                    {
                        int i = y * width + x;
                        bool line = x < width && ((y < height && (sides[i] & 4) != 0) ^ (y > 0 && (sides[i - width] & 8) != 0));
                        if (line && start < 0)
                            start = x;
                        if (!line && start >= 0)
                        {
                            Segment(contour, start * step, y * step, x * step, y * step);
                            start = -1;
                        }
                    }
                }

                for (int x = 0; x <= width; x++)
                {
                    int start = -1;
                    for (int y = 0; y <= height; y++)
                    {
                        int i = y * width + x;
                        bool line = y < height && ((x < width && (sides[i] & 1) != 0) ^ (x > 0 && (sides[i - 1] & 2) != 0));
                        if (line && start < 0)
                            start = y;
                        if (!line && start >= 0)
                        {
                            Segment(contour, x * step, start * step, x * step, y * step);
                            start = -1;
                        }
                    }
                }
            }

            result.Freeze();
            approximate = foreign;
            return result;
        }

        internal static int[] Build(int[] pixels, int step, string mode, string slopes, Func<int, int, bool> adjacent)
        {
            if (mode == "Raw")
                return pixels;
            var aliases = new Dictionary<int, string>();
            var sources = new Dictionary<int, int>();
            if (!string.IsNullOrEmpty(slopes))
                foreach (var slope in MapProject.Parse(slopes).Descendants("Slope"))
                {
                    int code = Ui.Rgb((string)slope.Attribute("color") ?? "") & 0xffffff;
                    aliases[code] = (string)slope.Attribute("shape");
                    sources[code] = Ui.Rgb((string)slope.Attribute("source") ?? "#ffffff") & 0xffffff;
                }

            Func<int, int, bool> solid = (x, y) =>
            {
                if (x < 0 || x >= 480 || y < 0 || y >= 360)
                    return adjacent != null ? adjacent(x, y) : x < 0 || x >= 480;
                int value = pixels[y * 480 + x], rgb = value & 0xffffff;
                if (Empty(value))
                    return false;
                if (sources.ContainsKey(rgb))
                    rgb = sources[rgb];
                return mode == "Contact" ? NativeSolid(rgb) || rgb == 0x808080 : SlopeNeighbor(value);
            };
            var ink = new int[pixels.Length];
            const int opaque = unchecked((int)0xff000000);
            for (int y = 0; y < 360; y += step)
                for (int x = 0; x < 480; x += step)
                {
                    int c = pixels[y * 480 + x];
                    if (Empty(c))
                        continue;
                    string face;
                    aliases.TryGetValue(c & 0xffffff, out face);
                    if ((c & 0xffffff) == 0xff0000 && (step > 1 || mode == "Contact") && face == null)
                    {
                        bool left = solid(x - step, y), right = solid(x + step, y), down = solid(x, y + step), up = solid(x, y - step);
                        face = Face(left, right, up, down);
                    }

                    if (mode == "Contact")
                    {
                        int rgb = c & 0xffffff;
                        if (sources.ContainsKey(rgb))
                            rgb = sources[rgb];
                        if (!NativeSolid(rgb) || face == null && rgb == 0xff0000)
                            continue;
                        if (face == "BottomLeft")
                            face = "BottomRight";
                    }

                    for (int v = 0; v < step; ++v)
                        for (int u = 0; u < step; ++u)
                        {
                            if (face == "TopLeft" && u + v < step - 1 || face == "TopRight" && v < u || face == "BottomLeft" && v > u || face == "BottomRight" && v + u >= step)
                                continue;
                            ink[(y + v) * 480 + x + u] = opaque | Style(face != null ? 0xff0000 : c, x + u, y + v);
                        }
                }

            if (mode == "Surface" || mode == "Contact")
                return ink;
            // opposing rims stay visible against paper-white skies and black caves
            for (int i = 0; i < ink.Length; ++i)
            {
                int x = i % 480, y = i / 480;
                bool filled = ink[i] < 0;
                if (x > 0 && (ink[i - 1] < 0) != filled || x < 479 && (ink[i + 1] < 0) != filled || y > 0 && (ink[i - 480] < 0) != filled || y < 359 && (ink[i + 480] < 0) != filled)
                    ink[i] = filled ? opaque | (step == 1 ? (ink[i] & 0xfefefe) / 2 + 0x737d7e : 0xeafafd) : 0x7f090e18;
            }

            for (int i = 0; i < ink.Length; ++i)
                if (ink[i] > 0)
                    ink[i] = opaque | 0x090e18;
            return ink;
        }
    }
}
