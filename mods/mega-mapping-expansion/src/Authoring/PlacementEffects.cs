using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Collections.Generic;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class PlacementCompiler
    {
        private void Water(XElement e)
        {
            var r=Rect(e);bool pool=e.Name=="Water";
            Part(id+".pose","transform","screen",screen,"position",F(r[0])+","+F(r[1]));r[0]=r[1]=0;
            Part(id+".image","capture","stage","world","selection",Take(e,"selection",""),"exclude",Take(e,"exclude",""),"enabled","false");
            Bind(Here(),id+".image/enabled");
            Part(id+".glass","material","capture",id+".image","color",Take(e,"color","#c9e6ef"));
            var surface=Part(id,"receiver","mode","reflection","transform",id+".pose","material",id+".glass","outline",Box(r),
                "projection",Take(e,"projection",pool?"0,.65":"0,.25"),"opacity",Take(e,"opacity",pool?".67":".38"),
                "ripple",Take(e,"ripple",pool?"1.6":".25"),"depthFade",Take(e,"depthFade",".62"),"perspective",Take(e,"perspective",".04"),
                "layer",Take(e,"layer","surface"),"z",Take(e,"z","0"));
            foreach(string field in new[]{"waveField","underwater","depthMap","breaker","wavelength","waveSpeed","glint","glintX","foam","refraction"})if(e.Attribute(field)!=null)Field(surface,field,Take(e,field));
            Empty(e);
        }
        private void Darkness(XElement e,bool torch)
        {
            var here=Here();string origin=id+".origin";
            Part(origin,"transform","screen",screen);
            Part(id+".black","material","color","#000000");
            Part(id+".base","mesh","geometry","polygon","outline","0,0;480,0;480,360;0,360","material",id+".black","transform",origin,"captureOnly","true");
            var list=new List<string>{id+".base"};
            string opacity=Take(e,"amount",".95"),actor=Take(e,"playerAmount","");
            if(torch){
                var reveal=new XElement("Reveal",new XAttribute("follow","actor:player.hand"),new XAttribute("direction","player.facing"),
                    new XAttribute("cone",Take(e,"cone","50")),new XAttribute("radius",Take(e,"radius","120")),new XAttribute("softness",Take(e,"softness",".3")));
                e.Add(reveal);
            }
            foreach(var reveal in e.Elements("Reveal").ToArray()){
                string key=id+".beam"+list.Count;
                if(reveal.Attribute("rect")!=null){
                    var rect=Rect(reveal);
                    Part(key+".paper","material","color","#ffffff","opacity",Take(reveal,"amount","1"));
                    Part(key,"mesh","transform",origin,"material",key+".paper","geometry","polygon","outline",Box(rect),"captureOnly","true","z","1");
                    Empty(reveal);reveal.Remove();list.Add(key);continue;
                }
                var light=Part(key,"light","transform",Pose(reveal,key+".pose"),"captureOnly","true","z","1");
                foreach(var a in reveal.Attributes().ToArray())Field(light,a.Name.LocalName,Take(reveal,a.Name.LocalName));
                Empty(reveal);reveal.Remove();list.Add(key);
            }
            Empty(e);
            Action<string,string,string> capture=(key,stage,selection)=>{
                Part(id+key,"capture","stage",stage,"selection",selection,"enabled","false");Bind(here,id+key+"/enabled");
            };
            Action<string,string,string,string,string,bool> draw=(key,texture,layer,tint,blend,only)=>{
                var paint=Part(id+key+".paint","material","capture",id+texture,"color",tint,"blend",blend);
                if(key==".shade")Field(paint,"opacity",opacity);
                if(key==".restore")Field(paint,"opacity",F(1-D(actor)));
                Part(id+key,"sprite","material",id+key+".paint","transform",origin,"layer",layer,"captureOnly",only?"true":"false",
                    "z",key==".restore"?"101":key==".shade"?"100":key==".cover"?"1":"0");
            };
            capture(".mask","world",string.Join(";",list));
            draw(".shade",".mask","composite","#ffffff","multiply",false);
            if(actor=="")return;
            capture(".actor","world","actor:player");
            capture(".front","world","native.foreground");
            draw(".erase",".actor","surface","#000000","alpha",false);
            draw(".body",".actor","surface","#ffffff","alpha",true);
            draw(".cover",".front","surface","#000000","alpha",true);
            capture(".visible","foreground",id+".body;"+id+".cover");
            draw(".restore",".visible","composite","#ffffff","add",false);
        }
    }
}
