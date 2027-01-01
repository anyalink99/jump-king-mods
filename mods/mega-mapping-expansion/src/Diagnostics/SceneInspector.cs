using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using System.IO;
using JKRuntime.UI;
using MegaMappingExpansion.Api;
using MegaMappingExpansion.Construction;
using Microsoft.Xna.Framework;

namespace MegaMappingExpansion
{
    internal sealed class SceneInspector:ScopedUiPage
    {
        private readonly UiFrame frame=new UiFrame(new Rectangle(12,12,456,336));
        private readonly UiList list=new UiList();
        private readonly Stack<Action> back=new Stack<Action>();
        private NativeScene scene;
        private Action refresh;
        private UiNumberControl numeric;
        private string preview;
        private string title="MAPPING INSPECTOR",message="";
        private bool Editable{get{return Array.IndexOf(Environment.GetCommandLineArgs(),"-debug")>=0&&JKRuntime.World.WorldControl.Owner==null;}}
        protected override void OpenPage(JKRuntime.RuntimeScope scope){scene=NativeScene.Current;Root();}
        private void Show(string heading,IEnumerable<UiListItem> items,Action update){UiPointer.CancelCapture(this);title=heading;numeric=null;preview=null;refresh=update;list.SetItems(items);}
        private void Enter(Action action){var previous=refresh??Root;back.Push(previous);Run(action);}
        private void Run(Action action){try{message="";action();}catch(Exception error){message=error.GetBaseException().Message;ModEntry.Log("Inspector: "+error);}}
        private void Root()
        {
            if(scene==null){Show(title,new[]{new UiListItem("physics","Map physics",()=>Enter(Physics)),new UiListItem("platforms","Moving platforms",()=>Enter(Platforms)),new UiListItem("materials","Materials and source layers",()=>Enter(Materials)),new UiListItem("empty","No decorative construction scene is loaded.")},Root);return;}
            Show("MAPPING INSPECTOR",new[]{
                new UiListItem("cost","Renderer profiler",()=>Enter(Profile23)),
                new UiListItem("physics","Map physics",()=>Enter(Physics)),
                new UiListItem("previews","Light and audio ranges, captures and masks",()=>Enter(Previews)),
                new UiListItem("scenery","Props, walls and scrolling images",()=>Enter(Scenery)),
                new UiListItem("audio","Audio sources and stereo balance",()=>Enter(Sources)),
                new UiListItem("progress","Progress, restrictions and conditions",()=>Enter(Progress)),
                new UiListItem("history","Recent events",()=>Enter(History)),
                new UiListItem("components","Components and effective properties",()=>Enter(Components)),
                new UiListItem("platforms","Moving platforms",()=>Enter(Platforms)),
                new UiListItem("materials","Materials and source layers",()=>Enter(Materials)),
                new UiListItem("signals","Typed observations and quality",()=>Enter(Signals)),
                new UiListItem("variables","Scene variables",()=>Enter(Variables)),
                new UiListItem("effects","Effect library",()=>Enter(Effects)),
                new UiListItem("active","Active effects and owners",()=>Enter(ActiveEffects)),
                new UiListItem("trees","Control trees",()=>Enter(Trees)),
                new UiListItem("errors","Diagnostics",()=>Enter(Errors)),
                new UiListItem("clear","Clear inspector preview",()=>Run(()=>{scene.Program.Properties.RemoveOwner("inspector");scene.Program.Properties.Compose();}),"Only this inspector's contributions are removed.",Editable),
                new UiListItem("export","Export preview as an effect recipe",()=>Run(Export),"Writes a MappingFragment beside the map. Copy it into your source before rebuilding.",Editable),
                new UiListItem("reload","Reload scene source",()=>Run(()=>{if(!ModEntry.Reload(scene.Root))throw new InvalidOperationException("Reload rejected; inspect the log");scene=NativeScene.Current;back.Clear();Root();}),"Resources and source validate before the current scene is replaced.",Editable)
            },Root);
        }
        private void Profile23()
        {
            var r=scene.Renderer;
            Show("RENDERER PROFILER",new[]{new UiListItem("toggle",r.ProfileEnabled?"Stop recording":"Start recording",()=>{r.ProfileEnabled=!r.ProfileEnabled;Profile23();})}
                .Concat(r.Costs().Select((s,i)=>new UiListItem(i.ToString(),s,null,s))),Profile23);
        }
        private void Previews()
        {
            var items=new List<UiListItem>{new UiListItem("ranges","Current screen / light and audio ranges",()=>Enter(()=>Preview("")))};
            var renderer=scene.Renderer;
            items.Add(new UiListItem("overlay",renderer.ShowRanges?"Hide ranges in game":"Show ranges in game",()=>{renderer.ShowRanges=!renderer.ShowRanges;Previews();}));
            items.Add(new UiListItem("readbacks","Shadow readbacks: "+renderer.ReadbackStats,()=>Previews()));
            foreach(string id in scene.Renderer.PreviewNames()){
                string key=id;items.Add(new UiListItem("preview:"+id,id,()=>Enter(()=>Preview(key))));
            }
            Show("PREVIEWS",items,Previews);
        }
        private void Preview(string key)
        {
            Show(key==""?"LIGHT / AUDIO":key,new UiListItem[0],()=>Preview(key));preview=key;
            message=key==""?"Gold = light radius. Cyan = sound range. White = player.":"Last captured frame. An inactive source has no image yet.";
        }
        private void Scenery()
        {
            int screen=JumpKing.Camera.CurrentScreenIndex1;
            var items=NativeControllers.Discover(screen).Select((s,i)=>new UiListItem("n"+i,s,null,s)).ToList();
            foreach(var c in scene.Program.Components.Values.Where(c=>(c.Descriptor.Kind=="prop"||c.Descriptor.Kind=="scrollingImage")&&scene.Program.Properties.Read(c.Id,"screen").X==screen))
                items.Add(new UiListItem(c.Id,c.Id+"   frame "+scene.Program.Signals.Read(c.Id+".frame").Value+"   "+scene.Program.Signals.Read(c.Id+".state").Value,null,"Layer "+scene.Program.Properties.Read(c.Id,"layer")));
            Show("NATIVE SCENERY / "+screen,items,Scenery);
        }
        private void Sources()
        {
            var entries=scene.Program.Components.Values.Where(c=>c.Descriptor.Kind=="audio").Select(c=>new UiListItem(c.Id,
                c.Id+"   gain "+scene.Program.Signals.Read(c.Id+".gain").Value.X.ToString("0.00")+"   pan "+scene.Program.Signals.Read(c.Id+".balance").Value.X.ToString("0.00"),
                ()=>Run(()=>scene.Controllers.PlayVoice(c.Id)),"Preview the selected sound in debug mode",Editable));
            Show("SOUND MIX",entries,Sources);
        }
        private void Progress()
        {
            var p=scene.Program;var items=new List<UiListItem>();
            foreach(var pair in p.PolicySources)items.Add(new UiListItem("rule."+pair.Key,pair.Key+" = "+p.Properties.Read(pair.Value,pair.Key),null,"From "+pair.Value));
            foreach(var c in p.Components.Values.Where(x=>x.Descriptor.Kind=="logic")){
                string id=c.Id;string label=id+" = "+p.Signals.Read(id+".value").Value;
                items.Add(new UiListItem("read."+id,label,null,p.Properties.Read(id,"type").Text));
                if(Editable)foreach(var op in new[]{"increment","decrement","reset"}){
                    string action=op;
                    items.Add(new UiListItem(id+op,"   "+action,()=>Run(()=>{p.Execute(new ActionData{Operation=action,Target=id},"debug",new SceneEventSample("inspector","debug","player",JumpKing.Camera.CurrentScreenIndex1,0,p.GameplayTime,new SignalSample[0]));p.ComposeCurrentValues();Progress();}),"Changes the active run, including saved values."));
                }
            }
            foreach(var v in p.Definition.Variables.Where(v=>v.Id.EndsWith(".state",StringComparison.Ordinal)))
                items.Add(new UiListItem("state."+v.Id,v.Id+" = "+p.ReadVariable(v.Id),null,"Current state"));
            foreach(var n in p.Definition.Graph.Where(n=>p.Graph.Describe(n.Id).Kind==SceneValueKind.Boolean)){
                string label=n.Id+" = "+(p.Graph.Available(n.Id)?p.Graph.Read(n.Id).ToString():"unavailable");
                string inputs=string.Join(", ",(n.Inputs??"").Split(';').Where(x=>x!="").Select(x=>x+" = "+(p.Graph.Available(x)?p.Graph.Read(x).ToString():"unavailable")));
                items.Add(new UiListItem("graph."+n.Id,label,null,n.Operation+" "+n.Source+" "+inputs));
            }
            if(Editable)foreach(var name in p.Definition.Rules.Select(r=>r.Event).Concat(p.Definition.Trees.Select(t=>t.Event)).Where(s=>!string.IsNullOrEmpty(s)).Distinct()){
                string key=name;
                items.Add(new UiListItem("event."+key,"Fire "+key,()=>Run(()=>{p.Signals.Emit(key,"inspector","player",JumpKing.Camera.CurrentScreenIndex1,p.GameplayTime);p.Signals.Dispatch();p.ComposeCurrentValues();Progress();}),"Runs handlers without a payload."));
            }
            Show("PROGRESS AND CONDITIONS",items,Progress);
        }
        private void History()
        {
            Show("RECENT EVENTS",scene.Program.Signals.Recent.Select((e,i)=>new UiListItem(i.ToString(),"#"+e.Sequence+"   "+e.Id+"   screen "+e.Screen,null,e.Actor)),History);
        }
        private void Physics()
        {
            var settings=NativeMapLayout.Current;var owner=PhysicsCoordinates.Current;
            string profile=owner!=null?"symmetric v1":settings!=null&&settings.PhysicsFrames.Count>0?"reference":"native";
            var items=new List<UiListItem>{new UiListItem("profile","Profile: "+profile,null,"Map-owned rules. Restart the map after changing Physics in mapping_settings.xml."),
                new UiListItem("slopes","Slope rules: owned by the game / slope mod",null,"MME does not repair or replace slope geometry, intersections or normals.")};
            if(owner!=null)items.Add(new UiListItem("coverage",owner.Coverage,null,owner.Coverage));
            if(settings!=null)foreach(var pair in settings.PhysicsFrames.OrderBy(p=>p.Key))items.Add(new UiListItem("frame"+pair.Key,"Screen "+(pair.Key+1)+" uses screen "+(pair.Value+1)+" arithmetic"));
            Show("MAP PHYSICS",items,Physics);
        }
        private void Components(){Show("COMPONENTS",scene.Gateway.InspectComponents().Select(c=>new UiListItem(c.Id,c.Id+" ["+c.Kind+"]",()=>Enter(()=>Properties(c.Id)))),Components);}
        private void Platforms(){var owner=NativeMovingPlatforms.Current;Show("MOVING PLATFORMS",owner==null?new[]{new UiListItem("empty","No moving platforms in this map.")}:owner.Describe().Select((text,i)=>new UiListItem(i.ToString(),text,null,text)),Platforms);}
        private void Materials()
        {
            var owner=NativeMaterials.Current;
            if(owner==null){Show("MATERIALS",new[]{new UiListItem("empty","No materials in this map.")},Materials);return;}
            Show("MATERIALS",owner.Plan.Materials.Values.OrderBy(m=>m.Id,StringComparer.Ordinal).Select(m=>new UiListItem(m.Id,m.Id+" / "+m.Collision+" / "+m.Shape,()=>Enter(()=>Material(m.Id)),"priority "+m.Priority+"; "+string.Join(" -> ",m.Layers.Select(l=>l.Id)))),Materials);
        }
        private void Material(string id)
        {
            var owner=NativeMaterials.Current;var material=owner.Plan.Require(id);var items=new List<UiListItem>();
            foreach(var layer in material.Layers){var source=owner.Plan.Sources[layer.Source];items.Add(new UiListItem(layer.Id,layer.Id+" / "+source.Color,null,source.Id+" / "+source.Sizing+" / "+(source.Factory==""?"unique installed factory":source.Factory)));}
            items.AddRange(owner.Instances.Where(i=>i.Definition.Id==id).Take(256).Select(i=>new UiListItem(i.Id,i.Id+" / "+(i.Enabled?"enabled":"disabled"),()=>Run(()=>{owner.Command(i.Id,"toggle");Material(id);}),string.Join(" -> ",i.Types.Select(t=>t.FullName)),Editable)));
            Show(id,items,()=>Material(id));
        }
        private void Properties(string id)
        {
            Show(id,scene.Gateway.DescribeProperties(id).Select(p=>new UiListItem(p.Name,p.Name+" = "+scene.Program.Properties.Read(id,p.Name),()=>Enter(()=>Edit(id,p)),p.Kind+"; "+p.Units+"; owner="+scene.Program.Properties.Require(id+"/"+p.Name).Owner+"; "+(p.Bindable?"live "+p.Impact:"structural, reload required"),Editable&&p.Bindable)),()=>Properties(id));
        }
        private void Write(string id,ComponentPropertyInfo field,SceneValue value)
        {
            scene.Program.Properties.Set(new PropertyContribution{Id=id+"."+field.Name,Owner="inspector",Target=id+"/"+field.Name,Mode="set",Priority=100000,Value=value});scene.Program.Properties.Compose();
        }
        private void Edit(string id,ComponentPropertyInfo field)
        {
            if(!Editable||!field.Bindable)return;
            title=id+" / "+field.Name;refresh=()=>Edit(id,field);
            if(field.Kind==SceneValueKind.Number||field.Kind==SceneValueKind.Integer)
            {
                double step=field.Kind==SceneValueKind.Integer||field.Maximum-field.Minimum>100?1:.01;
                numeric=new UiNumberControl(field.Minimum,field.Maximum,step,()=>scene.Program.Properties.Read(id,field.Name).X,value=>Run(()=>Write(id,field,field.Kind==SceneValueKind.Integer?SceneValue.Integer((int)value):SceneValue.Number(value))));return;
            }
            if(field.Kind==SceneValueKind.Vector2)
            {
                Show(title,new[]{new UiListItem("x","X",()=>Coordinate(id,field,false)),new UiListItem("y","Y",()=>Coordinate(id,field,true))},()=>Edit(id,field));return;
            }
            IEnumerable<string> choices=field.Kind==SceneValueKind.Boolean?new[]{"true","false"}:field.Kind==SceneValueKind.Color?new[]{"#FFFFFF","#FFD27A","#91D8FF","#EB718F","#000000"}:field.Choices;
            Show(title,choices.Select(value=>new UiListItem(value,value,()=>Run(()=>Write(id,field,SceneValue.Parse(field.Kind,value))))),()=>Edit(id,field));
        }
        private void Coordinate(string id,ComponentPropertyInfo field,bool y)
        {
            Enter(()=>{title=id+" / "+field.Name+(y?".y":".x");numeric=new UiNumberControl(field.Minimum,field.Maximum,1,()=>{var v=scene.Program.Properties.Read(id,field.Name);return y?v.Y:v.X;},n=>Run(()=>{var v=scene.Program.Properties.Read(id,field.Name);Write(id,field,SceneValue.Vector(y?v.X:n,y?n:v.Y));}));});
        }
        private void Signals(){Show("OBSERVATIONS",scene.Program.Signals.Descriptors.OrderBy(d=>d.Id,StringComparer.Ordinal).Select(d=>{var sample=scene.Program.Signals.Read(d.Id);return new UiListItem(d.Id,d.Id+" = "+sample.Value,null,d.Kind+" "+d.Units+"; quality="+sample.Quality+"; sequence="+sample.Sequence);}),Signals);}
        private void Variables(){Show("VARIABLES",scene.Program.Definition.Variables.Select(v=>new UiListItem(v.Id,v.Id+" = "+scene.Program.ReadVariable(v.Id),null,v.Kind+"; "+v.Scope+" lifetime")),Variables);}
        private void Effects(){Show("EFFECT LIBRARY",scene.Program.Definition.Effects.Select(e=>new UiListItem(e.Id,e.Id,()=>Run(()=>scene.Program.Activate("inspector",e.Id)),e.Clock+"; "+e.Repeat+"; "+e.Duration+"s",Editable)),Effects);}
        private void ActiveEffects(){Show("ACTIVE EFFECTS",scene.Gateway.InspectEffects().Select(e=>new UiListItem(e.Id.ToString(),e.Definition+" / "+e.Owner,()=>Run(()=>{scene.Program.Cancel(e.Id);ActiveEffects();}),double.IsInfinity(e.RemainingSeconds)?"Until cancelled":e.RemainingSeconds.ToString("0.00",CultureInfo.InvariantCulture)+"s",Editable)),ActiveEffects);}
        private void Trees(){Show("CONTROL TREES",scene.Program.InspectTrees().Select((s,i)=>new UiListItem(i.ToString(),s,null,s)),Trees);}
        private void Errors(){Show("DIAGNOSTICS",scene.Program.Errors.Select((s,i)=>new UiListItem(i.ToString(),s,null,s)),Errors);}
        private void Export()
        {
            var values=scene.Program.Properties.Capture().Where(p=>p.Owner=="inspector").Select(p=>new XElement("Set",new XAttribute("target",p.Target),new XAttribute("value",p.Value),new XAttribute("mode",p.Mode))).ToArray();
            var xml=new XDocument(new XElement("MappingFragment",new XAttribute("version",1),new XElement("Effects",new XElement("Effect",new XAttribute("id","inspector-preset"),new XAttribute("priority",100000),values)),new XElement("Rules",new XElement("Rule",new XAttribute("id","inspector-preset"),new XAttribute("event","scene.ready"),new XElement("Action",new XAttribute("op","effect"),new XAttribute("target","inspector-preset"))))));
            string path=Path.Combine(scene.Root,"props/mega-mapping-expansion/preview/inspector-effect.xml");Directory.CreateDirectory(Path.GetDirectoryName(path));xml.Save(path);message="Exported preview/inspector-effect.xml";
        }
        private void Back(){UiPointer.CancelCapture(this);numeric=null;if(back.Count==0)WantsClose=true;else Run(back.Pop());}
        private UiPageCommand[] Commands(){return new[]{new UiPageCommand(UiAction.Confirm,numeric==null?"Select":"Done",()=>{if(numeric!=null)Back();else Run(()=>list.Update(new UiInput{Action=UiAction.Confirm,Confirm=true}));}),new UiPageCommand(UiAction.Secondary,"Refresh",()=>Run(refresh??Root)),new UiPageCommand(UiAction.Cancel,"Back",Back)};}
        public override void Update(UiInput input,float delta)
        {
            if(scene!=NativeScene.Current){scene=NativeScene.Current;back.Clear();Root();}
            foreach(var command in Commands())if(command.Handle(input))return;
            if(preview!=null)return;
            if(numeric!=null)numeric.Update(input);else if(input.Action!=UiAction.None)Run(()=>list.Update(input));
        }
        public override void Draw()
        {
            frame.Draw();var layout=new UiPageLayout(frame.Bounds,Commands(),2);UiTheme.TextLine(UiTheme.FitText(title,layout.Title.Width,false),layout.Title.Location.ToVector2(),UiTheme.Gold,false);
            if(preview!=null&&scene!=null)scene.Renderer.DrawPreview(preview,layout.Content,JumpKing.Camera.CurrentScreenIndex1);
            else if(numeric!=null)numeric.Draw(layout.Content);else list.Draw(layout.Content);
            UiTheme.WrappedText(message!=""?message:Editable?list.Description:"Read only. Use -debug to preview changes.",layout.Status,UiTheme.Muted);layout.DrawCommands();
        }
    }
}
