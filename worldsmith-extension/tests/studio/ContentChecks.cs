using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace WorldsmithExtension.Studio
{
    internal static class ContentChecks
    {
        static void Expect(bool value, string reason)
        {
            if (!value) throw new InvalidOperationException(reason);
        }

        internal static void Run(string root)
        {
            string templates = ContentTools.Host();
            if (templates != null)
            foreach (string kind in new[] { "Skin", "Set", "Tileset", "Mod" })
            {
                if (kind == "Mod" && (PreparedMap.Game(AppDomain.CurrentDomain.BaseDirectory) == null ||
                    !Directory.EnumerateFiles(Path.Combine(templates,"Resources","Templates"),"JKWorldsmith.Templates.*.nupkg").Any())) continue;
                string dir = Directory.CreateDirectory(Path.Combine(root,"project-" + kind)).FullName;
                ContentTools.Create(dir, kind, "SampleMod", "Test");
                Expect(ContentTools.Category(dir) == kind, "Can't reopen a new " + kind);
                if (kind == "Mod")
                {
                    Expect(ModPackage.IsSourceProject(dir), "No project file");
                    Expect(File.ReadAllText(Path.Combine(dir,"ModEntry.cs")).Contains("Test.SampleMod"), "Wrong mod ID");
                    string project = Path.Combine(dir,"SampleMod.csproj");
                    Expect(ModPackage.StockProject(project), "The installed mod template needs the Windows compiler");
                    Files.Text(project, "<Project Sdk='Microsoft.NET.Sdk' />");
                    Expect(!ModPackage.StockProject(project), "SDK projects must keep their own toolchain");
                }
                else Files.Xml(Path.Combine(dir,ContentTools.Settings(kind)));
                try { ContentTools.Create(dir, kind, "Other", "Test"); throw new Exception("Template overwrote an existing project"); }
                catch (IOException) { }
            }
            Console.WriteLine("[OK] Project discovery, installed templates and overwrite protection");
            SharedSettings(root);
            PackageLayers(root);
            SavedInputs(root);
        }

        static void SharedSettings(string root)
        {
            string map = Path.Combine(root,"rooms");
            MapProject.Create(map,"Shared settings",4,60);
            var doc = MapProject.Open(map,2);
            var next = doc.Session.Room(3);
            string original = doc.Data.Texts[MapContent.Level];
            var xml = MapProject.Parse(original).Root;
            MapContent.Strings(xml,"Tags",new[] { "local" });
            string draft = MapContent.Rewrite(original,xml);
            doc.Edit(d => d.Texts[MapContent.Level] = draft);
            Expect(next.Data.Texts[MapContent.Level] == draft, "Shared settings didn't reach the other room");
            doc.Undo(false);
            Expect(!doc.Session.Dirty && next.Data.Texts[MapContent.Level] == original, "Undo didn't restore shared settings");
            doc.Undo(true);
            doc.Session.Save();
            Expect(MapProject.Open(map,4).Data.Texts[MapContent.Level] == draft, "Redo and save lost the map settings");
            Console.WriteLine("[OK] Shared map settings, room switching, undo, redo and saving");
        }

        static void PackageLayers(string root)
        {
            string dir = Directory.CreateDirectory(Path.Combine(root,"package-art")).FullName;
            string png = Path.Combine(dir, "base.png");
            File.WriteAllBytes(png, Storage.Png(2, 1, new[] {-1, 0}));
            var tab = PackageArtwork.Open(png);
            tab.PackageFolder = dir;
            PackageArtwork.Save(tab, true);
            Expect(!File.Exists(PackageArtwork.Layers(png)), "Flat artwork needs no duplicate source");
            var layer = new Drawing(2,1).Layer;
            layer.Name = "Overlay";
            layer.Cels[0][1] = unchecked((int)0xaa123456);
            tab.Data.Layers.Add(layer);
            Expect(PackageArtwork.Paired(tab), "Lost the package PNG after adding a layer");
            PackageArtwork.Save(tab);
            Expect(PackageArtwork.Open(PackageArtwork.Layers(png)).Path == null, "Direct layer edits could bypass the PNG");
            var reopened = PackageArtwork.Open(png);
            Expect(PackageArtwork.Paired(reopened) && reopened.Data.Layers.Count == 2 &&
                Storage.Open(png).Pixels.SequenceEqual(tab.Data.Art(0)), "PNG and editable layers diverged");
            Expect(Files.Sources(dir).Single() == png, "Package includes the editable source");
            reopened.Data.Layers[1].Cels[0][1] = -1;
            PackageArtwork.Save(reopened);
            string saved = Storage.Hash(png);
            try { PackageArtwork.Save(tab); throw new Exception("Stale tab replaced a newer drawing"); }
            catch (IOException) { }
            Expect(Storage.Hash(png) == saved, "A failed save changed the PNG");
            File.WriteAllBytes(png, Storage.Png(2, 1, new[] {0, 0}));
            try { PackageArtwork.Open(png); throw new Exception("Stale layers hid an external PNG edit"); }
            catch (IOException) { }
            Console.WriteLine("[OK] Layered package PNG, source exclusion and external edits");
        }

        static void SavedInputs(string root)
        {
            var token = CancellationToken.None;
            var drafts = new Dictionary<string,byte[]>();
            string mapRoot = Directory.CreateDirectory(Path.Combine(root,"saved-map")).FullName;
            string folder = Path.Combine(root, "prepared");
            string working = Path.Combine(folder,"play");
            string relative = @"screens\foreground\fg1.png";
            string layer = Path.Combine(mapRoot,relative);
            string asset = Path.ChangeExtension(Path.Combine(working,"content",relative), ".xnb");
            Directory.CreateDirectory(Path.GetDirectoryName(asset));
            Directory.CreateDirectory(Path.GetDirectoryName(layer));
            File.WriteAllText(layer,"old");
            File.WriteAllText(asset,"checked texture");
            File.WriteAllText(Path.Combine(working,"atlas-play"),"1");
            var map = new MapProject { Root = mapRoot, Images = mapRoot, Count = 1 };
            Func<BuildSnapshot> capture = () => BuildSnapshot.Capture(map, drafts, typeof(ContentChecks).Assembly.Location,
                null, null, _ => { }, token);
            string texture = Files.Hash(layer);
            string key;
            using (var ledger = new BuildLedger(token))
            {
                var snapshot = capture();
                key = PlayStage.Key(snapshot.Key, true, false);
                string hash = Files.Hash(asset);
                File.WriteAllText(Path.Combine(folder,"accepted.txt"),hash);
                snapshot.SaveInputs(working,key,hash);
            }
            var prior = PlayInputs.Read(folder);
            Expect(prior != null && prior.Texture(relative,texture) != null, "Lost compiled asset on reopen");
            File.WriteAllText(asset,"tampered");
            Expect(prior.Texture(relative,texture) == null, "Used stale texture");
            File.WriteAllText(layer,"new");
            drafts[Path.Combine(mapRoot, ".worldsmith-extension","drawing.wss")] = new byte[1];
            var edited = capture();
            var patch = edited.SavedChanges(prior, map, drafts, false, token);
            Expect(patch != null && patch.Paths.SetEquals(new[]{layer}), "One saved layer should not require a full compile");
            Expect(edited.SavedChanges(prior, map, drafts, true, token) == null, "Crossed audio modes");
            drafts[layer] = new byte[] { 1, 2, 3 };
            Expect(capture().SavedChanges(prior, map, drafts, false, token) != null, "Saved and redrawn layer lost its baseline");
            File.WriteAllText(Path.Combine(mapRoot,"other.xml"),"<new/>");
            Expect(capture().SavedChanges(prior, map, drafts, false, token) == null, "Ignored new input");
            File.AppendAllText(Path.Combine(working,"play-inputs"),"bad");
            Expect(PlayInputs.Read(folder) == null, "Ignored damaged index");
            Console.WriteLine("[OK] Saved layer reuse across sessions, unrelated files, damaged textures and receipts");
        }
    }
}
