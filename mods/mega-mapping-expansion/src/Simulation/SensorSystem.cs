using System;
using System.Collections.Generic;
using System.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal struct SceneBox
    {
        internal double X,Y,Width,Height;
        internal bool Overlaps(SceneBox other){return X<other.X+other.Width&&X+Width>other.X&&Y<other.Y+other.Height&&Y+Height>other.Y;}
    }
    internal sealed class ActorObservation
    {
        internal string Id;
        internal int Screen;
        internal SceneBox Bounds;
        internal SceneValue Velocity;
    }
    internal sealed class SurfaceObservation
    {
        internal string Id,Type,Material,Platform;
        internal string[] Tags=new string[0];
        internal int Screen;
        internal SceneValue Position,Normal,Velocity;
        internal ObservationQuality PositionQuality,NormalQuality,VelocityQuality;
        internal bool Impact;
    }
    internal sealed class SensorMembership
    {
        internal double Dwell;
        internal bool Inside;
        internal SurfaceObservation Contact;
        internal string Actor;
    }
    internal sealed partial class SensorSystem
    {
        private readonly SceneProgram scene;
        private readonly TransformSystem transforms;
        private sealed class SensorEntry
        {
            internal CompiledComponent Component;
            internal string Id, Phase, Actor, Shape, Transform, LastActor, ActorKey;
            internal int Screen;
            internal Dictionary<string,SensorMembership> Membership;
        }
        internal Dictionary<string,PreparedBitmap> Images;
        private readonly SensorEntry[] sensors;
        private bool screensDirty = true;
        private readonly Dictionary<string,Dictionary<string,SensorMembership>> memberships=new Dictionary<string,Dictionary<string,SensorMembership>>(StringComparer.Ordinal);
        private readonly Dictionary<string,SceneValue[]> polygons=new Dictionary<string,SceneValue[]>(StringComparer.Ordinal);
        private readonly HashSet<string> initialized=new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> faulted=new HashSet<string>(StringComparer.Ordinal);
        internal SensorSystem(SceneProgram program,TransformSystem poses)
        {
            scene=program;transforms=poses;
            sensors=program.Components.Values.Where(c=>c.Descriptor.Kind=="sensor").Select(c=>new SensorEntry{
                Component=c,Id=c.Id,Phase=Text(c.Id,"phase"),Actor=Text(c.Id,"actor"),Shape=Text(c.Id,"shape"),Transform=Text(c.Id,"transform"),
                Membership=new Dictionary<string,SensorMembership>(StringComparer.Ordinal)}).ToArray();
            if(sensors.Length>SceneLimits.Sensors)throw new System.IO.InvalidDataException("Scene supports at most "+SceneLimits.Sensors+" sensors");
            foreach(var sensor in sensors)
            {
                memberships.Add(sensor.Id,sensor.Membership);
                if(sensor.Shape=="line"){
                    if(sensor.Actor!="player")throw new System.IO.InvalidDataException(sensor.Id+": line crossings require the player");
                    scene.Signals.Declare(new SignalDescriptor(sensor.Id+".previousPoint",SceneValueKind.Vector2,"px",true),SceneValue.Vector(0,0));
                    scene.Signals.Declare(new SignalDescriptor(sensor.Id+".previousScreen",SceneValueKind.Integer,"screen",true),SceneValue.Integer(0));
                }
                if(sensor.Shape=="mask"&&Text(sensor.Id,"mask")=="")throw new System.IO.InvalidDataException(sensor.Id+": mask sensor requires a mask asset");
                if(sensor.Shape=="light"){
                    string target=Text(sensor.Id,"light");
                    if(target==""||scene.Components[target].Descriptor.Kind!="light")throw new System.IO.InvalidDataException(sensor.Id+": light sensor requires a light component");
                }
                if(Text(sensor.Id,"shape")=="polygon")polygons.Add(sensor.Id,GeometryMath.Points(Text(sensor.Id,"outline")));
            }
            scene.Properties.Changed += (id, property, impact) => { if(property=="screen")screensDirty=true; };
        }
        internal static void Declare(SignalHub hub,string id)
        {
            hub.Declare(new SignalDescriptor(id+".touching",SceneValueKind.Boolean,observation:true),SceneValue.Boolean(false));
            hub.Declare(new SignalDescriptor(id+".position",SceneValueKind.Vector2,"px",true),SceneValue.Vector(0,0));
            hub.Declare(new SignalDescriptor(id+".normal",SceneValueKind.Vector2,"ratio",true),SceneValue.Vector(0,0));
            hub.Declare(new SignalDescriptor(id+".velocity",SceneValueKind.Vector2,"px/s",true),SceneValue.Vector(0,0));
            hub.Declare(new SignalDescriptor(id+".speed",SceneValueKind.Number,"px/s",true),SceneValue.Number(0));
        }
        private string Text(string id,string property){return scene.Properties.Read(id,property).Text;}
        private double Number(string id,string property){return scene.Properties.Read(id,property).X;}
        private static bool Selected(string selection,SurfaceObservation contact)
        {
            if(selection=="")return true;
            foreach(string token in selection.Split(';'))
                if(token==contact.Id||contact.Platform!=null&&token=="platform:"+contact.Platform||token=="collision:"+contact.Type||token=="collision:*"||contact.Material!=null&&token=="material:"+contact.Material||token=="type:"+contact.Type||(token.StartsWith("tag:",StringComparison.Ordinal)&&contact.Tags.Contains(token.Substring(4))))return true;
            return false;
        }
        internal void Observe(ActorObservation actor,IEnumerable<SurfaceObservation> surfaces,string phase,double delta)
        {
            // a parent's screen applies to its children; any screen write invalidates the prepared membership
            if(screensDirty)
            {
                foreach(var sensor in sensors)sensor.Screen=transforms.Resolve(sensor.Transform).Screen;
                screensDirty=false;
            }
            foreach(var sensor in sensors)
            {
                if(faulted.Contains(sensor.Id))continue;
                try{ObserveSensor(sensor,actor,surfaces,phase,delta);}
                catch(Exception error){faulted.Add(sensor.Id);memberships[sensor.Id].Clear();scene.ReportError(sensor.Id,error);}
            }
        }
        private void ObserveSensor(SensorEntry sensor,ActorObservation actor,IEnumerable<SurfaceObservation> surfaces,string phase,double delta)
        {
                string id=sensor.Id;if(sensor.Phase!=phase||(sensor.Actor!=actor.Id&&sensor.Actor!="*"))return;
                var previous=sensor.Membership;
                if(sensor.LastActor!=actor.Id){sensor.LastActor=actor.Id;sensor.ActorKey=id+"/"+actor.Id;}
                bool first=initialized.Add(sensor.ActorKey);
                if(initialized.Count>SceneLimits.SensorActors)throw new InvalidOperationException("Sensor actor budget exceeded");
                // keep first-observation semantics, and still flush contacts when an actor leaves a screen
                if(previous.Count==0 && sensor.Shape!="surface" && sensor.Screen!=0 && sensor.Screen!=actor.Screen)
                {
                    if(sensor.Shape=="line"&&scene.Signals.Read(id+".previousScreen").Value.X!=0)scene.Signals.Publish(id+".previousScreen",SceneValue.Integer(0),ObservationQuality.Sampled);
                    if(first)scene.Signals.Publish(id+".touching",SceneValue.Boolean(false),ObservationQuality.Sampled);
                    return;
                }
                var pose=transforms.Resolve(sensor.Transform);
                var found=new Dictionary<string,SurfaceObservation>(StringComparer.Ordinal);
                bool watch=Number(id,"enabled")!=0&&pose.Visible&&(Number(id,"requireVisible")==0||scene.Signals.Read("camera.screen").Value.X==actor.Screen);
                if(sensor.Shape=="line"&&(!watch||pose.Screen!=0&&pose.Screen!=actor.Screen))scene.Signals.Publish(id+".previousScreen",SceneValue.Integer(0),ObservationQuality.Sampled);
                if(watch)
                {
                    if(Text(id,"shape")=="surface")
                    {
                        foreach(var surface in surfaces)
                        {
                            double speed=Math.Sqrt(surface.Velocity.X*surface.Velocity.X+surface.Velocity.Y*surface.Velocity.Y);
                            if((pose.Screen==0||pose.Screen==surface.Screen)&&Selected(Text(id,"selection"),surface)&&speed>=Number(id,"minimumSpeed"))found[actor.Id+"|"+surface.Id]=surface;
                        }
                    }
                    else if((pose.Screen==0||pose.Screen==actor.Screen)&&Contains(sensor.Component,pose,actor.Bounds,actor.Screen,previous.ContainsKey(actor.Id+"|region")&&previous[actor.Id+"|region"].Inside))
                        found.Add(actor.Id+"|region",new SurfaceObservation{Id=actor.Id,Type="actor",Screen=actor.Screen,Position=SceneValue.Vector(actor.Bounds.X+actor.Bounds.Width/2,actor.Bounds.Y+actor.Bounds.Height/2),
                            Normal=SceneValue.Vector(0,0),Velocity=actor.Velocity,PositionQuality=ObservationQuality.Sampled,NormalQuality=ObservationQuality.Unavailable,VelocityQuality=ObservationQuality.Sampled});
                }
                foreach(var contact in found.OrderBy(p=>p.Key,StringComparer.Ordinal))
                {
                    if(previous.Count>=256&&!previous.ContainsKey(contact.Key))throw new InvalidOperationException("Sensor membership exceeds 256 contacts");
                    SensorMembership state;if(!previous.TryGetValue(contact.Key,out state))previous.Add(contact.Key,state=new SensorMembership{Actor=actor.Id});state.Contact=contact.Value;
                    state.Dwell+=delta;
                    Publish(id,contact.Value);
                    if(!state.Inside&&state.Dwell+1e-9>=Number(id,"dwell")){state.Inside=true;if(!first||Text(id,"initial")!="baseline")Emit(id,"enter",actor.Id,contact.Value);}
                    if(state.Inside&&contact.Value.Impact)Emit(id,"impact",actor.Id,contact.Value);
                }
                foreach(string gone in previous.Where(p=>p.Value.Actor==actor.Id&&!found.ContainsKey(p.Key)).Select(p=>p.Key).ToArray())
                {var state=previous[gone];if(state.Inside)Emit(id,"exit",actor.Id,state.Contact);previous.Remove(gone);}
                scene.Signals.Publish(id+".touching",SceneValue.Boolean(previous.Values.Any(s=>s.Inside)),ObservationQuality.Sampled);
        }
        private bool Contains(CompiledComponent sensor,ComponentPose pose,SceneBox actor,int screen,bool wasInside)
        {
            double angle=-pose.Rotation*Math.PI/180;double pad=wasInside?Number(sensor.Id,"hysteresis"):0;
            var size=scene.Properties.Read(sensor.Id,"size");
            var corners=new SceneValue[4];int[] order={0,1,3,2};
            for(int i=0;i<4;i++)
            {
                double x=actor.X+(order[i]%2)*actor.Width-pose.X,y=actor.Y+(order[i]/2)*actor.Height-pose.Y;
                double sx=Math.Abs(pose.ScaleX)<.001?.001:pose.ScaleX,sy=Math.Abs(pose.ScaleY)<.001?.001:pose.ScaleY;
                corners[i]=SceneValue.Vector((x*Math.Cos(angle)-y*Math.Sin(angle))/sx,(x*Math.Sin(angle)+y*Math.Cos(angle))/sy);
            }
            string shape=Text(sensor.Id,"shape");
            double cx=actor.X+actor.Width/2,cy=actor.Y+actor.Height/2;
            if(Number(sensor.Id,"requireFacing")!=0&&(scene.Signals.Read("player.facingLeft").Value.X!=0?cx<pose.X:cx>pose.X))return false;
            double localX=(corners[0].X+corners[2].X)*.5,localY=(corners[0].Y+corners[2].Y)*.5;
            if(shape=="line"){
                string key=sensor.Id+".previousPoint",room=sensor.Id+".previousScreen";
                var previous=scene.Signals.Read(key).Value;bool same=scene.Signals.Read(room).Value.X==screen;
                scene.Signals.Publish(key,SceneValue.Vector(localX,localY),ObservationQuality.Sampled);
                scene.Signals.Publish(room,SceneValue.Integer(screen),ObservationQuality.Sampled);
                if(!same||(localY<0)==(previous.Y<0))return false;
                double x=previous.X+(localX-previous.X)*(-previous.Y/(localY-previous.Y));
                if(Math.Abs(x)>Math.Abs(size.X)*.5)return false;
                string ev=sensor.Id+(localY<0?".crossNegative":".crossPositive");
                if(scene.Signals.ObservesEvent(ev))scene.Signals.Emit(ev,sensor.Id,"player",screen,scene.GameplayTime);
                return true;
            }
            if(shape=="mask"){
                PreparedBitmap image;
                return Images!=null&&Images.TryGetValue(Text(sensor.Id,"mask"),out image)&&image.Opaque((int)Math.Floor(localX),(int)Math.Floor(localY));
            }
            if(shape=="light"){
                string id=Text(sensor.Id,"light");var light=transforms.Resolve(Text(id,"transform"));
                if(!light.Visible||light.Screen!=0&&light.Screen!=screen||Number(id,"enabled")==0||Number(id,"intensity")<=0)return false;
                double dx=cx-light.X,dy=cy-light.Y,axis=(light.Rotation+scene.PresentationTime*Number(id,"spin"))*Math.PI/180;
                double scale=Math.Max(Math.Abs(light.ScaleX),Math.Abs(light.ScaleY)),distance=Math.Sqrt(dx*dx+dy*dy);
                double forward=dx*Math.Cos(axis)+dy*Math.Sin(axis);
                return distance<=Number(id,"radius")*scale+pad&&(Number(id,"nearClip")==0||forward>=Number(id,"nearClip")*scale)
                    &&forward>=distance*Math.Cos(Number(id,"cone")*Math.PI/360)-1e-8;
            }
            if(shape=="disc")
            {
                double rx=Math.Abs(size.X)/2+pad,ry=Math.Abs(size.Y)/2+pad;if(rx<=0||ry<=0)return false;
                var normalized=Array.ConvertAll(corners,p=>SceneValue.Vector(p.X/rx,p.Y/ry));
                if(GeometryMath.Contains(normalized,0,0))return true;
                for(int i=0;i<4;i++)if(GeometryMath.Distance(SceneValue.Vector(0,0),normalized[i],normalized[(i+1)%4])<=1)return true;return false;
            }
            if(shape=="polygon")
            {
                var polygon=polygons[sensor.Id];
                return GeometryMath.Overlaps(polygon,corners,pad);
            }
            return GeometryMath.Overlaps(new[]{SceneValue.Vector(-size.X/2,-size.Y/2),SceneValue.Vector(size.X/2,-size.Y/2),SceneValue.Vector(size.X/2,size.Y/2),SceneValue.Vector(-size.X/2,size.Y/2)},corners,pad);
        }
        private void Publish(string id,SurfaceObservation value)
        {
            scene.Signals.Publish(id+".position",value.Position,value.PositionQuality);scene.Signals.Publish(id+".normal",value.Normal,value.NormalQuality);
            scene.Signals.Publish(id+".velocity",value.Velocity,value.VelocityQuality);scene.Signals.Publish(id+".speed",SceneValue.Number(Math.Sqrt(value.Velocity.X*value.Velocity.X+value.Velocity.Y*value.Velocity.Y)),value.VelocityQuality);
        }
        private void Emit(string id,string kind,string actor,SurfaceObservation contact)
        {
            scene.Signals.Emit(id+"."+kind,contact.Id,actor,contact.Screen,scene.GameplayTime,
                new SignalSample("position",contact.Position,contact.PositionQuality,0),new SignalSample("normal",contact.Normal,contact.NormalQuality,0),new SignalSample("velocity",contact.Velocity,contact.VelocityQuality,0));
        }
        internal void Clear(){foreach(var state in memberships.Values)state.Clear();initialized.Clear();faulted.Clear();screensDirty=true;}
    }
}
