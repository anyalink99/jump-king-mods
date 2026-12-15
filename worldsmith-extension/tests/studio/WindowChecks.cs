using System;
using God;

internal static class WindowChecks
{
    private sealed class Window : DockedWindow
    {
        internal int Bits = 0x40000, Changes;
        internal bool Editor = true, Available = true, Hidden;

        protected override bool Owns(IntPtr window, int pid)
        {
            return window.ToInt64() == pid && (pid == 20 || Editor);
        }

        protected override bool Cloak(IntPtr window, bool hide)
        {
            if (!Available) return false;
            Hidden = hide;
            return true;
        }

        protected override int Style(IntPtr window) { return Bits; }
        protected override void Style(IntPtr window, int style)
        {
            if (!Hidden) throw new Exception("Change the taskbar button only while cloaked.");
            Bits = style;
            Changes++;
        }
    }

    internal static void Run()
    {
        var window = new Window();
        IntPtr game = new IntPtr(20), editor = new IntPtr(30);
        long second = TimeSpan.TicksPerSecond;
        window.Update(game, 20, editor, 30, second);
        for (int i = 0; i < 120; i++) window.Update(game, 20, editor, 30, second + i * second / 60);
        if (!window.Parked || !window.Hidden || window.Bits != 0x80 || window.Changes != 1)
            throw new Exception("Keep the native window cloaked without toggling its taskbar entry.");
        window.Bits |= 0x200;
        window.Update(game, 20, IntPtr.Zero, 30, 3 * second);
        if (window.Parked || window.Hidden || window.Bits != 0x40200)
            throw new Exception("Restore the original taskbar style and keep other changes.");
        window.Update(game, 20, editor, 30, 4 * second);
        window.Editor = false;
        window.Update(game, 20, editor, 30, 5 * second);
        if (window.Parked || window.Hidden) throw new Exception("Lost editor left a hidden window.");
        window.Editor = true;
        window.Available = false;
        window.Update(game, 20, editor, 30, 6 * second);
        if (window.Parked || window.Bits != 0x40200) throw new Exception("Keep native access when DWM is unavailable.");
        Console.WriteLine("[OK] Docked window ownership, taskbar restore, editor exit and external fallback");
    }
}
