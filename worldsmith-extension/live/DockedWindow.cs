using System;
using System.Runtime.InteropServices;
using Wire = WorldsmithExtension.Live.LiveChannel;

namespace God
{
    // keep the swap chain alive. the adapter owns the cloak so losing Studio can undo it
    internal class DockedWindow
    {
        private const int ExStyle = -20, ToolWindow = 0x80, AppWindow = 0x40000;
        private const int Hide = 0, ShowNoActivate = 8, DwmCloak = 13;
        private IntPtr handle;
        private int saved;
        private long retry;
        internal bool Parked { get { return handle != IntPtr.Zero; } }

        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int key, ref int value, int bytes);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int style);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);

        protected virtual bool Owns(IntPtr window, int pid)
        {
            int process;
            return window != IntPtr.Zero && GetWindowThreadProcessId(window, out process) != 0 && process == pid;
        }

        protected virtual bool Cloak(IntPtr window, bool hide)
        {
            int value = hide ? 1 : 0;
            try { return DwmSetWindowAttribute(window, DwmCloak, ref value, sizeof(int)) == 0; }
            catch (DllNotFoundException) { return false; }
            catch (EntryPointNotFoundException) { return false; }
        }

        protected virtual int Style(IntPtr window) { return GetWindowLong(window, ExStyle); }

        protected virtual void Style(IntPtr window, int style)
        {
            // the shell only retires the taskbar button if we hide before changing styles
            bool visible = IsWindowVisible(window);
            if (visible) ShowWindow(window, Hide);
            try { SetWindowLong(window, ExStyle, style); }
            finally { if (visible) ShowWindow(window, ShowNoActivate); }
        }

        internal void Restore(int pid)
        {
            if (!Parked) return;
            if (Owns(handle, pid))
            {
                int current = Style(handle);
                int target = (current & ~(AppWindow | ToolWindow)) | saved;
                if (current != target) Style(handle, target);
                if (!Cloak(handle, false)) return;
            }
            handle = IntPtr.Zero;
            retry = 0;
        }

        internal void Update(IntPtr game, int pid, IntPtr editor, int host, long now)
        {
            if (editor == IntPtr.Zero || handle != game) Restore(pid);
            if (editor == IntPtr.Zero || game == IntPtr.Zero || now < retry) return;
            retry = now + TimeSpan.TicksPerSecond / 2;
            if (!Owns(editor, host) || !Owns(game, pid))
            {
                Restore(pid);
                return;
            }
            int style = Style(game);
            if (!Parked)
            {
                if (!Cloak(game, true)) return;
                handle = game;
                saved = style & (AppWindow | ToolWindow);
            }
            int target = (style & ~AppWindow) | ToolWindow;
            if (target != style) Style(game, target);
        }
    }

    internal sealed partial class Session
    {
        private readonly DockedWindow gameWindow = new DockedWindow();
        internal bool WindowParked { get { return gameWindow.Parked; } }

        private void UpdateWindow(IntPtr game, IntPtr editor)
        {
            bool parked = WindowParked;
            gameWindow.Update(game, pid, editor, host, Wire.Now);
            if (parked != WindowParked && Owned(wire.Data))
                wire.Data.Write(Wire.WindowParked, WindowParked ? 1 : 0);
        }
    }
}
