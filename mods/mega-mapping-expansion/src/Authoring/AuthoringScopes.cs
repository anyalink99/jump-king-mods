using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class PlacementCompiler
    {
        private sealed class GlobalRoom {}
        private readonly Dictionary<string,string> regions=new Dictionary<string,string>();
        private readonly Dictionary<string,XElement> clips=new Dictionary<string,XElement>();
        private int expansionBudget=32768, textBudget=4000000;
        private void Spend(int n)
        {
            if(n<0||n>expansionBudget)throw new InvalidDataException("Too many expanded scene elements");
            expansionBudget-=n;
        }
        private void ExpandRows()
        {
            var templates=root.Elements("Template").ToDictionary(t=>Take(t,"id"));
            foreach(var t in templates.Values)t.Remove();
            for(int depth=0;depth<=16;depth++){
                var pending=root.Descendants().Where(x=>x.Name=="ForEach"||x.Name=="Use"&&x.Attribute("template")!=null)
                    .Where(x=>!x.Ancestors("ForEach").Any()).ToArray();
                if(pending.Length==0)return;
                foreach(var e in pending){
                    XElement body=e;
                    if(e.Name=="Use"&&!templates.TryGetValue(Take(e,"template"),out body))throw new InvalidDataException("Unknown template");
                    var rows=e.Name=="Use"?new[]{e}:e.Elements("Data").ToArray();
                    if(rows.Length==0)throw new InvalidDataException("ForEach needs Data rows");
                    var items=body.Elements().Where(x=>x.Name!="Data").ToArray();
                    int cost=1+items.Sum(i=>i.DescendantsAndSelf().Count());
                    foreach(var row in rows){
                        Spend(cost);
                        foreach(var item in items){
                            var copy=new XElement(item);
                            foreach(var a in copy.DescendantsAndSelf().Attributes()){
                                a.Value=System.Text.RegularExpressions.Regex.Replace(a.Value,@"\$([a-zA-Z_]\w*)",m=>{
                                    var key=m.Groups[1].Value;
                                    var value=Attr(row,key,Attr(body,key,null));
                                    if(value==null&&a.Parent.Ancestors("ForEach").Any())return m.Value;
                                    if(value==null)throw new InvalidDataException("Missing template parameter "+key);
                                    if((textBudget-=value.Length)<0)throw new InvalidDataException("Expanded template text too long");
                                    return value;
                                });
                                if((textBudget-=a.Value.Length)<0)throw new InvalidDataException("Expanded template text too long");
                            }
                            e.AddBeforeSelf(copy);
                        }
                    }
                    e.Remove();
                }
            }
            throw new InvalidDataException("Recursive template or nested ForEach exceeds 16 levels");
        }
        private static string InRooms(string list,string signal)
        {
            Numbers(list).ToArray();
            var spans=list.Split(',');
            if(spans.Length>64)throw new InvalidDataException("Use at most 64 screen ranges");
            return "("+string.Join(" or ",spans.Select(s=>s.Contains("-")?"between("+signal+","+s.Replace('-',',')+")":signal+" == "+s))+")";
        }
        private static void GatePlacement(XElement e,string condition)
        {
            string key=e.Name=="Sound"?"playing":e.Name=="Sprite"||e.Name=="Text"||e.Name=="Group"?"visible":"enabled";
            var old=Take(e,key,"true");
            e.SetAttributeValue(key,"{("+condition+") and ("+old.Trim('{','}')+")}");
        }
        private void AnchorHud(XElement e)
        {
            e.SetAttributeValue("layer","hud");
            if(e.Attribute("anchor")==null)return;
            var anchor=Take(e,"anchor").ToLowerInvariant();
            if(!new[]{"center","top","bottom","left","right","topleft","topright","bottomleft","bottomright"}.Contains(anchor))
                throw new InvalidDataException("Unknown HUD anchor "+anchor);
            var offset=SceneValue.Parse(SceneValueKind.Vector2,Take(e,"offset","0,0"));
            int x=anchor.Contains("left")?0:anchor.Contains("right")?480:240;
            int y=anchor.Contains("top")?0:anchor.Contains("bottom")?360:180;
            e.SetAttributeValue("position",F(x+offset.X)+","+F(y+offset.Y));
            if(e.Name=="Sprite"&&e.Attribute("origin")==null&&AssetRoot!=null){
                var asset=root.Elements("Assets").Elements("Asset").FirstOrDefault(t=>Attr(t,"id")==Attr(e,"asset"));
                if(asset!=null&&Attr(asset,"kind","png")=="png"){
                    var size=Dimensions(Attr(asset,"path"));
                    e.SetAttributeValue("origin",F(x/480.0*size[0]/D(Attr(asset,"columns","1")))+","+F(y/360.0*size[1]/D(Attr(asset,"rows","1"))));
                }
            }
            if(e.Name=="Text"&&e.Attribute("align")==null)e.SetAttributeValue("align",x==0?"left":x==480?"right":"center");
        }
        private void ExpandScopes()
        {
            foreach(var box in root.Elements().Where(e=>e.Name=="Global"||e.Name=="HUD"||e.Name=="Region").ToArray()){
                if(box.Name=="Region"){
                    string key=Take(box,"id"),list=Take(box,"screens");
                    string inside=InRooms(list,"player.screen");regions.Add(key,inside);
                    foreach(var child in box.Elements())GatePlacement(child,inside);
                }
                if(box.Name=="HUD")foreach(var e in box.Descendants().Where(x=>x.Name=="Sprite"||x.Name=="Text"))AnchorHud(e);
                box.Name="Screen";box.SetAttributeValue("number",0);box.AddAnnotation(new GlobalRoom());
            }
        }
        private void ExpandStates()
        {
            foreach(var obj in root.Descendants("Object").Where(x=>x.Elements("State").Any()).ToArray()){
                var key=Attr(obj,"id");
                if(key=="")throw new InvalidDataException("Stateful object needs an id");
                var machine=E("RoomState","id",key,"scope",Take(obj,"scope","Attempt"));
                machine.SetAttributeValue("initial",Take(obj,"initial",InitialState(obj)));
                foreach(var state in obj.Elements("State").ToArray()){
                    string name=Take(state,"name",Take(state,"id",""));
                    if(name=="")throw new InvalidDataException("Missing state name");
                    var next=E("State","id",name);machine.Add(next);
                    foreach(var part in state.Elements().ToArray()){
                        if(part.Name=="Enter"||part.Name=="Exit"||part.Name=="Transition"){next.Add(part);continue;}
                        if(part.Name=="Collision"){
                            var entry=next.Element("Enter");if(entry==null){entry=new XElement("Enter");next.Add(entry);}
                            entry.Add(E(bool.Parse(Take(part,"enabled"))?"MaterialEnable":"MaterialDisable","target",Take(part,"target",key)));
                            continue;
                        }
                        GatePlacement(part,key+".state == '"+name+"'");
                        part.Remove();obj.Add(part);
                    }
                    state.Remove();
                }
                foreach(var t in obj.Elements("Transition").ToArray()){
                    string from=Take(t,"from");var src=machine.Elements().SingleOrDefault(x=>Attr(x,"id")==from);
                    if(src==null)throw new InvalidDataException("Unknown transition source "+from);
                    t.Remove();src.Add(t);
                }
                root.Add(machine);
            }
        }
        private static string InitialState(XElement obj){var s=obj.Element("State");return Attr(s,"name",Attr(s,"id"));}
        private void ExpandAuthoring()
        {
            ExpandRows();
            foreach(var sound in root.Descendants("PlaySound").Where(x=>x.Attribute("asset")!=null))
                sound.SetAttributeValue("path",Take(sound,"asset"));
            foreach(var particle in root.Descendants("Particles").Where(x=>x.Parent.Name=="Region"||x.Parent.Name=="Global"))
                particle.Name="Emitter";
            foreach(var sound in root.Descendants("AmbientSound").Where(x=>x.Parent.Name=="Region"||x.Parent.Name=="Global")){
                sound.Name="Sound";sound.SetAttributeValue("path",Take(sound,"asset"));sound.SetAttributeValue("loop","true");
                sound.SetAttributeValue("bus","Ambience");sound.SetAttributeValue("spatial","global");sound.SetAttributeValue("playing","true");
            }
            ExpandAssets();
            foreach(var clip in root.Elements("Animation").ToArray()){clips.Add(Take(clip,"id"),clip);clip.Remove();}
            ExpandStates();
            ExpandScopes();
            ExpandNotifications();
            ExpandClips();
            ExpandHandlers();
        }
    }
}
