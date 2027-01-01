using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class SceneProgram
    {
        private readonly HashSet<string> clocks=new HashSet<string>(StringComparer.Ordinal);
        private void PrepareClocks()
        {
            foreach(var c in Components.Values)if(c.Descriptor.Kind=="clock"){
                clocks.Add(c.Id);
                Register(c.Id+".time",SceneValue.Number(0));Register(c.Id+".running",SceneValue.Boolean(true));
            }
        }
        private void StepClocks(double gameplay,double presentation)
        {
            foreach(string id in clocks){
                string source=Word(id,"source");
                double dt=source=="presentation"?presentation:gameplay;if(dt<=0)continue;
                int screen=(int)Amount(id,"screen"),room=(int)Sample(source=="visible"?"camera.screen":"screen.current");
                if(screen>0&&(source=="visible"?!InView(screen):screen!=room)){
                    string exit=Word(id,"onExit");
                    if(exit=="reset")Observe(id+".time",SceneValue.Number(0));
                    if(exit!="continue")continue;
                }
                if(Amount(id,"paused")!=0||Sample(id+".running")==0)continue;
                double time=Sample(id+".time")+dt*Amount(id,"rate"),period=Amount(id,"period");
                if(period>0&&time>=period){time%=period;Cue(id,"looped",source=="visible"&&screen>0?screen:room);}
                Observe(id+".time",SceneValue.Number(time));
            }
        }
        private Dictionary<int,int> visits=new Dictionary<int,int>();
        private static void DeclareRooms(SignalHub hub)
        {
            foreach(string name in new[]{"screen.current","screen.previous","screen.visitCount","screen.jumps","camera.screen"})
                hub.Declare(new SignalDescriptor(name,SceneValueKind.Integer,observation:true),SceneValue.Integer(0));
            hub.Declare(new SignalDescriptor("player.fallDistance",SceneValueKind.Number,"px",true),SceneValue.Number(0));
            hub.Declare(new SignalDescriptor("player.lastCenterY",SceneValueKind.Number,"px",true),SceneValue.Number(0));
            foreach(string name in new[]{"screen.elapsed","player.airTime","player.stepTime","player.fallTime","player.groundTime","player.idleTime"})
                hub.Declare(new SignalDescriptor(name,SceneValueKind.Number,"seconds",true),SceneValue.Number(0));
            foreach(string name in new[]{"screen.entryPosition","screen.entryVelocity","player.head","player.hand","player.crown","player.face","player.back","player.leftFoot","player.rightFoot","camera.center"})
                hub.Declare(new SignalDescriptor(name,SceneValueKind.Vector2,name=="screen.entryVelocity"?"px/s":"px",true),SceneValue.Vector(0,0));
            hub.Declare(new SignalDescriptor("screen.entryDirection",SceneValueKind.Text,observation:true),SceneValue.String("initial"));
            hub.Declare(new SignalDescriptor("screen.visited",SceneValueKind.Boolean,observation:true),SceneValue.Boolean(false));
            hub.Declare(new SignalDescriptor("weather.name",SceneValueKind.Text,observation:true),SceneValue.String(""));
            hub.Declare(new SignalDescriptor("weather.fps",SceneValueKind.Integer,observation:true),SceneValue.Integer(0));
            foreach(string flag in new[]{"weather.present","weather.foreground","weather.visible"})
                hub.Declare(new SignalDescriptor(flag,SceneValueKind.Boolean,observation:true),SceneValue.Boolean(false));
            hub.Declare(new SignalDescriptor("wind.raw",SceneValueKind.Number,observation:true),SceneValue.Number(0));
            hub.Declare(new SignalDescriptor("wind.velocity",SceneValueKind.Number,observation:true),SceneValue.Number(0));
        }

        private double Sample(string id){return Signals.Read(id).Value.X;}
        private void Observe(string id,SceneValue value){Signals.Publish(id,value,ObservationQuality.Sampled);}
        private void RoomEvent(string name,int screen){if(Signals.ObservesEvent("screen."+name))Signals.Emit("screen."+name,"screen","player",screen,gameplayTime);}
        private readonly HashSet<int> visibleTiles=new HashSet<int>(),drawnTiles=new HashSet<int>();
        private bool composedView;
        internal void DrawnTile(int screen){drawnTiles.Add(screen);composedView=true;}
        internal void SingleView(){drawnTiles.Clear();composedView=false;}
        internal bool InView(int screen){return screen==0||visibleTiles.Contains(screen);}
        internal void ObserveView(int screen,SceneValue center)
        {
            Observe("camera.center",center);
            Observe("camera.screen",SceneValue.Integer(screen));
            // catch-up ticks can run between two actual draws
            if(drawnTiles.Count==0&&composedView&&visibleTiles.Contains(screen))return;
            if(drawnTiles.Count==0)drawnTiles.Add(screen);
            foreach(int tile in visibleTiles)if(!drawnTiles.Contains(tile))RoomEvent("hidden",tile);
            foreach(int tile in drawnTiles)if(!visibleTiles.Contains(tile))RoomEvent("visible",tile);
            visibleTiles.Clear();visibleTiles.UnionWith(drawnTiles);drawnTiles.Clear();
        }
        private void Anchor(string name,double x,double y){Signals.Publish(name,SceneValue.Vector(x,y),ObservationQuality.Estimated);}
        private void TickRooms(double delta)
        {
            int next=(int)Sample("player.screen"),old=(int)Sample("screen.current");
            if(next<1||next>4096||delta<=0||Sample("player.present")==0)return;
            var center=Signals.Read("player.center").Value;
            bool left=Sample("player.facingLeft")!=0;

            var velocity=Signals.Read("player.velocity").Value;
            bool grounded=Sample("player.grounded")!=0;
            bool walking=grounded&&Sample("player.walking")!=0;
            double phase=Sample("player.stepTime");
            double facing=left?-1:1,duck=Sample("charge.active")!=0?5:0;
            double swing=walking?Math.Sin(phase*Math.PI*8):0;
            var feet=Signals.Read("player.feet").Value;
            Anchor("player.head",center.X,center.Y-11+duck);
            Anchor("player.crown",center.X,center.Y-15+duck);
            Anchor("player.face",center.X+7*facing,center.Y-6+duck);
            Anchor("player.back",center.X-8*facing,center.Y+duck);
            Anchor("player.hand",center.X+(9+swing*2)*facing,center.Y+2+duck+(grounded?0:velocity.Y<0?-5:-2));
            Anchor("player.leftFoot",feet.X-5,feet.Y-Math.Max(0,swing*3));
            Anchor("player.rightFoot",feet.X+5,feet.Y+Math.Min(0,swing*3));
            if(walking&&!Blocks("footsteps")&&!Blocks("sounds")&&phase<=1e-8&&Signals.ObservesEvent("player.step"))
                Signals.Emit("player.step","player","player",next,gameplayTime);
            Observe("player.stepTime",SceneValue.Number(walking?Math.Max(0,(phase<=1e-8?.25:phase)-delta):0));
            double dy=center.Y-Sample("player.lastCenterY");
            if(old!=next)dy=dy< -180?dy+360:dy>180?dy-360:0;
            Observe("player.fallDistance",SceneValue.Number(old!=0&&velocity.Y>0?Sample("player.fallDistance")+Math.Max(0,dy):0));
            Observe("player.lastCenterY",SceneValue.Number(center.Y));
            Accumulate("player.fallTime",!grounded&&velocity.Y>0,delta);
            Accumulate("player.groundTime",grounded,delta);Accumulate("player.airTime",!grounded,delta);
            Accumulate("player.idleTime",grounded&&Math.Abs(velocity.X)<.001,delta);
            if(old==next){Accumulate("screen.elapsed",true,delta);return;}
            int count;visits.TryGetValue(next,out count);
            visits[next]=count==int.MaxValue?count:count+1;
            // screen numbering doesn't describe side links or teleports
            string side=old==0?"initial":center.X<=18?"Left":center.X>=462?"Right":center.Y<=26?"Above":center.Y>=334?"Below":"interior";
            Observe("screen.previous",SceneValue.Integer(old));Observe("screen.current",SceneValue.Integer(next));
            Observe("screen.elapsed",SceneValue.Number(0));Observe("screen.jumps",SceneValue.Integer(0));
            Observe("screen.visited",SceneValue.Boolean(count>0));Observe("screen.visitCount",SceneValue.Integer(visits[next]));
            Observe("screen.entryPosition",center);Observe("screen.entryVelocity",velocity);Observe("screen.entryDirection",SceneValue.String(side));
            if(old>0)RoomEvent("exit",old);
            RoomEvent("enter",next);RoomEvent(count==0?"firstEnter":"return",next);
            if(old!=0&&side!="interior")RoomEvent("enterFrom"+side,next);
        }
        private void Accumulate(string id,bool active,double dt){Observe(id,SceneValue.Number(active?Sample(id)+dt:0));}
        private void WriteVisits(BinaryWriter writer)
        {
            writer.Write((ushort)visits.Count);
            foreach(var pair in visits.OrderBy(p=>p.Key)){writer.Write((ushort)pair.Key);writer.Write(pair.Value);}
        }
        private static Dictionary<int,int> ReadVisits(BinaryReader reader)
        {
            var result=new Dictionary<int,int>();int count=reader.ReadUInt16();
            if(count>4096)throw new InvalidDataException("Too many visited rooms");
            for(int i=0;i<count;i++){
                int screen=reader.ReadUInt16(),value=reader.ReadInt32();
                if(screen<1||screen>4096||value<1||result.ContainsKey(screen))throw new InvalidDataException("Invalid visit history");
                result.Add(screen,value);
            }
            return result;
        }
    }
}
