using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal static class BuildMods
    {
        internal const string FileName = ".worldsmith-extension/mods.xml";
        internal static HashSet<string> Subscriptions(string worker, Action<string> log, CancellationToken token)
        {
            var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool complete = false;
            WorkerProcess.Run(worker, "--studio-mod-status", Path.GetDirectoryName(worker), line =>
            {
                if (line == "Subscriptions checked")
                    complete = true;
                if (line.StartsWith("Installed ", StringComparison.Ordinal))
                    installed.Add(Path.GetFullPath(line.Substring(10)));
            }, "Couldn't check Jump King subscriptions.", token);
            if (!complete)
                throw new IOException("Missing response from the subscription check. Update the Studio worker.");
            log("Jump King · " + installed.Count + " subscribed Workshop items ready");
            return installed;
        }

        internal static XElement Declarations(MapProject map, IDictionary<string, byte[]> drafts)
        {
            foreach (string folder in new[]
            {
                map.Root,
                map.Images
            }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string path = BuildInputs.Inside(folder, FileName);
                XElement root;
                byte[] bytes;
                if (drafts.TryGetValue(path, out bytes))
                {
                    if (bytes == null)
                        return null;
                    try
                    {
                        using (var stream = new MemoryStream(bytes))
                        using (var reader = System.Xml.XmlReader.Create(stream, new System.Xml.XmlReaderSettings { XmlResolver = null }))
                            root = XElement.Load(reader, LoadOptions.SetLineInfo);
                    }
                    catch (System.Xml.XmlException error)
                    {
                        throw new BuildIssue(FileName, 0, error.Message, error.LineNumber, error.LinePosition);
                    }
                }
                else if (File.Exists(path))
                    root = BuildAudit.Read(folder, FileName);
                else
                    continue;
                Validate(root);
                return root;
            }

            return null;
        }

        static bool Optional(XElement node)
        {
            var value = (string)node.Attribute("optional");
            bool result;
            if (value == null)
                return node.Name == "Resource" && Optional(node.Parent);
            if (!Boolean.TryParse(value, out result))
                throw new BuildIssue(FileName, 0, "Use true or false for optional.", node);
            return result;
        }

        internal static void Validate(XElement root)
        {
            if (root.Name != "MapMods" || (string)root.Attribute("version") != "1")
                throw new BuildIssue(FileName, 0, "Expected MapMods version 1.", root);
            var assemblies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var mod in root.Elements())
            {
                string name = (string)mod.Attribute("assembly");
                Version version;
                ulong id;
                if (mod.Name != "Mod" || String.IsNullOrWhiteSpace(name) || name.Trim() != name || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !assemblies.Add(name) || mod.Attribute("minVersion") != null && !Version.TryParse((string)mod.Attribute("minVersion"), out version) || mod.Attribute("workshop") != null && (!UInt64.TryParse((string)mod.Attribute("workshop"), out id) || id == 0))
                    throw new BuildIssue(FileName, 0, "Check the unique assembly name, Workshop ID and minimum version.", mod);
                Optional(mod);
                foreach (var entry in mod.Elements())
                {
                    string key = ((string)entry.Attribute("path") ?? "").Replace('\\', '/');
                    if (entry.Name != "Resource" || !paths.Add(key) || key.Split('/').Any(s => String.IsNullOrWhiteSpace(s) || s == "." || s == ".." || s.EndsWith(".") || s.Trim() != s || s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) || Files.IgnoredPath(key))
                        throw new BuildIssue(FileName, 0, "Invalid or duplicate resource path " + key, entry);
                    Optional(entry);
                }
            }
        }

        internal static void Resources(XElement root, string content, Action<string> log)
        {
            if (root == null)
                return;
            var issues = new List<BuildIssue>();
            foreach (var entry in root.Descendants("Resource"))
            {
                string key = (string)entry.Attribute("path");
                if (File.Exists(BuildInputs.Inside(content, key)))
                    continue;
                string missing = entry.Parent.Attribute("assembly").Value + " · missing " + key;
                if (Optional(entry))
                    log("Optional resource · " + missing);
                else
                    issues.Add(new BuildIssue(FileName, 0, missing, entry));
            }

            BuildIssue.ThrowIfAny(issues);
        }

        internal static void Check(XElement root, bool play, Func<string, string, Version> installed, IEnumerable<string> hints, Action<string> log)
        {
            var issues = new List<BuildIssue>();
            var declared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (root != null)
                foreach (var mod in root.Elements("Mod"))
                {
                    string name = (string)mod.Attribute("assembly");
                    declared.Add(name);
                    var current = installed(name, (string)mod.Attribute("workshop"));
                    Version minimum;
                    Version.TryParse((string)mod.Attribute("minVersion"), out minimum);
                    if (current != null && (minimum == null || current >= minimum))
                        continue;
                    bool optional = Optional(mod);
                    string message = (optional ? "Optional " : "Required ") + name + (minimum == null ? "" : " " + minimum + "+") + " missing, inactive or outdated.";
                    if (play && !optional)
                        issues.Add(new BuildIssue(FileName, 0, message, mod));
                    else
                        log(message);
                }

            // the same RGB can belong to a different mod. only explicit requirements block Play.
            foreach (string hint in hints.Except(declared, StringComparer.OrdinalIgnoreCase))
                if (installed(hint, null) == null)
                    log("Block color matches " + hint + ". Check whether this map needs it.");
            BuildIssue.ThrowIfAny(issues);
        }

        static readonly Lazy<Dictionary<int, string[]>> registry = new Lazy<Dictionary<int, string[]>>(() =>
        {
            var colors = new Dictionary<int, HashSet<string>>();
            using (var stream = new StreamReader(typeof(BuildMods).Assembly.GetManifestResourceStream("Studio.Registry")))
            {
                dynamic data = new JavaScriptSerializer
                {
                    MaxJsonLength = 16000000
                }.DeserializeObject(stream.ReadToEnd());
                foreach (dynamic factory in data["factories"])
                    foreach (dynamic range in factory["rgb_ranges"])
                        for (int b = range[2]; b <= range[3]; b++)
                        {
                            int rgb = (range[0] << 16) | (range[1] << 8) | b;
                            if (!colors.ContainsKey(rgb))
                                colors[rgb] = new HashSet<string>();
                            colors[rgb].Add(factory["assembly"]);
                        }
            }

            return colors.Where(pair => !pair.Value.Contains("JumpKing")).ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
        });
        internal static string[] Owners(int rgb)
        {
            string[] names;
            return registry.Value.TryGetValue(rgb & 0xffffff, out names) ? names : new string[0];
        }

        internal static IEnumerable<string> Recognized(string root, CancellationToken token)
        {
            var pixel = Layout.DeclaredPixelLayout(root);
            string key = pixel != null ? pixel.Image + ".png" : File.Exists(Path.Combine(root, "level+.png")) ? "level+.png" : Layout.CollisionSource(root) == "atlas" ? "level.png" : "visual_level.png";
            string file = BuildInputs.Inside(root, key);
            var names = new HashSet<string>();
            if (File.Exists(Path.Combine(root,"language.xml"))) names.Add("MoreTextOptions");
            if (File.Exists(Path.Combine(root,"switchBlocksMod","blocks.xml"))) names.Add("SwitchBlocks");
            if (!File.Exists(file))
                return names;
            using (var image = Collision.Read(file))
            {
                var rect = new Rectangle(0, 0, image.Width, image.Height);
                var bits = image.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    var palette = registry.Value;
                    var row = new int[image.Width];
                    int last = 0;
                    for (int y = 0; y < image.Height; y++)
                    {
                        token.ThrowIfCancellationRequested();
                        Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), row, 0, row.Length);
                        foreach (int pixelValue in row)
                        {
                            if (pixelValue == last || (pixelValue >> 24) == 0)
                                continue;
                            last = pixelValue;
                            string[] owners;
                            if (palette.TryGetValue(pixelValue & 0xffffff, out owners))
                                names.UnionWith(owners);
                        }
                    }
                }
                finally
                {
                    image.UnlockBits(bits);
                }
            }

            return names;
        }
    }
}
