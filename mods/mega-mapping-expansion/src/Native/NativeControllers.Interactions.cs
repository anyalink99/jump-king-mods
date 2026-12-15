using System;
using System.Collections.Generic;
using JKRuntime;
using JumpKing;
using JumpKing.Level;
using JumpKing.MiscEntities.WorldItems;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class NativeControllers
    {
        private readonly Dictionary<int,string> weather=new Dictionary<int,string>();
        private void PrepareInteractions()
        {
            PrepareLayers();
            foreach(var id in Ids("weather")){
                int screen=(int)Number(id,"screen");
                if(weather.ContainsKey(screen))throw new System.IO.InvalidDataException(id+": duplicate weather control");
                weather.Add(screen,id);
            }
            if(weather.Count>0)PreparedNativeHooks.Acquire("mega-mapping-expansion.wind",resources,InstallWind);
            InstallInteractionHooks(resources,items.Length>0||scene.HasPolicies,weather.Count>0);
        }
        internal static void InstallInteractionHooks(RuntimeScope resources,bool items,bool weather)
        {
            if(items)PreparedNativeHooks.Acquire("mega-mapping-expansion.pickups",resources,delegate(OwnedPatches hooks){
                var assembly=typeof(Game1).Assembly;
                var item=assembly.GetType("JumpKing.MiscEntities.WorldItems.WorldItemComp",true);
                var entity=assembly.GetType("JumpKing.MiscEntities.WorldItems.Entities.BasicWorldItemEntity",true);
                // skipping OnPickup alone still disables the native component on contact
                hooks.Add(item.GetMethod("Update",OwnedPatches.Members),prefix:Callback("AllowContact"));
                var draw=entity.GetMethod("Draw",OwnedPatches.Members);
                hooks.Add(draw,prefix:Callback("AllowItemDraw"),finalizer:Callback("FinishItem"));
                hooks.ReplaceCalls(draw,typeof(Sprite).GetMethod("Draw",new[]{typeof(Vector2),typeof(SpriteEffects)}),Callback("DrawItem"),1);
            });
            if(weather)PreparedNativeHooks.Acquire("mega-mapping-expansion.weather",resources,delegate(OwnedPatches hooks){
                hooks.Add(typeof(LevelScreen).GetMethod("DrawWeather",OwnedPatches.Members),prefix:Callback("BeginWeather"),finalizer:Callback("FinishWeather"));
                var draw=typeof(SpriteBatch).GetMethod("Draw",new[]{typeof(Texture2D),typeof(Rectangle),typeof(Color)});
                hooks.ReplaceCalls(typeof(MaskShader).GetMethod("Draw",OwnedPatches.Members,null,new[]{typeof(Texture2D),typeof(Texture2D)},null),draw,Callback("PaintWeather"),1);
            });
        }
        internal static void InstallWind(OwnedPatches hooks)
        {
            hooks.Add(typeof(WindManager).GetProperty("CurrentVelocity",OwnedPatches.Members).GetGetMethod(true),postfix:Callback("ApplyWind"));
        }
        private bool TryWeather(int screen,out string id)
        {return weather.TryGetValue(screen,out id)||weather.TryGetValue(0,out id);}
        private static void ApplyWind(ref float __result)
        {
            var c=Current;string id;
            if(c!=null&&MappingSettings.Enabled&&c.TryWeather(Camera.CurrentScreenIndex1,out id)&&c.Flag(id,"physics")&&c.Flag(id,"overrideWind"))
                __result=(float)c.Number(id,"wind");
        }
        internal static double ParticleWind(int screen,double native)
        {
            var c=Current;string id;
            return c!=null&&MappingSettings.Enabled&&c.TryWeather(screen,out id)&&c.Flag(id,"overrideWind")?c.Number(id,"wind"):native;
        }
        [ThreadStatic] private static float? weatherAlpha;
        private static bool BeginWeather(out float? __state)
        {
            __state=weatherAlpha;
            var c=Current;string id;
            weatherAlpha=c!=null&&MappingSettings.Enabled&&c.TryWeather(Camera.CurrentScreenIndex1,out id)?(float?)c.Number(id,"opacity"):null;
            return weatherAlpha!=0&&ShowWeather();
        }
        private static void FinishWeather(float? __state){weatherAlpha=__state;}
        private static void PaintWeather(SpriteBatch batch,Texture2D texture,Rectangle rect,Color color)
        {batch.Draw(texture,rect,weatherAlpha.HasValue?color*weatherAlpha.Value:color);}
        internal static bool ShowWeather()
        {
            var c=Current;string id;
            return c==null||!MappingSettings.Enabled||!c.TryWeather(Camera.CurrentScreenIndex1,out id)||c.Flag(id,"visible");
        }
        [ThreadStatic] private static string itemDraw;
        private readonly HashSet<WorldItemState> touchingItems=new HashSet<WorldItemState>();
        private static string SelectedItem(WorldItemState state)
        {
            var c=Current;if(c!=null&&MappingSettings.Enabled)foreach(string id in c.items)
                if(c.itemTypes[id]==state.item&&(c.Number(id,"screen")==0||c.Number(id,"screen")==Camera.CurrentScreenIndex1))return id;
            return null;
        }
        private static bool AllowItemDraw(WorldItemState ___m_state,out string __state)
        {__state=itemDraw;itemDraw=SelectedItem(___m_state);return ItemFlag(___m_state,"visible");}
        private static void FinishItem(string __state){itemDraw=__state;}
        private static void DrawItem(Sprite sprite,Vector2 point,SpriteEffects effects)
        {
            var c=Current;
            if(itemDraw!=null&&c!=null){
                var pos=c.scene.Properties.Read(itemDraw,"offset");point+=new Vector2((float)pos.X,(float)pos.Y);
                var tint=c.scene.Properties.Read(itemDraw,"tint");
                if(tint.X!=1||tint.Y!=1||tint.Z!=1||tint.W!=1){
                    sprite=Sprite.CreateSpriteWithCenter(sprite.texture,sprite.source,sprite.center);
                    sprite.SetColor(new Color((float)tint.X,(float)tint.Y,(float)tint.Z,1f)*(float)tint.W);
                }
            }
            sprite.Draw(point,effects);
        }
        private static bool AllowContact(WorldItemState ___m_state,Rectangle ___m_hitbox)
        {
            var c=Current;string id=SelectedItem(___m_state);
            if(id!=null&&c.Viewer!=null){
                if(!___m_hitbox.Intersects(c.Viewer.m_body.GetHitbox()))c.touchingItems.Remove(___m_state);
                else if(c.touchingItems.Add(___m_state))c.Event(id,"attempt",Camera.CurrentScreenIndex1);
            }
            return !GameplayHooks.Block("pickups")&&ItemFlag(___m_state,"pickupEnabled");
        }
        private static bool ItemFlag(WorldItemState state,string field)
        {
            var c=Current;if(c==null||!MappingSettings.Enabled)return true;
            foreach(string id in c.items){
                if(c.itemTypes[id]!=state.item||c.Number(id,"screen")!=0&&c.Number(id,"screen")!=Camera.CurrentScreenIndex1)continue;
                if(!c.Flag(id,field))return false;
            }
            return true;
        }
        internal static void InstallFacing(OwnedPatches hooks)
        {
            foreach(var type in new[]{OldMan,Merchant})
                hooks.ReplaceCalls(type.GetMethod("Draw",OwnedPatches.Members),typeof(Sprite).GetMethod("Draw",new[]{typeof(Vector2),typeof(SpriteEffects)}),Callback("DrawFacing"),1);
        }
        private static void DrawFacing(Sprite sprite,Vector2 point,SpriteEffects effects)
        {
            var c=Current;
            if(c!=null&&MappingSettings.Enabled)foreach(var npc in c.npcs.Values){
                if(npc.DrawSprite!=sprite||npc.Drawing==0)continue;
                string facing=c.Text(npc.Id,"facing");
                if(facing=="native")break;
                bool left=facing=="left"||facing=="player"&&c.scene.Signals.Read("player.center").Value.X<point.X;
                effects=left?SpriteEffects.FlipHorizontally:SpriteEffects.None;
                break;
            }
            sprite.Draw(point,effects);
        }
    }
}
