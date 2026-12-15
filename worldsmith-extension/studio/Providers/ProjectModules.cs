using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Web.Script.Serialization;

namespace WorldsmithExtension.Studio
{
    internal sealed class LocalModule
    {
        public string id { get; set; }
        public string name { get; set; }
        public string resource { get; set; }
        public string path { get; set; }
        public string sha256 { get; set; }

        public bool Active;
    }

    internal sealed class ProviderInfo
    {
        public int api { get; set; }
        public int count { get; set; }
        public string id { get; set; }
        public string name { get; set; }
        public string root { get; set; }
        public string images { get; set; }
        public string legacy { get; set; }
        public string[] modules { get; set; }
        public string[] panels { get; set; }
        public LocalModule[] extensions { get; set; }

        public Dictionary<string, string> Patches = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static ProviderInfo Describe(string manifest)
        {
            var info = new JavaScriptSerializer().Deserialize<ProviderInfo>(Shell.ProviderRequest(manifest, "describe", new { }));
            if (info == null || info.api != 1 || string.IsNullOrEmpty(info.root) || string.IsNullOrEmpty(info.images))
                throw new InvalidDataException("This provider requires another Studio version.");
            return info;
        }
    }

    internal sealed partial class Shell
    {
        void Modules()
        {
            RequireMap();
            var map = Doc.Project;
            var info = map.ProviderInfo;
            var column = new StackPanel();
            var bar = Ui.Row();
            column.Children.Add(bar);
            bar.Children.Add(B("Resources", ProjectFiles));
            if (info == null)
                bar.Children.Add(B("Map settings", MapSettings));
            if (info != null)
            {
                foreach (var extension in info.extensions ?? new LocalModule[0])
                {
                    var row = Ui.Row();
                    column.Children.Add(row);
                    row.Children.Add(B((extension.Active ? "Disable " : "Enable ") + extension.name, () =>
                    {
                        if (extension.Active)
                        {
                            if (Doc.Session.Loaded.Any(d => d.Data.Files.ContainsKey(extension.resource) && !d.Data.Files[extension.resource].SequenceEqual(d.Saved.Files[extension.resource])))
                                throw new IOException("Save or revert this module's changes before disabling it.");
                            extension.Active = false;
                        }
                        else if (MessageBox.Show(this, "Run this local Python module for the current project?\n" + extension.path + "\nSHA-256 " + extension.sha256, "Project module", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                            extension.Active = true;
                        Modules();
                    }, extension.path, extension.Active));
                    if (!extension.Active)
                        continue;
                    row.Children.Add(B("Edit", () => ProviderTool(extension.id)));
                    row.Children.Add(B("Preview", () => Fetch(extension.id, new { preview = ModuleValue(Doc, extension), screen = map.Screen }, ShowProviderPreview)));
                }

                foreach (string kind in info.panels)
                    bar.Children.Add(B(System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(kind), () => ProviderTool(kind)));
            }

            Dock(map.Title, Ui.Scroll(column), 200);
        }

        static object ModuleValue(Document doc, LocalModule module)
        {
            var owner = doc.Session.Room(doc.Session.Map.Screen);
            string body;
            if (owner.Data.Texts.TryGetValue("@provider/" + module.id, out body))
            {
                if (owner.Revisions[module.resource] != Storage.Hash(module.resource))
                    throw new IOException("Resource changed. Reopen this project.");
                return json.DeserializeObject(body);
            }

            return json.DeserializeObject(File.ReadAllText(module.resource));
        }

        static object RequestData(MapProject map, string kind, object data)
        {
            if (!kind.StartsWith("extension-", StringComparison.Ordinal))
                return data;
            var module = map.ProviderInfo.extensions.SingleOrDefault(m => m.id == kind && m.Active);
            if (module == null)
                throw new InvalidOperationException("Enable the local module under Project modules.");
            var fields = json.Deserialize<Dictionary<string, object>>(json.Serialize(data));
            fields["enabled"] = module.sha256;
            return fields;
        }

        void ModuleOutputs(Dictionary<string, byte[]> files)
        {
            var map = Doc.Project;
            if (!map.Provider)
                return;
            foreach (var module in map.ProviderInfo.extensions ?? new LocalModule[0])
            {
                if (!module.Active)
                    continue;
                files.Remove(module.resource);
                var input = RequestData(map, module.id, new { assets = ModuleValue(Doc, module) });
                var result = json.Deserialize<Dictionary<string, string>>(ProviderRequest(map.Manifest, module.id, input));
                foreach (var asset in result)
                {
                    var path = map.FileAt(asset.Key);
                    if (files.ContainsKey(path) || File.Exists(path) || File.Exists(BuildInputs.Inside(map.Images, asset.Key)))
                        throw new IOException("Module asset already has an owner. " + asset.Key);
                    files.Add(path, Convert.FromBase64String(asset.Value));
                }
            }
        }

        void ProviderPreview()
        {
            var map = Doc.Project;
            var owner = Doc.Session.Room(Doc.Session.Map.Screen);
            Action<object> render = values => Fetch("preview", new { screen = map.Screen - 1, values }, ShowProviderPreview);
            string value;
            if (owner.Data.Texts.TryGetValue("@provider/art", out value))
                render(json.DeserializeObject(value));
            else
                Fetch("art", new { }, response => render(json.Deserialize<Dictionary<string, object>>(response)["value"]));
        }

        void ShowProviderPreview(string response)
        {
            var map = Doc.Project;
            var preview = json.Deserialize<Dictionary<string, string>>(response);
            string data = preview["image"];
            var image = new Image
            {
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
            using (var stream = new MemoryStream(Convert.FromBase64String(data.Substring(data.IndexOf(',') + 1))))
                image.Source = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            Dock("Provider preview   /   " + map.Screen, image, 430);
        }

        static string PrettyJson(string jsonText)
        {
            var result = new System.Text.StringBuilder();
            bool quoted = false, escape = false;
            int tabs = 0;
            foreach (char c in jsonText)
            {
                if (quoted)
                {
                    result.Append(c);
                    if (!escape && c == '"')
                        quoted = false;
                    escape = !escape && c == '\\';
                    continue;
                }

                if (char.IsWhiteSpace(c))
                    continue;
                if (c == '"')
                    quoted = true;
                if (c == '}' || c == ']')
                    result.AppendLine().Append(' ', 2 * --tabs);
                result.Append(c);
                if (c == ':')
                    result.Append(' ');
                if (c == '[' || c == '{')
                    ++tabs;
                if (c == ',' || c == '[' || c == '{')
                    result.AppendLine().Append(' ', 2 * tabs);
            }

            return result.ToString();
        }
    }
}
