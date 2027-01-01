using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace WorldsmithExtension.Studio
{
    internal static class StudioLaunch
    {
        internal static void Start(string folder, string arguments)
        {
            var path = Path.Combine(folder, "WorldsmithStudio.exe");
            using (var child = Process.Start(new ProcessStartInfo(path, arguments)
                { WorkingDirectory = folder, UseShellExecute = false }))
                if (child == null) throw new IOException("Could not start Worldsmith Studio.");
        }

        internal static bool Redirect(string[] args)
        {
            try
            {
                var launcher = Updates.Redirect(AppDomain.CurrentDomain.BaseDirectory);
                if (launcher == null) return false;
                // resolve dropped files before switching working directories
                Start(Path.GetDirectoryName(launcher), string.Join(" ", args.Select(p => WorkerProcess.Quote(Path.GetFullPath(p)))));
                return true;
            }
            catch (Exception error)
            {
                Trace.WriteLine("Using the original Studio installation. " + error.GetBaseException().Message);
                return false;
            }
        }
    }

    internal sealed partial class Shell
    {
        Button updateNotice;
        Task<UpdateRelease> checking;
        UpdateRelease availableUpdate;
        string preparedUpdate;
        bool checkedAtStartup;
        internal string RestartPackage { get; private set; }

        internal async void CheckAtStartup()
        {
            if (checkedAtStartup) return;
            checkedAtStartup = true;
            try
            {
                if (File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, PackageManifest.Name)) && Updates.Automatic)
                    await FindUpdate();
            }
            catch (Exception error) { Trace.WriteLine("Update check skipped. " + error.GetBaseException().Message); }
        }

        async Task FindUpdate()
        {
            if (checking == null || checking.IsCompleted) checking = Task.Run(() => Updates.Check());
            availableUpdate = await checking;
            updateNotice.Visibility = availableUpdate == null ? Visibility.Collapsed : Visibility.Visible;
            if (availableUpdate != null) updateNotice.ToolTip = "Worldsmith Studio " + availableUpdate.Version + " is available";
        }

        void StudioUpdates()
        {
            var panel = Ui.Grid("*", "Auto * Auto Auto");
            var window = Ui.Dialog(this, "Studio updates", panel, 455, 238);
            Ui.Put(panel, Ui.Label("Worldsmith Studio  " + Updates.Current, Ui.Text, 16, true), 0, 0);
            var message = Ui.Put(panel, Ui.Label("", Ui.Muted), 0, 1);
            message.TextWrapping = TextWrapping.Wrap;
            var automatic = Ui.Put(panel, new CheckBox { Content = "Check on startup", Margin = new Thickness(6, 8, 0, 14),
                Foreground = Ui.Brush(Ui.Text), IsChecked = Updates.Automatic }, 0, 2);
            automatic.Click += delegate
            {
                try { Updates.Automatic = automatic.IsChecked == true; }
                catch (Exception error) { automatic.IsChecked = automatic.IsChecked != true; message.Text = error.GetBaseException().Message; }
            };
            var actions = Ui.Put(panel, Ui.Grid("Auto * Auto Auto", "*"), 0, 3);
            Ui.Put(actions, Ui.Button("Release notes", () => Try(() =>
                Process.Start(Updates.Repository + "/releases/latest")), "", Ui.Body), 0, 0);
            var close = Ui.Put(actions, Ui.Button("Close", () => window.Close()), 2, 0);
            close.IsCancel = true;
            var next = Ui.Put(actions, Ui.Button("Check now", () => { }, "", Ui.Active), 3, 0);
            bool busy = false, restart = false;
            window.Closing += (s, e) => { if (busy) e.Cancel = true; };

            Action display = () =>
            {
                if (preparedUpdate != null)
                {
                    next.Content = "Restart Studio";
                    message.Text = "Version " + availableUpdate.Version + " is ready. Restart to finish installing.";
                }
                else if (availableUpdate != null)
                {
                    next.Content = "Download update";
                    message.Text = string.Format("Version {0} is available  ·  {1:0.0} MB", availableUpdate.Version, availableUpdate.Size / 1000000.0);
                }
                else
                {
                    next.Content = "Check again";
                    message.Text = "You're up to date.";
                }
            };
            Func<Task> check = async () =>
            {
                next.IsEnabled = false;
                message.Text = "Checking GitHub…";
                try { await FindUpdate(); display(); }
                catch (Exception error) { message.Text = error.GetBaseException().Message; next.Content = "Try again"; }
                finally { next.IsEnabled = true; }
            };
            window.Loaded += async delegate
            {
                if (availableUpdate == null) await check();
                else display();
            };
            next.Click += async delegate
            {
                if (availableUpdate == null) { await check(); return; }
                if (preparedUpdate != null)
                {
                    if (writingRecovery || validating > 0 || submitting || buildCancellation != null ||
                        PreparingTest || WaitingTest || StoppingTest || LiveLink.Active)
                    {
                        message.Text = "Finish the current operation or stop the running test before restarting.";
                        return;
                    }
                    try { Updates.VerifyCandidate(preparedUpdate); }
                    catch (Exception error) { preparedUpdate = null; display(); message.Text = error.GetBaseException().Message; return; }
                    restart = true;
                    window.Close();
                    return;
                }
                var release = availableUpdate;
                var bundle = AppDomain.CurrentDomain.BaseDirectory;
                busy = true;
                next.IsEnabled = close.IsEnabled = false;
                message.Text = "Downloading and verifying " + release.Version + "…";
                try
                {
                    preparedUpdate = await Task.Run(() =>
                    {
                        using (BuildEstimate.Update(Updates.PeakBytes(release, bundle)))
                            return Updates.Download(release, bundle);
                    });
                    display();
                }
                catch (Exception error) { message.Text = error.GetBaseException().Message; }
                finally { busy = false; next.IsEnabled = close.IsEnabled = true; }
            };
            window.ShowDialog();
            if (!restart) return;
            CloseForRestart(preparedUpdate);
        }

        internal void CloseForRestart(string package)
        {
            // let the normal save prompts veto the restart. don't arm a later close
            EventHandler accepted = delegate { RestartPackage = package; };
            Closed += accepted;
            try { Close(); }
            finally { Closed -= accepted; }
        }
    }
}
