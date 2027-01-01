using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace WorldsmithExtension.Studio
{
    internal static class PlayTrace
    {
        sealed class Record
        {
            public string Text;
            public int Room;
            public long Time;
        }

        static readonly Queue<Record> events = new Queue<Record>();
        static readonly Queue<string> samples = new Queue<string>();
        static int writing;
        static readonly Stopwatch clock = Stopwatch.StartNew();
        static string launch = "offline";

        // keep a minute of timings after a test closes, even if the editor was busy
        internal static void Performance(string rates, int mode, int cost, int dropped, int age, bool control)
        {
            string path = Path.Combine(Storage.Home, "play-performance.txt");
            string row = DateTime.UtcNow.ToString("u", CultureInfo.InvariantCulture) + "  " + launch + "  " + rates +
                " · mode " + mode + " · readback " + cost + " µs · dropped " + dropped + " · age " + age +
                " ms · input " + (control ? "game" : "editor");
            samples.Enqueue(row);
            while (samples.Count > 12) samples.Dequeue();
            if (System.Threading.Interlocked.Exchange(ref writing, 1) != 0) return;
            string[] lines = samples.ToArray();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try { File.WriteAllLines(path, lines); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                finally { System.Threading.Interlocked.Exchange(ref writing, 0); }
            });
        }
        static readonly Regex paths = new Regex(@"(?i)(?:[A-Z]:[\\/]|\\\\)[^\r\n·]*");
        static readonly Regex secrets = new Regex(@"(?i)\b(?:token|secret|password)\b.+|(?:[A-F0-9]{32,})");
        internal static void Start(string map, int room)
        {
            lock (events)
            {
                launch = Guid.NewGuid().ToString("N").Substring(0, 10);
                Event("Play", map, room);
            }
        }

        internal static string Clean(string detail)
        {
            return secrets.Replace(paths.Replace(detail ?? "", "[local path]"), "[redacted]");
        }

        internal static void Event(string kind, string detail, int room = 0)
        {
            string value = detail ?? "";
            value = paths.Replace(value.Substring(0, Math.Min(value.Length, 1200)), "[local path]");
            value = secrets.Replace(value.Replace('\r', ' ').Replace('\n', ' '), "[redacted]");
            lock (events)
            {
                long time = clock.ElapsedMilliseconds;
                string row = DateTime.UtcNow.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " UTC  " +
                    time + " ms  " + launch + "  " + (room == 0 ? "" : "room " + room + "  ") + kind + "  " + value;
                events.Enqueue(new Record { Text = row, Room = room, Time = time });
                while (events.Count > 2000) events.Dequeue();
            }
        }

        internal static string Read(int room, int seconds)
        {
            long since = seconds > 0 ? clock.ElapsedMilliseconds - seconds * 1000L : 0;
            lock (events)
                return String.Join(Environment.NewLine, events.Where(e => e.Time >= since && (room == 0 || e.Room == 0 || e.Room == room)).Select(e => e.Text));
        }
    }

    internal sealed partial class Shell
    {
        internal void SessionDetails()
        {
            var panel = Ui.Grid("*", "Auto *");
            var row = Ui.Put(panel, new WrapPanel(), 0, 0);
            var report = Ui.Put(panel, Ui.Entry(""), 0, 1);
            report.IsReadOnly = report.AcceptsReturn = true;
            report.HorizontalScrollBarVisibility = report.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            report.VerticalContentAlignment = VerticalAlignment.Top;
            row.Children.Add(Ui.Label("Room"));
            var room = Ui.Entry("", 52);
            row.Children.Add(room);
            row.Children.Add(Ui.Label("Last seconds"));
            var time = Ui.Entry("", 62);
            row.Children.Add(time);
            Action refresh = () =>
            {
                report.Text = PlayTrace.Clean(LiveLink.Details) + Environment.NewLine + Environment.NewLine +
                    PlayTrace.Read(room.Text.Trim() == "" ? 0 : Ui.Int(room.Text, 0, 4096),
                    time.Text.Trim() == "" ? 0 : Ui.Int(time.Text, 0, 86400));
                report.ScrollToHome();
            };
            row.Children.Add(B("Refresh", refresh));
            row.Children.Add(B("Game view", GameDock));
            row.Children.Add(B("Build log", ShowBuildLog));
            if (LiveLink.Active || PreparingTest)
                row.Children.Add(B(PreparingTest ? "Cancel" : "Stop test", () => { StopTest(); refresh(); }));
            if (LiveLink.Active)
                row.Children.Add(B("Disconnect", () => { HideGameView(); LiveLink.Disconnect(); refresh(); }));
            row.Children.Add(B("Export report…", () =>
            {
                refresh();
                var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Text report|*.txt", FileName = "Studio session.txt" };
                if (dialog.ShowDialog(this) != true) return;
                using (var stream = new FileStream(dialog.FileName, FileMode.CreateNew, FileAccess.Write))
                using (var writer = new StreamWriter(stream, Encoding.UTF8)) writer.Write(report.Text);
            }));
            refresh();
            Dock("Session details", panel, 320);
        }
    }
}
