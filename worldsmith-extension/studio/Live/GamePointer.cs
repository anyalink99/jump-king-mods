using System;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using WorldsmithExtension.Live;
using Wire = WorldsmithExtension.Live.LiveChannel;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        static int MouseBit(MouseButton button)
        {
            return button == MouseButton.Left ? 1 : button == MouseButton.Right ? 2 : button == MouseButton.Middle ? 4 : 0;
        }

        bool GamePixel(MouseEventArgs e, out double x, out double y)
        {
            x = y = 0;
            if (gameImage == null || gameImage.Source == null || external || startGame.IsMouseOver) return false;
            // this includes the actual WPF layout rounding, splitter position, DPI and letterboxing
            return LiveLink.ImagePoint(e.GetPosition(gameImage), gameImage.RenderSize, out x, out y);
        }

        void ReleaseOutsideGame(object sender, MouseButtonEventArgs e)
        {
            if (!inputActive) return;
            // toolbar buttons and the canvas can handle a click without moving keyboard focus
            double u, v;
            if (surface != null && surface.IsMouseOver && GamePixel(e, out u, out v)) return;
            ReleaseGameInput();
            if (controlButton != null && controlButton.IsMouseOver && e.ChangedButton == MouseButton.Left)
            {
                // don't let this same click toggle control back on
                e.Handled = true;
                View.Focus();
            }
        }

        void PointGame(object sender, MouseButtonEventArgs e)
        {
            int button = MouseBit(e.ChangedButton);
            if (button != 0) GestureInGame(e, button, 0);
        }

        void WheelGame(object sender, MouseWheelEventArgs e)
        {
            if (e.Delta != 0) GestureInGame(e, 0, e.Delta);
        }

        internal enum PictureGesture { Ignore, Activate, Place, Relay }

        internal static PictureGesture PictureAction(bool captured, int button, bool shift)
        {
            if (!captured) return button == 0 ? PictureGesture.Ignore : PictureGesture.Activate;
            return button == 1 && shift ? PictureGesture.Place : PictureGesture.Relay;
        }

        void GestureInGame(MouseEventArgs e, int button, int delta)
        {
            double u, v;
            if (!GamePixel(e, out u, out v)) return;
            e.Handled = true;
            var action = PictureAction(GameHasInput(), button, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
            if (action == PictureGesture.Ignore) return;
            if (action == PictureGesture.Activate)
            {
                TakeGameInput();
                return;
            }
            if (action == PictureGesture.Place)
            {
                LiveLink.ResetPointer();
                int room, x, y;
                if (!LiveLink.Matches(Doc) || !LiveLink.Unproject(u, v, out room, out x, out y))
                {
                    status.Text = "Choose a point in the current view or use Here on the canvas.";
                    return;
                }
                Try(() => LiveLink.Go(Doc.Session.Room(room), x, y));
                return;
            }
            LiveLink.Point(u, v, button, 0, delta);
        }

        void MovePointer(object sender, MouseEventArgs e)
        {
            if (!GameHasInput()) return;
            double u, v;
            if (!GamePixel(e, out u, out v)) { LiveLink.ResetPointer(); return; }
            int released = (e.LeftButton == MouseButtonState.Released ? 1 : 0) |
                (e.RightButton == MouseButtonState.Released ? 2 : 0) | (e.MiddleButton == MouseButtonState.Released ? 4 : 0);
            LiveLink.Point(u, v, 0, released, 0);
        }

        void ReleasePointerButton(object sender, MouseButtonEventArgs e)
        {
            if (!GameHasInput()) return;
            double u, v;
            if (!GamePixel(e, out u, out v)) { LiveLink.ResetPointer(); return; }
            LiveLink.Point(u, v, 0, MouseBit(e.ChangedButton), 0);
        }
    }

    internal static partial class LiveLink
    {
        static int pointerGeneration, pointerButtons, wheel, leftPress, rightPress, pressX, pressY;

        internal static bool ImagePoint(Point local, Size size, out double u, out double v)
        {
            u = v = 0;
            if (!(local.X >= 0 && local.Y >= 0 && local.X < size.Width && local.Y < size.Height)) return false;
            u = local.X * 480 / size.Width;
            v = local.Y * 360 / size.Height;
            return true;
        }

        internal static void ResetPointer()
        {
            if (pointerButtons == 0) return;
            pointerButtons = wheel = leftPress = rightPress = 0;
            pressX = -1;
            if (Active) PublishPointer(-1, 0, 0, 0);
        }

        internal static void Point(double u, double v, int down, int up, int delta)
        {
            int room, x, y;
            if (!InputOpen || (features & Capabilities.Pointer) == 0 || Paused ||
                !(u >= 0 && u < 480 && v >= 0 && v < 360))
            {
                ResetPointer();
                return;
            }
            if (pointerButtons == 0)
            {
                // the click that focused the picture still sends a move and a button-up
                if (down == 0 && delta == 0) return;
                pointerGeneration = pointerGeneration == int.MaxValue ? 1 : pointerGeneration + 1;
                wheel = leftPress = rightPress = pressX = pressY = 0;
            }
            // scrolling doesn't need a room under the cursor. don't guess a teleport during a camera cut
            if (Unproject(u, v, out room, out x, out y)) y -= (room - 1) * 360;
            else { x = -1; y = 0; }
            pointerButtons = (pointerButtons | 8 | down) & ~up;
            // a complete down/up pair can fit between two game updates
            if ((down & 1) != 0) { leftPress++; pressX = x; pressY = y; }
            if ((down & 2) != 0) rightPress++;
            wheel = unchecked(wheel + delta);
            PublishPointer(x, y, (int)u, (int)v);
        }

        static void PublishPointer(int x, int y, int localX, int localY)
        {
            var data = wire.Data;
            int seq = data.ReadInt32(Wire.PointerSeq) | 1;
            data.Write(Wire.PointerSeq, seq);
            Thread.MemoryBarrier();
            data.Write(Wire.PointerGeneration, pointerGeneration);
            data.Write(Wire.PointerX, x);
            data.Write(Wire.PointerY, y);
            data.Write(Wire.PointerLocalX, localX);
            data.Write(Wire.PointerLocalY, localY);
            data.Write(Wire.PointerPressX, pressX);
            data.Write(Wire.PointerPressY, pressY);
            data.Write(Wire.PointerButtons, pointerButtons);
            data.Write(Wire.PointerPress, leftPress);
            data.Write(Wire.PointerRightPress, rightPress);
            data.Write(Wire.PointerWheel, wheel);
            Thread.MemoryBarrier();
            data.Write(Wire.PointerSeq, unchecked(seq + 1));
        }
    }
}
