using System;
using System.IO;
using JumpKing.JKMemory.ManagedAssets;
using JumpKing.JKMemory.ManagedAssets.ThreadLube;
using System.Reflection;
using System.Runtime.Serialization;
using System.Xml.Linq;
using JKRuntime;
using JKRuntime.Audio;
using JumpKing;
using JumpKing.XnaWrappers;
using Microsoft.Xna.Framework.Audio;
using MegaMappingExpansion.Api;
using MegaMappingExpansion.Construction;

namespace MegaMappingExpansion
{
    internal static class NativeAdapterGraphics
    {
        private const BindingFlags All=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
        private static void Check(bool value,string message){if(!value)throw new Exception(message);Console.WriteLine("[OK] "+message);}
        private static void AmbienceCheck(NativeControllers controller,string path)
        {
            var singleton=typeof(AmbienceManager).GetField("instance",All);
            var prior=singleton.GetValue(null);
            using(var file=File.OpenRead(path))
            using(var effect=SoundEffect.FromStream(file))
            using(var voice=new JKSound(effect,SoundType.Ambience)){
                var asset=(ManagedSound)FormatterServices.GetUninitializedObject(typeof(ManagedSound));
                typeof(ManagedSound).GetField("m_jksound",All).SetValue(asset,voice);
                var source=(LubedSound)Activator.CreateInstance(typeof(LubedSound),All,null,new object[]{asset},null);
                source.Volume=.6f;
                var track=(AmbienceManager.AmbienceTrack)FormatterServices.GetUninitializedObject(typeof(AmbienceManager.AmbienceTrack));
                var field=typeof(AmbienceManager.AmbienceTrack).GetField("m_ambience_sound",All);
                var content=FormatterServices.GetUninitializedObject(field.FieldType);
                field.FieldType.GetField("lube",All).SetValue(content,source);
                field.SetValue(track,content);
                var manager=(AmbienceManager)FormatterServices.GetUninitializedObject(typeof(AmbienceManager));
                typeof(AmbienceManager).GetField("m_ambience_sounds",All).SetValue(manager,
                    new System.Collections.Generic.Dictionary<string,AmbienceManager.AmbienceTrack>{{"cave",track}});
                Action apply=()=>typeof(LubedSound).GetMethod("ApplyStoredValues",All).Invoke(source,null);
                try{
                    singleton.SetValue(null,manager);
                    controller.MixAmbience(true);
                    System.Threading.Tasks.Task.Run(apply).Wait();
                    Check(Math.Abs(voice.Volume-.45)<.001&&Math.Abs(source.Volume-.6)<.001,"Ambience gain preserves the native fade on the audio thread");
                    controller.MixAmbience(false);
                    System.Threading.Tasks.Task.Run(apply).Wait();
                    Check(Math.Abs(voice.Volume-.6)<.001,"Disabling a mixer restores native ambience");
                }finally{singleton.SetValue(null,prior);}
            }
        }
        internal static void Run(Game1 game,string root,string gameDir,string exampleDir)
        {
            GC.KeepAlive(typeof(HarmonyLib.Harmony));
            typeof(SoundEffect).GetMethod("InitializeSoundEffect",All).Invoke(null,null);
            var prefsType=typeof(Game1).Assembly.GetType("JumpKing.PlayerPreferences.SoundPrefs");
            var managerType=typeof(Game1).Assembly.GetType("JumpKing.PlayerPreferences.SoundPrefsRuntime");
            var instance=managerType.BaseType.GetField("instance",All);object previous=instance.GetValue(null);
            var manager=FormatterServices.GetUninitializedObject(managerType);var prefs=Activator.CreateInstance(prefsType);
            prefsType.GetField("master",All).SetValue(prefs,0f);
            managerType.BaseType.GetField("m_settings",All).SetValue(manager,prefs);instance.SetValue(null,manager);
            string wave=Path.Combine(root,"fixture.wav"),xnb=Path.Combine(root,"fixture.xnb");
            File.Copy(Path.Combine(exampleDir,"mme-assets/chime.wav"),wave,true);
            File.Copy(Path.Combine(gameDir,"Content/audio/talking.xnb"),xnb,true);
            try
            {
                foreach(string path in new[]{wave,xnb})
                using(var input=File.OpenRead(path))
                using(var sound=path==wave?PreparedSound.FromStream(input):PreparedSound.FromContent(input,game.Services))
                {
                    input.Close();sound.IsLooped=true;sound.SetPaused(true);sound.Play();
                    Check(sound.State==JKSoundState.Stopped,"Prepared "+Path.GetExtension(path)+" has no attack while paused");
                    sound.SetPaused(false);Check(sound.State==JKSoundState.Playing,"Prepared sound resumes from owned memory");
                    sound.SetPaused(true);Check(sound.State==JKSoundState.Paused,"Prepared sound holds its active voice on pause");
                    sound.SetPaused(false);
                    foreach(var mode in new[]{"lowPass","bandPass","highPass","off","lowPass"})sound.SetFilter(mode,1800,.9f);
                    sound.Pan=-.4f;sound.Pitch=.2f;sound.Stop();sound.Play();
                    Check(Math.Abs(sound.Pan+.4f)<.001f&&Math.Abs(sound.Pitch-.2f)<.001f,"Stereo and pitch survive native voice replacement");
                    Check(sound.State==JKSoundState.Playing,"An immediate restart replaces a flushing native voice");
                }
                var stereo=new RecipeCompiler(PrimitiveRegistry.Create()).Compile(XDocument.Parse(@"<MappingSettings version='1'>
<Screen number='1'><Mixer id='mix' ambience='cave' filter='lowPass' gain='.75'/><Sound id='radio' mixer='mix' path='fixture.wav' position='210,100' playing='true' loop='true' radius='160' panRange='80' panStrength='.8' smoothing='0' polyphony='2'/></Screen></MappingSettings>"));
                using(var scene=new SceneProgram(stereo))
                using(var pool=new NativeSoundPool())
                using(var controller=new NativeControllers(scene,root,pool))
                using(var attempt=new RuntimeScope()){
                    controller.Activate(attempt);
                    scene.Signals.Publish("player.present",SceneValue.Boolean(true),ObservationQuality.Exact);
                    scene.Signals.Publish("player.center",SceneValue.Vector(10,100),ObservationQuality.Exact);
                    scene.Tick(.1,.1);controller.Tick(.1,true,false,false);
                    var group=(System.Collections.IList)typeof(NativeControllers).GetField("channels",All).GetValue(controller);
                    var loop=(JKRuntime.Audio.PreparedSound)group[0].GetType().GetField("Sound",All).GetValue(group[0]);
                    Check(loop.State==JKSoundState.Stopped,"A distant spatial loop waits without starting an inaudible voice");
                    scene.Signals.Publish("player.center",SceneValue.Vector(130,100),ObservationQuality.Exact);
                    scene.Tick(.1,.1);controller.Tick(.1,true,false,false);
                    Check(loop.State==JKSoundState.Playing,"Approaching the source starts the pending loop");
                    Check(Math.Abs(scene.Signals.Read("radio.gain").Value.X-.375)<.01&&Math.Abs(scene.Signals.Read("radio.balance").Value.X-.8)<.01,"Half radius and mixer gain combine on the right");
                    AmbienceCheck(controller,wave);
                    scene.Signals.Publish("player.center",SceneValue.Vector(290,100),ObservationQuality.Exact);
                    controller.Tick(.1,true,false,false);
                    Check(scene.Signals.Read("radio.balance").Value.X<-.79,"Walking past a sound reverses stereo balance");
                    scene.Signals.Publish("player.screen",SceneValue.Integer(2),ObservationQuality.Exact);
                    controller.Tick(.1,true,false,false);
                    Check(scene.Signals.Read("radio.gain").Value.X==0,"A sound stays on its own screen");
                }
                var definition=new RecipeCompiler(PrimitiveRegistry.Create()).Compile(XDocument.Parse(@"<MappingSettings version='1'>
<Components><Component id='voice' kind='audio'><Value name='path' value='fixture.wav'/><Value name='playing' value='true'/><Value name='loop' value='true'/><Value name='fadeIn' value='1'/></Component></Components></MappingSettings>"));
                using(var scene=new SceneProgram(definition))
                using(var pool=new NativeSoundPool())
                using(var controller=new NativeControllers(scene,root,pool))
                using(var attempt=new RuntimeScope())
                {
                    scene.Tick(0,0);controller.Activate(attempt);controller.Tick(.25,true,false,false);
                    Check(scene.Signals.Read("voice.audible").Value.X==1,"Composed audio properties start an owned native loop");
                    controller.Tick(.25,true,true,false);Check(scene.Signals.Read("voice.audible").Value.X==0,"Native audio adapter pauses independently of visual animation");
                    controller.Tick(.25,true,false,false);Check(scene.Signals.Read("voice.audible").Value.X==1,"Native audio adapter resumes after pause");
                    controller.ResetTransient();controller.Tick(.25,true,false,false);
                    Check(scene.Signals.Read("voice.audible").Value.X==1,"A requested loop recovers after scene restore");
                    controller.Tick(.1,false,false,false);Check(scene.Signals.Read("voice.audible").Value.X==0,"Disabling the scene stops its owned voices");
                }
                using(var pool=new NativeSoundPool())
                {
                    var first=pool.Acquire(root,"fixture.xnb",SoundType.SFX);var original=first.Sound;first.Dispose();
                    using(var next=pool.Acquire(root,"fixture.xnb",SoundType.SFX))
                    using(var candidate=pool.Acquire(root,"fixture.xnb",SoundType.SFX))
                    {Check(ReferenceEquals(next.Sound,original),"An unchanged restart reuses its prepared sound");Check(!ReferenceEquals(next.Sound,candidate.Sound),"Reload candidates own independent sound voices");}
                }
            }
            finally{instance.SetValue(null,previous);}
        }
    }
}
