using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace JKRuntime.World
{
    /// <summary>A discovered map configuration XML file or embedded MapConfig section.</summary>
    public sealed class MapConfigSource
    {
        private readonly string embeddedXml;

        public string RootTag { get; private set; }
        public string FilePath { get; private set; }
        public string RelativePath { get; private set; }
        public string SourceFileRelativePath { get; private set; }
        public bool Embedded { get; private set; }
        public string DirectoryPath { get { return Path.GetDirectoryName(FilePath); } }

        internal MapConfigSource(string rootTag, string filePath, string relativePath, string sourceFileRelativePath, string embeddedXml)
        {
            RootTag = rootTag;
            FilePath = filePath;
            RelativePath = relativePath;
            SourceFileRelativePath = sourceFileRelativePath;
            Embedded = embeddedXml != null;
            this.embeddedXml = embeddedXml;
        }

        /// <summary>Read the raw XML text for this config source.</summary>
        public string OpenText()
        {
            return Embedded ? embeddedXml : File.ReadAllText(FilePath);
        }

        /// <summary>Open a TextReader over this config source.</summary>
        public TextReader OpenReader()
        {
            return Embedded ? (TextReader)new StringReader(embeddedXml) : File.OpenText(FilePath);
        }

        /// <summary>Load this config source as an XElement with safe XML settings.</summary>
        public XElement LoadElement(int maxCharacters = 16 * 1024 * 1024)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = maxCharacters };
            using (var text = OpenReader())
            using (var reader = XmlReader.Create(text, settings))
                return XElement.Load(reader, LoadOptions.SetLineInfo);
        }
    }

    /// <summary>
    /// Root-tag-based discovery for map configuration XML files.
    /// Authors can place configs in the map root, any non-vanilla subfolder, legacy mod paths,
    /// or inside a shared MapConfig container file.
    /// </summary>
    public static class MapFiles
    {
        public const string ContainerTag = "MapConfig";
        private const int MaximumXmlFiles = 4096;
        private const long MaximumFileBytes = 16L * 1024 * 1024;

        private static readonly HashSet<string> SkippedTopDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "audio", "font", "king", "particles", "docs", "examples", "sdk", "reference", "recipes"
        };

        private static readonly HashSet<string> SkippedRelativeDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "props/textures",
            "props/hidden_walls",
            "props/mega-mapping-expansion/preview",
            "screens/background",
            "screens/midground",
            "screens/foreground",
            "screens/scrolling",
            "jk-runtime/modules"
        };

        private static readonly HashSet<string> SkippedFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "level_settings.xml",
            "location_settings.xml",
            "earthquake_settings.xml",
            "skin_settings.xml",
            "set_settings.xml",
            "cosmetic_settings.xml",
            "values.xml"
        };

        private static readonly HashSet<string> IgnoredRootTags = new HashSet<string>(StringComparer.Ordinal)
        {
            "LevelSettings",
            "PropCollection",
            "RaymanCollection",
            "OldManSettings",
            "MerchantSettings",
            "LocationSettings",
            "AmbienceSaveValues",
            "SkinSettings",
            "EarthquakeSettings",
            "SetSettings",
            "ReskinSettings",
            "ScrollingBackground",
            "ScrollingLayer",
            "ModuleManifest",
            "MappingFragment"
        };

        private sealed class Index
        {
            internal string Root;
            internal MapConfigSource[] Sources = new MapConfigSource[0];
            internal string[] Errors = new string[0];
            internal string[] ContainerErrors = new string[0];
            internal Dictionary<string, string> FileErrors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            internal string[] ContainerFiles = new string[0];
        }

        private static Index pinned;

        internal static void Prepare(string root)
        {
            if (string.IsNullOrWhiteSpace(root)) { pinned = null; return; }
            pinned = Scan(root);
        }

        internal static void Clear() { pinned = null; }

        /// <summary>Drop any cached scan for the given map root (or all cached scans when root is null).</summary>
        public static void Invalidate(string root = null)
        {
            if (root == null) { pinned = null; return; }
            if (pinned != null && string.Equals(pinned.Root, NormalizeRoot(root), StringComparison.OrdinalIgnoreCase))
                pinned = null;
        }

        /// <summary>Find a single config matching rootTag anywhere in the map. Throws if more than one match exists.</summary>
        public static MapConfigSource FindSingle(string root, string rootTag, string legacyRelativePath = null)
        {
            if (string.IsNullOrWhiteSpace(rootTag)) throw new ArgumentException("Root tag is required", "rootTag");
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return null;
            var index = GetIndex(root);
            if (index.ContainerErrors.Length > 0)
                throw new InvalidDataException(index.ContainerErrors[0]);
            var matches = index.Sources.Where(s => string.Equals(s.RootTag, rootTag, StringComparison.Ordinal)).ToArray();
            if (matches.Length == 1) return matches[0];
            if (matches.Length > 1)
                throw new InvalidDataException("Duplicate " + rootTag + " config files: " + string.Join(", ", matches.Select(m => m.RelativePath)) + ". Keep only one.");

            // surface syntax errors on expected filenames rather than silently treating the config as missing
            if (!string.IsNullOrWhiteSpace(legacyRelativePath))
            {
                string normalizedLegacy = NormalizeRelative(legacyRelativePath);
                string error;
                if (index.FileErrors.TryGetValue(normalizedLegacy, out error))
                    throw new InvalidDataException(error);
                string fileName = Path.GetFileName(normalizedLegacy);
                foreach (var pair in index.FileErrors)
                    if (string.Equals(Path.GetFileName(pair.Key), fileName, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(pair.Value);
            }
            return null;
        }

        /// <summary>Find all configs matching rootTag in the map, sorted by relative path.</summary>
        public static MapConfigSource[] FindAll(string root, string rootTag)
        {
            if (string.IsNullOrWhiteSpace(rootTag)) throw new ArgumentException("Root tag is required", "rootTag");
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return new MapConfigSource[0];
            return GetIndex(root).Sources.Where(s => string.Equals(s.RootTag, rootTag, StringComparison.Ordinal)).ToArray();
        }

        /// <summary>List all discovered mod config sources in the map.</summary>
        public static MapConfigSource[] List(string root)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return new MapConfigSource[0];
            return (MapConfigSource[])GetIndex(root).Sources.Clone();
        }

        /// <summary>List distinct relative file paths for all discovered mod configs, MapConfig containers, and their Include targets.</summary>
        public static string[] ListFiles(string root)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return new string[0];
            string fullRoot = NormalizeRoot(root);
            string boundary = fullRoot + Path.DirectorySeparatorChar;
            var index = GetIndex(fullRoot);
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Queue<string>();
            foreach (var source in index.Sources)
                if (files.Add(source.SourceFileRelativePath)) pending.Enqueue(source.SourceFileRelativePath);
            foreach (var container in index.ContainerFiles)
                if (files.Add(container)) pending.Enqueue(container);

            while (pending.Count > 0)
            {
                string relative = pending.Dequeue();
                string full = Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(full)) continue;
                try
                {
                    using (var reader = XmlReader.Create(full, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 16 * 1024 * 1024 }))
                    {
                        while (reader.Read())
                        {
                            if (reader.NodeType != XmlNodeType.Element || !string.Equals(reader.LocalName, "Include", StringComparison.Ordinal)) continue;
                            string src = reader.GetAttribute("src");
                            if (string.IsNullOrWhiteSpace(src)) continue;
                            string resolved = ResolveRelative(fullRoot, full, src);
                            string name = resolved.Substring(boundary.Length).Replace('\\', '/');
                            if (files.Add(name))
                            {
                                if (files.Count > MaximumXmlFiles) throw new InvalidDataException("Too many map config files");
                                pending.Enqueue(name);
                            }
                        }
                    }
                }
                catch (XmlException) { }
            }
            return files.OrderBy(p => p, StringComparer.Ordinal).ToArray();
        }

        /// <summary>Return any XML discovery errors observed while scanning the map root.</summary>
        public static string[] GetErrors(string root)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return new string[0];
            return (string[])GetIndex(root).Errors.Clone();
        }

        /// <summary>Human-readable summary of discovered configs for diagnostics and the in-game inspector.</summary>
        public static string[] Describe(string root)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return new string[0];
            var index = GetIndex(root);
            var lines = new List<string>();
            foreach (var s in index.Sources)
                lines.Add(s.RootTag + " <- " + s.RelativePath);
            foreach (var e in index.Errors)
                lines.Add("ERROR: " + e);
            return lines.ToArray();
        }

        /// <summary>
        /// Resolve an include or asset path safely inside mapRoot.
        /// Paths starting with ./ or ../ resolve relative to currentFilePath; other relative paths resolve from mapRoot
        /// (or from currentFilePath if defaultToCurrentFile is true).
        /// </summary>
        public static string ResolveRelative(string mapRoot, string currentFilePath, string targetPath, bool defaultToCurrentFile = true)
        {
            if (string.IsNullOrWhiteSpace(targetPath)) throw new InvalidDataException("Empty relative path");
            if (Path.IsPathRooted(targetPath)) throw new InvalidDataException("Absolute paths are not allowed: " + targetPath);
            string fullRoot = NormalizeRoot(mapRoot);
            string boundary = fullRoot + Path.DirectorySeparatorChar;
            bool explicitLocal = targetPath.StartsWith("./", StringComparison.Ordinal) || targetPath.StartsWith(".\\", StringComparison.Ordinal)
                || targetPath.StartsWith("../", StringComparison.Ordinal) || targetPath.StartsWith("..\\", StringComparison.Ordinal);
            string baseDir = (explicitLocal || defaultToCurrentFile) && !string.IsNullOrWhiteSpace(currentFilePath)
                ? Path.GetDirectoryName(Path.GetFullPath(currentFilePath))
                : fullRoot;
            string combined = Path.GetFullPath(Path.Combine(baseDir, targetPath));
            if (!combined.StartsWith(boundary, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Path escapes map root: " + targetPath);
            return combined;
        }

        internal static object Diagnostics()
        {
            if (pinned == null) return new { root = "", files = new string[0], errors = new string[0] };
            return new
            {
                root = pinned.Root,
                files = pinned.Sources.Select(s => s.RootTag + " <- " + s.RelativePath).ToArray(),
                errors = pinned.Errors
            };
        }

        private static Index GetIndex(string root)
        {
            string normalized = NormalizeRoot(root);
            if (pinned != null && string.Equals(pinned.Root, normalized, StringComparison.OrdinalIgnoreCase))
                return pinned;
            return Scan(normalized);
        }

        private static string NormalizeRoot(string root)
        {
            return Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static string NormalizeRelative(string path)
        {
            return path.Replace('\\', '/').TrimStart('/');
        }

        private static Index Scan(string root)
        {
            string fullRoot = NormalizeRoot(root);
            var index = new Index { Root = fullRoot };
            if (!Directory.Exists(fullRoot)) return index;
            string boundary = fullRoot + Path.DirectorySeparatorChar;
            var sources = new List<MapConfigSource>();
            var errors = new List<string>();
            var containerErrors = new List<string>();
            var containers = new List<string>();
            var visitedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var directories = new Stack<string>();
            directories.Push(fullRoot);
            int inspected = 0;

            while (directories.Count > 0)
            {
                string dir = directories.Pop();
                string[] subdirs;
                try { subdirs = Directory.GetDirectories(dir); }
                catch { continue; }
                Array.Sort(subdirs, StringComparer.OrdinalIgnoreCase);
                for (int i = subdirs.Length - 1; i >= 0; i--)
                {
                    string sub = subdirs[i];
                    if (ShouldSkipDirectory(fullRoot, boundary, sub)) continue;
                    directories.Push(sub);
                }

                string[] xmlFiles;
                try { xmlFiles = Directory.GetFiles(dir, "*.xml"); }
                catch { continue; }
                Array.Sort(xmlFiles, StringComparer.OrdinalIgnoreCase);
                foreach (string file in xmlFiles)
                {
                    string rel = file.Substring(boundary.Length).Replace('\\', '/');
                    if (ShouldSkipFile(rel)) continue;
                    if (++inspected > MaximumXmlFiles)
                    {
                        errors.Add("Map XML scan exceeded " + MaximumXmlFiles + " files");
                        break;
                    }
                    IndexFile(fullRoot, boundary, file, rel, visitedFiles, sources, containers, errors, containerErrors, index.FileErrors, 0);
                }
                if (inspected > MaximumXmlFiles) break;
            }

            index.Sources = sources
                .OrderBy(s => s.RelativePath, StringComparer.Ordinal)
                .ThenBy(s => s.RootTag, StringComparer.Ordinal)
                .ToArray();
            index.Errors = errors.ToArray();
            index.ContainerErrors = containerErrors.ToArray();
            index.ContainerFiles = containers.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p, StringComparer.Ordinal).ToArray();
            return index;
        }

        private static void IndexFile(
            string fullRoot,
            string boundary,
            string fullPath,
            string rel,
            HashSet<string> visitedFiles,
            List<MapConfigSource> sources,
            List<string> containers,
            List<string> errors,
            List<string> containerErrors,
            Dictionary<string, string> fileErrors,
            int depth)
        {
            if (depth > 16)
            {
                string msg = rel + ": MapConfig include depth exceeded";
                RecordError(rel, msg, errors, fileErrors);
                containerErrors.Add(msg);
                return;
            }
            if (!visitedFiles.Add(fullPath)) return;

            FileInfo info;
            try { info = new FileInfo(fullPath); }
            catch { return; }
            if (!info.Exists || info.Length == 0 || info.Length > MaximumFileBytes) return;

            string rootTag;
            try
            {
                rootTag = PeekRootTag(fullPath);
            }
            catch (Exception ex)
            {
                RecordError(rel, rel + ": " + ex.Message, errors, fileErrors);
                return;
            }
            if (string.IsNullOrEmpty(rootTag) || IgnoredRootTags.Contains(rootTag)) return;

            if (string.Equals(rootTag, ContainerTag, StringComparison.Ordinal))
            {
                containers.Add(rel);
                IndexContainer(fullRoot, boundary, fullPath, rel, visitedFiles, sources, containers, errors, containerErrors, fileErrors, depth);
                return;
            }

            sources.Add(new MapConfigSource(rootTag, fullPath, rel, rel, null));
        }

        private static void IndexContainer(
            string fullRoot,
            string boundary,
            string fullPath,
            string rel,
            HashSet<string> visitedFiles,
            List<MapConfigSource> sources,
            List<string> containers,
            List<string> errors,
            List<string> containerErrors,
            Dictionary<string, string> fileErrors,
            int depth)
        {
            try
            {
                XElement root;
                using (var reader = XmlReader.Create(fullPath, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = (int)MaximumFileBytes }))
                    root = XElement.Load(reader, LoadOptions.SetLineInfo);
                if (root.Name != ContainerTag || (string)root.Attribute("version") != "1")
                    throw new InvalidDataException("Expected MapConfig version=\"1\"");
                foreach (var attr in root.Attributes())
                    if (attr.Name != "version")
                        throw new InvalidDataException("Unknown MapConfig attribute @" + attr.Name);

                foreach (var child in root.Elements())
                {
                    string name = child.Name.LocalName;
                    if (string.Equals(name, "Include", StringComparison.Ordinal))
                    {
                        string src = (string)child.Attribute("src");
                        if (string.IsNullOrWhiteSpace(src))
                            throw new InvalidDataException("MapConfig Include requires src");
                        string target = ResolveRelative(fullRoot, fullPath, src, true);
                        if (!File.Exists(target))
                            throw new InvalidDataException("Included config not found: " + src);
                        string targetRel = target.Substring(boundary.Length).Replace('\\', '/');
                        IndexFile(fullRoot, boundary, target, targetRel, visitedFiles, sources, containers, errors, containerErrors, fileErrors, depth + 1);
                        continue;
                    }
                    if (IgnoredRootTags.Contains(name)) continue;
                    string xml = child.ToString(SaveOptions.DisableFormatting);
                    sources.Add(new MapConfigSource(name, fullPath, rel + "#" + name, rel, xml));
                }
            }
            catch (Exception ex)
            {
                string msg = rel + ": " + ex.Message;
                RecordError(rel, msg, errors, fileErrors);
                containerErrors.Add(msg);
            }
        }

        private static void RecordError(string rel, string message, List<string> errors, Dictionary<string, string> fileErrors)
        {
            errors.Add(message);
            if (!fileErrors.ContainsKey(rel)) fileErrors.Add(rel, message);
        }

        private static string PeekRootTag(string path)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 65536 };
            using (var stream = File.OpenRead(path))
            using (var reader = XmlReader.Create(stream, settings))
            {
                while (reader.Read())
                {
                    if (reader.NodeType == XmlNodeType.Element)
                        return string.IsNullOrEmpty(reader.NamespaceURI) ? reader.LocalName : null;
                }
            }
            return null;
        }

        private static bool ShouldSkipDirectory(string fullRoot, string boundary, string dir)
        {
            string name = Path.GetFileName(dir);
            if (string.IsNullOrEmpty(name) || name[0] == '.') return true;
            // a nested subfolder with its own level_settings.xml or level.xnb is a separate map/build copy, not a config folder
            if (File.Exists(Path.Combine(dir, "level_settings.xml")) || File.Exists(Path.Combine(dir, "level.xnb")) || File.Exists(Path.Combine(dir, "project.toml"))) return true;
            string rel = dir.Substring(boundary.Length).Replace('\\', '/');
            if (rel.IndexOf('/') < 0 && SkippedTopDirectories.Contains(rel)) return true;
            if (SkippedRelativeDirectories.Contains(rel)) return true;
            return false;
        }

        private static bool ShouldSkipFile(string rel)
        {
            string fileName = Path.GetFileName(rel);
            if (string.IsNullOrEmpty(fileName) || fileName[0] == '.') return true;
            if (SkippedFileNames.Contains(fileName)) return true;
            if (fileName.EndsWith(".Settings.xml", StringComparison.OrdinalIgnoreCase)) return true;
            if (rel.StartsWith("props/prop", StringComparison.OrdinalIgnoreCase) && rel.IndexOf('/', 6) < 0) return true;
            if (rel.StartsWith("ending/custom_", StringComparison.OrdinalIgnoreCase) && rel.IndexOf('/', 7) < 0) return true;
            return false;
        }
    }
}
