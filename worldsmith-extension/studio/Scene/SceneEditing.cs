using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using MegaMappingExpansion;

namespace WorldsmithExtension.Studio
{
    internal sealed class ObjectPath
    {
        internal readonly Point Origin;
        internal readonly XElement Motion;
        internal readonly Point[] Points;
        internal readonly bool Shared;
        private readonly CanvasObject owner;
        internal ObjectPath(CanvasObject item)
        {
            owner = item;
            var platform = item.Element;
            var root = platform.Parent;
            var profile = root.Elements("Profile").Single(p => (string)p.Attribute("id") == (string)platform.Attribute("profile"));
            Motion = root.Elements("Motion").Single(m => (string)m.Attribute("id") == (string)profile.Attribute("motion"));
            Shared = root.Elements("Profile").Count(p => (string)p.Attribute("motion") == (string)Motion.Attribute("id")) > 1 || root.Elements().Any(p => p != platform && (string)p.Attribute("profile") == (string)profile.Attribute("id"));
            var rect = ((string)(platform.Attribute("rect") ?? platform.Element("Part").Attribute("rect"))).Split(',').Select(SceneLogic.Number).ToArray();
            Origin = new Point(rect[0] + rect[2] * .5, rect[1] + rect[3] * .5);
            if (Motion.Attribute("axis") != null)
            {
                double d = (double? )Motion.Attribute("distance") ?? 96;
                Points = new[]
                {
                    Origin,
                    Origin + ((string)Motion.Attribute("axis") == "horizontal" ? new Vector(d, 0) : new Vector(0, d))
                };
            }
            else
                Points = Motion.Elements("Point").Select(p => Origin + new Vector((double? )p.Attribute("x") ?? 0, (double? )p.Attribute("y") ?? 0)).ToArray();
        }

        internal int Hit(Point point, double zoom)
        {
            for (int i = Points.Length - 1; i >= 0; i--)
                if ((Points[i] - point).Length * zoom <= 7)
                    return i;
            return -1;
        }

        internal void Edit(Drawing draft, int screens, int index, Vector delta)
        {
            if (index == 0)
                throw new InvalidOperationException("Move the platform to change its origin.");
            CanvasObject.Change(draft, owner.Source, Motion, node =>
            {
                if (!XNode.DeepEquals(node, Motion))
                    throw new InvalidOperationException("The motion changed. Select the platform again.");
                if (node.Attribute("axis") != null)
                {
                    node.Attribute("axis").Remove();
                    node.SetAttributeValue("distance", null);
                    foreach (Point p in Points)
                        node.Add(new XElement("Point", new XAttribute("x", p.X - Origin.X), new XAttribute("y", p.Y - Origin.Y)));
                }

                if (index < 0)
                {
                    if (Points.Length <= 2)
                        throw new InvalidOperationException("Keep at least two points.");
                    node.Elements("Point").Last().Remove();
                    return;
                }

                var next = Points[Math.Min(index, Points.Length - 1)] - Origin + delta;
                var point = node.Elements("Point").ElementAtOrDefault(index);
                if (point == null)
                {
                    point = new XElement("Point");
                    node.Add(point);
                }

                point.SetAttributeValue("x", next.X);
                point.SetAttributeValue("y", next.Y);
            });
            MovingPlatformPlan.Parse(draft.Texts[owner.Source], screens);
        }

        internal static void Translate(XElement e, int dx, int dy)
        {
            foreach (var rect in e.Elements("Part").Concat(new[] { e }).Attributes("rect"))
            {
                var values = rect.Value.Split(',').Select(int.Parse).ToArray();
                values[0] += dx;
                values[1] += dy;
                rect.Value = string.Join(",", values);
            }
        }
    }

    internal static class ObjectActions
    {
        internal static CanvasObject Hit(IEnumerable<CanvasObject> items, Point point, CanvasObject selected, bool cycle)
        {
            var hit = items.Reverse().Where(o => o.Bounds.Contains(point)).OrderBy(o => o.Bounds.Width * o.Bounds.Height).GroupBy(o => o.Key).Select(g => g.First()).ToList();
            int at = cycle && selected != null ? hit.FindIndex(o => o.Key == selected.Key) : -1;
            return hit.Count == 0 ? null : hit[(at + 1) % hit.Count];
        }

        internal static string FreeId(string xml, string name)
        {
            var ids = new HashSet<string>(MapProject.Parse(xml).Descendants().Attributes("id").Select(a => a.Value));
            string id = name;
            for (int n = 2; ids.Contains(id); ++n)
                id = name + "_" + n;
            return id;
        }

        internal static void OnEnter(MapProject project, Drawing draft, NativeObject native, CanvasObject selector)
        {
            if (!native.Animation || native.Screen != project.Screen)
                throw new InvalidOperationException("Choose an animation on this screen.");
            if (selector != null)
            {
                var node = new XElement(selector.Element);
                if (node.Name != native.Kind || selector.Element.Parent.Name != "Screen" || (bool? )node.Attribute("all") == true)
                    throw new InvalidOperationException("Edit the shared controller in its source.");
                node.SetAttributeValue("startOn", "screenEnter");
                node.SetAttributeValue("playback", "once");
                node.SetAttributeValue("frame", null);
                if (!XNode.DeepEquals(node, selector.Element))
                    selector.Replace(draft, node);
                return;
            }

            var id = FreeId(draft.Texts[MapProject.Scene], "play" + native.Screen);
            var controller = native.Controller(id, "screenEnter", "once", "native", "#ffffff", "1", "1", "0,0", "normal", false);
            project.SceneEdit(draft, scene => scene.InsertNative(controller));
        }
    }

    // keep the inputs together. switching kind replaces only the relevant controls
    internal sealed class SceneFields : StackPanel
    {
        readonly Dictionary<string, Func<string>> reads = new Dictionary<string, Func<string>>();
        readonly Dictionary<string,Control> editors = new Dictionary<string,Control>();

        internal void FocusField(string label)
        {
            Control editor;
            if (!editors.TryGetValue(label, out editor)) return;
            editor.BringIntoView();
            editor.Focus();
            var text = editor as TextBox;
            if (text != null) text.SelectAll();
        }
        internal void Reset()
        {
            reads.Clear();
            editors.Clear();
            Children.Clear();
        }

        internal string First(params string[] labels)
        {
            foreach (string key in labels)
                if (reads.ContainsKey(key))
                    return Read(key);
            return "";
        }

        internal string Read(string label, string fallback = "")
        {
            Func<string> read;
            return reads.TryGetValue(label, out read) ? read().Trim() : fallback;
        }

        internal void Limit(string label, string value)
        {
            var row = Ui.Grid("104 * 30 30", "34");
            var editor = Ui.Entry(value);
            editors[label] = editor;
            Ui.Put(row, Ui.Label(label, Ui.Muted), 0, 0);
            Ui.Put(row, editor, 1, 0);
            reads[label] = () => editor.Text;
            foreach (int d in new[] { -1, 1 })
                Ui.Put(row, Ui.Button(d < 0 ? "−" : "+", () =>
                {
                    decimal number;
                    if (decimal.TryParse(editor.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out number))
                        editor.Text = Math.Min(Int32.MaxValue, Math.Max(label == "Seconds" ? .1M : 1M,
                            Math.Min(number, Int32.MaxValue) + d * (label == "Seconds" ? .1M : 1M))).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }), d < 0 ? 2 : 3, 0);
            Children.Add(row);
        }

        internal void Rows(string name, string text)
        {
            var list = new StackPanel();
            var items = new List<TextBox>();
            Action<string> add = value =>
            {
                var row = Ui.Grid("* 30 30 30", "32");
                var box = Ui.Entry(value);
                if (items.Count == 0) editors[name] = box;
                items.Add(box);
                Ui.Put(row, box, 0, 0);
                foreach (int delta in new[] { -1, 1 })
                    Ui.Put(row, Ui.Button(delta < 0 ? "↑" : "↓", () =>
                    {
                        int n = items.IndexOf(box) + delta;
                        if (n < 0 || n >= items.Count) return;
                        string old = items[n].Text;
                        items[n].Text = box.Text;
                        box.Text = old;
                        items[n].Focus();
                    }), delta < 0 ? 1 : 2, 0);
                Ui.Put(row, Ui.Button("×", () => { items.Remove(box); list.Children.Remove(row); }), 3, 0);
                list.Children.Add(row);
            };
            foreach (var value in text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) add(value);
            Children.Add(Ui.Label(name == "Keys" ? "Time (s)    Value    Easing" : name == "Order" ? "Sequence" : "State    Event    Next state", Ui.Muted));
            Children.Add(list);
            Children.Add(Ui.Button("+ Row", () => add("")));
            reads[name] = () => string.Join(name == "Order" ? "," : ";", items.Select(b => b.Text.Trim()));
        }

        internal void Field(string label, string value, IEnumerable<string> suggestions = null, bool literal = false)
        {
            var row = Ui.Grid("104 *", "33");
            Ui.Put(row, Ui.Label(label, Ui.Muted), 0, 0);
            if (suggestions != null || !literal && value.Contains("|"))
            {
                var entry = new ComboBox
                {
                    IsEditable = suggestions != null,
                    ItemsSource = suggestions ?? value.Split('|'),
                    Margin = new Thickness(2),
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                if (suggestions != null)
                    entry.Text = value;
                else
                    entry.SelectedIndex = 0;
                editors[label] = entry;
                reads[label] = () => entry.Text;
                Ui.Put(row, entry, 1, 0);
            }
            else
            {
                var entry = Ui.Entry(value);
                editors[label] = entry;
                reads[label] = () => entry.Text;
                Ui.Put(row, entry, 1, 0);
            }

            Children.Add(row);
        }
    }

    internal sealed partial class Shell
    {
        void PlacementFields(CanvasObject item, int index = -1)
        {
            var before = D.Texts[item.Source];
            var fields = new SceneFields();
            var actions = Ui.Row();
            actions.Children.Add(B("XML", () => OpenObjectSource(item)));
            if (index >= 0 && item.Element.Parent.Name == "Screen")
                actions.Children.Add(B("Copy to rooms", () => CopyObjects(new[] { index })));
            if (item.Source == MapProject.Scene)
                actions.Children.Add(B("References", () => SourcePane(item.Id, string.Join(Environment.NewLine, ScenePlacements.Dependencies(before, item.Element)), null)));
            Action<XElement> write = next =>
            {
                if (before != D.Texts[item.Source])
                    throw new IOException("The draft changed. Select this object again.");
                if (!XNode.DeepEquals(next, item.Element))
                    Change(d => item.Replace(d, next));
            };
            foreach (var attribute in item.Element.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name != "kind"))
                fields.Field(attribute.Name.LocalName, attribute.Value, literal: true);
            actions.Children.Add(B("Remove", () =>
            {
                write(null);
                CloseDock();
            }));
            FieldsDock(item.ToString(), fields, () =>
            {
                var next = new XElement(item.Element);
                foreach (var a in next.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name != "kind"))
                    a.Value = fields.Read(a.Name.LocalName);
                write(next);
            }, "Apply", actions);
        }

        void FieldsDock(string title, SceneFields fields, Action commit, string button = "Add", FrameworkElement picker = null)
        {
            var owner = Doc;
            var panel = Ui.Grid("*", "34 *");
            var row = Ui.Row();
            Ui.Put(panel, Ui.Scroll(row, true), 0, 0);
            if (picker != null)
                row.Children.Add(picker);
            row.Children.Add(B(button, () =>
            {
                if (Doc != owner)
                    throw new InvalidOperationException("Reopen the panel for this room.");
                commit();
                HideInspector();
            }, "Apply to draft", true));
            Ui.Put(panel, Ui.Scroll(fields), 0, 1);
            ShowInspector(title, panel);
        }

        internal void OpenObjectSource(CanvasObject item)
        {
            var owner = Doc;
            string source;
            if (!D.Texts.TryGetValue(item.Source, out source))
                throw new InvalidOperationException("This placement is generated.");
            string original = item.Element.ToString();
            SourcePane(item.Source + "   /   " + item.Id, original, value =>
            {
                if (value == original)
                    return;
                if (owner != Doc || source != D.Texts[item.Source])
                    throw new IOException("The draft changed. Reopen this placement.");
                var next = MapProject.Parse(value).Root;
                if (next.Name != item.Element.Name)
                    throw new InvalidDataException("Keep the original element type.");
                Change(d =>
                {
                    item.Replace(d, next);
                    if (item.Source == MovingPlatformPlan.PathName)
                        MovingPlatformPlan.Parse(d.Texts[item.Source], owner.Project.Count);
                });
            });
        }

        void PathPanel(CanvasObject item)
        {
            var path = new ObjectPath(item);
            Section(side, (path.Shared ? "SHARED MOTION   " : "MOTION   ") + (string)path.Motion.Attribute("id"));
            var row = Ui.Row();
            side.Children.Add(row);
            row.Children.Add(B("+ Point", () =>
            {
                var p = path.Points.Last();
                var delta = new Vector(p.X < 420 ? 40 : -40, 0);
                Change(d => path.Edit(d, Doc.Project.Count, path.Points.Length, delta));
            }));
            if (path.Points.Length > 2)
                row.Children.Add(B("− Last", () => Change(d => path.Edit(d, Doc.Project.Count, -1, new Vector()))));
            row.Children.Add(B("XML", () => OpenObjectSource(new CanvasObject { Element = path.Motion, Source = item.Source, Id = (string)path.Motion.Attribute("id") })));
        }
    }
}
