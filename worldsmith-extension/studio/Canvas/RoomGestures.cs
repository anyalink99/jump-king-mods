using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Viewport
    {
        sealed class EditRoom
        {
            public RoomPane Room;
            public Drawing Before;
            public Raster Brush;
            public bool[] Old;
            public int Layer;
        }

        readonly Dictionary<Document, EditRoom> edits = new Dictionary<Document, EditRoom>();
        void BeginSeams()
        {
            ClearMoveWarning();
            edits.Clear();
            if (!Continuous || Confine || Paint.Tile || Doc.Session == null)
                return;
            foreach (var pane in panes)
            {
                if (pane.Doc == Doc || pane.Candidate || !pane.Bounds.IntersectsWith(pane.Clip))
                    continue;
                // carrying a stroke into an unrelated sublayer would be a silent paint loss
                int layer = pane.Doc.Data.Layers.FindIndex(l => l.Role == D.Layer.Role && l.Name == D.Layer.Name && l.Group == D.Layer.Group);
                edits[pane.Doc] = new EditRoom
                {
                    Room = pane,
                    Old = pane.Doc.Selection,
                    Layer = layer
                };
            }
        }

        Raster Target(EditRoom e)
        {
            if (e.Brush != null)
                return e.Brush;
            var doc = e.Room.Doc;
            if (doc == Doc)
                return Paint;
            if (Unavailable(e))
                throw new InvalidOperationException("Room " + doc.Project.Screen + " has no visible, unlocked " + D.Layer.Name + " layer. The whole gesture was canceled.");
            e.Before = doc.Data;
            doc.Data = e.Before.Snapshot();
            doc.Data.Current = e.Layer;
            var r = e.Brush = new Raster
            {
                Color = Paint.Color,
                Secondary = Paint.Secondary,
                Size = Paint.Size,
                Opacity = Paint.Opacity,
                Tolerance = Paint.Tolerance,
                Soft = Paint.Soft,
                Round = Paint.Round,
                Dither = Paint.Dither,
                Perfect = Paint.Perfect,
                Tool = Paint.Tool,
                Stamp = Paint.Stamp,
                StampW = Paint.StampW,
                StampH = Paint.StampH
            };
            bool[] mask = e.Old;
            if (mask == null && oldMask != null)
                mask = new bool[D.Size];
            r.Start(doc.Data, mask, D.Layer.Role == "Collision" ? doc.Project.Step : 1);
            return r;
        }

        void ApplySeams(Point p)
        {
            if (edits.Count == 0)
                return;
            bool shape = tool == "Rectangle" || tool == "Ellipse" || tool == "Line" || tool == "Gradient" || tool == "Curve";
            foreach (var e in edits.Values)
            {
                var room = e.Room;
                if (selecting)
                {
                    var points = tool == "Lasso" ? path.Select(room.Local).ToList() : new List<Point>
                    {
                        room.Local(anchor),
                        room.Local(p)
                    };
                    var mask = Raster.Select(D, points, tool);
                    var keys = Keyboard.Modifiers;
                    bool add = keys.HasFlag(ModifierKeys.Shift), remove = keys.HasFlag(ModifierKeys.Alt);
                    if (e.Old != null && (add || remove))
                        for (int i = 0; i < mask.Length; i++)
                            mask[i] = add && remove ? e.Old[i] && mask[i] : add ? e.Old[i] || mask[i] : e.Old[i] && !mask[i];
                    if (D.Layer.Role == "Collision")
                        Align(mask, room.Doc.Project.Step);
                    room.Doc.Selection = mask.Any(x => x) ? mask : null;
                    continue;
                }

                if (oldMask != null && e.Old == null)
                    continue;
                var a = room.Local(anchor);
                var b = room.Local(p);
                var range = new Rect(shape ? a : room.Local(path[Math.Max(0, path.Count - 2)]), b);
                if (tool == "Curve")
                    range.Union(room.Local(path[path.Count / 2]));
                int margin = Math.Max(Paint.Stamp == null ? 0 : Math.Max(Paint.StampW, Paint.StampH), Paint.Size == 1 ? 0 : Paint.Size * (D.Layer.Role == "Collision" ? room.Doc.Project.Step : 1));
                range.Inflate(margin, margin);
                if (range.Right < 0 || range.Bottom < 0 || range.Left >= 480 || range.Top >= 360)
                {
                    if (shape && e.Brush != null)
                        e.Brush.Reset();
                    continue;
                }

                var r = Target(e);
                r.Size = Paint.Size;
                if (shape)
                {
                    r.Reset();
                    if (tool == "Curve")
                        r.Curve(a, room.Local(path[path.Count / 2]), b);
                    else
                        r.Shape((int)a.X, (int)a.Y, (int)b.X, (int)b.Y, Filled, eraseShape);
                }
                else
                {
                    if (tool == "Secondary")
                    {
                        r.Color = Paint.Secondary;
                        r.Tool = "Pencil";
                    }

                    r.Stroke(path.Skip(Math.Max(0, path.Count - 3)).Select(room.Local).ToList());
                }
            }
        }

        EditRoom[] GestureRooms()
        {
            var owner = new EditRoom
            {
                Room = panes.First(r => r.Doc == Doc),
                Before = previous,
                Brush = Paint,
                Old = oldMask,
                Layer = D.Current
            };
            return new[]
            {
                owner
            }.Concat(edits.Values).ToArray();
        }

        static int RoomAt(EditRoom[] rooms, int x, int y)
        {
            for (int i = 0; i < rooms.Length; i++)
            {
                var r = rooms[i].Room;
                if (x >= r.X && x < r.X + 480 && y >= r.Y && y < r.Y + 360)
                    return i;
            }

            return -1;
        }

        // flood over the displayed seams only. an empty tower mustn't turn one click into 4096 edits
        bool FloodSeams(int x, int y, bool wand)
        {
            if (edits.Count == 0 || Paint.Global || wand)
                return false;
            var rooms = GestureRooms();
            var visited = new bool[rooms.Length][];
            var queue = new Queue<int>();
            int target = Paint.Original[y * 480 + x];
            Action<int, int, int> visit = (n, u, v) =>
            {
                if (u < 0 || u >= 480 || v < 0 || v >= 360)
                {
                    u += rooms[n].Room.X;
                    v += rooms[n].Room.Y;
                    n = RoomAt(rooms, u, v);
                    if (n < 0)
                        return;
                    u -= rooms[n].Room.X;
                    v -= rooms[n].Room.Y;
                }

                int i = v * 480 + u;
                var e = rooms[n];
                if (e.Layer < 0 || oldMask != null && e.Old == null || e.Old != null && !e.Old[i])
                    return;
                if (visited[n] == null)
                    visited[n] = new bool[D.Size];
                if (visited[n][i])
                    return;
                visited[n][i] = true;
                int color = (e.Before ?? e.Room.Doc.Data).Layers[e.Layer].Cels[0][i];
                if ((color >> 24) != 0 || (target >> 24) != 0)
                    for (int bit = 0; bit < 32; bit += 8)
                        if (Math.Abs(((color >> bit) & 255) - ((target >> bit) & 255)) > Paint.Tolerance)
                            return;
                Target(e).Dot(u, v, Paint.Color);
                queue.Enqueue(n * D.Size + i);
            };
            visit(0, x, y);
            while (queue.Count > 0)
            {
                int k = queue.Dequeue(), n = k / D.Size, u = k % 480, v = k % D.Size / 480;
                visit(n, u - 1, v);
                visit(n, u + 1, v);
                visit(n, u, v - 1);
                visit(n, u, v + 1);
            }

            return true;
        }

        // collect the destination masks before touching a single source. a fine grid may
        // move into larger cells only where every pixel in that cell agrees
        sealed class MovePlan
        {
            public bool[] Mask;
            public int[] Colors;
            public int[] Warning;
            public bool Active;
            public void Reset()
            {
                if (Active)
                    Array.Clear(Mask, 0, Mask.Length);
                Active = false;
                Warning = null;
            }

            public void Mark(int x, int y, int step, bool locked)
            {
                if (Warning == null)
                    Warning = new int[480 * 360];
                for (int v = y; v < y + step; v++)
                    for (int u = x; u < x + step; u++)
                        Warning[v * 480 + u] = ((u + v) & 3) < 2 ? (locked ? unchecked((int)0xeef54258) : unchecked((int)0xeef98818)) : unchecked((int)0xeefde7ce);
            }
        }

        readonly Dictionary<Document, BitmapSource> moveWarnings = new Dictionary<Document, BitmapSource>();
        readonly Dictionary<Document, MovePlan> moveBuffers = new Dictionary<Document, MovePlan>();
        string moveNotice;
        DispatcherTimer warningTimer;
        void ClearMoveWarning()
        {
            if (warningTimer != null)
                warningTimer.Stop();
            moveWarnings.Clear();
            moveNotice = null;
        }

        void WarnMove(EditRoom[] rooms, MovePlan[] plans, string reason)
        {
            for (int n = 0; n < rooms.Length; n++)
            {
                var e = rooms[n];
                if (e.Brush != null && e.Brush.D == e.Room.Doc.Data && e.Brush.Image == e.Room.Doc.Data.Pixels)
                    e.Brush.Reset();
                e.Room.Doc.Selection = e.Old;
                if (plans[n].Warning != null)
                    moveWarnings[e.Room.Doc] = Storage.Bitmap(480, 360, plans[n].Warning);
            }

            moveNotice = reason;
            if (Status != null)
                Status(reason);
        }

        static bool Unavailable(EditRoom e)
        {
            if (e.Layer < 0) return true;
            var layer = (e.Before ?? e.Room.Doc.Data).Layers[e.Layer];
            return layer.Locked || layer.Role != "Collision" && !e.Room.Doc.IsVisible(layer);
        }

        static string LockReason(EditRoom e)
        {
            return "Room " + e.Room.Doc.Project.Screen + (e.Layer < 0 ? " has no matching layer." : " has a hidden or locked layer.") + " Move canceled.";
        }

        // at a fine-to-coarse seam, landing a full selection can take several
        // fine pixels. arrows jump straight to the next shared grid point
        static int NudgeStep(EditRoom[] rooms, int dx, int dy, int sourceStep)
        {
            int step = sourceStep;
            foreach (var src in rooms)
            {
                if (src.Old == null)
                    continue;
                var bounds = Raster.Bounds(src.Room.Doc.Data, src.Old);
                if (bounds.IsEmpty)
                    continue;
                var landing = new Rect(bounds.X + src.Room.X + dx * sourceStep, bounds.Y + src.Room.Y + dy * sourceStep, bounds.Width, bounds.Height);
                foreach (var dst in rooms)
                {
                    if (dst.Room.Doc.Project.Step <= step)
                        continue;
                    var contact = Rect.Intersect(landing, new Rect(dst.Room.X, dst.Room.Y, 480, 360));
                    if (!contact.IsEmpty && contact.Width > 0 && contact.Height > 0)
                        step = dst.Room.Doc.Project.Step;
                }
            }

            return step;
        }

        bool MoveSeams(int dx, int dy, bool nudge = false)
        {
            if (edits.Count == 0 || oldMask == null && !edits.Values.Any(e => e.Old != null))
                return false;
            ClearMoveWarning();
            var rooms = GestureRooms();
            var plans = rooms.Select(r =>
            {
                MovePlan plan;
                if (!moveBuffers.TryGetValue(r.Room.Doc, out plan))
                    moveBuffers[r.Room.Doc] = plan = new MovePlan();
                else
                    plan.Reset();
                return plan;
            }).ToArray();
            bool terrain = D.Layer.Role == "Collision";
            int step = terrain ? rooms.Where(r => r.Old != null).Max(r => r.Room.Doc.Project.Step) : 1;
            if (nudge)
            {
                if (terrain)
                    step = NudgeStep(rooms, dx, dy, step);
                dx *= step;
                dy *= step;
            }
            else
            {
                dx = dx / step * step;
                dy = dy / step * step;
            }

            string blocked = null;
            for (int srcIndex = 0; srcIndex < rooms.Length; srcIndex++)
            {
                var src = rooms[srcIndex];
                if (src.Old == null)
                    continue;
                bool locked = Unavailable(src);
                var image = locked ? null : (src.Before ?? src.Room.Doc.Data).Layers[src.Layer].Cels[0];
                for (int i = 0; i < D.Size; i++)
                {
                    if (!src.Old[i])
                        continue;
                    int u = i % 480, v = i / 480;
                    if (locked)
                    {
                        plans[srcIndex].Mark(u, v, 1, true);
                        if (blocked == null)
                            blocked = LockReason(src);
                        continue;
                    }

                    int x = u + src.Room.X + dx, y = v + src.Room.Y + dy;
                    int at = RoomAt(rooms, x, y);
                    if (at < 0)
                    {
                        plans[srcIndex].Mark(u, v, 1, true);
                        blocked = "Move extends beyond the visible connected rooms. Zoom out first.";
                        continue;
                    }

                    var dst = rooms[at];
                    var plan = plans[at];
                    if (plan.Mask == null)
                    {
                        plan.Mask = new bool[D.Size];
                        plan.Colors = new int[D.Size];
                    }

                    plan.Active = true;
                    int k = (y - dst.Room.Y) * 480 + x - dst.Room.X;
                    plan.Mask[k] = true;
                    plan.Colors[k] = image[i];
                }
            }

            for (int n = 0; n < rooms.Length; n++)
            {
                var dst = rooms[n];
                var plan = plans[n];
                var old = dst.Old;
                int grid = terrain ? dst.Room.Doc.Project.Step : 1;
                bool locked = Unavailable(dst);
                if (!locked && grid == 1 || !plan.Active && old == null)
                    continue;
                for (int y = 0; y < 360; y += grid)
                    for (int x = 0; x < 480; x += grid)
                    {
                        int start = y * 480 + x;
                        bool any = false, complete = true, sourceWhole = true;
                        for (int v = 0; v < grid; ++v)
                            for (int u = 0; u < grid; ++u)
                            {
                                int i = start + v * 480 + u;
                                if (old != null && old[i] != old[start])
                                    sourceWhole = false;
                                if (!plan.Active)
                                    continue;
                                any |= plan.Mask[i];
                                if (!plan.Mask[i] || plan.Colors[i] != plan.Colors[start])
                                    complete = false;
                            }

                        if (locked && any || !sourceWhole || any && !complete)
                        {
                            plan.Mark(x, y, grid, locked);
                            if (blocked == null)
                                blocked = locked ? LockReason(dst) : "Room " + dst.Room.Doc.Project.Screen + " needs complete " + grid + " px cells of a single color. Move canceled.";
                        }
                    }
            }

            if (blocked != null)
            {
                WarnMove(rooms, plans, blocked);
                return true;
            }

            for (int n = 0; n < rooms.Length; n++)
            {
                var e = rooms[n];
                var plan = plans[n];
                bool involved = e.Old != null || plan.Active;
                if (e.Room.Doc == Doc)
                {
                    if (Paint.D != D || Paint.Image != D.Pixels)
                    {
                        if (!involved)
                            continue;
                        Paint.Start(D, oldMask, terrain ? Doc.Project.Step : 1);
                    }
                }
                else if (e.Brush == null)
                {
                    if (!involved)
                        continue;
                    Target(e);
                }

                e.Brush.Reset();
                e.Room.Doc.Selection = plan.Active ? plan.Mask : null;
                if (!involved)
                    continue;
                int[] image = e.Brush.Image;
                for (int i = 0; i < D.Size; i++)
                {
                    if (e.Old != null && e.Old[i])
                        image[i] = terrain ? unchecked((int)0xffff00ff) : 0;
                    if (plan.Active && plan.Mask[i])
                        image[i] = terrain ? plan.Colors[i] : Drawing.Mix(image[i], plan.Colors[i], 255, "Normal");
                }
            }

            return true;
        }

        public bool Nudge(int dx, int dy)
        {
            if (Doc == null || !Doc.Map || Busy)
                return false;
            if (Placement == "Inspect" && Selected.Count > 0)
            {
                Translate(dx, dy);
                Changed();
                return true;
            }

            if (!Continuous || Confine)
                return false;
            oldMask = Doc.Selection;
            BeginSeams();
            if (edits.Count == 0 || oldMask == null && !edits.Values.Any(e => e.Old != null))
            {
                edits.Clear();
                return false;
            }

            try
            {
                previous = D;
                Doc.Data = D.Snapshot();
                MoveSeams(dx, dy, true);
                if (moveNotice != null)
                {
                    if (warningTimer == null)
                    {
                        warningTimer = new DispatcherTimer
                        {
                            Interval = TimeSpan.FromSeconds(1.25)
                        };
                        warningTimer.Tick += (sender, args) =>
                        {
                            ClearMoveWarning();
                            InvalidateVisual();
                        };
                    }

                    warningTimer.Start();
                }

                Finish();
                if (moveNotice != null && Status != null)
                    Status(moveNotice);
                return true;
            }
            catch
            {
                Cancel();
                throw;
            }
        }
    }
}
