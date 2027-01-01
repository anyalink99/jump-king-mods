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
        private void InheritOpacity(string child,string kind,string parent)
        {
            string field=kind=="Light"?"intensity":kind=="Sound"?"volume":kind=="Sprite"?"opacity":"";
            if(field=="")return;
            var components=Section("Components");
            while(parent!=""){
                string value=ExprNode("input",null,parent+".style/opacity");
                Section("Bindings").Add(E("Bind","id",Unique(),"target",child+"/"+field,"mode","multiply","source",value,"priority","10"));
                var transform=components.Elements().First(c=>Attr(c,"id")==parent);
                var a=transform.Elements().FirstOrDefault(f=>Attr(f,"name")=="parent");parent=a==null?"":Attr(a,"value");
            }
        }
        private bool Interaction(XElement e,string parent)
        {
            if(e.Name=="LightSensor"){
                Part(id+".point","transform","screen",screen,"position",Take(e,"position"));
                Logic(E("Threshold","source","brightness("+id+".point)","value",Take(e,"threshold",".5")));
                Empty(e);return true;
            }
            if(e.Name!="Interactable")return false;
            string pos=Take(e,"position"),button=Take(e,"input","up");double radius=D(Take(e,"radius","24"));
            if(radius<=0||button=="")throw new InvalidDataException(id+": check input and radius");
            var area=Part(id+".area","transform","screen",screen,"position",pos);
            if(parent!="")Field(area,"parent",parent);
            Part(id,"sensor","transform",id+".area","shape","disc","size",F(2*radius)+","+F(2*radius),"phase","scene","initial","fire");
            if(e.Attribute("prompt")!=null){
                Part(id+".label","transform","parent",id+".area","position","0,-32","visible",Braces(id+".touching"));
                Part(id+".caption","text","transform",id+".label","value",Take(e,"prompt"),"layer","foreground");
            }
            string input=button=="jump"?"charge.active":(button=="left"||button=="right"?"x":"y")+"(input.direction) "+(button=="up"||button=="left"?"lt":"gt")+" 0";
            if(!new[]{"up","down","left","right","jump"}.Contains(button))input=button+".pressed";
            var on=E("OnTrue","when",id+".touching and "+input);on.Add(E("Emit","target",id+".interact"));Trigger(on,id);
            Empty(e);return true;
        }
        private bool SceneElement(XElement e)
        {
            if(e.Name=="ProgressBar"){
                var r=Rect(e);string source=Take(e,"source").Trim('{','}');
                Part(id+".fill","material","color",Take(e,"color","#ffffff"));
                Part(id+".pose","transform","screen",screen,"position",F(r[0])+","+F(r[1]),"scale","{vec(clamp("+source+",0,1),1)}");
                r[0]=r[1]=0;
                Part(id,"mesh","transform",id+".pose","material",id+".fill","geometry","polygon","outline",Box(r),"layer",Take(e,"layer","hud"));
                Empty(e);return true;
            }
            if(e.Name=="NumberDisplay"){
                string source=Take(e,"source").Trim('{','}'),asset=Take(e,"asset"),transition=Take(e,"transition","none"),duration=Take(e,"duration",".15");
                var pos=SceneValue.Parse(SceneValueKind.Vector2,Take(e,"position","0,0"));
                int digits=int.Parse(Take(e,"digits","2"));if(digits<1||digits>10)throw new InvalidDataException(id+": use 1..10 digits");
                bool zeros=bool.Parse(Take(e,"leadingZeros","false"));double spacing=D(Take(e,"spacing","8"));
                for(int i=0;i<digits;i++){
                    string key=id+".digit"+i,place=F(Math.Pow(10,digits-i-1)),n="floor(max(0,number("+source+")) / "+place+")";
                    Part(key+".pose","transform","screen",screen,"position",F(pos.X+i*spacing)+","+F(pos.Y));
                    Part(key,"sprite","asset",asset,"transform",key+".pose","playback","manual","layer","hud","transition",transition,
                        "frameTransition",duration,"frame","{"+n+" - floor("+n+" / 10) * 10}","visible",zeros||i==digits-1?"true":"{"+source+" >= "+place+"}");
                }
                Empty(e);return true;
            }
            if(e.Name=="AreaName"){e.Name="Notification";if(e.Attribute("event")==null)e.SetAttributeValue("event","screen.enter");if(e.Attribute("position")==null)e.SetAttributeValue("position","240,60");}
            if(e.Name=="Notification"){
                var text=new XElement("Text",e.Attributes());text.SetAttributeValue("layer","hud");text.SetAttributeValue("visible","false");
                string ev=Take(text,"event"),duration=Take(text,"duration","2");Place(text);
                var timeline=E("Cutscene","id",id+".announcement","screen",screen,"event",ev);
                timeline.Add(E("Show","target",id+".pose"),E("Wait","seconds",duration),E("Hide","target",id+".pose"));root.Add(timeline);return true;
            }
            return false;
        }
        private void ExpandTimelines()
        {
            foreach(var e in root.Elements().Where(x=>x.Name=="Timeline"||x.Name=="Cutscene").ToArray()){
                e.Remove();bool cut=e.Name=="Cutscene";id=Attr(e,"id");screen=Attr(e,"screen","0");
                if(cut){
                    e.SetAttributeValue("cutscene","true");
                    string start=Take(e,"startOn",Attr(e,"event","screenEnter"));
                    e.SetAttributeValue("event",start=="screenEnter"?"screen.enter":start);
                    if(e.Attribute("stopEvent")==null)e.SetAttributeValue("stopEvent",id+".skip");
                    Part(id+".local.base","gameplay","screen",screen,"enabled","false");
                }
                if(Take(e,"scope","Attempt")=="Save"){
                    string key=id+".played";aliases[key]="variable:"+key;
                    Section("Variables").Add(E("Variable","id",key,"scope","Save","kind","Boolean","value","false"));
                    e.SetAttributeValue("when","not "+key+" and ("+Take(e,"when","true")+")");
                    e.AddFirst(E("Set","target",key,"value","true"));
                }
                if(e.Descendants("Say").Any()){aliases[id+".speaking"]="variable:"+id+".speaking";Section("Variables").Add(E("Variable","id",id+".speaking","kind","Boolean","scope","Attempt","value","false"));}
                var tree=new XElement("Tree",e.Attributes());
                if(e.Elements("At").Any()){
                    if(tree.Attribute("event")==null)tree.SetAttributeValue("event",id+".start");
                    var parallel=E("Node","op","parallel");
                    foreach(var at in e.Elements()){
                        if(at.Name!="At")throw new InvalidDataException(id+": use either absolute At times or sequential steps");
                        var branch=E("Node","op","sequence");branch.Add(E("Node","op","wait","seconds",Take(at,"time")));
                        var step=new XElement("Action",new XAttribute("op",Take(at,"action")),at.Attributes());branch.Add(Step(step,1));parallel.Add(branch);
                    }
                    tree.Add(parallel);
                }else tree.Add(Steps(e,"sequence",0));Section("Trees").Add(tree);
            }
        }
        private XElement Steps(XElement e,string op,int depth)
        {
            if(depth>24)throw new InvalidDataException(id+": timeline too deep");
            var branch=E("Node","op",op);
            foreach(var step in e.Elements())branch.Add(Step(step,depth+1));
            return branch;
        }
        private static XElement Act(string op,string target,params string[] fields)
        {
            var node=E("Node","op","action");var action=E("Action",fields);action.SetAttributeValue("op",op);action.SetAttributeValue("target",target);node.Add(action);return node;
        }
        private XElement Step(XElement step,int depth)
        {
            string name=step.Name.LocalName,local=id+".local.",target=Attr(step,"target"),duration=Attr(step,"duration","1");
            var result=E("Node","op","sequence");
            switch(name){
                case "ClearEffects":return E("Node","op","clear");
                case "Wait":return E("Node","op","wait","seconds",Attr(step,"seconds"));
                case "WaitEvent":case "WaitAnimation":return E("Node","op","waitEvent","target",name=="WaitAnimation"?target+".completed":Attr(step,"event",target));
                case "WaitUntil":if(Attr(step,"condition")=="dialogue.finished")return E("Node","op","waitCondition","source",Expression("not "+id+".speaking"));return E("Node","op","waitCondition","source",Expression(Attr(step,"condition",Attr(step,"when"))));
                case "WaitInput":return E("Node","op","waitCondition","source",Expression(Attr(step,"when","charge.active")));
                case "Parallel":return Steps(step,"parallel",depth);
                case "Sequence":return Steps(step,"sequence",depth);
                case "Loop":case "Repeat":result.SetAttributeValue("op","repeat");result.SetAttributeValue("count",Attr(step,"count","1"));result.Add(Steps(step,"sequence",depth));return result;
                case "If":
                    var test=E("Node","op","selector");var yes=Steps(step.Element("Then")??step,"sequence",depth);
                    yes.AddFirst(E("Node","op","check","source",Expression(Attr(step,"when"))));
                    test.Add(yes,step.Element("Else")==null?E("Node","op","wait","seconds","0"):Steps(step.Element("Else"),"sequence",depth));return test;
                case "Lock":
                    var policy=Part(local+"lock","gameplay","enabled","false","screen",screen,"priority","1000");
                    foreach(var a in step.Attributes())Field(policy,a.Name.LocalName,a.Value=="true"?"disabled":a.Value);
                    return Act("enable",local+"lock");
                case "Unlock":return Act("release",local+"lock");
                case "Say":
                    string key=local+Unique();
                    Part(key,"transform","screen",screen,"position",Attr(step,"position","240,300"),"visible","false");
                    Part(key+".line","text","layer","hud","transform",key,"value",(step.Attribute("speaker")==null?"":Attr(step,"speaker")+" – ")+Attr(step,"text"));
                    result.Add(Act("set",id+".speaking","value","true"),Act("show",key),E("Node","op","wait","seconds",Attr(step,"duration","2")),Act("hide",key),Act("set",id+".speaking","value","false"));return result;
                case "FadeIn":case "FadeOut":
                    if(target!="")break;
                    var view=Section("Components").Elements().FirstOrDefault(c=>Attr(c,"kind")=="view"&&c.Elements().Any(v=>Attr(v,"name")=="screen"&&Attr(v,"value")==screen));
                    if(view==null)view=Part(local+"view","view","screen",screen);
                    string fade=Attr(view,"id")+"/fade";
                    result.Add(Act("tween",fade,"value",name=="FadeIn"?"1":"0"),E("Node","op","wait","seconds",".001"),Act("tween",fade,"value",name=="FadeIn"?"0":"1","duration",duration),E("Node","op","wait","seconds",duration));return result;
                case "Move":
                    if(target=="camera"){
                        target=local+"camera";if(!Section("Components").Elements().Any(c=>Attr(c,"id")==target))Part(target,"camera","screen",screen=="0"?"1":screen);
                        result.Add(Act("show",target+"/active"));
                    }
                    result.Add(Act("tween",target.Contains("/")?target:target+"/position","value",Attr(step,"to"),"duration",duration,"easing",Attr(step,"easing","smooth")),E("Node","op","wait","seconds",duration));return result;
                case "Walk":
                    string walk=local+Unique(),x=Attr(step,"to").Split(',')[0];
                    Part(walk,"gameplay","enabled","false","walk",Attr(step,"direction","right"),"priority","2000");
                    result.Add(Act("enable",walk),E("Node","op","waitCondition","source",Expression("x(player.position) "+(Attr(step,"direction")=="left"?"le ":"ge ")+x)),Act("release",walk));return result;
            }
            var node=E("Node","op","action");node.Add(ActionElement(step));return node;
        }
    }
}
