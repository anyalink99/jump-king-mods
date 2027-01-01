using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell : Window
    {
        readonly List<Document> docs = new List<Document>();
        public Document Doc;
        Drawing D
        {
            get
            {
                return Doc.Data;
            }
        }

        public readonly Viewport View = new Viewport();
        Raster Paint
        {
            get
            {
                return View.Paint;
            }
        }

        readonly StackPanel tabs = Ui.Row(), options = Ui.Row(), tools = new StackPanel(), side = new StackPanel();
        readonly TextBlock status = Ui.Label("", Ui.Muted), hint = Ui.Label("", Ui.Accent);
        readonly Image preview = new Image
        {
            Stretch = Stretch.Uniform,
            MaxHeight = 128
        };
        readonly Grid work = Ui.Grid("74 0 * 5 250", "*"), timeline = Ui.Grid("*", "33 *"), frame = Ui.Grid("*", "32 32 36 * 4 144 23");
        readonly ScrollViewer right;
        readonly StackPanel gameBar = Ui.Row();
        readonly List<Button> mapMenus = new List<Button>();
        readonly DispatcherTimer timer = new DispatcherTimer(), autosave = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(45)
        };
        readonly Dictionary<Document, Drawing> recovered = new Dictionary<Document, Drawing>();
        readonly Dictionary<string, Action> commands = new Dictionary<string, Action>();
        readonly Dictionary<string, string> hotkeys = new Dictionary<string, string>();
        readonly Dictionary<string, List<string>> menu = new Dictionary<string, List<string>>();
        readonly Dictionary<string, Button> toolButtons = new Dictionary<string, Button>();
        readonly Dictionary<string, Key> toolKeys = new Dictionary<string, Key>();
        double hue = .47;
        bool playing, loopTag, backwards, pingpong, hidePanels, miniature;
        string mode = "Draw";
        readonly Border tabBox;
        public Shell()
        {
            Title = "Worldsmith Studio";
            Width = Math.Min(1490, SystemParameters.WorkArea.Width);
            Height = Math.Min(960, SystemParameters.WorkArea.Height);
            MinWidth = 618;
            MinHeight = 338;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true;
            Background = Ui.Brush(Ui.Dark);
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 12;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            Resources.Add(typeof(ScrollBar), Ui.ScrollStyle);
            if (Application.Current == null || !Application.Current.Resources.Contains(SystemColors.MenuBrushKey))
                StudioStyles.Install(Resources);
            Content = frame;
            frame.Background = Ui.Brush(Ui.Dark);
            Register();
            var header = Ui.Grid("Auto * Auto", "*");
            header.Background = Ui.Brush(Ui.Body);
            var brand = Ui.Row();
            brand.Margin = new Thickness(10, 0, 16, 0);
            brand.Children.Add(Ui.Icon("M1,6 L10,1 19,6 10,11 Z M1,10 L10,15 19,10 M1,14 L10,19 19,14", Ui.Accent));
            brand.Children.Add(Ui.Label("Studio ▾", Ui.Text, 14, true));
            brand.ToolTip = "Projects";
            brand.Cursor = System.Windows.Input.Cursors.Hand;
            brand.MouseLeftButtonUp += (s,e) => Try(ProjectBrowser);
            Ui.Put(header, brand, 0, 0);
            var menus = Ui.Row();
            var menuArea = Ui.Scroll(menus, true);
            Ui.Put(header, menuArea, 1, 0);
            var compact = Ui.Row();
            Ui.Put(header, compact, 1, 0);
            compact.Visibility = Visibility.Collapsed;
            var button = Ui.Button("Menu  ▾", () => MenuFor(null, compact), "All menus", Ui.Body);
            compact.Children.Add(button);
            var rooms = B("Rooms", () => Run("Go to screen"), "Ctrl+L");
            var inspector = compactInspector = B("Inspector", () =>
            {
                preferRooms = false;
                if (hidePanels)
                    Panels();
                ArrangePanels();
                View.Focus();
            }, "Swap sidebar    F4");
            compact.Children.Add(rooms);
            compact.Children.Add(inspector);
            mapMenus.Add(rooms);
            mapMenus.Add(inspector);
            foreach (string group in menu.Keys)
            {
                Button b = null;
                b = Ui.Button(group, () => MenuFor(group, b), "", Ui.Body);
                menus.Children.Add(b);
                if (group == "Scene" || group == "Play")
                    mapMenus.Add(b);
            }

            var quick = Ui.Row();
            updateNotice = B("Update", StudioUpdates, "Worldsmith Studio updates", true);
            updateNotice.Visibility = Visibility.Collapsed;
            quick.Children.Add(updateNotice);
            quick.Children.Add(gameBar);
            projectButton = B("Projects", ProjectWorkspace, "Project files, build, test and Workshop");
            quick.Children.Add(projectButton);
            viewSizeButton = B("Game", () => { showEditor = !showEditor; ArrangeDesk(); });
            viewSizeButton.Visibility = Visibility.Collapsed;
            quick.Children.Add(viewSizeButton);
            playButton = B("▶  Play", MainPlay, "Play from spawn    F5", true);
            gameBar.Children.Add(playButton);
            gameBar.Children.Add(B("▾", () => MenuFor("Play", gameBar), "Test options"));
            gameBar.Children.Add(B("Live", ToggleGameView, "Toggle game view    F6"));
            gameBar.Children.Add(B("Changes", Changes, "Review project draft"));
            gameBar.Children.Add(B("Publish…", Workshop, "Review the map and its Steam Workshop item"));
            gameBar.Children.Insert(0, B("Trajectory", JumpDock, "Predict a jump and landing    J"));
            quick.Children.Add(B("Tools", MapTools, "All Worldsmith tools"));
            quick.Children.Add(Ui.Button("Open", () => Try(Browse), "Open documents   Ctrl+O", Ui.Body));
            quick.Children.Add(Ui.Button("Save", () => Try(() => Run("Save")), "Save   Ctrl+S", Ui.Active));
            quick.Children.Add(Ui.Button("Ctrl+K", () => Try(Search), "Search all editor commands", Ui.Dark));
            Ui.Put(header, quick, 2, 0);
            Ui.Put(frame, header, 0, 0);
            frame.SizeChanged += (s, e) =>
            {
                var narrow = frame.ActualWidth < 1240;
                bool small = frame.ActualWidth < 1130;
                compact.Visibility = small ? Visibility.Visible : Visibility.Collapsed;
                menuArea.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
                brand.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
                if (gameBar.Children.Count > 4)
                    gameBar.Children[4].Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
                ArrangePanels();
            };
            var tabRow = Ui.Grid("* Auto", "*");
            Ui.Put(tabRow, Ui.Scroll(tabs, true), 0, 0);
            Ui.Put(tabRow, PlayEditBar(), 1, 0);
            tabBox = Ui.Box(tabRow, Ui.Dark);
            Ui.Put(frame, tabBox, 0, 1);
            var toolRow = Ui.Grid("* Auto", "*");
            Ui.Put(toolRow, Ui.Box(ScrollableOptions(), Ui.Body, 2), 0, 0);
            Ui.Put(toolRow, ZoomBar(), 1, 0);
            Ui.Put(frame, toolRow, 0, 2);
            BuildDesk();
            var rail = Ui.Grid("*", "* Auto");
            Ui.Put(rail, Ui.Scroll(tools), 0, 0);
            var history = Ui.Grid("* *", "31");
            Ui.Put(history, undoEdit = B("↶", () => Undo(false), "Undo    Ctrl+Z"), 0, 0);
            Ui.Put(history, redoEdit = B("↷", () => Undo(true), "Redo    Ctrl+Y"), 1, 0);
            Ui.Put(rail, history, 0, 1);
            Ui.Put(work, Ui.Box(rail, Ui.Body, 3), 0, 0);
            SetupNavigator();
            Ui.Put(work, browser, 1, 0);
            Ui.Put(work, View, 2, 0);
            var splitter = new GridSplitter
            {
                Width = 5,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Background = Ui.Brush(Ui.Dark),
                ResizeDirection = GridResizeDirection.Columns
            };
            splitter.DragCompleted += (s, e) =>
            {
                if (detailHost.Child == null) inspectorWidth = work.ColumnDefinitions[4].ActualWidth;
                else detailWidth = Math.Max(280, Math.Min(440, work.ColumnDefinitions[4].ActualWidth));
            };
            Ui.Put(work, splitter, 3, 0);
            ReadLayout();
            right = Ui.Scroll(side);
            sideBox = Ui.Box(right, Ui.Body, 6);
            Ui.Put(work, sideBox, 4, 0);
            Ui.Put(work, detailHost, 4, 0);
            work.ColumnDefinitions[4].MinWidth = 222;
            work.ColumnDefinitions[4].MaxWidth = 440;
            work.ColumnDefinitions[2].MinWidth = 230;
            Ui.Put(frame, new GridSplitter { Height = 4, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Ui.Brush(Ui.Line), ResizeDirection = GridResizeDirection.Rows }, 0, 4);
            Ui.Put(frame, timeline, 0, 5);
            frame.RowDefinitions[3].MinHeight = 220;
            frame.RowDefinitions[5].MinHeight = 34;
            var footer = Ui.Grid("* Auto", "*");
            Ui.Put(footer, status, 0, 0);
            Ui.Put(footer, hint, 1, 0);
            Ui.Put(frame, footer, 0, 6);
            View.Neighbor = id => Doc.Map ? Doc.Session.Room(id) : null;
            View.FocusRoom = id => Screen(id);
            View.Asset = Asset;
            View.MovePlayer = (x, y) =>
            {
                View.PlayerX = x;
                View.PlayerY = y;
                UpdateListener();
                View.InvalidateVisual();
            };
            View.SelectObjects = objects =>
            {
                if (mode == "Scene")
                    Inspector();
            };
            SetupPreview();
            SetupCanvasCommands();
            View.Status = s => status.Text = s;
            View.Error = Error;
            View.Changed = () =>
            {
                if (!Doc.Map)
                {
                    Stop();
                    Update();
                    return;
                }

                if (mode == "Scene")
                    Inspector();
                if (pin != null)
                    RefreshPin();
                if (Title != Doc.Caption + "    —    Worldsmith Studio")
                    RefreshTabs();
                status.Text = View.Info();
                View.Refresh();
            };
            View.Preview = b =>
            {
                preview.Source = b;
                if (pin == Doc && !Doc.Map)
                    RefreshPin();
            };
            RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.NearestNeighbor);
            View.SizeChanged += (s, e) =>
            {
                if (Doc != null && Doc.AutoFit && !View.Busy && View.ActualWidth > 0 && View.ActualHeight > 0)
                    View.Fit();
            };
            View.ColorPicked = SetColor;
            View.Place = Place;
            View.Hit = Hit;
            timer.Tick += (s, e) => NextFrame();
            autosave.Tick += async (s, e) => await RequestCheckpoint();
            Loaded += (s, e) =>
            {
                View.Fit();
                Update();
                autosave.Start();
            };
            PreviewKeyDown += KeyDownStudio;
            AllowDrop = true;
            Drop += (s, e) => Try(() =>
            {
                if (!e.Data.GetDataPresent(DataFormats.FileDrop) || View.Busy)
                    return;
                var paths = (string[])e.Data.GetData(DataFormats.FileDrop);
                var point = e.GetPosition(View);
                if (paths.Length == 1 && Doc.Map && new Rect(View.RenderSize).Contains(point) && ImportDrop(paths[0], point))
                {
                    e.Handled = true;
                    return;
                }

                foreach (var path in paths)
                    Resume(path);
            });
            Closing += (s, e) =>
            {
                if (writingRecovery)
                {
                    closeAfterWrite = true;
                    e.Cancel = true;
                    status.Text = "Finishing recovery copies";
                    return;
                }
                if (validating > 0)
                {
                    e.Cancel = true;
                    status.Text = "Checking provider edits";
                    return;
                }

                if (submitting)
                {
                    e.Cancel = true;
                    status.Text = "Waiting for Steam";
                    return;
                }

                View.Cancel();
                Stop();
                foreach (var d in docs.ToArray())
                    if (!CanClose(d))
                    {
                        e.Cancel = true;
                        return;
                    }

                foreach (var d in docs.Where(d => d.Map).OrderBy(d => d == Doc))
                    Remember(d);
                foreach (var d in docs)
                    Cleanup(d);
            };
            Closed += (s, e) =>
            {
                autosave.Stop();
                WriteLayout();
                StopPreview();
                CloseMirror();
                CloseDelivery();
            };
            Tools();
            Add(new Document(new Drawing(64, 64), null));
        }

        void Error(Exception ex)
        {
            MessageBox.Show(this, ex.GetBaseException().Message, "Worldsmith Studio", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        void Try(Action a)
        {
            try
            {
                a();
            }
            catch (Exception e)
            {
                Error(e);
            }
        }

        Button B(string text, Action action, string hint = "", bool active = false)
        {
            return Ui.Button(text, () => Try(() =>
            {
                if (View.Busy)
                    return;
                action();
            }), hint, active ? Ui.Active : "#343841");
        }

        void Section(StackPanel panel, string title)
        {
            var t = Ui.Label(title, Ui.Muted, 11, true);
            t.Margin = new Thickness(5, 11, 0, 7);
            panel.Children.Add(t);
        }

        void Add(Document document)
        {
            if (docs.Count == 1 && docs[0].Path == null && !docs[0].Map && !docs[0].Dirty && docs[0].Title == "Untitled" && docs[0].Past.Count == 0 && docs[0].Future.Count == 0)
                docs.Clear();
            docs.Add(document);
            Switch(document);
        }

        void Switch(Document document)
        {
            ++navigation;
            if (Doc == document)
            {
                Update();
                return;
            }

            SaveBrush();
            if (Doc != null)
            {
                Doc.Target = mode;
                if (Doc.Map)
                {
                    Doc.Session.Clock = View.Clock;
                    Doc.Session.Overlay = View.CollisionMode;
                    Doc.Session.LayoutMode = View.LayoutMode;
                    bool temporaryPose = hadPose && poseOwner == Doc.Session;
                    Doc.Session.PlayerRoom = temporaryPose ? guideRoom : View.PlayerRoom;
                    Doc.Session.PlayerX = temporaryPose ? guideX : View.PlayerX;
                    Doc.Session.PlayerY = temporaryPose ? guideY : View.PlayerY;
                }
            }

            Stop();
            StopPreview();
            EndJump();
            HideInspector();
            ReleaseGameInput();
            CloseDock();
            Doc = document;
            mode = Doc.Target != "" ? Doc.Target : Doc.Map && Doc.Project.Provider ? "Scene" : "Draw";
            RestoreBrush(mode);
            View.LayoutMode = Doc.Map ? Doc.Session.LayoutMode : "Single";
            View.CompareRoom = Doc.Map ? Doc.Session.Compare : 0;
            View.CollisionMode = Doc.Map ? Doc.Session.Overlay : "Off";
            View.Set(Doc);
            if (Doc.Map)
            {
                View.PlayerRoom = Doc.Session.PlayerRoom > 0 ? Doc.Session.PlayerRoom : Doc.Project.Screen;
                View.PlayerX = Doc.Session.PlayerX;
                View.PlayerY = Doc.Session.PlayerY;
                View.ResetClock();
                View.Clock = Doc.Session.Clock;
            }

            if (mode == "Scene")
                View.Placement = "Inspect";
            Update();
            View.Focus();
        }

        void Tool(string name)
        {
            EndJump();
            if (mode == "Scene")
                RestoreBrush(D.Layer.Role == "Collision" ? "Terrain" : "Draw");
            mode = D.Layer.Role == "Collision" ? "Terrain" : "Draw";
            View.Placement = "";
            Paint.Tool = name;
            Options();
            Inspector();
            SetToolActive();
            View.Focus();
        }

        void SetToolActive()
        {
            foreach (var pair in toolButtons)
            {
                bool selected = pair.Key == Paint.Tool && View.Placement == "";
                pair.Value.Background = Ui.Brush(selected ? Ui.Active : Ui.Body);
                pair.Value.BorderBrush = Ui.Brush(selected ? "#47847D" : "#00000000");
            }
        }

        void Tools()
        {
            var groupPanel = new UniformGrid
            {
                Columns = 2
            };
            tools.Children.Add(groupPanel);
            Action<string, string, string> add = (name, key, icon) =>
            {
                var b = Ui.Button(Ui.Icon(icon), () => Tool(name), name + (key != "" ? "   " + key : ""), Ui.Body);
                b.Padding = new Thickness(3);
                b.Height = 35;
                groupPanel.Children.Add(b);
                toolButtons[name] = b;
                if (key != "")
                    toolKeys[name] = (Key)Enum.Parse(typeof(Key), key);
            };
            Action line = () =>
            {
                tools.Children.Add(new Border { Height = 1, Background = Ui.Brush(Ui.Line), Margin = new Thickness(4, 7, 4, 7) });
                groupPanel = new UniformGrid
                {
                    Columns = 2
                };
                tools.Children.Add(groupPanel);
            };
            add("Pencil", "B", "M2,18 L3,13 14,2 18,6 7,17 Z M11,5 L15,9 M3,13 L7,17");
            add("Eraser", "E", "M2,12 L12,2 18,8 9,17 H7 Z M6,8 L12,14 M9,17 H19");
            add("Pick", "I", "M2,18 L3,14 13,4 16,7 6,17 Z M10,4 L16,10 M13,4 L16,1 19,4 16,7");
            add("Fill", "G", "M1,11 L9,3 17,11 9,19 Z M3,9 H15 M5,1 L11,7 M17,13 Q13,19 17,18 Q20,18 17,13");
            line();
            add("Rectangle", "R", "M2,4 H18 V16 H2 Z");
            add("Ellipse", "O", "M2,10 A8,7 0 1 1 18,10 A8,7 0 1 1 2,10");
            add("Line", "U", "M2,17 L17,2 M2,15 V18 H5 M15,2 H18 V5");
            add("Curve", "C", "M1,16 C16,16 4,4 19,4 M1,14 V18 M19,2 V6");
            var polygon = B("", Polygon, "Polygon by vertices");
            polygon.Content = Ui.Icon("M1,8 L10,1 19,8 16,18 4,18 Z");
            polygon.Background = Ui.Brush(Ui.Body);
            groupPanel.Children.Add(polygon);
            line();
            add("Move", "V", "M10,1 V19 M1,10 H19 M7,4 L10,1 13,4 M7,16 L10,19 13,16 M4,7 L1,10 4,13 M16,7 L19,10 16,13");
            add("Select", "M", "M2,6 V3 H5 M8,3 H12 M15,3 H18 V6 M18,9 V11 M18,14 V17 H15 M12,17 H8 M5,17 H2 V14 M2,11 V9");
            add("Oval select", "", "M2,8 Q3,4 8,3 M12,3 Q17,4 18,8 M18,12 Q17,16 12,17 M8,17 Q3,16 2,12");
            add("Lasso", "L", "M6,13 C-4,9 6,1 13,3 C22,5 18,14 10,14 C2,15 6,9 9,13 Q12,17 6,19");
            add("Wand", "W", "M2,18 L14,6 16,8 4,20 Z M11,9 L13,11 M7,2 V6 M5,4 H9 M17,1 V4 M15,3 H19 M16,13 V17 M14,15 H18");
            add("Hand", "H", "M6,12 V5 Q7,2 9,5 V10 3 Q11,0 12,3 V10 4 Q14,2 15,5 V11 7 Q18,5 18,8 V14 L15,19 H8 L2,12 Q2,9 6,12");
            line();
            add("Gradient", "D", "M2,4 H18 V16 H2 Z M5,4 V16 M8,4 V16 M11,4 V7 M11,10 V13 M14,7 V9 M14,13 V14");
            add("Shade", "", "M10,2 A8,8 0 1 1 9.99,2 M10,2 V18 M6,4 V16 M3,7 V13");
            add("Spray", "S", "M2,10 H10 V18 H2 Z M4,10 V6 H8 V10 M11,6 H12 M13,3 H14 M16,1 H17 M16,7 H17 M13,10 H14 M17,12 H18");
            add("Stamp", "T", "M2,16 V12 L8,10 V8 C1,-1 19,-1 12,8 V10 L18,12 V16 Z M4,19 H16");
        }

        ScrollViewer optionScroll;
        string optionGroup;
        FrameworkElement ScrollableOptions()
        {
            var row = Ui.Grid("Auto * Auto", "*");
            optionScroll = Ui.Scroll(options, true);
            optionScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
            Action<int> shift = dir => optionScroll.ScrollToHorizontalOffset(optionScroll.HorizontalOffset +
                dir * Math.Max(72, optionScroll.ViewportWidth * .66));
            var left = B("‹", () => shift(-1), "Previous controls");
            var right = B("›", () => shift(1), "More controls");
            left.Visibility = right.Visibility = Visibility.Collapsed;
            Ui.Put(row, left, 0, 0);
            Ui.Put(row, optionScroll, 1, 0);
            Ui.Put(row, right, 2, 0);
            Action arrange = () =>
            {
                bool overflow = optionScroll.ExtentWidth > row.ActualWidth + .5;
                left.Visibility = right.Visibility = overflow ? Visibility.Visible : Visibility.Collapsed;
                left.IsEnabled = optionScroll.HorizontalOffset > .5;
                right.IsEnabled = optionScroll.HorizontalOffset + .5 < optionScroll.ScrollableWidth;
            };
            row.SizeChanged += (s,e) => arrange();
            optionScroll.ScrollChanged += (s,e) => arrange();
            optionScroll.PreviewMouseWheel += (s,e) =>
            {
                if (optionScroll.ScrollableWidth <= 0) return;
                optionScroll.ScrollToHorizontalOffset(optionScroll.HorizontalOffset - e.Delta);
                e.Handled = true;
            };
            return row;
        }

        void Options()
        {
            string key = mode + "/" + Paint.Tool;
            if (optionGroup != key) optionScroll.ScrollToLeftEnd();
            optionGroup = key;
            RefreshPlayEdits();
            options.Children.Clear();
            Action<string, Action, bool> toggle = (name, action, on) => options.Children.Add(B(name, () =>
            {
                action();
                Options();
                View.Refresh();
            }, name, on));
            if (Doc.Map)
            {
                var modes = Ui.Row();
                foreach (string m in new[] { "Draw", "Terrain", "Scene" })
                {
                    var button = B(m, () => Mode(m), "Switch workspace", mode == m);
                    if (m == "Terrain" && !D.Layers.Any(l => l.Role == "Collision"))
                    {
                        button.IsEnabled = false;
                        ToolTipService.SetShowOnDisabled(button, true);
                        button.ToolTip = Doc.Project.ExtraArtwork ? Doc.Project.LayoutWarning : "This room has no collision source.";
                    }
                    modes.Children.Add(button);
                }
                options.Children.Add(Ui.Box(modes, Ui.Dark, 1));
                options.Children.Add(new Border { Width = 1, Margin = new Thickness(7, 5, 7, 5), Background = Ui.Brush(Ui.Line) });
            }
            if (mode == "Scene")
            {
                if(View.Placement=="Catalog" && brushOwner==Doc && brushSchema!=null){BrushOptions();return;}
                if(brushOwner!=null)CancelCatalog();
                options.Children.Add(B("+ Add…",AddCatalog));
                options.Children.Add(B("Logic", Logic, "Edit scene logic"));
                foreach (string kind in new[]
                {
                    "Inspect",
                    "Prop",
                    "Light",
                    "Sound",
                    "Mirror",
                    "Water",
                    "Zone",
                    "Camera"
                }

                )
                    options.Children.Add(B(kind, () =>
                    {
                        View.Placement = kind;
                        Options();
                        SetToolActive();
                    }, "Drag on the room", View.Placement == kind));
                options.Children.Add(B("More…", () => MenuFor("Scene", options)));
                OverlayOptions();
                return;
            }

            options.Children.Add(Ui.Label(Paint.Tool, Ui.Accent, 13, true));
            options.Children.Add(B("−", () =>
            {
                Paint.Size = Math.Max(1, Paint.Size - 1);
                Options();
            }, "Smaller brush   ["));
            options.Children.Add(B(Paint.Size + (D.Layer.Role == "Collision" ? Paint.Size == 1 ? " cell" : " cells" : " px"), () => Number("Brush diameter", Paint.Size, 1, 128, v => Paint.Size = v)));
            options.Children.Add(B("+", () =>
            {
                Paint.Size = Math.Min(128, Paint.Size + 1);
                Options();
            }, "Larger brush   ]"));
            if (Paint.Tool == "Fill" || Paint.Tool == "Wand")
            {
                toggle("Global", () => Paint.Global = !Paint.Global, Paint.Global);
                options.Children.Add(B("Tolerance  " + Paint.Tolerance, () => Number("Tolerance", Paint.Tolerance, 0, 255, v => Paint.Tolerance = v)));
            }
            else if (Paint.Tool == "Rectangle" || Paint.Tool == "Ellipse")
                toggle("Filled", () => View.Filled = !View.Filled, View.Filled);
            else if (Paint.Tool == "Gradient")
                toggle("Dither", () => Paint.Dither = !Paint.Dither, Paint.Dither);
            else
            {
                toggle("Round", () => Paint.Round = !Paint.Round, Paint.Round);
                if (!D.Indexed && mode != "Terrain")
                    toggle("Soft", () => Paint.Soft = !Paint.Soft, Paint.Soft);
                toggle("Pixel perfect", () => Paint.Perfect = !Paint.Perfect, Paint.Perfect);
            }

            if (Doc.Map) OverlayOptions();
            if (mode != "Terrain")
                options.Children.Add(B("Opacity  " + (int)Math.Round(Paint.Opacity * 100 / 255.0) + "%", () => Number("Opacity (%)", (int)Math.Round(Paint.Opacity * 100 / 255.0), 0, 100, v => Paint.Opacity = (v * 255 + 50) / 100)));
            if (mode == "Terrain")
            {
                if (gamePane == null) options.Children.Add(B("Blocks", BlockLibrary));
                options.Children.Add(B("Slope", Slope));
                toggle("Grid", () => View.Grid = !View.Grid, View.Grid);
                return;
            }
            toggle("Mirror X", () => Paint.MirrorX = !Paint.MirrorX, Paint.MirrorX);
            toggle("Y", () => Paint.MirrorY = !Paint.MirrorY, Paint.MirrorY);
            toggle("Grid", () => View.Grid = !View.Grid, View.Grid);
            toggle("Snap", () => View.Snap = !View.Snap, View.Snap);

        }

        void Number(string name, int current, int min, int max, Action<int> change)
        {
            var result = Ui.Ask(this, name, name, current.ToString());
            if (result == null)
                return;
            change(Ui.Int(result[0], min, max));
            Update();
        }

        void RefreshTabs()
        {
            Title = Doc.Caption + "    —    Worldsmith Studio";
            tabs.Children.Clear();
            foreach (var doc in docs)
            {
                bool active = doc == Doc;
                var row = Ui.Row();
                var b = Ui.Button(doc.Caption, () => Try(() => Switch(doc)), doc.Path ?? doc.Title, active ? Ui.Body : Ui.Dark);
                b.Foreground = Ui.Brush(active ? Ui.Text : Ui.Muted);
                b.MaxWidth = 242;
                row.Children.Add(b);
                if (active && doc.Map)
                {
                    int number = doc.Project.Screen;
                    var down = B("‹", () => Run("Previous screen"), "Previous screen    " + Shortcut("Previous screen"));
                    var up = B("›", () => Run("Next screen"), "Next screen    " + Shortcut("Next screen"));
                    down.IsEnabled = number > 1;
                    up.IsEnabled = number < doc.Project.Count;
                    row.Children.Add(down);
                    row.Children.Add(B("Room " + number, () => Run("Go to screen"), "Find a room    " + Shortcut("Go to screen")));
                    row.Children.Add(up);
                }
                row.Children.Add(Ui.Button("×", () => Try(() => CloseTab(doc)), "Close tab", active ? Ui.Body : Ui.Dark));
                var wrapper = Ui.Box(row, active ? Ui.Body : Ui.Dark);
                wrapper.BorderThickness = new Thickness(0, 0, 0, 2);
                wrapper.BorderBrush = Ui.Brush(active ? Ui.Accent : Ui.Dark);
                tabs.Children.Add(wrapper);
            }

            if (docs.Count == 1 && !Doc.Map && Doc.Path == null && Doc.Title == "Untitled" && !Doc.Dirty && Doc.Past.Count == 0 && Doc.Future.Count == 0)
            {
                tabs.Children.Add(B("New drawing", New, "Ctrl+N"));
                tabs.Children.Add(B("New map", CreateMap));
                tabs.Children.Add(B("Recent", Recent, "Ctrl+R"));
            }
            else
                tabs.Children.Add(Ui.Button("+", () => Try(New), "New drawing   Ctrl+N", Ui.Dark));
        }

        public void Update()
        {
            UpdateListener();
            if (pin != null && pin != Doc)
                RefreshPin();
            if (Doc.Map) Doc.Session.RefreshTitle(Doc);
            RefreshTabs();
            gameBar.Visibility = Doc.Map ? Visibility.Visible : Visibility.Collapsed;
            projectButton.Visibility = Doc.Map ? Visibility.Collapsed : Visibility.Visible;
            projectButton.Content = Doc.PackageKind == null ? "Projects" : Doc.PackageKind + " project";
            foreach (var item in mapMenus)
                item.Visibility = gameBar.Visibility;
            ArrangeDesk();
            SetToolActive();
            Options();
            Inspector();
            if (!docked)
                Timeline();
            ProjectPanel();
            View.Refresh();
            status.Text = View.Info();
            UpdateZoom();
            RefreshHint();
        }

        void RefreshHint()
        {
            if (recoveryWarning != null)
            {
                hint.Text = recoveryWarning;
                return;
            }
            hint.Text = Doc.Map ? "Room " + Doc.Project.Screen + " / " + Doc.Project.Count + "   ·   " + (Doc.Project.Provider ? "Source overlay" : "Worldsmith") : (D.Indexed ? "Indexed" : "RGBA") + "    ·    " + D.Count + (D.Count == 1 ? " frame" : " frames");
            if (Doc.Map && Doc.Project.ExtraArtwork && Doc.Project.Screen > Doc.Project.Layout.Screens)
                hint.Text = "Room " + Doc.Project.Screen + " / " + Doc.Project.Count + "   ·   Art only";
        }

        void Change(Action<Drawing> edit)
        {
            if (!Doc.Map)
                Stop();
            Doc.Edit(edit);
            Update();
        }

        void SetColor(int c)
        {
            Paint.Color = c;
            Paint.Swatch = -1;
            var rgb = System.Drawing.Color.FromArgb(c);
            if (rgb.GetSaturation() > 0)
                hue = rgb.GetHue() / 360.0;
            Inspector();
        }
    }
}
