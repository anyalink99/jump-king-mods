using System;
using System.IO;
using System.Linq;
using JKRuntime.Gameplay;
using JKRuntime.World;

namespace JKRuntime
{
    internal static class MapFilesTests
    {
        private static void Check(bool value, string text)
        {
            if (!value) throw new Exception(text);
            Console.WriteLine("PASS: " + text);
        }

        private static string TempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "jk-mapfiles-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void Write(string root, string rel, string content)
        {
            string full = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, content);
        }

        public static void Main(string[] args)
        {
            string root = TempDir();
            try
            {
                // root-level and custom subfolder discovery
                Write(root, "level_settings.xml", "<LevelSettings />");
                Write(root, "props/prop1.xml", "<PropCollection />");
                Write(root, "props/hidden_walls/hidden_wall1.xml", "<RaymanCollection />");
                Write(root, "camera.xml", "<SmoothCamera version='2'/>");
                Write(root, "mods/config/my_mechanics.xml", "<Mechanics version='1'/>");
                Write(root, "custom/deep/items_list.xml", "<MoreItems version='1'/>");

                var cam = MapFiles.FindSingle(root, "SmoothCamera");
                Check(cam != null && cam.RelativePath == "camera.xml" && !cam.Embedded, "Finds config in map root");
                var mech = MapFiles.FindSingle(root, "Mechanics");
                Check(mech != null && mech.RelativePath == "mods/config/my_mechanics.xml", "Finds config in custom subfolder with arbitrary filename");
                var items = MapFiles.FindSingle(root, "MoreItems");
                Check(items != null && items.RelativePath == "custom/deep/items_list.xml", "Finds deeply nested config by root tag");
                Check(MapFiles.FindSingle(root, "LevelSettings") == null && MapFiles.FindSingle(root, "PropCollection") == null, "Ignores native vanilla XML files");

                // duplicate detection rejects ambiguous configs
                Write(root, "props/smooth-camera/camera.xml", "<SmoothCamera version='2'/>");
                bool dupFailed = false;
                try { MapFiles.FindSingle(root, "SmoothCamera"); }
                catch (InvalidDataException ex) { dupFailed = ex.Message.Contains("camera.xml") && ex.Message.Contains("props/smooth-camera/camera.xml"); }
                Check(dupFailed, "Duplicate root tags fail with both conflicting paths");
                File.Delete(Path.Combine(root, "camera.xml"));

                // legacy path still works when alone
                cam = MapFiles.FindSingle(root, "SmoothCamera");
                Check(cam != null && cam.RelativePath == "props/smooth-camera/camera.xml", "Legacy path resolves cleanly");

                // MapIdentity.GameplayV2 responds to arbitrary config locations
                string idBefore = MapIdentity.GameplayV2(root);
                Write(root, "custom/deep/items_list.xml", "<MoreItems version='1'><Pickup id='a'/></MoreItems>");
                string idAfter = MapIdentity.GameplayV2(root);
                Check(idBefore != idAfter, "MapIdentity.GameplayV2 tracks configs discovered in custom folders");
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }

            // MapConfig container + Include + deduplication
            string containerRoot = TempDir();
            try
            {
                Write(containerRoot, "map-config.xml",
                    "<MapConfig version='1'>" +
                    "<SmoothCamera version='2' allow-focus='false'/>" +
                    "<MapPolicy version='1'><Mechanic id='flight' reason='Test'/></MapPolicy>" +
                    "<Include src='sub/included_items.xml'/>" +
                    "</MapConfig>");
                Write(containerRoot, "sub/included_items.xml", "<MoreItems version='1'/>");

                var cam = MapFiles.FindSingle(containerRoot, "SmoothCamera");
                Check(cam != null && cam.Embedded && cam.RelativePath == "map-config.xml#SmoothCamera" && cam.OpenText().Contains("allow-focus"), "Extracts embedded section from MapConfig");
                var items = MapFiles.FindSingle(containerRoot, "MoreItems");
                Check(items != null && !items.Embedded && items.RelativePath == "sub/included_items.xml", "Included file in MapConfig isn't duplicated against directory scan");

                MapPolicy.Load(containerRoot);
                Check(!MapPolicy.AllowsMechanic("flight"), "MapPolicy loads embedded section from MapConfig");
                MapPolicy.Clear();

                // path traversal rejection
                bool escapeRejected = false;
                try { MapFiles.ResolveRelative(containerRoot, Path.Combine(containerRoot, "map-config.xml"), "../outside.xml"); }
                catch (InvalidDataException) { escapeRejected = true; }
                Check(escapeRejected, "ResolveRelative rejects paths escaping map root");

                // controlled=true on Mechanic in mechanics.xml
                string mechRoot = TempDir();
                try
                {
                    int disabled = 0;
                    MapMechanics.Register("mapfiles-test", "mapfiles.demo", () => disabled++);
                    Write(mechRoot, "mechanics.xml",
                        "<Mechanics version='1'><Mechanic id='mapfiles.demo' controlled='true'><Screens from='1' mode='on'/></Mechanic></Mechanics>");
                    MapMechanics.Prepare(mechRoot, new string[0], 3);
                    Check(MapMechanics.IsControlled("mapfiles.demo"), "Mechanic controlled='true' enables map control without level_settings.xml tags");
                    var d1 = MapMechanics.Resolve("mapfiles.demo", 0, new Microsoft.Xna.Framework.Rectangle(10, 10, 10, 10), false);
                    var d2 = MapMechanics.Resolve("mapfiles.demo", 1, new Microsoft.Xna.Framework.Rectangle(10, 10, 10, 10), true);
                    Check(d1.Enabled && d1.Controlled && !d2.Enabled && d2.Controlled, "Controlled mechanic from root mechanics.xml enforces screen permissions");
                }
                finally
                {
                    MapMechanics.ClearWorld();
                    MapMechanics.ReleaseOwner("mapfiles-test");
                    if (Directory.Exists(mechRoot)) Directory.Delete(mechRoot, true);
                }
            }
            finally
            {
                MapPolicy.Clear();
                if (Directory.Exists(containerRoot)) Directory.Delete(containerRoot, true);
            }
        }
    }
}
