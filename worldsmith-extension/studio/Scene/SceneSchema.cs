using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Xml.Linq;
using System.Text.RegularExpressions;

namespace WorldsmithExtension.Studio
{
    internal sealed class Slot
    {
        internal string Name,Kind,Default,Min,Max;
        internal string Unit
        {
            get
            {
                if (Kind=="Vector2" || Name=="radius") return "px";
                if (Name=="period" || Name=="lifetime" || Name.StartsWith("fade")) return "s";
                return Name=="cone" || Name=="direction"?"°":"";
            }
        }
        internal void Check(string value)
        {
            if (value==null || value.Length==0 && Default==null) throw new IOException("Supply "+Name+".");
            if (value.StartsWith("{") && value.EndsWith("}")) return;
            if (Kind=="Boolean" && value!="true" && value!="false") throw new IOException(Name+" needs true or false.");
            if (Kind=="Color" && !Regex.IsMatch(value,"^#[a-fA-F0-9]{6}([a-fA-F0-9]{2})?$")) throw new IOException("Enter a hex color for "+Name+".");
            if (Kind=="Outline")
            {
                var polygon=value.Split(';');
                if(polygon.Length<3) throw new IOException("Draw at least three vertices.");
                foreach (var vertex in polygon) new Slot{Name=Name,Kind="Vector2"}.Check(vertex);
            }
            if (Kind!="Vector2" && Kind!="Number" && Kind!="Integer" && Kind!="Rect") return;
            var parts=value.Split(',');
            if (parts.Length!=(Kind=="Vector2"?2:Kind=="Rect"?4:1)) throw new IOException("Check the coordinates in "+Name+".");
            double n;
            foreach(var part in parts)
            {
                if (!Double.TryParse(part,NumberStyles.Float,CultureInfo.InvariantCulture,out n) || Double.IsNaN(n) || Double.IsInfinity(n)
                    || Kind=="Integer" && n!=Math.Truncate(n)
                    || Min!=null && n<Double.Parse(Min,CultureInfo.InvariantCulture) || Max!=null && n>Double.Parse(Max,CultureInfo.InvariantCulture))
                    throw new IOException("Check "+Name+"  "+Kind+"  "+Min+"…"+Max);
            }
        }
    }

    internal sealed class SceneSchema
    {
        internal string Id,Source,Kind,Anchor,Extent;
        internal XElement Definition;
        internal bool Basic,Recipe;
        internal readonly List<Slot> Slots=new List<Slot>();
        internal readonly List<string> Candidates=new List<string>();
        internal bool Polygon { get {return Slots.Any(p=>p.Name=="outline" && p.Kind=="Outline");} }
        internal bool Spatial {get{return Anchor!=null || Polygon;}}
        internal bool Project {get{return Source!=null;}}
        internal string Key {get{return (Basic?"Tool":Recipe?"Recipe":"Preset")+" · "+Id;}}
        internal string Description
        {
            get
            {
                string kind=Recipe ? string.Join(", ",Definition.Descendants("Component").Attributes("kind").Select(a=>a.Value).Distinct()) : Kind;
                return Id.Replace('-',' ')+"  ·  "+kind+"  ·  "+(Basic?"drag in room":Polygon?"draw polygon":Extent!=null || Anchor=="rect"?"draw region":Spatial?"pick position":"settings");
            }
        }
        public override string ToString(){return Key+(Project?"   / Project":"");}
        internal static IEnumerable<SceneSchema> All(SceneIndex graph)
        {
            foreach(var tool in new[]{"Prop","Light","Sound","Mirror","Water","Puddle","Zone","Sensor","Darkness","Camera"})
                yield return new SceneSchema{Id=tool,Kind=tool,Basic=true};
            foreach(var pair in graph.Presets.Concat(graph.Library))
            {
                var e=pair.Value;
                var entry=graph.Records.FirstOrDefault(r=>r.Item.Element==e);
                var schema=new SceneSchema{Id=pair.Key,Kind=e.Name.LocalName,Definition=e,Recipe=e.Name=="Recipe",Source=entry==null?null:entry.Item.Source};
                if (schema.Recipe) schema.Parameters(); else schema.Preset(graph);
                yield return schema;
            }
        }

        void Parameters()
        {
            foreach(var p in Definition.Elements("Parameters").Elements("Param"))
            {
                string name=(string)p.Attribute("name");
                Slots.Add(new Slot{Name=name,Kind=name=="outline"?"Outline":(string)p.Attribute("kind")??"Text",
                    Default=(string)p.Attribute("default"),Min=(string)p.Attribute("min"),Max=(string)p.Attribute("max")});
            }
            var vectors=Slots.Where(p=>p.Kind=="Vector2").Select(p=>p.Name).ToArray();
            foreach (var v in vectors)
            {
                var roles=Definition.Descendants("Value").Where(n=>(string)n.Attribute("value")=="$"+"{"+v+"}").Attributes("name").Select(a=>a.Value).ToArray();
                if (roles.Contains("position")) Candidates.Add(v);
                if (roles.Contains("area") || roles.Contains("size")) Extent=v;
            }
            var note=Definition.Nodes().OfType<XComment>().Select(c=>Regex.Match(c.Value,@"studio:anchor=([\w.-]+)")).FirstOrDefault(m=>m.Success);
            if(note!=null && vectors.Contains(note.Groups[1].Value)) Anchor=note.Groups[1].Value;
            else if(Candidates.Count==1) Anchor=Candidates[0];
            else if (Candidates.Count==0 && Project) Candidates.AddRange(vectors.Where(n=>n!=Extent));
            if(Anchor==null && !Project && vectors.Contains("origin")) Anchor="origin";
        }

        static string TypeOf(string value)
        {
            double n;
            if (value.StartsWith("#")) return "Color";
            if (value=="true" || value=="false") return "Boolean";
            if (value.Split(',').Length==2 && value.Split(',').All(v=>Double.TryParse(v,NumberStyles.Float,CultureInfo.InvariantCulture,out n))) return "Vector2";
            return Double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out n)?"Number":"Text";
        }
        internal static XElement Inherit(SceneIndex graph,XElement definition)
        {
            var result=new XElement(definition);
            var seen=new HashSet<string>();
            var current=definition;
            while (current.Attribute("extends")!=null)
            {
                var key=(string)current.Attribute("extends");
                if (!seen.Add(key) || !graph.Presets.TryGetValue(key,out current) || current.Name!=result.Name) break;
                foreach(var a in current.Attributes().Where(a=>a.Name!="id" && a.Name!="extends" && result.Attribute(a.Name)==null))
                    result.Add(new XAttribute(a));
            }
            result.SetAttributeValue("extends",null);
            return result;
        }
        void Preset(SceneIndex graph)
        {
            var merged=Inherit(graph,Definition);
            if(new[]{"Water","Puddle","Mirror"}.Contains(Kind)) Anchor="rect";
            else if(new[]{"Light","Emitter","Sound","AudioZone","Interactable","Text","Sprite","Sensor","Receiver","Mesh"}.Contains(Kind) && merged.Attribute("follow")==null) Anchor="position";
            if(Kind=="Emitter" && Anchor!=null) Extent="area";
            if(Kind=="AudioZone" || Kind=="Sensor") Extent="size";
            Action<string,string> require=(name,kind)=>{
                if(merged.Attribute(name)==null) Slots.Add(new Slot{Name=name,Kind=kind});
            };
            if(Anchor!=null) require(Anchor,Anchor=="rect"?"Rect":"Vector2");
            if(Extent!=null)require(Extent,"Vector2");
            if(Kind=="Sound" || Kind=="AudioZone" || Kind=="SurfaceSound") require("path","Text");
            if(Kind=="SurfaceSound") require("selection","Text");
            if(Kind=="Prop")
            {
                require("type","Text");
                if(merged.Attribute("all")==null && merged.Attribute("position")==null)
                    Slots.Add(new Slot{Name="all",Kind="Boolean",Default="false"});
            }
            if(Kind=="Text") require("value","Text");
            if(Kind=="Sprite") require("asset","Text");
            if(Kind=="Oscillate" || Kind=="Proximity") require("target","Text");
            foreach(var a in merged.Attributes().Where(a=>a.Name!="id"))
                Slots.Add(new Slot{Name=a.Name.LocalName,Kind=TypeOf(a.Value),Default=a.Value});
        }
        internal string Read(XElement e,Slot slot)
        {
            return SceneObject.Field(e,slot.Name)??slot.Default??"";
        }
        internal static void Write(XElement e,string key,string value)
        {
            var arg=e.Elements("Arg").FirstOrDefault(a=>(string)a.Attribute("name")==key);
            if(arg!=null)
            {
                if (value==null) arg.Remove(); else arg.SetAttributeValue("value",value);
            }
            else if (e.Name=="Instance" && e.Attribute(key)==null)
            {
                if(value!=null)e.Add(new XElement("Arg",new XAttribute("name",key),new XAttribute("value",value)));
            }
            else e.SetAttributeValue(key,value);
        }
        internal XElement New(string id,int room)
        {
            var node=new XElement(Recipe?"Instance":Kind,new XAttribute("id",id),new XAttribute(Recipe?"recipe":"preset",Id));
            if(Recipe && Slots.Any(s=>s.Name=="screen")) Write(node,"screen",room.ToString());
            return node;
        }
        internal void Position(XElement e,int x,int y,int endX,int endY)
        {
            int w=Math.Abs(endX-x),h=Math.Abs(endY-y);
            string start=x+","+y;
            if(Anchor=="rect" || Extent!=null && w+h!=0) start=Math.Min(x,endX)+","+Math.Min(y,endY);
            if(Anchor=="rect") start+=","+Math.Max(1,w)+","+Math.Max(1,h);
            if(Anchor!=null) Write(e,Anchor,start);
            if(Extent!=null && w+h>0)Write(e,Extent,Math.Max(w,1)+","+(Extent=="area"?h:Math.Max(h,1)));
        }
        internal void Validate(XElement e)
        {
            foreach(var slot in Slots)
            {
                var raw=SceneObject.Field(e,slot.Name);
                if(raw!=null || slot.Default==null)slot.Check(raw??"");
            }
        }

        internal static XElement Section(XElement root,string name)
        {
            if(root.Element(name)==null)root.Add(new XElement(name));
            return root.Element(name);
        }
        internal static void Append(XElement root,XElement node,int room)
        {
            if(node.Name=="Instance") Section(root,"Instances").Add(node);
            else
            {
                var group=root.Elements("Screen").FirstOrDefault(g=>(string)g.Attribute("number")==room.ToString());
                if (group==null){group=new XElement("Screen",new XAttribute("number",room));root.Add(group);}
                group.Add(node);
            }
        }
    }
}