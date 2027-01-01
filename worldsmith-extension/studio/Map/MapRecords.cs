using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal static partial class MapContent
    {
        internal const string Areas = "gui/location_settings.xml", Weather = "particles/weather.xml",
            Earthquakes = "gui/earthquake_settings.xml", Audio = "audio/background/data/values.xml",
            Events = "audio/music/event_music/events.xml", WorldItems = "props/worlditems/worlditems.xml",
            Messages = "props/messages/", Ravens = "props/textures/raven/";

        // keep comments outside the root too, even when replacing a newly created record
        internal static string Rewrite(string original, XElement element)
        {
            var document = MapProject.Parse(original);
            document.Root.ReplaceWith(new XElement(element));
            string text = document.ToString(SaveOptions.DisableFormatting);
            if (document.Declaration != null) text = document.Declaration + text;
            MapProject.Parse(text);
            return text;
        }

        internal static bool InArea(XElement location, int room)
        {
            return Number(location,"start",int.MaxValue) <= room && Number(location,"end") >= room;
        }

        internal static void CheckArea(XElement area, int count)
        {
            if (String.IsNullOrWhiteSpace(Read(area,"name"))) throw new InvalidDataException("Enter an area name.");
            int start = Require(area,"start",1,count);
            Require(area,"end",start,count);
            Require(area,"unlock",1,count);
        }

        internal static void Move(XElement record, int direction)
        {
            var other = direction < 0 ? record.ElementsBeforeSelf(record.Name).LastOrDefault() :
                record.ElementsAfterSelf(record.Name).FirstOrDefault();
            if (other == null) return;
            record.Remove();
            if (direction < 0) other.AddBeforeSelf(record);
            else other.AddAfterSelf(record);
        }

        internal static void Strings(XElement parent, string field, string[] values, string tag = "string")
        {
            // don't replace the array. custom attributes and unrelated nodes belong to the author
            var holder = Find(parent,field,true);
            var prior = holder.Elements(tag).ToArray();
            for (int i = 0; i < values.Length; i++)
            {
                if (i >= prior.Length) holder.Add(new XElement(tag, values[i]));
                else if (values[i] != prior[i].Value) prior[i].Value = values[i];
            }
            foreach (var old in prior.Skip(values.Length)) old.Remove();
        }

        internal static int[] Screens(string text, int limit)
        {
            var values = new SortedSet<int>();
            foreach (string part in text.Replace('–','-').Split(new[] { ',', ';', ' ', '\n','\r','\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var range = part.Split('-');
                int first, last;
                if (range.Length > 2 || !int.TryParse(range[0], out first) || !int.TryParse(range.Last(), out last) ||
                    first < 1 || last < first || last > limit)
                    throw new InvalidDataException("Use screens 1–" + limit + ", for example 1, 3-5.");
                for (int i = first; i <= last; i++) values.Add(i);
            }
            return values.ToArray();
        }

        internal static string Ranges(IEnumerable<int> screens)
        {
            int[] sorted = screens.Distinct().OrderBy(i => i).ToArray();
            var parts = new List<string>();
            for (int i = 0; i < sorted.Length; i++)
            {
                int first = sorted[i];
                while (i+1 < sorted.Length && sorted[i+1] == sorted[i]+1) i++;
                parts.Add(first == sorted[i] ? first.ToString() : first + "-" + sorted[i]);
            }
            return string.Join(", ", parts);
        }

        internal static float DecimalField(XElement record, string path, float min, float max)
        {
            float n;
            if (!float.TryParse(Read(record,path),NumberStyles.Float,CultureInfo.InvariantCulture,out n) ||
                float.IsNaN(n) || n < min || n > max)
                throw new InvalidDataException("Check " + path + ". Use a decimal point.");
            return n;
        }
    }

    internal sealed partial class Shell
    {
        sealed partial class ContentPage
        {
            internal bool Pending
            {
                get { return Imports.Count > 0 || screenDrafts.Count > 0 || Changes.Any(p => !XNode.DeepEquals(MapProject.Parse(originals[p.Key]).Root, p.Value)); }
            }

            internal void Show(string name, string file, Action<XElement> validate)
            {
                Bottom.Children.Add(Host.B("Apply", () => Apply((key,root) => validate(root)), "Apply as one draft edit", true));
                Bottom.Children.Add(Host.B("Cancel", Host.HideInspector));
                if (file != null) Bottom.Children.Add(Host.B("Source", () =>
                {
                    RequireOwner();
                    if (Pending)
                        throw new IOException("Apply or cancel the pending changes before switching to XML.");
                    Host.HideInspector();
                    Host.OpenXml(file);
                }));
                Host.ShowInspector(name,Body);
            }

            internal TextBox Lines(string caption, XElement record, string key, int height = 114)
            {
                Group(caption);
                var group = MapContent.Find(record,key);
                var lines = Ui.Entry(group == null ? "" : string.Join(Environment.NewLine,group.Elements("string").Select(x => x.Value)));
                lines.Height = height;
                lines.AcceptsReturn = true;
                lines.VerticalContentAlignment = VerticalAlignment.Top;
                lines.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                lines.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
                lines.TextChanged += (s,e) => MapContent.Strings(record,key,
                    lines.Text.Length == 0 ? new string[0] : lines.Text.Replace("\r\n","\n").Split('\n'));
                Fields.Children.Add(lines);
                return lines;
            }

            internal void ScreenField(string caption, XElement entry, string key)
            {
                var field = Field(caption, entry, key);
                Host.RoomLinks(this,field);
                var row = (Grid)field.Parent;
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Ui.Put(row,Host.B("Here",() => field.Text = Owner.Project.Screen.ToString(),
                    "Use room " + Owner.Project.Screen),2,0);
            }

            internal void Flag(string caption, XElement entry, string key)
            {
                var field = new CheckBox { Content = caption, IsChecked = (bool?)entry.Element(key) == true,
                    Foreground = Ui.Brush(Ui.Text), Margin = new Thickness(6,7,5,7) };
                field.Click += (s,e) => MapContent.Find(entry,key,true).Value = field.IsChecked == true ? "true" : "false";
                Fields.Children.Add(field);
            }

            internal Action<XElement> RefreshRecords;
            internal void Records(XElement root, string group, string tag, Func<XElement> create,
                Func<XElement,string> caption, Action<XElement> edit, XElement selected = null)
            {
                var combo = new ComboBox { Margin = new Thickness(2), MaxWidth = 280, MinWidth = 200, MinHeight = 29,
                    VerticalContentAlignment = VerticalAlignment.Center, IsTextSearchEnabled = true, MaxDropDownHeight = 320 };
                Top.Children.Add(combo);
                var toolbar = new WrapPanel();
                Top.Children.Add(toolbar);
                XElement active = null;
                Action<XElement> refresh = null;
                Action show = () =>
                {
                    Fields.Children.Clear();
                    active = combo.SelectedItem == null ? null : (XElement)((ComboBoxItem)combo.SelectedItem).Tag;
                    if (active == null) Fields.Children.Add(Ui.Label("No entries",Ui.Muted));
                    else edit(active);
                    ((ScrollViewer)Body.Children[1]).ScrollToTop();
                };
                bool updating = false;
                refresh = pick =>
                {
                    updating = true;
                    combo.Items.Clear();
                    var holder = MapContent.Find(root,group);
                    if (holder != null)
                        foreach (var entry in holder.Elements(tag))
                        {
                            var item = new ComboBoxItem { Content = caption(entry), Tag = entry };
                            combo.Items.Add(item);
                            if (entry == pick) combo.SelectedItem = item;
                        }
                    if (combo.SelectedIndex < 0 && combo.Items.Count > 0) combo.SelectedIndex = 0;
                    updating = false;
                    show();
                };
                combo.SelectionChanged += (s,e) => { if (!updating) Host.Try(show); };
                Fields.AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler((s,e) =>
                {
                    var item = combo.SelectedItem as ComboBoxItem;
                    if (active != null && item != null) item.Content = caption(active);
                }));
                combo.DropDownOpened += (s,e) =>
                {
                    foreach (ComboBoxItem item in combo.Items) item.Content = caption((XElement)item.Tag);
                };
                toolbar.Children.Add(Host.B("+ Add", () =>
                {
                    var entry = create();
                    if (entry == null) return;
                    MapContent.Find(root,group,true).Add(entry);
                    refresh(entry);
                }));
                toolbar.Children.Add(Host.B("Copy", () =>
                {
                    if (active == null) return;
                    var clone = new XElement(active);
                    string screens;
                    if (screenDrafts.TryGetValue(active,out screens)) screenDrafts[clone] = screens;
                    active.AddAfterSelf(clone);
                    refresh(clone);
                }, "Duplicate entry"));
                foreach (int direction in new[] {-1,1})
                    toolbar.Children.Add(Host.B(direction < 0 ? "↑" : "↓", () =>
                    {
                        if (active == null) return;
                        MapContent.Move(active,direction);
                        refresh(active);
                    },direction < 0 ? "Move up" : "Move down"));
                toolbar.Children.Add(Host.B("Remove", () =>
                {
                    if (active == null) return;
                    var next = active.ElementsAfterSelf(tag).FirstOrDefault() ?? active.ElementsBeforeSelf(tag).LastOrDefault();
                    active.Remove();
                    refresh(next);
                }));
                RefreshRecords = refresh;
                refresh(selected);
            }

            readonly Dictionary<XElement,string> screenDrafts = new Dictionary<XElement,string>();
            internal void ScreenSet(XElement entry)
            {
                string text;
                if (!screenDrafts.TryGetValue(entry,out text))
                    text = MapContent.Ranges(entry.Elements("screens").Elements("int").Select(e => (int)e));
                var field = Field("Screens", text, value => screenDrafts[entry] = value);
                field.ToolTip = "Comma-separated rooms or ranges, e.g. 1, 3-5";
                var buttons = Ui.Row();
                foreach (bool add in new[] {true,false})
                    buttons.Children.Add(Host.B((add ? "+ Room " : "− Room ") + Owner.Project.Screen, () =>
                    {
                        var rooms = new SortedSet<int>(MapContent.Screens(field.Text, Owner.Project.Count));
                        if (add) rooms.Add(Owner.Project.Screen); else rooms.Remove(Owner.Project.Screen);
                        field.Text = MapContent.Ranges(rooms);
                    }));
                buttons.Children.Add(Host.B("All", () => field.Text = "1-" + Owner.Project.Count));
                Fields.Children.Add(buttons);
            }

            internal void WriteScreens()
            {
                foreach (var pair in screenDrafts)
                {
                    if (!Changes.Values.Contains(pair.Key.AncestorsAndSelf().Last())) continue;
                    var screens = MapContent.Screens(pair.Value, Owner.Project.Count);
                    MapContent.Strings(pair.Key,"screens",screens.Select(n => n.ToString()).ToArray(),"int");
                }
            }
        }
    }
}
