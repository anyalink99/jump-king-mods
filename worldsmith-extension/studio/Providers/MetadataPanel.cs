using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        void MetadataPanel(object values, Action<object> save)
        {
            var owner = Doc;
            var data = json.Deserialize<Row>(json.Serialize(values));
            var grid = Ui.Grid("148 * 230", "* 34");
            var list = new StackPanel();
            var fields = new StackPanel();
            var media = new StackPanel();
            Ui.Put(grid, Ui.Scroll(list), 0, 0);
            Ui.Put(grid, Ui.Scroll(fields), 1, 0);
            Ui.Put(grid, Ui.Scroll(media), 2, 0);
            Action flush = () =>
            {
            };
            Action<string> select = key =>
            {
                flush();
                fields.Children.Clear();
                var changes = new List<Action>();
                flush = () =>
                {
                    foreach (var action in changes)
                        action();
                };
                Action<Row, string> show = null;
                show = (group, label) =>
                {
                    if (label.Length > 0)
                        Section(fields, label);
                    foreach (var name in group.Keys.ToArray())
                    {
                        object value = group[name];
                        if (value is Row)
                        {
                            show((Row)value, name);
                            continue;
                        }

                        var row = Ui.Grid("155 *", "Auto");
                        fields.Children.Add(row);
                        Ui.Put(row, Ui.Label(name, Ui.Muted), 0, 0);
                        bool text = value is string;
                        var box = Ui.Entry(text ? (string)value : json.Serialize(value));
                        if (!text && value is System.Collections.IEnumerable)
                        {
                            box.Text = PrettyJson(box.Text);
                            box.AcceptsReturn = true;
                            box.MaxHeight = 128;
                            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                        }

                        Ui.Put(row, box, 1, 0);
                        changes.Add(() => group[name] = text ? (object)box.Text : json.DeserializeObject(box.Text));
                    }
                };
                if (data[key] is Row)
                    show((Row)data[key], key);
                if (!(data[key] is Row))
                {
                    var box = Ui.Entry(PrettyJson(json.Serialize(data[key])));
                    box.AcceptsReturn = true;
                    box.MaxHeight = 260;
                    box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                    fields.Children.Clear();
                    fields.Children.Add(box);
                    flush = () => data[key] = json.DeserializeObject(box.Text);
                }
            };
            foreach (string k in data.Keys.Where(k => k != "schema_version"))
                list.Children.Add(B(k, () => select(k), "Edit " + k));
            Action<string, string, string, bool> import = (type, slot, role, capture) =>
            {
                if (owner != Doc)
                    throw new IOException("Reopen metadata on the current project.");
                flush();
                object input;
                if (capture)
                    input = new
                    {
                        type,
                        capture = Convert.ToBase64String(Storage.Png(480, 360, D.Art(0)))
                    };
                else
                {
                    var dialog = new OpenFileDialog
                    {
                        Filter = type == "audio" ? "Audio|*.wav;*.mp3;*.ogg;*.xnb" : type == "ending" ? "Ending|*.png;*.xnb" : "Artwork|*.png;*.jpg;*.jpeg"
                    };
                    if (dialog.ShowDialog(this) != true)
                        return;
                    input = new
                    {
                        type,
                        source = dialog.FileName
                    };
                }

                Fetch("import", input, response =>
                {
                    if (!grid.IsLoaded || Doc != owner)
                        return;
                    flush();
                    var item = json.Deserialize<Dictionary<string, string>>(response);
                    if (type == "workshop")
                        ((Row)data["workshop"])["preview_image"] = item["path"];
                    else if (type == "ending")
                    {
                        var ending = (Row)((Row)data["endings"])[slot];
                        ending[role + "_" + item["field"]] = item["path"];
                        ending[role + "_image"] = item["stem"];
                    }
                    else
                    {
                        var audio = (Row)data["audio"];
                        var assets = json.Deserialize<List<Row>>(json.Serialize(audio["assets"]));
                        assets.Single(a => (string)a["id"] == slot)[item["field"]] = item["path"];
                        audio["assets"] = assets;
                    }

                    flush = () =>
                    {
                    };
                    select(type == "ending" ? "endings" : type);
                    status.Text = "Copied " + item["path"];
                });
            };
            Section(media, "IMPORT COPY");
            if (data.ContainsKey("workshop"))
            {
                media.Children.Add(B("Workshop image…", () => import("workshop", "", "", false)));
                media.Children.Add(B("Capture room", () => import("workshop", "", "", true)));
            }

            if (data.ContainsKey("endings"))
                foreach (string slot in ((Row)data["endings"]).Keys)
                    foreach (string role in new[]
                    {
                        "babe",
                        "item"
                    }

                    )
                        media.Children.Add(B(slot + "   /   " + role + "…", () => import("ending", slot, role, false)));
            if (data.ContainsKey("audio") && ((Row)data["audio"]).ContainsKey("assets"))
                foreach (var asset in json.Deserialize<List<Row>>(json.Serialize(((Row)data["audio"])["assets"])))
                {
                    string id = (string)asset["id"];
                    media.Children.Add(B(id + "…", () => import("audio", id, "", false), "Import audio for " + id));
                }

            var buttons = Ui.Row();
            Ui.Put(grid, buttons, 0, 1, 3);
            buttons.Children.Add(B("Apply", () =>
            {
                flush();
                save(data);
                CloseDock();
            }, "Validate and stage metadata", true));
            buttons.Children.Add(B("Source", () =>
            {
                flush();
                SourcePane("Metadata", PrettyJson(json.Serialize(data)), s => save(json.DeserializeObject(s)));
            }));
            buttons.Children.Add(B("Cancel", CloseDock));
            select(data.ContainsKey("level") ? "level" : data.Keys.First());
            Dock("Project metadata", grid, 408);
        }
    }
}
