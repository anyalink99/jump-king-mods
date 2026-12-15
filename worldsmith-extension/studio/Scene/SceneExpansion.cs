using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using System.Globalization;
using System.Windows;
using System.Text.RegularExpressions;
using MegaMappingExpansion.Construction;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class ScenePreview
    {
        static IEnumerable<XElement> Library()
        {
            var assembly = typeof(ScenePreview).Assembly;
            foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("Studio.Recipe.", StringComparison.Ordinal)))
                using (var stream = assembly.GetManifestResourceStream(name))
                    foreach (var recipe in XElement.Load(stream).Elements("Recipe"))
                        yield return recipe;
        }

        static readonly XElement[] library = Library().ToArray();
        readonly List<XElement> expanded = new List<XElement>();
        readonly Dictionary<XElement, XElement> origins = new Dictionary<XElement, XElement>();
        readonly Dictionary<string, string> exports = new Dictionary<string, string>();
        readonly List<PreviewSpec> blockers = new List<PreviewSpec>();
        int budget = 8192;
        static readonly Regex argument = new Regex(@"\$\{([\w.-]+)\}");
        void Substitute(XElement node, IDictionary<string, string> args)
        {
            foreach (var attr in node.DescendantsAndSelf().Attributes())
            {
                string text = argument.Replace(attr.Value, match =>
                {
                    string value;
                    if (args.TryGetValue(match.Groups[1].Value, out value))
                        return value;
                    throw new FormatException("Missing parameter " + match.Groups[1].Value);
                });
                attr.Value = text.Replace("{screen}", map.Screen.ToString(CultureInfo.InvariantCulture));
            }
        }

        void Expand(XElement instance, int depth)
        {
            string key = (string)instance.Attribute("recipe") ?? "";
            XElement recipe;
            if (!definitions.TryGetValue("Recipe/" + key, out recipe))
            {
                Notes.Add("Unknown recipe " + key);
                return;
            }

            if (depth > 12 || (budget -= recipe.Descendants().Count()) < 0)
                throw new FormatException("Recipe expansion limit reached.");
            var args = new PreviewSpec();
            foreach (var parameter in recipe.Elements("Parameters").Elements("Param"))
                if (parameter.Attribute("default") != null)
                    args.Values[(string)parameter.Attribute("name")] = (string)parameter.Attribute("default");
            Fields(args, instance);
            string prefix = args.Text("id") + ".";
            var copy = new XElement(recipe);
            copy.Elements("Parameters").Remove();
            Substitute(copy, args.Values);
            foreach (var item in copy.Elements().Elements().Where(e => e.Parent.Name != "Exports" && e.Attribute("id") != null))
                item.SetAttributeValue("id", prefix + (string)item.Attribute("id"));
            foreach (var a in copy.Descendants().Attributes().Where(a => a.Value.Contains("@")))
                a.Value = Regex.Replace(a.Value, @"(^|;)@(?=[\w.-])", m => m.Groups[1].Value + prefix);
            foreach (var export in copy.Elements("Exports").Elements("Export"))
                exports[prefix + (string)export.Attribute("id")] = (string)export.Attribute("target");
            if (instance.Elements().Any(c => c.Name != "Arg"))
                Notes.Add(prefix + " Instance only accepts Arg children.");
            foreach (var asset in copy.Elements("Assets").Elements("Asset"))
                definitions["Asset/" + (string)asset.Attribute("id")] = asset;
            foreach (var component in copy.Elements("Components").Elements("Component"))
            {
                string id = (string)component.Attribute("id");
                definitions["Component/" + id] = component;
                XElement origin;
                origins[component] = origins.TryGetValue(instance, out origin) ? origin : instance;
            }

            expanded.Add(copy);
            foreach (var nested in copy.Elements("Instances").Elements("Instance"))
            {
                XElement origin;
                origins[nested] = origins.TryGetValue(instance, out origin) ? origin : instance;
                Expand(nested, depth + 1);
            }
        }

        IEnumerable<XElement> Placements(XElement group)
        {
            string key = (string)group.Attribute("template");
            if (key != null)
            {
                XElement template;
                if (!definitions.TryGetValue("RoomTemplate/" + key, out template))
                    Notes.Add("Unknown room template " + key);
                else
                {
                    var args = template.Elements("Param").ToDictionary(e => (string)e.Attribute("name"), e => (string)group.Attribute((string)e.Attribute("name")) ?? (string)e.Attribute("default") ?? "");
                    foreach (var element in template.Elements().Where(e => e.Name != "Param"))
                    {
                        var item = new XElement(element);
                        Substitute(item, args);
                        origins[item] = element;
                        yield return item;
                    }
                }
            }

            foreach (var child in group.Elements())
            {
                var item = child;
                if (item.DescendantsAndSelf().Attributes().Any(a => a.Value.Contains("{screen}")))
                {
                    item = new XElement(child);
                    foreach (var a in item.DescendantsAndSelf().Attributes())
                        a.Value = a.Value.Replace("{screen}", map.Screen.ToString(CultureInfo.InvariantCulture));
                    origins[item] = child;
                }

                if (item.Name == "Object")
                {
                    foreach (var part in item.Elements().Where(n => n.Name != "Variable" && n.Name != "On"))
                    {
                        var sub = new XElement(part);
                        string name = (string)item.Attribute("id") ?? "";
                        foreach (var a in sub.DescendantsAndSelf().Attributes())
                            a.Value = a.Value.Replace("self.", name + ".");
                        if (sub.Attribute("position") == null && item.Attribute("position") != null)
                            sub.SetAttributeValue("position", item.Attribute("position").Value);
                        origins[sub] = child;
                        yield return sub;
                    }
                }
                else
                    yield return item;
            }
        }

        sealed class Override
        {
            public PreviewSpec Owner;
            public string Name, Mode, Key, Before, Value, Source;
            public double Duration, Attack, Release;
            public int Priority;
        }

        readonly List<Override> overrides = new List<Override>();
        void BuildOverrides()
        {
            foreach (var effect in roots.Values.Concat(expanded).SelectMany(r => r.Elements("Effects").Elements("Effect")))
            {
                string key = (string)effect.Attribute("id");
                if (key == null)
                    continue;
                foreach (var change in effect.Elements("Set"))
                {
                    var path = ((string)change.Attribute("target") ?? "").Split('/');
                    if (path.Length != 2)
                        continue;
                    string target = Resolve(path[0]);
                    foreach (var spec in objects.Concat(controls.Values).Where(o => o.Id == target || o.Text("eventId") == target || o.Text("transform") == target || o.Text("material") == target))
                    {
                        string before;
                        spec.Values.TryGetValue(path[1], out before);
                        overrides.Add(new Override { Owner = spec, Name = path[1], Before = before, Key = key, Value = (string)change.Attribute("value") ?? "", Mode = (string)change.Attribute("mode") ?? "set", Source = (string)change.Attribute("source"), Duration = PreviewSpec.Number((string)effect.Attribute("duration")), Attack = PreviewSpec.Number((string)effect.Attribute("fadeIn")), Release = PreviewSpec.Number((string)effect.Attribute("fadeOut")), Priority = (int)PreviewSpec.Number((string)effect.Attribute("priority")) });
                    }
                }
            }

            overrides.Sort((a, b) => a.Priority.CompareTo(b.Priority));
        }

        void PreviewEffects(PreviewClock clock, Rect actor)
        {
            foreach (var item in overrides)
            {
                double time = clock.SinceEvent(item.Key);
                if (time < 0 || item.Duration > 0 && time >= item.Duration)
                    continue;
                double amount = item.Attack <= 0 ? 1 : Math.Min(1, time / item.Attack);
                if (item.Duration > 0 && item.Release > 0)
                    amount = Math.Min(amount, (item.Duration - time) / item.Release);
                var value = item.Value;
                if (!string.IsNullOrEmpty(item.Source))
                {
                    var signal = SignalAt(item.Source, clock.Now, actor, 0);
                    if (!signal.HasValue)
                    {
                        Notes.Add("Missing effect signal / " + item.Source);
                        continue;
                    }

                    value = signal.Value.X.ToString("R", CultureInfo.InvariantCulture);
                    if (item.Name == "position" || item.Name == "scale" || item.Name == "offset")
                        value += "," + signal.Value.Y.ToString("R", CultureInfo.InvariantCulture);
                }

                if (value.StartsWith("#") || value == "true" || value == "false")
                {
                    if (amount > .5)
                        item.Owner.Values[item.Name] = value;
                    continue;
                }

                var tokens = value.Split(',');
                var initial = item.Owner.Text(item.Name, item.Name == "scale" || item.Name == "opacity" || item.Name == "intensity" ? "1" : "0").Split(',');
                for (int i = 0; i < tokens.Length; i++)
                {
                    double a = PreviewSpec.Number(initial[i % initial.Length]), b = PreviewSpec.Number(tokens[i]);
                    if (item.Mode == "add")
                        b += a;
                    if (item.Mode == "multiply")
                        b *= a;
                    tokens[i] = (a + (b - a) * amount).ToString("R", CultureInfo.InvariantCulture);
                }

                item.Owner.Values[item.Name] = string.Join(",", tokens);
            }
        }

        string Resolve(string name)
        {
            string target;
            return name != null && exports.TryGetValue(name, out target) ? target : name;
        }
    }
}
