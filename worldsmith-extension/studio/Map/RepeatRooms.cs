using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed class RepeatPlan
    {
        internal readonly Dictionary<string,string> Before=new Dictionary<string,string>(),After=new Dictionary<string,string>();
        internal readonly List<string> Preview=new List<string>();
        internal int Count;
        internal static XElement Detach(XElement source,SceneIndex graph)
        {
            var node=new XElement(source);
            var preset=(string)node.Attribute("preset");
            if(preset==null)return node;
            XElement definition;
            if(!graph.Presets.TryGetValue(preset,out definition) || definition.Name!=node.Name)throw new IOException("Missing "+preset+".");
            foreach(var attr in SceneSchema.Inherit(graph,definition).Attributes())
                if (attr.Name!="id" && node.Attribute(attr.Name)==null)node.Add(new XAttribute(attr));
            node.SetAttributeValue("preset",null);
            return node;
        }
        static readonly string[] location={"position","rect","screen","origin","offset","direction","rotation","parent","follow","transform","target","path","asset","selection","type","name","input","tags","id","preset","event","motion","signal","seed"};
        internal static void Offset(XElement e,int dx,int dy)
        {
            if (dx==0 && dy==0) return;
            foreach(var key in new[]{"position","rect","origin"})
            {
                string xy=SceneObject.Field(e,key);
                if(xy==null) continue;
                var parts=xy.Split(',');
                if(parts.Length<2)break;
                for(int i=0;i<2;i++)parts[i]=(double.Parse(parts[i],CultureInfo.InvariantCulture)+(i==0?dx:dy)).ToString(CultureInfo.InvariantCulture);
                SceneSchema.Write(e,key,string.Join(",",parts));
                return;
            }
            throw new IOException("No independent placement coordinates on "+e.Attribute("id"));
        }
        internal static IEnumerable<int> Rooms(string value,int limit)
        {
            var set=new SortedSet<int>();
            foreach (var span in value.Split(',',';'))
            {
                var parts=span.Trim().Split('-');
                if(parts.Length>2)throw new IOException("Use rooms such as 1–3,5 with a hyphen.");
                int start=Ui.Int(parts[0],1,limit);
                int last=parts.Length==2?Ui.Int(parts[1],start,limit):start;
                for(int n=start;n<=last;n++)set.Add(n);
            }
            return set;
        }
        internal static void Remap(XElement node,Dictionary<string,string> ids)
        {
            foreach(var a in ids.Keys.SelectMany(key=>SceneIndex.References(node,key)).Distinct().ToArray())
            {
                var words=Regex.Split(a.Value,"([;,])");
                for(int i=0;i<words.Length;i+=2)
                {
                    var key=ids.Keys.Where(k=>words[i]==k || words[i].StartsWith(k+".",StringComparison.Ordinal) || words[i].StartsWith(k+"/",StringComparison.Ordinal)).OrderByDescending(k=>k.Length).FirstOrDefault();
                    if(key!=null)words[i]=ids[key]+words[i].Substring(key.Length);
                }
                a.Value=string.Concat(words);
            }
        }

        internal RepeatPlan(Drawing d,SceneIndex graph,IList<CanvasObject> selected,int here,IEnumerable<int> targets,int dx,int dy,bool shared)
        {
            var rooms=targets.Where(n=>n!=here).Distinct().OrderBy(n=>n).ToArray();
            if(selected.Count==0 || rooms.Length==0)throw new IOException("Select objects and at least one other room.");
            if(graph.Notes.Any(n=>n.StartsWith("Duplicate ID") || n.Contains("include")))throw new IOException("Fix ambiguous IDs or missing includes first.");
            if((long)selected.Count*(rooms.Length+1)>4096)throw new IOException("Too many placements.");
            var files=new Dictionary<string,XDocument>();
            var used=new HashSet<string>(graph.Ids.Concat(graph.Library.Keys).Concat(graph.Presets.Keys));
            Func<string,string> free=seed=>{
                if(seed.Length>86)seed=seed.Substring(0,86);
                string key=seed;
                int i=1;
                while(!used.Add(key))key=seed+"-"+(++i);
                return key;
            };
            var copies=new List<XElement>();
            var joint=new Dictionary<string,string>();
            Func<string,XElement> open=file=>{
                if(!files.ContainsKey(file))
                {
                    Before[file]=d.Texts[file];
                    files[file]=MapProject.Parse(Before[file]);
                }
                return files[file].Root;
            };
            XElement root=open(MapProject.Scene);
            var paths=new List<string>();
            foreach(var obj in selected)
            {
                var original=obj.Element;
                var holder=original.Parent;
                if(holder==null || !graph.Active.ContainsKey(obj.Source) ||
                    !(holder.Name=="Screen" && (string)holder.Attribute("number")==here.ToString() ||
                      holder.Name=="Instances" && SceneObject.Field(original,"screen")==here.ToString()))
                    throw new IOException("Select a single-room MME placement or an instance with a screen argument. Shared groups, native records and global rules keep their existing scope.");
                if(original.Name=="Instance" && holder.Name=="Screen")throw new IOException("Move the shorthand instance to Instances first.");
                var live=open(obj.Source);
                foreach(int i in CanvasObject.Address(original))live=live.Elements().ElementAt(i);
                if(!XNode.DeepEquals(original,live))throw new IOException("Selection changed. Select again.");
                var node=Detach(original,graph);
                if(shared && node.Name!="Instance")
                {
                    var attrs=node.Attributes().Where(a=>!location.Contains(a.Name.LocalName) && !a.Value.Contains("{")).OrderBy(a=>a.Name.LocalName).ToArray();
                    if(attrs.Length==0)throw new IOException(node.Name+" has no shareable settings. Choose Independent copies.");
                    var def=new XElement(node.Name,attrs);
                    string signature=def.ToString();
                    string key;
                    if(!joint.TryGetValue(signature,out key))
                    {
                        key=free(node.Name.LocalName.ToLowerInvariant()+"-settings");
                        joint.Add(signature,key);
                        def.SetAttributeValue("id",key);
                        SceneSchema.Section(root,"Presets").Add(def);
                        Preview.Add(key+"  ·  "+string.Join(", ",attrs.Select(a=>a.Name.LocalName)));
                    }
                    attrs.Remove();
                    node.SetAttributeValue("preset",key);
                    live.ReplaceWith(new XElement(node));
                }
                if(node.Name=="Instance")
                {
                    string recipe=(string)node.Attribute("recipe");
                    if(!graph.Library.ContainsKey(recipe))throw new IOException("Unknown recipe "+recipe);
                    if(shared) Preview.Add(recipe+" · shared recipe, per-instance arguments");
                }
                copies.Add(node);paths.Add(obj.Source);
            }
            Preview.Add("Room "+here+"  ·  "+selected.Count+" originals");
            foreach(var room in rooms)
            {
                var ids=new Dictionary<string,string>();
                foreach(var attr in copies.SelectMany(c=>c.DescendantsAndSelf().Attributes("id")))
                {
                    string seed=attr.Value+"-r"+room;
                    string key=free(seed);
                    if(key!=seed)Preview.Add("ID conflict  ·  "+seed+" → "+key);
                    ids.Add(attr.Value,key);
                }
                var placed=new List<string>();
                for(int i=0;i<copies.Count;i++)
                {
                    var node=new XElement(copies[i]);
                    foreach(var attr in node.DescendantsAndSelf().Attributes("id"))attr.Value=ids[attr.Value];
                    if(node.Attribute("id")==null)node.SetAttributeValue("id",free(node.Name.LocalName+"-r"+room));
                    Remap(node,ids);
                    if(node.Name=="Instance")
                    {
                        SceneSchema.Write(node,"screen",room.ToString());
                        if(!shared)
                        {
                            string recipe=(string)node.Attribute("recipe");
                            string key=free(recipe+"-r"+room);
                            var def=new XElement(graph.Library[recipe]);
                            def.SetAttributeValue("id",key);
                            SceneSchema.Section(root,"Recipes").Add(def);
                            node.SetAttributeValue("recipe",key);
                        }
                    }
                    Offset(node,dx,dy);
                    var pos=SceneObject.Field(node,"position")??SceneObject.Field(node,"rect")??SceneObject.Field(node,"origin");
                    if(pos!=null && graph.Records.Any(r=>r.Here(room) && r.Item.Element.Name==node.Name &&
                        (SceneObject.Field(r.Item.Element,"position")??SceneObject.Field(r.Item.Element,"rect")??SceneObject.Field(r.Item.Element,"origin"))==pos))
                        Preview.Add("Possible overlap in room "+room+" at "+pos);
                    SceneSchema.Append(open(paths[i]),node,room);
                    placed.Add((string)node.Attribute("id")+"  "+pos);
                }
                Preview.Add("Room "+room+"  ·  "+string.Join("    ",placed));
            }
            Count=selected.Count*(rooms.Length+1);
            foreach(var p in files)After[p.Key]=p.Value.ToString(SaveOptions.DisableFormatting);
        }

        internal void Apply(Drawing drawing)
        {
            if(Before.Any(p=>!drawing.Texts.ContainsKey(p.Key) || drawing.Texts[p.Key]!=p.Value))throw new IOException("The source changed. Repeat the preview.");
            foreach(var p in After)drawing.Texts[p.Key]=p.Value;
        }
    }

    internal sealed partial class Shell
    {
        void RepeatRooms()
        {
            RequireMap();
            var items=View.Selected.GroupBy(o=>o.Key).Select(g=>g.First()).ToList();
            if(items.Count==0)throw new IOException("Select one or more objects in Scene first.");
            var owner=Doc;
            var input=Ui.Ask(this,"Repeat "+items.Count+" objects","Rooms","1-"+Doc.Project.Count,"Offset X","0","Offset Y","0","Settings","Independent copies|Shared settings");
            if(input==null)return;
            var graph=owner.Project.Index(D);
            var plan=new RepeatPlan(D,graph,items,Doc.Project.Screen,RepeatPlan.Rooms(input[0],Doc.Project.Count),
                Ui.Int(input[1],-480,480),Ui.Int(input[2],-360,360),input[3]=="Shared settings");
            var panel=Ui.Grid("*","Auto * Auto");
            Ui.Put(panel,Ui.Label(plan.Count+" placements  ·  "+input[3]+"   Δ "+input[1]+", "+input[2],Ui.Accent),0,0);
            var list=AuthorList();list.ItemsSource=plan.Preview;
            Ui.Put(panel,list,0,1);
            var modal=Ui.Dialog(this,"Repeat in rooms",panel,620,450);
            var row=new WrapPanel();
            row.Children.Add(B("Apply",()=>{if(owner==Doc && graph.Current(D)){Change(plan.Apply);modal.DialogResult=true;}else throw new IOException("Refresh the preview.");},"One undo step",true));
            row.Children.Add(B("Cancel",modal.Close));
            Ui.Put(panel,row,0,2);
            modal.ShowDialog();
        }

        void DefinitionPanel(CanvasObject item,SceneIndex graph)
        {
            var uses=graph.Consumers(item).ToArray();
            var draft=new XElement(item.Element);
            var fields=new StackPanel();
            side.Children.Add(Ui.Label(uses.Length+" direct uses  ·  project",Ui.Accent));
            side.Children.Add(fields);
            foreach(var a in draft.Attributes().Where(a=>a.Name!="id" && a.Name!="extends"))
            {
                fields.Children.Add(Ui.Label(a.Name.LocalName,Ui.Muted));
                var input=Ui.Entry(a.Value);
                input.TextChanged+=(s,e)=>a.Value=input.Text;
                fields.Children.Add(input);
            }
            foreach(var param in draft.Elements("Parameters").Elements("Param").Where(p=>p.Attribute("default")!=null))
            {
                fields.Children.Add(Ui.Label((string)param.Attribute("name")+" · default",Ui.Muted));
                var input=Ui.Entry((string)param.Attribute("default"));
                input.TextChanged+=(s,e)=>param.SetAttributeValue("default",input.Text);
                fields.Children.Add(input);
            }
            Action<XElement> write=value=>{
                if(!graph.Current(D))throw new IOException("Definition changed. Reopen this selection.");
                if(uses.Length!=0 && MessageBox.Show(this,string.Join("\n",uses.Select(u=>u.Item.Key+" · "+u.Id)),
                    "Change "+uses.Length+" uses?",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
                Change(d=>{
                    string next=value==null?null:(string)value.Attribute("id");
                    if(next!=null && next!=item.Id)
                    {
                        if(graph.Free(next)!=next)throw new IOException("Choose a free ID without spaces.");
                        foreach(var use in uses)
                            CanvasObject.Change(d,use.Item.Source,use.Item.Element,n=>{
                                foreach(var a in n.DescendantsAndSelf().Attributes().Where(a=>SceneIndex.IsLink(a,item.Element,item.Id)).ToList())a.Value=next;
                            });
                    }
                    item.Replace(d,value);
                });
                View.Select(null,false);
            };
            side.Children.Add(B("Apply to all",()=>write(draft)));
            side.Children.Add(B("Rename…",()=>{
                var answer=Ui.Ask(this,"Rename definition","ID",item.Id);
                if(answer==null)return;
                draft.SetAttributeValue("id",answer[0]);write(draft);
            }));
            side.Children.Add(B("Remove",()=>{
                if(uses.Length!=0)throw new IOException("Detach the listed consumers before removing this definition.");
                write(null);
            }));
        }
    }
}
