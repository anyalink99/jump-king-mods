using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WorldsmithExtension.Studio
{
    internal static class Checks
    {
        static void Check(bool ok, string label)
        {
            if (!ok)
                throw new InvalidOperationException(label);
        }

        internal static string ProviderFixture(string root, string project)
        {
            string manifest = Path.Combine(root, "projects", project, "project.toml");
            if (File.Exists(manifest) && File.Exists(Path.Combine(root, "scripts", "studio_provider.py")) &&
                File.Exists(Path.Combine(root, ".venv", "Scripts", "python.exe")))
                return manifest;
            Console.WriteLine("[SKIP] Local provider fixture unavailable · " + project);
            return null;
        }

        [STAThread]
        static int Main(string[] args)
        {
            // leave room for the alternate cache root even in a nested release export
            string runId = Guid.NewGuid().ToString("N").Substring(0, 12);
            string root = Path.Combine(Path.GetFullPath(args[0]), (args.Length == 5 ? "timing-" : "session-") + runId);
            Directory.CreateDirectory(root);
            try
            {
                Storage.Home = Path.Combine(root, "home");
                if (args.Length == 5) return PlayBenchmark.Run(root,args[2],args[3],Int32.Parse(args[4]));
                LinkChecks.Run(root);
                ArtworkChecks.Run();
                TilesetChecks.Run();
                MapContentChecks.Run();
                LayoutToolChecks.Run(root);
                LayerChecks.Run(root);
                ContentChecks.Run(root);
                DeliveryChecks.Run(root);
                PlayImageChecks.Run(root);
                BuildEstimateChecks.Run(root);
                CacheChecks.Run(root);
                ArtistChecks.Run(root);
                ExchangeChecks.Run(root);
                ObjectChecks.Run(root);
                Delivery(root);
                SurfaceChecks.Run(root);
                CanvasChecks.Run(root);
                var d = new Drawing(20, 36);
                var doc = new Document(d, null);
                var pen = new Raster
                {
                    Color = Ui.Rgb("ffe569")
                };
                doc.Edit(s =>
                {
                    pen.Start(s, null, 1);
                    Raster.Line(1, 1, 16, 16, pen.Brush);
                    s.InsertFrame(2);
                });
                doc.Edit(s =>
                {
                    pen.Start(s, null, 1);
                    pen.Brush(0, 0);
                });
                Check(doc.Data.Layer.Cels[0][0] == pen.Color, "linked edit");
                doc.Undo(false);
                Check(doc.Data.Pixels[0] == 0 && doc.Data.Pixels[21] == pen.Color, "undo linked cel");
                doc.Undo(true);
                d = doc.Data;
                d.Add("Glass", "");
                d.Write()[17] = Ui.Rgb("7733bbff");
                d.Times[1] = 180;
                d.Tags[1] = "Loop";
                var saved = Storage.Decode(Storage.Encode(d));
                Check(saved.Layers[0].Cels[0] == saved.Layers[0].Cels[1] && saved.Art(1).SequenceEqual(d.Art(1)), "drawing round trip");
                var indexed = new Drawing(2, 2);
                indexed.Palette.Add(pen.Color);
                indexed.Palette.Add(pen.Color);
                indexed.ColorMode(true);
                var swatch = new Raster
                {
                    Color = pen.Color,
                    Swatch = 2
                };
                swatch.Start(indexed, null, 1);
                swatch.Brush(0, 0);
                indexed.Layer.Mask = new[]
                {
                    true,
                    false,
                    false,
                    false
                };
                indexed = Storage.Decode(Storage.Encode(indexed));
                indexed.Palette[2] = -1;
                Check(indexed.Indexed && indexed.Pixels[0] == 2 && indexed.Art(0)[0] == -1 && indexed.Layer.Mask[0], "equal color indices and mask survive");
                indexed.ColorMode(false);
                Check(indexed.Pixels[0] == -1, "expand indexed");
                var ase = Path.Combine(root, "lamp.aseprite");
                File.WriteAllBytes(ase, Ase.Write(d));
                var sprite = Ase.Read(ase);
                Check(sprite.Tags[1] == "Loop" && sprite.Art(1).SequenceEqual(d.Art(1)) && sprite.Times[1] == 180, "ASE round trip");
                string gif = Path.Combine(root, "lamp.gif");
                File.WriteAllBytes(gif, Animation.Gif(d));
                var imported = Animation.Gif(gif);
                Check(imported.Count == 2 && imported.Times[1] == 180, "GIF frames and timing");
                byte[] json;
                var path = Path.Combine(root, "lamp.png");
                File.WriteAllBytes(path, Animation.Sheet(d, 2, 0, out json));
                Check(Animation.Split(Storage.Open(path), 2, 1).Art(1).SequenceEqual(d.Art(1)), "sheet");
                string map = Path.Combine(root, "map");
                MapProject.Create(map, "Map", 6, 60);
                var room = MapProject.Open(map, 2);
                var project = room.Project;
                Check(project.Count == 6 && project.Step == 8, "room layout");
                room.Edit(s =>
                {
                    s.Current = s.Layers.Count - 1;
                    pen.Start(s, null, 8);
                    pen.Brush(9, 9);
                    MapProject.Texture(s, "Brick", 1, -1, -1, -1);
                    project.SceneEdit(s, a => a.Place(2, "Light", 160, 80, 224, 80, null));
                    project.SceneEdit(s, a => a.CopyTo(2, new[] { 0 }, 3));
                });
                project.Save(room);
                var check = MapProject.Open(map, 2);
                Check(check.Data.Layers.Last().Cels[0][15 * 480 + 15] == pen.Color, "aligned terrain");
                Check(check.Data.Art(0)[10 * 480 + 10] == -1, "surface");
                Check(MapProject.Open(map, 1).Data.Layers.Last().Cels[0][15 * 480 + 15] != pen.Color, "adjacent room untouched");
                Check(ScenePlacements.Items(check.Data.Texts[MapProject.Scene], 3).Length == 1, "scene copy");
                d.Times[1] = d.Times[0];
                Shell.InstallProp(d, check, "lamp", 181, 84);
                string stagedProp = check.Project.FileAt("props/textures/lamp.png");
                Check(check.Data.Files.ContainsKey(stagedProp) && !File.Exists(stagedProp), "new prop is a draft");
                check.Undo(false);
                Check(!check.Dirty && !File.Exists(stagedProp), "undo prop with sheet and placements");
                check.Undo(true);
                check.Session.Save();
                check = MapProject.Open(map, 2);
                Check(check.Project.Objects.Single().Frames == 2, "native sheet");
                var pixels = Path.Combine(root, "pixels");
                MapProject.Create(pixels, "Fine", 3, 480);
                var px = MapProject.Open(pixels, 3);
                Check(px.Project.Step == 1, "level+");
                px.Edit(s =>
                {
                    s.Texts[MapProject.Slopes] = "<CollisionShapes version=\"1\"><Slope color=\"#FA79BE\" source=\"#00FFFF\" shape=\"TopRight\" /></CollisionShapes>";
                    s.Current = s.Layers.Count - 1;
                    var slope = new Raster
                    {
                        Color = Ui.Rgb("FA79BE")
                    };
                    slope.Start(s, null, 1);
                    slope.Brush(17, 21);
                });
                px.Project.Save(px);
                var result = MapProject.Open(pixels, 3).Data.Layers.Last().Cels[0];
                Check(result[21 * 480 + 17] == Ui.Rgb("FA79BE") && result[21 * 480 + 18] != Ui.Rgb("FA79BE"), "pixel collision write");
                var id = Guid.NewGuid().ToString("N");
                var pending = Path.Combine(Storage.Home, "Pending", id);
                var victim = Path.Combine(root, "changed.txt");
                var backup = victim + "." + id + ".bak";
                File.WriteAllText(backup, "old");
                File.WriteAllText(victim, "new");
                File.WriteAllText(pending, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new[] { new[] { victim, Storage.Hash(backup), Storage.Hash(victim), victim + "." + id + ".tmp", backup } }));
                Storage.Recover();
                Check(File.ReadAllText(victim) == "old" && !File.Exists(pending), "recover interrupted transaction");
                var guard = new Document(new Drawing(2, 2), path);
                File.AppendAllText(path, "changed");
                bool conflict = false;
                try
                {
                    Storage.Save(guard, new Dictionary<string, byte[]> { { path, new byte[0] } });
                }
                catch (IOException)
                {
                    conflict = true;
                }

                Check(conflict && File.ReadAllText(path).EndsWith("changed"), "external change guard");
                var app = new Application();
                var shell = new Shell();
                app.MainWindow = shell;
                var author=new Shell();
                author.CheckAuthoring(root,args[1]);
                author.Close();
                var veto = new Shell();
                System.ComponentModel.CancelEventHandler cancel = (sender, e) => e.Cancel = true;
                veto.Closing += cancel;
                veto.CloseForRestart("pending");
                Check(veto.RestartPackage == null, "cancelled close keeps Studio running");
                veto.Closing -= cancel;
                veto.Close();
                Check(veto.RestartPackage == null, "later close doesn't restart a cancelled session");
                shell.Run("New layer");
                shell.Run("Duplicate frame");
                shell.Run("Linked frame");
                shell.Run("Undo");
                shell.Run("Redo");
                Check(shell.Doc.Data.Count == 3, "timeline commands");
                shell.Doc.Edit(s =>
                {
                    var draw = new Raster
                    {
                        Color = Ui.Rgb("20344A")
                    };
                    s.Current = 0;
                    draw.Start(s, null, 1);
                    draw.Tool = "Rectangle";
                    draw.Shape(0, 0, 63, 63, true);
                    draw.Color = Ui.Rgb("284057");
                    draw.Shape(0, 47, 63, 63, true);
                    draw.Color = Ui.Rgb("112133");
                    draw.Shape(17, 48, 46, 50, true);
                    s.Current = 1;
                    draw.Start(s, null, 1);
                    draw.Color = Ui.Rgb("F4BE61");
                    draw.Tool = "Ellipse";
                    draw.Shape(26, 9, 37, 22, false);
                    draw.Tool = "Rectangle";
                    draw.Color = Ui.Rgb("112133");
                    draw.Shape(21, 21, 42, 46, true);
                    draw.Color = Ui.Rgb("D38448");
                    draw.Shape(23, 20, 40, 44, true);
                    draw.Color = Ui.Rgb("FFDA76");
                    draw.Shape(25, 23, 38, 42, true);
                    draw.Color = Ui.Rgb("FFF2A5");
                    draw.Shape(28, 27, 35, 39, true);
                    draw.Color = Ui.Rgb("462A31");
                    draw.Shape(21, 19, 42, 22, true);
                    draw.Shape(21, 43, 42, 46, true);
                    draw.Color = Ui.Rgb("EBA956");
                    draw.Shape(22, 19, 41, 20, true);
                    draw.Shape(22, 43, 41, 44, true);
                    draw.Shape(25, 16, 38, 18, true);
                    draw.Shape(29, 14, 34, 15, true);
                    draw.Color = Ui.Rgb("884C36");
                    draw.Shape(31, 23, 32, 42, true);
                    draw.Shape(25, 32, 38, 33, true);
                    s.Layer.Name = "Lantern";
                    s.Layers[0].Name = "Backdrop";
                    s.Tags[2] = "Glow";
                });
                Render(shell, Path.Combine(args[0], "sprite.png"));
                shell.Open(map, 2);
                shell.Run("Light");
                Render(shell, Path.Combine(args[0], "room.png"));
                shell.CheckDraft(root);
                if (args.Length > 2)
                {
                    shell.LocalWorkspace(root, args[1], args[0]);
                    string worker = Path.Combine(args[1], "build", "worldsmith-extension", "PORTABLE", "WorldsmithExtension.Worker.exe");
                    if (File.Exists(worker))
                        foreach (string sourceMap in new[]
                        {
                            map,
                            pixels
                        }

                        )
                        {
                            string output = Path.Combine(root, Path.GetFileName(sourceMap) + "-build", "content");
                            WorkerProcess.Run(worker, "--build " + WorkerProcess.Quote(sourceMap) + " " + WorkerProcess.Quote(output), root, line =>
                            {
                            }, "Studio sample build");
                            Check(File.Exists(Path.Combine(output, "level.xnb")) && !Directory.Exists(Path.Combine(output, ".worldsmith-extension")), "staged build");
                        }

                    string manifest = ProviderFixture(args[1], "mega-mapping-showcase");
                    if (manifest != null)
                    {
                        Check(Shell.ProviderRequest(manifest, "geometry", new { }).Contains("garden_step"), "desktop geometry bridge");
                        Check(Shell.ProviderRequest(manifest, "metadata", new { }).Contains("spawn"), "desktop metadata bridge");
                        string source = Path.Combine(Path.GetDirectoryName(manifest), "scene", MapProject.Scene), hash = Storage.Hash(source);
                        shell.Open(manifest, 1);
                        Check(shell.Doc.Project.Provider && shell.Doc.Project.Xml.Count > 4, "provider includes");
                        shell.CheckProviderRecovery();
                        shell.Run("Light");
                        Render(shell, Path.Combine(args[0], "showcase.png"));
                        Check(Storage.Hash(source) == hash, "provider open only");
                    }
                }

                Console.WriteLine("[OK] Studio raster, animation, formats, project edits and offscreen shell");
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                return 1;
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        static void Delivery(string sandbox)
        {
            string root = Path.Combine(sandbox, "delivery"), stage = Path.Combine(sandbox, "snapshot");
            string game = Path.Combine(sandbox, "game"), track = "audio/background/wind.xnb";
            MapProject.Create(root, "Delivery", 3, 60);
            var map = MapProject.Open(root, 2).Project;
            string native = Path.Combine(game, track), receipt = map.FileAt(".worldsmith-extension/assets.json");
            Directory.CreateDirectory(Path.GetDirectoryName(native));
            Directory.CreateDirectory(Path.GetDirectoryName(receipt));
            File.WriteAllBytes(native, new byte[] { 88, 78, 66, 119, 5, 0, 10, 0, 0, 0 });
            File.WriteAllText(receipt, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new { format = 1, project = "test", version = "1.0.0", assets = new[] { new { path = track, owner = "game", sha256 = Files.Hash(native) } } }));
            string settings = "audio/background/data/values.xml", before = Files.Fingerprint(root);
            var drafts = new Dictionary<string, byte[]>();
            drafts[map.FileAt(settings)] = System.Text.Encoding.UTF8.GetBytes("<AmbienceSaveValues><sections><AmbienceSave><screens>3</screens><ambience>" + "<Ambience><name>wind</name></Ambience></ambience></AmbienceSave></sections></AmbienceSaveValues>");
            var assets = new List<BuildInputs.Dependency>();
            BuildInputs.Freeze(map, drafts, stage, game, assets, line =>
            {
            }, System.Threading.CancellationToken.None);
            bool missing = false;
            try
            {
                BuildAudit.Audio(stage, 3, line =>
                {
                });
            }
            catch (BuildIssue issue)
            {
                int start, length;
                string text = File.ReadAllText(Path.Combine(stage, settings));
                missing = issue.Room == 1 && issue.Relative == settings && issue.Line == 1 && issue.Column > 1 && issue.Element == "name" && issue.Locate(text, out start, out length) && text.Substring(start, length) == "wind";
            }

            Check(missing, "missing ambience identifies file and first room");
            assets.Single().Restore(stage);
            BuildAudit.Audio(stage, 3, line =>
            {
            });
            BuildAudit.Spawn(stage, 3, 2, 240, 120, line =>
            {
            });
            var point = Files.Xml(Path.Combine(stage, "level_settings.xml")).Root.Element("About").Element("StartData").Element("Position");
            Check((int)point.Element("X") == 231 && (int)point.Element("Y") == -266, "temporary room-relative spawn");
            Check(before == Files.Fingerprint(root) && !File.Exists(map.FileAt(track)), "draft stayed out of source");
            File.AppendAllText(native, "changed");
            bool stale = false;
            try
            {
                assets.Single().Restore(Path.Combine(sandbox, "stale"));
            }
            catch (BuildIssue)
            {
                stale = true;
            }

            Check(stale, "different dependency revision rejected");
            string mapXml = Path.Combine(stage, MapProject.Scene);
            var log = new List<string>();
            var token = System.Threading.CancellationToken.None;
            MapRequirements.Audit(stage, null, null, true, log.Add, token);
            File.WriteAllText(mapXml, "<MappingSettings version='1'>\n  <Include src='lights.xml'/>\n</MappingSettings>");
            bool located = false;
            try
            {
                MapRequirements.Audit(stage, null, null, true, log.Add, token);
            }
            catch (BuildIssue issue)
            {
                located = issue.Relative == MapProject.Scene && issue.Line == 2 && issue.Element == "Include";
            }

            Check(located, "missing include identifies exact source element");
            File.WriteAllText(Path.Combine(stage, "lights.xml"), "<MappingFragment version='1'/>");
            bool needsMods = false;
            try
            {
                MapRequirements.Audit(stage, null, null, true, log.Add, token);
            }
            catch (BuildIssue issue)
            {
                needsMods = issue.Message.Contains("JK Runtime") && issue.Message.Contains("Mega Mapping Expansion");
            }

            Check(needsMods, "play checks MME and runtime dependencies");
            MapRequirements.Audit(stage, null, null, false, log.Add, token);
            string output = Path.Combine(sandbox, "tested-export");
            string payload = Path.Combine(stage, "audio");
            string hash = Files.ContentFingerprint(payload);
            bool cancelled = false;
            try
            {
                PreparedMap.Export(payload, output, hash, new System.Threading.CancellationToken(true));
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }

            Check(cancelled && !Directory.Exists(output), "cancelled build doesn't publish a partial folder");
            bool changed = false;
            try
            {
                PreparedMap.Export(payload, output, "unrelated", token);
            }
            catch (IOException)
            {
                changed = true;
            }

            Check(changed && !Directory.Exists(output) && !Directory.GetDirectories(sandbox, ".studio-*").Any(), "failed export rolls back");
            PreparedMap.Export(payload, output, hash, token);
            Check(hash == Files.ContentFingerprint(output), "verified export");
        }

        static void Render(Shell shell, string file)
        {
            var control = (FrameworkElement)shell.Content;
            control.Measure(new Size(1330, 820));
            control.Arrange(new Rect(0, 0, 1330, 820));
            control.UpdateLayout();
            shell.View.Fit();
            shell.Update();
            control.UpdateLayout();
            var bitmap = new RenderTargetBitmap(1330, 820, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(control);
            File.WriteAllBytes(file, Storage.Png(1330, 820, Storage.Pixels(bitmap)));
        }
    }
}
