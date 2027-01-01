using System;
using System.Drawing;
using System.IO;
using System.Reflection;

internal static class PlayLayoutChecks
{
    const BindingFlags All = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    const string Plain = "<MappingSettings version='1'><MapLayout version='2' source='atlas' image='level' screens='3' columns='2' rows='2' cellWidth='60' cellHeight='45'/></MappingSettings>";

    internal static void Run(Assembly engine, string fixtures)
    {
        string root = Path.Combine(fixtures, "plain-play");
        Directory.CreateDirectory(root);
        string settings = Path.Combine(root, "mapping_settings.xml"), atlas = Path.Combine(root, "level.xnb");
        var gate = NativeContracts.Find(engine, "WorldsmithExtension.PlayLayout", true);
        var compiler = NativeContracts.Find(engine, "WorldsmithExtension.Builder", true);
        var write = NativeContracts.Find(engine, "WorldsmithExtension.Collision", true).GetMethod("Xnb", All);
        Func<string, bool> validated = folder => (bool)gate.GetMethod("Validated", All).Invoke(null, new object[] { folder });
        Func<string, bool> candidate = folder => (bool)gate.GetMethod("Candidate", All).Invoke(null, new object[] { folder });
        Action<string> reject = kind =>
        {
            if (validated(root)) throw new Exception("Play bypassed scene validation for " + kind);
        };
        Action<int, Color> texture = (width, color) =>
        {
            using (var pixels = new Bitmap(width, 90))
            {
                pixels.SetPixel(0, 0, color);
                pixels.SetPixel(1, 0, Color.Magenta);
                write.Invoke(null, new object[] { pixels, atlas });
            }
        };

        File.WriteAllText(settings, Plain);
        if (!candidate(root) || validated(root)) throw new Exception("Plain Play needs the compiled atlas before approval.");
        texture(120, Color.Black);
        compiler.GetMethod("ValidateMapping", All).Invoke(null, new object[] { root, new Action<string>(text => { }) });
        if (!validated(root)) throw new Exception("Plain Play refused a verified three-screen layout.");
        texture(60, Color.Black);
        reject("wrong atlas width");
        string audit = (string)compiler.GetMethod("Audit", All).Invoke(null, new object[] { root });
        if (audit.Contains("[OK]")) throw new Exception("The packaged MME compiler accepted wrong collision dimensions.");
        foreach (var color in new[] { Color.FromArgb(120, 10, 20, 30), Color.FromArgb(208,96,160), Color.FromArgb(208,97,160),
            Color.FromArgb(96,160,208), Color.FromArgb(97,160,208) })
        {
            texture(120, color);
            reject("partial alpha or implicit moving platforms");
        }
        File.WriteAllBytes(atlas, new byte[128]);
        reject("malformed XNB");
        texture(120, Color.Blue);
        foreach (var xml in new[] {
            Plain.Replace("screens='3'", "screens='5'"), Plain.Replace("version='1'", "version='2'"),
            Plain.Replace("version='1'", "version='1' saveId='key'"), Plain.Replace("image='level'", "image='level+'"),
            Plain.Replace("/>", "><SideLink screen='1' side='left' target='2'/></MapLayout>"),
            Plain.Replace("</MappingSettings>", "<Include src='extra.xml'/></MappingSettings>"),
            Plain.Replace("</MappingSettings>", "<Physics/></MappingSettings>"),
            Plain.Replace("</MappingSettings>", "<Screen index='1'/></MappingSettings>"),
            Plain.Replace("MappingSettings version", "MappingSettings xmlns='urn:fixture' version"),
            "<!DOCTYPE MappingSettings>" + Plain, "<MappingSettings", "<MappingSettings version='1'/>" })
        {
            File.WriteAllText(settings, xml);
            if (candidate(root)) throw new Exception("Play accepted a complex or malformed mapping entry.");
            reject("complex metadata");
        }

        int index = 0;
        foreach (var path in new[] { "screens/mega-mapping-expansion/moving-platforms.xml",
            "screens/mega-mapping-expansion/materials.xml", "screens/mega-mapping-expansion/collision-shapes.xml",
            "screens/mega-mapping-expansion/transitions.xml", "props/mega-mapping-expansion/scene.xml", "ending/custom_main_king.xml",
            "jk-runtime/modules/test/module.xml", "unrelated.xml", "level+.xnb" })
        {
            string folder = Path.Combine(fixtures, "layout-sidecar-" + index++);
            string extra = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(extra));
            File.WriteAllText(extra, "<Invalid/>");
            File.WriteAllText(Path.Combine(folder, "mapping_settings.xml"), Plain);
            File.Copy(atlas, Path.Combine(folder, "level.xnb"));
            if (candidate(folder) || validated(folder)) throw new Exception("Plain Play ignored " + path);
        }
        Console.WriteLine("[OK] Play layout agrees with MME on atlas dimensions and defers scene, physics, ending and platform changes.");
    }
}
