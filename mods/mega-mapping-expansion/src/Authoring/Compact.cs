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
        private static readonly HashSet<string> LogicTypes=new HashSet<string>(("Counter Flag Switch Latch Timer Stopwatch Cooldown Meter Progress Accumulator Gate TriggerGroup Sequence RandomChoice RandomRange WeightedChoice ShuffleBag MultiGate FlipFlop DoOnce Threshold Lookup").Split(' '));
        private static readonly HashSet<string> Triggers=new HashSet<string>("On OnChanged OnReached OnEnter OnExit OnTrue OnFalse OnCrossed OnHeld Every After OnFirstVisit OnLoad OnRestart OnCompleted".Split(' '));
        private static readonly HashSet<string> Motions=new HashSet<string>("Pulse Oscillate Spin Orbit Noise Animate FollowPath Proximity LookAt MaintainDistance FollowNearest".Split(' '));
        private readonly Dictionary<string,XElement> tracks=new Dictionary<string,XElement>();
        private static string Attr(XElement e,string k,string fallback=""){return (string)e.Attribute(k)??fallback;}
        private static string Braces(string s){return s.StartsWith("{")?s:"{"+s+"}";}
        private void PrepareSyntax()
        {
            foreach(var section in root.Elements().Where(e=>new[]{"Logic","Conditions","Counters","Blackboard"}.Contains(e.Name.LocalName)).ToArray()){
                if(section.HasAttributes)throw new InvalidDataException(section.Name+" takes no attributes");
                foreach(var e in section.Elements().ToArray()){
                    e.Remove();
                    if(e.Name=="Variable")Section("Variables").Add(e);
                    else section.AddBeforeSelf(e);
                }
                section.Remove();
            }
            foreach(var v in root.Elements("Variables").Elements("Variable"))aliases[Attr(v,"id")]="variable:"+Attr(v,"id");
            foreach(var e in root.Elements("Condition"))if(!conditions.Add(Attr(e,"id")))throw new InvalidDataException("Duplicate condition "+Attr(e,"id"));
            foreach(var track in root.Elements().Where(e=>e.Name=="KeyframeTrack"||e.Name=="Path").ToArray()){
                tracks.Add(Take(track,"id"),track);track.Remove();
            }
            foreach(var state in root.Descendants("RoomState").ToArray()){
                state.Name="StateMachine";if(state.Attribute("initial")==null)state.SetAttributeValue("initial",state.Elements("State").Select(s=>Attr(s,"id")).FirstOrDefault());
            }
            var machines=root.Descendants("StateMachine").ToArray();
            foreach(var machine in machines)aliases[Attr(machine,"id")+".state"]="variable:"+Attr(machine,"id")+".state";
            foreach(var request in root.Descendants("SetState").Select(a=>new{Target=Attr(a,"target"),Value=Attr(a,"value")}).Distinct().ToArray()){
                var machine=machines.FirstOrDefault(m=>Attr(m,"id")==request.Target);
                if(machine==null||!machine.Elements("State").Any(s=>Attr(s,"id")==request.Value))throw new InvalidDataException("Unknown state "+request.Target+"."+request.Value);
                foreach(var s in machine.Elements("State"))if(Attr(s,"id")!=request.Value)
                    s.Add(E("Transition","event",request.Target+".change."+request.Value,"to",request.Value));
            }
            foreach(var e in root.Elements().Where(e=>e.Name=="Condition"||MappingFiles.Standalone(e.Name.LocalName)&&e.Name!="Screen"&&e.Name!="Screens"&&e.Name!="Timeline"&&e.Name!="Cutscene").ToArray()){
                e.Remove();id=Take(e,"id",Unique());screen=Take(e,"screen","0");
                if(e.Name=="Rule"){Trigger(e,"");}
                else if(e.Name=="Binding"){
                    string target=Take(e,"target");
                    Section("Bindings").Add(E("Bind","id",id,"target",target,"source",Expression(Take(e,"source"))));Empty(e);
                }else if(e.Name=="Condition"){
                    var source=Expression(Take(e,"when"));
                    Section("Graph").Add(E("Node","id",id,"op","pass","inputs",source));Empty(e);
                }else ExpandObject(e,"",0);
            }
        }
        private int expandedChildren;
        private void ExpandObject(XElement e,string parent,int depth)
        {
            if(depth>24||++expandedChildren>8192)throw new InvalidDataException("Group expansion limit exceeded");
            if(e.Attribute("preset")!=null)Inherit(e,Take(e,"preset"),0);
            ExpandSugar(e);
            string kind=e.Name.LocalName;
            if(kind=="Cutscene"||kind=="Timeline"){e.SetAttributeValue("id",id);e.SetAttributeValue("screen",screen);root.Add(e);return;}
            if(Triggers.Contains(kind)){Trigger(e,"");return;}
            if(Motions.Contains(kind)){Motion(e,"");return;}
            if(kind=="Repeat"||kind=="Group"||kind=="Zone"){
                string owner=id;int n=kind=="Repeat"?int.Parse(Take(e,"count"),CultureInfo.InvariantCulture):1;
                if(n<1||n>1024)throw new InvalidDataException("Repeat count must be in 1..1024");
                var shift=SceneValue.Parse(SceneValueKind.Vector2,Take(e,"offset","0,0"));
                if(kind=="Zone"){
                    var sensor=new XElement("Sensor",e.Attributes());SensorRect(sensor);
                    if(sensor.Attribute("phase")==null)sensor.SetAttributeValue("phase","scene");
                    if(sensor.Attribute("initial")==null)sensor.SetAttributeValue("initial","fire");
                    Place(sensor);
                }
                for(int j=0;j<n;j++){
                    string group=owner+(n>1?".i"+j:"");
                    if(kind!="Zone"){
                        var t=Part(group,"transform","screen",screen,"position",Attr(e,"position",F(j*shift.X)+","+F(j*shift.Y)));
                        if(parent!="")Field(t,"parent",parent);
                        foreach(var a in new[]{"rotation","scale","visible"})if(e.Attribute(a)!=null)Field(t,a,Attr(e,a));
                        Part(group+".style","groupStyle","opacity",Attr(e,"opacity","1"));
                    }
                    int i=0;
                    foreach(var raw in e.Elements()){
                        var child=new XElement(raw);
                        foreach(var a in child.DescendantsAndSelf().Attributes())
                            a.Value=System.Text.RegularExpressions.Regex.Replace(a.Value.Replace("{index}",j.ToString()),@"\bindex\b",m=>kind=="Repeat"?j.ToString():m.Value);
                        id=Take(child,"id",group+".child"+(++i));if(n>1&&raw.Attribute("id")!=null&&!Attr(raw,"id").Contains("{index}"))id+=".i"+j;
                        if(child.Attribute("preset")!=null)Inherit(child,Take(child,"preset"),0);
                        if(Triggers.Contains(child.Name.LocalName)){Trigger(child,owner);continue;}
                        if(kind=="Zone"&&(child.Name=="Gameplay"||child.Name=="Player"||child.Name=="TimeControl"))child.SetAttributeValue("zone",owner);
                        if(kind!="Zone"&&Motions.Contains(child.Name.LocalName)){Motion(child,group);continue;}
                        if(kind!="Zone"&&new[]{"Sprite","Light","Text","Mesh","Emitter","Sound","Prop","ScrollingImage","Group"}.Contains(child.Name.LocalName))
                            child.SetAttributeValue("tags",(Attr(child,"tags")+";"+Attr(e,"tags")+";"+owner).Trim(';').Replace(";;",";"));
                        ExpandObject(child,kind=="Zone"?parent:group,depth+1);
                    }
                }
                id=owner;return;
            }
            foreach(var item in e.Elements().Where(x=>Triggers.Contains(x.Name.LocalName)||Motions.Contains(x.Name.LocalName)).ToArray()){
                item.Remove();
                if(item.Attribute("preset")!=null)Inherit(item,Take(item,"preset"),0);
                if(Triggers.Contains(item.Name.LocalName))Trigger(item,id);else Motion(item,id);
            }
            if(LogicTypes.Contains(kind)){Logic(e);return;}
            if(kind=="StateMachine"){Machine(e);return;}
            if(Interaction(e,parent))return;
            if(Special(e))return;
            if(kind=="Sensor")SensorRect(e);
            if(kind=="Light"&&e.Attribute("visible")!=null)e.SetAttributeValue("enabled",Take(e,"visible"));
            if(kind=="Ending"||kind=="EndingPresentation"){var p=Part(id,kind=="Ending"?"ending":"endingPresentation");if(kind=="Ending")Field(p,"screen",screen);foreach(var a in e.Attributes())Field(p,a.Name.LocalName,a.Value);return;}
            Place(e);
            if(parent!=""){
                var t=Section("Components").Elements().LastOrDefault(x=>Attr(x,"id")==id+".pose");
                if(t!=null){Field(t,"parent",parent);InheritOpacity(id,kind,parent);}
            }
        }
        private static void SensorRect(XElement e)
        {
            if(e.Attribute("rect")==null)return;
            var r=Rect(e);
            e.SetAttributeValue("position",F(r[0]+r[2]/2)+","+F(r[1]+r[3]/2));
            e.SetAttributeValue("size",F(r[2])+","+F(r[3]));
        }
        private void Logic(XElement e)
        {
            string type=e.Name.LocalName;
            if(type=="TriggerGroup"){type="Gate";var requirements=Take(e,"require").Split(',');e.SetAttributeValue("when",string.Join(Take(e,"mode","all")=="any"?" or ":" and ",requirements.Select(s=>"("+s.Trim()+")")));}
            var p=Part(id,"logic","type",type,"screen",screen);
            string scope=Take(e,"scope","Attempt");
            Field(p,"scope",scope);
            string start=Take(e,"initial",type=="Cooldown"?"0":type=="Meter"?Attr(e,"max","100"):type=="Timer"?Attr(e,"duration","1"):Attr(e,"min","0"));
            bool flag=" Switch Flag Latch DoOnce FlipFlop Gate ".Contains(" "+type+" ");
            if(start=="true"||start=="false")start=start=="true"?"1":"0";
            Field(p,"initial",start);
            if(type=="Timer"||type=="Cooldown")Field(p,"max",Attr(e,"duration","1"));

            if(type=="Threshold")Field(p,"max","1");
            if(flag)Field(p,"max","1");
            if(type=="Meter"&&e.Attribute("max")==null)e.SetAttributeValue("max","100");
            if(scope=="Save")Section("Variables").Add(E("Variable","id",id+".saved","kind","Number","scope","Save","value",start));
            if(scope=="Save")Section("Variables").Add(E("Variable","id",id+".metadata","kind","Text","scope","Save","value",""));
            if(e.Attribute("startOn")!=null){var on=E("On","event",Take(e,"startOn"));on.Add(E("Start","target",id));Trigger(on,id);}
            if(e.Attribute("when")!=null)Field(p,"condition",Expression(Take(e,"when")));
            if(e.Attribute("source")!=null)Field(p,"source",Expression(Take(e,"source")));
            if(e.Attribute("draining")!=null)Field(p,"condition",Expression(Take(e,"draining")));
            if(e.Attribute("order")!=null)Field(p,"values",Take(e,"order"));
            if(e.Attribute("options")!=null)Field(p,"values",Take(e,"options"));
            foreach(var a in e.Attributes().ToArray())Field(p,a.Name.LocalName,Take(e,a.Name.LocalName));
            if(e.HasElements)throw new InvalidDataException(id+": unexpected "+e.Elements().First().Name);
        }
        private XElement ActionElement(XElement item)
        {
            if(item.Name=="Action")return new XElement(item);
            if(item.Name=="Spawn")return SpawnAction(item);
            if(item.Name=="PlaySound"){
                var audio=new XElement(item);audio.Name="Sound";
                string saved=id;id=Unique();audio.SetAttributeValue("spatial",Attr(audio,"position")==""?"global":"stereo");
                Place(audio);var play=E("Action","op","playAudio","target",id);id=saved;return play;
            }
            string op=item.Name.LocalName;
            if(op=="SetState")return E("Action","op","emit","target",Attr(item,"target")+".change."+Attr(item,"value"));
            if(op=="Flash"){
                string effect=Unique(),duration=Attr(item,"duration",".2");
                var f=E("Effect","id",effect,"duration",duration,"fadeOut",duration,"priority","40");
                f.Add(E("Set","target",Attr(item,"target")+"/intensity","value",Attr(item,"value","1"),"mode","add"));Section("Effects").Add(f);
                return E("Action","op","effect","target",effect);
            }
            if(op=="ForceWin")return E("Action","op","show","target",Attr(item,"target")+"/condition");
            if(op=="SkipScene"||op=="ReturnPrevious"||op=="RestartRoom")item.SetAttributeValue("target",Attr(item,"target","player"));
            var a=new XElement("Action",item.Attributes());
            a.SetAttributeValue("op",char.ToLowerInvariant(op[0])+op.Substring(1));
            if(item.HasElements)throw new InvalidDataException("Unexpected nested "+op+" action");
            return a;
        }
        private void Trigger(XElement e,string owner)
        {
            string kind=e.Name.LocalName,key=Take(e,"id",Unique()),ev=Take(e,"event",""),when=Take(e,"when","");
            string room=Take(e,"screen",screen);
            if(kind=="Rule")kind="On";
            if(kind=="OnEnter"||kind=="OnExit"||kind=="OnCompleted"){
                string target=Take(e,"target",owner==""?"screen":owner);
                ev=target+(kind=="OnEnter"?".enter":kind=="OnExit"?".exit":".completed");
            }else if(kind=="OnFirstVisit"){ev="screen.enter";when="not screen.visited"+(when==""?"":" and ("+when+")");}
            else if(kind=="OnLoad"||kind=="OnRestart")ev=kind=="OnLoad"?"scene.loaded":"scene.restarted";
            else if(kind!="On"){
                string watch=Unique(),v=Take(e,"source",when);when="";
                string duration=Take(e,"seconds",Take(e,"duration","0"));
                var trigger=Part(watch,"watch","screen",room,"eventType",kind,"duration",duration,"value",Take(e,"value","0"),"direction",Take(e,"direction","both"),"clock",Attr(e,"clock","Gameplay"));
                if(v!="")Field(trigger,"source",Expression(v));
                if(kind=="OnHeld")when=v;
                ev=watch+".fired";
            }
            if(ev=="player.jump")ev="jump";
            var rule=E("Rule","id",key,"event",ev,"screen",room);
            if(when.StartsWith("chance(")&&when.EndsWith(")")){rule.SetAttributeValue("chance",when.Substring(7,when.Length-8));when="";}
            if(when!="")rule.SetAttributeValue("condition",Expression(when));
            if(e.Attribute("debounce")!=null)e.SetAttributeValue("cooldown",Take(e,"debounce"));
            foreach(var a in e.Attributes())rule.Add(new XAttribute(a));
            foreach(var a in e.Elements()){
                if(a.Name=="StartDialogue"||a.Name=="StopDialogue"){
                    string npc=Attr(a,"target");bool begin=a.Name=="StartDialogue";
                    rule.Add(E("Action","op",begin?"hide":"show","target",npc+"/interrupt"),E("Action","op",begin?"show":"hide","target",npc+"/forceTalk"));
                }else rule.Add(ActionElement(a));
            }
            Section("Rules").Add(rule);
        }
        private void Machine(XElement e)
        {
            string state=id+".state",initial=Take(e,"initial"),scope=Take(e,"scope","Attempt");
            var states=e.Elements("State").Select(s=>Attr(s,"id")).ToArray();
            if(!states.Contains(initial)||states.Distinct().Count()!=states.Length||states.Any(s=>s==""||s.Contains("'")))throw new InvalidDataException(id+": invalid state names");
            Section("Variables").Add(E("Variable","id",state,"kind","Text","value",initial,"scope",scope));
            foreach(var s in e.Elements("State")){
                string name=Attr(s,"id"),active=state+" == '"+name+"'";
                foreach(var mode in new[]{"Enter","Exit"}){
                    var block=s.Element(mode);if(block==null)continue;
                    var rule=E("On","event",id+"."+name+"."+mode.ToLowerInvariant());rule.Add(block.Elements());Trigger(rule,id);
                }
                foreach(var tr in s.Elements("Transition")){
                    string dest=Attr(tr,"to");if(!states.Contains(dest))throw new InvalidDataException(id+": unknown state "+dest);
                    string guard=active+(tr.Attribute("when")==null?"":" and ("+Attr(tr,"when")+")");
                    var rule=tr.Attribute("event")!=null?E("On","event",Attr(tr,"event"),"when",guard):
                        E("OnHeld","seconds",Attr(tr,"after","0"),"when",guard);
                    rule.Add(E("Emit","target",id+"."+name+".exit"),E("Set","target",state,"value",dest),E("Emit","target",id+"."+dest+".enter"));
                    rule.Add(tr.Elements());
                    Trigger(rule,id);
                }
            }
            var begin=E("On","event","scene.ready","when",state+" == '"+initial+"'");begin.Add(E("Emit","target",id+"."+initial+".enter"));Trigger(begin,id);
        }
    }
}
