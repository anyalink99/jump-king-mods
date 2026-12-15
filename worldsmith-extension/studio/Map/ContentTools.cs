using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;
using Microsoft.Win32;

namespace WorldsmithExtension.Studio
{
    internal static class ContentTools
    {
        internal static string Category(string folder)
        {
            if (File.Exists(Path.Combine(folder, "level_settings.xml")) || EditableMap(folder)) return "Level";
            if (File.Exists(Path.Combine(folder, "set_settings.xml"))) return "Set";
            if (File.Exists(Path.Combine(folder, "cosmetic_settings.xml"))) return "Skin";
            if (File.Exists(Path.Combine(folder, "tileset.png")) || File.Exists(Path.Combine(folder, "tileset.xnb")) ||
                File.Exists(Path.Combine(folder, "tileset_settings.xml"))) return "Tileset";
            if (Directory.EnumerateFiles(folder, "*.csproj").Any() || Directory.EnumerateFiles(folder, "*.dll").Any()) return "Mod";
            return null;
        }

        internal static bool EditableMap(string root)
        {
            return File.Exists(Path.Combine(root, "level.png")) || File.Exists(Path.Combine(root, "visual_level.png")) ||
                File.Exists(Path.Combine(root, "level+.png"));
        }

        internal static string Host()
        {
            string bundle = AppDomain.CurrentDomain.BaseDirectory;
            foreach (string config in new[] { Path.Combine(bundle, "worldsmith-path.txt"), Path.Combine(Path.GetDirectoryName(Storage.Home), "host.txt") })
            {
                if (!File.Exists(config)) continue;
                string folder = File.ReadAllText(config).Trim();
                if (Path.IsPathRooted(folder) && File.Exists(Path.Combine(folder, "JKWorldsmith.exe"))) return folder;
            }
            return SteamInstallations.Find((string)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null),
                "Jump King Workshop", "JKWorldsmith.exe");
        }

        internal static void Empty(string path)
        {
            Files.RequirePhysicalPath(path);
            if (!Directory.Exists(path) || Directory.EnumerateFileSystemEntries(path).Any()) throw new IOException("Choose an empty folder.");
        }

        internal static void Create(string root, string category, string projectName, string author)
        {
            Empty(root);
            string host = Host();
            if (host == null) throw new IOException("Choose the Worldsmith installation in Studio settings for its templates.");
            string templates = Path.Combine(host, "Resources", "Templates");
            var files = new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
            if (category == "Mod")
            {
                if (!Regex.IsMatch(projectName, @"\A[A-Za-z_][A-Za-z0-9_]*\z") ||
                    !Regex.IsMatch(author, @"\A[A-Za-z0-9_.-]+\z"))
                    throw new IOException("Use a C# identifier for the project and a simple author ID.");
                string game = PreparedMap.Game(AppDomain.CurrentDomain.BaseDirectory);
                if (game == null) throw new IOException("Locate Jump King first.");
                string id = Guid.NewGuid().ToString();
                string package = Directory.EnumerateFiles(templates, "JKWorldsmith.Templates.*.nupkg").OrderByDescending(x => x).First();
                using (var stream = File.OpenRead(package))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    foreach (string file in new[] { "ModEntry.cs", "ProjectTemplate.csproj", "Properties/AssemblyInfo.cs" })
                    {
                        var entry = zip.GetEntry("content/templates/jkmodtemplate/" + file);
                        if (entry == null || entry.Length > 1024 * 1024) throw new IOException("Missing or unsupported mod template: " + file);
                        string text;
                        using (var reader = new StreamReader(entry.Open())) text = reader.ReadToEnd();
                        text = text.Replace("$safeprojectname$", projectName).Replace("$projectname$", projectName)
                            .Replace("$username$", author).Replace("$guid1$", id).Replace("$year$", DateTime.Now.Year.ToString())
                            .Replace("$jkinstalldir$", System.Security.SecurityElement.Escape(Path.GetDirectoryName(game)));
                        if (file.EndsWith(".csproj")) XDocument.Parse(text);
                        files.Add(Path.Combine(root, file.Replace("ProjectTemplate", projectName)), Encoding.UTF8.GetBytes(text));
                    }
                }
            }
            else
            {
                if (category != "Skin" && category != "Set" && category != "Tileset") throw new IOException("Unsupported project type.");
                string source = Path.Combine(templates, category);
                Files.PrepareOutput(source, root);
                foreach (var path in Files.Sources(source))
                    files.Add(Path.Combine(root, Files.Relative(source, path)), File.ReadAllBytes(path));
                string settings = Path.Combine(root, "tileset_settings.xml");
                if (category == "Tileset" && !files.ContainsKey(settings))
                    files.Add(settings, Encoding.UTF8.GetBytes("<TilesetSettings><Tags/><Tiles/></TilesetSettings>"));
            }
            if (files.Count == 0) throw new IOException("Empty project template.");
            var guard = new Document(new Drawing(1,1), null);
            foreach (var path in files.Keys) guard.Revisions[Path.GetFullPath(path)] = "-";
            Storage.Save(guard, files.ToDictionary(p => Path.GetFullPath(p.Key), p => p.Value));
        }

        internal static string TestContent(string worker, string root, string category, Action<string> log, Func<bool> running, CancellationToken token)
        {
            var plan = BuildPlan.Inspect(root, category);
            using (BuildEstimate.Classic(root, category))
                return TestBuild.Prepare(Path.GetDirectoryName(Storage.Home), root, category, target =>
                {
                    WorkerProcess.Run(worker, plan.WorkerMode + " " + WorkerProcess.Quote(root) + " " + WorkerProcess.Quote(target),
                        Path.GetDirectoryName(worker), log, "Project build failed.", token);
                }, running, log);
        }

        internal static string Settings(string kind)
        {
            return kind == "Skin" ? "cosmetic_settings.xml" : kind == "Set" ? "set_settings.xml" :
                kind == "Level" ? "level_settings.xml" : kind == "Tileset" ? "tileset_settings.xml" : null;
        }
    }
}
