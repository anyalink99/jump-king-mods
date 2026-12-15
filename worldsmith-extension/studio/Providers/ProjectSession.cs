using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WorldsmithExtension.Studio
{
    internal sealed class ProjectSession
    {
        internal readonly Dictionary<string,Tuple<XElement,XElement>> ObjectDrafts=new Dictionary<string,Tuple<XElement,XElement>>();
        internal readonly StudioInventory Inventory=new StudioInventory();
        internal string PreviewLocale = "english";
        sealed class RecordEntry
        {
            public Document Owner;
            public Drawing Before, After;
            public RoomDelta Pixels;
            public long Bytes;
        }

        sealed class Batch : IDisposable
        {
            public ProjectSession Session;
            public void Dispose()
            {
                if (--Session.depth == 0)
                    Session.Flush();
            }
        }

        readonly Dictionary<int, Document> rooms = new Dictionary<int, Document>();
        readonly List<int> recent = new List<int>();
        readonly Dictionary<string, string> shared = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Document> writers = new Dictionary<string, Document>(StringComparer.OrdinalIgnoreCase);
        public readonly string RecoveryId = Guid.NewGuid().ToString("N");
        readonly List<List<RecordEntry>> past = new List<List<RecordEntry>>(), next = new List<List<RecordEntry>>();
        List<RecordEntry> pending = new List<RecordEntry>();
        int depth;
        public long Revision;
        public int Focus, LastEdit, PlayerRoom, PlayerX = 231, PlayerY = 310;
        public MapProject Map;
        public readonly HashSet<int> Favorites = new HashSet<int>();
        internal readonly SwitchMap Switches = new SwitchMap();
        public readonly LayerDisplay Display = new LayerDisplay();
        public readonly List<int> Trail = new List<int>();
        public int At;
        public double Clock;
        public string LayoutMode = "Single", Overlay = "Off";
        public int Compare;
        public IEnumerable<Document> Loaded
        {
            get
            {
                return rooms.Values;
            }
        }

        public bool Dirty
        {
            get
            {
                return rooms.Values.Any(d => d.LocalDirty);
            }
        }

        public IEnumerable<Document> Changed
        {
            get
            {
                return rooms.Values.Where(d => d.LocalDirty);
            }
        }

        public ProjectSession(Document first)
        {
            Map = first.Project;
            originalTitle = Map.Title;
            At = -1;
            Visit(Map.Screen);
            Attach(first);
        }

        readonly string originalTitle;
        string titleSource;
        internal void RefreshTitle(Document doc)
        {
            string source;
            if (!doc.Data.Texts.TryGetValue("level_settings.xml", out source) || source == titleSource) return;
            titleSource = source;
            string title = (string)MapProject.Parse(source).Root.Elements("About").Elements("title").FirstOrDefault();
            if (String.IsNullOrWhiteSpace(title)) title = originalTitle;
            Map.Title = title;
            foreach (var room in rooms.Values)
                room.Title = room.Project.Title = title;
        }

        public void Visit(int room)
        {
            Focus = room;
            if (At >= 0 && Trail[At] == room)
                return;
            Trail.RemoveRange(++At, Trail.Count - At);
            Trail.Add(room);
        }

        void Attach(Document doc)
        {
            doc.Session = this;
            doc.Title = doc.Project.Title = Map.Title;
            int id = doc.Project.Screen;
            rooms.Add(id, doc);
            recent.Add(id);
            if (shared.Keys.Any(doc.Data.Texts.ContainsKey))
            {
                doc.Data = doc.Data.Snapshot();
                foreach (var p in shared)
                    if (doc.Data.Texts.ContainsKey(p.Key))
                        doc.Data.Texts[p.Key] = p.Value;
            }
        }

        public Document Room(int id)
        {
            if (id < 1 || id > Map.Count)
                return null;
            Document doc;
            if (!rooms.TryGetValue(id, out doc))
            {
                doc = MapProject.Open(Map.Manifest ?? Map.Root, id, this);
                Attach(doc);
                Trim();
            }
            else
            {
                recent.Remove(id);
                recent.Add(id);
            }

            return doc;
        }

        readonly SemaphoreSlim readers = new SemaphoreSlim(2);
        int diskVersion;
        public async Task<Document> ReadRoom(int id, Func<bool> current)
        {
            if (id < 1 || id > Map.Count)
                return null;
            while (current())
            {
                if (rooms.ContainsKey(id))
                    return Room(id);
                await readers.WaitAsync();
                try
                {
                    if (!current())
                        return null;
                    if (rooms.ContainsKey(id))
                        return Room(id);
                    int version = diskVersion;
                    var decoded = await Task.Run(() => MapProject.Open(Map.Manifest ?? Map.Root, id, this));
                    // the UI may have saved, edited shared XML or loaded the same neighbor
                    if (!current())
                        return null;
                    if (version != diskVersion)
                        continue;
                    if (!rooms.ContainsKey(id))
                    {
                        Attach(decoded);
                        Trim();
                    }

                    return Room(id);
                }
                finally
                {
                    readers.Release();
                }
            }

            return null;
        }

        void Trim()
        {
            // decoded room images, excluding revisions still owned by undo
            long budget = 96 * 1024 * 1024;
            foreach (int i in recent.AsEnumerable().Reverse().ToArray())
            {
                var d = rooms[i];
                budget -= (long)d.Data.Size * (4 * d.Data.Layers.Count + (d.Selection == null ? 0 : 1));
                if (budget >= 0 || i == recent.Last() || i == Map.Screen || i == Focus || i == Compare || d.LocalDirty || d.Selection != null || past.Concat(next).SelectMany(a => a).Concat(pending).Any(e => e.Owner == d))
                    continue;
                rooms.Remove(i);
                recent.Remove(i);
            }
        }

        public bool OwnChanges(Document doc)
        {
            if (doc.Data.Same(doc.Saved))
                return false;
            if (writers.Count == 0)
                return true;
            var own = doc.Data.Snapshot();
            foreach (var pair in writers)
                if (pair.Value != doc && doc.Saved.Texts.ContainsKey(pair.Key))
                    own.Texts[pair.Key] = doc.Saved.Texts[pair.Key];
            return !own.Same(doc.Saved);
        }

        public IDisposable Gesture()
        {
            ++depth;
            return new Batch
            {
                Session = this
            };
        }

        public void Stage(Document owner, Drawing draft, string path, byte[] bytes)
        {
            path = Path.GetFullPath(path);
            if (!path.StartsWith(Map.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Outside the project. " + path);
            Map.FileAt(path.Substring(Map.Root.Length + 1));
            owner.Watch(path);
            if (!owner.Saved.Files.ContainsKey(path) && File.Exists(path))
            {
                if (Storage.Hash(path) != owner.Revisions[path])
                    throw new IOException("Image changed on disk. " + path);
                var original = File.ReadAllBytes(path);
                owner.Saved.Files[path] = owner.Data.Files[path] = original;
            }

            draft.Files[path] = bytes;
        }

        void Sync(Document owner, Drawing from, Drawing to)
        {
            foreach (var p in to.Texts)
            {
                string prior;
                if (!owner.Project.Xml.ContainsKey(p.Key) || from.Texts.TryGetValue(p.Key, out prior) && prior == p.Value)
                    continue;
                if (owner.Saved.Texts.ContainsKey(p.Key) && owner.Saved.Texts[p.Key] == p.Value)
                {
                    shared.Remove(p.Key);
                    writers.Remove(p.Key);
                }
                else
                {
                    shared[p.Key] = p.Value;
                    writers[p.Key] = owner;
                }

                foreach (var doc in rooms.Values)
                {
                    if (doc == owner || !doc.Data.Texts.ContainsKey(p.Key) || doc.Data.Texts[p.Key] == p.Value)
                        continue;
                    doc.Data = doc.Data.Snapshot();
                    doc.Data.Texts[p.Key] = p.Value;
                }
            }
        }

        public void Record(Document doc, Drawing before)
        {
            Sync(doc, before, doc.Data);
            Drawing after = doc.Data;
            RoomDelta delta = null;
            long cost;
            if (before.Count == 1 && after.Count == 1 && before.W == after.W && before.H == after.H && before.Layers.Select(l => l.Role).SequenceEqual(after.Layers.Select(l => l.Role)))
            {
                delta = new RoomDelta(before, after);
                cost = delta.Bytes;
                before = RoomDelta.Metadata(before);
                after = RoomDelta.Metadata(after);
            }
            else
                cost = before.Layers.Concat(after.Layers).SelectMany(l => l.Cels).Distinct().Sum(a => a.LongLength * 4);
            cost += doc.Data.Files.Where(p => !before.Files.ContainsKey(p.Key) || p.Value != before.Files[p.Key]).Sum(p => p.Value.LongLength);
            cost += doc.Data.Texts.Where(p => !before.Texts.ContainsKey(p.Key) || p.Value != before.Texts[p.Key]).Sum(p => 2L * p.Value.Length);
            pending.Add(new RecordEntry { Owner = doc, Before = before, After = after, Pixels = delta, Bytes = cost });
            if (depth == 0)
                Flush();
        }

        void Flush()
        {
            if (pending.Count == 0)
                return;
            ++Revision;
            next.Clear();
            past.Add(pending);
            pending = new List<RecordEntry>();
            while (past.Count > 1 && (past.Count > 160 || past.Sum(g => g.Sum(e => e.Bytes)) > 160L * 1024 * 1024))
                past.RemoveAt(0);
        }

        public void Undo(bool redo)
        {
            LastEdit = 0;
            var src = redo ? next : past;
            var dst = redo ? past : next;
            if (src.Count == 0)
                return;
            var group = src.Last();
            // shared XML can change between save and undo. a conflict has to leave the whole gesture intact
            var state = rooms.Values.ToDictionary(d => d, d => d.Data);
            var priorWriters = writers.ToArray();
            var priorShared = shared.ToArray();
            try
            {
                foreach (var entry in redo ? group.AsEnumerable() : group.AsEnumerable().Reverse())
                {
                    Document d = entry.Owner;
                    Drawing from = redo ? entry.Before : entry.After, to = redo ? entry.After : entry.Before;
                    var restored = to.Snapshot();
                    if (entry.Pixels != null)
                        entry.Pixels.Replay(d.Data, restored, redo);
                    // leave unrelated shared text and the user's active painting target alone
                    foreach (var p in d.Data.Texts)
                    {
                        if (!from.Texts.ContainsKey(p.Key) || to.Texts.ContainsKey(p.Key) && to.Texts[p.Key] == from.Texts[p.Key])
                            restored.Texts[p.Key] = p.Value;
                        else if (d.Project.Xml.ContainsKey(p.Key) && to.Texts.ContainsKey(p.Key) && p.Value != from.Texts[p.Key])
                            restored.Texts[p.Key] = MapProject.MergeText(from.Texts[p.Key], to.Texts[p.Key], p.Value, p.Key);
                    }

                    foreach (var p in d.Data.Files)
                        if (!from.Files.ContainsKey(p.Key) || to.Files.ContainsKey(p.Key) && to.Files[p.Key] == from.Files[p.Key])
                            restored.Files[p.Key] = p.Value;
                    var before = from.Layers.FirstOrDefault(l => l.Role == "Collision");
                    var after = restored.Layers.FirstOrDefault(l => l.Role == "Collision");
                    var existing = d.Data.Layers.FirstOrDefault(l => l.Role == "Collision");
                    if (entry.Pixels == null && before != null && after != null && existing != null && existing.Cels[0] != before.Cels[0])
                    {
                        var cells = (int[])existing.Cels[0].Clone();
                        for (int i = 0; i < cells.Length; ++i)
                            if (before.Cels[0][i] != after.Cels[0][i])
                                cells[i] = after.Cels[0][i];
                        after.Cels[0] = cells;
                    }

                    int layer = restored.Layers.FindIndex(l => l.Name == d.Data.Layer.Name && l.Role == d.Data.Layer.Role);
                    if (layer >= 0)
                        restored.Current = layer;
                    restored.Grid = d.Data.Grid;
                    var old = d.Data;
                    d.Data = restored;
                    Sync(d, old, restored);
                    LastEdit = d.Project.Screen;
                }
            }
            catch
            {
                foreach (var pair in state)
                    pair.Key.Data = pair.Value;
                writers.Clear();
                shared.Clear();
                foreach (var pair in priorWriters)
                    writers[pair.Key] = pair.Value;
                foreach (var pair in priorShared)
                    shared[pair.Key] = pair.Value;
                LastEdit = 0;
                throw;
            }

            if (group.Any(e => e.Owner.Project.Screen == Focus))
                LastEdit = Focus;
            src.RemoveAt(src.Count - 1);
            dst.Add(group);
            ++Revision;
        }

        public Dictionary<string, byte[]> Collect(out Document guard)
        {
            guard = new Document(new Drawing(1, 1), null);
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            var terrain = new List<Document>();
            var changed = Changed.ToArray();
            foreach (var d in changed)
            {
                foreach (var pair in d.Revisions)
                {
                    if (pair.Key == d.Project.CollisionPath && guard.Revisions.ContainsKey(pair.Key))
                        continue;
                    string known;
                    if (guard.Revisions.TryGetValue(pair.Key, out known) && pair.Value != known && (pair.Key == d.Project.CollisionPath || d.Data.Files.ContainsKey(pair.Key)))
                        throw new IOException("Two source versions. " + pair.Key);
                    guard.Revisions[pair.Key] = pair.Value;
                }
            }

            foreach (var d in changed)
            {
                foreach (var xml in d.Project.Xml)
                    if (d.Saved.Texts[xml.Key] != d.Data.Texts[xml.Key] && !files.ContainsKey(xml.Value))
                        guard.Revisions[xml.Value] = d.Revisions[xml.Value];
                d.Project.Collect(d, files, terrain, guard);
                foreach (var p in d.Data.Files)
                    if (!d.Saved.Files.ContainsKey(p.Key) || p.Value != d.Saved.Files[p.Key])
                        files[p.Key] = p.Value;
            }

            MapProject.WriteTerrain(terrain, files, guard);
            return files;
        }

        public void Save()
        {
            Document guard;
            var files = Collect(out guard);
            bool diskMoved = files.ContainsKey(Map.CollisionPath) && rooms.Values.Any(d => d.Revisions.ContainsKey(Map.CollisionPath) && d.Revisions[Map.CollisionPath] != guard.Revisions[Map.CollisionPath]);
            var native = new Dictionary<Document, List<NativeObject>>();
            if (files.Keys.Any(path => path.StartsWith(Path.Combine(Map.Root, "props") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || path.StartsWith(Path.Combine(Map.Root, "screens", "scrolling") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                foreach (var d in rooms.Values)
                    native[d] = NativeObjects.ScanDraft(Map.Root, d.Project.Screen, d.Data.Texts, path => files.ContainsKey(path));
            Storage.Save(guard, files);
            ++diskVersion;
            foreach (var pair in native)
                pair.Key.Project.Objects = pair.Value;
            foreach (var d in rooms.Values)
            {
                foreach (string key in files.Keys)
                    if (d.Revisions.ContainsKey(key))
                        d.Revisions[key] = guard.Revisions[key];
                if (diskMoved && d.Data.Layers.Any(l => l.Role == "Collision"))
                {
                    d.Data = d.Data.Snapshot();
                    d.Data.Layers.Single(l => l.Role == "Collision").Cels[0] = d.Project.ReadTerrain();
                }

                foreach (var k in d.Project.Xml)
                    if (files.ContainsKey(k.Value) && d.Data.Texts[k.Key] != Encoding.UTF8.GetString(files[k.Value]))
                    {
                        d.Data = d.Data.Snapshot();
                        d.Data.Texts[k.Key] = Encoding.UTF8.GetString(files[k.Value]);
                    }

                LiveLink.BeforeSave(d);
                d.Saved = d.Data;
            }

            shared.Clear();
            writers.Clear();
        }
    }
}
