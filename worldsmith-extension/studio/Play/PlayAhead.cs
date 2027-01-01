using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        ProjectSession idleOwner;
        readonly Stopwatch idleDelay = new Stopwatch();
        Task idleTest;
        CancellationTokenSource idleStop;
        bool idleTried;
        string idleState;
        string IdleHint
        {
            get { return Doc.Map && idleOwner == Doc.Session && !String.IsNullOrEmpty(idleState) ? "\n" + idleState : ""; }
        }

        void IdleTestTick()
        {
            if (buildCancellation != null || WaitingTest || StoppingTest || LiveLink.Active) return;
            var session = Doc.Map && !Doc.Project.Provider ? Doc.Session : null;
            if (session != idleOwner)
            {
                if (idleStop != null) idleStop.Cancel();
                idleOwner = session;
                idleState = "";
                idleTried = false;
                idleDelay.Restart();
            }
            if (session == null || idleTried || idleTest != null || !IsActive || View.Busy || validating != 0 ||
                forgeActive || idleDelay.ElapsedMilliseconds < 450) return;
            idleTried = true;
            StartIdleTest(Doc.Project);
        }

        async void StartIdleTest(MapProject map)
        {
            string home = Storage.Home;
            var owner = idleOwner;
            var stop = idleStop = new CancellationTokenSource();
            var token = stop.Token;
            try
            {
                idleState = "Preparing the saved map in the background";
                var task = Task.Run(() =>
                {
                    if (!StudioCache.Read(home).PrepareOnOpen || !PlayBatch.CanPrepare(map, token)) return "";
                    string storage = StudioCache.Root(home, map.Root, map.Images);
                    if (new DriveInfo(Path.GetPathRoot(storage)).AvailableFreeSpace < 2 * StudioCache.GiB) return "";
                    string worker = Bundle("WorldsmithExtension.Worker.exe");
                    var drafts = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                    // never run Steam, load a map module or start the native worker from the idle timer
                    using (var test = PreparedMap.PrepareChecked(map, drafts, worker, storage, true, -1, -1,
                        message => PlayTrace.Event("Background", message), token, null, true))
                        return test == null ? "" : "Saved map prepared in " + test.ElapsedMs + " ms. Play checks current edits.";
                }, token);
                idleTest = task;
                string state = await task;
                if (owner == idleOwner) idleState = state;
            }
            catch (OperationCanceledException) { if (owner == idleOwner) idleState = ""; }
            catch (Exception e)
            {
                if (owner == idleOwner) idleState = "Play will check the map on demand";
                PlayTrace.Event("Background", e.GetBaseException().Message);
            }
            finally
            {
                idleTest = null;
                idleStop = null;
                stop.Dispose();
            }
        }

        async Task DrainIdleTest(bool cancel, CancellationToken token = default(CancellationToken))
        {
            var task = idleTest;
            var stop = idleStop;
            if (task == null) return;
            if (cancel) stop.Cancel();
            using (token.Register(() => { try { stop.Cancel(); } catch (ObjectDisposedException) { } }))
            {
                try { await task.ConfigureAwait(false); }
                catch (Exception) { } // speculative work never vetoes the real check
            }
            token.ThrowIfCancellationRequested();
        }
    }
}
