using System;
using System.Collections.Generic;
using System.Reflection;
using JumpKing;
using JumpKing.JKMemory.ManagedAssets.ThreadLube;
using JKRuntime;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class NativeControllers
    {
        private readonly Dictionary<string,List<string>> ambience=new Dictionary<string,List<string>>(StringComparer.Ordinal);
        private static readonly PropertyInfo Wrapped=typeof(LubedSound).GetProperty("Wrapped",OwnedPatches.Members);
        private bool InMixer(string id)
        {
            int screen=(int)Number(id,"screen");
            return screen==0||screen==(int)scene.Signals.Read("player.screen").Value.X;
        }
        private double MixerGain(string id){return Flag(id,"muted")?0:Number(id,"gain");}
        private void PrepareMixers()
        {
            foreach(string id in Ids("mixer")){
                string name=Text(id,"ambience");if(name=="")continue;
                List<string> ids;
                if(!ambience.TryGetValue(name,out ids))ambience.Add(name,ids=new List<string>());
                ids.Add(id);
            }
            if(ambience.Count!=0)PreparedNativeHooks.Acquire("mega-mapping-expansion.ambience",resources,InstallAmbience);
        }
        internal static void InstallAmbience(OwnedPatches hooks)
        {
            if(Wrapped==null)throw new NotSupportedException("Native ambience voice not found");
            hooks.Add(typeof(LubedSound).GetMethod("ApplyStoredValues",OwnedPatches.Members),postfix:Callback("AfterAmbience"));
        }
        private static volatile Dictionary<LubedSound,double> audioMix;
        private Dictionary<LubedSound,double> published;
        internal void MixAmbience(bool enabled)
        {
            if(ambience.Count==0)return;
            var manager=AmbienceManager.instance;
            if(!enabled||manager==null||manager.m_ambience_sounds==null){RestoreAmbience();return;}
            int count=0;bool changed=published==null;
            foreach(var pair in ambience){
                AmbienceManager.AmbienceTrack track;
                if(!manager.m_ambience_sounds.TryGetValue(pair.Key,out track)||track.Content==null)continue;
                double last;count++;
                if(!changed&&(!published.TryGetValue(track.Content,out last)||last!=TrackGain(pair.Value)))changed=true;
            }
            if(!changed&&count==published.Count)return;
            var snapshot=new Dictionary<LubedSound,double>();
            foreach(var pair in ambience){
                AmbienceManager.AmbienceTrack track;
                if(manager.m_ambience_sounds.TryGetValue(pair.Key,out track)&&track.Content!=null)
                    snapshot[track.Content]=TrackGain(pair.Value);
            }
            audioMix=published=snapshot;
        }
        private double TrackGain(List<string> ids)
        {
            double gain=1;
            foreach(string id in ids)if(InMixer(id))gain*=MixerGain(id);
            return gain;
        }
        private static void AfterAmbience(LubedSound __instance)
        {
            // ContentThread calls this after its own volume write. never read game state here
            var snapshot=audioMix;double gain;
            if(snapshot==null||!snapshot.TryGetValue(__instance,out gain)||gain==1)return;
            var wrapped=(JumpKing.JKMemory.ManagedAssets.ManagedSound)Wrapped.GetValue(__instance,null);
            if(wrapped!=null&&wrapped.sound!=null)wrapped.sound.Volume=(float)ScenicMath.Unit(__instance.Volume*gain);
        }
        private void RestoreAmbience()
        {
            if(ReferenceEquals(audioMix,published))audioMix=null;
            published=null;
        }
    }
}
