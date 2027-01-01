using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Globalization;
using MegaMappingExpansion.Construction;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class ScenePreview
    {
        readonly Dictionary<PreviewSpec, PreviewLight> beams = new Dictionary<PreviewSpec, PreviewLight>();
        readonly Dictionary<string, DrawingGroup> captures = new Dictionary<string, DrawingGroup>();
        readonly Dictionary<string, int[]> masks = new Dictionary<string, int[]>();
        readonly HashSet<string> required = new HashSet<string>();
        static Brush guideFill
        {
            get
            {
                return Ui.Brush("#62CBBE");
            }
        }

        static Brush guideDetail
        {
            get
            {
                return Ui.Brush("#15444B");
            }
        }

        static bool Selects(PreviewSpec item, string token)
        {
            if (token.StartsWith("tag:", StringComparison.Ordinal))
                return item.Text("tags").Split(';', ',', ' ').Contains(token.Substring(4));
            string id = item.Text("eventId");
            if (item.Id == token || id != "" && id == token) return true;
            if (item.Kind == "sprite") return token == "sprite:" + item.Id;
            if (item.Kind == "platform") return token == "platform:" + item.Id;
            // aggregate selectors only include placements with an MME controller
            if (id == "") return false;
            switch (item.Kind)
            {
                case "prop": return token == "prop:" + id || token == "propType:" + item.Id || token == "native.props";
                case "scrollingimage": return token == "scroll:" + id || token == "native.scrollingImages";
                case "wall": return token == "wall:" + id || token == "native.hiddenWalls";
                case "npc": case "merchant": return token == "actor:npc." + id || token == "npc:" + id;
                case "item": return token == "item:" + id;
                default: return false;
            }
        }

        void Record(DrawingContext destination, string[] keys, Action<DrawingContext> draw)
        {
            if (keys.Length == 0)
            {
                draw(destination);
                return;
            }

            var group = new DrawingGroup();
            using (var g = group.Open())
                draw(g);
            destination.DrawDrawing(group);
            foreach (string k in keys)
            {
                DrawingGroup list;
                if (!captures.TryGetValue(k, out list))
                    captures[k] = list = new DrawingGroup();
                list.Children.Add(group);
            }
        }

        Point Position(PreviewSpec s, Rect actor)
        {
            string follow = s.Text("follow", s.Text("attachment"));
            var p = s.XY("position");
            if (follow != "" && (follow.StartsWith("actor:player", StringComparison.Ordinal) || follow.StartsWith("player", StringComparison.Ordinal)))
            {
                if (actor.IsEmpty)
                    return new Point(-1e7, -1e7);
                p = Anchor(follow, actor, sceneClock.FacingLeft);
                var off = s.XY("offset");
                if (s.Text("attachment") != "" && !s.Values.ContainsKey("offset"))
                    off = s.XY("position");
                p.Offset(s.Flag("inheritFacing") && sceneClock.FacingLeft ? -off.X : off.X, off.Y);
            }
            else if (follow != "")
            {
                string key = follow.Split(':').Last();
                var target = objects.FirstOrDefault(o => o != s && (o.Id == key || o.Text("eventId") == key));
                if (target == null)
                {
                    Notes.Add("Live anchor required / " + follow);
                    return new Point(-1e7, -1e7);
                }

                var r = target.Item.Bounds;
                p = r.IsEmpty ? target.Native : new Point(r.X + r.Width * .5, r.Y + r.Height * .5);
                var off = s.XY("offset");
                p.Offset(off.X, off.Y);
            }
            else
            {
                var shift = s.XY("parallax");
                p.Offset(eye.X * shift.X, eye.Y * shift.Y);
            }

            foreach (var parent in s.Parents)
                p = Pose(parent, parent.XY("position")).Transform(p);
            return p;
        }

        double Angle(PreviewSpec s)
        {
            return s.Text("direction") == "player.facing" ? (sceneClock.FacingLeft ? 180 : 0) : s.N("direction", s.N("rotation"));
        }

        Matrix Pose(PreviewSpec s, Point p)
        {
            var m = Matrix.Identity;
            var scale = s.XY("scale", 1);
            m.Scale(scale.X, scale.Y);
            m.Rotate(Angle(s));
            m.Translate(p.X, p.Y);
            return m;
        }

        Point[] Polygon(PreviewSpec s, Rect actor)
        {
            var m = Pose(s, Position(s, actor));
            return s.Text("outline").Split(';').Take(2048).Select(q => m.Transform(PreviewSpec.Pair(q))).ToArray();
        }

        static Geometry Boundary(Point[] vertices)
        {
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                context.BeginFigure(vertices[0], true, true);
                context.PolyLineTo(vertices.Skip(1).ToArray(), true, false);
            }

            geometry.Freeze();
            return geometry;
        }

        void Surface(DrawingContext g, PreviewSpec s, Rect actor, DrawingGroup capture, double time)
        {
            bool mirror = s.Kind == "mirror", shadow = s.Kind == "shadow";
            Geometry outline = s.Text("outline") != "" ? Boundary(Polygon(s, actor)) : (Geometry)new RectangleGeometry(s.Box());
            var rect = outline.Bounds;
            s.Item.Bounds = rect;
            if (rect.IsEmpty || rect.Width < 1 || rect.Height < 1)
                return;
            var tint = Tone(s.Text("color"), mirror ? "#cbe8ee" : shadow ? "#000000" : "#c9e6ef");
            double opacity = ScenicMath.Unit(s.N("opacity", mirror ? .62 : s.Kind == "puddle" ? .38 : .67));
            var selection = s.Text("selection", mirror ? "actor:player" : "").Split(';').Except(s.Text("exclude").Split(';')).ToArray();
            var content = new DrawingGroup();
            using (var source = content.Open())
            {
                if (selection.Length == 0 && capture != null)
                    source.DrawDrawing(capture);
                foreach (var key in selection)
                {
                    if (key == "actor:player" || key == "actor:player.idle")
                    {
                        if (!actor.IsEmpty)
                        {
                            Func<Color, Brush> tone = c => Ink(shadow ? tint : Color.FromRgb((byte)(c.R * tint.R / 255), (byte)(c.G * tint.G / 255), (byte)(c.B * tint.B / 255)), 1);
                            GuideSilhouette.Draw(source, actor, tone(Color.FromRgb(98, 203, 190)), tone(Color.FromRgb(21, 68, 75)), sceneClock.FacingLeft, key == "actor:player.idle", false);
                        }
                    }
                    else
                    {
                        DrawingGroup drawing;
                        if (captures.TryGetValue(key, out drawing))
                            source.DrawDrawing(drawing);
                        else
                            Notes.Add("Unavailable capture / " + key);
                    }
                }
            }

            if (content.Children.Count == 0)
                return;
            g.PushClip(outline);
            g.PushOpacity(opacity);
            try
            {
                var off = s.XY("offset");
                if (mirror)
                {
                    g.PushTransform(new TranslateTransform(off.X, off.Y));
                    g.DrawDrawing(content);
                    g.Pop();
                    return;
                }

                var projection = PreviewSpec.Pair(s.Text("projection", s.Kind == "puddle" ? "0,.25" : "0,.65"));
                double yScale = Math.Max(.001, Math.Abs(projection.Y));
                double ripple = shadow ? 0 : s.N("ripple", s.Kind == "puddle" ? .25 : 1.6);
                double wave = Math.Max(1, s.N("wavelength", 64));
                double phase = time * 2 * Math.PI * s.N("waveSpeed", 32) / wave;
                var mask = new LinearGradientBrush(Colors.White, Ink(Colors.White, 1 - s.N("depthFade", .62)).Color, 90);
                mask.MappingMode = BrushMappingMode.Absolute;
                mask.StartPoint = new Point(0, rect.Y);
                mask.EndPoint = new Point(0, rect.Bottom);
                g.PushOpacityMask(mask);
                try
                {
                    int strips = ripple == 0 ? 1 : Math.Min(18, (int)rect.Height);
                    for (int i = 0; i < strips; i++)
                    {
                        double dy = Math.Floor(i * rect.Height / strips);
                        double depth = dy / rect.Height;
                        double drift = Math.Round(ripple * Math.Sin(phase + dy * 2 * Math.PI / wave));
                        double sx = 1 + s.N("perspective", .04) * depth;
                        double sy = shadow ? yScale : -yScale;
                        var reflection = new MatrixTransform(sx, 0, projection.X, sy, off.X + drift - projection.X * rect.Y + 240 * (1 - sx), off.Y + rect.Y * (1 - sy));
                        g.PushClip(new RectangleGeometry(new Rect(rect.X, rect.Y + dy, rect.Width, Math.Floor((i + 1) * rect.Height / strips) - dy)));
                        g.PushTransform(reflection);
                        g.DrawDrawing(content);
                        g.Pop();
                        g.Pop();
                    }
                }
                finally
                {
                    g.Pop();
                }

                if (!shadow && s.N("glint") > 0)
                {
                    var glint = Ink(tint, s.N("glint"));
                    for (int i = 0; i < 32; i++)
                        g.DrawRectangle(glint, null, new Rect(Math.Round(s.N("glintX", 240) + Math.Sin(i + phase * .14) * (9 + (i * 23) % rect.Height * .6)), Math.Round(rect.Y + (i * 23) % rect.Height + Math.Sin(i + phase) * ripple), 2 + i % 10, 1));
                }

                if (ripple != 0 || s.Text("waveField") != "")
                    Notes.Add(s.Id + " / water distortion is approximate.");
            }
            finally
            {
                g.Pop();
                g.Pop();
            }
        }

        int[] Mask(string token)
        {
            int[] mask;
            if (masks.TryGetValue(token, out mask))
                return mask;
            if (token.StartsWith("collision:", StringComparison.Ordinal))
            {
                var layer = owner.Data.Layers.FirstOrDefault(l => l.Role == "Collision");
                if (layer == null)
                    return null;
                string slopes;
                owner.Data.Texts.TryGetValue(MapProject.Slopes, out slopes);
                var cells = layer.Cels[0];
                mask = TerrainInk.Build(cells, map.Step, "Surface", slopes, null);
                var match = token.Substring(10);
                if (match != "*")
                    for (int i = 0; i < mask.Length; i++)
                        if (!string.Equals(TerrainInk.Describe(cells[i]), match, StringComparison.OrdinalIgnoreCase) && !string.Equals(Ui.Hex(cells[i]), match, StringComparison.OrdinalIgnoreCase))
                            mask[i] = 0;
            }
            else
            {
                DrawingGroup content;
                if (!captures.TryGetValue(token, out content))
                {
                    if (!objects.Any(o => Selects(o, token)))
                        Notes.Add("Unknown or later mask / " + token);
                    return null;
                }

                var visual = new DrawingVisual();
                using (var context = visual.RenderOpen())
                    context.DrawDrawing(content);
                var surface = new RenderTargetBitmap(480, 360, 96, 96, PixelFormats.Pbgra32);
                surface.Render(visual);
                mask = Storage.Pixels(surface);
            }

            masks[token] = mask;
            return mask;
        }

        void Light(DrawingContext g, PreviewSpec s, Point p, double t, Rect player)
        {
            bool torch = s.Kind == "flashlight", shade = torch || s.Kind == "darkness";
            var scale = s.XY("scale", 1);
            double k = Math.Max(Math.Abs(scale.X), Math.Abs(scale.Y));
            double r = Math.Min(4096, Math.Max(.1, s.N("radius", torch ? 120 : 64) * k));
            double reach = r * 1.03 + Math.Abs(s.N("sourceWidth")) * k * .5 + 2;
            if (!shade && (p.X + reach < 0 || p.Y + reach < 0 || p.X - reach > 480 || p.Y - reach > 360))
                return;
            PreviewLight light;
            if (!beams.TryGetValue(s, out light))
                beams[s] = light = new PreviewLight();
            var tokens = s.Text("occluders").Split(';').Where(token => token != "" && !s.Text("exclude").Split(';').Contains(token)).ToList();
            bool cast = tokens.Contains("actor:player");
            var actor = cast || shade ? player : Rect.Empty;
            var contours = new List<Point[]>();
            var selected = new List<int[]>();
            foreach (string token in tokens.Where(a => a != "actor:player"))
            {
                var bounds = blockers.Where(b => Selects(b, token)).ToArray();
                if (bounds.Length == 0)
                {
                    var found = Mask(token);
                    if (found != null)
                        selected.Add(found);
                }

                foreach (var b in bounds)
                    if (Visible(b) && b.Flag("visible", true) && OnScreen(b.Text("screen")))
                        contours.Add(Polygon(b, player));
            }

            bool dynamic = s.N("pulse") != 0 || s.N("flicker") != 0 || s.N("spin") != 0 || s.Reveals.Count != 0 || contours.Count > 0 || selected.Count > 0;
            string key = dynamic ? null : p.ToString(CultureInfo.InvariantCulture) + ":" + actor.ToString(CultureInfo.InvariantCulture) + ":" + sceneClock.FacingLeft + ":" + string.Join(";", s.Values.Values);
            if (key != null && !actor.IsEmpty)
                key += "/" + GuideSilhouette.Revision;
            if (key == null || light.Key != key || light.Bitmap == null)
            {
                if (shade)
                    light.Allocate(0, 0, 480, 360);
                else
                    light.Allocate((int)Math.Max(0, p.X - reach), (int)Math.Max(0, p.Y - reach), (int)Math.Min(480, p.X + reach + 1), (int)Math.Min(360, p.Y + reach + 1));
                if (light.W <= 0 || light.H <= 0)
                    return;
                Func<int, int, bool> mask = null;
                if (selected.Count == 1)
                    mask = (x, y) => (selected[0][y * 480 + x] >> 24) != 0;
                else if (selected.Count > 1)
                    mask = (x, y) => selected.Any(px => (px[y * 480 + x] >> 24) != 0);
                if (s.Kind != "darkness" && Math.Abs(p.X) < 1e6)
                    light.Beam(s, p, Angle(s) + s.N("spin") * t + (scale.X < 0 ? 180 : 0), r, k, t, cast ? player : Rect.Empty, contours, mask, torch);
                foreach (var reveal in s.Reveals)
                {
                    if (reveal.Text("rect") != "")
                    {
                        var rect = reveal.Box();
                        rect.Intersect(room);
                        if (rect.IsEmpty)
                            continue;
                        float strength = (float)reveal.N("amount", 1);
                        for (int y = (int)rect.Top; y < rect.Bottom; y++)
                            for (int x = (int)rect.Left; x < rect.Right; x++)
                                light.Gain[y * 480 + x] += strength;
                    }
                    else
                    {
                        var center = Position(reveal, player);
                        if (Math.Abs(center.X) < 1e6)
                            light.Beam(reveal, center, Angle(reveal), Math.Min(4096, Math.Max(.1, reveal.N("radius", 64))), 1, t, Rect.Empty, contours, mask, false);
                    }
                }

                light.Finish(Tone(s.Text("color"), "#ffffff"), shade, player, s.N("amount", .95), s.N("playerAmount", -1));
                light.Key = key;
            }

            g.DrawImage(light.Bitmap, new Rect(light.X, light.Y, light.W, light.H));
        }
    }
}
