using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal static class DeliveryChecks
    {
        static void Check(bool ok, string step)
        {
            if (!ok)
                throw new InvalidOperationException(step);
        }

        static BuildIssue Failure(Action check)
        {
            try
            {
                check();
            }
            catch (BuildIssue issue)
            {
                return issue;
            }

            throw new InvalidOperationException("Expected a build issue.");
        }

        internal static void Run(string root)
        {
            var log = new List<string>();
            var token = CancellationToken.None;
            string source = Path.Combine(root, "requirements");
            string item = Path.Combine(root, "1234");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(item);
            var assembly = typeof(DeliveryChecks).Assembly;
            string name = assembly.GetName().Name;
            File.Copy(assembly.Location, Path.Combine(item, name + ".dll"));
            using (var image = new System.Drawing.Bitmap(60, 45))
            {
                image.SetPixel(0, 0, System.Drawing.Color.FromArgb(128, 0, 0));
                image.Save(Path.Combine(source, "visual_level.png"), System.Drawing.Imaging.ImageFormat.Png);
            }

            Check(BuildMods.Recognized(source, token).Contains("HighGravityBlockMod"), "Recognize an optional third-party block provider.");
            var mods = XElement.Parse("<MapMods version='1'>\n<Mod assembly='" + name + "' workshop='1234'>\n" + "<Resource path='tune.xml'/>\n<Resource path='sky.xnb' optional='true'/></Mod>\n" + "<Mod assembly='Weather' optional='true'/></MapMods>", LoadOptions.SetLineInfo);
            BuildMods.Validate(mods);
            var inactive = Failure(() => MapRequirements.Audit(source, null, null, true, log.Add, token, mods, new HashSet<string>()));
            Check(inactive.Relative == BuildMods.FileName && inactive.Line == 2, "Unsubscribed item can't satisfy Play.");
            var subscriptions = new HashSet<string>
            {
                item.Replace('\\', '/') + "/"
            };
            MapRequirements.Audit(source, null, null, true, log.Add, token, mods, subscriptions);
            Check(log.Any(line => line.Contains("Optional Weather")), "Report missing optional mods.");
            mods.Element("Mod").SetAttributeValue("minVersion", "9000.0");
            Failure(() => MapRequirements.Audit(source, null, null, true, log.Add, token, mods, subscriptions));
            Check(Failure(() => BuildMods.Resources(mods, source, log.Add)).Line == 3, "Select a missing resource.");
            File.WriteAllText(Path.Combine(source, "tune.xml"), "<Audio/>");
            BuildMods.Resources(mods, source, log.Add);
            Check(log.Any(line => line.Contains("sky.xnb")), "Report missing optional resources.");
            mods.Element("Mod").Element("Resource").SetAttributeValue("path", "../escape");
            Failure(() => BuildMods.Validate(mods));
            var dir = Path.Combine(source, "audio", "background", "data");
            Directory.CreateDirectory(dir);
            string xml = "<Sections>\n<AmbienceSave><screens>1</screens>\n<Ambience><name>fire</name></Ambience>\n" + "<Ambience><name>wind</name></Ambience></AmbienceSave></Sections>";
            File.WriteAllText(Path.Combine(dir, "values.xml"), xml);
            var missing = Failure(() => BuildAudit.Audio(source, 1, log.Add));
            int start, length;
            Check(missing.Line == 3 && missing.Related.Length == 1 && missing.Related[0].Room == 1 && missing.Related[0].Locate(xml, out start, out length) && xml.Substring(start, length) == "wind", "Multiple native diagnostics select the matching track.");
            var error = new WorkerProcessFailure("Compilation failed.", 1, "worker", "", root, "", @"audio\background\data\values.xml(4,8): invalid token");
            var issue = Failure(() => BuildIssue.FromCompiler(source, error, token));
            Check(issue.Line == 4 && issue.Column == 8 && issue.Relative == "audio/background/data/values.xml", "Locate compiler issue.");
            File.WriteAllText(Path.Combine(source, "mapping_settings.xml"), "<MappingSettings><Include src='lights.xml'/></MappingSettings>");
            File.WriteAllText(Path.Combine(source, "lights.xml"), "<MappingFragment version='1'>\n<Light id='lamp-12' screen='12'/>\n</MappingFragment>");
            var generic = new WorkerProcessFailure("Compilation failed.", 1, "worker", "", root, "", "InvalidDataException: Invalid radius for lamp-12\nMegaMapping scene validation failed.");
            var light = Failure(() => BuildIssue.FromCompiler(source, generic, token));
            Check(light.Relative == "lights.xml" && light.Line == 2 && light.Room == 12 && light.Element == "Light", "Find included MME object by ID.");
            Music(root);
            PrivatePlay(root);
            NativeDraft(root);
            PlacementAudit(root);
            LegacyAudio(root);
            // Legacy MME v1 scene review removed
            Cache(root);
            Workshop(root);
            Console.WriteLine("[OK] mod activation, resource ownership, native music, multiple diagnostics and source selection");
        }

        static void Reject(Action operation, string step)
        {
            try { operation(); }
            catch (IOException) { return; }
            throw new InvalidOperationException(step);
        }

        static void Cache(string root)
        {
            string folder = Path.Combine(root, "fast-tests");
            string stock = Path.Combine(root,"installed","Content","audio","background","cave.xnb");
            Directory.CreateDirectory(Path.GetDirectoryName(stock));
            File.WriteAllText(stock,"a");
            string savedHash = Files.RawHash(stock);
            var written = File.GetLastWriteTimeUtc(stock);
            using (var ledger = new BuildLedger(CancellationToken.None))
            {
                Check(Files.Hash(stock) == savedHash,"Read the stock track for the first map.");
                ledger.RememberAudio(folder);
            }
            using (var other = new BuildLedger(CancellationToken.None))
            {
                other.ReadAudio(folder);
                Check(Files.Hash(stock) == savedHash,"Read a shared audio index on another map.");
                if (new DriveInfo(Path.GetPathRoot(stock)).DriveFormat == "NTFS")
                    Check(other.Hits == 1,"Reuse a verified stock digest.");
                File.Delete(stock);
                File.WriteAllText(stock,"b");
                File.SetLastWriteTimeUtc(stock,written);
                Check(Files.Hash(stock) != savedHash,"Recheck a replaced stock track with unchanged length and timestamp.");
            }
            string source = Path.Combine(folder, "source"), content = Path.Combine(folder, "content");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(content);
            string file = Path.Combine(source, "room.xml"), duplicate = Path.Combine(content, "room.xml");
            File.WriteAllText(file, "A");
            string expected = Files.RawHash(file);
            using (var ledger = new BuildLedger(CancellationToken.None))
            {
                Check(Files.Hash(file) == expected && ledger.Copy(file, duplicate) == expected, "Copy retains the verified digest.");
                string parallel = Path.Combine(folder, "small.xml");
                ledger.CopySmall(new List<KeyValuePair<string,string>> { new KeyValuePair<string,string>(file, parallel) });
                Check(Files.RawHash(parallel) == expected && !BuildLedger.SharedFile(parallel), "Small snapshot files stay independent of the project.");
                string game = Path.Combine(folder, "session.xnb");
                Check(ledger.Copy(file, game) == expected && Files.RawHash(game) == expected, "Single private play file.");
                File.WriteAllText(game, "edited");
                Check(Files.RawHash(file) == expected, "Session edits must stay separate.");
                string a = Path.Combine(folder, "tests", "build-" + Guid.NewGuid().ToString("N"), "content");
                string b = Path.Combine(folder, "tests", "build-" + Guid.NewGuid().ToString("N"), "content");
                Directory.CreateDirectory(a);
                Directory.CreateDirectory(b);
                string one = Path.Combine(a, "loop.xnb"), two = Path.Combine(b, "loop.xnb");
                File.WriteAllText(one, "A");
                Check(!ledger.Share(one, game, expected) && !ledger.Share(one, two, "stale"), "Never alias a game file or a mismatched dependency.");
                if (ledger.Share(one, two, expected))
                {
                    string play = Path.Combine(folder, "play.xnb");
                    ledger.Copy(two, play);
                    Check(BuildLedger.SharedFile(two) && !BuildLedger.SharedFile(play), "A game copy must never alias the cache.");
                    File.WriteAllText(play, "test edit");
                    Check(Files.RawHash(two) == expected, "The immutable asset survived an edit to the private copy.");
                    Thread.Sleep(20);
                    File.WriteAllText(two, "changed");
                    Check(Files.Hash(one) != expected && Files.Hash(two) != expected, "Detect a shared cache file modified outside Studio.");
                    int hashed = ledger.Hashed;
                    ledger.Rotate(b, () => File.Delete(one));
                    Check(Files.Hash(two) == Files.RawHash(two) && ledger.Hashed == hashed, "Dropping an old link keeps the surviving verified digest.");
                    File.WriteAllText(two, "changed again");
                    Check(Files.Hash(two) == Files.RawHash(two) && ledger.Hashed > hashed, "Rotation must release the file and detect subsequent writes.");
                    Console.WriteLine("[OK] shared immutable XNBs and independent mutable files");
                }
                BuildReceipt.Save(source, content, Files.Fingerprint(source));
                ledger.Save(folder);
            }
            Check(BuildLedger.Current == null && Files.IndexedHash == null, "Publishing must never inherit a private digest scope.");
            var write = File.GetLastWriteTimeUtc(file);
            Thread.Sleep(20);
            File.WriteAllText(file, "B");
            File.SetLastWriteTimeUtc(file, write);
            using (var ledger = new BuildLedger(CancellationToken.None))
            {
                Check(ledger.Load(folder) && Files.Hash(file) != expected, "Detect same-size external edit with restored write time.");
                Reject(() => BuildReceipt.Validate(source, content), "Reject changed source.");
                File.WriteAllText(file, "A");
                File.WriteAllText(duplicate, "C");
                Reject(() => BuildReceipt.Validate(source, content), "Reject corrupt compiled file.");
                Check(Files.RawHash(file) == expected, "The session copy never aliases a project file.");
                File.WriteAllText(duplicate, "A");
                BuildReceipt.Validate(source, content);
            }
            File.AppendAllText(Path.Combine(folder, "files.idx"), "interrupted");
            using (var ledger = new BuildLedger(CancellationToken.None))
                Check(!ledger.Load(folder) && Files.Hash(file) == expected && ledger.Hashed == 1, "An incomplete index falls back to hashing.");
            using (var ledger = new BuildLedger(new CancellationToken(true)))
            {
                try { Files.Hash(file); throw new IOException("Cancellation was ignored."); }
                catch (OperationCanceledException) { }
            }
            PlayTrace.Event("Check", Path.Combine(root, "private", "test.xml") + " · token hidden", 20);
            string trace = PlayTrace.Read(20, 0);
            Check(trace.Contains("[local path]") && !trace.Contains("private") && !trace.Contains("hidden"), "Remove paths and session keys from traces.");
            Console.WriteLine("[OK] private digest scope, replaced inputs, corrupt copies, cancellation and trace privacy");
        }

        static void Workshop(string root)
        {
            Published(root);
            string folder = Path.Combine(root, "review");
            Directory.CreateDirectory(folder);
            var target = XElement.Parse("<Target id='123' app='1061090' owner='7' account='7' tags='Level,Hard' updated='55'/>");
            WorkshopIdentity.Verify(target, 123, new XElement(target));
            foreach (string key in new[] { "owner", "account", "app", "tags", "id", "updated" })
            {
                var swapped = new XElement(target);
                swapped.SetAttributeValue(key, 99);
                Reject(() => WorkshopIdentity.Verify(swapped, 123, target), "Refuse changed Workshop " + key);
            }
            string link = Path.Combine(root, "workshop.xml");
            File.WriteAllText(link, "<Workshop id='123'/>");
            WorkshopIdentity.Guard(link, 123);
            string prior = WorkshopIdentity.Revision(link);
            File.WriteAllText(link, "<Workshop id='123' revision='newer'/>");
            Reject(() => WorkshopIdentity.Guard(link, 123, prior), "A parallel update invalidates an older approval.");
            Reject(() => WorkshopIdentity.Guard(link, 0), "Cannot create another level for a linked project.");
            Reject(() => WorkshopIdentity.Guard(link, 999), "Cannot swap the linked level.");
            File.WriteAllText(Path.Combine(root, "workshop-pending.xml"), "<Workshop id='123'/>");
            Reject(() => WorkshopIdentity.Guard(link, 123), "A missing callback blocks a duplicate submission.");
            var token = CancellationToken.None;
            File.WriteAllText(Path.Combine(folder, "one.xml"), "a");
            File.WriteAllText(Path.Combine(folder, "two.xml"), "b");
            var before = BuildPackage.Inventory(folder, token);
            File.WriteAllText(Path.Combine(folder, "one.xml"), "x");
            File.Move(Path.Combine(folder, "two.xml"), Path.Combine(folder, "three.xml"));
            Reject(() => BuildPackage.Inventory(folder, token, "stale"), "Reject a changed Workshop package before review.");
            string diff = BuildPackage.Diff(before, BuildPackage.Inventory(folder, token));
            Check(diff.Contains("~  one.xml") && diff.Contains("−  two.xml") && diff.Contains("+  three.xml"), "Review all changes to the confirmed package.");
            foreach (string name in new[] { "StudioLive.jkmod", ".studio-live", "session.log", "replay.jkr", "run.sav", "workshop.xml" })
            {
                string path = Path.Combine(folder, name);
                File.WriteAllText(path, "private");
                Failure(() => BuildPackage.Inventory(folder, token));
                File.Delete(path);
            }
            Console.WriteLine("[OK] target ownership, changed destination, lost response, package diff and debug exclusions");
        }

        static void Published(string root)
        {
            var user = new XElement("Published", new XAttribute("app", 1061090), new XAttribute("account", 77));
            int i = 0;
            foreach (string kind in new[] { "Level", "Mod", "Set", "Skin" })
                user.Add(new WorkshopEntry { Id = (ulong)++i, Owner = 77, Title = "My " + kind, Category = kind,
                    Tags = WorkshopLibrary.TagsFor(kind), Visibility = 2 }.Encode());
            var listing = PublishedItems.Decode(user);
            Check(listing.Filter("All", "private").Count() == 4 && listing.Filter("Skin", "single").Single().Id == 4 &&
                listing.Filter("Set", "My").Single().Id == 3 && !listing.Filter("Level", "Mod").Any(), "category, tag and visibility filters");
            var invalid = new XElement(user);
            invalid.Add(new XElement(invalid.Elements().First()));
            Reject(() => PublishedItems.Decode(invalid), "a repeated page cannot replace the last complete library");
            Reject(() => WorkshopLibrary.TagsFor("Set", "Skin,Single"), "sets aren't single skins");
            Reject(() => WorkshopLibrary.TagsFor("Level", "Mod,Level"), "a level can't be retagged as a mod");
            var target = XElement.Parse("<Target id='2' account='77' owner='77' app='1061090' visibility='2' tags='Mod'><Title>My mod</Title></Target>");
            WorkshopIdentity.Verify(target, 2, null, "Mod");
            Reject(() => WorkshopIdentity.Verify(target, 2), "map upload must reject a mod");
            var project = Directory.CreateDirectory(Path.Combine(root, "linked-mod")).FullName;
            string receipt = PublishedItems.Receipt(project);
            Reject(() => PublishedItems.Link(project, receipt, target, 78, null), "the Steam account changed");
            PublishedItems.Link(project, receipt, target, 77, null);
            var library = PublishedItems.Library;
            library.Remember(listing.Entries, 77);
            library.Remember(new[] { new WorkshopEntry { Id = 9, Owner = 88, Title = "Other", Category = "Mod" } });
            library.Remember(listing.Filter("Mod", ""), 77);
            var local = PublishedItems.Read(null, true, new string[0], CancellationToken.None);
            Check(local.Entries.Count == 2 && local.Folder(2) == project && WorkshopIdentity.Linked(receipt) == 2,
                "refresh one Steam account without losing other accounts or saved folder links");
            Reject(() => PublishedItems.GuardFolder(project, 0), "a linked folder can't create a second private listing");
            string stage = Path.Combine(root, "workshop", Guid.NewGuid().ToString("N"));
            using (GeneratedHistory.WorkshopLease(stage))
            {
                Reject(() => GeneratedHistory.RemoveWorkshopStage(root, stage), "don't delete an active package");
                GeneratedHistory.RecoverWorkshopStages(root, DateTime.UtcNow.AddHours(2));
                Check(Directory.Exists(stage), "don't expire a live review");
            }
            GeneratedHistory.RecoverWorkshopStages(root, DateTime.UtcNow);
            Check(Directory.Exists(stage), "keep a recent review");
            GeneratedHistory.RecoverWorkshopStages(root, DateTime.UtcNow.AddHours(2));
            Check(!Directory.Exists(stage), "retire temporary upload package");
            Reject(() => GeneratedHistory.RemoveWorkshopStage(root, project), "never clean project folders like generated packages");
            Console.WriteLine("[OK] Published Workshop list, category and owner checks, saved folder links and staged upload lifetime");
        }

        static void Music(string root)
        {
            string game = Path.Combine(root, "music-game"), map = Path.Combine(root, "music-map");
            string events = Path.Combine(map, "audio", "music", "event_music");
            Directory.CreateDirectory(events);
            Directory.CreateDirectory(Path.Combine(game, "audio", "event_sfx"));
            Directory.CreateDirectory(Path.Combine(game, "audio", "music", "menu loop"));
            byte[] header =
            {
                88,
                78,
                66,
                119,
                5,
                0,
                10,
                0,
                0,
                0
            };
            foreach (var name in new[]
            {
                "menu loop/menu_intro",
                "opening theme",
                "ending",
                "ending2",
                "ending3"
            }

            )
                File.WriteAllBytes(Path.Combine(game, "audio", "music", name + ".xnb"), header);
            File.WriteAllBytes(Path.Combine(game, "audio", "event_sfx", "ding.xnb"), header);
            File.WriteAllText(Path.Combine(map, "level_settings.xml"), "<Settings><About/></Settings>");
            File.WriteAllText(Path.Combine(events, "events.xml"), "<Events><Event><screen>1</screen><song_name>ding</song_name></Event></Events>");
            Action validate = () => BuildAudit.Check(map, 1, line =>
            {
            }, CancellationToken.None, game);
            validate();
            File.WriteAllBytes(Path.Combine(events, "ding.xnb"), header);
            Check(Failure(validate).Relative.EndsWith("events.xml"), "Reject a duplicate game sound key.");
        }

        static void PrivatePlay(string root)
        {
            string tests = Path.Combine(root, "play-fixture", "tests");
            string folder = Path.Combine(tests, "build-" + Guid.NewGuid().ToString("N"));
            string stage = Path.Combine(folder, "play");
            string game = Path.Combine(root, "music-game");
            string content = Path.Combine(stage, "content");
            string source = Path.Combine(stage, "source");
            string settings = Path.Combine(content, "level_settings.xml");
            var token = CancellationToken.None;
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(Path.Combine(game, "audio", "background"));
            Directory.CreateDirectory(Path.Combine(content, "audio", "background", "data"));
            File.WriteAllText(Path.Combine(folder, "play-mode"), "1");
            File.WriteAllText(settings, "<Settings><About/></Settings>");
            File.WriteAllText(Path.Combine(content, "audio", "background", "data", "values.xml"),
                "<Sections><AmbienceSave><screens>1</screens><Ambience><name>Deep Roots</name></Ambience></AmbienceSave></Sections>");
            string input = Path.Combine(game, "audio", "background", "Deep Roots.xnb");
            File.WriteAllBytes(input, new byte[] { 88,78,66,119,5,0,10,0,0,0 });
            var dep = new BuildInputs.Dependency { Relative = "audio/background/Deep Roots.xnb", Origin = input, Hash = Files.RawHash(input) };
            Check(!PlayStage.Eligible(dep), "Workshop copies never qualify as installed game audio.");
            Check(!BuildInputs.Include(".studio-ambience") &&
                !PlayStage.Eligible(new BuildInputs.Dependency { Relative = "audio/music/Deep Roots.xnb", FromGame = true }) &&
                !PlayStage.Eligible(new BuildInputs.Dependency { Relative = "audio/background/Deep.Roots.xnb", FromGame = true }),
                "Only flat background sounds with unambiguous names can use game audio.");
            dep.FromGame = true;
            Check(PlayStage.Eligible(dep), "A game track with spaces can be read directly.");
            Check(PlayStage.Key("input", true, true) != PlayStage.Key("input", true, false) &&
                PlayStage.Key("input", true, true) != PlayStage.Key("input", false, false), "Private, direct and export builds have distinct receipts.");
            var names = PlayStage.Stock(content, new[] { dep }, token);
            Check(names.SetEquals(new[] { "Deep Roots.xnb" }), "Only verified stock files are listed.");
            BuildAudit.Check(content, 1, _ => { }, token, game, names);
            Failure(() => BuildAudit.Check(content, 1, _ => { }, token, game));
            PlayStage.Record(stage, content, names);
            PlayStage.Verify(stage, names);
            BuildReceipt.Save(source, content, Files.SourceFingerprint(source, token));
            PlayStage.RememberStart(stage, content);
            File.WriteAllText(settings, "<Settings><TemporarySpawn/></Settings>");
            File.WriteAllText(Path.Combine(stage, ".studio-live"), Guid.NewGuid().ToString("N"));
            string module = Path.Combine(content, "jk-runtime", "modules", "studio-live");
            Directory.CreateDirectory(module);
            File.WriteAllText(Path.Combine(module, "StudioLive.jkmod"), "temporary");
            Directory.CreateDirectory(Path.Combine(content, "Saves"));
            File.WriteAllText(Path.Combine(content, "Saves", "progress.sav"), "preserve");
            string handoff = Path.Combine(stage, PlayStage.Handoff);
            File.WriteAllText(handoff, Guid.NewGuid().ToString("N"));
            Check(PlayStage.Busy(tests), "Steam can still be launching after the editor releases its lease.");
            Reject(() => PlayStage.Reset(folder, token), "An orphaned launch keeps all its files.");
            Check(File.Exists(Path.Combine(module, "StudioLive.jkmod")), "Preserve the adapter during a pending launch.");
            File.SetLastWriteTimeUtc(handoff, DateTime.UtcNow.AddMinutes(-4));
            PlayStage.Reset(folder, token);
            BuildReceipt.Validate(source, content);
            Check(Directory.GetFiles(tests, "progress.sav", SearchOption.AllDirectories).Single().Contains("previous-"),
                "A new playtest keeps prior saves out of the working copy.");
            File.AppendAllText(Path.Combine(stage, ".studio-ambience"), "foreign.xnb");
            Reject(() => PlayStage.Verify(stage, names), "A changed audio list is not trusted.");
            File.WriteAllText(input, "stale");
            Failure(() => PlayStage.Stock(content, new[] { dep }, token));
            File.WriteAllText(Path.Combine(content, dep.Relative), "custom");
            Check(PlayStage.Stock(content, new[] { dep }, token).Count == 0, "A compiled override wins over the installed track.");
            Reject(() => BuildReceipt.Validate(source, content), "A changed test tree fails validation.");
            Console.WriteLine("[OK] private Play receipt, native audio allowlist, spawn reset and save isolation");
        }

        static void LegacyAudio(string root)
        {
            string package = Path.Combine(root, "legacy-audio"), source = Path.Combine(package, "EDITABLE_SOURCE");
            string export = Path.Combine(package, "UPLOAD_TO_WORKSHOP"), game = Path.Combine(package, "Game");
            string reports = Path.Combine(package, "REPORTS"), stage = Path.Combine(package, "frozen");
            const string settings = "level_settings.xml", ambience = "audio/background";
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(Path.Combine(game, ambience));
            Directory.CreateDirectory(Path.Combine(export, ambience));
            Directory.CreateDirectory(reports);
            File.WriteAllText(Path.Combine(source, settings), "<LevelSettings><About/></LevelSettings>");
            File.Copy(Path.Combine(source, settings), Path.Combine(export, settings));
            string expected = Files.RawHash(Path.Combine(source, settings));
            var json = new System.Web.Script.Serialization.JavaScriptSerializer();
            File.WriteAllText(Path.Combine(reports, "release.json"), json.Serialize(new
            {
                release_api = 2, ready = true, editable_source_dir = source, workshop_upload_dir = export,
                project = new { id = "fixture", name = "Fixture", version = "1" },
                files = new[] { new { path = settings, sha256 = expected } }
            }));
            for (int i = 0; i < 8; i++)
            {
                string path = Path.Combine(ambience, i + ".xnb");
                File.WriteAllText(Path.Combine(export, path), "test " + i);
                File.Copy(Path.Combine(export, path), Path.Combine(game, path));
            }
            var map = new MapProject { Root = source, Images = source, Count = 1 };
            var edits = new Dictionary<string,byte[]>();
            var token = CancellationToken.None;
            Func<bool,BuildSnapshot> capture = defer => BuildSnapshot.Capture(map, edits, typeof(DeliveryChecks).Assembly.Location,
                game, null, _ => { }, token, defer, defer);
            using (var ledger = new BuildLedger(token))
            {
                var cold = capture(true);
                var frozen = new List<BuildInputs.Dependency>();
                BuildInputs.Freeze(map, edits, stage, game, frozen, _ => { }, token, true);
                Check(cold.Deferred && frozen.Count == 8, "Legacy release has no usable key before verification.");
                Reject(() => cold.WithoutDrafts(null), "Cannot derive an overlay from an unverified export.");
                Reject(() => frozen.First().Restore(stage), "Cannot restore unverified audio.");
                Reject(() => cold.Verify(cold), "Can't accept an unverified manifest.");
                try { cold.FinishLegacy(frozen, new CancellationToken(true)); throw new IOException("Cancelled audio verification succeeded."); }
                catch (OperationCanceledException) { }
                cold.FinishLegacy(frozen, token);
                Check(!cold.Deferred && frozen.All(d => d.Hash == Files.RawHash(d.Origin)), "All files match the installed sounds.");
                cold.Verify(capture(false));
                var pending = capture(true);
                var track = pending.Dependencies.Last();
                DateTime stamp = File.GetLastWriteTimeUtc(track.Origin);
                Thread.Sleep(20);
                File.WriteAllText(track.Origin, "edit 0");
                File.SetLastWriteTimeUtc(track.Origin, stamp);
                Check(Failure(() => pending.FinishLegacy(frozen, token)).Relative == track.Relative && pending.Deferred,
                    "Reject changed game data even with the same byte count and restored modification time.");
                Failure(() => capture(false));
            }
            Console.WriteLine("[OK] deferred legacy audio, receipt equivalence, cancellation and changed installed files");
        }

        static void NativeDraft(string root)
        {
            string folder = Path.Combine(root, "xml-draft", "tests", "build-" + Guid.NewGuid().ToString("N"));
            string stage = Path.Combine(folder, "play"), source = Path.Combine(stage, "source"), content = Path.Combine(stage, "content");
            string level = Path.Combine(source, "level_settings.xml"), props = Path.Combine(source, "props", "prop1.xml");
            const string original = "<LevelSettings><About><Title>Original</Title></About></LevelSettings>";
            const string draft = "<LevelSettings><About><Title>Draft</Title></About></LevelSettings>";
            Directory.CreateDirectory(Path.Combine(source, "props"));
            Directory.CreateDirectory(Path.Combine(content, "props"));
            File.WriteAllText(level, original);
            File.WriteAllText(props, "<Props/>");
            File.Copy(level, Path.Combine(content, "level_settings.xml"));
            File.Copy(props, Path.Combine(content, "props", "prop1.xml"));
            using (var collision = new System.Drawing.Bitmap(60, 45))
                collision.Save(Path.Combine(source, "visual_level.png"), System.Drawing.Imaging.ImageFormat.Png);
            var token = CancellationToken.None;
            PlayStage.Record(stage, content, null);
            BuildReceipt.Save(source, content, Files.SourceFingerprint(source, token));
            var map = new MapProject { Root = source, Images = source, Count = 1 };
            Func<string,byte[]> bytes = System.Text.Encoding.UTF8.GetBytes;
            var edits = new Dictionary<string,byte[]>();
            Func<BuildSnapshot> capture = () => BuildSnapshot.Capture(map, edits, typeof(DeliveryChecks).Assembly.Location,
                null, null, _ => { }, token);
            string baseline = capture().Key;
            edits[level] = bytes(draft);
            edits[props] = bytes("<Props><PropData><type>missing</type></PropData></Props>");
            var overlay = PlayXml.Select(map, edits);
            var match = capture();
            Check(overlay.HasStart && overlay.Compatible(source, content, token) && match.Key != baseline &&
                match.WithoutDrafts(overlay.Paths) == baseline, "Only the covered draft entries are removed from a candidate key.");
            edits[Path.Combine(source, "mapping_settings.xml")] = bytes("<MappingSettings/>");
            Check(capture().WithoutDrafts(overlay.Paths) != baseline, "A changed scene must miss the native baseline.");
            edits.Remove(Path.Combine(source, "mapping_settings.xml"));
            try { overlay.Apply(stage, content, new CancellationToken(true)); throw new IOException("Cancelled XML was written."); }
            catch (OperationCanceledException) { }
            BuildReceipt.Validate(source, content);
            overlay.Apply(stage, content, token);
            Check(Failure(() => BuildAudit.Check(content, 1, _ => { }, token)).Room == 1, "Validate references in edited native XML.");
            PlayStage.Reset(folder, token);
            BuildReceipt.Validate(source, content);
            edits.Remove(props);
            var here = PlayXml.Select(map, edits);
            here.Apply(stage, content, token);
            BuildAudit.SpawnTo(source, content, 1, 1, 80, 120, _ => { }, true);
            Check(BuildAudit.Read(content, "level_settings.xml").Element("About").Element("Title").Value == "Draft" &&
                File.ReadAllText(level) == original, "Here uses the draft settings and leaves the source alone.");
            PlayStage.Reset(folder, token);
            BuildReceipt.Validate(source, content);
            edits[level] = bytes("<LevelSettings><Include src='scene.xml'/></LevelSettings>");
            Check(!PlayXml.Select(map, edits).Compatible(source, content, token), "Nested references use full preparation.");
            edits[level] = bytes("<broken");
            Failure(() => PlayXml.Select(map, edits).Compatible(source, content, token));
            BuildReceipt.Validate(source, content);
            Console.WriteLine("[OK] XML drafts, mixed inputs, validation, cancellation, position override and rollback");
        }

        static void PlacementAudit(string root)
        {
            string content = Path.Combine(root, "placement-audit");
            string scrolling = Path.Combine(content, "screens", "scrolling");
            string texture = Path.Combine(scrolling, "textures", "Mist");
            Directory.CreateDirectory(Path.GetDirectoryName(texture));
            File.WriteAllText(Path.Combine(content, "level_settings.xml"), "<Settings><About/></Settings>");
            File.WriteAllBytes(texture + ".xnb", new byte[] { 88,78,66,119,5,0,10,0,0,0 });
            using (var bitmap = new System.Drawing.Bitmap(3, 5))
                bitmap.Save(texture + ".png", System.Drawing.Imaging.ImageFormat.Png);
            Action<int,string,int> place = (room, name, columns) => File.WriteAllText(Path.Combine(scrolling, "scroll" + room + ".xml"),
                "<Layers><Layer><texture>" + name + "</texture><animation><sheet_cells><X>" + columns +
                "</X><Y>1</Y></sheet_cells></animation></Layer></Layers>");
            Action validate = () => BuildAudit.Check(content, 2, _ => { }, CancellationToken.None);
            place(1, "Mist", 3);
            place(2, "Mist", 4);
            Check(Failure(validate).Room == 2, "A shared sheet still needs each placement's own grid.");
            place(2, "mist", 1);
            Check(Failure(validate).Room == 2, "A cached texture name keeps exact case.");
            place(2, "Mist", 1);
            validate();
            Console.WriteLine("[OK] repeated sheet checks, per-placement dimensions and exact texture keys");
        }
    }
}
