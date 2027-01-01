using System;
using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WorldsmithExtension.Studio
{
    internal static class CanvasCursors
    {
        internal static readonly Cursor Pick = Make(
            "M3 28 L5 23 16 12 13 9 15 7 18 10 24 4 Q30 2 28 8 L22 14 25 17 23 19 20 16 9 27 Z M8 23 L17 14 18 15 9 24 Z",
            3, 28, Cursors.Pen);
        internal static readonly Cursor Open = Make(
            "M11 28 L10 24 3 15 Q2 11 6 13 L10 17 8 7 Q8 3 11 5 L14 14 14 4 Q16 1 18 4 L18 14 20 6 Q22 3 24 6 L22 15 25 10 Q28 8 28 12 L25 23 22 28 Z",
            16, 16, Cursors.Hand);
        internal static readonly Cursor Closed = Make(
            "M11 26 L10 23 5 17 Q4 13 9 14 L12 16 9 11 Q9 8 13 9 L15 12 14 9 Q14 6 18 8 L19 12 19 10 Q20 7 23 10 L23 14 Q25 10 27 14 L25 21 22 26 Z",
            16, 16, Cursors.ScrollAll);

        static Cursor Make(string path, short x, short y, Cursor fallback)
        {
            try
            {
                var image = new DrawingVisual();
                using (var context = image.RenderOpen())
                    context.DrawGeometry(Brushes.White, new Pen(Brushes.Black, 1.6) { LineJoin = PenLineJoin.Round }, Geometry.Parse(path));
                var frame = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
                frame.Render(image);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(frame));
                using (var png = new MemoryStream())
                using (var file = new MemoryStream())
                using (var output = new BinaryWriter(file))
                {
                    encoder.Save(png);
                    // a .cur directory stores the hot spot in place of bit depth
                    output.Write(new byte[] {0,0,2,0,1,0,32,32,0,0});
                    output.Write(x);
                    output.Write(y);
                    output.Write((int)png.Length);
                    output.Write(22);
                    output.Write(png.ToArray());
                    file.Position = 0;
                    return new Cursor(file);
                }
            }
            catch (Exception) { return fallback; }
        }
    }
}
