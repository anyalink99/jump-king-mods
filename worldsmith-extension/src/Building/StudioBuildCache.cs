using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WorldsmithExtension
{
    // reuse assets only when all their inputs match. MME validates the whole scene for each new build
    internal sealed class StudioBuildCache
    {
        readonly string signature, stamp;
        string previous;
        readonly List<KeyValuePair<string,string>> pending = new List<KeyValuePair<string,string>>();
        int hits;

        internal StudioBuildCache(string folder, string output, Action<string> status)
        {
            stamp = Path.Combine(Path.GetDirectoryName(output), "compiler.sha256");
            signature = String.Join("\n", new[] { typeof(Builder).Assembly.Location, Engine.Native.Location }
                .Concat(Directory.EnumerateFiles(Engine.Host, "*Pipeline*.dll").OrderBy(p => p)).Select(Files.Hash));
            if (folder == "-") return;
            try
            {
                Files.RequirePhysicalPath(folder);
                if (File.ReadAllText(Path.Combine(folder, "compiler.sha256")) != signature) return;
                if (BuildLedger.Current != null && String.Equals(Path.GetFileName(folder),"play",StringComparison.OrdinalIgnoreCase))
                    BuildLedger.Current.RequirePrivate(Path.Combine(folder,"content"));
                BuildReceipt.Validate(Path.Combine(folder, "source"), Path.Combine(folder, "content"));
                previous = folder;
            }
            catch (Exception e)
            {
                status("Cached build unavailable. Recompiling. " + e.Message);
            }
        }

        internal bool CollisionAtlas(string root, Layout layout, string output)
        {
            if (previous == null) return false;
            string source = Path.Combine(previous, "source");
            if (!layout.Pixel && File.Exists(Path.Combine(source, "level+.png"))) return false;
            int screens = Collision.SourceScreens(source);
            if (screens <= 0) return false;
            var old = Layout.Read(source, screens);
            if (old.Screens != layout.Screens || old.Side != layout.Side || old.Version != layout.Version ||
                old.Source != layout.Source || old.Image != layout.Image || old.Columns != layout.Columns ||
                old.Rows != layout.Rows || old.CellWidth != layout.CellWidth || old.CellHeight != layout.CellHeight ||
                !old.Resolutions.OrderBy(p => p.Key).SequenceEqual(layout.Resolutions.OrderBy(p => p.Key))) return false;
            string relative = (layout.Pixel ? layout.Image : layout.Source == "strip" ? "visual_level" : "level") + ".png";
            string asset = (layout.Pixel ? layout.Image : "level") + ".xnb";
            if (!Copy(relative, Path.Combine(root, relative), Path.Combine(output, asset), asset)) return false;
            if (layout.Pixel && layout.Image != "level")
                Collision.Scaffold(Path.Combine(output, "level.xnb"));
            return true;
        }

        internal bool Copy(string relative, string input, string output, string compiled = null)
        {
            if (previous == null) return false;
            string original = Path.Combine(previous, "source", relative);
            string asset = Path.Combine(previous, "content", compiled ?? Path.ChangeExtension(relative, ".xnb"));
            if (!File.Exists(original) || !File.Exists(asset) || Files.Hash(original) != Files.Hash(input)) return false;
            if (BuildLedger.Current == null) File.Copy(asset, output, false);
            else if (!BuildLedger.Current.Share(asset, output, Files.Hash(asset)))
                pending.Add(new KeyValuePair<string,string>(asset,output));
            hits++;
            return true;
        }

        internal bool Atlas(string relative,string destination)
        {
            if(previous==null)return false;
            string asset=Path.Combine(previous,"content",relative);
            if(!File.Exists(asset))return false;
            Files.RequirePhysicalPath(asset);
            File.Copy(asset,destination,false);hits++;return true;
        }

        internal void CompleteCopies()
        {
            if (pending.Count != 0) BuildLedger.Current.CopySmall(pending);
        }

        internal void Finish(Action<string> status)
        {
            File.WriteAllText(stamp, signature);
            status("Reused " + hits + " compiled assets.");
        }
    }
}
