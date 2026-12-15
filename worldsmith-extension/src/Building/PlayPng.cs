using System;
using System.Drawing;
using System.IO;

namespace WorldsmithExtension
{
    internal static class PlayPng
    {
        static int Dimension(byte[] b, int start)
        {
            return (b[start] << 24) | (b[start + 1] << 16) | (b[start + 2] << 8) | b[start + 3];
        }

        internal static bool Dimensions(Stream stream, out int w, out int h)
        {
            w = h = 0;
            // stick to the formats checked against TextureProcessor. unusual art goes through Worldsmith
            var header = new byte[29];
            if (stream.Read(header, 0, header.Length) != header.Length || Dimension(header, 0) != unchecked((int)0x89504E47) ||
                Dimension(header, 4) != 0x0d0a1a0a || Dimension(header, 12) != 0x49484452 ||
                header[24] != 8 || (header[25] != 6 && header[25] != 2 && header[25] != 3) || header[28] != 0)
                return false;
            w = Dimension(header, 16);
            h = Dimension(header, 20);
            return w > 0 && h > 0 && w <= 2048 && h <= 2048 && stream.Length <= 24 * 1024 * 1024;
        }

        internal static bool Write(Stream stream, string output, string compress)
        {
            int w, h;
            if (!Dimensions(stream, out w, out h)) return false;
            stream.Position = 0;
            using (var image = new Bitmap(stream))
            {
                if (image.Width != w || image.Height != h) return false;
                using (var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536))
                    if (!PlayCompression.TryWrite(compress, image, file))
                        Collision.WriteTexture(image, file, true, true);
            }
            return true;
        }
    }
}
