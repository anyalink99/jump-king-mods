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
        private string SpatialInput(string v,string[] args)
        {
            if(v=="chance")throw new InvalidDataException("Use chance on an event handler");
            if(args.Length<1||args.Length>2||v=="near"&&args.Length!=2)throw new InvalidDataException(v+": expected object and optional target");
            string key=Unique();
            Part(key,"spatialQuery","query",v,"first",args[0],"second",args.Length>1?args[1]:"");
            return ExprNode("input",null,key+".result");
        }
        private void Motion(XElement e,string owner)
        {
            string kind=e.Name.LocalName,track=Take(e,"track",Take(e,"path",""));
            if(kind=="Pulse"){kind="Oscillate";e.SetAttributeValue("amplitude",Take(e,"amount",".015"));}
            if(track!=""){
                XElement shared;if(!tracks.TryGetValue(track,out shared))throw new InvalidDataException("Unknown track "+track);
                foreach(var a in shared.Attributes())if(e.Attribute(a.Name)==null)e.SetAttributeValue(a.Name,a.Value);
                e.Add(shared.Elements());
            }
            string prop=Take(e,"property",kind=="Spin"||kind=="LookAt"?"rotation":"position");
            string key=Take(e,"id",owner==""?id:Unique());
            string address=owner==""?Take(e,"target"):owner+"/"+prop;
            var p=Part(key,"motion","type",kind,"address",address,"screen",screen);
            string start=Take(e,"startOn","load");
            if(start!="load"){
                Field(p,"autoStart","false");
                if(start!="event"){var rule=E("On","event",start=="screenEnter"?"screen.enter":start);rule.Add(E("Restart","target",key));Trigger(rule,key);}
            }
            if(e.Attribute("duration")!=null)e.SetAttributeValue("period",Take(e,"duration"));
            if(e.Attribute("target")!=null)e.SetAttributeValue("subject",Take(e,"target"));
            if(e.Attribute("tag")!=null)e.SetAttributeValue("subject","tag:"+Take(e,"tag"));
            if(e.HasElements){
                var keys=new List<string>();
                foreach(var k in e.Elements()){
                    if(k.Name!="Key"&&k.Name!="Point")throw new InvalidDataException(key+": expected Key or Point");
                    keys.Add(Attr(k,"time")+":"+Attr(k,"value",Attr(k,"position"))+":"+Attr(k,"easing",Attr(e,"easing","linear")));
                }
                Field(p,"keys",string.Join(";",keys));
            }
            foreach(var a in e.Attributes())Field(p,a.Name.LocalName,a.Value);
        }
    }
    internal static partial class PrimitiveRegistry
    {
        private static void MotionFields(ComponentRegistry r)
        {
            r.Add(new ComponentDescriptor("motion",SceneStateScope.Attempt,Room(),T("type"),T("address"),T("keys"),T("subject","player"),B("autoStart",true),
                T("amplitude","1"),N("period",1,.0001,86400),N("speed",90),V("center"),V("radius",30,30),N("frequency",1,0,1000),B("smooth",true),
                N("phase"),N("delay",0,0,86400),Options("clock","Presentation","Gameplay"),Options("playback","loop","once","pingpong"),
                I("repeat",0,0,100000),B("reverse"),T("syncGroup"),T("onFinish"),Options("easing","linear","smooth","in","out","step"),
                N("near",0,0),N("far",100,0),N("from",1),N("to"),N("distance",30,0),V("offset")));
            r.Add(new ComponentDescriptor("spatialQuery",SceneStateScope.Attempt,T("query"),T("first"),T("second")));
        }
    }
}
