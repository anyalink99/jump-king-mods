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
        private static void RecoveryFields(ComponentRegistry r)
        {
            r.Add(new ComponentDescriptor("checkpoint",SceneStateScope.Attempt,Room(),V("position"),T("include"),B("move",true)));
            r.Add(new ComponentDescriptor("trial",SceneStateScope.Attempt,Room(),T("checkpoint",reference:ReferenceKind.Component),
                Options("onFailure","restart","stop","restore"),Options("onReload","resume","restart","restore","stop"),B("saved")));
            r.Add(new ComponentDescriptor("route",SceneStateScope.Attempt,Room(),V("position"),N("to",1,1,4096),B("enabled",true),
                Options("edge","","left","right","top","bottom"),N("from",0,0,480),N("until",480,0,480),Options("velocity","stop","keep"),B("relative"),B("mirror"),B("locked"),N("margin",1,0,50)));
        }
    }
    internal sealed partial class PlacementCompiler
    {
        private bool RecoveryElement(XElement e)
        {
            if(e.Name!="Trial"&&e.Name!="SavePoint"&&e.Name!="Checkpoint"&&e.Name!="Route")return false;
            bool trial=e.Name=="Trial",checkpoint=e.Name=="Checkpoint"||e.Name=="SavePoint";
            var p=Part(id,trial?"trial":checkpoint?"checkpoint":"route","screen",screen);
            string scope=Take(e,"scope",root.Attribute("saveId")==null?"Attempt":"Save");
            if(scope!="Attempt"&&scope!="Save")throw new InvalidDataException(id+": use Save or Attempt");
            if(e.Name=="Route"&&e.Attribute("end")!=null)e.SetAttributeValue("until",Take(e,"end"));
            if(trial){
                Field(p,"saved",scope=="Save"?"true":"false");
                if(scope=="Save")Section("Variables").Add(E("Variable","id",id+".status","scope","Save","kind","Text","value","idle"));
                foreach(var op in new[]{"start","success","failure"}){
                    string k=op+"On";if(e.Attribute(k)==null)continue;
                    var rule=E("On","event",Take(e,k));rule.Add(E("Action","op",op,"target",id));Trigger(rule,id);
                }
            }else if(checkpoint){
                Field(p,"move",e.Name=="Checkpoint"?"true":"false");
                Section("Variables").Add(E("Variable","id",id+".snapshot","scope",scope,"kind","Text","value",""));
            }
            if(e.Attribute("when")!=null)e.SetAttributeValue("enabled",Braces(Take(e,"when")));
            foreach(var a in e.Attributes().ToArray())Field(p,a.Name.LocalName,Take(e,a.Name.LocalName));
            Empty(e);return true;
        }
    }
    internal sealed partial class SceneProgram
    {
        internal Action<int,SceneValue> Travel;
        internal Action CommitProgress;
        private readonly Dictionary<string,string[]> points=new Dictionary<string,string[]>();
        private readonly List<string> trials=new List<string>(),routes=new List<string>();
        private void PrepareRecovery()
        {
            Register("route.history",SceneValue.String(""));Register("route.last",SceneValue.Integer(0));
            foreach(var c in Components.Values){
                string id=c.Id;
                if(c.Descriptor.Kind=="checkpoint")points.Add(id,Word(id,"include").Split(new[]{',',';'},StringSplitOptions.RemoveEmptyEntries).Select(s=>s.Trim()).ToArray());
                if(c.Descriptor.Kind=="route"){routes.Add(id);Register(id+".touching",SceneValue.Boolean(false));}
                if(c.Descriptor.Kind=="trial"){
                    trials.Add(id);Register(id+".active",SceneValue.Boolean(false));Register(id+".completed",SceneValue.Boolean(false));
                    Register(id+".restored",SceneValue.Boolean(false));
                }
            }
        }
        private void ValidateRecovery()
        {
            foreach(string id in routes)if(Amount(id,"from")>=Amount(id,"until")||Amount(id,"relative")!=0&&Word(id,"edge")=="")throw new InvalidDataException(id+": invalid edge segment or relative arrival");
            foreach(string id in trials)if(!points.ContainsKey(Word(id,"checkpoint")))throw new InvalidDataException(id+": trial needs a checkpoint");
            foreach(var point in points)foreach(string address in point.Value){
                if(address.Contains("/")){
                    var slot=Properties.Require(address);if(!slot.Descriptor.Bindable)throw new InvalidDataException(address+": only dynamic fields can be saved");
                }else if(!drivers.ContainsKey(address))Signals.Describe("variable:"+address);
            }
        }
        private SceneValue PointValue(string key)
        {
            if(key.Contains("/"))return Properties.Require(key).Value;
            if(drivers.ContainsKey(key))return Signals.Read(key+".value").Value;
            return ReadVariable(key);
        }
        private void CapturePoint(string id)
        {
            var entries=new List<string>();
            foreach(string k in points[id]){
                entries.Add(Uri.EscapeDataString(k)+"="+Uri.EscapeDataString(PointValue(k).ToString()));
                if(drivers.ContainsKey(k))foreach(string suffix in new[]{"active","reverse","draw","used","choice"})
                    entries.Add(":"+Uri.EscapeDataString(k)+":"+suffix+"="+Uri.EscapeDataString(Signals.Read(k+"."+suffix).Value.ToString()));
            }
            SetVariable(id+".snapshot",SceneValue.String(string.Join("|",entries)));
        }
        private void Go(int screen,SceneValue pos)
        {
            if(screen<1||screen>4096||pos.X<0||pos.X>462||pos.Y<0||pos.Y>334)throw new InvalidDataException("Travel needs a valid screen and top-left position inside 480x360");
            if(Travel!=null)Travel(screen,pos);
        }
        private void RestorePoint(string id,bool move)
        {
            var data=ReadVariable(id+".snapshot").Text;
            if(data!=""){
                var parsed=new Dictionary<string,SceneValue>();
                var metadata=new Dictionary<string,SceneValue>();
                foreach(string item in data.Split('|')){
                    int eq=item.IndexOf('=');if(eq<0)continue;
                    if(item.StartsWith(":")){
                        var parts=item.Substring(0,eq).Split(':');if(parts.Length!=3)continue;
                        string owner=Uri.UnescapeDataString(parts[1]);
                        if(!points[id].Contains(owner)||!drivers.ContainsKey(owner)||!new[]{"active","reverse","draw","used","choice"}.Contains(parts[2]))continue;
                        string signal=owner+"."+parts[2];
                        metadata[signal]=SceneValue.Parse(Signals.Read(signal).Value.Kind,Uri.UnescapeDataString(item.Substring(eq+1)));continue;
                    }
                    string key=Uri.UnescapeDataString(item.Substring(0,eq));if(!points[id].Contains(key))continue;
                    parsed[key]=SceneValue.Parse(PointValue(key).Kind,Uri.UnescapeDataString(item.Substring(eq+1)));
                }
                foreach(var pair in parsed){
                    string key=pair.Key;
                    if(drivers.ContainsKey(key))Change(drivers[key],pair.Value.X,CurrentRoom,true);
                    else if(key.Contains("/")){
                        Command slot;if(commandSlots.TryGetValue(key,out slot)){Observe(slot.Key+"active",SceneValue.Boolean(false));Properties.Remove("command",slot.Key);}
                        Properties.Set(new PropertyContribution{Owner="checkpoint",Id=key,Mode="set",Target=key,Value=pair.Value,Priority=1,Gain=1});
                    }else SetVariable(key,pair.Value);
                }
                foreach(var field in metadata)Observe(field.Key,field.Value);
            }
            if(move&&Amount(id,"move")!=0)Go(Amount(id,"screen")==0?CurrentRoom:(int)Amount(id,"screen"),Setting(id,"position"));
            Cue(id,"restored",CurrentRoom);
        }
        private void Trial(string id,string status)
        {
            Observe(id+".active",SceneValue.Boolean(status=="active"));Observe(id+".completed",SceneValue.Boolean(status=="completed"));graphDirty=true;
            if(Amount(id,"saved")!=0){SetVariable(id+".status",SceneValue.String(status));if(CommitProgress!=null)CommitProgress();}
            Cue(id,status,CurrentRoom);
        }
        private bool RecoveryAction(ActionData a,SceneEventSample cause)
        {
            string id=a.Target,op=a.Operation;
            if(op=="returnPrevious"||op=="restartRoom"){
                if(cause!=null){
                    int room=op=="returnPrevious"?(int)Sample("screen.previous"):CurrentRoom;
                    var center=Signals.Read("screen.entryPosition").Value;
                    if(room>0)Go(room,string.IsNullOrEmpty(a.Value)?SceneValue.Vector(Math.Max(0,Math.Min(462,center.X-9)),Math.Max(0,Math.Min(334,center.Y-13))):SceneValue.Parse(SceneValueKind.Vector2,a.Value));
                }
                return true;
            }
            if(op=="skipScene"){if(cause!=null)SkipScenes(true);return true;}
            if((op=="teleport"||op=="route")&&routes.Contains(id)){
                if(cause!=null&&Amount(id,"enabled")!=0&&Amount(id,"locked")==0)TakeRoute(id);
                return true;
            }
            if(points.ContainsKey(id)){
                if(!(" savePoint saveCheckpoint restoreCheckpoint restorePoint teleport restartArea ").Contains(" "+op+" "))throw new InvalidDataException(id+": expected checkpoint action");
                if(cause!=null){
                    if(op=="saveCheckpoint"||op=="savePoint")CapturePoint(id);else RestorePoint(id,true);
                }
                return true;
            }
            if(!trials.Contains(id))return false;
            if(!(" start success failure fail restart complete stop ").Contains(" "+op+" "))throw new InvalidDataException(id+": unknown trial action");
            if(cause==null)return true;
            string point=Word(id,"checkpoint");
            if(op=="start"){CapturePoint(point);Trial(id,"active");}
            else if(op=="success"||op=="complete")Trial(id,"completed");
            else if(op=="stop")Trial(id,"idle");
            else{
                string mode=op=="restart"?"restart":Word(id,"onFailure");
                if(mode!="stop")RestorePoint(point,true);Trial(id,mode=="restart"?"active":"failed");Cue(id,"failure",CurrentRoom);
            }
            return true;
        }
        private void StepRecovery()
        {
            foreach(string id in trials)if(Sample(id+".restored")==0){
                Observe(id+".restored",SceneValue.Boolean(true));
                if(Amount(id,"saved")==0)continue;
                string status=ReadVariable(id+".status").Text;
                if(status=="active"){
                    string mode=Word(id,"onReload"),close=Policy("closeRequest");
                    if(close=="restartTrial")mode="restart";if(close=="restoreCheckpoint")mode="restore";
                    if(mode=="restore"||mode=="restart")RestorePoint(Word(id,"checkpoint"),true);
                    Trial(id,mode=="restore"||mode=="stop"?"idle":"active");
                }else if(status=="completed")Observe(id+".completed",SceneValue.Boolean(true));
            }
            foreach(string id in routes){
                var pos=Signals.Read("player.position").Value;string edge=Word(id,"edge");double pad=Amount(id,"margin");
                double axis=edge=="top"||edge=="bottom"?pos.X+9:pos.Y+13;
                bool hit=axis>=Amount(id,"from")&&axis<Amount(id,"until")&&InRoom(id)&&Sample("player.present")!=0&&Amount(id,"enabled")!=0&&
                    (edge=="left"&&pos.X<=pad||edge=="right"&&pos.X>=462-pad||edge=="top"&&pos.Y<=pad||edge=="bottom"&&pos.Y>=334-pad);
                bool old=Sample(id+".touching")!=0;Observe(id+".touching",SceneValue.Boolean(hit));
                if(!hit)continue;
                if(Amount(id,"locked")!=0)Go(CurrentRoom,SceneValue.Vector(Math.Max(1+pad,Math.Min(461-pad,pos.X)),Math.Max(1+pad,Math.Min(333-pad,pos.Y))));
                else if(!old){TakeRoute(id);break;}
            }
        }
    }
}
