using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace WorldsmithExtension
{
    internal static class SceneLogic
    {
        internal static readonly string[] Kinds={"Counter","Switch","Condition","Binding","Zone","Sequence","StateMachine","Animate","Timer","Meter","On"};
        internal static readonly string[] Properties={"intensity","opacity","volume","radius","rotation","position","scale","visible","enabled","offset","frame","playing","color","tint","speed"};
        internal static string[] Suggestions(string xml)
        {
            var list=new List<string>{"player.grounded","player.position","player.screen","player.facingLeft","player.center","screen.elapsed","screen.visited","screen.visitCount","charge.active","screen.enter","jump"};
            foreach(var e in XDocument.Parse(xml).Descendants().Where(x=>x.Attribute("id")!=null)){
                string id=(string)e.Attribute("id");list.Add(id);
                switch(e.Name.LocalName){
                    case "Meter":case "Timer":case "Counter":case "Sequence":list.Add(id+".value");list.Add(id+".progress");list.Add(id+".completed");break;
                    case "Switch":case "Flag":list.Add(id+".enabled");break;
                    case "Sensor":case "Zone":list.Add(id+".touching");list.Add(id+".enter");break;
                    case "StateMachine":list.Add(id+".state");break;
                }
            }
            return list.Distinct().OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        }
        private static string Id(string value)
        {
            if(value==null||!Regex.IsMatch(value,@"^[A-Za-z_][A-Za-z0-9_.-]{0,95}$"))throw new InvalidDataException("Enter a short ID without spaces.");
            return value;
        }
        internal static double Number(string s)
        {
            double n;if(!double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out n)||double.IsNaN(n)||double.IsInfinity(n))throw new InvalidDataException("Use decimal numbers with a dot.");
            return n;
        }
        internal static XElement Build(string kind,string id,int screen,string source,string op,string value,string target,string property,string[] rows)
        {
            var e=new XElement(kind,new XAttribute("id",Id(id)));
            switch(kind){
                case "Counter":case "Timer":case "Meter":
                    if(Number(value)<=0)throw new InvalidDataException("Enter a positive limit.");
                    e.SetAttributeValue(kind=="Timer"?"duration":"max",value);if(kind=="Timer")e.SetAttributeValue("autoStart",true);break;
                case "Switch":e.SetAttributeValue("initial",bool.Parse(value));break;
                case "Condition":
                    if(source.Length==0||value.Length==0)throw new InvalidDataException("Choose a source and comparison value.");
                    e.SetAttributeValue("when",source+" "+op+" "+value);break;
                case "Binding":case "Animate":
                    if(!Properties.Contains(property))throw new InvalidDataException("Choose a property.");
                    e.Name="Animate";e.SetAttributeValue("target",Id(target)+"/"+property);
                    if(kind=="Binding"){
                        if(source.Length==0)throw new InvalidDataException("Choose a signal.");
                        e.Name="Binding";e.SetAttributeValue("source",source);break;
                    }
                    double last=-1;
                    foreach(string row in rows){
                        string[] pair=row.Trim().Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
                        if(pair.Length<2||pair.Length>3)throw new InvalidDataException("Use one time and value per line.");
                        double t=Number(pair[0]);if(t<0||t<=last)throw new InvalidDataException("Times must increase from zero.");
                        string ease=pair.Length==3?pair[2]:"linear";
                        if(!new[]{"linear","smooth","step","in","out"}.Contains(ease))throw new InvalidDataException("Unknown easing.");
                        foreach(var n in pair[1].Split(','))Number(n);
                        e.Add(new XElement("Key",new XAttribute("time",pair[0]),new XAttribute("value",pair[1]),new XAttribute("easing",ease)));last=t;
                    }
                    if(rows.Length<2||last<=0)throw new InvalidDataException("Add at least two keys.");
                    e.SetAttributeValue("duration",last);e.SetAttributeValue("playback",op);break;
                case "Sequence":
                    var steps=value.Split(',').Select(s=>Id(s.Trim()));e.SetAttributeValue("order",string.Join(",",steps));e.SetAttributeValue("onMistake","reset");break;
                case "Zone":
                    var r=value.Split(',').Select(Number).ToArray();if(r.Length!=4||r[2]<=0||r[3]<=0||r[0]<0||r[1]<0||r[0]+r[2]>480||r[1]+r[3]>360)throw new InvalidDataException("Keep the rectangle within 480 × 360.");
                    e.SetAttributeValue("screen",screen);e.SetAttributeValue("rect",value);e.Add(new XElement("Gameplay",new XAttribute(op,"disabled")));break;
                case "On":e.SetAttributeValue("event",Id(source));e.Add(new XElement(op,new XAttribute("target",Id(target))));break;
                case "StateMachine":
                    var states=new Dictionary<string,XElement>();
                    foreach(string row in rows){
                        var fields=row.Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
                        if(fields.Length!=3)throw new InvalidDataException("Use state, event and destination on each line.");
                        foreach(string key in new[]{Id(fields[0]),Id(fields[2])})if(!states.ContainsKey(key)){states.Add(key,new XElement("State",new XAttribute("id",key)));e.Add(states[key]);}
                        states[fields[0]].Add(new XElement("Transition",new XAttribute("event",Id(fields[1])),new XAttribute("to",fields[2])));
                    }
                    if(!states.ContainsKey(value))throw new InvalidDataException("Choose an initial state from the rows.");
                    e.SetAttributeValue("initial",value);break;
                default:throw new InvalidDataException("Choose a tool.");
            }
            return e;
        }
        internal static double Preview(XElement track,double time)
        {
            var keys=track.Elements("Key").ToArray();double prev=Number(keys[0].Attribute("value").Value.Split(',')[0]),start=(double)keys[0].Attribute("time");
            if(time<start)return prev;
            foreach(var key in keys.Skip(1)){
                double value=Number(key.Attribute("value").Value.Split(',')[0]),end=(double)key.Attribute("time");
                if(time<end){
                    double x=(time-start)/(end-start);string ease=(string)key.Attribute("easing");
                    if(ease=="smooth")x=x*x*(3-2*x);if(ease=="step")x=0;if(ease=="in")x*=x;if(ease=="out")x=1-(1-x)*(1-x);
                    return prev+x*(value-prev);
                }
                start=end;prev=value;
            }
            return prev;
        }
    }
}
