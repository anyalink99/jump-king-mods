using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Xml.Linq;
using System.Windows.Media;
using MegaMappingExpansion.Construction;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class ScenePreview
    {
        sealed class Signal
        {
            public string Op, Source;
            public string[] Inputs;
            public Point Value;
            public Point[] Args;
            public Color Color;
            public bool IsColor;
            public Point[] Curve;
        }

        sealed class Link
        {
            public PreviewSpec Target;
            public string Name, Mode, Source;
            public Point Initial;
            public bool Pair;
        }

        readonly Dictionary<string, Signal> signals = new Dictionary<string, Signal>();
        readonly Dictionary<string, Point?> sampled = new Dictionary<string, Point?>();
        readonly List<Link> links = new List<Link>();
        void Bindings()
        {
            var users = new Dictionary<string, List<PreviewSpec>>();
            Action<string, PreviewSpec> add = (id, obj) =>
            {
                if (string.IsNullOrEmpty(id))
                    return;
                List<PreviewSpec> bucket;
                if (!users.TryGetValue(id, out bucket))
                    users[id] = bucket = new List<PreviewSpec>();
                if (!bucket.Contains(obj))
                    bucket.Add(obj);
            };
            foreach (var obj in objects.Concat(blockers).Concat(controls.Values))
            {
                add(obj.Id, obj);
                add(obj.Text("eventId"), obj);
                foreach (string key in new[]
                {
                    "material",
                    "field",
                    "transform"
                }

                )
                    add(Resolve(obj.Text(key)), obj);
                foreach (var p in obj.Parents)
                    add(p.Text("id"), p);
            }

            foreach (var node in roots.Values.Concat(expanded).SelectMany(r => r.Elements("Graph").Elements("Node")))
            {
                string key = (string)node.Attribute("id");
                if (string.IsNullOrEmpty(key))
                    continue;
                var signal = new Signal
                {
                    Op = (string)node.Attribute("op"),
                    Source = (string)node.Attribute("source"),
                    Value = (string)node.Attribute("kind") == "Boolean" ? Truth((string)node.Attribute("value") == "true") : PreviewSpec.Pair((string)node.Attribute("value") ?? "0"),
                    Inputs = ((string)node.Attribute("inputs") ?? "").Split(';')
                };
                signal.Args = new Point[signal.Inputs.Length];
                if ((string)node.Attribute("kind") == "Color")
                {
                    signal.IsColor = true;
                    signal.Color = Tone((string)node.Attribute("value") ?? "", "#ffffff");
                }

                if (signal.Op == "curve")
                    signal.Curve = ((string)node.Attribute("curve") ?? "").Split(';').Select(p => PreviewSpec.Pair(p.Replace(':', ','))).ToArray();
                signals[key] = signal;
            }

            foreach (var bind in roots.Values.Concat(expanded).SelectMany(r => r.Elements("Bindings").Elements("Bind")))
            {
                var parts = ((string)bind.Attribute("target") ?? "").Split('/');
                List<PreviewSpec> targets;
                if (parts.Length != 2 || !users.TryGetValue(Resolve(parts[0]), out targets))
                    continue;
                if (!new[]
                {
                    "scale",
                    "position",
                    "phase",
                    "opacity",
                    "intensity",
                    "radius",
                    "rotation",
                    "frame",
                    "speed",
                    "direction",
                    "offset",
                    "amount",
                    "color",
                    "tint",
                    "emission",
                    "uvOffset",
                    "uvScale",
                    "visible",
                    "enabled",
                    "screen",
                    "cone",
                    "pulse",
                    "softness",
                    "volume",
                    "rate",
                    "nearClip",
                    "parallax",
                    "size",
                    "sourceWidth",
                    "spread",
                    "area",
                    "velocity",
                    "acceleration",
                    "amplitude",
                    "frequency",
                    "zoom",
                    "shake",
                    "flash",
                    "letterbox",
                    "tintAmount",
                    "ripple",
                    "projection",
                    "depthFade",
                    "origin",
                    "scrollSpeed",
                    "animationSpeed",
                    "playing",
                    "paused",
                    "flipX",
                    "flipY"
                }.Contains(parts[1]))
                {
                    Notes.Add("Game only · " + parts[1] + " bindings");
                    continue;
                }

                foreach (var spec in targets)
                    links.Add(new Link { Target = spec, Name = parts[1], Source = (string)bind.Attribute("source") ?? "", Mode = (string)bind.Attribute("mode"), Pair = parts[1] == "position" || parts[1] == "scale" || new[] { "offset", "uvOffset", "uvScale", "size", "parallax", "velocity", "acceleration", "spread", "area", "projection", "amplitude", "frequency", "origin" }.Contains(parts[1]), Initial = spec.XY(parts[1], parts[1] == "scale" ? 1 : 0) });
            }
        }

        static Point Scalar(double x)
        {
            return new Point(x, x);
        }

        static Point Truth(bool value)
        {
            return Scalar(value ? 1 : 0);
        }

        Vector eye;
        PreviewClock sceneClock;
        internal static Point Anchor(string source, Rect player, bool left)
        {
            double x = player.X + 9, y = player.Y + 13, f = left ? -1 : 1;
            switch (source.Substring(source.LastIndexOf('.') + 1))
            {
                case "position":
                    return player.TopLeft;
                case "feet":
                    return new Point(x, player.Bottom);
                case "leftFoot":
                    return new Point(x - 5, player.Bottom);
                case "rightFoot":
                    return new Point(x + 5, player.Bottom);
                case "head":
                    return new Point(x, y - 11);
                case "crown":
                    return new Point(x, y - 15);
                case "face":
                    return new Point(x + 7 * f, y - 6);
                case "back":
                    return new Point(x - 8 * f, y);
                case "hand":
                    return new Point(x + 9 * f, y + 2);
                default:
                    return new Point(x, y);
            }
        }

        Point? Read(string source, Rect actor)
        {
            switch (source)
            {
                case "time.presentation":
                case "time.gameplay":
                    return Scalar(sceneClock.Now);
                case "camera.center":
                    return new Point(240 + eye.X, 180 + eye.Y);
                case "camera.screen":
                    return Scalar(map.Screen);
                case "screen.current":
                case "player.screen":
                    return Scalar(sceneClock.Current);
                case "screen.visitCount":
                    return Scalar(sceneClock.VisitCount(map.Screen));
                case "screen.visited":
                    return Truth(sceneClock.VisitCount(map.Screen) > 0);
                case "screen.elapsed":
                    return Scalar(sceneClock.SinceEntry(map.Screen));
                case "player.present":
                    return Truth(!actor.IsEmpty);
                case "player.velocity":
                    return new Point();
                case "player.facingLeft":
                    return Truth(sceneClock.FacingLeft);
                case "player.position":
                case "player.center":
                case "player.feet":
                case "player.hand":
                case "player.head":
                case "player.back":
                case "player.crown":
                case "player.face":
                case "player.leftFoot":
                case "player.rightFoot":
                    return actor.IsEmpty ? (Point? )null : Anchor(source, actor, sceneClock.FacingLeft);
                default:
                    return null;
            }
        }

        Point? SignalAt(string id, double t, Rect player, int depth)
        {
            Signal node;
            Point? result;
            if (sampled.TryGetValue(id, out result))
                return result;
            if (depth > 64 || !signals.TryGetValue(id, out node))
                return null;
            sampled[id] = null;
            if (node.Op == "constant")
                result = node.Value;
            else if (node.Op == "input")
                result = Read(node.Source, player);
            else
            {
                var values = node.Args;
                if (values.Length < 1 || values.Length > 5)
                    return null;
                for (int n = 0; n < values.Length; n++)
                {
                    var value = SignalAt(node.Inputs[n], t, player, depth + 1);
                    if (!value.HasValue)
                        return null;
                    values[n] = value.Value;
                }

                var a = values[0];
                var b = values.Length > 1 ? values[1] : new Point();
                var c = values.Length > 2 ? values[2] : new Point();
                double length = Math.Sqrt(a.X * a.X + a.Y * a.Y);
                switch (node.Op)
                {
                    case "sin":
                        result = Scalar(Math.Sin(2 * Math.PI * a.X));
                        break;
                    case "cos":
                        result = Scalar(Math.Cos(2 * Math.PI * a.X));
                        break;
                    case "abs":
                        result = Scalar(Math.Abs(a.X));
                        break;
                    case "length":
                        result = Scalar(length);
                        break;
                    case "normalize":
                        result = length < 1e-12 ? new Point() : new Point(a.X / length, a.Y / length);
                        break;
                    case "angle":
                        result = Scalar(Math.Atan2(a.Y, a.X) * 180 / Math.PI);
                        break;
                    case "power":
                        result = Scalar(Math.Pow(a.X, b.X));
                        break;
                    case "noise":
                        result = Scalar(ScenicMath.Noise(a.X));
                        break;
                    case "flicker":
                        result = Scalar(ScenicMath.Noise(a.X * b.X));
                        break;
                    case "pulse":
                        result = Scalar(.5 - .5 * Math.Cos(2 * Math.PI * a.X / b.X));
                        break;
                    case "countdown":
                        result = Scalar(Math.Max(0, b.X - a.X));
                        break;
                    case "x":
                    case "number":
                        result = Scalar(a.X);
                        break;
                    case "y":
                        result = Scalar(a.Y);
                        break;
                    case "integer":
                        result = Scalar(Math.Truncate(a.X));
                        break;
                    case "sign":
                        result = new Point(Math.Sign(a.X), Math.Sign(a.Y));
                        break;
                    case "floor":
                        result = Scalar(Math.Floor(a.X));
                        break;
                    case "round":
                        result = Scalar(Math.Round(a.X, MidpointRounding.AwayFromZero));
                        break;
                    case "dot":
                        result = Scalar(a.X * b.X + a.Y * b.Y);
                        break;
                    case "integrate":
                        if (signals[node.Inputs[0]].Op != "constant")
                            return null;
                        result = new Point(node.Value.X + t * a.X, node.Value.Y + t * a.Y);
                        break;
                    case "curve":
                        int i = 0;
                        while (i + 1 < node.Curve.Length && node.Curve[i + 1].X <= a.X)
                            i++;
                        var lo = node.Curve[i];
                        var hi = node.Curve[Math.Min(i + 1, node.Curve.Length - 1)];
                        result = Scalar(lo.Y + (hi.Y - lo.Y) * ScenicMath.Unit((a.X - lo.X) / Math.Max(1e-8, hi.X - lo.X)));
                        break;
                    case "wrap":
                        result = Scalar(a.X - b.X * Math.Floor(a.X / b.X));
                        break;
                    case "multiply":
                        result = new Point(a.X * b.X, a.Y * b.Y);
                        break;
                    case "divide":
                        result = new Point(a.X / b.X, a.Y / b.Y);
                        break;
                    case "add":
                        result = new Point(a.X + b.X, a.Y + b.Y);
                        break;
                    case "subtract":
                        result = new Point(a.X - b.X, a.Y - b.Y);
                        break;
                    case "maximum":
                        result = new Point(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
                        break;
                    case "minimum":
                        result = new Point(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y));
                        break;
                    case "vector":
                        result = new Point(a.X, b.X);
                        break;
                    case "lerp":
                        double mix = ScenicMath.Unit(c.X);
                        result = new Point(a.X + (b.X - a.X) * mix, a.Y + (b.Y - a.Y) * mix);
                        if (signals[node.Inputs[0]].IsColor)
                        {
                            node.IsColor = true;
                            var first = signals[node.Inputs[0]].Color;
                            var second = signals[node.Inputs[1]].Color;
                            node.Color = Color.FromRgb((byte)Math.Round(first.R + (second.R - first.R) * mix), (byte)Math.Round(first.G + (second.G - first.G) * mix), (byte)Math.Round(first.B + (second.B - first.B) * mix));
                        }

                        break;
                    case "clamp":
                        result = new Point(Math.Max(b.X, Math.Min(c.X, a.X)), Math.Max(b.X, Math.Min(c.X, a.Y)));
                        break;
                    case "remap":
                        if (values.Length != 5)
                            return null;
                        result = Scalar(values[3].X + (a.X - b.X) / (c.X - b.X) * (values[4].X - values[3].X));
                        break;
                    case "inverseLerp":
                        result = Scalar((a.X - b.X) / (c.X - b.X));
                        break;
                    case "select":
                        if (values.Length != 3)
                            return null;
                        result = a.X != 0 ? b : c;
                        var pick = signals[node.Inputs[a.X != 0 ? 1 : 2]];
                        node.IsColor = pick.IsColor;
                        node.Color = pick.Color;
                        break;
                    case "equal":
                        result = Truth(a == b);
                        break;
                    case "less":
                        result = Truth(a.X < b.X);
                        break;
                    case "greater":
                        result = Truth(a.X > b.X);
                        break;
                    case "not":
                        result = Truth(a.X == 0);
                        break;
                    case "and":
                        result = Truth(a.X != 0 && b.X != 0);
                        break;
                    case "or":
                        result = Truth(a.X != 0 || b.X != 0);
                        break;
                    default:
                        return null;
                }
            }

            if (result.HasValue && !(Math.Abs(result.Value.X) < 1e8 && Math.Abs(result.Value.Y) < 1e8))
                return null;
            return sampled[id] = result;
        }

        void SampleGraph(PreviewClock clock, Rect player)
        {
            sceneClock = clock;
            sampled.Clear();
            foreach (var link in links)
            {
                var sample = SignalAt(link.Source, clock.Now, player, 0);
                if (!sample.HasValue)
                {
                    Notes.Add("Game only · " + link.Source);
                    continue;
                }

                Signal output = signals[link.Source];
                if (output.IsColor)
                {
                    var tone = output.Color;
                    link.Target.Values[link.Name] = string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", tone.R, tone.G, tone.B);
                    continue;
                }

                var v = sample.Value;
                if (link.Mode == "add")
                    v += new Vector(link.Initial.X, link.Initial.Y);
                if (link.Mode == "multiply")
                    v = new Point(link.Initial.X * v.X, link.Initial.Y * v.Y);
                if (!(Math.Abs(v.X) < 1e8 && Math.Abs(v.Y) < 1e8))
                    continue;
                link.Target.Values[link.Name] = v.X.ToString("R", CultureInfo.InvariantCulture) + (link.Pair ? "," + v.Y.ToString("R", CultureInfo.InvariantCulture) : "");
                if (link.Name == "frame")
                    link.Target.Values["playback"] = "manual";
            }
        }
    }
}
