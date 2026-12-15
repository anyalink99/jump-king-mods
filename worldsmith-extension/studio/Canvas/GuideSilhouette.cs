using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MegaMappingExpansion;

namespace WorldsmithExtension.Studio
{
    internal sealed class KingAlpha
    {
        public readonly int Width, Height, DX, DY;
        readonly byte[] alpha;
        BitmapSource bitmap;
        Color last;
        internal KingAlpha(byte[] pixels, int w, int h, int dx, int dy)
        {
            if (w <= 0 || h <= 0 || w > 1024 || h > 1024 || pixels.Length != w * h)
                throw new InvalidDataException("Invalid actor mask.");
            Width = w;
            Height = h;
            DX = dx;
            DY = dy;
            alpha = (byte[])pixels.Clone();
        }

        internal bool Covers(int x, int y)
        {
            x -= DX;
            y -= DY;
            return x >= 0 && y >= 0 && x < Width && y < Height && alpha[y * Width + x] > 0;
        }

        internal void Draw(DrawingContext g, Point feet, Brush fill)
        {
            var color = ((SolidColorBrush)fill).Color;
            if (bitmap == null || last != color)
            {
                int rgb = color.R << 16 | color.G << 8 | color.B;
                bitmap = Storage.Bitmap(Width, Height, alpha.Select(a => ((a * color.A / 255) << 24) | rgb).ToArray());
                last = color;
            }

            g.DrawImage(bitmap, new Rect(Math.Floor(feet.X) + DX, Math.Floor(feet.Y) + DY, Width, Height));
        }
    }

    internal static class GuideSilhouette
    {
        internal static string Game()
        {
            var bundle = AppDomain.CurrentDomain.BaseDirectory;
            string steam = (string)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
            return SteamInstallations.Game(bundle, bundle, steam);
        }

        static readonly Lazy<KingAlpha[, ]> regular = new Lazy<KingAlpha[, ]>(Load);
        static KingAlpha[, ] Load()
        {
            var masks = new KingAlpha[2, 5];
            try
            {
                string game = Game();
                if (string.IsNullOrEmpty(game))
                    return masks;
                string path = Path.Combine(game, @"Content\king\base.xnb");
                CollisionXnb.ReadTexture(path, (r, w, h) =>
                {
                    if (w < 416 || h < 96 || w > 4096 || h > 4096)
                        throw new InvalidDataException("Unrecognized king sheet.");
                    // Regular.MySampleSprites. each 48 px tile is anchored at the bottom centre
                    var rows = r.ReadBytes(96 * w * 4);
                    r.BaseStream.Position = r.BaseStream.Length;
                    for (int i = 0; i < 5; i++)
                        for (int facing = 0; facing < 2; facing++)
                        {
                            byte[] alpha = new byte[48 * 48];
                            int ox = 224 + Math.Max(0, i - 1) * 48, oy = i == 0 ? 0 : 48;
                            for (int y = 0; y < 48; y++)
                                for (int x = 0; x < 48; x++)
                                    alpha[y * 48 + x] = rows[4 * ((oy + y) * w + ox + (facing == 1 ? 47 - x : x)) + 3];
                            if (alpha.Any(c => c != 0))
                                masks[facing, i] = new KingAlpha(alpha, 48, 48, -24, -48);
                        }
                });
            }
            catch (Exception e)
            {
                System.Diagnostics.Trace.WriteLine(e.Message);
            }

            return masks;
        }

        [ThreadStatic]
        static KingAlpha current;
        [ThreadStatic]
        static byte[] source;
        [ThreadStatic]
        static bool live;
        [ThreadStatic]
        static int revision;
        internal static int Revision
        {
            get
            {
                return revision;
            }
        }

        internal static bool Available
        {
            get
            {
                return regular.Value[0, 0] != null;
            }
        }

        internal static bool ShowBox;
        static string levelSettings;
        static Rect spawn = Rect.Empty;
        internal static Rect Spawn(Document doc)
        {
            string xml;
            if (!doc.Data.Texts.TryGetValue("level_settings.xml", out xml))
                return Rect.Empty;
            if (xml != levelSettings)
            {
                levelSettings = xml;
                spawn = Rect.Empty;
                try
                {
                    var p = MapProject.Parse(xml).Descendants("StartData").Select(e => e.Element("Position")).FirstOrDefault();
                    int x, y;
                    if (p != null && int.TryParse((string)p.Element("X"), out x) && int.TryParse((string)p.Element("Y"), out y))
                        spawn = new Rect(x, y, KingBody.Read(xml).Width, KingBody.Read(xml).Height);
                }
                catch (System.Xml.XmlException)
                {
                    return Rect.Empty;
                }
            }

            var box = spawn;
            if (box.IsEmpty)
                return box;
            box.Offset(0, (doc.Project.Screen - 1) * 360);
            return box.Y >= 0 && box.Y < 360 ? box : Rect.Empty;
        }

        internal static void Select(bool connected, bool left)
        {
            var old = current;
            live = connected;
            if (!live)
            {
                current = regular.Value[left ? 1 : 0, 0];
                source = null;
            }
            else if (LiveLink.PlayerAlpha == null || !LiveLink.PoseFresh)
            {
                source = null;
                current = null;
            }
            else
            {
                int x = LiveLink.AlphaX - LiveLink.PlayerX - LiveLink.PlayerWidth / 2;
                int y = LiveLink.AlphaY - LiveLink.PlayerY - LiveLink.PlayerHeight;
                if (source != LiveLink.PlayerAlpha || current == null || current.DX != x || current.DY != y)
                {
                    source = LiveLink.PlayerAlpha;
                    current = new KingAlpha(source, LiveLink.AlphaWidth, LiveLink.AlphaHeight, x, y);
                }
            }

            if (old != current)
                revision++;
        }

        internal static bool Inside(Rect actor, int x, int y)
        {
            if (actor.IsEmpty || current == null)
                return false;
            return current.Covers(x - (int)(actor.X + actor.Width * .5), y - (int)actor.Bottom);
        }

        internal static void Draw(DrawingContext g, Rect actor, Brush fill, Brush edge, bool left, bool idle = false, bool guide = true)
        {
            var mask = idle ? regular.Value[left ? 1 : 0, 0] : current;
            var feet = new Point(actor.X + actor.Width * .5, actor.Bottom);
            if (mask != null)
                mask.Draw(g, feet, fill);
            if (guide && (mask == null || ShowBox))
            {
                g.DrawRectangle(null, new Pen(edge, 1), actor);
                g.DrawLine(new Pen(fill, 1), new Point(feet.X - 3, feet.Y), new Point(feet.X + 3, feet.Y));
            }
        }

        internal static void Pose(DrawingContext g, Point feet, Brush fill, bool left, int frame)
        {
            var mask = regular.Value[left ? 1 : 0, frame];
            if (mask != null)
                mask.Draw(g, feet, fill);
            else
                g.DrawRectangle(null, new Pen(fill, 1), new Rect(feet.X - 9, feet.Y - 26, 18, 26));
        }
    }
}
