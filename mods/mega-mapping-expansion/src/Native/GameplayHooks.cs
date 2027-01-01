using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion.Api;
using JKRuntime;
using JKRuntime.Gameplay;
using JumpKing;
using JumpKing.Player;
using JumpKing.Controller;
using Microsoft.Xna.Framework;
using System.Reflection;
using System.Windows.Forms;
using Timer=System.Windows.Forms.Timer;
namespace MegaMappingExpansion.Construction
{
    internal sealed class GameplayHooks:IDisposable
    {
        private readonly SceneProgram scene;
        private readonly PlayerEntity player;
        private readonly Form form;
        private readonly Timer timer=new Timer{Interval=750};
        private string title;
        private bool closing;
        private long held,confirm;
        private Array original,filtered;
        private object menu;
        private string hidden;
        private static readonly Type Pause=typeof(Game1).Assembly.GetType("JumpKing.PauseMenu.PauseManager",true);
        private static readonly FieldInfo MainMenu=Pause.GetField("m_main_menu",OwnedPatches.Members);
        private static readonly FieldInfo MenuItems=MainMenu.FieldType.GetField("m_menu_items",OwnedPatches.Members);
        private static MethodInfo Patch(string name){return typeof(GameplayHooks).GetMethod(name,OwnedPatches.Members);}
        internal static void Prepare(RuntimeScope resources)
        {
            PreparedNativeHooks.Acquire("mega-mapping-expansion.gameplay",resources,h=>{
                foreach(string kind in new[]{"FailState","JumpState","IsOnGround"})h.Add(typeof(Game1).Assembly.GetType("JumpKing.Player."+kind,true).GetMethod("HandleSounds",OwnedPatches.Members),prefix:Patch("PlayerSound"));
                h.Add(typeof(EntityComponent.EntityManager).GetMethod("Update",OwnedPatches.Members),prefix:Patch("WorldStep"));
                h.Add(typeof(BodyComp).GetMethod("Update",OwnedPatches.Members),prefix:Patch("PhysicsStep"));
                h.Add(typeof(Game1).Assembly.GetType("JumpKing.PauseMenu.BT.Actions.Possessions.ToggleItemEquip",true).GetMethod("MyRun",OwnedPatches.Members),prefix:Patch("Equip"));
                h.Add(typeof(Game1).Assembly.GetType("JumpKing.MiscEntities.OldMan.SayLine",true).GetMethod("MyRun",OwnedPatches.Members),prefix:Patch("Talk"));
                h.Add(typeof(Game1).Assembly.GetType("JumpKing.GameManager.MultiEnding.GameEnding+SkipCredits",true).GetMethod("MyRun",OwnedPatches.Members),prefix:Patch("Credits"));
                h.Add(Pause.GetMethod("UpdatePause",OwnedPatches.Members),prefix:Patch("Manual"));
                h.Add(Pause.GetMethod("PauseUpdate",OwnedPatches.Members),prefix:Patch("FilterMenu"));
                h.ReplaceCalls(typeof(JumpKing.GameManager.GameLoop).GetMethod("MyRun",OwnedPatches.Members),typeof(Game).GetProperty("IsActive").GetGetMethod(),Patch("Focused"),1);
                var game=typeof(Game1).Assembly;
                foreach(string action in new[]{"Restart","ExitToMainMenu"})h.Add(game.GetType("JumpKing.PauseMenu.BT.Actions."+action,true).GetMethod("MyRun",OwnedPatches.Members),prefix:Patch(action));
                h.Add(typeof(ControllerManager).GetMethod("GetPressedPadState",OwnedPatches.Members),postfix:Patch("Pressed"));
                h.Add(typeof(ControllerManager).GetMethod("GetPadState",OwnedPatches.Members),postfix:Patch("Pad"));
                foreach(string name in new[]{"GetState","GetPressedState"})h.Add(typeof(InputComponent).GetMethod(name,OwnedPatches.Members),postfix:Patch("Input"));
                h.Add(typeof(PlayerEntity).GetMethod("SetDirection",OwnedPatches.Members),prefix:Patch("Face"));
                h.Add(game.GetType("JumpKing.MiscSystems.LocationText.LocationFadeText",true).GetMethod("ForegroundDraw",OwnedPatches.Members),prefix:Patch("Area"));
            });
        }
        private static GameplayHooks Active
        {
            get{var s=NativeScene.Current;return s==null||!s.Active||s.Program.Emergency?null:s.Gameplay;}
        }
        internal static bool Block(string key){var g=Active;return g!=null&&g.scene.Blocks(key);}
        private static bool PlayerSound(){return !Block("sounds");}
        private static bool Credits(ref BehaviorTree.BTresult __result)
        {
            var g=Active;if(g==null)return true;
            if(g.scene.Policy("skip")=="force"){__result=BehaviorTree.BTresult.Success;return false;}
            if(!g.scene.Blocks("skip"))return true;
            __result=BehaviorTree.BTresult.Running;return false;
        }
        private static bool Equip(){return !Block("equipment");}
        private static bool Talk(){return !Block("npc");}
        private static bool WorldStep(ref float __0)
        {
            var g=Active;if(g==null)return true;
            double rate=g.scene.Rate("worldSpeed");__0*=(float)rate;return rate>0;
        }
        private static bool PhysicsStep(ref float __0)
        {
            var g=Active;if(g==null)return true;
            double rate=g.scene.Rate("physicsSpeed");__0*=(float)rate;return rate>0;
        }
        private static bool Manual(){return NativePause.IsPaused||!Block("pause");}
        private static bool Focused(Game game){return game.IsActive||Block("autoPause");}
        private static bool Restart(){return !Block("restart");}
        private static bool ExitToMainMenu(){return !Block("exitToMenu");}
        private static bool Area(){return !Block("areaName");}
        private static void Pressed(ref PadState __result){Pad(ref __result);}
        private static void Pad(ref PadState __result)
        {
            if(Block("restart"))__result.restart=false;
            if(Block("equipment"))__result.snake=__result.boots=false;
        }
        private static void Input(ref InputComponent.State __result)
        {
            var g=Active;if(g==null)return;
            FilterInput(g.scene,ref __result);
        }
        internal static void FilterInput(SceneProgram p,ref InputComponent.State input)
        {
            if(p.Policy("invert")=="enabled"){bool l=input.left;input.left=input.right;input.right=l;}
            if(p.Blocks("jump"))input.jump=false;
            if(p.Blocks("movement"))input.left=input.right=false;
            if(p.Blocks("left"))input.left=false;if(p.Blocks("right"))input.right=false;
            string walk=p.Policy("walk");
            if(walk=="left"||walk=="right"){input.left=walk=="left";input.right=!input.left;}
        }
        private static void Face(ref int __0)
        {
            var g=Active;if(g==null)return;string facing=g.scene.Policy("facing");
            if(facing=="left"||facing=="right")__0=facing=="left"?-1:1;
        }
        private static void FilterMenu(object __instance)
        {
            var g=Active;if(g==null)return;
            object selector=MainMenu.GetValue(__instance);if(selector==null)return;
            string hide=g.scene.Policy("hideMenu");
            if(g.hidden==hide&&g.menu==selector&&MenuItems.GetValue(selector)==g.filtered)return;
            g.RestoreMenu();if(hide=="")return;
            var all=(Array)MenuItems.GetValue(selector);if(all==null)return;
            var omit=new HashSet<int>(hide.Split(',').Where(x=>x!="").Select(x=>int.Parse(x)));
            var kept=all.Cast<object>().Where((item,i)=>!omit.Contains(i+1)).ToArray();if(kept.Length==0)return;
            g.menu=selector;g.hidden=hide;g.original=all;g.filtered=Array.CreateInstance(all.GetType().GetElementType(),kept.Length);
            Array.Copy(kept,g.filtered,kept.Length);MenuItems.SetValue(selector,g.filtered);
            selector.GetType().GetField("_index",OwnedPatches.Members).SetValue(selector,0);
        }
        private void RestoreMenu()
        {
            if(menu!=null&&MenuItems.GetValue(menu)==filtered)MenuItems.SetValue(menu,original);
            menu=null;hidden=null;filtered=null;original=null;
        }
        internal GameplayHooks(SceneProgram p,PlayerEntity king)
        {
            scene=p;player=king;form=Control.FromHandle(Game1.instance.Window.Handle) as Form;
            if(form!=null){form.FormClosing+=Close;timer.Tick+=Finish;}
        }
        private static long Now(){return (long)(System.Diagnostics.Stopwatch.GetTimestamp()*1000.0/System.Diagnostics.Stopwatch.Frequency);}
        internal static bool Intercept(string mode,bool second,bool user)
        {return user&&!second&&(mode=="confirm"||mode=="defer");}
        private void Close(object sender,FormClosingEventArgs e)
        {
            if(Active!=this||e.Cancel||closing)return;
            string mode=scene.Policy("closeRequest");
            if(!Intercept(mode,timer.Enabled||confirm>Now(),e.CloseReason==CloseReason.UserClosing))return;
            e.Cancel=true;
            if(mode=="defer"){timer.Start();return;}
            confirm=Now()+4000;title=form.Text;form.Text="Close again within four seconds to quit";
        }
        private void Finish(object sender,EventArgs e){timer.Stop();closing=true;form.Close();}
        internal void Update(bool enabled)
        {
            long now=Now();
            if(confirm!=0&&now>=confirm){if(form!=null)form.Text=title;confirm=0;}
            if(!enabled||scene.Emergency){RestoreMenu();held=0;return;}
            if(!Microsoft.Xna.Framework.Input.Keyboard.GetState().IsKeyDown(Microsoft.Xna.Framework.Input.Keys.Escape))held=0;
            else if(held==0){held=now;scene.SkipScenes(false);}
            else if(now-held>=3000&&scene.PolicySources.Any()){
                scene.Emergency=true;RestoreMenu();Pause.GetMethod("SetPause",OwnedPatches.Members).Invoke(null,new object[]{true});return;
            }
            if(scene.Policy("facing")=="left"||scene.Policy("facing")=="right")player.SetDirection(1);
        }
        public void Dispose()
        {
            RestoreMenu();timer.Dispose();
            if(form!=null){form.FormClosing-=Close;if(confirm!=0&&!form.IsDisposed)form.Text=title;}
        }
    }
}
