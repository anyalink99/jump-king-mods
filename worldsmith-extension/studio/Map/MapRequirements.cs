using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Xml.Linq;
using MegaMappingExpansion;

namespace WorldsmithExtension.Studio
{
    internal static class MapRequirements
    {
        static void Includes(string root, string file, XElement settings, HashSet<string> active, HashSet<string> done, CancellationToken token)
        {
            active.Add(file);
            foreach (var include in settings.Elements("Include"))
            {
                token.ThrowIfCancellationRequested();
                string src = (string)include.Attribute("src");
                string next;
                try
                {
                    if (String.IsNullOrWhiteSpace(src) || Path.IsPathRooted(src))
                        throw new InvalidDataException("Expected a relative file name.");
                    // each fragment resolves includes relative to its own directory
                    string absolute = Path.GetFullPath(Path.Combine(root, Path.GetDirectoryName(file), src));
                    next = Files.Relative(root, absolute).Replace('\\', '/');
                    if (!File.Exists(BuildInputs.Inside(root, next)))
                        throw new IOException("File not found.");
                }
                catch (Exception e)
                {
                    throw new BuildIssue(file, 0, "Include " + src + " · " + e.Message, include);
                }

                if (active.Contains(next) || active.Count > 16)
                    throw new BuildIssue(file, 0, "Cyclic or too deeply nested include " + src, include);
                if (done.Contains(next))
                    continue;
                var fragment = BuildAudit.Read(root, next);
                if (fragment.Name != "MappingFragment" || (string)fragment.Attribute("version") != "1")
                    throw new BuildIssue(next, 0, "Expected MappingFragment version 1.", fragment);
                Includes(root, next, fragment, active, done, token);
            }

            active.Remove(file);
            done.Add(file);
        }

        static IEnumerable<string> Locations(string game, string steam, HashSet<string> subscriptions)
        {
            if (!String.IsNullOrEmpty(game))
            {
                string local = Path.Combine(game, "JKMods");
                if (Directory.Exists(local))
                {
                    yield return local;
                    foreach (string folder in Files.SourceDirectories(local))
                        yield return folder;
                }
            }

            if (subscriptions != null)
            {
                foreach (string folder in subscriptions)
                    if (Directory.Exists(folder))
                        yield return folder;
                yield break;
            }

            foreach (string library in SteamInstallations.Libraries(steam))
            {
                string workshop = Path.Combine(library, @"steamapps\workshop\content\1061090");
                if (!Directory.Exists(workshop))
                    continue;
                foreach (string path in Directory.EnumerateDirectories(workshop))
                    yield return path;
            }
        }

        internal static string ChargeSettings()
        {
            string steam = (string)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
            string installation = SteamInstallations.Game(AppDomain.CurrentDomain.BaseDirectory, AppDomain.CurrentDomain.BaseDirectory, steam);
            var locations = Locations(string.IsNullOrEmpty(installation) ? null : Path.Combine(installation, "Content"), steam, null);
            var paths = locations.Where(q => Path.GetFileName(q) == "3794767640" || File.Exists(Path.Combine(q, "SubframeCharge.dll")))
                .Select(q => Path.Combine(q, "SubframeCharge.Settings.xml")).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (paths.Length > 1)
                throw new IOException("Multiple Subframe Charge settings found. Select a step manually.");
            return paths.Length == 0 ? null : File.ReadAllText(paths[0]);
        }

        internal static Dictionary<string, Version> Versions(IEnumerable<string> names, XElement declarations)
        {
            string steam = (string)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
            string installation = SteamInstallations.Game(AppDomain.CurrentDomain.BaseDirectory, AppDomain.CurrentDomain.BaseDirectory, steam);
            var locations = Locations(string.IsNullOrEmpty(installation) ? null : Path.Combine(installation, "Content"), steam, null).ToArray();
            var known = new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in names.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                XElement mod = declarations == null ? null : declarations.Elements("Mod").FirstOrDefault(n => name.Equals((string)n.Attribute("assembly"), StringComparison.OrdinalIgnoreCase));
                string id = mod == null ? null : (string)mod.Attribute("workshop");
                var search = id == null ? locations : locations.Where(q => Path.GetFileName(Path.GetDirectoryName(q)) == "1061090").ToArray();
                var version = Installed(name, search, message =>
                {
                }, CancellationToken.None, id);
                if (version != null)
                    known[name] = version;
            }

            return known;
        }

        static Version Installed(string mod, string[] paths, Action<string> log, CancellationToken token, string workshop = null)
        {
            Version version = null;
            foreach (string path in paths)
            {
                token.ThrowIfCancellationRequested();
                if (workshop != null && Path.GetFileName(path) != workshop)
                    continue;
                string file = Path.Combine(path, mod + ".dll");
                if (!File.Exists(file))
                    continue;
                try
                {
                    var name = AssemblyName.GetAssemblyName(file);
                    if (!String.Equals(name.Name, mod, StringComparison.OrdinalIgnoreCase))
                    {
                        log("Unexpected assembly name · " + file);
                        continue;
                    }

                    var metadata = FileVersionInfo.GetVersionInfo(file);
                    var current = metadata.FileVersion == null ? name.Version : new Version(metadata.FileMajorPart, metadata.FileMinorPart, metadata.FileBuildPart, metadata.FilePrivatePart);
                    if (version != null)
                        log("Multiple installations of " + mod + ". Check which copy the game loads.");
                    if (version == null || version < current)
                        version = current;
                    log(mod + " " + current + " · " + path);
                }
                catch (BadImageFormatException)
                {
                    log("Invalid assembly · " + file);
                }
                catch (IOException e)
                {
                    log("Can't inspect " + file + " · " + e.Message);
                }
            }

            return version;
        }

        // offline preparation may use installed files. a launch gets only the subscribed, ready items from Steam.
        internal static bool SupportsAmbience(string game, string steam, HashSet<string> subscriptions, CancellationToken token)
        {
            if (String.IsNullOrEmpty(game)) return false;
            string local = Path.GetFullPath(Path.Combine(game, "JKMods"));
            string[] paths = Locations(game, steam, subscriptions)
                .Select(p => Path.GetFullPath(p).TrimEnd('\\', '/'))
                .Where(p => !p.StartsWith(local + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            string[] providers = paths.Where(p => File.Exists(Path.Combine(p, "JKRuntime.dll"))).ToArray();
            if (providers.Length != 1) return false;
            Version runtime = Installed("JKRuntime", providers, _ => { }, token);
            if (runtime == null || runtime.Major != 2 || runtime < new Version(2, 11)) return false;
            Version harmony = Installed("0Harmony", paths, _ => { }, token);
            return harmony != null && harmony.Major == 2;
        }

        internal static void Audit(string source, string game, string steam, bool play, Action<string> log, CancellationToken token, XElement mods = null, HashSet<string> subscriptions = null)
        {
            token.ThrowIfCancellationRequested();
            string key = MappingFiles.Settings;
            var entry = BuildAudit.Read(source, key);
            Includes(source, key, entry, new HashSet<string>(StringComparer.OrdinalIgnoreCase), new HashSet<string>(StringComparer.OrdinalIgnoreCase), token);
            var layout = entry.Element("MapLayout");
            bool pixel = layout != null && (string)layout.Attribute("version") == "2" && (string)layout.Attribute("source") != "native";
            bool legacy = !pixel && File.Exists(Path.Combine(source, "level+.png"));
            string external = new[]
            {
                MappingFiles.Transitions,
                MappingFiles.Materials,
                MovingPlatformPlan.PathName,
                MapProject.Slopes
            }.FirstOrDefault(path => File.Exists(Path.Combine(source, path)) && BuildAudit.Read(source, path).HasElements);
            var feature = entry.Elements().FirstOrDefault(e => e.HasElements || e != layout && (e.HasAttributes || !String.IsNullOrWhiteSpace(e.Value)));
            bool mme = pixel || feature != null || external != null;
            if (mme && (legacy || mods != null && mods.Elements("Mod").Any(m =>
                (string)m.Attribute("workshop") == "3470750355" ||
                String.Equals((string)m.Attribute("assembly"), "MoreBlockSizes", StringComparison.OrdinalIgnoreCase))))
                throw new BuildIssue(key, 0, "More Block Sizes conflicts with MME. Convert legacy collision in a copy and remove the old dependency.", entry);
            string packages = Path.Combine(source, "jk-runtime", "modules");
            string module = null;
            if (Directory.Exists(packages))
                foreach (var folder in Directory.EnumerateDirectories(packages))
                    foreach (var file in Directory.EnumerateFiles(folder, "*.jkmod"))
                    {
                        token.ThrowIfCancellationRequested();
                        string relative = Files.Relative(source, file);
                        try
                        {
                            AssemblyName.GetAssemblyName(file);
                        }
                        catch (BadImageFormatException)
                        {
                            throw new BuildIssue(relative, 0, "Invalid JK Runtime module.");
                        }

                        module = relative;
                        log("Map module · " + relative);
                    }

            IEnumerable<string> hints;
            try
            {
                hints = BuildMods.Recognized(source, token);
            }
            catch (InvalidDataException error)
            {
                if (layout == null)
                    throw;
                throw new BuildIssue(key, 0, error.Message, layout);
            }

            if (!mme && !legacy && module == null && !play && mods == null && !hints.Any())
                return;
            if (subscriptions == null)
                log("Offline mod check · installed files only. Play checks Steam subscriptions.");
            else
                subscriptions = new HashSet<string>(subscriptions.Select(path => Path.GetFullPath(path).TrimEnd('\\', '/')), StringComparer.OrdinalIgnoreCase);
            var paths = Locations(game, steam, subscriptions).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            BuildMods.Check(mods, play, (name, id) =>
            {
                var candidates = id == null ? paths : paths.Where(path => subscriptions == null ? Path.GetFileName(Path.GetDirectoryName(path)) == "1061090" : subscriptions.Contains(path)).ToArray();
                return Installed(name, candidates, log, token, id);
            }, hints, log);
            Version runtime = null, mapping = null;
            if (mme || module != null || play)
                runtime = Installed("JKRuntime", paths, log, token);
            if (mme)
                mapping = Installed("MegaMappingExpansion", paths, log, token);
            var missing = new List<string>();
            if (legacy && Installed("MoreBlockSizes", paths, log, token) == null)
                missing.Add("More Block Sizes");
            if (mme && mapping == null)
                missing.Add("Mega Mapping Expansion");
            if (runtime == null && (mme || module != null))
                missing.Add("JK Runtime");
            else if (runtime == null && play)
                log("JK Runtime unavailable. Live editing needs it.");
            if (mapping != null && mapping.Major == 2 && mapping.Minor == 3 && runtime != null && runtime < new Version(2, 11))
                missing.Add("JK Runtime 2.11+ for MME 2.3");
            if (missing.Count == 0)
                return;
            string issue = "Required mods not found or outdated · " + String.Join(", ", missing);
            if (play)
                throw new BuildIssue(mme ? external ?? key : module ?? "level+.png", 0, issue, external == null ? feature ?? layout : null);
            log(issue);
        }
    }
}
