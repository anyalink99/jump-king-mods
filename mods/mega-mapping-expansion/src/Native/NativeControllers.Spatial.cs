using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class NativeControllers
    {
        private sealed class Barrier
        {
            internal string Transform;
            internal NativeTarget Target;
            internal SceneProgram Scene;
            internal string ObjectId;
            internal List<SceneryBox> Boxes;
            internal SceneValue[] Local,World;
            internal bool Blocks(TransformSystem poses,int screen,SceneValue listener,ComponentPose source)
            {
                if(Target!=null)return Target.Blocks(screen,listener,source);
                if(Boxes!=null){
                    if(Scene.Components[ObjectId].Descriptor.Kind=="hiddenWall"&&Scene.Signals.Read(ObjectId+".alpha").Value.X<=0)return false;
                    NativeControllers.SceneryBoxes(Scene,ObjectId,Boxes);
                    foreach(var box in Boxes){
                        if(box.Pose.Screen!=0&&box.Pose.Screen!=screen)continue;
                        World[0]=box.At("topLeft");World[1]=box.At("topRight");
                        World[2]=box.At("bottomRight");World[3]=box.At("bottomLeft");
                        if(Intersects(listener,source))return true;
                    }
                    return false;
                }
                var pose=poses.Resolve(Transform);
                if(!pose.Visible||pose.Screen!=0&&pose.Screen!=screen)return false;
                for(int i=0;i<Local.Length;i++)World[i]=pose.Point(Local[i]);
                return Intersects(listener,source);
            }
            private bool Intersects(SceneValue listener,ComponentPose source)
            {
                if(GeometryMath.Contains(World,listener.X,listener.Y))return true;
                double dx=source.X-listener.X,dy=source.Y-listener.Y;
                for(int i=0;i<World.Length;i++){
                    var a=World[i];var b=World[(i+1)%World.Length];
                    double ex=b.X-a.X,ey=b.Y-a.Y,den=dx*ey-dy*ex;
                    if(Math.Abs(den)<1e-10)continue;
                    double u=((a.X-listener.X)*ey-(a.Y-listener.Y)*ex)/den;
                    double v=((a.X-listener.X)*dy-(a.Y-listener.Y)*dx)/den;
                    if(u>=0&&u<=1&&v>=0&&v<=1)return true;
                }
                return false;
            }
        }
        private Barrier[] PrepareBarriers(string id)
        {
            var barriers=new Dictionary<string,Barrier>();
            string selection=scene.Selection(id,"occluders");
            foreach(string token in selection.Split(new[]{';'},StringSplitOptions.RemoveEmptyEntries)){
                if(SceneProgram.SceneryToken(token)){
                    barriers[token]=new Barrier{Scene=scene,ObjectId=token.Substring(token.IndexOf(':')+1),Boxes=new List<SceneryBox>(),World=new SceneValue[4]};continue;
                }
                if(SceneProgram.TargetToken(token)){
                    var target=TargetFor(token);target.Audio=true;
                    barriers[token]=new Barrier{Target=target};continue;
                }
                bool found=false;
                foreach(var c in scene.Components.Values){
                    if(c.Descriptor.Kind!="receiver"||Text(c.Id,"mode")!="occlusion"||
                        !(token==c.Id||token.StartsWith("tag:",StringComparison.Ordinal)&&c.Tags.Contains(token.Substring(4))))continue;
                    var outline=GeometryMath.Points(Text(c.Id,"outline"));
                    barriers[c.Id]=new Barrier{Transform=Text(c.Id,"transform"),Local=outline,World=new SceneValue[outline.Length]};found=true;
                }
                if(!found)throw new InvalidDataException(id+": no occlusion receiver matches "+token);
            }
            return barriers.Values.ToArray();
        }
        internal static double GainCurve(double[] keys,double x)
        {
            double gain=keys[1];
            for(int i=2;i<keys.Length&&x>keys[i-2];i+=2)
                gain=keys[i-1]+(keys[i+1]-keys[i-1])*Math.Min(1,(x-keys[i-2])/(keys[i]-keys[i-2]));
            return Math.Max(0,Math.Min(1,gain));
        }
        private void MixVoice(string id,Voice voice,double dt,double envelope,bool start)
        {
            double gain=1,pan=Number(id,"pan");string mode=Text(id,"spatial");
            if(mode!="global"){
                bool camera=Text(id,"listener")=="camera";
                var source=scene.ObservationPoses.Resolve(Text(id,"transform"));
                var listener=scene.Signals.Read(camera?"camera.center":"player.center").Value;
                int screen=(int)scene.Signals.Read(camera?"camera.screen":"player.screen").Value.X;
                int gap=source.Screen==0?0:source.Screen-screen;
                if(!source.Visible||screen==0||(!camera&&scene.Signals.Read("player.present").Value.X==0)||gap!=0&&!Flag(id,"crossScreen"))gain=0;
                else{
                    double dx=source.X-listener.X,dy=source.Y-listener.Y-360.0*gap;
                    if(mode!="pan"&&voice.Falloff!=null){
                        double inner=Number(id,"innerRadius"),end=Number(id,"radius"),floor=Number(id,"minVolume");
                        double f=(Math.Sqrt(dx*dx+dy*dy)-inner)/Math.Max(.000001,end-inner);
                        gain=floor+(1-floor)*GainCurve(voice.Falloff,f);
                    }else if(mode!="pan")gain=ScenicMath.Attenuation(Math.Sqrt(dx*dx+dy*dy),Number(id,"innerRadius"),Number(id,"radius"),Number(id,"minVolume"),Text(id,"attenuation"));
                    if(mode!="distance")pan+=ScenicMath.Balance(dx,Number(id,"panRange"),Number(id,"panStrength"))*(mode=="ambient"?.35:1);
                    if(gain>0&&gap==0)foreach(var barrier in voice.Barriers)if(barrier.Blocks(scene.ObservationPoses,screen,listener,source)){gain*=Number(id,"occludedVolume");break;}
                }
            }
            string bus=Text(id,"mixer");
            bool mixed=bus!=""&&InMixer(bus);
            if(mixed){gain*=MixerGain(bus);pan+=Number(bus,"pan");}
            double smoothing=Number(id,"smoothing");
            double mix=start||!voice.Mixed||smoothing==0?1:1-Math.Exp(-dt/smoothing);
            voice.Mix+=(gain-voice.Mix)*mix;voice.Pan+=(Math.Max(-1,Math.Min(1,pan))-voice.Pan)*mix;
            voice.Mixed=true;
            string duck=Text(id,"duckBy");
            if(duck!=""){
                bool activeVoice=scene.Signals.Read(duck+".audible").Value.X!=0;
                double goal=activeVoice?Number(id,"duckVolume"):1;
                double seconds=Number(id,activeVoice?"duckAttack":"duckRelease");
                voice.Duck+=(goal-voice.Duck)*(seconds==0?1:1-Math.Exp(-dt/seconds));
            }
            var sound=voice.Sound;
            sound.Volume=(float)ScenicMath.Unit(envelope*voice.Variation*voice.Duck*voice.Mix*Number(id,"volume"));
            if(mixed&&!Flag(bus,"bypass"))sound.SetFilter(Text(bus,"filter"),(float)Number(bus,"cutoff"),(float)Number(bus,"resonance"));
            else sound.SetFilter("off");
            if(sound.Pan!=(float)voice.Pan)sound.Pan=(float)voice.Pan;
            float pitch=(float)Math.Max(-1,Math.Min(1,Math.Log(Math.Max(.5,scene.Rate("audioSpeed")),2)+Number(id,"pitch")+voice.Detune+(mixed?Number(bus,"pitch"):0)));
            if(sound.Pitch!=pitch)sound.Pitch=pitch;
            Publish(id,"gain",SceneValue.Number(sound.Volume));Publish(id,"balance",SceneValue.Number(voice.Pan));
        }
    }
}
