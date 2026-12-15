using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace WorldsmithExtension.Studio
{
    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                bool export = args.Length > 0 && args[0] == "--export";
                bool activate = args.Length == 1 && args[0] == "--activate-studio";
                bool skip = args.Contains("--ignore-updates");
                if (!export && !activate && !skip && StudioLaunch.Redirect(args)) return 0;
                if (!export) args = args.Where(arg => arg != "--ignore-updates" && arg != "--activate-studio").ToArray();
                Storage.Recover();
                if (export)
                {
                    if (args.Length < 3)
                        return 2;
                    string output = Path.GetFullPath(args[1]);
                    for (int i = 2; i < args.Length; i++)
                    {
                        var d = Storage.Open(args[i]);
                        byte[] meta;
                        string path = Path.Combine(output, Path.GetFileNameWithoutExtension(args[i]));
                        var sheet = Animation.Sheet(d, (int)Math.Ceiling(Math.Sqrt(d.Count)), 0, out meta);
                        var doc = new Document(d, null);
                        var files = new Dictionary<string, byte[]>
                        {
                            { path + ".png", sheet },
                            { path + ".json", meta }
                        };
                        foreach (var p in files.Keys)
                            doc.Revisions[p] = "-";
                        Storage.Save(doc, files);
                    }

                    return 0;
                }

                var app = new Application();
                StudioStyles.Install(app.Resources);
                var shell = new Shell();
                app.MainWindow = shell;
                shell.Loaded += (s, e) =>
                {
                    foreach (string path in args)
                        try
                        {
                            shell.Resume(path);
                        }
                        catch (Exception ex)
                        {
                            MessageBox.Show(shell, ex.Message, "Open");
                        }
                };
                shell.ContentRendered += delegate
                {
                    if (activate)
                    {
                        activate = false;
                        try { Updates.Activate(AppDomain.CurrentDomain.BaseDirectory); }
                        catch (Exception error)
                        {
                            MessageBox.Show(shell, "Could not select the new installation. The previous version is still selected.\n" +
                                error.GetBaseException().Message, "Worldsmith Studio");
                        }
                    }
                    if (!skip) shell.CheckAtStartup();
                };
                app.Run(shell);
                if (shell.RestartPackage != null)
                    StudioLaunch.Start(shell.RestartPackage, "--activate-studio");
                return 0;
            }
            catch (Exception ex)
            {
                if (args.Length == 0 || args[0] != "--export")
                    MessageBox.Show(ex.GetBaseException().Message, "Worldsmith Studio");
                else
                    Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }
    }
}
