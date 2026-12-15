using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using WorkshopIndex = WorldsmithExtension.WorkshopLibrary;

namespace WorldsmithExtension.Studio
{
    internal static class BuildPackage
    {
        internal static XElement Inventory(string content, CancellationToken token, string expected = null)
        {
            long bytes = 0;
            var result = new XElement("Package");
            if (Files.IndexedHash != null) throw new InvalidOperationException("Workshop review needs a full file check.");
            string revision = Files.ContentFingerprint(content, token, (file, digest) =>
            {
                string path = Files.Relative(content, file).Replace('\\', '/');
                if (!BuildInputs.Include(path) || Files.IgnoredFile(Path.GetFileName(path)))
                    throw new BuildIssue(path, 0, "Remove this local file before uploading.");
                var length = new FileInfo(file).Length;
                bytes += length;
                result.Add(new XElement("File", new XAttribute("path", path), new XAttribute("bytes", length), new XAttribute("sha256", digest)));
            });
            if (expected != null && expected != revision) throw new IOException("Package changed during review. Prepare a new revision.");
            result.SetAttributeValue("bytes", bytes);
            return result;
        }

        internal static string Diff(XElement previous, XElement package)
        {
            var old = (previous ?? new XElement("Package")).Elements("File").ToDictionary(e => (string)e.Attribute("path"), e => (string)e.Attribute("sha256"), StringComparer.OrdinalIgnoreCase);
            var changes = new List<string>();
            var same = new List<string>();
            foreach (var file in package.Elements("File"))
            {
                string key = (string)file.Attribute("path"), hash;
                if (!old.TryGetValue(key, out hash)) changes.Add("+  " + key);
                else if (hash != (string)file.Attribute("sha256")) changes.Add("~  " + key);
                else same.Add("    " + key);
                old.Remove(key);
            }
            changes.AddRange(old.Keys.Select(key => "−  " + key));
            return String.Join(Environment.NewLine, changes.Concat(same));
        }

        internal static XElement Target(string worker, ulong id, CancellationToken token, string category = "Level")
        {
            string response = null;
            const string prefix = "Workshop target ";
            WorkerProcess.Run(worker, "--studio-workshop-status " + id + " " + WorkerProcess.Quote(category), Path.GetDirectoryName(worker),
                line => { if (line.StartsWith(prefix, StringComparison.Ordinal)) response = line.Substring(prefix.Length); },
                "Steam could not verify the Workshop destination.", token);
            if (response == null) throw new IOException("Missing response. Check your Steam sign-in and Studio worker version.");
            var target = XElement.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(response)));
            WorkshopIdentity.Verify(target, id, null, category);
            return target;
        }

        internal static string Visibility(int value)
        {
            switch (value)
            {
                case 0: return "Public";
                case 1: return "Friends";
                case 2: return "Private";
                case 3: return "Unlisted";
                default: return "Unknown";
            }
        }

        internal static string Description(XElement target)
        {
            return (string)target.Element("Title") + " · " + (ulong)target.Attribute("id") + " · " +
                Visibility((int)target.Attribute("visibility")) + " · Steam " + (ulong)target.Attribute("account");
        }
    }

    internal sealed partial class Shell
    {
        sealed class Submission
        {
            internal ulong Id;
            internal bool Metadata, Saved;
            internal string Receipt, Prior, Changes, Title, Description;
            internal string Category = "Level";
            internal string Tags, Preview;
            internal byte[] Image;
            internal int Visibility;
            internal XElement Target;
        }

        static string WorkshopURL(ulong id)
        {
            return "https://steamcommunity.com/sharedfiles/filedetails/?id=" + id;
        }

        void Workshop()
        {
            if (!Doc.Map) { WorkshopLibrary(); return; }
            var doc = Doc;
            var session = doc.Session;
            string receipt = doc.Project.FileAt(".worldsmith-extension/workshop.xml");
            string pending = doc.Project.FileAt(".worldsmith-extension/workshop-pending.xml");
            Files.RequirePhysicalPath(pending);
            ulong id = WorkshopIdentity.Linked(receipt);
            var saved = id == 0 ? new XElement("Workshop") : Files.Xml(receipt).Root;
            var target = saved.Element("Target");
            bool unresolved = File.Exists(pending);
            var content = Ui.Grid("104 *", "Auto Auto Auto");
            var picture = Ui.Put(content, new Image { Width = 96, Height = 72 }, 0, 0);
            Grid.SetRowSpan(picture, 3);
            // local preview only. opening this pane must never contact Steam
            try
            {
                string previewPath = new[] { "workshop-preview.png", "preview.png", "workshop.png", "screens/background/bg1.png" }
                    .Select(k => BuildInputs.Inside(doc.Project.Images, k)).FirstOrDefault(File.Exists);
                if (previewPath != null)
                {
                    var image = new BitmapImage();
                    using (var stream = File.OpenRead(previewPath))
                    {
                        image.BeginInit();
                        image.CacheOption = BitmapCacheOption.OnLoad;
                        image.DecodePixelWidth = 128;
                        image.StreamSource = stream;
                        image.EndInit();
                    }
                    picture.Source = image;
                    picture.ToolTip = "Local preview · " + previewPath;
                }
                else picture.Source = preview.Source;
            }
            catch (Exception) { picture.Source = preview.Source; }
            var headline = Ui.Put(content, Ui.Label(doc.Project.Title + (id == 0 ? "   ·   Unlinked" : "   ·   Level " + id), Ui.Text, 14, true), 1, 0);
            headline.ToolTip = doc.Project.Root;
            string revision = (string)saved.Attribute("revision") ?? "";
            var info = Ui.Put(content, Ui.Label(unresolved ? "Unconfirmed submission · check Steam before retrying" :
                target == null ? "Verify your destination before upload" :
                (string)saved.Element("Title") + " · " + BuildPackage.Visibility((int)saved.Attribute("visibility")) +
                " · Steam " + (string)target.Attribute("account") + " · " + (revision.Length > 12 ? revision.Substring(0, 12) : "linked"), Ui.Muted), 1, 1);
            info.TextWrapping = TextWrapping.Wrap;
            var row = Ui.Put(content, new WrapPanel(), 1, 2);
            Action ensure = () => { if (Doc.Session != session) throw new IOException("Open Workshop again for this map."); };
            row.Children.Add(B("My items…", WorkshopLibrary, "Browse and update published maps, skins, sets and mods"));
            row.Children.Add(B("Check map", () => { ensure(); VerifyMap(); }));
            row.Children.Add(B("Build to folder", () => { ensure(); BuildMap(); }));
            if (id > 0) row.Children.Add(B("View level", () => Process.Start(WorkshopURL(id))));
            if (unresolved)
                row.Children.Add(B("Reconcile…", () => { ensure(); Reconcile(session, receipt, pending); }));
            else if (id == 0)
            {
                row.Children.Add(B("Link by ID…", () => { ensure(); LinkLevel(session, receipt); }));
                try
                {
                    ulong known = PublishedItems.Suggested(doc.Project.Manifest == null ? doc.Project.Root : Path.GetDirectoryName(doc.Project.Manifest));
                    if (known == 0) row.Children.Add(B("Create private level…", () => { ensure(); ReviewDestination(receipt, 0); }));
                    else row.Children.Add(B("Review link " + known + "…", () => { ensure(); LinkLevel(session, receipt, known); }));
                }
                catch (InvalidDataException e) { info.Text = e.Message; }
            }
            else row.Children.Add(B("Upload to Steam…", () => { ensure(); ReviewDestination(receipt, id); }));
            row.Children.Add(B("Build log", ShowBuildLog));
            Dock("Workshop", content, 164);
        }

        static ulong LevelNumber(string value)
        {
            ulong id;
            if (!UInt64.TryParse(value, out id) || id == 0) throw new InvalidDataException("Enter a numeric Workshop item ID.");
            return id;
        }

        async void LinkLevel(ProjectSession session, string receipt, ulong id = 0, bool review = false, ulong expectedOwner = 0)
        {
            try
            {
                if (id == 0)
                {
                    var values = Ui.Ask(this, "Link existing level", "Workshop level ID", "");
                    if (values == null) return;
                    id = LevelNumber(values[0]);
                }
                string worker = Bundle("WorldsmithExtension.Worker.exe");
                status.Text = "Verifying level " + id;
                var target = await Task.Run(() => BuildPackage.Target(worker, id, CancellationToken.None));
                await DrainIdleTest(true);
                if (!IsVisible || Doc.Session != session) return;
                if (!ConfirmWorkshopLink(Doc.Project.Root, receipt, target, expectedOwner,
                    Doc.Project.Manifest == null ? null : Path.GetDirectoryName(Doc.Project.Manifest))) return;
                status.Text = "Linked level " + id;
                Workshop();
                if (review) ReviewDestination(receipt, id);
            }
            catch (Exception e) { status.Text = e.GetBaseException().Message; }
        }

        async void Reconcile(ProjectSession session, string receipt, string pending)
        {
            try
            {
                var operation = Files.Xml(pending).Root;
                string category = (string)operation.Attribute("category") ?? "Level";
                ulong id = (ulong)operation.Attribute("id");
                if (id == 0)
                {
                    var input = Ui.Ask(this, "Check your Workshop history · 0 if no item was created", "Created item ID", WorkshopIdentity.Linked(receipt).ToString());
                    if (input == null) return;
                    id = input[0].Trim() == "0" ? 0 : LevelNumber(input[0]);
                }
                string worker = Bundle("WorldsmithExtension.Worker.exe");
                var current = await Task.Run(() => BuildPackage.Target(worker, id, CancellationToken.None, category));
                if (!IsVisible || session != null && Doc.Session != session) return;
                var prior = operation.Element("Target");
                if ((ulong)prior.Attribute("account") != (ulong)current.Attribute("account"))
                    throw new IOException("Sign in to the Steam account that started this submission.");
                var time = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds((uint)current.Attribute("updated"));
                string message = BuildPackage.Description(current) + "\nLast update " + time.ToLocalTime() +
                    "\nSteam size " + (string)current.Attribute("size") + " B · package " + (string)operation.Element("Package").Attribute("bytes") +
                    " B\nAttempt " + (string)operation.Attribute("attempt") + "\nChange note · " + (string)operation.Element("Changes") +
                    "\n\nCheck the item's change history in Steam. Was this revision accepted?\nYes records your confirmation. No records a failed attempt and allows a new review. Cancel keeps uploads blocked.";
                MessageBoxResult answer;
                if (id == 0)
                {
                    if (MessageBox.Show(this, "Have you checked Workshop items for Steam " + (string)current.Attribute("account") +
                        " and confirmed no new private item was created? A pending creation may take several minutes. Only unlock after checking.",
                        "No item created", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    answer = MessageBoxResult.No;
                }
                else
                {
                    Process.Start(WorkshopURL(id));
                    answer = MessageBox.Show(this, message, "Reconcile submission", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
                }
                if (answer == MessageBoxResult.Cancel) return;
                using (var guard = new FileStream(Path.Combine(Path.GetDirectoryName(receipt), "workshop.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                {
                    ulong linked = WorkshopIdentity.Linked(receipt);
                    if (linked != 0 && linked != id || !XNode.DeepEquals(operation, Files.Xml(pending).Root))
                        throw new IOException("The previous submission changed. Reopen Workshop.");
                    if (answer == MessageBoxResult.Yes)
                    {
                        operation.SetAttributeValue("id", id);
                        operation.SetAttributeValue("manuallyConfirmed", DateTime.UtcNow);
                        Files.Text(receipt, operation.ToString(SaveOptions.DisableFormatting));
                    }
                    else if (linked == 0 && id != 0)
                        Files.Text(receipt, new XElement("Workshop", new XAttribute("id", id)).ToString());
                    File.Move(pending, Path.Combine(Path.GetDirectoryName(receipt), "workshop-reconciled-" + Guid.NewGuid().ToString("N") + ".xml"));
                }
                if (session != null) Workshop();
                else status.Text = "Reconciled " + category + " " + id;
            }
            catch (Exception e) { status.Text = e.GetBaseException().Message; }
        }

        void ReviewDestination(string receipt, ulong id)
        {
            PublishedItems.GuardFolder(Doc.Project.Root, id);
            if (Doc.Project.Manifest != null) PublishedItems.GuardFolder(Path.GetDirectoryName(Doc.Project.Manifest), id);
            WorkshopIdentity.Guard(receipt, id);
            if (WorkshopIdentity.Linked(receipt) != id) throw new IOException("The Workshop link changed. Reopen the panel.");
            var values = id == 0
                ? Ui.Ask(this, "New private Workshop level", "Build from", "Current draft|Last saved version", "Change note", "")
                : Ui.Ask(this, "Update level " + id, "Build from", "Current draft|Last saved version",
                    "Metadata", "Keep existing|Edit listing and preview", "Change note", "");
            if (values == null) return;
            Deliver(DeliveryMode.Workshop, null, -1, -1, new Submission
            {
                Receipt = receipt, Prior = WorkshopIdentity.Revision(receipt), Id = id,
                Metadata = id == 0 || values[1].StartsWith("Edit"), Saved = values[0].StartsWith("Last"), Changes = values[values.Length - 1]
            });
        }

        bool ChooseMetadata(Submission choice, string projectTitle)
        {
            var remote = choice.Target;
            choice.Title = choice.Id == 0 ? projectTitle : (string)remote.Element("Title");
            choice.Description = (string)remote.Element("Description") ?? "";
            choice.Visibility = (int)remote.Attribute("visibility");
            choice.Tags = choice.Id == 0 ? String.Join(", ", WorkshopIndex.TagsFor(choice.Category)) : (string)remote.Attribute("tags");
            if (!choice.Metadata) return true;
            var form = Ui.Grid("108 *", "Auto * Auto Auto Auto Auto");
            Ui.Put(form, Ui.Label("Title"), 0, 0);
            var title = Ui.Put(form, Ui.Entry(choice.Title), 1, 0);
            Ui.Put(form, Ui.Label("Description"), 0, 1);
            var description = Ui.Put(form, Ui.Entry(choice.Description), 1, 1);
            description.AcceptsReturn = true;
            description.TextWrapping = TextWrapping.Wrap;
            description.VerticalContentAlignment = VerticalAlignment.Top;
            description.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            Ui.Put(form, Ui.Label("Visibility"), 0, 2);
            var visibility = Ui.Put(form, new ComboBox { ItemsSource = Enumerable.Range(0, 4).Select(BuildPackage.Visibility).ToArray(),
                SelectedIndex = choice.Visibility, IsEnabled = choice.Id != 0 }, 1, 2);
            Ui.Put(form, Ui.Label("Tags"), 0, 3);
            var tags = Ui.Put(form, Ui.Entry(choice.Tags), 1, 3);
            Ui.Put(form, Ui.Label("Preview"), 0, 4);
            var picture = Ui.Put(form, Ui.Grid("* Auto Auto", "50"), 1, 4);
            var preview = Ui.Put(picture, Ui.Label(choice.Id == 0 ? "Optional" : "Keep existing", Ui.Muted), 0, 0);
            var row = Ui.Put(form, Ui.Row(), 1, 5);
            var window = Ui.Dialog(this, "Review metadata", form, 660, 510);
            Ui.Put(picture, B("Choose…", () =>
            {
                var pick = new Microsoft.Win32.OpenFileDialog { Filter = "Workshop image|*.png;*.jpg;*.jpeg" };
                if (pick.ShowDialog(window) != true) return;
                Files.RequirePhysicalPath(pick.FileName);
                byte[] bytes;
                using (var stream = File.OpenRead(pick.FileName))
                {
                    if (stream.Length == 0 || stream.Length >= 1024 * 1024) throw new IOException("Choose a PNG or JPEG under 1 MiB.");
                    bytes = new BinaryReader(stream).ReadBytes((int)stream.Length);
                }
                PreviewImage(bytes);
                choice.Image = bytes;
                choice.Preview = preview.Text = Path.GetFileName(pick.FileName);
            }), 1, 0);
            Ui.Put(picture, B("Reset", () =>
            {
                choice.Image = null;
                choice.Preview = null;
                preview.Text = choice.Id == 0 ? "Optional" : "Keep existing";
            }), 2, 0);
            row.Children.Add(B("Cancel", () => window.DialogResult = false));
            row.Children.Add(B("Build for review", () => window.DialogResult = true));
            if (window.ShowDialog() != true) return false;
            choice.Title = title.Text.Trim();
            choice.Description = description.Text;
            choice.Tags = String.Join(",", WorkshopIndex.TagsFor(choice.Category, tags.Text));
            choice.Visibility = visibility.SelectedIndex;
            if (choice.Title.Length < 3 || choice.Title.Length > 128 || choice.Visibility < 0)
                throw new InvalidDataException("Choose a title of 3–128 characters and a visibility.");
            return true;
        }

        static BitmapImage PreviewImage(byte[] bytes)
        {
            var preview = new BitmapImage();
            using (var stream = new MemoryStream(bytes, false))
            {
                preview.BeginInit();
                preview.CacheOption = BitmapCacheOption.OnLoad;
                preview.DecodePixelWidth = 144;
                preview.StreamSource = stream;
                preview.EndInit();
            }
            return preview;
        }

        string UploadRequest(Document doc, PreparedMap result, Submission choice, XElement package, string log)
        {
            return UploadRequest(doc.Project.Root, doc.Project.Title, result.Folder, result.Hash, result.Snapshot, choice, package, log);
        }

        string UploadRequest(string project, string title, string stage, string hash, BuildSnapshot snapshot, Submission choice, XElement package, string log)
        {
            PublishedItems.GuardFolder(project, choice.Id);
            WorkshopIdentity.Guard(choice.Receipt, choice.Id, choice.Prior);
            var last = File.Exists(choice.Receipt) ? Files.Xml(choice.Receipt).Root.Element("Package") : null;
            var target = choice.Target;
            var text = new StringBuilder();
            text.AppendLine(choice.Id == 0 ? "NEW PRIVATE " + choice.Category.ToUpperInvariant() + " · " + choice.Title + " · Steam " + (string)target.Attribute("account") : BuildPackage.Description(target));
            text.AppendLine(title + " · " + hash.Substring(0, 12) + " · " + (choice.Saved ? "Last saved version" : "Current draft") +
                " · " + package.Elements().Count() + " files · " + ((long)package.Attribute("bytes")).ToString("N0") + " bytes");
            text.AppendLine("Change note · " + choice.Changes);
            if (choice.Metadata)
            {
                text.AppendLine("Title · " + (string)target.Element("Title") + " → " + choice.Title);
                text.AppendLine("Visibility · " + BuildPackage.Visibility((int)target.Attribute("visibility")) + " → " + BuildPackage.Visibility(choice.Visibility));
                text.AppendLine("Tags · " + (string)target.Attribute("tags") + " → " + choice.Tags);
                text.AppendLine("Preview · " + (choice.Preview ?? (choice.Id == 0 ? "None" : "Keep existing")));
                text.AppendLine("Description\n" + (string)target.Element("Description") + "\n→\n" + choice.Description);
            }
            else text.AppendLine("Content only · all existing metadata stays unchanged.");
            if (snapshot != null && snapshot.Drafts.Length > 0) text.AppendLine("\nUnsaved files included\n" + String.Join("\n", snapshot.Drafts));
            text.AppendLine("\nBuild checks\n" + log);
            text.AppendLine("Excluded · test adapter and session, diagnostics, saves, editor metadata and local backups");
            if (snapshot != null) text.AppendLine(String.Join("\n", snapshot.Excluded.Distinct()));
            text.AppendLine(last == null ? "\nPackage · no prior local inventory" : "\nChanges since last confirmed upload · + added, ~ changed, − removed");
            text.AppendLine(BuildPackage.Diff(last, package));
            var grid = Ui.Grid("*", "Auto * Auto");
            if (choice.Image != null)
                Ui.Put(grid, new Image { Source = PreviewImage(choice.Image), MaxHeight = 100, HorizontalAlignment = HorizontalAlignment.Left }, 0, 0);
            var review = Ui.Put(grid, Ui.Entry(text.ToString()), 0, 1);
            review.IsReadOnly = review.AcceptsReturn = true;
            review.VerticalContentAlignment = VerticalAlignment.Top;
            review.VerticalScrollBarVisibility = review.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            var row = Ui.Put(grid, Ui.Row(), 0, 2);
            var modal = Ui.Dialog(this, "Review Workshop submission", grid, 824, 630);
            row.Children.Add(B("Cancel", () => modal.DialogResult = false));
            row.Children.Add(B(choice.Id == 0 ? "Create private " + choice.Category.ToLowerInvariant() + " and upload" : "Upload to " + choice.Category + " " + choice.Id, () => modal.DialogResult = true));
            if (modal.ShowDialog() != true) return null;
            string request = Path.Combine(stage, "upload-" + Guid.NewGuid().ToString("N") + ".xml");
            var approved = new XElement("Workshop", new XAttribute("id", choice.Id), new XAttribute("mode", choice.Id == 0 ? "create-private" : "update"),
                new XAttribute("category", choice.Category), new XAttribute("packageFolder", snapshot == null),
                new XAttribute("metadata", choice.Metadata), new XAttribute("visibility", choice.Visibility), new XAttribute("revision", hash), new XAttribute("previous", choice.Prior),
                choice.Metadata ? new XElement("Tags", choice.Tags) : null,
                choice.Image == null ? null : new XElement("Preview", new XAttribute("ext", Path.GetExtension(choice.Preview).ToLowerInvariant()),
                    new XAttribute("sha256", BuildLedger.Digest(choice.Image)), Convert.ToBase64String(choice.Image)),
                new XElement("Project", project), new XElement("Title", choice.Title), new XElement("Description", choice.Description),
                new XElement("Changes", choice.Changes), target, package).ToString(SaveOptions.DisableFormatting);
            using (StudioBudget.Acquire(Storage.Home, Encoding.UTF8.GetByteCount(approved) + 2L * 1024 * 1024, CancellationToken.None))
                File.WriteAllText(request, approved);
            return request;
        }
    }
}
