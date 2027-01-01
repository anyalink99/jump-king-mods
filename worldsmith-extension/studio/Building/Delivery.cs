using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        public static void InstallProp(Drawing sprite, Document target, string name, int x, int y)
        {
            PlacementImport.Install(sprite, target, name, x, y);
        }

        void UpdateSheet()
        {
            Sprite();
            var source = Doc.SheetSource;
            if (source == null)
                throw new InvalidOperationException("Open a saved native object and choose Edit animation.");
            if (D.Count != source.Rows * source.Columns)
                throw new InvalidOperationException("Keep the original frame count or make a new prop.");
            var target = docs.FirstOrDefault(d => d.Map && source.Image.StartsWith(d.Project.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            if (target == null)
                throw new InvalidOperationException("Reopen the map that owns this sheet.");
            var prior = PreviewTextures.Staged(target, source.Image);
            var original = prior == null ? Storage.Open(source.Image) : PreviewTextures.Open(prior);
            if (original.W != D.W * source.Columns || original.H != D.H * source.Rows)
                throw new InvalidOperationException("Keep the original frame dimensions or make a new prop.");
            target = target.Session.Loaded.FirstOrDefault(d => d.Data.Files.ContainsKey(source.Image)) ?? target;
            if (MessageBox.Show(this, "Replace this shared sheet in the map draft? Timing stays in the map XML.\n" + source.Image, "Update native sheet", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;
            byte[] metadata;
            var changed = Animation.Sheet(D, source.Columns, 0, out metadata);
            target.Edit(draft => target.Session.Stage(target, draft, source.Image, changed));
            Doc.Saved = D;
            Update();
            status.Text = "Map draft · " + source.Image;
        }

        void MakeProp()
        {
            Sprite();
            var targets = docs.Where(d => d.Map).ToList();
            if (targets.Count == 0)
                throw new InvalidOperationException("Open a room in another tab first.");
            string selected = Pick("Place in room", targets.Select(m => m.Title));
            if (selected == null)
                return;
            var target = targets.First(t => t.Title == selected);
            var v = Ui.Ask(this, "Install prop in " + selected, "New type", "lantern", "X", "240", "Y", "160");
            if (v == null)
                return;
            InstallProp(D, target, v[0], Ui.Int(v[1], 0, 479), Ui.Int(v[2], 0, 359));
            Switch(target);
            Mode("Scene");
        }

        string Bundle(string file)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, file);
            if (!File.Exists(path))
                throw new FileNotFoundException("Use the complete portable Worldsmith Extension package for " + file);
            return path;
        }

        bool forgeActive;
        void Home()
        {
            ProjectBrowser();
        }

        void Bridge(string action)
        {
            if (action == "open")
                Home();
            else if (action == "test")
                PlaySpawn();
            else if (action == "package")
                Workshop();
            else if (action == "links" || action == "platforms")
                Structure(action == "platforms");
            else if (action == "scene")
                Xml(MapProject.Scene);
            else
                throw new InvalidOperationException("Select the editor from the Map menu.");
        }

        void BuildMap()
        {
            RequireMap();
            var path = DirectoryPicker("Choose an empty output folder");
            if (path == null)
                return;
            if (Directory.EnumerateFileSystemEntries(path).Any())
                throw new InvalidOperationException("Choose an empty folder.");
            Files.PrepareOutput(Doc.Project.Root, path);
            Files.PrepareOutput(Doc.Project.Images, path);
            Deliver(DeliveryMode.Export, path, -1, -1);
        }

        void Forge(string action)
        {
            RequireMap();
            if (!Doc.Project.Provider)
                throw new InvalidOperationException("Open a project.toml first.");
            if (forgeActive || buildCancellation != null)
                throw new InvalidOperationException("Wait for the current build to finish.");
            if (action == "build" && (Doc.Dirty || docs.Any(d => d != Doc && d.Map && String.Equals(d.Project.Images, Doc.Project.Images, StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException("Save your project and close its editable export before regenerating it.");
            string repo = Repository(Doc.Project.Manifest);
            Execute(Path.Combine(repo, ".venv", "Scripts", "python.exe"), ProviderArguments(action, Doc.Project.Manifest), repo);
        }

        async void Execute(string exe, string args, string directory)
        {
            forgeActive = true;
            status.Text = "Building or checking project…";
            var log = new StringBuilder();
            bool success = true;
            try
            {
                await Task.Run(() => WorkerProcess.Run(exe, args, directory, line =>
                {
                    lock (log)
                        if (log.Length < 120000)
                            log.AppendLine(line);
                    Dispatcher.BeginInvoke(new Action(() => status.Text = line));
                }, "Project command failed."));
            }
            catch (Exception e)
            {
                log.AppendLine(e.GetBaseException().Message);
                success = false;
            }
            finally
            {
                forgeActive = false;
            }

            if (IsVisible)
            {
                status.Text = success ? "Completed" : "Command failed";
                SourcePane("Project · " + status.Text, log.ToString(), null);
            }
        }
    }
}
