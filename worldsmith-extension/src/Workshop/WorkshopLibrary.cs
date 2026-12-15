using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml.Linq;

namespace WorldsmithExtension
{
    internal sealed class WorkshopEntry
    {
        internal ulong Id, Owner;
        internal string Title, Description, Category, PreviewUrl;
        internal string[] Tags = new string[0];
        internal int Visibility = 2;
        internal XElement Encode()
        {
            return new XElement("Item", new XAttribute("id", Id), new XAttribute("owner", Owner),
                new XAttribute("visibility", Visibility), new XAttribute("category", Category ?? ""),
                new XElement("Title", Title), new XElement("Description", Description), new XElement("Preview", PreviewUrl),
                new XElement("Tags", Tags.Select(tag => new XElement("Tag", tag))));
        }

        internal static WorkshopEntry Decode(XElement item)
        {
            return new WorkshopEntry
            {
                Id = (ulong)item.Attribute("id"), Owner = (ulong)item.Attribute("owner"), Visibility = (int)item.Attribute("visibility"),
                Category = (string)item.Attribute("category"), Title = (string)item.Element("Title"), Description = (string)item.Element("Description"),
                PreviewUrl = (string)item.Element("Preview"), Tags = item.Element("Tags").Elements("Tag").Select(tag => tag.Value).ToArray()
            };
        }
        public override string ToString() { return Title + "  (" + Category + ", " + Id + ")"; }
    }

    internal sealed class WorkshopFolder
    {
        internal ulong Id;
        internal string Root;
    }

    internal sealed class WorkshopLibrary
    {
        static readonly object Gate = new object();
        static readonly Dictionary<string, long> Revisions = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        long revision = -1;
        readonly string file;
        internal WorkshopLibrary(string path) { file = Path.GetFullPath(path); }
        XDocument cached;
        long cachedTicks = -1, cachedLength = -1;
        bool recovered;
        static XDocument Validated(string path)
        {
            var document = Files.Xml(path);
            if (document.Root == null || document.Root.Name != "WorkshopLibrary") throw new InvalidDataException("Invalid Workshop library root.");
            foreach (var folder in document.Root.Elements("Folder"))
            {
                ulong id;
                string root = (string)folder.Attribute("path");
                if (!UInt64.TryParse((string)folder.Attribute("id"), out id) || String.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root))
                    throw new InvalidDataException("Invalid Workshop folder link.");
                Path.GetFullPath(root);
            }
            foreach (var item in document.Root.Elements("Item"))
            {
                ulong id, owner; int visibility;
                if (!UInt64.TryParse((string)item.Attribute("id"), out id) || id == 0 ||
                    !UInt64.TryParse((string)item.Attribute("owner"), out owner) ||
                    !Int32.TryParse((string)item.Attribute("visibility"), out visibility) || visibility < 0 || visibility > 3 ||
                    item.Element("Tags") == null || item.Element("Title") == null)
                    throw new InvalidDataException("Invalid Workshop item metadata.");
            }
            return document;
        }
        XDocument Read()
        {
            lock (Gate)
            {
                if (!File.Exists(file)) return new XDocument(new XElement("WorkshopLibrary"));
                long latest; Revisions.TryGetValue(file, out latest);
                var info = new FileInfo(file);
                if (cached != null && revision == latest && info.LastWriteTimeUtc.Ticks == cachedTicks && info.Length == cachedLength)
                    return new XDocument(cached);
                recovered = false;
                try { cached = Validated(file); }
                catch (Exception error)
                {
                    if (!(error is System.Xml.XmlException || error is InvalidDataException || error is ArgumentException)) throw;
                    string backup = file + ".worldsmith-backup";
                    if (!File.Exists(backup)) throw new InvalidDataException("Workshop library is damaged. Restore " + file + " from a backup.", error);
                    cached = Validated(backup);
                    recovered = true;
                }
                revision = latest;
                cachedTicks = info.LastWriteTimeUtc.Ticks; cachedLength = info.Length;
                return new XDocument(cached);
            }
        }
        void Save(XDocument document)
        {
            if (recovered && File.Exists(file)) File.Copy(file, file + ".damaged-" + Guid.NewGuid().ToString("N"), false);
            Files.Text(file, document.ToString());
            long latest; Revisions.TryGetValue(file, out latest); Revisions[file] = latest + 1;
            cached = null; recovered = false;
        }

        // Studio and classic can both be open. a refresh mustn't undo a link saved by the other one
        void Change(Action<XElement> change)
        {
            using (var mutex = new Mutex(false, @"Local\WorldsmithExtensionWorkshopLibrary"))
            {
                try
                {
                    if (!mutex.WaitOne(2000)) throw new IOException("Workshop library is busy. Please try again.");
                }
                catch (AbandonedMutexException) { }
                try
                {
                    lock (Gate)
                    {
                        cached = null;
                        var document = Read();
                        change(document.Root);
                        Save(document);
                    }
                }
                finally { mutex.ReleaseMutex(); }
            }
        }

        internal static bool SameFolder(string left, string right)
        {
            return !String.IsNullOrWhiteSpace(left) && !String.IsNullOrWhiteSpace(right) &&
                String.Equals(Path.GetFullPath(left).TrimEnd('\\', '/'), Path.GetFullPath(right).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }

        internal static List<WorkshopFolder> ReadLegacy(string path)
        {
            if (!File.Exists(path)) return new List<WorkshopFolder>();
            return Files.Xml(path).Descendants("CachedUGC").Select(element => new WorkshopFolder
            { Id = (ulong?)element.Element("id") ?? 0, Root = (string)element.Element("value") })
                .Where(folder => folder.Id != 0 && !String.IsNullOrWhiteSpace(folder.Root) && Path.IsPathRooted(folder.Root)).ToList();
        }

        internal List<WorkshopFolder> Folders()
        {
            return Read().Root.Elements("Folder").Select(element => new WorkshopFolder
            { Id = (ulong)element.Attribute("id"), Root = (string)element.Attribute("path") }).ToList();
        }

        internal void Link(string root, ulong id)
        {
            if (!Directory.Exists(root)) throw new InvalidDataException("Choose an existing project folder and Workshop item.");
            root = Path.GetFullPath(root).TrimEnd('\\', '/');
            Change(library =>
            {
                library.Elements("Folder").Where(element => SameFolder((string)element.Attribute("path"), root)).Remove();
                library.AddFirst(new XElement("Folder", new XAttribute("id", id), new XAttribute("path", root)));
            });
        }

        internal void Remember(IEnumerable<WorkshopEntry> entries, ulong refreshOwner = 0)
        {
            var fresh = entries.ToList();
            if (refreshOwner != 0 && fresh.Any(entry => entry.Owner != refreshOwner))
                throw new InvalidOperationException("Workshop account changed during refresh.");
            Change(library =>
            {
                if (refreshOwner != 0) library.Elements("Item").Where(item => (ulong)item.Attribute("owner") == refreshOwner).Remove();
                foreach (var item in fresh)
                {
                    library.Elements("Item").Where(element => (ulong)element.Attribute("id") == item.Id).Remove();
                    library.Add(item.Encode());
                }
            });
        }

        internal List<WorkshopEntry> Items()
        {
            return Read().Root.Elements("Item").Select(WorkshopEntry.Decode).ToList();
        }

        internal static ulong ResolveId(string root, ulong nativeId, IEnumerable<WorkshopFolder> preferred, IEnumerable<WorkshopFolder> imported)
        {
            string receipt = Path.Combine(root, ".worldsmith-extension", "workshop.xml");
            ulong receiptId = File.Exists(receipt) ? (ulong?)Files.Xml(receipt).Root.Attribute("id") ?? 0 : 0;
            var saved = preferred.Where(folder => SameFolder(folder.Root, root)).Select(folder => folder.Id).Distinct().ToArray();
            if (saved.Length == 1) return saved[0];
            var explicitIds = new[] { nativeId, receiptId }.Where(id => id != 0).Distinct().ToArray();
            if (explicitIds.Length > 1) throw new InvalidDataException("This project contains conflicting Workshop links. Choose its item on the Workshop page and select the project folder again.");
            if (explicitIds.Length == 1) return explicitIds[0];
            var legacy = imported.Where(folder => SameFolder(folder.Root, root)).Select(folder => folder.Id).Distinct().ToArray();
            if (legacy.Length > 1) throw new InvalidDataException("Legacy linked this folder to several Workshop items. Select the intended item on the Workshop page.");
            return legacy.Length == 1 ? legacy[0] : 0;
        }

        internal static string ProjectTitle(string root, string category, string savedName, WorkshopEntry item)
        {
            // keep the name the author picked, even if level_settings.xml
            // still says Sample Level
            if (!String.IsNullOrWhiteSpace(savedName)) return savedName;
            if (item != null && !String.IsNullOrWhiteSpace(item.Title)) return item.Title;
            return LocalTitle(root, category);
        }

        internal static string LocalTitle(string root, string category)
        {
            string file = Path.Combine(root, category == "Level" ? "level_settings.xml" : "cosmetic_settings.xml");
            if (File.Exists(file))
            {
                var xml = Files.Xml(file);
                string title = category == "Level" ? (string)(xml.Root.Element("About") ?? new XElement("About")).Element("title") : (string)xml.Root.Element("name");
                if (!String.IsNullOrWhiteSpace(title)) return title.Trim();
            }
            foreach (string name in new[] { "WORKSHOP.md", "README.md" })
            {
                string path = Path.Combine(root, name);
                if (!File.Exists(path)) continue;
                string heading = File.ReadLines(path).Take(20).FirstOrDefault(line => line.StartsWith("# ", StringComparison.Ordinal));
                if (heading != null && heading.Length > 2) return heading.Substring(2).Trim();
            }
            return Path.GetFileName(Path.GetFullPath(root).TrimEnd('\\', '/'));
        }

        internal static string LocalPreview(string root)
        {
            return new[] { "workshop-preview.png", "preview.png", "workshop.png" }.Select(name => Path.Combine(root, name)).FirstOrDefault(File.Exists) ?? "";
        }

        internal static string CategoryOf(IEnumerable<string> tags)
        {
            return tags.Contains("Mod") ? "Mod" : tags.Contains("Level") ? "Level" : tags.Contains("Set") ? "Set" : tags.Contains("Skin") || tags.Contains("Single") ? "Skin" : "";
        }

        internal static string[] TagsFor(string category, string value = null)
        {
            if (value == null) value = category == "Set" ? "Skin,Set" : category == "Skin" ? "Skin,Single" : category;
            var tags = value.Split(',').Select(t => t.Trim()).Where(t => t.Length != 0).Distinct().ToArray();
            if (String.IsNullOrEmpty(category) || CategoryOf(tags) != category ||
                tags.Any(t => (t == "Skin" || t == "Set" || t == "Single") && category != "Set" && category != "Skin" ||
                    (t == "Level" || t == "Mod") && category != t || t == "Single" && category == "Set"))
                throw new IOException("Keep the " + category + " category tags. Use commas between tags.");
            return tags;
        }

        internal static void RequireOwner(WorkshopEntry entry, ulong owner)
        {
            if (entry == null || owner == 0 || entry.Owner != owner) throw new InvalidOperationException("Only your own Workshop items can be updated.");
        }

        internal static void RequireCategory(WorkshopEntry entry, string category)
        {
            if (entry != null && entry.Category != category) throw new InvalidDataException("This Workshop item is a " + entry.Category + ", but the selected folder is a " + category + ".");
        }
    }
}
