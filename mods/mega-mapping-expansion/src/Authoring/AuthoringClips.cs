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
        private static string Interpolate(XElement track,double t)
        {
            string easing=Attr(track,"easing","linear");
            switch(easing){
                case "linear":break;
                case "smooth":t=t*t*(3-2*t);break;
                case "in":t*=t;break;
                case "out":t=1-(1-t)*(1-t);break;
                default:throw new InvalidDataException("Unknown easing "+easing);
            }
            var a=Attr(track,"from").Split(',').Select(D).ToArray();
            var b=Attr(track,"to").Split(',').Select(D).ToArray();
            if(a.Length!=b.Length||a.Length>2)throw new InvalidDataException("Mismatched clip endpoints");
            return string.Join(",",a.Select((x,i)=>F(track.Name=="Frames"?Math.Round(x+(b[i]-x)*t):x+(b[i]-x)*t)));
        }
        private void ClipSteps(XElement output,XElement clip,string target,int depth,bool reverse)
        {
            if(depth>12)throw new InvalidDataException("Recursive animation");
            var list=clip.Elements().ToArray();
            if(reverse)Array.Reverse(list);
            foreach(var section in list){
                Spend(1);
                if(section.Name=="Hold"){output.Add(E("Wait","seconds",Attr(section,"seconds")));continue;}
                if(section.Name=="Event"){output.Add(E("Emit","target",Attr(section,"name")));continue;}
                if(section.Name=="PlayAnimation"){
                    ClipSteps(output,clips[Attr(section,"id")],target,depth+1,reverse^bool.Parse(Attr(section,"reverse","false")));continue;
                }
                bool back=reverse;
                var part=section;
                if(section.Name=="Exit"&&Attr(section,"reverse")=="enter"){
                    part=clip.Element("Enter");back=!back;
                    if(part==null)throw new InvalidDataException("Missing Enter section");
                }
                if(part.Name!="Enter"&&part.Name!="Exit"&&part.Name!="Segment")throw new InvalidDataException("Invalid animation section "+part.Name);
                var frames=part.Element("Frames");
                double duration=D(Attr(part,"duration","1"));
                int count=frames==null?(int)Math.Ceiling(duration*D(Attr(part,"fps","30"))):
                    Math.Abs(int.Parse(Attr(frames,"to"))-int.Parse(Attr(frames,"from")));
                if(count<1||count>240||duration<=0)throw new InvalidDataException("Use 1..240 clip steps and positive duration");
                var steps=new XElement("Sequence");
                for(int i=0;i<=count;i++){
                    int sample=back?count-i:i;
                    var effect=E("Effect","id",Unique());
                    foreach(var track in part.Elements()){
                        string path;
                        switch(track.Name.LocalName){
                            case "Move":path=".pose/position";break;
                            case "Scale":path=".pose/scale";break;
                            case "Rotate":case "Rotation":path=".pose/rotation";break;
                            case "Frames":path="/frame";break;
                            case "Opacity":path="/opacity";break;
                            case "Event":continue;
                            default:throw new InvalidDataException("Unknown animation track "+track.Name);
                        }
                        Spend(1);
                        effect.Add(E("Set","target",target+path,"value",Interpolate(track,(double)sample/count)));
                    }
                    Section("Effects").Add(effect);
                    steps.Add(new XElement("ClearEffects"),E("Action","op","effect","target",Attr(effect,"id")));
                    foreach(var mark in part.Elements("Event").Where(x=>int.Parse(Attr(x,"step"))==sample))steps.Add(E("Emit","target",Attr(mark,"name")));
                    if(i<count)steps.Add(E("Wait","seconds",Attr(part,"step",F(duration/count))));
                }
                Chunk(steps);
                if(section.Attribute("repeat")!=null){
                    var loop=E("Repeat","count",Attr(section,"repeat"));loop.Add(steps);output.Add(loop);
                }else output.Add(steps);
            }
        }
        private static void Chunk(XElement sequence)
        {
            var steps=sequence.Elements().ToArray();
            if(steps.Length<=60)return;
            sequence.RemoveNodes();
            for(int i=0;i<steps.Length;i+=60)sequence.Add(new XElement("Sequence",steps.Skip(i).Take(60)));
        }
        private void ExpandClips()
        {
            foreach(var sprite in root.Descendants("Sprite").Where(x=>x.Attribute("animation")!=null).ToArray()){
                string key=Take(sprite,"animation"),target=Attr(sprite,"id",Unique());
                sprite.SetAttributeValue("id",target);
                XElement clip;
                if(!clips.TryGetValue(key,out clip))throw new InvalidDataException("Unknown animation "+key);
                if(clip.Attribute("asset")!=null){
                    sprite.SetAttributeValue("asset",Attr(clip,"asset"));sprite.SetAttributeValue("playback",bool.Parse(Attr(clip,"loop","true"))?"loop":"once");
                    continue;
                }
                sprite.SetAttributeValue("playback","manual");
                var trigger=E("On","event",Take(sprite,"animationEvent","scene.ready"));
                var room=sprite.Ancestors("Screen").FirstOrDefault();
                if(room!=null&&Attr(trigger,"event").StartsWith("screen.",StringComparison.Ordinal))trigger.SetAttributeValue("screen",Attr(room,"number"));
                trigger.Add(E("PlayAnimation","id",key,"target",target));root.Add(trigger);
            }
            var compiled=new HashSet<string>();
            foreach(var play in root.Descendants("PlayAnimation").ToArray()){
                string key=Take(play,"id"),target=Take(play,"target",key);
                XElement clip;
                if(!clips.TryGetValue(key,out clip))throw new InvalidDataException("Unknown animation "+key);
                bool reverse=bool.Parse(Take(play,"reverse","false"));
                string name=target+".clip."+key+(reverse?".reverse":"");
                play.ReplaceWith(E("Emit","target",name+".play"));
                if(!compiled.Add(name))continue;
                var timeline=E("Timeline","id",name,"event",name+".play","channel","clip."+target,"retrigger","replace");
                ClipSteps(timeline,clip,target,0,reverse);
                string blend=Attr(clip,"blend","0");
                if(D(blend)>0){
                    var first=timeline.Descendants("Action").FirstOrDefault(x=>Attr(x,"op")=="effect");
                    if(first==null)throw new InvalidDataException("A blended clip needs a track");
                    var effect=Section("Effects").Elements().Single(x=>Attr(x,"id")==Attr(first,"target"));
                    var start=new XElement("Sequence");
                    foreach(var field in effect.Elements())
                        start.Add(E("Tween","target",Attr(field,"target"),"value",Attr(field,"value"),"duration",blend,"easing","smooth"));
                    start.Add(E("Wait","seconds",blend));
                    foreach(var field in effect.Elements())start.Add(E("Release","target",Attr(field,"target")));
                    timeline.AddFirst(start);
                }
                timeline.Add(E("Emit","target",name+".completed"));Chunk(timeline);root.Add(timeline);
            }
        }
    }
}
