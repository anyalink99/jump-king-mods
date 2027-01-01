using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WorldsmithExtension.Studio
{
    internal sealed class SceneObject
    {
        public string Id, Source, Kind;
        public XElement Element, Pose;
        public string PoseFile;
        public XElement Guide;
        public static string Field(XElement e, string name)
        {
            var node = e.Elements().FirstOrDefault(n => (n.Name == "Value" || n.Name == "Arg") && (string)n.Attribute("name") == name);
            return (string)e.Attribute(name) ?? (node == null ? null : (string)node.Attribute("value"));
        }
    }

    internal sealed partial class SceneIndex
    {
        public readonly List<SceneObject> Items = new List<SceneObject>();
        public readonly Dictionary<string, string> Recipes = new Dictionary<string, string>();
        readonly Dictionary<string, string> source = new Dictionary<string, string>();
        public bool Current(Drawing d)
        {
            return d.Texts.Count == source.Count && d.Texts.All(p => source.ContainsKey(p.Key) && source[p.Key] == p.Value);
        }

        internal static bool Includes(string numbers, int screen)
        {
            if (numbers == null)
                return false;
            foreach (string token in numbers.Split(',', ';'))
            {
                int a, b;
                var bits = token.Split('-');
                if (int.TryParse(bits[0], out a) && (a == screen || bits.Length == 2 && int.TryParse(bits[1], out b) && screen >= a && screen <= b))
                    return true;
            }

            return false;
        }

        public SceneIndex(Drawing d, int number,SceneIndex previous=null)
        {
            var nodes = new List<SceneObject>();
            var byId = new Dictionary<string, SceneObject>();
            ReadGraph(d,previous);
            foreach (var pair in Active)
            {
                var root = pair.Value;
                foreach (var screen in root.Elements("Screens").Where(s => Includes((string)s.Attribute("numbers"), number)))
                {
                    foreach (var light in screen.Elements("Light").Where(l => l.Attribute("id") == null))
                    {
                        var preset = root.Elements("Presets").Elements("Light").FirstOrDefault(p => (string)p.Attribute("id") == (string)light.Attribute("preset"));
                        if (preset == null)
                            continue;
                        var guide = new XElement("Guide", new XAttribute("kind", "light"), preset.Attributes());
                        foreach (var a in light.Attributes())
                            guide.SetAttributeValue(a.Name, a.Value);
                        Items.Add(new SceneObject { Id = (string)preset.Attribute("id") + "   " + (string)light.Attribute("position"), Kind = "light", Source = pair.Key, PoseFile = pair.Key, Pose = preset, Element = preset, Guide = guide });
                    }
                }

                foreach (var e in root.Descendants().Where(n => n.Attribute("id") != null && !n.Ancestors("Recipe").Any()))
                {
                    string id = (string)e.Attribute("id");
                    if (e.Name == "Recipe")
                    {
                        Recipes[id] = pair.Key;
                        continue;
                    }

                    var obj = new SceneObject
                    {
                        Id = id,
                        Element = e,
                        Source = pair.Key,
                        PoseFile = pair.Key,
                        Kind = (string)e.Attribute("kind") ?? (string)e.Attribute("recipe") ?? e.Name.LocalName
                    };
                    byId[id] = obj;
                    nodes.Add(obj);
                }
            }

            foreach (var item in nodes)
            {
                var e = item.Element;
                var pose = e;
                SceneObject other;
                string reference = SceneObject.Field(e, "transform");
                if (reference != null && byId.TryGetValue(reference, out other))
                {
                    pose = other.Element;
                    item.PoseFile = other.Source;
                }

                item.Pose = pose;
                var parent = e.Parent;
                if (parent.Name == "Screen" && item.Source == MapProject.Scene)
                    continue;
                string screen = SceneObject.Field(pose, "screen") ?? SceneObject.Field(e, "screen") ?? (string)parent.Attribute("number") ?? (string)parent.Attribute("numbers");
                if (!Includes(screen, number) || item.Kind == "transform")
                    continue;
                var guide = new XElement("Guide", new XAttribute("kind", item.Kind));
                foreach (string field in new[]
                {
                    "radius",
                    "intensity",
                    "color",
                    "rect",
                    "position",
                    "size"
                }

                )
                {
                    var value = SceneObject.Field(e, field) ?? SceneObject.Field(pose, field);
                    if (value != null)
                        guide.SetAttributeValue(field, value);
                }

                if (guide.Attribute("position") == null)
                    guide.SetAttributeValue("position", SceneObject.Field(e, "origin"));
                item.Guide = guide;
                Items.Add(item);
            }
        }

        public static void Replace(Drawing d, string key, XElement original, XElement updated)
        {
            var xml = MapProject.Parse(d.Texts[key]);
            var matches = xml.Descendants(original.Name).Where(e => (string)e.Attribute("id") == (string)original.Attribute("id") && XNode.DeepEquals(e, original)).ToArray();
            if (matches.Length != 1)
                throw new IOException("This ID is ambiguous or has changed. Open the source file to edit it.");
            matches[0].ReplaceWith(updated);
            d.Texts[key] = xml.ToString(SaveOptions.DisableFormatting);
        }
    }

    internal sealed partial class ScenePreview
    {
        internal static IEnumerable<XElement> RecipeLibrary
        {
            get
            {
                return library;
            }
        }
    }

    internal sealed partial class Shell
    {
        void SourceItem(SceneObject item)
        {
            var direct = new CanvasObject
            {
                Source = item.Source,
                Element = item.Element,
                Id = item.Id,
                Kind = item.Kind
            };
            var model = View.Objects.FirstOrDefault(e => e.Key == direct.Key);
            if (model != null)
                View.Select(model, false);
            else
                PlacementFields(direct);
        }

        internal static void AddInstance(Drawing d, XElement recipe, string id, Func<string, string> read, int count = 4096)
        {
            var xml = MapProject.Parse(d.Texts[MapProject.Scene]);
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"^[A-Za-z_][A-Za-z0-9_.-]{0,95}$") || xml.Descendants().Attributes("id").Any(a => a.Value == id))
                throw new InvalidDataException("Choose a unique instance ID without spaces.");
            var instances = xml.Root.Element("Instances");
            if (instances == null)
            {
                instances = new XElement("Instances");
                xml.Root.Add(instances);
            }

            var item = new XElement("Instance", new XAttribute("id", id), new XAttribute("recipe", (string)recipe.Attribute("id")));
            var screens = new SortedSet<int>();
            foreach (var parameter in recipe.Elements("Parameters").Elements("Param"))
            {
                string name = (string)parameter.Attribute("name"), value = read(name);
                if (value == "" && parameter.Attribute("default") == null)
                    throw new InvalidDataException("Supply " + name + ".");
                if (name == "screen" && value != "")
                {
                    foreach (string span in value.Split(','))
                    {
                        var parts = span.Split('-');
                        if (parts.Length > 2)
                            throw new InvalidDataException("Use screen numbers or ranges.");
                        int first = Ui.Int(parts[0], 1, count);
                        int last = parts.Length == 1 ? first : Ui.Int(parts[1], first, count);
                        for (int n = first; n <= last; n++)
                            screens.Add(n);
                    }

                    continue;
                }

                if (value == (string)parameter.Attribute("default") && name != "position" && name != "origin")
                    continue;
                item.Add(new XElement("Arg", new XAttribute("name", name), new XAttribute("value", value)));
            }

            if (screens.Count == 0)
                instances.Add(item);
            else
            {
                var ids = new HashSet<string>(xml.Descendants().Attributes("id").Select(a => a.Value));
                foreach (int screen in screens)
                {
                    var copy = new XElement(item);
                    string key = screens.Count == 1 ? id : id + "_" + screen;
                    if (key.Length > 96 || !ids.Add(key))
                        throw new InvalidDataException("Choose another ID for " + key + ".");
                    copy.SetAttributeValue("id", key);
                    copy.Add(new XElement("Arg", new XAttribute("name", "screen"), new XAttribute("value", screen)));
                    instances.Add(copy);
                }
            }

            d.Texts[MapProject.Scene] = xml.ToString(SaveOptions.DisableFormatting);
        }

        void Slope()
        {
            RequireMap();
            Editable();
            if (!Doc.Project.Layout.Pixel)
                throw new InvalidOperationException("Explicit contact shapes require an MME pixel layout. On standard maps, paint red slope cells with adjoining solid blocks.");
            var v = Ui.Ask(this, "MME slope brush", "New alias RGB", "#FA79BE", "Source block RGB", Ui.Hex(Paint.Color), "Face", "TopLeft|TopRight|BottomLeft|BottomRight");
            if (v == null)
                return;
            string alias = Ui.Hex(Ui.Rgb(v[0])), src = Ui.Hex(Ui.Rgb(v[1]));
            if (alias == src || alias == "#FF00FF" || library.Value.Any(line => line.StartsWith(alias + " ")))
                throw new InvalidDataException("Choose a free color for the slope alias.");
            Change(d =>
            {
                var doc = MapProject.Parse(d.Texts[MapProject.Slopes]);
                if (doc.Root.Elements("Slope").Any(e => string.Equals((string)e.Attribute("color"), alias, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("The alias already exists. Select its color with the picker.");
                doc.Root.Add(new XElement("Slope", new XAttribute("color", alias), new XAttribute("source", src), new XAttribute("shape", v[2])));
                d.Texts[MapProject.Slopes] = doc.ToString(SaveOptions.DisableFormatting);
            });
            Mode("Terrain");
            SetColor(Ui.Rgb(alias));
        }
    }
}
