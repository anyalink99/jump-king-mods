using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Viewport
    {
        internal int? SampleTerrainAt(Document owner, int x, int y)
        {
            var room = panes.First(p => p.Doc == owner);
            var pointer = new Point(room.Bounds.Left + (x + .5) * room.Z, room.Bounds.Top + (y + .5) * room.Z);
            var previousPicker = ColorPicked;
            int? sampledColor = null;
            ColorPicked = c => sampledColor = c;
            try { SampleAt(pointer, true); }
            finally { ColorPicked = previousPicker; }
            return sampledColor;
        }

        internal void CheckCrossingShape(bool erase, bool abort)
        {
            tool = Paint.Tool = "Rectangle";
            eraseShape = erase;
            Paint.Color = Ui.Rgb("00FFFF");
            oldMask = Doc.Selection;
            BeginSeams();
            previous = D;
            Doc.Data = D.Snapshot();
            Paint.Start(D, oldMask, Doc.Project.Step);
            path.Clear();
            anchor = new Point(32, 0);
            path.Add(anchor);
            Apply(anchor);
            last = new Point(48, -8);
            path.Add(last);
            Apply(last);
            double x = Doc.PanX, y = Doc.PanY;
            var before = (int[])Paint.Image.Clone();
            StrokePan(true, new Point(80, 56));
            PanTo(new Point(120, 71));
            StrokePan(false, new Point(120, 71));
            if (strokePan || Doc.PanX != x + 40 || Doc.PanY != y + 15 || Paint.Tool != "Rectangle" ||
                Paint.Color != Ui.Rgb("00FFFF") || !Paint.Image.SequenceEqual(before))
                throw new InvalidOperationException("temporary pan modified a running terrain stroke");
            Doc.PanX = x; Doc.PanY = y;
            if (abort) Cancel();
            else Finish();
        }
    }

    internal static class CanvasChecks
    {
        static void Check(bool ok, string message)
        {
            if (!ok)
                throw new InvalidOperationException(message);
        }

        static int[] Render(Viewport view, int width, int height)
        {
            var size = new Size(width, height);
            view.Measure(size);
            view.Arrange(new Rect(size));
            view.UpdateLayout();
            var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            image.Render(view);
            return Storage.Pixels(image);
        }

        static int[] Terrain(Document room)
        {
            return room.Data.Layers.Single(l => l.Role == "Collision").Cels[0];
        }

        static void SetTerrain(Document room, int index, string color)
        {
            room.Edit(d =>
            {
                var plane = d.Layers.Single(l => l.Role == "Collision");
                plane.Cels[0] = (int[])plane.Cels[0].Clone();
                plane.Cels[0][index] = Ui.Rgb(color);
            });
        }

        static int Luma(int pixel)
        {
            return (3 * ((pixel >> 16) & 255) + 6 * ((pixel >> 8) & 255) + (pixel & 255)) / 10;
        }

        static void MixedSeams(string root)
        {
            string path = Path.Combine(root, "mixed-seam");
            MapProject.Create(path, "Mixed seam", 2, 480);
            var layout = Layout.Read(path, 2);
            layout.Resolutions[0] = 60;
            layout.Save(path);
            var lower = MapProject.Open(path, 1);
            var project = lower.Session ?? new ProjectSession(lower);
            var upper = project.Room(2);
            Check(lower.Project.Step == 8 && upper.Project.Step == 1, "mixed atlas cell sizes");
            lower.Zoom = 1;
            string notice = "";
            var view = new Viewport
            {
                LayoutMode = "Tower",
                CollisionMode = "Overlay",
                Neighbor = project.Room,
                Changed = () =>
                {
                },
                Status = s => notice = s
            };
            lower.Edit(d =>
            {
                d.Current = d.Layers.FindIndex(l => l.Role == "Collision");
                var brush = new Raster
                {
                    Color = Ui.Rgb("000000")
                };
                brush.Start(d, null, 8);
                brush.Dot(8, 0, brush.Color);
                brush.Dot(88, 0, Ui.Rgb("12789A"));
            });
            view.Set(lower);
            int priorLayer = upper.Data.Current;
            int sample = 183 * 480 + 8;
            foreach (int bg in new[]
            {
                Ui.Rgb("000000"),
                Ui.Rgb("FFFFFF")
            }

            )
            {
                lower.Edit(d => d.Layers.First(l => l.Role == "Background").Cels[0] = Enumerable.Repeat(bg, d.Size).ToArray());
                view.Refresh();
                var result = Render(view, 480, 720);
                Check(Luma(result[sample]) - Luma(result[sample - 1]) >= 110, "opposing overlay edges on " + Ui.Hex(bg));
                Check(Terrain(lower)[8] == Ui.Rgb("000000"), "overlay preserves black terrain");
            }

            view.CollisionMode = "Off";
            lower.Selection = new bool[480 * 360];
            lower.Selection[8] = true;
            Viewport.Align(lower.Selection, 8);
            var original = Terrain(lower);
            Check(view.Nudge(0, -1), "coarse selection enters fine grid");
            Check(upper.Data.Current == priorLayer, "transfers preserve the neighbor's layer");
            var priorSelection = upper.Selection;
            long sampledRevision = project.Revision;
            Check(view.SampleTerrainAt(upper, 8, 359) == Ui.Rgb("000000") &&
                view.SampleTerrainAt(lower, 88, 0) == Ui.Rgb("12789A"),
                "picker reads raw terrain on both sides, including unknown RGB");
            Check(view.Doc == lower && upper.Selection == priorSelection && upper.Data.Current == priorLayer &&
                project.Revision == sampledRevision, "sampling leaves active room, layer, mask and history alone");
            Check(upper.Selection.Count(v => v) == 64 && TerrainInk.Empty(Terrain(lower)[8]) && Terrain(upper)[359 * 480 + 8] == original[8], "expanded source cell");
            project.Save();
            Check(Terrain(MapProject.Open(path, 2)).SequenceEqual(Terrain(upper)) && Terrain(MapProject.Open(path, 1)).SequenceEqual(Terrain(lower)), "mixed atlas saves exact RGB in both owners");
            var after = Terrain(upper);
            var blank = Terrain(lower);
            lower.Edit(d => d.Layer.Locked = true);
            long revision = project.Revision;
            Check(view.Nudge(0, 1) && project.Revision == revision && notice.Contains("locked"), "locked landing is canceled atomically");
            var locked = Render(view, 480, 720);
            Check(Luma(locked[sample + 1]) < 210 && Terrain(upper).SequenceEqual(after) && Terrain(lower).SequenceEqual(blank), "locked destination preview without writes");
            lower.Edit(d => d.Layer.Locked = false);
            SetTerrain(upper, 359 * 480 + 8, "00FFFF");
            revision = project.Revision;
            Check(view.Nudge(0, 1) && project.Revision == revision && notice.Contains("single color"), "reject lossy coarsening");
            Check(Terrain(upper)[359 * 480 + 8] == Ui.Rgb("00FFFF") && Terrain(lower).SequenceEqual(blank), "keep both grids on rejection");
            project.Undo(false);
            upper.Edit(d => d.Layers.Single(l => l.Role == "Collision").Locked = true);
            revision = project.Revision;
            Check(view.Nudge(0, 1) && project.Revision == revision && notice.Contains("locked") && Terrain(upper).SequenceEqual(after), "locked source is never cleared");
            project.Undo(false);
            upper.Selection[359 * 480 + 8] = false;
            revision = project.Revision;
            Check(view.Nudge(0, 1) && project.Revision == revision && notice.Contains("single color"), "partial destination cell retains finer detail");
            upper.Selection[359 * 480 + 8] = true;
            Check(view.Nudge(0, 1) && Terrain(lower).SequenceEqual(original) && lower.Selection.Count(v => v) == 64, "uniform fine selection returns to coarse grid");
            project.Undo(false);
            Check(Terrain(upper).SequenceEqual(after) && Terrain(lower).SequenceEqual(blank), "one undo across mixed grids");
            project.Undo(true);
            Check(Terrain(lower).SequenceEqual(original) && Terrain(upper).All(TerrainInk.Empty), "mixed grid redo");
            lower.Selection = upper.Selection = null;
            lower.Edit(d =>
            {
                var brush = new Raster
                {
                    Color = Ui.Rgb("FF0000")
                };
                brush.Start(d, null, 8);
                brush.Dot(104, 0, brush.Color);
                brush.Dot(112, 0, Ui.Rgb("000000"));
            });
            SetTerrain(upper, 352 * 480 + 104, "000000");
            view.CollisionMode = "Only";
            view.Refresh();
            int face = 185 * 480 + 106;
            var supported = Render(view, 480, 720)[face];
            SetTerrain(upper, 352 * 480 + 104, "00AAAA");
            view.Refresh();
            Check(supported != Render(view, 480, 720)[face], "water across a seam does not support a slope");
            project.Undo(false);
            view.Refresh();
            Check(supported == Render(view, 480, 720)[face], "undo updates the neighboring slope preview");
        }

        static void StudioFrames(string root)
        {
            string path = Path.Combine(root, "preview-fixture");
            MapProject.Create(path, "Preview", 2, 60);
            Directory.CreateDirectory(Path.Combine(path, "parts", "room"));
            File.WriteAllText(Path.Combine(path, MapProject.Scene), "<MappingSettings version='1'><Include src='parts/room/a.xml'/></MappingSettings>");
            File.WriteAllText(Path.Combine(path, "parts", "room", "a.xml"), "<MappingFragment version='1'><Include src='../b.xml'/></MappingFragment>");
            File.WriteAllText(Path.Combine(path, "parts", "b.xml"), "<MappingFragment version='1'><Screen number='1'><Light id='included' preset='ceiling-lamp' position='44,60'/></Screen></MappingFragment>");
            var doc = MapProject.Open(path, 1);
            Check(new ScenePreview(doc).Items.Any(item => item.Id == "included"), "nested include resolves from its containing document");
            bool outside = false;
            try
            {
                MapProject.Include("parts/room/a.xml", "../../../b.xml");
            }
            catch (InvalidDataException)
            {
                outside = true;
            }

            Check(outside, "do not load an include outside the project");
            var session = doc.Session ?? new ProjectSession(doc);
            var above = session.Room(2);
            var view = new Viewport
            {
                Changed = () =>
                {
                },
                Status = s =>
                {
                },
                Neighbor = session.Room
            };
            doc.Zoom = 1;
            view.Set(doc);
            view.Enter(1);
            view.PlayerX = 120;
            view.PlayerY = 87;
            int basePixel = Ui.Rgb("203040");
            Action<Document, string> room = (owner, body) => owner.Edit(d =>
            {
                d.Texts[MapProject.Scene] = "<MappingSettings version='1'>" + body + "</MappingSettings>";
                d.Layers.First(l => l.Role == "Background").Cels[0] = Enumerable.Repeat(basePixel, d.Size).ToArray();
            });
            room(doc, "<Presets><Light id='lit' extends='wall-lamp' style='pixel' radius='160' color='#FF0000' intensity='.25' pulse='0'/></Presets>" + "<Screen number='1'><Light id='a' preset='lit' position='80,100'/><Mirror id='glass' preset='wall-mirror' offset='32,-6' rect='154,80,10,26'/></Screen>");
            var light = Render(view, 480, 360);
            Check(!view.Objects.Any(item => item.Id == "included"), "unlinking an include removes its placements immediately");
            int sample = 100 * 480;
            Check((light[sample + 90] & 65535) == (basePixel & 65535) && ((light[sample + 90] >> 16) & 255) > 75, "additive red preserves the other channels / " + Ui.Hex(light[sample + 90]) + " " + view.Diagnostics);
            Check(light[sample + 180] == basePixel && light[sample + 10] != basePixel, "projected silhouette blocks only rays behind the actor");
            Check(light[sample + 160] != basePixel && light[sample + 165] == basePixel, "an upright offset mirror stays inside its glass");
            view.PlayerY = 200;
            view.Refresh();
            var moved = Render(view, 480, 360);
            Check(moved[sample + 180] != basePixel, "the lamp releases the old shadow");
            room(doc, "<Screen number='1'><Flashlight id='beam' preset='player-flashlight' playerAmount='0' radius='160' softness='.25' /></Screen>");
            view.PlayerY = 87;
            view.Refresh();
            var hiddenGuide = Render(view, 480, 360);
            view.ShowGuide = true;
            view.Refresh();
            var beam = Render(view, 480, 360);
            Check(hiddenGuide[sample + 128] != beam[sample + 128] && hiddenGuide[sample + 230] == beam[sample + 230], "guide visibility is independent of flashlight");
            Check(Luma(beam[sample + 150]) > Luma(beam[sample + 230]) && Luma(beam[sample + 230]) > Luma(beam[sample + 340]), "flashlight feather");
            Check(Luma(beam[sample + 100]) < 6 && Luma(beam[sample + 128]) > 100, "separate guide darkness");
            view.PlayerX = 112;
            view.Refresh();
            var flipped = Render(view, 480, 360);
            Check(Luma(flipped[sample + 90]) > 20 && Luma(flipped[sample + 160]) < 6, "flashlight follows the guide's facing");
            room(doc, "<Screen number='1'><Darkness amount='.98'><Reveal rect='5,5,20,20'/><Reveal position='80,100' radius='40' style='pixel'/></Darkness></Screen>");
            view.Refresh();
            var mask = Render(view, 480, 360);
            Check(mask[10 * 480 + 10] == basePixel && mask[sample + 80] == basePixel && Luma(mask[sample + 185]) < 4, "multiple reveals share one darkness mask");
            const string shared = "<Recipes><Recipe id='lamp'><Parameters><Param name='screen' kind='Integer'/><Param name='position' kind='Vector2'/><Param name='radius' kind='Number' default='64'/></Parameters>" + "<Components><Component id='root' kind='transform'><Value name='screen' value='${screen}'/><Value name='position' value='${position}'/></Component>" + "<Component id='light' kind='light'><Value name='transform' value='@root'/><Value name='style' value='pixel'/><Value name='radius' value='${radius}'/></Component></Components>" + "<Graph><Node id='rate' op='constant' value='.25'/><Node id='time' op='integrate' inputs='@rate'/><Node id='signal' op='sin' inputs='@time'/></Graph>" + "<Bindings><Bind id='pulse' source='@signal' target='@light/intensity'/></Bindings></Recipe></Recipes>" + "<Instances><Instance id='first' recipe='lamp' screen='1' position='30,315'/><Instance id='second' recipe='lamp' screen='2' position='75,340' radius='8'/></Instances>" + "<Screen number='2'><Light preset='ceiling-lamp' id='hanging' position='190,270'/></Screen>";
            room(doc, shared);
            room(above, shared);
            view.LayoutMode = "Tower";
            view.Clock = 0;
            view.Enter(1);
            var dark = Render(view, 480, 720);
            view.Clock = 1;
            var bright = Render(view, 480, 720);
            int target = 160 * 480 + 75;
            Check(dark[target] == basePixel && bright[target] != basePixel && bright[target + 16] == basePixel, "shared lamp and instance radius in the room above / " + view.Diagnostics);
            Check(bright[123 * 480 + 190] != basePixel && bright[90 * 480 + 130] == basePixel, "wide light on the visible neighbor");
            doc.PanY = 45;
            view.Refresh();
            Check(Render(view, 480, 720)[target + 45 * 480] == bright[target], "panning across a seam keeps the shared pose");
            view.LayoutMode = "Single";
            doc.PanY = 0;
            room(doc, "<KeyframeTrack id='dim' duration='1' playback='once'><Key time='0' value='0'/><Key time='1' value='.5'/></KeyframeTrack>" + "<Screen number='1'><Light id='dial' style='pixel' radius='8' position='100,100' intensity='0'><Animate property='intensity' startOn='screenEnter' track='dim'/></Light></Screen>" + "<Effects><Effect id='jump-flash' duration='.5' fadeOut='.2'><Set target='dial/intensity' value='1'/></Effect></Effects>" + "<Rules><Rule id='onjump' event='jump'><Action op='effect' target='jump-flash'/></Rule></Rules>");
            view.Enter(2);
            view.ResetClock();
            view.Clock = 3;
            view.Enter(1);
            int center = 100 * 480 + 100;
            Check(Render(view, 480, 360)[center] == basePixel, "track starts on entry");
            view.Clock = 3.5;
            int half = Luma(Render(view, 480, 360)[center]);
            Check(half > Luma(basePixel) + 48 && half < Luma(basePixel) + 78, "numeric keyframe midpoint");
            view.Trigger("jump");
            Check(Luma(Render(view, 480, 360)[center]) > 235, "explicit event activates an effect override");
            view.Clock = 4.2;
            Check(Luma(Render(view, 480, 360)[center]) < 190, "effect release restores the underlying animation");
            view.Clock = 2;
            Check(Render(view, 480, 360)[center] == basePixel, "seeking restores the pre-animation value");
            room(doc, "<Screen number='1'><View id='camera' zoom='2' focus='240,180'/></Screen>");
            doc.Edit(d => d.Layers.First(l => l.Role == "Background").Cels[0][170 * 480 + 200] = Ui.Rgb("FF0000"));
            view.PreviewCamera = true;
            view.Refresh();
            Check(Render(view, 480, 360)[160 * 480 + 160] == Ui.Rgb("FF0000"), "camera magnification remains anchored at the focus");
            view.PreviewCamera = false;
            var dirty = new PreviewRegions();
            var cells = new int[480 * 360];
            dirty.Replace(cells);
            int index = 359 * 480 + 479;
            cells[index] = basePixel;
            dirty.Refresh = true;
            dirty.Replace(cells);
            Check(dirty.Uploaded == 16 * 8 && Storage.Pixels(dirty.Bitmap)[index] == basePixel, "last dirty tile uses a short row and correct upload offset");
            bool unknown, lower;
            var contours = TerrainInk.Contacts(new int[480 * 360], 8, null, null, out unknown, out lower);
            Check(contours.IsEmpty() && !unknown, "empty contact geometry");
            var slopes = new int[480 * 360];
            slopes[8] = Ui.Rgb("FF0000");
            slopes[16] = Ui.Rgb("000000");
            slopes[8 * 480 + 8] = Ui.Rgb("000000");
            var contacts = TerrainInk.Contacts(slopes, 8, null, null, out unknown, out lower);
            Check(!unknown && contacts.StrokeContains(new Pen(Brushes.White, .5), new Point(12, 4)) && !contacts.StrokeContains(new Pen(Brushes.White, .5), new Point(12, 2)), "native TopLeft diagonal");
        }

        static void RampFrames(string root)
        {
            string path = Path.Combine(root, "ramp");
            MapProject.Create(path, "Ramp", 1, 60);
            var doc = MapProject.Open(path, 1);
            var session = doc.Session ?? new ProjectSession(doc);
            var source = doc.Data;
            source.Current = source.Layers.FindIndex(p => p.Role == "Collision");
            var original = (int[])source.Pixels.Clone();
            var paint = new Raster
            {
                Color = Ui.Rgb("00FFFF")
            };
            var shape = new RampShape(doc, paint);
            Check(shape.Parse("9,9;89,9;89,89;9,89") && shape.Valid && shape.Step == 8, "ramp vertex input");
            Check(!shape.Parse("9,9;89,9;480,0") && shape.Coordinates == "9,9;89,9;89,89;9,89", "invalid input keeps the current polygon");
            Check(shape.Pixel(new Point(14, 15), true) == new Point(8, 8), "snap to cell origin");
            shape.Add(new Point(51, 11));
            Check(shape.Current == 1 && shape.Vertices[1] == new Point(51, 11), "insert at nearest edge");
            shape.Remove();
            Check(shape.Vertices.Count == 4, "remove a ramp vertex");
            var draft = shape.Preview(source);
            Check(!session.Dirty && source.Pixels.SequenceEqual(original), "a preview never commits a stroke");
            Check(draft.Pixels[8 * 480 + 8] == paint.Color && draft.Pixels[95 * 480 + 95] == paint.Color && TerrainInk.Empty(draft.Pixels[8 * 480 + 7]), "ramp preview expands to complete collision cells");
            shape.Filled = false;
            var outline = shape.Preview(source);
            int middle = 45 * 480 + 45;
            Check(TerrainInk.Empty(outline.Pixels[middle]) && draft.Pixels[middle] == paint.Color, "hollow and filled ramps");
            doc.Edit(shape.Paint);
            Check(doc.Data.Pixels.SequenceEqual(outline.Pixels), "committed polygon equals the preview");
            session.Undo(false);
            Check(doc.Data.Pixels.SequenceEqual(original) && !session.Dirty, "one undo for all vertices");
            var image = new Document(new Drawing(16, 16), null);
            image.Selection = new bool[256];
            image.Selection[3 * 16 + 3] = true;
            shape = new RampShape(image, paint);
            Check(shape.Parse("1,1;11,1;11,6;6,6;6,11;1,11"), "concave polygon");
            Check(shape.Preview(image.Data).Pixels.Count(p => p == paint.Color) == 1, "respect a partial pixel selection");
            image.Selection = null;
            var editor = new RampEditor(image, paint);
            editor.Shape.Parse(shape.Coordinates);
            var expected = editor.Shape.Preview(image.Data);
            Check(expected.Pixels[4 * 16 + 8] == paint.Color && expected.Pixels[8 * 16 + 8] != paint.Color, "concave notch");
            var size = new Size(400, 320);
            editor.Measure(size);
            editor.Arrange(new Rect(size));
            editor.UpdateLayout();
            var canvas = new RenderTargetBitmap(400, 320, 96, 96, PixelFormats.Pbgra32);
            canvas.Render(editor);
            Check(Storage.Pixels(canvas).Contains(paint.Color), "ramp handle canvas contains the preview swatch");
        }

        public static void Run(string root)
        {
            JumpChecks.Run();
            RampFrames(root);
            StudioFrames(root);
            MixedSeams(root);
            var path = Path.Combine(root, "canvas");
            MapProject.Create(path, "Canvas", 3, 60);
            var doc = MapProject.Open(path, 1);
            var project = new ProjectSession(doc);
            var above = project.Room(2);
            doc.Zoom = 1;
            var view = new Viewport
            {
                LayoutMode = "Tower",
                Neighbor = project.Room,
                Changed = () =>
                {
                },
                Status = s =>
                {
                }
            };
            view.Set(doc);
            Render(view, 480, 720);
            doc.Data.Current = doc.Data.Layers.FindIndex(p => p.Role == "Collision");
            int neighborLayer = above.Data.Current;
            var terrainBefore = Terrain(doc);
            var neighborBefore = Terrain(above);
            view.CheckCrossingShape(false, false);
            Check(Terrain(doc)[55] == Ui.Rgb("00FFFF") && Terrain(above)[359 * 480 + 32] == Ui.Rgb("00FFFF"), "filled rectangle crosses a seam");
            view.CheckCrossingShape(true, true);
            Check(Terrain(doc)[55] == Ui.Rgb("00FFFF") && Terrain(above)[359 * 480 + 32] == Ui.Rgb("00FFFF"), "cancel restores both halves");
            view.CheckCrossingShape(true, false);
            Check(TerrainInk.Empty(Terrain(doc)[55]) && TerrainInk.Empty(Terrain(above)[359 * 480 + 32]) && above.Data.Current == neighborLayer, "erase both halves without switching the neighbor layer");
            long clean = project.Revision;
            view.CheckCrossingShape(true, false);
            Check(clean == project.Revision && !view.Busy, "erasing empty terrain doesn't start history");
            project.Undo(false);
            Check(!TerrainInk.Empty(Terrain(doc)[55]) && !TerrainInk.Empty(Terrain(above)[359 * 480 + 32]), "one undo restores the rectangle");
            project.Undo(false);
            Check(Terrain(doc).SequenceEqual(terrainBefore) && Terrain(above).SequenceEqual(neighborBefore), "second undo restores both original rooms");
            doc.Selection = new bool[480 * 360];
            doc.Selection[8] = true;
            Viewport.Align(doc.Selection, 8);
            doc.Edit(d =>
            {
                var brush = new Raster
                {
                    Color = Ui.Rgb("000000")
                };
                brush.Start(d, null, 8);
                brush.Dot(8, 0, brush.Color);
            });
            Check(view.Nudge(0, -1), "nudge across the upper seam");
            var other = above.Data.Layers.Single(l => l.Role == "Collision").Cels[0];
            Check(TerrainInk.Empty(doc.Data.Pixels[8]) && other[359 * 480 + 8] == Ui.Rgb("000000"), "adjacent terrain owner");
            int[] original = (int[])other.Clone();
            var ink = TerrainInk.Build(other, 8, "Overlay", null, null);
            Check(original.SequenceEqual(other) && ink[355 * 480 + 10] != other[355 * 480 + 10], "display colors never touch collision");
            project.Undo(false);
            Check(!TerrainInk.Empty(doc.Data.Pixels[8]) && TerrainInk.Empty(above.Data.Layers.Single(l => l.Role == "Collision").Cels[0][359 * 480 + 8]), "one undo restores both rooms");
            var map = doc.Project;
            var red = Ui.Rgb("ff0000");
            var green = Ui.Rgb("00ff00");
            var sheet = Storage.Png(2, 1, new[] { red, green });
            doc.Edit(d =>
            {
                d.Texts[map.Settings] = "<PropSettings><settings><PropSetting><name>gate</name><fps>4</fps><sheet_cells><X>2</X><Y>1</Y></sheet_cells></PropSetting></settings></PropSettings>";
                d.Texts[map.Props] = "<PropCollection><Props><PropData><type>gate</type><Position><X>64</X><Y>50</Y></Position></PropData></Props></PropCollection>";
                d.Texts[MapProject.Scene] = "<MappingSettings version='1'><Screen number='1'><Prop id='door' type='gate' startOn='screenEnter' playback='once' layer='foreground'/></Screen></MappingSettings>";
                project.Stage(doc, d, map.FileAt("props/textures/gate.png"), sheet);
            });
            doc.Selection = null;
            doc.Data.Current = 1;
            view.Clock = 5;
            view.Enter(2);
            view.Refresh();
            int pixel = 230 * 480 + 64;
            Check(Render(view, 480, 720)[pixel] == red, "seeing a neighbor mustn't trigger a gate. " + view.Diagnostics);
            view.Enter(1);
            view.Clock = 5.3;
            Check(Render(view, 480, 720)[pixel] == green, "main canvas advances foreground gate. " + view.Diagnostics);
            view.Clock = 5;
            Check(Render(view, 480, 720)[pixel] == red, "seeking restores first cel");
            view.MakeUnique(view.Objects.Single(o => o.Kind == "Prop"), "copy");
            Check(doc.Data.Files.ContainsKey(map.FileAt("props/textures/copy.png")) && !File.Exists(map.FileAt("props/textures/copy.png")), "unique image staged");
            project.Undo(false);
            Check(!doc.Data.Files.ContainsKey(map.FileAt("props/textures/copy.png")) && doc.Data.Texts[map.Props].Contains("gate"), "undo image and selector");
            var strip = new int[480];
            strip[0] = red;
            doc.Edit(d =>
            {
                d.Texts["screens/scrolling/scroll1.xml"] = "<ScrollingBGdata><scroll_speed>8</scroll_speed><layers><Layer><texture>mist</texture><position>70</position><scroll_multiplier>-1</scroll_multiplier><layer_mode>Foreground</layer_mode></Layer></layers></ScrollingBGdata>";
                project.Stage(doc, d, map.FileAt("screens/scrolling/textures/mist.png"), Storage.Png(480, 1, strip));
            });
            view.Clock = .5;
            Check(Render(view, 480, 720)[249 * 480 + 476] == red, "negative scrolling wraps on the native axis. " + view.Diagnostics);
            view.Clock = 1;
            Check(Render(view, 480, 720)[249 * 480 + 472] == red, "scroll speed uses preview time");
            var clock = new PreviewClock();
            var animation = new PreviewSpec
            {
                Item = new CanvasObject
                {
                    Id = "test"
                },
                Frames = 3,
                Seconds = new[]
                {
                    .1,
                    .2,
                    .3
                }
            };
            animation.Values["playback"] = "pingpong";
            animation.Values["startOn"] = "firstEnter";
            clock.Enter(1);
            clock.Now = .35;
            Check(animation.Frame(clock.Elapsed(1, animation)) == 2, "per-frame duration");
            clock.Enter(2);
            clock.Now = .7;
            clock.Enter(1);
            Check(animation.Frame(clock.Elapsed(1, animation)) == 1, "first entry does not restart on a return visit");
            animation.Values["startOn"] = "event";
            Check(clock.Elapsed(1, animation) < 0, "events are independent of entry");
            clock.Trigger("test");
            Check(clock.Elapsed(1, animation) == 0, "explicit trigger");
            var sound = new PreviewSpec
            {
                Item = new CanvasObject
                {
                    Kind = "Sound",
                    Id = "bell"
                }
            };
            sound.Values["innerRadius"] = "10";
            sound.Values["radius"] = "110";
            sound.Values["panRange"] = "60";
            sound.Values["volume"] = ".8";
            var right = SpatialMix.Evaluate(sound, 1, new Point(60, 0), 1, new Point());
            Check(Math.Abs(right.Volume - .4) < .001 && right.Pan == .65, "smooth attenuation and right pan");
            var left = SpatialMix.Evaluate(sound, 1, new Point(60, 0), 1, new Point(120, 0));
            Check(left.Volume == right.Volume && left.Pan == -right.Pan, "same level across the source");
            Check(SpatialMix.Evaluate(sound, 2, new Point(0, 359), 1, new Point()).Volume == 0, "screen isolation");
            sound.Values["crossScreen"] = "true";
            Check(SpatialMix.Evaluate(sound, 2, new Point(0, 359), 1, new Point()).Volume == .8, "stacked sound coordinates");
            sound.Values["spatial"] = "distance";
            sound.Values["attenuation"] = "custom";
            sound.Values["curve"] = "0:1;.5:.25;1:0";
            var custom = SpatialMix.Evaluate(sound, 1, new Point(60, 0), 1, new Point());
            Check(Math.Abs(custom.Volume - .2) < .001 && custom.Pan == 0, "distance-only custom curve");
        }
    }
}
