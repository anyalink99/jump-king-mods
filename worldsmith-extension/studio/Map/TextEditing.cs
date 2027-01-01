using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed class TextUse
    {
        internal string File, Key, Caption, Search;
        internal int Number;
        public override string ToString() { return Caption; }
    }

    internal sealed partial class Shell
    {
        string Locale { get { return Doc.Session.PreviewLocale; } }
        static void ScrollField(FrameworkElement field)
        {
            if (field==null) return;
            field.Dispatcher.BeginInvoke(new Action(()=>field.BringIntoView()),System.Windows.Threading.DispatcherPriority.Loaded);
        }

        static XElement PageLanguage(ContentPage page)
        {
            XElement value;
            return page.Changes.TryGetValue(GameText.FileName,out value) ? value : GameText.Dictionary(page.Owner);
        }

        string AreaCaption(XElement entry,XElement language)
        {
            string key=MapContent.Read(entry,"name");
            string shown=GameText.Resolve(key,language,Locale);
            return shown+(key==shown?"":"  ·  "+key)+"  ·  unlock "+MapContent.Read(entry,"unlock");
        }

        IEnumerable<TextUse> AreaRows(int room)
        {
            string xml;
            if (!D.Texts.TryGetValue(MapContent.Areas,out xml)) yield break;
            int number=0;
            var language=GameText.Dictionary(Doc);
            foreach (var area in MapProject.Parse(xml).Descendants("Location"))
            {
                if (MapContent.InArea(area,room))
                    yield return new TextUse { File=MapContent.Areas,Number=number,Key=MapContent.Read(area,"name"),
                        Caption=(number+1)+"  ·  "+MapContent.Read(area,"start")+"–"+MapContent.Read(area,"end")+"  "+AreaCaption(area,language) };
                number++;
            }
        }

        void AreaHeader(int room)
        {
            currentArea.Children.Clear();
            foreach (var area in AreaRows(room))
            {
                var display=GameText.Resolve(area.Key,GameText.Dictionary(Doc),Locale);
                var jump=B("✎  "+display,()=>EditArea(area.Number,false),area.Caption);
                jump.HorizontalContentAlignment=HorizontalAlignment.Left;
                jump.Content=new TextBlock { Text="✎  "+display,TextTrimming=TextTrimming.CharacterEllipsis };
                currentArea.Children.Add(jump);
                if (area.Key!=display)
                {
                    var key=B(area.Key,()=>EditArea(area.Number,false),area.Caption);
                    key.Content=Ui.Label(area.Key,Ui.Muted,10);
                    currentArea.Children.Add(key);
                }
            }
            if (currentArea.Children.Count==0) currentArea.Children.Add(B("+ Add area",()=>RenameArea(room)));
        }

        internal static IEnumerable<TextUse> Occurrences(string path,XElement source,XElement dictionary,string locale)
        {
            int number=0;
            string character=(string)source.DescendantsAndSelf("home_screen").FirstOrDefault() ??
                (string)source.Descendants("screen").FirstOrDefault() ?? "";
            foreach (var field in source.Descendants().Where(TranslationSlot))
            {
                var area=field.Parent.Name=="Location" ? field.Parent : null;
                string place=area==null ? "Room "+character+"  "+Path.GetFileNameWithoutExtension(path) :
                    "Area "+MapContent.Read(area,"start")+"–"+MapContent.Read(area,"end");
                string condition=area!=null ? "" : string.Join(" ",field.Ancestors().Reverse().Skip(1)
                    .Where(x=>x.Name!="lines" && x.Name!="OldManQuote").Select(x=>x.Name.LocalName+" "+
                        string.Join(" ",x.Elements().Where(c=>" screen fallStart fallEnd flag item ".Contains(" "+c.Name+" ")).Select(c=>c.Value))));
                string raw=field.Value;
                string text=GameText.Resolve(raw,dictionary,locale);
                string name=place+"  "+(string)source.Descendants("name").FirstOrDefault()+"  "+condition+" #"+(number+1)+"  ·  "+(text==""?"(empty)":text.Replace("\n"," "))+(text==raw?"":"  ·  "+raw.TrimEnd());
                yield return new TextUse { File=path,Number=number++,Key=raw,Caption=name,
                    Search=name+" "+path+" "+locale+" "+TranslationSearch(dictionary,raw) };
            }
        }

        static string TranslationSearch(XElement language,string key)
        {
            var word=language==null?null:language.Elements().FirstOrDefault(n=>n.Name.LocalName==key);
            return word==null?"":string.Join(" ",word.Elements().Select(l=>l.Name.LocalName+" "+l.Value));
        }

        readonly List<string> textWarnings=new List<string>();
        List<TextUse> ReadTextUses(ContentPage page)
        {
            var result=new List<TextUse>();
            textWarnings.Clear();
            var language=PageLanguage(page);
            if (language!=null) try { GameText.Validate(language); } catch (IOException e) { textWarnings.Add(e.Message); }
            else if (D.Texts.ContainsKey(GameText.FileName)) textWarnings.Add("Malformed language.xml");
            var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase){MapContent.Areas};
            var drafts=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach (var doc in Doc.Session.Loaded)
                foreach (var pair in doc.Data.Texts) drafts[pair.Key]=pair.Value;
            foreach (var folder in new[]{MapContent.People+"lines/",MapContent.People+"merchant/",MapContent.Messages})
            {
                var dir=Doc.Project.FileAt(folder);
                if (Directory.Exists(dir)) paths.UnionWith(Directory.GetFiles(dir,"*.xml").Select(p=>folder+Path.GetFileName(p)));
                paths.UnionWith(drafts.Keys.Where(k=>k.StartsWith(folder,StringComparison.OrdinalIgnoreCase)));
            }
            foreach (var file in paths)
            {
                try
                {
                    XElement source;
                    string value;
                    if (!page.Changes.TryGetValue(file,out source))
                    {
                        if (!drafts.TryGetValue(file,out value))
                        {
                            if (!File.Exists(Doc.Project.FileAt(file))) continue;
                            value=File.ReadAllText(Doc.Project.FileAt(file));
                        }
                        source=MapProject.Parse(value).Root;
                    }
                    var rows=Occurrences(file,source,language,Locale).ToArray();
                    if (rows.Any(r=>r.Key.Contains("$"+"{"))) textWarnings.Add("Dynamic text in "+file);
                    result.AddRange(rows);
                }
                catch (Exception e) { textWarnings.Add(file+"  ·  "+e.Message); }
            }
            return result;
        }

        void FollowText(ContentPage page,TextUse use)
        {
            page.RequireOwner();
            if (page.Pending) throw new IOException("Apply your changes before following a reference.");
            RememberInspector();
            int room;
            if (use.File==MapContent.Areas)
            {
                var location=MapProject.Parse(D.Texts[use.File]).Descendants("Location").ElementAt(use.Number);
                room=MapContent.InArea(location,Doc.Project.Screen)?Doc.Project.Screen:MapContent.Number(location,"start");
            }
            else
            {
                var root=page.Xml(use.File,null);
                room=use.File.StartsWith(MapContent.Messages,StringComparison.OrdinalIgnoreCase)? MapContent.Number(root,"screen"):
                    MapContent.Number(MapContent.Actor(root),"home_screen");
            }
            if(room>0 && room<=Doc.Project.Count && room!=Doc.Project.Screen) Screen(room);
            if (use.File==MapContent.Areas) EditArea(use.Number,false);
            else if (use.File.StartsWith(MapContent.Messages,StringComparison.OrdinalIgnoreCase)) ScreenFiles(false,use.File,use.Number);
            else CharacterTools("Dialogue",use.File,use.Number);
        }

        void TextDirectory()
        {
            RequireMap();
            var page=new ContentPage(this);
            var find=Ui.Entry("");
            find.ToolTip="Text, key, character, condition, room or language";
            var locale=B(Locale,()=>{
                var ask=Ui.Ask(this,"Preview language","Steam language",Locale);
                if (ask==null) return;
                Doc.Session.PreviewLocale=GameText.Key(ask[0].ToLowerInvariant());
                areaListing=null; ProjectPanel(); TextDirectory();
            });
            page.Top.Children.Add(locale);
            page.Top.Children.Add(B("language.xml",()=>{ RememberInspector(); DictionaryEditor(null); },"Map translations · More Text Options"));
            var all=ReadTextUses(page);
            var dictionary=PageLanguage(page);
            if (dictionary!=null)
                foreach (var key in dictionary.Elements())
                    all.Add(new TextUse {File=GameText.FileName,Key=key.Name.LocalName,Caption="language.xml  ·  "+key.Name+"  "+GameText.Resolve(key.Name.LocalName,dictionary,Locale),
                        Search=key.Name+" "+TranslationSearch(dictionary,key.Name.LocalName)});
            var list=AuthorList();
            var summary=Ui.Label("",Ui.Muted);
            Action search=()=>{
                var hits=all.Where(r=>Matches(r.Search,find.Text)).ToArray();
                list.ItemsSource=hits;
                summary.Text=hits.Length+" / "+all.Count;
            };
            Action jump=()=>{
                var use=list.SelectedItem as TextUse;
                if (use==null) return;
                if (use.File==GameText.FileName) { RememberInspector(); DictionaryEditor(use.Key); }
                else FollowText(page,use);
            };
            list.MouseDoubleClick+=(s,e)=>Try(jump);
            list.KeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Enter) Try(jump);};
            find.TextChanged+=(s,e)=>search();
            var body=Ui.Grid("*","Auto Auto Auto * Auto");
            page.Body.Children.Remove(page.Top);
            Ui.Put(body,page.Top,0,0);
            Ui.Put(body,find,0,1);
            Ui.Put(body,summary,0,2);
            Ui.Put(body,list,0,3);
            var bottom=new WrapPanel();
            bottom.Children.Add(B("Open",jump));
            if (textWarnings.Count>0) bottom.Children.Add(B("Partial scan…",()=>SourceView("Partial scan",string.Join("\n",textWarnings))));
            if (textWarnings.Any(t=>t.Contains("language.xml"))) bottom.Children.Add(B("Repair XML",()=>OpenXml(GameText.FileName)));
            Ui.Put(body,bottom,0,4);
            search();
            ShowInspector("Text & languages",body);
        }

        static bool Matches(string value,string query)
        {
            return query.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries).All(t=>value.IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0);
        }

        static ListBox AuthorList()
        {
            var list=new ListBox {Foreground=Ui.Brush(Ui.Text),Background=Ui.Brush(Ui.Body)};
            VirtualizingStackPanel.SetIsVirtualizing(list,true);
            VirtualizingStackPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
            return list;
        }

        void SourceView(string title,string text)
        {
            var source=Ui.Entry(text);
            source.AcceptsReturn=true;
            source.IsReadOnly=true;
            source.TextWrapping=TextWrapping.Wrap;
            source.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            source.Height=Double.NaN;
            Ui.Dialog(this,title,source,620,400).ShowDialog();
        }

        static string Origin(string key,XElement dictionary,string locale)
        {
            var entry=dictionary==null?null:dictionary.Elements().FirstOrDefault(n=>n.Name.LocalName==key);
            if (entry==null) return GameText.Known(key)?"LanguageJK.dll · English":"Literal or unknown key";
            if(dictionary.Elements(entry.Name).Skip(1).Any())return "Duplicate key · repair language.xml";
            var actual=entry.Element(locale)??entry.Element("english");
            return "language.xml · "+(actual==null?"combined fallback":actual.Name.LocalName+(actual.Value==""?" (empty)":""))+
                (entry.Element(locale)==null?" · missing "+locale:"")+(GameText.Known(key)?" · also built-in":"");
        }

        void TextRow(ContentPage page,Panel holder,XElement field,Action refresh)
        {
            string file=page.Changes.First(p=>p.Value==field.AncestorsAndSelf().Last()).Key;
            string key=field.Value;
            var dictionary=PageLanguage(page);
            var value=GameText.Resolve(key,dictionary,Locale);
            var name=Ui.Label("",Ui.Text,14);
            name.TextWrapping=TextWrapping.Wrap;
            GameText.Render(name,value.Length==0?"(empty)":value);
            var edit=B("",()=>EditText(page,field,refresh),"Edit text");
            edit.HorizontalContentAlignment=HorizontalAlignment.Left;
            edit.Content=name;
            holder.Children.Add(edit);
            var bar=new WrapPanel();
            var entry=dictionary==null?null:dictionary.Elements().FirstOrDefault(n=>n.Name.LocalName==key);
            bool game=GameText.Known(key);
            string address=file+"#"+string.Join(".",CanvasObject.Address(field));
            string label=Origin(key,dictionary,Locale);
            if (entry!=null || game) bar.Children.Add(B(key.TrimEnd(),()=>Clipboard.SetText(key),"Copy key"));
            if(entry!=null)bar.Children.Add(B(label,()=>InlineDictionary(page,field,refresh),"More Text Options · "+address));
            else bar.Children.Add(B(label,()=>SourceView(label,game ? "LanguageJK.dll / LanguageJK.language / "+key.TrimEnd()+"\n\n"+GameText.Resolve(key,null) :
                address+"\n"+field),address));
            if (entry!=null || game) bar.Children.Add(B("XML",()=>SourceView(address,field.ToString()),address));
            holder.Children.Add(bar);
        }

        void InlineDictionary(ContentPage page,XElement field,Action refresh)
        {
            var root=page.Xml(GameText.FileName,"<language/>");
            GameText.Validate(root);
            var original=root.Element(field.Value);
            if(original==null)throw new IOException("Reopen the text field.");
            var word=new XElement(original);
            var box=Ui.Grid("*","Auto * Auto");
            var uses=ReadTextUses(page).Where(n=>n.Key==field.Value).ToList();
            var fields=new StackPanel();
            var links=new WrapPanel();
            Ui.Put(box,Ui.Label("More Text Options   ·   "+field.Value+"   /   "+Locale,Ui.Accent),0,0);
            Ui.Put(box,Ui.Scroll(fields),0,1);
            Ui.Put(box,links,0,2);
            var dialog=Ui.Dialog(this,"language.xml",box,545,465);
            Action render=()=>{
                fields.Children.Clear();
                foreach(var entry in word.Elements().OrderByDescending(l=>l.Name.LocalName==Locale))
                {
                    fields.Children.Add(Ui.Label(entry.Name.LocalName,Ui.Muted));
                    var input=Ui.Entry(entry.Value);
                    input.AcceptsReturn=true;input.MinHeight=48;input.TextWrapping=TextWrapping.Wrap;
                    input.TextChanged+=(s,e)=>entry.Value=input.Text.Replace("\r","");
                    fields.Children.Add(input);
                }
                fields.Children.Add(Ui.Label("Used by  ·  "+uses.Count+(textWarnings.Count>0?"  ·  partial scan":""),Ui.Muted));
                var list=AuthorList();list.ItemsSource=uses;list.Height=106;fields.Children.Add(list);
            };
            links.Children.Add(B("+ Language",()=>{
                var response=Ui.Ask(this,"Add translation","Steam language",Locale);
                if(response==null)return;
                string key=GameText.Key(response[0].ToLowerInvariant());
                if(word.Element(key)==null)word.Add(new XElement(key,""));
                render();
            }));
            links.Children.Add(B("Only here",()=>{
                var key=LocalWord(root,field.Value,Locale,"","local_","");
                word.Name=key;root.Element(key).ReplaceWith(word);field.Value=key;dialog.DialogResult=true;
            }));
            links.Children.Add(B("Apply to all",()=>{original.ReplaceWith(word);dialog.DialogResult=true;}));
            links.Children.Add(B("Cancel",dialog.Close));
            render();if(dialog.ShowDialog()==true)refresh();
        }

        internal static string LocalWord(XElement root,string raw,string locale,string value,string prefix,string previous)
        {
            var source=root.Elements().FirstOrDefault(n=>n.Name.LocalName==raw);
            int i=1;
            while (root.Element(prefix+i)!=null || GameText.Known(prefix+i)) i++;
            var word=source==null?new XElement(prefix+i):new XElement(source);
            word.Name=prefix+i;
            word.SetElementValue(locale,value);
            if (source==null && word.Element("english")==null) word.SetElementValue("english",previous);
            root.Add(word);
            return word.Name.LocalName;
        }

        void EditText(ContentPage page,XElement field,Action refresh)
        {
            page.RequireOwner();
            var dict=PageLanguage(page);
            var raw=field.Value;
            string previous=GameText.Resolve(raw,dict,Locale);
            var uses=ReadTextUses(page).Where(u=>u.Key==raw).ToArray();
            var box=Ui.Grid("*","Auto * Auto * Auto");
            Ui.Put(box,Ui.Label(Origin(raw,dict,Locale)+"   ·   "+raw,Ui.Muted),0,0);
            var input=Ui.Entry(previous);
            input.AcceptsReturn=true; input.Height=Double.NaN; input.TextWrapping=TextWrapping.Wrap;
            input.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            Ui.Put(box,input,0,1);
            Ui.Put(box,Ui.Label("Used by  ·  "+uses.Length+(textWarnings.Count>0?"  ·  partial scan":""),Ui.Muted),0,2);
            var list=AuthorList(); list.ItemsSource=uses;
            Ui.Put(box,list,0,3);
            var actions=new WrapPanel();
            Ui.Put(box,actions,0,4);
            var dialog=Ui.Dialog(this,"Edit text · "+Locale,box,600,395);
            Action<string> done=value=>{ if(field.Value!=value) field.Value=value; dialog.DialogResult=true; };
            Func<string> read=()=>input.Text.Replace("\r","");
            actions.Children.Add(B("Store text / key",()=>done(read()),"Replace this occurrence with the entry above"));
            if(GameText.Known(raw) || dict!=null && dict.Elements().Any(n=>n.Name.LocalName==raw))
                actions.Children.Add(B("Keep key",dialog.Close));
            actions.Children.Add(B("Choose key…",()=>{
                var options=GameText.Keys.Concat(dict==null?new string[0]:dict.Elements().Select(n=>n.Name.LocalName)).Distinct()
                    .ToDictionary(k=>k+"   ·   "+GameText.Resolve(k,dict,Locale),k=>k);
                var choice=Pick("Game and map text",options.Keys);
                if (choice!=null) done(options[choice]);
            }));
            actions.Children.Add(B("Make local",()=>{
                var language=page.Xml(GameText.FileName,"<language/>");
                GameText.Validate(language);
                done(LocalWord(language,raw,Locale,read(),field.Name=="name"?"area_":"line_",previous));
            },"Clone all languages for this occurrence · requires More Text Options"));
            if (dict!=null && dict.Elements().Any(n=>n.Name.LocalName==raw))
                actions.Children.Add(B("Edit all ("+uses.Length+")",()=>{
                    var language=page.Xml(GameText.FileName,"<language/>");
                    GameText.Validate(language);
                    language.Element(raw).SetElementValue(Locale,read());
                    done(raw);
                },"Write "+Locale+" in language.xml"));
            actions.Children.Add(B("Cancel",dialog.Close));
            if (dialog.ShowDialog()==true) refresh();
        }

        void LineRows(ContentPage page,XElement lines,int selected)
        {
            var stack=new StackPanel();
            page.Fields.Children.Add(stack);
            Action render=null;
            render=()=>{
                stack.Children.Clear();
                foreach (var line in lines.Elements("string").ToArray())
                {
                    var row=new StackPanel {Margin=new Thickness(0,4,0,6)};
                    stack.Children.Add(row);
                    TextRow(page,row,line,render);
                    var bar=new WrapPanel();
                    int index=line.Ancestors().Last().Descendants().Where(TranslationSlot).TakeWhile(n=>n!=line).Count();
                    bar.Children.Add(Ui.Label("#"+(index+1),Ui.Muted));
                    bar.Children.Add(B("+",()=>{line.AddAfterSelf(new XElement("string",""));render();},"Insert line"));
                    bar.Children.Add(B("Copy",()=>{line.AddAfterSelf(new XElement(line));render();},"Duplicate line"));
                    bar.Children.Add(B("↑",()=>{var n=line.ElementsBeforeSelf("string").LastOrDefault();if(n!=null){line.Remove();n.AddBeforeSelf(line);render();}}));
                    bar.Children.Add(B("↓",()=>{var n=line.ElementsAfterSelf("string").FirstOrDefault();if(n!=null){line.Remove();n.AddAfterSelf(line);render();}}));
                    bar.Children.Add(B("×",()=>{line.Remove();render();},"Remove line"));
                    row.Children.Add(bar);
                    if (index==selected)
                    {
                        row.Background=Ui.Brush(Ui.Dark);
                        ScrollField(row);
                        selected=-1;
                    }
                }
                var actions=new WrapPanel();
                actions.Children.Add(B("+ Line",()=>{lines.Add(new XElement("string",""));render();}));
                actions.Children.Add(B("Paste lines",()=>{
                    if (!Clipboard.ContainsText()) return;
                    foreach (var value in Clipboard.GetText().Replace("\r\n","\n").Replace("\r","\n").Split('\n'))
                        lines.Add(new XElement("string",value));
                    render();
                },"Append one entry per line, including blank lines"));
                stack.Children.Add(actions);
            };
            render();
        }

        readonly Stack<Action> inspectorTrail=new Stack<Action>();
        void RememberInspector()
        {
            var element=detailHost.Child;
            if (element==null) return;
            var owner=Doc;
            var selected=View.Selected.Select(i=>i.Key).ToArray();
            double scroll=right.VerticalOffset;
            var close=closeDetail;
            double x=owner.PanX,y=owner.PanY,zoom=owner.Zoom;
            bool fit=owner.AutoFit;
            inspectorTrail.Push(()=>{
                if (owner.Session!=Doc.Session) throw new IOException("Return to the original project first.");
                if (owner!=Doc) Screen(owner.Project.Screen);
                owner.PanX=x; owner.PanY=y; owner.Zoom=zoom; owner.AutoFit=fit;
                HideInspector();
                View.Selected.Clear();
                View.Selected.AddRange(View.CurrentScene.Items.Where(r=>selected.Contains(r.Key)));
                Inspector();View.InvalidateVisual();
                detailHost.Child=element; closeDetail=close; ArrangeDesk();
                right.ScrollToVerticalOffset(scroll);
            });
            closeDetail=null;
        }
    }
}
