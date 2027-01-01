using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using EntityComponent;
using JKRuntime;
using JumpKing;
using JumpKing.Level;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class NativeControllers
    {
        internal sealed class PlacedProp
        {
            internal string Id;
            internal Sprite[] Frames;
            internal Vector2 Position;
            internal int Screen,StripPosition,Ordinal;
            internal bool Flipped,Scrolling,Vertical;
            internal object Entity;
            internal PlacedProp Next;
            internal double Rate;
        }
        private readonly Dictionary<string,PlacedProp> placed=new Dictionary<string,PlacedProp>();
        private readonly Dictionary<string,PlacedProp> scrolling=new Dictionary<string,PlacedProp>();
        private readonly Dictionary<string,Vector2> wallPositions=new Dictionary<string,Vector2>();
        private readonly Dictionary<object,string> controlled=new Dictionary<object,string>();
        private readonly Dictionary<string,Sprite> wallSprites=new Dictionary<string,Sprite>();
        private static readonly Type PropEntity=typeof(Game1).Assembly.GetType("JumpKing.Props.LoopingProp"),
            WallEntity=typeof(Game1).Assembly.GetType("JumpKing.Props.RaymanWall.RaymanWallEntity"),
            ScrollLayer=typeof(Game1).Assembly.GetType("JumpKing.Level.ScrollingBackground+Layer");
        private static object Member(object instance,string name)
        {
            var field=instance.GetType().GetField(name,OwnedPatches.Members);
            if(field==null)throw new NotSupportedException(instance.GetType().Name+"."+name+" is missing");
            return field.GetValue(instance);
        }
        private readonly Dictionary<object,PlacedProp> copies=new Dictionary<object,PlacedProp>();
        private bool Pick(string id,int match)
        {
            int index=(int)Number(id,"index");
            return index==0||match==index;
        }
        private void Append(Dictionary<string,PlacedProp> map,PlacedProp value)
        {
            PlacedProp p;
            if(!map.TryGetValue(value.Id,out p)){map.Add(value.Id,value);return;}
            if(!Flag(value.Id,"all"))throw new InvalidDataException(value.Id+": ambiguous placement. Specify position, index or all");
            while(p.Next!=null)p=p.Next;
            p.Next=value;
        }
        private IEnumerable<PlacedProp> Props()
        {
            foreach(var head in placed.Values)for(var p=head;p!=null;p=p.Next)yield return p;
        }
        private void PrepareScenery()
        {
            var scroll=Ids("scrollingImage");
            foreach(string id in Ids("prop")){
                int screen=(int)Number(id,"screen");string type=Text(id,"type");
                var props=Game1.instance.contentManager.props;
                var at=scene.Properties.Read(id,"position");int matches=0;
                var counts=new Dictionary<Vector2,int>();
                if(props.PropScreens.ContainsKey("prop"+screen))
                    foreach(var data in props.PropScreens["prop"+screen].Props){
                        if(data.type!=type||Flag(id,"matchPosition")&&(data.Position.X!=at.X||data.Position.Y!=at.Y))continue;
                        var pos=new Vector2(data.Position.X,data.Position.Y-(screen-1)*360);
                        int ordinal;counts.TryGetValue(pos,out ordinal);counts[pos]=ordinal+1;
                        if(!Pick(id,++matches))continue;
                        foreach(var p in Props())if(p.Id!=id&&p.Position==pos&&p.Ordinal==ordinal&&p.Screen==screen&&Text(p.Id,"type")==type)
                            throw new InvalidDataException(id+": ambiguous or duplicate prop. Specify a unique position");
                        Append(placed,new PlacedProp{Id=id,Frames=props.PropSprites[type],Position=pos,Ordinal=ordinal,Screen=screen,Flipped=data.flipped});
                    }
                if(!placed.ContainsKey(id))throw new InvalidDataException(id+": no "+type+" prop on screen "+screen);
            }
            InstallSceneryHooks(resources,placed.Count>0,walls.Length>0,scroll.Length>0);
        }
        internal static void InstallSceneryHooks(RuntimeScope resources,bool props,bool walls,bool scroll)
        {
            if(props)PreparedNativeHooks.Acquire("mega-mapping-expansion.props",resources,delegate(OwnedPatches hooks){
                hooks.Add(PropEntity.GetMethod("Draw",OwnedPatches.Members),prefix:Callback("BeforePropDraw"));
            });
            if(walls)PreparedNativeHooks.Acquire("mega-mapping-expansion.walls",resources,delegate(OwnedPatches hooks){
                hooks.Add(WallEntity.GetMethod("Draw",OwnedPatches.Members),prefix:Callback("BeforeWallDraw"));
                hooks.Add(WallEntity.GetMethod("PlaySFX",OwnedPatches.Members),prefix:Callback("BeforeWallSound"));
            });
            if(scroll)PreparedNativeHooks.Acquire("mega-mapping-expansion.scroll",resources,delegate(OwnedPatches hooks){
                hooks.Add(ScrollLayer.GetMethod("Draw",OwnedPatches.Members),prefix:Callback("BeforeScrollDraw"));
            });
        }
        internal static IEnumerable<string> Discover(int screen)
        {
            var props=Game1.instance.contentManager.props;
            if(props.PropScreens.ContainsKey("prop"+screen))
                foreach(var p in props.PropScreens["prop"+screen].Props)
                    yield return "Prop   "+p.type+"   "+p.Position.X+","+p.Position.Y+"   "+props.PropSprites[p.type].Length+" frames";
            if(props.RaymanScreens.ContainsKey("hidden_wall"+screen))
                foreach(var w in props.RaymanScreens["hidden_wall"+screen].walls)
                    yield return "Wall   "+w.texture_name+"   "+w.Position.X+","+w.Position.Y;
            var screens=(Array)typeof(LevelManager).GetField("m_screens",OwnedPatches.Members).GetValue(null);
            if(screen<1||screen>screens.Length)yield break;
            var bg=Member(Member(screens.GetValue(screen-1),"m_graphics"),"scrolling_background");
            if(bg!=null)foreach(var layer in (Array)Member(bg,"m_layers")){
                var data=Member(layer,"m_layer_data");
                yield return "ScrollingImage   "+Member(data,"texture")+"   "+Member(data,"position")+"   "+Member(data,"direction")+"   "+Member(data,"layer_mode");
            }
        }
        private void BindScenery()
        {
            controlled.Clear();wallSprites.Clear();scrolling.Clear();copies.Clear();
            foreach(var p in Props())p.Entity=null;
            foreach(string id in Ids("scrollingImage")){
                int screen=(int)Number(id,"screen");
                var screens=(Array)typeof(LevelManager).GetField("m_screens",OwnedPatches.Members).GetValue(null);
                var bg=screen>screens.Length?null:Member(Member(screens.GetValue(screen-1),"m_graphics"),"scrolling_background");
                int matches=0;
                if(bg!=null)foreach(var layer in (Array)Member(bg,"m_layers")){
                    if((string)Member(Member(layer,"m_layer_data"),"texture")!=Text(id,"texture"))continue;
                    if(Flag(id,"matchPosition")&&(int)Member(layer,"position")!=Number(id,"position"))continue;
                    if(!Pick(id,++matches))continue;
                    if(controlled.ContainsKey(layer))throw new InvalidDataException(id+": duplicate scrolling image");
                    var frames=(Sprite[])Member(layer,"m_sprites");
                    bool vertical=Convert.ToInt32(Member(layer,"direction"))==1;
                    double rate=(double)(float)Member(bg,"m_scroll_speed")*(float)Member(layer,"scroll_multiplier");
                    var times=(float[])Member(layer,"m_frames");
                    if(!scrolling.ContainsKey(id))scene.AttachScroll(id,times,frames.Length,rate,vertical);
                    else if(!System.Linq.Enumerable.SequenceEqual(times,(float[])Member(scrolling[id].Entity,"m_frames")))
                        throw new InvalidDataException(id+": all needs matching animations");
                    var p=new PlacedProp{Id=id,Frames=frames,Screen=screen,Entity=layer,Scrolling=true,Rate=rate,
                        Vertical=vertical,StripPosition=(int)Member(layer,"position")};
                    Append(scrolling,p);controlled.Add(layer,id);copies.Add(layer,p);
                }
                if(!scrolling.ContainsKey(id))throw new InvalidDataException(id+": no such scrolling image on screen "+screen);
            }
            var occurrences=new Dictionary<Tuple<Sprite[],Vector2,int>,int>();
            if((placed.Count>0||walls.Length>0)&&EntityManager.instance!=null)
                foreach(var entity in EntityManager.instance.Entities){
                    if(PropEntity.IsInstanceOfType(entity)){
                        var key=Tuple.Create((Sprite[])Member(entity,"m_sprites"),(Vector2)Member(entity,"m_position"),(int)Member(entity,"m_screen")+1);
                        int ordinal;occurrences.TryGetValue(key,out ordinal);occurrences[key]=ordinal+1;
                        foreach(var p in Props()){
                            if(p.Ordinal!=ordinal||p.Frames!=key.Item1||p.Position!=key.Item2||p.Screen!=key.Item3)continue;
                            scene.AttachSequence(p.Id,(float[])Member(entity,"m_frames"),p.Frames.Length);
                            p.Entity=entity;controlled.Add(entity,p.Id);copies.Add(entity,p);break;
                        }
                    }else if(WallEntity.IsInstanceOfType(entity)){
                        foreach(string id in walls){
                            if(wallPositions[id]!=(Vector2)Member(entity,"m_position")||Text(id,"texture")!=(string)Member(Member(entity,"m_data"),"texture_name"))continue;
                            if(controlled.ContainsKey(entity))throw new InvalidDataException(id+": wall already controlled");
                            controlled.Add(entity,id);wallSprites.Add(id,(Sprite)Member(entity,"m_sprite"));
                        }
                    }
                }
            foreach(var p in Props())if(p.Entity==null)throw new InvalidDataException(p.Id+": matching prop wasn't spawned");
            foreach(string id in walls)if(Text(id,"mode")!="native"&&!wallSprites.ContainsKey(id))throw new InvalidDataException(id+": matching wall wasn't spawned");
        }
        private static NativeControllers Owner(object instance,out string id)
        {
            id=null;var c=Current;
            return c!=null&&MappingSettings.Enabled&&c.controlled.TryGetValue(instance,out id)?c:null;
        }
        private static bool BeforeScrollDraw(object __instance)
        {
            string id;var c=Owner(__instance,out id);if(c==null)return true;
            if(c.NativeLayer(id))c.DrawProp(c.copies[__instance]);
            return false;
        }
        private static bool BeforeWallSound(object __instance)
        {string id;var c=Owner(__instance,out id);return c==null||!c.Flag(id,"muted");}
        private static bool BeforeWallDraw(object __instance)
        {
            string id;var c=Owner(__instance,out id);
            if(c==null||c.NativeWall(id))return true;
            c.DrawWall(id);return false;
        }
        private void DrawWall(string id)
        {
            Sprite sprite;if(!wallSprites.TryGetValue(id,out sprite))return;
            WallPixels pixels;if(wallPixels.TryGetValue(id,out pixels)&&pixels.Ready){Game1.spriteBatch.Draw(pixels.Texture,Camera.TransformVector2(wallPositions[id])-pixels.Origin,Color.White);return;}
            var old=sprite.GetColor();
            try{sprite.SetAlpha((float)scene.Signals.Read(id+".alpha").Value.X);sprite.Draw(Camera.TransformVector2(wallPositions[id]));}
            finally{sprite.SetColor(old);}
        }
        private void TickScenery(double dt,bool enabled,bool paused)
        {
            if(!enabled||paused)return;
            if(JKRuntime.World.WorldControl.Following){TickLocalWalls(dt);return;}
            foreach(var p in placed.Values){
                var offset=scene.Properties.Read(p.Id,"offset");
                Publish(p.Id,"position",SceneValue.Vector(p.Position.X+offset.X,p.Position.Y+360*(p.Screen-1)+offset.Y));
                Publish(p.Id,"screen",SceneValue.Integer(p.Screen));
            }
            foreach(string id in walls){
                string mode=Text(id,"mode");
                UpdateCollision(id);
                if(NativeWall(id)){
                    Publish(id,"opened",scene.Signals.Read(id+".touching").Value);continue;
                }
                if(Flag(id,"frozen"))continue;
                bool opened=scene.Signals.Read(id+".opened").Value.X!=0;
                bool touch=scene.Signals.Read(id+".touching").Value.X!=0;
                bool reveal=Flag(id,"revealed");
                if(mode=="automatic")reveal=touch;
                if(mode=="conditional")reveal&=touch;
                if(mode=="permanentReveal")reveal|=touch||opened;
                if(mode=="proximity"){
                    var player=scene.Signals.Read("player.center").Value;
                    var point=wallPositions[id];double x=player.X-point.X,y=player.Y-point.Y-360*(scene.Signals.Read("player.screen").Value.X-1),r=Number(id,"radius");
                    Sprite sprite;if(wallSprites.TryGetValue(id,out sprite)){
                        x-=Math.Max(0,Math.Min(sprite.source.Width,x));y-=Math.Max(0,Math.Min(sprite.source.Height,y));
                    }
                    reveal=x*x+y*y<=r*r;
                }
                UpdateWall(id,dt,opened,reveal,false);
            }
        }
        private static Vector2 ScrollPoint(PlacedProp p,double pixels,out Vector2 repeat)
        {
            // the game pads short strips on both sides and truncates before adding the wrap
            Rectangle source=p.Frames[0].source;
            int span=p.Vertical?360:480;
            int padding=(span-(p.Vertical?source.Height:source.Width))/2;
            int start=(int)(pixels-span)+2*padding;
            repeat=p.Vertical?new Vector2(0,span):new Vector2(span,0);
            return p.Vertical?new Vector2(p.StripPosition-source.Width,start):new Vector2(start,p.StripPosition-source.Height);
        }
        internal static PlacedProp FirstCopy(SceneProgram program,string id)
        {
            var c=Current;PlacedProp p;
            return c!=null&&c.scene==program&&(c.placed.TryGetValue(id,out p)||c.scrolling.TryGetValue(id,out p))?p:null;
        }
        internal static bool PropVisual(SceneProgram program,PlacedProp p,out Sprite sprite,out ComponentPose pose,out Color color,out Vector2 repeat)
        {
            sprite=null;pose=ComponentPose.Identity;color=Color.White;repeat=Vector2.Zero;var c=Current;string id=p.Id;
            if(!program.PlaybackVisible(id)||c==null||c.scene!=program||p.Entity==null||!c.Flag(id,"visible"))return false;
            sprite=p.Frames[(int)program.Signals.Read(id+".frame").Value.X%p.Frames.Length];
            var offset=program.Properties.Read(id,"offset");var scale=program.Properties.Read(id,"scale");var tint=program.Properties.Read(id,"tint");
            double travel=p.Scrolling?program.Signals.Read(id+".travel").Value.X*p.Rate:0;
            int span=p.Vertical?360:480;travel%=span;if(travel<0)travel+=span;
            var point=p.Scrolling?ScrollPoint(p,travel,out repeat):Camera.TransformVector2(p.Position);
            pose.Screen=p.Screen;pose.X=point.X+offset.X;pose.Y=point.Y+offset.Y;
            pose.ScaleX=scale.X*(((p.Flipped&&c.Flag(id,"flipNative"))^c.Flag(id,"flipX"))?-1:1);pose.ScaleY=scale.Y*(c.Flag(id,"flipY")?-1:1);
            pose.Rotation=c.Number(id,"rotation");
            color=new Color((float)tint.X,(float)tint.Y,(float)tint.Z,1f)*(float)(tint.W*c.Number(id,"opacity"));
            return true;
        }
        internal static bool DrawSelected(string selection,int screen)
        {
            var c=Current;
            if(SceneProgram.TargetToken(selection)){
                if(c!=null)c.DrawTarget(selection,screen);
                return true;
            }
            if(selection.StartsWith("prop:",StringComparison.Ordinal)||selection.StartsWith("propType:",StringComparison.Ordinal)||selection=="native.props"){
                if(c!=null)foreach(var p in c.placed.Values)
                    if(p.Screen==screen&&(selection=="native.props"||selection=="prop:"+p.Id||selection=="propType:"+c.Text(p.Id,"type")))for(var copy=p;copy!=null;copy=copy.Next)c.DrawProp(copy);
                return true;
            }
            if(selection.StartsWith("wall:",StringComparison.Ordinal)||selection=="native.hiddenWalls"){
                if(c!=null)foreach(var pair in c.controlled){
                    if(!WallEntity.IsInstanceOfType(pair.Key)||selection!="native.hiddenWalls"&&selection!="wall:"+pair.Value)continue;
                    if(c.wallScreens[pair.Value]!=screen)continue;
                    if(c.NativeWall(pair.Value))((Entity)pair.Key).Draw();else c.DrawWall(pair.Value);
                }
                return true;
            }
            if(selection.StartsWith("actor:npc.",StringComparison.Ordinal)){
                if(c!=null)foreach(var npc in c.npcs.Values){
                    if("actor:npc."+npc.Id!=selection||npc.Screen!=screen||npc.Entity==null||!npc.Entity.IsAlive)continue;
                    NpcDrawState state;BeforeNpcDraw(npc.Entity,out state);
                    try{npc.Entity.sprite.Draw(Camera.TransformVector2(npc.Entity.Position));}finally{AfterNpcDraw(state);}
                }
                return true;
            }
            return false;
        }
        private static bool BeforePropDraw(object __instance)
        {
            string id;var c=Owner(__instance,out id);if(c==null)return true;
            if(c.NativeLayer(id)&&Camera.CurrentScreenIndex1==c.placed[id].Screen)c.DrawProp(c.copies[__instance]);
            return false;
        }
        private bool NativeLayer(string id)
        {
            return Text(id,"layer")=="native"&&!Flag(id,"captureOnly")&&!Flag(id,"ignoreCamera")&&!Flag(id,"ignoreLighting")&&!Flag(id,"ignoreDarkness");
        }
        private void DrawProp(PlacedProp copy)
        {
            var active=NativeScene.Current;
            if(active!=null&&active.Renderer!=null&&(Text(copy.Id,"blend")!="normal"||Text(copy.Id,"clip")!=""||Text(copy.Id,"mask")!=""||Text(copy.Id,"clipRect")!="")){
                active.Renderer.NativeCopy(copy);return;
            }
            Sprite s;ComponentPose pose;Color color;Vector2 repeat;
            if(PropVisual(scene,copy,out s,out pose,out color,out repeat)){
                var origin=new Vector2(s.source.Width*s.center.X,s.source.Height*s.center.Y);
                var effects=(pose.ScaleX<0?SpriteEffects.FlipHorizontally:0)|(pose.ScaleY<0?SpriteEffects.FlipVertically:0);
                var scale=new Vector2((float)Math.Abs(pose.ScaleX),(float)Math.Abs(pose.ScaleY));
                var point=new Vector2((float)pose.X,(float)pose.Y);
                float rotation=MathHelper.ToRadians((float)pose.Rotation);
                Game1.spriteBatch.Draw(s.texture,point,s.source,color,rotation,origin,scale,effects,0);
                if(repeat!=Vector2.Zero)Game1.spriteBatch.Draw(s.texture,point+repeat,s.source,color,rotation,origin,scale,effects,0);
            }
        }
    }
    internal sealed partial class NativeRenderer
    {
        internal Action<int> PropCommand(CompiledComponent component)
        {
            return delegate(int screen){
                for(var copy=NativeControllers.FirstCopy(scene,component.Id);copy!=null;copy=copy.Next)DrawCopy(copy,screen);
            };
        }
        private void DrawCopy(NativeControllers.PlacedProp copy,int screen)
        {
                Sprite s;ComponentPose pose;Color color;Vector2 repeat;
                if(!NativeControllers.PropVisual(scene,copy,out s,out pose,out color,out repeat)||pose.Screen!=screen)return;
                double x=pose.ScaleX<0?1-s.center.X:s.center.X,y=pose.ScaleY<0?1-s.center.Y:s.center.Y;
                var corner=SceneValue.Vector(-s.source.Width*x,-s.source.Height*y);
                var size=SceneValue.Vector(s.source.Width,s.source.Height);
                DrawQuad(s.texture,s.source,pose,corner,size,color,"",null);
                if(repeat!=Vector2.Zero){
                    pose.X+=repeat.X;pose.Y+=repeat.Y;
                    DrawQuad(s.texture,s.source,pose,corner,size,color,"",null);
                }
        }
    }
}
