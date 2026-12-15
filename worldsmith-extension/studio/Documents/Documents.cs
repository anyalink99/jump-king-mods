using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        const string Images = "Artwork|*.wss;*.png;*.gif;*.bmp;*.jpg;*.jpeg;*.ase;*.aseprite";
        void New()
        {
            var v = Ui.Ask(this, "New drawing", "Width (px)", "64", "Height (px)", "64", "Background", "Transparent|White|Primary color");
            if (v == null)
                return;
            var d = new Drawing(Ui.Int(v[0], 1, 16384), Ui.Int(v[1], 1, 16384));
            if (v[2] != "Transparent")
                d.Layer.Cels[0] = Enumerable.Repeat(v[2] == "White" ? -1 : Paint.Color, d.Size).ToArray();
            Add(new Document(d, null) { Title = "Drawing " + (docs.Count + 1) });
        }

        void Browse()
        {
            var dlg = new OpenFileDialog
            {
                Filter = "All supported|*.wss;*.png;*.gif;*.bmp;*.jpg;*.jpeg;*.ase;*.aseprite;level_settings.xml;mapping_settings.xml;project.toml|" + Images + "|Map|level_settings.xml;mapping_settings.xml;project.toml",
                Multiselect = true
            };
            if (dlg.ShowDialog(this) == true)
                foreach (string path in dlg.FileNames)
                    Resume(path);
        }

        string DirectoryPicker(string caption)
        {
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = caption,
                ShowNewFolderButton = true
            }

            )
                return dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dlg.SelectedPath : null;
        }

        void Folder()
        {
            string path = DirectoryPicker("Open map or source project");
            if (path != null)
                Resume(path);
        }

        public void Open(string path, int screen, bool resume = false)
        {
            path = Path.GetFullPath(path);
            bool map = Directory.Exists(path) || new[]
            {
                "level_settings.xml",
                "mapping_settings.xml",
                "project.toml"
            }.Contains(Path.GetFileName(path).ToLowerInvariant());
            string root = (Directory.Exists(path) ? path : Path.GetDirectoryName(path)).TrimEnd(Path.DirectorySeparatorChar);
            var active = docs.FirstOrDefault(d => map ? d.Map && string.Equals(d.Project.Provider ? Path.GetDirectoryName(d.Project.Manifest) : d.Project.Root, root, StringComparison.OrdinalIgnoreCase) : string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase));
            if (active != null)
            {
                Switch(active);
                if (map)
                    Screen(screen);
                Remember();
                return;
            }

            var next = map ? MapProject.Open(path, screen, null, resume) : PackageArtwork.Open(path);
            if (!String.IsNullOrEmpty(next.Data.AseReport))
                MessageBox.Show(this, next.Data.AseReport, "ASE import", MessageBoxButton.OK, MessageBoxImage.Information);
            if (map && docs.Any(d => d.Map && string.Equals(d.Project.Root, next.Project.Root, StringComparison.OrdinalIgnoreCase)))
                throw new IOException("This source folder already has an open project. Close that tab before changing providers.");
            if (!map && next.Data.Layers.Any(l => l.Role == "Collision"))
            {
                foreach (var layer in next.Data.Layers)
                    layer.Role = "";
                next.Path = null;
                next.Saved = null;
            }

            Add(next);
            Remember();
        }

        bool CanClose(Document doc)
        {
            if (doc.Map && validating > 0)
            {
                status.Text = "Checking provider edits";
                return false;
            }

            if (!doc.Dirty)
                return true;
            var answer = MessageBox.Show(this, "Save changes to " + doc.Title + "?", "Close document", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.No)
                return true;
            if (answer != MessageBoxResult.Yes)
                return false;
            try
            {
                return Save(doc, false);
            }
            catch (Exception ex)
            {
                Error(ex);
                return false;
            }
        }

        void Cleanup(Document doc)
        {
            if (doc.Map)
            {
                foreach (var room in doc.Session.Loaded)
                    ClearRecovery(room);
                return;
            }

            ClearRecovery(doc);
        }

        void ClearRecovery(Document doc)
        {
            if (writingRecovery)
            {
                cleanupAfterWrite.Add(doc);
                return;
            }
            recovered.Remove(doc);
            try
            {
                File.Delete(doc.Recovery);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
                status.Text = "Couldn't retire the last recovery copy.";
            }
        }

        void CloseTab(Document doc)
        {
            if (!CanClose(doc))
                return;
            if (doc.Map)
                Remember(doc);
            Cleanup(doc);
            if (LiveLink.Matches(doc))
                LiveLink.CloseTest();
            if (pin != null && (pin == doc || doc.Map && pin.Session == doc.Session))
                pinned.Close();
            docs.Remove(doc);
            if (docs.Count == 0)
                Add(new Document(new Drawing(64, 64), null));
            else
                Switch(docs.Last());
        }

        readonly HashSet<Document> cleanupAfterWrite = new HashSet<Document>();
        bool writingRecovery, closeAfterWrite;
        string recoveryWarning;

        async Task RequestCheckpoint()
        {
            if (View.Busy || writingRecovery) return;
            writingRecovery = true;
            try
            {
                await SaveRecovery();
                if (recoveryWarning != null)
                {
                    recoveryWarning = null;
                    hint.ToolTip = null;
                    RefreshHint();
                }
            }
            catch (Exception error)
            {
                recoveryWarning = "Recovery pending · retrying";
                status.Text = error.GetBaseException().Message;
                hint.ToolTip = status.Text;
                RefreshHint();
            }
            finally
            {
                writingRecovery = false;
                foreach (var doc in cleanupAfterWrite) ClearRecovery(doc);
                cleanupAfterWrite.Clear();
                if (closeAfterWrite)
                {
                    closeAfterWrite = false;
                    Close();
                }
            }
        }

        async Task SaveRecovery()
        {
            var snapshots = new Dictionary<string, Drawing>();
            var revisions = new Dictionary<Document, Drawing>();
            var changes = new List<Action>();
            foreach (var doc in docs.SelectMany(d => d.Map ? d.Session.Loaded : new[] { d }).ToArray())
            {
                if (!doc.LocalDirty)
                {
                    if (recovered.ContainsKey(doc))
                        ClearRecovery(doc);
                    continue;
                }

                Drawing last;
                if (recovered.TryGetValue(doc, out last) && doc.Data == last)
                    continue;
                var copy = doc.Data.Snapshot();
                if (doc.Map)
                {
                    copy.Texts["@studio/map"] = doc.Project.Root;
                    copy.Texts["@studio/session"] = doc.Session.RecoveryId;
                    foreach (var patch in doc.Data.Files)
                        if (!doc.Saved.Files.ContainsKey(patch.Key) || doc.Saved.Files[patch.Key] != patch.Value)
                        {
                            changes.Add(() => copy.Texts["@studio/file/" + patch.Key] = Convert.ToBase64String(patch.Value));
                            string key;
                            if (doc.Project.Provider && doc.Project.ProviderInfo.Patches.TryGetValue(patch.Key, out key))
                                copy.Texts["@studio/provider/" + patch.Key] = key;
                        }

                    copy.Texts["@studio/room"] = doc.Project.Screen.ToString();
                    foreach (var pair in doc.Revisions)
                        copy.Texts["@studio/watch/" + pair.Key] = pair.Value;
                }

                snapshots.Add(doc.Recovery, copy);
                revisions.Add(doc, doc.Data);
            }
            if (snapshots.Count == 0) return;
            // one budget reservation and one rollback journal for the changed rooms
            await Task.Run(() =>
            {
                foreach (var change in changes) change();
                Storage.Checkpoints(snapshots);
            });
            foreach (var pair in revisions) recovered[pair.Key] = pair.Value;
        }

        internal void RestoreBatch(IEnumerable<Drawing> snapshots)
        {
            var ready = new Dictionary<Document, Drawing>();
            var patches = new List<Action>();
            foreach (var d in snapshots)
            {
                if (d.W != 480 || d.H != 360 || d.Count != 1 || d.Indexed || d.Texts["@studio/map"] != Doc.Project.Root)
                    throw new IOException("This checkpoint belongs to a different project.");
                int screen = Ui.Int(d.Texts["@studio/room"], 1, Doc.Project.Count);
                var room = Doc.Session.Room(screen);
                foreach (var k in room.Project.Xml.Keys)
                    if (!d.Texts.ContainsKey(k))
                        throw new IOException("Source set changed. " + k);
                foreach (var pair in room.Revisions)
                {
                    string value;
                    if (!d.Texts.TryGetValue("@studio/watch/" + pair.Key, out value) || pair.Value != value || Storage.Hash(pair.Key) != value)
                        throw new IOException("Source changed since recovery. " + pair.Key);
                }

                d.Files = room.Saved.Snapshot().Files;
                foreach (var pair in d.Texts.Where(p => p.Key.StartsWith("@studio/file/")))
                {
                    string path = Path.GetFullPath(pair.Key.Substring("@studio/file/".Length));
                    string key;
                    if (d.Texts.TryGetValue("@studio/provider/" + path, out key))
                    {
                        patches.Add(VerifyRecovery(room, d, path, key, ready));
                        continue;
                    }

                    if (!path.StartsWith(room.Project.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Review this provider patch separately. " + path);
                    if (Storage.Hash(path) != d.Texts["@studio/watch/" + path])
                        throw new IOException("Image changed. " + path);
                    room.Session.Stage(room, d, path, Convert.FromBase64String(pair.Value));
                }

                foreach (var key in d.Texts.Keys.Where(k => k.StartsWith("@studio/") || k.StartsWith("@provider/")).ToArray())
                    d.Texts.Remove(key);
                foreach (var pair in room.Saved.Texts.Where(p => p.Key.StartsWith("@provider/")))
                    d.Texts[pair.Key] = pair.Value;
                ready.Add(room, d);
            }

            foreach (var patch in patches)
                patch();
            using (Doc.Session.Gesture())
                foreach (var pair in ready)
                {
                    var old = pair.Key.Data;
                    pair.Key.Data = pair.Value;
                    pair.Key.Commit(old);
                }
        }

        void Recover()
        {
            string folder = Path.Combine(Storage.Home, "Recovery");
            Directory.CreateDirectory(folder);
            var list = Directory.GetFiles(folder, "*.wss").OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
            if (list.Length == 0)
            {
                status.Text = "No saved recovery copies.";
                return;
            }

            var selected = Pick("Recover as a separate drawing", list.Select(p => File.GetLastWriteTime(p).ToString("g") + "   " + Path.GetFileName(p)));
            if (selected == null)
                return;
            string file = list.First(p => selected.EndsWith(Path.GetFileName(p)));
            var d = Storage.Open(file);
            string root, number;
            if (d.Texts.TryGetValue("@studio/map", out root) && d.Texts.TryGetValue("@studio/room", out number))
            {
                var match = docs.FirstOrDefault(doc => doc.Map && !doc.Dirty && doc.Project.Root == root);
                if (match != null)
                {
                    var batch = new List<Drawing>
                    {
                        d
                    };
                    string id;
                    if (d.Texts.TryGetValue("@studio/session", out id))
                        foreach (string candidate in list.Where(x => x != file))
                        {
                            var other = Storage.Open(candidate);
                            string previous;
                            if (other.Texts.TryGetValue("@studio/session", out previous) && previous == id)
                                batch.Add(other);
                        }

                    if (MessageBox.Show(this, "Restore " + batch.Count + " room(s) as one unsaved edit?\n" + root, "Recovery", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                    {
                        Switch(match);
                        RestoreBatch(batch);
                        Screen(int.Parse(number));
                        Update();
                        return;
                    }
                }

                MessageBox.Show(this, "Open the unchanged original room before recovering to restore its XML and artwork together. Opening the artwork as a copy.\n" + root + "    /    " + number, "Recovery");
            }

            foreach (var l in d.Layers)
                if (l.Role == "Collision")
                    l.Role = "Reference";
            Add(new Document(d, null) { Title = "Recovered drawing", Saved = null });
        }

        bool Save(Document doc, bool copy)
        {
            Stop();
            // let an explicit save take the disk reservation before speculative Play work
            if (idleStop != null && buildCancellation == null) idleStop.Cancel();
            if (doc.Map && !copy)
            {
                if (validating > 0)
                {
                    status.Text = "Checking provider edits";
                    return false;
                }

                doc.Project.Save(doc);
                Cleanup(doc);
                Update();
                status.Text = "Saved " + doc.Title;
                return true;
            }

            var d = doc.Data;
            string path = doc.Path;
            bool flat = d.Layer.Styles[0].Plain && d.Layer.Tiles == null && !d.Indexed && d.Layer.Mask == null && d.Count == 1 && d.Layers.Count == 1 && d.Layer.Visible && d.Layer.Mode == "Normal" && d.Layer.Opacity == 255 && d.Layer.Role == "" && d.Palette.Count == 0 && d.Texts.Count == 0;
            bool paired = PackageArtwork.Paired(doc);
            bool png = paired || flat && string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase);
            if (copy || path == null || !png && !string.Equals(Path.GetExtension(path), ".wss", StringComparison.OrdinalIgnoreCase))
            {
                var dlg = new SaveFileDialog
                {
                    Filter = "Studio drawing|*.wss",
                    FileName = doc.Map ? "room-" + doc.Project.Screen : Path.GetFileNameWithoutExtension(doc.Title),
                    AddExtension = true
                };
                if (dlg.ShowDialog(this) != true)
                    return false;
                path = dlg.FileName;
                if (!string.Equals(Path.GetExtension(path), ".wss", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Use .wss for a Studio document.");
                if (PackageArtwork.LayerFile(path) || paired && doc.PackageFolder != null &&
                    path.StartsWith(doc.PackageFolder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Save the separate drawing outside the package. Save updates the project PNG and its layers together.");
                doc.Watch(path);
                png = false;
            }

            var drawing = d;
            if (doc.Map)
            {
                drawing = d.Snapshot();
                foreach (var l in drawing.Layers)
                    if (l.Role == "Collision")
                        l.Role = "Reference";
            }

            if (paired && !copy) PackageArtwork.Save(doc, flat);
            else Storage.Save(doc, new Dictionary<string, byte[]> { { path, png ? Storage.Png(d.W, d.H, d.Pixels) : Storage.Encode(drawing) } });
            if (!doc.Map && !(paired && copy))
            {
                doc.Path = path;
                doc.Title = Path.GetFileName(path);
                doc.Saved = d;
                Cleanup(doc);
            }

            Remember();
            Update();
            status.Text = "Saved " + path;
            return true;
        }

        void Export(string kind)
        {
            string ext = kind == "ase" ? "aseprite" : kind == "gif" ? "gif" : "png";
            var dlg = new SaveFileDialog
            {
                Filter = ext.ToUpperInvariant() + "|*." + ext,
                FileName = Doc.Map ? "room-" + Doc.Project.Screen : Path.GetFileNameWithoutExtension(Doc.Title),
                OverwritePrompt = false
            };
            if (dlg.ShowDialog(this) != true)
                return;
            string path = dlg.FileName;
            if (!string.Equals(Path.GetExtension(path), "." + ext, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Use the ." + ext + " extension.");
            var files = new Dictionary<string, byte[]>();
            if (kind == "sheet")
            {
                var profile = SheetSettings();
                if (profile == null)
                    return;
                byte[] json;
                files[path] = Animation.Sheet(D, profile.Columns, profile.Padding, out json, profile.Trim);
                files[Path.ChangeExtension(path, ".json")] = json;
            }
            else if (kind == "sequence")
            {
                for (int f = 0; f < D.Count; f++)
                    files[Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + "-" + (f + 1).ToString("D3") + ".png")] = Storage.Png(D.W, D.H, D.Art(f));
            }
            else if (kind == "ase")
            {
                Sprite();
                if (D.Layers.Any(l => l.Role != "" || l.Group != "" || l.Mask != null))
                    throw new InvalidOperationException("Remove masks, references and groups before ASE export.");
                files[path] = Ase.Write(D);
            }
            else
                files[path] = kind == "gif" ? Animation.Gif(D) : Storage.Png(D.W, D.H, D.Art(D.Frame));
            if (docs.Any(d => PackageArtwork.Paired(d) && files.Keys.Contains(d.Path, StringComparer.OrdinalIgnoreCase)))
                throw new IOException("Use Save on the project PNG tab to update its image and editable layers together.");
            foreach (string key in files.Keys)
                Doc.Watch(key);
            int existing = files.Keys.Count(File.Exists);
            if (existing > 0 && MessageBox.Show(this, "Replace " + existing + " existing export file(s)?", "Export", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;
            Storage.Save(Doc, files);
            status.Text = "Exported " + files.Count + " file(s) to " + Path.GetDirectoryName(path);
        }

        void Reference()
        {
            ArtOnly();
            var dlg = new OpenFileDialog
            {
                Filter = Images
            };
            if (dlg.ShowDialog(this) != true)
                return;
            var image = Storage.Open(dlg.FileName);
            PastePixels(image.Art(image.Frame), image.W, image.H, true);
        }

        void PaletteImport()
        {
            TrueColor();
            var dlg = new OpenFileDialog
            {
                Filter = Images
            };
            if (dlg.ShowDialog(this) != true)
                return;
            var image = Storage.Open(dlg.FileName);
            Change(d => d.Palette = image.Art(image.Frame).Where(c => c >> 24 != 0).Distinct().Take(256).ToList());
        }

        void Split()
        {
            var v = Ui.Ask(this, "Import sprite sheet", "Columns", "4", "Rows", "1");
            if (v == null)
                return;
            var split = Animation.Split(D, Ui.Int(v[0], 1, D.W), Ui.Int(v[1], 1, D.H));
            Add(new Document(split, null) { Title = "Animation", Saved = null });
        }

        void Slice()
        {
            Sprite();
            var r = Raster.Bounds(D, Doc.Selection);
            var v = Ui.Ask(this, "Slice", "Name", "slice", "Pivot X", (r.Width / 2).ToString(), "Pivot Y", (r.Height - 1).ToString());
            if (v == null)
                return;
            Change(d => d.Texts["slice/" + v[0]] = string.Join(",", r.X, r.Y, r.Width, r.Height, Ui.Int(v[1], -16384, 16384), Ui.Int(v[2], -16384, 16384)));
        }

        void Help(string chapter)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "docs", chapter + ".md");
            if (!File.Exists(path))
                throw new FileNotFoundException("Open worldsmith-extension/docs/" + chapter + ".md in the repository.");
            TextDialog("Worldsmith Studio", File.ReadAllText(path), null);
        }
    }
}
