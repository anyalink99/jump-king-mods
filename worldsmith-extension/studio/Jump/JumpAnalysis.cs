using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using System.Windows;
using WorldsmithExtension.Live;

namespace WorldsmithExtension.Studio
{
    internal sealed class JumpLedge
    {
        internal int Room, Left, Right, Y, Step, Support, Depth;
        internal bool OnSand;
        internal int Half = 9, Other = 9;
        internal float Clearance(JumpPoint p)
        {
            return Math.Min(p.X - Half - Left, Right - p.X - Other);
        }

        internal bool Hit(JumpPath path)
        {
            if (path == null || path.Impact < 0 || !path.Stable || path.Note != "")
                return false;
            var p = path.Points[path.Impact];
            return Math.Abs((p.Y + (Room - 1) * 360) - Y) < 1 && (int)p.X + Other > Left && (int)p.X - Half < Right;
        }

        internal static string Intervals(IEnumerable<int> values)
        {
            var list = new List<string>();
            int a = -1, b = -1;
            foreach (int n in values.Distinct().OrderBy(v => v).Concat(new[] { int.MaxValue }))
            {
                if (n != b + 1)
                {
                    if (a > 0)
                        list.Add(a == b ? a.ToString() : a + "–" + b);
                    a = n;
                }

                b = n;
            }

            return string.Join(", ", list);
        }

        public string Ranges(IEnumerable<JumpPath> paths)
        {
            var results = paths.Where(p => p.Offset == 0).ToArray();
            var successes = results.Where(Hit).ToArray();
            if (successes.Length == 0)
                return "No stable hits · " + results.Length + " sampled";
            if (results.Any(p=>p.Frames!=p.F))
                return string.Join(", ",successes.OrderBy(p=>p.Frames).Select(p=>p.Frames.ToString("0.#####"))) +
                    " F · sampled hits";
            var misses = new List<string>();
            var good = new HashSet<int>(successes.Select(p => p.F));
            foreach (int f in good.SelectMany(n => new[] { n - 1, n + 1 }).Where(n => !good.Contains(n)).Distinct().OrderBy(n => n))
            {
                var miss = results.FirstOrDefault(p => p.F == f);
                if (miss == null)
                    continue;
                string why = miss.Note;
                if (why == "" && miss.Impact >= 0)
                {
                    var p = miss.Points[miss.Impact];
                    why = p.Room != Room ? "room " + p.Room : p.X + Other <= Left ? "left" : p.X - Half >= Right ? "right" : "different ledge";
                }

                misses.Add(f + "F " + why);
            }

            float min = successes.Min(p => Clearance(p.Points[p.Impact]));
            return Intervals(successes.Select(p => p.F)) + " F   ·   " + min.ToString("0.#") + " px min edge\n" + string.Join("    ", misses);
        }

        static bool Surface(int color)
        {
            if (TerrainInk.Empty(color))
                return false;
            int rgb = color & 0xffffff;
            return rgb == 0 || rgb == 0x00ffff || rgb == 0xffff00 || rgb == 0xff6a00;
        }

        internal static JumpLedge Find(int number, int step, int[] cells, int x, int y, bool pin, out string reason, int width = 18, int height = 26, bool free = false)
        {
            reason = "Point at a level surface";
            if (cells == null)
            {
                reason = "Room has no collision layer";
                return null;
            }

            if (x < 0 || x > 480 || width < 1 || height < 1) return null;
            int lo = Math.Max(0, x - width / 2), hi = Math.Min(480, x - width / 2 + width);
            Func<int,int,bool> sand = (i,k) => k >= 0 && k < 360 && Tile.Parse(cells[k * 480 + i]) == Tile.Sand;
            Func<int,int,bool> top = (i,k) => Surface(cells[k * 480 + i]) &&
                (k == 0 || !Surface(cells[(k - 1) * 480 + i]) || sand(i,k-1) && !sand(i,k));
            int best = 49;
            JumpLedge chosen = null;
            for (int j = Math.Max(0, y - 48); j <= Math.Min(360, y + 48); j++)
            {
                int dist = Math.Abs(j - y);
                if (dist >= best || free && dist != 0) continue;
                int anchor = -1, support = 0, depth = 0;
                for (int i = pin ? lo : x; i < (pin ? hi : Math.Min(480,x + 1)); i++)
                {
                    bool inside = pin && dist == 0 && sand(i,j-1);
                    if (inside || j < 360 && j % step == 0 && top(i,j))
                    {
                        if (anchor < 0 || Math.Abs(i-x) < Math.Abs(anchor-x)) anchor = i;
                        support++;
                        if (inside)
                        {
                            int k = j;
                            while (k > 0 && sand(i,k-1)) k--;
                            depth = Math.Max(depth, j-k);
                        }
                    }
                }
                if (anchor < 0 && !free) continue;
                if (pin)
                {
                    bool clear = true;
                    for (int k = Math.Max(0,j-height); k < j && clear; k++)
                        for (int i = lo; i < hi; i++)
                            if (Surface(cells[k*480+i]) && !sand(i,k)) { clear = false; break; }
                    if (!clear)
                    {
                        reason = "Needs " + width + " × " + height + " px of clearance";
                        continue;
                    }
                }
                int left = anchor < 0 ? x : anchor, right = left + 1;
                if (anchor >= 0 && j < 360)
                {
                    while (left > 0 && top(left-1,j)) left--;
                    while (right < 480 && top(right,j)) right++;
                }
                chosen = new JumpLedge { Room = number, Left = left, Right = right, Y = j, Step = step,
                    Half = width/2, Other = width-width/2, Support = support, Depth = depth, OnSand = depth > 0 || anchor >= 0 && sand(anchor,j) };
                best = dist;
            }

            if (chosen != null)
                reason = "";
            return chosen;
        }

        internal int[] Resize(int[] original, bool left, int desired)
        {
            int edge = left ? Left : Right, delta = left ? -1 : 1;
            desired = Math.Max(0, Math.Min(480, (int)Math.Round(desired / (double)Step) * Step));
            desired = left ? Math.Min(Right - Step, desired) : Math.Max(Left + Step, desired);
            if (edge == desired)
                return original;
            int donor = original[Y * 480 + (left ? Left : Right - 1)];
            int[] changed = (int[])original.Clone();
            bool grow = (desired - edge) * delta > 0;
            for (int x = Math.Min(edge, desired); x < Math.Max(edge, desired); x++)
                for (int y = Y; y < Y + Step; y++)
                {
                    int i = y * 480 + x;
                    if (grow ? !TerrainInk.Empty(original[i]) : original[i] != donor)
                        throw new InvalidOperationException("Edge intersects another material");
                    changed[i] = grow ? donor : 0;
                }

            return changed;
        }
    }

    internal sealed class JumpAtlas
    {
        internal Document Owner;
        internal int[] Pixels;
        internal string Shapes;
        internal JumpRoom Room;
        internal bool Matches(Document doc, int[] pixels, string shapes)
        {
            return Owner == doc && Pixels == pixels && Shapes == shapes;
        }

        internal static JumpRoom Make(int number, int step, int[] pixels, string shapes, Func<int, int, bool> neighbor)
        {
            var aliases = new Dictionary<int, byte>();
            if (!string.IsNullOrEmpty(shapes))
                foreach (var e in MapProject.Parse(shapes).Descendants("Slope"))
                {
                    int face = Array.IndexOf(new[] { "TopLeft", "TopRight", "BottomLeft", "BottomRight" }, (string)e.Attribute("shape"));
                    var source = ((string)e.Attribute("source") ?? "").ToLowerInvariant();
                    aliases[Ui.Rgb((string)e.Attribute("color") ?? "") & 0xffffff] = (byte)(face >= 0 && (source == "#ff0000" || source == "#000000") ? 8 + face : 14);
                }

            var room = new JumpRoom
            {
                Number = number,
                Step = step,
                Cells = new byte[480 * 360 / step / step]
            };
            Func<int, int, bool> solid = (x, y) => x < 0 || x >= 480 ? true : y < 0 || y >= 360 ? neighbor != null && neighbor(x, y) : Neighbor(pixels[y * 480 + x]);
            int index = 0;
            for (int y = 0; y < 360; y += step)
                for (int x = 0; x < 480; x += step)
                {
                    int c = pixels[y * 480 + x];
                    byte id = Tile.Parse(c);
                    if ((c & 0xffffff) == 0x808080)
                        id = 0;
                    byte alias;
                    if (!TerrainInk.Empty(c) && aliases.TryGetValue(c & 0xffffff, out alias))
                        id = alias;
                    else if (id == 8)
                    {
                        bool right = solid(x + step, y), left = solid(x - step, y), down = solid(x, y + step), up = solid(x, y - step);
                        id = (byte)(right && down ? 8 : left && down ? 9 : right && up ? 10 : left && up ? 11 : 14);
                    }
                    else if (id == Tile.Foreign && (c >> 24) == -1)
                    {
                        int red = (c >> 16) & 255;
                        if ((c & 65535) == 255)
                        {
                            if (x >= 240)
                                room.Right = red;
                            else
                                room.Left = red;
                            id = Tile.Empty;
                        }

                        if ((c & 65535) == 65280)
                        {
                            room.Wind = true;
                            if (red >= 192 && red < 240)
                            {
                                room.Intensity = 1 + (red - 192) % 16;
                                if (red >= 208)
                                    room.WindDirection = red < 224 ? -1 : 1;
                            }

                            id = Tile.Empty;
                        }
                    }

                    room.Cells[index++] = id;
                }

            return room;
        }

        internal static bool Neighbor(int pixel)
        {
            int kind = Tile.Parse(pixel);
            return kind >= 1 && kind <= 4 || kind == 8 || !TerrainInk.Empty(pixel) && (pixel & 0xffffff) == 0x808080;
        }
    }

    // one worker per open jump inspector. stdin closes when the editor exits
    internal sealed class JumpClient : IDisposable
    {
        Process process;
        BinaryReader reader;
        BinaryWriter writer;
        volatile bool closed;
        int generation;
        readonly SemaphoreSlim busy = new SemaphoreSlim(1);
        readonly LinkedList<Tuple<JumpSeed, JumpPath>> recent = new LinkedList<Tuple<JumpSeed, JumpPath>>();
        internal static bool Reusable(JumpSeed prior, JumpSeed next, JumpPath path)
        {
            if (prior.Width != next.Width || prior.Height != next.Height || prior.Settle != next.Settle || !prior.Feet.Equals(next.Feet) || !prior.Start.Equals(next.Start) || prior.Direction != next.Direction || prior.Count != next.Count || prior.Ticks != next.Ticks || prior.Air != next.Air || prior.Subframe != next.Subframe || path.Note != "" || path.Impact < 0)
                return false;
            var old = prior.Rooms.ToDictionary(r => r.Number);
            if (old.Count != next.Rooms.Count)
                return false;
            foreach (var room in next.Rooms)
            {
                JumpRoom src;
                if (!old.TryGetValue(room.Number, out src) || src.Step != room.Step || src.Left != room.Left || src.Right != room.Right || src.Wind != room.Wind || src.WindDirection != room.WindDirection || src.Intensity != room.Intensity)
                    return false;
                if (src.Cells == room.Cells)
                    continue;
                // sweep each segment including both support rows and one adjacent slope cell
                int step = room.Step, w = 480 / step;
                var previous = path.Points[0];
                foreach (var p in path.Points)
                {
                    if (Math.Abs(p.X - previous.X) > 240 || Math.Abs(p.Y - previous.Y) > 180)
                        return false;
                    int left = Math.Max(0, (int)Math.Min(previous.X, p.X) - next.Width/2 - 2 - step) / step;
                    int right = Math.Min(479, (int)Math.Max(previous.X, p.X) + (next.Width+1)/2 + 2 + step) / step;
                    int top = Math.Max(0, (int)Math.Min(previous.Y, p.Y) + (room.Number - 1) * 360 - next.Height - 2 - step) / step;
                    int bottom = Math.Min(359, (int)Math.Max(previous.Y, p.Y) + (room.Number - 1) * 360 + 3 + step) / step;
                    for (int y = top; y <= bottom; y++)
                        for (int x = left; x <= right; x++)
                            if (src.Cells[y * w + x] != room.Cells[y * w + x])
                                return false;
                    previous = p;
                }
            }

            return true;
        }

        internal void Cancel()
        {
            Interlocked.Increment(ref generation);
        }

        internal void Start()
        {
            if (process != null && !process.HasExited)
                return;
            if (process != null)
            {
                var reason = process.StandardError.ReadToEnd();
                Close();
                if (!string.IsNullOrWhiteSpace(reason))
                    throw new InvalidOperationException(reason.Trim());
            }

            string game = GuideSilhouette.Game();
            if (string.IsNullOrEmpty(game))
                throw new InvalidOperationException("Jump King installation not found");
            var exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"mapping\StudioJump.exe");
            if (!File.Exists(exe))
                throw new InvalidOperationException("Reinstall Studio with mapping/StudioJump.exe");
            process = Process.Start(new ProcessStartInfo(exe, "\"" + game.TrimEnd('\\') + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(exe) });
            reader = new BinaryReader(process.StandardOutput.BaseStream);
            writer = new BinaryWriter(process.StandardInput.BaseStream);
        }

        void Close()
        {
            if (process == null)
                return;
            try
            {
                process.StandardInput.Close();
                if (!process.WaitForExit(150))
                    process.Kill();
            }
            catch (InvalidOperationException)
            {
            }
            finally
            {
                process.Dispose();
                process = null;
            }
        }

        internal static IEnumerable<Tuple<int, int>> Requests(int f, int step, int max, bool range, bool sensitivity, bool target, bool air)
        {
            yield return Tuple.Create(f, 0);
            if (air)
                yield break;
            if (sensitivity)
                foreach (int offset in new[]
                {
                    -step,
                    step
                }

                )
                    yield return Tuple.Create(f, offset);
            int radius = target ? max : range ? 3 : sensitivity ? 1 : 0;
            for (int gap = 1; gap <= radius; gap++)
                foreach (int next in new[]
                {
                    f - gap,
                    f + gap
                }

                )
                    if (next >= 1 && next <= max)
                        yield return Tuple.Create(next, 0);
        }

        internal void Schedule(JumpSeed seed, IEnumerable<Tuple<int, int>> requests, Action<JumpPath> update, Action<string> finish)
        {
            Schedule(seed,requests.Select(p=>Tuple.Create((double)p.Item1,p.Item2)),update,finish);
        }

        internal async void Schedule(JumpSeed seed, IEnumerable<Tuple<double, int>> requests, Action<JumpPath> update, Action<string> finish)
        {
            int key = Interlocked.Increment(ref generation);
            await busy.WaitAsync();
            try
            {
                if (key != generation || closed)
                    return;
                await Task.Run(() =>
                {
                    if (key != generation || closed)
                        return;
                    Start();
                    writer.Write((byte)1);
                    seed.Write(writer);
                    writer.Flush();
                });
                foreach (var input in requests)
                {
                    if (key != generation || closed)
                        return;
                    var path = await Task.Run(() =>
                    {
                        var hit = recent.FirstOrDefault(e => e.Item2.Frames == input.Item1 && e.Item2.Offset == input.Item2 && Reusable(e.Item1, seed, e.Item2));
                        if (hit != null)
                            return hit.Item2;
                        writer.Write((byte)2);
                        writer.Write(input.Item1);
                        writer.Write(input.Item2);
                        writer.Flush();
                        var result = JumpPath.Read(reader);
                        result.Exact = input.Item1;
                        if (result.Impact >= 0 && result.Note == "")
                        {
                            recent.AddFirst(Tuple.Create(seed, result));
                            var distinct = new HashSet<byte[]>();
                            int memory = 0;
                            foreach (var item in recent)
                                foreach (var room in item.Item1.Rooms)
                                    if (distinct.Add(room.Cells))
                                        memory += room.Cells.Length;
                            if (memory > 24 * 1024 * 1024)
                                while (recent.Count > 1 && recent.Last.Value.Item1 != seed)
                                    recent.RemoveLast();
                            while (recent.Count > 76)
                                recent.RemoveLast();
                        }

                        return result;
                    });
                    if (key != generation || closed)
                        return;
                    update(path);
                }

                finish("");
            }
            catch (Exception e)
            {
                string reason = process != null && process.HasExited ? process.StandardError.ReadToEnd().Trim() : "";
                Close();
                if (key == generation && !closed)
                    finish(reason == "" ? e.GetBaseException().Message : reason);
            }
            finally
            {
                busy.Release();
            }
        }

        public void Dispose()
        {
            closed = true;
            Cancel();
            Task.Run(async delegate
            {
                await busy.WaitAsync();
                try
                {
                    Close();
                }
                finally
                {
                    busy.Release();
                }
            });
        }
    }
}
