using System;
using System.IO;
using System.Linq;
using System.Xml;
using MegaMappingExpansion;

namespace WorldsmithExtension
{
    // only the scene compiler can approve a nonempty scene. a miss here always takes that path
    internal static class PlayLayout
    {
        internal static bool Candidate(string folder) { return Check(folder, false); }
        internal static bool Validated(string content) { return Check(content, true); }

        static bool Check(string path, bool compiled)
        {
            try
            {
                string root = Path.GetFullPath(path);
                Files.RequirePhysicalPath(root);
                foreach (string relative in new[] {
                    "screens/mega-mapping-expansion", "props/mega-mapping-expansion", "jk-runtime",
                    "level+.png", "level+.xnb", MappingFiles.Transitions, MappingFiles.Materials, MovingPlatformPlan.PathName
                })
                {
                    string extra = Path.Combine(root, relative);
                    Files.RequirePhysicalPath(extra);
                    if (File.Exists(extra) || Directory.Exists(extra)) return false;
                }

                // custom endings and collision aliases have independent validation even with no scene
                string endings = Path.Combine(root, "ending");
                Files.RequirePhysicalPath(endings);
                if (Directory.Exists(endings) && Directory.EnumerateFiles(endings, "*.xml").Any()) return false;
                foreach (string tag in new[] { "Transitions", "Materials", "MovingPlatforms", "CollisionShapes", "Mechanics", "MapPolicy", "SmoothCamera", "MoreItems", "Metroidvania" })
                    if (MappingFiles.Discover(root, tag) != null) return false;
                if (Directory.EnumerateFiles(root, "*.xml").Any(f => Path.GetFileName(f) != MappingFiles.Settings &&
                    Path.GetFileName(f) != "level_settings.xml")) return false;

                string settings = Path.Combine(root, MappingFiles.Settings);
                Files.RequirePhysicalPath(settings);
                if (!File.Exists(settings) || new FileInfo(settings).Length > 16384) return false;
                var entry = MappingFiles.SettingsLayout(root);
                if (entry == null || entry.HasChildNodes || entry.NamespaceURI.Length != 0 ||
                    entry.Attributes.Count != 8 || entry.GetAttribute("image") != "level") return false;
                var parent = entry.ParentNode as XmlElement;
                if (parent == null || parent.Attributes.Count != 1 || parent.ChildNodes.Count != 1) return false;
                var layout = MapLayout.Read(root);
                if (layout == null || layout.Source != "atlas" || layout.Image != "level" ||
                    layout.CellWidth != 60 || layout.CellHeight != 45 || layout.Columns > 64 || layout.Rows > 64) return false;
                if (!compiled) return true;

                string atlas = Path.Combine(root, "level.xnb");
                Files.RequirePhysicalPath(atlas);
                if (!File.Exists(atlas)) return false;
                var defaults = MovingPlatformPlan.Defaults();
                if (defaults.Platforms.Count != 0) return false;
                var palette = defaults.Paint.SelectMany(p => new[] { p.Color, p.Range }).Where(s => !string.IsNullOrEmpty(s))
                    .Select(s => Convert.ToUInt32(s.Substring(1), 16)).ToArray();
                bool plain = true;
                CollisionXnb.Read(atlas, layout, delegate(BinaryReader reader, int count)
                {
                    // XNB bytes are RGBA. even without a platform file, the default paint colors create objects
                    byte[] data = reader.ReadBytes(checked(count * 4));
                    if (data.Length != count * 4) throw new EndOfStreamException();
                    for (int i = 0; i < data.Length; i += 4)
                    {
                        if (data[i + 3] == 0) continue;
                        if (data[i + 3] != 255) { plain = false; break; }
                        uint rgb = (uint)((data[i] << 16) | (data[i + 1] << 8) | data[i + 2]);
                        if (rgb == 0xff00ff) continue;
                        for (int j = 0; j < palette.Length; j++)
                            if (rgb == palette[j]) { plain = false; break; }
                        if (!plain) break;
                    }
                });
                return plain;
            }
            catch (Exception error)
            {
                if (error is IOException || error is InvalidDataException || error is XmlException ||
                    error is ArgumentException || error is UnauthorizedAccessException || error is FormatException ||
                    error is OverflowException || error is NotSupportedException || error is System.Security.SecurityException) return false;
                throw;
            }
        }
    }
}
