using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace JKRuntime.UI
{
    // Windows moves this cursor independently of the game's fixed update/render loop.
    // builds the BGRA cursor directly via Win32 CreateDIBSection (no System.Drawing load)
    internal sealed class NativeUiCursor : IDisposable
    {
        private Control window;
        private Cursor previous, cursor;
        private IntPtr handle;
        private int scale;
        internal bool Active { get { return window != null && !window.IsDisposed && cursor != null; } }

        internal bool Apply(Control target, int pixelScale)
        {
            if (target == null || target.IsDisposed) return false;
            pixelScale = Math.Max(1, Math.Min(16, pixelScale));
            if (target != window || pixelScale != scale) Dispose();
            if (cursor == null)
            {
                handle = Create(pixelScale);
                cursor = new Cursor(handle);
                window = target; previous = target.Cursor; scale = pixelScale;
            }
            if (target.Cursor != cursor) target.Cursor = cursor;
            return true;
        }

        public void Dispose()
        {
            if (window != null && !window.IsDisposed && window.Cursor == cursor) window.Cursor = previous;
            window = null; previous = null;
            if (cursor != null) { cursor.Dispose(); cursor = null; }
            // Cursor(IntPtr) doesn't own the native handle
            if (handle != IntPtr.Zero) { DestroyCursor(handle); handle = IntPtr.Zero; }
        }

        private static IntPtr Create(int scale)
        {
            int width = 13 * scale;
            int height = 16 * scale;
            int[] pixels = new int[width * height];
            for (int pass = 0; pass < 2; pass++)
                for (int y = 0; y < UiPointer.Cursor.Length; y++)
                    for (int x = 0; x < UiPointer.Cursor[y].Length; x++)
                    {
                        char c = UiPointer.Cursor[y][x];
                        if (c == '.') continue;
                        var tint = c == 'W' ? UiTheme.Text : UiTheme.Gold;
                        int argb = pass == 0 ? unchecked((int)0xB4000000)
                            : c == 'X' ? unchecked((int)0xFF1C1811)
                            : (255 << 24) | (tint.R << 16) | (tint.G << 8) | tint.B;
                        int offset = pass == 0 ? 1 : 0;
                        for (int dy = 0; dy < scale; dy++)
                        {
                            int row = ((y + offset) * scale + dy) * width;
                            for (int dx = 0; dx < scale; dx++)
                                pixels[row + (x + offset) * scale + dx] = argb;
                        }
                    }

            var header = new BitmapV5Header
            {
                Size = Marshal.SizeOf(typeof(BitmapV5Header)),
                Width = width,
                Height = -height, // top-down DIB
                Planes = 1,
                BitCount = 32,
                Compression = 3, // BI_BITFIELDS
                RedMask = 0x00FF0000,
                GreenMask = 0x0000FF00,
                BlueMask = 0x000000FF,
                AlphaMask = unchecked((int)0xFF000000)
            };
            IntPtr bits;
            IntPtr colorBitmap = CreateDIBSection(IntPtr.Zero, ref header, 0, out bits, IntPtr.Zero, 0);
            if (colorBitmap == IntPtr.Zero) throw new Win32Exception();
            IntPtr maskBitmap = CreateBitmap(width, height, 1, 1, IntPtr.Zero);
            if (maskBitmap == IntPtr.Zero) { DeleteObject(colorBitmap); throw new Win32Exception(); }
            try
            {
                Marshal.Copy(pixels, 0, bits, pixels.Length);
                var info = new IconInfo
                {
                    IsIcon = false,
                    XHotspot = 0,
                    YHotspot = 0,
                    Mask = maskBitmap,
                    Color = colorBitmap
                };
                IntPtr result = CreateIconIndirect(ref info);
                if (result == IntPtr.Zero) throw new Win32Exception();
                return result;
            }
            finally
            {
                DeleteObject(maskBitmap);
                DeleteObject(colorBitmap);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IconInfo
        {
            [MarshalAs(UnmanagedType.Bool)] internal bool IsIcon;
            internal int XHotspot, YHotspot;
            internal IntPtr Mask, Color;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapV5Header
        {
            internal int Size, Width, Height;
            internal short Planes, BitCount;
            internal int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
            internal int RedMask, GreenMask, BlueMask, AlphaMask, CsType;
            internal int End0, End1, End2, End3, End4, End5, End6, End7, End8;
            internal int GammaRed, GammaGreen, GammaBlue, Intent, ProfileData, ProfileSize, Reserved;
        }

        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr CreateIconIndirect(ref IconInfo info);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool DestroyCursor(IntPtr cursor);
        [DllImport("gdi32.dll", SetLastError = true)] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapV5Header pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);
        [DllImport("gdi32.dll", SetLastError = true)] private static extern IntPtr CreateBitmap(int width, int height, uint planes, uint bitCount, IntPtr bits);
        [DllImport("gdi32.dll", SetLastError = true)] private static extern bool DeleteObject(IntPtr value);
    }
}
