using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        static readonly string[] defaults =
        {
            "121620",
            "303846",
            "485666",
            "7B8996",
            "ACB7BE",
            "D9DFDF",
            "F5F5E9",
            "FFFFFF",
            "442238",
            "793146",
            "B04851",
            "E06459",
            "F28660",
            "FFA865",
            "FFCE7A",
            "FFE7AB",
            "423032",
            "694635",
            "96633C",
            "C99457",
            "737039",
            "A9AA4B",
            "D2D96A",
            "EAF694",
            "153A43",
            "226051",
            "358263",
            "61A974",
            "8CCE88",
            "42AAB1",
            "6FDBCA",
            "A0F2DB",
            "212747",
            "323D72",
            "4559AC",
            "537ED6",
            "679EF4",
            "72C9F0",
            "93E5F8",
            "D7F8FC",
            "392956",
            "643879",
            "984F9C",
            "C86AAE",
            "E78DC5",
            "FFBED3",
            "9F93EC",
            "C9B6FA"
        };
        static readonly string[] blocks =
        {
            "000000 Solid",
            "FF0000 Slope",
            "00FFFF Ice",
            "FFFF00 Snow",
            "FF6A00 Sand",
            "00AAAA Water",
            "808080 Fake",
            "FFFFFF No wind",
            "B6FF00 Quark",
            "FF00FF Empty"
        };
        void Inspector()
        {
            RefreshPlayColor();
            objectState=null;
            side.Children.Clear();
            if (mode == "Scene" && Doc.Map)
            {
                ScenePanel();
                ObjectPanel();
                LayerBrowser(side);
                return;
            }

            if (mode == "Terrain" && Doc.Map)
            {
                Section(side, "COLLISION    /    " + Doc.Project.Step + " px cells");
                var items = new UniformGrid
                {
                    Columns = 2
                };
                side.Children.Add(items);
                foreach (var item in blocks)
                {
                    var row = Ui.Row();
                    string hex = "#" + item.Substring(0, 6);
                    row.Children.Add(new Border { Width = 14, Height = 14, Background = Ui.Brush(hex), BorderBrush = Ui.Brush(Ui.Muted), BorderThickness = new Thickness(1) });
                    row.Children.Add(Ui.Label(item.Substring(7)));
                    var b = B("", () => SetColor(Ui.Rgb(hex)), hex, Ui.Hex(Paint.Color) == hex);
                    b.Content = row;
                    b.HorizontalContentAlignment = HorizontalAlignment.Left;
                    items.Children.Add(b);
                }

                side.Children.Add(B("Mod blocks and custom RGB…", BlockLibrary));
                side.Children.Add(B("Generate surface…", Surface));
                side.Children.Add(B("Ramp or polygon…", Polygon));
                if (Doc.Project.Layout.Pixel)
                    side.Children.Add(B("New MME slope brush…", Slope));
            }
            else
            {
                Section(side, "COLOR");
                var colorPad = Ui.Grid("* 8 18", "112");
                colorPad.Margin = new Thickness(4, 0, 4, 5);
                side.Children.Add(colorPad);
                var value = new Grid
                {
                    Background = Ui.Brush(Ui.Hex(Ui.Hsv(hue, 1, 1)))
                };
                value.Children.Add(new Border { Background = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) });
                value.Children.Add(new Border { Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) });
                Ui.Put(colorPad, value, 0, 0);
                var strip = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(0, 1)
                };
                for (int i = 0; i <= 6; i++)
                    strip.GradientStops.Add(new GradientStop(Ui.Brush(Ui.Hex(Ui.Hsv(i / 6.0, 1, 1))).Color, i / 6.0));
                var spectrum = Ui.Put(colorPad, new Border { Background = strip }, 2, 0);
                Action<FrameworkElement, bool> bind = (element, isHue) =>
                {
                    Action<MouseEventArgs> choose = e =>
                    {
                        var p = e.GetPosition(element);
                        double x = Math.Min(1, Math.Max(0, p.X / element.ActualWidth)), y = Math.Min(1, Math.Max(0, p.Y / element.ActualHeight));
                        if (isHue)
                        {
                            hue = y;
                            value.Background = Ui.Brush(Ui.Hex(Ui.Hsv(hue, 1, 1)));
                        }

                        Paint.Color = isHue ? Ui.Hsv(hue, 1, 1) : Ui.Hsv(hue, x, 1 - y);
                        hint.Text = Ui.Hex(Paint.Color);
                    };
                    element.MouseLeftButtonDown += (s, e) =>
                    {
                        element.CaptureMouse();
                        choose(e);
                    };
                    element.MouseMove += (s, e) =>
                    {
                        if (element.IsMouseCaptured)
                            choose(e);
                    };
                    element.MouseLeftButtonUp += (s, e) =>
                    {
                        element.ReleaseMouseCapture();
                        Inspector();
                    };
                };
                bind(value, false);
                bind(spectrum, true);
            }

            var colorRow = Ui.Grid("32 32 * 32 32", "32");
            side.Children.Add(colorRow);
            var fg = B("", Swap, "Swap colors   X");
            fg.Background = Ui.Brush(Ui.Hex(Paint.Color));
            Ui.Put(colorRow, fg, 0, 0);
            var bg = B("", Swap, "Right mouse button   /   Swap colors");
            bg.Background = Ui.Brush(Ui.Hex(Paint.Secondary));
            Ui.Put(colorRow, bg, 1, 0);
            var hexBox = Ui.Entry(Paint.Color >> 24 == -1 ? Ui.Hex(Paint.Color) : "#" + Paint.Color.ToString("X8"));
            Ui.Put(colorRow, hexBox, 2, 0);
            hexBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    Try(() =>
                    {
                        SetColor(Ui.Rgb(hexBox.Text));
                        View.Focus();
                    });
                }
            };
            Ui.Put(colorRow, B("✓", () => SetColor(Ui.Rgb(hexBox.Text)), "Apply hex color"), 3, 0);
            Ui.Put(colorRow, B("+", () => Change(d =>
            {
                if (d.Palette.Count < (d.Indexed ? 256 : 65536) && !d.Palette.Contains(Paint.Color))
                    d.Palette.Add(Paint.Color);
            }), "Add to palette"), 4, 0);
            if (mode != "Terrain")
            {
                var paletteBar = Ui.Grid("* Auto Auto", "29");
                side.Children.Add(paletteBar);
                Ui.Put(paletteBar, Ui.Label(D.Palette.Count == 0 ? "SWATCHES" : "PALETTE   /   " + D.Palette.Count, Ui.Muted, 11, true), 0, 0);
                Ui.Put(paletteBar, B("Extract", Extract, "Sample colors from this frame"), 1, 0);
                Ui.Put(paletteBar, B("•••", () => MenuFor("Color", paletteBar)), 2, 0);
                var swatches = new UniformGrid
                {
                    Columns = 10
                };
                var panel = Ui.Scroll(swatches);
                panel.MaxHeight = 120;
                side.Children.Add(panel);
                int count = 0;
                foreach (int c in D.Palette.Count == 0 ? defaults.Select(Ui.Rgb) : D.Palette.AsEnumerable())
                {
                    int index = count++;
                    var b = Ui.Button("", () =>
                    {
                        Paint.Color = c;
                        Paint.Swatch = index;
                        Inspector();
                    }, index + "  ·  " + Ui.Hex(c), Ui.Hex(c));
                    b.MinHeight = 18;
                    b.Height = 20;
                    b.Padding = new Thickness(0);
                    if (Paint.Color == c && (!D.Indexed || Paint.Swatch == index))
                        b.BorderBrush = Brushes.White;
                    b.PreviewMouseRightButtonDown += (s, e) =>
                    {
                        Paint.Secondary = c;
                        Inspector();
                        e.Handled = true;
                    };
                    swatches.Children.Add(b);
                }
            }

            if (Doc.Map) LayerBrowser(side);
            else Section(side, "LAYERS");
            var actions = new UniformGrid
            {
                Columns = 6
            };
            if (mode != "Terrain" && (!Doc.Map || !Doc.Project.Provider))
                side.Children.Add(actions);
            actions.Children.Add(B("+", () => AddLayer(false), "New layer"));
            actions.Children.Add(B("⧉", () => AddLayer(true), "Duplicate layer"));
            actions.Children.Add(B("↑", () => Order(1), "Raise"));
            actions.Children.Add(B("↓", () => Order(-1), "Lower"));
            actions.Children.Add(B("•••", LayerSettings, "Layer properties"));
            actions.Children.Add(B("×", RemoveLayer, "Delete layer"));
            if (!Doc.Map)
            {
                var layers = new StackPanel();
                var list = Ui.Scroll(layers);
                list.MaxHeight = 296;
                side.Children.Add(list);
                foreach (var l in D.Layers.AsEnumerable().Reverse())
                {
                    var row = Ui.Grid("29 * 32", "33");
                    bool selected = l == D.Layer;
                    row.Background = Ui.Brush(selected ? Ui.Active : "#202329");
                    layers.Children.Add(row);
                    Ui.Put(row, Ui.Button(Doc.IsVisible(l) ? "●" : "○", () => Try(() => ToggleLayer(l)), "Show in this view", "#00000000"), 0, 0);
                    var label = Ui.Label((l.Group != "" && l.Group != "@surface" ? l.Group + "  /  " : "") + l.Name + (l.Mask != null ? "   ◩" : ""), selected ? Ui.Accent : Ui.Text, 12, selected);
                    var b = Ui.Button(label, () => Try(() => SelectLayer(D.Layers.IndexOf(l))), l.Role + "   " + l.Mode + "   " + l.Opacity * 100 / 255 + "%", "#00000000");
                    b.Padding = new Thickness(0);
                    b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    Ui.Put(row, b, 1, 0);
                    Ui.Put(row, Ui.Button(l.Locked ? "L" : "·", () => Try(() =>
                    {
                        Change(d => d.Layers[D.Layers.IndexOf(l)].Locked = !l.Locked);
                    }), "Lock pixels", "#00000000"), 2, 0);
                }
            }

            if (mode == "Terrain" || Doc.Map && Doc.Project.Provider)
                return;
            var active = Ui.Grid("* 60 40", "32");
            side.Children.Add(active);
            Ui.Put(active, B(D.Layer.Mode, LayerSettings), 0, 0);
            Ui.Put(active, B((int)Math.Round(D.Layer.Opacity * 100 / 255.0) + "%", () =>
            {
                Editable();
                Number("Opacity (%)", (int)Math.Round(D.Layer.Opacity * 100 / 255.0), 0, 100, v => Change(d => d.Layer.Opacity = (v * 255 + 50) / 100));
            }), 1, 0);
            Ui.Put(active, B("α", () =>
            {
                Editable();
                Change(d => d.Layer.AlphaLock = !d.Layer.AlphaLock);
            }, "Lock transparency", D.Layer.AlphaLock), 2, 0);
            if (Doc.Map)
                return;
            Section(side, "PREVIEW");
            side.Children.Add(preview);
        }

        void SelectLayer(int index)
        {
            if (index < 0 || index >= D.Layers.Count)
                return;
            if (Doc.Map)
            {
                string next = D.Layers[index].Role == "Collision" ? "Terrain" : "Draw";
                if (next != mode)
                    Mode(next);
            }

            D.Current = index;
            View.Placement = "";
            Update();
        }

        void Editable()
        {
            if (Doc.Map && Doc.Project.Provider)
                throw new InvalidOperationException("A project generator owns this artwork. Edit its source or save a separate drawing.");
        }

        void ArtOnly()
        {
            Editable();
            if (D.Layer.Role == "Collision")
                throw new InvalidOperationException("Choose an artwork layer first.");
        }

        void Sprite()
        {
            if (Doc.Map)
                throw new InvalidOperationException("Open a sprite or save a drawing copy for this operation.");
        }

        void AddLayer(bool copy)
        {
            ArtOnly();
            if (Doc.Map) Doc.Display.Fold.Remove(D.Layer.Role);
            Change(d =>
            {
                var old = d.Layer;
                int slot = d.Current + 1;
                var layer = d.Add(d.FreshName("Layer " + (d.Layers.Count + 1), old.Role), old.Role);
                if (copy)
                {
                    string key = layer.ViewKey;
                    layer = old.Copy();
                    layer.ViewKey = key;
                    layer.Name = d.FreshName(old.Name + " copy", old.Role);
                    layer.Group = "";
                    layer.Locked = false;
                    layer.Cels = layer.Cels.Select(a => (int[])a.Clone()).ToList();
                }

                d.Layers.RemoveAt(d.Current);
                d.Layers.Insert(slot, layer);
                d.Current = slot;
            });
        }

        void RemoveLayer()
        {
            ArtOnly();
            if (D.Layer.Locked || D.Layers.Count == 1 || Doc.Map && D.Layer.Role != "Reference" && D.Layers.Count(l => l.Role == D.Layer.Role) == 1)
                throw new InvalidOperationException("Keep one layer for each map pass. Unlock the layer before removing it.");
            Change(d =>
            {
                string role = d.Layer.Role;
                d.Layers.RemoveAt(d.Current);
                d.Current = d.Layers.FindLastIndex(Math.Max(0, d.Current - 1), l => l.Role == role);
                if (d.Current < 0) d.Current = d.Layers.FindIndex(l => l.Role == role);
                if (d.Current < 0) d.Current = Math.Max(0, d.Layers.FindLastIndex(l => l.Role != "Collision"));
            });
        }

        void Order(int delta)
        {
            ArtOnly();
            int n = D.Current + delta;
            if (n < 0 || n >= D.Layers.Count || D.Layers[n].Role != D.Layer.Role)
                return;
            Change(d =>
            {
                var l = d.Layer;
                d.Layers.Remove(l);
                d.Layers.Insert(n, l);
                d.Current = n;
            });
        }

        void LayerSettings()
        {
            ArtOnly();
            var l = D.Layer;
            var result = Ui.Ask(this, "Layer properties", "Name", l.Name, "Group", l.Group, "Blend", string.Join("|", new[] { l.Mode, "Normal", "Multiply", "Screen", "Add", "Overlay", "Darken", "Lighten" }.Distinct()), "Opacity (%)", Math.Round(l.Opacity * 100 / 255.0).ToString(), "Lock alpha", l.AlphaLock ? "Yes|No" : "No|Yes", "Export visible", l.Visible ? "Yes|No" : "No|Yes");
            if (result == null)
                return;
            Change(d =>
            {
                d.Layer.Name = result[0];
                d.Layer.Group = result[1];
                d.Layer.Mode = result[2];
                d.Layer.Opacity = (Ui.Int(result[3], 0, 100) * 255 + 50) / 100;
                d.Layer.AlphaLock = result[4] == "Yes";
                d.Layer.Visible = result[5] == "Yes";
            });
        }

        void Merge()
        {
            ArtOnly();
            TrueColor();
            if (D.Current == 0 || D.Layers[D.Current - 1].Role != D.Layer.Role || D.Layer.Locked || D.Layers[D.Current - 1].Locked)
                throw new InvalidOperationException("Choose two unlocked layers in the same pass.");
            Change(d =>
            {
                var a = d.Layer;
                var b = d.Layers[d.Current - 1];
                for (int i = 0; i < d.Count; i++)
                    b.Cels[i] = d.Render(i, l => l == a || l == b);
                b.Mask = null;
                b.Tiles = null;
                b.Styles = Enumerable.Repeat(new CelStyle(), d.Count).ToList();
                b.Visible = true;
                b.Opacity = 255;
                b.Mode = "Normal";
                d.Layers.Remove(a);
                d.Current--;
            });
        }

        void Timeline()
        {
            if (docked)
                return;
            timeline.Children.Clear();
            timeline.Background = Ui.Brush("#202329");
            var bar = Ui.Row();
            Ui.Put(timeline, Ui.Scroll(bar, true), 0, 0);
            if (Doc.Map)
            {
                MapTimeline(bar);
                return;
            }

            if (frame.RowDefinitions[5].Height.Value < 40 && !miniature)
                frame.RowDefinitions[5].Height = new GridLength(164);
            bar.Children.Add(B(miniature ? "▴" : "▾", () =>
            {
                miniature = !miniature;
                frame.RowDefinitions[5].Height = new GridLength(miniature ? 35 : 164);
                Timeline();
            }, "Collapse or expand timeline"));
            if (Doc.SheetSource != null)
                bar.Children.Add(B("Update sheet", UpdateSheet));
            else
                bar.Children.Add(Ui.Label("TIMELINE", Ui.Muted, 11, true));
            bar.Children.Add(B("◀", () => Go(-1), "Previous frame   ,"));
            bar.Children.Add(B(playing ? "Ⅱ" : "▶", Play, "Play or stop   Enter", playing));
            bar.Children.Add(B("▶│", () => Go(1), "Next frame   ."));
            bar.Children.Add(B("+ Frame", () => NewFrame(0)));
            bar.Children.Add(B("Duplicate", () => NewFrame(1)));
            bar.Children.Add(B("Link", () => NewFrame(2), "Create a linked frame"));
            bar.Children.Add(B("Unlink", Unlink, "Detach this cel"));
            bar.Children.Add(B("Cel", CelProperties, "Cel position and opacity"));
            bar.Children.Add(B("−", () => Change(d => d.RemoveFrame()), "Delete frame"));
            bar.Children.Add(B(D.Times[D.Frame] + " ms", FrameInfo));
            bar.Children.Add(B(D.Tags[D.Frame] == "" ? "Tag…" : D.Tags[D.Frame], FrameInfo));
            bar.Children.Add(B("Onion", () =>
            {
                View.Onion = !View.Onion;
                View.Refresh();
                Timeline();
            }, "Previous and next", View.Onion));
            bar.Children.Add(B("Tag loop", () =>
            {
                loopTag = !loopTag;
                Timeline();
            }, "Play only the active tag", loopTag));
            bar.Children.Add(B("Ping-pong", () =>
            {
                pingpong = !pingpong;
                Timeline();
            }, "Reverse at the end", pingpong));
            if (miniature)
                return;
            var sheet = new StackPanel();
            var scroll = new ScrollViewer
            {
                Content = sheet,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            Ui.Put(timeline, scroll, 0, 1);
            int start = Math.Max(0, D.Frame - 40), end = Math.Min(D.Count, start + 100);
            for (int i = D.Layers.Count; i >= 0; i--)
            {
                int index = i;
                var line = Ui.Row();
                sheet.Children.Add(line);
                bool header = i == D.Layers.Count;
                var name = Ui.Label(header ? "FRAME   /   " + (D.Frame + 1) + " of " + D.Count : D.Layers[i].Name, i == D.Current ? Ui.Accent : Ui.Muted, 11);
                name.Width = 160;
                line.Children.Add(name);
                for (int j = start; j < end; j++)
                {
                    int f = j;
                    string label = (j + 1).ToString();
                    if (!header)
                    {
                        var cels = D.Layers[index].Cels;
                        label = cels.IndexOf(cels[j]) < j ? "↔" : cels[j].Any(p => D.Resolve(p) >> 24 != 0) ? "●" : "○";
                    }

                    var b = Ui.Button(label, () =>
                    {
                        Stop();
                        D.Frame = f;
                        if (!header)
                            D.Current = index;
                        Update();
                    }, D.Tags[f] + "   " + D.Times[f] + " ms", f == D.Frame ? (header || index == D.Current ? "#376965" : Ui.Active) : header ? Ui.Dark : "#30343C");
                    if (!header)
                        b.MouseDoubleClick += (s, e) =>
                        {
                            D.Frame = f;
                            D.Current = index;
                            Try(CelProperties);
                            e.Handled = true;
                        };
                    b.Width = 36;
                    b.MinHeight = 21;
                    b.Height = 23;
                    b.Padding = new Thickness(0);
                    line.Children.Add(b);
                }
            }

            scroll.ScrollToHorizontalOffset(Math.Max(0, (D.Frame - start) * 38 - 320));
        }

        void FrameInfo()
        {
            Sprite();
            var v = Ui.Ask(this, "Frame range", "From", (D.Frame + 1).ToString(), "Through", (D.Frame + 1).ToString(), "Time (ms)", D.Times[D.Frame].ToString(), "Tag", D.Tags[D.Frame]);
            if (v == null)
                return;
            int a = Ui.Int(v[0], 1, D.Count) - 1, b = Ui.Int(v[1], a + 1, D.Count) - 1, ms = Ui.Int(v[2], 1, 60000);
            Change(d =>
            {
                for (int f = a; f <= b; f++)
                {
                    d.Tags[f] = v[3];
                    d.Times[f] = ms;
                }
            });
        }

        void NewFrame(int kind)
        {
            Sprite();
            Change(d => d.InsertFrame(kind));
        }

        void Unlink()
        {
            Sprite();
            Change(d => d.Layer.Cels[d.Frame] = (int[])d.Pixels.Clone());
        }

        void Go(int by)
        {
            Sprite();
            Stop();
            D.Frame = (D.Frame + by + D.Count) % D.Count;
            Update();
        }

        void Stop()
        {
            playing = false;
            timer.Stop();
        }

        void Play()
        {
            if (Doc.Map)
            {
                ToggleTime();
                return;
            }

            Sprite();
            if (playing)
                Stop();
            else if (D.Count > 1)
            {
                playing = true;
                backwards = false;
                timer.Interval = TimeSpan.FromMilliseconds(D.Times[D.Frame]);
                timer.Start();
            }

            Timeline();
        }

        void NextFrame()
        {
            if (View.Busy)
            {
                Stop();
                return;
            }

            int first = 0, last = D.Count - 1;
            if (loopTag)
            {
                first = last = D.Frame;
                while (first > 0 && D.Tags[first - 1] == D.Tags[D.Frame])
                    first--;
                while (last < D.Count - 1 && D.Tags[last + 1] == D.Tags[D.Frame])
                    last++;
            }

            if (pingpong && (D.Frame == first || D.Frame == last))
                backwards = D.Frame == last;
            int n = D.Frame + (backwards ? -1 : 1);
            D.Frame = n < first ? last : n > last ? first : n;
            timer.Interval = TimeSpan.FromMilliseconds(D.Times[D.Frame]);
            View.Refresh();
            status.Text = "Frame " + (D.Frame + 1) + "    " + D.Tags[D.Frame];
        }
    }
}
