using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;

namespace WorldsmithExtension.Studio
{
    internal sealed class Plane
    {
        public string Name, Mode = "Normal", Role = "", Group = "";
        // snapshots keep this key. two layers can have the same name
        internal string ViewKey = Guid.NewGuid().ToString("N");
        public bool Visible = true, Locked, AlphaLock;
        public bool[] Mask;
        public int Opacity = 255;
        public List<int[]> Cels = new List<int[]>();
        public List<CelStyle> Styles = new List<CelStyle>();
        public TileLinks Tiles;
        public Plane Copy()
        {
            var layer = (Plane)MemberwiseClone();
            layer.Cels = new List<int[]>(Cels);
            layer.Styles = new List<CelStyle>(Styles);
            return layer;
        }

        public override string ToString()
        {
            return Name;
        }
    }

    internal sealed partial class Drawing
    {
        public int W, H, Current, Frame, Grid = 8;
        public List<Plane> Layers = new List<Plane>();
        public List<int> Times = new List<int>
        {
            120
        };
        public List<string> Tags = new List<string>
        {
            ""
        };
        public List<int> Palette = new List<int>();
        public Dictionary<string, string> Texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        public string Recipe = "";
        public int Seed = 1;
        public bool Indexed;
        public int Resolve(int value)
        {
            return Indexed ? Palette[value] : value;
        }

        public int Closest(int color)
        {
            if (color >> 24 == 0)
                return 0;
            int match = 0, best = int.MaxValue;
            for (int i = 1; i < Palette.Count; i++)
            {
                int dist = 0;
                for (int bit = 0; bit < 32; bit += 8)
                {
                    int diff = ((color >> bit) & 255) - ((Palette[i] >> bit) & 255);
                    dist += diff * diff;
                }

                if (dist < best)
                {
                    match = i;
                    best = dist;
                    if (best == 0)
                        break;
                }
            }

            return match;
        }

        public void ColorMode(bool indexed)
        {
            if (indexed == Indexed)
                return;
            if (indexed)
            {
                var colors = Palette.Where(p => p >> 24 != 0).ToList();
                var seen = new HashSet<int>(colors);
                foreach (var cel in Layers.SelectMany(l => l.Cels).Distinct())
                    foreach (int pixel in cel)
                        if (pixel >> 24 != 0 && seen.Add(pixel))
                        {
                            colors.Add(pixel);
                            if (colors.Count > 255)
                                throw new InvalidOperationException("More than 255 colors. Quantize to a smaller palette before indexing.");
                        }

                if (colors.Count == 0)
                    colors.Add(unchecked((int)0xff000000));
                if (colors.Count > 255)
                    throw new InvalidOperationException("Keep up to 255 colors plus transparency.");
                colors.Insert(0, 0);
                Palette = colors;
            }

            var links = new Dictionary<int[], int[]>();
            var lookup = new Dictionary<int, int>();
            for (int i = Palette.Count - 1; i >= 0; i--)
                lookup[Palette[i]] = i;
            foreach (var l in Layers)
                for (int f = 0; f < Count; f++)
                {
                    var src = l.Cels[f];
                    int[] pixels;
                    if (!links.TryGetValue(src, out pixels))
                    {
                        pixels = new int[Size];
                        links[src] = pixels;
                        for (int i = 0; i < Size; i++)
                            pixels[i] = indexed ? (src[i] >> 24 == 0 ? 0 : lookup[src[i]]) : Palette[src[i]];
                    }

                    l.Cels[f] = pixels;
                }

            Indexed = indexed;
        }

        public int Count
        {
            get
            {
                return Times.Count;
            }
        }

        public Plane Layer
        {
            get
            {
                return Layers[Current];
            }
        }

        public int[] Pixels
        {
            get
            {
                return Layer.Cels[Frame];
            }
        }

        public int Size
        {
            get
            {
                return W * H;
            }
        }

        public Drawing(int w, int h)
        {
            Check(w, h, 1);
            W = w;
            H = h;
            Add("Layer 1", "");
        }

        public static void Check(int w, int h, long count)
        {
            if (w < 1 || h < 1 || w > 16384 || h > 16384 || count < 1 || count > 16384 || (long)w * h * count > 67108864)
                throw new InvalidDataException("This document exceeds the limit of 64 million editable pixels.");
        }

        public Plane Add(string name, string role)
        {
            Check(W, H, (Layers.Count + 1) * Count);
            var layer = new Plane
            {
                Name = name,
                Role = role
            };
            for (int i = 0; i < Count; i++)
            {
                layer.Cels.Add(new int[Size]);
                layer.Styles.Add(new CelStyle());
            }

            Current = Layers.Count;
            Layers.Add(layer);
            return layer;
        }

        public bool Same(Drawing other, bool artOnly = false)
        {
            if (other == this)
                return true;
            if (other == null || W != other.W || H != other.H || Recipe != other.Recipe || Seed != other.Seed || Indexed != other.Indexed || !Palette.SequenceEqual(other.Palette) || !Tags.SequenceEqual(other.Tags) || !Times.SequenceEqual(other.Times) || Layers.Count != other.Layers.Count)
                return false;
            if (!artOnly && (!Texts.All(p => other.Texts.ContainsKey(p.Key) && other.Texts[p.Key] == p.Value) || Texts.Count != other.Texts.Count || !Files.All(p => other.Files.ContainsKey(p.Key) && (p.Value == other.Files[p.Key] || p.Value.SequenceEqual(other.Files[p.Key]))) || Files.Count != other.Files.Count))
                return false;
            for (int i = 0; i < Layers.Count; i++)
            {
                var a = Layers[i];
                var b = other.Layers[i];
                if (artOnly && a.Role == "Collision" && b.Role == a.Role)
                    continue;
                if (!a.Styles.SequenceEqual(b.Styles) || !TileLinks.Same(a.Tiles, b.Tiles) || a.Name != b.Name || a.Role != b.Role || a.Mode != b.Mode || a.Group != b.Group || a.Visible != b.Visible || a.Opacity != b.Opacity || a.Locked != b.Locked || a.AlphaLock != b.AlphaLock || a.Mask != b.Mask && (a.Mask == null || b.Mask == null || !a.Mask.SequenceEqual(b.Mask)))
                    return false;
                var links = new Dictionary<int[], int[]>();
                var mapped = new HashSet<int[]>();
                for (int f = 0; f < Count; ++f)
                {
                    int[] l = a.Cels[f], r = b.Cels[f], found;
                    if (links.TryGetValue(l, out found))
                    {
                        if (r != found)
                            return false;
                        continue;
                    }

                    if (!mapped.Add(r) || l != r && !l.SequenceEqual(r))
                        return false;
                    links[l] = r;
                }
            }

            return true;
        }

        public Drawing Snapshot()
        {
            var next = (Drawing)MemberwiseClone();
            next.Layers = Layers.Select(l => l.Copy()).ToList();
            next.Times = new List<int>(Times);
            next.Tags = new List<string>(Tags);
            next.Palette = new List<int>(Palette);
            next.Files = new Dictionary<string, byte[]>(Files, StringComparer.OrdinalIgnoreCase);
            next.Texts = new Dictionary<string, string>(Texts, StringComparer.OrdinalIgnoreCase);
            return next;
        }

        // only the edited drawing is copied. linked frames stay linked inside the new revision
        public int[] Write()
        {
            if (Layer.Locked)
                throw new InvalidOperationException("Unlock the active layer before painting.");
            int[] old = Pixels, next = (int[])old.Clone();
            for (int f = 0; f < Count; f++)
                if (Layer.Cels[f] == old)
                    Layer.Cels[f] = next;
            return next;
        }

        public void InsertFrame(int kind)
        {
            Check(W, H, (Count + 1) * Layers.Count);
            foreach (var l in Layers)
            {
                l.Cels.Insert(Frame + 1, kind == 0 ? new int[Size] : kind == 1 ? (int[])l.Cels[Frame].Clone() : l.Cels[Frame]);
                l.Styles.Insert(Frame + 1, kind == 0 ? new CelStyle() : l.Styles[Frame]);
                if (l.Tiles != null)
                    l.Tiles = l.Tiles.FrameChange(Frame, kind);
            }

            Times.Insert(Frame + 1, Times[Frame]);
            Tags.Insert(Frame + 1, Tags[Frame]);
            Frame++;
        }

        public void RemoveFrame()
        {
            if (Count == 1)
                throw new InvalidOperationException("Keep at least one frame.");
            foreach (var l in Layers)
            {
                l.Cels.RemoveAt(Frame);
                l.Styles.RemoveAt(Frame);
                if (l.Tiles != null)
                    l.Tiles = l.Tiles.FrameChange(Frame, -1);
            }

            Times.RemoveAt(Frame);
            Tags.RemoveAt(Frame);
            Frame = Math.Min(Frame, Count - 1);
        }

        public void Resize(int w, int h, bool scale, bool center)
        {
            Check(w, h, Layers.Count * Count);
            RequireFreeGrid();
            for (int i = 0; i < Layers.Count; ++i)
                Bake(i);
            var converted = new Dictionary<int[], int[]>();
            foreach (var l in Layers)
                if (l.Mask != null)
                {
                    var mask = new bool[w * h];
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                        {
                            int u = scale ? x * W / w : x - (center ? (w - W) / 2 : 0), v = scale ? y * H / h : y - (center ? (h - H) / 2 : 0);
                            if (u >= 0 && v >= 0 && u < W && v < H)
                                mask[y * w + x] = l.Mask[v * W + u];
                        }

                    l.Mask = mask;
                }

            foreach (var l in Layers)
                for (int f = 0; f < Count; f++)
                {
                    int[] src = l.Cels[f], dst;
                    if (!converted.TryGetValue(src, out dst))
                    {
                        dst = new int[w * h];
                        for (int y = 0; y < h; y++)
                            for (int x = 0; x < w; x++)
                            {
                                int u = scale ? x * W / w : x - (center ? (w - W) / 2 : 0), v = scale ? y * H / h : y - (center ? (h - H) / 2 : 0);
                                if (u >= 0 && v >= 0 && u < W && v < H)
                                    dst[y * w + x] = src[v * W + u];
                            }

                        converted[src] = dst;
                    }

                    l.Cels[f] = dst;
                }

            W = w;
            H = h;
        }

        public static int Mix(int under, int over, int opacity, string mode)
        {
            int a = (int)((uint)over >> 24) * opacity / 255, b = (int)((uint)under >> 24);
            if (a == 0)
                return under;
            if (b == 0 || a == 255 && mode == "Normal")
                return (over & 0xffffff) | (a << 24);
            int rest = b * (255 - a) / 255, alpha = a + rest, result = alpha << 24;
            for (int k = 0; k < 24; k += 8)
            {
                int s = (over >> k) & 255, t = (under >> k) & 255, blend = s;
                if (mode == "Multiply")
                    blend = s * t / 255;
                else if (mode == "Screen")
                    blend = 255 - (255 - s) * (255 - t) / 255;
                else if (mode == "Add")
                    blend = Math.Min(s + t, 255);
                else if (mode == "Darken")
                    blend = Math.Min(s, t);
                else if (mode == "Lighten")
                    blend = Math.Max(s, t);
                else if (mode == "Overlay")
                    blend = t < 128 ? 2 * s * t / 255 : 255 - 2 * (255 - t) * (255 - s) / 255;
                s = (blend * b + s * (255 - b)) / 255;
                result |= ((s * a + t * rest) / alpha) << k;
            }

            return result;
        }

        public int[] Render(int frame, Func<Plane, bool> include)
        {
            var output = new int[Size];
            foreach (var l in Layers)
            {
                if (!l.Visible || !include(l))
                    continue;
                int[] src = Display(l, frame);
                for (int i = 0; i < src.Length; i++)
                    if (src[i] != 0)
                        output[i] = Mix(output[i], src[i], l.Opacity, l.Mode);
            }

            return output;
        }

        public int[] Art(int frame)
        {
            return Render(frame, l => l.Role != "Collision" && l.Role != "Reference");
        }
    }

    internal static class PackageArtwork
    {
        internal static string Layers(string png)
        {
            return Path.Combine(Path.GetDirectoryName(png), ".worldsmith-extension", "studio", "package-layers", Path.GetFileName(png) + ".wss");
        }

        internal static bool LayerFile(string path)
        {
            return path.EndsWith(".png.wss", StringComparison.OrdinalIgnoreCase) &&
                Path.GetDirectoryName(path).EndsWith(@"\.worldsmith-extension\studio\package-layers", StringComparison.OrdinalIgnoreCase);
        }

        internal static Document Open(string path)
        {
            if (LayerFile(path))
                return new Document(Storage.Open(path), null) { Title = Path.GetFileName(path), Saved = null };
            var doc = new Document(Storage.Open(path), path);
            if (!String.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase)) return doc;
            string layers = Layers(path);
            if (File.Exists(layers)) Files.RequirePhysicalPath(layers);
            doc.Watch(layers);
            if (doc.Revisions[layers] == "-") return doc;
            var source = Storage.Open(layers);
            if (source.Count != 1 || source.W != doc.Data.W || source.H != doc.Data.H ||
                !source.Art(0).SequenceEqual(doc.Data.Pixels))
                throw new IOException("The PNG and its editable layers differ. Open the layers separately or move them aside before reopening the PNG.\n" + layers);
            doc.Data = doc.Saved = source;
            return doc;
        }

        internal static bool Paired(Document doc)
        {
            if (doc.Map || !String.Equals(Path.GetExtension(doc.Path), ".png", StringComparison.OrdinalIgnoreCase)) return false;
            string revision;
            return doc.PackageFolder != null || doc.Revisions.TryGetValue(Layers(doc.Path), out revision) && revision != "-";
        }

        internal static void Save(Document doc, bool flat = false)
        {
            var d = doc.Data;
            if (d.Count != 1)
                throw new IOException("A project PNG needs one frame. Save a separate Studio drawing or export the animation as a sheet.");
            string layers = Layers(doc.Path);
            Files.RequirePhysicalPath(doc.Path);
            Files.RequirePhysicalPath(layers);
            // one journal for both files. a conflict in either must leave the other alone
            var files = new Dictionary<string, byte[]> { { doc.Path, Storage.Png(d.W, d.H, flat ? d.Pixels : d.Art(0)) } };
            if (!flat || doc.Revisions[layers] != "-") files[layers] = Storage.Encode(d);
            else if (File.Exists(layers)) throw new IOException("New layers were added outside this tab. Reopen the project PNG before saving.");
            Storage.Save(doc, files);
        }
    }

    internal sealed class Document
    {
        public Drawing Data, Saved;
        public string Path, Recovery, Title;
        internal string PackageFolder, PackageKind;
        public NativeObject SheetSource;
        public MapProject Project;
        public ProjectSession Session;
        public bool LocalDirty
        {
            get
            {
                return Session == null ? !Data.Same(Saved) : Session.OwnChanges(this);
            }
        }

        public string Target = "", LastArt = "Midground";
        public readonly HashSet<string> Toggle = new HashSet<string>();
        internal LayerDisplay Display
        {
            get { return Session == null ? null : Session.Display; }
        }
        public bool Filtered { get { return Toggle.Count != 0 || Display != null && Display.Hidden.Count != 0; } }
        internal bool LayerOn(Plane layer)
        {
            return layer.Visible ^ Toggle.Contains(layer.ViewKey);
        }

        public bool IsVisible(Plane layer)
        {
            return LayerOn(layer) && (Display == null || Display.On(layer.Role));
        }

        public readonly Dictionary<string, string> Revisions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public bool Dirty
        {
            get
            {
                return Session != null ? Session.Dirty : LocalDirty;
            }
        }

        public bool Map
        {
            get
            {
                return Project != null;
            }
        }

        public string Caption
        {
            get
            {
                return (Title ?? "Untitled") + (Dirty ? " *" : "");
            }
        }

        public double Zoom, PanX, PanY;
        public bool AutoFit;
        public bool[] Selection;
        public readonly List<Drawing> Past = new List<Drawing>(), Future = new List<Drawing>();
        public Document(Drawing data, string path)
        {
            Data = Saved = data;
            Path = path;
            Title = path == null ? "Untitled" : System.IO.Path.GetFileName(path);
            Recovery = System.IO.Path.Combine(Storage.Home, "Recovery", Guid.NewGuid().ToString("N") + ".wss");
            if (path != null)
                Watch(path);
        }

        public void Watch(string path)
        {
            if (!Revisions.ContainsKey(path))
                Revisions[path] = Storage.Hash(path);
        }

        public void Commit(Drawing previous)
        {
            TileLinks.Propagate(previous, Data);
            if (Data.Same(previous))
            {
                Data = previous;
                return;
            }

            if (Session != null)
            {
                Session.Record(this, previous);
                return;
            }

            Past.Add(previous);
            Future.Clear();
            long budget = 48000000;
            var seen = new HashSet<int[]>();
            for (int i = Past.Count - 1; i >= 0; i--)
            {
                foreach (var layer in Past[i].Layers)
                    foreach (var image in layer.Cels)
                        if (seen.Add(image))
                            budget -= image.Length;
                if ((budget < 0 || Past.Count - i > 100) && i < Past.Count - 1)
                {
                    Past.RemoveRange(0, i + 1);
                    break;
                }
            }
        }

        public void Edit(Action<Drawing> action)
        {
            var updated = Data.Snapshot();
            action(updated);
            var previous = Data;
            Data = updated;
            Commit(previous);
        }

        public void Undo(bool redo)
        {
            if (Session != null)
            {
                Session.Undo(redo);
                return;
            }

            var src = redo ? Future : Past;
            var dest = redo ? Past : Future;
            if (src.Count == 0)
                return;
            dest.Add(Data);
            Data = src.Last();
            src.RemoveAt(src.Count - 1);
            Selection = null;
        }
    }
}
