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
        private static readonly HashSet<string> handlers=new HashSet<string>(
            "OnLand OnGrounded OnFall OnJump OnCharge OnIdle OnVisit OnReturn OnRegionEnter OnRegionExit OnCollect OnDeath".Split(' '));
        private void ExpandHandlers()
        {
            foreach(var e in root.Descendants().Where(x=>handlers.Contains(x.Name.LocalName)).ToArray()){
                if(e.Parent!=root&&e.Parent.Name!="Screen")throw new InvalidDataException(e.Name+" needs a single Screen or map scope");
                string room=Take(e,"screen",Attr(e.Parent,"number","0")),key=Take(e,"id",Unique());
                string name=e.Name.LocalName,ev="",watch="";
                switch(name){
                    case "OnLand":ev="landed";break;
                    case "OnJump":ev="jump";break;
                    case "OnReturn":ev="screen.return";break;
                    case "OnVisit":ev="screen.enter";break;
                    case "OnDeath":ev="death";break;
                    case "OnCollect":ev=Take(e,"target")+".pickedUp";break;
                    case "OnGrounded":watch="player.grounded";break;
                    case "OnIdle":watch="player.idleTime >= "+F(D(Take(e,"seconds")));break;
                    case "OnCharge":watch="charge.active and charge.heldFrames >= "+F(D(Take(e,"frames","0")));break;
                    case "OnFall":
                        string distance=Take(e,"distance");
                        double px=distance.EndsWith("screens")?360*D(distance.Substring(0,distance.Length-7)):D(distance);
                        if(px<=0)throw new InvalidDataException("Fall distance must be positive");
                        watch="player.fallDistance >= "+F(px);break;
                    default:
                        if(!regions.TryGetValue(Take(e,"region"),out watch))throw new InvalidDataException("Unknown region");
                        break;
                }
                string when=Take(e,"when","true");
                if(name=="OnRegionExit"||name=="OnRegionEnter"){
                    var old=watch.Replace("player.screen","screen.previous");
                    when="("+when+") and "+(name=="OnRegionExit"?old+" and not "+watch:watch+" and not "+old);
                    ev="screen.enter";watch="";
                }
                if(name=="OnVisit"&&e.Attribute("count")!=null)when="("+when+") and screen.visitCount == "+F(D(Take(e,"count")));
                if(watch!=""&&room!="0")watch="("+watch+") and player.screen == "+room;
                string signal=key+".request";
                var trigger=E(watch==""?"On":"OnTrue","id",key+".trigger","screen",watch==""?room:"0");
                if(watch=="")trigger.SetAttributeValue("event",ev);else trigger.SetAttributeValue("source",watch);
                foreach(var field in new[]{"chance","cooldown","clock"})if(e.Attribute(field)!=null)
                    trigger.SetAttributeValue(field,field=="clock"?Attr(e,field):Take(e,field));
                trigger.Add(E("Emit","target",signal));root.Add(trigger);
                e.Remove();e.Name="Timeline";e.SetAttributeValue("event",signal);e.SetAttributeValue("id",key);
                e.SetAttributeValue("when",when);
                if(bool.Parse(Take(e,"cancelOnExit","false"))||room!="0"&&Attr(e,"once")=="visit"){
                    if(room=="0")throw new InvalidDataException("cancelOnExit requires a screen");
                    e.SetAttributeValue("cancelRoom",room);
                }
                root.Add(e);
                Lifetime(e,key,room);
            }
            foreach(var step in root.Descendants("Shake").ToArray()){
                string key=Unique(),duration=Take(step,"duration",".3");
                Part(key,"view","screen","0");
                var f=E("Effect","id",key,"duration",duration,"fadeOut",duration);
                f.Add(E("Set","target",key+"/shake","value",Take(step,"strength")));Section("Effects").Add(f);
                step.ReplaceWith(E("Action","op","effect","target",key));
            }
        }
        private string FlagAlias(string flag)
        {
            string token=Unique();aliases[token]="variable:"+flag;return token;
        }
        private void Lifetime(XElement e,string key,string room)
        {
            string once=Take(e,"once","false"),commit=Take(e,"commit","started"),flag=Take(e,"flag",key+".played");
            if(e.Attribute("delay")!=null)e.AddFirst(E("Wait","seconds",Take(e,"delay")));
            var marks=e.Descendants("Commit").ToArray();
            if(once=="false"){foreach(var marker in marks)marker.Remove();return;}
            if(!new[]{"visit","attempt","save","session"}.Contains(once))throw new InvalidDataException(key+": unknown once scope");
            if((once=="save"||once=="session")&&Attr(root,"saveId")=="")throw new InvalidDataException(key+": provide a stable saveId");
            if(once=="session")e.SetAttributeValue("sessionFlag",flag);
            Section("Variables").Add(E("Variable","id",flag,"kind","Boolean","value","false","scope",once=="save"?"Save":"Attempt"));
            e.SetAttributeValue("when","not "+FlagAlias(flag)+" and ("+Take(e,"when","true")+")");
            if(once=="visit"){
                var reset=E("On","event","screen.exit","screen",room);
                reset.Add(E("Set","target",flag,"value","false"));root.Add(reset);
            }
            var set=E("Set","target",flag,"value","true");
            if(marks.Length>0){foreach(var marker in marks)marker.ReplaceWith(new XElement(set));}
            else if(commit=="started")e.AddFirst(set);
            else if(commit=="completed")e.Add(set);
            else throw new InvalidDataException(key+": use started, completed or a Commit step");
        }
    }
}
