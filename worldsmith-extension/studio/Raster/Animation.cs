using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Media.Imaging;
using System.Web.Script.Serialization;

namespace WorldsmithExtension.Studio
{
    internal static class Animation
    {
        public static Drawing Gif(string path)
        {
            using (var image = System.Drawing.Image.FromFile(path))
            {
                var dim = System.Drawing.Imaging.FrameDimension.Time;
                int count = image.GetFrameCount(dim);
                Drawing.Check(image.Width, image.Height, count);
                var d = new Drawing(image.Width, image.Height);
                var times = image.PropertyIdList.Contains(0x5100) ? image.GetPropertyItem(0x5100).Value : null;
                for (int f = 0; f < count; f++)
                {
                    image.SelectActiveFrame(dim, f);
                    if (f > 0)
                        d.InsertFrame(0);
                    using (var frame = new System.Drawing.Bitmap(image))
                    {
                        var bits = frame.LockBits(new System.Drawing.Rectangle(0, 0, d.W, d.H), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                        try
                        {
                            System.Runtime.InteropServices.Marshal.Copy(bits.Scan0, d.Pixels, 0, d.Size);
                        }
                        finally
                        {
                            frame.UnlockBits(bits);
                        }
                    }

                    if (times != null && times.Length >= 4 * (f + 1))
                        d.Times[f] = Math.Max(10, Math.Min(60000, 10 * BitConverter.ToInt32(times, 4 * f)));
                }

                d.Frame = 0;
                return d;
            }
        }

        public static byte[] Gif(Drawing d)
        {
            var gif = new GifBitmapEncoder();
            for (int f = 0; f < d.Count; f++)
            {
                var meta = new BitmapMetadata("gif");
                meta.SetQuery("/grctlext/Delay", (ushort)Math.Max(1, d.Times[f] / 10));
                meta.SetQuery("/grctlext/Disposal", (byte)2);
                gif.Frames.Add(BitmapFrame.Create(Storage.Bitmap(d.W, d.H, d.Art(f)), null, meta, null));
            }

            using (var stream = new MemoryStream())
            {
                gif.Save(stream);
                var data = stream.ToArray();
                // WIC drops frame delays on some Windows builds. keep its local palettes and LZW blocks
                using (var output = new MemoryStream())
                using (var w = new BinaryWriter(output))
                {
                    int pos = 13 + ((data[10] & 128) == 0 ? 0 : 3 * (2 << (data[10] & 7)));
                    w.Write(data, 0, pos);
                    w.Write(new byte[] { 33, 255, 11 });
                    w.Write(System.Text.Encoding.ASCII.GetBytes("NETSCAPE2.0"));
                    w.Write(new byte[] { 3, 1, 0, 0, 0 });
                    int frame = 0, flags = 0, key = 0;
                    while (pos < data.Length && data[pos] != 59)
                    {
                        int start = pos;
                        if (data[pos++] == 33)
                        {
                            if (data[pos++] == 249)
                            {
                                flags = data[pos + 1] & 1;
                                key = data[pos + 4];
                            }

                            while (data[pos] != 0)
                                pos += 1 + data[pos];
                            pos++;
                            continue;
                        }

                        if (data[start] != 44)
                            throw new InvalidDataException("Unexpected GIF block.");
                        int packed = data[start + 9];
                        pos = start + 10 + ((packed & 128) == 0 ? 0 : 3 * (2 << (packed & 7))) + 1;
                        while (data[pos] != 0)
                            pos += 1 + data[pos];
                        pos++;
                        w.Write(new byte[] { 33, 249, 4, (byte)(8 | flags) });
                        w.Write((ushort)Math.Max(1, d.Times[frame++] / 10));
                        w.Write((byte)key);
                        w.Write((byte)0);
                        w.Write(data, start, pos - start);
                        flags = key = 0;
                    }

                    w.Write((byte)59);
                    return output.ToArray();
                }
            }
        }

        public static Drawing Split(Drawing sheet, int cols, int rows)
        {
            if (cols < 1 || rows < 1 || sheet.W % cols != 0 || sheet.H % rows != 0)
                throw new InvalidDataException("Cells must divide the sheet evenly.");
            int w = sheet.W / cols, h = sheet.H / rows;
            Drawing.Check(w, h, cols * rows);
            var d = new Drawing(w, h);
            var source = sheet.Art(sheet.Frame);
            for (int f = 0; f < cols * rows; f++)
            {
                if (f > 0)
                    d.InsertFrame(0);
                for (int y = 0; y < h; y++)
                    Array.Copy(source, (f / cols * h + y) * sheet.W + f % cols * w, d.Pixels, y * w, w);
            }

            d.Frame = 0;
            return d;
        }

        public static byte[] Sheet(Drawing d, int columns, int padding, out byte[] metadata, bool trim = false)
        {
            columns = Math.Max(1, Math.Min(d.Count, columns));
            int x0 = 0, y0 = 0, cw = d.W, ch = d.H;
            if (trim)
            {
                // use the same bounds on every frame so the feet don't drift
                int right = -1, bottom = -1;
                x0 = d.W;
                y0 = d.H;
                for (int f = 0; f < d.Count; f++)
                {
                    var pixels = d.Art(f);
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        if ((pixels[i] >> 24) == 0)
                            continue;
                        int x = i % d.W, y = i / d.W;
                        x0 = Math.Min(x0, x);
                        y0 = Math.Min(y0, y);
                        right = Math.Max(right, x);
                        bottom = Math.Max(bottom, y);
                    }
                }

                if (right < 0)
                    x0 = y0 = right = bottom = 0;
                cw = right - x0 + 1;
                ch = bottom - y0 + 1;
            }

            int w = checked((cw + padding) * columns), h = checked((ch + padding) * ((d.Count + columns - 1) / columns));
            Drawing.Check(w, h, 1);
            var sheet = new int[w * h];
            var frames = new List<object>();
            for (int f = 0; f < d.Count; f++)
            {
                int x = f % columns * (cw + padding), y = f / columns * (ch + padding);
                var frame = d.Art(f);
                for (int j = 0; j < ch; j++)
                    Array.Copy(frame, (y0 + j) * d.W + x0, sheet, (y + j) * w + x, cw);
                frames.Add(new { x, y, width = cw, height = ch, duration = d.Times[f], tag = d.Tags[f] });
            }

            var regions = d.Texts.Where(p => p.Key.StartsWith("slice/")).ToDictionary(p => p.Key, p => p.Value);
            object report = new
            {
                frames,
                regions
            };
            if (trim)
                report = new
                {
                    frames,
                    regions,
                    source = new
                    {
                        x = x0,
                        y = y0,
                        width = d.W,
                        height = d.H
                    }
                };
            metadata = System.Text.Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(report));
            return Storage.Png(w, h, sheet);
        }
    }

    internal sealed partial class Drawing
    {
        internal string AseReport;
    }

    internal static class Ase
    {
        static void Name(BinaryWriter w, string s)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(s);
            if (bytes.Length > 65535)
                throw new InvalidDataException();
            w.Write((ushort)bytes.Length);
            w.Write(bytes);
        }

        static string Name(BinaryReader r)
        {
            int count = r.ReadUInt16();
            var bytes = r.ReadBytes(count);
            if (bytes.Length != count)
                throw new InvalidDataException("Truncated ASE name.");
            return new System.Text.UTF8Encoding(false, true).GetString(bytes);
        }

        static void Patch(BinaryWriter w, long start)
        {
            long end = w.BaseStream.Position;
            w.Seek((int)start, SeekOrigin.Begin);
            w.Write((int)(end - start));
            w.Seek((int)end, SeekOrigin.Begin);
        }

        static readonly string[] modes =
        {
            "Normal",
            "Multiply",
            "Screen",
            "Overlay",
            "Darken",
            "Lighten"
        };
        static int Swap(int p)
        {
            return (p & unchecked((int)0xff00ff00)) | ((p & 255) << 16) | ((p >> 16) & 255);
        }

        public static byte[] Write(Drawing d)
        {
            if (d.Layers.Any(l => l.Tiles != null))
                throw new InvalidOperationException("Release tile links before ASE export. Save the editable WSS first.");
            if (d.Layers.Any(l => l.Mask != null || l.Group != "" || l.Role != ""))
                throw new InvalidOperationException("Remove masks, references and groups before ASE export.");
            if (d.Indexed && (d.Palette.Count < 2 || d.Palette.Count > 256 || d.Palette[0] != 0))
                throw new InvalidDataException("ASE needs a transparent first swatch and up to 255 additional colors.");
            if (d.Layers.SelectMany(l => l.Styles).Any(c => c.X < short.MinValue || c.X > short.MaxValue || c.Y < short.MinValue || c.Y > short.MaxValue))
                throw new InvalidDataException("A cel offset is outside the ASE coordinate range.");
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream))
            {
                w.Write(0);
                w.Write((ushort)0xa5e0);
                w.Write((ushort)d.Count);
                w.Write((ushort)d.W);
                w.Write((ushort)d.H);
                w.Write((ushort)(d.Indexed ? 8 : 32));
                w.Write(1);
                w.Write((ushort)d.Times[0]);
                w.Write(new byte[12]);
                w.Write((ushort)(d.Indexed ? d.Palette.Count : 256));
                w.Write((byte)1);
                w.Write((byte)1);
                w.Write(new byte[4]);
                w.Write((ushort)d.Grid);
                w.Write((ushort)d.Grid);
                w.Write(new byte[84]);
                for (int f = 0; f < d.Count; f++)
                {
                    long start = stream.Position;
                    w.Write(0);
                    w.Write((ushort)0xf1fa);
                    int n = d.Layers.Count * (f == 0 ? 2 : 1) + (f == 0 && d.Tags.Any(t => t != "") ? 1 : 0);
                    if (f == 0 && d.Indexed)
                        n++;
                    w.Write((ushort)n);
                    w.Write((ushort)d.Times[f]);
                    w.Write((ushort)0);
                    w.Write(n);
                    if (f == 0)
                    {
                        if (d.Indexed)
                        {
                            long palette = stream.Position;
                            w.Write(0);
                            w.Write((ushort)0x2019);
                            w.Write(d.Palette.Count);
                            w.Write(0);
                            w.Write(d.Palette.Count - 1);
                            w.Write(new byte[8]);
                            foreach (int color in d.Palette)
                            {
                                w.Write((ushort)0);
                                w.Write(Swap(color));
                            }

                            Patch(w, palette);
                        }

                        foreach (var l in d.Layers)
                        {
                            long at = stream.Position;
                            w.Write(0);
                            w.Write((ushort)0x2004);
                            // ASE bit 8 means background. setting it makes the transparent index opaque
                            w.Write((ushort)((l.Visible ? 1 : 0) | (l.Locked ? 0 : 2)));
                            w.Write(new byte[8]);
                            int mode = l.Mode == "Add" ? 16 : Array.IndexOf(modes, l.Mode);
                            if (mode < 0)
                                throw new InvalidDataException("Unsupported blend mode.");
                            w.Write((ushort)mode);
                            w.Write((byte)l.Opacity);
                            w.Write(new byte[3]);
                            Name(w, l.Name);
                            Patch(w, at);
                        }

                        if (d.Tags.Any(t => t != ""))
                        {
                            long at = stream.Position;
                            w.Write(0);
                            w.Write((ushort)0x2018);
                            var tags = Enumerable.Range(0, d.Count).Where(i => d.Tags[i] != "" && (i == 0 || d.Tags[i] != d.Tags[i - 1])).ToArray();
                            w.Write((ushort)tags.Length);
                            w.Write(new byte[8]);
                            foreach (int i in tags)
                            {
                                int last = i;
                                while (last + 1 < d.Count && d.Tags[last + 1] == d.Tags[i])
                                    last++;
                                w.Write((ushort)i);
                                w.Write((ushort)last);
                                w.Write(new byte[13]);
                                Name(w, d.Tags[i]);
                            }

                            Patch(w, at);
                        }
                    }

                    for (int i = 0; i < d.Layers.Count; i++)
                    {
                        var cels = d.Layers[i].Cels;
                        int link = cels.IndexOf(cels[f]);
                        long at = stream.Position;
                        w.Write(0);
                        w.Write((ushort)0x2005);
                        w.Write((ushort)i);
                        var style = d.Layers[i].Styles[f];
                        w.Write((short)style.X);
                        w.Write((short)style.Y);
                        w.Write((byte)(255 - style.Fade));
                        w.Write((ushort)(link < f ? 1 : 0));
                        w.Write(new byte[7]);
                        if (link < f)
                            w.Write((ushort)link);
                        else
                        {
                            w.Write((ushort)d.W);
                            w.Write((ushort)d.H);
                            foreach (int pixel in cels[f])
                                if (d.Indexed)
                                {
                                    if (pixel < 0 || pixel >= d.Palette.Count)
                                        throw new InvalidDataException("Invalid swatch index.");
                                    w.Write((byte)pixel);
                                }
                                else
                                    w.Write(Swap(pixel));
                        }

                        Patch(w, at);
                    }

                    Patch(w, start);
                }

                Patch(w, 0);
                return stream.ToArray();
            }
        }

        static void Colors(BinaryReader r, int type, List<int> palette, HashSet<string> losses)
        {
            if (type == 0x2019)
            {
                int size = r.ReadInt32(), from = r.ReadInt32(), to = r.ReadInt32();
                if (size < 1 || size > 256 || from < 0 || from > to || to >= size)
                    throw new InvalidDataException("Invalid indexed ASE palette.");
                r.ReadBytes(8);
                if (palette.Count > size)
                    palette.RemoveRange(size, palette.Count - size);
                while (palette.Count < size)
                    palette.Add(0);
                for (int i = from; i <= to; i++)
                {
                    int flags = r.ReadUInt16();
                    palette[i] = Swap(r.ReadInt32());
                    if ((flags & 1) != 0)
                    {
                        Name(r);
                        losses.Add("Palette entry names");
                    }
                }

                return;
            }

            int packets = r.ReadUInt16(), index = 0;
            while (packets-- > 0)
            {
                index += r.ReadByte();
                int count = r.ReadByte();
                if (count == 0)
                    count = 256;
                if (index + count > 256)
                    throw new InvalidDataException("Invalid ASE palette packet.");
                while (count-- > 0)
                {
                    int color = 255;
                    for (int c = 0; c < 3; c++)
                    {
                        int value = r.ReadByte();
                        if (type == 0x0011)
                        {
                            if (value > 63)
                                throw new InvalidDataException("Invalid 6-bit palette channel.");
                            value = value * 255 / 63;
                        }

                        color = (color << 8) | value;
                    }

                    while (palette.Count <= index)
                        palette.Add(0);
                    palette[index++] = color;
                }
            }
        }

        static byte[] CelData(BinaryReader r, int size, bool compressed, long limit)
        {
            long length = limit - r.BaseStream.Position;
            if (!compressed)
            {
                if (length != size)
                    throw new InvalidDataException("Invalid ASE cel length.");
                return r.ReadBytes(size);
            }

            // keep deflate from consuming bytes belonging to the next chunk
            if (length < 6 || length > size * 2L + 65536)
                throw new InvalidDataException("Invalid ASE compressed cel length.");
            int header = r.ReadByte() * 256 + r.ReadByte();
            if ((header >> 8 & 15) != 8 || header % 31 != 0 || (header & 32) != 0)
                throw new InvalidDataException("Invalid ASE compression header.");
            var packed = r.ReadBytes((int)length - 6);
            var pixels = new byte[size];
            using (var buffer = new MemoryStream(packed))
            using (var z = new System.IO.Compression.DeflateStream(buffer, System.IO.Compression.CompressionMode.Decompress))
            {
                for (int position = 0; position < size;)
                {
                    int read = z.Read(pixels, position, size - position);
                    if (read == 0)
                        throw new InvalidDataException("Truncated ASE cel.");
                    position += read;
                }

                if (z.ReadByte() != -1)
                    throw new InvalidDataException("Oversized ASE cel.");
            }

            uint a = 1, b = 0;
            foreach (byte value in pixels)
            {
                a = (a + value) % 65521;
                b = (b + a) % 65521;
            }

            uint checksum = 0;
            for (int i = 0; i < 4; i++)
                checksum = (checksum << 8) | r.ReadByte();
            if (checksum != ((b << 16) | a))
                throw new InvalidDataException("ASE cel checksum mismatch.");
            return pixels;
        }

        static string Ignored(int type)
        {
            switch (type)
            {
                case 0x2006:
                    return "Extra cel precision";
                case 0x2007:
                    return "Color profile";
                case 0x2008:
                    return "External file references";
                case 0x2020:
                    return "User data";
                case 0x2022:
                    return "Slice metadata";
                case 0x2023:
                    return "Tileset metadata";
                default:
                    return "Unsupported chunk 0x" + type.ToString("X4");
            }
        }

        public static Drawing Read(string path)
        {
            try
            {
                return ReadFile(path);
            }
            catch (EndOfStreamException error)
            {
                throw new InvalidDataException("Truncated ASE file.", error);
            }
        }

        static Drawing ReadFile(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var r = new BinaryReader(stream))
            {
                if (stream.Length < 128 || r.ReadUInt32() != stream.Length || r.ReadUInt16() != 0xa5e0)
                    throw new InvalidDataException("Invalid ASE file length or signature.");
                int count = r.ReadUInt16(), w = r.ReadUInt16(), h = r.ReadUInt16();
                Drawing.Check(w, h, count);
                int depth = r.ReadUInt16();
                if (depth != 8 && depth != 16 && depth != 32)
                    throw new InvalidDataException("Unsupported ASE color depth.");
                var losses = new HashSet<string>();
                bool opacity = (r.ReadInt32() & 1) != 0;
                stream.Position = 28;
                int transparent = r.ReadByte();
                stream.Position = 32;
                int colors = r.ReadUInt16();
                if (colors == 0)
                    colors = 256;
                int sx = r.ReadByte(), sy = r.ReadByte();
                if (sx != sy)
                    losses.Add("Non-square pixel aspect");
                int gx = r.ReadInt16(), gy = r.ReadInt16(), gw = r.ReadUInt16(), gh = r.ReadUInt16();
                var d = new Drawing(w, h)
                {
                    Indexed = depth == 8
                };
                if (d.Indexed && colors > 256)
                    throw new InvalidDataException("Too many ASE colors.");
                if (gw == gh && gw > 0 && gw <= 16384)
                    d.Grid = gw;
                if (gx != 0 || gy != 0 || gw != gh || gw > 16384)
                    losses.Add("Custom grid origin or spacing");
                if (depth == 16)
                    losses.Add("Grayscale converted to RGBA");
                d.Layers.Clear();
                d.Times = Enumerable.Repeat(100, count).ToList();
                d.Tags = Enumerable.Repeat("", count).ToList();
                var present = new HashSet<int>();
                var palette = Enumerable.Repeat(0, d.Indexed ? colors : 0).ToList();
                bool modern = false, hasColors = false;
                stream.Position = 128;
                for (int f = 0; f < count; f++)
                {
                    long end = stream.Position + r.ReadUInt32();
                    if (end > stream.Length || end < stream.Position + 12 || r.ReadUInt16() != 0xf1fa)
                        throw new InvalidDataException("Invalid ASE frame.");
                    int n = r.ReadUInt16();
                    int duration = r.ReadUInt16();
                    d.Times[f] = Math.Min(60000, Math.Max(1, duration));
                    if (duration != d.Times[f])
                        losses.Add("Frame durations limited to 1–60000 ms");
                    r.ReadUInt16();
                    uint actual = r.ReadUInt32();
                    if (actual > 1000000)
                        throw new InvalidDataException("Too many ASE chunks.");
                    if (actual > 0)
                        n = (int)actual;
                    for (int j = 0; j < n; j++)
                    {
                        long next = stream.Position + r.ReadUInt32();
                        int type = r.ReadUInt16();
                        if (next < stream.Position || next > end)
                            throw new InvalidDataException("Invalid ASE chunk length.");
                        if (type == 0x2019 || type == 4 || type == 0x0011)
                        {
                            if (!d.Indexed)
                                losses.Add("Embedded swatches");
                            else if (!modern || type == 0x2019)
                            {
                                Colors(r, type, palette, losses);
                                hasColors = true;
                                if (type == 0x2019)
                                    modern = true;
                            }
                        }
                        else if (type == 0x2004)
                        {
                            int flags = r.ReadUInt16();
                            if (r.ReadUInt16() != 0 || r.ReadUInt16() != 0)
                                throw new InvalidDataException("Flatten layer groups and tilemaps before ASE import.");
                            r.ReadBytes(4);
                            int mode = r.ReadUInt16(), a = r.ReadByte();
                            r.ReadBytes(3);
                            var layer = d.Add(Name(r), "");
                            layer.Visible = (flags & 1) != 0;
                            layer.Locked = (flags & 2) == 0;
                            if ((flags & 8) != 0 && d.Indexed)
                                throw new InvalidDataException("Convert indexed backgrounds to regular layers in Aseprite first.");
                            if ((flags & 64) != 0)
                                throw new InvalidDataException("Remove reference layers before ASE import.");
                            if ((flags & ~3) != 0)
                                losses.Add("Layer-specific editor flags");
                            if (mode >= modes.Length && mode != 16)
                                throw new InvalidDataException("Unsupported ASE blend mode.");
                            layer.Mode = mode == 16 ? "Add" : modes[mode];
                            layer.Opacity = opacity ? a : 255;
                            if (stream.Position < next)
                                losses.Add("Additional layer metadata");
                        }
                        else if (type == 0x2005)
                        {
                            int index = r.ReadUInt16();
                            if (index >= d.Layers.Count || !present.Add(index * count + f))
                                throw new InvalidDataException("Unknown layer or duplicate ASE cel.");
                            var l = d.Layers[index];
                            int x = r.ReadInt16(), y = r.ReadInt16(), a = r.ReadByte(), kind = r.ReadUInt16();
                            if (r.ReadInt16() != 0)
                                throw new InvalidDataException("Cel Z offsets aren't supported.");
                            r.ReadBytes(5);
                            l.Styles[f] = new CelStyle(x, y, a);
                            if (kind == 1)
                            {
                                int link = r.ReadUInt16();
                                if (link >= f || !present.Contains(index * count + link))
                                    throw new InvalidDataException("Invalid linked cel.");
                                l.Cels[f] = l.Cels[link];
                            }
                            else
                            {
                                if (kind != 0 && kind != 2)
                                    throw new InvalidDataException("Unsupported cel.");
                                int cw = r.ReadUInt16(), ch = r.ReadUInt16();
                                Drawing.Check(cw, ch, 1);
                                if (cw > w || ch > h)
                                    throw new InvalidDataException("A cel exceeds the canvas. Expand the canvas in the source application first.");
                                byte[] bytes = CelData(r, cw * ch * (depth / 8), kind == 2, next);
                                int offset = 0;
                                for (int v = 0; v < ch; v++)
                                    for (int u = 0; u < cw; u++)
                                    {
                                        int p = bytes[offset++];
                                        if (depth == 32)
                                        {
                                            p = Swap(BitConverter.ToInt32(bytes, offset - 1));
                                            offset += 3;
                                        }
                                        else if (depth == 16)
                                            p = (bytes[offset++] << 24) | (p * 0x10101);
                                        else if (p == transparent)
                                            p = 0;
                                        else if (p == 0)
                                            p = transparent;
                                        l.Cels[f][v * w + u] = p;
                                    }
                            }
                        }
                        else if (type == 0x2018)
                        {
                            int tags = r.ReadUInt16();
                            r.ReadBytes(8);
                            while (tags-- > 0)
                            {
                                int first = r.ReadUInt16(), last = r.ReadUInt16();
                                if (first > last || last >= count)
                                    throw new InvalidDataException("Invalid ASE tag range.");
                                if (r.ReadBytes(13).Any(b => b != 0))
                                    losses.Add("Tag direction, repetition or colors");
                                string tag = Name(r);
                                for (int i = first; i <= last; i++)
                                {
                                    if (d.Tags[i] != "")
                                        losses.Add("Overlapping tags, last name kept");
                                    d.Tags[i] = tag;
                                }
                            }
                        }
                        else if (losses.Count < 32)
                            losses.Add(Ignored(type));
                        else
                            losses.Add("Other unsupported metadata");
                        if (stream.Position > next)
                            throw new InvalidDataException("An ASE chunk extends past its declared length.");
                        stream.Position = next;
                    }

                    if (f == 0 && d.Indexed)
                    {
                        if (!hasColors || transparent >= palette.Count)
                            throw new InvalidDataException("An indexed ASE needs a first-frame palette and valid transparent index.");
                        d.Palette = new List<int>(palette);
                    }

                    if (d.Indexed && !d.Palette.SequenceEqual(palette))
                        throw new InvalidDataException("Animated palettes aren't supported. Convert a copy to RGB before importing.");
                    if (stream.Position != end)
                        throw new InvalidDataException("Inconsistent ASE frame chunk count.");
                }

                if (stream.Position != stream.Length || d.Layers.Count == 0)
                    throw new InvalidDataException("Empty sprite or trailing ASE data.");
                if (d.Indexed)
                {
                    if (d.Layers.SelectMany(l => l.Cels).Distinct().Any(cel => cel.Any(p => p >= d.Palette.Count)))
                        throw new InvalidDataException("An ASE pixel refers to a missing palette entry.");
                    if (d.Palette[transparent] != 0)
                        losses.Add("Transparent swatch replaced with transparent black");
                    if (transparent != 0)
                    {
                        d.Palette[transparent] = d.Palette[0];
                        losses.Add("Transparent index " + transparent + " exchanged with index 0");
                    }

                    d.Palette[0] = 0;
                    if (d.Palette.Count == 1)
                    {
                        d.Palette.Add(unchecked((int)0xff000000));
                        losses.Add("Black added to an otherwise empty drawing palette");
                    }
                }

                if (losses.Count > 0)
                    d.AseReport = "ASE import changes in the editable copy\n\n" + string.Join("\n", losses.OrderBy(s => s).Select(s => "• " + s)) + "\n\nKeep the original ASE for these features. Save the editable copy as WSS.";
                return d;
            }
        }
    }
}
