using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.IO;
using System.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        string group;
        void Command(string name, Action action, string shortcut = "")
        {
            if (!menu.ContainsKey(group))
                menu[group] = new List<string>();
            menu[group].Add(name);
            commands[name] = action;
            if (shortcut != "")
                hotkeys[shortcut] = name;
        }

        void Register()
        {
            group = "File";
            Command("Projects…", Home);
            Command("New project…", () => NewContentProject(null));
            Command("New drawing", New, "Ctrl+N");
            Command("New map", CreateMap);
            Command("Open…", Browse, "Ctrl+O");
            Command("Open project folder…", OpenOtherProject);
            Command("Project workspace", ProjectWorkspace);
            Command("Recent…", Recent, "Ctrl+R");
            Command("Save", () => Save(Doc, false), "Ctrl+S");
            Command("Save drawing as…", () => Save(Doc, true), "Ctrl+Shift+S");
            Command("Export PNG", () => Export("png"), "Ctrl+E");
            Command("Export sheet + JSON", () => Export("sheet"));
            Command("Export PNG sequence", () => Export("sequence"));
            Command("Export GIF", () => Export("gif"));
            Command("Export ASE", () => Export("ase"));
            Command("Recover drawings", Recover);
            Command("Build storage", CacheDialog);
            Command("Studio settings", StudioSettings);
            Command("Close tab", () => CloseTab(Doc), "Ctrl+W");
            Command("Exit", Close);
            group = "Edit";
            Command("Undo", () => Undo(false), "Ctrl+Z");
            Command("Redo", () => Undo(true), "Ctrl+Y");
            Command("Cut", () =>
            {
                Copy(false, false);
                DeletePixels();
            }, "Ctrl+X");
            Command("Copy", () => Copy(false, false), "Ctrl+C");
            Command("Copy merged", () => Copy(true, false), "Ctrl+Shift+C");
            Command("Paste", Paste, "Ctrl+V");
            Command("Clear", DeletePixels, "Delete");
            Command("Brush from selection", () => Copy(false, true));
            Command("Link matching tiles", LinkTiles);
            Command("Fill with linked tile", () => PlaceTile(false));
            Command("Make tiles unique", () => PlaceTile(true));
            Command("Release tile links", () =>
            {
                ArtOnly();
                Change(d => d.Layer.Tiles = null);
            });
            Command("Update matching tiles", Tiles);
            Command("Transform stamp", PresetTile);
            Command("Brush presets", Preset);
            Command("Toggle pen pressure", () =>
            {
                View.Pressure = !View.Pressure;
                hint.Text = View.Pressure ? "Pen pressure on" : "Pen pressure off";
            });
            Command("Flip horizontally", () => Transform("Flip X"));
            Command("Flip vertically", () => Transform("Flip Y"));
            Command("Rotate 90°", () => Transform("Rotate"));
            Command("Move frame range", MoveRange);
            Command("Polygon…", Polygon);
            Command("Canvas size", () => Resize(false));
            Command("Scale nearest neighbor", () => Resize(true));
            Command("Crop to selection", () => Crop(false));
            Command("Trim transparency", () => Crop(true));
            group = "Select";
            Command("All", () => Mask(Enumerable.Repeat(true, D.Size).ToArray()), "Ctrl+A");
            Command("Deselect", () => Mask(null), "Ctrl+D");
            Command("Invert selection", () => Mask(Doc.Selection == null ? Enumerable.Repeat(true, D.Size).ToArray() : Doc.Selection.Select(v => !v).ToArray()), "Ctrl+Shift+I");
            Command("Grow", () => Mask(Raster.Grow(D, Doc.Selection, true)));
            Command("Shrink", () => Mask(Raster.Grow(D, Doc.Selection, false)));
            Command("Border", () =>
            {
                var small = Raster.Grow(D, Doc.Selection, false);
                Mask(Doc.Selection.Select((v, i) => v && !small[i]).ToArray());
            });
            Command("Select foreground color", () => Mask(D.Aligned(D.Layer, D.Frame).Select(c => D.Resolve(c) == Paint.Color).ToArray()));
            Command("Select opaque", () => Mask(D.Aligned(D.Layer, D.Frame).Select(c => D.Resolve(c) >> 24 != 0).ToArray()));
            group = "Layer";
            Command("New layer", () => AddLayer(false), "Ctrl+Shift+N");
            Command("Layer properties", LayerSettings);
            Command("Duplicate layer", () => AddLayer(true), "Ctrl+J");
            Command("Merge down", Merge, "Ctrl+M");
            Command("Remove layer", RemoveLayer);
            Command("Import reference", Reference);
            Command("Solo layer", () => VisibilityOverride(l => l == D.Layer));
            Command("Reset view visibility", ResetLayers);
            Command("Show all layers", () => { ResetLayerFilters(); VisibilityOverride(l => true); });
            Command("Toggle group", ToggleGroup);
            Command("Mask from selection", () =>
            {
                ArtOnly();
                if (Doc.Selection != null)
                    Change(d => d.Layer.Mask = (bool[])Doc.Selection.Clone());
            });
            Command("Select mask", () => Mask(D.Layer.Mask == null ? null : (bool[])D.Layer.Mask.Clone()));
            Command("Remove mask", () =>
            {
                ArtOnly();
                Change(d => d.Layer.Mask = null);
            });
            group = "Color";
            Command("Indexed mode", () =>
            {
                Sprite();
                Change(d => d.ColorMode(true));
                SetColor(D.Palette[1]);
            });
            Command("RGBA mode", () =>
            {
                Sprite();
                Change(d => d.ColorMode(false));
            });
            Command("Edit palette entry", PaletteEntry);
            Command("Duplicate palette entry", () => Change(d =>
            {
                if (d.Palette.Count >= (d.Indexed ? 256 : 65536))
                    throw new InvalidOperationException("The palette is full.");
                d.Palette.Add(Paint.Color);
            }));
            Command("Swap colors", Swap, "X");
            Command("Extract palette", Extract);
            Command("Sort by brightness", () =>
            {
                TrueColor();
                Change(d => d.Palette = d.Palette.OrderBy(Luma).ToList());
            });
            Command("Append color ramp", () => Number("Steps", 6, 2, 256, n => Change(d =>
            {
                if (d.Palette.Count + n > (d.Indexed ? 256 : 65536))
                    throw new InvalidOperationException("The palette is full.");
                for (int j = 0; j < n; j++)
                    d.Palette.Add(Raster.Lerp(Paint.Color, Paint.Secondary, (double)j / (n - 1)));
            })));
            Command("Quantize to palette", Quantize);
            Command("Replace primary with secondary", () => ApplyEffect((c, i) => c == Paint.Color ? Paint.Secondary : c));
            Command("Grayscale", () => ApplyEffect((c, i) => (c & unchecked((int)0xff000000)) | Luma(c) * 65793));
            Command("Invert RGB", () => ApplyEffect((c, i) => c ^ 0xffffff));
            Command("Brightness", () => Number("Adjustment", 0, -255, 255, v => ApplyEffect((c, i) => (c & unchecked((int)0xff000000)) | Raster.Channel(((c >> 16) & 255) + v) << 16 | Raster.Channel(((c >> 8) & 255) + v) << 8 | Raster.Channel((c & 255) + v))));
            Command("Outline", Outline);
            Command("Palette from file", PaletteImport);
            group = "Frame";
            Command("Blank frame", () => NewFrame(0));
            Command("Duplicate frame", () => NewFrame(1), "Alt+N");
            Command("Linked frame", () => NewFrame(2));
            Command("Unlink cel", Unlink);
            Command("Cel properties", CelProperties);
            Command("Bake cel positions", () =>
            {
                Sprite();
                Change(d => d.Bake(d.Current));
            });
            Command("Delete frame", () =>
            {
                Sprite();
                Change(d => d.RemoveFrame());
            });
            Command("Duration and tag", FrameInfo);
            Command("Play or stop", Play, "Enter");
            Command("Previous frame", () => Go(-1), "OemComma");
            Command("Next frame", () => Go(1), "OemPeriod");
            Command("Split sheet into frames", Split);
            Command("Add slice and pivot", Slice);
            group = "View";
            Command("Fit canvas", () =>
            {
                View.Fit();
                Update();
            }, "F");
            Command("Toggle panels", Panels, "Tab");
            Command("Toggle grid", () =>
            {
                View.Grid = !View.Grid;
                Update();
            }, "Ctrl+G");
            Command("Pixel grid", () =>
            {
                View.PixelGrid = !View.PixelGrid;
                View.Refresh();
            });
            Command("Grid size", () => Number("Grid spacing", D.Grid, 1, 16384, v => Change(d => d.Grid = v)));
            Command("Tile and wrap strokes", () =>
            {
                View.Repeat = Paint.Tile = !Paint.Tile;
                View.Refresh();
            });
            Command("Object guides", () =>
            {
                View.ShowObjects = !View.ShowObjects;
                View.RefreshLayers();
                UpdateListener();
                Inspector();
            });
            Command("Canvas preferences", CanvasPreferences);
            Command("Keyboard shortcuts", Shortcuts);
            Command("Shortcut profiles", Profiles);
            Command("Next tab", () => CycleTab(1), "Ctrl+Tab");
            Command("Previous tab", () => CycleTab(-1), "Ctrl+Shift+Tab");
            Command("Mirror panels", () =>
            {
                mirrored = !mirrored;
                ArrangePanels();
            });
            Command("Switch sidebar", () =>
            {
                preferRooms = !preferRooms;
                if (hidePanels)
                    Panels();
                ArrangePanels();
                if (Doc.Map && preferRooms)
                    navigator.Focus();
                else
                    View.Focus();
            }, "F4");
            Command("Reset layout", () =>
            {
                mirrored = false;
                navWidth = 184;
                inspectorWidth = 250;
                preferRooms = false;
                if (hidePanels)
                    Panels();
                ArrangePanels();
            });
            Command("Split preview", SplitPreview, "Ctrl+Shift+P");
            Command("Guides", Guides);
            Command("Player guide", Player);
            Command("All object anchors", () =>
            {
                View.Markers = !View.Markers;
                View.InvalidateVisual();
            });
            group = "Map";
            Command("Worldsmith tools", MapTools);
            Command("Jump preview", JumpDock, "J");
            Command("World overview", World, "Ctrl+Shift+W");
            Command("Go to screen", () =>
            {
                RequireMap();
                if (hidePanels)
                    Panels();
                preferRooms = true;
                ArrangePanels();
                filter.Focus();
                filter.SelectAll();
            }, "Ctrl+L");
            Command("Previous screen", () =>
            {
                RequireMap();
                Screen(Doc.Project.Screen - 1);
            }, "Alt+Down");
            Command("Next screen", () =>
            {
                RequireMap();
                Screen(Doc.Project.Screen + 1);
            }, "Alt+Up");
            Command("Bookmark", Favorite, "Ctrl+Shift+D");
            Command("Back", () => Back(-1), "Alt+Left");
            Command("Forward", () => Back(1), "Alt+Right");
            Command("Review changes", Changes);
            Command("Seam above", () =>
            {
                RequireMap();
                View.Seam(Doc.Project.Screen + 1);
            }, "Ctrl+Up");
            Command("Seam below", () =>
            {
                RequireMap();
                View.Seam(Doc.Project.Screen - 1);
            }, "Ctrl+Down");
            Command("Compare horizontally", () => Compare(0, false));
            Command("Compare vertically", () => Compare(0, true));
            Command("Audio", AudioPane);
            Command("Project modules", Modules);
            Command("Block library", BlockLibrary);
            Command("Switch Blocks", SwitchEditor);
            Command("Map mods", MapMods);
            Command("Ending sequences", EndingSequences);
            Command("Switch visuals", SwitchVisuals);
            Command("MME slope brush", Slope);
            Command("Surface recipe", Surface);
            Command("Mapping XML", () => Xml(MapProject.Scene));
            Command("Native objects", Native);
            Command("Make native prop", MakeProp);
            Command("Make scrolling image", MakeScrolling);
            Command("Update native sheet", UpdateSheet);
            Command("Transitions", () => Structure(false));
            Command("Moving platforms", () => Structure(true));
            Command("Map settings", MapSettings);
            Command("Areas", AreaNames);
            commands["Area names"]=AreaNames;
            Command("Rename area…", () => { RequireMap(); RenameArea(Doc.Project.Screen); }, "F2");
            Command("Text & languages", TextLanguages);
            Command("Credits", CreditsPanel);
            Command("Endings", () => StartAndBabe(1));
            Command("Weather", WeatherPanel);
            Command("Earthquakes", EarthquakesPanel);
            Command("Background sounds", BackgroundSounds);
            Command("Music events", MusicEvents);
            Command("Screen count and resolution…", MapLayoutTools);
            Command("Project files", ProjectFiles);
            Command("Build to folder", BuildMap);
            Command("Test in game", PlaySpawn);
            Command("Build / Workshop", Workshop);
            Command("Tileset manager", () => TilesetManager());
            Command("Test tileset", () => TilesetManager(null, true));
            Command("Babe and start data", StartAndBabe);
            Command("Hitboxes and snow spans", HitboxTools);
            Command("NPCs", () => CharacterTools("NPCs"));
            Command("Merchants", () => CharacterTools("Merchants"));
            Command("Dialogue", () => CharacterTools("Dialogue"));
            RegisterMapTools();
            Command("Source platforms", () => ProviderTool("geometry"));
            Command("Project metadata", () => ProviderTool("metadata"));
            Command("Art provider", () => ProviderTool("art"));
            Command("Check source project", () => Forge("doctor"));
            Command("Regenerate map", () => Forge("build"));
            group = "Scene";
            foreach (string k in new[]
            {
                "Inspect",
                "Prop",
                "Light",
                "Sound",
                "Mirror",
                "Water",
                "Puddle",
                "Zone",
                "Sensor",
                "Darkness",
                "Camera"
            }

            )
                Command(k, () =>
                {
                    Mode("Scene");
                    View.Placement = k;
                    Options();
                    SetToolActive();
                });
            Command("Scene logic", Logic);
            Command("Add…", AddCatalog);
            Command("Repeat in rooms…", RepeatRooms);
            commands["Shared lamps"]=AddCatalog;
            commands["Place recipe"]=AddCatalog;
            commands["Native controller"]=Native;
            commands["MME advanced editor"]=()=>Xml(MapProject.Scene);
            group = "Play";
            menu[group] = new List<string> { "Jump preview" };
            Command("Play from spawn", PlaySpawn, "F5");
            Command("Play from here", PlayHere, "Ctrl+F5");
            Command("Restart checkpoint", RestartCheckpoint, "Shift+F5");
            Command("Stop test", StopTest, "Ctrl+Shift+F5");
            Command("Game view", ToggleGameView, "F6");
            Command("Control game", TakeGameInput, "F7");
            Command("Release game input", () => { ReleaseGameInput(); View.Focus(); }, "Shift+F7");
            Command("Restart from spawn", RestartSpawn);
            Command("Apply artwork and collision", () => LiveLink.Apply(Doc));
            Command("Session details", SessionDetails);
            Command("Prepare test copy", PrepareTest);
            Command("Build storage", CacheDialog);
            Command("Check map", VerifyMap);
            Command("Build log", ShowBuildLog);
            Command("Preview diagnostics", PreviewDiagnostics);
            group = "Workshop";
            Command("My Workshop items…", WorkshopLibrary);
            Command("Workshop levels", () => WorkshopLibrary("Level"));
            Command("Workshop skins", () => WorkshopLibrary("Skin"));
            Command("Workshop sets", () => WorkshopLibrary("Set"));
            Command("Workshop mods", () => WorkshopLibrary("Mod"));
            Command("Build / Workshop", Workshop);
            group = "Help";
            Command("Studio guide", () => Help("studio"));
            Command("Rooms and animation", () => Help("studio-canvas"));
            Command("Editing objects", () => Help("studio-objects"));
            Command("Surface recipes", () => Help("studio-surface"));
            Command("Play and build", () => Help("studio-play"));
            Command("Live editing", () => Help("studio-live"));
            Command("Jump guide", () => Help("studio-jump"));
            Command("File exchange", () => Help("studio-exchange"));
            Command("Check for updates…", StudioUpdates);
            Command("Find command", Search, "Ctrl+K");
            foreach (var pair in hotkeys)
                originalKeys.Add(pair.Key, pair.Value);
            try
            {
                if (File.Exists(KeysPath))
                    ReadKeys(KeysPath);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (FormatException)
            {
            }
        }

        void Panels()
        {
            HideInspector();
            hidePanels = !hidePanels;
            if (gamePane == null)
            {
                miniature = hidePanels;
                if (!docked) frame.RowDefinitions[5].Height = new GridLength(hidePanels ? 35 : 164);
            }
            else showEditor = true;
            ArrangeDesk();
            Update();
        }

        void MenuFor(string name, FrameworkElement button)
        {
            var popup = new ContextMenu
            {
                PlacementTarget = button,
                Placement = PlacementMode.Bottom,
                MinWidth = 208
            };
            if (name == null)
            {
                foreach (string key in menu.Keys)
                {
                    if (!Doc.Map && (key == "Play" || key == "Scene"))
                        continue;
                    var section = new MenuItem
                    {
                        Header = key
                    };
                    AddCommands(section, key);
                    popup.Items.Add(section);
                }
            }
            else
                AddCommands(popup, name);
            popup.IsOpen = true;
        }

        void AddCommands(ItemsControl parent, string name)
        {
            if (name == "Map")
            {
                string[] groups = {
                    "Worldsmith tools|Map settings|Areas|Text & languages|Map mods|World overview|Go to screen",
                    "Navigate|Previous screen|Next screen|Bookmark|Back|Forward|Seam above|Seam below|Compare horizontally|Compare vertically",
                    "Terrain|Block library|Switch Blocks|Switch visuals|MME slope brush|Surface recipe|Hitboxes and snow spans|Tileset manager|Test tileset",
                    "Objects|Native objects|Make native prop|Make scrolling image|Update native sheet|Transitions|Moving platforms|NPCs|Merchants",
                    "Text and story|Rename area…|Dialogue|Credits|Endings|Ending sequences|Babe and start data",
                    "Atmosphere|Weather|Earthquakes|Audio|Background sounds|Music events",
                    "Project|Project files|Screen count and resolution…|Project modules|Mapping XML|Review changes",
                    "Source project|Source platforms|Project metadata|Art provider|Check source project|Regenerate map",
                    "Build to folder|Build / Workshop"
                };
                var remaining = new HashSet<string>(menu[name]);
                remaining.Remove("Jump preview");
                remaining.Remove("Test in game");
                for (int i = 0; i < groups.Length; i++)
                {
                    if (i == 1 || i == groups.Length - 1) parent.Items.Add(new Separator());
                    var keys = groups[i].Split('|');
                    if (i == 0 || i == groups.Length - 1) AddItems(parent, keys.Where(remaining.Remove));
                    else
                    {
                        var section = new MenuItem { Header = keys[0] };
                        AddItems(section, keys.Skip(1).Where(remaining.Remove));
                        if (section.HasItems && (i != 7 || Doc.Map && Doc.Project.Provider)) parent.Items.Add(section);
                    }
                }
                AddItems(parent, menu[name].Where(remaining.Contains));
                return;
            }
            AddItems(parent, menu[name]);
        }

        void AddItems(ItemsControl parent, IEnumerable<string> names)
        {
            foreach (string cmd in names)
            {
                var item = new MenuItem
                {
                    Header = cmd,
                    InputGestureText = hotkeys.FirstOrDefault(k => k.Value == cmd).Key ?? "",
                    Padding = new Thickness(5, 4, 8, 4)
                };
                item.Click += (s, e) => Try(() => Run(cmd));
                parent.Items.Add(item);
            }
        }

        public void Run(string name)
        {
            if (!View.Busy)
                commands[name]();
        }

        void Search()
        {
            FindAnything();
        }

        string Pick(string title, IEnumerable<string> options)
        {
            var dock = new DockPanel();
            var box = Ui.Entry("");
            DockPanel.SetDock(box, System.Windows.Controls.Dock.Top);
            dock.Children.Add(box);
            var results = new ListBox
            {
                Background = Ui.Brush(Ui.Dark),
                Foreground = Ui.Brush(Ui.Text),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(2, 8, 2, 0),
                FontSize = 14
            };
            dock.Children.Add(results);
            var dialog = Ui.Dialog(this, title, dock, 505, 456);
            Action filter = () =>
            {
                results.ItemsSource = options.Where(k => box.Text.Split(' ').All(t => k.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
                results.SelectedIndex = 0;
            };
            filter();
            box.TextChanged += (s, e) => filter();
            dialog.Loaded += (s, e) => box.Focus();
            results.MouseDoubleClick += (s, e) => dialog.DialogResult = results.SelectedItem != null;
            dialog.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                    dialog.DialogResult = false;
                if (e.Key == Key.Enter)
                    dialog.DialogResult = results.SelectedItem != null;
                if (e.Key == Key.Down || e.Key == Key.Up)
                {
                    results.SelectedIndex = Math.Max(0, Math.Min(results.Items.Count - 1, results.SelectedIndex + (e.Key == Key.Down ? 1 : -1)));
                    if (results.SelectedItem != null)
                        results.ScrollIntoView(results.SelectedItem);
                    e.Handled = true;
                }
            };
            return dialog.ShowDialog() == true ? (string)results.SelectedItem : null;
        }

        void Shortcuts()
        {
            var command = Pick("Assign shortcut", commands.Keys);
            if (command == null)
                return;
            var input = Ui.Ask(this, "Keyboard shortcut", "Example  Ctrl+J", hotkeys.FirstOrDefault(k => k.Value == command).Key ?? "");
            if (input == null)
                return;
            string combo = string.IsNullOrWhiteSpace(input[0]) ? "" : CanonicalKey(input[0]);
            string current;
            if (combo.Length > 0 && hotkeys.TryGetValue(combo, out current) && current != command && MessageBox.Show(this, "Replace the shortcut for " + current + "?", command, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;
            foreach (string k in hotkeys.Where(p => p.Value == command).Select(p => p.Key).ToList())
                hotkeys.Remove(k);
            if (combo.Length > 0)
                hotkeys[combo] = command;
            SaveKeys(KeysPath);
        }

        void KeyDownStudio(object sender, KeyEventArgs e)
        {
            if (inputActive) { RouteInput(e, true); return; }
            if (CanvasModifier(e, true)) return;
            if (Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is Slider || Keyboard.FocusedElement is ComboBox)
            {
                if (e.Key == Key.Escape && Keyboard.FocusedElement != filter && !(Keyboard.FocusedElement is ComboBox))
                {
                    View.Focus();
                    e.Handled = true;
                }

                return;
            }

            if (Keyboard.FocusedElement is ListBoxItem || Keyboard.FocusedElement == navigator)
            {
                if (e.Key == Key.Enter && navigator.IsKeyboardFocusWithin)
                {
                    View.Focus();
                    e.Handled = true;
                    return;
                }

                if (Keyboard.Modifiers == ModifierKeys.None && e.Key != Key.F4 && e.Key != Key.Escape)
                    return;
            }

            if (!docked && Keyboard.Modifiers == ModifierKeys.None && View.HandleObjectFocus(e.Key))
            {
                e.Handled = true;
                return;
            }

            if (Doc.Map && e.Key == Key.OemTilde)
            {
                View.Reveal = true;
                View.Refresh();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Escape)
            {
                View.Cancel();
                if (View.Placement=="Catalog") CancelCatalog();
                Stop();
                View.Focus();
                Update();
                e.Handled = true;
                return;
            }

            if (View.Busy || Keyboard.FocusedElement is TextBox)
                return;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var mods = Keyboard.Modifiers;
            string combo = (mods.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (mods.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") + (mods.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + key;
            string name;
            if (hotkeys.TryGetValue(combo, out name))
            {
                Try(() => Run(name));
                e.Handled = true;
                return;
            }

            if (mods != ModifierKeys.None)
                return;
            foreach (var pair in toolKeys)
                if (key == pair.Value)
                {
                    Tool(pair.Key);
                    e.Handled = true;
                    return;
                }

            if (key == Key.OemOpenBrackets || key == Key.OemCloseBrackets)
            {
                Paint.Size = Math.Max(1, Math.Min(128, Paint.Size + (key == Key.OemOpenBrackets ? -1 : 1)));
                Options();
                e.Handled = true;
            }

            if (key == Key.Left || key == Key.Up || key == Key.Down || key == Key.Right)
            {
                int x = key == Key.Left ? -1 : key == Key.Right ? 1 : 0, y = key == Key.Up ? -1 : key == Key.Down ? 1 : 0;
                Try(() =>
                {
                    if (!Doc.Map || !View.Nudge(x, y))
                        Transform("Move", x, y);
                });
                e.Handled = true;
            }
        }

        void Undo(bool redo)
        {
            Stop();
            Doc.Undo(redo);
            if (Doc.Map && Doc.Session.LastEdit > 0)
                Screen(Doc.Session.LastEdit);
            if (mode == "Terrain" && D.Layer.Role != "Collision")
                mode = "Draw";
            Update();
        }

        void Swap()
        {
            int c = Paint.Color;
            Paint.Color = Paint.Secondary;
            Paint.Secondary = c;
            SetColor(Paint.Color);
        }

        void Mask(bool[] mask)
        {
            if (D.Layer.Role == "Collision")
                Viewport.Align(mask, Doc.Project.Step);
            Doc.Selection = mask;
            View.InvalidateVisual();
        }

        void Transform(string name, int dx = 0, int dy = 0)
        {
            Editable();
            if (D.Layer.Role == "Collision")
            {
                int step = Doc.Project.Step;
                dx *= step;
                dy *= step;
                Viewport.Align(Doc.Selection, step);
            }

            bool[] moved = null;
            Change(d => moved = Raster.Transform(d, Doc.Selection, dx, dy, name));
            Mask(moved);
        }

        void MoveRange()
        {
            Sprite();
            var v = Ui.Ask(this, "Move cels", "First frame", "1", "Last frame", D.Count.ToString(), "X", "1", "Y", "0");
            if (v == null)
                return;
            int first = Ui.Int(v[0], 1, D.Count) - 1, last = Ui.Int(v[1], first + 1, D.Count) - 1, dx = Ui.Int(v[2], -D.W, D.W), dy = Ui.Int(v[3], -D.H, D.H);
            Change(d =>
            {
                var links = new HashSet<int[]>();
                int current = d.Frame;
                for (d.Frame = first; d.Frame <= last; d.Frame++)
                    if (!links.Contains(d.Pixels))
                    {
                        Raster.Transform(d, Doc.Selection, dx, dy, "Move");
                        links.Add(d.Pixels);
                    }

                d.Frame = current;
            });
            Mask(null);
        }

        void ApplyEffect(Func<int, int, int> apply, bool all = false)
        {
            ArtOnly();
            Change(d =>
            {
                var src = d.Pixels;
                var p = d.Write();
                for (int i = 0; i < d.Size; i++)
                    if (all || Doc.Selection == null || Doc.Selection[i])
                    {
                        int local = d.LocalIndex(i);
                        if (local < 0)
                            continue;
                        int c = apply(d.Resolve(src[local]), i);
                        p[local] = d.Indexed ? d.Closest(c) : c;
                    }
            });
        }

        void DeletePixels()
        {
            if (D.Layer.Role == "Collision")
            {
                Editable();
                Viewport.Align(Doc.Selection, Doc.Project.Step);
                Change(d =>
                {
                    var p = d.Write();
                    for (int i = 0; i < d.Size; i++)
                        if (Doc.Selection == null || Doc.Selection[i])
                            p[i] = unchecked((int)0xffff00ff);
                });
                return;
            }

            ApplyEffect((c, i) => 0);
        }

        void Copy(bool merged, bool stamp)
        {
            var r = Raster.Bounds(D, Doc.Selection);
            var source = merged ? D.Art(D.Frame) : D.Aligned(D.Layer, D.Frame);
            var pixels = new int[r.Width * r.Height];
            for (int y = 0; y < r.Height; y++)
                for (int x = 0; x < r.Width; x++)
                {
                    int i = (y + r.Y) * D.W + x + r.X;
                    if (Doc.Selection == null || Doc.Selection[i])
                        pixels[y * r.Width + x] = merged ? source[i] : D.Resolve(source[i]);
                }

            if (stamp)
            {
                Paint.Stamp = pixels;
                Paint.StampW = r.Width;
                Paint.StampH = r.Height;
                Tool("Stamp");
                return;
            }

            var data = new DataObject();
            data.SetImage(Storage.Bitmap(r.Width, r.Height, pixels));
            data.SetData("PNG", new MemoryStream(Storage.Png(r.Width, r.Height, pixels)));
            Clipboard.SetDataObject(data, true);
        }

        void Paste()
        {
            Editable();
            var stream = Clipboard.GetData("PNG") as MemoryStream;
            var bitmap = stream == null ? Clipboard.GetImage() : BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            if (bitmap == null)
                throw new InvalidOperationException("Copy an image first.");
            if (D.Layer.Role == "Collision")
            {
                var p = Storage.Pixels(bitmap);
                int step = Doc.Project.Step, w = bitmap.PixelWidth, h = bitmap.PixelHeight;
                var origin = Raster.Bounds(D, Doc.Selection);
                if (w % step != 0 || h % step != 0)
                    throw new InvalidDataException("A terrain paste must fit whole cells.");
                Change(d =>
                {
                    var dest = d.Write();
                    for (int i = 0; i < p.Length; i++)
                    {
                        int u = i % w, v = i / w, x = u + origin.X, y = v + origin.Y;
                        if (x >= 480 || y >= 360)
                            continue;
                        if (p[i] != p[(v / step * step) * w + u / step * step] || ((uint)p[i] >> 24) % 255 != 0)
                            throw new InvalidDataException("Each cell must have one exact color or full transparency.");
                        if (p[i] >> 24 != 0)
                            dest[y * 480 + x] = p[i];
                    }
                });
                return;
            }

            PastePixels(Storage.Pixels(bitmap), bitmap.PixelWidth, bitmap.PixelHeight, false);
        }

        void PastePixels(int[] pixels, int w, int h, bool reference)
        {
            var r = Raster.Bounds(D, Doc.Selection);
            if (D.Indexed)
                pixels = pixels.Select(D.Closest).ToArray();
            Change(d =>
            {
                int n = d.Current + 1;
                var l = d.Add(reference ? "Reference" : "Pasted", reference ? "Reference" : d.Layer.Role);
                d.Layers.Remove(l);
                d.Layers.Insert(n, l);
                d.Current = n;
                for (int y = 0; y < Math.Min(h, d.H - r.Y); y++)
                    Array.Copy(pixels, y * w, d.Pixels, (r.Y + y) * d.W + r.X, Math.Min(w, d.W - r.X));
                if (reference)
                {
                    l.Opacity = 130;
                    l.Locked = true;
                }
            });
            Mask(null);
            Tool("Move");
        }

        void Tiles()
        {
            ArtOnly();
            if (Paint.Stamp == null)
                throw new InvalidOperationException("Capture the original tile with Brush from selection, edit it and select the new tile.");
            var r = Raster.Bounds(D, Doc.Selection);
            int w = r.Width, h = r.Height;
            if (w != Paint.StampW || h != Paint.StampH)
                throw new InvalidOperationException("Select a tile with the original size.");
            Change(d =>
            {
                var old = d.Pixels;
                var p = d.Write();
                for (int y = 0; y + h <= d.H; y += h)
                    for (int x = 0; x + w <= d.W; x += w)
                    {
                        bool same = true;
                        for (int i = 0; i < w * h && same; i++)
                            same = d.Resolve(old[(y + i / w) * d.W + x + i % w]) == Paint.Stamp[i];
                        if (same)
                            for (int j = 0; j < h; j++)
                                Array.Copy(old, (r.Y + j) * d.W + r.X, p, (y + j) * d.W + x, w);
                    }
            });
        }

        void Resize(bool scale)
        {
            Sprite();
            var v = Ui.Ask(this, scale ? "Scale sprite" : "Canvas size", "Width", D.W.ToString(), "Height", D.H.ToString(), "Anchor", "Center|Top left");
            if (v == null)
                return;
            Change(d => d.Resize(Ui.Int(v[0], 1, 16384), Ui.Int(v[1], 1, 16384), scale, v[2] == "Center"));
            Mask(null);
            View.Fit();
        }

        void Crop(bool trim)
        {
            Sprite();
            D.RequireFreeGrid();
            bool[] mask = Doc.Selection;
            if (trim)
            {
                mask = new bool[D.Size];
                foreach (var layer in D.Layers)
                    for (int f = 0; f < D.Count; f++)
                    {
                        var display = D.Display(layer, f);
                        for (int i = 0; i < display.Length; i++)
                            mask[i] |= display[i] >> 24 != 0;
                    }
            }

            var r = Raster.Bounds(D, mask);
            Change(d =>
            {
                for (int index = 0; index < d.Layers.Count; index++)
                    d.Bake(index);
                var links = new Dictionary<int[], int[]>();
                foreach (var l in d.Layers)
                    for (int f = 0; f < d.Count; f++)
                    {
                        var old = l.Cels[f];
                        int[] cropped;
                        if (!links.TryGetValue(old, out cropped))
                        {
                            cropped = new int[r.Width * r.Height];
                            for (int y = 0; y < r.Height; y++)
                                Array.Copy(old, (r.Y + y) * d.W + r.X, cropped, y * r.Width, r.Width);
                            links.Add(old, cropped);
                        }

                        l.Cels[f] = cropped;
                    }

                foreach (var layer in d.Layers)
                    if (layer.Mask != null)
                    {
                        var maskCrop = new bool[r.Width * r.Height];
                        for (int y = 0; y < r.Height; y++)
                            Array.Copy(layer.Mask, (r.Y + y) * d.W + r.X, maskCrop, y * r.Width, r.Width);
                        layer.Mask = maskCrop;
                    }

                d.W = r.Width;
                d.H = r.Height;
            });
            Mask(null);
            View.Fit();
        }

        void ToggleGroup()
        {
            if (D.Layer.Group == "")
                throw new InvalidOperationException("Set a group in Layer properties.");
            bool show = !Doc.IsVisible(D.Layer);
            var active = new HashSet<Plane>(D.Layers.Where(l => Doc.IsVisible(l)));
            VisibilityOverride(l => l.Group == D.Layer.Group ? show : active.Contains(l));
        }

        static int Luma(int c)
        {
            return (((c >> 16) & 255) * 299 + ((c >> 8) & 255) * 587 + (c & 255) * 114) / 1000;
        }

        void TrueColor()
        {
            if (D.Indexed)
                throw new InvalidOperationException("Switch to RGBA mode first to preserve palette indices.");
        }

        void PaletteEntry()
        {
            int index = Paint.Swatch;
            if (index < 0 || index >= D.Palette.Count || D.Palette[index] != Paint.Color)
                index = D.Palette.IndexOf(Paint.Color);
            if (index < 0 || D.Indexed && index == 0)
                throw new InvalidOperationException("Select an editable swatch. Index zero is transparent in indexed mode.");
            var v = Ui.Ask(this, "Palette index " + index, "Color", "#" + D.Palette[index].ToString("X8"));
            if (v == null)
                return;
            int color = Ui.Rgb(v[0]);
            Change(d => d.Palette[index] = color);
            SetColor(color);
            Paint.Swatch = index;
        }

        void Extract()
        {
            TrueColor();
            Change(d => d.Palette = d.Art(d.Frame).Where(c => c >> 24 != 0).Distinct().Take(256).ToList());
        }

        void Quantize()
        {
            if (D.Palette.Count == 0)
                throw new InvalidOperationException("Extract or add palette colors first.");
            var cache = new Dictionary<int, int>();
            ApplyEffect((c, i) =>
            {
                if (c >> 24 == 0)
                    return 0;
                int result;
                if (cache.TryGetValue(c, out result))
                    return result;
                int best = int.MaxValue;
                foreach (int p in D.Palette)
                {
                    int dist = 0;
                    for (int n = 0; n < 24; n += 8)
                    {
                        int diff = ((c >> n) & 255) - ((p >> n) & 255);
                        dist += diff * diff;
                    }

                    if (dist < best)
                    {
                        best = dist;
                        result = (c & unchecked((int)0xff000000)) | (p & 0xffffff);
                    }
                }

                return cache[c] = result;
            });
        }

        void Outline()
        {
            var mask = D.Aligned(D.Layer, D.Frame).Select(c => D.Resolve(c) >> 24 != 0).ToArray();
            var outer = Raster.Grow(D, mask, true);
            ApplyEffect((c, i) => outer[i] && !mask[i] ? Paint.Color : c);
        }
    }
}
