using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MegaMappingExpansion;
using WorldsmithExtension.Live;

namespace WorldsmithExtension.Studio
{
    internal sealed class JumpTool : IDisposable
    {
        internal readonly JumpClient Client = new JumpClient();
        internal readonly Dictionary<int, JumpAtlas> Cache = new Dictionary<int, JumpAtlas>();
        internal readonly List<JumpPath> Paths = new List<JumpPath>();
        internal JumpPath Path, Reference, Actual, Shadow;
        internal JumpPoint Pin;
        internal JumpStart Start;
        internal JumpLedge Target, Original;
        internal int Direction = 1, Max = 35, WindTicks, Attempt, Revision, Generation;
        internal double F = 17, Interval = 17, SavedF, Phase, ArcDistance;
        internal int SavedDirection, Width = 18, Height = 26, Settle;
        internal string Contact = "", Preferences;
        internal bool FromMap;
        internal int SandDepth = -1;
        internal IEnumerable<Tuple<double,int>> Samples(int step, bool aiming)
        {
            double at=Effective,delta=Increment;
            var seen=new HashSet<double>();
            seen.Add(at);
            yield return Tuple.Create(at,0);
            if(Air)yield break;
            if(Sensitive && !aiming)
                foreach(int offset in new[]{-step,step})yield return Tuple.Create(at,offset);
            int radius=aiming?3:Target!=null?Max:Range?3:Sensitive?1:0;
            if (radius==0)yield break;
            // sample around the requested substep first. broad scans stay on a coarse grid
            for(int gap=1;gap<=radius;gap++)
                foreach(double stride in gap==1 ? new[]{delta,Math.Max(1,Math.Round(1/delta))*delta} :
                    new[]{Math.Max(1,Math.Round(1/delta))*delta})
                    foreach(int sign in new[]{-1,1})
                    {
                        double v=Math.Round(at+gap*sign*stride,10);
                        if(v>=1&&v<=Max&&seen.Add(v))yield return Tuple.Create(v,0);
                    }
            if(!aiming || delta>=1)yield break;
            // refine the nearest simulated point without scanning every possible timing
            for(double d=.5;d>delta/2;d*=.5)
            {
                double center=Effective;
                foreach(int sign in new[]{-1,1})
                {
                    double v=Math.Round((center+sign*d)/delta)*delta;
                    if(v>=1&&v<=Max&&seen.Add(v))yield return Tuple.Create(v,0);
                }
            }
        }
        internal bool Adjusting, Free, HoldDirection, ResizeEnabled;
        internal Point Grab, Aim;
        internal double Increment { get { return !Subframe ? 1 : Interval > 0 ? Interval/17 : .01; } }
        internal double Effective
        {
            get
            {
                double step = Subframe ? Interval/17 : 1;
                return Math.Max(1, Math.Min(Max, step <= 0 ? F : Math.Floor(F/step + .5 + 1e-10)*step));
            }
        }
        internal static bool Number(string raw, out double result)
        {
            return double.TryParse(raw.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out result) && !double.IsNaN(result) && !double.IsInfinity(result);
        }
        internal void ReadSize(string xml)
        {
            var size=KingBody.Read(xml);
            Width=size.Width;
            Height=size.Height;
        }
        internal bool Dragging, Resize, Left, PickTarget, Range, Sensitive, ShowActual = true, Follow, Air, Working, Subframe, Valid;
        internal Document ResizeDoc;
        internal int[] Preview, Before;
        internal long Identity, Build;
        internal string Error = "", Risk = "";
        internal Action Update;
        internal string[] Settings;
        internal void Clear()
        {
            Generation++;
            Client.Cancel();
            Paths.Clear();
            Path = null;
            Working = false;
            Valid = false;
            Error = Risk = "";
        }

        internal static int Divergence(JumpPath draft, JumpPath real, bool shadow = false)
        {
            if (draft == null || real == null || draft.Launch < 0 || real.Launch < 0)
                return -2;
            for (int i = 0; i < draft.Points.Count - draft.Launch && i < real.Points.Count - real.Launch; i++)
            {
                var a = draft.Points[draft.Launch + i];
                var b = real.Points[real.Launch + i];
                bool brake = shadow && draft.Launch + i == draft.Impact && real.Launch + i == real.Impact;
                if (a.X != b.X || a.Y != b.Y || !brake && a.VX != b.VX || a.VY != b.VY || a.Room != b.Room)
                    return i;
                if (draft.Launch + i == draft.Impact || real.Launch + i == real.Impact)
                    return draft.Launch + i == draft.Impact && real.Launch + i == real.Impact ? -1 : i;
            }

            return -2;
        }

        internal string Compare()
        {
            if (Actual == null || Actual.Points.Count == 0)
                return "";
            var a = Actual.Points[0];
            string result = "Last jump    " + Actual.F + "F   ·   " + a.VX.ToString("0.##") + ", " + a.VY.ToString("0.##");
            if (Actual.Impact >= 0)
                result += "\nRoom " + Actual.Points[Actual.Impact].Room + "   ·   contact +" + Actual.Impact;
            int delta = Divergence(Path, Actual);
            if (delta >= 0)
                result += "\nFirst difference   +" + delta + " ticks";
            if (delta == -1)
                result += "\nMatches through first contact";
            if (LiveLink.JumpWarning != "")
                result += "\n" + LiveLink.JumpWarning;
            return result;
        }

        internal bool Checked
        {
            get
            {
                return Risk == "" && !Working && Actual != null && Actual.Stable && Path != null && Path.Stable && Path.F == Actual.F && Attempt > 0 && Identity != 0 && Build != 0 && LiveLink.Connected && Attempt == LiveLink.JumpAttempt && Identity == LiveLink.JumpIdentity && Build == LiveLink.JumpBuild && Revision == LiveLink.JumpRevision && !LiveLink.Pending && !Subframe && !Air && LiveLink.PoseFresh && Revision == LiveLink.Acknowledged && LiveLink.JumpWarning == "" && Divergence(Path, Actual) == -1 && Divergence(Shadow, Actual, true) == -1;
            }
        }

        internal static string Outcome(JumpPath path)
        {
            if (path == null)
                return "…";
            if (path.Impact < 0)
                return path.Note;
            var p = path.Points[path.Impact];
            return "Room " + p.Room + "    ·    " + p.X.ToString("0.#") + ", " + p.LocalY.ToString("0.#") + "\n" + (path.Note != "" ? path.Note : path.Sliding ? "Slide · stopped" : path.Stable ? "Supported +3" : "First contact") + (p.Is(JumpEvent.Splat) ? "   ·   splat" : "");
        }

        public void Dispose()
        {
            Client.Dispose();
        }
    }

    internal sealed partial class Viewport
    {
        internal JumpTool Jump;
        internal static int[] JumpPixels(Document doc)
        {
            var layer = doc.Data.Layers.FirstOrDefault(l => l.Role == "Collision");
            if (layer == null) return null;
            return doc.Session != null && doc.Session.Switches.Enabled
                ? doc.Session.Switches.Project(doc,layer.Cels[0]) : layer.Cels[0];
        }

        internal static bool GrabArc(JumpTool j, RoomPane room, Point pixel)
        {
            if (j.Path == null || j.Path.Launch < 0) return false;
            var pts = j.Path.Points;
            var p = new Point(pixel.X,pixel.Y-(room.Doc.Project.Screen-1)*360);
            if (Math.Abs(p.X-j.Pin.X) <= j.Width/2 && p.Y <= j.Pin.Y + 2 && p.Y >= j.Pin.Y-j.Height) return false;
            double best = Math.Max(3,8/room.Z);
            int start = j.Path.Launch, end = j.Path.Impact < 0 ? pts.Count-1 : j.Path.Impact;
            bool hit = false;
            for (int i = start; i < end; i++)
            {
                var a = new Point(pts[i].X,pts[i].Y);
                var v = new Point(pts[i+1].X,pts[i+1].Y)-a;
                if (v.Length > 60) continue;
                double t = Math.Min(1,Math.Max(0,Vector.Multiply(p-a,v)/Math.Max(.0001,v.LengthSquared)));
                double distance = (p-a-v*t).Length;
                if (distance > best) continue;
                best = distance;
                j.Phase = (i-start+t)/(end-start);
                hit = true;
            }
            return hit;
        }

        internal static double Miss(JumpPath path, JumpTool j)
        {
            if (path.Launch < 0) return double.MaxValue;
            int end = path.Impact < 0 ? path.Points.Count-1 : path.Impact;
            var pt = path.Points[path.Launch + (int)Math.Round((end-path.Launch)*j.Phase)];
            return (j.Aim-new Point(pt.X,pt.Y)).Length;
        }

        internal bool JumpDown(Point pointer, MouseButton button)
        {
            var j = Jump;
            if (j == null)
                return false;
            var room = At(pointer);
            if (room == null || room.Candidate)
                return true;
            var pixel = room.Pixel(pointer, 1);
            if (!j.PickTarget && !j.Follow && !j.Air && button == MouseButton.Left && !j.ResizeEnabled &&
                GrabArc(j, room, pixel))
            {
                j.SavedF = j.F;
                j.SavedDirection = j.Direction;
                j.Grab = j.Aim = new Point(pixel.X, pixel.Y - (room.Doc.Project.Screen-1)*360);
                j.Adjusting = j.Dragging = true;
                CaptureMouse();
                return true;
            }
            if (j.ResizeEnabled && j.Target != null && j.Target.Room == room.Doc.Project.Screen && button == MouseButton.Left && Math.Abs(pixel.Y - j.Target.Y) <= Math.Max(5, 9 / room.Z) && Math.Min(Math.Abs(pixel.X - j.Target.Left), Math.Abs(pixel.X - j.Target.Right)) <= Math.Max(3, 8 / room.Z))
            {
                if (room.Doc.Session != null && room.Doc.Session.Switches.Enabled || room.Doc.Data.Layers.First(l => l.Role == "Collision").Locked)
                {
                    j.Error = "Collision layer is locked";
                    j.Update();
                    return true;
                }

                j.Resize = true;
                j.Original = j.Target;
                j.ResizeDoc = room.Doc;
                j.Left = Math.Abs(pixel.X - j.Target.Left) < Math.Abs(pixel.X - j.Target.Right);
                j.Before = JumpPixels(room.Doc);
                j.Preview = j.Before;
            }
            else
                j.PickTarget = button == MouseButton.Right || j.PickTarget;
            j.Dragging = true;
            CaptureMouse();
            JumpMove(pointer);
            return true;
        }

        internal bool JumpMove(Point pointer)
        {
            var j = Jump;
            if (j == null || panning)
                return false;
            if (!j.Dragging)
                return false;
            var room = At(pointer);
            if (room == null || room.Candidate)
                return true;
            var p = room.Pixel(pointer, 1);
            int x = (int)p.X, y = (int)p.Y;
            if (j.Adjusting)
            {
                var aim = new Point(x, y - (room.Doc.Project.Screen-1)*360);
                if (aim == j.Aim) return true;
                j.Aim = aim;
                double dx = aim.X - j.Pin.X;
                if (!j.HoldDirection) j.Direction = Math.Abs(dx) <= 4 ? 0 : Math.Sign(dx);
                double hold = j.SavedF + (j.Grab.Y-aim.Y)/6.0 +
                    (Math.Abs(dx)-Math.Abs(j.Grab.X-j.Pin.X))/12.0;
                j.F = Math.Min(j.Max, Math.Max(1, Math.Round(hold/j.Increment)*j.Increment));
                AnalyzeJump();
                return true;
            }
            if (j.Resize)
            {
                if (room.Doc != j.ResizeDoc)
                    return true;
                var src = j.Original;
                try
                {
                    var cells = src.Resize(j.Before, j.Left, x);
                    int anchor = j.Left ? src.Right - 1 : src.Left;
                    string warn;
                    var ledge = JumpLedge.Find(src.Room, src.Step, cells, anchor, src.Y, false, out warn);
                    if (ledge == null || ledge.Y != src.Y)
                        throw new InvalidOperationException("Keep one connected edge");
                    if (ledge.Left == j.Target.Left && ledge.Right == j.Target.Right)
                        return true;
                    j.Target = ledge;
                    j.Preview = cells;
                }
                catch (Exception e)
                {
                    j.Error = e.Message;
                    j.Update();
                    return true;
                }
            }
            else
            {
                string reason;
                int roomId = room.Doc.Project.Screen;
                j.ReadSize(JumpSettings()[3]);
                var target = JumpLedge.Find(roomId, room.Doc.Project.Step, JumpPixels(room.Doc), x, y, !j.PickTarget, out reason, j.Width, j.Height, j.Free && !j.PickTarget);
                if (!j.PickTarget)
                    j.Contact = target == null ? "" : target.OnSand ? "Sand · " + target.Depth + " px deep" :
                        target.Support + " / " + j.Width + " px supported";
                if (j.PickTarget)
                {
                    if (target == null)
                    {
                        j.Error = reason;
                        j.Update();
                        return true;
                    }

                    j.Target = target;
                }
                else
                {
                    j.Follow = false;
                    j.SandDepth = target == null || !target.OnSand ? -1 : target.Depth;
                    j.Air = j.Free && target != null && target.Support == 0;
                    j.Start = default(JumpStart);
                    var pin = new JumpPoint
                    {
                        Room = roomId,
                        X = x,
                        Y = (target == null ? y : target.Y) - (roomId - 1) * 360
                    };
                    if (pin.Equals(j.Pin) && j.Valid)
                        return true;
                    j.Pin = pin;
                    if (target == null)
                    {
                        j.Clear();
                        j.Error = reason;
                        j.Update();
                        InvalidateVisual();
                        return true;
                    }
                }
            }

            AnalyzeJump();
            return true;
        }

        internal bool JumpUp(Point pointer)
        {
            var j = Jump;
            if (j == null || !j.Dragging)
                return false;
            JumpMove(pointer);
            j.Dragging = false;
            j.PickTarget = false;
            bool adjust = j.Adjusting;
            j.Adjusting = false;
            ReleaseMouseCapture();
            if (adjust) { AnalyzeJump(true); return true; }
            if (j.Resize)
            {
                try
                {
                    var doc = j.ResizeDoc;
                    if (JumpPixels(doc) != j.Before || doc.Data.Layers.First(l => l.Role == "Collision").Locked)
                        throw new InvalidOperationException("Collision changed. Pick the edge again.");
                    if (j.Preview != j.Before)
                    {
                        doc.Edit(d => d.Layers.First(l => l.Role == "Collision").Cels[0] = j.Preview);
                        if (Changed != null)
                            Changed();
                    }
                }
                catch (Exception e)
                {
                    j.Target = j.Original;
                    j.Error = e.Message;
                }
                finally
                {
                    j.Resize = false;
                    j.Preview = j.Before = null;
                    j.ResizeDoc = null;
                }

                Refresh();
            }

            j.Update();
            return true;
        }

        internal void JumpCancel()
        {
            if (Jump == null || !Jump.Dragging)
                return;
            var j = Jump;
            j.Dragging = false;
            j.PickTarget = false;
            if (j.Adjusting)
            {
                j.Adjusting = false;
                j.F = j.SavedF;
                j.Direction = j.SavedDirection;
                AnalyzeJump();
            }
            if (j.Resize)
            {
                j.Target = j.Original;
                j.Resize = false;
                j.ResizeDoc = null;
                j.Before = j.Preview = null;
                AnalyzeJump();
            }
        }

        internal bool StaleJump()
        {
            var j = Jump;
            if (j == null || j.Dragging || !j.Valid)
                return false;
            return j.Cache.Values.Any(a => a.Pixels != JumpPixels(a.Owner)) || !JumpSettings().SequenceEqual(j.Settings);
        }

        string[] JumpSettings()
        {
            return new[]
            {
                MapProject.Slopes,
                MapProject.Scene,
                MappingFiles.Transitions,
                "level_settings.xml",
                "screens/mega-mapping-expansion/moving-platforms.xml",
                ChargeProfile.FileName
            }.Select(k => D.Texts.ContainsKey(k) ? D.Texts[k] : null).ToArray();
        }

        internal async void AnalyzeJump(bool finishAim = false)
        {
            var j = Jump;
            if (j == null)
                return;
            j.Clear();
            PaintJumpOverlay();
            if (j.Pin.Room == 0)
            {
                j.Update();
                return;
            }

            int generation = j.Generation;
            var origin = Doc;
            Func<bool> current = () => Jump == j && j.Generation == generation && Doc == origin;
            try
            {
                j.Working = true;
                j.Update();
                var seed = new JumpSeed
                {
                    Count = Doc.Project.Count,
                    Feet = j.Pin,
                    Direction = j.Direction,
                    Air = j.Air,
                    Ticks = j.WindTicks,
                    Subframe = j.Subframe
                };
                if (j.Follow && j.Start.Active)
                {
                    seed.Start = j.Start;
                    seed.Ticks = Math.Max(0, j.Start.Ticks);
                }

                UpdateLinks();
                j.Settings = JumpSettings();
                var numbers = new HashSet<int>();
                Action<int> add = n =>
                {
                    if (n >= 1 && n <= seed.Count)
                        numbers.Add(n);
                };
                for (int n = j.Pin.Room - 3; n <= j.Pin.Room + 1; n++)
                    add(n);
                if (j.Target != null)
                    add(j.Target.Room);
                foreach (var link in edges.Where(e => Math.Abs(e.Item1 - j.Pin.Room) <= 1))
                {
                    if (alternatives.Contains(link))
                    {
                        j.Risk = "Random room links";
                        continue;
                    }

                    if (numbers.Count < 15)
                    {
                        add(link.Item3);
                        add(link.Item3 + 1);
                        add(link.Item3 - 1);
                    }
                }

                foreach (int n in j.Cache.Keys.Where(n => !numbers.Contains(n)).ToArray())
                    j.Cache.Remove(n);
                var docs = new Dictionary<int, Document>();
                foreach (int n in numbers)
                {
                    var owner = n == Doc.Project.Screen ? Doc : Neighbor == null ? null : Doc.Session != null ? await Doc.Session.ReadRoom(n, current) : Neighbor(n);
                    if (!current())
                        return;
                    if (owner != null && JumpPixels(owner) != null)
                        docs[n] = owner;
                }

                if (!docs.ContainsKey(j.Pin.Room))
                    throw new InvalidOperationException("No collision data for the pin");
                var changed = new HashSet<int>();
                foreach (var pair in docs)
                {
                    int n = pair.Key;
                    JumpAtlas cache;
                    var pixels = pair.Value == j.ResizeDoc ? j.Preview : JumpPixels(pair.Value);
                    if (!j.Cache.TryGetValue(n, out cache) || !cache.Matches(pair.Value, pixels, j.Settings[0]))
                        changed.Add(n);
                }

                foreach (var pair in docs)
                {
                    int n = pair.Key;
                    var doc = pair.Value;
                    var pixels = doc == j.ResizeDoc ? j.Preview : JumpPixels(doc);
                    if (changed.Contains(n) || changed.Contains(n + 1) || changed.Contains(n - 1))
                    {
                        var room = JumpAtlas.Make(n, doc.Project.Step, pixels, j.Settings[0], (x, y) =>
                        {
                            Document neighbor;
                            if (!docs.TryGetValue(n + (y < 0 ? 1 : -1), out neighbor))
                                return false;
                            var adj = neighbor == j.ResizeDoc ? j.Preview : JumpPixels(neighbor);
                            return JumpAtlas.Neighbor(adj[((y + 360) % 360) * 480 + x]);
                        });
                        j.Cache[n] = new JumpAtlas
                        {
                            Owner = doc,
                            Pixels = pixels,
                            Shapes = j.Settings[0],
                            Room = room
                        };
                    }

                    var copy = j.Cache[n].Room;
                    var snapshot = new JumpRoom
                    {
                        Number = n,
                        Step = copy.Step,
                        Cells = copy.Cells,
                        Left = copy.Left,
                        Right = copy.Right,
                        Wind = copy.Wind,
                        WindDirection = copy.WindDirection,
                        Intensity = copy.Intensity
                    };
                    foreach (var link in edges.Where(e => e.Item1 == n && !alternatives.Contains(e)))
                        if (link.Item2 == "left")
                            snapshot.Left = link.Item3;
                        else
                            snapshot.Right = link.Item3;
                    seed.Rooms.Add(snapshot);
                }

                if (!string.IsNullOrEmpty(j.Settings[4]) && MapProject.Parse(j.Settings[4]).Descendants("Platform").Any())
                    j.Risk = "Moving platforms excluded";
                if ((j.Settings[1] ?? "").Contains("<Physics"))
                    j.Risk = "Custom physics excluded";
                if (alternatives.Count != 0)
                    j.Risk = "Random room links excluded";
                var source = seed.Rooms.First(r => r.Number == j.Pin.Room);
                foreach (int destination in new[]
                {
                    source.Left,
                    source.Right
                }

                )
                {
                    if (destination < 1 || destination > seed.Count || seed.Rooms.Any(r => r.Number == destination) || Neighbor == null)
                        continue;
                    var linked = Doc.Session != null ? await Doc.Session.ReadRoom(destination, current) : Neighbor(destination);
                    if (!current())
                        return;
                    if (linked != null && JumpPixels(linked) != null)
                    {
                        var pixels = JumpPixels(linked);
                        var room = JumpAtlas.Make(destination, linked.Project.Step, pixels, j.Settings[0], null);
                        j.Cache[destination] = new JumpAtlas
                        {
                            Owner = linked,
                            Pixels = pixels,
                            Shapes = j.Settings[0],
                            Room = room
                        };
                        seed.Rooms.Add(room);
                    }
                }

                int step = source.Step;
                j.ReadSize(j.Settings[3]);
                if (j.Follow && LiveLink.PoseFresh)
                {
                    j.Width=LiveLink.PlayerWidth;
                    j.Height=LiveLink.PlayerHeight;
                }
                if (j.FromMap)
                {
                    j.Interval = ChargeProfile.Read(j.Pin, j.Width, j.Height, JumpPixels(docs[j.Pin.Room]), j.Settings[3], j.Settings[5], j.Preferences);
                    seed.Subframe = j.Subframe = j.Interval > 0;
                }
                seed.Width = j.Width;
                seed.Height = j.Height;
                seed.Settle = j.Settle;
                j.Max = 35;
                for (int y = Math.Max(0,(int)j.Pin.LocalY - j.Height); y < Math.Min(360,j.Pin.LocalY); y++)
                    for (int x = Math.Max(0,(int)j.Pin.X - j.Width/2); x < Math.Min(480,j.Pin.X-j.Width/2+j.Width); x++)
                        if (source.Cells[y/step*(480/step)+x/step] == Tile.Water) j.Max = 72;
                if (j.Settle > 0) j.Risk = "Starts after " + j.Settle + " ticks";
                if (Doc.Session != null && Doc.Session.Switches.Enabled)
                    j.Risk = "Switch state frozen for this jump";
                if (j.Follow && !seed.Start.Active)
                    j.Risk = "Live momentum · previous block state estimated";
                else if (j.Follow)
                    j.Risk = "Live motion · draft collision";
                j.F = Math.Max(j.F, Math.Min(j.Max, seed.Start.Held));
                j.F = Math.Min(j.F, j.Max);
                j.Attempt = LiveLink.JumpAttempt;
                j.Revision = LiveLink.JumpRevision;
                j.Build = LiveLink.JumpBuild;
                j.Identity = LiveLink.JumpIdentity;
                j.Valid = true;
                j.Working = true;
                j.Update();
                j.ArcDistance = double.MaxValue;
                bool aiming = j.Adjusting || finishAim;
                var requests = j.Samples(step,aiming);
                j.Client.Schedule(seed, requests, path =>
                {
                    if (!current()) return;
                    j.Paths.Add(path);
                    if (j.Path == null) j.Path = path;
                    if (aiming && Miss(path,j) < j.ArcDistance)
                    {
                        j.ArcDistance = Miss(path,j);
                        j.Path = path;
                        j.F = path.Frames;
                    }
                    if (j.Paths.Count <= 9 || j.Paths.Count % 5 == 0)
                    {
                        j.Update();
                        PaintJumpOverlay();
                    }
                }, error =>
                {
                    if (!current()) return;
                    if (finishAim && error == "" && (j.Target != null || j.Range || j.Sensitive))
                    {
                        AnalyzeJump();
                        return;
                    }
                    j.Working = false;
                    j.Error = error;
                    j.Update();
                    PaintJumpOverlay();
                });
            }
            catch (Exception e)
            {
                if (current())
                {
                    j.Working = false;
                    j.Error = e.GetBaseException().Message;
                    j.Update();
                }
            }
        }
    }
}
