using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class PlacementCompiler
    {
        private readonly XElement root;
        private readonly Dictionary<string,XElement> presets=new Dictionary<string,XElement>(StringComparer.Ordinal);
        private int count;
        private string id,screen;
        internal sealed class Location { internal string Path;internal int Line; }
        private readonly ComponentRegistry registry;
        private readonly Location[] locations;
        internal PlacementCompiler(XElement source,ComponentRegistry descriptors,Location[] origins){root=source;registry=descriptors;locations=origins;}
        private static string Take(XElement e,string key,string fallback=null)
        {
            var a=e.Attribute(key);
            if(a==null){if(fallback==null)throw new InvalidDataException(e.Name+" needs "+key);return fallback;}
            a.Remove();return a.Value;
        }
        private static void Empty(XElement e)
        {
            if(e.HasAttributes||e.HasElements||!string.IsNullOrWhiteSpace(e.Value))
                throw new InvalidDataException(e.Name+": unexpected "+(e.HasAttributes?e.FirstAttribute.ToString():"content"));
        }
        private static string F(double value){return value.ToString("R",CultureInfo.InvariantCulture);}
        private static double D(string text){return SceneValue.Parse(SceneValueKind.Number,text).X;}
        private XElement Section(string name)
        {
            var section=root.Element(name);if(section==null){section=new XElement(name);root.Add(section);}return section;
        }
        private static IEnumerable<int> Numbers(string list)
        {
            var seen=new HashSet<int>();
            foreach(string item in list.Split(',')){
                string[] span=item.Split('-');int a,b;
                if(span.Length>2||!int.TryParse(span[0],out a)||!int.TryParse(span.Last(),out b)||a<1||b<a||b>4096)
                    throw new InvalidDataException("Expected screen numbers in 1..4096, for example 1-3,7");
                for(int n=a;n<=b;n++){if(!seen.Add(n))throw new InvalidDataException("Repeated screen "+n);yield return n;}
            }
        }
        private void Inherit(XElement e,string key,int depth)
        {
            XElement preset;
            if(depth>16||(!presets.TryGetValue(key,out preset)&&!Defaults.TryGetValue(key,out preset))||preset.Name!=e.Name)throw new InvalidDataException(e.Name+": missing, mismatched or cyclic preset "+key);
            foreach(var a in preset.Attributes())if(a.Name!="extends"&&e.Attribute(a.Name)==null)e.Add(new XAttribute(a));
            if(preset.Attribute("extends")!=null)Inherit(e,(string)preset.Attribute("extends"),depth+1);
        }
        internal void Expand()
        {
            foreach(var block in root.Elements("Presets").ToArray()){
                if(block.HasAttributes)throw new InvalidDataException("Presets takes no attributes");
                foreach(var e in block.Elements()){
                    string name=Take(e,"id");
                    if(e.HasElements||presets.ContainsKey(name))throw new InvalidDataException("Expected a unique, flat preset: "+name);
                    presets.Add(name,e);
                }
                block.Remove();
            }
            foreach(var p in presets)Inherit(new XElement(p.Value.Name),p.Key,0);
            ExpandAuthoring();
            ExpandTemplates();
            PrepareSyntax();
            int sourceIndex=0;
            foreach(var group in root.Elements().Where(e=>e.Name=="Screen"||e.Name=="Screens").ToArray()){
                bool repeat=group.Name=="Screens";
                var roomList=Take(group,repeat?"numbers":"number");
                var numbers=!repeat&&group.Annotation<GlobalRoom>()!=null?new[]{0}:Numbers(roomList).ToArray();
                if(group.HasAttributes||!repeat&&numbers.Length!=1)throw new InvalidDataException("Use Screen number or Screens numbers");
                var children=group.Elements().ToArray();
                foreach(int n in numbers){
                    screen=n.ToString(CultureInfo.InvariantCulture);
                    for(int i=0;i<children.Length;i++){
                        var raw=children[i];var origin=sourceIndex+i<locations.Length?locations[sourceIndex+i]:null;
                        if(++count>4096)throw new InvalidDataException("Scene exceeds 4096 placements");
                        id=(string)raw.Attribute("id")??raw.Name.LocalName;
                        try{
                        var e=new XElement(raw);
                        if(e.Attribute("preset")!=null)Inherit(e,Take(e,"preset"),0);
                        id=Take(e,"id","placement"+count)+(repeat?".s"+screen:"");
                        foreach(var a in e.DescendantsAndSelf().Attributes())a.Value=a.Value.Replace("{screen}",screen);
                        if(e.Attribute("screen")!=null)throw new InvalidDataException(id+": the enclosing Screen supplies screen");
                        ExpandObject(e,"",0);
                        }catch(InvalidDataException ex){throw new InvalidDataException((origin==null?"":origin.Path+"("+origin.Line+"): ")+"Screen "+screen+", "+id+": "+ex.Message,ex);}
                    }
                }
                sourceIndex+=children.Length;group.Remove();
            }
            ExpandTimelines();
            foreach(var timeline in root.Elements("Timeline").ToArray()){
                var tree=new XElement("Tree",timeline.Attributes());
                var sequence=new XElement("Node",new XAttribute("op","sequence"));
                foreach(var step in timeline.Elements()){
                    if(step.Name=="Wait")sequence.Add(new XElement("Node",new XAttribute("op","wait"),step.Attributes()));
                    else if(step.Name=="Action")sequence.Add(new XElement("Node",new XAttribute("op","action"),new XElement(step)));
                    else throw new InvalidDataException("Timeline accepts Wait and Action");
                }
                tree.Add(sequence);Section("Trees").Add(tree);timeline.Remove();
            }
            foreach(var instance in root.Descendants("Instance").ToArray())
                foreach(var a in instance.Attributes().Where(a=>a.Name!="recipe"&&a.Name!="id").ToArray()){
                    instance.Add(new XElement("Arg",new XAttribute("name",a.Name.LocalName),new XAttribute("value",a.Value)));a.Remove();
                }
        }
        private XElement Part(string key,string kind,params string[] pairs)
        {
            var part=new XElement("Component",new XAttribute("id",key),new XAttribute("kind",kind));Section("Components").Add(part);
            for(int i=0;i<pairs.Length;i+=2)Field(part,pairs[i],pairs[i+1]);
            return part;
        }
        private static void Field(XElement part,string name,string value)
        {part.Add(new XElement("Value",new XAttribute("name",name),new XAttribute("value",value)));}
        private string Node(string key,string op,params string[] pairs)
        {
            key=id+"."+key;
            var node=new XElement("Node",new XAttribute("id",key),new XAttribute("op",op));
            for(int i=0;i<pairs.Length;i+=2)node.Add(new XAttribute(pairs[i],pairs[i+1]));
            Section("Graph").Add(node);return key;
        }
        private void Bind(string source,string target)
        {Section("Bindings").Add(new XElement("Bind",new XAttribute("id",target.Replace('/','.')+".bind"),new XAttribute("source",source),new XAttribute("target",target)));}
        private string Here()
        {
            var current=Node("current","input","source","camera.screen");
            return Node("here","equal","inputs",current+";"+Node("room","constant","value",screen,"kind","Integer"));
        }
        private string Pose(XElement e,string name)
        {
            var t=Part(name,"transform","screen",screen,"position",Take(e,"position","0,0"));
            if(e.Attribute("follow")!=null){
                string anchor=AnchorShortcut(e,Take(e,"follow"));
                if(anchor=="actor:player")anchor="actor:player.center";
                if(e.Attribute("parallax")!=null)throw new InvalidDataException("A placement cannot use both follow and parallax");
                var options=new[]{"anchor","inheritFacing","inheritScale","inheritRotation","followDelay","followSmoothing","orientToMotion"};
                if(SceneProgram.SceneryToken(anchor)||options.Any(k=>e.Attribute(k)!=null)||(string)e.Attribute("direction")=="motion"||e.Name!="Sound"&&e.Attribute("smoothing")!=null){
                    Field(t,"attachment",anchor);
                    if(e.Attribute("offset")!=null)t.Elements().First(v=>(string)v.Attribute("name")=="position").SetAttributeValue("value",Take(e,"offset"));
                    foreach(string k in options)if(e.Attribute(k)!=null)Field(t,k,Take(e,k));
                    if(e.Name!="Sound"&&e.Attribute("smoothing")!=null)Field(t,"followSmoothing",Take(e,"smoothing"));
                    if((string)e.Attribute("direction")=="motion"){Take(e,"direction");Field(t,"orientToMotion","true");}
                }else{
                string source;
                if(anchor.StartsWith("actor:player.",StringComparison.Ordinal))source=anchor.Substring(6);
                else if(anchor.StartsWith("prop:",StringComparison.Ordinal)||anchor.StartsWith("npc:",StringComparison.Ordinal))source=anchor.Substring(anchor.IndexOf(':')+1)+".position";
                else if(SceneProgram.TargetToken(anchor)){
                    source=anchor+".position";
                    Field(t,"visible","false");
                    Bind(Node(name+".available","input","source",anchor+".present"),name+"/visible");
                }
                else throw new InvalidDataException("Unknown follow anchor "+anchor);
                string pos=Node(name+".anchor","input","source",source);
                if(e.Attribute("offset")!=null)pos=Node(name+".shift","add","inputs",pos+";"+Node(name+".offset","constant","kind","Vector2","value",Take(e,"offset"),"units","px"));
                Bind(pos,name+"/position");
                }
            }
            if(e.Attribute("parallax")!=null){
                if(t.Elements().Any(v=>(string)v.Attribute("name")=="position")&&Section("Bindings").Elements().Any(v=>(string)v.Attribute("target")==name+"/position"))
                    throw new InvalidDataException("A placement cannot use both follow and parallax");
                var basis=Node(name+".base","constant","kind","Vector2","value",(string)t.Elements().First(v=>(string)v.Attribute("name")=="position").Attribute("value"),"units","px");
                var eye=Node(name+".eye","input","source","camera.center");
                var delta=Node(name+".delta","subtract","inputs",eye+";"+Node(name+".center","constant","kind","Vector2","value","240,180","units","px"));
                var shift=Node(name+".movement","multiply","inputs",delta+";"+Node(name+".ratio","constant","kind","Vector2","value",Take(e,"parallax")),"units","px");
                Bind(Node(name+".position","add","inputs",basis+";"+shift),name+"/position");
            }
            var angle=Take(e,"direction",Take(e,"rotation","0"));
            if(angle=="player.facing"){
                string left=Node(name+".facing","input","source","player.facingLeft");
                string a=Node(name+".west","constant","value","180","units","degrees"),b=Node(name+".east","constant","value","0","units","degrees");
                Bind(Node(name+".aim","select","inputs",left+";"+a+";"+b),name+"/rotation");
            }else Field(t,"rotation",angle);
            if(e.Name=="Text"&&e.Attribute("visible")!=null)Field(t,"visible",Take(e,"visible"));
            if(e.Attribute("scale")!=null)Field(t,"scale",Take(e,"scale"));
            return name;
        }
        private void Place(XElement e)
        {
            string kind=e.Name.LocalName;
            if(kind=="Flashlight"){Darkness(e,true);return;}
            if(e.Name=="Instance"){
                e.SetAttributeValue("id",id);e.SetAttributeValue("screen",screen);Section("Instances").Add(e);return;
            }
            if(kind=="Collectible"||kind=="Prompt"||kind=="AudioZone"){Region(e,kind);return;}
            if(kind=="SurfaceSound"||kind=="Footprints"){SurfaceResponse(e);return;}
            if(kind=="Outline"){Outline(e);return;}
            if(kind=="Mirror"){Mirror(e);return;}
            if(kind=="Darkness"){Darkness(e,false);return;}
            if(kind=="Water"||kind=="Puddle"){Water(e);return;}
            XElement part;
            switch(kind){
                case "Npc":case "Appearance":case "Mixer":case "Layer":case "Clock":case "Item":case "Weather":case "Wall":case "Prop":case "ScrollingImage":case "Camera":case "View":
                    part=Part(id,kind=="Wall"?"hiddenWall":char.ToLowerInvariant(kind[0])+kind.Substring(1),"screen",screen);
                    if(kind=="Wall"&&e.Attribute("mode")==null&&e.Attributes().Any(a=>new[]{"revealBy","closedTexture","openTexture","revealed"}.Contains(a.Name.LocalName)))Field(part,"mode","manual");
                    if((kind=="Wall"||kind=="Prop"||kind=="ScrollingImage")&&e.Attribute("position")!=null&&e.Attribute("matchPosition")==null)Field(part,"matchPosition","true");
                    break;
                case "Light":case "Sound":case "Sprite":case "Emitter":case "Text":case "Sensor":case "Receiver":case "Mesh":
                    part=Part(id,kind=="Sound"?"audio":kind.ToLowerInvariant(),"transform",Pose(e,id+".pose"));
                    if(kind=="Sound"&&e.Attribute("spatial")==null)Field(part,"spatial","stereo");
                    break;
                default:throw new InvalidDataException("Unknown placement "+e.Name);
            }
            if(e.Attribute("tags")!=null)part.SetAttributeValue("tags",Take(e,"tags"));
            var descriptor=registry.Require((string)part.Attribute("kind"));
            foreach(var a in e.Attributes().ToArray()){
                string key=a.Name.LocalName;
                var field=descriptor.Fields.FirstOrDefault(f=>f.Name==key);
                if(field==null)throw new InvalidDataException("Unknown "+kind+" field "+key);
                if(!a.Value.Contains("{")&&!a.Value.StartsWith("@",StringComparison.Ordinal)&&field.Reference==ReferenceKind.None)field.Parse(a.Value);
                Field(part,key,Take(e,key));
            }
            Empty(e);
        }
        private static double[] Rect(XElement e)
        {
            var r=Take(e,"rect").Split(',').Select(D).ToArray();
            if(r.Length!=4||r[2]<=0||r[3]<=0)throw new InvalidDataException("Use rect=x,y,width,height");
            return r;
        }
        private static string Box(double[] r)
        {
            string left=F(r[0]),right=F(r[0]+r[2]),top=F(r[1]),bottom=F(r[1]+r[3]);
            return left+","+top+";"+right+","+top+";"+right+","+bottom+";"+left+","+bottom;
        }
        private void Mirror(XElement e)
        {
            var r=Rect(e);var shift=SceneValue.Parse(SceneValueKind.Vector2,Take(e,"offset","0,0"));
            Part(id+".pose","transform","screen",screen);
            Part(id+".image","capture","stage","background","selection",Take(e,"selection","actor:player"),"exclude",Take(e,"exclude",""),"enabled","false");
            Bind(Here(),id+".image/enabled");
            Part(id+".glass","material","capture",id+".image","color",Take(e,"color","#cbe8ee"),"opacity",Take(e,"opacity",".62"),
                "uvScale",F(r[2]/480)+","+F(r[3]/360),"uvOffset",F((r[0]-shift.X)/480)+","+F((r[1]-shift.Y)/360));
            Part(id,"mesh","transform",id+".pose","material",id+".glass","geometry","polygon","outline",Box(r),"layer",Take(e,"layer","world"),"z",Take(e,"z","0"));
            Empty(e);
        }
    }
}
