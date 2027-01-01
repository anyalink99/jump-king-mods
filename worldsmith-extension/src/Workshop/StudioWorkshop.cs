using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml.Linq;
using Steamworks;

namespace WorldsmithExtension
{
    internal static class StudioWorkshop
    {
        internal static void ModStatus()
        {
            if (!SteamAPI.Init()) throw new IOException("Start Steam and sign in to check Jump King subscriptions.");
            try
            {
                if (SteamUtils.GetAppID().m_AppId != 1061090) throw new IOException("Wrong Steam application for a mod check.");
                var ids = new PublishedFileId_t[SteamUGC.GetNumSubscribedItems()];
                uint count = ids.Length == 0 ? 0 : SteamUGC.GetSubscribedItems(ids, (uint)ids.Length);
                for (int i = 0; i < count; i++)
                {
                    // the game only picks up subscribed + installed, no pending update
                    if (SteamUGC.GetItemState(ids[i]) != 5) continue;
                    ulong bytes;
                    uint stamp;
                    string folder;
                    if (SteamUGC.GetItemInstallInfo(ids[i], out bytes, out folder, 2048, out stamp))
                        Console.WriteLine("Installed " + folder);
                }
                Console.WriteLine("Subscriptions checked");
            }
            finally { SteamAPI.Shutdown(); }
        }

        static CSteamID Account()
        {
            if (!SteamUser.BLoggedOn() || SteamUtils.GetAppID().m_AppId != 2245910)
                throw new IOException("Sign in to Steam with the account that owns the Workshop item.");
            return SteamUser.GetSteamID();
        }

        static uint PublishedPage(CSteamID author, uint page, XElement list, HashSet<ulong> ids, out uint total)
        {
            // the installed Steam API rejects a wildcard creator for a cross-app query
            var handle = SteamUGC.CreateQueryUserUGCRequest(author.GetAccountID(), EUserUGCList.k_EUserUGCList_Published,
                EUGCMatchingUGCType.k_EUGCMatchingUGCType_Items, EUserUGCListSortOrder.k_EUserUGCListSortOrder_LastUpdatedDesc,
                new AppId_t(2245910), new AppId_t(1061090), page);
            if (handle == UGCQueryHandle_t.Invalid) throw new IOException("Steam couldn't start a Workshop query.");
            try
            {
                SteamUGC.SetReturnLongDescription(handle, true);
                bool arrived = false, failed = false;
                var answer = default(SteamUGCQueryCompleted_t);
                using (var result = CallResult<SteamUGCQueryCompleted_t>.Create((r, io) =>
                { arrived = true; failed = io; answer = r; }))
                {
                    var call = SteamUGC.SendQueryUGCRequest(handle);
                    if (call.m_SteamAPICall == 0) throw new IOException("Steam couldn't query published items.");
                    result.Set(call);
                    var until = DateTime.UtcNow.AddSeconds(30);
                    while (!arrived && DateTime.UtcNow < until) { SteamAPI.RunCallbacks(); Thread.Sleep(25); }
                }
                if (!arrived || failed || answer.m_eResult != EResult.k_EResultOK || answer.m_handle != handle || Account() != author)
                    throw new IOException("Steam couldn't load your Workshop items. Refresh to try again.");
                total = answer.m_unTotalMatchingResults;
                for (uint index = 0; index < answer.m_unNumResultsReturned; index++)
                {
                    SteamUGCDetails_t details;
                    if (!SteamUGC.GetQueryUGCResult(handle, index, out details) || details.m_eResult != EResult.k_EResultOK)
                        throw new IOException("A Workshop entry couldn't be loaded. Refresh to try again.");
                    ulong id = details.m_nPublishedFileId.m_PublishedFileId;
                    if (details.m_nConsumerAppID.m_AppId != 1061090 || details.m_ulSteamIDOwner != author.m_SteamID) continue;
                    if (id == 0 || !ids.Add(id)) throw new IOException("Your Workshop list changed. Refresh to try again.");
                    var tags = (details.m_rgchTags ?? "").Split(',').Select(t => t.Trim()).ToArray();
                    string category = WorkshopLibrary.CategoryOf(tags);
                    if (category.Length == 0) continue;
                    string preview;
                    SteamUGC.GetQueryUGCPreviewURL(handle, index, out preview, 4096);
                    var item = new WorkshopEntry { Id = id, Owner = author.m_SteamID, Tags = tags, Category = category,
                        Title = details.m_rgchTitle, Description = details.m_rgchDescription, PreviewUrl = preview,
                        Visibility = (int)details.m_eVisibility }.Encode();
                    item.SetAttributeValue("updated", details.m_rtimeUpdated);
                    item.SetAttributeValue("bytes", details.m_ulTotalFilesSize);
                    string installed = NativeWorkshop.InstalledFolder(id);
                    if (installed != null) item.SetAttributeValue("installed", installed);
                    list.Add(item);
                }
                return answer.m_unNumResultsReturned;
            }
            finally { SteamUGC.ReleaseQueryUGCRequest(handle); }
        }

        internal static void Published()
        {
            if (!SteamAPI.Init()) throw new IOException("Start Steam to load your published items.");
            try
            {
                var author = Account();
                var list = new XElement("Published", new XAttribute("account", author.m_SteamID), new XAttribute("app", 1061090));
                var ids = new HashSet<ulong>();
                uint loaded = 0, expected = 0;
                for (uint page = 1; ; page++)
                {
                    uint total;
                    uint count = PublishedPage(author, page, list, ids, out total);
                    if (page == 1) expected = total;
                    loaded = checked(loaded + count);
                    if (total != expected || loaded > expected || count == 0 && loaded < expected)
                        throw new IOException("Steam returned an incomplete list. Refresh to try again.");
                    if (loaded == expected) break;
                }
                foreach (var link in LegacyFolderImport.Read())
                    list.Add(new XElement("Folder", new XAttribute("id", link.Id), new XAttribute("path", link.Root)));
                Console.WriteLine("Workshop published " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(list.ToString(SaveOptions.DisableFormatting))));
            }
            finally { SteamAPI.Shutdown(); }
        }

        static void ValidateFolder(string root, string category)
        {
            if (category == "Mod")
            {
                // the worker doesn't patch the host's type detector. only accept a compiled release
                if (new[] { "level_settings.xml", "cosmetic_settings.xml", "set_settings.xml" }.Any(name => File.Exists(Path.Combine(root, name))))
                    throw new InvalidDataException("A level or cosmetic package cannot update a mod.");
                ModPackage.Validate(root);
                return;
            }
            if (NativeProjects.Category(root).ToString() != category)
                throw new InvalidDataException("This folder isn't a Jump King " + category + " project.");
        }

        internal static void Package(string root, string category, string output)
        {
            ValidateFolder(root, category);
            if (output == "--check-folder") return;
            var plan = BuildPlan.Inspect(root, category);
            if (plan.Intent == BuildIntent.BuildMod)
            {
                ModPackage.Build(root, output, Console.WriteLine, false);
            }
            else if (plan.Intent == BuildIntent.PreservePackage) ProjectFormat.Snapshot(root, output, Console.WriteLine);
            else Builder.Build(root, output, Console.WriteLine);
        }

        internal static void Status(ulong id, string category)
        {
            if (!SteamAPI.Init()) throw new IOException("Sign in to Steam to verify your Workshop destination.");
            try
            {
                string xml = Target(id, category).ToString(SaveOptions.DisableFormatting);
                Console.WriteLine("Workshop target " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(xml)));
            }
            finally { SteamAPI.Shutdown(); }
        }

        static XElement Target(ulong id, string category)
        {
            if (!new[] { "Level", "Mod", "Set", "Skin" }.Contains(category)) throw new IOException("Unknown Workshop category.");
            var user = Account().m_SteamID;
            var target = new XElement("Target", new XAttribute("id", id), new XAttribute("account", user),
                new XAttribute("owner", user), new XAttribute("app", 1061090), new XAttribute("tags", category),
                new XAttribute("visibility", 2), new XAttribute("updated", 0), new XAttribute("size", 0));
            if (id == 0) return target;
            bool arrived = false, failed = false;
            SteamUGCDetails_t details = default(SteamUGCDetails_t);
            using (var result = CallResult<SteamUGCRequestUGCDetailsResult_t>.Create((r, io) =>
            { arrived = true; failed = io; details = r.m_details; }))
            {
                var call = SteamUGC.RequestUGCDetails(new PublishedFileId_t(id), 0);
                if (call.m_SteamAPICall == 0) throw new IOException("Steam couldn't request item details.");
                result.Set(call);
                var until = DateTime.UtcNow.AddSeconds(30);
                while (!arrived && DateTime.UtcNow < until) { SteamAPI.RunCallbacks(); Thread.Sleep(25); }
            }
            if (!arrived || failed || details.m_eResult != EResult.k_EResultOK)
                throw new IOException("Couldn't verify Jump King item " + id + ". Nothing was submitted.");
            target.SetAttributeValue("id", details.m_nPublishedFileId.m_PublishedFileId);
            target.SetAttributeValue("owner", details.m_ulSteamIDOwner);
            target.SetAttributeValue("app", details.m_nConsumerAppID.m_AppId);
            target.SetAttributeValue("tags", details.m_rgchTags ?? "");
            target.SetAttributeValue("visibility", (int)details.m_eVisibility);
            target.SetAttributeValue("updated", details.m_rtimeUpdated);
            target.SetAttributeValue("size", details.m_nFileSize);
            target.Add(new XElement("Title", details.m_rgchTitle), new XElement("Description", details.m_rgchDescription));
            WorkshopIdentity.Verify(target, id, null, category);
            return target;
        }

        internal static void Run(string file)
        {
            Files.RequirePhysicalPath(file);
            string stage = Path.GetDirectoryName(Path.GetFullPath(file));
            var operation = Files.Xml(file).Root;
            ulong id = (ulong)operation.Attribute("id");
            string project = Path.GetFullPath((string)operation.Element("Project"));
            if (!Directory.Exists(project)) throw new IOException("Project folder is missing.");
            string receipt = Path.Combine(project, ".worldsmith-extension", "workshop.xml");
            string directory = Path.GetDirectoryName(receipt);
            string pending = Path.Combine(directory, "workshop-pending.xml");
            Files.RequirePhysicalPath(pending);
            Directory.CreateDirectory(directory);
            // the editor may close before Steam answers the worker
            using (var pin = GeneratedHistory.PinCheckedBuild(stage))
            using (var guard = new FileStream(Path.Combine(directory, "workshop.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                WorkshopIdentity.Guard(receipt, id, (string)operation.Attribute("previous") ?? "");
                if (WorkshopIdentity.Linked(receipt) != id) throw new IOException("Relink the reviewed item before uploading.");
                // keep the exact image from the review outside the uploaded content tree
                string preview = null;
                try
                {
                    var image = operation.Element("Preview");
                    if (image != null)
                    {
                        string ext = (string)image.Attribute("ext");
                        byte[] bytes = Convert.FromBase64String(image.Value);
                        if (!(bool)operation.Attribute("metadata") || !new[] { ".png", ".jpg", ".jpeg" }.Contains(ext) ||
                            bytes.Length == 0 || bytes.Length >= 1024 * 1024 || BuildLedger.Digest(bytes) != (string)image.Attribute("sha256"))
                            throw new IOException("The Workshop preview changed. Review the package again.");
                        string path = Path.Combine(stage, "preview-" + Guid.NewGuid().ToString("N") + ext);
                        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            preview = path;
                            stream.Write(bytes, 0, bytes.Length);
                        }
                        image.RemoveNodes();
                    }
                    Submit(stage, id, operation, receipt, pending, preview);
                }
                finally
                {
                    if (preview != null)
                        try { File.Delete(preview); } catch (IOException) { }
                }
            }
        }

        static void Submit(string stage, ulong id, XElement operation, string receipt, string pending, string preview)
        {
            var target = operation.Element("Target");
            if (target == null || operation.Element("Package") == null || String.IsNullOrEmpty((string)operation.Attribute("revision")))
                throw new IOException("Review the package in Studio first.");
            bool metadata = (bool)operation.Attribute("metadata");
            string category = (string)operation.Attribute("category") ?? "Level";
            bool packaged = (bool?)operation.Attribute("packageFolder") == true;
            string source = packaged ? (string)operation.Element("Project") : Path.Combine(stage, "source");
            // a trusted project may have built its DLLs during review. only the checked output can ship
            if (packaged && category == "Mod" && ModPackage.IsSourceProject(source))
                ValidateFolder(Path.Combine(stage, "content"), category);
            else if (packaged) ValidateFolder(source, category);
            else if (category != "Level") throw new IOException("The reviewed project changed its Workshop category.");
            var tags = metadata ? WorkshopLibrary.TagsFor(category, (string)operation.Element("Tags")) : new[] { category };
            string[] oldTags = ((string)target.Attribute("tags") ?? "").Split(',').Select(t => t.Trim()).ToArray();
            var request = new PublishRequest
            {
                Root = source, Content = Path.Combine(stage, "content"),
                Title = (string)operation.Element("Title"), Id = id, Visibility = id == 0 ? 2 : (int)operation.Attribute("visibility"),
                Description = (string)operation.Element("Description"), PreserveTags = id != 0 && (operation.Element("Tags") == null || tags.SequenceEqual(oldTags)),
                Preview = preview, ApprovedRevision = (string)operation.Attribute("revision"),
                Tags = tags, Changelog = (string)operation.Element("Changes"), ContentOnly = id != 0 && !metadata
            };
            request.ValidateFields();
            if (!SteamAPI.Init()) throw new IOException("Start Steam and sign in before publishing.");
            try
            {
                if (id == 0 && (string)operation.Attribute("mode") != "create-private") throw new IOException("A new item needs explicit confirmation.");
                WorkshopIdentity.Verify(Target(id, category), id, target, category);
                operation.Element("Project").Remove();
                Action<ulong> persist = item =>
                {
                    Console.WriteLine("Workshop ID: " + item);
                    operation.SetAttributeValue("id", item);
                    Files.Text(receipt, new XElement("Workshop", new XAttribute("id", item)).ToString());
                    Files.Text(pending, operation.ToString(SaveOptions.DisableFormatting));
                };
                var publisher = new Publisher(new SteamWorkshop(), (verify, done) =>
                {
                    Exception error = null;
                    try
                    {
                        verify();
                        if (operation.Attribute("attempt") == null)
                        {
                            // record uncertainty only after local verification passes
                            operation.SetAttributeValue("attempt", DateTime.UtcNow);
                            Files.Text(pending, operation.ToString(SaveOptions.DisableFormatting));
                        }
                    }
                    catch (Exception e) { error = e; }
                    done(error);
                });
                bool accepted = false;
                string outcome = null;
                publisher.Start(request, persist, (message, ok) => { accepted = ok; outcome = message; });
                var next = DateTime.UtcNow;
                while (publisher.Busy)
                {
                    SteamAPI.RunCallbacks();
                    if (publisher.Busy && DateTime.UtcNow >= next)
                    {
                        Console.WriteLine(publisher.Progress());
                        next = DateTime.UtcNow.AddSeconds(1);
                    }
                    Thread.Sleep(25);
                }
                if (!accepted) throw new IOException(outcome);
                Console.WriteLine(outcome + " Item " + request.Id);
                operation.SetAttributeValue("confirmed", DateTime.UtcNow);
                Files.Text(receipt, operation.ToString(SaveOptions.DisableFormatting));
                File.Delete(pending);
            }
            finally { SteamAPI.Shutdown(); }
        }
    }
}
