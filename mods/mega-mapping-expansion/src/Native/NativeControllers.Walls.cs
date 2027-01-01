using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using JumpKing;
using JumpKing.Level;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal struct RevealBeam
    {
        internal double X,Y,Radius,Near,DX,DY,Limit,Softness,Intensity;
        internal double Coverage(double x,double y)
        {
            double u=x-X,v=y-Y,r2=u*u+v*v;
            if(r2>=Radius*Radius||r2<Near*Near)return 0;
            double r=Math.Sqrt(r2);
            if(Limit>-1&&u*DX+v*DY<Limit*r)return 0;
            return Math.Min(1,Intensity*(Softness<=0?1:Math.Min(1,(Radius-r)/(Radius*Softness))));
        }
    }

    internal sealed partial class NativeControllers
    {
        private sealed class WallPixels
        {
            internal string Source;
            internal Texture2D Texture;
            internal Vector2 Origin;
            internal Color[] Closed,Open,Output;
            internal float[] Amount,Hold;
            internal bool Ready,Resting;
            internal double Opacity;
        }
        internal JumpKing.Player.PlayerEntity Viewer;
        private readonly Dictionary<string,int> wallScreens=new Dictionary<string,int>();
        private readonly Dictionary<string,WallPixels> wallPixels=new Dictionary<string,WallPixels>();
        private readonly Dictionary<string,bool> solidity=new Dictionary<string,bool>();
        internal static string WallSource(SceneProgram scene,string id)
        {
            string key=scene.Properties.Read(id,"revealBy").Text;
            if(scene.Properties.Read(id,"viewer").Text=="local"&&key!="player"&&key!="flashlight")
                throw new InvalidDataException(id+": local walls need revealBy player or flashlight");
            if(key==""||key=="player")return key;
            if(key=="flashlight"){
                int screen=(int)scene.Properties.Read(id,"screen").X;
                var beams=scene.Components.Values.Where(c=>c.Descriptor.Kind=="light"&&c.Id.EndsWith(".beam1",StringComparison.Ordinal)
                    &&(screen==0||scene.Properties.Read(scene.Properties.Read(c.Id,"transform").Text,"screen").X==screen)).ToArray();
                if(beams.Length!=1)throw new InvalidDataException(id+": expected one Flashlight on this screen, or use light:id");
                return beams[0].Id;
            }
            if(key.StartsWith("light:",StringComparison.Ordinal))key=key.Substring(6);
            CompiledComponent light;
            if(!scene.Components.TryGetValue(key,out light)||light.Descriptor.Kind!="light")throw new InvalidDataException(id+": unknown reveal light "+key);
            return key;
        }
        private bool NativeWall(string id){return Text(id,"mode")=="native"&&!scene.WallOverride(id)&&!wallPixels.ContainsKey(id);}
        private Color[] WallImage(string asset,int width,int height)
        {
            if(asset=="")return null;
            var bitmap=scene.Sensors.Images[asset];
            if(bitmap.Texture.Width!=width||bitmap.Texture.Height!=height)throw new InvalidDataException(asset+": expected a wall texture of "+width+" x "+height);
            return bitmap.Pixels;
        }
        private void PrepareWalls()
        {
            int budget=1048576;
            foreach(string id in walls){
                string source=WallSource(scene,id);
                if(source==""&&Text(id,"openTexture")==""&&Text(id,"closedTexture")=="")continue;
                if(wallPixels.ContainsKey(id))continue;
                var sprite=wallSprites[id];int w=sprite.source.Width,h=sprite.source.Height;
                if((budget-=w*h)<0)throw new InvalidDataException("Wall masks exceed one megapixel");
                var closed=WallImage(Text(id,"closedTexture"),w,h);
                if(closed==null){closed=new Color[w*h];sprite.texture.GetData(0,sprite.source,closed,0,closed.Length);}
                wallPixels.Add(id,new WallPixels{Source=source,Origin=new Vector2(w*sprite.center.X,h*sprite.center.Y),
                    Texture=resources.Own(new Texture2D(sprite.texture.GraphicsDevice,w,h)),Closed=closed,Open=WallImage(Text(id,"openTexture"),w,h),
                    Output=new Color[w*h],Amount=new float[w*h],Hold=new float[w*h]});
            }
            ResetWalls();
        }
        private void ResetWalls()
        {
            solidity.Clear();
            foreach(var p in wallPixels.Values){
                Array.Clear(p.Amount,0,p.Amount.Length);Array.Clear(p.Hold,0,p.Hold.Length);p.Ready=p.Resting=false;
            }
        }
        private void UpdateCollision(string id)
        {
            string key=Text(id,"collisionMaterial");
            if(key==""||NativeMaterials.Current==null)return;
            bool solid=Flag(id,"solid"),last;
            if(solidity.TryGetValue(id,out last)&&last==solid)return;
            if(!NativeMaterials.Current.TryWallCollision(key,solid))return;
            solidity[id]=solid;
        }
        private RevealBeam Beam(string id,string source)
        {
            var beam=new RevealBeam();if(source=="")return beam;
            bool local=Text(id,"viewer")=="local";
            int room=wallScreens[id];
            if(source=="player"){
                if(!local&&(scene.Signals.Read("player.present").Value.X==0||scene.Signals.Read("player.screen").Value.X!=room))return beam;
                var point=scene.Signals.Read("player.center").Value;
                beam.X=point.X;beam.Y=point.Y;beam.Intensity=1;beam.Radius=Number(id,"radius");beam.Softness=.25;beam.Limit=-1;
            }else{
                if(Text(id,"revealBy")=="flashlight"&&!local&&scene.Signals.Read("player.present").Value.X==0)return beam;
                var pose=scene.ObservationPoses.Resolve(Text(source,"transform"));
                if(!Flag(source,"enabled")||!pose.Visible||pose.Screen!=0&&pose.Screen!=room)return beam;
                double scale=Math.Max(Math.Abs(pose.ScaleX),Math.Abs(pose.ScaleY));
                beam.X=pose.X;beam.Y=pose.Y;beam.Radius=Number(source,"radius")*scale;beam.Near=Number(source,"nearClip")*scale;
                double axis=(pose.Rotation+(pose.ScaleX<0?180:0)+scene.PresentationTime*Number(source,"spin"))*Math.PI/180;
                beam.DX=Math.Cos(axis);beam.DY=Math.Sin(axis);beam.Limit=Math.Cos(Number(source,"cone")*Math.PI/360);
                beam.Softness=Number(source,"softness");beam.Intensity=Number(source,"intensity");
            }
            if(local){
                if(Viewer==null||!Viewer.IsAlive||Camera.CurrentScreenIndex1!=room)return new RevealBeam();
                var center=Viewer.m_body.GetHitbox().Center;
                beam.X=center.X;beam.Y=center.Y+360*(room-1);
                if(source!="player"){
                    beam.DX=NativeSceneAdapter.FacingLeft(Viewer)?-1:1;beam.DY=0;beam.X+=9*beam.DX;beam.Y+=2;
                }
            }
            return beam;
        }
        internal static double FadeWall(double previous,double goal,double dt,double duration)
        {
            return previous+Math.Sign(goal-previous)*Math.Min(Math.Abs(goal-previous),duration==0?1:dt/duration);
        }
        private void TickLocalWalls(double dt)
        {
            foreach(var pair in wallPixels){
                string id=pair.Key;
                if(!Flag(id,"frozen"))
                    UpdateWall(id,dt,false,Flag(id,"revealed"),true);
            }
        }
        private void UpdateWall(string id,double dt,bool opened,bool reveal,bool visualOnly)
        {
            bool forced=scene.WallOverride(id);
            if(forced)reveal=Flag(id,"revealed");
            double delay=Number(id,"restoreDelay"),fadeIn=Number(id,"fadeIn"),fadeOut=Number(id,"fadeOut");
            double hidden=Number(id,"hiddenOpacity"),opaque=Number(id,"opacity");
            double alpha=scene.Signals.Read(id+".alpha").Value.X;
            WallPixels p;
            if(wallPixels.TryGetValue(id,out p)){
                int w=p.Texture.Width;var top=wallPositions[id]-p.Origin;top.Y+=360*(wallScreens[id]-1);
                var beam=Beam(id,p.Source);
                if(!reveal&&beam.Radius==0&&p.Resting&&p.Opacity==opaque&&!opened)return;
                bool hit=false,changed=!p.Ready;double total=0;
                for(int i=0;i<p.Output.Length;i++){
                    double target=reveal?1:forced?0:beam.Coverage(top.X+i%w+.5,top.Y+i/w+.5);
                    if(target>0)p.Hold[i]=(float)delay;
                    else if(!forced&&p.Hold[i]>0){p.Hold[i]=(float)Math.Max(0,p.Hold[i]-dt);if(p.Hold[i]>1e-6)target=p.Amount[i];}
                    else if(forced)p.Hold[i]=0;
                    hit|=target>0;
                    float t=(float)FadeWall(p.Amount[i],target,dt,target>p.Amount[i]?fadeOut:fadeIn);
                    p.Amount[i]=t;total+=t;
                    var color=p.Open==null?p.Closed[i]*(float)(opaque+(hidden-opaque)*t):Color.Lerp(p.Closed[i]*(float)opaque,p.Open[i],t);
                    if(p.Output[i]!=color){changed=true;p.Output[i]=color;}
                }
                if(changed)p.Texture.SetData(p.Output);
                p.Ready=true;p.Opacity=opaque;p.Resting=total==0&&!hit;reveal=hit;alpha=opaque+(hidden-opaque)*total/p.Output.Length;
            }else{
                double hold=reveal?delay:forced?0:Math.Max(0,scene.Signals.Read(id+".hold").Value.X-dt);
                Publish(id,"hold",SceneValue.Number(hold));reveal|=hold>0;
                alpha=FadeWall(alpha,reveal?hidden:opaque,dt,reveal?fadeOut:fadeIn);
            }
            if(visualOnly)return;
            Publish(id,"alpha",SceneValue.Number(alpha));Publish(id,"opened",SceneValue.Boolean(reveal));
            if(opened!=reveal)Event(id,reveal?"opened":"closed",wallScreens[id]);
        }
    }
}
