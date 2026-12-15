using System;
using System.IO;
using System.Xml.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class PlacementCompiler
    {
        private void SurfaceResponse(XElement e)
        {
            string action=Take(e,"on","step");
            if(action!="step"&&action!="land")throw new InvalidDataException(e.Name+" on must be step or land");
            Part(id+".area","transform","screen",screen);
            Part(id+".floor","sensor","transform",id+".area","shape","surface","phase","scene","selection",Take(e,"selection",""));
            string active=Node("active","input","source",id+".floor.touching");
            var rule=new XElement("Rule",new XAttribute("id",id+".trigger"),new XAttribute("screen",screen),
                new XAttribute("event",action=="step"?"player.step":"landed"),new XAttribute("condition",active));
            Section("Rules").Add(rule);
            if(e.Name=="Footprints"){
                var mark=Part(id,"stamp","asset",Take(e,"asset"),"duration",Take(e,"duration","1.2"),
                    "capacity",Take(e,"capacity","16"),"layer",Take(e,"layer","surface"));
                if(e.Attribute("mask")!=null)Field(mark,"mask",Take(e,"mask"));
                rule.Add(new XElement("Action",new XAttribute("op","stamp"),new XAttribute("target",id),
                    new XAttribute("source",Node("feet","input","source","player.feet"))));
                Empty(e);return;
            }
            rule.Add(new XElement("Action",new XAttribute("op","playAudio"),new XAttribute("target",id)));
            e.Name="Sound";e.SetAttributeValue("follow","actor:player.feet");
            if(e.Attribute("polyphony")==null)e.SetAttributeValue("polyphony","4");
            Place(e);
        }
        private void Region(XElement e,string kind)
        {
            string position=Take(e,"position"),size=Take(e,"size",kind=="Collectible"?"14,14":"80,48");
            Part(id+".area","transform","screen",screen,"position",position);
            Part(id+".sensor","sensor","transform",id+".area","size",size,"phase","scene","initial","fire","hysteresis","2");
            if(kind=="Collectible"){
                string flag=id+".collected";
                Section("Variables").Add(new XElement("Variable",new XAttribute("id",flag),new XAttribute("kind","Boolean"),new XAttribute("value","false"),new XAttribute("scope",Take(e,"scope","Attempt"))));
                string available=Node("available","not","inputs",Node("taken","input","source","variable:"+flag));
                var rule=new XElement("Rule",new XAttribute("id",id+".pickup"),new XAttribute("condition",available),new XAttribute("event",id+".sensor.enter"));
                rule.Add(new XElement("Action",new XAttribute("op","set"),new XAttribute("target",flag),new XAttribute("value","true")));
                rule.Add(new XElement("Action",new XAttribute("op","emit"),new XAttribute("target",id+".pickedUp")));
                Section("Rules").Add(rule);
                Part(id,"sprite","transform",id+".area","asset",Take(e,"asset"),"origin",Take(e,"origin","0,0"),"layer",Take(e,"layer","world"));
                Bind(available,id+"/visible");Bind(available,id+".sensor/enabled");
            }else{
                string inside=Node("inside","input","source",id+".sensor.touching");
                if(kind=="Prompt"){
                    Part(id+".label","transform","parent",id+".area","position",Take(e,"offset","0,-32"),"visible","false");
                    Part(id,"text","transform",id+".label","value",Take(e,"value"),"layer",Take(e,"layer","foreground"),"font",Take(e,"font","menu"));
                    Bind(inside,id+".label/visible");
                }else{
                    var sound=Part(id,"audio","path",Take(e,"path"),"transform",id+".area","loop","true","bus",Take(e,"bus","Ambience"),
                        "fadeIn",Take(e,"fadeIn",".45"),"fadeOut",Take(e,"fadeOut",".65"),"volume",Take(e,"volume","1"));
                    if(e.Attribute("duckBy")!=null)Field(sound,"duckBy",Take(e,"duckBy"));
                    Bind(inside,id+"/playing");
                }
            }
            Empty(e);
        }
        private void Outline(XElement e)
        {
            double width=D(Take(e,"width","1"));
            if(width<=0||width>12)throw new InvalidDataException("Outline width must be positive and at most 12");
            string capture=id+".body";
            Part(capture,"capture","stage","background","selection",Take(e,"selection","actor:player"),"enabled","false");
            Bind(Here(),capture+"/enabled");
            Part(id,"material","capture",capture,"color",Take(e,"color","#82ceff"),"opacity",Take(e,"opacity",".8"),"channel","alpha");
            for(int i=0;i<8;i++){
                double a=Math.PI*i/4;
                string edge=id+".edge"+i;
                Part(edge+".pose","transform","screen",screen,"position",F(Math.Round(Math.Cos(a)*width))+","+F(Math.Round(Math.Sin(a)*width)));
                Part(edge,"sprite","transform",edge+".pose","material",id,"layer","world");
            }
            Empty(e);
        }
    }
}
