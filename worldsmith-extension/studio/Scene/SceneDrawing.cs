using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MegaMappingExpansion;
using MegaMappingExpansion.Construction;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class ScenePreview
    {
        internal Rect SeamBody = Rect.Empty;
        internal bool DrawPlayer;
        internal Rect SpawnBody = Rect.Empty;
        static readonly Rect room = new Rect(0, 0, 480, 360);
        static Color Tone(string hex, string fallback)
        {
            if (hex.Length != 7 || hex[0] != '#' || !hex.Skip(1).All(Uri.IsHexDigit))
                hex = fallback;
            int value = Ui.Rgb(hex);
            return Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        }

        static SolidColorBrush Ink(Color c, double opacity)
        {
            c.A = (byte)Math.Max(0, Math.Min(255, 255 * opacity));
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        static double Opacity(PreviewSpec s)
        {
            return Math.Min(1, Math.Max(0, s.N("opacity", 1)));
        }

        public void Draw(DrawingContext output, Action<DrawingContext, string> art, PreviewTextures textures, Func<string, Document> asset, PreviewClock clock, Rect player, bool guides, Vector camera, bool playCamera = false, ISet<string> focus = null)
        {
            eye = camera;
            captures.Clear();
            masks.Clear();
            foreach (var item in overrides)
            {
                if (item.Before == null)
                    item.Owner.Values.Remove(item.Name);
                else
                    item.Owner.Values[item.Name] = item.Before;
            }

            SampleGraph(clock, player);
            foreach (var s in objects.Concat(controls.Values))
            {
                s.Item.Bounds = Rect.Empty;
                foreach (var track in s.Tracks)
                    track.Apply(s, clock.Elapsed(map.Screen, track.Playback));
            }

            PreviewEffects(clock, player);
            viewControl = objects.FirstOrDefault(o => (o.Kind == "view" || o.Kind == "camera") && Visible(o) && o.Flag("enabled", true) && OnScreen(o.Text("screen")));
            double shake = playCamera && earthquake != null && Visible(earthquake) ? QuakeOffset(clock.Now) : 0;
            if (shake != 0)
                output.PushTransform(new TranslateTransform(shake, 0));
            applyingCamera = playCamera && viewControl != null;
            if (applyingCamera)
            {
                output.DrawRectangle(Brushes.Black, null, room);
                output.PushTransform(Camera(viewControl, clock.Now));
            }

            try
            {
                DrawLayers(output, art, textures, asset, clock, player, guides, camera, focus);
            }
            finally
            {
                if (applyingCamera)
                    output.Pop();
                if (shake != 0)
                    output.Pop();
            }

            MergeBounds();
            if (viewControl != null && (focus == null || focus.Contains(viewControl.Item.Key)))
                ViewEffects(output, viewControl, clock.Now);
        }

        bool applyingCamera;
        PreviewSpec viewControl;
        MatrixTransform Camera(PreviewSpec view, double time)
        {
            double zoom = Math.Max(.1, Math.Min(16, view.N("zoom", 1))), shake = view.N("shake"), speed = view.N("shakeRate", 18);
            string mirror = view.Text("mirror");
            double width = Math.Round(480 * zoom), height = Math.Round(360 * zoom);
            var focus = PreviewSpec.Pair(view.Text("focus", "240,180"));
            double x = Math.Round(Math.Min(0, Math.Max(480 - width, 240 - focus.X * zoom)) + shake * (ScenicMath.Noise(time * speed) * 2 - 1));
            double y = Math.Round(Math.Min(0, Math.Max(360 - height, 180 - focus.Y * zoom)) + shake * (ScenicMath.Noise(time * speed + 72) * 2 - 1));
            bool horizontal = mirror == "horizontal" || mirror == "both", vertical = mirror == "vertical" || mirror == "both";
            return new MatrixTransform((horizontal ? -1 : 1) * width / 480, 0, 0, (vertical ? -1 : 1) * height / 360, horizontal ? 480 - x : x, vertical ? 360 - y : y);
        }

        void ViewEffects(DrawingContext g, PreviewSpec s, double t)
        {
            if (s.N("tintAmount") > 0)
                g.DrawRectangle(Ink(Tone(s.Text("tint"), "#ffffff"), s.N("tintAmount")), null, room);
            if (s.N("fade") > 0)
                g.DrawRectangle(Ink(Tone(s.Text("fadeColor"), "#000000"), s.N("fade")), null, room);
            if (s.N("flash") > 0)
                g.DrawRectangle(Ink(Tone(s.Text("flashColor"), "#ffffff"), s.N("flash")), null, room);
            double iris = ScenicMath.Unit(s.N("iris", 1));
            if (iris < 1)
            {
                var opening = new EllipseGeometry(PreviewSpec.Pair(s.Text("focus", "240,180")), 300 * iris, 300 * iris);
                g.DrawGeometry(Brushes.Black, null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(room), opening));
            }

            if (s.N("letterbox") > 0)
            {
                double h = Math.Min(180, s.N("letterbox"));
                g.DrawRectangle(Brushes.Black, null, new Rect(0, 0, 480, h));
                g.DrawRectangle(Brushes.Black, null, new Rect(0, 360 - h, 480, h));
            }

            if (!applyingCamera && (s.N("zoom", 1) != 1 || s.N("shake") != 0))
            {
                var inverse = Camera(s, t).Inverse;
                if (inverse != null)
                    g.DrawRectangle(null, new Pen(Ui.Brush("#FFC891"), 1), inverse.TransformBounds(room));
            }

            if (s.N("bloom") != 0 || s.N("distortion") != 0 || s.Flag("freeze") || s.N("exposure", 1) != 1 || s.N("blendDuration") != 0 || s.Values.ContainsKey("ambient"))
                Notes.Add(s.Id + " / Check grading, distortion and transitions in game.");
        }

        void DrawLayers(DrawingContext output, Action<DrawingContext, string> art, PreviewTextures textures, Func<string, Document> asset, PreviewClock clock, Rect player, bool guides, Vector camera, ISet<string> focus)
        {
            DrawingGroup capture = objects.Any(s => (s.Kind == "water" || s.Kind == "puddle" || s.Kind == "shadow") && Visible(s) && s.Text("selection") == "") ? new DrawingGroup() : null;
            bool waterPass = capture != null && objects.Any(s => (s.Kind == "water" || s.Kind == "puddle") && Visible(s));
            var g = output;
            Action<string> plane = role =>
            {
                PreviewSpec layer;
                string key = "native." + role.ToLowerInvariant();
                Action paint = () =>
                {
                    if (!required.Contains(key))
                        art(g, role);
                    else
                        Record(g, new[] { key }, ctx => art(ctx, role));
                };
                if (!controls.TryGetValue(role, out layer) || !Visible(layer))
                {
                    paint();
                    return;
                }

                if (!layer.Flag("visible", true))
                    return;
                var offset = layer.XY("offset");
                var shift = layer.XY("parallax");
                g.PushTransform(new TranslateTransform(Math.Round(offset.X + camera.X * shift.X), Math.Round(offset.Y + camera.Y * shift.Y)));
                g.PushOpacity(Opacity(layer));
                try
                {
                    paint();
                }
                finally
                {
                    g.Pop();
                    g.Pop();
                }
            };
            Action<PreviewSpec, bool> draw = (s, front) =>
            {
                if (!Visible(s, front) || !s.Flag("visible", true) || !s.Flag("enabled", true) || !OnScreen(s.Text("screen")) || s.Parents.Any(parent => !parent.Flag("visible", true) || !OnScreen(parent.Text("screen"))))
                    return;
                bool dim = focus != null && !focus.Contains(s.Item.Key);
                if (dim)
                    g.PushOpacity(.23);
                try
                {
                    if (s == earthquake) return;
                    if (s.Kind == "weather")
                        DrawWeather(g, s, textures, asset, clock);
                    else if (s.Path != null || s.Kind == "platform")
                    {
                        if (s.Flag("captureOnly"))
                            return;
                        if (required.Count > 0)
                            Record(g, required.Where(k => Selects(s, k)).ToArray(), ctx => Image(ctx, s, textures, asset, clock, camera, player, waterPass && g != output));
                        else
                            Image(g, s, textures, asset, clock, camera, player, waterPass && g != output);
                    }
                    else
                        Effect(g, s, clock, player, guides, g == output ? capture : null);
                }
                catch (Exception ex)
                {
                    Notes.Add(s.Id + " · " + ex.Message);
                }
                finally
                {
                    if (dim)
                        g.Pop();
                }
            };
            if (capture != null)
                g = capture.Open();
            try
            {
                plane("Background");
                foreach (var s in objects)
                    if (s.Pass < 20)
                        draw(s, false);
                plane("Midground");
                foreach (var s in objects)
                    if (s.Pass >= 20 && s.Pass < 40)
                        draw(s, false);
                if (!SpawnBody.IsEmpty && (!DrawPlayer || player.IsEmpty || Math.Abs(SpawnBody.X - player.X) > 1 || Math.Abs(SpawnBody.Y - player.Y) > 1))
                    GuideSilhouette.Pose(g, new Point(SpawnBody.X + SpawnBody.Width/2, SpawnBody.Bottom), Ui.Brush("#A8FFD570"), false, 0);
                var body = player.IsEmpty ? SeamBody : player;
                if (DrawPlayer && !body.IsEmpty)
                {
                    if (focus != null)
                        g.PushOpacity(.23);
                    try
                    {
                        GuideSilhouette.Draw(g, body, guideFill, guideDetail, clock.FacingLeft);
                    }
                    finally
                    {
                        if (focus != null)
                            g.Pop();
                    }
                }

                foreach (var s in objects)
                    if (s.Pass >= 40 && s.Pass < 50)
                        draw(s, false);
            }
            finally
            {
                if (capture != null)
                {
                    g.Close();
                    g = output;
                }
            }

            if (capture != null)
            {
                // a rippled surface can replay the entire world dozens of times. rasterize the source once
                if (waterPass)
                {
                    var visual = new DrawingVisual();
                    RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
                    using (var dc = visual.RenderOpen())
                        dc.DrawDrawing(capture);
                    var texture = new RenderTargetBitmap(480, 360, 96, 96, PixelFormats.Pbgra32);
                    texture.Render(visual);
                    texture.Freeze();
                    capture = new DrawingGroup();
                    using (var dc = capture.Open())
                        dc.DrawImage(texture, room);
                }

                output.DrawDrawing(capture);
            }

            foreach (var s in objects)
                if (s.Pass >= 50 && s.Pass < 60)
                    draw(s, false);
            plane("Foreground");
            foreach (var s in objects)
                if (s.Pass >= 60 || s.FrontLayer != null)
                    draw(s, true);
            if (guides)
                foreach (var s in objects)
                    if (!s.Item.Bounds.IsEmpty && s.Kind != "view" && (focus == null || focus.Contains(s.Item.Key)))
                    {
                        var r = s.Item.Bounds;
                        if (s.Path != null || s.Kind == "platform" || s.Kind == "mirror")
                            g.DrawRectangle(null, new Pen(Ui.Brush("#8E9ACDD7"), .5), r);
                        else
                            g.DrawEllipse(Ui.Brush("#FFE2A2"), new Pen(Ui.Brush("#212836"), .7), new Point(r.X + r.Width / 2, r.Y + r.Height / 2), 1.6, 1.6);
                    }
        }

        void Image(DrawingContext g, PreviewSpec s, PreviewTextures cache, Func<string, Document> asset, PreviewClock clock, Vector camera, Rect player, bool toWater)
        {
            double elapsed = clock.Elapsed(map.Screen, s);
            int frame = s.Frame(elapsed);
            if (frame < 0)
                return;
            if (s.AnimationCells != null) frame = s.AnimationCells[frame % s.AnimationCells.Length];
            Color tint = Tone(s.Text("tint", s.Text("color")), "#ffffff");
            var sheet = cache.Sheet(owner, s.Path, tint.R << 16 | tint.G << 8 | tint.B, asset, s.N("emission"), s.Text("blend") == "add");
            if (sheet == null && s.Kind != "platform")
            {
                Notes.Add(s.Id + " · missing image " + s.Path);
                return;
            }

            BitmapSource image = sheet;
            if (sheet != null && (s.Columns > 1 || s.Rows > 1))
            {
                int w = sheet.PixelWidth / s.Columns, h = sheet.PixelHeight / s.Rows;
                if (s.Kind == "raven" && w >= 32 && h >= 32)
                    w = h = 32;
                if (w < 1 || h < 1)
                {
                    Notes.Add(s.Id + " · invalid sheet size");
                    return;
                }

                image = new CroppedBitmap(sheet, new Int32Rect((frame % s.Columns) * w, (frame / s.Columns % s.Rows) * h, w, h));
                image.Freeze();
            }

            if (s.Kind == "platform")
            {
                var motion = new PlatformMotionPlayer(motions[s]);
                motion.Advance(Math.Min(86400, clock.Now), false);
                var rect = s.Box();
                rect.Offset(Math.Round(motion.Position.X), Math.Round(motion.Position.Y));
                s.Item.Bounds = rect;
                if (s.Flag("invisiblePlatform")) return;
                if (image == null)
                    g.DrawRectangle(Ui.Brush("#A550C6E3"), new Pen(Ui.Brush("#AFEDED"), 1), rect);
                else if (s.Text("fit") == "tile")
                    g.DrawRectangle(new ImageBrush(image) { ViewportUnits = BrushMappingMode.Absolute,
                        Viewport = new Rect(rect.X, rect.Y, image.PixelWidth, image.PixelHeight), TileMode = TileMode.Tile }, null, rect);
                else if (s.Text("fit") == "native")
                    g.DrawImage(image, new Rect(rect.X, rect.Y, image.PixelWidth, image.PixelHeight));
                else
                    g.DrawImage(image, rect);
                return;
            }

            if (s.Text("blend") == "multiply")
                Notes.Add(s.Id + " / Multiply blending needs the game.");
            BitmapSource mask = null;
            if (s.Text("mask") != "")
            {
                System.Xml.Linq.XElement maskAsset;
                if (definitions.TryGetValue("Asset/" + s.Text("mask"), out maskAsset))
                    mask = cache.Sheet(owner, Image((string)maskAsset.Attribute("path")), 0xffffff, asset);
                if (mask == null)
                    Notes.Add(s.Id + " / Missing mask " + s.Text("mask"));
            }

            bool local = mask != null && s.Text("maskSpace") != "screen";
            bool attached = s.Text("follow", s.Text("attachment")) != "";
            var point = attached ? Position(s, player) : s.Kind == "sprite" || s.Kind == "mesh" ? s.XY("position") : s.Native;
            var size = s.XY("size");
            double width = size.X > 0 ? size.X : image.PixelWidth, height = size.Y > 0 ? size.Y : image.PixelHeight;
            var origin = s.Kind == "mesh" || s.Kind == "raven" ? new Point(width / 2, height / 2) : s.XY("origin");
            if (s.Kind == "npc" || s.Kind == "merchant" || s.Kind == "item" && s.Id != "BabeGhostItem")
                origin = new Point(width / 2, height);
            var delta = s.XY("offset");
            var scale = s.XY("scale", 1);
            var parallax = s.XY("parallax");
            bool flipped = s.Flipped;
            if (s.Kind == "npc" || s.Kind == "merchant")
            {
                if (s.Text("facing") == "left") flipped = true;
                else if (s.Text("facing") == "right") flipped = false;
                else if (s.Text("facing") == "player" && !player.IsEmpty) flipped = player.X + player.Width / 2 < point.X;
            }
            double dirX = (flipped && s.Flag("flipNative", true)) ^ s.Flag("flipX") ? -1 : 1;
            double dirY = s.Flag("flipY") ? -1 : 1;
            Vector wrap = new Vector();
            if (s.Kind == "scrollingimage")
            {
                int span = s.Vertical ? 360 : 480;
                int padding = (span - (s.Vertical ? image.PixelHeight : image.PixelWidth)) / 2;
                double travel = s.Flag("paused") || s.Flag("scrollPaused") || !s.Flag("playing", true) ? 0 : Math.Max(0, clock.Elapsed(map.Screen, s, true)) * s.Rate * s.N("scrollSpeed", 1) % span;
                if (travel < 0)
                    travel += span;
                int start = (int)(travel - span) + 2 * padding;
                point = s.Vertical ? new Point(s.Strip - width, start) : new Point(start, s.Strip - height);
                wrap = s.Vertical ? new Vector(0, 360) : new Vector(480, 0);
            }

            if (!attached)
                point.Offset(delta.X + camera.X * parallax.X, delta.Y + camera.Y * parallax.Y);
            if (s.Flag("pixelSnap", true))
                point = new Point(Math.Round(point.X), Math.Round(point.Y));
            Rect clip = room;
            if (s.Values.ContainsKey("clipRect"))
            {
                var parts = s.Text("clipRect").Split(',').Select(v => PreviewSpec.Number(v)).ToArray();
                if (parts.Length == 4)
                    clip.Intersect(new Rect(parts[0], parts[1], Math.Max(0, parts[2]), Math.Max(0, parts[3])));
            }

            if (clip.IsEmpty)
                return;
            g.PushClip(new RectangleGeometry(clip));
            if (mask != null && !local)
                g.PushOpacityMask(new ImageBrush(mask) { ViewportUnits = BrushMappingMode.Absolute, Viewport = room, Stretch = Stretch.Fill });
            g.PushOpacity(Opacity(s));
            try
            {
                for (int i = 0; i <= (wrap.LengthSquared > 0 ? 1 : 0); i++)
                {
                    var m = Matrix.Identity;
                    m.Scale(scale.X * dirX, scale.Y * dirY);
                    m.Rotate(Angle(s));
                    m.Translate(point.X + i * wrap.X, point.Y + i * wrap.Y);
                    if (!attached)
                        foreach (var parent in s.Parents)
                        {
                            var parentScale = parent.XY("scale", 1);
                            var originPoint = parent.XY("position");
                            m.Scale(parentScale.X, parentScale.Y);
                            m.Rotate(parent.N("rotation"));
                            m.Translate(originPoint.X, originPoint.Y);
                        }

                    var drawArea = new Rect(dirX < 0 ? origin.X - width : -origin.X, dirY < 0 ? origin.Y - height : -origin.Y, width, height);
                    var tx = new MatrixTransform(m);
                    var hit = tx.TransformBounds(drawArea);
                    hit.Intersect(clip);
                    if (!hit.IsEmpty)
                    {
                        if (s.Item.Bounds.IsEmpty)
                            s.Item.Bounds = hit;
                        else
                        {
                            var both = s.Item.Bounds;
                            both.Union(hit);
                            s.Item.Bounds = both;
                        }

                        g.PushTransform(tx);
                        if (local)
                            g.PushOpacityMask(new ImageBrush(mask) { ViewportUnits = BrushMappingMode.Absolute, Viewport = drawArea, Stretch = Stretch.Fill });
                        try
                        {
                            if (s.Kind == "mesh" && s.Text("field") != "")
                            {
                                int rows = Math.Max(1, Math.Min(32, (int)s.N("rows", 8)));
                                var amplitude = s.XY("amplitude");
                                var frequency = s.XY("frequency");
                                Crop crop = null;
                                if (toWater && !local && image.IsFrozen && (long)image.PixelWidth * image.PixelHeight <= 480 * 360 && m.M11 == 1 && m.M22 == 1 && m.M12 == 0 && m.M21 == 0 && image.PixelWidth == width && image.PixelHeight == height && !s.Values.ContainsKey("uvOffset") && !s.Values.ContainsKey("uvScale") && drawArea.Left + m.OffsetX == Math.Floor(drawArea.Left + m.OffsetX) && drawArea.Top + m.OffsetY == Math.Floor(drawArea.Top + m.OffsetY))
                                    crop = crops.GetValue(image, bitmap => new Crop(bitmap));
                                for (int j = 0; j < rows; j++)
                                {
                                    double dy = height * j / rows;
                                    double phase = 2 * Math.PI * (s.N("phase") + dy * frequency.Y);
                                    var strip = drawArea;
                                    strip.Offset(Math.Round(amplitude.X * Math.Sin(phase)), Math.Round(amplitude.Y * Math.Cos(phase)));
                                    var band = new Rect(drawArea.X, drawArea.Y + Math.Round(dy), width, Math.Round(height * (j + 1) / rows) - Math.Round(dy));
                                    if (crop != null)
                                    {
                                        Piece(g, crop, strip, band);
                                        continue;
                                    }

                                    g.PushClip(new RectangleGeometry(band));
                                    Texture(g, s, image, strip);
                                    g.Pop();
                                }
                            }
                            else
                                Texture(g, s, image, drawArea);
                        }
                        finally
                        {
                            if (local)
                                g.Pop();
                            g.Pop();
                        }
                    }
                }
            }
            finally
            {
                g.Pop();
                if (mask != null && !local)
                    g.Pop();
                g.Pop();
            }
        }

        static void Texture(DrawingContext g, PreviewSpec s, BitmapSource image, Rect area)
        {
            if (!s.Values.ContainsKey("uvOffset") && !s.Values.ContainsKey("uvScale"))
            {
                g.DrawImage(image, area);
                return;
            }

            var offset = s.XY("uvOffset");
            var scale = s.XY("uvScale", 1);
            double width = area.Width / Math.Max(.0001, Math.Abs(scale.X)), height = area.Height / Math.Max(.0001, Math.Abs(scale.Y));
            var brush = new ImageBrush(image)
            {
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(area.X - width * offset.X, area.Y - height * offset.Y, width, height),
                TileMode = s.Text("address") == "wrap" ? TileMode.Tile : TileMode.None,
                Stretch = Stretch.Fill
            };
            g.DrawRectangle(brush, null, area);
        }

        void Effect(DrawingContext g, PreviewSpec s, PreviewClock clock, Rect player, bool guides, DrawingGroup capture)
        {
            double t = clock.Now;
            var p = Position(s, player);
            if (Math.Abs(p.X) > 1e6 && s.Kind != "flashlight")
                return;
            var rect = s.Box();
            s.Item.Bounds = new Rect(p.X - 5, p.Y - 5, 10, 10);
            switch (s.Kind)
            {
                case "message":
                    s.Item.Bounds = rect;
                    if (guides)
                    {
                        var anchor = s.Native;
                        var line = new Pen(Ui.Brush("#CDD1AC6E"), .7);
                        g.DrawRectangle(Ui.Brush("#20FFC969"), line, rect);
                        g.DrawLine(line, new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2), anchor);
                        g.DrawEllipse(Ui.Brush("#FFC969"), null, anchor, 2, 2);
                    }
                    break;
                case "light":
                case "flashlight":
                case "darkness":
                    if (s.Kind == "darkness" || Math.Abs(p.X) > 1e6)
                        s.Item.Bounds = Rect.Empty;
                    Light(g, s, p, t, player);
                    break;
                case "shadow":
                case "mirror":
                case "water":
                case "puddle":
                    Surface(g, s, player, capture, t);
                    break;
                case "mesh":
                    if (s.Text("outline") != "" && !s.Flag("captureOnly"))
                    {
                        var shape = Boundary(Polygon(s, player));
                        s.Item.Bounds = shape.Bounds;
                        g.DrawGeometry(Ink(Tone(s.Text("color"), "#ffffff"), Opacity(s)), null, shape);
                    }
                    else if (!s.Flag("captureOnly"))
                        Notes.Add(s.Id + " / preview mesh needs an outline or texture.");
                    break;
                case "emitter":
                case "particles":
                case "precipitation":
                    var velocity = s.XY("velocity");
                    var spread = s.XY("spread");
                    var area = s.XY("area");
                    var gravity = s.XY("acceleration");
                    double life = Math.Max(.03, s.N("lifetime", 2));
                    var fill = Ink(Tone(s.Text("color"), "#d1e8f4"), Opacity(s) * .7);
                    double rate = Math.Max(.01, s.N("rate", 6));
                    int count = (int)Math.Min(256, Math.Ceiling(rate * life));
                    double size = Math.Max(1, Math.Min(128, s.N("size", 1)));
                    for (int i = 0; i < count; i++)
                    {
                        double age = (t - i / rate) % life;
                        if (age < 0)
                            continue;
                        double x = p.X + Math.Sin(i * 283.39) * area.X * .5 + (velocity.X + Math.Cos(i * 432.15) * spread.X) * age + gravity.X * age * age * .5;
                        double y = p.Y + Math.Cos(i * 134.21) * area.Y * .5 + (velocity.Y + Math.Sin(i * 456.32) * spread.Y) * age + gravity.Y * age * age * .5;
                        g.DrawRectangle(fill, null, new Rect(Math.Round(x), Math.Round(y), size, size));
                    }

                    break;
                case "view":
                case "camera":
                    s.Item.Bounds = Rect.Empty;
                    break;
                case "audiozone":
                    rect.Offset(-rect.Width * .5, -rect.Height * .5);
                    s.Item.Bounds = rect;
                    if (guides)
                        g.DrawRectangle(Ui.Brush("#144ABEA5"), new Pen(Ui.Brush("#A277E7D8"), .7), rect);
                    break;
                case "surfacesound":
                    s.Item.Bounds = Rect.Empty;
                    break;
                case "audio":
                case "sound":
                    p = Position(s, player);
                    string mode = s.Text("spatial", s.Kind == "sound" ? "stereo" : "global");
                    s.Item.Bounds = mode == "global" && !s.Values.ContainsKey("position") ? Rect.Empty : new Rect(p.X - 5, p.Y - 5, 10, 10);
                    if (guides && mode != "global")
                    {
                        double r = Math.Max(0, s.N("radius", 180)), inner = Math.Max(0, s.N("innerRadius"));
                        if (mode != "pan")
                        {
                            g.DrawEllipse(Ui.Brush("#144ABEA5"), new Pen(Ui.Brush("#A277E7D8"), .7), p, r, r);
                            g.DrawEllipse(null, new Pen(Ui.Brush("#BA96FBD7"), 1), p, inner, inner);
                        }

                        if (!player.IsEmpty)
                            g.DrawLine(new Pen(Ui.Brush("#7697FFE3"), .6), p, new Point(player.X + 9, player.Y + 13));
                    }

                    break;
                default:
                    if (s.Kind != "sensor" && s.Kind != "area" && s.Kind != "zone")
                        Notes.Add(s.Kind + " · check in game.");
                    if (guides && rect.Width > 0 && rect.Height > 0)
                    {
                        if (s.Kind == "sensor")
                            rect.Offset(-rect.Width * .5, -rect.Height * .5);
                        s.Item.Bounds = rect;
                        g.DrawRectangle(Ui.Brush("#2341B7FD"), new Pen(Ui.Brush("#87CDFA"), 1), rect);
                    }

                    break;
            }
        }
    }
}
