using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldsmithExtension.Studio
{
    // the whole project shares pass and category switches. individual placements belong to one room
    internal sealed class LayerDisplay
    {
        public readonly HashSet<string> Hidden = new HashSet<string>();
        public readonly HashSet<string> Fold = new HashSet<string>();
        public bool ShowObjects = true;
        public double Scroll;
        public bool On(string key) { return !Hidden.Contains(key); }
        public void Toggle(string key)
        {
            if (!Hidden.Add(key)) Hidden.Remove(key);
        }

        public Func<SceneLayerItem, bool> Filter(int screen)
        {
            string room = screen + "/";
            return item => ShowObjects && (item == null || Hidden.Count == 0 || On(item.Role) &&
                On(item.Role + "/" + item.Category) && On(room + item.Key));
        }
    }

    internal sealed partial class Drawing
    {
        public string FreshName(string name, string role)
        {
            var names = new HashSet<string>(Layers.Where(l => l.Role == role).Select(l => l.Name), StringComparer.OrdinalIgnoreCase);
            if (!names.Contains(name)) return name;
            int n = 2;
            while (names.Contains(name + " " + n)) n++;
            return name + " " + n;
        }

        public void InsertArt(string role)
        {
            if (!MapProject.Roles.Contains(role)) throw new InvalidOperationException("Choose an artwork folder.");
            int index = Layers.FindLastIndex(l => l.Role == role);
            if (index < 0) throw new InvalidOperationException("Missing artwork folder.");
            var next = Add(FreshName("Layer", role), role);
            Layers.Remove(next);
            Layers.Insert(Current = index + 1, next);
        }

        public void MoveArt(int index, string role, int above = -1, bool below = false)
        {
            var layer = Layers[index];
            if (!MapProject.Roles.Contains(role) || !MapProject.Roles.Contains(layer.Role) || layer.Locked || layer.Group == "@surface")
                throw new InvalidOperationException("Choose an unlocked artwork layer. Generated surfaces stay in their own pass.");
            if (above == index) return;
            if (above < 0 && layer.Role == role && index == Layers.FindLastIndex(l => l.Role == role)) return;
            var target = above < 0 ? null : Layers[above];
            if (target != null && target.Role != role) throw new InvalidOperationException("Choose a layer in the destination folder.");
            string oldRole = layer.Role;
            if (role != oldRole && Layers.Count(l => l.Role == oldRole) == 1)
            {
                // an empty pass still has to replace the old PNG on the next save
                var empty = Add(oldRole, oldRole);
                Layers.Remove(empty);
                Layers.Insert(index, empty);
            }
            Layers.Remove(layer);
            int slot = target == null ? Layers.FindLastIndex(l => l.Role == role) : Layers.IndexOf(target);
            if (role != oldRole)
            {
                if (layer.Name == oldRole) layer.Name = oldRole + " art";
                layer.Name = FreshName(layer.Name, role);
            }
            layer.Role = role;
            Layers.Insert(Current = slot + (target != null && below ? 0 : 1), layer);
        }
    }

    internal sealed partial class Shell
    {
        void ResetLayerFilters()
        {
            Doc.Toggle.Clear();
            if (Doc.Display == null) return;
            Doc.Display.Hidden.Clear();
            foreach (var doc in Doc.Session.Loaded) doc.Toggle.Clear();
            View.ShowObjects = true;
            View.RefreshLayers();
        }

        void ResetLayers()
        {
            ResetLayerFilters();
            Update();
        }
    }
}
