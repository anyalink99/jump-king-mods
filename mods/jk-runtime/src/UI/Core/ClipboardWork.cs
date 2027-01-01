using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

namespace JKRuntime.UI
{
    // one outstanding clipboard call for the whole process via Win32 CF_UNICODETEXT.
    // a stuck clipboard owner mustn't freeze a frame or spawn endless replacement threads
    internal sealed class ClipboardWork
    {
        private const uint CfUnicodeText = 13;
        private const uint GmemMoveable = 0x0002;
        private static int busy;
        internal static Func<string> Read = ReadNative;
        internal static Action<string> Write = WriteNative;
        private int done;
        internal bool Done { get { return Volatile.Read(ref done) != 0; } }
        internal string Text, Error;

        internal static ClipboardWork Start(bool copy, string text)
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return null;
            var work = new ClipboardWork();
            var read = Read; var write = Write;
            var thread = new Thread(delegate() {
                try { if (copy) write(text); else work.Text = read(); }
                catch (Exception error) { work.Error = error.Message; }
                finally { Interlocked.Exchange(ref busy, 0); Volatile.Write(ref work.done, 1); }
            });
            try { thread.IsBackground = true; thread.Name = "JK Runtime clipboard"; thread.Start(); }
            catch { Interlocked.Exchange(ref busy, 0); throw; }
            return work;
        }

        private static string ReadNative()
        {
            if (!OpenClipboard(IntPtr.Zero)) throw new Win32Exception();
            try
            {
                IntPtr handle = GetClipboardData(CfUnicodeText);
                if (handle == IntPtr.Zero) return string.Empty;
                IntPtr ptr = GlobalLock(handle);
                if (ptr == IntPtr.Zero) return string.Empty;
                try { return Marshal.PtrToStringUni(ptr) ?? string.Empty; }
                finally { GlobalUnlock(handle); }
            }
            finally { CloseClipboard(); }
        }

        private static void WriteNative(string text)
        {
            string value = text ?? string.Empty;
            if (!OpenClipboard(IntPtr.Zero)) throw new Win32Exception();
            try
            {
                if (!EmptyClipboard()) throw new Win32Exception();
                int bytes = (value.Length + 1) * 2;
                IntPtr mem = GlobalAlloc(GmemMoveable, (UIntPtr)bytes);
                if (mem == IntPtr.Zero) throw new Win32Exception();
                IntPtr ptr = GlobalLock(mem);
                if (ptr == IntPtr.Zero) { GlobalFree(mem); throw new Win32Exception(); }
                try
                {
                    Marshal.Copy(value.ToCharArray(), 0, ptr, value.Length);
                    Marshal.WriteInt16(ptr, value.Length * 2, 0);
                }
                finally { GlobalUnlock(mem); }
                if (SetClipboardData(CfUnicodeText, mem) == IntPtr.Zero) { GlobalFree(mem); throw new Win32Exception(); }
            }
            finally { CloseClipboard(); }
        }

        [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(IntPtr hWndNewOwner);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool CloseClipboard();
        [DllImport("user32.dll", SetLastError = true)] private static extern bool EmptyClipboard();
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr GetClipboardData(uint uFormat);
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalLock(IntPtr hMem);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalUnlock(IntPtr hMem);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalFree(IntPtr hMem);
    }
}
