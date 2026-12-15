using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace WorldsmithExtension
{
    internal sealed partial class ScenePlacements
    {
        internal static XElement[] Items(string xml,int screen)
        {
            Parse(xml);
            return XDocument.Parse(xml,LoadOptions.PreserveWhitespace|LoadOptions.SetLineInfo).Root.Elements()
                .SelectMany(e=>e.Name=="Screen"?(string)e.Attribute("number")==screen.ToString()?e.Elements():Enumerable.Empty<XElement>():
                    e.Name=="Include"||e.Attribute("id")!=null&&(e.Attribute("screen")==null||(int)e.Attribute("screen")==screen)?new[]{e}:Enumerable.Empty<XElement>()).ToArray();
        }
        internal static string[] Dependencies(string xml,XElement item)
        {
            var all=Parse(xml).Descendants().Where(n=>n.Attribute("id")!=null).ToArray();
            string id=(string)item.Attribute("id");
            if(id==null)return new string[0];
            var result=new List<string>();
            foreach(var node in all){
                string key=(string)node.Attribute("id");if(key==id)continue;
                if(Uses(item,key))result.Add("Uses "+key);
                if(Uses(node,id))result.Add("Used by "+key);
            }
            return result.Distinct().ToArray();
        }
        private static bool Uses(XElement node,string id)
        {
            return node.DescendantsAndSelf().Attributes().Any(a=>a.Name!="id"&&Regex.IsMatch(a.Value,@"(?<![\w.-])"+Regex.Escape(id)+@"(?![\w-])"));
        }
        private static int Offset(string xml,IXmlLineInfo info)
        {
            int start=0;
            for(int i=1;i<info.LineNumber;i++){
                int next=xml.IndexOfAny(new[]{'\r','\n'},start);if(next<0)throw new InvalidDataException("Stale XML selection");
                start=next+1;if(xml[next]=='\r'&&start<xml.Length&&xml[start]=='\n')start++;
            }
            return start+info.LinePosition-2;
        }
        private static int End(string xml,int start)
        {
            using(var reader=XmlReader.Create(new StringReader(xml.Substring(start)),new XmlReaderSettings{ConformanceLevel=ConformanceLevel.Fragment,DtdProcessing=DtdProcessing.Prohibit})){
                while(reader.Read())if(reader.Depth==0&&(reader.IsEmptyElement||reader.NodeType==XmlNodeType.EndElement)){
                    int offset=start+Offset(xml.Substring(start),(IXmlLineInfo)reader);
                    char quote='\0';
                    for(int i=offset;i<xml.Length;i++){
                        if(quote!='\0'){if(xml[i]==quote)quote='\0';continue;}
                        if(xml[i]=='\''||xml[i]=='"')quote=xml[i];
                        if(xml[i]=='>')return i+1;
                    }
                }
            }
            throw new InvalidDataException("Can't locate the selected element");
        }
        internal void Change(int screen,IEnumerable<int> indices,Action<XElement> edit,bool remove=false)
        {
            var items=Items(Text,screen);string updated=Text;
            foreach(int index in indices.Distinct().OrderByDescending(i=>i)){
                var e=items[index];if(e.Name=="Include")throw new InvalidDataException("Shared includes are read-only here.");
                int start=Offset(Text,e),end=End(Text,start);
                if(Text[start]!='<'||!XNode.DeepEquals(e,XElement.Parse(Text.Substring(start,end-start),LoadOptions.PreserveWhitespace)))throw new InvalidDataException("Stale XML selection");
                if(!remove)edit(e);
                updated=updated.Remove(start,end-start).Insert(start,remove?"":e.ToString(SaveOptions.DisableFormatting));
            }
            if(updated==Text)return;
            Parse(updated);
            if(Undo.Count>=64)throw new InvalidOperationException("Save or undo before editing more objects");
            Undo.Push(Text);Text=updated;
        }
        internal static void Translate(XElement e,int dx,int dy)
        {
            var item=e.Element("Reveal")??e;var a=item.Attribute("rect")??item.Attribute("position");
            if(a==null)throw new InvalidDataException("Select objects with a position or rectangle.");
            var coords=a.Value.Split(',');if(coords.Length!=2&&coords.Length!=4)throw new InvalidDataException("Use literal coordinates to drag.");
            coords[0]=(int.Parse(coords[0])+dx).ToString();coords[1]=(int.Parse(coords[1])+dy).ToString();a.Value=string.Join(",",coords);
        }
        internal void CopyTo(int screen,int[] selection,int target)
        {
            if(target<1||target>4096||selection.Length==0)throw new InvalidDataException("Select objects and a destination screen.");
            var items=Items(Text,screen);
            if(selection.Any(i=>items[i].Parent.Name!="Screen"))throw new InvalidDataException("Choose room objects. Shared definitions stay in place.");
            var group=new XElement("Screen",new XAttribute("number",target),selection.Select(i=>new XElement(items[i])));
            var document=Parse(Text);
            var ids=new HashSet<string>(document.Descendants().Attributes("id").Select(a=>a.Value));
            var map=new Dictionary<string,string>();
            foreach(var a in group.Descendants().Attributes("id")){
                string basis=a.Value+".s"+target,next=basis;int n=2;while(!ids.Add(next))next=basis+"."+n++;
                map.Add(a.Value,next);a.Value=next;
            }
            if(map.Count>0){
                string pattern=@"(?<![\w.-])("+string.Join("|",map.Keys.OrderByDescending(s=>s.Length).Select(Regex.Escape))+@")(?![\w-])";
                foreach(var a in group.Descendants().Attributes().Where(a=>new[]{"target","source","follow","event","when","enabledWhen","dialogue","owner","transform","parent","input","condition","onFinish"}.Contains(a.Name.LocalName)||a.Value.Contains("{")))
                    a.Value=Regex.Replace(a.Value,pattern,m=>map[m.Value]);
            }
            Append(document,group,null);
        }
        internal string ReadInclude(XElement item)
        {
            string root=Path.GetDirectoryName(Path.GetFullPath(path))+Path.DirectorySeparatorChar;
            string full=Path.GetFullPath(Path.Combine(root,(string)item.Attribute("src")));
            if(!full.StartsWith(root,StringComparison.OrdinalIgnoreCase)||!full.EndsWith(".xml",StringComparison.OrdinalIgnoreCase)||full.Substring(root.Length).Contains(":"))throw new InvalidDataException("Include must be a project XML file");
            for(string p=full;p.Length>=root.Length;p=Path.GetDirectoryName(p))
                if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Can't preview linked folders or files");
            if(new FileInfo(full).Length>2000000)throw new InvalidDataException("Include too large");
            return File.ReadAllText(full);
        }
    }
}
