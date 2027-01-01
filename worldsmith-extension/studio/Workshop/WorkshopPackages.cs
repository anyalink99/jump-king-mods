using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Xml.Linq;
using LibraryIndex = WorldsmithExtension.WorkshopLibrary;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        void WorkshopPackage(string root, string category)
        {
            WorkshopPackage(root, category, null, false, false);
        }

        // use the same receipt, review and submit worker as the map editor. package folders have no unsaved draft
        async void WorkshopPackage(string root, string category, WorkshopEntry selected, bool linkOnly, bool create)
        {
            if (buildCancellation != null || forgeActive) { status.Text = "Wait for the current build to finish."; return; }
            var log = new StringBuilder();
            var job = buildCancellation = new CancellationTokenSource();
            var token = job.Token;
            string storage = null, stage = null;
            IDisposable lease = null;
            buildIssue = null;
            buildLog = "";
            buildSummary = status.Text = "Checking " + category + " folder";
            deliveryClock.Restart();
            currentPhase = "Workshop";
            Action<string> report = line =>
            {
                lock (log)
                {
                    if (log.Length > 120000) log.Remove(0, 24000);
                    log.AppendLine(line);
                    if (line.StartsWith("Building ") || line.StartsWith("Copying ") || line.StartsWith("Packaging mod")) return;
                    buildLog = log.ToString();
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (buildCancellation != job) return;
                    status.Text = line;
                    if (runningLog != null) runningLog.Text = buildLog;
                }));
            };
            try
            {
                root = Path.GetFullPath(root).TrimEnd('\\', '/');
                if (!linkOnly) RequireSavedContent(root);
                string receipt = PublishedItems.Receipt(root);
                string pending = Path.Combine(Path.GetDirectoryName(receipt), "workshop-pending.xml");
                if (File.Exists(pending))
                {
                    buildSummary = "Check your last Workshop submission";
                    Reconcile(null, receipt, pending);
                    return;
                }
                string title = LibraryIndex.LocalTitle(root, category);
                ulong id = selected != null ? selected.Id : create ? 0 : PublishedItems.Suggested(root);
                PublishedItems.GuardFolder(root, id);
                WorkshopIdentity.Guard(receipt, id);
                string worker = Bundle("WorldsmithExtension.Worker.exe");
                string command = "--studio-workshop-package " + WorkerProcess.Quote(root) + " " + WorkerProcess.Quote(category) + " ";
                bool compileMod = category == "Mod" && ModPackage.IsSourceProject(root);
                if (compileMod)
                {
                    if (ContentTools.Category(root) != "Mod") throw new IOException("Choose a mod project folder.");
                    command = "--package-mod " + WorkerProcess.Quote(root) + " ";
                }
                else await Task.Run(() => WorkerProcess.Run(worker, command + "--check-folder", Path.GetDirectoryName(worker),
                    report, "Check the selected " + category + " folder.", token), token);
                if (id == 0 && !create)
                {
                    var action = Ui.Ask(this, "Workshop · " + title, "Destination", "Link existing item by ID|Create private item");
                    if (action == null) throw new OperationCanceledException();
                    if (action[0].StartsWith("Link"))
                    {
                        var input = Ui.Ask(this, "Link existing " + category, "Workshop ID", "");
                        if (input == null) throw new OperationCanceledException();
                        id = LevelNumber(input[0]);
                    }
                }
                status.Text = "Checking Steam ownership";
                var target = await Task.Run(() => BuildPackage.Target(worker, id, token, category), token);
                if (id != 0) await DrainIdleTest(true, token);
                if (!IsVisible || token.IsCancellationRequested) throw new OperationCanceledException();
                if (id != 0 && !ConfirmWorkshopLink(root, receipt, target, selected == null ? 0 : selected.Owner))
                    throw new OperationCanceledException();
                if (linkOnly)
                {
                    buildSummary = "Linked " + title + " to " + id;
                    return;
                }
                var form = id == 0 ? Ui.Ask(this, "Create private " + category, "Change note", "") :
                    Ui.Ask(this, "Update " + BuildPackage.Description(target), "Metadata", "Keep existing|Edit listing and preview", "Change note", "");
                if (form == null) throw new OperationCanceledException();
                var choice = new Submission { Id = id, Receipt = receipt, Prior = WorkshopIdentity.Revision(receipt),
                    Target = target, Category = category, Changes = form.Last(), Saved = true, Metadata = id == 0 || form[0].StartsWith("Edit") };
                if (!ChooseMetadata(choice, title)) throw new OperationCanceledException();
                if (compileMod && MessageBox.Show(this, "Build the Release package for review? This runs MSBuild tasks. Continue only if you trust this project.\n\n" + root,
                    "Build C# project", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                    throw new OperationCanceledException();
                buildSummary = status.Text = "Preparing " + title;
                await DrainIdleTest(true, token);
                storage = StudioCache.Root(Storage.Home, root);
                await Task.Run(() => GeneratedHistory.RecoverWorkshopStages(storage, DateTime.UtcNow), token);
                stage = Path.Combine(storage, "workshop", Guid.NewGuid().ToString("N"));
                string output = Path.Combine(stage, "content");
                string hash = null;
                var package = await Task.Run(() =>
                {
                    if (!compileMod) foreach (var file in Files.Sources(root))
                    {
                        token.ThrowIfCancellationRequested();
                        if (!BuildInputs.Include(Files.Relative(root, file)))
                            throw new IOException("Remove local play or development data before packaging " + file);
                    }
                    using (BuildEstimate.Classic(root, category))
                    {
                        lease = GeneratedHistory.WorkshopLease(stage);
                        WorkerProcess.Run(worker, command + WorkerProcess.Quote(output), Path.GetDirectoryName(worker),
                            report, "Workshop package build failed.", token);
                        if (compileMod)
                        {
                            ModPackage.Validate(output);
                            foreach (var file in Files.Sources(output))
                                if (!BuildInputs.Include(Files.Relative(output, file)))
                                    throw new IOException("Remove local play or development data from the Release output: " + file);
                        }
                        hash = (string)Files.Xml(Path.Combine(stage, "ready.xml")).Root.Attribute("contentHash");
                        return BuildPackage.Inventory(output, token, hash);
                    }
                }, token);
                if (!IsVisible || token.IsCancellationRequested) throw new OperationCanceledException();
                string request = UploadRequest(root, title, stage, hash, null, choice, package, root + "\n" + log);
                if (request == null) throw new OperationCanceledException();
                token.ThrowIfCancellationRequested();
                RequireSavedContent(root);
                PublishedItems.GuardFolder(root, id);
                WorkshopIdentity.Guard(receipt, id, choice.Prior);
                submitting = true;
                buildSummary = status.Text = "Waiting for Steam confirmation";
                await Task.Run(() => WorkerProcess.Run(worker, "--studio-workshop " + WorkerProcess.Quote(request),
                    Path.GetDirectoryName(worker), report, "Workshop submission failed."));
                ulong accepted = WorkshopIdentity.Linked(receipt);
                buildSummary = "Steam confirmed " + title + " · " + category + " " + accepted;
                try { PublishedItems.RememberFolder(root, accepted); }
                catch (Exception e) { buildSummary += " · " + e.GetBaseException().Message; }
            }
            catch (OperationCanceledException) { buildSummary = "Workshop review cancelled"; }
            catch (Exception error)
            {
                buildSummary = error.GetBaseException().Message;
                log.AppendLine(error.ToString());
                if (IsVisible) Error(error);
            }
            finally
            {
                if (lease != null)
                {
                    lease.Dispose();
                    try { GeneratedHistory.RemoveWorkshopStage(storage, stage); }
                    catch (Exception e) { log.AppendLine("Check the staging folder " + stage + "\n" + e.Message); }
                }
                submitting = false;
                deliveryClock.Stop();
                buildCancellation = null;
                job.Dispose();
                buildLog = log.ToString();
                if (runningLog != null)
                {
                    runningSummary.Text = buildSummary;
                    runningLog.Text = buildLog;
                    runningLog = null;
                    runningSummary = null;
                }
                if (IsVisible) status.Text = buildSummary;
            }
        }
    }
}
