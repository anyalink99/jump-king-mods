using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;

namespace WorldsmithExtension.Studio
{
    internal sealed class SurfaceRecipe
    {
        internal static readonly string[] Patterns =
        {
            "Brick",
            "Panel",
            "Stone",
            "Flat",
            "Remove"
        };
        internal int Color = -1, Seed = 1, Base = Ui.Rgb("#6B6678"), Shadow = Ui.Rgb("#423F50"), Edge = Ui.Rgb("#B2ABC2");
        internal string Pattern = "Brick";
        internal static Dictionary<int, SurfaceRecipe> Read(Drawing d)
        {
            var rules = new Dictionary<int, SurfaceRecipe>();
            if (string.IsNullOrEmpty(d.Recipe))
                return rules;
            if (Patterns.Contains(d.Recipe))
            {
                rules[-1] = new SurfaceRecipe
                {
                    Pattern = d.Recipe,
                    Seed = d.Seed
                };
                return rules;
            }

            if (!d.Recipe.StartsWith("surface/1|", StringComparison.Ordinal))
                throw new InvalidDataException("Unknown surface recipe format.");
            foreach (string rule in d.Recipe.Split('|').Skip(1))
            {
                var fields = rule.Split(',');
                if (fields.Length != 6 || !Patterns.Contains(fields[1]))
                    throw new InvalidDataException("Invalid material rule.");
                var r = new SurfaceRecipe
                {
                    Color = Ui.Int(fields[0], -1, 0xffffff),
                    Pattern = fields[1],
                    Seed = int.Parse(fields[2]),
                    Base = Ui.Rgb(fields[3]),
                    Shadow = Ui.Rgb(fields[4]),
                    Edge = Ui.Rgb(fields[5])
                };
                rules.Add(r.Color, r);
            }

            return rules;
        }

        private string Encode()
        {
            return string.Join(",", Color, Pattern, Seed, Ui.Hex(Base), Ui.Hex(Shadow), Ui.Hex(Edge));
        }

        internal static int[] Cells(Drawing d)
        {
            var layer = d.Layers.FirstOrDefault(l => l.Role == "Collision");
            if (layer == null)
                throw new InvalidOperationException("No collision in this room.");
            return layer.Cels[0];
        }

        internal static Plane Generated(Drawing d)
        {
            return d.Layers.FirstOrDefault(l => l.Group == "@surface");
        }

        internal static void Paint(Drawing d, SurfaceRecipe rule, int number, Func<int, int, bool> neighbor, Func<int, int, bool> area, int step = 1)
        {
            var cells = Cells(d);
            string shapes;
            d.Texts.TryGetValue(MapProject.Slopes, out shapes);
            int[] contour = step > 1 && (!string.IsNullOrEmpty(shapes) || cells.Any(p => (p & 0xffffff) == 0xff0000)) ? TerrainInk.Build(cells, step, "Surface", shapes, neighbor) : cells;
            var rules = Read(d);
            if (rule != null)
            {
                if (rule.Pattern == "Remove")
                    rules.Remove(rule.Color);
                else
                    rules[rule.Color] = rule;
            }

            var layer = Generated(d);
            if (layer == null && rules.Count == 0)
                return;
            var target = d.Layer;
            if (layer == null)
            {
                layer = d.Add("Surface", "Midground");
                layer.Group = "@surface";
                d.Layers.Remove(layer);
                int at = d.Layers.FindIndex(l => l.Role == "Midground");
                d.Layers.Insert(Math.Max(0, at), layer);
            }

            // the generated pass stays below hand-painted midground. never flatten a retouch
            layer.Locked = true;
            if (target == layer || target.Role == "Collision")
                target = d.Layers.LastOrDefault(l => l != layer && l.Role == "Midground" && !l.Locked) ?? target;
            d.Current = d.Layers.IndexOf(target);
            int[] old = layer.Cels[0];
            int[] pixels = null;
            bool configured = rules.Count != 0;
            string recipe = configured ? "surface/1|" + string.Join("|", rules.OrderBy(p => p.Key).Select(p => p.Value.Encode())) : "";
            if (d.Recipe != recipe && rule != null && rule.Pattern != "Remove")
                d.Seed = rule.Seed;
            d.Recipe = recipe;
            SurfaceRecipe fallback;
            rules.TryGetValue(-1, out fallback);
            int shift = (4096 - number) * 360;
            for (int y = 0; y < 360; y++)
                for (int x = 0; x < 480; x++)
                {
                    if (area != null && !area(x, y))
                        continue;
                    int i = y * 480 + x, c = cells[i], next = 0;
                    if (configured && !TerrainInk.Empty(c) && !TerrainInk.Empty(contour[i]))
                    {
                        SurfaceRecipe paint;
                        if (!rules.TryGetValue(c & 0xffffff, out paint))
                            paint = fallback;
                        if (paint != null)
                        {
                            bool above = y > 0 ? !TerrainInk.Empty(contour[i - 480]) : neighbor != null && neighbor(x, -1);
                            bool left = x > 0 ? !TerrainInk.Empty(contour[i - 1]) : neighbor != null && neighbor(-1, y);
                            bool right = x < 479 ? !TerrainInk.Empty(contour[i + 1]) : neighbor != null && neighbor(480, y);
                            next = paint.Pixel(x, y + shift, above, left && right);
                        }
                    }

                    if (next == old[i])
                        continue;
                    if (pixels == null)
                        layer.Cels[0] = pixels = (int[])old.Clone();
                    pixels[i] = next;
                }
        }

        private int Pixel(int x, int y, bool above, bool sides)
        {
            if (!above)
                return Edge;
            if (Pattern == "Flat")
                return Base;
            int hash = unchecked((x * 73856093 ^ y * 19349663 ^ Seed * 83492791) * 16777619);
            bool mortar = Pattern == "Brick" ? y % 6 == 0 || (x + (y / 6 % 2) * 6) % 12 == 0 : Pattern == "Panel" && (x % 16 == 0 || y % 16 == 0);
            return !sides || mortar || (hash & 31) < 4 ? Shadow : Base;
        }
    }

    internal sealed class SurfacePreview
    {
        internal sealed class Change
        {
            internal Document Owner;
            internal Drawing Before, After;
            internal int Count;
            internal int[] Changes()
            {
                var before = SurfaceRecipe.Generated(Before);
                var after = SurfaceRecipe.Generated(After);
                int[] diff = new int[480 * 360];
                for (int i = 0; i < diff.Length; i++)
                {
                    int a = before == null ? 0 : before.Cels[0][i], b = after == null ? 0 : after.Cels[0][i];
                    if (a != b)
                        diff[i] = b == 0 ? Ui.Rgb("#ED596D") : b;
                }

                return diff;
            }
        }

        private readonly ProjectSession session;
        private readonly long revision;
        internal readonly List<Change> Rooms = new List<Change>();
        internal SurfacePreview(Document owner, SurfaceRecipe rule, string scope)
        {
            session = owner.Session;
            revision = session.Revision;
            if (owner.Project.Provider)
                throw new InvalidOperationException("Generated surfaces belong to the project renderer.");
            Prepare(owner, rule, null);
            if (scope == "Room")
                return;
            var near = Neighbors(owner);
            foreach (var other in near.Values.Distinct())
            {
                if (other == owner)
                    continue;
                if (scope == "Neighbors")
                    Prepare(other, rule, null);
                else if (SurfaceRecipe.Generated(other.Data) != null)
                {
                    bool below = other.Project.Screen + 1 == owner.Project.Screen;
                    bool left = near.ContainsKey("left") && near["left"] == other;
                    bool right = near.ContainsKey("right") && near["right"] == other;
                    if (below || left || right)
                        Prepare(other, null, (x, y) => below && y == 0 || left && x == 479 || right && x == 0);
                }
            }
        }

        private Dictionary<string, Document> Neighbors(Document doc)
        {
            int id = doc.Project.Screen;
            var result = new Dictionary<string, Document>();
            if (id < doc.Project.Count)
                result["up"] = session.Room(id + 1);
            if (id > 1)
                result["down"] = session.Room(id - 1);
            var links = doc.Project.Layout.Links;
            foreach (var edge in links.Where(l => l.Item1 == id))
                if (links.Any(l => l.Item1 == edge.Item3 && l.Item2 != edge.Item2 && l.Item3 == id))
                    result[edge.Item2] = session.Room(edge.Item3);
            return result;
        }

        private void Prepare(Document doc, SurfaceRecipe rule, Func<int, int, bool> area)
        {
            var neighbors = Neighbors(doc).ToDictionary(p => p.Key, p => SurfaceRecipe.Cells(p.Value.Data));
            var change = new Change
            {
                Owner = doc,
                Before = doc.Data,
                After = doc.Data.Snapshot()
            };
            SurfaceRecipe.Paint(change.After, rule, doc.Project.Screen, (x, y) =>
            {
                int[] pixels;
                string edge = y < 0 ? "up" : y >= 360 ? "down" : x < 0 ? "left" : "right";
                return neighbors.TryGetValue(edge, out pixels) && !TerrainInk.Empty(pixels[((y + 360) % 360) * 480 + (x + 480) % 480]);
            }, area, doc.Project.Step);
            change.Count = change.Changes().Count(p => p != 0);
            Rooms.Add(change);
        }

        internal void Apply()
        {
            if (session.Revision != revision || Rooms.Any(r => r.Owner.Data != r.Before))
                throw new InvalidOperationException("The room changed. Refresh the preview first.");
            using (session.Gesture())
                foreach (var change in Rooms)
                {
                    if (change.After.Same(change.Before))
                        continue;
                    change.Owner.Data = change.After;
                    change.Owner.Commit(change.Before);
                }
        }
    }
}
