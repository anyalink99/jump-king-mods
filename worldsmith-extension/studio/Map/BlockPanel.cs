using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        internal static string ProviderStatus(string label, string[] owners, IDictionary<string, Version> installed, XElement mods)
        {
            if (owners.Length > 1 || label.Contains(" / ") && !label.Split(new[] { " / " }, StringSplitOptions.None).All(s => s.EndsWith("   vanilla", StringComparison.Ordinal)))
                return "Conflict";
            if (owners.Length == 0)
                return string.IsNullOrEmpty(label) ? "Unassigned" : "Known";
            if (installed == null)
                return "Known";
            Version version;
            if (!installed.TryGetValue(owners[0], out version))
                return "Unavailable";
            XElement entry = mods == null ? null : mods.Elements("Mod").FirstOrDefault(m => string.Equals((string)m.Attribute("assembly"), owners[0], StringComparison.OrdinalIgnoreCase));
            Version min;
            return entry != null && Version.TryParse((string)entry.Attribute("minVersion"), out min) && version < min ? "Unavailable" : "Known";
        }

        static int RoomAlias(IEnumerable<int> occupied)
        {
            var taken = new HashSet<int>(occupied.Select(i => i & 0xffffff));
            foreach (string item in RegisteredBlocks)
                taken.Add(Ui.Rgb(item.Substring(0, 7)) & 0xffffff);
            taken.Add(0xff00ff);
            for (int i = 0x9c30a0; i <= 0xffffff; i++)
                if (!taken.Contains(i))
                    return i | unchecked((int)0xff000000);
            throw new InvalidOperationException("No candidate in the search range.");
        }

        void BlockLibrary()
        {
            RequireMap();
            var owner = Doc;
            var grid = Ui.Grid("* 295", "36 *");
            var list = new ListBox
            {
                Background = Ui.Brush(Ui.Dark),
                Foreground = Ui.Brush(Ui.Text),
                BorderThickness = new Thickness(0)
            };
            list.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            list.SetValue(VirtualizingStackPanel.VirtualizationModeProperty, VirtualizationMode.Recycling);
            var search = Ui.Entry("");
            search.ToolTip = "Find an RGB, assembly, block, status or Workshop ID";
            Ui.Put(grid, search, 0, 0);
            Ui.Put(grid, list, 0, 1);
            var panel = new StackPanel
            {
                Margin = new Thickness(6, 0, 0, 0)
            };
            var top = Ui.Grid("40 * 72", "34");
            var preview = new Border
            {
                Margin = new Thickness(3),
                BorderBrush = Ui.Brush(Ui.Muted),
                BorderThickness = new Thickness(1)
            };
            var hex = Ui.Entry(Ui.Hex(Paint.Color));
            var state = Ui.Label("", Ui.Accent, 13, true);
            var facts = new TextBlock
            {
                Foreground = Ui.Brush(Ui.Text),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(5, 2, 4, 8)
            };
            var name = Ui.Entry("");
            name.ToolTip = "Local palette name";
            var note = Ui.Label("", Ui.Muted);
            Action use = () =>
            {
                if (Doc != owner)
                    throw new IOException("Reopen the library in this room.");
                int c = Ui.Rgb(hex.Text) | unchecked((int)0xff000000);
                string label;
                if (BlockNames.ByColor.TryGetValue(c & 0xffffff,out label) && label.StartsWith("UnsupportedCheckpoint"))
                    throw new IOException("This checkpoint color is reserved but has no block implementation. Choose Checkpoint, SingleUse or Reset.");
                CloseDock();
                Mode("Terrain");
                SetColor(c);
            };
            Ui.Put(top, preview, 0, 0);
            Ui.Put(top, hex, 1, 0);
            Ui.Put(top, B("Select", use, "Use this collision RGB", true), 2, 0);
            Ui.Put(grid, top, 1, 0);
            panel.Children.Add(state);
            panel.Children.Add(facts);
            var labels = Ui.Grid("* 84", "34");
            Ui.Put(labels, name, 0, 0);
            panel.Children.Add(labels);
            var local = Path.Combine(Storage.Home, "swatches.txt");
            var names = new Dictionary<int, string>();
            if (File.Exists(local))
                foreach (string line in File.ReadAllLines(local))
                {
                    if (line.Length < 9 || line[7] != '\t')
                        continue;
                    try
                    {
                        names[Ui.Rgb(line.Substring(0, 7))] = line.Substring(8);
                    }
                    catch (FormatException)
                    {
                    }
                }

            var entries = RegisteredBlocks.ToDictionary(r => Ui.Rgb(r.Substring(0, 7)), r => r.Substring(7).Trim());
            foreach (string native in blocks)
            {
                int rgb = Ui.Rgb(native.Substring(0, 6));
                entries[rgb] = native.Substring(7) + (entries.ContainsKey(rgb) ? "   " + entries[rgb] : "");
            }

            var drafts = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var room in owner.Session.Loaded)
            {
                string declaration;
                if (room.Data.Texts.TryGetValue(BuildMods.FileName, out declaration))
                    drafts[room.Project.FileAt(BuildMods.FileName)] = Encoding.UTF8.GetBytes(declaration);
            }

            var mods = BuildMods.Declarations(owner.Project, drafts);
            var versions = (Dictionary<string, Version>)null;
            var keys = new List<string>();
            Action filter = () =>
            {
                string term = search.Text.Trim();
                list.ItemsSource = keys.Where(row => row.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            };
            Action rebuild = () =>
            {
                keys.Clear();
                foreach (int rgb in names.Keys.Concat(entries.Keys).Distinct())
                {
                    string label = entries.ContainsKey(rgb) ? entries[rgb] : "";
                    var providers = BuildMods.Owners(rgb);
                    keys.Add(Ui.Hex(rgb) + "    " + ProviderStatus(label, providers, versions, mods) + "    " + (names.ContainsKey(rgb) ? names[rgb] + "    " : "") + string.Join(" ", providers) + "    " + label);
                }

                filter();
            };
            Action show = () =>
            {
                int rgb;
                try
                {
                    rgb = Ui.Rgb(hex.Text) | unchecked((int)0xff000000);
                }
                catch (FormatException)
                {
                    state.Text = "Enter RGB";
                    facts.Text = "";
                    preview.Background = null;
                    return;
                }

                preview.Background = Ui.Brush(Ui.Hex(rgb));
                string label = entries.ContainsKey(rgb) ? entries[rgb] : "";
                var providers = BuildMods.Owners(rgb);
                state.Text = ProviderStatus(label, providers, versions, mods);
                name.Text = names.ContainsKey(rgb) ? names[rgb] : "";
                var parts = new List<string>();
                foreach (string provider in providers)
                {
                    XElement req = mods == null ? null : mods.Elements("Mod").FirstOrDefault(m => string.Equals(provider, (string)m.Attribute("assembly"), StringComparison.OrdinalIgnoreCase));
                    Version v;
                    parts.Add(provider + (versions == null ? "" : versions.TryGetValue(provider, out v) ? "   " + v : "   ·   DLL missing") + (req == null ? "" : "   ·   map " + ((string)req.Attribute("minVersion") ?? "declared")));
                }

                parts.Add(label == "" ? "No catalog entry. Check the map's own aliases." : label.Replace(" / ", "\n"));
                facts.Text = string.Join("\n", parts);
            };
            search.TextChanged += (s, e) => filter();
            list.SelectionChanged += (s, e) =>
            {
                if (list.SelectedItem != null)
                    hex.Text = ((string)list.SelectedItem).Substring(0, 7);
            };
            list.MouseDoubleClick += (s, e) =>
            {
                if (list.SelectedItem != null)
                    Try(use);
            };
            hex.TextChanged += (s, e) => show();
            hex.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    Try(use);
                }
            };
            Ui.Put(labels, B("Label", () =>
            {
                int rgb = Ui.Rgb(hex.Text) | unchecked((int)0xff000000);
                string text = name.Text.Trim().Replace('\t', ' ');
                if (text == "")
                    names.Remove(rgb);
                else
                    names[rgb] = text;
                Directory.CreateDirectory(Storage.Home);
                File.WriteAllLines(local, names.Select(k => Ui.Hex(k.Key) + "\t" + k.Value));
                rebuild();
            }, "Save a local swatch. Leave empty to remove."), 1, 0);
            panel.Children.Add(B("Suggest room RGB", () =>
            {
                if (Doc != owner)
                    throw new IOException("Reopen the library in this room.");
                var terrain = D.Layers.FirstOrDefault(l => l.Role == "Collision");
                if (terrain == null)
                    throw new InvalidOperationException("Open an editable collision layer first.");
                hex.Text = Ui.Hex(RoomAlias(terrain.Cels[0].Concat(names.Keys)));
                facts.Text = "Unused in this room and catalog. Check the rest of the map and its mods.";
            }, "Exclude this room, local palette and catalog"));
            panel.Children.Add(note);
            Ui.Put(grid, Ui.Scroll(panel), 1, 1);
            rebuild();
            show();
            Dock("Block library", grid, 322);
            search.Focus();
            note.Text = "Checking local installations…";
            CheckBlockProviders(entries.Keys.ToArray(), mods, v =>
            {
                if (!timeline.Children.Contains(grid) || Doc != owner)
                    return;
                string pending = name.Text;
                versions = v;
                rebuild();
                show();
                name.Text = pending;
                note.Text = versions == null ? "Installation check unavailable" : "Installed files only · Play checks Steam";
            });
        }

        async void CheckBlockProviders(int[] keys, XElement mods, Action<Dictionary<string, Version>> apply)
        {
            Dictionary<string, Version> result = null;
            try
            {
                result = await Task.Run(() => MapRequirements.Versions(keys.SelectMany(i => BuildMods.Owners(i)), mods));
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (System.Security.SecurityException)
            {
            }
            catch (ArgumentException)
            {
            }
            catch (InvalidOperationException)
            {
            }

            // offline checks don't have a WPF synchronization context
            if (Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.CheckAccess())
                apply(result);
            else
                await Dispatcher.InvokeAsync(() => apply(result));
        }
    }
}
