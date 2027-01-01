using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using EntityComponent;
using JKRuntime;
using JumpKing;
using JumpKing.Level;
using JumpKing.MiscEntities.WorldItems;
using Microsoft.Xna.Framework;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class SceneProgram
    {
        internal readonly SortedSet<string> TargetNames=new SortedSet<string>(StringComparer.Ordinal);
        internal static bool TargetToken(string key)
        {
            return key!=null&&(key.StartsWith("platform:",StringComparison.Ordinal)||key.StartsWith("material:",StringComparison.Ordinal)||
                key.StartsWith("collision:",StringComparison.Ordinal)||key.StartsWith("item:",StringComparison.Ordinal));
        }
        internal void ValidateTarget(string token)
        {
            string key=token.Substring(token.IndexOf(':')+1);
            if(string.IsNullOrWhiteSpace(key))throw new InvalidDataException("Empty scene selector "+token);
            if(token.StartsWith("item:")&&(!Components.ContainsKey(key)||Components[key].Descriptor.Kind!="item"))
                throw new InvalidDataException("Unknown item selector "+token);
        }
        private void DeclareTargets(SceneDocument definition)
        {
            foreach(var emitter in Components.Values.Where(c=>c.Descriptor.Kind=="emitter")){
                string surface=Word(emitter.Id,"landOn");
                if(surface=="")continue;
                if(!TargetToken(surface))throw new InvalidDataException(emitter.Id+": landOn needs a collision, material, platform or item selector");
                ValidateTarget(surface);
            }
            var attachedTargets=Components.Values.Where(c=>c.Descriptor.Kind=="transform").Select(c=>Word(c.Id,"attachment")).Where(TargetToken).Select(key=>key+".position");
            foreach(string source in definition.Graph.Select(n=>n.Source).Concat(attachedTargets)){
                if(!TargetToken(source))continue;
                int dot=source.LastIndexOf('.');if(dot<1)throw new InvalidDataException("A target input needs .position, .distance or .present");
                string token=source.Substring(0,dot);
                ValidateTarget(token);
                if(!TargetNames.Add(token))continue;
                if(TargetNames.Count>128)throw new InvalidDataException("Scene supports 128 tracked targets");
                Signals.Declare(new SignalDescriptor(token+".position",SceneValueKind.Vector2,"px",true),SceneValue.Vector(0,0));
                Signals.Declare(new SignalDescriptor(token+".distance",SceneValueKind.Number,"px",true),SceneValue.Number(0));
                Signals.Declare(new SignalDescriptor(token+".present",SceneValueKind.Boolean,observation:true),SceneValue.Boolean(false));
            }
        }
    }

    internal sealed class NativeTarget
    {
        internal readonly string Name,Kind,Key;
        internal readonly List<Rectangle> Boxes=new List<Rectangle>();
        internal readonly List<Entity> Items=new List<Entity>();
        internal int Screen;
        internal bool Audio;
        internal NativeTarget(string name)
        {Name=name;int split=name.IndexOf(':');Kind=name.Substring(0,split);Key=name.Substring(split+1);}
        internal void Add(Rectangle bounds)
        {
            bounds.Y+=(Screen-1)*360;
            if(bounds.Right>0&&bounds.Left<480&&bounds.Bottom>0&&bounds.Top<360)Boxes.Add(bounds);
        }
        internal double Nearest(double x,double y,out Point center)
        {
            center=Point.Zero;double best=double.MaxValue;
            foreach(var box in Boxes){
                double dx=box.Center.X-x,dy=box.Center.Y-y,d=dx*dx+dy*dy;
                if(d<best){best=d;center=box.Center;}
            }
            return Boxes.Count==0?0:Math.Sqrt(best);
        }
        private static bool Clip(double start,double delta,int low,int high,ref double a,ref double b)
        {
            if(Math.Abs(delta)<1e-10)return start>=low&&start<=high;
            double near=(low-start)/delta,far=(high-start)/delta;
            a=Math.Max(a,Math.Min(near,far));b=Math.Min(b,Math.Max(near,far));return a<=b;
        }
        internal bool Blocks(int screen,SceneValue listener,ComponentPose source)
        {
            if(Screen!=screen)return false;
            foreach(var box in Boxes){
                double a=0,b=1;
                if(Clip(listener.X,source.X-listener.X,box.Left,box.Right,ref a,ref b)&&
                   Clip(listener.Y,source.Y-listener.Y,box.Top,box.Bottom,ref a,ref b))return true;
            }
            return false;
        }
    }

    internal sealed partial class NativeControllers
    {
        private readonly Dictionary<string,NativeTarget> targets=new Dictionary<string,NativeTarget>(StringComparer.Ordinal);
        private static readonly FieldInfo TargetScreens=typeof(LevelManager).GetField("m_screens",OwnedPatches.Members);
        private static readonly FieldInfo Blocks=typeof(LevelScreen).GetField("m_hitboxes",OwnedPatches.Members);
        private static readonly Type BasicItem=typeof(Game1).Assembly.GetType("JumpKing.MiscEntities.WorldItems.Entities.BasicWorldItemEntity");
        private NativeTarget TargetFor(string token)
        {
            NativeTarget target;
            if(!targets.TryGetValue(token,out target)){
                scene.ValidateTarget(token);
                if(targets.Count>=128)throw new InvalidDataException("More than 128 native selector groups");
                targets.Add(token,target=new NativeTarget(token));
            }
            return target;
        }
        private void PrepareTargets()
        {
            foreach(string token in scene.TargetNames)TargetFor(token);
            foreach(var c in scene.Components.Values){
                string kind=c.Descriptor.Kind;if(kind!="light"&&kind!="capture")continue;
                string selection=scene.Selection(c.Id,kind=="capture"?"selection":"occluders");
                foreach(var token in selection.Split(';'))if(SceneProgram.TargetToken(token))TargetFor(token);
            }
        }
        internal static NativeTarget ParticleSurface(SceneProgram owner,string key,int screen)
        {
            var c=Current;
            if(c==null||c.scene!=owner||!SceneProgram.TargetToken(key))return null;
            var t=c.TargetFor(key);
            c.Gather(t,screen);
            return t;
        }
        private void Gather(NativeTarget t,int screen)
        {
            t.Screen=screen;t.Boxes.Clear();t.Items.Clear();
            if(t.Kind=="item"){
                if(!Flag(t.Key,"visible")||Number(t.Key,"screen")!=0&&Number(t.Key,"screen")!=screen||EntityManager.instance==null)return;
                foreach(var entity in EntityManager.instance.Entities){
                    if(!BasicItem.IsInstanceOfType(entity)||!entity.IsAlive)continue;
                    var state=(WorldItemState)Member(entity,"m_state");
                    if(state.item!=itemTypes[t.Key])continue;
                    var pos=(Vector2)Member(entity,"m_render_pos");var sprite=(Sprite)Member(entity,"m_sprite");
                    int before=t.Boxes.Count;
                    t.Add(new Rectangle((int)(pos.X-sprite.center.X),(int)(pos.Y-sprite.center.Y),sprite.source.Width,sprite.source.Height));
                    if(t.Boxes.Count!=before)t.Items.Add(entity);
                }
            }else if(t.Kind=="platform"){
                var platforms=NativeMovingPlatforms.Current;if(platforms==null)return;
                foreach(var p in platforms.Targets)if(p.Definition.Id==t.Key)foreach(var part in p.Parts)t.Add(part.Bounds);
            }else if(t.Kind=="material"){
                var materials=NativeMaterials.Current;if(materials==null)return;
                foreach(var m in materials.Instances)if(m.Enabled&&m.Definition.Id==t.Key)
                    foreach(var part in m.Blocks)t.Add(part.GetRect());
            }else{
                var rooms=(LevelScreen[])TargetScreens.GetValue(null);
                if(rooms==null||screen<1||screen>rooms.Length)return;
                var blocks=(IBlock[])Blocks.GetValue(rooms[screen-1]);if(blocks==null)return;
                foreach(var part in blocks)if(part!=null&&(t.Key=="*"||SlopeClipping.SourceOf(part).GetType().FullName==t.Key))t.Add(part.GetRect());
            }
        }
        internal static void ObserveTargets(int screen,double x,double y)
        {
            var c=Current;if(c==null)return;
            foreach(var pair in c.targets){
                var t=pair.Value;bool tracked=c.scene.TargetNames.Contains(t.Name);
                if(!tracked&&!t.Audio)continue;
                c.Gather(t,screen);
                if(!tracked)continue;
                Point point;double distance=t.Nearest(x,y,out point);
                c.Publish(t.Name,"position",SceneValue.Vector(point.X,point.Y));
                c.Publish(t.Name,"distance",SceneValue.Number(distance));
                c.Publish(t.Name,"present",SceneValue.Boolean(t.Boxes.Count!=0));
            }
        }
        private void DrawTarget(string token,int screen)
        {
            var t=TargetFor(token);Gather(t,screen);
            if(t.Kind=="item"){
                foreach(var item in t.Items)item.Draw();
            }else if(t.Kind=="platform"){
                if(NativeMovingPlatforms.Current!=null)NativeMovingPlatforms.Current.DrawScreen(screen-1,t.Key);
            }else foreach(var rect in t.Boxes)Game1.spriteBatch.Draw(Game1.instance.contentManager.Pixel.texture,rect,Color.White);
        }
    }
}
