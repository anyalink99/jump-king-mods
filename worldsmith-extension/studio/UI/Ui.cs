using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WorldsmithExtension.Studio
{
    internal static class Ui
    {
        public const string Body = "#24272D", Dark = "#191B20", Line = "#373B44", Text = "#E3E6EB", Muted = "#A4ADBC", Accent = "#80D8CE", Active = "#254C4D";
        static readonly Dictionary<string, SolidColorBrush> brushes = new Dictionary<string, SolidColorBrush>();
        public static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush b;
            if (!brushes.TryGetValue(hex, out b))
            {
                b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                b.Freeze();
                brushes[hex] = b;
            }

            return b;
        }

        public static string Hex(int c)
        {
            return "#" + (c & 0xffffff).ToString("X6");
        }

        public static int Rgb(string text)
        {
            text = text.Trim().TrimStart('#');
            if (text.Length == 6)
                text = "FF" + text;
            uint n;
            if (text.Length != 8 || !uint.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out n))
                throw new FormatException("Enter #RRGGBB or #AARRGGBB.");
            return unchecked((int)n);
        }

        public static int Int(string s, int min, int max)
        {
            int v;
            if (!int.TryParse(s, out v) || v < min || v > max)
                throw new FormatException("Enter a number between " + min + " and " + max + ".");
            return v;
        }

        public static StackPanel Row()
        {
            return new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
        }

        public static Grid Grid(string cols, string rows)
        {
            var g = new Grid();
            var convert = new GridLengthConverter();
            foreach (var col in cols.Split(' '))
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = (GridLength)convert.ConvertFromInvariantString(col) });
            foreach (var row in rows.Split(' '))
                g.RowDefinitions.Add(new RowDefinition { Height = (GridLength)convert.ConvertFromInvariantString(row) });
            return g;
        }

        public static T Put<T>(Grid g, T item, int col, int row, int span = 1)
            where T : UIElement
        {
            System.Windows.Controls.Grid.SetRow(item, row);
            System.Windows.Controls.Grid.SetColumn(item, col);
            System.Windows.Controls.Grid.SetColumnSpan(item, span);
            g.Children.Add(item);
            return item;
        }

        public static TextBlock Label(string s, string color = Text, int size = 12, bool bold = false)
        {
            return new TextBlock
            {
                Text = s,
                Foreground = Brush(color),
                FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(6, 0, 6, 0)
            };
        }

        public static Border Box(UIElement child, string color = Body, int padding = 0)
        {
            return new Border
            {
                Child = child,
                Background = Brush(color),
                Padding = new Thickness(padding)
            };
        }

        public static readonly Style ScrollStyle = (Style)XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ScrollBar'>
                <Setter Property='Width' Value='8'/><Setter Property='MinWidth' Value='0'/>
                <Setter Property='Template'>
                  <Setter.Value>
                    <ControlTemplate TargetType='ScrollBar'>
                      <Border Background='#202329' Padding='1'>
                        <Track Name='PART_Track' Orientation='{TemplateBinding Orientation}' IsDirectionReversed='True'>
                          <Track.Thumb><Thumb>
                            <Thumb.Template><ControlTemplate TargetType='Thumb'>
                              <Border Background='#505864' CornerRadius='3'/>
                            </ControlTemplate></Thumb.Template>
                          </Thumb></Track.Thumb>
                        </Track>
                      </Border>
                      <ControlTemplate.Triggers>
                        <Trigger Property='Orientation' Value='Horizontal'>
                          <Setter TargetName='PART_Track' Property='IsDirectionReversed' Value='False'/>
                        </Trigger>
                      </ControlTemplate.Triggers>
                    </ControlTemplate>
                  </Setter.Value>
                </Setter>
                <Style.Triggers>
                  <Trigger Property='Orientation' Value='Horizontal'>
                    <Setter Property='Width' Value='Auto'/><Setter Property='MinHeight' Value='0'/><Setter Property='Height' Value='8'/>
                  </Trigger>
                </Style.Triggers>
              </Style>");
        static readonly ControlTemplate buttonTemplate = (ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
                <Border Name='edge' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='3' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'>
                  <ContentPresenter VerticalAlignment='Center' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'/>
                </Border>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='edge' Property='BorderBrush' Value='#8BA4BE'/></Trigger>
                    <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='edge' Property='BorderBrush' Value='#72C9C0'/></Trigger>
                    <Trigger Property='IsPressed' Value='True'><Setter TargetName='edge' Property='Opacity' Value='.6'/></Trigger>
                    <Trigger Property='IsEnabled' Value='False'><Setter TargetName='edge' Property='Opacity' Value='.35'/></Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>");
        public static Button Button(object label, Action action, string hint = "", string bg = "#343841")
        {
            var b = new Button
            {
                Content = label,
                Template = buttonTemplate,
                Background = Brush(bg),
                Foreground = Brush(Text),
                FontSize = 12,
                MinHeight = 25,
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(1),
                BorderThickness = new Thickness(1),
                BorderBrush = Brush("#00000000")
            };
            if (hint != "")
                b.ToolTip = hint;
            b.Click += (s, e) => action();
            return b;
        }

        public static TextBox Entry(string value, int width = 0)
        {
            var t = new TextBox
            {
                Text = value,
                Background = Brush(Dark),
                Foreground = Brush(Text),
                BorderBrush = Brush(Line),
                CaretBrush = Brush(Accent),
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(6, 2, 5, 2),
                Margin = new Thickness(2),
                MinHeight = 25
            };
            if (width > 0)
                t.Width = width;
            t.GotKeyboardFocus += (s, e) => t.SelectAll();
            return t;
        }

        public static ScrollViewer Scroll(UIElement child, bool horizontal = false)
        {
            return new ScrollViewer
            {
                Content = child,
                VerticalScrollBarVisibility = horizontal ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = horizontal ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
                PanningMode = PanningMode.Both
            };
        }

        public static UIElement Icon(string path, string color = Text)
        {
            var box = new Canvas
            {
                Width = 20,
                Height = 20
            };
            box.Children.Add(new Path { Data = Geometry.Parse(path), Stroke = Brush(color), StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            return box;
        }

        public static Window Dialog(Window owner, string title, UIElement child, int w, int h)
        {
            return new Window
            {
                Owner = owner,
                Title = title,
                Content = Box(child, Body, 14),
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
                Background = Brush(Body),
                Foreground = Brush(Text),
                Width = Math.Min(w, SystemParameters.WorkArea.Width),
                Height = Math.Min(h, SystemParameters.WorkArea.Height),
                MinWidth = Math.Min(330, w),
                MinHeight = Math.Min(180, h),
                MaxHeight = SystemParameters.WorkArea.Height,
                FontFamily = new FontFamily("Segoe UI"),
                UseLayoutRounding = true
            };
        }

        public static string[] Ask(Window owner, string title, params string[] pairs)
        {
            var dock = new DockPanel();
            var list = new StackPanel();
            var entries = new List<Control>();
            var buttons = Row();
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.Margin = new Thickness(0, 12, 0, 0);
            DockPanel.SetDock(buttons, Dock.Bottom);
            dock.Children.Add(buttons);
            dock.Children.Add(Scroll(list));
            var dialog = Dialog(owner, title, dock, 440, 121 + 38 * (pairs.Length / 2));
            for (int i = 0; i < pairs.Length; i += 2)
            {
                var row = Grid("145 *", "36");
                list.Children.Add(row);
                Put(row, Label(pairs[i], Muted), 0, 0);
                string[] options = pairs[i + 1].Split('|');
                Control entry = options.Length > 1 ? (Control)new ComboBox
                {
                    ItemsSource = options,
                    SelectedIndex = 0,
                    Margin = new Thickness(2, 4, 2, 4),
                    VerticalContentAlignment = VerticalAlignment.Center
                }

                : Entry(pairs[i + 1]);
                entries.Add(entry);
                Put(row, entry, 1, 0);
            }

            var cancel = Button("Cancel", () => dialog.DialogResult = false);
            cancel.IsCancel = true;
            cancel.Width = 84;
            var ok = Button("OK", () => dialog.DialogResult = true, "", Active);
            ok.IsDefault = true;
            ok.Width = 84;
            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            dialog.Loaded += (s, e) => entries[0].Focus();
            return dialog.ShowDialog() == true ? entries.Select(c => c is TextBox ? ((TextBox)c).Text : ((ComboBox)c).Text).ToArray() : null;
        }

        public static int Hsv(double h, double s, double v)
        {
            int i = (int)(h * 6) % 6;
            double f = h * 6 - Math.Floor(h * 6);
            int a = (int)(255 * v), b = (int)(255 * v * (1 - s)), c = (int)(255 * v * (1 - s * f)), d = (int)(255 * v * (1 - s * (1 - f)));
            int rgb = i == 0 ? a * 65536 + d * 256 + b : i == 1 ? c * 65536 + a * 256 + b : i == 2 ? b * 65536 + a * 256 + d : i == 3 ? b * 65536 + c * 256 + a : i == 4 ? d * 65536 + b * 256 + a : a * 65536 + b * 256 + c;
            return rgb | unchecked((int)0xff000000);
        }
    }
}
