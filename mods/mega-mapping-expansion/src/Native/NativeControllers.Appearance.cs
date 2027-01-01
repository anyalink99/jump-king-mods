using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using JKRuntime;
using JKRuntime.Presentation;
using JumpKing;
using JumpKing.JKMemory;
using JumpKing.MiscEntities.WorldItems;
using JumpKing.Player;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class NativeControllers
    {
        private sealed class Outfit
        {
            internal string Id;
            internal KingSprites Skin;
            internal Texture2D Sheet;
            internal Items[] Equipment;
            internal readonly Dictionary<Sprite,OutfitPose> Poses=new Dictionary<Sprite,OutfitPose>();
        }
        private sealed class OutfitPose:Sprite
        {
            public Sprite[] Sprites {get;private set;}
            internal OutfitPose(List<Sprite> parts)
            {
                Sprites=parts.ToArray();
                var body=Sprites[0];texture=body.texture;center=body.center;source=body.source;
            }
            public override void Draw(Vector2 point,SpriteEffects effects=SpriteEffects.None)
            {foreach(var part in Sprites)part.Draw(point,effects);}
        }
        private readonly HashSet<Texture2D> crowns=new HashSet<Texture2D>();
        private readonly Dictionary<int,Outfit> outfits=new Dictionary<int,Outfit>();
        private static readonly FieldInfo Keys=typeof(IKingSpriteGroup).GetField("m_key_sprites",OwnedPatches.Members);
        private static readonly FieldInfo Wardrobe=typeof(Game1).Assembly.GetType("JumpKing.Player.Skins.SkinManager").GetField("m_king_sprites",OwnedPatches.Members);
        private static IDictionary<int,Sprite> Regular(KingSprites sprites)
        {return (IDictionary<int,Sprite>)Keys.GetValue(sprites.regular);}
        private void PrepareAppearance()
        {
            foreach(string id in Ids("appearance")){
                int screen=(int)Number(id,"screen");
                if(outfits.ContainsKey(screen))throw new InvalidDataException(id+": duplicate Appearance on this screen");
                var outfit=new Outfit{Id=id};
                string asset=Text(id,"skin"),gear=Text(id,"equipment");
                if(asset!=""){
                    var image=scene.Sensors.Images[asset].Texture;
                    outfit.Sheet=image;
                    outfit.Skin=new KingSprites(image);
                }
                if(gear!="native"){
                    var items=new List<Items>();
                    if(gear!="none")foreach(string name in gear.Split(';')){
                        Items item;
                        if(!Enum.TryParse(name,false,out item)||!Enum.IsDefined(typeof(Items),item)||item==Items.NULL||items.Contains(item))
                            throw new InvalidDataException(id+": invalid equipment "+name);
                        items.Add(item);
                    }
                    outfit.Equipment=items.ToArray();
                }
                outfits.Add(screen,outfit);
            }
            if(outfits.Count>0||scene.HasPolicies)PlayerVisuals.Prepare(resources);
        }
        internal void AttachAppearance(RuntimeScope scope,PlayerEntity player)
        {
            if(outfits.Count==0&&!scene.HasPolicies)return;
            RebuildOutfits();
            scope.Own(PlayerAppearance.Subscribe(revision=>RebuildOutfits()));
            scope.Own(PlayerVisuals.Register(player,"mega-mapping-expansion.outfit",VisualPhase.Attachment,PresentOutfit,()=>active&&MappingSettings.Enabled,-1000));
        }
        private void RebuildOutfits()
        {
            var native=Regular(Game1.instance.contentManager.playerSprites._CurrentSprites);
            var skins=(Dictionary<Items,KingSprites>)Wardrobe.GetValue(null);
            crowns.Clear();
            if(scene.HasPolicies&&skins!=null)foreach(var entry in skins)if(entry.Key==Items.Crown||entry.Key==Items.CrownNBP||entry.Key==Items.CrownOwl)
                foreach(var frame in Regular(entry.Value).Values)if(frame!=null)crowns.Add(frame.texture);
            foreach(var o in outfits.Values){
                o.Poses.Clear();
                var template=JKContentManager.PlayerTexture;
                if(o.Sheet!=null&&(template==null||o.Sheet.Width!=template.Width||o.Sheet.Height!=template.Height))
                    throw new InvalidDataException(o.Id+": skin needs the native base sheet dimensions");
                foreach(var frame in native){
                    var current=PlayerAppearance.Layers(frame.Value);
                    if(current.Length==0)continue;
                    var parts=new List<Sprite>();
                    var body=o.Skin==null?current[0]:Regular(o.Skin)[frame.Key];
                    // work on a copy. no inventory writes or texture swaps under another mod
                    parts.Add(Sprite.CreateSpriteWithCenter(body.texture,body.source,body.center));
                    if(o.Equipment==null){
                        for(int i=1;i<current.Length;i++)parts.Add(current[i]);
                    }else foreach(var item in o.Equipment){
                        KingSprites layer;
                        if(skins==null||!skins.TryGetValue(item,out layer))throw new InvalidDataException(o.Id+": no native equipment sheet for "+item);
                        Sprite part;if(Regular(layer).TryGetValue(frame.Key,out part)&&part!=null)parts.Add(part);
                    }
                    o.Poses[frame.Value]=new OutfitPose(parts);
                }
            }
        }
        private Sprite PresentOutfit(Sprite source)
        {
            if(scene.HasPolicies&&source!=null){
                string key=scene.Policy("pose");
                if(key!=""&&key!="native"){
                    var frames=Game1.instance.contentManager.playerSprites;
                    var prop=frames.GetType().GetProperty(key,OwnedPatches.Members);
                    if(prop!=null&&typeof(Sprite).IsAssignableFrom(prop.PropertyType))source=(Sprite)prop.GetValue(frames,null)??source;
                }
                if(scene.Blocks("gear")||scene.Blocks("crown")){
                    var layers=PlayerAppearance.Layers(source);var parts=new List<Sprite>();
                    for(int i=0;i<layers.Length;i++)if(i==0||!scene.Blocks(crowns.Contains(layers[i].texture)?"crown":"gear"))parts.Add(layers[i]);
                    if(parts.Count>0)return parts.Count==1?parts[0]:new OutfitPose(parts);
                }
            }
            Outfit o;OutfitPose pose;
            if(source==null||!outfits.TryGetValue(Camera.CurrentScreenIndex1,out o)&&!outfits.TryGetValue(0,out o)||
               !Flag(o.Id,"enabled")||!o.Poses.TryGetValue(source,out pose))return source;
            var tint=scene.Properties.Read(o.Id,"tint");
            pose.Sprites[0].SetColor(new Color((float)tint.X,(float)tint.Y,(float)tint.Z,1f)*(float)(tint.W*Number(o.Id,"opacity")));
            return pose;
        }
    }
}
