using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        string AssetChoice(string key)
        {
            var graph=Doc.Project.Index(D);
            var choices=new Dictionary<string,string>();
            if(key=="asset" || key=="surface" || key=="overlay")
            {
                foreach(var asset in graph.Records.Where(r=>r.Item.Element.Name=="Asset"))
                    choices[asset.Id]=(string)asset.Item.Element.Attribute("path");
                foreach(var file in Files.Sources(Doc.Project.Root).Where(p=>p.EndsWith(".png",StringComparison.OrdinalIgnoreCase)))
                {
                    var path=Files.Relative(Doc.Project.Root,file).Replace('\\','/');
                    if(!choices.ContainsKey(path))choices[path]=path;
                }
            }
            else if(key=="type")
            {
                foreach(var prop in View.CurrentScene.Items.Where(r=>r.Element.Name=="PropData"))
                    choices[prop.Id]="props/textures/"+prop.Id+".png";
            }
            else
            {
                foreach(var path in Files.Sources(Doc.Project.Root).Where(p=>new[]{".wav",".xnb",".mp3"}.Contains(Path.GetExtension(p).ToLowerInvariant())))
                {
                    var local=Files.Relative(Doc.Project.Root,path).Replace('\\','/');
                    choices[local]=local;
                }
            }
            var list=AuthorList();
            var box=Ui.Grid("* *","Auto * Auto");
            var filter=Ui.Entry("");
            Ui.Put(box,filter,0,0,2);
            Ui.Put(box,list,0,1);
            var preview=new Image{Stretch=Stretch.Uniform};
            Ui.Put(box,preview,1,1);
            var actions=new WrapPanel();
            Ui.Put(box,actions,0,2,2);
            var dialog=Ui.Dialog(this,"Choose "+key,box,570,390);
            var label=Ui.Label("",Ui.Muted);
            var audio=new MediaPlayer();
            var textures=new PreviewTextures();
            string selected=null;
            Action draw=()=>{
                list.ItemsSource=choices.Keys.Where(k=>Matches(k+" "+choices[k],filter.Text)).ToArray();
                if (list.Items.Count>0)list.SelectedIndex=0;
            };
            filter.TextChanged+=(s,e)=>draw();
            list.SelectionChanged+=(s,e)=>{
                selected=list.SelectedItem as string;
                audio.Close();preview.Source=null;
                if(selected==null)return;
                string path=choices[selected]??"";
                label.Text=path;
                try
                {
                    if(path.EndsWith(".png",StringComparison.OrdinalIgnoreCase))
                        preview.Source=textures.Sheet(Doc,Doc.Project.FileAt(path),0xffffff,Asset);
                }
                catch(Exception ex){label.Text=ex.Message;}
            };
            actions.Children.Add(B("Choose",()=>{if(selected!=null)dialog.DialogResult=true;}));
            if(key=="path")actions.Children.Add(B("▶",()=>{
                if(selected==null)return;
                if(selected.EndsWith(".xnb",StringComparison.OrdinalIgnoreCase))throw new IOException("Preview compiled audio in Play.");
                audio.Open(new Uri(Doc.Project.FileAt(selected)));audio.Play();
            }));
            actions.Children.Add(B("Assets…",()=>{dialog.Close();BrowseAssets(key=="type"?"props/textures/":"");}));
            actions.Children.Add(label);
            list.MouseDoubleClick+=(s,e)=>{if(selected!=null)dialog.DialogResult=true;};
            draw();
            try{return dialog.ShowDialog()==true?selected:null;}
            finally{audio.Close();}
        }

        string SlotChoice(Slot slot,string current)
        {
            var name=slot.Name;
            if(name=="asset" || name=="surface" || name=="overlay" || name=="path" || name=="type")return AssetChoice(name);
            if(slot.Kind=="Boolean") return current=="true"?"false":"true";
            if(slot.Kind=="Color")
            {
                var picks=D.Palette.Select(v=>"#"+Ui.Hex(v).TrimStart('#')).Concat(new[]{"#ffffff","#000000","#fff9a6"}).Distinct();
                return Pick("Palette · or type a hex color",picks);
            }
            if(slot.Kind=="Vector2")
            {
                var xy=current.Split(',');
                var input=Ui.Ask(this,name,"X",xy[0],"Y",xy.Length>1?xy[1]:"0");
                return input==null?null:string.Join(",",input);
            }
            if(name=="layer") return Pick("Layer",new[]{"background","world","surface","foreground","overlay"});
            var graph=Doc.Project.Index(D);
            var options=graph.Records.Where(r=>r.Item.Element.Attribute("id")!=null).Select(r=>r.Id);
            if(name=="target") options=options.SelectMany(n=>new[]{n,n+"/position",n+"/intensity",n+"/opacity"});
            return Pick(name,new[]{"actor:player","actor:player.feet","player.center","player.position","camera.center","collision:*"}.Concat(options).Distinct());
        }

        void SlotControl(Panel parent,SceneSchema schema,XElement draft,Slot slot)
        {
            var header=new WrapPanel();
            string label=slot.Name+" "+slot.Unit;
            string range=slot.Min==null && slot.Max==null?"":"   "+slot.Min+" … "+slot.Max;
            var caption=Ui.Label(label,Ui.Text);
            caption.ToolTip=slot.Kind+range;
            header.Children.Add(caption);
            var state=Ui.Label("",Ui.Muted,11);
            header.Children.Add(state);
            parent.Children.Add(header);
            var row=Ui.Grid("* Auto Auto","Auto");
            var input=Ui.Entry(schema.Read(draft,slot));
            input.ToolTip=slot.Kind+range+(slot.Default!=null?"  ·  Default "+slot.Default:"");
            Ui.Put(row,input,0,0);
            bool resetting=false;
            Action refresh=()=>{
                bool explicitValue=SceneObject.Field(draft,slot.Name)!=null;
                state.Text=(slot.Default==null?"Required":explicitValue?"Override":"Inherited")+range;
                try{slot.Check(input.Text);input.Foreground=Ui.Brush(Ui.Text);}
                catch(IOException ex){input.Foreground=Ui.Brush("#FF987A");input.ToolTip=ex.Message;}
            };
            input.TextChanged+=(s,e)=>{if(!resetting)SceneSchema.Write(draft,slot.Name,input.Text);refresh();};
            if(slot.Kind=="Color" || slot.Kind=="Boolean" || slot.Kind=="Vector2" ||
               new[]{"asset","surface","overlay","path","target","type","source","signal","selection","occluders","layer","follow"}.Contains(slot.Name))
                Ui.Put(row,B("…",()=>{var value=SlotChoice(slot,input.Text);if(value!=null)input.Text=value;},"Choose "+slot.Name),1,0);
            if(slot.Default!=null)Ui.Put(row,B("↺",()=>{
                resetting=true;SceneSchema.Write(draft,slot.Name,null);input.Text=slot.Default;resetting=false;refresh();
            },"Restore "+slot.Default),2,0);
            parent.Children.Add(row);
            refresh();
        }

        bool SlotDialog(SceneSchema schema,XElement draft,Slot[] slots)
        {
            var body=Ui.Grid("*","* Auto");
            var panel=new StackPanel();
            Ui.Put(body,Ui.Scroll(panel),0,0);
            var window=Ui.Dialog(this,schema.Key,body,425,340);
            foreach(var field in slots)SlotControl(panel,schema,draft,field);
            var bar=new WrapPanel();
            bar.Children.Add(B("Continue",()=>{
                foreach(var slot in slots)slot.Check(schema.Read(draft,slot));
                window.DialogResult=true;
            }));
            bar.Children.Add(B("Cancel",window.Close));
            Ui.Put(body,bar,0,1);
            return window.ShowDialog()==true;
        }

        XElement PropertyDraft(CanvasObject item)
        {
            var drafts=Doc.Session.ObjectDrafts;
            Tuple<XElement,XElement> old;
            if(drafts.TryGetValue(item.Key,out old) && XNode.DeepEquals(old.Item1,item.Element))return old.Item2;
            if(drafts.Count>=128)foreach(var key in drafts.Where(p=>XNode.DeepEquals(p.Value.Item1,p.Value.Item2)).Select(p=>p.Key).ToList())drafts.Remove(key);
            var draft=new XElement(item.Element);
            drafts[item.Key]=Tuple.Create(new XElement(item.Element),draft);
            return draft;
        }

        bool SchemaProperties(CanvasObject item)
        {
            var node=item.Element;
            var graph=Doc.Project.Index(D);
            if (SceneIndex.IsDefinition(node))
            {
                DefinitionPanel(item,graph);
                return true;
            }
            var name=(string)node.Attribute("recipe")??(string)node.Attribute("preset");
            if(name==null)return false;
            var schema=SceneSchema.All(graph).FirstOrDefault(c=>!c.Basic && c.Id==name && c.Recipe==(node.Name=="Instance"));
            if(schema==null)return false;
            var actions=new WrapPanel();
            side.Children.Add(actions);
            actions.Children.Add(B(schema.Key,()=>SourceView(schema.Key,schema.Definition.ToString()),schema.Source??"Read-only built-in"));
            if(!schema.Project)actions.Children.Add(B("Copy to project",()=>CopyDefinition(schema)));
            if(!schema.Recipe)actions.Children.Add(B("Make local",()=>Change(d=>item.Replace(d,RepeatPlan.Detach(node,graph)))));
            else actions.Children.Add(B("Make local",()=>LocalInstance(item,schema)));
            foreach(var export in schema.Definition.Elements("Exports").Elements("Export"))
            {
                var key=item.Id+"."+(string)export.Attribute("id");
                side.Children.Add(B(key,()=>Clipboard.SetText(key),"Copy export  ·  "+(string)export.Attribute("target")));
            }
            foreach(var bind in graph.Records.Where(r=>r.Item.Element.Name=="Bind" &&
                SceneIndex.References(r.Item.Element,item.Id).Any()))
            {
                var binding=bind;
                side.Children.Add(B("Bound · "+(string)binding.Item.Element.Attribute("target"),()=>{
                    RememberObject();RevealRecord(binding,false);
                },(string)binding.Item.Element.Attribute("source")??""));
            }
            foreach(var bind in schema.Definition.Descendants("Bind"))
                side.Children.Add(B("↗ "+(string)bind.Attribute("target"),()=>SourceView("Binding",bind.ToString()),(string)bind.Attribute("source")??""));
            var draft=PropertyDraft(item);
            var original=D.Texts[item.Source];
            var controls=new WrapPanel();
            side.Children.Add(controls);
            controls.Children.Add(B("Apply",()=>{
                if(!D.Texts.ContainsKey(item.Source) || D.Texts[item.Source]!=original)throw new IOException("The source changed. Reselect the object.");
                try {schema.Validate(draft);}
                catch(IOException)
                {
                    var first=side.Children.OfType<Grid>().SelectMany(g=>g.Children.OfType<TextBox>()).FirstOrDefault(t=>t.Foreground==Ui.Brush("#FF987A"));
                    if(first!=null){first.BringIntoView();first.Focus();first.SelectAll();}
                    throw;
                }
                if(!XNode.DeepEquals(node,draft))Change(d=>{
                    var copy=new XElement(draft);
                    var scene=MapProject.Parse(d.Texts[MapProject.Scene]);
                    if(RegisterImages(graph,scene.Root,copy))d.Texts[MapProject.Scene]=scene.ToString(SaveOptions.DisableFormatting);
                    item.Replace(d,copy);
                });
            },"Apply as one draft edit",true));
            controls.Children.Add(B("Remove",()=>{
                if(graph.Uses(item.Id).Any())throw new IOException("Review Used by before removing an object with consumers.");
                Change(d=>item.Replace(d,null));View.Select(null,false);
            }));
            foreach(var slot in schema.Slots)
            {
                if(slot.Name=="screen" && node.Parent!=null && (node.Parent.Name=="Screen" || node.Parent.Name=="Screens"))continue;
                SlotControl(side,schema,draft,slot);
            }
            foreach(var extra in node.Attributes().Where(a=>a.Name!="id" && a.Name!="preset" && a.Name!="recipe" && schema.Slots.All(p=>p.Name!=a.Name.LocalName)))
                SlotControl(side,schema,draft,new Slot{Name=extra.Name.LocalName,Kind="Text"});
            return true;
        }

        bool RegisterImages(SceneIndex graph,XElement root,XElement item)
        {
            bool added=false;
            foreach(string name in new[]{"asset","surface","overlay"})
            {
                string path=SceneObject.Field(item,name);
                if(path==null || !path.EndsWith(".png",StringComparison.OrdinalIgnoreCase) || graph.Ids.Contains(path))continue;
                string file=Doc.Project.FileAt(path);
                if(!File.Exists(file) && PreviewTextures.Staged(Doc,file)==null)throw new IOException("Missing image "+path);
                var existing=graph.Records.Where(r=>r.Item.Element.Name=="Asset").Select(r=>r.Item.Element)
                    .Concat(root.Elements("Assets").Elements("Asset")).FirstOrDefault(a=>(string)a.Attribute("path")==path);
                string key=existing==null?null:(string)existing.Attribute("id");
                if(key==null)
                {
                    string seed=Path.GetFileNameWithoutExtension(path)+"-art";
                    key=graph.Free(seed);
                    int n=1;
                    while(root.Descendants().Attributes("id").Any(a=>a.Value==key) || key==(string)item.Attribute("id"))key=graph.Free(seed+"-"+(++n));
                    SceneSchema.Section(root,"Assets").Add(new XElement("Asset",new XAttribute("id",key),new XAttribute("path",path)));
                    added=true;
                }
                SceneSchema.Write(item,name,key);
            }
            return added;
        }

        void LocalInstance(CanvasObject item,SceneSchema schema)
        {
            var graph=Doc.Project.Index(D);
            var key=graph.Free(schema.Id+"-local");
            var recipe=new XElement(schema.Definition);recipe.SetAttributeValue("id",key);
            Change(d=>{
                CanvasObject.Change(d,item.Source,item.Element,e=>e.SetAttributeValue("recipe",key));
                var xml=MapProject.Parse(d.Texts[MapProject.Scene]);
                SceneSchema.Section(xml.Root,"Recipes").Add(recipe);
                d.Texts[MapProject.Scene]=xml.ToString(SaveOptions.DisableFormatting);
            });
        }
    }
}