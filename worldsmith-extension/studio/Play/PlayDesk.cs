using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        readonly Grid desk = Ui.Grid("* 0 0", "*");
        readonly Border detailHost = new Border { Background = Ui.Brush(Ui.Body) };
        readonly GridSplitter gameDivider = new GridSplitter
        {
            ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            HorizontalAlignment = HorizontalAlignment.Stretch, Background = Ui.Brush(Ui.Line), Width = 6,
            KeyboardIncrement = 16, ToolTip = "Resize views · Double-click for equal widths"
        };
        Border sideBox;
        Action closeDetail;
        double detailWidth = 326;
        Grid gamePane;
        Button playButton, controlButton, retryButton, restoreButton, hereButton, reloadButton, returnButton, viewSizeButton, startGame, restartButton;
        bool fitGame, windowOpen, showEditor = true, oldPreferRooms;
        FramePump framePump;
        IntPtr deskHandle;
        readonly System.Diagnostics.Stopwatch lastRender = new System.Diagnostics.Stopwatch();
        bool PumpFrames { get { return framePump == null || !lastRender.IsRunning || lastRender.ElapsedMilliseconds >= 35; } }
        int displayedProcess;
        int previousAttempt, takeoffRoom, markedConflict;
        Button showConflict;
        ProjectSession takeoffOwner;
        string Shortcut(string action)
        {
            return hotkeys.FirstOrDefault(x => x.Value == action).Key ?? "";
        }
        ProjectSession poseOwner;
        int guideX, guideY, guideRoom;
        Image gameImage;
        TextBlock gameState, roomLabel, placeholder;
        byte[] previousMask;
        bool swapped, oldPanels, oldMiniature, inputActive, external, actualSize, received, hadPose, companion;
        double ratio = .5;
        GridLength oldTimeline;
        Rect picture = Rect.Empty;

        void ShowInspector(string title, FrameworkElement content, Action close = null)
        {
            HideInspector();
            var host = Ui.Grid("*", "36 *");
            var row = Ui.Grid("* Auto Auto", "*");
            if (inspectorTrail.Count>0) Ui.Put(row,B("←",()=>inspectorTrail.Pop()(),"Back"),1,0);
            Ui.Put(row, Ui.Label(title, Ui.Accent, 13, true), 0, 0);
            Ui.Put(row, B("×", ()=>{inspectorTrail.Clear();HideInspector();}, "Close inspector"), 2, 0);
            Ui.Put(host, row, 0, 0);
            Ui.Put(host, content, 0, 1);
            detailHost.Padding = new Thickness(7, 0, 7, 7);
            detailHost.Child = host;
            closeDetail = close;
            ArrangeDesk();
        }

        void HideInspector()
        {
            if (detailHost.Child == null) return;
            var callback = closeDetail;
            closeDetail = null;
            detailHost.Child = null;
            if (callback != null) callback();
            ArrangeDesk();
        }

        void BuildDesk()
        {
            Ui.Put(frame, desk, 0, 3);
            Ui.Put(desk, work, 0, 0);
            Ui.Put(desk, gameDivider, 1, 0);
            gameDivider.Visibility = Visibility.Collapsed;
            gameDivider.DragCompleted += (s, e) => RememberSplit();
            gameDivider.KeyUp += (s, e) => RememberSplit();
            gameDivider.MouseDoubleClick += (s, e) => { ratio = .5; ArrangeDesk(); };
            work.SizeChanged += (s, e) => ArrangePanels();
            desk.SizeChanged += (s, e) => ArrangeDesk();
            AddHandler(Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler(ReleaseOutsideGame), true);
            PreviewKeyUp += (s, e) => { if (inputActive) RouteInput(e, false); };
            Deactivated += (s, e) => { ReleaseGameInput(); if (LiveLink.Active) LiveLink.Trace("Editor inactive"); };
            Activated += (s, e) => { if (LiveLink.Active) LiveLink.Trace("Editor active"); };
            Closed += (s, e) => { ReleaseGameInput(); StreamFrames(false); mirror.RestoreWindow(); };
            try
            {
                string file = Path.Combine(Storage.Home, "play-layout.txt");
                if (!File.Exists(file)) return;
                var values = File.ReadAllLines(file);
                int percent;
                if (values.Length < 2 || !int.TryParse(values[0], out percent)) return;
                ratio = Math.Min(.82, Math.Max(.18, percent * .01));
                swapped = values[1] == "left";
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void RememberSplit()
        {
            if (gamePane == null || desk.ActualWidth <= 6) return;
            ratio = Math.Max(.18, Math.Min(.82, work.ActualWidth / (desk.ActualWidth - 6)));
        }

        void ArrangeDesk()
        {
            bool open = gamePane != null;
            double width = desk.ActualWidth > 0 ? desk.ActualWidth : Width;
            bool wideEditor = detailHost.Child != null || !hidePanels;
            int editor = open && swapped ? 2 : 0, viewer = 2 - editor;
            Grid.SetColumn(work, editor);
            if (open) Grid.SetColumn(gamePane, viewer);
            var col = desk.ColumnDefinitions;
            bool small = width < 820 && open && wideEditor;
            bool editorShown = !small || showEditor;
            work.Visibility = editorShown ? Visibility.Visible : Visibility.Collapsed;
            if (open) gamePane.Visibility = !small || !editorShown ? Visibility.Visible : Visibility.Collapsed;
            viewSizeButton.Visibility = small ? Visibility.Visible : Visibility.Collapsed;
            viewSizeButton.Content = editorShown ? "Game" : "Editor";
            if (small)
            {
                gameDivider.Visibility = Visibility.Collapsed;
                col[0].MinWidth = col[2].MinWidth = 0;
                col[1].Width = new GridLength(0);
                col[editor].Width = editorShown ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
                col[viewer].Width = editorShown ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
                ArrangePanels();
                return;
            }
            col[1].Width = new GridLength(open ? 6 : 0);
            gameDivider.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            col[editor].MinWidth = open ? Math.Min(Math.Max(304, width - 196), detailHost.Child != null && width > 1140 ? 845 : wideEditor ? 560 : 304) : 0;
            col[viewer].MinWidth = open ? Math.Min(260, Math.Max(0, width - col[editor].MinWidth - 6)) : 0;
            col[editor].Width = new GridLength(open ? ratio : 1, GridUnitType.Star);
            col[viewer].Width = open ? new GridLength(1 - ratio, GridUnitType.Star) : new GridLength(0);
            ArrangePanels();
        }

        void TestFromPin(int x, int y)
        {
            View.FootRoom = Doc.Project.Screen;
            View.FootX = x;
            View.FootY = y;
            PlayHere();
        }

        void ToggleGameView()
        {
            if (gamePane != null) HideGameView();
            else GameDock();
        }

        void MainPlay()
        {
            if (PreparingTest || WaitingTest || LiveLink.Active || StoppingTest) StopTest();
            else PlaySpawn();
        }

        void GameDock()
        {
            if (gamePane != null) return;
            RequireMap();
            if (PreparingTest || takeoffOwner != Doc.Session)
            {
                takeoffOwner = Doc.Session;
                takeoffRoom = Doc.Project.Screen;
            }
            oldPanels = hidePanels;
            oldPreferRooms = preferRooms;
            oldMiniature = miniature;
            oldTimeline = frame.RowDefinitions[5].Height;
            hidePanels = miniature = true;
            if (!docked) frame.RowDefinitions[5].Height = new GridLength(35);
            companion = received = external = windowOpen = false;
            displayedProcess = 0;
            showEditor = true;
            gamePane = Ui.Grid("*", "36 * 34");
            gamePane.Background = Ui.Brush(Ui.Body);
            var bar = Ui.Row();
            roomLabel = Ui.Label("Jump King", Ui.Accent, 12, true);
            gamePane.SizeChanged += (s, e) => roomLabel.Visibility = e.NewSize.Width < 332 ? Visibility.Collapsed : Visibility.Visible;
            bar.Children.Add(roomLabel);
            hereButton = B("Here", PlayHere, "Place checkpoint at cursor · " + Shortcut("Play from here"));
            retryButton = B("Retry", RestartCheckpoint, "Return to checkpoint · " + Shortcut("Restart checkpoint"));
            controlButton = B("Control game", () =>
            {
                if (inputActive) { ReleaseGameInput(); View.Focus(); }
                else TakeGameInput();
            }, Shortcut("Control game") + " · Jump King bindings · " + Shortcut("Release game input") + " to release");
            controlButton.Focusable = false;
            bar.Children.Add(hereButton);
            bar.Children.Add(retryButton);
            bar.Children.Add(controlButton);
            var header = Ui.Grid("* Auto Auto", "*");
            Ui.Put(header, Ui.Scroll(bar, true), 0, 0);
            Button more = null;
            more = B("•••", () => GameMenu(more), "View, actual collision, input and session settings");
            Ui.Put(header, more, 1, 0);
            Ui.Put(header, B("×", HideGameView, "Hide view · keep the session running"), 2, 0);
            Ui.Put(gamePane, header, 0, 0);
            gameImage = new Image { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(gameImage, BitmapScalingMode.NearestNeighbor);
            var layer = Ui.Grid("*", "*");
            Ui.Put(layer, gameImage, 0, 0);
            placeholder = Ui.Label("", Ui.Muted, 13);
            placeholder.HorizontalAlignment = HorizontalAlignment.Center;
            placeholder.TextWrapping = TextWrapping.Wrap;
            Ui.Put(layer, placeholder, 0, 0);
            startGame = B("▶   Play from spawn     F5", PlaySpawn, "Start a new test", true);
            startGame.HorizontalAlignment = HorizontalAlignment.Center;
            startGame.VerticalAlignment = VerticalAlignment.Center;
            startGame.Padding = new Thickness(18,9,18,9);
            Ui.Put(layer, startGame, 0, 0);
            surface = new Border { Background = Brushes.Black, ClipToBounds = true, Child = layer, Focusable = true };
            surface.PreviewMouseDown += PointGame;
            surface.PreviewMouseWheel += WheelGame;
            surface.PreviewMouseUp += ReleasePointerButton;
            surface.MouseMove += MovePointer;
            surface.MouseLeave += (s, e) => LiveLink.ResetPointer();
            surface.LostKeyboardFocus += (s, e) => ReleaseGameInput();
            surface.SizeChanged += (s, e) => { picture = Rect.Empty; if (external) Present(LiveLink.ProcessId); else PositionFrame(); };
            Ui.Put(gamePane, surface, 0, 1);
            var foot = Ui.Grid("* Auto", "*");
            connection = Ui.Label("", Ui.Text);
            Ui.Put(foot, connection, 0, 0);
            var actions = Ui.Row();
            applyLive = B("Apply", () => LiveLink.Apply(Doc), "Send finished artwork and collision changes");
            reloadButton = B("Reload scene", () => LiveLink.ReloadScene(Doc));
            restoreButton = B("Reconnect", LiveLink.Reconnect);
            returnButton = B("Return to map", () =>
            {
                var active = docs.FirstOrDefault(d => LiveLink.Matches(d));
                if (active != null) Switch(active);
            });
            restartButton = B("Restart test", RestartSpawn, "Rebuild and restart from spawn");
            showConflict = B("Show cell", () =>
            {
                if (!LiveLink.Matches(Doc) || LiveLink.ConflictRoom == 0) return;
                followPlayer = false;
                Screen(LiveLink.ConflictRoom);
                Mode("Terrain");
                View.Fit();
                View.Focus();
                status.Text = LiveLink.Status;
            }, "Locate the rejected cell. Set new feet with Here or undo the stroke.");
            foreach (var b in new[] { showConflict, applyLive, reloadButton, restoreButton, returnButton, restartButton }) actions.Children.Add(b);
            gameState = Ui.Label("", Ui.Accent);
            actions.Children.Add(gameState);
            Ui.Put(foot, actions, 1, 0);
            Ui.Put(gamePane, foot, 0, 2);
            Ui.Put(desk, gamePane, swapped ? 0 : 2, 0);
            Options();
            ArrangeDesk();
            UpdatePlayControls();
            View.Focus();
        }

        void HideGameView()
        {
            if (gamePane == null) return;
            ReleaseGameInput();
            StreamFrames(false);
            CloseMirror();
            mirror.RestoreWindow();
            if (LiveLink.Active) LiveLink.ExternalView();
            try
            {
                Directory.CreateDirectory(Storage.Home);
                File.WriteAllLines(Path.Combine(Storage.Home, "play-layout.txt"), new[] { Math.Round(100 * ratio).ToString(), swapped ? "left" : "right" });
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            desk.Children.Remove(gamePane);
            gamePane = null;
            surface = null;
            gameImage = null;
            connection = null;
            hidePanels = oldPanels;
            preferRooms = oldPreferRooms;
            miniature = oldMiniature;
            if (!docked) frame.RowDefinitions[5].Height = oldTimeline;
            Options();
            ArrangeDesk();
            View.Focus();
        }

        void GameMenu(Button anchor)
        {
            var list = new ContextMenu { PlacementTarget = anchor };
            Action<string, Action, bool> item = (name, action, on) =>
            {
                var m = new MenuItem { Header = name, IsChecked = on };
                m.Click += (s, e) => Try(action);
                list.Items.Add(m);
            };
            if (autoEdit.Visibility != Visibility.Visible)
                item("Auto apply artwork and terrain", ToggleAutoEdit, LiveLink.AutoApply);
            if (followEdit.Visibility != Visibility.Visible)
                item("Follow player", ToggleFollowEdit, followPlayer);
            int start = LiveLink.Matches(Doc) && LiveLink.CheckpointRoom > 0 ? LiveLink.CheckpointRoom : takeoffRoom;
            if (Doc.Map && takeoffOwner == Doc.Session && start > 0)
                item("Return to takeoff · Room " + start, () => { followPlayer = false; Screen(start); }, false);
            item("Actual collision", () => showNative = !showNative, showNative);
            item("Retry accepted version", () => LiveLink.Retry(true), false);
            item("Restart from spawn", RestartSpawn, false);
            list.Items.Add(new Separator());
            item("Swap sides", () => { swapped = !swapped; ArrangeDesk(); }, swapped);
            item("Equal widths", () => { ratio = .5; ArrangeDesk(); }, false);
            item("Fit game", () => { fitGame = true; actualSize = false; PositionFrame(); }, fitGame);
            item("Pixel steps", () => { fitGame = actualSize = false; PositionFrame(); }, !fitGame && !actualSize);
            item("1:1 when it fits", () => { actualSize = true; fitGame = false; PositionFrame(); }, actualSize);
            item("Use window mirror", () =>
            {
                external = !external;
                ReleaseGameInput();
                StreamFrames(false);
                CloseMirror();
                gameImage.Source = null;
                received = false;
                if (external) LiveLink.ExternalView();
            }, external);
            item(windowOpen || companion ? "Dock game window" : "Open game window", () =>
            {
                if (windowOpen || companion) ReturnToPane();
                else OpenGameWindow(false);
            }, false);
            item("Window beside Studio", () =>
            {
                if (companion) ReturnToPane();
                else OpenGameWindow(true);
            }, companion);
            list.Items.Add(new Separator());
            item("Session details", SessionDetails, false);
            item("Disconnect", () => { HideGameView(); LiveLink.Disconnect(); }, false);
            item("Stop test", StopTest, false);
            list.IsOpen = true;
        }

        void DockSession()
        {
            if (gamePane == null || windowOpen || companion || external || LiveLink.Stopping) return;
            if (deskHandle == IntPtr.Zero) deskHandle = new WindowInteropHelper(this).Handle;
            LiveLink.Dock(deskHandle);
        }

        async void OpenGameWindow(bool beside)
        {
            if (!LiveLink.Connected) { status.Text = "No linked game window."; return; }
            int process = LiveLink.ProcessId;
            ReleaseGameInput();
            StreamFrames(false);
            LiveLink.ExternalView();
            gameImage.Source = null;
            received = false;
            windowOpen = !beside;
            companion = beside;
            displayedProcess = process;
            try
            {
                // let the game restore its taskbar entry before looking up its main window
                for (int i = 0; LiveLink.WindowParked && i < 50; i++)
                    await System.Threading.Tasks.Task.Delay(20);
                if (!LiveLink.Connected || process != LiveLink.ProcessId || gamePane == null ||
                    (!windowOpen && !companion) || companion != beside) return;
                if (LiveLink.WindowParked) throw new InvalidOperationException("Jump King hasn't restored its window yet.");
                mirror.Open(process, beside, this);
            }
            catch (Exception ex)
            {
                ReturnToPane();
                Error(ex);
            }
        }

        void ReturnToPane()
        {
            mirror.RestoreWindow();
            windowOpen = companion = false;
            displayedProcess = 0;
            if (external)
            {
                external = false;
                CloseMirror();
            }
            DockSession();
        }

        void TakeGameInput()
        {
            if (!IsActive || surface == null || !surface.IsVisible || !LiveLink.CanControl || !LiveLink.Matches(Doc) || external) return;
            if (windowOpen || companion) ReturnToPane();
            if (!surface.Focus()) return;
            previousAttempt = LiveLink.Attempt;
            LiveLink.Input(true);
            if (!LiveLink.InputOpen) { LiveLink.Input(false); return; }
            inputActive = true;
            LiveLink.Trace("Input to game");
        }

        void ReleaseGameInput()
        {
            if (!inputActive) return;
            inputActive = false;
            LiveLink.Input(false);
            LiveLink.Trace("Input to editor");
        }

        bool GameHasInput()
        {
            if (!inputActive) return false;
            if (IsActive && !external && !windowOpen && !companion && previousAttempt == LiveLink.Attempt &&
                surface != null && surface.IsVisible && surface.IsKeyboardFocusWithin && LiveLink.InputOpen && LiveLink.Matches(Doc))
                return true;
            ReleaseGameInput();
            return false;
        }

        void SendGameInput()
        {
            if (GameHasInput()) LiveLink.Input(true);
        }

        void RouteInput(KeyEventArgs e, bool down)
        {
            if (!GameHasInput()) return;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.System || key == Key.Tab && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) ||
                key == Key.F4 && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return;
            e.Handled = true;
            var mods = Keyboard.Modifiers;
            var combo = (mods.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (mods.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") + (mods.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + key;
            string action;
            if (down && hotkeys.TryGetValue(combo, out action) && action == "Stop test")
            {
                ReleaseGameInput();
                if (!e.IsRepeat) Try(StopTest);
                return;
            }
            if (down && combo == Shortcut("Release game input"))
            {
                ReleaseGameInput();
                View.Focus();
                return;
            }
            if (down && e.IsRepeat) return;
            LiveLink.Key(KeyInterop.VirtualKeyFromKey(key), down);
            SendGameInput();
        }

        void PositionFrame()
        {
            if (surface == null || gameImage == null || gameImage.Source == null) return;
            var source = PresentationSource.FromVisual(this);
            double dpi = source == null ? 1 : source.CompositionTarget.TransformToDevice.M11;
            double w = surface.ActualWidth * dpi, h = surface.ActualHeight * dpi;
            var bitmap = (BitmapSource)gameImage.Source;
            double factor = Math.Min(w / bitmap.PixelWidth, h / bitmap.PixelHeight);
            if (factor <= 0) return;
            if (actualSize) factor = Math.Min(1, factor);
            else if (!fitGame && factor >= 1) factor = Math.Floor(factor);
            gameImage.Width = Math.Floor(bitmap.PixelWidth * factor) / dpi;
            gameImage.Height = Math.Floor(bitmap.PixelHeight * factor) / dpi;
            picture = new Rect((surface.ActualWidth - gameImage.Width) / 2, (surface.ActualHeight - gameImage.Height) / 2, gameImage.Width, gameImage.Height);
        }

        void UpdatePlayControls()
        {
            bool busy = PreparingTest || WaitingTest || StoppingTest || LiveLink.Active;
            playButton.Content = StoppingTest ? "Stopping…" : PreparingTest ? "Cancel" : busy ? "■  Stop" : "▶  Play";
            playButton.IsEnabled = !StoppingTest;
            string command = busy ? "Stop test" : "Play from spawn";
            playButton.ToolTip = command + "    " + Shortcut(command) + (busy ? "" : IdleHint);
            if (gamePane == null) return;
            SyncObjectState();
            bool match = LiveLink.Matches(Doc), linked = LiveLink.Connected && match;
            bool ready = linked && LiveLink.WorldReady && !LiveLink.Stopping;
            startGame.Visibility = !busy && Doc.Map ? Visibility.Visible : Visibility.Collapsed;
            startGame.Content = "▶   Play from spawn    " + Shortcut("Play from spawn");
            returnButton.Visibility = LiveLink.Active && !match ? Visibility.Visible : Visibility.Collapsed;
            restartButton.Visibility = match && !LiveLink.Stopping && LiveLink.OfferRestart ? Visibility.Visible : Visibility.Collapsed;
            hereButton.IsEnabled = ready || !busy && Doc.Map;
            controlButton.IsEnabled = linked && LiveLink.CanControl && !external;
            controlButton.Content = inputActive ? Shortcut("Release game input") + " · Release" : "Control game";
            retryButton.IsEnabled = ready && !LiveLink.RetryWaiting;
            showConflict.Visibility = ready && LiveLink.ConflictRoom != 0 ? Visibility.Visible : Visibility.Collapsed;
            applyLive.IsEnabled = reloadButton.IsEnabled = ready;
            applyLive.ToolTip = LiveLink.SupportedChanges;
            restoreButton.Visibility = LiveLink.Active && !linked && match && !LiveLink.NeedsRestart && !LiveLink.Stopping ? Visibility.Visible : Visibility.Collapsed;
            reloadButton.Visibility = ready && LiveLink.OfferScene ? Visibility.Visible : Visibility.Collapsed;
            applyLive.Visibility = ready && LiveLink.OfferEdits ? Visibility.Visible : Visibility.Collapsed;
            roomLabel.Text = linked ? "Live  /  " + LiveLink.Screen : "Jump King";
            gameState.Text = inputActive ? LiveLink.Controlling ? "Game input" : "Requesting input" :
                LiveLink.Paused && linked ? "Paused" : linked && surface.ActualWidth >= 450 ? "Editor input" : "";
            string message = PreparingTest ? BuildPhase : LiveLink.Active && !match ? "Testing another project" :
                LiveLink.Stopping ? LiveLink.Status :
                !linked ? LiveLink.Status : !LiveLink.WorldReady ? "Waiting for player" :
                !String.IsNullOrEmpty(LiveLink.PendingCaption) ? LiveLink.PendingCaption : LiveLink.Status;
            connection.Text = message;
            connection.ToolTip = message + Environment.NewLine + LiveLink.Diagnosis;
            placeholder.Text = PreparingTest ? BuildPhase : !LiveLink.Active ? WaitingTest ? "Waiting for Jump King" : "" :
                !LiveLink.Connected ? message : external ? "" : windowOpen || companion ? "Using game window" :
                !LiveLink.HasFrames ? "" : !received ? "Waiting for game frame" :
                !LiveLink.FrameFresh ? "View interrupted" : "";
            gameImage.Opacity = received && !LiveLink.FrameFresh ? .36 : 1;
        }

        void StreamFrames(bool enable)
        {
            var signal = enable ? LiveLink.FrameSignal : null;
            if (framePump != null && signal == framePump.Signal) return;
            if (framePump != null) framePump.Dispose();
            framePump = signal == null ? null : new FramePump(signal, Dispatcher, RenderGame);
            lastRender.Reset();
        }

        void RenderGame()
        {
            if (surface == null || external || windowOpen || companion || !LiveLink.Connected || !surface.IsVisible || WindowState == WindowState.Minimized)
                return;
            try
            {
                lastRender.Restart();
                SendGameInput();
                ReadPicture();
            }
            catch (Exception ex)
            {
                StreamFrames(false);
                ReleaseGameInput();
                LiveLink.Trace("Frame unavailable · " + ex.GetBaseException().Message);
            }
        }

        void ReadPicture()
        {
            // let the adapter wake up the game before it produces the first usable picture
            if (LiveLink.HasFrames) DockSession();
            BitmapSource image;
            if (LiveLink.TryFrame(out image))
            {
                CloseMirror();
                if (displayedProcess != LiveLink.ProcessId)
                {
                    if (displayedProcess != 0) ReturnToPane();
                    displayedProcess = LiveLink.ProcessId;
                    LiveLink.Trace("First displayed game frame");
                    mirror.ReturnToEditor(displayedProcess, this);
                }
                received = true;
                if (gameImage.Source != image)
                {
                    bool resize = gameImage.Source == null || picture.IsEmpty;
                    gameImage.Source = image;
                    if (resize) PositionFrame();
                }
                StreamFrames(true);
            }
            else if (!LiveLink.HasFrames)
            {
                StreamFrames(false);
                gameImage.Source = null;
                picture = Rect.Empty;
                Present(LiveLink.ProcessId);
            }
        }

        void DeskPoll()
        {
            PollDelivery();
            var owner = docs.FirstOrDefault(d => LiveLink.Matches(d));
            if (LiveLink.Active) LiveLink.Poll(owner, !View.Busy);
            PollJump();
            int blockedRoom = LiveLink.Matches(Doc) ? LiveLink.ConflictRoom : 0;
            if (blockedRoom != markedConflict)
            {
                markedConflict = blockedRoom;
                View.InvalidateVisual();
            }
            bool linked = LiveLink.Connected && LiveLink.Matches(Doc);
            if (linked && LiveLink.PoseFresh)
            {
                if (!View.Busy && followPlayer && LiveLink.Screen != Doc.Project.Screen) Screen(LiveLink.Screen);
                if (!hadPose || poseOwner != Doc.Session)
                {
                    poseOwner = Doc.Session;
                    guideX = View.PlayerX;
                    guideY = View.PlayerY;
                    guideRoom = View.PlayerRoom;
                }
                bool repaint = previousMask != LiveLink.PlayerAlpha || !hadPose || View.PlayerRoom != LiveLink.Screen || View.PlayerX != LiveLink.PlayerX || View.PlayerY != LiveLink.PlayerY || View.LiveCollision != (showNative ? LiveLink.Collision : null);
                previousMask = LiveLink.PlayerAlpha;
                View.PlayerRoom = LiveLink.Screen;
                View.PlayerX = LiveLink.PlayerX;
                View.PlayerY = LiveLink.PlayerY;
                View.LiveCollision = showNative ? LiveLink.Collision : null;
                if (repaint) { UpdateListener(); View.InvalidateVisual(); }
                hadPose = true;
            }
            else if (hadPose)
            {
                hadPose = false;
                View.LiveCollision = null;
                if (Doc.Session == poseOwner)
                {
                    View.PlayerRoom = guideRoom;
                    View.PlayerX = guideX;
                    View.PlayerY = guideY;
                }
                poseOwner = null;
                View.Refresh();
            }
            SendGameInput();
            if (gamePane != null)
            {
                if (!LiveLink.Connected || WindowState == WindowState.Minimized || !surface.IsVisible)
                {
                    StreamFrames(false);
                    ReleaseGameInput();
                    if (LiveLink.Connected && !external) LiveLink.SuspendView();
                    CloseMirror();
                    gameImage.Source = null;
                    picture = Rect.Empty;
                    received = false;
                }
                else if (external) Present(LiveLink.ProcessId);
                // keep the lease alive during a slow or interrupted capture
                else if (!windowOpen && !companion && (PumpFrames || !LiveLink.FrameFresh)) ReadPicture();
            }
            UpdatePlayControls();
        }
    }
}
