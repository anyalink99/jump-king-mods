using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Web.Script.Serialization;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        static readonly JavaScriptSerializer json = new JavaScriptSerializer
        {
            MaxJsonLength = 32000000
        };
        const string ProjectBridge = "scripts/studio_provider.py";

        static string Repository(string manifest)
        {
            var folder = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (folder != null && !File.Exists(Path.Combine(folder.FullName, ProjectBridge)))
                folder = folder.Parent;
            if (folder == null)
                throw new InvalidOperationException("This project needs its source generator. Open the EDITABLE_SOURCE folder to work on a standalone copy.");
            string repo = folder.FullName;
            if (!Path.GetFullPath(manifest).StartsWith(repo + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Only local checkout projects may execute providers.");
            return repo;
        }

        static string ProviderArguments(string action, string manifest)
        {
            return "-X utf8 " + ProjectBridge + " " + action + " " + WorkerProcess.Quote(Path.GetFullPath(manifest));
        }

        internal static string ProviderRequest(string manifest, string kind, object data)
        {
            string repo = Repository(manifest);
            var info = new ProcessStartInfo(Path.Combine(repo, ".venv", "Scripts", "python.exe"), ProviderArguments("request", manifest) + " " + WorkerProcess.Quote(kind))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = repo,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (var child = Process.Start(info))
            {
                var result = child.StandardOutput.ReadToEndAsync();
                var errors = child.StandardError.ReadToEndAsync();
                var bytes = Encoding.UTF8.GetBytes(new JavaScriptSerializer { MaxJsonLength = 32000000 }.Serialize(data));
                child.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
                child.StandardInput.Close();
                child.WaitForExit();
                if (child.ExitCode != 0)
                    throw new InvalidDataException(errors.Result);
                return result.Result;
            }
        }

        // a checkpoint isn't permission to write an arbitrary file. let the current provider
        // choose the path and reproduce the patch before staging anything
        Action VerifyRecovery(Document room, Drawing draft, string path, string key, Dictionary<Document, Drawing> ready)
        {
            var map = room.Project;
            if (!map.Provider || !key.StartsWith("@provider/") || (!map.ProviderInfo.panels.Contains(key.Substring(10)) && !(map.ProviderInfo.extensions ?? new LocalModule[0]).Any(m => m.id == key.Substring(10) && m.Active)))
                throw new IOException("Unknown provider resource. " + key);
            string kind = key.Substring(10);
            string expected = draft.Texts["@studio/watch/" + path];
            var source = json.Deserialize<Dictionary<string, object>>(ProviderRequest(map.Manifest, kind, RequestData(map, kind, new { })));
            if (!string.Equals(path, (string)source["file"], StringComparison.OrdinalIgnoreCase) || expected != Storage.Hash(path))
                throw new IOException("Provider source changed. " + path);
            string text = draft.Texts[key];
            var input = new
            {
                revision = source["revision"],
                prepare = json.DeserializeObject(text)
            };
            var verified = json.Deserialize<Dictionary<string, object>>(ProviderRequest(map.Manifest, kind, RequestData(map, kind, input)));
            if (!string.Equals(path, (string)verified["file"], StringComparison.OrdinalIgnoreCase) || (string)verified["bytes"] != draft.Texts["@studio/file/" + path])
                throw new IOException("The current provider produced a different result. " + path);
            var original = File.ReadAllBytes(path);
            if (Storage.Hash(path) != expected)
                throw new IOException("Provider source changed during validation. " + path);
            return () =>
            {
                var owner = room.Session.Room(room.Session.Map.Screen);
                owner.Watch(path);
                owner.Data.Files[path] = owner.Saved.Files[path] = original;
                owner.Data.Texts[key] = owner.Saved.Texts[key] = json.Serialize(source["value"]);
                map.ProviderInfo.Patches[path] = key;
                Drawing pending;
                if (!ready.TryGetValue(owner, out pending))
                    ready[owner] = pending = owner.Data.Snapshot();
                pending.Files[path] = Convert.FromBase64String((string)verified["bytes"]);
                pending.Texts[key] = text;
            };
        }

        int moduleRequest;
        void Fetch(string kind, object input, Action<string> done)
        {
            RequireMap();
            if (!Doc.Project.Provider)
                throw new InvalidOperationException("Open a project.toml for provider tools.");
            var current = Doc;
            int request = ++moduleRequest;
            status.Text = "Loading " + kind + "…";
            FetchAsync(current, request, kind, RequestData(current.Project, kind, input), done);
        }

        async void FetchAsync(Document current, int request, string kind, object input, Action<string> done)
        {
            try
            {
                string response = await Task.Run(() => ProviderRequest(current.Project.Manifest, kind, input));
                if (request != moduleRequest || Doc != current || !docs.Contains(current))
                    return;
                status.Text = View.Info();
                done(response);
            }
            catch (Exception error)
            {
                if (request == moduleRequest && Doc == current)
                    Error(error);
            }
        }

        int validating;
        async void PrepareChange(string kind, object patch, Action<string> done)
        {
            var owner = Doc;
            try
            {
                validating++;
                patch = RequestData(owner.Project, kind, patch);
                status.Text = "Validating " + kind + "…";
                string result = await Task.Run(() => ProviderRequest(owner.Project.Manifest, kind, patch));
                if (docs.Any(d => d.Session == owner.Session))
                    done(result);
            }
            catch (Exception error)
            {
                Error(error);
            }
            finally
            {
                validating--;
            }
        }

        void ProviderTool(string kind, string section = null)
        {
            Fetch(kind, new { }, response => ShowProvider(kind, section, response));
        }

        void ShowProvider(string kind, string section, string response)
        {
            var map = Doc.Project;
            var info = json.Deserialize<Dictionary<string, object>>(response);
            var revision = (string)info["revision"];
            var project = Doc.Session.Room(Doc.Session.Map.Screen);
            string sourceKey = "@provider/" + kind, file = Path.GetFullPath((string)info["file"]);
            if (!file.StartsWith(Path.GetDirectoryName(map.Manifest) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Patch outside the project.");
            string current;
            if (project.Data.Texts.TryGetValue(sourceKey, out current))
                info["value"] = json.DeserializeObject(current);
            if (!project.Data.Files.ContainsKey(file))
            {
                project.Watch(file);
                byte[] original = File.ReadAllBytes(file);
                string body = json.Serialize(info["value"]);
                project.Saved.Files[file] = project.Data.Files[file] = original;
                project.Saved.Texts[sourceKey] = project.Data.Texts[sourceKey] = body;
            }

            map.ProviderInfo.Patches[file] = sourceKey;
            var initial = project.Data.Texts[sourceKey];
            Action<object> save = value =>
            {
                if (project.Revisions[file] != Storage.Hash(file))
                    throw new IOException("Source changed on disk. Reopen the project.");
                if (initial == json.Serialize(value))
                    return;
                PrepareChange(kind, new { revision, prepare = value }, prepared =>
                {
                    if (!project.Data.Texts.ContainsKey(sourceKey) || project.Data.Texts[sourceKey] != initial || project.Revisions[file] != Storage.Hash(file))
                        throw new IOException("Project changed while validating this edit.");
                    var result = json.Deserialize<Dictionary<string, object>>(prepared);
                    if (!string.Equals(file, (string)result["file"], StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Unexpected provider destination.");
                    var bytes = Convert.FromBase64String((string)result["bytes"]);
                    project.Edit(d =>
                    {
                        d.Files[file] = bytes;
                        d.Texts[sourceKey] = json.Serialize(result.ContainsKey("value") ? result["value"] : value);
                    });
                    Update();
                    status.Text = "Draft updated. Save and choose Regenerate map.";
                });
            };
            if (kind == "metadata" && section == null)
            {
                MetadataPanel(info["value"], save);
                return;
            }

            if (kind != "geometry")
            {
                var values = json.Deserialize<Dictionary<string, object>>(json.Serialize(info["value"]));
                SourcePane("Project   /   " + (section ?? kind), PrettyJson(json.Serialize(section == null ? info["value"] : values[section])), text =>
                {
                    object value = json.DeserializeObject(text);
                    if (section != null)
                    {
                        values[section] = value;
                        value = values;
                    }

                    save(value);
                });
                return;
            }

            var all = json.Deserialize<List<Dictionary<string, object>>>(json.Serialize(info["value"]));
            var grid = Ui.Grid("* 260", "* 40");
            var canvas = new Canvas
            {
                Width = 480,
                Height = 360,
                Background = Ui.Brush(Ui.Dark),
                ClipToBounds = true
            };
            var view = new Viewbox
            {
                Child = canvas,
                Margin = new Thickness(0, 0, 12, 0)
            };
            RenderOptions.SetBitmapScalingMode(view, BitmapScalingMode.NearestNeighbor);
            Ui.Put(grid, view, 0, 0);
            var rows = new StackPanel();
            Ui.Put(grid, Ui.Scroll(rows), 1, 0);
            var bar = Ui.Row();
            Ui.Put(grid, bar, 0, 1, 2);
            var dialog = this;
            var history = new Stack<string>();
            Action push = () =>
            {
                history.Push(json.Serialize(all.Where(row => Convert.ToInt32(row["screen"]) == map.Screen - 1).ToList()));
            };
            var baseImage = Storage.Bitmap(480, 360, D.Art(0));
            Action refresh = null;
            Action<Dictionary<string, object>> edit = row =>
            {
                string[] fields =
                {
                    "id",
                    "x",
                    "y",
                    "width",
                    "height",
                    "kind",
                    "role",
                    "slope_type",
                    "landable"
                };
                string[] values = Ui.Ask(dialog, "Platform · 8 px cells", fields.SelectMany(k => new[] { k, Convert.ToString(row[k]) }).ToArray());
                if (values == null)
                    return;
                var copy = new Dictionary<string, object>(row);
                for (int i = 0; i < fields.Length; i++)
                {
                    string key = fields[i];
                    if (i >= 1 && i <= 4)
                        copy[key] = int.Parse(values[i]);
                    else if (key == "landable")
                        copy[key] = bool.Parse(values[i]);
                    else
                        copy[key] = key == "slope_type" && values[i] == "" ? null : values[i];
                }

                push();
                int index = all.IndexOf(row);
                if (index >= 0)
                    all[index] = copy;
                else
                    all.Add(copy);
                refresh();
            };
            refresh = () =>
            {
                canvas.Children.Clear();
                rows.Children.Clear();
                canvas.Children.Add(new Image { Source = baseImage, Width = 480, Height = 360, Opacity = .65 });
                foreach (var item in all.Where(p => Convert.ToInt32(p["screen"]) == map.Screen - 1).ToList())
                {
                    var rect = new Border
                    {
                        BorderBrush = Ui.Brush(Ui.Accent),
                        Background = Ui.Brush("#5525C8B2"),
                        BorderThickness = new Thickness(.7),
                        Width = 8 * Convert.ToInt32(item["width"]),
                        Height = 8 * Convert.ToInt32(item["height"]),
                        ToolTip = item["id"]
                    };
                    Canvas.SetLeft(rect, 8 * Convert.ToInt32(item["x"]));
                    Canvas.SetTop(rect, 8 * Convert.ToInt32(item["y"]));
                    canvas.Children.Add(rect);
                    Point anchor = new Point();
                    rect.MouseLeftButtonDown += (s, e) =>
                    {
                        anchor = e.GetPosition(canvas);
                        rect.CaptureMouse();
                        e.Handled = true;
                    };
                    rect.MouseMove += (s, e) =>
                    {
                        if (!rect.IsMouseCaptured)
                            return;
                        var delta = e.GetPosition(canvas) - anchor;
                        Canvas.SetLeft(rect, 8 * (Convert.ToInt32(item["x"]) + Math.Round(delta.X / 8)));
                        Canvas.SetTop(rect, 8 * (Convert.ToInt32(item["y"]) + Math.Round(delta.Y / 8)));
                    };
                    rect.MouseLeftButtonUp += (s, e) =>
                    {
                        if (!rect.IsMouseCaptured)
                            return;
                        rect.ReleaseMouseCapture();
                        int x = (int)Canvas.GetLeft(rect) / 8, y = (int)Canvas.GetTop(rect) / 8;
                        if (x == (int)item["x"] && y == (int)item["y"])
                        {
                            Try(() => edit(item));
                            return;
                        }

                        push();
                        item["x"] = x;
                        item["y"] = y;
                        refresh();
                    };
                    var line = Ui.Grid("* 32", "32");
                    rows.Children.Add(line);
                    var button = B("", () => edit(item), Convert.ToString(item["kind"]));
                    button.Content = Ui.Label(Convert.ToString(item["id"]));
                    button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    Ui.Put(line, button, 0, 0);
                    Ui.Put(line, B("×", () =>
                    {
                        push();
                        all.Remove(item);
                        refresh();
                    }, "Remove platform"), 1, 0);
                }
            };
            bar.Children.Add(B("+ Platform", () => edit(new Dictionary<string, object> { { "screen", map.Screen - 1 }, { "x", 10 }, { "y", 20 }, { "width", 6 }, { "height", 1 }, { "id", "platform" + all.Count }, { "kind", "solid" }, { "role", "route" }, { "slope_type", null }, { "landable", true } })));
            bar.Children.Add(B("Undo", () =>
            {
                if (history.Count == 0)
                    return;
                all.RemoveAll(row => Convert.ToInt32(row["screen"]) == map.Screen - 1);
                all.AddRange(json.Deserialize<List<Dictionary<string, object>>>(history.Pop()));
                refresh();
            }));
            bar.Children.Add(B("Apply", () =>
            {
                save(all);
                CloseDock();
            }, "Validate and update the draft", true));
            bar.Children.Add(B("Cancel", CloseDock));
            refresh();
            Dock("Source platforms   /   " + map.Screen, grid, 450);
        }
    }
}
