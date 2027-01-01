using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class SceneProgram
    {
        private readonly Dictionary<string,Playback> players=new Dictionary<string,Playback>(StringComparer.Ordinal);
        internal sealed class Playback
        {
            internal string Id,Start,Exit,Mode,Clock,Transform,Group;
            internal bool Native,Scrolling;
            internal double TravelRate,Span;
            internal int First,Last,Repeat,Initial,PauseAt;
            internal string Chain;
            internal Playback Leader;
            internal int Count{get{return Last-First+1;}}
            internal int Period{get{return Mode=="pingpong"&&Count>1?Count*2-2:Count;}}
            internal double Fps;
            internal float[] Durations;
            internal readonly Dictionary<int,string> Markers=new Dictionary<int,string>();
            internal double Duration(int frame){return Durations==null?1/Fps:Durations[frame%Durations.Length];}
        }
        private void Register(string id,SceneValue value)
        {
            Signals.Declare(new SignalDescriptor(id,value.Kind,observation:true),value);
            Signals.Publish(id,value,ObservationQuality.Exact);
        }
        private SceneValue Setting(string id,string name)
        {
            if(Properties!=null)return Properties.Read(id,name);
            var c=Components[id];return c.Baseline[c.Descriptor.Index(name)];
        }
        private string Word(string id,string name){return Setting(id,name).Text;}
        private double Amount(string id,string name){return Setting(id,name).X;}
        private static bool PlaybackAction(string op){return op=="nextFrame"||op=="previousFrame"||op=="seek"||op=="playReverse"||op=="pauseAnimation"||op=="resumeAnimation"||op=="restart"||op=="stop"||op=="play"||op=="pause";}
        private static void PlaybackTargets(IEnumerable<ControlNodeData> nodes,HashSet<string> targets,int depth)
        {
            if(depth>32||nodes==null)return;
            foreach(var node in nodes){
                if(node==null)continue;
                if(node.Action!=null&&PlaybackAction(node.Action.Operation))targets.Add(node.Action.Target);
                PlaybackTargets(node.Nodes,targets,depth+1);
            }
        }
        private void PreparePlayback()
        {
            var controlled=new HashSet<string>(Definition.Bindings.Where(b=>b!=null).Select(b=>b.Target),StringComparer.Ordinal);
            var commands=new HashSet<string>(Definition.Rules.Where(r=>r!=null&&r.Actions!=null).SelectMany(r=>r.Actions).Where(a=>a!=null&&PlaybackAction(a.Operation)).Select(a=>a.Target),StringComparer.Ordinal);
            if(Definition.Trees==null)throw new InvalidDataException("Missing control trees");
            foreach(var tree in Definition.Trees)if(tree!=null)PlaybackTargets(tree.Nodes,commands,0);
            var features=new HashSet<string>("firstFrame lastFrame repeat holdLastFrame randomStart syncGroup markers startFrame pauseOnFrame loopDelay hideBeforeStart hideOnFinish onFinish animationPaused".Split(' '));
            foreach(var other in Components.Values)if(other.Explicit.Contains("onFinish"))commands.Add(Word(other.Id,"onFinish"));
            foreach(var c in Components.Values){
                string id=c.Id;bool scroll=c.Descriptor.Kind=="scrollingImage";
                bool native=scroll||c.Descriptor.Kind=="prop";
                if(!native&&c.Descriptor.Kind!="sprite")continue;
                if(!native&&Word(id,"asset")=="")continue;
                string start=Word(id,"startOn"),clock=Word(id,"clock");
                if(!native&&!c.Explicit.Overlaps(features)&&!controlled.Contains(id+"/animationPaused")&&!Definition.Graph.Any(g=>g.Source==id+".frame"||g.Source==id+".state"||g.Source==id+".loops")&&!c.Tags.Any(t=>commands.Contains("tag:"+t))&&start=="load"&&clock!="screen"&&clock!="visible"&&Word(id,"onExit")=="continue"&&Amount(id,"speed")==1&&Amount(id,"playing")==1&&Amount(id,"reverse")==0&&Amount(id,"delay")==0&&
                    !controlled.Contains(id+"/speed")&&!controlled.Contains(id+"/playing")&&!controlled.Contains(id+"/reverse")&&!controlled.Contains(id+"/delay")&&!commands.Contains(id))continue;
                var p=new Playback{Id=id,Native=native,Scrolling=scroll,Mode=Word(id,"playback"),Clock=clock,Start=!c.Explicit.Contains("startOn")&&(clock=="screen"||clock=="visible")?"screenEnter":start,Exit=Word(id,"onExit"),Fps=1};
                p.Initial=(int)Amount(id,"startFrame");p.PauseAt=(int)Amount(id,"pauseOnFrame");p.Chain=Word(id,"onFinish");
                if(native&&Amount(id,"index")!=0&&Amount(id,"all")!=0)throw new InvalidDataException(id+": choose either index or all");
                if(native&&!scroll&&string.IsNullOrWhiteSpace(Word(id,"type")))throw new InvalidDataException(id+": native prop needs a type");
                {
                    p.First=(int)Amount(id,"firstFrame");p.Last=(int)Amount(id,"lastFrame");p.Repeat=(int)Amount(id,"repeat");p.Group=Word(id,"syncGroup");
                    foreach(string marker in Word(id,"markers").Split(new[]{';'},StringSplitOptions.RemoveEmptyEntries)){
                        var parts=marker.Split(':');int frame;
                        if(parts.Length!=2||!int.TryParse(parts[0],out frame)||frame<0||parts[1].Trim()==""||p.Markers.ContainsKey(frame))throw new InvalidDataException(id+": markers use 3:impact;6:open");
                        p.Markers.Add(frame,parts[1]);
                    }
                }
                if(!native){
                    p.Transform=Word(id,"transform");var asset=Definition.Assets.FirstOrDefault(a=>a.Id==Word(id,"asset"));
                    if(asset==null)throw new InvalidDataException(id+": unknown sprite asset");
                    ValidateRange(p,asset.Frames>0?asset.Frames:asset.Columns*asset.Rows);p.Fps=asset.Fps;
                    if(p.Initial<0&&Amount(id,"frame")!=0&&p.Mode!="manual")p.Initial=Math.Max(p.First,Math.Min(p.Last,(int)Amount(id,"frame")));
                }
                players.Add(id,p);
                if(scroll){
                    Register(id+".scrollOffset",SceneValue.Number(0));Register(id+".travel",SceneValue.Number(0));
                    Register(id+".travelHeld",SceneValue.Boolean(false));
                }
                Register(id+".backwards",SceneValue.Boolean(false));Register(id+".frameHeld",SceneValue.Boolean(false));
                Register(id+".frame",SceneValue.Integer(p.First));Register(id+".phase",SceneValue.Integer(0));
                Register(id+".loops",SceneValue.Integer(0));Register(id+".time",SceneValue.Number(0));
                Register(id+".state",SceneValue.String("new"));Register(id+".inRoom",SceneValue.Boolean(false));
            }
            foreach(var p in players.Values){
                if(p.Chain!=""&&!players.ContainsKey(p.Chain))throw new InvalidDataException(p.Id+": unknown onFinish animation "+p.Chain);
            }
            foreach(var group in players.Values.Where(p=>p.Group!="").GroupBy(p=>p.Group)){
                var leader=group.OrderBy(p=>p.Id,StringComparer.Ordinal).First();
                foreach(var p in group)if(p!=leader)p.Leader=leader;
            }
        }
        private static void ValidateRange(Playback p,int count)
        {
            if(p.Last<0)p.Last=count-1;
            if(p.Last>=count||p.First>p.Last||p.Markers.Keys.Concat(new[]{p.Initial,p.PauseAt}.Where(k=>k>=0)).Any(k=>k<p.First||k>p.Last))
                throw new InvalidDataException(p.Id+": frame range, start, pause or marker outside the sequence");
        }
        internal void AttachSequence(string id,float[] durations,int cells)
        {
            var p=players[id];
            // zero native fps gives one infinite duration per cell
            if(durations!=null&&durations.Length>0&&durations.All(float.IsPositiveInfinity))
                durations=Enumerable.Repeat(float.MaxValue,durations.Length).ToArray();
            if(durations==null||durations.Length==0||durations.Any(f=>!SceneValue.Finite(f)||f<=0)||cells<=0)throw new InvalidDataException(id+": invalid native frame durations");
            ValidateRange(p,durations.Length);
            p.Durations=durations;
        }
        internal void AttachScroll(string id,float[] durations,int cells,double rate,bool vertical)
        {
            if(!SceneValue.Finite(rate))throw new InvalidDataException(id+": invalid native scroll speed");
            AttachSequence(id,durations,cells);
            var p=players[id];p.Span=vertical?360:480;p.TravelRate=rate;
        }
        private void ResetTravel(string id)
        {Observe(id+".scrollOffset",SceneValue.Number(0));Observe(id+".travel",SceneValue.Number(0));}
        private void ScrollStep(Playback p,double dt,bool restart,bool here,string state)
        {
            string id=p.Id;
            if(restart&&Amount(id,"resetScroll")!=0){ResetTravel(id);return;}
            if(!restart&&(state=="new"||state=="paused"||state=="stopped"||state=="restart"||
                !here&&(p.Exit!="continue"||p.Clock=="screen"||p.Clock=="visible")))return;
            if(Amount(id,"paused")!=0||Amount(id,"scrollPaused")!=0||Sample(id+".travelHeld")!=0||Amount(id,"playing")==0)return;
            double travel=Sample(id+".travel")+Amount(id,"scrollSpeed")*dt;
            Observe(id+".travel",SceneValue.Number(travel));
            double pixels=p.TravelRate*travel;
            pixels%=p.Span;
            Observe(id+".scrollOffset",SceneValue.Number(pixels<0?pixels+p.Span:pixels));
        }
        internal bool HasPlayback(string id){return players.ContainsKey(id);}
        private void Cue(string id,string name,int screen)
        {
            string key=id+"."+name;
            if(Signals.ObservesEvent(key))Signals.Emit(key,id,"scene",Math.Max(1,screen),gameplayTime);
        }
        private readonly List<string> chains=new List<string>();
        internal bool PlaybackVisible(string id)
        {
            if(!players.ContainsKey(id))return true;
            string state=Signals.Read(id+".state").Value.Text;
            if(state=="finished"&&Amount(id,"hideOnFinish")!=0)return false;
            return Amount(id,"hideBeforeStart")==0||state!="new"&&state!="stopped"&&state!="restart"&&(Sample(id+".time")>=0||Sample(id+".loops")>0);
        }
        private bool Backwards(Playback p){return Amount(p.Id,"reverse")!=0||Sample(p.Id+".backwards")!=0;}
        private static int FrameAt(Playback p,int phase,bool reverse)
        {
            int offset=phase<p.Count?phase:p.Period-phase;
            return reverse?p.Last-offset:p.First+offset;
        }
        private void MovePlayhead(Playback p,string op,double seconds)
        {
            p=p.Leader??p;
            string id=p.Id;
            if(op=="pauseAnimation"||op=="resumeAnimation"){Observe(id+".frameHeld",SceneValue.Boolean(op=="pauseAnimation"));return;}
            if(op=="playReverse"||op=="restart"||op=="stop"){
                Observe(id+".backwards",SceneValue.Boolean(op=="playReverse"));
                Observe(id+".state",SceneValue.String(op=="stop"?"stopped":"restart"));
                Observe(id+".frame",SceneValue.Integer(p.Initial>=0?p.Initial:Backwards(p)?Math.Max(p.Last,p.First):p.First));
                Observe(id+".phase",SceneValue.Integer(0));Observe(id+".loops",SceneValue.Integer(0));Observe(id+".time",SceneValue.Number(0));
                if(p.Scrolling&&Amount(id,"resetScroll")!=0)ResetTravel(id);
                return;
            }
            if(op=="play"||op=="pause"){
                string prior=Signals.Read(id+".state").Value.Text;
                Observe(id+".state",SceneValue.String(op=="pause"?"paused":prior=="new"||prior=="stopped"?"restart":"running"));return;
            }
            if(p.Last<p.First)return;
            bool reverse=Backwards(p);int phase=0;
            if(op=="seek"){
                while(phase<p.Period-1&&seconds>=p.Duration(FrameAt(p,phase,reverse))){
                    seconds-=p.Duration(FrameAt(p,phase,reverse));phase++;
                }
                seconds=Math.Min(seconds,p.Duration(FrameAt(p,phase,reverse)));
            }else{
                int frame=Math.Max(p.First,Math.Min(p.Last,(int)Sample(id+".frame")+(op=="nextFrame"?1:-1)));
                phase=reverse?p.Last-frame:frame-p.First;
                Observe(id+".state",SceneValue.String("paused"));
            }
            Observe(id+".time",SceneValue.Number(seconds));Observe(id+".phase",SceneValue.Integer(phase));
            Observe(id+".frame",SceneValue.Integer(FrameAt(p,phase,reverse)));
        }
        private void AdvancePlayers(double gameplay,double presentation)
        {
            if(players.Count==0)return;
            ObservationPoses.Refresh();chains.Clear();
            foreach(var p in players.Values){
                string id=p.Id;if(p.Leader!=null||p.Native&&p.Durations==null)continue;
                double dt=p.Clock=="presentation"?presentation:gameplay;if(dt<=0)continue;
                int screen=p.Native?(int)Amount(id,"screen"):ObservationPoses.Resolve(p.Transform).Screen;
                int room=(int)Sample(p.Clock=="visible"?"camera.screen":"screen.current");bool here=p.Clock=="visible"?InView(screen):screen==0||screen==room;
                if(here&&screen>0&&p.Clock=="visible")room=screen;
                bool entered=here&&(Sample(id+".inRoom")==0);
                Observe(id+".inRoom",SceneValue.Boolean(here));
                string state=Signals.Read(id+".state").Value.Text;
                if(!here&&p.Exit=="reset"&&p.Start!="firstEnter"){
                    Observe(id+".state",SceneValue.String("new"));
                    Observe(id+".frame",SceneValue.Integer(Amount(id,"reverse")==0?p.First:p.Last));
                    if(p.Scrolling&&Amount(id,"resetScroll")!=0)ResetTravel(id);
                    continue;
                }
                bool restart=state=="restart"||state=="new"&&p.Start=="load"&&(p.Exit!="freeze"||here)||entered&&(p.Start=="screenEnter"||p.Start=="firstEnter"&&state=="new");
                if(p.Scrolling)ScrollStep(p,dt,restart,here,state);
                if(!restart&&(Sample(id+".frameHeld")!=0||Amount(id,"animationPaused")!=0||state!="running"||Amount(id,"playing")==0||p.Scrolling&&Amount(id,"paused")!=0||!here&&(p.Exit=="freeze"||p.Clock=="visible"||p.Clock=="screen")))continue;
                int n=p.Last-p.First+1,period=p.Mode=="pingpong"&&n>1?2*n-2:n;
                int phase=restart?0:(int)Sample(id+".phase"),loops=restart?0:(int)Sample(id+".loops");
                double time=restart?-Amount(id,"delay"):Sample(id+".time")+dt*Amount(id,"speed")*(p.Scrolling?Amount(id,"animationSpeed"):1);
                if(restart&&Amount(id,"randomStart")!=0){
                    uint seed=17;foreach(char ch in string.IsNullOrEmpty(p.Group)?id:p.Group)seed=unchecked(seed*31+ch);
                    phase=(int)(seed%(uint)period);
                }
                bool reverse=Backwards(p);
                if(restart&&p.Initial>=0)phase=reverse?p.Last-p.Initial:p.Initial-p.First;
                int offset=phase<n?phase:period-phase;
                int frame=reverse?p.Last-offset:p.First+offset;
                if(restart){state="running";Cue(id,"started",room);}
                if(p.Mode=="manual")frame=Math.Min(p.Last,Math.Max(p.First,(int)Amount(id,"frame")));
                else for(int step=0;step<4096&&time>=p.Duration(frame);step++){
                    time-=p.Duration(frame);
                    if(++phase==period){
                        loops++;
                        if(p.Mode=="once"||p.Repeat>0&&loops>=p.Repeat){
                            state="finished";phase=period-1;
                            if(Amount(id,"holdLastFrame")==0)frame=p.First;
                            Cue(id,"finished",room);Cue(id,"completed",room);if(p.Chain!="")chains.Add(p.Chain);break;
                        }
                        phase=0;time-=Amount(id,"loopDelay");Cue(id,"looped",room);
                    }
                    offset=phase<n?phase:period-phase;frame=reverse?p.Last-offset:p.First+offset;
                    if(here)FrameCue(p,frame,room);
                    if(frame==p.PauseAt){state="paused";time=0;break;}
                }
                if(here&&(restart||p.Mode=="manual"&&(int)Sample(id+".frame")!=frame))FrameCue(p,frame,room);
                if(restart&&frame==p.PauseAt)state="paused";
                Observe(id+".frame",SceneValue.Integer(frame));Observe(id+".phase",SceneValue.Integer(phase));
                Observe(id+".time",SceneValue.Number(time));Observe(id+".loops",SceneValue.Integer(loops));Observe(id+".state",SceneValue.String(state));
            }
            foreach(var p in players.Values){
                var lead=p.Leader;
                if(lead==null||lead.Native&&lead.Durations==null||p.Native&&p.Durations==null)continue;
                string id=p.Id,source=lead.Id;int room=(int)Sample("screen.current");
                string state=Signals.Read(source+".state").Value.Text,old=Signals.Read(id+".state").Value.Text;
                int phase=Math.Min(p.Period-1,(int)(Sample(source+".phase")*p.Period/lead.Period));
                int frame=FrameAt(p,phase,Backwards(p));
                bool restart=Sample(source+".inRoom")!=0&&Sample(id+".inRoom")==0;
                if(p.Scrolling)ScrollStep(p,lead.Clock=="presentation"?presentation:gameplay,restart,Sample(source+".inRoom")!=0,state);
                if(state=="running"&&old!="running")Cue(id,"started",room);
                if(frame!=(int)Sample(id+".frame")||restart)FrameCue(p,frame,room);
                if(state=="finished"&&old!="finished"){Cue(id,"finished",room);Cue(id,"completed",room);if(p.Chain!="")chains.Add(p.Chain);}
                if(Sample(source+".loops")>Sample(id+".loops")&&state!="finished")Cue(id,"looped",room);
                Observe(id+".frame",SceneValue.Integer(frame));Observe(id+".phase",SceneValue.Integer(phase));
                foreach(string field in SharedState)Observe(id+field,Signals.Read(source+field).Value);
            }
            foreach(string next in chains)MovePlayhead(players[next],"restart",0);
        }
        private static readonly string[] SharedState={".state",".time",".loops",".inRoom"};
        private void FrameCue(Playback p,int frame,int room)
        {
            Cue(p.Id,"frameChanged",room);Cue(p.Id,"frame."+frame,room);
            string marker;if(p.Markers.TryGetValue(frame,out marker))Cue(p.Id,marker,room);
        }
    }
}
