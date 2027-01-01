using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using System.Globalization;
using System.Windows;

namespace WorldsmithExtension.Studio
{
    // sample the edit clock directly so scrubbing doesn't depend on dispatcher timing
    internal sealed class PreviewClock
    {
        sealed class Visit
        {
            public double Start, End = double.PositiveInfinity;
        }

        public double Now;
        readonly Dictionary<int, List<Visit>> entered = new Dictionary<int, List<Visit>>();
        readonly Dictionary<int, List<Visit>> visible = new Dictionary<int, List<Visit>>();
        readonly Dictionary<string, List<double>> events = new Dictionary<string, List<double>>();
        readonly HashSet<int> seen = new HashSet<int>();
        int current;
        public int Current
        {
            get
            {
                return current;
            }
        }

        public bool FacingLeft;
        public int VisitCount(int room)
        {
            List<Visit> log;
            return entered.TryGetValue(room, out log) ? log.Count(v => v.Start <= Now) : 0;
        }

        public double SinceEntry(int room)
        {
            List<Visit> log;
            if (!entered.TryGetValue(room, out log))
                return 0;
            var latest = log.LastOrDefault(v => v.Start <= Now);
            return latest == null ? 0 : Math.Min(Now, latest.End) - latest.Start;
        }

        public void Clear()
        {
            Now = 0;
            entered.Clear();
            visible.Clear();
            events.Clear();
            seen.Clear();
            FacingLeft = false;
            current = 0;
        }

        void VisitRoom(Dictionary<int, List<Visit>> log, int room, bool start)
        {
            List<Visit> visits;
            if (!log.TryGetValue(room, out visits))
                log[room] = visits = new List<Visit>();
            visits.RemoveAll(v => v.Start > Now);
            if (visits.Count > 0)
                visits.Last().End = Math.Min(visits.Last().End, Now);
            if (start)
                visits.Add(new Visit { Start = Now });
        }

        public void See(IEnumerable<int> rooms)
        {
            var next = new HashSet<int>(rooms);
            foreach (var r in seen)
                if (!next.Contains(r))
                    VisitRoom(visible, r, false);
            foreach (var r in next)
                if (!seen.Contains(r))
                    VisitRoom(visible, r, true);
            seen.Clear();
            seen.UnionWith(next);
        }

        public void Enter(int room)
        {
            if (current > 0)
                VisitRoom(entered, current, false);
            current = room;
            VisitRoom(entered, current, true);
        }

        public double SinceEvent(string id)
        {
            List<double> at;
            if (events.TryGetValue(id, out at))
                for (int i = at.Count - 1; i >= 0; i--)
                    if (at[i] <= Now)
                        return Now - at[i];
            return -1;
        }

        public void Trigger(string id)
        {
            List<double> at;
            if (!events.TryGetValue(id, out at))
                events[id] = at = new List<double>();
            at.RemoveAll(t => t > Now);
            at.Add(Now);
        }

        public double Elapsed(int room, PreviewSpec spec, bool travel = false)
        {
            string clock = spec.Text("clock");
            bool camera = clock == "visible", local = camera || clock == "screen";
            string start = spec.Text("startOn", local ? "screenEnter" : "load");
            string exit = spec.Text("onExit", "continue");
            List<Visit> visits;
            (camera ? visible : entered).TryGetValue(room, out visits);
            Visit recent = visits == null ? null : visits.LastOrDefault(v => v.Start <= Now);
            if (exit == "reset" && start != "firstEnter" && (recent == null || recent.End <= Now))
                return -1;
            double begin = 0;
            if (start == "screenEnter" || start == "firstEnter")
            {
                if (recent == null)
                    return -1;
                begin = start == "firstEnter" || travel && !spec.Flag("resetScroll") ? visits[0].Start : recent.Start;
            }

            if (start == "event")
            {
                List<double> times;
                if (!events.TryGetValue(spec.Text("eventId", spec.Id), out times) || !times.Any(t => t <= Now))
                    return -1;
                begin = times.Last(t => t <= Now);
            }

            if (local || exit == "freeze")
                return visits == null ? -1 : visits.Sum(v => Math.Max(0, Math.Min(v.End, Now) - Math.Max(v.Start, begin)));
            return Now - begin;
        }
    }

    internal sealed class PreviewSpec
    {
        internal readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.Ordinal);
        internal readonly List<PreviewSpec> Reveals = new List<PreviewSpec>();
        internal readonly List<PreviewTrack> Tracks = new List<PreviewTrack>();
        internal readonly List<PreviewSpec> Parents = new List<PreviewSpec>();
        internal CanvasObject Item;
        internal SceneLayerItem Layer, FrontLayer;
        internal string[] FramesOnDisk;
        internal string MaskPath;
        internal int[] AnimationCells;
        internal string Id
        {
            get
            {
                return Item.Part ?? Item.Id;
            }
        }

        internal string Kind
        {
            get
            {
                return Item.Kind.ToLowerInvariant();
            }
        }

        internal int Pass;
        internal string Path;
        internal bool Vertical, Flipped, Random;
        internal int Columns = 1, Rows = 1, Frames = 1;
        internal double Rate, Strip, Fps;
        internal double[] Seconds;
        internal Point Native;
        internal string Text(string key, string fallback = "")
        {
            string text;
            return Values.TryGetValue(key, out text) ? text : fallback;
        }

        internal static double Number(string s, double fallback = 0)
        {
            double n;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out n) && Math.Abs(n) < 1e8 ? n : fallback;
        }

        internal double N(string key, double fallback = 0)
        {
            return Number(Text(key), fallback);
        }

        internal bool Flag(string key, bool fallback = false)
        {
            var value = Text(key);
            return value.Length == 0 ? fallback : value == "true" || value == "1" || value == "True";
        }

        internal static Point Pair(string value, double fallback = 0)
        {
            var p = value.Split(',');
            return new Point(Number(p[0], fallback), Number(p.Length > 1 ? p[1] : p[0], fallback));
        }

        internal Point XY(string key, double fallback = 0)
        {
            return Pair(Text(key), fallback);
        }

        internal Rect Box()
        {
            var parts = Text("rect").Split(',');
            if (parts.Length == 4)
                return new Rect(Number(parts[0]), Number(parts[1]), Math.Max(0, Number(parts[2])), Math.Max(0, Number(parts[3])));
            var p = XY("position");
            var size = XY("size");
            return new Rect(p.X, p.Y, Math.Max(0, size.X), Math.Max(0, size.Y));
        }

        double Duration(int n)
        {
            return Seconds != null && Seconds.Length > 0 ? Seconds[n % Seconds.Length] : Fps > 0 ? 1 / Fps : 1;
        }

        internal int Frame(double elapsed)
        {
            if (elapsed < 0 && Flag("hideBeforeStart"))
                return -1;
            string mode = Text("playback", "loop");
            int first = Math.Max(0, Math.Min(Frames - 1, (int)N("firstFrame")));
            int last = Math.Max(first, Math.Min(Frames - 1, (int)N("lastFrame", Frames - 1)));
            if (mode == "manual")
                return Math.Max(0, Math.Min(Frames - 1, (int)N("frame")));
            int count = last - first + 1;
            int period = mode == "pingpong" && count > 1 ? count * 2 - 2 : count;
            bool reverse = Flag("reverse");
            int phase = 0;
            if (Flag("randomStart", Random))
            {
                uint seed = 17;
                foreach (char ch in Text("syncGroup", Id))
                    seed = unchecked(seed * 31 + ch);
                phase = (int)(seed % (uint)period);
            }

            int initial = (int)N("startFrame", -1);
            if (initial >= first && initial <= last)
                phase = reverse ? last - initial : initial - first;
            if (Flag("paused") || !Flag("playing", true) || Flag("animationPaused"))
                elapsed = 0;
            elapsed = elapsed * N("speed", 1) * N("animationSpeed", 1) - N("delay");
            if (elapsed < 0 && Flag("hideBeforeStart"))
                return -1;
            double length = 0;
            for (int i = 0; i < period; i++)
            {
                int offset = i < count ? i : period - i;
                double duration = Duration(reverse ? last - offset : first + offset);
                length += duration;
                if (i < phase)
                    elapsed += duration;
            }

            if (length <= 0)
                return first;
            double loop = length + Math.Max(0, N("loopDelay"));
            int repeat = mode == "once" ? 1 : (int)N("repeat");
            if (repeat > 0 && elapsed >= loop * (repeat - 1) + length)
            {
                if (Flag("hideOnFinish"))
                    return -1;
                return Flag("holdLastFrame", true) ^ reverse ? last : first;
            }

            elapsed %= loop;
            for (int i = 0; i < period; i++)
            {
                int offset = i < count ? i : period - i;
                int frame = reverse ? last - offset : first + offset;
                if (elapsed < Duration(frame) || i == period - 1 || frame == (int)N("pauseOnFrame", -1))
                    return frame;
                elapsed -= Duration(frame);
            }

            return first;
        }
    }

    internal sealed class PreviewTrack
    {
        public string Property;
        public PreviewSpec Playback = new PreviewSpec();
        readonly List<Tuple<double, double[], string>> keys = new List<Tuple<double, double[], string>>();
        readonly string initial, kind;
        readonly bool color;
        public PreviewTrack(PreviewSpec owner, string property, XElement track, XElement animation)
        {
            Property = property;
            kind = animation.Name.LocalName;
            owner.Values.TryGetValue(property, out initial);
            Playback.Item = owner.Item;
            foreach (var a in track.Attributes().Concat(animation.Attributes()))
                Playback.Values[a.Name.LocalName] = a.Value;
            if (Playback.Text("id") != "")
                Playback.Values["eventId"] = Playback.Text("id");
            foreach (var key in track.Elements().Where(x => x.Name == "Key" || x.Name == "Point"))
            {
                string text = (string)key.Attribute("value") ?? (string)key.Attribute("position") ?? "0";
                double[] value;
                if (text.Length == 7 && text[0] == '#')
                {
                    color = true;
                    int c = Ui.Rgb(text);
                    value = new double[]
                    {
                        (c >> 16) & 255,
                        (c >> 8) & 255,
                        c & 255
                    };
                }
                else
                    value = text.Split(',').Select(v => PreviewSpec.Number(v)).ToArray();
                keys.Add(Tuple.Create(PreviewSpec.Number((string)key.Attribute("time")), value, (string)key.Attribute("easing") ?? Playback.Text("easing")));
            }

            keys.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        }

        static double Ease(double f, string kind)
        {
            f = Math.Max(0, Math.Min(1, f));
            switch (kind)
            {
                case "smooth":
                    return f * f * (3 - 2 * f);
                case "in":
                    return f * f;
                case "out":
                    return 1 - (1 - f) * (1 - f);
                case "step":
                    return f < 1 ? 0 : 1;
                default:
                    return f;
            }
        }

        static string Num(double n)
        {
            return n.ToString("R", CultureInfo.InvariantCulture);
        }

        public void Apply(PreviewSpec owner, double t)
        {
            if (initial == null)
                owner.Values.Remove(Property);
            else
                owner.Values[Property] = initial;
            t -= Playback.N("delay");
            if (t < 0)
                return;
            double end = Playback.N("duration", Playback.N("period", keys.Count == 0 ? 1 : keys.Last().Item1));
            if (end <= 0)
                return;
            string mode = Playback.Text("playback", "loop");
            double cycles = t / end, repeat = mode == "once" ? 1 : Playback.N("repeat");
            bool ping = mode == "pingpong", reverse = Playback.Flag("reverse");
            double cycle = ping ? 2 : 1, phase = (cycles + Playback.N("phase")) % cycle;
            if (phase < 0)
                phase += cycle;
            if (phase > 1)
                phase = 2 - phase;
            if (repeat > 0 && cycles >= repeat * cycle)
                phase = ping ? 0 : 1;
            if (reverse)
                phase = 1 - phase;
            double angle = phase * 2 * Math.PI;
            if (kind == "Spin")
            {
                owner.Values[Property] = Num(owner.N(Property) + (t * Playback.N("speed", 90) * (reverse ? -1 : 1) + Playback.N("phase") * 360) % 360);
                return;
            }

            if (kind == "Orbit")
            {
                var center = Playback.XY("center");
                var radius = Playback.XY("radius", 30);
                owner.Values[Property] = Num(center.X + radius.X * Math.Cos(angle)) + "," + Num(center.Y + radius.Y * Math.Sin(angle));
                return;
            }

            if (kind == "Oscillate" || kind == "Noise" || kind == "Pulse")
            {
                var raw = kind == "Pulse" ? Playback.Text("amount", ".015") : Playback.Text("amplitude", "1");
                var amp = PreviewSpec.Pair(raw);
                var zero = owner.XY(Property, Property == "intensity" || Property == "scale" || Property == "opacity" ? 1 : 0);
                double f = kind == "Noise" ? 2 * MegaMappingExpansion.Construction.ScenicMath.Noise(t * Playback.N("frequency", 1)) - 1 : Math.Sin(angle);
                owner.Values[Property] = Num(zero.X + amp.X * f) + (raw.Contains(",") ? "," + Num(zero.Y + amp.Y * f) : "");
                return;
            }

            if (keys.Count == 0)
                return;
            int k = 0;
            t = phase * end;
            while (k + 1 < keys.Count && keys[k + 1].Item1 <= t)
                k++;
            var a = keys[k];
            var b = keys[Math.Min(keys.Count - 1, k + 1)];
            double mix = Ease((t - a.Item1) / Math.Max(.000001, b.Item1 - a.Item1), b.Item3);
            var values = a.Item2.Zip(b.Item2, (x, y) => x + (y - x) * mix);
            owner.Values[Property] = color ? "#" + string.Concat(values.Select(v => ((int)Math.Round(v)).ToString("X2"))) : string.Join(",", values.Select(Num));
        }
    }
}
