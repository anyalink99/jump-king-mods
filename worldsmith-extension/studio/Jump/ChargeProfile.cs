using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal static class ChargeProfile
    {
        internal const string FileName = "jk-runtime/mechanics.xml";
        const string Id = "subframe-charge.timing";

        static bool Inside(XElement zone, JumpPoint feet, int width, int height)
        {
            int x = (int)zone.Attribute("x"), y = (int)zone.Attribute("y");
            int right = x + (int)zone.Attribute("width"), bottom = y + (int)zone.Attribute("height");
            int left = (int)(feet.X - width / 2), top = (int)(feet.LocalY - height);
            return (string)zone.Attribute("test") == "overlap"
                ? left < right && left + width > x && top < bottom && top + height > y
                : left + width/2 >= x && left + width/2 < right && top + height/2 >= y && top + height/2 < bottom;
        }

        // zero is native here. the manual Free option is separate
        internal static double Read(JumpPoint feet, int width, int height, int[] pixels, string level, string file, string saved)
        {
            var mechanic = file == null ? null : MapProject.Parse(file).Root.Elements("Mechanic").SingleOrDefault(e => (string)e.Attribute("id") == Id);
            var screen = mechanic == null ? null : mechanic.Elements("Screens").SingleOrDefault(e =>
                (int)e.Attribute("from") <= feet.Room && ((int?)e.Attribute("to") ?? (int)e.Attribute("from")) >= feet.Room);
            string mode = screen == null ? null : (string)screen.Attribute("mode");
            foreach (int pixel in pixels)
            {
                if ((pixel & 255) != 211 || TerrainInk.Empty(pixel)) continue;
                int rgb = pixel & 0xffffff;
                string marker = rgb == 0xad6bd3 ? "on" : rgb == 0xad6cd3 ? "off" : rgb == 0xad6dd3 ? "local" : null;
                if (marker == null) continue;
                if (mode != null && mode != marker) throw new IOException("Conflicting Subframe Charge rules in room " + feet.Room);
                mode = marker;
            }
            if (mode == null)
            {
                bool controlledInXml = mechanic != null && (string)mechanic.Attribute("controlled") == "true";
                if (saved == null || controlledInXml || level != null && MapProject.Parse(level).Descendants("Tags").Elements("string")
                    .Any(t => t.Value == "JKRuntime.MapControlled:" + Id)) return 0;
                var pref = MapProject.Parse(saved).Root;
                if ((bool?)pref.Element("Enabled") != true) return 0;
                if ((bool?)pref.Element("QuarterStepCharge") != true) return 17;
                switch ((string)pref.Element("ChargeStep"))
                {
                    case "Millisecond": return 1;
                    case "HalfStep": return 8.5;
                    case "EighthStep": return 2.125;
                    default: return 4.25;
                }
            }
            if (mode == "off") return 0;
            XElement zone = null;
            if (mode == "local")
            {
                if (mechanic == null) return 0;
                var zones = mechanic.Elements("Zone").Where(e => (int)e.Attribute("screen") == feet.Room && Inside(e, feet, width, height))
                    .OrderByDescending(e => (int?)e.Attribute("priority") ?? 0).ToArray();
                if (zones.Length == 0) return 0;
                if (zones.Length > 1 && ((int?)zones[0].Attribute("priority") ?? 0) == ((int?)zones[1].Attribute("priority") ?? 0))
                    throw new IOException("Overlapping charge zones need distinct priorities.");
                zone = zones[0];
            }
            else if (mode != "on") throw new IOException("Unknown charge mode in " + FileName);
            var options = new Dictionary<string,string>();
            foreach (var group in new[] { screen, zone }.Where(g => g != null))
                foreach (var p in group.Elements("Parameter"))
                    options[(string)p.Attribute("name")] = (string)p.Attribute("value");
            string use, raw;
            if (options.TryGetValue("substep-charge", out use) && use == "false") return 17;
            if (options.TryGetValue("substep-ms", out raw))
            {
                double step;
                if (!JumpTool.Number(raw, out step) || step < .1 || step > 17 || raw.Contains(","))
                    throw new IOException("Expected substep-ms between 0.1 and 17.");
                return step;
            }
            return use == "true" || use == null && options.TryGetValue("quarter-step", out raw) && raw == "true" ? 4.25 : 17;
        }
    }
}
