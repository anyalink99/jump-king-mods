using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed class PublishedItems
    {
        internal readonly List<WorkshopEntry> Entries = new List<WorkshopEntry>();
        readonly List<WorkshopFolder> folders = new List<WorkshopFolder>();
        internal readonly Dictionary<ulong,string> Installed = new Dictionary<ulong,string>();
        internal readonly Dictionary<ulong,DateTime> Updated = new Dictionary<ulong,DateTime>();
        internal ulong Account;
        internal string Warning;

        static string Cache { get { return Path.Combine(Path.GetDirectoryName(Storage.Home), "workshop-library.xml"); } }

        internal static WorkshopLibrary Library
        {
            get
            {
                Files.RequirePhysicalPath(Cache);
                return new WorkshopLibrary(Cache);
            }
        }

        internal static PublishedItems Decode(XElement list)
        {
            ulong account = (ulong)list.Attribute("account");
            if (list.Name != "Published" || account == 0 || (uint)list.Attribute("app") != 1061090)
                throw new IOException("Wrong Steam account or application.");
            var result = new PublishedItems { Account = account };
            var seen = new HashSet<ulong>();
            foreach (var row in list.Elements("Item"))
            {
                var item = WorkshopEntry.Decode(row);
                WorkshopLibrary.RequireOwner(item, account);
                if (item.Id == 0 || !seen.Add(item.Id) || String.IsNullOrEmpty(item.Category) ||
                    WorkshopLibrary.CategoryOf(item.Tags) != item.Category || item.Visibility < 0 || item.Visibility > 3)
                    throw new IOException("Invalid Workshop item. Refresh to try again.");
                result.Entries.Add(item);
                var remote = (string)row.Attribute("installed");
                if (!String.IsNullOrEmpty(remote) && Path.IsPathRooted(remote) && Directory.Exists(remote))
                    result.Installed[item.Id] = remote;
                uint time = (uint?)row.Attribute("updated") ?? 0;
                if (time != 0) result.Updated[item.Id] = new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(time).ToLocalTime();
            }
            return result;
        }

        internal static PublishedItems Read(string worker, bool offline, IEnumerable<string> projects, CancellationToken token)
        {
            var cache = Library;
            var result = new PublishedItems();
            XElement list = null;
            if (offline) result.Entries.AddRange(cache.Items().OrderBy(x => x.Title));
            else
            {
                const string prefix = "Workshop published ";
                string encoded = null;
                WorkerProcess.Run(worker, "--studio-workshop-library", Path.GetDirectoryName(worker),
                    s => { if (s.StartsWith(prefix, StringComparison.Ordinal)) encoded = s.Substring(prefix.Length); },
                    "Can't load published items. Check your Steam sign-in or use the saved list.", token);
                if (encoded == null) throw new IOException("Missing response. Check your Studio worker version.");
                list = XElement.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
                result = Decode(list);
                try
                {
                    long previous = File.Exists(Cache) ? new FileInfo(Cache).Length : 0;
                    using (StudioBudget.Acquire(Storage.Home, checked(previous * 2 + encoded.Length * 2L + 65536), token, true))
                        cache.Remember(result.Entries, result.Account);
                }
                catch (Exception e)
                {
                    token.ThrowIfCancellationRequested();
                    result.Warning = "Couldn't save the list. " + e.GetBaseException().Message;
                }
            }

            var links = cache.Folders();
            result.folders.AddRange(links);
            foreach (var project in projects.Where(Directory.Exists))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    ulong id = WorkshopIdentity.Linked(Receipt(project));
                    if (id > 0) result.folders.Add(new WorkshopFolder { Id = id, Root = project });
                }
                catch (Exception) { } // unrelated recent maps can be missing or on a disconnected drive
            }
            foreach (var old in NativeLinks())
                if (!result.folders.Any(link => WorkshopLibrary.SameFolder(link.Root, old.Root))) result.folders.Add(old);
            if (list != null)
                foreach (var legacy in list.Elements("Folder"))
                {
                    string path = (string)legacy.Attribute("path");
                    if (Path.IsPathRooted(path) && !links.Any(link => WorkshopLibrary.SameFolder(link.Root, path)))
                        result.folders.Add(new WorkshopFolder { Id = (ulong)legacy.Attribute("id"), Root = path });
                }
            return result;
        }

        static IEnumerable<WorkshopFolder> NativeLinks()
        {
            if (!Storage.Home.EndsWith(@"\WorldsmithExtension\Studio", StringComparison.OrdinalIgnoreCase)) yield break;
            string host = ContentTools.Host();
            if (host == null) yield break;
            foreach (var name in new[] { "favorites.xml", "recents.xml" })
            {
                var file = Path.Combine(host, "Data", name);
                if (!File.Exists(file)) continue;
                XDocument saved;
                try { saved = Files.Xml(file); }
                catch (Exception) { continue; } // the shared library and the current project still work
                foreach (var project in saved.Descendants("Project"))
                {
                    string path = (string)project.Element("Directory");
                    ulong id;
                    if (Path.IsPathRooted(path) && UInt64.TryParse((string)project.Element("SteamPublishedId"), out id) && id != 0)
                        yield return new WorkshopFolder { Root = path, Id = id };
                }
            }
            List<WorkshopFolder> previous;
            try { previous = WorkshopLibrary.ReadLegacy(Path.Combine(host, "cached_saved_folders.set")); }
            catch (Exception) { previous = new List<WorkshopFolder>(); }
            foreach (var link in previous) yield return link;
        }

        internal static ulong Suggested(string project)
        {
            return WorkshopLibrary.ResolveId(project, 0, Library.Folders(), NativeLinks());
        }

        internal string Folder(ulong id)
        {
            var paths = folders.Where(f => f.Id == id).Select(f => f.Root).ToArray();
            return paths.FirstOrDefault(Directory.Exists) ?? paths.FirstOrDefault();
        }

        internal IEnumerable<WorkshopEntry> Filter(string category, string query)
        {
            return Entries.Where(item => (category == "All" || category == item.Category) &&
                (item.Title + " " + item.Id + " " + item.Category + " " + BuildPackage.Visibility(item.Visibility) +
                " " + String.Join(" ", item.Tags)).IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0);
        }

        internal static string Receipt(string project)
        {
            return Path.Combine(project, ".worldsmith-extension", "workshop.xml");
        }

        internal static void GuardFolder(string project, ulong id)
        {
            Files.RequirePhysicalPath(project);
            if ((Path.GetFullPath(project).TrimEnd('\\') + "\\").IndexOf(@"\workshop\content\1061090\", StringComparison.OrdinalIgnoreCase) >= 0)
                throw new IOException("Choose your editable project or a separate release folder outside Steam's installed copy.");
            ulong known = id == 0 ? Suggested(project) : WorkshopLibrary.ResolveId(project, 0, Library.Folders(), new WorkshopFolder[0]);
            if (known != 0 && known != id) throw new IOException("This folder is linked to Workshop item " + known + ". Open My items to review its destination.");
        }

        internal static void Link(string project, string receipt, XElement target, ulong owner, string provider)
        {
            ulong id = (ulong)target.Attribute("id");
            if (id == 0 || owner != 0 && owner != (ulong)target.Attribute("account")) throw new IOException("Steam account changed. Refresh your published items.");
            GuardFolder(project, id);
            if (provider != null) GuardFolder(provider, id);
            var folder = Path.GetDirectoryName(receipt);
            Files.RequirePhysicalPath(receipt);
            Directory.CreateDirectory(folder);
            using (ReserveLink())
            using (var guard = new FileStream(Path.Combine(folder, "workshop.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                WorkshopIdentity.Guard(receipt, id);
                // a prior receipt holds the file inventory. linking again mustn't erase it
                if (!File.Exists(receipt))
                    Files.Text(receipt, new XElement("Workshop", new XAttribute("id", id),
                        new XAttribute("visibility", (int)target.Attribute("visibility")), new XElement("Title", (string)target.Element("Title")), target)
                        .ToString(SaveOptions.DisableFormatting));
                Library.Link(provider ?? project, id);
            }
        }

        static IDisposable ReserveLink()
        {
            long previous = File.Exists(Cache) ? new FileInfo(Cache).Length : 0;
            return StudioBudget.Acquire(Storage.Home, checked(previous * 2 + 65536), CancellationToken.None, true);
        }

        internal static void RememberFolder(string root, ulong id)
        {
            using (ReserveLink()) Library.Link(root, id);
        }
    }
}
