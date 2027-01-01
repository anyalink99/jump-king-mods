using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using JumpKing;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal struct SceneryBox
    {
        internal ComponentPose Pose;
        internal double X,Y,Width,Height;
        internal SceneValue At(string anchor)
        {
            if(anchor=="origin")return SceneValue.Vector(Pose.X,Pose.Y);
            double u=anchor.EndsWith("Left",StringComparison.Ordinal)||anchor=="left"?0:anchor.EndsWith("Right",StringComparison.Ordinal)||anchor=="right"?1:.5;
            double v=anchor.StartsWith("top",StringComparison.Ordinal)?0:anchor.StartsWith("bottom",StringComparison.Ordinal)?1:.5;
            return Pose.Point(SceneValue.Vector(X+u*Width,Y+v*Height));
        }
    }

    internal sealed partial class NativeControllers
    {
        internal static void SceneryBoxes(SceneProgram scene,string id,List<SceneryBox> result)
        {
            result.Clear();
            if(scene.Components[id].Descriptor.Kind=="sprite"){
                if(!scene.PlaybackVisible(id)||scene.Properties.Read(id,"visible").X==0)return;
                var pose=scene.ObservationPoses.Resolve(scene.Properties.Read(id,"transform").Text);
                var origin=scene.Properties.Read(id,"origin");
                PreparedBitmap image=null;
                if(scene.Sensors.Images!=null)scene.Sensors.Images.TryGetValue(scene.Properties.Read(id,"asset").Text,out image);
                if(pose.Visible)result.Add(new SceneryBox{Pose=pose,X=-origin.X,Y=-origin.Y,Width=image==null?0:image.FrameWidth,Height=image==null?0:image.FrameHeight});
                return;
            }
            var c=Current;if(c==null||scene!=c.scene)return;
            Sprite s;
            if(c.wallSprites.TryGetValue(id,out s)){
                var pose=ComponentPose.Identity;pose.Screen=c.wallScreens[id];
                var point=c.wallPositions[id];pose.X=point.X;pose.Y=point.Y+360*(pose.Screen-1);
                result.Add(Box(s,pose));
                return;
            }
            for(var p=FirstCopy(scene,id);p!=null;p=p.Next){
                Color color;ComponentPose pose;Vector2 repeat;
                if(!PropVisual(scene,p,out s,out pose,out color,out repeat))continue;
                result.Add(Box(s,pose));
                if(repeat!=Vector2.Zero){
                    pose.X+=repeat.X;pose.Y+=repeat.Y;
                    result.Add(Box(s,pose));
                }
            }
        }
        private static SceneryBox Box(Sprite s,ComponentPose pose)
        {
            return new SceneryBox{Pose=pose,Width=s.source.Width,Height=s.source.Height,
                X=-s.source.Width*(pose.ScaleX<0?1-s.center.X:s.center.X),Y=-s.source.Height*(pose.ScaleY<0?1-s.center.Y:s.center.Y)};
        }
    }

    internal sealed partial class SceneProgram
    {
        private class Attachment
        {
            internal string Id,Source,Target,Player;
            internal bool Scenery;
            internal string[] Samples;
        }
        private readonly List<Attachment> attachments=new List<Attachment>();
        private readonly HashSet<string> attached=new HashSet<string>();
        private readonly List<SceneryBox> anchorBoxes=new List<SceneryBox>();
        internal static bool SceneryToken(string text)
        {
            return text.StartsWith("scroll:",StringComparison.Ordinal)||text.StartsWith("prop:",StringComparison.Ordinal)||
                text.StartsWith("wall:",StringComparison.Ordinal)||text.StartsWith("sprite:",StringComparison.Ordinal);
        }
        private void PrepareAttachments()
        {
            int budget=8192;
            foreach(var c in Components.Values){
                if(c.Descriptor.Kind!="transform"||Word(c.Id,"attachment")=="")continue;
                var order=new List<string>();string current=c.Id;
                while(current!=""){
                    if(order.Contains(current)||order.Count>=64)throw new InvalidDataException(c.Id+": cyclic or excessively deep attachment");
                    order.Add(current);
                    string target=Word(current,"attachment");
                    if(target.StartsWith("sprite:",StringComparison.Ordinal)){
                        ExpandSelection(current,target,false);current=Word(target.Substring(7),"transform");
                    }else current=Word(current,"parent");
                }
                order.Reverse();
                foreach(string id in order){
                    string target=Word(id,"attachment");if(target==""||!attached.Add(id))continue;
                    if(Word(id,"parent")!="")throw new InvalidDataException(id+": use either attachment or parent");
                    var a=new Attachment{Id=id,Target=target,Scenery=SceneryToken(target)};
                    if(a.Scenery){ExpandSelection(id,target,false);a.Source=target.Substring(target.IndexOf(':')+1);}
                    else if(target.StartsWith("actor:player.",StringComparison.Ordinal)){a.Player=target.Substring(6);a.Source=a.Player;}
                    else if(TargetToken(target))a.Source=target+".position";
                    else if(target.StartsWith("npc:",StringComparison.Ordinal))a.Source=target.Substring(4)+".position";
                    else throw new InvalidDataException(id+": unknown attachment "+target);
                    if(!a.Scenery&&Signals.Read(a.Source).Value.Kind!=SceneValueKind.Vector2)throw new InvalidDataException(id+": expected a position");
                    Register(id+".followPosition",SceneValue.Vector(0,0));Register(id+".followScale",SceneValue.Vector(1,1));
                    Register(id+".followAngle",SceneValue.Number(0));Register(id+".followRoom",SceneValue.Integer(-1));
                    if(Amount(id,"followDelay")>0){
                        int n=2+(int)Math.Ceiling(Amount(id,"followDelay")*60);
                        if((budget-=n)<0)throw new InvalidDataException("Too many delayed attachments");
                        a.Samples=new string[n];
                        Register(id+".cursor",SceneValue.Integer(0));Register(id+".stamp",SceneValue.Number(0));
                        for(int i=0;i<n;i++){string key=id+".trail"+i;a.Samples[i]=key;Register(key,SceneValue.Vector(0,0));Register(key+".at",SceneValue.Number(0));}
                    }
                    attachments.Add(a);
                }
            }
        }
        private SceneValue Delayed(Attachment a,SceneValue point,bool reset)
        {
            if(a.Samples==null)return point;
            string id=a.Id;int n=a.Samples.Length,index=(int)Sample(id+".cursor");
            if(reset){
                foreach(string k in a.Samples){Observe(k,point);Observe(k+".at",SceneValue.Number(gameplayTime));}
            }
            if(reset||gameplayTime-Sample(id+".stamp")>=1.0/60-1e-8){
                index=(index+1)%n;Observe(id+".cursor",SceneValue.Integer(index));Observe(id+".stamp",SceneValue.Number(gameplayTime));
                string key=a.Samples[index];Observe(key,point);Observe(key+".at",SceneValue.Number(gameplayTime));
            }
            double desired=gameplayTime-Amount(id,"followDelay"),time=gameplayTime;
            for(int i=0;i<n;i++){
                string k=a.Samples[(index+n-i)%n];double t=Sample(k+".at");var p=Signals.Read(k).Value;
                if(t<=desired)return Lerp(p,point,time<=t?0:(desired-t)/(time-t));
                point=p;time=t;
            }
            return point;
        }
        private static SceneValue Lerp(SceneValue p,SceneValue q,double t){return SceneValue.Vector(p.X+(q.X-p.X)*t,p.Y+(q.Y-p.Y)*t);}
        private void AdvanceAttachments(double dt)
        {
            foreach(var a in attachments){
                string id=a.Id;int room=(int)Amount(id,"screen");
                var parent=ComponentPose.Identity;SceneValue point;
                if(a.Scenery){
                    ObservationPoses.Refresh();NativeControllers.SceneryBoxes(this,a.Source,anchorBoxes);
                    if(anchorBoxes.Count==0){Observe(id+".followRoom",SceneValue.Integer(-1));continue;}
                    var box=anchorBoxes[0];
                    if(a.Target.StartsWith("scroll:",StringComparison.Ordinal)&&anchorBoxes.Count>1){
                        var center=box.At("center");
                        if((box.Pose.X!=anchorBoxes[1].Pose.X?center.X:center.Y)<0)box=anchorBoxes[1];
                    }
                    parent=box.Pose;point=box.At(Word(id,"anchor"));
                    if(room==0)room=parent.Screen;
                    if(parent.Screen!=0&&room!=parent.Screen)parent.Visible=false;
                }else{
                    point=Signals.Read(a.Source).Value;
                    if(a.Player!=null){
                        parent.Visible=Sample("player.present")!=0;
                        if(Sample("player.facingLeft")!=0)parent.ScaleX=-1;
                        if(room==0)room=(int)Sample("player.screen");
                        else parent.Visible&=room==Sample("player.screen");
                    }else if(TargetToken(a.Target))parent.Visible=Sample(a.Target+".present")!=0;
                }
                if(!parent.Visible){Observe(id+".followRoom",SceneValue.Integer(-1));continue;}
                bool reset=Sample(id+".followRoom")!=room;
                point=Delayed(a,point,reset);
                var prev=Signals.Read(id+".followPosition").Value;double smooth=Amount(id,"followSmoothing");
                if(!reset&&smooth>0)point=Lerp(prev,point,1-Math.Exp(-dt/smooth));
                double angle=Amount(id,"inheritRotation")!=0?parent.Rotation:0;
                if(Amount(id,"orientToMotion")!=0&&!reset)angle=point.Equals(prev)?Sample(id+".followAngle"):Math.Atan2(point.Y-prev.Y,point.X-prev.X)*180/Math.PI;
                bool scale=Amount(id,"inheritScale")!=0;
                double sign=Amount(id,"inheritFacing")!=0&&parent.ScaleX<0?-1:1;
                Observe(id+".followScale",SceneValue.Vector(sign*(scale?Math.Abs(parent.ScaleX):1),scale?parent.ScaleY:1));
                Observe(id+".followPosition",point);Observe(id+".followAngle",SceneValue.Number(angle));Observe(id+".followRoom",SceneValue.Integer(room));
            }
            if(attachments.Count>0)ObservationPoses.Refresh();
        }
        internal void ApplyAttachment(string id,ref ComponentPose pose)
        {
            if(!attached.Contains(id))return;
            int room=(int)Sample(id+".followRoom");
            if(room<0){pose.Visible=false;return;}
            var anchor=Signals.Read(id+".followPosition").Value;var scale=Signals.Read(id+".followScale").Value;
            var basis=new ComponentPose{X=anchor.X,Y=anchor.Y,ScaleX=scale.X,ScaleY=scale.Y,Rotation=Sample(id+".followAngle")};
            var p=basis.Point(SceneValue.Vector(pose.X,pose.Y));pose.X=p.X;pose.Y=p.Y;pose.Screen=room;
            pose.ScaleX*=scale.X;pose.ScaleY*=scale.Y;pose.Rotation+=basis.Rotation;
        }
    }
}
