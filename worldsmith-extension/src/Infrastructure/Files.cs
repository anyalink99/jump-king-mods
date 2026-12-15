using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace WorldsmithExtension
{
    internal static class Files
    {
        internal static bool IgnoredDirectory(string name)
        {
            return new[] { "bin", "obj", "temp", ".git", ".vs", ".worldsmith-extension", "saves", "savesperma" }.Contains(name, StringComparer.OrdinalIgnoreCase);
        }

        internal static bool IgnoredFile(string name)
        {
            return name.EndsWith(".temp", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".worldsmith-backup", StringComparison.OrdinalIgnoreCase) || name.Equals("worldsmith-extension.xml", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool CompiledHasSource(string file, string root)
        {
            return Path.GetExtension(file).Equals(".xnb", StringComparison.OrdinalIgnoreCase) &&
                (new[] { ".png", ".bmp", ".wav", ".mp3" }.Any(ext => File.Exists(Path.ChangeExtension(file, ext))) ||
                String.Equals(Path.GetFullPath(file), Path.Combine(Path.GetFullPath(root), "level.xnb"), StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(root, "visual_level.png")));
        }

        internal static bool IgnoredPath(string relative)
        {
            string[] parts = relative.Split('\\', '/');
            // bin/temp belong to the project root; an asset can use those names deeper down
            return IgnoredDirectory(parts[0]) || parts.Any(LocalDirectory);
        }

        static bool LocalDirectory(string name)
        {
            return new[] { ".git", ".vs", ".worldsmith-extension" }.Contains(name, StringComparer.OrdinalIgnoreCase);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFileAttributes(string name);

        internal static void RequirePhysicalPath(string path)
        {
            for (string current = Path.GetFullPath(path); current != null; current = Path.GetDirectoryName(current))
            {
                uint attributes = GetFileAttributes(current);
                if (attributes == UInt32.MaxValue)
                {
                    // a new output can have missing parents, but we still need to check the rest
                    int error = Marshal.GetLastWin32Error();
                    if (error == 2 || error == 3) continue;
                    throw new IOException("Can't verify path: " + current, new System.ComponentModel.Win32Exception(error));
                }
                if ((attributes & (uint)FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked project paths are not supported: " + current);
            }
        }

        internal static void PrepareOutput(string root, string output)
        {
            RequirePhysicalPath(root);
            RequirePhysicalPath(output);
            root = Path.GetFullPath(root).TrimEnd('\\', '/');
            output = Path.GetFullPath(output).TrimEnd('\\', '/');
            if (!Directory.Exists(root))
                throw new DirectoryNotFoundException(root);
            if (String.Equals(root, output, StringComparison.OrdinalIgnoreCase) || output.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose a new empty destination outside the original project.");
            if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new IOException("Choose a new empty destination.");
        }

        // only private Studio build scopes install this. publishing always hashes the deliverable
        [ThreadStatic] internal static Func<string, string> IndexedHash;
        [ThreadStatic] internal static Action<IEnumerable<string>> PrefetchHashes;
        internal static string Hash(string path)
        {
            return IndexedHash == null ? RawHash(path) : IndexedHash(path);
        }

        internal static string RawHash(string path)
        {
            // the managed fallback spends most of a large map build hashing audio
            using (var h = new SHA256Cng())
                using (var s = File.OpenRead(path))
                    return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "");
        }

        internal static void Atomic(string path, Action<Stream> write)
        {
            path = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".temp";
            try
            {
                using (var s = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    write(s);
                    s.Flush(true);
                }

                if (File.Exists(path))
                    File.Replace(temp, path, path + ".worldsmith-backup");
                else
                    File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }

        internal static void Text(string path, string value)
        {
            Atomic(path, s =>
            {
                byte[] b = Encoding.UTF8.GetBytes(value);
                s.Write(b, 0, b.Length);
            });
        }

        internal static XDocument Xml(string path)
        {
            using (var r = XmlReader.Create(path, new XmlReaderSettings{DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null}))
                return XDocument.Load(r);
        }

        internal static string Relative(string root, string path)
        {
            root = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            path = Path.GetFullPath(path);
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Path leaves the project: " + path);
            return path.Substring(root.Length);
        }

        internal static IEnumerable<string> Sources(string root)
        {
            RequirePhysicalPath(root);
            return SourceFiles(new DirectoryInfo(root), true);
        }

        static IEnumerable<string> SourceFiles(DirectoryInfo root, bool top)
        {
            // GetFiles already gives us the attributes
            // don't stat each file and walk its parents again
            foreach (var file in root.GetFiles().OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (IgnoredFile(file.Name))
                    continue;
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked files are not supported: " + file.FullName);
                yield return file.FullName;
            }

            foreach (var d in SourceChildren(root, top))
                foreach (string p in SourceFiles(d, false))
                    yield return p;
        }

        static IEnumerable<DirectoryInfo> SourceChildren(DirectoryInfo root, bool top)
        {
            foreach (var d in root.GetDirectories().OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (top ? IgnoredDirectory(d.Name) : LocalDirectory(d.Name))
                    continue;
                if ((d.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked directories are not supported in a publish source: " + d.FullName);
                yield return d;
            }
        }

        internal static IEnumerable<string> SourceDirectories(string root)
        {
            RequirePhysicalPath(root);
            return SourceDirectories(new DirectoryInfo(root), true);
        }

        static IEnumerable<string> SourceDirectories(DirectoryInfo root, bool top)
        {
            foreach (var directory in SourceChildren(root, top))
            {
                yield return directory.FullName;
                foreach (string child in SourceDirectories(directory, false))
                    yield return child;
            }
        }

        internal static void MapDirectories(string output)
        {
            if (!File.Exists(Path.Combine(output, "level_settings.xml"))) return;
            // the game enumerates these even when there are no custom resources
            foreach (string folder in new[] { "audio/background/data", "audio/music/event_music", "ending", "king", "particles",
                "props/hidden wall props", "props/hidden_walls/textures", "props/messages", "props/textures/old_man/lines",
                "props/textures/old_man/merchant", "props/textures/raven", "screens/background", "screens/midground", "screens/foreground",
                "screens/masks", "screens/scrolling/textures" })
                Directory.CreateDirectory(Path.Combine(output, folder));
        }

        internal static void CopyDirectories(string root, string output)
        {
            foreach (string directory in SourceDirectories(root))
            {
                string target = Path.Combine(output, Relative(root, directory));
                RequirePhysicalPath(target);
                Directory.CreateDirectory(target);
            }
        }

        internal static string Fingerprint(string root)
        {
            return SourceFingerprint(root, CancellationToken.None);
        }

        internal static string SourceFingerprint(string root, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var value = new StringBuilder();
            foreach (string directory in SourceDirectories(root))
                value.Append(Relative(root, directory)).Append(":directory\n");
            foreach (string f in Sources(root))
            {
                token.ThrowIfCancellationRequested();
                value.Append(Relative(root, f)).Append(':').Append(Hash(f)).Append('\n');
            }
            if (File.Exists(Path.Combine(root, "level.png")) && File.Exists(Path.Combine(root, "visual_level.png")))
                value.Append("collisionSource:").Append(Layout.CollisionSource(root)).Append('\n');
            string config = Path.Combine(root, "worldsmith-extension.xml");
            if (File.Exists(config))
            {
                RequirePhysicalPath(config);
                value.Append("worldsmith-extension.xml:").Append(Hash(config)).Append('\n');
            }

            using (var h = SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(value.ToString()))).Replace("-", "");
        }

        static IEnumerable<FileSystemInfo> ContentItems(DirectoryInfo root)
        {
            if ((root.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked build content is not supported: " + root);
            foreach (var item in root.EnumerateFileSystemInfos())
            {
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked build content is not supported: " + item.FullName);
                yield return item;
                var folder = item as DirectoryInfo;
                if (folder != null)
                    foreach (var child in ContentItems(folder))
                        yield return child;
            }
        }

        internal static IEnumerable<string> ContentEntries(string root)
        {
            return ContentItems(new DirectoryInfo(root)).Select(item => item.FullName);
        }

        internal static string ContentFingerprint(string root, CancellationToken token = default(CancellationToken), Action<string, string> inspect = null)
        {
            token.ThrowIfCancellationRequested();
            var text = new StringBuilder();
            var entries = ContentItems(new DirectoryInfo(root)).OrderBy(p => p.FullName, StringComparer.OrdinalIgnoreCase).ToArray();
            if (PrefetchHashes != null) PrefetchHashes(entries.OfType<FileInfo>().Select(item => item.FullName));
            foreach (var item in entries)
            {
                token.ThrowIfCancellationRequested();
                string path = item.FullName;
                bool directory = item is DirectoryInfo;
                string digest = directory ? "directory" : Hash(path);
                if (!directory && inspect != null) inspect(path, digest);
                text.Append(Relative(root, path)).Append(':').Append(digest).Append('\n');
            }

            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-", "");
        }
    }
}
