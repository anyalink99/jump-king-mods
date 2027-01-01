using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        int objectScope;
        string objectFilter="",objectMode="All";
        readonly Stack<Action> objectTrail=new Stack<Action>();
        IEnumerable<AuthorRow> ObjectRows(int scope)
        {
            var graph=Doc.Project.Index(D);
            var view=View.CurrentScene;
            var here=Doc.Project.Screen;
            var layers=view.LayerItems.Where(l=>l.Item!=null).GroupBy(l=>l.Item.Key).ToDictionary(g=>g.Key,g=>g.First().Role);
            var rendered=view.Items.GroupBy(i=>i.Key).ToDictionary(g=>g.Key,g=>g.First());
            var seen=new HashSet<string>();
            var rows=scope==2?Enumerable.Empty<AuthorRow>():graph.Records;
            if (scope!=0) rows=rows.Concat(Doc.Session.Inventory.Extras(Doc,graph,scope==2));
            foreach (var r in rows)
            {
                CanvasObject part;
                if (scope==0 && !r.Here(here) && !rendered.ContainsKey(r.Item.Key)) continue;
                if (!seen.Add(r.Item.Key)) continue;
                if (rendered.TryGetValue(r.Item.Key,out part))
                {
                    r.Item=part;
                    r.Hidden=!View.ShowObjects || !view.IsVisible(part);
                    if (layers.ContainsKey(part.Key)) r.Layer=layers[part.Key];
                }
                yield return r;
            }
            if (scope==2) yield break;
            foreach (var part in view.Items.Where(i=>!seen.Contains(i.Key)))
                yield return new AuthorRow { Item=part,Rooms=here.ToString(),Type=part.Kind,
                    Layer=layers.ContainsKey(part.Key)?layers[part.Key]:"world",Hidden=!View.ShowObjects||!view.IsVisible(part) };
        }

        void ObjectBrowser()
        {
            var bar=new WrapPanel();
            side.Children.Add(bar);
            bar.Children.Add(B("+ Add…",AddCatalog,"Add a scene object",true));
            bar.Children.Add(B("Repeat…",RepeatRooms,"Repeat selected objects in rooms"));
            if(objectTrail.Count>0) bar.Children.Add(B("←",()=>objectTrail.Pop()(),"Back to selection"));
            bar.Children.Add(B("↻",()=>{Doc.Session.Inventory.Refresh();Inspector();},"Refresh sources"));
            var scope=new ComboBox {ItemsSource=new[]{"This room","Whole map","Inactive"},SelectedIndex=objectScope,Margin=new Thickness(1)};
            var filter=Ui.Entry(objectFilter);
            filter.ToolTip="ID, type, layer, preset, recipe or file";
            var panel=Ui.Grid("* Auto","Auto Auto");
            Ui.Put(panel,filter,0,0);
            Ui.Put(panel,scope,1,0);
            side.Children.Add(panel);
            var summary=Ui.Label("",Ui.Muted);
            Ui.Put(panel,summary,0,1);
            var modes=new[]{"All","Shared","Hidden","Unresolved","Logic","Definitions"};
            var flags=new ComboBox {ItemsSource=modes,SelectedItem=objectMode,Margin=new Thickness(1)};
            Ui.Put(panel,flags,1,1);
            var list=AuthorList();
            list.Height=View.Selected.Count>0?136:235;
            side.Children.Add(list);
            var all=ObjectRows(objectScope).ToList();
            var notes=Doc.Project.Index(D).Notes.Concat(View.CurrentScene.Notes).Distinct().ToArray();
            if(notes.Length>0) side.Children.Add(B("⚠  "+notes.Length+" scene notes",()=>SourceView("Scene",string.Join("\n",notes))));
            var active=View.Selected.FirstOrDefault();
            bool changing=false;
            Action draw=()=>{
                changing=true;
                var hits=all.Where(r=>Matches(r.Search,objectFilter) &&
                    (objectMode=="All" || objectMode=="Shared" && r.Shared || objectMode=="Hidden" && r.Hidden ||
                     objectMode=="Unresolved" && r.Problem!=null || objectMode=="Definitions" && r.Definition ||
                     objectMode=="Logic" && new[]{"Bind","Node","Rule","Trigger","Action"}.Contains(r.Item.Element.Name.LocalName))).ToArray();
                summary.Text="Objects  "+hits.Length+" / "+all.Count;
                list.ItemsSource=hits;
                var hit=active==null ? null : hits.FirstOrDefault(r=>r.Item.Key==active.Key);
                if (hit!=null) {list.SelectedItem=hit;list.ScrollIntoView(hit);}
                changing=false;
            };
            filter.TextChanged+=(s,e)=>{objectFilter=filter.Text;draw();};
            flags.SelectionChanged+=(s,e)=>{objectMode=(string)flags.SelectedItem;draw();};
            scope.SelectionChanged+=(s,e)=>{objectScope=scope.SelectedIndex;Inspector();};
            draw();
            Action<bool> choose=frame=>{
                var row=list.SelectedItem as AuthorRow;
                if(row!=null && !changing) Try(()=>RevealRecord(row,frame,Keyboard.Modifiers.HasFlag(ModifierKeys.Control)));
            };
            list.SelectionChanged+=(s,e)=>{ if(!changing)choose(false); };
            list.PreviewMouseLeftButtonDown+=(s,e)=>{
                if(e.ClickCount!=2)return;
                var container=ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) as ListBoxItem;
                var entry=container==null?null:container.Content as AuthorRow;
                if(entry!=null){e.Handled=true;Try(()=>RevealRecord(entry,true));}
            };
            list.KeyDown+=(s,e)=>{if(e.Key==Key.Enter)choose(true);};
            var actions=new WrapPanel();
            actions.Children.Add(B("Logic",Logic));
            actions.Children.Add(B("Native objects",Native));
            actions.Children.Add(B("XML",()=>Xml(MapProject.Scene)));
            side.Children.Add(actions);
            if(active!=null) Section(side,"PROPERTIES");
        }

        void RememberObject()
        {
            var owner=Doc;
            var item=View.Selected.FirstOrDefault();
            var scope=objectScope;var query=objectFilter;var flags=objectMode;
            double x=owner.PanX,y=owner.PanY,z=owner.Zoom,v=right.VerticalOffset;
            bool fit=owner.AutoFit;
            objectTrail.Push(()=>{
                if(owner.Session!=Doc.Session) throw new IOException("Return to the original project first.");
                Screen(owner.Project.Screen);
                objectScope=scope;objectFilter=query;objectMode=flags;
                Doc.PanX=x;Doc.PanY=y;Doc.Zoom=z;Doc.AutoFit=fit;
                var row=item==null?null:ObjectRows(scope).FirstOrDefault(r=>r.Item.Key==item.Key);
                View.Select(row==null?null:row.Item,false);
                right.ScrollToVerticalOffset(v);
            });
        }

        void RevealRecord(AuthorRow row,bool frame,bool add=false)
        {
            if(row.Inactive){SourceView(row.Item.Source,row.Item.Element.ToString());return;}
            int number;
            if(!row.Here(Doc.Project.Screen) && int.TryParse(row.Rooms.Split('-',',',';')[0],out number) && number>0 && number<=Doc.Project.Count) Screen(number);
            if(mode!="Scene") Mode("Scene");
            View.Placement="Inspect";
            var current=View.CurrentScene.Items.FirstOrDefault(i=>i.Key==row.Item.Key);
            var selected=current??row.Item;
            if(!D.Texts.ContainsKey(selected.Source)) EnsureSource(selected.Source);
            View.Select(selected,add);
            if(!frame) return;
            Rect bounds=selected.Bounds;
            if (bounds.IsEmpty)
            {
                var point=SceneObject.Field(selected.Element,"origin")??SceneObject.Field(selected.Element,"position");
                if(point==null) {OpenObjectSource(selected);return;}
                bounds=new Rect(PreviewSpec.Pair(point),new Size(1,1));
            }
            Doc.AutoFit=false;
            Doc.Zoom=Math.Max(1,Math.Min(16,Math.Min(View.ActualWidth/(bounds.Width+70),View.ActualHeight/(bounds.Height+70))));
            Doc.PanX=(240-bounds.X-bounds.Width/2)*Doc.Zoom; Doc.PanY=(180-bounds.Y-bounds.Height/2)*Doc.Zoom;
            View.InvalidateVisual();
        }

        void LinkedObjects(CanvasObject item)
        {
            var graph=Doc.Project.Index(D);
            var row=graph.Records.FirstOrDefault(r=>r.Item.Key==item.Key);
            var links=new WrapPanel();
            side.Children.Add(links);
            liveObjectState=null;
            objectState=Ui.Label("",Ui.Muted);
            objectState.TextWrapping=TextWrapping.Wrap;
            side.Children.Add(objectState);
            SyncObjectState();
            LinkTarget(item);
            if (item.Part!=null) side.Children.Add(Ui.Label("Part · "+item.Part,Ui.Muted));
            links.Children.Add(B("XML",()=>OpenObjectSource(item),item.Source));
            links.Children.Add(B("Source",()=>OpenXml(item.Source),item.Source));
            links.Children.Add(B("Reveal",()=>RevealRecord(row??new AuthorRow{Item=item,Rooms=Doc.Project.Screen.ToString()},true)));
            if(row==null) return;
            if(row.Problem!=null) side.Children.Add(Ui.Label(row.Problem,"#FFCA72"));
            var uses=graph.Consumers(item).Where(x=>x!=row).ToArray();
            Action<AuthorRow> go=other=>{RememberObject(); RevealRecord(other,false);};
            if (uses.Length>0) links.Children.Add(B("Used by  "+uses.Length,()=>{
                var options=uses.ToDictionary(u=>u.ToString()+"  ·  "+u.Item.Key);
                string pick=Pick("Uses of "+row.Id,options.Keys);
                if (pick!=null) go(options[pick]);
            }));
            foreach(var target in graph.Records.Where(r=>r!=row && r.Item.Element.Attribute("id")!=null &&
                SceneIndex.References(item.Element,r.Id).Any()))
                links.Children.Add(B((target.Definition?"Definition · ":"→ ")+target.Id,()=>go(target),target.Item.Source));
        }

        void FindAnything()
        {
            var results=new Dictionary<string,Action>();
            foreach (var key in commands.Keys) results["Action · "+key]=()=>Run(key);
            foreach (var tool in toolKeys.Keys) results["Tool · "+tool]=()=>Tool(tool);
            if (Doc.Map)
            {
                var page=new ContentPage(this);
                foreach(var room in entries??new RoomRow[0]) results["Room · "+room]=()=>Screen(room.Number);
                foreach(var text in ReadTextUses(page)) results["Text · "+text.Caption+"  "+text.File]=()=>FollowText(page,text);
                foreach(var row in ObjectRows(1)) results["Object · "+row.Search+"  "+row.Item.Key]=()=>RevealRecord(row,true);
            }
            var choice=Pick("Find actions and project records",results.Keys);
            if(choice!=null) results[choice]();
        }
    }
}