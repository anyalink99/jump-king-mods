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
        private readonly Dictionary<string,string> anchorKinds=new Dictionary<string,string>();
        private string AnchorShortcut(XElement e,string token)
        {
            if(token.Contains(":"))return token;
            if(token=="player"||token.StartsWith("player."))return "actor:"+token;
            int dot=token.LastIndexOf('.');
            string prefix;
            if(dot>0&&anchorKinds.TryGetValue(token.Substring(0,dot),out prefix)){
                e.SetAttributeValue("anchor",token.Substring(dot+1));return prefix+token.Substring(0,dot);
            }
            return token;
        }
        private void ExpandTemplates()
        {
            var templates=new Dictionary<string,XElement>();
            foreach(var t in root.Elements("RoomTemplate").ToArray()){
                templates.Add(Take(t,"id"),t);t.Remove();
            }
            int budget=8192;
            foreach(var room in root.Elements().Where(r=>r.Attribute("template")!=null&&(r.Name=="Screen"||r.Name=="Screens")).ToArray()){
                string key=Take(room,"template");XElement t;
                if(!templates.TryGetValue(key,out t))throw new InvalidDataException("Unknown room template "+key);
                var args=new Dictionary<string,string>();
                foreach(var p in t.Elements("Param"))args.Add(Attr(p,"name"),Take(room,Attr(p,"name"),(string)p.Attribute("default")));
                var copy=new XElement("Group",t.Elements().Where(c=>c.Name!="Param"));
                budget-=copy.Descendants().Count();if(budget<0)throw new InvalidDataException("Too many template placements");
                foreach(var a in copy.Descendants().Attributes())
                    a.Value=System.Text.RegularExpressions.Regex.Replace(a.Value,@"\$\{([\w.-]+)\}",m=>{
                        string arg=m.Groups[1].Value;if(!args.ContainsKey(arg))throw new InvalidDataException(key+": unknown parameter "+arg);
                        return args[arg];
                    });
                room.AddFirst(copy.Elements().ToArray());
            }
            foreach(var room in root.Elements("Screen"))foreach(var a in room.Descendants().Attributes())a.Value=a.Value.Replace("{screen}",Attr(room,"number"));
            foreach(var rooms in root.Elements("Screens").Where(r=>r.Descendants("Object").Any()).ToArray()){
                foreach(int n in Numbers(Attr(rooms,"numbers"))){
                    var copy=E("Screen","number",n.ToString(CultureInfo.InvariantCulture));copy.Add(rooms.Elements());
                    budget-=copy.Descendants().Count();if(budget<0)throw new InvalidDataException("Too many repeated placements");
                    foreach(var child in copy.Elements()){
                        if(child.Attribute("id")!=null&&!Attr(child,"id").Contains("{screen}"))child.SetAttributeValue("id",Attr(child,"id")+".s"+n);
                        foreach(var a in child.DescendantsAndSelf().Attributes())a.Value=a.Value.Replace("{screen}",n.ToString(CultureInfo.InvariantCulture));
                    }
                    rooms.AddBeforeSelf(copy);
                }
                rooms.Remove();
            }
            foreach(var e in root.Descendants("Quest").ToArray()){
                e.Name="RoomState";foreach(var st in e.Elements("Stage"))st.Name="State";
            }
            foreach(var e in root.Descendants("Object").ToArray()){
                string name=Attr(e,"id");if(name=="")throw new InvalidDataException("Object needs an id");
                foreach(var a in e.DescendantsAndSelf().Attributes())a.Value=a.Value.Replace("self.",name+".");
                foreach(var v in e.Elements("Variable").ToArray()){
                    v.Remove();v.SetAttributeValue("id",name+"."+Take(v,"name"));Section("Variables").Add(v);
                }
                e.Name="Group";
            }
            foreach(var e in root.Descendants().Where(x=>x.Attribute("id")!=null)){
                string kind=e.Name.LocalName;
                if(new[]{"Sprite","Character","Prop","ScrollingImage","Wall"}.Contains(kind))
                    anchorKinds[Attr(e,"id")]=(kind=="ScrollingImage"?"scroll":kind=="Character"?"sprite":kind.ToLowerInvariant())+":";
            }
        }
        private void ExpandSugar(XElement e)
        {
            if(e.Name=="Button")e.Name="Interactable";
            foreach(var press in e.Elements("OnPress").ToArray()){
                press.Name="On";press.SetAttributeValue("event",id+".interact");
            }
            if(e.Attribute("enabledWhen")!=null){
                string condition=Take(e,"enabledWhen").Trim('{','}'),duration=Take(e,"fade","0");
                if(D(duration)>0){
                    string field=e.Name=="Light"?"intensity":e.Name=="Sound"?"volume":"opacity",level=Take(e,field,"1");
                    string target=id+(e.Name=="Group"?".style":"")+"/"+field;
                    e.SetAttributeValue(field,"0");
                    foreach(bool show in new[]{true,false}){
                        var t=E(show?"OnTrue":"OnFalse","when",condition);
                        t.Add(E("Tween","target",target,"value",show?level:"0","duration",duration));Trigger(t,id);
                    }
                }else e.SetAttributeValue(e.Name=="Sound"?"playing":"visible",Braces(condition));
            }
        }
    }
}
