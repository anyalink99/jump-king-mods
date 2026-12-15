using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace WorldsmithExtension.Studio
{
    internal static class LiveViewport
    {
        internal static Rect Fit(Point origin, double width, double height, int sourceW, int sourceH)
        {
            if (width < 1 || height < 1 || sourceW < 1 || sourceH < 1)
                return Rect.Empty;
            double fit = Math.Min(width / sourceW, height / sourceH);
            int w = (int)(fit * sourceW), h = (int)(fit * sourceH);
            if (w == 0 || h == 0)
                return Rect.Empty;
            return new Rect((int)(origin.X + (width - w) * .5), (int)(origin.Y + (height - h) * .5), w, h);
        }

        internal static bool Map(Point cursor, Rect picture, out int x, out int y)
        {
            x = y = -1;
            if (picture.IsEmpty || !picture.Contains(cursor) || LiveLink.FrameW <= 0 || LiveLink.FrameH <= 0 || LiveLink.GameW <= 0 || LiveLink.GameH <= 0)
                return false;
            double u = ((cursor.X - picture.X) / picture.Width * LiveLink.FrameW - LiveLink.GameX) / LiveLink.GameW;
            double v = ((cursor.Y - picture.Y) / picture.Height * LiveLink.FrameH - LiveLink.GameY) / LiveLink.GameH;
            if (!(u >= 0 && u < 1 && v >= 0 && v < 1))
                return false;
            x = (int)Math.Floor(u * 480 - LiveLink.CameraX);
            y = (int)Math.Floor(v * 360 - LiveLink.CameraY);
            return x >= 0 && x < 480 && y >= 0 && y <= 360;
        }
    }

    internal sealed partial class Shell
    {
        readonly DispatcherTimer playback = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        readonly DispatcherTimer poll = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(125)
        };
        readonly Stopwatch elapsed = new Stopwatch();
        readonly MediaPlayer monitor = new MediaPlayer();
        Slider seek;
        TextBlock timeText;
        bool looping, updatingSeek, showNative, followPlayer;
        double speed = 1, loopEnd = 10;
        Border surface;
        TextBlock connection;
        readonly LiveMirror mirror = new LiveMirror();
        Button applyLive;
        void SetupPreview()
        {
            PreviewKeyUp += (s, e) =>
            {
                if (e.Key == Key.OemTilde)
                {
                    View.Reveal = false;
                    View.Refresh();
                }
            };
            Deactivated += (s, e) =>
            {
                if (View.Reveal)
                {
                    View.Reveal = false;
                    View.Refresh();
                }
            };
            playback.Tick += (s, e) =>
            {
                var dt = elapsed.Elapsed.TotalSeconds;
                elapsed.Restart();
                if (!Doc.Map || WindowState == WindowState.Minimized)
                    return;
                double clock = View.Clock + dt * speed;
                if (looping && clock >= loopEnd)
                {
                    View.ResetClock();
                    clock %= loopEnd;
                }

                SetTime(clock);
            };
            poll.Tick += (s, e) =>
            {
                try
                {
                    // the adapter signals each frame separately. this timer polls edits and session state
                    bool embedded = gamePane != null && !external && surface.IsVisible && WindowState != WindowState.Minimized && LiveLink.HasFrames;
                    int delay = !LiveLink.Connected ? 125 : !embedded ? 50 : PumpFrames ? 12 : 30;
                    if ((int)poll.Interval.TotalMilliseconds != delay)
                        poll.Interval = TimeSpan.FromMilliseconds(delay);
                    DeskPoll();
                    IdleTestTick();
                }
                catch (Exception ex)
                {
                    if (connection != null) connection.Text = ex.Message;
                    else status.Text = ex.Message;
                    ReleaseGameInput();
                }
            };
            Loaded += (s, e) => poll.Start();
            Closed += (s, e) =>
            {
                poll.Stop();
                LiveLink.CloseTest();
            };
        }

        void SetOverlay(string name)
        {
            View.CollisionMode = Doc.Session.Overlay = name;
            View.Refresh();
        }

        void OverlayOptions()
        {
            Button button = null;
            button = B(View.CollisionMode == "Off" ? "Collision ▾" : View.CollisionMode + " ▾", () =>
            {
                var menuList = new ContextMenu();
                foreach (var name in new[]
                {
                    "Off",
                    "Overlay",
                    "Only",
                    "Raw",
                    "Contact"
                }

                )
                {
                    var item = new MenuItem
                    {
                        Header = name,
                        IsChecked = View.CollisionMode == name
                    };
                    item.Click += (s, e) => Try(() =>
                    {
                        SetOverlay(name);
                        Update();
                    });
                    menuList.Items.Add(item);
                }

                menuList.Items.Add(new Separator());
                var opacity = new Slider
                {
                    Minimum = .1,
                    Maximum = 1,
                    Width = 116,
                    Value = View.CollisionOpacity,
                    ToolTip = "Overlay opacity"
                };
                opacity.ValueChanged += (s, e) =>
                {
                    View.CollisionOpacity = opacity.Value;
                    View.Refresh();
                };
                menuList.Items.Add(new MenuItem { Header = opacity, StaysOpenOnClick = true });
                var bounds = new MenuItem
                {
                    Header = "Stay in room",
                    IsCheckable = true,
                    IsChecked = View.Confine
                };
                bounds.Click += (s, e) => View.Confine = bounds.IsChecked;
                menuList.Items.Add(bounds);
                menuList.PlacementTarget = button;
                menuList.IsOpen = true;
            }, "Collision display   ·   Hold ~ to peek", View.CollisionMode != "Off");
            options.Children.Add(button);
            if (View.LayoutMode == "Compare" || View.LayoutMode == "Vertical")
                options.Children.Add(B("Sync", () =>
                {
                    View.SyncViews = !View.SyncViews;
                    Options();
                    View.Refresh();
                }, "Link pan and zoom", View.SyncViews));
        }

        void VisibilityOverride(Func<Plane, bool> visible)
        {
            Doc.Toggle.Clear();
            foreach (var l in D.Layers.Where(l => l.Role != "Collision" && l.Visible != visible(l)))
                Doc.Toggle.Add(l.ViewKey);
            Update();
        }

        void ToggleLayer(Plane l)
        {
            if (l.Role == "Collision")
                SetOverlay(View.CollisionMode == "Off" ? "Overlay" : "Off");
            else
            {
                string key = l.ViewKey;
                if (!Doc.Toggle.Add(key))
                    Doc.Toggle.Remove(key);
            }

            Update();
        }

        void StopPreview()
        {
            playback.Stop();
            View.PreviewCamera = false;
            elapsed.Reset();
            monitor.Close();
        }

        void ToggleTime()
        {
            if (playback.IsEnabled)
            {
                playback.Stop();
                elapsed.Stop();
                monitor.Pause();
            }
            else
            {
                elapsed.Restart();
                playback.Start();
            }

            View.PreviewCamera = playback.IsEnabled;
            View.InvalidateVisual();
            Timeline();
        }

        void SetTime(double value)
        {
            View.Clock = Math.Max(0, value);
            UpdateListener();
            foreach (var tile in tiles)
                tile.Clock = View.Clock;
            if (pinnedRoom != null)
                pinnedRoom.Clock = View.Clock;
            if (timeText != null)
                timeText.Text = View.Clock.ToString("0.00") + " s";
            if (seek != null)
            {
                updatingSeek = true;
                seek.Maximum = looping ? loopEnd : Math.Max(loopEnd, Math.Ceiling(View.Clock / 10) * 10);
                seek.Value = View.Clock;
                updatingSeek = false;
            }
        }

        void MapTimeline(StackPanel bar)
        {
            frame.RowDefinitions[5].Height = new GridLength(35);
            bar.Children.Add(B("↺", () =>
            {
                View.ResetClock();
                SetTime(0);
            }, "Reset simulation"));
            bar.Children.Add(B("‹", () =>
            {
                StopPreview();
                SetTime(View.Clock - 1.0 / 60);
                Timeline();
            }, "Back one tick"));
            bar.Children.Add(B(playback.IsEnabled ? "Ⅱ" : "▶", ToggleTime, "Play or pause   Enter", playback.IsEnabled));
            bar.Children.Add(B("›", () =>
            {
                StopPreview();
                SetTime(View.Clock + 1.0 / 60);
                Timeline();
            }, "Forward one tick"));
            timeText = Ui.Label("", Ui.Accent);
            timeText.Width = 82;
            bar.Children.Add(timeText);
            seek = new Slider
            {
                Width = 215,
                Minimum = 0,
                VerticalAlignment = VerticalAlignment.Center,
                IsMoveToPointEnabled = true
            };
            seek.ValueChanged += (s, e) =>
            {
                if (!updatingSeek)
                    SetTime(seek.Value);
            };
            bar.Children.Add(seek);
            SetTime(View.Clock);
            bar.Children.Add(B(speed.ToString("0.##") + "×", () =>
            {
                speed = speed >= 4 ? .25 : speed * 2;
                Timeline();
            }, "Playback speed"));
            bar.Children.Add(B(looping ? "Loop " + loopEnd + "s" : "Loop", () =>
            {
                looping = !looping;
                Timeline();
            }, "Repeat playback", looping));
            bar.Children.Add(B("…", () => Number("Loop length in seconds", (int)loopEnd, 1, 3600, v => loopEnd = v), "Loop duration"));
            bar.Children.Add(B("Enter " + Doc.Project.Screen, () =>
            {
                View.Enter(Doc.Project.Screen);
                View.Refresh();
                Timeline();
            }, "Simulate the player entering this screen"));
            bar.Children.Add(B("Event", () =>
            {
                var args = Ui.Ask(this, "Simulate event", "Event ID", "");
                if (args != null)
                    View.Trigger(args[0]);
            }));
            bar.Children.Add(B("Audio", AudioPane));
            bar.Children.Add(B("Inspect", PreviewDiagnostics));
        }

        void PreviewDiagnostics()
        {
            RequireMap();
            string info = View.Diagnostics;
            string[] pending = Doc.Project.Generated.ToArray();
            SourcePane("Preview", "Player screen " + View.PlayerRoom + "    ·    Focus " + Doc.Project.Screen + "\n" + (info ?? "") + "\n" + string.Join("\n", pending), null);
        }

        void CloseMirror()
        {
            mirror.Close();
        }

        void Present(int pid)
        {
            var display = PresentationSource.FromVisual(this);
            if (surface == null || pid <= 0 || !surface.IsVisible || WindowState == WindowState.Minimized || display == null)
            {
                CloseMirror();
                return;
            }

            var transform = display.CompositionTarget.TransformToDevice;
            var origin = transform.Transform(surface.TranslatePoint(new Point(), this));
            var area = new Rect(origin, new Size(surface.ActualWidth * transform.M11, surface.ActualHeight * transform.M22));
            var message = mirror.Present(pid, new WindowInteropHelper(this).Handle, area);
            if (message != null)
                connection.Text += "   ·   " + message;
        }
    }

    internal class LiveMirror
    {
        private IntPtr thumbnail, gameHandle;
        internal Rect Picture { get; private set; }

        internal LiveMirror()
        {
            Picture = Rect.Empty;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WindowRect
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct OptionsDwm
        {
            public uint Flags;
            public WindowRect Destination, Source;
            public byte Opacity;
            public int Visible, Client;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumbnail);
        [DllImport("dwmapi.dll")]
        static extern int DwmUnregisterThumbnail(IntPtr handle);
        [DllImport("user32.dll")]
        static extern bool GetClientRect(IntPtr handle, out WindowRect bounds);
        [DllImport("dwmapi.dll")]
        static extern int DwmUpdateThumbnailProperties(IntPtr handle, ref OptionsDwm options);
        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr handle);
        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr handle);
        internal void Close()
        {
            if (thumbnail != IntPtr.Zero)
                Release(thumbnail);
            gameHandle = thumbnail = IntPtr.Zero;
            Picture = Rect.Empty;
        }

        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out WindowRect bounds);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int show);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        IntPtr moved;
        uint owner;
        WindowRect original;
        Rect editorBounds;
        Window editor;
        WindowState prior;
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        internal void ReturnToEditor(int pid, Window window)
        {
            uint foreground;
            var hwnd = GetForegroundWindow();
            if (pid <= 0 || GetWindowThreadProcessId(hwnd, out foreground) == 0 || foreground != (uint)pid || hwnd != FindWindow(pid)) return;
            // only reclaim focus from the process that answered this launch
            if (window.Activate()) SetWindowPos(hwnd, new IntPtr(1), 0, 0, 0, 0, 19);
        }

        internal void RestoreWindow()
        {
            uint id;
            if (moved != IntPtr.Zero && GetWindowThreadProcessId(moved, out id) != 0 && id == owner)
                SetWindowPos(moved, IntPtr.Zero, original.Left, original.Top, original.Right - original.Left, original.Bottom - original.Top, 20);
            moved = IntPtr.Zero;
            if (editor != null && editor.IsVisible)
            {
                editor.Left = editorBounds.Left;
                editor.Top = editorBounds.Top;
                editor.Width = editorBounds.Width;
                editor.Height = editorBounds.Height;
                editor.WindowState = prior;
            }
            editor = null;
        }

        internal void Open(int pid, bool beside, Window window)
        {
            if (pid <= 0 || !LiveLink.Connected) throw new InvalidOperationException("No linked game window.");
            var hwnd = FindWindow(pid);
            if (hwnd == IntPtr.Zero) throw new InvalidOperationException("No game window available.");
            if (IsIconic(hwnd)) ShowWindow(hwnd, 9);
            if (beside && moved == IntPtr.Zero)
            {
                var screen = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(window).Handle).WorkingArea;
                var src = PresentationSource.FromVisual(window);
                if (src == null || !GetWindowRect(hwnd, out original)) return;
                int width = Math.Min(screen.Width * 2 / 5, original.Right - original.Left);
                int height = Math.Min(screen.Height, original.Bottom - original.Top);
                var t = src.CompositionTarget.TransformFromDevice;
                var p = t.Transform(new Point(screen.Left, screen.Top));
                var size = t.Transform(new Vector(screen.Width - width, screen.Height));
                if (size.X < window.MinWidth) throw new InvalidOperationException("Use the game view on this display.");
                moved = hwnd;
                owner = (uint)pid;
                editor = window;
                prior = window.WindowState;
                window.WindowState = WindowState.Normal;
                editorBounds = new Rect(window.Left, window.Top, window.Width, window.Height);
                window.Left = p.X;
                window.Top = p.Y;
                window.Width = size.X;
                window.Height = size.Y;
                SetWindowPos(hwnd, IntPtr.Zero, screen.Right - width, screen.Top, width, height, 20);
            }
            Activate(hwnd);
        }

        internal bool Focus()
        {
            return gameHandle != IntPtr.Zero && Activate(gameHandle);
        }

        internal string Present(int pid, IntPtr host, Rect area)
        {
            IntPtr source;
            try
            {
                source = FindWindow(pid);
            }
            catch (Exception ex)
            {
                if (!(ex is ArgumentException || ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception))
                    throw;
                source = IntPtr.Zero;
            }

            if (source != gameHandle)
                Close();
            if (source == IntPtr.Zero)
                return "Game closed";
            var size = ClientSize(source);
            // DWM mirrors the client only. including the caption offsets clicks near the edges
            var picture = LiveViewport.Fit(area.TopLeft, area.Width, area.Height, (int)size.Width, (int)size.Height);
            if (picture.IsEmpty)
            {
                Close();
                return "Restore the game window";
            }

            gameHandle = source;
            if (thumbnail == IntPtr.Zero)
                thumbnail = Register(host, source);
            if (thumbnail == IntPtr.Zero || !Draw(thumbnail, picture))
            {
                Close();
                gameHandle = source;
                return "Use the game window";
            }

            Picture = picture;
            return null;
        }

        protected virtual IntPtr FindWindow(int pid)
        {
            using (var game = Process.GetProcessById(pid))
                return game.HasExited || !game.ProcessName.Equals("JumpKing", StringComparison.OrdinalIgnoreCase) ? IntPtr.Zero : game.MainWindowHandle;
        }

        protected virtual Size ClientSize(IntPtr window)
        {
            WindowRect r;
            return IsIconic(window) || !GetClientRect(window, out r) ? new Size() : new Size(r.Right, r.Bottom);
        }

        protected virtual IntPtr Register(IntPtr host, IntPtr source)
        {
            IntPtr value;
            return DwmRegisterThumbnail(host, source, out value) == 0 ? value : IntPtr.Zero;
        }

        protected virtual void Release(IntPtr handle)
        {
            DwmUnregisterThumbnail(handle);
        }

        protected virtual bool Activate(IntPtr window)
        {
            return SetForegroundWindow(window);
        }

        protected virtual bool Draw(IntPtr handle, Rect picture)
        {
            var opts = new OptionsDwm
            {
                Flags = 1 | 4 | 8 | 16,
                Opacity = 255,
                Visible = 1,
                Client = 1,
                Destination = new WindowRect
                {
                    Left = (int)picture.Left,
                    Top = (int)picture.Top,
                    Right = (int)picture.Right,
                    Bottom = (int)picture.Bottom
                }
            };
            return DwmUpdateThumbnailProperties(handle, ref opts) == 0;
        }
    }
}
