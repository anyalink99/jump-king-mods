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
        private void ExpandNotifications()
        {
            foreach(var inline in root.Descendants("Notify").ToArray()){
                string signal=Unique();
                var item=new XElement("Notification",inline.Attributes());
                item.SetAttributeValue("event",signal);inline.ReplaceWith(E("Emit","target",signal));
                Section("Notifications").Add(item);
            }
            foreach(var block in root.Elements("Notifications").ToArray()){
                var styles=block.Elements("Style").ToDictionary(s=>Attr(s,"id"));
                int slot=0;
                foreach(var item in block.Elements().Where(x=>x.Name!="Style")){
                    if(item.Name!="Notification")throw new InvalidDataException("Expected Notification");
                    var n=new XElement(item);
                    string style=Take(n,"style",""),key=Take(n,"id",Unique());
                    if(style!=""){
                        if(!styles.ContainsKey(style))throw new InvalidDataException("Unknown notification style "+style);
                        foreach(var a in styles[style].Attributes())if(a.Name!="id"&&n.Attribute(a.Name)==null)n.Add(new XAttribute(a));
                    }
                    var room=Take(n,"screen","0");var screens=Take(n,"screens","");
                    string trigger=Take(n,"event",room=="0"?"scene.ready":"grounded");
                    string mode=Take(n,"mode","queue"),channel=Take(n,"channel",style==""?"notifications":style);
                    if(!new[]{"queue","replace","parallel"}.Contains(mode))throw new InvalidDataException("Expected queue, replace or parallel");
                    string once=Attr(n,"once","false"),flag=Attr(n,"flag",key+".played");
                    if(trigger=="grounded"){
                        if(room=="0")throw new InvalidDataException("Grounded notifications require a screen");
                        var sensor=E("Sensor","id",key+".landing","rect","0,0,480,360","phase","scene","initial","fire",
                            "enabled",once=="false"?"{player.grounded}":"{player.grounded and not "+FlagAlias(flag)+"}");
                        var box=E("Screen","number",room);box.Add(sensor);root.Add(box);trigger=key+".landing.enter";
                    }
                    var timeline=E("Timeline","id",key+".animation","event",trigger,"screen",room,"retrigger",mode=="parallel"?"ignore":mode);
                    if(mode!="parallel")timeline.SetAttributeValue("channel",channel);
                    foreach(var arg in new[]{"once","flag","delay","clock","when"})if(n.Attribute(arg)!=null)timeline.SetAttributeValue(arg,Take(n,arg));
                    string mark=Take(n,"markShown","entered");
                    if(mark=="entered")timeline.SetAttributeValue("commit","explicit");
                    else if(mark=="started"||mark=="completed")timeline.SetAttributeValue("commit",mark);
                    else throw new InvalidDataException("Unknown markShown value");
                    bool text=n.Attribute("text")!=null;
                    var asset=text?null:root.Elements("Assets").Elements("Asset").FirstOrDefault(a=>Attr(a,"id")==Attr(n,"asset"));
                    if(!text&&asset==null)throw new InvalidDataException("Unknown notification asset "+Attr(n,"asset"));
                    string animation=Take(n,"animation","none");
                    if(animation!="none"&&animation!="slideLeft")throw new InvalidDataException("Unsupported notification animation");
                    int frames=text?1:Math.Max(1,int.Parse(Attr(asset,"frames","1")));
                    int steps=animation=="none"?1:int.Parse(Take(n,"steps",frames>1?frames.ToString():"12"));
                    if(steps<1||steps>120)throw new InvalidDataException("Use 1..120 notification steps");
                    var visual=E(text?"Text":"Sprite","id",key,"layer","hud","z",Take(n,"z","100"));
                    if(text)visual.SetAttributeValue("value",Take(n,"text"));
                    else {
                        visual.SetAttributeValue("asset",Take(n,"asset"));
                        if(steps>1&&frames>1){visual.SetAttributeValue("playback","manual");visual.SetAttributeValue("frame",frames-1);}
                        else if(n.Attribute("playback")!=null)visual.SetAttributeValue("playback",Take(n,"playback"));
                    }
                    if(n.Attribute("position")!=null)visual.SetAttributeValue("position",Take(n,"position"));
                    else{
                        visual.SetAttributeValue("anchor",Take(n,"anchor","topRight"));
                        visual.SetAttributeValue("offset",Take(n,"offset","-10,"+F(10+(mode=="parallel"?slot++*22:0))));
                        if(n.Attribute("origin")!=null)visual.SetAttributeValue("origin",Attr(n,"origin"));
                        AnchorHud(visual);
                    }
                    if(n.Attribute("origin")!=null)visual.SetAttributeValue("origin",Take(n,"origin"));
                    visual.SetAttributeValue("layer",Take(n,"layer","hud"));
                    var point=SceneValue.Parse(SceneValueKind.Vector2,Attr(visual,"position"));
                    var mat=Part(key+".material","material","opacity","0","color",Take(n,"color","#ffffff"));
                    visual.SetAttributeValue("material",Attr(mat,"id"));
                    string[] targets;
                    if(screens==""){
                        var box=E("Screen","number","0");box.AddAnnotation(new GlobalRoom());box.Add(visual);root.Add(box);
                        targets=new[]{key};
                    }else{
                        targets=Numbers(screens).Select(x=>key+".s"+x).ToArray();
                        var box=E("Screens","numbers",screens);box.Add(visual);root.Add(box);
                    }
                    Spend(checked(steps*(targets.Length*2+1)));
                    string wait=Take(n,"step",".025"),hold=Take(n,"duration","3");
                    double start=D(Take(n,"fromX",F(480+SceneValue.Parse(SceneValueKind.Vector2,Attr(visual,"origin","0,0")).X))),stride=D(Take(n,"stride",F((start-point.X)/steps)));
                    var forward=new XElement("Sequence");var backward=new XElement("Sequence");
                    for(int i=0;i<steps;i++){
                        string fx=key+".frame"+i;
                        var effect=E("Effect","id",fx);
                        effect.Add(E("Set","target",key+".material/opacity","value","1"));
                        foreach(var target in targets){
                            if(steps>1&&frames>1)effect.Add(E("Set","target",target+"/frame","value",F(Math.Round((double)i*(frames-1)/(steps-1)))));
                            effect.Add(E("Set","target",target+".pose/position","value",F(i==steps-1?point.X:start-stride*(i+1))+","+F(point.Y)));
                        }
                        Section("Effects").Add(effect);
                        var act=E("Action","op","effect","target",fx);
                        if(i<steps-1){
                            forward.Add(new XElement("ClearEffects"),act,E("Wait","seconds",wait));
                            backward.AddFirst(new XElement("ClearEffects"),new XElement(act),E("Wait","seconds",wait));
                        }else{
                            if(forward.HasElements){Chunk(forward);timeline.Add(forward);}
                            timeline.Add(new XElement("ClearEffects"),act);
                            if(mark=="entered")timeline.Add(new XElement("Commit"));
                            timeline.Add(E("Wait","seconds",hold));
                            if(backward.HasElements){Chunk(backward);timeline.Add(backward);}
                            timeline.Add(new XElement("ClearEffects"));
                        }
                    }
                    Empty(n);Lifetime(timeline,key,room);root.Add(timeline);
                }
                block.Remove();
            }
        }
    }
}
