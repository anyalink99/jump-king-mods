using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace WorldsmithExtension.Studio
{
    internal sealed class SceneLayerItem
    {
        public string Role, Category, Label, Key;
        public CanvasObject Item;
    }

    internal sealed partial class ScenePreview
    {
        readonly List<SceneLayerItem> layers = new List<SceneLayerItem>();
        readonly Dictionary<string, List<PreviewSpec>> byPlacement = new Dictionary<string, List<PreviewSpec>>();
        public IEnumerable<SceneLayerItem> LayerItems { get { return layers; } }
        public Func<SceneLayerItem, bool> LayerVisible;

        static string Category(string kind)
        {
            switch (kind)
            {
                case "prop": return "Props";
                case "scrollingimage": return "Scrolling images";
                case "wall": return "Hidden walls";
                case "platform": return "Moving platforms";
                case "npc": return "NPCs";
                case "merchant": return "Merchants";
                case "raven": return "Ravens";
                case "message": return "Messages";
                case "item": return "World items";
                case "weather": return "Weather";
                case "earthquake": return "Screen shake";
                case "view": case "camera": return "Camera effects";
                case "layer": return "Layer controls";
                case "mesh": return "Meshes";
                case "sprite": return "Sprites";
                case "light": return "Lights";
                case "flashlight": return "Flashlights";
                case "darkness": return "Darkness";
                case "shadow": return "Shadows";
                case "occlusion": return "Light blockers";
                case "mirror": return "Mirrors";
                case "water": case "puddle": return "Water";
                case "emitter": case "particles": case "precipitation": return "Particles";
                case "audio": case "sound": case "audiozone": case "surfacesound": return "Audio";
                case "sensor": case "zone": case "area": return "Triggers";
                default: return kind.Length == 0 ? "Other" : char.ToUpperInvariant(kind[0]) + kind.Substring(1);
            }
        }

        void IndexLayers()
        {
            var entries = new Dictionary<string, SceneLayerItem>();
            foreach (var spec in objects.Concat(blockers).Concat(controls.Values))
            {
                var item = spec.Item;
                var id = (string)item.Element.Attribute("id");
                string path = id == null ? item.Key : item.Source + "#" + item.Element.Name.LocalName + "/" + id;
                string category = Category(spec.Kind);
                var role = spec.Pass < 20 ? "Background" : spec.Pass < 60 ? "Midground" : "Foreground";
                if (spec.Kind == "layer")
                {
                    switch (spec.Text("name").ToLowerInvariant())
                    {
                        case "background": role = "Background"; break;
                        case "foreground": role = "Foreground"; break;
                        default: role = "Midground"; break;
                    }
                }
                else if (spec.Kind == "occlusion") role = "Midground";

                // a platform has several rectangles. a single placement toggle owns all of them
                Func<string, SceneLayerItem> add = plane =>
                {
                    string key = plane + "/" + category + "/" + path;
                    SceneLayerItem entry;
                    if (entries.TryGetValue(key, out entry)) return entry;
                    string title = id ?? item.Id;
                    if (spec.Kind == "prop" || spec.Kind == "wall" || spec.Kind == "item" || spec.Kind == "raven")
                        title += "  " + spec.Native.X + ", " + spec.Native.Y;
                    if (spec.Kind == "scrollingimage") title += "  " + spec.Strip;
                    bool effect = spec.Kind == "weather" || spec.Kind == "earthquake" || spec.Kind == "layer" || spec.Kind == "occlusion" ||
                        spec.Kind == "platform" && spec.Flag("previewOnly");
                    entry = new SceneLayerItem { Role = plane, Category = category, Label = title, Key = key, Item = effect ? null : item };
                    entries.Add(key, entry);
                    layers.Add(entry);
                    return entry;
                };
                spec.Layer = add(role);
                // inherited scrolling layers can be drawn twice, on opposite sides of the player
                if (spec.Pass == 10 && spec.Flag("alsoForeground")) spec.FrontLayer = add("Foreground");
                List<PreviewSpec> members;
                if (!byPlacement.TryGetValue(item.Key, out members))
                    byPlacement[item.Key] = members = new List<PreviewSpec>();
                members.Add(spec);
            }
        }

        bool Visible(PreviewSpec spec, bool front = false)
        {
            return LayerVisible == null || LayerVisible(front && spec.FrontLayer != null ? spec.FrontLayer : spec.Layer);
        }

        public bool IsVisible(CanvasObject item)
        {
            List<PreviewSpec> members;
            return item != null && (LayerVisible == null || !byPlacement.TryGetValue(item.Key, out members) ||
                members.Any(s => Visible(s) || s.FrontLayer != null && Visible(s, true)));
        }

        void MergeBounds()
        {
            foreach (var item in Items)
            {
                var members = byPlacement[item.Key];
                if (members.Count == 1) continue;
                Rect bounds = Rect.Empty;
                foreach (var s in members) bounds.Union(s.Item.Bounds);
                item.Bounds = bounds;
            }
        }
    }
}
