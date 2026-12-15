using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.Win32;

namespace WorldsmithExtension.Studio
{
    internal sealed class PreparedMap : IDisposable
    {
        public string Folder, Source, Content, Revision, Session;
        IDisposable lease;
        bool accepted;
        ISet<string> ambient;
        string handoff;
        string Working { get { return Path.GetDirectoryName(Content); } }
        internal void MarkHandoff()
        {
            if (Session == null || lease == null) throw new IOException("No leased test folder.");
            string path = BuildInputs.Inside(Working, PlayStage.Handoff);
            string id = Guid.NewGuid().ToString("N");
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(stream)) writer.Write(id);
            handoff = id;
        }

        internal void EndHandoff()
        {
            if (handoff == null) return;
            try
            {
                string path = BuildInputs.Inside(Working, PlayStage.Handoff);
                if (File.Exists(path) && new FileInfo(path).Length <= 80 && File.ReadAllText(path) == handoff)
                    File.Delete(path);
            }
            catch (Exception) { } // an orphaned marker ages out on its own
            handoff = null;
        }

        public void Dispose()
        {
            if (lease != null)
                lease.Dispose();
            lease = null;
            if (accepted)
            {
                accepted = false;
                StudioCache.Released(Folder);
            }
        }

        internal static string Game(string bundle)
        {
            string steam = (string)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
            string installation = SteamInstallations.Game(bundle, bundle, steam);
            return string.IsNullOrEmpty(installation) ? null : Path.Combine(installation, "Content");
        }

        internal static void CopyContent(string source, string destination, CancellationToken token, bool play = false)
        {
            Files.PrepareOutput(source, destination);
            Directory.CreateDirectory(destination);
            Files.CopyDirectories(source, destination);
            foreach (string file in Files.Sources(source))
            {
                token.ThrowIfCancellationRequested();
                string path = Path.Combine(destination, Files.Relative(source, file));
                BuildInputs.CopyAsset(file, path, token);
            }
        }

        internal static void Export(string source, string destination, string expectedHash, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Files.PrepareOutput(source, destination);
            if (Directory.Exists(destination))
                throw new IOException("An export already exists at " + destination);
            string staging = Path.Combine(Path.GetDirectoryName(destination), ".studio-" + Guid.NewGuid().ToString("N"));
            try
            {
                CopyContent(source, staging, token);
                if (Files.ContentFingerprint(staging, token) != expectedHash)
                    throw new IOException("Export differs from the checked build.");
                token.ThrowIfCancellationRequested();
                Directory.Move(staging, destination);
            }
            finally
            {
                // the chosen folder can contain unrelated files by now. only retire our temporary copy
                if (Directory.Exists(staging))
                {
                    try
                    {
                        foreach (var file in Files.Sources(source))
                        {
                            string partial = BuildInputs.Inside(staging, Files.Relative(source, file));
                            if (!File.Exists(partial))
                                continue;
                            File.SetAttributes(partial, FileAttributes.Normal);
                            File.Delete(partial);
                        }

                        foreach (var folder in Files.SourceDirectories(staging).Reverse())
                            Directory.Delete(folder, false);
                        Directory.Delete(staging, false);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }
            }
        }

        internal static PreparedMap Prepare(MapProject map, IDictionary<string, byte[]> drafts, string worker, string storage, bool play, int x, int y, Action<string> log, CancellationToken token)
        {
            return PrepareChecked(map, drafts, worker, storage, play, x, y, log, token, null);
        }

        internal string Hash;
        internal BuildSnapshot Snapshot;
        internal bool Reused;
        internal long ElapsedMs, HashedBytes, CopiedBytes;

        static PreparedMap Open(string folder, bool play, bool readOnly = false)
        {
            IDisposable pin;
            try { pin = GeneratedHistory.Lease(folder); }
            catch (IOException)
            {
                if (!readOnly) throw;
                // other read-only checks can share this lease. the game never gets an immutable build
                Files.RequirePhysicalPath(folder + ".active");
                pin = new FileStream(folder + ".active", FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            }
            string working = play ? Path.Combine(folder, "play") : folder;
            return new PreparedMap
            {
                Folder = folder, Source = Path.Combine(working, "source"), Content = Path.Combine(working, "content"),
                Session = play ? Path.Combine(working, "content") : null, lease = pin
            };
        }

        static PreparedMap Locate(IEnumerable<string> candidates, string key, Action<string> log, CancellationToken token,
            bool play, IEnumerable<BuildInputs.Dependency> stock)
        {
            foreach (string folder in candidates)
            {
                PreparedMap cached = null;
                try
                {
                    string descriptor = BuildInputs.Inside(folder, "snapshot");
                    if (!File.Exists(descriptor) || new FileInfo(descriptor).Length > 256) continue;
                    string[] lines = File.ReadAllLines(descriptor);
                    if (lines.Length != 2 || lines[0] != key) continue;
                    if (lines[1] != File.ReadAllText(BuildInputs.Inside(folder, "accepted.txt"))) continue;
                    if (PlayStage.IsPlay(folder) != play) continue;
                    cached = Open(folder, play, !play);
                    BuildLedger.Current.Load(cached.Working);
                    if (play) PlayStage.Reset(folder, token);
                    string ready = BuildInputs.Inside(cached.Working, "ready.xml");
                    if (lines[1] != (string)Files.Xml(ready).Root.Attribute("contentHash"))
                        throw new IOException("Wrong content receipt.");
                    BuildReceipt.Validate(cached.Source, cached.Content, token);
                    if (stock != null) cached.ambient = PlayStage.Stock(cached.Content, stock, token);
                    if (play) PlayStage.Verify(cached.Working, cached.ambient);
                    cached.Reused = true;
                    log("Reused validated content · compiler skipped");
                    return cached;
                }
                catch (Exception e)
                {
                    if (cached != null) cached.Dispose();
                    if (e is OperationCanceledException) throw;
                    log("Cache miss · " + e.Message);
                }
            }
            return null;
        }

        void Compile(string worker, string previous, List<BuildInputs.Dependency> dependencies, Action<string> log, CancellationToken token, bool stock, PlayBatch batch, bool idle)
        {
            bool direct = batch != null && batch.Complete(log, token);
            if (idle && !direct) throw new OperationCanceledException();
            if (direct) File.WriteAllText(BuildInputs.Inside(Working, "atlas-play"), "1");
            string baseline = Files.SourceFingerprint(Source, token);
            if (!direct)
            {
                log("Starting compiler");
                try
                {
                    WorkerProcess.Run(worker, "--build " + WorkerProcess.Quote(Source) + " " + WorkerProcess.Quote(Content) +
                        " --studio-cache " + WorkerProcess.Quote(previous), Path.GetDirectoryName(worker), log, "Compilation failed.", token);
                }
                catch (WorkerProcessFailure error)
                {
                    log(error.ToString());
                    BuildIssue.FromCompiler(Source, error, token);
                    throw;
                }

                log("Compiler finished · validating receipt");
                BuildLedger.Current.Load(Working, "worker");
                if (Session != null) BuildLedger.Current.RequirePrivate(Content);
                BuildReceipt.Validate(Source, Content, token);
            }
            else BuildLedger.Current.RequirePrivate(Content);
            if (stock) dependencies = dependencies.Where(a => !PlayStage.Eligible(a)).ToList();
            if (dependencies.Count == 0 && !direct) return;
            if (dependencies.Count != 0) log("Restoring " + dependencies.Count + " compiled dependencies");
            var progress = Stopwatch.StartNew();
            int finished = 0;
            foreach (var asset in dependencies)
            {
                token.ThrowIfCancellationRequested();
                asset.Restore(Content, token, previous);
                finished++;
                if (progress.ElapsedMilliseconds < 400 && finished != dependencies.Count) continue;
                log("Restored " + finished + " / " + dependencies.Count + " · " + asset.Relative);
                progress.Restart();
            }
            BuildReceipt.Save(Source, Content, baseline, token);
        }

        void CheckNativeDraft(string worker, Action<string> log, CancellationToken token)
        {
            try
            {
                WorkerProcess.Run(worker, "--studio-play-xml " + WorkerProcess.Quote(Source) + " " + WorkerProcess.Quote(Content),
                    Path.GetDirectoryName(worker), log, "Native XML validation failed.", token);
            }
            catch (WorkerProcessFailure error)
            {
                log(error.ToString());
                BuildIssue.FromCompiler(Content, error, token);
                throw;
            }
        }

        static IDisposable CompilerInput(string candidate, CancellationToken token, Action<string> log, out string previous)
        {
            previous = "-";
            if (candidate == null) return null;
            if (!PlayStage.IsPlay(candidate))
            {
                previous = candidate;
                return null;
            }
            // compact layers can be compressed and have no worker signature
            if (File.Exists(BuildInputs.Inside(candidate, "play/atlas-play"))) return null;
            // don't borrow a test tree while the game can change it
            IDisposable lease = null;
            try
            {
                lease = GeneratedHistory.Lease(candidate);
                if (PlayStage.Busy(Path.GetDirectoryName(candidate))) throw new IOException("A game session owns the test folder.");
                PlayStage.Reset(candidate, token);
                previous = PlayStage.Working(candidate);
                return lease;
            }
            catch (Exception e)
            {
                if (lease != null) lease.Dispose();
                if (e is OperationCanceledException) throw;
                log("Skipping busy or changed test · " + e.Message);
                return null;
            }
        }

        internal static PreparedMap ForLaunch(MapProject map, IDictionary<string,byte[]> drafts, string worker, string storage,
            int x, int y, Action<string> log, CancellationToken token, Task idle = null)
        {
            log("Checking Steam subscriptions");
            using (var stop = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                var installed = Task.Run(() => BuildMods.Subscriptions(worker, log, stop.Token), stop.Token);
                try
                {
                    if (idle != null) idle.GetAwaiter().GetResult();
                    token.ThrowIfCancellationRequested();
                    return PrepareChecked(map, drafts, worker, storage, true, x, y, log, token, installed);
                }
                catch
                {
                    stop.Cancel();
                    try { installed.GetAwaiter().GetResult(); }
                    catch (Exception) { }
                    throw;
                }
            }
        }

        internal static PreparedMap PrepareChecked(MapProject map, IDictionary<string, byte[]> drafts, string worker, string storage,
            bool play, int x, int y, Action<string> log, CancellationToken token, Task<HashSet<string>> installed, bool idle = false)
        {
            if (map.ExtraArtwork) throw new InvalidDataException(map.LayoutWarning);
            var elapsed = Stopwatch.StartNew();
            if (play && !idle && drafts.Count != 0 && !map.Provider)
            {
                var patch = PlayXml.Select(map, drafts);
                if (patch != null && patch.Paths.All(File.Exists) &&
                    drafts.Keys.All(p => patch.Paths.Contains(p) || p.EndsWith(".wss", StringComparison.OrdinalIgnoreCase)))
                {
                    string history = Path.Combine(TestBuild.ProjectDirectory(storage, map.Manifest ?? map.Root, "Studio"), "tests");
                    Files.RequirePhysicalPath(history);
                    bool cold = !Directory.Exists(history) || !Directory.EnumerateDirectories(history, "build-*")
                        .Any(p => PlayStage.IsPlay(p) && File.Exists(BuildInputs.Inside(p, "accepted.txt")));
                    if (cold && PlayBatch.CanPrepare(map, token))
                    {
                        // keep a clean base even when the first stroke beats background preparation
                        log("Preparing the saved atlas before applying the first draft");
                        try
                        {
                            using (PrepareChecked(map, new Dictionary<string, byte[]>(), worker, storage, true,
                                -1, -1, log, token, installed)) { }
                        }
                        catch (BuildIssue)
                        {
                            // the draft itself may fix an invalid saved map
                            log("Checking the complete draft instead");
                        }
                    }
                }
            }
            // leases can write a new index and handoff, even on a hit
            long allowance = 8L * 1024 * 1024;
            if (play && drafts.Count != 0)
                allowance += 64L * 1024 * 1024 + drafts.Values.Where(v => v != null).Sum(v => (long)v.Length);
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using (var budget = StudioBudget.Acquire(storage, allowance, token, idle))
                        return PrepareReserved(map, drafts, worker, storage, play, x, y, log, token, installed, idle, budget, elapsed);
                }
                catch (StudioBudget.Insufficient e)
                {
                    if (attempt != 0 || idle || e.Required <= allowance) throw;
                    // a previous test of this very map can only be retired outside the project lock
                    allowance = e.Required;
                }
            }
        }

        static PreparedMap PrepareReserved(MapProject map, IDictionary<string, byte[]> drafts, string worker, string storage,
            bool play, int x, int y, Action<string> log, CancellationToken token, Task<HashSet<string>> installed, bool idle, StudioBudget budget, Stopwatch elapsed)
        {
            string project = TestBuild.ProjectDirectory(storage, map.Manifest ?? map.Root, "Studio");
            string history = Path.Combine(project, "tests");
            Files.RequirePhysicalPath(history);
            Directory.CreateDirectory(history);
            string game = Game(Path.GetDirectoryName(worker));
            string steam = (string)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
            using (var projectLock = new FileStream(Path.Combine(project, "prepare.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            using (var ledger = new BuildLedger(token))
            {
                bool busy = PlayStage.Busy(history);
                if (play && busy) throw new IOException("Jump King is running or Steam is starting a test. Wait for it to close.");
                var recent = new DirectoryInfo(history).GetDirectories("build-*")
                    .Where(d => PlayStage.Generated(d) && File.Exists(Path.Combine(d.FullName, "accepted.txt")))
                    .OrderByDescending(d => d.LastWriteTimeUtc).Select(d => d.FullName)
                    .Where(p => !busy || !PlayStage.IsPlay(p))
                    .Where(p => Directory.Exists(BuildInputs.Inside(PlayStage.Working(p), "content"))).ToArray();
                // a full Check or Workshop build mustn't evict the last two private play sessions
                var candidates = recent.Where(p => PlayStage.IsPlay(p) == play).Take(2).ToArray();
                string latest = candidates.FirstOrDefault() ?? recent.FirstOrDefault();
                if (play && latest == null) ledger.ReadAudio(storage);
                if (latest != null) ledger.Load(PlayStage.Working(latest));
                log("Checking input revisions · " + map.Title);
                var snapshot = BuildSnapshot.Capture(map, drafts, worker, game, steam, log, token, latest == null, play && latest == null);
                token.ThrowIfCancellationRequested();
                var mods = BuildMods.Declarations(map, drafts);
                bool eligible = play && (mods == null || !mods.Descendants("Resource").Any(r =>
                    ((string)r.Attribute("path") ?? "").Replace('\\', '/').StartsWith("audio/background/", StringComparison.OrdinalIgnoreCase))) &&
                    snapshot.Dependencies.Any(PlayStage.Eligible);
                // check the likely receipt while Steam is still answering. no test may use it until eligibility is confirmed
                PreparedMap early = null;
                HashSet<string> subscriptions = null;
                bool stock = false;
                if (installed != null && !installed.IsCompleted && latest != null)
                    early = Locate(candidates, PlayStage.Key(snapshot.Key, play, eligible), log, token, play,
                        eligible ? snapshot.Dependencies : null);
                try
                {
                    if (installed != null) subscriptions = installed.GetAwaiter().GetResult();
                    stock = eligible && PlayStage.Enabled(worker, game, steam, subscriptions, snapshot, log, token);
                }
                catch
                {
                    if (early != null) early.Dispose();
                    throw;
                }
                if (early != null && !stock && eligible) { early.Dispose(); early = null; }
                string key = snapshot.Deferred ? null : PlayStage.Key(snapshot.Key, play, stock);
                if (idle)
                {
                    if (candidates.Any(folder => File.Exists(BuildInputs.Inside(folder, "snapshot")) &&
                        File.ReadLines(BuildInputs.Inside(folder, "snapshot")).FirstOrDefault() == key))
                        return null;
                    if (mods != null || !PlayBatch.Bounded(snapshot, stock)) return null;
                }
                var result = snapshot.Deferred ? null : early ?? Locate(candidates, key, log, token, play, stock ? snapshot.Dependencies : null);
                PlayXml overlay = null;
                var previousInputs = play && result == null ? candidates.Select(PlayInputs.Read).FirstOrDefault(p => p != null) : null;
                if (play && result == null && latest != null && drafts.Count != 0)
                {
                    var changes = PlayXml.Select(map, drafts);
                    if (changes != null)
                    {
                        string baseline = PlayStage.Key(snapshot.WithoutDrafts(changes.Paths), true, stock);
                        var cached = Locate(candidates, baseline, log, token, true, stock ? snapshot.Dependencies : null);
                        if (cached != null)
                        {
                            try
                            {
                                if (changes.Compatible(cached.Source, cached.Content, token))
                                {
                                    result = cached;
                                    overlay = changes;
                                }
                            }
                            finally { if (result == null) cached.Dispose(); }
                        }
                    }
                }
                if (previousInputs != null && result == null)
                {
                    var changes = snapshot.SavedChanges(previousInputs, map, drafts, stock, token);
                    if (changes != null)
                    {
                        // don't touch a good baseline just because the editor opened it again
                        if (idle) return null;
                        budget.Ensure(96L * 1024 * 1024 + drafts.Values.Where(v => v != null).Sum(v => (long)v.Length));
                        var cached = Locate(candidates, previousInputs.Key, log, token, true, stock ? snapshot.Dependencies : null);
                        if (cached != null)
                        {
                            try
                            {
                                if (changes.Compatible(cached.Source, cached.Content, token))
                                {
                                    log("Updating " + changes.Paths.Count + " saved or edited files in the test copy");
                                    result = cached;
                                    overlay = changes;
                                }
                            }
                            finally { if (result == null) cached.Dispose(); }
                        }
                    }
                }
                bool compact = result == null && play && mods == null && !map.Provider && snapshot.Drafts.Length == 0 && PlayLayout.Candidate(map.Images);
                if (result == null)
                {
                    long required = BuildEstimate.Bytes(map, drafts, snapshot, play, stock, compact, token);
                    budget.Ensure(required);
                    result = Open(Path.Combine(history, "build-" + Guid.NewGuid().ToString("N")), play);
                }
                try
                {
                    result.Snapshot = snapshot;
                    var dependencies = new List<BuildInputs.Dependency>();
                    PlayBatch batch = null;
                    if (!result.Reused)
                    {
                        if (play) File.WriteAllText(BuildInputs.Inside(result.Folder, PlayStage.Marker), "1");
                        log("Cache miss · freezing source");
                        if (compact)
                            batch = PlayBatch.Start(map.Images, result.Source, result.Content, game, snapshot, log);
                        if (batch != null && previousInputs != null && previousInputs.TextureRevision == snapshot.TextureRevision())
                            batch.Previous = previousInputs;
                        if (idle && batch == null) throw new OperationCanceledException();
                        var sounds = snapshot.Dependencies.Where(d => snapshot.Deferred || (stock && PlayStage.Eligible(d)))
                            .SelectMany(d => d.LegacyFile == null ? new[] { d.Origin } : new[] { d.LegacyFile, d.Origin });
                        ledger.DuringPrefetch(sounds, () =>
                            BuildInputs.Freeze(map, drafts, result.Source, game, dependencies, log, token, snapshot.Deferred, batch));
                        if (snapshot.Deferred)
                        {
                            snapshot.FinishLegacy(dependencies, token);
                            log("Verified " + dependencies.Count + " game sounds against the original export");
                        }
                    }
                    log("Auditing map and mods");
                    MapRequirements.Audit(result.Source, game, steam, play, log, token, mods, subscriptions);
                    if (!result.Reused)
                    {
                        string previous;
                        var reusable = recent.FirstOrDefault(p => !PlayStage.IsPlay(p) || !File.Exists(BuildInputs.Inside(p, "play/atlas-play")));
                        using (CompilerInput(idle || batch != null ? null : reusable, token, log, out previous))
                            result.Compile(worker, previous, dependencies, log, token, stock, batch, idle);
                        if (snapshot.Deferred) throw new IOException("Audio verification did not finish.");
                        key = PlayStage.Key(snapshot.Key, play, stock);
                    }
                    if (overlay != null)
                    {
                        log("Checking " + overlay.Paths.Count + " draft files · reusing unchanged assets");
                        overlay.Apply(result.Working, result.Content, token);
                        if (overlay.HasXml && !PlayLayout.Validated(result.Content)) result.CheckNativeDraft(worker, log, token);
                    }
                    token.ThrowIfCancellationRequested();
                    log("Checking compiled keys and native objects");
                    var ambient = result.ambient ?? (stock ? PlayStage.Stock(result.Content, snapshot.Dependencies, token) : null);
                    if (ambient != null)
                        log("Using " + ambient.Count + " verified ambience tracks directly from Jump King");
                    BuildAudit.Check(result.Content, map.Count, log, token, game, ambient, result.Reused && (overlay == null || !overlay.HasXml));
                    BuildMods.Resources(mods, result.Content, log);
                    result.Hash = overlay != null ? Files.ContentFingerprint(result.Content, token) :
                        (string)Files.Xml(Path.Combine(result.Working, "ready.xml")).Root.Attribute("contentHash");
                    result.Revision = (stock || overlay != null ? BuildLedger.Digest(System.Text.Encoding.UTF8.GetBytes(key + result.Hash)) : result.Hash).Substring(0, 12);
                    log("Content " + result.Hash);
                    if (play)
                    {
                        log("Preparing isolated test");
                        if (!result.Reused)
                        {
                            PlayStage.Record(result.Working, result.Content, ambient);
                            PlayStage.Verify(result.Working, ambient);
                        }
                        if (x >= 0 && (overlay == null || !overlay.HasStart)) PlayStage.RememberStart(result.Working, result.Content);
                        BuildAudit.SpawnTo(result.Source, result.Session, map.Count, x < 0 ? 0 : map.Screen, x, y, log, overlay != null, overlay == null ? null : overlay.CollisionPng);
                    }
                    log("Checking for external edits");
                    snapshot.Verify(BuildSnapshot.Capture(map, drafts, worker, game, steam, s => { }, token));
                    token.ThrowIfCancellationRequested();
                    if (!result.Reused || play) ledger.Save(result.Working);
                    if (!result.Reused)
                    {
                        if (play) snapshot.SaveInputs(result.Working, key, result.Hash);
                        File.WriteAllLines(Path.Combine(result.Folder, "snapshot"), new[] { key, result.Hash });
                        File.WriteAllText(Path.Combine(result.Folder, "accepted.txt"), result.Hash);
                    }
                    Directory.SetLastWriteTimeUtc(result.Folder, DateTime.UtcNow);
                    if (!result.Reused) StudioCache.Accepted(storage, result.Folder);
                    if (play && latest == null && !result.Reused)
                    {
                        try { ledger.RememberAudio(storage); }
                        catch (IOException) { log("Sound index busy. Other maps will verify their own files."); }
                        catch (UnauthorizedAccessException) { log("Sound index unavailable. Other maps will verify their own files."); }
                    }
                    result.accepted = true;
                    Action prune = () =>
                    {
                        if (!PlayStage.Busy(history))
                            GeneratedHistory.Prune(project, "tests", "build-", 2, DateTime.UtcNow, true, p => PlayStage.IsPlay(p) == play);
                    };
                    if (!result.Reused && candidates.Length == 2)
                    {
                        ledger.Rotate(result.Content, prune);
                        try { ledger.Save(result.Working); }
                        catch (IOException) { log("Cache index unavailable · next check will verify changed files."); }
                        catch (UnauthorizedAccessException) { log("Cache index is read-only."); }
                    }
                    else prune();
                    result.ElapsedMs = elapsed.ElapsedMilliseconds;
                    result.HashedBytes = ledger.HashBytes;
                    result.CopiedBytes = ledger.CopyBytes;
                    log(ledger.Stats());
                    log("Stage ready · " + result.ElapsedMs + " ms");
                    // a draft didn't create a new generation. the checked receipt still describes the original
                    if (overlay != null) result.Reused = false;
                    return result;
                }
                catch
                {
                    try
                    {
                        if (overlay != null) PlayStage.Reset(result.Folder, CancellationToken.None);
                    }
                    finally { result.Dispose(); }
                    if (result.Reused) throw;
                    // a failed attempt mustn't evict either successful build
                    string failed = Path.Combine(history, "previous-" + Guid.NewGuid().ToString("N"));
                    try
                    {
                        Directory.Move(result.Folder, failed);
                        GeneratedHistory.Prune(project, "tests", "previous-", 1, DateTime.UtcNow, true);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    throw;
                }
            }
        }
    }
}
