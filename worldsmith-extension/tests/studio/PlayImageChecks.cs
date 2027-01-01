using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;

namespace WorldsmithExtension.Studio
{
    internal static class PlayImageChecks
    {
        static byte[] Png(int width, int height, Color color)
        {
            using (var buffer = new MemoryStream())
            using (var image = new Bitmap(width, height))
            {
                image.SetPixel(0, 0, color);
                image.Save(buffer, System.Drawing.Imaging.ImageFormat.Png);
                return buffer.ToArray();
            }
        }

        internal static void Run(string root)
        {
            string editable = Path.Combine(root, "image-input"), folder = Path.Combine(root, "img", "tests", "build-i");
            string stage = Path.Combine(folder, "play"), source = Path.Combine(stage, "source"), content = Path.Combine(stage, "content");
            string level = Path.Combine(editable, "level.png"), art = Path.Combine(editable, "screens", "background", "bg1.png");
            string atlas = Path.Combine(content, "level.xnb"), layer = Path.ChangeExtension(art.Replace(editable, content), ".xnb");
            Directory.CreateDirectory(Path.GetDirectoryName(art));
            Directory.CreateDirectory(Path.GetDirectoryName(layer));
            Directory.CreateDirectory(source);
            File.WriteAllBytes(level, Png(60, 45, Color.Transparent));
            File.Copy(level, Path.Combine(source, "level.png"));
            File.WriteAllBytes(art, Png(480, 360, Color.Blue));
            using (var image = new Bitmap(level)) Collision.Xnb(image, atlas);
            using (var image = new Bitmap(art)) Collision.Xnb(image, layer);
            foreach (var tree in new[] { source, content })
            {
                File.WriteAllText(Path.Combine(tree, "mapping_settings.xml"),
                    "<MappingSettings version='1'><MapLayout version='2' source='atlas' image='level' screens='1' columns='1' rows='1' cellWidth='60' cellHeight='45'/></MappingSettings>");
                File.WriteAllText(Path.Combine(tree, "level_settings.xml"),
                    "<LevelSettings><About><StartData><Position><X>0</X><Y>0</Y></Position></StartData></About></LevelSettings>");
            }

            var token = CancellationToken.None;
            var map = new MapProject { Root = editable, Images = editable, Count = 1 };
            PlayStage.Record(stage, content, null);
            BuildReceipt.Save(source, content, Files.SourceFingerprint(source, token));
            string before = Files.Hash(atlas), background = Files.Hash(layer), original = Files.Hash(level);
            var edits = new Dictionary<string, byte[]> { { level, Png(60, 45, Color.Black) }, { art, Png(480, 360, Color.Red) } };
            edits.Add(Path.Combine(editable, ".worldsmith-extension", "studio", "room-1.wss"), new byte[1]);
            var overlay = PlayXml.Select(map, edits);
            if (overlay.Compatible(source, content, token)) throw new Exception("Unmarked build accepted image drafts.");
            File.WriteAllText(Path.Combine(stage, "atlas-play"), "");
            if (overlay.HasXml || !overlay.Compatible(source, content, token)) throw new Exception("Plain Play rejected image drafts.");
            try { overlay.Apply(stage, content, new CancellationToken(true)); throw new Exception("Cancellation ignored."); }
            catch (OperationCanceledException) { }
            BuildReceipt.Validate(source, content);
            overlay.Apply(stage, content, token);
            if (Files.Hash(atlas) == before || Files.Hash(layer) == background || Files.Hash(level) != original)
                throw new Exception("Play must change both private outputs and leave the project alone.");
            BuildAudit.SpawnTo(source, content, 1, 0, -1, -1, _ => { }, true);
            try
            {
                BuildAudit.SpawnTo(source, content, 1, 0, -1, -1, _ => { }, true, overlay.CollisionPng);
                throw new Exception("Spawn ignored the collision draft.");
            }
            catch (BuildIssue) { }
            PlayStage.Reset(folder, token);
            BuildReceipt.Validate(source, content);
            if (Files.Hash(atlas) != before || Files.Hash(layer) != background) throw new Exception("Image rollback lost a baseline.");
            edits[level] = Png(60, 45, Color.FromArgb(208, 96, 160));
            if (PlayXml.Select(map, edits).Compatible(source, content, token)) throw new Exception("Platform paint bypassed compilation.");
            edits.Remove(level);
            edits[art] = Png(120, 90, Color.Red);
            if (PlayXml.Select(map, edits).Compatible(source, content, token)) throw new Exception("Unexpected screen dimensions.");
            edits[art] = Png(480, 360, Color.Red);
            string missing = Path.Combine(editable, "screens", "midground", "1.png");
            edits.Add(missing, edits[art]);
            if (PlayXml.Select(map, edits).Compatible(source, content, token)) throw new Exception("New layer bypassed preparation.");
            edits.Remove(missing);
            edits[Path.Combine(editable, "props", "prop.png")] = edits[art];
            if (PlayXml.Select(map, edits) != null) throw new Exception("Unsupported art bypassed preparation.");
            Console.WriteLine("[OK] Private Play image updates, collision spawn, platform paint, cancellation and reset");
        }
    }
}
