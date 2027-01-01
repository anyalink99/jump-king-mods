using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Diagnostics;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        static void Expect(bool condition, string name)
        {
            if (!condition)
                throw new InvalidOperationException(name);
        }

        static void Mark(Document doc, int x, int y, int color)
        {
            doc.Edit(d =>
            {
                d.Current = d.Layers.FindIndex(p => p.Role == "Collision");
                var raster = new Raster
                {
                    Color = color
                };
                raster.Start(d, null, doc.Project.Step);
                raster.Dot(x, y, color);
            });
        }

        static void CheckRecoveryReservation(Document first, Document second)
        {
            string one = Storage.Hash(first.Recovery), two = Storage.Hash(second.Recovery);
            var snapshots = new Dictionary<string, Drawing>
            {
                {first.Recovery, new Drawing(12, 12)},
                {second.Recovery, new Drawing(16, 16)}
            };
            Action refused = () =>
            {
                bool rejected = false;
                try { Storage.Checkpoints(snapshots); }
                catch (IOException) { rejected = true; }
                Expect(rejected && Storage.Hash(first.Recovery) == one && Storage.Hash(second.Recovery) == two,
                    "failed checkpoint preserves the prior room set");
                Expect(!Directory.EnumerateFiles(Path.Combine(Storage.Home, "Pending")).Any() &&
                    !Directory.EnumerateFiles(Path.GetDirectoryName(first.Recovery)).Any(f => f.EndsWith(".tmp") || f.EndsWith(".bak")),
                    "failed recovery leaves no save staging");
            };
            using (StudioBudget.Lock(Storage.Home, System.Threading.CancellationToken.None, true)) refused();
            using (File.OpenRead(second.Recovery)) refused();
        }

        void CheckpointNow(bool blocked = false)
        {
            var pump = new DispatcherFrame();
            Exception failure = null;
            Dispatcher.BeginInvoke(new Action(async () =>
            {
                try
                {
                    await RequestCheckpoint();
                    Expect(!writingRecovery && (recoveryWarning != null) == blocked,
                        "checkpoint completion " + recoveryWarning + " " + status.Text);
                }
                catch (Exception error) { failure = error; }
                finally { pump.Continue = false; }
            }));
            Dispatcher.PushFrame(pump);
            if (failure != null) throw failure;
        }

        void CheckRoomQueue(ProjectSession session)
        {
            var frame = new DispatcherFrame();
            Exception failure = null;
            Dispatcher.BeginInvoke(new Action(async () =>
            {
                try
                {
                    bool selected = true;
                    var first = session.ReadRoom(4, () => selected);
                    var last = session.ReadRoom(5, () => true);
                    selected = false;
                    await Task.WhenAll(first, last);
                    Expect(first.Result == null && !session.Loaded.Any(d => d.Project.Screen == 4), "discard obsolete room decode");
                    Expect(last.Result == session.Room(5) && Doc.Project.Screen == 1, "attach newest result without changing focus");
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    frame.Continue = false;
                }
            }));
            Dispatcher.PushFrame(frame);
            if (failure != null)
                throw failure;
        }

        internal void CheckDraft(string root)
        {
            string initialXml = "<Map><Lights><Light id='one' x='0'/></Lights></Map>";
            string added = initialXml.Replace("<Light id", "<Light id='two'/><Light id");
            string outside = initialXml.Replace("x='0'", "x='4'").Replace("</Lights>", "<!--keep--><Light id='three'/></Lights>");
            var combined = MapProject.MergeText(initialXml, added, outside, "lights");
            var undone = MapProject.MergeText(added, initialXml, combined, "lights");
            Expect(XNode.DeepEquals(MapProject.Parse(combined), MapProject.Parse(outside.Replace("<Light id='one'", "<Light id='two'/><Light id='one'"))) && XNode.DeepEquals(MapProject.Parse(undone), MapProject.Parse(outside)), "merge keyed additions without losing external edits or comments");
            bool conflict = false;
            try
            {
                MapProject.MergeText(initialXml, "<Map><Lights/></Map>", outside, "lights");
            }
            catch (IOException)
            {
                conflict = true;
            }

            Expect(conflict, "reject deletion of modified object");
            string path = Path.Combine(root, "workspace");
            MapProject.Create(path, "Workspace", 5, 60);
            Open(path, 1);
            var a = new Drawing(480, 360);
            var b = a.Snapshot();
            b.Write()[0] = 765;
            b.Pixels[1] = 10;
            b.Pixels[479] = 9;
            var delta = new RoomDelta(a, b);
            var diff = RoomDelta.Metadata(a);
            delta.Replay(b, diff, false);
            Expect(diff.Same(a) && delta.Bytes < 128, "sparse undo with two runs");
            var external = diff.Snapshot();
            external.Write()[3] = 55;
            var redone = RoomDelta.Metadata(b);
            delta.Replay(external, redone, true);
            Expect(redone.Pixels[0] == 765 && redone.Pixels[3] == 55 && redone.Pixels[479] == 9, "redo retains independent pixels");
            int initial = docs.Count;
            var first = Doc;
            var session = Doc.Session;
            CheckRoomQueue(session);
            var high = new[]
            {
                "HighGravityBlockMod"
            };
            var overlap = BuildMods.Owners(Ui.Rgb("800000"));
            var installed = new Dictionary<string, Version>
            {
                {
                    "HighGravityBlockMod",
                    new Version(1, 2)
                }
            };
            var mods = XElement.Parse("<MapMods version='1'><Mod assembly='HighGravityBlockMod' minVersion='1.3'/></MapMods>");
            Expect(ProviderStatus("High gravity", high, installed, mods) == "Unavailable" && ProviderStatus("High gravity", high, installed, null) == "Known", "block provider version");
            Expect(ProviderStatus("High gravity", overlap, installed, null) == "Conflict" && ProviderStatus("", new string[0], null, null) == "Unassigned", "registry conflicts and unknown RGB");
            var reserved = new int[]
            {
                Ui.Rgb("9C30A0")
            };
            int color = RoomAlias(reserved);
            Expect(!reserved.Contains(color) && TerrainInk.Describe(color) == "Unknown", "exclude known and occupied codes");
            string atlas = Doc.Project.CollisionPath;
            string baseline = Storage.Hash(atlas);
            int black = Ui.Rgb("000000"), cyan = Ui.Rgb("00FFFF");
            Mode("Terrain");
            Paint.Color = cyan;
            Paint.Tool = "Line";
            Mode("Draw");
            Mode("Terrain");
            Expect(Paint.Color == cyan && Paint.Tool == "Line" && !Doc.Dirty, "independent brush state");
            Doc.Edit(d => d.Write());
            Expect(!Doc.Dirty && session.Revision == 0, "empty stroke");
            Mark(Doc, 16, 16, black);
            Screen(2);
            var second = Doc;
            Mark(Doc, 8, 8, cyan);
            Doc.Edit(d => Doc.Project.SceneEdit(d, scene => scene.Place(2, "Light", 160, 80, 224, 80, null)));
            Screen(3);
            Expect(D.Texts[MapProject.Scene] == first.Data.Texts[MapProject.Scene], "XML shares a draft across rooms");
            var snapshot = DraftFiles();
            Expect(snapshot.Count == 2 && snapshot.ContainsKey(atlas) && Storage.Hash(atlas) == baseline, "project snapshot without source writes");
            using (StudioBudget.Lock(Storage.Home, System.Threading.CancellationToken.None, true)) CheckpointNow(true);
            Expect(Doc.Dirty && !File.Exists(first.Recovery) && !File.Exists(second.Recovery), "busy storage keeps changes in memory");
            CheckpointNow();
            CheckRecoveryReservation(first, second);
            var copies = session.Changed.Select(d => Storage.Open(d.Recovery)).ToArray();
            Expect(copies.Length == 2, "shared changes use one checkpoint owner");
            Screen(1);
            Expect(docs.Count == initial && Doc == first, "one tab per project");
            Undo(false);
            Undo(false);
            Undo(false);
            Expect(!Doc.Dirty, "undo across screens");
            Undo(true);
            Undo(true);
            Undo(true);
            Undo(false);
            Undo(false);
            Undo(false);
            RestoreBatch(copies);
            Expect(DraftFiles().Keys.All(snapshot.ContainsKey) && DraftFiles().Count == 2, "group recovery");
            Undo(false);
            Expect(!first.Dirty, "undo grouped recovery");
            Undo(true);
            first.Project.Save(first);
            Expect(!Doc.Dirty && !second.LocalDirty, "save one baseline");
            var read = MapProject.Open(path, 1);
            Expect(read.Data.Layers.Last().Cels[0][16 * 480 + 16] == black && read.Session.Room(2).Data.Layers.Last().Cels[0][8 * 480 + 8] == cyan, "one atlas includes two rooms");
            first.Undo(false);
            Expect(first.Dirty, "undo after saving");
            first.Undo(true);
            Expect(!first.Dirty, "redo to saved state");
            var other = MapProject.Open(path, 1);
            string metadata = "level_settings.xml";
            first.Edit(d => d.Texts[metadata] = d.Texts[metadata].Replace("<title>Workspace</title>", "<title>Title</title>"));
            other.Edit(d => d.Texts[metadata] = d.Texts[metadata].Replace("<X>231</X>", "<X>209</X>"));
            other.Session.Save();
            first.Session.Save();
            first.Undo(false);
            Expect(first.Data.Texts[metadata].Contains("<X>209</X>") && first.Data.Texts[metadata].Contains("<title>Workspace</title>"), "rebase unrelated XML fields");
            first.Undo(true);
            Expect(!first.Dirty, "redo after field rebase");
            Mark(first, 24, 24, cyan);
            Mark(other, 32, 32, black);
            other.Project.Save(other);
            first.Project.Save(first);
            var merged = MapProject.Open(path, 1);
            Expect(merged.Data.Layers.Last().Cels[0][32 * 480 + 32] == black && merged.Data.Layers.Last().Cels[0][24 * 480 + 24] == cyan, "merge independent terrain cells");
            Mark(merged, 64, 64, black);
            Mark(first, 64, 64, cyan);
            merged.Project.Save(merged);
            bool collision = false;
            try
            {
                first.Project.Save(first);
            }
            catch (IOException)
            {
                collision = true;
            }

            Expect(collision && first.Dirty, "overlapping terrain retained");
            first.Undo(false);
            Console.WriteLine("[OK] shared project, no-op, draft, grouped atlas, undo and cell conflicts");
        }

        internal void CheckProviderRecovery()
        {
            string key = "@provider/geometry", manifest = Doc.Project.Manifest;
            var source = json.Deserialize<Dictionary<string, object>>(ProviderRequest(manifest, "geometry", new { }));
            string file = (string)source["file"], hash = Storage.Hash(file);
            var values = json.Deserialize<List<Dictionary<string, object>>>(json.Serialize(source["value"]));
            values[0]["id"] = "draft_pool_volume";
            var input = new
            {
                revision = source["revision"],
                prepare = values
            };
            var result = json.Deserialize<Dictionary<string, object>>(ProviderRequest(manifest, "geometry", input));
            Doc.Watch(file);
            Doc.Project.ProviderInfo.Patches[file] = key;
            Doc.Saved.Texts[key] = Doc.Data.Texts[key] = json.Serialize(source["value"]);
            Doc.Saved.Files[file] = Doc.Data.Files[file] = File.ReadAllBytes(file);
            Doc.Edit(d =>
            {
                d.Texts[key] = json.Serialize(values);
                d.Files[file] = Convert.FromBase64String((string)result["bytes"]);
            });
            CheckpointNow();
            var recovery = Storage.Open(Doc.Recovery);
            Doc.Undo(false);
            Expect(!Doc.Dirty, "provider undo before recovery");
            var corrupt = recovery.Snapshot();
            corrupt.Texts["@studio/file/" + file] = "dGVzdA==";
            bool rejected = false;
            try
            {
                RestoreBatch(new[] { corrupt });
            }
            catch (IOException)
            {
                rejected = true;
            }

            Expect(rejected && !Doc.Dirty, "unverified provider bytes rejected");
            RestoreBatch(new[] { recovery });
            Expect(Doc.Dirty && Doc.Data.Texts[key].Contains("draft_pool_volume") && Convert.ToBase64String(Doc.Data.Files[file]) == (string)result["bytes"], "verified provider recovery");
            Doc.Undo(false);
            Expect(!Doc.Dirty && Storage.Hash(file) == hash, "provider recovery undo");
            Console.WriteLine("[OK] validated provider checkpoint and rejected altered patch");
        }

        static string WorkspaceFixture(string root)
        {
            // two ledges are enough to exercise the same 31F jump on a clean checkout
            string path = Path.Combine(root, "navigation");
            MapProject.Create(path, "Navigation", 155, 60);
            var room = MapProject.Open(path, 48);
            room.Edit(d =>
            {
                d.Current = d.Layers.FindIndex(p => p.Role == "Collision");
                var snow = new Raster { Tool = "Rectangle", Color = Ui.Rgb("FFFF00") };
                snow.Start(d, null, room.Project.Step);
                snow.Shape(104, 200, 151, 215, true);
                snow.Shape(304, 272, 367, 287, true);
            });
            room.Project.Save(room);
            return path;
        }

        internal void LocalWorkspace(string root, string repo, string output)
        {
            string campaign = Path.Combine(repo, "build", "campaign-spire", "EDITABLE_SOURCE");
            bool original = File.Exists(Path.Combine(campaign, "level_settings.xml"));
            if (!original) campaign = WorkspaceFixture(root);
            var clock = Stopwatch.StartNew();
            {
                Open(campaign, 48);
                long cold = clock.ElapsedMilliseconds;
                var session = Doc.Session;
                int count = docs.Count;
                Expect(Doc.Project.Count == 155 && navigator.Items.Count == 155, "all campaign rooms");
                string initial = Storage.Hash(Doc.Project.CollisionPath);
                var frame = (FrameworkElement)Content;
                Action<string, int, int> render = (file, w, h) =>
                {
                    frame.Measure(new Size(w, h));
                    frame.Arrange(new Rect(0, 0, w, h));
                    frame.UpdateLayout();
                    var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(frame);
                    File.WriteAllBytes(Path.Combine(output, file + ".png"), Storage.Png(w, h, Storage.Pixels(bitmap)));
                };
                render("campaign", 1366, 768);
                CheckDesk(render, original ? "29–32" : "29–35");
                foreach (int w in new[]
                {
                    1366,
                    1920,
                    2560
                }

                )
                    foreach (double dpi in new[]
                    {
                        1.0,
                        1.25,
                        1.5,
                        2.0
                    }

                    )
                    {
                        double width = Math.Floor(w / dpi), height = Math.Floor((w == 1366 ? 768 : w == 1920 ? 1080 : 1440) / dpi);
                        frame.Measure(new Size(width, height));
                        frame.Arrange(new Rect(0, 0, width, height));
                        frame.UpdateLayout();
                        Expect(View.ActualWidth >= 230 && View.ActualHeight >= 100, "working area under scale " + dpi);
                    }

                Mode("Terrain");
                BlockLibrary();
                render("blocks", 1366, 768);
                CloseDock();
                Mode("Draw");
                render("narrow", 683, 384);
                Run("Switch sidebar");
                frame.UpdateLayout();
                Expect(navigator.ActualWidth > 0 && browser.Visibility == Visibility.Visible && right.Parent != null && work.ColumnDefinitions[4].ActualWidth == 0, "compact room list");
                Run("Switch sidebar");
                Run("Mirror panels");
                Panels();
                frame.UpdateLayout();
                Expect(View.ActualWidth >= 680, "compact canvas focus");
                Panels();
                navWidth = 217;
                inspectorWidth = 280;
                WriteLayout();
                Run("Reset layout");
                ReadLayout();
                Expect(mirrored && navWidth == 217 && inspectorWidth == 280, "panel preferences");
                Run("Reset layout");
                SaveKeys(KeysPath);
                var backup = hotkeys.Count;
                hotkeys.Clear();
                ReadKeys(KeysPath);
                Expect(hotkeys.Count == backup && hotkeys[CanonicalKey("shift+ctrl+tab")] == "Previous tab", "shortcut profile");
                Run("Previous tab");
                Run("Next tab");
                Expect(Doc.Session == session, "tab cycle");
                render("campaign", 1366, 768);
                foreach (int n in new[]
                {
                    1,
                    73,
                    155,
                    48
                }

                )
                {
                    navigator.ScrollIntoView(navigator.Items[n - 1]);
                    frame.UpdateLayout();
                    Expect(navigator.ItemContainerGenerator.ContainerFromIndex(n - 1) != null && Doc.Project.Screen == 48, "independent navigator scroll " + n);
                }

                foreach (int n in new[]
                {
                    41,
                    38,
                    48
                }

                )
                    Screen(n);
                clock.Restart();
                Screen(41);
                Screen(48);
                clock.Stop();
                Console.WriteLine("[OK] 155 rooms, cold " + cold + " ms, two warm switches " + clock.ElapsedMilliseconds + " ms");
                Expect(!Doc.Dirty && Doc.Session == session && docs.Count == count && initial == Storage.Hash(Doc.Project.CollisionPath), "navigation is read-only");
                var watch = Doc.Session.Loaded.SelectMany(d => d.Revisions).GroupBy(k => k.Key).ToDictionary(k => k.Key, k => k.First().Value);
                var snapshot = Doc.Data;
                foreach (int room in new[]
                {
                    48,
                    41
                }

                )
                {
                    Screen(room);
                    Doc.Edit(d =>
                    {
                        d.Current = d.Layers.FindIndex(p => p.Role == "Midground");
                        d.Write()[17] ^= 0x14321;
                    });
                }

                var sheet = new Drawing(8, 8);
                sheet.Pixels[2] = Ui.Rgb("FF0000");
                InstallProp(sheet, Doc, "studioFixture", 230, 87);
                Screen(48);
                Expect(D.Texts[Doc.Project.Settings].Contains("studioFixture"), "shared sheet reaches active room");
                for (int action = 0; action < 3; action++)
                    Undo(false);
                Screen(48);
                Expect(D.Same(snapshot) && !Doc.Dirty && watch.All(k => k.Value == Storage.Hash(k.Key)) && !File.Exists(Doc.Project.FileAt("props/textures/studioFixture.png")), "campaign undo and source hashes");
                AudioPane();
                Expect(monitor.IsMuted && monitor.Volume == 0, "audio starts muted");
                CloseDock();
                Mode("Terrain");
                View.Seam(49);
                render("seam", 1920, 1080);
                Compare(41, false);
                render("horizontal", 1366, 768);
                Compare(41, true);
                render("vertical", 2560, 1440);
                LayoutView("Single");
                View.Fit();
                render("collision", 1366, 768);
                View.Fit();
                Update();
                render("collision", 1366, 768);
            }

            string big = Path.Combine(root, "large");
            MapProject.Create(big, "Tall", 4096, 60);
            Open(big, 1);
            Expect(navigator.Items.Count == 4096, "4096 rows");
            var large = Doc.Session;
            clock.Restart();
            for (int i = 1; i <= 53; i++)
                large.Room(i * 77);
            Screen(4096);
            var control = (FrameworkElement)Content;
            control.Measure(new Size(1366, 768));
            control.Arrange(new Rect(0, 0, 1366, 768));
            control.UpdateLayout();
            navigator.ScrollIntoView(navigator.Items[4095]);
            control.UpdateLayout();
            Expect(navigator.ItemContainerGenerator.ContainerFromIndex(4095) != null && large.Loaded.Count() < 43, "large world bounded cache");
            clock.Stop();
            Console.WriteLine("[OK] 4096 rows, 54 jumps " + clock.ElapsedMilliseconds + " ms, retained " + large.Loaded.Count() + " rooms, managed " + GC.GetTotalMemory(true) / 1048576 + " MiB");
            var timings = new List<double>();
            for (int i = 0; i < 32; i++)
            {
                View.Zoom(i % 2 == 0 ? 1 : 2, new Point(200, 150));
                var watch = Stopwatch.StartNew();
                Mark(Doc, 16 + i % 4 * 8, 24, Ui.Rgb("000000"));
                watch.Stop();
                timings.Add(watch.Elapsed.TotalMilliseconds);
                Undo(false);
            }

            Expect(!Doc.Dirty, "large project undo");
            CloseTab(Doc);
            Expect(Doc.Session != large, "close large map");
            timings.Sort();
            Console.WriteLine("[OK] collision gesture through commit, median {0:F2} ms, p95 {1:F2} ms, process peak {2} MiB", timings[15], timings[30], Process.GetCurrentProcess().PeakWorkingSet64 / 1048576);
            // Palace-specific provider UI was removed from public Worldsmith Studio
        }
    }
}
