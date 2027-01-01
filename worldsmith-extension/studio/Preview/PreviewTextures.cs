using System;
using System.Collections.Generic;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows;
using System.IO;
using System.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed class PreviewTextures
    {
        sealed class Entry
        {
            public BitmapSource Image, Source;
            public Drawing Draft;
            public byte[] Bytes;
            public DateTime Check, Written;
            public long Last;
        }

        readonly Dictionary<string, Entry> cache = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        long serial, bytes;
        public void Clear()
        {
            cache.Clear();
            bytes = 0;
        }

        public static byte[] Staged(Document doc, string path)
        {
            byte[] data;
            if (doc.Data.Files.TryGetValue(path, out data))
                return data;
            if (doc.Session != null)
                foreach (var other in doc.Session.Loaded)
                    if (other.Data.Files.TryGetValue(path, out data))
                        return data;
            return null;
        }

        public static Drawing Open(byte[] data)
        {
            using (var input = new MemoryStream(data, false))
            {
                var png = BitmapFrame.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var drawing = new Drawing(png.PixelWidth, png.PixelHeight);
                drawing.Layer.Cels[0] = Storage.Pixels(png);
                return drawing;
            }
        }

        public BitmapSource Sheet(Document doc, string path, int tint, Func<string, Document> asset, double glow = 0, bool additive = false)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            int emission = (int)Math.Round(Math.Min(8, Math.Max(0, glow)) * 255);
            if (tint != 0xffffff || emission > 0 || additive)
            {
                var source = Sheet(doc, path, 0xffffff, asset);
                if (source == null)
                    return null;
                string effect = path + "|" + tint + "|" + emission + "|" + additive;
                Entry rendered;
                if (cache.TryGetValue(effect, out rendered) && rendered.Source == source)
                {
                    rendered.Last = ++serial;
                    return rendered.Image;
                }

                if (rendered != null)
                    bytes -= (long)rendered.Image.PixelWidth * rendered.Image.PixelHeight * 4;
                var rgba = Storage.Pixels(source);
                for (int i = 0; i < rgba.Length; i++)
                {
                    int c = rgba[i], alpha = (int)((uint)c >> 24);
                    int output = additive ? 0 : alpha << 24;
                    for (int bit = 0; bit < 24; bit += 8)
                    {
                        double component = ((c >> bit) & 255) * ((tint >> bit) & 255) / 255.0;
                        output |= (int)Math.Round(Math.Min(255, component * (1 + emission / 255.0) * alpha / 255)) << bit;
                    }

                    rgba[i] = output;
                }

                var image = BitmapSource.Create(source.PixelWidth, source.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, rgba, source.PixelWidth * 4);
                image.Freeze();
                cache[effect] = new Entry
                {
                    Source = source,
                    Image = image,
                    Last = ++serial
                };
                bytes += (long)rgba.Length * 4;
                Trim();
                return image;
            }

            var draft = asset == null ? null : asset(path);
            byte[] staged = Staged(doc, path);
            string key = path + "|" + tint;
            var now = DateTime.UtcNow;
            Entry entry;
            if (!cache.TryGetValue(key, out entry))
                cache[key] = entry = new Entry();
            entry.Last = ++serial;
            var data = draft == null ? null : draft.Data;
            if (entry.Draft == data && entry.Bytes == staged && now < entry.Check)
                return entry.Image;
            entry.Check = now.AddSeconds(1);
            DateTime file = data == null && staged == null ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (entry.Image != null && entry.Draft == data && entry.Bytes == staged && entry.Written == file)
                return entry.Image;
            if (entry.Image != null)
                bytes -= (long)entry.Image.PixelWidth * entry.Image.PixelHeight * 4;
            entry.Image = null;
            entry.Draft = data;
            entry.Bytes = staged;
            entry.Written = file;
            if (data == null && staged == null && !File.Exists(path))
                return null;
            if (data == null && staged == null && string.Equals(Path.GetExtension(path), ".xnb", StringComparison.OrdinalIgnoreCase))
            {
                MegaMappingExpansion.CollisionXnb.ReadTexture(path, (reader, width, height) =>
                {
                    if ((long)width * height > 4096 * 4096) throw new InvalidDataException("Preview texture exceeds 16 megapixels.");
                    // MonoGame stores premultiplied RGBA. WPF expects premultiplied BGRA
                    var pixels = reader.ReadBytes(width * height * 4);
                    for (int i = 0; i < pixels.Length; i += 4)
                    {
                        byte red = pixels[i];
                        pixels[i] = pixels[i + 2];
                        pixels[i + 2] = red;
                    }
                    entry.Image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
                    entry.Image.Freeze();
                    bytes += pixels.Length;
                });
                Trim();
                return entry.Image;
            }
            var d = data ?? (staged == null ? Storage.Open(path) : Open(staged));
            if (draft != null && draft.SheetSource != null)
            {
                if (d.Count != draft.SheetSource.Columns * draft.SheetSource.Rows)
                    throw new InvalidDataException("Update the sheet layout before previewing a different number of frames.");
                byte[] metadata;
                d = Open(Animation.Sheet(d, draft.SheetSource.Columns, 0, out metadata));
            }

            var px = d.Art(0);
            entry.Image = Storage.Bitmap(d.W, d.H, px);
            bytes += (long)d.Size * 4;
            Trim();
            return entry.Image;
        }

        void Trim()
        {
            while (cache.Count > 1 && (bytes > 64L * 1024 * 1024 || cache.Count > 512))
            {
                var victim = cache.OrderBy(pair => pair.Value.Last).First();
                var image = victim.Value.Image;
                if (image != null)
                    bytes -= (long)image.PixelWidth * image.PixelHeight * 4;
                cache.Remove(victim.Key);
            }
        }
    }
}
