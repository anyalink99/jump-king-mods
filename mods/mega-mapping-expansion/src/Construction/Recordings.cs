using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion.Api;
using JumpKing;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
namespace MegaMappingExpansion.Construction
{
    internal sealed partial class PlacementCompiler
    {
        private bool RecordingElement(XElement e)
        {
            if(e.Name!="Recorder"&&e.Name!="Echo"&&e.Name!="History")return false;
            if(Take(e,"target","actor:player")!="actor:player")throw new InvalidDataException(id+": only actor:player can be recorded");
            var p=Part(id,e.Name=="Echo"?"echo":"recording","screen",screen);
            if(e.Name=="History"){
                if(e.Attribute("event")!=null)Field(p,"event",Take(e,"event"));
                else Field(p,"source",Expression(Take(e,"source")));
            }
            foreach(var a in e.Attributes().ToArray())Field(p,a.Name.LocalName,Take(e,a.Name.LocalName));
            Empty(e);return true;
        }
    }
    internal static partial class PrimitiveRegistry
    {
        private static void RecordingFields(ComponentRegistry r)
        {
            r.Add(new ComponentDescriptor("recording",SceneStateScope.Attempt,Room(),T("source"),T("event"),N("delay",.1,0,30),I("capacity",600,2,3600),B("autoStart",true)));
            r.Add(new ComponentDescriptor("echo",SceneStateScope.Attempt,Room(),T("recorder",reference:ReferenceKind.Component),N("delay",1.5,0,30),C("tint"),N("opacity",.4,0,1),B("visible",true),
                T("layer","world",ReferenceKind.None,"world","foreground","surface","behindPlayer","abovePlayer"),Z()));
            r.DrawWith("echo",(renderer,c)=>renderer.EchoCommand(c));
        }
    }
    internal struct RecordedPose
    {
        internal Vector2 Position;
        internal Texture2D Texture;
        internal Rectangle Source;
        internal Vector2 Origin;
        internal bool Left;
        internal double Time;
        internal int Screen;
        internal SceneValue Value;
    }
    internal sealed partial class SceneProgram
    {
        private sealed class Recording
        {
            internal string Id,Source,Event;
            internal bool Echo,Running,Playing;
            internal RecordedPose[] Samples;
            internal RecordedPose Output;
            internal int Cursor,Count;
            internal double Playback;
            internal RecordedPose At(int offset){return Samples[(Cursor+Samples.Length-Count+offset)%Samples.Length];}
            internal void Append(RecordedPose sample){
                Samples[Cursor]=sample;Cursor=(Cursor+1)%Samples.Length;Count=Math.Min(Samples.Length,Count+1);
            }
        }
        private readonly Dictionary<string,Recording> recordings=new Dictionary<string,Recording>();
        private void PrepareRecordings()
        {
            int budget=0;
            foreach(var c in Components.Values){
                string id=c.Id;bool echo=c.Descriptor.Kind=="echo";
                if(!echo&&c.Descriptor.Kind!="recording")continue;
                if(echo&&Word(id,"recorder")!="")continue;
                int size=echo?Math.Min(3600,(int)(Amount(id,"delay")*120)+16):(int)Amount(id,"capacity");
                if((budget+=size)>65536)throw new InvalidDataException("Recording budget exceeds 65536 frames");
                var rec=new Recording{Id=id,Echo=echo,Source=echo?"":Word(id,"source"),Event=echo?"":Word(id,"event"),Running=echo||Amount(id,"autoStart")!=0,Samples=new RecordedPose[size]};
                recordings.Add(id,rec);
                Register(id+".ready",SceneValue.Boolean(false));
                Register(id+".position",SceneValue.Vector(0,0));Register(id+".previous",SceneValue.String(""));Register(id+".count",SceneValue.Number(0));
                if(rec.Event!="")ruleLeases.Add(Signals.SubscribeEvent(rec.Event,s=>{
                    if(rec.Running&&InRoom(id))rec.Append(new RecordedPose{Time=gameplayTime,Value=SceneValue.String(s.Id+" "+s.Source)});
                }));
            }
        }
        private void ValidateRecordings()
        {
            foreach(var r in recordings.Values)if(r.Source!="")Graph.Describe(r.Source);
            foreach(var c in Components.Values)if(c.Descriptor.Kind=="echo"&&Word(c.Id,"recorder")!=""&&!recordings.ContainsKey(Word(c.Id,"recorder")))throw new InvalidDataException(c.Id+": unknown recorder");
        }
        private void ClearRecordings()
        {
            foreach(var r in recordings.Values){
                r.Count=r.Cursor=0;r.Playing=false;r.Output=new RecordedPose();
                Observe(r.Id+".ready",SceneValue.Boolean(false));Observe(r.Id+".count",SceneValue.Number(0));
            }
        }
        private bool RecordingAction(ActionData a,SceneEventSample cause)
        {
            Recording r;if(!recordings.TryGetValue(a.Target,out r)||r.Echo)return false;
            if(!(" start stop pause resume play reset ").Contains(" "+a.Operation+" "))throw new InvalidDataException(a.Target+": unknown recorder command");
            if(cause!=null){
                r.Running=a.Operation=="start"||a.Operation=="resume";r.Playing=a.Operation=="play";
                if(r.Playing&&r.Count>0)r.Playback=gameplayTime-r.At(0).Time;
                if(a.Operation=="reset"||a.Operation=="start"){r.Cursor=r.Count=0;r.Output=new RecordedPose();Observe(r.Id+".ready",SceneValue.Boolean(false));}
            }
            return true;
        }
        private void SampleRecordings()
        {
            foreach(var r in recordings.Values){
                string id=r.Id;if(!InRoom(id)){if(r.Echo){r.Count=0;r.Output=new RecordedPose();}continue;}
                bool track=r.Source==""&&r.Event=="";
                if(r.Running&&r.Event==""){
                    RecordedPose frame=new RecordedPose{Time=gameplayTime,Screen=CurrentRoom};
                    if(!track){
                        if(!Graph.Available(r.Source))continue;
                        frame.Value=Graph.Read(r.Source);
                    }else{
                        var v=Signals.Read("player.position").Value;frame.Position=new Vector2((float)v.X,(float)v.Y);
                        if(Sample("player.present")!=0){
                            Sprite sprite;SpriteEffects flip;
                            if(NativeSceneAdapter.TrySprite(JumpKing.GameManager.GameLoop.m_player,out sprite,out frame.Texture,out frame.Source,out flip)){
                                frame.Left=flip==SpriteEffects.FlipHorizontally;
                                frame.Origin=new Vector2(frame.Source.Width*(frame.Left?1-sprite.center.X:sprite.center.X),frame.Source.Height*sprite.center.Y);
                            }
                        }
                    }
                    r.Append(frame);
                }
                Observe(id+".count",SceneValue.Number(r.Count));if(r.Count==0)continue;
                double stamp=gameplayTime-(r.Playing?r.Playback:Amount(id,"delay"));
                int lo=0,hi=r.Count-1;if(r.At(0).Time>stamp)continue;
                while(lo<hi){int m=(lo+hi+1)/2;if(r.At(m).Time<=stamp)lo=m;else hi=m-1;}
                r.Output=r.At(lo);
                Observe(id+".ready",SceneValue.Boolean(true));
                if(track)Observe(id+".position",SceneValue.Vector(r.Output.Position.X,r.Output.Position.Y));
                else Observe(id+".previous",SceneValue.String(r.Output.Value.ToString()));
                if(r.Playing&&lo==r.Count-1){r.Playing=false;Cue(id,"completed",CurrentRoom);}
            }
        }
        internal RecordedPose EchoSample(string id){return recordings[id].Output;}
    }
    internal sealed partial class NativeRenderer
    {
        internal Action<int> EchoCommand(CompiledComponent c)
        {
            string id=c.Id,key=Text(id,"recorder");if(key=="")key=id;
            return screen=>{
                if(Number(id,"visible")==0||Number(id,"screen")!=0&&Number(id,"screen")!=screen)return;
                var frame=scene.EchoSample(key);if(frame.Texture==null||frame.Texture.IsDisposed||screen!=frame.Screen)return;
                var pose=ComponentPose.Identity;pose.X=frame.Position.X+9;pose.Y=frame.Position.Y+26;pose.ScaleX=frame.Left?-1:1;
                var tint=Value(id,"tint");var color=new Color((float)tint.X,(float)tint.Y,(float)tint.Z,1f)*(float)(Number(id,"opacity")*tint.W);
                DrawQuad(frame.Texture,frame.Source,pose,SceneValue.Vector(-frame.Origin.X,-frame.Origin.Y),SceneValue.Vector(frame.Source.Width,frame.Source.Height),color,"",null);
            };
        }
    }
}
