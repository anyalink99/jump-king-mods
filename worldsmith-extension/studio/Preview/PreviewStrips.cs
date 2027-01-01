using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class ScenePreview
    {
        sealed class Crop
        {
            public Int32Rect Box;
            public BitmapSource Source;
            public readonly Dictionary<Int32Rect, BitmapSource> Parts = new Dictionary<Int32Rect, BitmapSource>();
            public Crop(BitmapSource src)
            {
                Source = src;
                int width = src.PixelWidth, height = src.PixelHeight;
                Box = new Int32Rect(0, 0, width, height);
                if ((long)width * height > 480 * 360 || (long)width * height < 1000 || src.Format != PixelFormats.Bgra32)
                    return;
                int[] pixels = new int[width * height];
                src.CopyPixels(pixels, width * 4, 0);
                int x0 = width, y0 = height, x1 = 0, y1 = 0;
                for (int i = 0; i < pixels.Length; i++)
                {
                    if ((pixels[i] >> 24) == 0)
                        continue;
                    int x = i % width, y = i / width;
                    if (x < x0)
                        x0 = x;
                    if (y < y0)
                        y0 = y;
                    if (x >= x1)
                        x1 = x + 1;
                    if (y >= y1)
                        y1 = y + 1;
                }

                if (x0 >= x1 || y0 >= y1)
                {
                    Source = null;
                    return;
                }

                x0 = Math.Max(0, x0 - 1);
                x1 = Math.Min(width, x1 + 1);
                y0 = Math.Max(0, y0 - 1);
                y1 = Math.Min(height, y1 + 1);
                if ((x1 - x0) * (y1 - y0) > .8 * width * height)
                    return;
                Box = new Int32Rect(x0, y0, x1 - x0, y1 - y0);
            }
        }

        // don't keep an old cel alive when the texture cache evicts it
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource, Crop> crops = new System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource, Crop>();
        // crop in source pixels only when the water pass will render at exactly 1:1
        static void Piece(DrawingContext g, Crop crop, Rect area, Rect band)
        {
            if (crop.Source == null)
                return;
            var bounds = crop.Box;
            var rect = new Rect(area.X + bounds.X, area.Y + bounds.Y, bounds.Width, bounds.Height);
            rect.Intersect(band);
            if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0)
                return;
            var fragment = new Int32Rect((int)(rect.X - area.X), (int)(rect.Y - area.Y), (int)rect.Width, (int)rect.Height);
            BitmapSource bit;
            if (!crop.Parts.TryGetValue(fragment, out bit))
            {
                bit = new CroppedBitmap(crop.Source, fragment);
                bit.Freeze();
                if (crop.Parts.Count >= 128)
                    crop.Parts.Clear();
                crop.Parts[fragment] = bit;
            }

            g.DrawImage(bit, rect);
        }
    }
}
