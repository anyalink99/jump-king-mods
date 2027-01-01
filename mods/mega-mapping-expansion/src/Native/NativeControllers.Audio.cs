using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Content;
using JumpKing;
using JumpKing.XnaWrappers;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed class AudioEnvelope
    {
        internal double Gain;
        internal double Advance(bool playing,double fadeIn,double fadeOut,double delta)
        {double duration=playing?fadeIn:fadeOut;Gain=duration==0?(playing?1:0):playing?Math.Min(1,Gain+delta/duration):Math.Max(0,Gain-delta/duration);return Gain;}
    }
    internal sealed partial class NativeControllers
    {
        private sealed class Voice
        {
            internal JKRuntime.Audio.PreparedSound Sound;
            internal readonly AudioEnvelope Envelope=new AudioEnvelope();
            internal bool Requested,Started,Mixed,WaitingForRange;
            internal double[] Falloff;
            internal double Mix,Pan,Duck=1,Variation=1,Detune;
            internal string Id;
            internal int Cursor,Trigger;
            internal Voice[] Group;
            internal Barrier[] Barriers;
        }
        private readonly Dictionary<string,Voice> voices=new Dictionary<string,Voice>(StringComparer.Ordinal);
        private readonly List<Voice> channels=new List<Voice>();
        internal string AudioIdentity {get;private set;}
        private void PrepareAudio(string root,NativeSoundPool pool)
        {
            PrepareMixers();
            var identities=new List<string>();
            foreach(string id in Ids("audio"))
            {
                double[] custom=Text(id,"attenuation")=="custom"?GraphInstruction.ParseCurve(Text(id,"curve")):null;
                var group=new Voice[(int)Number(id,"polyphony")];var barriers=PrepareBarriers(id);
                if(channels.Count+group.Length>128)throw new InvalidDataException("A scene supports 128 prepared sound voices");
                for(int i=0;i<group.Length;i++){
                    var lease=resources.Own(pool.Acquire(root,Text(id,"path"),(SoundType)Enum.Parse(typeof(SoundType),Text(id,"bus"))));
                    identities.Add(id+":"+lease.Identity);group[i]=new Voice{Falloff=custom,Id=id,Sound=lease.Sound,Barriers=barriers,Group=group};channels.Add(group[i]);
                }
                voices.Add(id,group[0]);
            }
            AudioIdentity=string.Join(";",identities);
        }
        internal bool PlayVoice(string id)
        {
            Voice voice;if(!active||!MappingSettings.Enabled||!voices.TryGetValue(id,out voice))return false;
            // use the owned native instance, so master volume and bus toggles still apply
            var first=voice;
            for(int i=0;i<first.Group.Length;i++){
                voice=first.Group[first.Cursor];first.Cursor=(first.Cursor+1)%first.Group.Length;
                if(voice.Sound.State!=JKSoundState.Playing)break;
            }
            if(voice.Sound.State==JKSoundState.Playing&&!Flag(id,"restartOnPlay"))return true;
            double key=++first.Trigger;
            voice.Detune=Number(id,"pitchVariation")*(ScenicMath.Noise(key*19)*2-1);
            voice.Variation=1-Number(id,"volumeVariation")*ScenicMath.Noise(key*41);
            scene.ObservationPoses.Refresh();MixVoice(id,voice,0,1,true);voice.Sound.IsLooped=false;
            if(voice.Mix>0||Text(id,"spatial")=="global")voice.Sound.Play();
            return true;
        }
        private void TickAudio(double delta,bool enabled,bool paused)
        {
            paused|=scene.Rate("audioSpeed")==0;
            if(voices.Count==0)return;
            scene.ObservationPoses.Refresh();
            foreach(var pair in voices)
            {
                string id=pair.Key;var voice=pair.Value;var sound=voice.Sound;
                bool other=false;
                for(int i=1;i<voice.Group.Length;i++){
                    var v=voice.Group[i];
                    if(!enabled){v.Sound.Stop();continue;}
                    v.Sound.SetPaused(paused);
                    if(!paused&&v.Sound.State==JKSoundState.Playing){MixVoice(id,v,delta,1,false);other|=v.Sound.Volume>0;}
                }
                if(!enabled){sound.Stop();voice.WaitingForRange=voice.Started=voice.Requested=false;voice.Envelope.Gain=0;Publish(id,"audible",SceneValue.Boolean(false));continue;}
                sound.SetPaused(paused);
                if(paused){Publish(id,"audible",SceneValue.Boolean(false));continue;}
                bool requested=Flag(id,"playing");
                bool start=requested&&!voice.Requested;
                if(start){voice.Started=true;voice.Detune=0;voice.Variation=1;}
                voice.Requested=requested;
                if(voice.Started)
                {
                    sound.IsLooped=Flag(id,"loop");
                    double gain=voice.Envelope.Advance(requested,Number(id,"fadeIn"),Number(id,"fadeOut"),delta);
                    MixVoice(id,voice,delta,gain,start);
                    if(start)voice.WaitingForRange=Text(id,"spatial")!="global"&&voice.Mix<=0;
                    if(!requested)voice.WaitingForRange=false;
                    if(start&&!voice.WaitingForRange||voice.WaitingForRange&&voice.Mix>0){
                        voice.WaitingForRange=false;sound.Play();
                    }
                    // late one-shots would sound like a new event
                    if(voice.WaitingForRange&&!sound.IsLooped)voice.WaitingForRange=false;
                    if(!requested&&gain==0){sound.Stop();voice.Started=false;}
                }
                else MixVoice(id,voice,delta,1,false);
                Publish(id,"audible",SceneValue.Boolean(other||sound.State==JKSoundState.Playing&&sound.Volume>0));
            }
        }
        private void StopAudio()
        {foreach(var voice in channels){voice.Sound.Stop();voice.Cursor=voice.Trigger=0;voice.Duck=voice.Variation=1;voice.Detune=0;voice.Mixed=false;voice.WaitingForRange=voice.Started=voice.Requested=false;voice.Envelope.Gain=0;}}
    }
}
