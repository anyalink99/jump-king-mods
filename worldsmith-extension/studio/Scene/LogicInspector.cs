using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal static class LogicDraft
    {
        internal static IEnumerable<XElement> Items(XDocument doc)
        {
            return doc.Root.Elements().Concat(doc.Root.Elements("Screen").Elements())
                .Where(e => e.Attribute("id") != null && SceneLogic.Kinds.Contains(e.Name.LocalName));
        }

        internal static string Scope(XElement item)
        {
            return (string)item.Attribute("screen") ?? (item.Parent.Name == "Screen" ? (string)item.Parent.Attribute("number") : null) ?? "Shared";
        }

        internal static XElement IncrementOnEntry(string xml, string counter, int room)
        {
            var rule = SceneLogic.Build("On", ObjectActions.FreeId(xml, counter + ".onEnter"), room,
                "screen.enter", "Increment", "", counter, "", new string[0]);
            rule.SetAttributeValue("screen", room);
            return rule;
        }

        internal static string[] References(string source, string id)
        {
            return ScenePlacements.Dependencies(source, new XElement("item", new XAttribute("id", id)))
                .Where(x => x.StartsWith("Used by ", StringComparison.Ordinal)).ToArray();
        }

        static Regex Reference(XDocument tree, string id)
        {
            // a real "lamp.red" ID wins over a possible property on "lamp"
            var suffixes = tree.Descendants().Attributes("id").Select(a => a.Value)
                .Where(k => k.StartsWith(id + ".", StringComparison.Ordinal))
                .Select(k => Regex.Escape(k.Substring(id.Length)) + @"(?![\w-])").Distinct().ToArray();
            string except = suffixes.Length == 0 ? "" : "(?!" + String.Join("|", suffixes) + ")";
            return new Regex(@"(?<![\w.-])" + Regex.Escape(id) + @"(?![\w-])" + except);
        }

        internal static IEnumerable<XAttribute> Uses(XDocument tree, string id)
        {
            if (string.IsNullOrEmpty(id)) return Enumerable.Empty<XAttribute>();
            var re = Reference(tree, id);
            var names = new HashSet<string>("target source event when enabledWhen owner input condition onFinish startOn follow transform parent inputs require enabled visible active draining".Split(' '));
            return tree.Descendants().Attributes().Where(a => a.Name != "id" &&
                (names.Contains(a.Name.LocalName) || a.Value.Contains("{")) && re.IsMatch(a.Value));
        }

        static void Children(XElement old, XElement next)
        {
            var existing = old.Elements().ToArray();
            var proposed = next.Elements().ToArray();
            if (existing.Length == 0 && proposed.Length == 0) return;
            if (old.Name == "On" && existing.Length != 1)
                throw new InvalidDataException("Edit multiple actions in XML to keep their order.");
            if (old.Name == "StateMachine" && existing.Any(s => s.Name != "State" || s.Elements().Any(t => t.Name != "Transition" || t.Attribute("event") == null)))
                throw new InvalidDataException("Keep timed transitions and state actions in XML.");
            if (old.Name == "Zone" && existing.Any(s => s.Name != "Gameplay" || s.Attributes().Count() != 1 || s.Attributes().Single().Value != "disabled"))
                throw new InvalidDataException("Edit compound zone restrictions in XML.");
            for (int i = 0; i < proposed.Length; ++i)
            {
                var item = proposed[i];
                if (i >= existing.Length) { old.Add(new XElement(item)); continue; }
                var prev = existing[i];
                if (prev.Name != item.Name || old.Name == "Zone" && prev.FirstAttribute.Name != item.FirstAttribute.Name)
                {
                    if (old.Name != "On" && old.Name != "Zone" || prev.Nodes().Any() ||
                        prev.Attributes().Count() != 1 || old.Name == "On" && prev.Attribute("target") == null)
                        throw new InvalidDataException("This rule has custom fields. Edit it in XML.");
                    prev.ReplaceWith(new XElement(item));
                    continue;
                }
                if (old.Name == "StateMachine" && (string)prev.Attribute("id") != (string)item.Attribute("id") &&
                    (prev.Attributes().Count() > 1 || prev.Nodes().OfType<XComment>().Any() || prev.Elements().Any(t => t.Attributes().Count() > 2)))
                    throw new InvalidDataException("Reorder annotated states in XML.");
                foreach (var a in item.Attributes()) prev.SetAttributeValue(a.Name, a.Value);
                if (item.HasElements || item.Name == "State") Children(prev, item);
            }
            foreach (var tail in existing.Skip(proposed.Length))
            {
                if (tail.DescendantNodes().OfType<XComment>().Any() || tail.DescendantsAndSelf().Any(node =>
                    node.Attributes().Any(a => !new[] { "time", "value", "easing", "id", "event", "to" }.Contains(a.Name.LocalName))))
                    throw new InvalidDataException("Removing this row would drop custom content. Review the XML first.");
                tail.Remove();
            }
        }

        internal static string Edit(string original, int room, string id, XElement next)
        {
            var document = MapProject.Parse(original);
            var prior = Items(document).Single(e => (string)e.Attribute("id") == id);
            if (string.IsNullOrWhiteSpace(id) || (next == null || id != (string)next.Attribute("id")) &&
                document.Descendants().Attributes("id").Count(a => a.Value == id) != 1)
                throw new InvalidDataException("This ID is ambiguous. Review the XML first.");
            var uses = Uses(document, id).ToArray();
            if (next == null)
            {
                if (uses.Any()) throw new InvalidDataException("This object still has references. Remove them first.");
                prior.Remove();
            }
            else
            {
                string key = (string)next.Attribute("id");
                if (prior.Name != next.Name || next.Attribute("id") == null)
                    throw new InvalidDataException("Keep the existing logic type.");
                if (key != id)
                {
                    if (document.Descendants().Attributes("id").Any(a => a.Value == key)) throw new InvalidDataException("Choose an unused ID.");
                }
                foreach (var attr in next.Attributes())
                {
                    if (attr.Name == "autoStart" || attr.Name == "onMistake" || attr.Name == "screen") continue;
                    prior.SetAttributeValue(attr.Name, attr.Value);
                }
                if (next.HasElements) Children(prior, next);
                if (key != id)
                {
                    var re = Reference(document, id);
                    foreach (var a in Uses(document, id).ToArray()) a.Value = re.Replace(a.Value, key);
                }
            }
            string text = document.ToString(SaveOptions.DisableFormatting);
            if (document.Declaration != null) text = document.Declaration + text;
            if (document.Root.Name == "MappingSettings") ScenePlacements.Parse(text);
            else if (document.Root.Name != "MappingFragment") throw new InvalidDataException("Expected a mapping fragment.");
            return text;
        }
    }

    internal sealed partial class Shell
    {
        void Logic()
        {
            RequireMap();
            var owner = Doc;
            var map = owner.Project;
            var root = Ui.Grid("*", "Auto Auto Auto * Auto Auto");
            var list = new ComboBox { Margin = new Thickness(2, 4, 2, 4), IsTextSearchEnabled = true };
            var filterBox = Ui.Entry("");
            filterBox.ToolTip = "Find a rule by ID, type or source";
            var kinds = new ComboBox { ItemsSource = SceneLogic.Kinds, SelectedIndex = 0, Margin = new Thickness(2,3,2,7) };
            var find = Ui.Grid("Auto *", "*");
            Ui.Put(find, Ui.Label("Find", Ui.Muted), 0, 0);
            Ui.Put(find, filterBox, 1, 0);
            Ui.Put(root, find, 0, 0);
            Ui.Put(root, list, 0, 1);
            Ui.Put(root, kinds, 0, 2);
            var host = new Border();
            Ui.Put(root, host, 0, 3);
            var error = Ui.Label("", "#FFBC86");
            error.TextWrapping = TextWrapping.Wrap;
            error.MaxHeight = 75;
            Ui.Put(root, error, 0, 4);
            var actions = new WrapPanel();
            Ui.Put(root, actions, 0, 5);
            string original = D.Texts[MapProject.Scene];
            var tree = MapProject.Parse(original);
            var sources = new Dictionary<string,XDocument>(StringComparer.OrdinalIgnoreCase) { { MapProject.Scene, tree } };
            var snapshots = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) { { MapProject.Scene, original } };
            var pending = new Queue<string>();
            pending.Enqueue(MapProject.Scene);
            bool incomplete = false;
            while (pending.Count != 0)
            {
                string key = pending.Dequeue();
                foreach (var attr in sources[key].Root.Elements("Include").Attributes("src"))
                {
                    var path = MapProject.Include(key, attr.Value);
                    if (sources.ContainsKey(path)) continue;
                    string value;
                    if (!D.Texts.TryGetValue(path, out value)) { incomplete = true; continue; }
                    sources[path] = MapProject.Parse(value);
                    snapshots[path] = value;
                    pending.Enqueue(path);
                }
            }
            var candidates = sources.Values.SelectMany(LogicDraft.Items).ToArray();
            var signals = snapshots.Values.SelectMany(SceneLogic.Suggestions).Distinct().OrderBy(x => x).ToArray();
            var objects = sources.Values.SelectMany(t => t.Descendants()).Where(n => n.Attribute("id") != null &&
                !n.Ancestors().Any(p => p.Name == "Recipe" || p.Name == "StateMachine")).ToArray();
            var targets = objects.Select(n => (string)n.Attribute("id")).Distinct().OrderBy(x => x).ToArray();
            var forms = new Dictionary<string,SceneFields>();
            var entries = new Dictionary<string,XElement>();
            bool changing = false;
            Action draw = () =>
            {
                if (changing || list.SelectedIndex < 0) return;
                actions.Children.Clear();
                error.Text = "";
                XElement existing;
                entries.TryGetValue((string)list.SelectedItem, out existing);
                string id = existing == null ? "" : (string)existing.Attribute("id");
                string kind = existing == null ? (string)kinds.SelectedItem : existing.Name.LocalName;
                kinds.Visibility = existing == null ? Visibility.Visible : Visibility.Collapsed;
                string file = existing == null ? MapProject.Scene : sources.First(p => p.Value == existing.Document).Key;
                string cacheKey = file + "/" + kind + "/" + id;
                var others = sources.Where(p => p.Key != file).Select(p => p.Value);
                Func<bool> shared = () => incomplete || others.Any(i => LogicDraft.Uses(i,id).Any()) ||
                    objects.Count(n => (string)n.Attribute("id") == id) > 1;
                SceneFields fields;
                Func<string,string,string> read = (key, fallback) => existing == null ? fallback : (string)existing.Attribute(key) ?? fallback;
                if (!forms.TryGetValue(cacheKey, out fields))
                {
                    fields = forms[cacheKey] = new SceneFields();
                    var proposal = ObjectActions.FreeId(original, kind.ToLowerInvariant() + "1");
                    for(int i=2;targets.Contains(proposal);i++) proposal = kind.ToLowerInvariant()+i;
                    fields.Field("ID", id == "" ? proposal : id);
                    if (kind == "Counter" || kind == "Meter" || kind == "Timer")
                        fields.Limit(kind == "Timer" ? "Seconds" : "Maximum", read(kind == "Timer" ? "duration" : "max","1"));
                    if (kind == "Counter")
                    {
                        if (existing == null) fields.Field("On entry", "Off|Increment");
                        int count = 0;
                        var row = Ui.Grid("* Auto Auto", "34");
                        var value = Ui.Label("0", Ui.Accent, 13, true);
                        Ui.Put(row, value, 0, 0);
                        Ui.Put(row, B("Test +1", () =>
                        {
                            int max = Ui.Int(fields.Read("Maximum"), 1, Int32.MaxValue);
                            if (count < max) count++;
                            value.Text = count + " / " + max;
                        }, "Preview the increment without changing the map"), 1, 0);
                        Ui.Put(row, B("Reset", () => { count = 0; value.Text = "0"; }), 2, 0);
                        fields.Children.Add(row);
                    }
                    if (kind == "Switch") fields.Field("Initial", read("initial","false"), new[] { "false","true" });
                    if (kind == "On")
                    {
                        var action = existing == null ? null : existing.Elements().FirstOrDefault();
                        fields.Field("Event", read("event", "screen.enter"), signals);
                        fields.Field("Action", action == null ? "Increment" : action.Name.LocalName,
                            new[] { "Increment", "Decrement", "Toggle", "Reset", "Play", "Stop", "Start" });
                        fields.Field("Target", action == null ? "" : (string)action.Attribute("target") ?? "", targets);
                    }
                    if (kind == "Condition")
                    {
                        var parts = Regex.Match(read("when","player.grounded == true"), @"^(\S+)\s+(==|!=|>=|<=|>|<)\s+(.+)$");
                        fields.Field("Input", parts.Groups[1].Value, signals);
                        fields.Field("Compare", parts.Groups[2].Value, new[] { "==", "!=", ">=", "<=", ">", "<" });
                        fields.Field("Value", parts.Groups[3].Value);
                    }
                    if (kind == "Sequence") fields.Rows("Order", read("order","first,second").Replace(',',';'));
                    if (kind == "StateMachine")
                    {
                        fields.Field("Initial",read("initial","idle"));
                        fields.Rows("Transitions", existing == null ? "idle jump active;active land idle" :
                            string.Join(";",existing.Elements("State").SelectMany(s => s.Elements("Transition").Select(t =>
                            (string)s.Attribute("id") + " " + (string)t.Attribute("event") + " " + (string)t.Attribute("to")))));
                    }
                    if (kind == "Zone")
                    {
                        var gameplay = existing == null ? null : existing.Element("Gameplay");
                        var restriction = gameplay == null ? null : gameplay.Attributes().FirstOrDefault();
                        fields.Field("Disable", restriction == null ? "pause" : restriction.Name.LocalName, new[] { "pause","movement","jump","pickups","restart","npc" });
                        fields.Field("Rectangle",read("rect","0,0,64,64"));
                        fields.Children.Add(B("Use canvas selection", () =>
                        {
                            if (Doc.Selection == null || !Doc.Selection.Any(x => x)) throw new InvalidOperationException("Make a rectangular selection first.");
                            var cells = Enumerable.Range(0, Doc.Selection.Length).Where(i => Doc.Selection[i]).ToArray();
                            int left = cells.Min(i => i % 480), right = cells.Max(i => i % 480), top = cells.First()/480, bottom = cells.Last()/480;
                            ((TextBox)((Grid)fields.Children[2]).Children[1]).Text = String.Join(",", left, top, right-left+1, bottom-top+1);
                        }));
                    }
                    if (kind == "Animate" || kind == "Binding")
                    {
                        var pair = read("target","/opacity").Split('/');
                        fields.Field("Target", pair[0], targets);
                        fields.Field("Property", pair.Last(), SceneLogic.Properties);
                        if (kind == "Binding") fields.Field("Input", read("source","player.grounded"), signals);
                        else
                        {
                            fields.Field("Playback", read("playback", "once"), new[]{ "once","loop","pingpong" });
                            fields.Rows("Keys", existing == null ? "0 0;1 1" : String.Join(";", existing.Elements("Key").Select(k =>
                                (string)k.Attribute("time")+" "+(string)k.Attribute("value")+" "+(string)k.Attribute("easing"))));
                        }
                    }
                    if (id != "")
                    {
                        var sourceLine = Ui.Label(file, Ui.Muted);
                        sourceLine.ToolTip = file;
                        fields.Children.Add(sourceLine);
                        foreach (var dependency in sources.SelectMany(p => LogicDraft.Uses(p.Value, id).Select(a =>
                            "Used by " + ((string)a.Parent.AncestorsAndSelf().Attributes("id").FirstOrDefault() ?? a.Parent.Name.LocalName) + " · " + p.Key)).Distinct())
                        {
                            var text = Ui.Label(dependency, Ui.Muted);
                            text.ToolTip = dependency;
                            fields.Children.Add(text);
                        }
                    }
                }
                host.Child = null;
                if (fields.Parent is ScrollViewer) ((ScrollViewer)fields.Parent).Content = null;
                host.Child = Ui.Scroll(fields);
                string field = "";
                Func<XElement> build = () =>
                {
                    string op = fields.First("Compare", "Disable", "Playback", "Action");
                    string value = fields.First("Value", "Initial", "Order", "Rectangle", "Maximum", "Seconds");
                    string[] rows = fields.First("Keys", "Transitions").Split(';');
                    string target = fields.Read("Target");
                    field = "Target";
                    if ((kind == "Binding" || kind == "On" || kind == "Animate") && !targets.Contains(target))
                        throw new InvalidDataException("Choose a target defined in this scene.");
                    field = kind == "Zone" ? "Disable" : kind == "Condition" ? "Compare" : "Action";
                    if (kind == "On" && !new[] { "Increment", "Decrement", "Toggle", "Reset", "Play", "Stop", "Start" }.Contains(op))
                        throw new InvalidDataException("Choose a supported action.");
                    if (kind == "Zone" && !new[] { "pause","movement","jump","pickups","restart","npc" }.Contains(op))
                        throw new InvalidDataException("Choose a supported restriction.");
                    if (kind == "Condition" && !new[] { "==","!=",">=","<=",">","<" }.Contains(op))
                        throw new InvalidDataException("Choose a comparison.");
                    field = "Maximum";
                    if (kind == "Counter") Ui.Int(value, 1, Int32.MaxValue);
                    if (kind == "Timer" || kind == "Meter")
                    {
                        if (kind == "Timer") field = "Seconds";
                        if (SceneLogic.Number(value) <= 0) throw new InvalidDataException("Enter a positive limit.");
                    }
                    if (kind == "On")
                    {
                        field = "Target";
                        var matches = objects.Where(n => (string)n.Attribute("id") == target).ToArray();
                        if (matches.Length != 1) throw new InvalidDataException("Choose a single, unambiguous target.");
                        string type = matches[0].Name.LocalName;
                        if ((op == "Increment" || op == "Decrement") && !new[] { "Counter", "Progress", "Meter", "Accumulator" }.Contains(type) ||
                            op == "Toggle" && !new[] { "Flag", "Switch", "Latch" }.Contains(type))
                            throw new InvalidDataException(op + " doesn't apply to " + type + ".");
                    }
                    field = "Playback";
                    if (kind == "Animate" && !new[] {"once","loop","pingpong"}.Contains(op)) throw new InvalidDataException("Choose a playback mode.");
                    if (kind == "Animate" || kind == "Binding")
                    {
                        field = "Property";
                        if (!SceneLogic.Properties.Contains(fields.Read("Property")))
                            throw new InvalidDataException("Choose a property.");
                    }
                    if (kind == "Binding" || kind == "Condition")
                    {
                        field = "Input";
                        var input = fields.Read("Input");
                        if (input.Length == 0 || Regex.IsMatch(input, @"^[A-Za-z_][\w-]*$") &&
                            input != "true" && input != "false" && !signals.Contains(input))
                            throw new InvalidDataException("Choose a signal defined in this scene.");
                        if (kind == "Binding" && (input == "player.position" || input == "player.center") &&
                            new[] { "visible","enabled","opacity","radius","intensity","playing","frame","speed" }.Contains(fields.Read("Property")))
                            throw new InvalidDataException("This property needs a single value. Choose a scalar input.");
                    }
                    field = "ID";
                    if (!Regex.IsMatch(fields.Read("ID"), @"^[A-Za-z_][A-Za-z0-9_.-]{0,95}$"))
                        throw new InvalidDataException("Start the ID with a letter or underscore and leave out spaces.");
                    if (fields.Read("ID") != id && targets.Contains(fields.Read("ID"))) throw new InvalidDataException("That ID is already in use.");
                    switch (kind)
                    {
                        case "Animate": field = "Keys"; break;
                        case "Condition": field = "Value"; break;
                        case "On": field = "Event"; break;
                        case "Sequence": field = "Order"; break;
                        case "StateMachine": field = "Transitions"; break;
                        case "Zone": field = "Rectangle"; break;
                        case "Switch": field = "Initial"; break;
                    }
                    var result = SceneLogic.Build(kind, fields.Read("ID"), map.Screen, fields.First("Input","Event"), op, value, target, fields.Read("Property"), rows);
                    if (kind == "On" && existing == null && fields.Read("Event") == "screen.enter") result.SetAttributeValue("screen", map.Screen);
                    field = "";
                    return result;
                };
                Action check = () =>
                {
                    if (Doc != owner || snapshots.Any(p => !D.Texts.ContainsKey(p.Key) || p.Value != D.Texts[p.Key])) throw new IOException("The draft changed. Reopen Logic before applying.");
                    foreach (string source in snapshots.Keys)
                    {
                        var path = map.FileAt(source);
                        string baseline;
                        if (owner.Revisions.TryGetValue(path, out baseline) && Storage.Hash(path) != baseline)
                            throw new IOException(source + " changed on disk. Review the source before applying.");
                    }
                };
                Action<Action> validate = action =>
                {
                    field = "";
                    try { check(); action(); }
                    catch (Exception ex)
                    {
                        error.Text = (field == "" ? "" : field + " · ") + ex.GetBaseException().Message;
                        error.ToolTip = error.Text;
                        fields.FocusField(field);
                    }
                };
                actions.Children.Add(B(existing == null ? "Add" : "Apply", () => validate(() =>
                {
                    var next = build();
                    string key = (string)next.Attribute("id");
                    if (existing == null)
                    {
                        Change(d => map.SceneEdit(d, scene =>
                        {
                            scene.InsertLogic(next);
                            if (fields.Read("On entry") == "Increment")
                            {
                                var rule = LogicDraft.IncrementOnEntry(scene.Text, key, map.Screen);
                                for (int i = 2; targets.Contains((string)rule.Attribute("id")); i++)
                                    rule.SetAttributeValue("id", key + ".onEnter" + i);
                                scene.InsertLogic(rule);
                            }
                        }));
                    }
                    else
                    {
                        if (id != key)
                        {
                            if (shared()) throw new InvalidDataException("Resolve duplicate IDs and cross-file references in XML first.");
                            int count = LogicDraft.Uses(sources[file], id).Count();
                            if (MessageBox.Show(this, "Rename " + id + " to " + key + " and update " + count + " references?", "Rename", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                        }
                        var text = LogicDraft.Edit(snapshots[file], map.Screen, id, next);
                        if (text != snapshots[file]) Change(d => d.Texts[file] = text);
                    }
                    HideInspector();
                }), "Apply to the draft", true));
                if (existing != null)
                {
                    actions.Children.Add(B("Duplicate", () => validate(() =>
                    {
                        var copy = new XElement(existing);
                        string candidate = id + "Copy";
                        for (int i = 2; targets.Contains(candidate); i++) candidate = id + "Copy" + i;
                        copy.SetAttributeValue("id", candidate);
                        if (file == MapProject.Scene && existing.Parent == tree.Root) Change(d => map.SceneEdit(d, rule => rule.InsertLogic(copy)));
                        else
                        {
                            var doc = MapProject.Parse(snapshots[file]);
                            var prior = LogicDraft.Items(doc).Single(e => (string)e.Attribute("id") == id);
                            prior.AddAfterSelf(copy);
                            var text = (doc.Declaration == null ? "" : doc.Declaration.ToString()) + doc.ToString(SaveOptions.DisableFormatting);
                            Change(d => d.Texts[file] = text);
                        }
                        HideInspector();
                    })));
                    actions.Children.Add(B("Delete", () => validate(() =>
                    {
                        if (shared()) throw new InvalidDataException("Check duplicate IDs or cross-file references first.");
                        var text = LogicDraft.Edit(snapshots[file], map.Screen, id, null);
                        if (MessageBox.Show(this, "Remove " + id + " from the draft?", "Remove rule", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                        Change(d => d.Texts[file] = text);
                        HideInspector();
                    })));
                }
                actions.Children.Add(B("XML", () => OpenXml(file)));
            };
            Action filter = () =>
            {
                changing = true;
                entries.Clear();
                foreach (var item in candidates.OrderBy(e => LogicDraft.Scope(e) == map.Screen.ToString() ? 0 : LogicDraft.Scope(e) == "Shared" ? 1 : 2)
                    .ThenBy(LogicDraft.Scope).ThenBy(e => sources.First(p => p.Value == e.Document).Key))
                {
                    string file = sources.First(p => p.Value == item.Document).Key;
                    string label = LogicDraft.Scope(item) + "   /   " + (string)item.Attribute("id") + "   ·   " + item.Name.LocalName + (file == MapProject.Scene ? "" : "   ·   " + file);
                    if (label.IndexOf(filterBox.Text.Trim(),StringComparison.OrdinalIgnoreCase) >= 0)
                        entries[label] = item;
                }
                list.ItemsSource = new[] { "+ New rule" }.Concat(entries.Keys).ToArray();
                list.SelectedIndex = filterBox.Text != "" && entries.Count > 0 ? 1 : 0;
                changing = false;
                draw();
            };
            filterBox.TextChanged += (s,e) => filter();
            list.SelectionChanged += (s,e) => draw();
            kinds.SelectionChanged += (s,e) => draw();
            filter();
            ShowInspector("Scene logic   /   " + map.Screen, root);
        }
    }
}
