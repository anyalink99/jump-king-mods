using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        private Button SurfaceChoice(IEnumerable<string> names, string selected, Action<string> choose)
        {
            Button button = null;
            button = B(selected, () =>
            {
                var menu = new ContextMenu();
                foreach (string value in names)
                {
                    var item = new MenuItem
                    {
                        Header = value,
                        IsChecked = value == (string)button.Content
                    };
                    item.Click += (s, e) => Try(() =>
                    {
                        button.Content = value;
                        choose(value);
                    });
                    menu.Items.Add(item);
                }

                menu.PlacementTarget = button;
                menu.IsOpen = true;
            });
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            return button;
        }

        private void SurfaceDock(Document owner)
        {
            var rules = SurfaceRecipe.Read(owner.Data);
            int[] materials = SurfaceRecipe.Cells(owner.Data).Where(p => !TerrainInk.Empty(p)).Select(p => p & 0xffffff).Concat(rules.Keys).Where(c => c >= 0).Distinct().OrderBy(c => c).Take(512).ToArray();
            var labels = new Dictionary<string, int>
            {
                {
                    "All blocks",
                    -1
                }
            };
            foreach (int c in materials)
                labels[Ui.Hex(c) + "  " + TerrainInk.Describe(c | unchecked((int)0xff000000))] = c;
            int material = rules.ContainsKey(-1) || materials.Length == 0 ? -1 : materials[0];
            string scope = "Seams", modeName = "After";
            int index = 0;
            var grid = Ui.Grid("* 164 170", "*");
            var picture = new Image
            {
                Stretch = Stretch.Uniform,
                Margin = new Thickness(4)
            };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.NearestNeighbor);
            Ui.Put(grid, Ui.Box(picture, Ui.Dark), 0, 0);
            var setup = new StackPanel();
            var options = new StackPanel();
            Ui.Put(grid, Ui.Scroll(setup), 1, 0);
            Ui.Put(grid, Ui.Scroll(options), 2, 0);
            SurfacePreview preview = null;
            var caption = Ui.Label("", Ui.Muted);
            caption.TextWrapping = TextWrapping.Wrap;
            TextBox seed = Ui.Entry(""), primary = Ui.Entry(""), shadow = Ui.Entry(""), edge = Ui.Entry("");
            var inputs = new[]
            {
                seed,
                primary,
                shadow,
                edge
            };
            var timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(140)
            };
            var apply = B("Apply", () =>
            {
                if (owner != Doc || preview == null)
                    throw new InvalidOperationException("Refresh the surface preview first.");
                preview.Apply();
                mode = "Draw";
                View.Placement = "";
                SetOverlay("Off");
                CloseDock();
                Update();
            }, "Apply the preview in one undo step", true);
            Action show = () =>
            {
                if (preview == null)
                    return;
                index = Math.Max(0, Math.Min(index, preview.Rooms.Count - 1));
                var room = preview.Rooms[index];
                int[] pixels = modeName == "Changes" ? room.Changes() : (modeName == "Before" ? room.Before : room.After).Art(0);
                picture.Source = Storage.Bitmap(480, 360, pixels);
                caption.Text = "Room " + room.Owner.Project.Screen + "  ·  " + room.Count.ToString("N0") + " px";
                apply.Content = preview.Rooms.Count == 1 ? "Apply" : "Apply to " + preview.Rooms.Count;
                apply.IsEnabled = preview.Rooms.Any(r => !r.Before.Same(r.After));
            };
            Action queue = () =>
            {
                timer.Stop();
                preview = null;
                apply.IsEnabled = false;
                timer.Start();
            };
            var pattern = SurfaceChoice(SurfaceRecipe.Patterns, "Brick", name => queue());
            Action refresh = () =>
            {
                timer.Stop();
                try
                {
                    if (owner != Doc)
                        throw new InvalidOperationException("Reopen in this room.");
                    var rule = new SurfaceRecipe
                    {
                        Pattern = (string)pattern.Content,
                        Color = material,
                        Seed = int.Parse(seed.Text),
                        Base = Ui.Rgb(primary.Text),
                        Shadow = Ui.Rgb(shadow.Text),
                        Edge = Ui.Rgb(edge.Text)
                    };
                    foreach (var color in inputs.Skip(1))
                    {
                        if (Ui.Rgb(color.Text) >> 24 != -1)
                            throw new FormatException("Use opaque colors.");
                        color.BorderBrush = Ui.Brush(Ui.Hex(Ui.Rgb(color.Text)));
                    }

                    preview = new SurfacePreview(owner, rule, scope);
                    show();
                }
                catch (Exception error)
                {
                    preview = null;
                    caption.Text = error.GetBaseException().Message;
                    picture.Source = null;
                    apply.IsEnabled = false;
                }
            };
            timer.Tick += (s, e) => refresh();
            grid.Unloaded += (s, e) => timer.Stop();
            Action load = () =>
            {
                SurfaceRecipe value;
                if (!SurfaceRecipe.Read(owner.Data).TryGetValue(material, out value))
                    value = new SurfaceRecipe
                    {
                        Seed = owner.Data.Seed
                    };
                pattern.Content = value.Pattern;
                seed.Text = value.Seed.ToString();
                primary.Text = Ui.Hex(value.Base);
                shadow.Text = Ui.Hex(value.Shadow);
                edge.Text = Ui.Hex(value.Edge);
                refresh();
            };
            setup.Children.Add(SurfaceChoice(labels.Keys, labels.First(p => p.Value == material).Key, name =>
            {
                material = labels[name];
                load();
            }));
            setup.Children.Add(pattern);
            var entries = Ui.Grid("55 *", "Auto Auto Auto Auto");
            for (int i = 0; i < inputs.Length; ++i)
            {
                Ui.Put(entries, Ui.Label(new[] { "Seed", "Base", "Shade", "Edge" }[i], Ui.Muted), 0, i);
                Ui.Put(entries, inputs[i], 1, i).TextChanged += (s, e) => queue();
            }

            setup.Children.Add(entries);
            var scopeButton = SurfaceChoice(new[] { "Room", "Seams", "Neighbors" }, scope, value =>
            {
                scope = value;
                index = 0;
                queue();
            });
            scopeButton.ToolTip = "Seams updates only the adjoining edges of existing surfaces. Neighbors applies the rule to entire connected rooms.";
            options.Children.Add(scopeButton);
            var row = Ui.Grid("32 * 32", "Auto");
            Ui.Put(row, B("‹", () =>
            {
                index--;
                show();
            }), 0, 0);
            Ui.Put(row, SurfaceChoice(new[] { "Before", "After", "Changes" }, modeName, value =>
            {
                modeName = value;
                show();
            }), 1, 0);
            Ui.Put(row, B("›", () =>
            {
                index++;
                show();
            }), 2, 0);
            options.Children.Add(row);
            options.Children.Add(caption);
            options.Children.Add(B("Refresh", refresh));
            options.Children.Add(apply);
            Dock("Surface · " + owner.Project.Screen, grid, 268);
            load();
        }
    }
}
