using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace WorldsmithExtension
{
    internal sealed class NativeObject
    {
        internal string Kind,Name,Position,File,Image,Details;
        internal int Screen,Index,Columns=1,Rows=1,Frames=1;
        internal double[] Seconds;
        internal bool Animation{get{return Kind=="Prop"||Kind=="ScrollingImage";}}
        internal string Field{get{return Kind=="Prop"?"type":Kind=="Wall"||Kind=="ScrollingImage"?"texture":"name";}}
        public override string ToString(){return Kind+"   "+Name+"   "+Position+(Index>1?"   #"+Index:"");}
        internal XElement Placement(string id)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>96||id.Any(c=>!char.IsLetterOrDigit(c)&&c!='-'&&c!='_'))throw new InvalidDataException("Choose a short ID with letters, digits, hyphens or underscores.");
            var element=new XElement(Kind,new XAttribute("id",id),new XAttribute(Field,Name));
            if(Animation||Kind=="Wall"){
                if(Position!="")element.SetAttributeValue("position",Position);
                if(Animation&&Index>1)element.SetAttributeValue("index",Index);
            }
            return new XElement("Screen",new XAttribute("number",Screen),element);
        }
        internal bool Duplicate;
        internal XElement Controller(string id,string start,string mode,string layer,string tint,string opacity,string speed,string offset,string blend,bool reset)
        {
            var group=Placement(id);var e=group.Elements().Single();
            if(Duplicate){
                if(!Animation)throw new InvalidDataException("These walls have the same texture and coordinates. Give them distinct names or positions.");
                e.SetAttributeValue("index",Index);
            }
            if(Animation){
                e.SetAttributeValue("startOn",start);e.SetAttributeValue("playback",mode);
                if(mode=="manual")e.SetAttributeValue("frame",0);
                if(layer!="native")e.SetAttributeValue("layer",layer);
                if(blend!="normal")e.SetAttributeValue("blend",blend);
                if(reset&&Kind=="ScrollingImage")e.SetAttributeValue("resetScroll",true);
                if(Parse(speed,0,100)!=1)e.SetAttributeValue("speed",speed);
            }
            if(Animation||Kind=="Npc"){
                if(tint.Length!=7||tint[0]!='#'||!tint.Skip(1).All(Uri.IsHexDigit))throw new InvalidDataException("Use #RRGGBB for tint.");
                if(tint!="#ffffff")e.SetAttributeValue("tint",tint);
                var pair=offset.Split(',');
                if(pair.Length!=2)throw new InvalidDataException("Use x,y for offset.");
                foreach(string value in pair)Parse(value,-1000000,1000000);
                if(offset!="0,0")e.SetAttributeValue("offset",offset);
            }
            if(Kind!="Item"&&Parse(opacity,0,1)!=1){
                e.SetAttributeValue("opacity",opacity);
                if(Kind=="Wall")e.SetAttributeValue("mode","automatic");
            }
            return group;
        }
        private static double Parse(string text,double min,double max)
        {
            double value;
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out value)||double.IsNaN(value)||value<min||value>max)
                throw new InvalidDataException("Enter a number between "+min+" and "+max+" using a decimal point.");
            return value;
        }
    }

    internal static class NativeObjects
    {
        private static string PathIn(string root,string relative)
        {
            if(string.IsNullOrEmpty(relative)||Path.IsPathRooted(relative)||relative.IndexOf(':')>=0)return null;
            string path=Path.GetFullPath(root);
            foreach(string part in relative.Split('/','\\')){
                if(part==""||part.Trim()!=part||part.EndsWith(".",StringComparison.Ordinal)||part.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return null;
                path=Path.Combine(path,part);
                if((File.Exists(path)||Directory.Exists(path))&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return null;
            }
            return path;
        }
        private static XElement Read(string root,string relative)
        {
            string path=PathIn(root,relative);
            if(!File.Exists(path))return new XElement("empty");
            using(var reader=XmlReader.Create(path,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4194304}))
                return XElement.Load(reader);
        }
        private static int Int(XElement value,int fallback)
        {
            int parsed;return int.TryParse((string)value,out parsed)?parsed:fallback;
        }
        private static string Point(XElement p)
        {
            return p==null?"":((string)p.Element("X")??"0")+","+((string)p.Element("Y")??"0");
        }
        private static double Seconds(XElement x)
        {
            double v;return double.TryParse((string)x,NumberStyles.Float,CultureInfo.InvariantCulture,out v)&&v>0&&v<86400?v:0;
        }
        private static void Sheet(NativeObject item,XElement settings)
        {
            if(settings==null)return;
            var grid=settings.Element("sheet_cells")??settings.Element("sprite_cells");
            if(grid!=null){
                item.Columns=Math.Min(256,Math.Max(1,Int(grid.Element("X"),1)));
                item.Rows=Math.Min(256,Math.Max(1,Int(grid.Element("Y"),1)));
            }
            int cells=item.Columns*item.Rows;
            var times=settings.Element("frames");double fps=Seconds(settings.Element("fps"));
            item.Seconds=times==null?new double[0]:times.Elements().Take(cells).Select(Seconds).ToArray();
            item.Frames=item.Seconds.Length==0?cells:item.Seconds.Length;
            if(fps>0&&item.Seconds.Length==0)item.Seconds=Enumerable.Repeat(1/fps,cells).ToArray();
            item.Details+=(fps>0?"   "+fps+" fps":times==null?"":"   individual durations");
        }
        internal static List<NativeObject> Scan(string root,int screen)
        {
            return ScanDraft(root,screen,null,null);
        }
        internal static int? ItemY(XElement item,int screen)
        {
            int room=Int(item.Element("screen"),0),y=Int(item.Element("_y"),0);
            if(room==screen)return y;
            if(room!=0)return null;
            // screen 0 stores the vertical position in world coordinates
            long local=(long)y+(screen-1)*360;
            return local>=0&&local<360?(int?)local:null;
        }
        // these have placements but no MME native selectors
        internal static IEnumerable<string> RoomMarkers(string root,int screen)
        {
            foreach(var prefix in new[]{"props/messages","props/textures/raven"}){
                var dir=PathIn(root,prefix);
                if(!Directory.Exists(dir))continue;
                bool raven=prefix=="props/textures/raven";
                foreach(string path in Directory.EnumerateFiles(dir,raven?"*.ravset":"*.xml").OrderBy(p=>p,StringComparer.Ordinal)){
                    var file=prefix+"/"+Path.GetFileName(path);
                    XElement node;
                    try{node=Read(root,file);}
                    catch(XmlException){continue;}
                    if(raven?node.Name=="RavenSettings"&&node.Elements("positions").Elements("RavenPosition").Any(p=>Int(p.Element("screen"),0)==screen)
                        :node.Name=="RattmanSettings"&&Int(node.Element("screen"),0)==screen)
                        yield return file;
                }
            }
        }
        internal static List<NativeObject> ScanDraft(string root,int screen,IDictionary<string,string> draft,Func<string,bool> staged)
        {
            if(screen<1||screen>4096)throw new InvalidDataException("Choose a valid screen.");
            Func<string,XElement> read=relative=>{
                string xml;
                if(draft==null||!draft.TryGetValue(relative,out xml))return Read(root,relative);
                using(var reader=XmlReader.Create(new StringReader(xml),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4194304}))
                    return XElement.Load(reader);
            };
            var result=new List<NativeObject>();
            string file="props/prop"+screen+".xml";
            Func<string,string,string,string,NativeObject> add=(kind,name,point,imageFolder)=>{
                if(string.IsNullOrWhiteSpace(name))throw new InvalidDataException("Missing object name in "+file);
                var obj=new NativeObject{Kind=kind,Name=name,File=file,Position=point,Screen=screen,Details=""};
                if(imageFolder!=""){
                    var candidate=PathIn(root,imageFolder+"/"+name+".png");
                    if(File.Exists(candidate)||(candidate!=null&&staged!=null&&staged(candidate)))obj.Image=candidate;
                }
                result.Add(obj);return obj;
            };
            var sheets=read("props/textures/prop_settings.xml").Descendants("PropSetting").ToLookup(p=>(string)p.Element("name"));
            foreach(var p in read(file).Descendants("PropData")){
                var obj=add("Prop",(string)p.Element("type"),Point(p.Element("Position")),"props/textures");
                obj.Details="World entity"+((string)p.Element("flipped")=="true"?"   flipped":"");Sheet(obj,sheets[obj.Name].FirstOrDefault());
            }
            file="screens/scrolling/scroll"+screen+".xml";
            var scroll=read(file);
            foreach(var p in scroll.Descendants("Layer")){
                var obj=add("ScrollingImage",(string)p.Element("texture"),(string)p.Element("position")??"0","screens/scrolling/textures");
                obj.Details=((string)p.Element("layer_mode")??"Inherit")+"   "+((string)p.Element("direction")??"Horizontal")+
                    "   speed "+((string)scroll.Element("scroll_speed")??"native")+" × "+((string)p.Element("scroll_multiplier")??"1");
                Sheet(obj,p.Element("animation"));
            }
            file="props/hidden_walls/hidden_wall"+screen+".xml";
            foreach(var w in read(file).Descendants("RaymanData"))
                add("Wall",(string)w.Element("texture_name"),Point(w.Element("Position")),"props/hidden_walls/textures");
            file="props/worlditems/worlditems.xml";
            foreach(var item in read(file).Descendants("WorldItemState")){
                var y=ItemY(item,screen);
                if(y.HasValue)add("Item",(string)item.Element("item"),(string)item.Element("_x")+","+y.Value,"");
            }
            const string folder="props/textures/old_man";
            var people=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var prefix in new[]{folder,folder+"/lines",folder+"/merchant"}){
                var dir=PathIn(root,prefix);
                if(Directory.Exists(dir))
                    foreach(var path in Directory.EnumerateFiles(dir,"*.xml"))
                        people.Add(prefix+"/"+Path.GetFileName(path));
                if(draft!=null)
                    foreach(string path in draft.Keys.Where(k=>k.StartsWith(prefix+"/",StringComparison.OrdinalIgnoreCase)&&
                        k.IndexOf('/',prefix.Length+1)<0&&k.EndsWith(".xml",StringComparison.OrdinalIgnoreCase)))
                        people.Add(path);
            }
            foreach(var key in people.OrderBy(p=>p,StringComparer.Ordinal)){
                file=key;
                XElement config;
                try{config=read(file);}
                catch(XmlException){continue;}
                var npc=config.Name=="MerchantSettings"?config.Element("settings"):config.Name=="OldManSettings"?config:null;
                if(npc!=null&&Int(npc.Element("home_screen"),0)==screen){
                    var obj=add("Npc",(string)npc.Element("name"),Point(npc.Element("position")),folder);
                    obj.Details=(string)npc.Element("oldman_layer")??"";Sheet(obj,npc);
                }
            }
            foreach(var g in result.GroupBy(o=>new{o.Kind,o.Name,o.Position})){
                int i=0;foreach(var o in g){o.Index=++i;o.Duplicate=g.Count()>1;}
            }
            return result;
        }
    }
}
