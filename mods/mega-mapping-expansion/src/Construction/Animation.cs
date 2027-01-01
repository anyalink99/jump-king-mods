using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class SceneProgram
    {
        private sealed class Track
        {
            internal string Id,Type,Subject,Owner,Sync;
            internal string Active,Elapsed,LeaderTime,Applied,Contribution;
            internal PropertySlot Room,Clock,Delay,Playback,Repeat,Period,Phase,Reverse,Center,Radius;
            internal void Link(PropertyStore store)
            {
                Active=Id+".active";Elapsed=Id+".elapsed";Applied=Id+".applied";LeaderTime=Sync+".elapsed";
                Contribution=Output.Owner+"/"+Output.Id;
                Room=store.Require(Id+"/screen");Clock=store.Require(Id+"/clock");
                Delay=store.Require(Id+"/delay");Playback=store.Require(Id+"/playback");
                Repeat=store.Require(Id+"/repeat");Period=store.Require(Id+"/period");
                Phase=store.Require(Id+"/phase");Reverse=store.Require(Id+"/reverse");
                Center=store.Require(Id+"/center");Radius=store.Require(Id+"/radius");
            }
            internal readonly PropertyContribution Output=new PropertyContribution{Id="animation",Mode="set",Gain=1,Priority=5};
            internal SceneValue Amplitude;
            internal readonly List<Key> Keys=new List<Key>();
        }
        private sealed class Key{internal double Time;internal SceneValue Value;internal string Ease;}
        private readonly Dictionary<string,Track> animations=new Dictionary<string,Track>();
        private readonly List<string> queries=new List<string>();
        private readonly Dictionary<string,SceneValue[]> blockers=new Dictionary<string,SceneValue[]>();
        private string[] lamps;
        private List<string> roomLamps;
        private int indexedRoom;
        private List<string> LightsIn(int screen)
        {
            if(indexedRoom==screen)return roomLamps;
            indexedRoom=screen;roomLamps.Clear();
            foreach(string lamp in lamps){
                var pose=Location(lamp);
                if(pose.Visible&&(screen==0||pose.Screen==0||pose.Screen==screen))roomLamps.Add(lamp);
            }
            return roomLamps;
        }
        private readonly List<SceneryBox> queryBoxes=new List<SceneryBox>();
        private void PrepareTracks()
        {
            foreach(var c in Components.Values){
                string id=c.Id;
                if(c.Descriptor.Kind=="spatialQuery"){
                    queries.Add(id);string q=Word(id,"query");
                    Register(id+".result",q=="distance"||q=="brightness"?SceneValue.Number(0):q=="nearest"?SceneValue.String(""):SceneValue.Boolean(false));
                    Register(id+".previous",SceneValue.Number(-1));
                    if(q=="near"||q=="visited")SceneValue.Parse(q=="near"?SceneValueKind.Number:SceneValueKind.Integer,Word(id,q=="near"?"second":"first"));
                }
                if(c.Descriptor.Kind!="motion")continue;
                string group=Word(id,"syncGroup");
                var a=new Track{Id=id,Type=Word(id,"type"),Subject=Word(id,"subject"),Sync=id};
                if(group!="")foreach(var other in animations.Values)if(Word(other.Id,"syncGroup")==group){a.Sync=other.Id;break;}
                animations.Add(id,a);
                Register(id+".applied",SceneValue.Boolean(false));Register(id+".elapsed",SceneValue.Number(0));Register(id+".completed",SceneValue.Boolean(false));Register(id+".active",SceneValue.Boolean(Amount(id,"autoStart")!=0));
            }
        }
        private void ValidateTracks()
        {
            if(queries.Count!=0){
                lamps=Components.Values.Where(c=>c.Descriptor.Kind=="light").Select(c=>c.Id).ToArray();
                roomLamps=new List<string>(lamps.Length);
                foreach(var c in Components.Values)if(c.Descriptor.Kind=="receiver"&&Word(c.Id,"mode")=="occlusion"&&Word(c.Id,"outline")!="")
                    blockers[c.Id]=Word(c.Id,"outline").Split(';').Select(p=>SceneValue.Parse(SceneValueKind.Vector2,p)).ToArray();
            }
            foreach(var a in animations.Values){
                string id=a.Id,t=a.Type;var parts=Word(id,"address").Split('/');
                if(parts.Length!=2||!Components.ContainsKey(parts[0]))throw new InvalidDataException(id+": expected object/property");
                a.Owner=parts[0];string key=a.Owner;
                if(Components.ContainsKey(key+".pose")&&(parts[1]=="position"||parts[1]=="rotation"||parts[1]=="scale"))key+=".pose";
                string target=key+"/"+parts[1];var slot=Properties.Require(target);var kind=slot.Descriptor.Kind;
                a.Output.Owner="motion:"+id;a.Output.Target=target;a.Output.Value=slot.Baseline;
                if(t=="Oscillate"||t=="Noise"||t=="Spin"){a.Output.Mode="add";a.Amplitude=SceneValue.Parse(kind,Word(id,"amplitude"));}
                if(t=="Orbit"||t=="FollowNearest"||t=="MaintainDistance"||t=="FollowPath"){
                    if(kind!=SceneValueKind.Vector2)throw new InvalidDataException(id+": expected Vector2");
                }else if(t=="Animate"||t=="Oscillate"||t=="Noise"){
                    if(kind!=SceneValueKind.Number&&kind!=SceneValueKind.Vector2&&kind!=SceneValueKind.Color)throw new InvalidDataException(id+": expected numeric, vector or color target");
                }else if(kind!=SceneValueKind.Number)throw new InvalidDataException(id+": expected numeric target");
                Properties.Validate(a.Output);a.Link(Properties);
                if(t=="Proximity"&&Amount(id,"near")>=Amount(id,"far"))throw new InvalidDataException(id+": far must exceed near");
                if(t=="Animate"||t=="FollowPath"){
                    foreach(string encoded in Word(id,"keys").Split(';')){
                        var fields=encoded.Split(':');if(fields.Length!=3)throw new InvalidDataException(id+": keys require time and value");
                        var k=new Key{Time=SceneValue.Parse(SceneValueKind.Number,fields[0]).X,Value=SceneValue.Parse(kind,fields[1]),Ease=fields[2]};
                        if(k.Time<0||k.Time>Amount(id,"period")||a.Keys.Count>0&&k.Time<=a.Keys.Last().Time||!(" linear smooth in out step ").Contains(" "+k.Ease+" "))throw new InvalidDataException(id+": invalid key time or easing");
                        slot.Descriptor.Validate(k.Value);a.Keys.Add(k);
                    }
                    if(a.Keys.Count<2)throw new InvalidDataException(id+": expected at least two keys");
                }
            }
        }
        private bool TrackAction(ActionData a,SceneEventSample cause)
        {
            Track t;if(!animations.TryGetValue(a.Target,out t))return false;
            if(!(" play start restart resume stop pause reset ").Contains(" "+a.Operation+" "))throw new InvalidDataException(t.Id+": invalid motion command");
            if(cause!=null){
                string id=t.Id;
                if(a.Operation!="pause"&&a.Operation!="resume"){Observe(id+".elapsed",SceneValue.Number(0));Observe(id+".completed",SceneValue.Boolean(false));}
                if(a.Operation=="stop"||a.Operation=="reset"){Properties.Remove(t.Output.Owner,t.Output.Id);Observe(id+".applied",SceneValue.Boolean(false));}
                Observe(id+".active",SceneValue.Boolean(a.Operation!="pause"&&a.Operation!="stop"&&a.Operation!="reset"));graphDirty=true;
            }
            return true;
        }
        private static double EaseKey(double x,string ease)
        {return ease=="smooth"?x*x*(3-2*x):ease=="in"?x*x:ease=="out"?1-(1-x)*(1-x):ease=="step"&&x<1?0:x;}
        private static SceneValue MixKey(SceneValue x,SceneValue y,double p)
        {
            double u=x.X+(y.X-x.X)*p,v=x.Y+(y.Y-x.Y)*p;
            return x.Kind==SceneValueKind.Color?SceneValue.Color(u,v,x.Z+(y.Z-x.Z)*p,x.W+(y.W-x.W)*p):x.Kind==SceneValueKind.Vector2?SceneValue.Vector(u,v):SceneValue.Number(u);
        }
        private SceneValue TrackValue(Track a,double time,double phase)
        {
            string id=a.Id,t=a.Type;
            if(t=="Animate"||t=="FollowPath"){
                double age=phase*Amount(id,"period");var prev=a.Keys[0];
                if(age<=prev.Time)return prev.Value;
                for(int i=1;i<a.Keys.Count;i++){
                    var k=a.Keys[i];if(k.Time>=age)return MixKey(prev.Value,k.Value,EaseKey((age-prev.Time)/(k.Time-prev.Time),k.Ease));
                    prev=k;
                }
                return prev.Value;
            }
            if(t=="Spin")return SceneValue.Number((time*Amount(id,"speed")*(Amount(id,"reverse")!=0?-1:1)+Amount(id,"phase")*360)%360);
            double angle=phase*2*Math.PI;
            if(t=="Orbit"){
                var c=a.Center.Value;var r=a.Radius.Value;return SceneValue.Vector(c.X+r.X*Math.Cos(angle),c.Y+r.Y*Math.Sin(angle));
            }
            if(t=="Noise"||t=="Oscillate"){
                double f=Math.Sin(angle);
                if(t=="Noise"){
                    double n=time*Amount(id,"frequency");long i=(long)n;
                    double w=Amount(id,"smooth")!=0?EaseKey(n-i,"smooth"):0;
                    f=2*((1-w)*RandomUnit(id,i)+w*RandomUnit(id,i+1))-1;
                }
                return MixKey(a.Amplitude,a.Amplitude.Kind==SceneValueKind.Vector2?SceneValue.Vector(0,0):SceneValue.Number(0),1-f);
            }
            var owner=Location(a.Owner);var subject=Location(Closest(a.Subject,owner));
            double d=Distance22(owner,subject),dx=owner.X-subject.X,dy=owner.Y-subject.Y;
            if(t=="LookAt")return SceneValue.Number(Math.Atan2(-dy,-dx)*180/Math.PI);
            if(t=="Proximity"){
                double f=Math.Max(0,Math.Min(1,(d-Amount(id,"near"))/Math.Max(.00001,Amount(id,"far")-Amount(id,"near"))));
                return SceneValue.Number(Amount(id,"from")+(Amount(id,"to")-Amount(id,"from"))*EaseKey(f,Word(id,"easing")));
            }
            var offset=Setting(id,"offset");double ratio=t=="MaintainDistance"&&d>0?Amount(id,"distance")/d:0;
            return SceneValue.Vector(subject.X+dx*ratio+offset.X,subject.Y+dy*ratio+offset.Y);
        }
        private void RestoreTracks(){StepTracks(0,0,true);}
        private void StepTracks(double dt,double pd,bool restore=false)
        {
            if(animations.Count==0&&queries.Count==0)return;
            ObservationPoses.Refresh();
            indexedRoom=-1;
            if(!restore)foreach(string q in queries)QuerySpace(q);
            int room=CurrentRoom;
            foreach(var a in animations.Values){
                string id=a.Id;
                if(restore&&Sample(a.Applied)==0){Properties.Remove(a.Output.Owner,a.Output.Id);continue;}
                if(!restore&&((a.Room.Value.X!=0&&a.Room.Value.X!=room&&!(a.Clock.Value.Text=="Presentation"&&InView((int)a.Room.Value.X)))||Sample(a.Active)==0))continue;
                double elapsed=Sample(a.Elapsed)+(a.Clock.Value.Text=="Presentation"?pd:dt);Observe(a.Elapsed,SceneValue.Number(elapsed));
                double time=(a.Sync==id?elapsed:Sample(a.LeaderTime))-a.Delay.Value.X;if(time<0)continue;
                string playback=a.Playback.Value.Text;bool ping=playback=="pingpong";
                double count=playback=="once"?1:a.Repeat.Value.X,period=Math.Max(.0001,a.Period.Value.X);
                double cycles=time/period;bool done=count>0&&cycles>=count*(ping?2:1);
                double phase=(cycles+a.Phase.Value.X)%(ping?2:1);
                if(phase<0)phase+=ping?2:1;if(phase>1)phase=2-phase;if(done)phase=ping?0:1;
                if(a.Reverse.Value.X!=0)phase=1-phase;
                a.Output.Value=TrackValue(a,time,phase);Properties.Set(a.Output,a.Contribution);
                if(Sample(a.Applied)==0)Observe(a.Applied,SceneValue.Boolean(true));
                if(done&&!restore){
                    Observe(id+".active",SceneValue.Boolean(false));Observe(id+".completed",SceneValue.Boolean(true));Cue(id,"completed",CurrentRoom);
                    string finish=Word(id,"onFinish");if(finish!="")Signals.Emit(finish,id,"scene",CurrentRoom,gameplayTime);
                }
            }
        }
        private readonly Dictionary<string,string[]> tagged=new Dictionary<string,string[]>();
        private string Closest(string token,ComponentPose source)
        {
            if(!token.StartsWith("tag:",StringComparison.Ordinal))return token;
            string tag=token.Substring(4),result="";double best=double.MaxValue;
            string[] candidates;
            if(!tagged.TryGetValue(tag,out candidates))tagged[tag]=candidates=Components.Values.Where(c=>c.Tags.Contains(tag)).Select(c=>c.Id).ToArray();
            foreach(string candidate in candidates){
                var pose=Location(candidate);if(!pose.Visible||pose.Screen!=0&&source.Screen!=0&&pose.Screen!=source.Screen)continue;
                double dx=pose.X-source.X,dy=pose.Y-source.Y,d=dx*dx+dy*dy;
                if(d<best){result=candidate;best=d;}
            }
            return result;
        }
        private ComponentPose Location(string token)
        {
            ComponentPose p=ComponentPose.Identity;
            if(token=="player"||token=="actor:player"){
                var v=Signals.Read("player.center").Value;p.X=v.X;p.Y=v.Y;p.Screen=CurrentRoom;p.Rotation=Sample("player.facingLeft")!=0?180:0;return p;
            }
            CompiledComponent c;
            if(Components.TryGetValue(token,out c)){
                if(c.Descriptor.Kind=="transform")return ObservationPoses.Resolve(token);
                if(c.Descriptor.Kind=="light"||c.Descriptor.Fields.Any(f=>f.Name=="transform"))return ObservationPoses.Resolve(Word(token,"transform"));
                if(c.Descriptor.Kind=="prop"||c.Descriptor.Kind=="scrollingImage"){
                    NativeControllers.SceneryBoxes(this,token,queryBoxes);
                    if(queryBoxes.Count!=0){p=queryBoxes[0].Pose;var center=queryBoxes[0].At("center");p.X=center.X;p.Y=center.Y;return p;}
                    if(c.Descriptor.Kind=="scrollingImage"){p.Visible=false;return p;}
                }
                if(c.Descriptor.Kind=="prop"||c.Descriptor.Kind=="npc"){
                    var pos=Signals.Read(token+".position").Value;p.X=pos.X;p.Y=pos.Y;p.Screen=(int)Amount(token,"screen");return p;
                }
            }
            p.Visible=false;return p;
        }
        private static double Distance22(ComponentPose a,ComponentPose b)
        {
            if(!a.Visible||!b.Visible||a.Screen!=0&&b.Screen!=0&&a.Screen!=b.Screen)return 1000000;
            return Math.Sqrt((a.X-b.X)*(a.X-b.X)+(a.Y-b.Y)*(a.Y-b.Y));
        }
        private bool ClearSight(ComponentPose a,ComponentPose b)
        {
            foreach(var block in blockers){
                var p=Location(block.Key);if(!p.Visible||p.Screen!=0&&p.Screen!=CurrentRoom)continue;
                var v=block.Value;var prev=p.Point(v[v.Length-1]);
                foreach(var vertex in v){
                    var next=p.Point(vertex);double x=b.X-a.X,y=b.Y-a.Y,h=next.X-prev.X,k=next.Y-prev.Y;
                    double det=x*k-y*h;
                    if(Math.Abs(det)>1e-8){
                        double t=((prev.X-a.X)*k-(prev.Y-a.Y)*h)/det,u=((prev.X-a.X)*y-(prev.Y-a.Y)*x)/det;
                        if(t>0&&t<1&&u>=0&&u<=1)return false;
                    }
                    prev=next;
                }
            }
            return true;
        }
        private bool InBeam(string id,ComponentPose b)
        {
            var a=Location(id);double d=Distance22(a,b),scale=Math.Max(Math.Abs(a.ScaleX),Math.Abs(a.ScaleY));
            if(d>Amount(id,"radius")*scale||Amount(id,"enabled")==0||Amount(id,"intensity")<=0)return false;
            double angle=(a.Rotation+presentationTime*Amount(id,"spin"))*Math.PI/180;
            double dot=(b.X-a.X)*Math.Cos(angle)+(b.Y-a.Y)*Math.Sin(angle);
            return (Amount(id,"nearClip")==0||dot>=Amount(id,"nearClip")*scale)&&dot>=d*Math.Cos(Amount(id,"cone")*Math.PI/360)-1e-8;
        }
        internal IEnumerable<SceneValue[]> SightLines()
        {
            foreach(var id in queries){
                string q=Word(id,"query");if(q!="visibleTo"&&q!="lookingAt"&&q!="inCone")continue;
                string other=Word(id,"second");var a=Location(Word(id,"first"));var b=Location(other==""?"player":other);
                if(Distance22(a,b)<1000000)yield return new[]{SceneValue.Vector(a.X,a.Y),SceneValue.Vector(b.X,b.Y),Signals.Read(id+".result").Value};
            }
        }
        private void QuerySpace(string id)
        {
            string q=Word(id,"query"),key=id+".result",one=Word(id,"first"),two=Word(id,"second");
            if(q=="visited"){Observe(key,SceneValue.Boolean(visits.ContainsKey(int.Parse(one))));return;}
            var player=Location("player");
            if(q=="nearest"){Observe(key,SceneValue.String(Closest(one.StartsWith("tag:")?one:"tag:"+one,player)));return;}
            bool unary=two==""||q=="near";var a=unary?player:Location(one);var b=Location(unary?one:two);
            double d=Distance22(a,b);
            if(q=="distance"){Observe(key,SceneValue.Number(d));return;}
            if(q=="brightness"){
                double total=0;
                foreach(string light in LightsIn(b.Screen))if(InBeam(light,b)&&(Word(light,"occluders")==""||ClearSight(Location(light),b))){
                    var center=Location(light);double range=Amount(light,"radius")*Math.Max(Math.Abs(center.ScaleX),Math.Abs(center.ScaleY));
                    if(range>0)total+=Amount(light,"intensity")*Math.Max(0,1-Distance22(center,b)/range);
                }
                Observe(key,SceneValue.Number(total));return;
            }
            double previous=Sample(id+".previous");Observe(id+".previous",SceneValue.Number(d));bool result=false;
            if(d<1000000)switch(q){
                case "near":result=d<=SceneValue.Parse(SceneValueKind.Number,two).X;break;
                case "approaching":result=previous>=0&&d<previous;break;
                case "receding":result=previous>=0&&d>previous;break;
                case "leftOf":result=a.X<b.X;break;
                case "rightOf":result=a.X>b.X;break;
                case "lookingAt":double rad=a.Rotation*Math.PI/180;result=(b.X-a.X)*Math.Cos(rad)+(b.Y-a.Y)*Math.Sin(rad)>0;break;
                case "visibleTo":result=ClearSight(a,b);break;
                case "inCone":result=lamps.Contains(one)&&InBeam(one,unary?player:b);break;
                case "dark":case "illuminated":
                    foreach(string light in LightsIn(b.Screen))if(InBeam(light,b)&&(Word(light,"occluders")==""||ClearSight(Location(light),b))){result=true;break;}
                    if(q=="dark")result=!result;break;
            }
            Observe(key,SceneValue.Boolean(result));
        }
    }
}
