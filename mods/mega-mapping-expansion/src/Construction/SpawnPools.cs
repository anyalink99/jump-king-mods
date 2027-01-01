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
        private readonly Dictionary<string,string[]> pools=new Dictionary<string,string[]>();
        private readonly Dictionary<string,string> slotOwners=new Dictionary<string,string>();
        private void PreparePools()
        {
            foreach(var c in Components.Values)if(c.Descriptor.Kind=="spawnPool"){
                string k=c.Id;var names=Enumerable.Range(1,(int)Amount(k,"capacity")).Select(i=>k+".s"+i).ToArray();
                pools.Add(k,names);
                Register(k+".count",SceneValue.Number(0));Register(k+".serial",SceneValue.Number(0));
                Register(k+".nearest",SceneValue.String(""));Register(k+".distance",SceneValue.Number(-1));
                foreach(var name in names){
                    slotOwners.Add(name,k);
                    foreach(var state in new[]{"active","destroyed","touching"})Register(name+"."+state,SceneValue.Boolean(false));
                    foreach(var state in new[]{"age","generation","lifetime","state"})Register(name+"."+state,SceneValue.Number(0));
                    Register(name+".location",SceneValue.Vector(0,0));Register(name+".speed",SceneValue.Vector(0,0));
                    Register(name+".room",SceneValue.Number(1));
                }
            }
        }
        private readonly HashSet<string> spawnBindings=new HashSet<string>();
        private void ValidatePools()
        {
            if(pools.Count!=0)foreach(var b in Definition.Bindings)spawnBindings.Add(b.Target);
            foreach(var c in Components.Values)if(c.Descriptor.Kind=="spawnRequest"&&!pools.ContainsKey(Word(c.Id,"pool")))throw new InvalidDataException(c.Id+": unknown spawn pool "+Word(c.Id,"pool"));
        }
        private void Retire(string name,bool destroy)
        {
            if(destroy)Observe(name+".destroyed",SceneValue.Boolean(true));
            if(Sample(name+".active")==0)return;
            var owner=slotOwners[name];int room=(int)Sample(name+".room");
            if(Sample(name+".touching")!=0)Cue(name,"leave",room);
            Observe(name+".active",SceneValue.Boolean(false));Observe(name+".touching",SceneValue.Boolean(false));
            Observe(owner+".count",SceneValue.Number(Sample(owner+".count")-1));Cue(name,"despawn",room);
        }
        private SceneValue SpawnValue(string request,string k,string key)
        {
            return Setting(Components[request].Explicit.Contains(key)||spawnBindings.Contains(request+"/"+key)?request:k,key);
        }
        private void SpawnOne(string request)
        {
            string k=Word(request,"pool"),free=null,oldest=null;
            foreach(string name in pools[k]){
                if(Sample(name+".destroyed")!=0)continue;
                if(Sample(name+".active")==0){free=name;break;}
                if(oldest==null||Sample(name+".generation")<Sample(oldest+".generation"))oldest=name;
            }
            if(free==null&&oldest!=null&&Word(k,"overflow")=="oldest"){Retire(oldest,false);free=oldest;}
            if(free==null){Cue(k,"full",CurrentRoom);return;}
            int room=(int)Amount(k,"screen");if(room==0)room=Math.Max(1,CurrentRoom);
            double serial=Sample(k+".serial")+1;var pos=SpawnValue(request,k,"position");var spread=SpawnValue(request,k,"spread");
            Observe(k+".serial",SceneValue.Number(serial));Observe(k+".count",SceneValue.Number(Sample(k+".count")+1));
            Observe(free+".room",SceneValue.Number(room));Observe(free+".generation",SceneValue.Number(serial));
            Observe(free+".state",SceneValue.Number(0));Observe(free+".age",SceneValue.Number(0));
            Observe(free+".speed",SpawnValue(request,k,"velocity"));Observe(free+".lifetime",SpawnValue(request,k,"lifetime"));
            Observe(free+".location",SceneValue.Vector(pos.X+spread.X*((serial*.754877666%1)-.5),pos.Y+spread.Y*((serial*.569840296%1)-.5)));
            Observe(free+".active",SceneValue.Boolean(true));Cue(free,"spawn",room);
        }
        private bool PoolAction(ActionData a,SceneEventSample cause)
        {
            if(a.Operation=="spawn"){
                if(!Components.ContainsKey(a.Target)||Components[a.Target].Descriptor.Kind!="spawnRequest")throw new InvalidDataException("Spawn needs a pool");
                if(cause!=null)for(int n=(int)Amount(a.Target,"count");n>0;n--)SpawnOne(a.Target);
                return true;
            }
            if(a.Operation!="destroy"&&a.Operation!="despawn"&&a.Operation!="setLocal")return false;
            string k=a.Target;bool near=k.EndsWith(".nearest",StringComparison.Ordinal);
            if(near)k=k.Substring(0,k.Length-8);
            if(!(near?pools.ContainsKey(k):pools.ContainsKey(k)||slotOwners.ContainsKey(k)))throw new InvalidDataException("Unknown pool or slot "+k);
            if(cause!=null){
                if(near)k=Signals.Read(k+".nearest").Value.Text;
                if(k=="")return true;
                foreach(string name in pools.ContainsKey(k)?pools[k]:new[]{k}){
                    if(a.Operation=="setLocal")Observe(name+".state",string.IsNullOrEmpty(a.Source)?SceneValue.Parse(SceneValueKind.Number,a.Value):SceneValue.Number(Graph.Read(a.Source).X));
                    else Retire(name,a.Operation=="destroy");
                }
            }
            return true;
        }
        private void StepPools(double dt)
        {
            foreach(var pool in pools){
                string k=pool.Key,nearest="";double best=double.MaxValue,r=Amount(k,"radius");var player=Signals.Read("player.center").Value;
                foreach(string name in pool.Value){
                    if(Sample(name+".active")==0)continue;
                    double age=Sample(name+".age")+dt,limit=Sample(name+".lifetime");
                    int room=(int)Sample(name+".room");
                    var pos=Signals.Read(name+".location").Value;var v=Signals.Read(name+".speed").Value;
                    double x=pos.X+dt*v.X,y=pos.Y+dt*v.Y;
                    if(limit>0&&age>=limit||Amount(k,"offscreen")!=0&&(room!=CurrentRoom&&!InView(room)||x<0||x>=480||y<0||y>=360)){Retire(name,false);continue;}
                    Observe(name+".age",SceneValue.Number(age));Observe(name+".location",SceneValue.Vector(x,y));
                    bool here=room==CurrentRoom&&Sample("player.present")!=0;
                    double dx=x-player.X,dy=y-player.Y,d=dx*dx+dy*dy;
                    if(here&&d<best){best=d;nearest=name;}
                    bool contact=here&&d<=r*r;
                    if(contact!=(Sample(name+".touching")!=0)){Observe(name+".touching",SceneValue.Boolean(contact));Cue(name,contact?"contact":"leave",room);}
                }
                Observe(k+".nearest",SceneValue.String(nearest));Observe(k+".distance",SceneValue.Number(nearest==""?-1:Math.Sqrt(best)));
            }
        }
    }
}
