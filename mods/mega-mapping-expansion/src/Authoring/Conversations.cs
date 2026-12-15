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
        private bool Character(XElement e)
        {
            string key=id,conversation=Take(e,"dialogue",""),button=Take(e,"input","up"),radius=Take(e,"radius","32");
            string prompt=Take(e,"prompt",""),face=Take(e,"face","right");
            if(face=="player"||face=="left")e.SetAttributeValue("scale",face=="left"?"-1,1":"{vec(x(player.center) lt x("+key+".location) ? -1 : 1,1)}");
            else if(face!="right")throw new InvalidDataException(key+": expected face left, right or player");
            Part(key+".actor","mapActor","sprite",key,"dialogue",conversation,"radius",radius);
            if(conversation!=""){
                string condition=key+".near and not "+conversation+".active and ";
                condition+=button=="up"?"y(input.direction) lt 0":button+".pressed";
                var on=E("OnTrue","when",condition);on.Add(E("Talk","target",conversation));Trigger(on,key);
                if(prompt!=""){
                    Part(key+".hint","transform","screen",screen,"position","{"+key+".location + vec(0,-32)}","visible","{"+key+".near and not "+conversation+".active}");
                    Part(key+".prompt","text","transform",key+".hint","value",prompt,"layer","foreground");
                }
            }
            foreach(string clip in new[]{"Walk","Talk","Idle"}){
                var frames=e.Element(clip);if(frames==null)continue;
                string test=clip=="Talk"?key+".talking":(clip=="Idle"?"not ":"")+key+".moving and not "+key+".talking";
                var rule=E("OnTrue","when",test);
                rule.Add(E("Seek","target",key,"value",Take(frames,"frame")));Trigger(rule,key);frames.Remove();
            }
            e.Name="Sprite";Place(e);return true;
        }
        private bool Dialogue(XElement e)
        {
            string k=id,scope=Take(e,"scope","Attempt"),pos=Take(e,"position","240,260"),width=Take(e,"width","390");
            Section("Variables").Add(E("Variable","id",k+".visits","kind","Number","scope",scope,"value","0"));
            aliases[k+".visits"]="variable:"+k+".visits";
            var p=Part(k,"conversation","screen",screen);
            string portrait=Take(e,"portrait",""),at=Take(e,"portraitPosition","24,240");
            foreach(var a in e.Attributes().ToArray())Field(p,a.Name.LocalName,Take(e,a.Name.LocalName));
            Part(k+".box","transform","screen",screen,"position",pos,"visible",Braces(k+".active"));
            Part(k+".caption","text","transform",k+".box","value",Braces(k+".text"),"width",width,"layer","hud","z","101");
            int n=0;
            foreach(var line in e.Elements()){
                if(line.Name!="Line")throw new InvalidDataException(k+": expected Line");
                string tag=Take(line,"id","line"+(++n)),path=k+"."+tag;
                string icon=Take(line,"portrait",portrait),sound=Take(line,"voice","");
                if(icon!=""){
                    Part(path+".icon","transform","screen",screen,"position",at,"visible",Braces(k+".active and "+k+".line == '"+tag+"'"));
                    Part(path+".portrait","sprite","transform",path+".icon","asset",icon,"layer","hud","z","100");
                }
                if(sound!=""){
                    var voice=E("On","event",path+".spoken");voice.Add(E("PlaySound","path",sound));Trigger(voice,k);
                }
                int j=0;
                foreach(var option in line.Elements("Choice").ToArray()){
                    string name=path+".option"+(++j);
                    var on=E("On","event",name+".chosen");
                    foreach(var action in option.Elements().Where(c=>c.Name!="Translation").ToArray()){action.Remove();on.Add(action);}
                    if(on.HasElements)Trigger(on,k);
                    DialogueEntry(option,name,path,"choice","");option.Remove();
                }
                DialogueEntry(line,path,k,"line",tag);
            }
            return true;
        }
        private void DialogueEntry(XElement e,string key,string owner,string type,string tag)
        {
            var p=Part(key,"speech","owner",owner,"type",type,"tag",tag,"message",Take(e,"text"),"next",Take(e,"next",""));
            if(e.Attribute("when")!=null)Field(p,"guard",Expression(Take(e,"when")));
            int n=0;
            foreach(var t in e.Elements("Translation").ToArray()){
                Part(key+".language"+(++n),"speech","type","translation","tag",Take(t,"lang"),"message",Take(t,"text"),"owner",key);
                Empty(t);t.Remove();
            }
            Empty(e);
        }
    }
    internal static partial class PrimitiveRegistry
    {
        private static void DialogueFields(ComponentRegistry r)
        {
            r.Add(new ComponentDescriptor("conversation",SceneStateScope.Attempt,Room(),T("input"),T("up"),T("down"),N("speed",32,0,5000)));
            r.Add(new ComponentDescriptor("speech",SceneStateScope.Attempt,T("owner"),T("type"),T("tag"),T("message"),T("next"),T("guard")));
            r.Add(new ComponentDescriptor("mapActor",SceneStateScope.Attempt,T("sprite"),T("dialogue"),N("radius",32,1,4096)));
        }
    }
}
