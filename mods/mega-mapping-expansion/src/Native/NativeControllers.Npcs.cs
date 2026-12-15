using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BehaviorTree;
using EntityComponent;
using EntityComponent.BT;
using Microsoft.Xna.Framework;
using JumpKing;
using JumpKing.MiscEntities.OldMan;
using JumpKing.Util;
using JumpKing.Util.DrawBT;
using JumpKing.XnaWrappers;
using JKRuntime;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class NativeControllers
    {
        private sealed class Npc
        {
            internal string Id,Name;
            internal TouchHitbox Trigger;
            internal int Screen;
            internal ISpriteEntity Entity;
            internal SayLine Say;
            internal string[] QuoteLines;
            internal Sprite DrawSprite;
            internal Sprite[] Frames;
            internal AnimationFrame[] Sequence;
            internal double Period;
            internal int Drawing;
            internal Timer Pause;
            internal float OriginalPause;
        }
        private readonly Dictionary<string,Npc> npcs=new Dictionary<string,Npc>(StringComparer.Ordinal);
        private static readonly Type OldMan=typeof(Game1).Assembly.GetType("JumpKing.MiscEntities.OldManEntity",true);
        private static readonly Type Merchant=typeof(Game1).Assembly.GetType("JumpKing.MiscEntities.Merchant.MerchantEntity",true);
        private static readonly FieldInfo OldSettings=OldMan.GetField("m_settings",OwnedPatches.Members),MerchantSettings=Merchant.GetField("m_settings",OwnedPatches.Members);
        private static readonly FieldInfo PauseTimer=typeof(PauseNode).GetField("m_timer",OwnedPatches.Members);
        [ThreadStatic] private static Npc speaking;
        private static NativeControllers Current {get{return NativeScene.Current==null||!NativeScene.Current.Active?null:NativeScene.Current.Controllers;}}
        private void PrepareNpcs()
        {
            foreach(string id in Ids("npc"))
            {
                string name=Text(id,"name");OldManSettings settings;
                try{settings=Game1.instance.contentManager.oldMan.GetSetting(name);}
                catch(Exception error){throw new System.IO.InvalidDataException(id+": no native NPC named "+name,error);}
                if(npcs.ContainsKey(name))throw new System.IO.InvalidDataException("Only one adapter may own NPC "+name);
                if(Number(id,"screen")!=0&&Number(id,"screen")!=settings.home_screen)throw new System.IO.InvalidDataException(id+": the NPC home screen is "+settings.home_screen);
                var npc=new Npc{Id=id,Name=name,Screen=settings.home_screen};
                string animation=Text(id,"animation");
                if(animation!="native"){
                    var library=Game1.instance.contentManager.oldMan;
                    npc.Frames=animation=="idle"?library.GetRandomSprites(name):library.GetAllSprites(name);
                    if(npc.Frames==null||npc.Frames.Length==0)throw new System.IO.InvalidDataException(id+": empty NPC sprite list");
                    if(animation=="manual"&&Number(id,"frame")>=npc.Frames.Length)throw new System.IO.InvalidDataException(id+": invalid NPC frame");
                    if(animation=="talk"||animation=="busy"){
                        var clip=animation=="talk"?settings.talk_animation:settings.busy_animation;
                        if(clip==null||clip.frames==null||clip.frames.Length==0)throw new System.IO.InvalidDataException(id+": missing "+animation+" animation");
                        npc.Sequence=clip.frames;
                        foreach(var f in npc.Sequence){
                            if(f.sprite_index<0||f.sprite_index>=npc.Frames.Length||f.duration<0)throw new System.IO.InvalidDataException(id+": invalid NPC clip");
                            npc.Period+=f.duration;
                        }
                    }
                }
                npcs.Add(name,npc);
            }
            if(npcs.Count==0)return;
            if(PauseTimer==null||PauseTimer.FieldType!=typeof(Timer))throw new NotSupportedException("Native NPC pause contract changed");
            PreparedNativeHooks.Acquire("mega-mapping-expansion.npc",resources,delegate(OwnedPatches hooks){
            foreach(var type in new[]{OldMan,Merchant})
            {
                hooks.Add(type.GetMethod("Draw",OwnedPatches.Members),prefix:Callback("BeforeNpcDraw"),finalizer:Callback("AfterNpcDraw"));
                hooks.Add(type.GetMethod("DrawText",OwnedPatches.Members,null,Type.EmptyTypes,null),prefix:Callback("BeforeNpcText"),finalizer:Callback("AfterNpcText"));
            }
            InstallFacing(hooks);
            hooks.Add(typeof(TouchHitbox).GetMethod("MyRun",OwnedPatches.Members),postfix:Callback("CheckTalk"));
            hooks.Add(typeof(FetchQuote).GetMethod("MyRun",OwnedPatches.Members),prefix:Callback("BeforeQuote"));
            hooks.Add(typeof(TargetLine).GetMethod("MyRun",OwnedPatches.Members),prefix:Callback("BeforeQuoteLine"));
            hooks.Add(typeof(Game1).Assembly.GetType("JumpKing.MiscEntities.OldMan.OldManComp",true).GetMethod("HasQuotes",OwnedPatches.Members),postfix:Callback("HasSceneQuote"));
            hooks.Add(typeof(SayLine).GetMethod("Reset",OwnedPatches.Members),postfix:Callback("AfterLineReset"));
            var run=typeof(SayLine).GetMethod("MyRun",OwnedPatches.Members);
            hooks.Add(run,prefix:Callback("BeforeLine"),postfix:Callback("AfterLine"),finalizer:Callback("EndLineScope"));
            hooks.ReplaceCalls(run,typeof(JKSound).GetMethod("PlayOneShot"),Callback("Speak"),1);
            });
        }
        private static MethodInfo Callback(string name){return typeof(NativeControllers).GetMethod(name,OwnedPatches.Members);}
        private Npc Bind(Entity entity)
        {
            OldManSettings settings;
            if(OldMan.IsInstanceOfType(entity))settings=(OldManSettings)OldSettings.GetValue(entity);
            else if(Merchant.IsInstanceOfType(entity))
            {var value=MerchantSettings.GetValue(entity);settings=(OldManSettings)value.GetType().GetField("settings").GetValue(value);}
            else return null;
            Npc npc;if(!npcs.TryGetValue(settings.name,out npc))return null;
            if(npc.Entity==entity)return npc;
            var trigger=entity.GetType().GetField("m_hitbox",OwnedPatches.Members);
            npc.Trigger=trigger==null?null:trigger.GetValue(entity) as TouchHitbox;
            npc.Entity=(ISpriteEntity)entity;npc.Say=(SayLine)entity.GetType().GetField("m_say",OwnedPatches.Members).GetValue(entity);
            var pause=entity.GetType().GetField("m_say_pause",OwnedPatches.Members).GetValue(entity);
            npc.Pause=(Timer)PauseTimer.GetValue(pause);npc.OriginalPause=npc.Pause.Duration;return npc;
        }
        private void BindNpcs()
        {if(npcs.Count>0&&EntityManager.instance!=null)foreach(var entity in EntityManager.instance.Entities)Bind(entity);}
        private void UnbindNpcs()
        {foreach(var npc in npcs.Values){if(npc.Pause!=null)npc.Pause.Duration=npc.OriginalPause;npc.Entity=null;npc.Trigger=null;npc.Say=null;npc.Pause=null;npc.QuoteLines=null;}}
        private Sprite NpcPose(Npc npc,Sprite original)
        {
            if(npc.Frames==null||!Flag(npc.Id,"animate"))return original;
            double time=scene.Signals.Read(npc.Id+".animationTime").Value.X;
            if(npc.Sequence!=null){
                if(npc.Period>0)time%=npc.Period;
                foreach(var f in npc.Sequence)if((time-=f.duration)<0)return npc.Frames[f.sprite_index];
                return npc.Frames[npc.Sequence[0].sprite_index];
            }
            int index=Text(npc.Id,"animation")=="idle"?(int)(time*2%npc.Frames.Length):(int)Number(npc.Id,"frame");
            return index<npc.Frames.Length?npc.Frames[index]:original;
        }
        private void SampleNpcs(bool emit,double delta)
        {
            foreach(var npc in npcs.Values)
            {
                bool present=npc.Entity!=null&&npc.Entity.IsAlive;Publish(npc.Id,"present",SceneValue.Boolean(present));
                if(!present)continue;
                if(npc.Frames!=null&&emit&&Flag(npc.Id,"animate")&&scene.Signals.Read(npc.Id+".running").Value.X!=0){
                    double t=scene.Signals.Read(npc.Id+".animationTime").Value.X+delta*Number(npc.Id,"speed");
                    Publish(npc.Id,"animationTime",SceneValue.Number(t));
                }
                Publish(npc.Id,"line",SceneValue.String(npc.Say.GetFullLine()??""));
                Publish(npc.Id,"revealed",SceneValue.Integer((npc.Say.GetLine()??"").Length));
                Publish(npc.Id,"position",SceneValue.Vector(npc.Entity.Position.X,npc.Entity.Position.Y+(npc.Screen-1)*360));
                Publish(npc.Id,"screen",SceneValue.Integer(npc.Screen));
                double pause=Number(npc.Id,"linePause");npc.Pause.Duration=active&&MappingSettings.Enabled&&pause>=0?(float)pause:npc.OriginalPause;
                bool talking=npc.Say.IsRunning();bool old=scene.Signals.Read(npc.Id+".talking").Value.X!=0;
                Publish(npc.Id,"talking",SceneValue.Boolean(talking));
                if(!baseline&&emit&&old&&!talking)Event(npc.Id,"stopped",npc.Screen);
            }
        }
        private static void AfterLineReset(SayLine __instance)
        {
            var owner=Current;if(owner==null)return;var npc=owner.Bind(__instance.game_object);if(npc==null)return;
            owner.Publish(npc.Id,"line",SceneValue.String(__instance.GetFullLine()??""));owner.Publish(npc.Id,"revealed",SceneValue.Integer(0));
            owner.Publish(npc.Id,"talking",SceneValue.Boolean(true));owner.Event(npc.Id,"started",npc.Screen);
        }
        private static void CheckTalk(TouchHitbox __instance,ref BTresult __result)
        {
            var owner=Current;if(owner==null||!MappingSettings.Enabled)return;
            foreach(var npc in owner.npcs.Values)if(npc.Trigger==__instance&&npc.Screen==Camera.CurrentScreenIndex1){
                if(owner.Flag(npc.Id,"interrupt")||owner.scene.Blocks("npc"))__result=BTresult.Failure;
                else if(owner.Flag(npc.Id,"forceTalk"))__result=BTresult.Success;
            }
        }
        private static bool BeforeLine(SayLine __instance,out Npc __state,ref BTresult __result)
        {
            __state=speaking;var owner=Current;speaking=owner==null?null:owner.Bind(__instance.game_object);
            if(speaking==null||!MappingSettings.Enabled||!owner.Flag(speaking.Id,"interrupt"))return true;
            __result=BTresult.Failure;return false;
        }
        private static void EndLineScope(Npc __state){speaking=__state;}
        private static void Speak(JKSound sound)
        {
            var owner=Current;var npc=speaking;if(owner==null||npc==null){sound.PlayOneShot();return;}
            if(owner.Flag(npc.Id,"muted"))return;
            string voice=owner.Text(npc.Id,"voice");if(voice=="")sound.PlayOneShot();else owner.PlayVoice(voice);
        }
        private static void AfterLine(SayLine __instance,BTresult __result)
        {
            var owner=Current;var npc=speaking;if(owner==null||npc==null)return;
            int count=(__instance.GetLine()??"").Length;int previous=(int)owner.scene.Signals.Read(npc.Id+".revealed").Value.X;
            owner.Publish(npc.Id,"revealed",SceneValue.Integer(count));
            if(count>previous)owner.Event(npc.Id,"character",npc.Screen,new SignalSample("index",SceneValue.Integer(count),ObservationQuality.Exact,0));
            if(__result==BTresult.Success){owner.Publish(npc.Id,"talking",SceneValue.Boolean(false));owner.Event(npc.Id,"finished",npc.Screen);}
        }
    }
}
