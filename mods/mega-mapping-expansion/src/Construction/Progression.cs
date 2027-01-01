using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal static partial class PrimitiveRegistry
    {
        private static FieldDescriptor Options(string key,params string[] choices){return T(key,choices[0],ReferenceKind.None,choices);}
        private static FieldDescriptor Room(){return I("screen",0,0,4096);}
        private static void AddProgression(ComponentRegistry r)
        {
            r.Add(new ComponentDescriptor("logic",SceneStateScope.Attempt,Room(),T("type"),Options("scope","Attempt","Save","Screen"),
                N("initial"),N("min"),N("max",100),N("step",1),N("duration",1,0,86400),N("rate",1),N("drain",1,0),N("recovery",0,0),
                T("source"),T("condition"),B("autoStart"),B("loop"),Options("mode","clamp","wrap","loop","pingpong","reset"),T("values"),T("weights"),
                Options("onMistake","reset","ignore","restart"),N("value"),N("seed"),B("unique"),Options("clock","Gameplay","Presentation")));
            r.Add(new ComponentDescriptor("watch",SceneStateScope.Attempt,Room(),T("eventType"),T("source"),N("duration",0,0,86400),
                N("value"),Options("direction","both","up","down"),Options("clock","Gameplay","Presentation")));
            r.Add(new ComponentDescriptor("groupStyle",SceneStateScope.Attempt,N("opacity",1,0,1)));
            ExtraFields(r);
        }
    }

    internal sealed partial class SceneProgram
    {
        private sealed class Driver
        {
            internal string Id,Type,Source,Condition;
            internal bool Flag,Saved;
            internal string[] Values;
            internal double[] Weights;
        }
        private readonly Dictionary<string,Driver> drivers=new Dictionary<string,Driver>();
        private readonly List<Driver> watches=new List<Driver>();
        private int CurrentRoom {get{return Math.Max(1,(int)Sample("player.screen"));}}
        private static double RandomUnit(string key,long n)
        {
            unchecked{
                uint h=(uint)n*2654435761u+2166136261u;
                foreach(char ch in key)h=(h^ch)*16777619u;
                h^=h>>16;h*=0x7feb352d;h^=h>>15;h*=0x846ca68b;h^=h>>16;
                return h/4294967296.0;
            }
        }
        private bool hasProgression;
        private void PrepareProgression()
        {
            foreach(var c in Components.Values){
                string id=c.Id;
                if(c.Descriptor.Kind=="watch"){
                    var w=new Driver{Id=id,Type=Word(id,"eventType"),Source=Word(id,"source")};watches.Add(w);
                    Register(id+".seen",SceneValue.Boolean(false));Register(id+".elapsed",SceneValue.Number(0));
                    Register(id+".last",SceneValue.String(""));Register(id+".previous",SceneValue.Number(0));continue;
                }
                if(c.Descriptor.Kind!="logic")continue;
                string t=Word(id,"type");var d=new Driver{Id=id,Type=t,Saved=Word(id,"scope")=="Save",
                    Flag=(" Flag Switch Gate Latch DoOnce FlipFlop ").Contains(" "+t+" "),Condition=Word(id,"condition"),Source=Word(id,"source"),
                    Values=Word(id,"values").Split(new[]{',',';'},StringSplitOptions.RemoveEmptyEntries).Select(s=>s.Trim()).ToArray()};
                drivers.Add(id,d);
                if((" Sequence RandomChoice WeightedChoice ShuffleBag MultiGate Lookup ").Contains(" "+t+" ")&&d.Values.Length==0)throw new InvalidDataException(id+": supply a list of values");
                if(t=="WeightedChoice"){
                    d.Weights=Word(id,"weights").Split(',').Select(s=>SceneValue.Parse(SceneValueKind.Number,s).X).ToArray();
                    if(d.Weights.Length!=d.Values.Length||d.Weights.Any(x=>x<0)||d.Weights.Sum()<=0)throw new InvalidDataException(id+": invalid weights");
                }
                double v=Amount(id,"initial"),max=Limit(d);
                if(max<=Amount(id,"min")||v<Amount(id,"min")||v>max)throw new InvalidDataException(id+": check min, initial and max");
                if(t=="Sequence"&&v!=Math.Floor(v))throw new InvalidDataException(id+": initial must be an index");
                Register(id+".value",d.Flag?SceneValue.Boolean(v!=0):SceneValue.Number(v));
                Register(id+".reverse",SceneValue.Boolean(false));Register(id+".room",SceneValue.Number(0));
                Register(id+".enabled",SceneValue.Boolean(v!=0));Register(id+".active",SceneValue.Boolean(d.Flag?v!=0:Amount(id,"autoStart")!=0));
                Register(id+".progress",SceneValue.Number((v-Amount(id,"min"))/(max-Amount(id,"min"))));
                Register(id+".completed",SceneValue.Boolean(t=="Timer"||t=="Cooldown"?v<=0:v>=max));
                Register(id+".choice",SceneValue.String(""));Register(id+".draw",SceneValue.Number(0));Register(id+".used",SceneValue.String(""));
                Register(id+".remaining",SceneValue.Number(v));Register(id+".time",SceneValue.Number(t=="Timer"?max-v:v));
            }
            PrepareExtras();
            hasProgression=drivers.Count!=0||HasPolicies||animations.Count!=0||queries.Count!=0||trials.Count!=0||routes.Count!=0||recordings.Count!=0;
        }
        private double Limit(Driver d){return d.Type=="Sequence"?d.Values.Length:d.Type=="Stopwatch"?1000000:Amount(d.Id,"max");}
        private void ValidateProgression()
        {
            foreach(var d in drivers.Values.Concat(watches)){
                if(d.Condition!=""&&d.Condition!=null&&Graph.Describe(d.Condition).Kind!=SceneValueKind.Boolean)throw new InvalidDataException(d.Id+": condition must be Boolean");
                if(d.Source!="")Graph.Describe(d.Source);
                if((" Threshold Lookup OnTrue OnFalse OnReached OnChanged OnHeld OnCrossed ").Contains(" "+d.Type+" ")&&d.Source=="")throw new InvalidDataException(d.Id+": supply a source");
                if(d.Type=="Every"&&Amount(d.Id,"duration")<=0)throw new InvalidDataException(d.Id+": interval must be positive");
                if(d.Saved){ReadSavedDriver(d);Signals.Describe("variable:"+d.Id+".metadata");}
            }
            ValidateExtras();
        }
        private double ReadSavedDriver(Driver d){return Sample("variable:"+d.Id+".saved");}
        private void Change(Driver d,double v,int room,bool silent=false)
        {
            string id=d.Id,t=d.Type;double min=Amount(id,"min"),max=Limit(d),old=Sample(id+".value");
            if(max<=min)return;
            if(v>max||v<min){
                string mode=Word(id,"mode");
                if(mode=="pingpong"){
                    bool backwards=v>max;v=backwards?2*max-v:2*min-v;
                    Observe(id+".reverse",SceneValue.Boolean(backwards));
                }
                if(mode=="wrap"||mode=="loop")v=v>max?min:max;
                if(mode=="reset")v=Amount(id,"initial");
                v=Math.Min(max,Math.Max(min,v));
            }
            if(d.Flag)v=v==0?0:1;
            bool done=t=="Timer"||t=="Cooldown"?v<=0:v>=max;
            bool finish=done&&Sample(id+".completed")==0;
            Observe(id+".value",d.Flag?SceneValue.Boolean(v!=0):SceneValue.Number(v));
            if(d.Flag)Observe(id+".active",SceneValue.Boolean(v!=0));
            Observe(id+".enabled",SceneValue.Boolean(v!=0));Observe(id+".progress",SceneValue.Number((v-min)/(max-min)));
            Observe(id+".completed",SceneValue.Boolean(done));Observe(id+".remaining",SceneValue.Number(v));
            Observe(id+".time",SceneValue.Number(t=="Timer"?max-v:v));graphDirty=true;
            if(d.Saved&&v!=ReadSavedDriver(d))SetVariable(id+".saved",SceneValue.Number(v));
            if(!silent&&v!=old){
                Cue(id,"changed",room);if(finish){Cue(id,"completed",room);Cue(id,"finished",room);}
                if(v==min)Cue(id,"empty",room);if(v==max)Cue(id,"full",room);
                if(d.Flag||t=="Threshold")Cue(id,v==0?"off":"on",room);
                if(t=="Threshold")Cue(id,"crossed",room);
            }
        }
        private void DrawChoice(Driver d,int room)
        {
            string id=d.Id;int n=d.Values.Length,draw=(int)Sample(id+".draw");long seed=(long)Amount(id,"seed");
            double x=RandomUnit(id,seed+draw);int index=(int)(x*n);
            Observe(id+".draw",SceneValue.Number(draw+1));graphDirty=true;
            if(d.Type=="RandomRange"){double lo=Amount(id,"min");Change(d,lo+x*(Limit(d)-lo),room);Cue(id,"chosen",room);return;}
            if(d.Type=="MultiGate")index=draw%n;
            if(d.Type=="ShuffleBag"){
                int cycle=draw/n;
                index=Enumerable.Range(0,n).OrderBy(i=>RandomUnit(id,seed+(long)cycle*n+i)).ElementAt(draw%n);
            }
            if(d.Weights!=null){
                double r=x*d.Weights.Sum();index=0;
                while(index<n-1&&(r-=d.Weights[index])>=0)index++;
            }
            Observe(id+".choice",SceneValue.String(d.Values[index]));Change(d,index,room);
            Cue(id,"chosen",room);Cue(id,d.Values[index],room);
        }
        private bool ProgressAction(ActionData a,SceneEventSample cause)
        {
            if(a.Operation=="emit"||a.Operation=="effect"||a.Operation=="cancel")return false;
            Driver d;if(!drivers.TryGetValue(a.Target,out d))return ExtraAction(a,cause);
            string id=d.Id,op=a.Operation,t=d.Type;
            if(!(" increment decrement add subtract set reset toggle enable disable start restart pause resume stop next submit choose trigger open close ").Contains(" "+op+" "))throw new InvalidDataException(id+": unknown logic action "+op);
            if(!string.IsNullOrEmpty(a.Source))Graph.Describe(a.Source);
            if((op=="choose"||op=="next")&&t!="RandomRange"&&d.Values.Length==0)throw new InvalidDataException(id+": no choices");
            if(op=="submit"&&t!="Sequence")throw new InvalidDataException(id+": submit requires Sequence");
            if(cause==null)return true;
            int room=cause.Screen;double v=Sample(id+".value");string literal=a.Value;
            if(!string.IsNullOrEmpty(a.Source)){
                if(!Graph.Available(a.Source))throw new InvalidOperationException(id+": unavailable action value");
                var val=Graph.Read(a.Source);literal=val.Kind==SceneValueKind.Text?val.Text:val.X.ToString("R",CultureInfo.InvariantCulture);
            }
            if(op=="reset"||op=="restart"||op=="stop"){
                Observe(id+".reverse",SceneValue.Boolean(false));Observe(id+".used",SceneValue.String(""));Observe(id+".draw",SceneValue.Number(0));Observe(id+".choice",SceneValue.String(""));
                Observe(id+".active",SceneValue.Boolean(op=="restart"));Change(d,Amount(id,"initial"),room);Cue(id,"reset",room);return true;
            }
            if(op=="start"||op=="pause"||op=="resume"){
                if(t=="Cooldown"&&v>0&&op=="start")return true;
                if(op=="start"&&(t=="Cooldown"||t=="Timer"))Change(d,Limit(d),room);
                Observe(id+".active",SceneValue.Boolean(op!="pause"));graphDirty=true;return true;
            }
            if(op=="next"||op=="choose"){DrawChoice(d,room);return true;}
            if(op=="submit"){
                if(v>=d.Values.Length)return true;
                if(v>=0&&d.Values[(int)v]==literal)v++;
                else{
                    Cue(id,"mistake",room);string mode=Word(id,"onMistake");
                    if(mode!="ignore")v=mode=="restart"&&literal==d.Values[0]?1:0;
                }
            }else if(op=="trigger"&&t=="DoOnce"){
                if(v!=0)return true;v=1;Cue(id,"fired",room);
            }else if(op=="toggle"||op=="trigger")v=t=="Latch"?1:1-v;
            else if(op=="enable"||op=="open")v=1;
            else if(op=="disable"||op=="close")v=0;
            else{
                if(Amount(id,"unique")!=0&&op=="increment"){
                    string k=literal??cause.Source;string used=Signals.Read(id+".used").Value.Text;
                    if(string.IsNullOrEmpty(k)||k.Contains(";"))throw new InvalidDataException(id+": expected a unique key");
                    if(used.Split(';').Contains(k)||v>=Limit(d))return true;
                    if(used.Length+k.Length>=4096)throw new InvalidDataException(id+": too many keys");
                    Observe(id+".used",SceneValue.String(used+";"+k));literal=null;
                }
                double step=string.IsNullOrEmpty(literal)?Amount(id,"step"):literal=="true"?1:literal=="false"?0:SceneValue.Parse(SceneValueKind.Number,literal).X;
                if(op!="set"&&Sample(id+".reverse")!=0)step=-step;
                v=op=="set"?step:v+(op=="subtract"||op=="decrement"?-step:step);
            }
            Change(d,v,room);return true;
        }
        private bool InRoom(string id){return Amount(id,"screen")==0||Amount(id,"screen")==CurrentRoom;}
        private double Delta(string id,double dt,double pd){return Word(id,"clock")=="Presentation"?pd:dt;}
        private void ResetDriver(Driver d)
        {
            string id=d.Id;
            Observe(id+".active",SceneValue.Boolean(Amount(id,"autoStart")!=0));Observe(id+".reverse",SceneValue.Boolean(false));
            Observe(id+".draw",SceneValue.Number(0));Observe(id+".used",SceneValue.String(""));Observe(id+".choice",SceneValue.String(""));
            Change(d,Amount(id,"initial"),CurrentRoom,true);
        }
        private void StepProgression(double dt,double pd)
        {
            StepExtras(dt,pd);
            foreach(var d in drivers.Values){
                string id=d.Id,t=d.Type;double v=Sample(id+".value"),old=v;
                if(d.Saved&&ReadSavedDriver(d)!=v){v=ReadSavedDriver(d);Change(d,v,CurrentRoom,true);}
                if(Word(id,"scope")=="Screen"&&Sample(id+".room")!=CurrentRoom){
                    Observe(id+".room",SceneValue.Number(CurrentRoom));ResetDriver(d);v=old=Amount(id,"initial");
                }
                if(!InRoom(id))continue;
                double delta=Delta(id,dt,pd);
                if(delta<=0)continue;
                if(d.Condition!=""&&!Graph.Available(d.Condition)||d.Source!=""&&!Graph.Available(d.Source))continue;
                bool test=d.Condition!=""&&Graph.Read(d.Condition).X!=0;
                if(t=="Meter")v+=delta*(test?-Amount(id,"drain"):Amount(id,"recovery"));
                if(t=="Accumulator"&&(d.Condition==""||test))v+=delta*(d.Source==""?Amount(id,"rate"):Graph.Read(d.Source).X);
                if(t=="Gate")v=test?1:0;
                if(t=="Threshold")v=Graph.Read(d.Source).X>=Amount(id,"value")?1:0;
                if(t=="Lookup"){int i=Math.Max(0,Math.Min(d.Values.Length-1,(int)Graph.Read(d.Source).X));Observe(id+".choice",SceneValue.String(d.Values[i]));v=i;}
                if(Sample(id+".active")!=0){
                    if(t=="Timer"||t=="Cooldown")v-=delta;
                    if(t=="Stopwatch")v+=delta;
                }
                if(Math.Abs(v)<1e-10)v=0;
                if(old!=v)Change(d,v,CurrentRoom);
                if((t=="Timer"||t=="Cooldown")&&v<=0&&Sample(id+".active")!=0){
                    if(Amount(id,"loop")!=0)Change(d,Limit(d),CurrentRoom);
                    else Observe(id+".active",SceneValue.Boolean(false));
                }
            }
        }
        private void StepWatches(double dt,double pd)
        {
            foreach(var w in watches){
                string id=w.Id,t=w.Type;double delta=Delta(id,dt,pd);
                if(!InRoom(id)){Observe(id+".seen",SceneValue.Boolean(false));Observe(id+".elapsed",SceneValue.Number(0));continue;}
                if(delta<=0||w.Source!=""&&!Graph.Available(w.Source))continue;
                bool seen=Sample(id+".seen")!=0;
                double time=Sample(id+".elapsed"),period=Amount(id,"duration"),target=Amount(id,"value"),prev=Sample(id+".previous");
                var v=w.Source==""?SceneValue.Number(0):Graph.Read(w.Source);
                string key=v.Kind==SceneValueKind.Text?v.Text:v.ToString(),dir=Word(id,"direction");
                bool fire=false;int count=1;
                switch(t){
                    case "OnChanged":fire=seen&&(v.X!=prev||key!=Signals.Read(id+".last").Value.Text);break;
                    case "OnReached":fire=v.X==target&&(!seen||prev!=target);break;
                    case "OnTrue":fire=v.X!=0&&(!seen||prev==0);break;
                    case "OnFalse":fire=v.X==0&&(!seen||prev!=0);break;
                    case "OnCrossed":fire=seen&&(dir!="down"&&prev<target&&v.X>=target||dir!="up"&&prev>target&&v.X<=target);break;
                    case "OnHeld":double last=time;time=v.X==0?0:time+delta;fire=v.X!=0&&time>=period&&(period==0?!seen||prev==0:last<period);break;
                    case "Every":case "After":
                        double before=time;time+=delta;
                        fire=time+1e-10>=period&&(t=="Every"||!seen||before<period);
                        if(fire&&t=="Every"&&period>0){
                            double elapsed=Math.Floor((time+1e-10)/period);
                            count=(int)Math.Min(64,elapsed);
                            time=Math.Max(0,time-elapsed*period);
                        }else if(fire)time=Math.Max(time,period);
                        break;
                }
                Observe(id+".elapsed",SceneValue.Number(time));Observe(id+".seen",SceneValue.Boolean(true));
                Observe(id+".previous",SceneValue.Number(v.X));Observe(id+".last",SceneValue.String(key));
                if(fire)for(int i=0;i<count;i++)Cue(id,"fired",CurrentRoom);
            }
        }
    }
}
