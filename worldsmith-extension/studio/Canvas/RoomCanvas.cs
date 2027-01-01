using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using MegaMappingExpansion;

namespace WorldsmithExtension.Studio
{
    internal sealed class RoomPane
    {
        public Document Doc;
        public int X, Y;
        public double Z;
        public Rect Bounds, Clip;
        public bool Candidate;
        public Point Pixel(Point p, int step)
        {
            return new Point(Math.Floor((p.X - Bounds.X) / Z / step) * step, Math.Floor((p.Y - Bounds.Y) / Z / step) * step);
        }

        public Point Local(Point p)
        {
            return new Point(p.X - X, p.Y - Y);
        }

        public Rect Canvas(Rect r)
        {
            return new Rect(Bounds.X + r.X * Z, Bounds.Y + r.Y * Z, r.Width * Z, r.Height * Z);
        }
    }

    internal sealed partial class Viewport
    {
        public Viewport Monitor;
        public bool PreviewCamera;
        int previousActorX, previousActorRoom;
        public Func<int, Document> Neighbor;
        public Func<string, Document> Asset;
        public Action<int> FocusRoom;
        public Action<int, int> MovePlayer;
        public int CursorX, CursorY, PlayerRoom, PlayerX, PlayerY;
        internal int FootRoom, FootX, FootY;
        public int[] LiveCollision;
        public string LayoutMode = "Single", CollisionMode = "Off";
        public double CollisionOpacity = .70;
        public int CompareRoom;
        public bool Confine, Reveal, SyncViews = true;
        public string Diagnostics { get; private set; }

        readonly PreviewClock timeline = new PreviewClock();
        readonly PreviewTextures textures = new PreviewTextures();
        readonly Dictionary<Document, RoomCache> frames = new Dictionary<Document, RoomCache>();
        readonly List<RoomPane> panes = new List<RoomPane>();
        RoomPane independent;
        double splitZoom, splitX, splitY;
        readonly List<Tuple<int, string, int>> edges = new List<Tuple<int, string, int>>();
        readonly HashSet<Tuple<int, string, int>> alternatives = new HashSet<Tuple<int, string, int>>();
        readonly List<string> linkNotes = new List<string>();
        string transitionXml, settingsXml;
        int pin;
        void UpdateLinks()
        {
            string transitions, settings;
            D.Texts.TryGetValue(MappingFiles.Transitions, out transitions);
            D.Texts.TryGetValue(MapProject.Scene, out settings);
            if (transitions == transitionXml && settings == settingsXml && pin == CompareRoom)
                return;
            transitionXml = transitions;
            settingsXml = settings;
            pin = CompareRoom;
            edges.Clear();
            alternatives.Clear();
            linkNotes.Clear();
            var map = Doc.Project;
            var staticLinks = new List<XElement>();
            if (settings != null)
                staticLinks.AddRange(MapProject.Parse(settings).Root.Elements("MapLayout").Elements("SideLink"));
            if (transitions != null)
                staticLinks.AddRange(MapProject.Parse(transitions).Root.Elements("SideLink"));
            foreach (var e in staticLinks)
            {
                int n = (int)e.Attribute("screen"), target = (int)e.Attribute("target");
                string side = (string)e.Attribute("side");
                if (n > 0 && n <= map.Count && target > 0 && target <= map.Count && target != n && (side == "left" || side == "right"))
                    edges.Add(Tuple.Create(n, side, target));
            }

            if (edges.Count == 0 && map.Provider && !Doc.LocalDirty)
                edges.AddRange(map.Layout.Links);
            if (transitions == null)
                return;
            try
            {
                var plan = TransitionPlan.FromText(transitions, map.Count);
                var groups = new Dictionary<Tuple<int, string>, HashSet<int>>();
                Action<TransitionLink, int> add = (exit, dest) =>
                {
                    var key = Tuple.Create(exit.Screen + 1, TransitionPlan.Side(exit.Side));
                    if (!groups.ContainsKey(key))
                        groups[key] = new HashSet<int>();
                    groups[key].Add(dest);
                };
                foreach (var pool in plan.Pools)
                {
                    if (pool.Schemes != null)
                        foreach (var scheme in pool.Schemes)
                            foreach (var leg in scheme.Links)
                                add(leg, leg.Target);
                    else
                        foreach (var exit in plan.Exits.Where(x => x.Pool == pool.Id))
                            foreach (int candidate in pool.Screens)
                                add(exit, candidate);
                }

                foreach (var group in groups)
                {
                    int source = group.Key.Item1;
                    string side = group.Key.Item2;
                    linkNotes.Add("Room " + source + " · " + side + " candidates " + string.Join(", ", group.Value.OrderBy(id => id)));
                    if (side != "left" && side != "right" || edges.Any(e => e.Item1 == source && e.Item2 == side))
                        continue;
                    int destination = group.Value.Contains(pin) ? pin : group.Value.OrderBy(id => id).First();
                    var link = Tuple.Create(source, side, destination);
                    alternatives.Add(link);
                    edges.Add(link);
                }
            }
            catch (Exception ex)
            {
                linkNotes.Add(ex.Message);
            }
        }

        public double Clock
        {
            get
            {
                return timeline.Now;
            }

            set
            {
                timeline.Now = Math.Max(0, value);
                if (Doc != null && Doc.Map)
                    InvalidateVisual();
            }
        }

        public void Enter(int number)
        {
            PlayerRoom = number;
            timeline.Enter(number);
            InvalidateVisual();
        }

        public void Trigger(string id)
        {
            timeline.Trigger(id);
            if (Doc != null && Doc.Map)
            {
                foreach (var source in D.Texts.Values.Where(x => x.Contains("<Rule")))
                {
                    var root = MapProject.Parse(source).Root;
                    foreach (var rule in root.Descendants("Rule").Where(x => (string)x.Attribute("event") == id && x.Attribute("when") == null))
                        foreach (var action in rule.Elements("Action").Where(x => (string)x.Attribute("op") == "restart" || (string)x.Attribute("op") == "effect"))
                        {
                            string target = (string)action.Attribute("target");
                            if (!string.IsNullOrEmpty(target))
                                timeline.Trigger(target);
                        }
                }
            }

            InvalidateVisual();
        }

        public void ResetClock()
        {
            timeline.Clear();
            if (PlayerRoom > 0)
                timeline.Enter(PlayerRoom);
            InvalidateVisual();
        }

        bool Split
        {
            get
            {
                return Doc != null && Doc.Map && (LayoutMode == "Compare" || LayoutMode == "Vertical") && CompareRoom > 0 && CompareRoom != Doc.Project.Screen;
            }
        }

        bool Continuous
        {
            get
            {
                return Doc.Map && (LayoutMode == "Tower" || LayoutMode == "World");
            }
        }

        double PaneWidth
        {
            get
            {
                return Split && LayoutMode == "Compare" ? Math.Max(1, ActualWidth / 2) : ActualWidth;
            }
        }

        double PaneHeight
        {
            get
            {
                return Split && LayoutMode == "Vertical" ? Math.Max(1, ActualHeight / 2) : ActualHeight;
            }
        }

        public void Seam(int number)
        {
            if (Doc == null || !Doc.Map || number < 1 || number > Doc.Project.Count)
                return;
            int delta = number - Doc.Project.Screen;
            UpdateLinks();
            var edge = edges.FirstOrDefault(e => e.Item1 == Doc.Project.Screen && e.Item3 == number);
            if (edge != null && (Math.Abs(delta) != 1 || LayoutMode == "World"))
                LayoutMode = "World";
            else if (Math.Abs(delta) == 1)
            {
                LayoutMode = "Tower";
                edge = null;
            }
            else
                return;
            if (Doc.Session != null)
                Doc.Session.LayoutMode = LayoutMode;
            Fit();
            if (edge == null)
                Doc.PanY = delta * D.H * Z / 2;
            else
                Doc.PanX = (edge.Item2 == "left" ? 1 : -1) * D.W * Z / 2;
            InvalidateVisual();
        }

        // unrelated links can point back to the same room, never paint across them
        IEnumerable<RoomPane> LayoutPanes()
        {
            var map = Doc.Project;
            var clip = new Rect(0, 0, PaneWidth, PaneHeight);
            var focus = new RoomPane
            {
                Doc = Doc,
                Bounds = new Rect(Left, Top, D.W * Z, D.H * Z),
                Z = Z,
                Clip = clip
            };
            yield return focus;
            if (Neighbor == null)
                yield break;
            if (Split)
            {
                if (CompareRoom < 1 || CompareRoom > map.Count)
                    yield break;
                var compare = Neighbor(CompareRoom);
                if (compare == null)
                    yield break;
                double z = SyncViews || splitZoom == 0 ? Z : splitZoom;
                double dx = SyncViews || splitZoom == 0 ? Doc.PanX : splitX, dy = SyncViews || splitZoom == 0 ? Doc.PanY : splitY;
                clip.Offset(ActualWidth - PaneWidth, ActualHeight - PaneHeight);
                yield return new RoomPane
                {
                    Doc = compare,
                    Z = z,
                    Clip = clip,
                    Bounds = new Rect(Math.Floor(clip.Left + (clip.Width - 480 * z) * .5 + dx), Math.Floor(clip.Top + (clip.Height - 360 * z) * .5 + dy), 480 * z, 360 * z)
                };
                yield break;
            }

            if (!Continuous)
                yield break;
            if (LayoutMode == "World")
                UpdateLinks();
            int from = Math.Max(1 - map.Screen, (int)Math.Floor((Top - ActualHeight) / (D.H * Z)) + 1);
            int to = Math.Min(map.Count - map.Screen, (int)Math.Ceiling(Top / (D.H * Z)));
            var locations = new List<Tuple<int, int, int, bool>>();
            for (int n = from; n <= to; ++n)
            {
                if (n != 0 && Left < ActualWidth && Left + D.W * Z > 0)
                    locations.Add(Tuple.Create(map.Screen + n, 0, -n, false));
                if (LayoutMode != "World")
                    continue;
                foreach (var e in edges.Where(e => e.Item1 == map.Screen + n))
                {
                    int dx = e.Item2 == "left" ? -1 : 1;
                    bool reciprocal = !alternatives.Contains(e) && edges.Any(back => back.Item1 == e.Item3 && back.Item2 != e.Item2 && back.Item3 == e.Item1 && !alternatives.Contains(back));
                    locations.Add(Tuple.Create(e.Item3, dx, -n, !reciprocal));
                }
            }

            var shown = new HashSet<int>
            {
                map.Screen
            };
            foreach (var cell in locations.OrderBy(t => Math.Abs(Top + (0.5 + t.Item3) * 360 * Z - ActualHeight / 2) + Math.Abs(Left + (0.5 + t.Item2) * 480 * Z - ActualWidth / 2)))
            {
                if (shown.Count >= 24)
                    break;
                var bounds = new Rect(Left + cell.Item2 * 480 * Z, Top + cell.Item3 * 360 * Z, 480 * Z, 360 * Z);
                if (!bounds.IntersectsWith(clip))
                    continue;
                var doc = Neighbor(cell.Item1);
                if (doc == null)
                    continue;
                yield return new RoomPane
                {
                    Doc = doc,
                    X = cell.Item2 * 480,
                    Y = cell.Item3 * 360,
                    Z = Z,
                    Bounds = bounds,
                    Clip = clip,
                    Candidate = !shown.Add(cell.Item1) || cell.Item4
                };
            }
        }

        RoomPane At(Point pos)
        {
            return panes.FirstOrDefault(r => r.Clip.Contains(pos) && r.Bounds.Contains(pos));
        }

        void FocusNeighbor(RoomPane r)
        {
            if (FocusRoom == null)
                return;
            double zoom = r.Z, x = r.Bounds.X, y = r.Bounds.Y;
            var old = Doc;
            bool split = Split;
            FocusRoom(r.Doc.Project.Screen);
            if (Doc != r.Doc)
                return;
            if (split)
            {
                CompareRoom = old.Project.Screen;
                if (Doc.Session != null)
                    Doc.Session.Compare = CompareRoom;
                splitZoom = old.Zoom;
                splitX = old.PanX;
                splitY = old.PanY;
                x -= r.Clip.X;
                y -= r.Clip.Y;
            }

            Doc.AutoFit = false;
            Doc.Zoom = zoom;
            Doc.PanX = x - (PaneWidth - D.W * zoom) / 2;
            Doc.PanY = y - (PaneHeight - D.H * zoom) / 2;
            ArrangePanes();
            InvalidateVisual();
        }

        void SplitZoom(RoomPane r, Point p, double zoom)
        {
            splitZoom = Math.Max(.0625, Math.Min(128, zoom));
            splitX = p.X - (p.X - r.Bounds.X) * splitZoom / r.Z - r.Clip.X - (r.Clip.Width - D.W * splitZoom) / 2;
            splitY = p.Y - (p.Y - r.Bounds.Y) * splitZoom / r.Z - r.Clip.Y - (r.Clip.Height - D.H * splitZoom) / 2;
            InvalidateVisual();
        }

        void ArrangePanes()
        {
            var prior = panes.Select(r => r.Doc).ToArray();
            panes.Clear();
            panes.AddRange(LayoutPanes());
            if (!prior.SequenceEqual(panes.Select(r => r.Doc)))
                foreach (var frame in frames.Values)
                    frame.Ink = null;
            foreach (var key in frames.Keys.Where(d => !panes.Any(r => r.Doc == d)).ToArray())
                frames.Remove(key);
            timeline.See(panes.Where(r => r.Bounds.IntersectsWith(r.Clip)).Select(r => r.Doc.Project.Screen));
        }

        sealed class RoomCache
        {
            public ScenePreview Scene;
            readonly Dictionary<string, PreviewRegions> passes = new Dictionary<string, PreviewRegions>();
            public void DrawPass(DrawingContext g, Document owner, string role)
            {
                var planes = owner.Data.Layers.Where(l => l.Role == role && owner.IsVisible(l)).ToList();
                if (planes.Count == 0)
                    return;
                PreviewRegions image;
                if (!passes.TryGetValue(role, out image))
                    passes[role] = image = new PreviewRegions();
                image.Update(owner.Data, planes);
                g.DrawImage(image.Bitmap, roomRect);
            }

            public void Invalidate(string role)
            {
                PreviewRegions image;
                if (passes.TryGetValue(role, out image))
                    image.Refresh = true;
            }

            public string Mode, Shapes;
            public int[] Pixels;
            public BitmapSource Ink;
            public PreviewRegions Overlay;
            public Geometry Contact;
            public bool Uncertain, Lower;
            readonly int[] seam = new int[480 * 16];
            public void RememberEdges(int[] cells)
            {
                Array.Copy(cells, 0, seam, 0, 480 * 8);
                Array.Copy(cells, cells.Length - 480 * 8, seam, 480 * 8, 480 * 8);
            }

            public bool ChangedEdge(int[] cells, bool first)
            {
                if (Pixels == null || cells == null)
                    return true;
                int start = first ? 0 : cells.Length - 480 * 8;
                int offset = first ? 0 : 480 * 8;
                for (int i = 0; i < 480 * 8; i++)
                    if (cells[start + i] != seam[offset + i])
                        return true;
                return false;
            }
        }

        void ClearCache()
        {
            ClearMoveWarning();
            frames.Clear();
            textures.Clear();
            panes.Clear();
            Selected.Clear();
            timeline.Clear();
            settingsXml = transitionXml = null;
            edges.Clear();
            splitZoom = 0;
            PlayerRoom = previousActorRoom = 0;
            hidePlayer = false;
        }

        void DirtyPlanes()
        {
            if (previous == null && (warningTimer == null || !warningTimer.IsEnabled))
                ClearMoveWarning();
            if (previous == null)
                moveBuffers.Clear();
            // an untouched slope can turn when the supporting room gets undone
            var redraw = new HashSet<int>();
            foreach (var pair in frames)
            {
                var d = pair.Key;
                var frame = pair.Value;
                if (frame.Scene != null)
                    frame.Scene.ClearTransient();
                if (d == Doc || edits.ContainsKey(d))
                    frame.Invalidate(d.Data.Layer.Role);
                var terrain = d.Data.Layers.FirstOrDefault(l => l.Role == "Collision");
                if (terrain == null)
                    continue;
                int[] cells = terrain.Cels[0];
                if (frame.Pixels == cells && !((d == Doc || edits.ContainsKey(d)) && d.Data.Layer.Role == "Collision"))
                    continue;
                int number = d.Project.Screen;
                redraw.Add(number);
                if (frame.ChangedEdge(cells, true))
                    redraw.Add(number + 1);
                if (frame.ChangedEdge(cells, false))
                    redraw.Add(number - 1);
            }

            foreach (var pair in frames)
                if (redraw.Contains(pair.Key.Project.Screen))
                    pair.Value.Ink = null;
        }

        int[] TerrainOf(RoomPane room)
        {
            var l = room.Doc.Data.Layers.FirstOrDefault(p => p.Role == "Collision");
            return l == null ? null : l.Cels[0];
        }

        bool Adjacent(RoomPane src, int x, int y)
        {
            if (x < 0 || x >= 480)
                return true;
            int number = src.Doc.Project.Screen + (y < 0 ? 1 : -1);
            if (number < 1 || number > src.Doc.Project.Count)
                return false;
            var located = panes.FirstOrDefault(r => r.Doc.Project.Screen == number);
            var d = located != null ? located.Doc : Neighbor == null ? null : Neighbor(number);
            if (d == null)
                return false;
            var layer = d.Data.Layers.FirstOrDefault(l => l.Role == "Collision");
            if (layer == null)
                return false;
            return TerrainInk.SlopeNeighbor(layer.Cels[0][(y + 360) % 360 * 480 + x]);
        }

        static readonly Rect roomRect = new Rect(0, 0, 480, 360);
        void DrawRoom(DrawingContext g, RoomPane room, List<string> notes)
        {
            var doc = room.Doc;
            RoomCache cache;
            if (!frames.TryGetValue(doc, out cache))
                frames[doc] = cache = new RoomCache();
            if (cache.Scene == null || !cache.Scene.Matches(doc.Data))
            {
                cache.Scene = PreviewFor(doc, cache.Scene);
                if (doc == Doc)
                    RelinkSelection(cache.Scene);
            }

            var scene = cache.Scene;
            var controller = Monitor ?? this;
            bool actor = (controller.PlayerRoom == 0 ? controller.Doc.Project.Screen : controller.PlayerRoom) == doc.Project.Screen;
            var player = actor ? controller.Player : Rect.Empty;
            var clock = controller.timeline;
            if (controller == this && actor && !player.IsEmpty)
            {
                if (previousActorRoom == doc.Project.Screen && previousActorX != PlayerX)
                    timeline.FacingLeft = PlayerX < previousActorX;
                previousActorRoom = doc.Project.Screen;
                previousActorX = PlayerX;
            }

            bool linked = LiveLink.Connected && LiveLink.Matches(doc) && LiveLink.Screen == controller.PlayerRoom;
            if (linked && LiveLink.PoseFresh)
                clock.FacingLeft = LiveLink.FacingLeft;
            scene.SeamBody = Rect.Empty;
            if (!actor && controller.PlayerRoom > 0 && Math.Abs(controller.PlayerRoom - doc.Project.Screen) == 1 && !controller.Player.IsEmpty)
            {
                var spill = controller.Player;
                spill.Offset(0, (doc.Project.Screen - controller.PlayerRoom) * 360);
                if (spill.Bottom >= -128 && spill.Y <= 488)
                    scene.SeamBody = spill;
            }

            if (actor || !scene.SeamBody.IsEmpty)
                GuideSilhouette.Select(linked, clock.FacingLeft);
            scene.DrawPlayer = controller.Jump == null && (linked ? controller.ShowLive : controller.ShowGuide);
            scene.SpawnBody = controller.ShowSpawn ? GuideSilhouette.Spawn(doc) : Rect.Empty;
            var camera = new Vector((room.Clip.X + room.Clip.Width * .5 - room.Bounds.X) / room.Z - 240, (room.Clip.Y + room.Clip.Height * .5 - room.Bounds.Y) / room.Z - 180);
            string style = Reveal ? (CollisionMode == "Off" ? "Overlay" : "Off") : CollisionMode;
            var focus = Placement == "Inspect" ? FocusedKeys : null;
            if (focus != null)
            {
                if (room.Doc != Doc || room.Candidate)
                    focus = dimRoom;
                if (!Reveal)
                    style = "Off";
            }

            bool display = style == "Overlay" || style == "Off" || style == "Contact";
            var cells = TerrainOf(room);
            g.DrawRectangle(display && focus == null ? (Brush)checks : Ui.Brush("#151920"), null, room.Bounds);
            g.PushTransform(new MatrixTransform(room.Z, 0, 0, room.Z, room.Bounds.Left, room.Bounds.Top));
            g.PushClip(new RectangleGeometry(roomRect));
            try
            {
                if (display || cells == null)
                {
                    Action<DrawingContext, string> art = (context, role) =>
                    {
                        if (focus != null)
                            context.PushOpacity(.23);
                        try
                        {
                            cache.DrawPass(context, doc, role);
                        }
                        finally
                        {
                            if (focus != null)
                                context.Pop();
                        }
                    };
                    if (ShowObjects || focus != null)
                        scene.Draw(g, art, textures, Asset, clock, player, Markers || Placement == "Inspect", camera, style == "Off" && (Monitor != null || PreviewCamera && !Busy && Placement != "Inspect"), focus);
                    else
                        foreach (string role in MapProject.Roles)
                            art(g, role);
                    art(g, "Reference");
                }

                if (style != "Off" && cells != null)
                {
                    string shapes;
                    doc.Data.Texts.TryGetValue(MapProject.Slopes, out shapes);
                    if (cache.Ink == null || cache.Pixels != cells || cache.Mode != style || cache.Shapes != shapes)
                    {
                        if (cache.Overlay == null)
                            cache.Overlay = new PreviewRegions();
                        cache.Overlay.Replace(TerrainInk.Build(cells, doc.Project.Step, style, shapes, (x, y) => Adjacent(room, x, y)));
                        cache.Ink = cache.Overlay.Bitmap;
                        cache.Contact = style == "Contact" ? TerrainInk.Contacts(cells, doc.Project.Step, shapes, (x, y) => Adjacent(room, x, y), out cache.Uncertain, out cache.Lower) : null;
                        cache.Pixels = cells;
                        cache.RememberEdges(cells);
                        cache.Mode = style;
                        cache.Shapes = shapes;
                    }

                    if (display)
                        g.DrawRectangle(Ui.Brush("#50091119"), null, roomRect);
                    g.PushOpacity(display ? Math.Max(.05, Math.Min(1, CollisionOpacity)) : 1);
                    if (cache.Contact != null)
                    {
                        g.PushOpacity(.38);
                        g.DrawImage(cache.Ink, roomRect);
                        g.Pop();
                        g.DrawGeometry(null, new Pen(Ui.Brush("#091220"), 3 / room.Z), cache.Contact);
                        g.DrawGeometry(null, new Pen(Ui.Brush("#FAFFFC"), 1.2 / room.Z), cache.Contact);
                        if (cache.Uncertain)
                            notes.Add(doc.Project.Screen + " / Unresolved materials or slopes. Check contacts in game.");
                        if (cache.Lower)
                            notes.Add(doc.Project.Screen + " / Native lower slopes share a diagonal but have different normals.");
                    }
                    else
                        g.DrawImage(cache.Ink, roomRect);
                    g.Pop();
                }

                if (doc.Session != null && doc.Session.Switches.Enabled && cells != null)
                    doc.Session.Switches.Draw(g, doc, cells);
                if (actor && LiveCollision != null && LiveCollision.Length == 480 * 360 && (focus == null || Reveal))
                {
                    if (livePixels != LiveCollision)
                    {
                        livePixels = LiveCollision;
                        liveBitmap = Storage.Bitmap(480, 360, TerrainInk.Build(livePixels, 1, "Only", null, null));
                    }

                    g.PushOpacity(.55);
                    g.DrawImage(liveBitmap, roomRect);
                    g.Pop();
                }

                if ((!ShowObjects || !display) && focus == null)
                {
                    if (!scene.SpawnBody.IsEmpty)
                        GuideSilhouette.Pose(g, new Point(scene.SpawnBody.X + 9, scene.SpawnBody.Bottom), Ui.Brush("#A8FFD570"), false, 0);
                    var visible = actor ? player : scene.SeamBody;
                    if (!visible.IsEmpty)
                        GuideSilhouette.Draw(g, visible, Ui.Brush("#BB84F1CF"), Ui.Brush("#84F1CF"), clock.FacingLeft);
                }

                if (controller != this) controller.DrawJump(g, room);
                if (controller == this && !room.Candidate && LiveLink.Matches(doc) && LiveLink.ConflictRoom == doc.Project.Screen)
                {
                    var cell = new Rect(LiveLink.ConflictX, LiveLink.ConflictY, LiveLink.ConflictSize, LiveLink.ConflictSize);
                    g.DrawRectangle(Ui.Brush("#A8FF4747"), new Pen(Brushes.White, 1.0 / room.Z), cell);
                    cell.Inflate(4 / room.Z, 4 / room.Z);
                    g.DrawRectangle(null, new Pen(Ui.Brush("#FF5C56"), 2.0 / room.Z), cell);
                }
            }
            finally
            {
                g.Pop();
                g.Pop();
            }

            foreach (var s in scene.Notes)
                notes.Add(doc.Project.Screen + " · " + s);
        }

        int[] livePixels;
        BitmapSource liveBitmap;
        void RenderWorld(DrawingContext g)
        {
            var notes = new List<string>();
            try
            {
                ArrangePanes();
            }
            catch (Exception ex)
            {
                notes.Add(ex.Message);
            }

            if (LayoutMode == "World")
                notes.AddRange(linkNotes);
            foreach (var r in panes)
            {
                if (!r.Clip.IntersectsWith(r.Bounds))
                    continue;
                g.PushClip(new RectangleGeometry(r.Clip));
                try
                {
                    DrawRoom(g, r, notes);
                    if (PixelGrid && r.Z >= 10)
                        Lines(g, r, 1, "#30000000");
                    if (Grid)
                        Lines(g, r, D.Layer.Role == "Collision" ? r.Doc.Project.Step : D.Grid, "#396DA6E4");
                    BitmapSource warning;
                    if (!r.Candidate && moveWarnings.TryGetValue(r.Doc, out warning))
                        g.DrawImage(warning, r.Bounds);
                    if (r.Doc.Selection != null)
                        Selection(g, r);
                    if (r.Doc == Doc && Placement == "Inspect" && !r.Candidate)
                        DrawHandles(g, r);
                    if (r.Candidate || r.Doc == Doc && (Continuous || Split))
                        g.DrawRectangle(null, new Pen(Ui.Brush(r.Candidate ? "#EDAF52" : "#8D7FD8D4"), 1) { DashStyle = r.Candidate ? DashStyles.Dash : DashStyles.Solid }, r.Bounds);
                }
                catch (Exception ex)
                {
                    notes.Add(r.Doc.Project.Screen + " · " + ex.Message);
                }
                finally
                {
                    g.Pop();
                }
            }

            if (Split)
            {
                if (LayoutMode == "Vertical")
                    g.DrawLine(PenOf("#78838B"), new Point(0, PaneHeight), new Point(ActualWidth, PaneHeight));
                else
                    g.DrawLine(PenOf("#78838B"), new Point(PaneWidth, 0), new Point(PaneWidth, ActualHeight));
            }

            Diagnostics = string.Join(Environment.NewLine, notes.Distinct());
        }
    }
}
