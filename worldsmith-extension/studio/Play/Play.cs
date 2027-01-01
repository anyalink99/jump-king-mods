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
using System.Xml.Linq;
using Microsoft.Win32;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        enum DeliveryMode
        {
            Play,
            Prepare,
            Check,
            Export,
            Workshop
        }

        CancellationTokenSource buildCancellation;
        TextBox runningLog;
        TextBlock runningSummary;
        PreparedMap activePlay;
        string buildSummary = "No build yet", buildLog = "";
        BuildIssue buildIssue, navigatingIssue;
        int issueIndex;
        ProjectSession buildOwner;
        readonly Stopwatch launchClock = new Stopwatch();
        readonly Stopwatch deliveryClock = new Stopwatch();
        string currentPhase = "";
        bool seenProcess, seenAdapter, seenPlayable, observedStop;
        ProjectSession restartOwner;
        bool PreparingTest, WaitingTest, StoppingTest;
        string BuildPhase { get { return currentPhase + " · " + (deliveryClock.ElapsedMilliseconds / 1000) + " s"; } }
        bool submitting;
        void CloseDelivery()
        {
            if (idleStop != null) idleStop.Cancel();
            if (buildCancellation != null && !submitting)
                buildCancellation.Cancel();
            if (activePlay != null)
                activePlay.Dispose();
        }

        void PlaySpawn()
        {
            if (Doc.PackageFolder != null)
            {
                if (Doc.PackageKind == "Tileset") TilesetManager(Doc.PackageFolder, true);
                else ContentBuild(Doc.PackageFolder, Doc.PackageKind, "test");
                return;
            }
            if (PreparingTest || WaitingTest || StoppingTest || LiveLink.Active)
            {
                GameDock();
                status.Text = PreparingTest ? BuildPhase : LiveLink.Status;
                return;
            }
            if (activePlay != null && GameRunning())
            {
                status.Text = "Close the unlinked Jump King window before starting a new test.";
                return;
            }
            Deliver(DeliveryMode.Play, null, -1, -1);
        }

        void RestartSpawn()
        {
            RequireMap();
            if (buildCancellation != null) throw new InvalidOperationException("Cancel preparation before restarting.");
            if (!LiveLink.Active) { PlaySpawn(); return; }
            if (!LiveLink.Matches(Doc)) throw new InvalidOperationException("Another map owns this test.");
            restartOwner = Doc.Session;
            StopTest();
        }

        void PollDelivery()
        {
            if (activePlay == null) return;
            if (!seenAdapter && LiveLink.Connected)
            {
                activePlay.EndHandoff();
                seenProcess = seenAdapter = true;
                WaitingTest = false;
                PlayTrace.Event("Adapter", "Connected · PID " + LiveLink.ProcessId + " · " + activePlay.Revision);
            }
            if (!seenPlayable && LiveLink.Connected && LiveLink.WorldReady)
            {
                seenPlayable = true;
                PlayTrace.Event("World", "Playable update", LiveLink.Screen);
            }
            if (StoppingTest && LiveLink.Active && !LiveLink.Stopping && !LiveLink.StopAcknowledged)
            {
                restartOwner = null;
                StoppingTest = false;
                status.Text = "Stop expired. Check the current attempt before retrying.";
                PlayTrace.Event("Stop", "Expired · game still linked");
            }
            if (!observedStop && LiveLink.StopAcknowledged)
            {
                observedStop = true;
                PlayTrace.Event("Stop", "Game acknowledged exit request");
            }
            if (launchClock.ElapsedMilliseconds < 300) return;
            launchClock.Restart();
            bool running = LiveLink.ProcessAlive || GameRunning();
            if (running && !seenProcess)
            {
                activePlay.EndHandoff();
                seenProcess = true;
                PlayTrace.Event("Process", "Jump King detected · waiting for session handshake");
            }
            if (LiveLink.Active || running)
            {
                if (!LiveLink.Active)
                {
                    WaitingTest = StoppingTest = false;
                    restartOwner = null;
                }
                return;
            }
            if (!seenProcess && !seenAdapter && WaitingTest && DateTime.UtcNow < handoffDeadline) return;
            bool retry = restartOwner != null && restartOwner == Doc.Session && seenAdapter;
            if (seenProcess) activePlay.EndHandoff();
            restartOwner = null;
            WaitingTest = StoppingTest = false;
            activePlay.Dispose();
            activePlay = null;
            PlayTrace.Event("Process", seenProcess ? "Closed" : "Launch not confirmed");
            status.Text = seenProcess ? "Game closed" : "No game process detected. Check Steam before retrying.";
            if (retry && IsVisible) PlaySpawn();
            else HideGameView();
        }
        DateTime handoffDeadline;

        void PlayHere()
        {
            RequireMap();
            int room = View.FootRoom, x = View.FootX, y = View.FootY;
            if (room <= 0 || room > Doc.Project.Count || x < 0 || y < 0 || x > 480 || y > 360)
                throw new InvalidOperationException("Point to a clear spot for the player's feet.");
            if (LiveLink.Connected && LiveLink.Matches(Doc))
            {
                LiveLink.Go(Doc.Session.Room(room), x, y);
                return;
            }

            if (room != Doc.Project.Screen) Screen(room);
            Deliver(DeliveryMode.Play, null, x, y);
        }

        void RestartCheckpoint()
        {
            if (!LiveLink.Connected || !LiveLink.Matches(Doc))
                throw new InvalidOperationException("Connect this map to a live test first.");
            LiveLink.Retry();
        }

        void StopTest()
        {
            if (submitting)
                throw new InvalidOperationException("A Workshop submission is awaiting Steam.");
            if (buildCancellation != null)
            {
                buildCancellation.Cancel();
                return;
            }

            if (!LiveLink.Active && idleStop != null)
            {
                idleStop.Cancel();
                return;
            }
            if (!LiveLink.Active)
                throw new InvalidOperationException("No linked test. Close a standalone session from Jump King.");
            LiveLink.Stop();
            StoppingTest = true;
            PlayTrace.Event("Stop", "Requested · waiting for game exit");
            status.Text = "Stop requested";
        }

        void PrepareTest()
        {
            RequireMap();
            CheckLaunch();
            Deliver(DeliveryMode.Prepare, null, -1, -1);
        }

        void VerifyMap()
        {
            Deliver(DeliveryMode.Check, null, -1, -1);
        }

        void OpenBuildIssue()
        {
            var issue = issueIndex == 0 ? buildIssue : buildIssue.Related[issueIndex - 1];
            if (issue == null || Doc.Session != buildOwner)
                return;
            JumpToIssue(null, issue.Room);
            string key = issue.Relative.Replace('\\', '/');
            if (!key.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            {
                string path = Doc.Project.FileAt(key);
                string ext = Path.GetExtension(key).ToLowerInvariant();
                if (ext == ".wav" || ext == ".mp3" || key.StartsWith("audio/"))
                    AudioPane();
                else if (issue.Room == 0 && File.Exists(path) && (ext == ".png" || ext == ".bmp"))
                    Open(path, 1);
                return;
            }

            navigatingIssue = issue;
            try
            {
                if (Doc.Project.Xml.ContainsKey(key))
                {
                    Xml(key);
                    return;
                }

                string path = Doc.Project.FileAt(key);
                if (File.Exists(path))
                {
                    try
                    {
                        OpenXml(key);
                        return;
                    }
                    catch (System.Xml.XmlException)
                    {
                    }
                }
                else
                    path = BuildInputs.Inside(Doc.Project.Images, key);
                if (File.Exists(path))
                    SourcePane(key, File.ReadAllText(path), null);
            }
            finally
            {
                navigatingIssue = null;
            }
        }

        void FocusBuildIssue(string key, TextBox box)
        {
            var issue = navigatingIssue;
            if (issue == null || issue.Line <= 0 || !String.Equals(issue.Relative, key, StringComparison.OrdinalIgnoreCase))
                return;
            Action focus = () =>
            {
                int line = issue.Line - 1;
                int start, length;
                if (!issue.Locate(box.Text, out start, out length))
                    return;
                box.Focus();
                box.Select(start, length);
                if (line < box.LineCount)
                    box.ScrollToLine(line);
            };
            if (box.IsLoaded)
                focus();
            else
                box.Loaded += (sender, args) => focus();
        }

        void ShowBuildLog()
        {
            var grid = Ui.Grid("*", "Auto *");
            var header = Ui.Grid("Auto *", "Auto");
            Ui.Put(grid, header, 0, 0);
            var row = Ui.Put(header, Ui.Row(), 0, 0);
            if (buildCancellation != null && !submitting)
            {
                var preparation = buildCancellation;
                row.Children.Add(B("Cancel", () =>
                {
                    if (buildCancellation == preparation && !submitting)
                        preparation.Cancel();
                }));
            }

            var summary = Ui.Put(header, Ui.Label(buildSummary, buildIssue == null ? Ui.Text : "#F8B18F"), 1, 0);
            if (buildIssue != null && buildOwner == Doc.Session)
            {
                var first = buildIssue;
                var group = new[]
                {
                    first
                }.Concat(first.Related ?? new BuildIssue[0]).ToArray();
                var open = B("Open issue", OpenBuildIssue);
                Action<int> show = delta =>
                {
                    if (buildIssue != first)
                        return;
                    issueIndex = (issueIndex + delta + group.Length) % group.Length;
                    var issue = group[issueIndex];
                    string key = issue.Relative.Replace('\\', '/').ToLowerInvariant();
                    open.IsEnabled = issue.Room > 0 || key.EndsWith(".xml") || key.EndsWith(".png") || key.EndsWith(".bmp") || key.EndsWith(".wav") || key.EndsWith(".mp3") || key.StartsWith("audio/");
                    summary.Text = (group.Length > 1 ? (issueIndex + 1) + "/" + group.Length + " · " : "") + issue.Message;
                    summary.ToolTip = summary.Text;
                };
                if (group.Length > 1)
                {
                    row.Children.Add(B("‹", () => show(-1), "Previous issue"));
                    row.Children.Add(B("›", () => show(1), "Next issue"));
                }

                row.Children.Add(open);
                show(0);
            }

            summary.TextWrapping = TextWrapping.Wrap;
            summary.MaxHeight = 72;
            summary.ToolTip = summary.Text;
            var log = Ui.Entry(buildLog);
            log.IsReadOnly = true;
            log.AcceptsReturn = true;
            log.VerticalContentAlignment = VerticalAlignment.Top;
            log.VerticalScrollBarVisibility = log.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            log.Loaded += (sender, args) => log.ScrollToEnd();
            if (buildCancellation != null)
            {
                runningSummary = summary;
                runningLog = log;
                summary.Text = BuildPhase;
            }
            Ui.Put(grid, log, 0, 1);
            Dock("Build", grid);
        }

        static bool GameRunning()
        {
            var running = Process.GetProcessesByName("JumpKing");
            foreach (var process in running)
                process.Dispose();
            return running.Length != 0;
        }

        void CheckLaunch()
        {
            if (GameRunning() || WaitingTest || StoppingTest || LiveLink.Active)
                throw new InvalidOperationException("Jump King is running or starting. Stop the test before launching again.");
        }

        void Launch(Document doc, PreparedMap result, int x, int y)
        {
            CheckLaunch();
            string steam = (string)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamExe", null);
            var info = TestBuild.Launch(steam, result.Session, "Level");
            LiveLink.Begin(doc, result.Session, x, y, result.Revision);
            try
            {
                DockSession();
                result.MarkHandoff();
                using (var started = Process.Start(info))
                    if (started == null)
                        throw new IOException("Steam didn't start.");
            }
            catch
            {
                result.EndHandoff();
                LiveLink.Disconnect();
                throw;
            }

            seenProcess = seenAdapter = seenPlayable = observedStop = false;
            WaitingTest = true;
            launchClock.Restart();
            handoffDeadline = DateTime.UtcNow.AddSeconds(90);
            PlayTrace.Event("Steam", "Handoff after " + deliveryClock.ElapsedMilliseconds + " ms \u00b7 " + result.Revision, doc.Project.Screen);
            if (activePlay != null)
                activePlay.Dispose();
            activePlay = result;
        }

        async void Deliver(DeliveryMode mode, string output, int x, int y, Submission upload = null)
        {
            PreparedMap result = null;
            var log = new StringBuilder();
            if (buildCancellation != null || forgeActive)
            {
                status.Text = "A build is already running";
                return;
            }

            buildCancellation = new CancellationTokenSource();
            var token = buildCancellation.Token;
            var doc = Doc;
            bool play = mode == DeliveryMode.Play;
            bool prepare = mode == DeliveryMode.Prepare;
            bool entered = false, started = false;
            deliveryClock.Restart();
            if ((play || prepare) && doc.Map) PlayTrace.Start(doc.Project.Title, doc.Project.Screen);
            currentPhase = "Preparing";
            buildIssue = null;
            issueIndex = 0;
            buildLog = "";
            buildOwner = doc.Session;
            bool details = mode == DeliveryMode.Check || mode == DeliveryMode.Workshop || prepare;
            var progress = Stopwatch.StartNew();
            Action<string> report = line =>
            {
                lock (log)
                {
                    if (log.Length > 120000)
                        log.Remove(0, 24000);
                    log.AppendLine(line);
                    if (progress.ElapsedMilliseconds < 250 && line.StartsWith("Building "))
                        return;
                    progress.Restart();
                    if (!line.StartsWith("Building ")) PlayTrace.Event(mode.ToString(), line);
                    currentPhase = line.StartsWith("Building ") ? "Compiling" : line.Split('·')[0].Trim();
                    buildLog = log.ToString();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (buildCancellation != null && buildCancellation.Token == token)
                        {
                            status.Text = line;
                            if (runningLog != null && runningLog.IsVisible)
                            {
                                bool followEnd = runningLog.VerticalOffset + runningLog.ViewportHeight >= runningLog.ExtentHeight - 2;
                                runningSummary.Text = BuildPhase;
                                runningLog.Text = buildLog;
                                if (followEnd) runningLog.ScrollToEnd();
                            }
                        }
                    }));
                }
            };
            try
            {
                RequireMap();
                if (doc.Project.ExtraArtwork) throw new InvalidDataException(doc.Project.LayoutWarning);
                if (play)
                {
                    CheckLaunch();
                    PreparingTest = true;
                    GameDock();
                    entered = true;
                    await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
                }
                if (prepare && IsVisible) ShowBuildLog();
                string worker = Bundle("WorldsmithExtension.Worker.exe");
                string storage = StudioCache.Root(Storage.Home, doc.Project.Root, doc.Project.Images);
                if (upload != null)
                {
                    report("Checking Workshop destination");
                    WorkshopIdentity.Guard(upload.Receipt, upload.Id, upload.Prior);
                    upload.Target = await Task.Run(() => BuildPackage.Target(worker, upload.Id, token), token);
                    if (Doc.Session != doc.Session || !IsVisible || !ChooseMetadata(upload, doc.Project.Title)) throw new OperationCanceledException();
                }
                long revision = doc.Session.Revision;
                report("Capturing draft");
                var art = docs.Where(d => !d.Map).ToDictionary(d => d, d => d.Data);
                var drafts = upload != null && upload.Saved ? new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase) : DraftFiles();
                report("Captured " + drafts.Count + " draft files");
                status.Text = buildSummary = "Preparing " + doc.Project.Title;
                var idle = DrainIdleTest(!(play || prepare) || idleOwner != doc.Session, token);
                result = await Task.Run(() =>
                {
                    if (play)
                        return PreparedMap.ForLaunch(doc.Project, drafts, worker, storage, x, y, report, token, idle);
                    idle.GetAwaiter().GetResult();
                    return PreparedMap.Prepare(doc.Project, drafts, worker, storage, prepare, x, y, report, token);
                }, token);
                token.ThrowIfCancellationRequested();
                if (!IsVisible || doc.Session != Doc.Session || revision != doc.Session.Revision)
                    throw new InvalidOperationException("The draft changed. Run again to use the current revision.");
                foreach (var drawing in docs.Union(art.Keys).Where(d => !d.Map))
                {
                    string image = drawing.SheetSource == null ? drawing.Path : drawing.SheetSource.Image;
                    if (image == null || !image.StartsWith(doc.Project.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                    Drawing before;
                    if (!art.TryGetValue(drawing, out before) || before != drawing.Data || !docs.Contains(drawing))
                        throw new IOException("Asset changed during preparation · " + image);
                }
                string label = doc.Project.Title + " · " + result.Revision;
                buildSummary = (prepare ? "Test copy ready · " : "Checked ") + label;
                if (play)
                {
                    Launch(doc, result, x, y);
                    started = true;
                    result = null;
                    buildSummary = "Starting " + label;
                    GameDock();
                }
                else if (mode == DeliveryMode.Export)
                {
                    string target = Path.Combine(output, "content");
                    await Task.Run(() => PreparedMap.Export(result.Content, target, result.Hash, token));
                    buildSummary = "Built " + label + " · " + target;
                }
                else if (mode == DeliveryMode.Workshop)
                {
                    report("Checking package inventory");
                    var package = await Task.Run(() => BuildPackage.Inventory(result.Content, token, result.Hash), token);
                    token.ThrowIfCancellationRequested();
                    if (Doc.Session != doc.Session || !IsVisible || revision != doc.Session.Revision)
                        throw new IOException("Project changed. Review the current revision.");
                    string request = UploadRequest(doc, result, upload, package, buildLog);
                    if (request == null) throw new OperationCanceledException();
                    try
                    {
                        report("Rechecking reviewed revision");
                        await Task.Run(() =>
                        {
                            string game = PreparedMap.Game(Path.GetDirectoryName(worker));
                            string steam = (string)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
                            result.Snapshot.Verify(BuildSnapshot.Capture(doc.Project, drafts, worker, game, steam, s => { }, token));
                        }, token);
                        token.ThrowIfCancellationRequested();
                        if (!IsVisible || Doc.Session != doc.Session || revision != doc.Session.Revision || !upload.Saved && !SameFiles(drafts, DraftFiles()))
                            throw new IOException("The draft changed. Review the current revision.");
                        WorkshopIdentity.Guard(upload.Receipt, upload.Id, upload.Prior);
                        report("Waiting for Steam confirmation");

                        submitting = true;
                        await Task.Run(() => WorkerProcess.Run(worker, "--studio-workshop " + WorkerProcess.Quote(request), Path.GetDirectoryName(worker), report, "Workshop submission failed."));
                        buildSummary = "Steam confirmed " + label + " · Level " + WorkshopIdentity.Linked(upload.Receipt);
                        if (IsVisible && Doc.Session == doc.Session) Workshop();
                        details = false;
                    }
                    finally
                    {
                        try { File.Delete(request); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                buildSummary = "Cancelled";
                PlayTrace.Event("Cancelled", currentPhase);
            }
            catch (Exception e)
            {
                PlayTrace.Event("Failed", currentPhase + " · " + e.GetBaseException().Message);
                buildIssue = e as BuildIssue;
                buildSummary = e.GetBaseException().Message;
                log.AppendLine(e.ToString());
                if (buildIssue != null && buildIssue.Related != null)
                    foreach (var other in buildIssue.Related)
                        log.AppendLine(other.Message);
                details = true;
            }
            finally
            {
                deliveryClock.Stop();
                PreparingTest = false;
                if (entered && !started) HideGameView();
                submitting = false;
                if (result != null)
                    result.Dispose();
                buildCancellation.Dispose();
                buildCancellation = null;
                if (runningLog != null)
                {
                    runningSummary.Text = buildSummary;
                    runningLog.Text = log.ToString();
                    runningLog = null;
                    runningSummary = null;
                }
                buildLog = log.ToString();
                if (IsVisible)
                {
                    status.Text = buildSummary;
                    if (details)
                        ShowBuildLog();
                }
            }
        }

        static bool SameFiles(IDictionary<string, byte[]> before, IDictionary<string, byte[]> after)
        {
            if (before.Count != after.Count)
                return false;
            foreach (var pair in before)
            {
                if (pair.Key.IndexOf(Path.DirectorySeparatorChar + ".worldsmith-extension" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                byte[] bytes;
                if (!after.TryGetValue(pair.Key, out bytes) || pair.Value != bytes && (pair.Value == null || bytes == null || !pair.Value.SequenceEqual(bytes)))
                    return false;
            }

            return true;
        }
    }
}
