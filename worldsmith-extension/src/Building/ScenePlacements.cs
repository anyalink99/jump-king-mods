using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using System.Text;
using System.Collections.Generic;

namespace WorldsmithExtension
{
    internal sealed partial class ScenePlacements
    {
        private readonly string path;
        private string saved;
        private Encoding encoding=new UTF8Encoding(false,true);
        internal readonly Stack<string> Undo=new Stack<string>();
        internal string Text {get;private set;}
        internal bool Dirty {get{return Text!=saved;}}
        internal static ScenePlacements FromText(string text)
        {
            return new ScenePlacements(null, text);
        }
        private ScenePlacements(string root, string initialText)
        {
            path = root == null ? null : Path.Combine(root, "mapping_settings.xml");
            Text = initialText ?? "<MappingSettings version=\"1\">\r\n</MappingSettings>";
            saved = Text;
            Parse(Text);
        }
        internal ScenePlacements(string root)
        {
            var found=MegaMappingExpansion.MappingFiles.FindSettings(root);
            path=found!=null&&!found.Embedded?found.FilePath:Path.Combine(root,"mapping_settings.xml");
            if(File.Exists(path)){
                using(var input=new StreamReader(path,encoding,true)){
                    saved=input.ReadToEnd();
                    encoding=input.CurrentEncoding;
                }
                // a stale declaration would make the next editor read a different byte stream
                Parse(saved);
                var declaration=XDocument.Parse(saved).Declaration;
                if(declaration!=null&&!string.IsNullOrEmpty(declaration.Encoding)){
                    string declared=declaration.Encoding;
                    if(!declared.Equals(encoding.WebName,StringComparison.OrdinalIgnoreCase)&&
                        !(declared.Equals("utf-16",StringComparison.OrdinalIgnoreCase)&&encoding.CodePage==1201))
                        throw new InvalidDataException("Save mapping_settings.xml in UTF-8 with a matching XML declaration before placing objects.");
                }
            }
            Text=saved??"<MappingSettings version=\"1\">\r\n</MappingSettings>";
            Parse(Text);
        }
        internal void Draft(string value)
        {
            Parse(value);
            Text = value;
        }
        internal static XElement Parse(string text)
        {
            using(var reader=XmlReader.Create(new StringReader(text),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=16*1024*1024})){
                var e=XDocument.Load(reader).Root;
                if(e.Name!="MappingSettings"||(string)e.Attribute("version")!="1")throw new InvalidDataException("Open a version 1 mapping_settings.xml");
                return e;
            }
        }
        internal void Place(int screen,string kind,int x,int y,int endX,int endY,string sound)
        {
            if(screen<1||screen>4096||x<0||x>=480||y<0||y>=360||endX<0||endX>=480||endY<0||endY>=360)throw new InvalidDataException("Pick a point inside a room");
            var document=Parse(Text);int counter=1;
            var ids=new HashSet<string>(document.Descendants().Attributes("id").Select(a=>a.Value));
            string id;do{id="ws"+kind+counter++;}while(ids.Contains(id)||ids.Contains(id+".path"));
            string at=x+","+y,top=Math.Min(x,endX)+","+Math.Min(y,endY),size=Math.Max(1,Math.Abs(endX-x))+","+Math.Max(1,Math.Abs(endY-y));
            int radius=Math.Max(1,Math.Min(2000,(int)Math.Round(Math.Sqrt((endX-x)*(endX-x)+(endY-y)*(endY-y)))));
            if(radius==1)radius=64;
            var element=new XElement(kind,new XAttribute("id",id));
            var group=new XElement("Screen",new XAttribute("number",screen),element);
            XElement timeline=null;
            switch(kind){
                case "Light":case "Sound":
                    element.SetAttributeValue("position",at);element.SetAttributeValue("radius",radius);
                    if(kind=="Light")element.SetAttributeValue("color","#ffe8ad");
                    else{
                        if(string.IsNullOrWhiteSpace(sound)||Path.IsPathRooted(sound)||sound.Split('/','\\').Contains("..")||!new[]{".wav",".xnb"}.Contains(Path.GetExtension(sound).ToLowerInvariant()))throw new InvalidDataException("Enter a map-relative WAV or XNB path");
                        element.SetAttributeValue("path",sound);element.SetAttributeValue("loop",true);element.SetAttributeValue("playing",true);
                    }
                    break;
                case "Mirror":case "Water":case "Puddle":element.SetAttributeValue("rect",top+","+size);break;
                case "Zone":element.SetAttributeValue("rect",top+","+size);element.Add(new XElement("Gameplay",new XAttribute("pause","disabled")));break;
                case "Sensor":element.SetAttributeValue("position",(x+endX)/2+","+(y+endY)/2);element.SetAttributeValue("size",size);element.SetAttributeValue("phase","scene");break;
                case "Darkness":element.SetAttributeValue("amount",".95");element.Add(new XElement("Reveal",new XAttribute("position",at),new XAttribute("radius",radius)));break;
                case "Camera":
                    element.SetAttributeValue("position",at);
                    timeline=new XElement("Timeline",new XAttribute("id",id+".path"),new XAttribute("screen",screen),new XAttribute("event","screen.enter"),
                        new XElement("Action",new XAttribute("op","show"),new XAttribute("target",id+"/active")),
                        new XElement("Action",new XAttribute("op","tween"),new XAttribute("target",id+"/position"),new XAttribute("value",endX+","+endY),new XAttribute("duration",2),new XAttribute("easing","smooth")),
                        new XElement("Wait",new XAttribute("seconds",2)),
                        new XElement("Action",new XAttribute("op","hide"),new XAttribute("target",id+"/active")),
                        new XElement("Action",new XAttribute("op","release"),new XAttribute("target",id+"/position")));
                    break;
                default:throw new InvalidDataException("Unknown placement tool");
            }
            Append(document,group,timeline);
        }
        internal void InsertLogic(XElement item)
        {
            var document=Parse(Text);string id=(string)item.Attribute("id");
            if(id==null||document.Descendants().Attributes("id").Any(a=>a.Value==id))throw new InvalidDataException("Choose an unused ID.");
            if (item.Name == "Zone")
            {
                // the compact reader only recognizes zones inside a screen
                var screen = (int?)item.Attribute("screen");
                if (!screen.HasValue || screen < 1 || screen > 4096) throw new InvalidDataException("Choose a screen for this zone.");
                item = new XElement(item);
                item.SetAttributeValue("screen", null);
                item = new XElement("Screen", new XAttribute("number", screen.Value), item);
            }
            Append(document,item,null);
        }
        internal void InsertNative(XElement group)
        {
            var document=Parse(Text);var item=group.Elements().Single();
            if(document.Descendants().Attributes("id").Any(a=>a.Value==(string)item.Attribute("id")))throw new InvalidDataException("Choose an unused ID.");
            string field=item.Name=="Prop"?"type":item.Name=="Npc"||item.Name=="Item"?"name":"texture";
            foreach(var other in document.Elements("Screen").Where(e=>(string)e.Attribute("number")== (string)group.Attribute("number")).Elements(item.Name)){
                if((string)other.Attribute(field)!=(string)item.Attribute(field))continue;
                if(new[]{"position","index"}.All(k=>other.Attribute(k)==null||item.Attribute(k)==null||other.Attribute(k).Value==item.Attribute(k).Value))
                    throw new InvalidDataException("This placement may already have a controller. Edit its XML or undo the previous insertion.");
            }
            Append(document,group,null);
        }
        private void Append(XElement document,XElement group,XElement timeline)
        {
            string newline=Text.Contains("\r\n")?"\r\n":"\n";
            string updated=Text;
            int close=updated.LastIndexOf("</MappingSettings",StringComparison.Ordinal);
            if(close<0){
                int slash=updated.LastIndexOf("/>",StringComparison.Ordinal);
                if(slash<0)throw new InvalidDataException("Missing root closing tag");
                updated=updated.Remove(slash,2).Insert(slash,"></MappingSettings>");close=slash+1;
            }
            string fragment="  "+group.ToString().Replace(Environment.NewLine,newline+"  ")+newline;
            if(timeline!=null)fragment+="  "+timeline.ToString().Replace(Environment.NewLine,newline+"  ")+newline;
            updated=updated.Insert(close,newline+fragment);
            if(Parse(updated).Elements(group.Name).Count()!=document.Elements(group.Name).Count()+1)throw new InvalidDataException("Can't locate the closing tag safely");
            if(Undo.Count>=64)throw new InvalidOperationException("Save or undo before placing more objects");
            Undo.Push(Text);Text=updated;
        }
        internal void Revert(){if(Undo.Count>0)Text=Undo.Pop();}
        internal void Save()
        {
            if(!Dirty)return;
            Parse(Text);
            if((File.Exists(path)?File.ReadAllText(path):null)!=saved)throw new IOException("The XML changed on disk. Reopen the scene before saving.");
            string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllText(temporary,Text,encoding);
                if(saved==null)File.Move(temporary,path);
                else File.Replace(temporary,path,path+".worldsmith-backup");
                saved=Text;Undo.Clear();
            }finally{if(File.Exists(temporary))File.Delete(temporary);}
        }
    }
}
