using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Resources;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Xml;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal static class GameText
    {
        internal const string FileName = "language.xml";
        internal static IEnumerable<string> Keys { get { return builtin.Value.Keys; } }
        internal static bool Known(string raw) { return builtin.Value.ContainsKey(raw.TrimEnd()); }
        static readonly Lazy<Dictionary<string,string>> builtin = new Lazy<Dictionary<string,string>>(Load);
        static Dictionary<string,string> Load()
        {
            var words = new Dictionary<string,string>(StringComparer.Ordinal);
            try
            {
                string game = GuideSilhouette.Game();
                if (String.IsNullOrEmpty(game)) return words;
                var dll = Assembly.LoadFrom(Path.Combine(game,"LanguageJK.dll"));
                var manager = new ResourceManager("LanguageJK.language",dll);
                foreach (DictionaryEntry item in manager.GetResourceSet(CultureInfo.InvariantCulture,true,true))
                    if (item.Value is string) words[(string)item.Key] = (string)item.Value;
            }
            catch (Exception e) { System.Diagnostics.Trace.WriteLine(e.Message); }
            return words;
        }

        internal static IEnumerable<string> Locations
        {
            get { return builtin.Value.Keys.Where(k => k.StartsWith("LOCATION_",StringComparison.Ordinal)).OrderBy(k => builtin.Value[k]); }
        }
        internal static string Resolve(string raw, XElement language, string locale = null)
        {
            var row = language == null ? null : language.Elements().FirstOrDefault(n => n.Name.LocalName == raw);
            string value;
            if (row != null)
            {
                return (string)row.Element(locale ?? "english") ?? (string)row.Element("english") ?? row.Value;
            }
            return builtin.Value.TryGetValue(raw, out value) || builtin.Value.TryGetValue(raw.TrimEnd(), out value) ? value : raw;
        }

        internal static XElement Dictionary(Document doc)
        {
            string xml;
            if (!doc.Data.Texts.TryGetValue(FileName,out xml)) return null;
            try { return MapProject.Parse(xml).Root; }
            catch (XmlException) { return null; }
        }
        internal static string Key(string value)
        {
            try { return XmlConvert.VerifyNCName(value.Trim()); }
            catch (XmlException) { throw new IOException("Enter an XML name without spaces."); }
        }
        internal static void Validate(XElement root)
        {
            if (root.Name != "language") throw new IOException("Expected a language root.");
            foreach (var group in root.Elements().GroupBy(e => e.Name))
            {
                if (group.Count() > 1 || group.First().Elements().GroupBy(e => e.Name).Any(g => g.Count() > 1))
                    throw new IOException("Duplicate translation in " + group.Key);
            }
        }

        internal static string StyleWarning(string text, IEnumerable<string> fonts)
        {
            foreach (Match tag in Regex.Matches(text, @"\{(?:font|color)\b[^}]*\}?"))
            {
                if (!Regex.IsMatch(tag.Value, "^\\{(?:color=\"#[a-fA-F0-9]{6}\"|font=\"[^\"]+\")(?:\\s+(?:color=\"#[a-fA-F0-9]{6}\"|font=\"[^\"]+\"))?\\}$"))
                    return "Check markup at character " + (tag.Index + 1);
                var name = Regex.Match(tag.Value, "font=\"([^\"]+)\"");
                if (name.Success && !fonts.Contains(name.Groups[1].Value, StringComparer.OrdinalIgnoreCase))
                    return "Missing font/" + name.Groups[1].Value + ".xnb";
                if (tag.Index + tag.Length == text.Length || "\r\n".Contains(text[tag.Index + tag.Length]))
                    return "Put text after the style tag.";
            }
            return "";
        }

        internal static void Render(TextBlock preview, string text)
        {
            preview.Inlines.Clear();
            Brush ink = Brushes.White;
            var font = "";
            foreach (var part in Regex.Split(text,@"(\{(?:color|font)=[^}]+\})"))
            {
                if (part.StartsWith("{color=") || part.StartsWith("{font="))
                {
                    var color = Regex.Match(part,"color=\"(#[0-9a-fA-F]{6})\"");
                    if (color.Success) ink = Ui.Brush(color.Groups[1].Value);
                    var family = Regex.Match(part,"font=\"([^\"]+)\"");
                    if (family.Success) font = family.Groups[1].Value;
                }
                else if (part.Length > 0) preview.Inlines.Add(new Run(part){Foreground=ink,ToolTip=font});
            }
            preview.ToolTip = "Layout estimate · actual glyphs depend on the game font";
        }
    }

    internal sealed partial class Shell
    {
        void RenameArea(int room)
        {
            RequireMap();
            var areas = AreaRows(room).ToArray();
            if (areas.Length > 1)
            {
                string choice = Pick("Which area?",areas.Select(a=>a.Caption));
                if (choice == null) return;
                EditArea(areas.First(a=>a.Caption==choice).Number,false);
            }
            else EditArea(areas.Length==0 ? -1 : areas[0].Number,areas.Length==0,room);
        }

        void TextLanguages() { TextDirectory(); }

        void DictionaryEditor(string selectedKey)
        {
            RequireMap();
            var page = new ContentPage(this);
            var root = page.Xml(GameText.FileName,"<language/>");
            GameText.Validate(root);
            var filterText = Ui.Entry("",210);
            filterText.ToolTip = "Find a key or translation";
            var list = new ListBox { Height=155, Foreground=Ui.Brush(Ui.Text), Background=Ui.Brush(Ui.Body) };
            var editor = new StackPanel();
            var fontFolder = Doc.Project.FileAt("font");
            var fonts = new[] { "LocationFont", "MenuFont", "MenuFontSmall", "StyleFont", "OptimusUnderline", "Tangerine", "GargoyleFont" }
                .Concat(Directory.Exists(fontFolder) ? Directory.GetFiles(fontFolder, "*.xnb").Select(Path.GetFileNameWithoutExtension)
                    .Where(n => n.IndexOf('|') < 0) : Enumerable.Empty<string>()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var catalog = ReadTextUses(page);
            if (textWarnings.Count>0) page.Top.Children.Add(B("Partial scan",()=>SourceView("Partial scan",string.Join("\n",textWarnings))));
            Action<XElement> refresh = active =>
            {
                list.ItemsSource = root.Elements().Where(e => e.Name.LocalName.IndexOf(filterText.Text,StringComparison.OrdinalIgnoreCase)>=0 ||
                    e.Value.IndexOf(filterText.Text,StringComparison.OrdinalIgnoreCase)>=0).Select(e => e.Name.LocalName).ToArray();
                list.SelectedItem = active==null ? null : active.Name.LocalName;
                if (list.SelectedIndex<0 && list.Items.Count>0) list.SelectedIndex=0;
            };
            Action show = null;
            show = () =>
            {
                editor.Children.Clear();
                if (list.SelectedItem == null) return;
                string key = (string)list.SelectedItem;
                var item = root.Element(key);
                var uses = catalog.Where(u=>u.Key==key).ToArray();
                editor.Children.Add(Ui.Label("Used by  ·  "+uses.Length,Ui.Muted));
                foreach (var use in uses)
                    editor.Children.Add(B(use.Caption,()=>FollowText(page,use),use.File));
                var actions = new WrapPanel();
                editor.Children.Add(actions);
                actions.Children.Add(B("Rename…",()=>
                {
                    var ask = Ui.Ask(this,"Rename · "+key,"Key",key,"References","Update listed files|Leave unchanged");
                    if (ask==null) return;
                    string next=GameText.Key(ask[0]);
                    if (next==key) return;
                    if (root.Element(next)!=null || GameText.Known(next)) throw new IOException("That key already exists in the map or the game.");
                    if (ask[1]=="Update listed files")
                    {
                        RenameUses(page,uses,key,next);
                        foreach (var use in uses) use.Key=next;
                    }
                    item.Name=next;
                    filterText.Clear();
                    refresh(item);
                }));
                actions.Children.Add(B("+ Language",()=>
                {
                    var ask=Ui.Ask(this,"Translation","Language","russian");
                    if (ask==null) return;
                    var locale=GameText.Key(ask[0].ToLowerInvariant());
                    if (item.Element(locale)==null) item.Add(new XElement(locale,""));
                    show();
                }));
                if (uses.Length==0 && textWarnings.Count==0) actions.Children.Add(B("Remove",()=>{item.Remove();refresh(null);}));
                if (GameText.Resolve(key,null) != key) editor.Children.Add(Ui.Label("Also a built-in game key", "#FFCA72"));
                if (String.IsNullOrWhiteSpace((string)item.Element("english")))
                    editor.Children.Add(Ui.Label("Missing English fallback", "#FFCA72"));
                foreach (var line in item.Elements())
                {
                    var row = new WrapPanel();
                    var input = Ui.Entry(line.Value);
                    input.MinHeight=46; input.MaxHeight=160; input.TextWrapping=TextWrapping.Wrap; input.AcceptsReturn=true;
                    var preview=Ui.Label("",Ui.Text,15);
                    preview.TextWrapping=TextWrapping.Wrap;
                    preview.TextTrimming=TextTrimming.None;
                    preview.Margin=new Thickness(5,4,5,12);
                    row.Children.Add(B(line.Name.LocalName,()=> {Doc.Session.PreviewLocale=line.Name.LocalName; areaListing=null; ProjectPanel();},"Preview this language"));
                    row.Children.Add(B("Style…",()=>
                    {
                        var settings=Ui.Ask(this,"Insert style","Color","#00FFFF","Font",string.Join("|",fonts));
                        if (settings==null) return;
                        if (!Regex.IsMatch(settings[0],"^#[a-fA-F0-9]{6}$") || !fonts.Contains(settings[1]))
                            throw new IOException("Choose a six-digit RGB color and a font asset name.");
                        string tag="{color=\""+settings[0]+"\" font=\""+settings[1]+"\"}";
                        input.SelectedText=tag+input.SelectedText;
                        input.Focus();
                    }));
                    var warning = Ui.Label("", "#FFCA72");
                    warning.TextWrapping = TextWrapping.Wrap;
                    Action render=()=>{
                        GameText.Render(preview,input.Text);
                        warning.Text = GameText.StyleWarning(input.Text, fonts);
                        warning.Visibility = warning.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                    };
                    input.TextChanged+=(s,e)=>{line.Value=input.Text.Replace("\r","");render();};
                    render(); editor.Children.Add(row); editor.Children.Add(input); editor.Children.Add(preview); editor.Children.Add(warning);
                }
            };
            list.SelectionChanged+=(s,e)=>show();
            filterText.TextChanged+=(s,e)=>refresh(null);
            page.Top.Children.Add(B("+ Key",()=>
            {
                var values=Ui.Ask(this,"New text","Key","new_line","English","");
                if (values==null) return;
                string key=GameText.Key(values[0]);
                if (root.Element(key)!=null) throw new IOException("That key already exists.");
                var item=new XElement(key,new XElement("english",values[1]));
                root.Add(item);filterText.Clear();refresh(item);
            }));
            page.Top.Children.Add(B("Fonts",()=>{if(page.Pending)throw new IOException("Apply edits first.");BrowseAssets("font/");}));
            page.Fields.Children.Add(filterText);page.Fields.Children.Add(list);page.Fields.Children.Add(editor);
            refresh(selectedKey==null?null:root.Element(selectedKey));
            page.Show("Text & languages",GameText.FileName,xml=> { if (xml==root) GameText.Validate(root); });
        }

        static void RenameUses(ContentPage page,IEnumerable<TextUse> uses,string key,string next)
        {
            var fields=new List<XElement>();
            foreach(var group in uses.GroupBy(u=>u.File))
            {
                var entries=page.Xml(group.Key,null).Descendants().Where(TranslationSlot).ToArray();
                var positions=group.Select(u=>u.Number).ToArray();
                if(!positions.SequenceEqual(Enumerable.Range(0,entries.Length).Where(i=>entries[i].Value==key)))
                    throw new IOException("Reference list changed. Reopen "+group.Key);
                fields.AddRange(positions.Select(i=>entries[i]));
            }
            foreach(var field in fields)field.Value=next;
        }

        static bool TranslationSlot(XElement field)
        {
            return !field.HasElements && field.Parent!=null &&
                (field.Name=="name" && field.Parent.Name=="Location" ||
                 field.Name=="string" && field.Parent.Name=="lines");
        }
    }
}
