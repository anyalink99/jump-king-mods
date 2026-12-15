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
using System.Windows.Media;
using System.Xml.Linq;
using Microsoft.Win32;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        void RequireSavedContent(string folder)
        {
            string prefix = folder.TrimEnd('\\') + "\\";
            foreach (var doc in docs.Where(d => !d.Map && d.Path != null && Path.GetFullPath(d.Path).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                if (doc.Dirty) throw new IOException("Save " + doc.Title + " before building this project.");
                if (!PackageArtwork.Paired(doc)) continue;
                string layers = PackageArtwork.Layers(doc.Path);
                if (doc.Revisions[doc.Path] != Storage.Hash(doc.Path) || doc.Revisions[layers] != Storage.Hash(layers))
                    throw new IOException("The project PNG or its layers changed outside Studio. Reopen " + doc.Title + " before building.");
            }
            string loose = Files.Sources(folder).FirstOrDefault(p => String.Equals(Path.GetExtension(p), ".wss", StringComparison.OrdinalIgnoreCase));
            if (loose != null)
                throw new IOException("Move this Studio drawing outside the package and export its PNG before building.\n" + loose);
        }

        void ImportContentFile(string root, string category)
        {
            var dialog = new OpenFileDialog { Title = "Import project files", Multiselect = true };
            if (dialog.ShowDialog(this) != true) return;
            var files = new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
            var guard = new Document(new Drawing(1,1), null);
            long total = 0;
            foreach (var file in dialog.FileNames)
            {
                string to = BuildInputs.Inside(root, Path.GetFileName(file));
                if (File.Exists(to)) throw new IOException("An asset already has this name: " + to);
                if ((total += new FileInfo(file).Length) > 67108864) throw new IOException("Import up to 64 MiB at a time.");
                if (!BuildInputs.Include(Path.GetFileName(file))) throw new IOException("Choose project assets, not local settings or receipts.");
                files.Add(to, File.ReadAllBytes(file));
                guard.Revisions[to] = "-";
            }
            Storage.Save(guard, files);
            ContentProject(root, category);
        }

        internal static XElement[] ContentFields(XDocument source,string query)
        {
            return source.Descendants().Where(n=>!n.HasElements &&
                Matches(string.Join("/",n.AncestorsAndSelf().Reverse().Select(a=>a.Name.LocalName))+" "+n.Value,query)).ToArray();
        }

        void EditContentFile(string path)
        {
            Files.RequirePhysicalPath(path);
            if (new FileInfo(path).Length > 4194304) throw new IOException("Edit text files up to 4 MiB.");
            var guard = new Document(new Drawing(1,1), null);
            guard.Watch(path);
            Encoding encoding;
            string initial;
            using (var input = new StreamReader(path, new UTF8Encoding(false, true), true))
            {
                initial = input.ReadToEnd();
                encoding = input.CurrentEncoding;
            }
            var body = Ui.Grid("*", "Auto * Auto");
            var tools = Ui.Put(body, new WrapPanel(), 0, 0);
            var text = Ui.Put(body, Ui.Entry(initial), 0, 1);
            text.Height = Double.NaN;
            text.VerticalContentAlignment = VerticalAlignment.Top;
            text.VerticalScrollBarVisibility = text.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            text.AcceptsReturn = text.AcceptsTab = true;
            text.FontFamily = new FontFamily("Consolas");
            text.TextWrapping = TextWrapping.NoWrap;
            var fields = new StackPanel();
            var scroll = Ui.Put(body, Ui.Scroll(fields), 0, 1);
            scroll.Visibility = Visibility.Collapsed;
            bool xml = new[] {".xml", ".csproj"}.Contains(Path.GetExtension(path).ToLowerInvariant());
            bool modified = false;
            XDocument tree = null;
            Action sync = () =>
            {
                if (modified) text.Text = tree.ToString();
                modified = false;
            };
            int limit=100;
            var search=Ui.Entry("",146);
            search.ToolTip="Filter field paths and values";
            Action draw = null;
            search.TextChanged+=(s,e)=>{limit=100;if(tree!=null)draw();};
            draw = () =>
            {
                fields.Children.Clear();
                var hits=ContentFields(tree,search.Text);
                fields.Children.Add(Ui.Label(Math.Min(hits.Length,limit)+" / "+hits.Length+" fields",Ui.Muted));
                foreach (var leaf in hits.Take(limit))
                {
                    if (leaf.Parent != null && leaf.Parent.Name == "Reskin" && leaf.Name == "skin")
                    {
                        var record = leaf.Parent;
                        var actions = Ui.Row();
                        actions.Children.Add(Ui.Label("Reskin", Ui.Accent));
                        actions.Children.Add(B("Remove", () => { record.Remove(); modified = true; draw(); }));
                        fields.Children.Add(actions);
                    }
                    string name = leaf.Name.LocalName.Replace('_', ' ');
                    var row = Ui.Grid("160 *", "34");
                    Ui.Put(row, Ui.Label(name, Ui.Muted), 0, 0).ToolTip=string.Join("/",leaf.AncestorsAndSelf().Reverse().Select(a=>a.Name.LocalName+"["+(a.ElementsBeforeSelf(a.Name).Count()+1)+"]"));
                    var value = Ui.Put(row, Ui.Entry(leaf.Value), 1, 0);
                    value.TextChanged += (s,e) => { leaf.Value = value.Text; modified = true; };
                    fields.Children.Add(row);
                }
                if (hits.Length>limit) fields.Children.Add(B("More  ·  "+(hits.Length-limit)+" remaining",()=>{limit+=100;draw();}));
                if (tree.Root.Name == "SetSettings")
                    fields.Children.Add(B("Add reskin", () =>
                    {
                        if (tree.Root.Element("Reskins") == null) tree.Root.Add(new XElement("Reskins"));
                        tree.Root.Element("Reskins").Add(new XElement("Reskin", new XElement("skin","Crown"), new XElement("name","crown")));
                        modified = true;
                        draw();
                    }));
            };
            Action showFields = () =>
            {
                if (scroll.Visibility == Visibility.Visible) return;
                tree = MapProject.Parse(text.Text);
                draw();
                scroll.Visibility = Visibility.Visible;
                text.Visibility = Visibility.Collapsed;
            };
            if (xml)
            {
                tools.Children.Add(B("Fields", showFields));
                tools.Children.Add(search);
                tools.Children.Add(B("Source", () => { sync(); scroll.Visibility = Visibility.Collapsed; text.Visibility = Visibility.Visible; }));
                if (Path.GetFileName(path) == "set_settings.xml" || Path.GetFileName(path) == "cosmetic_settings.xml")
                    try { showFields(); } catch (System.Xml.XmlException) { }
            }
            var bottom = Ui.Put(body, Ui.Row(), 0, 2);
            var window = Ui.Dialog(this, Path.GetFileName(path), body, 720, 570);
            bottom.Children.Add(B("Save", () =>
            {
                sync();
                if (xml) MapProject.Parse(text.Text);
                using (var buffer = new MemoryStream())
                {
                    using (var writer = new StreamWriter(buffer, encoding, 1024, true)) writer.Write(text.Text);
                    Storage.Save(guard, new Dictionary<string,byte[]> { {path, buffer.ToArray()} });
                }
                window.DialogResult = true;
            }, "", true));
            bottom.Children.Add(B("Cancel", () => window.Close()));
            window.ShowDialog();
        }

        async void ContentBuild(string root, string kind, string mode)
        {
            if (buildCancellation != null || forgeActive) { status.Text = "Wait for the current build."; return; }
            var stop = buildCancellation = new CancellationTokenSource();
            var token = stop.Token;
            try
            {
                bool test = mode == "test", recover = mode == "recover";
                if (test) CheckLaunch();
                RequireSavedContent(root);
                string output = test ? null : DirectoryPicker("Choose an empty destination outside the project");
                if (!test)
                {
                    if (output == null) return;
                    ContentTools.Empty(output);
                    Files.PrepareOutput(root, output);
                }
                if (kind == "Mod" && ModPackage.IsSourceProject(root) && MessageBox.Show(this,
                    "Building runs MSBuild tasks from this project. Build only if you trust its source.\n\n" + root,
                    "Build C# project", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                string worker = Bundle("WorldsmithExtension.Worker.exe");
                await DrainIdleTest(true, token);
                var timer = Stopwatch.StartNew();
                var logs = new StringBuilder();
                Action<string> log = message =>
                {
                    lock (logs)
                    {
                        if (logs.Length < 1000000) logs.AppendLine(message);
                        if (timer.ElapsedMilliseconds < 200) return;
                        timer.Restart();
                        Dispatcher.BeginInvoke(new Action(() => { if (buildCancellation == stop) status.Text = message; }));
                    }
                };
                status.Text = "Preparing " + kind;
                string content = null;
                try
                {
                    await Task.Run(() =>
                    {
                        if (recover)
                        {
                            WorkerProcess.Run(worker, "--recover " + WorkerProcess.Quote(root) + " " + WorkerProcess.Quote(output),
                                Path.GetDirectoryName(worker), log, "Recovery failed.", token);
                            return;
                        }
                        content = ContentTools.TestContent(worker, root, kind, log, GameRunning, token);
                        if (!test)
                        {
                            string hash = (string)Files.Xml(Path.Combine(Path.GetDirectoryName(content), "ready.xml")).Root.Attribute("contentHash");
                            PreparedMap.Export(content, Path.Combine(output, "content"), hash, token);
                        }
                    }, token);
                }
                finally
                {
                    lock (logs) buildLog = logs.ToString();
                }
                token.ThrowIfCancellationRequested();
                if (recover)
                {
                    status.Text = "Recovered copy · " + output;
                    Resume(output);
                    return;
                }
                if (!test) { status.Text = buildSummary = "Built " + kind + " · " + Path.Combine(output,"content"); return; }
                RequireSavedContent(root);
                CheckLaunch();
                string steam = (string)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamExe", null);
                var start = TestBuild.Launch(steam, content, kind);
                if (kind == "Mod")
                {
                    string game = PreparedMap.Game(AppDomain.CurrentDomain.BaseDirectory);
                    if (game == null) throw new IOException("Locate Jump King first.");
                    string target = ModInstallation.SelectTarget(Path.GetDirectoryName(game), content);
                    if (MessageBox.Show(this, "Install this mod for testing and launch Jump King?\n\n" + target +
                        "\n\nThis changes the installed files. Studio will keep a backup of replaced files.",
                        "Install test mod", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    var backup = Path.Combine(Storage.Home, "test-backups", Guid.NewGuid().ToString("N"));
                    await Task.Run(() =>
                    {
                        BuildReceipt.Validate(root, content, token);
                        long cost = Files.Sources(content).Sum(file =>
                        {
                            string old = BuildInputs.Inside(target, Files.Relative(content,file));
                            return 8192L + (File.Exists(old) ? new FileInfo(old).Length : 0L);
                        });
                        using (StudioBudget.Acquire(Storage.Home, cost, token))
                        {
                            if (GameRunning()) throw new IOException("Close Jump King before installing a test mod.");
                            ModInstallation.Install(content, target, backup, log);
                        }
                    });
                    status.Text = "Test mod installed · " + backup;
                }
                CheckLaunch();
                using (var launched = Process.Start(start))
                    if (launched == null) throw new IOException("Steam didn't start.");
                status.Text = "Starting " + Path.GetFileName(root);
            }
            catch (OperationCanceledException) { status.Text = "Build cancelled"; }
            catch (Exception ex) { status.Text = buildSummary = ex.GetBaseException().Message; if (IsVisible) Error(ex); }
            finally { buildCancellation = null; stop.Dispose(); }
        }
    }
}
