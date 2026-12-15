using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace WorldsmithExtension.Studio
{
    internal sealed class CanvasObject
    {
        public string Id, Kind, Source, Part;
        public XElement Element;
        public Rect Bounds = Rect.Empty;
        internal string PoseSource;
        internal XElement Pose;
        internal CanvasObject Selector;
        private string address;
        internal string Key
        {
            get
            {
                // a scene rebuild creates new items whenever its XML changes
                return address ?? (address = Source + "#" + string.Join(".", Address(Element)));
            }
        }

        public override string ToString()
        {
            return Kind + "   " + Id;
        }

        internal static int[] Address(XElement node)
        {
            return node.AncestorsAndSelf().Where(e => e.Parent != null).Select(e => e.ElementsBeforeSelf().Count()).Reverse().ToArray();
        }

        internal static void Change(Drawing doc, string path, XElement source, Action<XElement> update)
        {
            var xml = MapProject.Parse(doc.Texts[path]);
            XElement e = xml.Root;
            foreach (int i in Address(source))
                e = e.Elements().ElementAt(i);
            if (e.Name != source.Name || (string)e.Attribute("id") != (string)source.Attribute("id"))
                throw new InvalidOperationException("The selected object changed. Select it again.");
            update(e);
            doc.Texts[path] = xml.ToString(SaveOptions.DisableFormatting);
        }

        internal bool CanRemove
        {
            get
            {
                if (Element == null || Element.Parent == null) return false;
                if (Element.Name == "settings" && Element.Parent.Name == "MerchantSettings") return false;
                return Element.Name != "RavenPosition" || Element.Parent.Elements("RavenPosition").Skip(1).Any();
            }
        }

        public void Replace(Drawing doc, XElement next)
        {
            if (next == null && !CanRemove)
                throw new InvalidOperationException("The source document needs this record.");
            if (next != null && Selector != null && (Element.Name == "PropData" || Element.Name == "Layer"))
            {
                bool prop = Element.Name == "PropData";
                string key = prop ? "type" : "texture";
                Func<XElement, string> location = node =>
                {
                    if (!prop)
                        return (string)node.Element("position") ?? "0";
                    var position = node.Element("Position");
                    if (position == null || position.Element("X") == null || position.Element("Y") == null)
                        throw new InvalidDataException("A linked prop requires X and Y coordinates.");
                    return (int)position.Element("X") + "," + (int)position.Element("Y");
                };
                bool moved = location(next) != location(Element);
                bool renamed = (string)next.Element(key) != (string)Element.Element(key);
                if (renamed || moved && Selector.Element.Attribute("position") != null)
                {
                    if (Selector.Element.Name == "Component" || (bool? )Selector.Element.Attribute("all") == true || Selector.Element.Ancestors("Screens").Any())
                        throw new InvalidOperationException("Split the shared controller before changing its selector.");
                    Change(doc, Selector.Source, Selector.Element, control =>
                    {
                        if (renamed)
                            control.SetAttributeValue(key, (string)next.Element(key));
                        if (moved && control.Attribute("position") != null)
                            control.SetAttributeValue("position", location(next));
                    });
                }
            }

            Change(doc, Source, Element, e =>
            {
                if (next == null)
                    e.Remove();
                else
                    e.ReplaceWith(new XElement(next));
            });
        }

        internal void Move(Drawing doc, int dx, int dy, HashSet<XElement> moved)
        {
            XElement pose = Pose ?? Element;
            if (!moved.Add(pose))
                return;
            Change(doc, PoseSource ?? Source, pose, e =>
            {
                if (e.Name=="Instance")
                {
                    var set=new SceneHandles(new SceneIndex(doc,1),this);
                    if (set.Points.Count!=0)
                    {
                        var origin=set.Points.Last();
                        SceneSchema.Write(e,set.Anchor,(origin.X+dx).ToString(CultureInfo.InvariantCulture)+","+(origin.Y+dy).ToString(CultureInfo.InvariantCulture));
                        return;
                    }
                    throw new IOException("Choose a spatial anchor before moving this instance.");
                }
                if (e.Name == "Platform")
                {
                    ObjectPath.Translate(e, dx, dy);
                    return;
                }

                if (e.Name == "WorldItemState")
                {
                    e.SetElementValue("_x", (int)e.Element("_x") + dx);
                    e.SetElementValue("_y", (int)e.Element("_y") + dy);
                    return;
                }

                if (e.Name == "RattmanSettings")
                {
                    foreach (var point in e.Elements().Where(p => p.Name == "hitbox" || p.Name == "text_anchor"))
                    {
                        point.SetElementValue("X", (int)point.Element("X") + dx);
                        point.SetElementValue("Y", (int)point.Element("Y") + dy);
                    }
                    return;
                }

                var position = e.Element("Position") ?? (e.Name == "OldManSettings" || e.Name == "settings" || e.Name == "RavenPosition" ? e.Element("position") : null);
                if (position != null)
                {
                    position.SetElementValue("X", (int)position.Element("X") + dx);
                    position.SetElementValue("Y", (int)position.Element("Y") + dy);
                    return;
                }

                if (e.Name == "Layer" && e.Element("texture") != null)
                {
                    int d = (string)e.Element("direction") == "Vertical" ? dx : dy;
                    e.SetElementValue("position", ((int? )e.Element("position") ?? 0) + d);
                    return;
                }

                e = e.Element("Reveal") ?? e;
                foreach (string key in new[]
                {
                    "rect",
                    "position",
                    "origin",
                    "offset"
                }

                )
                {
                    var field = e.Attribute(key) ?? e.Elements().Where(x => (string)x.Attribute("name") == key).Attributes("value").FirstOrDefault();
                    if (field == null)
                        continue;
                    var parts = field.Value.Split(',');
                    if (parts.Length == 1 && e.Name == "ScrollingImage")
                    {
                        field.Value = ((int)field + dy).ToString(CultureInfo.InvariantCulture);
                        return;
                    }

                    if (parts.Length < 2)
                        continue;
                    for (int i = 0; i < 2; ++i)
                        parts[i] = (double.Parse(parts[i], CultureInfo.InvariantCulture) + (i == 0 ? dx : dy)).ToString(CultureInfo.InvariantCulture);
                    field.Value = string.Join(",", parts);
                    return;
                }

                throw new InvalidOperationException("This placement has no editable position. Edit its controller or transform.");
            });
            if (Selector != null && Selector.Element.Attribute("position") != null)
            {
                if (Element.Name == "Layer")
                {
                    int d = (string)Element.Element("direction") == "Vertical" ? dx : dy;
                    Change(doc, Selector.Source, Selector.Element, node => node.SetAttributeValue("position", (int)node.Attribute("position") + d));
                }
                else
                    Selector.Move(doc, dx, dy, moved);
            }
        }
    }

    internal sealed partial class Viewport
    {
        public readonly List<CanvasObject> Selected = new List<CanvasObject>();
        private sealed class ObjectScope
        {
            public readonly string[] Order;
            public readonly HashSet<string> Keys;
            public ObjectScope(IEnumerable<CanvasObject> selected)
            {
                Order = selected.Select(o => o.Key).Distinct().ToArray();
                Keys = new HashSet<string>(Order);
            }
        }

        private readonly Stack<ObjectScope> objectFocus = new Stack<ObjectScope>();
        private static readonly ISet<string> dimRoom = new HashSet<string>();
        internal bool InObjectFocus
        {
            get
            {
                return objectFocus.Count != 0;
            }
        }

        private ISet<string> FocusedKeys
        {
            get
            {
                return InObjectFocus ? objectFocus.Peek().Keys : null;
            }
        }

        internal void ClearObjectFocus()
        {
            objectFocus.Clear();
        }

        internal bool HandleObjectFocus(Key key)
        {
            if (Busy || Doc == null || !Doc.Map || Placement != "Inspect")
                return false;
            if (key == Key.Enter && Selected.Count > 0)
            {
                if (InObjectFocus && Selected.Count == FocusedKeys.Count && Selected.All(o => FocusedKeys.Contains(o.Key)))
                    return true;
                objectFocus.Push(new ObjectScope(Selected));
            }
            else if (key == Key.Escape && InObjectFocus)
            {
                var previous = objectFocus.Pop().Order;
                var items = Objects.ToDictionary(o => o.Key);
                Selected.Clear();
                foreach (string k in previous)
                {
                    CanvasObject item;
                    if (items.TryGetValue(k, out item))
                        Selected.Add(item);
                }
            }
            else
                return false;
            InvalidateVisual();
            if (SelectObjects != null)
                SelectObjects(Selected.ToArray());
            return true;
        }

        internal IEnumerable<CanvasObject> Inspectable
        {
            get
            {
                var items = Objects;
                var keys = FocusedKeys;
                return keys == null ? items : items.Where(o => keys.Contains(o.Key));
            }
        }

        public Action<IList<CanvasObject>> SelectObjects;
        internal ScenePreview CurrentScene
        {
            get
            {
                if (Doc == null || !Doc.Map)
                    return null;
                RoomCache frame;
                if (!frames.TryGetValue(Doc, out frame))
                    frames[Doc] = frame = new RoomCache();
                if (frame.Scene == null || !frame.Scene.Matches(D))
                {
                    frame.Scene = PreviewFor(Doc, frame.Scene);
                    RelinkSelection(frame.Scene);
                }

                return frame.Scene;
            }
        }

        static ScenePreview PreviewFor(Document document, ScenePreview previous)
        {
            var scene = new ScenePreview(document, previous);
            var display = document.Display;
            if (display != null)
                scene.LayerVisible = display.Filter(document.Project.Screen);
            return scene;
        }

        public IList<CanvasObject> Objects
        {
            get
            {
                var scene = CurrentScene;
                if (scene == null || !ShowObjects) return new CanvasObject[0];
                return scene.Items.Where(scene.IsVisible).ToList();
            }
        }

        public void RefreshLayers()
        {
            var scene = CurrentScene;
            if (scene != null) RelinkSelection(scene);
            Refresh();
        }

        bool inspecting, dragPlayer, marquee;
        int waypoint = -1;
        ObjectPath route;
        ObjectPath SelectedRoute()
        {
            CanvasObject item = Selected.Count == 1 ? Selected[0] : null;
            if (item == null || item.Kind != "Platform" || item.Element.Name != "Platform")
                return null;
            if (route == null || route.Motion.Parent != item.Element.Parent || routeOwner != item.Element)
            {
                route = new ObjectPath(item);
                routeOwner = item.Element;
            }

            return route;
        }

        XElement routeOwner;
        void OpenInspected(Point point)
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            {
                Select(ObjectActions.Hit(Inspectable, point, Selected.LastOrDefault(), true), false);
                return;
            }

            var item = Selected.LastOrDefault(o => o.Bounds.Contains(point)) ?? ObjectActions.Hit(Inspectable, point, null, false);
            var shell = Window.GetWindow(this) as Shell;
            if (item != null && shell != null)
            {
                Select(item, false);
                shell.OpenObjectSource(item);
            }
        }

        void RelinkSelection(ScenePreview scene)
        {
            while (InObjectFocus && (!ShowObjects || !scene.Items.Any(o => FocusedKeys.Contains(o.Key) && scene.IsVisible(o))))
                objectFocus.Pop();
            if (Selected.Count == 0)
                return;
            var old=Selected.ToArray();
            Selected.Clear();
            if (!ShowObjects)return;
            foreach (var previous in old)
            {
                var id=(string)previous.Element.Attribute("id");
                Func<CanvasObject,bool> same=item=>item.Source==previous.Source && item.Element.Name==previous.Element.Name &&
                    (string)item.Element.Attribute("id")==id;
                var match=scene.Items.FirstOrDefault(item=>item.Key==previous.Key && same(item));
                if(match==null && id!=null)
                {
                    var found=scene.Items.Where(same).Take(2).ToArray();
                    if(found.Length==1)match=found[0];
                }
                if(match!=null)
                {
                    if(scene.IsVisible(match))Selected.Add(match);
                    continue;
                }
                if(id==null || Doc==null || !Doc.Map)continue;
                var records=Doc.Project.Index(D).Records.Where(r=>same(r.Item)).ToList();
                var record=records.FirstOrDefault(r=>r.Item.Key==previous.Key)??(records.Count==1?records[0]:null);
                if(record!=null)Selected.Add(record.Item);
            }
        }

        public void Select(CanvasObject item, bool add)
        {
            if (InObjectFocus && item != null && !FocusedKeys.Contains(item.Key))
                ClearObjectFocus();
            if (!add)
                Selected.Clear();
            if (item != null && (!add || !Selected.Remove(item)))
                Selected.Add(item);
            InvalidateVisual();
            if (SelectObjects != null)
                SelectObjects(Selected.ToArray());
        }

        public void MakeUnique(CanvasObject item, string name)
        {
            if (item == null || Doc == null || Doc.Session == null || !Objects.Contains(item))
                throw new InvalidOperationException("Select the placement again.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"^[A-Za-z0-9_][A-Za-z0-9 _.\-]{0,80}$") || name.TrimEnd('.', ' ') != name)
                throw new InvalidDataException("Choose a simple image name without a path or extension.");
            bool scroll = item.Element.Name == "Layer";
            if (!scroll && item.Element.Name != "PropData")
                throw new InvalidOperationException("Select a prop or a scrolling image.");
            string key = scroll ? "texture" : "type", old = (string)item.Element.Element(key);
            string folder = scroll ? "screens/scrolling/textures/" : "props/textures/";
            string target = Doc.Project.FileAt(folder + name + ".png"), source = Doc.Project.FileAt(folder + old + ".png");
            if (File.Exists(target) || PreviewTextures.Staged(Doc, target) != null || Asset != null && Asset(target) != null)
                throw new IOException("That image already exists. Choose another name.");
            var sheet = textures.Sheet(Doc, source, 0xffffff, Asset);
            if (sheet == null)
                throw new FileNotFoundException("Missing source image.", source);
            var image = Storage.Png(sheet.PixelWidth, sheet.PixelHeight, Storage.Pixels(sheet));
            Doc.Edit(d =>
            {
                if (!scroll)
                {
                    string xml = Doc.Project.Settings;
                    var settings = MapProject.Parse(d.Texts[xml]);
                    var rows = settings.Descendants("PropSetting");
                    if (rows.Any(row => string.Equals((string)row.Element("name"), name, StringComparison.OrdinalIgnoreCase)))
                        throw new IOException("That prop type already exists.");
                    var prev = rows.SingleOrDefault(row => (string)row.Element("name") == old);
                    if (prev == null)
                        throw new IOException("No settings for " + old + ".");
                    var next = new XElement(prev);
                    next.SetElementValue("name", name);
                    prev.AddAfterSelf(next);
                    d.Texts[xml] = settings.ToString(SaveOptions.DisableFormatting);
                }

                if (item.Selector != null)
                {
                    var control = new XElement(item.Selector.Element);
                    if (control.Name == "Component" || (string)control.Attribute("all") == "true" || (string)control.Attribute("index") != null || item.Selector.Element.Ancestors("Screens").Any())
                        throw new InvalidOperationException("Split the shared or indexed controller before making a unique image.");
                }

                var copy = new XElement(item.Element);
                copy.SetElementValue(key, name);
                item.Replace(d, copy);
                Doc.Session.Stage(Doc, d, target, image);
            });
            Selected.Clear();
            Changed();
            Refresh();
        }

        void BeginInspect(Point p)
        {
            inspecting = true;
            waypoint = -1;
            handleIndex=-1;
            dragPlayer = ShowGuide && !LockGuide && !(LiveLink.Connected && LiveLink.Matches(Doc)) && Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && MovePlayer != null;
            marquee = false;
            if (dragPlayer)
            {
                DragInspect(p);
                return;
            }

            bool cycle = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
            var selectedPath = SelectedRoute();
            if (!cycle && selectedPath != null)
            {
                waypoint = selectedPath.Hit(p, Z);
                if (waypoint >= 0)
                    return;
            }

            if (!cycle && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && BeginHandle(p))return;
            var item = ObjectActions.Hit(Inspectable, p, Selected.LastOrDefault(), cycle);
            marquee = item == null;
            bool shift = !cycle && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if (cycle || item == null && !shift || item != null && (shift || !Selected.Contains(item)))
                Select(item, shift);
        }

        void DragInspect(Point p)
        {
            if (!dragPlayer)
                return;
            var size=KingBody.For(Doc);
            PlayerX = Math.Max(0, Math.Min(480, (int)p.X)) - size.Half;
            PlayerY = Math.Max(0, Math.Min(360, (int)p.Y + size.Height/2)) - size.Height;
            hidePlayer = false;
            PlayerRoom = Doc.Project.Screen;
            MovePlayer(PlayerX, PlayerY);
        }

        void Translate(int dx, int dy)
        {
            if (dx == 0 && dy == 0 || Selected.Count == 0)
                return;
            Doc.Edit(d =>
            {
                var moved = new HashSet<XElement>();
                foreach (var obj in Selected)
                    obj.Move(d, dx, dy, moved);
                if (Selected.Any(o => o.Source == MegaMappingExpansion.MovingPlatformPlan.PathName))
                    MegaMappingExpansion.MovingPlatformPlan.Parse(d.Texts[MegaMappingExpansion.MovingPlatformPlan.PathName], Doc.Project.Count);
            });
            if (SelectObjects != null)
            {
                var items = Objects;
                SelectObjects(Selected.ToArray());
            }

            Refresh();
        }

        void EndInspect()
        {
            inspecting = false;
            if (dragPlayer)
                return;
            if(handleIndex>=0)
            {
                int index=handleIndex;
                handleIndex=-1;
                if(last!=anchor && handles!=null)Doc.Edit(d=>handles.Edit(d,index,last-anchor));
                return;
            }
            if (waypoint > 0)
            {
                var selectedPath = SelectedRoute();
                if (selectedPath != null && anchor != last)
                    Doc.Edit(d => selectedPath.Edit(d, Doc.Project.Count, waypoint, last - anchor));
                waypoint = -1;
                return;
            }

            if (marquee)
            {
                if (anchor != last)
                {
                    var box = new Rect(anchor, last);
                    foreach (var item in Inspectable)
                        if (box.IntersectsWith(item.Bounds) && !Selected.Contains(item))
                            Selected.Add(item);
                    if (SelectObjects != null)
                        SelectObjects(Selected.ToArray());
                }
                else if (Hit != null && SelectObjects == null)
                    Hit((int)anchor.X, (int)anchor.Y);
                return;
            }

            Translate((int)(last.X - anchor.X), (int)(last.Y - anchor.Y));
        }

        void DrawHandles(DrawingContext g, RoomPane pane)
        {
            DrawEditHandles(g,pane);
            bool movingPoint = inspecting && (waypoint > 0 || handleIndex>=0);
            bool dragging = inspecting && !dragPlayer && !marquee && !movingPoint;
            var pen = PenOf("#B6FFF7");
            var border = PenOf("#122338");
            var selectedPath = SelectedRoute();
            if (selectedPath != null)
            {
                Point previousPoint = new Point();
                for (int i = 0; i < selectedPath.Points.Length; ++i)
                {
                    Point p = selectedPath.Points[i];
                    if (dragging || movingPoint && i == waypoint)
                        p += last - anchor;
                    p = pane.Canvas(new Rect(p, new Size())).TopLeft;
                    if (i > 0)
                    {
                        g.DrawLine(new Pen(Ui.Brush("#122338"), 3), previousPoint, p);
                        g.DrawLine(pen, previousPoint, p);
                    }

                    g.DrawEllipse(Ui.Brush(i == 0 ? "#122338" : "#B6FFF7"), i == 0 ? pen : border, p, 4, 4);
                    previousPoint = p;
                }
            }

            if (inspecting && marquee)
                g.DrawRectangle(Ui.Brush("#213EDCD6"), pen, pane.Canvas(new Rect(anchor, last)));
            foreach (var item in Selected)
            {
                var bounds = item.Bounds;
                if (bounds.IsEmpty)
                    continue;
                if (dragging)
                    bounds.Offset(last - anchor);
                var r = pane.Canvas(bounds);
                g.DrawRectangle(dragging ? Ui.Brush("#3076EEE6") : null, pen, r);
                foreach (Point p in new[]
                {
                    r.TopLeft,
                    r.TopRight,
                    r.BottomLeft,
                    r.BottomRight
                }

                )
                    g.DrawRectangle(Ui.Brush("#B6FFF7"), border, new Rect(p.X - 2.5, p.Y - 2.5, 5, 5));
            }
        }
    }
}
