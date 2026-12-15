using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class SceneProgram
    {
        private sealed class Command
        {
            internal string Id,Target,Key;
            internal ActionData Data;
            internal SceneValue Value;
            internal PropertySlot Slot;
        }
        private readonly Dictionary<ActionData,List<Command>> preparedCommands=new Dictionary<ActionData,List<Command>>();
        private readonly Dictionary<string,Command> commandSlots=new Dictionary<string,Command>();
        private void PrepareCommand(ActionData action)
        {
            if(preparedCommands.ContainsKey(action))return;
            string op=action.Operation;
            if(!new[]{"nextFrame","previousFrame","playReverse","pauseScroll","resumeScroll","pauseAnimation","resumeAnimation","resetScroll","seek","show","hide","toggle","play","pause","restart","stop","open","reveal","close","tween","fadeIn","fadeOut","cancelTween","release"}.Contains(op))
                throw new InvalidDataException("Unknown scene action: "+op);
            if(!SceneValue.Finite(action.Duration)||!SceneValue.Finite(action.Delay)||action.Duration<0||action.Delay<0||action.Duration>86400||action.Delay>86400||
                action.Repeat<0||action.Repeat>10000||!new[]{null,"","linear","smooth","in","out"}.Contains(action.Easing))
                throw new InvalidDataException(action.Target+": invalid command timing");
            var list=new List<Command>();preparedCommands.Add(action,list);
            string[] parts=action.Target.Split('/');
            if(parts.Length==1&&(op=="fadeIn"||op=="fadeOut")&&Components.ContainsKey(parts[0]+".style"))parts[0]+=".style";
            if(parts.Length>2)throw new InvalidDataException("Use component/property");
            foreach(var c in Components.Values.Where(c=>c.Id==parts[0]||parts[0].StartsWith("tag:",StringComparison.Ordinal)&&c.Tags.Contains(parts[0].Substring(4))).OrderBy(c=>c.Id,StringComparer.Ordinal)){
                var command=new Command{Id=c.Id,Data=action};list.Add(command);
                string name=parts.Length==2?parts[1]:"";
                if(op=="resetScroll"||op=="pauseScroll"||op=="resumeScroll"){
                    if(c.Descriptor.Kind!="scrollingImage"||name!="")throw new InvalidDataException(c.Id+": resetScroll needs a scrolling image");
                    continue;
                }
                if((c.Descriptor.Kind=="clock"||c.Descriptor.Kind=="npc"&&Word(c.Id,"animation")!="native")&&(op=="seek"||op=="restart"||op=="stop"||op=="play"||op=="pause")){
                    if(op=="seek")command.Value=SceneValue.Parse(SceneValueKind.Number,action.Value);
                    continue;
                }
                if(PlaybackAction(op)&&players.ContainsKey(c.Id)){
                    if(op=="seek"){
                        command.Value=SceneValue.Parse(SceneValueKind.Number,action.Value);
                        if(command.Value.X<0)throw new InvalidDataException(c.Id+": seek needs nonnegative seconds");
                    }
                    if(c.Descriptor.Kind!="scrollingImage"||op!="play"&&op!="pause"&&op!="stop"&&op!="restart"&&op!="playReverse")continue;
                }else if(PlaybackAction(op)&&c.Descriptor.Kind!="audio")throw new InvalidDataException(c.Id+": expected a tracked animation");
                if(op=="seek")throw new InvalidDataException(c.Id+": seek needs a clock or animation");
                if(op=="play"||op=="pause"||op=="restart"||op=="stop"||op=="playReverse"){
                    // older scenes resume paused="true" layers with play. keep the paused slot in sync
                    if(players.ContainsKey(c.Id)&&c.Descriptor.Kind!="scrollingImage")continue;
                    if(c.Descriptor.Kind=="audio")name="playing";
                    else if(c.Descriptor.Kind=="scrollingImage")name="paused";
                    else throw new InvalidDataException(c.Id+": expected a tracked animation or audio");
                }
                if(op=="close"||op=="open"||op=="reveal"){
                    if(c.Descriptor.Kind!="hiddenWall")throw new InvalidDataException(c.Id+": expected a hidden wall");
                    name="revealed";
                }
                if(name==""&&(op=="show"||op=="hide"||op=="toggle"))name=c.Descriptor.Fields.Any(f=>f.Name=="visible")?"visible":"enabled";
                if(name==""&&(op=="fadeIn"||op=="fadeOut"))name=c.Descriptor.Kind=="audio"?"volume":c.Descriptor.Kind=="light"?"intensity":"opacity";
                string target=c.Id+"/"+name;
                var slot=Properties.Require(target);command.Target=target;command.Slot=slot;
                var kind=slot.Descriptor.Kind;
                if(op=="tween"||op=="fadeIn"||op=="fadeOut"){
                    if(kind!=SceneValueKind.Number&&kind!=SceneValueKind.Vector2)throw new InvalidDataException(target+": tween requires a number or vector");
                    string value=action.Value??(op=="fadeIn"?"1":"0");
                    command.Value=SceneValue.Parse(kind,value);
                    if(!action.Relative)slot.Descriptor.Validate(command.Value);
                }else if(op!="cancelTween"&&op!="release"&&kind!=SceneValueKind.Boolean)throw new InvalidDataException(target+": expected a boolean");
                Properties.Validate(new PropertyContribution{Owner="command",Id="check",Mode="set",Target=target,Value=slot.Value});
                Command existing;
                if(commandSlots.TryGetValue(target,out existing)){command.Key=existing.Key;continue;}
                if(commandSlots.Count>=1024)throw new InvalidDataException("Scene exceeds 1024 command targets");
                string key="command."+commandSlots.Count+".";
                command.Key=key;commandSlots.Add(target,command);
                Register(key+"active",SceneValue.Boolean(false));Register(key+"done",SceneValue.Boolean(false));
                Register(key+"start",SceneValue.Number(0));Register(key+"duration",SceneValue.Number(0));Register(key+"repeat",SceneValue.Integer(0));
                Register(key+"ease",SceneValue.String(""));Register(key+"from",slot.Value);Register(key+"to",slot.Value);
            }
            if(list.Count==0)throw new InvalidDataException(action.Target+": no matching command targets");
        }
        private bool RunCommand(ActionData action)
        {
            List<Command> list;if(!preparedCommands.TryGetValue(action,out list))return false;
            foreach(var c in list){
                string op=action.Operation,key=c.Key;
                if(op=="pauseScroll"||op=="resumeScroll"){Observe(c.Id+".travelHeld",SceneValue.Boolean(op=="pauseScroll"));continue;}
                if(op=="resetScroll"){ResetTravel(c.Id);graphDirty=true;continue;}
                bool scrollCommand=PlaybackAction(op)&&Components[c.Id].Descriptor.Kind=="scrollingImage";
                if(key==null||scrollCommand){
                    if(Components[c.Id].Descriptor.Kind=="npc"){
                        if(op=="seek"||op=="restart"||op=="stop")Observe(c.Id+".animationTime",SceneValue.Number(op=="seek"?Math.Max(0,c.Value.X):0));
                        if(op!="seek")Observe(c.Id+".running",SceneValue.Boolean(op=="play"||op=="restart"));
                        graphDirty=true;continue;
                    }
                    if(clocks.Contains(c.Id)){
                        if(op=="seek"||op=="restart"||op=="stop")Observe(c.Id+".time",SceneValue.Number(op=="seek"?Math.Max(0,c.Value.X):0));
                        if(op!="seek")Observe(c.Id+".running",SceneValue.Boolean(op=="play"||op=="restart"));
                        graphDirty=true;continue;
                    }
                    MovePlayhead(players[c.Id],op,op=="seek"?c.Value.X:0);
                    graphDirty=true;
                    if(!scrollCommand)continue;
                }
                if(op=="release"){Observe(key+"active",SceneValue.Boolean(false));Properties.Remove("command",key);continue;}
                SceneValue from=c.Slot.Value,to=c.Value;
                if(op=="cancelTween")to=from;
                else if(from.Kind==SceneValueKind.Boolean){
                    bool on=op=="toggle"?from.X==0:op=="play"||op=="restart"||op=="playReverse"||op=="show"||op=="open"||op=="reveal";
                    to=SceneValue.Boolean(c.Slot.Descriptor.Name=="paused"?!on:on);
                }else if(action.Relative)to=from.Kind==SceneValueKind.Vector2?SceneValue.Vector(from.X+to.X,from.Y+to.Y):SceneValue.Number(from.X+to.X);
                c.Slot.Descriptor.Validate(to);
                Observe(key+"active",SceneValue.Boolean(true));Observe(key+"done",SceneValue.Boolean(false));
                Observe(key+"start",SceneValue.Number(gameplayTime+action.Delay));Observe(key+"duration",SceneValue.Number(action.Duration));
                Observe(key+"repeat",SceneValue.Integer(action.Repeat));Observe(key+"ease",SceneValue.String(action.Easing??"linear"));
                Observe(key+"from",from);Observe(key+"to",to);
            }
            return true;
        }
        internal bool WallOverride(string id)
        {
            Command command;
            return commandSlots.TryGetValue(id+"/revealed",out command)&&Sample(command.Key+"active")!=0&&Sample(command.Key+"done")!=0;
        }
        private void ApplyCommands(bool emit)
        {
            foreach(var c in commandSlots.Values){
                string k=c.Key;
                if(Sample(k+"active")==0){if(!emit)Properties.Remove("command",k);continue;}
                if(emit&&Sample(k+"done")!=0)continue;
                double dt=gameplayTime-Sample(k+"start"),d=Sample(k+"duration");
                var a=Signals.Read(k+"from").Value;var b=Signals.Read(k+"to").Value;
                bool done=dt>=d*(1+Sample(k+"repeat"));double t=done?1:dt<=0?0:dt%d/d;
                switch(Signals.Read(k+"ease").Value.Text){
                    case "smooth":t=t*t*(3-2*t);break;
                    case "in":t*=t;break;
                    case "out":t=t*(2-t);break;
                }
                var value=done?b:a.Kind==SceneValueKind.Vector2?SceneValue.Vector(a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t):a.Kind==SceneValueKind.Number?SceneValue.Number(a.X+(b.X-a.X)*t):a;
                Properties.Set(new PropertyContribution{Owner="command",Id=k,Target=c.Target,Mode="set",Priority=100,Value=value});
                if(done&&emit){Observe(k+"done",SceneValue.Boolean(true));if(d>0)Cue(c.Id,"tweenComplete",(int)Sample("screen.current"));}
            }
        }
    }
}
