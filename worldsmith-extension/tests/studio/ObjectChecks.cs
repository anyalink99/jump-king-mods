using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using MegaMappingExpansion;

namespace WorldsmithExtension.Studio
{
    internal static class ObjectChecks
    {
        static void Check(bool success, string label)
        {
            if (!success)
                throw new InvalidOperationException(label);
        }

        static CanvasObject Platform(Drawing d)
        {
            return new CanvasObject
            {
                Id = "carrier",
                Kind = "Platform",
                Source = MovingPlatformPlan.PathName,
                Element = MapProject.Parse(d.Texts[MovingPlatformPlan.PathName]).Root.Element("Platform")
            };
        }

        static int[] Frame(Viewport viewport)
        {
            var size = new Size(480, 360);
            viewport.Measure(size);
            viewport.Arrange(new Rect(size));
            viewport.UpdateLayout();
            var target = new RenderTargetBitmap(480, 360, 96, 96, PixelFormats.Pbgra32);
            target.Render(viewport);
            return Storage.Pixels(target);
        }

        static void Focus(string root)
        {
            string path = System.IO.Path.Combine(root, "scene-focus");
            MapProject.Create(path, "Focus", 1, 60);
            var doc = MapProject.Open(path, 1);
            if (doc.Session == null)
                new ProjectSession(doc);
            doc.Zoom = 1;
            doc.Edit(d =>
            {
                d.Layers.First(l => l.Role == "Background").Cels[0] = Enumerable.Repeat(Ui.Rgb("888888"), d.Size).ToArray();
                d.Texts[MovingPlatformPlan.PathName] = "<MovingPlatforms version='1'><Motion id='swing' axis='vertical' distance='-32'/>" + "<Profile id='track' motion='swing'/><Platform id='one' profile='track' screen='1' rect='8,60,56,24'/>" + "<Platform id='two' profile='track' screen='1' rect='108,60,56,24'/></MovingPlatforms>";
            });
            var view = new Viewport
            {
                Changed = delegate
                {
                },
                Status = delegate
                {
                }
            };
            view.Set(doc);
            view.Placement = "Inspect";
            var baseline = Frame(view);
            var before = doc.Data;
            var one = view.Objects.Single(o => o.Id == "one");
            var two = view.Objects.Single(o => o.Id == "two");
            view.Select(one, false);
            view.Select(two, true);
            Check(view.HandleObjectFocus(Key.Enter), "focus a selection");
            view.Select(one, false);
            Check(view.HandleObjectFocus(Key.Enter) && view.Inspectable.Single().Id == "one", "nested focus filters hit testing");
            var focused = Frame(view);
            Check((focused[200] & 255) < (baseline[200] & 255), "background dims in focus");
            Check((focused[70 * 480 + 18] & 255) > (focused[70 * 480 + 118] & 255), "dim only unrelated platforms");
            Check(view.HandleObjectFocus(Key.Escape) && view.Selected.Single().Id == "one" && view.Inspectable.Count() == 2, "exit nested focus");
            Check(view.HandleObjectFocus(Key.Escape) && view.Selected.Count == 2 && !view.InObjectFocus, "restore group selection");
            Check(Frame(view)[200] == baseline[200] && before == doc.Data, "focus changes no document state");
            view.HandleObjectFocus(Key.Enter);
            view.Select(one, false);
            Check(view.Nudge(3, 0), "move selected placement in focus");
            Frame(view);
            Check(view.HandleObjectFocus(Key.Escape) && view.Selected.Count == 2 && view.Selected.All(view.Objects.Contains), "resolve current instances after an edit");
            var platforms = MovingPlatformPlan.Parse(doc.Data.Texts[MovingPlatformPlan.PathName], 1).Platforms;
            Check(platforms[0].Parts[0].X == 11 && platforms[1].Parts[0].X == 108, "leaving focus retains only the intended change");
            view.HandleObjectFocus(Key.Enter);
            view.Placement = "";
            Check(!view.InObjectFocus && !view.HandleObjectFocus(Key.Enter), "paint tools don't retain scene focus");
        }

        static void Resources(string root)
        {
            string path = Path.Combine(root, "scene-resources");
            MapProject.Create(path, "Assets", 2, 60);
            var doc = MapProject.Open(path, 1);
            if (doc.Session == null)
                new ProjectSession(doc);
            const string gate = "props/textures/gate.png";
            var sheet = new Drawing(12, 8);
            var image = new Document(sheet, null)
            {
                SheetSource = new NativeObject
                {
                    Name = "gate",
                    Image = doc.Project.FileAt(gate),
                    Columns = 1,
                    Rows = 1
                }
            };
            image.Edit(d => d.Write()[0] = Ui.Rgb("#66bbff"));
            doc.Edit(d =>
            {
                d.Texts[doc.Project.Props] = "<PropCollection><Props><PropData><type>gate</type>" + "<Position><X>10</X><Y>20</Y></Position></PropData></Props></PropCollection>";
                d.Texts[MapProject.Scene] = "<MappingSettings version='1'><Assets><Asset id='door' path='" + gate + "'/></Assets><Components><Component id='panel' kind='sprite'><Value name='asset' value='door'/>" + "<Value name='screen' value='2'/></Component></Components></MappingSettings>";
            });
            var index = new AssetCatalog(doc, new[] { image });
            index.Scan(CancellationToken.None);
            Check(index.Filter("gate TEXTURES", false).Single() == gate, "incremental search includes unsaved sheet");
            Check(index.Items[gate].Any(u => u.Room == 1 && u.Key != null) && index.Items[gate].Any(u => u.Room == 2 && u.Name.StartsWith("panel ")), "usage from draft props and MME");
            index.Star(gate);
            Check(index.Filter("", true).Single() == gate && new AssetCatalog(doc, new[] { image }).Favorites.Contains(gate), "favorite filter and persistence");
            var preview = new PreviewTextures().Sheet(doc, image.SheetSource.Image, 0xffffff, p => image);
            Check(Storage.Pixels(preview)[0] == Ui.Rgb("#66bbff"), "sheet preview uses unsaved pixels");
            Check(!File.Exists(doc.Project.FileAt(gate)), "no writes during asset lookup");
        }

        static void SceneLayers(string root)
        {
            string path = Path.Combine(root, "scene-planes");
            MapProject.Create(path, "Planes", 2, 60);
            Action<string, string> save = (relative, text) => Files.Text(Path.Combine(path, relative), text);
            Action<string, string> image = (relative, color) =>
            {
                var name = Path.Combine(path, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(name));
                File.WriteAllBytes(name, Storage.Png(8, 8, Enumerable.Repeat(Ui.Rgb(color), 64).ToArray()));
            };
            save(MapContent.People + "lines/wise_quotes.xml", MapContent.NewPerson("wise", false, 1, 1, 1).ToString());
            save(MapContent.People + "merchant/baker_quotes.xml", MapContent.NewPerson("baker", true, 2, 1, 1).ToString());
            save(MapContent.Ravens + "blue.ravset", MapContent.Raven(1, "blue").ToString());
            save(MapContent.Messages + "letter.xml", MapContent.Message(1).ToString());
            save("props/worlditems/worlditems.xml", "<WorldItems><items><WorldItemState><screen>1</screen><item>GoldRing</item><_x>100</_x><_y>50</_y></WorldItemState></items></WorldItems>");
            save("props/hidden_walls/hidden_wall1.xml", "<HiddenWalls><RaymanData><texture_name>secret</texture_name><Position><X>70</X><Y>40</Y></Position></RaymanData></HiddenWalls>");
            save("props/prop1.xml", "<PropCollection><Props><PropData><type>gate</type><Position><X>10</X><Y>20</Y></Position></PropData></Props></PropCollection>");
            save("screens/scrolling/scroll1.xml", "<ScrollingImage><foreground>true</foreground><layers><Layer><texture>wind</texture><position>90</position></Layer></layers></ScrollingImage>");
            save("particles/weather.xml", "<WeatherEffect><weathers><Weather><screens><int>1</int></screens><name>rain</name><fps>2</fps><foreground>true</foreground></Weather></weathers></WeatherEffect>");
            save("gui/earthquake_settings.xml", "<EarthquakeSettings><screens><int>1</int></screens></EarthquakeSettings>");
            image(MapContent.People + "wise.png", "44ffee");
            image(MapContent.People + "baker.png", "ffaabb");
            image(MapContent.Ravens + "blue.png", "0099ff");
            image("props/worlditems/gold_ring.png", "ffff00");
            image("props/hidden_walls/textures/secret.png", "ffaa00");
            image("props/textures/gate.png", "ee1144");
            image("screens/scrolling/textures/wind.png", "aabbcc");
            image("particles/rain/01.png", "0000ff");
            image("particles/rain/02.png", "ff0000");
            var doc = MapProject.Open(path, 1);
            doc.Edit(d =>
            {
                d.Texts[MovingPlatformPlan.PathName] = "<MovingPlatforms version='1'><Motion id='swing' axis='vertical' distance='-32'/><Profile id='track' motion='swing'/><Platform id='one' profile='track' screen='1' rect='8,60,56,8'><Part rect='64,60,8,8'/></Platform></MovingPlatforms>";
                d.Texts[MapProject.Scene] = "<MappingSettings version='1'><Screen number='1'><Prop id='front' type='gate' layer='foreground'/><Sound id='fall' position='30,50'/></Screen></MappingSettings>";
            });
            var before = new Dictionary<string, string>(doc.Data.Texts);
            var scene = new ScenePreview(doc);
            var clock = new PreviewClock();
            clock.Enter(1);
            var textures = new PreviewTextures();
            Func<int[]> draw = () =>
            {
                var visual = new DrawingVisual();
                using (var c = visual.RenderOpen())
                    scene.Draw(c, (g, role) => {}, textures, null, clock, Rect.Empty, false, new Vector(), true);
                var target = new RenderTargetBitmap(480, 360, 96, 96, PixelFormats.Pbgra32);
                target.Render(visual);
                return Storage.Pixels(target);
            };
            var layers = scene.LayerItems.ToList();
            Check(layers.Any(l => l.Category == "Props" && l.Role == "Foreground") && layers.Count(l => l.Category == "Scrolling images") == 2, "Native layer override and inherited scrolling passes");
            Check(layers.Any(l => l.Category == "Hidden walls") && layers.Any(l => l.Category == "World items") && scene.Sounds.Count() == 1, "Native and MME objects share the layer tree");
            Check(layers.Any(l => l.Category == "Weather" && l.Role == "Foreground") && layers.Any(l => l.Category == "Screen shake"), "Room effects");
            Check(draw()[160 * 480 + 120] == Ui.Rgb("0000ff"), "First weather frame");
            clock.Now = .5;
            Check(draw()[160 * 480 + 120] == Ui.Rgb("ff0000"), "Weather timing");
            var gate = layers.Single(l => l.Category == "Props");
            var npc = layers.Single(l => l.Category == "NPCs");
            var raven = layers.Single(l => l.Category == "Ravens");
            var message = layers.Single(l => l.Category == "Messages");
            var ring = layers.Single(l => l.Category == "World items");
            Check(!raven.Item.Bounds.IsEmpty && message.Item.Bounds == new Rect(216, 284, 48, 36), "Raven sheet and anchored message trigger");
            Check(!npc.Item.CanRemove && !raven.Item.CanRemove && !message.Item.CanRemove && gate.Item.CanRemove, "Removing a placement cannot orphan an actor document");
            Check(npc.Item.Bounds == new Rect(236, 292, 8, 8), "NPC feet anchor");
            Check(layers.Single(l => l.Category == "Moving platforms").Item.Bounds.Width == 64, "Platform parts share one placement");
            scene.LayerVisible = l => l.Category != "Weather" && l.Category != "Audio" && l.Role != "Background";
            Check(draw()[21 * 480 + 11 + (int)ScenePreview.QuakeOffset(clock.Now)] == Ui.Rgb("ee1144") && !scene.Sounds.Any(), "Shake moves the image while hidden audio is silent");
            Check(scene.IsVisible(layers.First(l => l.Category == "Scrolling images").Item), "Scrolling image still visible in the foreground");
            scene.LayerVisible = l => l.Category != "Weather" && l.Category != "Screen shake";
            Check(draw()[21 * 480 + 10] == Ui.Rgb("ee1144"), "Disable shake");
            scene.LayerVisible = l => l.Key != gate.Key && l.Category != "Weather" && l.Category != "Screen shake";
            Check(draw()[21 * 480 + 10] == 0 && !scene.IsVisible(gate.Item) && gate.Item.Bounds.IsEmpty, "Hidden placement has no pixels or pick bounds");
            Check(doc.Data.Texts.Count == before.Count && before.All(p => doc.Data.Texts[p.Key] == p.Value), "Filters leave source files untouched");
            doc.Edit(d => d.Texts[MapProject.Scene] = "<MappingSettings version='1'><Components><Component id='default' kind='weather'><Value name='visible' value='true'/></Component></Components><Screen number='1'><Weather visible='false'/></Screen></MappingSettings>");
            scene = new ScenePreview(doc, scene);
            Check(draw()[160 * 480 + 120] == 0 && scene.LayerItems.Count(l => l.Category == "Weather") == 1, "The room weather controller overrides the map default without creating another pass");
            doc.Undo(false);
            doc.Edit(d =>
            {
                var moved = new HashSet<XElement>();
                foreach (var actor in new[] { npc, raven, message, ring }) actor.Item.Move(d, 1, 2, moved);
            });
            Func<SceneLayerItem, XElement> xml = l => MapProject.Parse(doc.Data.Texts[l.Item.Source]).Root;
            Check(MapContent.Number(xml(npc), "position/X") == 241 && MapContent.Number(xml(raven), "positions/RavenPosition/position/Y") == 202 &&
                MapContent.Number(xml(message), "hitbox/X") == 241 && MapContent.Number(xml(message), "text_anchor/Y") == 272 &&
                MapContent.Number(xml(ring), "items/WorldItemState/_x") == 101, "Native object coordinates move independently of their selectors");
            var other = doc.Session.Room(2);
            var second = new ScenePreview(other);
            Check(second.LayerItems.Any(l => l.Category == "Merchants") && !second.LayerItems.Any(l => l.Category == "NPCs" || l.Category == "Weather" || l.Category == "Screen shake"), "Room-specific actors and effects");
            var merchant = second.LayerItems.Single(l => l.Category == "Merchants").Item;
            Check(!merchant.CanRemove, "A merchant needs its nested settings");
            other.Edit(d => merchant.Move(d, 4, 5, new HashSet<XElement>()));
            Check(MapContent.Number(MapProject.Parse(other.Data.Texts[merchant.Source]).Root, "settings/position/Y") == 305, "Merchant location belongs to nested settings");
            doc.Edit(d =>
            {
                d.Texts[MovingPlatformPlan.PathName] = MovingPlatformPlan.DefaultText;
                d.Current = d.Layers.FindIndex(l => l.Role == "Collision");
                d.Write()[16 * 480 + 8] = Ui.Rgb("D060A0");
            });
            var painted = new ScenePreview(doc);
            Check(painted.LayerItems.Single(l => l.Category == "Moving platforms").Item == null, "A painted platform is toggled by layer and edited as terrain");
            doc.Edit(d => d.Write()[16 * 480 + 8] = 0);
            Check(!painted.Matches(doc.Data) && !new ScenePreview(doc, painted).LayerItems.Any(l => l.Category == "Moving platforms"), "Erasing a painted platform invalidates the preview");
            doc.Edit(d => d.Texts[MovingPlatformPlan.PathName] = "<MovingPlatforms version='1'><Motion id='swing' axis='vertical' distance='32'/><Profile id='track' motion='swing' texture='props/textures/gate.png'/><Platform id='top' profile='track' screen='2' rect='8,344,8,8'/></MovingPlatforms>");
            scene = new ScenePreview(doc);
            scene.LayerVisible = l => l.Category == "Moving platforms";
            Check(draw()[15 * 480 + 12] == Ui.Rgb("ee1144") && !scene.Items.Any(i => i.Id == "top"), "A moving platform can enter from the room above without duplicating editable XML");
        }

        public static void Run(string root)
        {
            SceneLayers(root);
            Focus(root);
            Resources(root);
            var fields = new SceneFields();
            fields.Field("Mode", "once|loop");
            Check(fields.Read("Mode") == "once", "controller playback default");
            fields.Reset();
            fields.Field("ID", "gate");
            Check(fields.Read("Mode") == "" && fields.Read("ID") == "gate", "irrelevant field removed");
            var d = new Drawing(480, 360);
            d.Add("Collision", "Collision");
            d.Texts[MapProject.Scene] = "<MappingSettings version='1'/>";
            d.Texts[MovingPlatformPlan.PathName] = "<MovingPlatforms version='1'><Motion id='swing' axis='vertical' distance='-32' wait='0.5'/>" + "<Profile id='track' motion='swing'/><Platform id='carrier' screen='2' profile='track' rect='8,60,32,8'>" + "<Part rect='40,60,8,8'/></Platform></MovingPlatforms>";
            var map = new MapProject
            {
                Root = root,
                Images = root,
                Screen = 2,
                Count = 2,
                Step = 1
            };
            var doc = new Document(d, null)
            {
                Project = map
            };
            new ProjectSession(doc);
            var lift = Platform(d);
            var path = new ObjectPath(lift);
            Check(path.Hit(new Point(24, 32), 2) == 1, "motion handle in room coordinates");
            doc.Edit(next => path.Edit(next, 2, 1, new Vector(15, 2)));
            var moved = MovingPlatformPlan.Parse(doc.Data.Texts[lift.Source], 2).Motions["swing"];
            Check(moved.Points[1].Position.X == 15 && moved.Points[1].Position.Y == -30 && moved.Points[1].Wait == .5, "axis converted to path without losing wait");
            var changed = new ObjectPath(Platform(doc.Data));
            doc.Edit(next => changed.Edit(next, 2, 2, new Vector(12, 0)));
            Check(new ObjectPath(Platform(doc.Data)).Points.Length == 3, "append waypoint");
            doc.Undo(false);
            doc.Undo(false);
            Check(doc.Data.Texts[lift.Source] == d.Texts[lift.Source], "one undo per path edit");
            doc.Edit(next => lift.Move(next, 3, -2, new HashSet<XElement>()));
            var parts = MovingPlatformPlan.Parse(doc.Data.Texts[lift.Source], 2).Platforms.Single().Parts;
            Check(parts[0].X == 11 && parts[1].X == 43 && parts[1].Y == 58, "all platform parts move together");
            var gate = new NativeObject
            {
                Screen = 2,
                Kind = "Prop",
                Name = "gate",
                Position = "80,16",
                Index = 1
            };
            doc.Edit(next => ObjectActions.OnEnter(map, next, gate, null));
            var node = MapProject.Parse(doc.Data.Texts[MapProject.Scene]).Descendants("Prop").Single();
            Check((string)node.Attribute("type") == "gate" && (int)node.Parent.Attribute("number") == 2 && (string)node.Attribute("startOn") == "screenEnter" && (string)node.Attribute("playback") == "once", "one-click native gate");
            var controller = new CanvasObject
            {
                Element = node,
                Source = MapProject.Scene
            };
            const string propFile = "props/prop2.xml";
            var prop = XElement.Parse("<Props><PropData><type>gate</type><Position><X>80</X><Y>16</Y></Position></PropData></Props>");
            var placement = new CanvasObject
            {
                Element = prop.Element("PropData"),
                Source = propFile,
                Selector = controller
            };
            var adjusted = new XElement(placement.Element);
            adjusted.Element("Position").SetElementValue("X", 120);
            doc.Edit(next =>
            {
                next.Texts[propFile] = prop.ToString();
                placement.Replace(next, adjusted);
            });
            Check((string)MapProject.Parse(doc.Data.Texts[MapProject.Scene]).Descendants("Prop").Single().Attribute("position") == "120,16", "linked selector follows inspector");
            doc.Undo(false);
            doc.Edit(next =>
            {
                var existing = new XElement(node);
                existing.SetAttributeValue("playback", "manual");
                existing.SetAttributeValue("layer", "foreground");
                existing.SetAttributeValue("frame", "2");
                controller.Replace(next, existing);
                var selector = new CanvasObject
                {
                    Element = MapProject.Parse(next.Texts[MapProject.Scene]).Descendants("Prop").Single(),
                    Source = MapProject.Scene
                };
                ObjectActions.OnEnter(map, next, gate, selector);
            });
            var replay = MapProject.Parse(doc.Data.Texts[MapProject.Scene]).Descendants("Prop").Single();
            Check((string)replay.Attribute("playback") == "once" && (string)replay.Attribute("layer") == "foreground" && replay.Attribute("frame") == null, "existing controller keeps layer and releases manual frame");
            lift.Bounds = new Rect(10, 10, 40, 40);
            controller.Bounds = new Rect(12, 12, 10, 10);
            var items = new[]
            {
                controller,
                lift
            };
            Check(ObjectActions.Hit(items, new Point(15, 15), null, false) == controller && ObjectActions.Hit(items, new Point(15, 15), controller, true) == lift && ObjectActions.Hit(items, new Point(15, 15), lift, true) == controller, "cycle overlapping objects");
            var recipe = ScenePreview.RecipeLibrary.First(e => (string)e.Attribute("id") == "planet");
            doc.Edit(next => Shell.AddInstance(next, recipe, "orb", name => name == "screen" ? "2" : name == "position" ? "50,60" : (string)recipe.Element("Parameters").Elements().First(p => (string)p.Attribute("name") == name).Attribute("default")));
            var instance = MapProject.Parse(doc.Data.Texts[MapProject.Scene]).Root.Element("Instances").Element("Instance");
            Check(SceneObject.Field(instance, "position") == "50,60" && SceneObject.Field(instance, "screen") == "2", "recipe parameters");
            doc.Edit(next => Shell.AddInstance(next, recipe, "sky", name => name == "screen" ? "1-2,2" : (string)recipe.Element("Parameters").Elements().First(p => (string)p.Attribute("name") == name).Attribute("default"), 2));
            var instances = MapProject.Parse(doc.Data.Texts[MapProject.Scene]).Root.Element("Instances").Elements("Instance");
            Check(instances.Select(e => (string)e.Attribute("id")).SequenceEqual(new[] { "orb", "sky_1", "sky_2" }), "screen ranges keep unique per-room IDs");
        }
    }
}
