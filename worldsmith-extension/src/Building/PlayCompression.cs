using System;
using System.Drawing;
using System.IO;

namespace WorldsmithExtension
{
    // only native play textures. MME's direct XNB reader expects uncompressed payloads
    internal static class PlayCompression
    {
        sealed class Buffers
        {
            internal readonly int[] Index = new int[4096];
            internal readonly int[] Pixels;
            internal readonly byte[] Source, Packed;

            internal Buffers(int pixels)
            {
                Pixels = new int[pixels];
                int bytes = pixels * 4 + 128;
                Source = new byte[bytes];
                Packed = new byte[bytes + bytes / 255 + 32];
            }
        }

        [ThreadStatic] static Buffers cache;

        internal static bool TryWrite(string relative, Bitmap image, Stream destination)
        {
            if (String.IsNullOrEmpty(relative)) return false;
            string path = relative.Replace('\\', '/');
            int split = path.LastIndexOf('/');
            if (split <= 0 || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || split + 5 >= path.Length)
                return false;
            switch (path.Substring(0, split).ToLowerInvariant())
            {
                case "screens/background":
                case "screens/midground":
                case "screens/foreground":
                case "screens/masks":
                case "screens/scrolling/textures":
                    break;
                default: return false;
            }
            if (image.Width > 2048 || image.Height > 2048) return false;
            int count = image.Width * image.Height;
            if (count < 1024) return false;
            var buffers = cache;
            if (buffers == null || buffers.Pixels.Length < count)
            {
                buffers = new Buffers(Math.Max(count, 480 * 360));
                if (count <= 512 * 1024) cache = buffers;
            }
            int size;
            using (var stream = new MemoryStream(buffers.Source))
            {
                stream.SetLength(0);
                Collision.WriteTexture(image, stream, true, true);
                size = (int)stream.Length;
            }
            int length = Pack(buffers, size, count);
            if (length >= size)
                destination.Write(buffers.Source, 0, size);
            else
                destination.Write(buffers.Packed, 0, length);
            return true;
        }

        static void Length(byte[] output, ref int end, int value)
        {
            while (value >= 255)
            {
                output[end++] = 255;
                value -= 255;
            }
            output[end++] = (byte)value;
        }

        static void Literals(byte[] source, int start, int count, byte[] output, ref int end, int match)
        {
            output[end++] = (byte)((Math.Min(count, 15) << 4) | Math.Min(match, 15));
            if (count >= 15) Length(output, ref end, count - 15);
            if (count != 0)
            {
                Buffer.BlockCopy(source, start, output, end, count);
                end += count;
            }
        }

        // one raw LZ4 block. match whole pixels so long flat fills need just one lookup
        static int Pack(Buffers b, int size, int count)
        {
            int[] pixels = b.Pixels, index = b.Index;
            int offset = size - count * 4;
            Buffer.BlockCopy(b.Source, offset, pixels, 0, count * 4);
            Array.Clear(index, 0, index.Length);
            byte[] output = b.Packed;
            int anchor = 10, end = 14;
            // the decoder needs at least five literal bytes after the last match
            for (int i = 0; i <= count - 4;)
            {
                int hash = (int)(unchecked((uint)pixels[i] * 2654435761u) >> 20);
                int prior = index[hash];
                index[hash] = i;
                int distance = i - prior;
                if (distance > 16383 || distance == 0 || pixels[i] != pixels[prior] || pixels[i + 1] != pixels[prior + 1])
                {
                    i++;
                    continue;
                }
                int start = i;
                i += 2;
                while (i < count - 2 && pixels[i] == pixels[i - distance]) i++;
                int match = (i - start) * 4 - 4;
                Literals(b.Source, anchor, offset + start * 4 - anchor, output, ref end, match);
                output[end++] = (byte)(distance << 2);
                output[end++] = (byte)(distance >> 6);
                if (match >= 15) Length(output, ref end, match - 15);
                anchor = offset + i * 4;
            }
            Literals(b.Source, anchor, size - anchor, output, ref end, 0);
            Buffer.BlockCopy(b.Source, 0, output, 0, 5);
            output[5] = 0x40;
            Buffer.BlockCopy(BitConverter.GetBytes(end), 0, output, 6, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(size - 10), 0, output, 10, 4);
            return end;
        }
    }
}
