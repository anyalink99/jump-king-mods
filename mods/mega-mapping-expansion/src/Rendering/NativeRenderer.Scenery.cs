using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using JumpKing;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class NativeRenderer
    {
        private string sceneryId;
        private BlendState screenBlend,batchBlend;
        private readonly Dictionary<string,Texture2D> localMasks=new Dictionary<string,Texture2D>();
        private long maskPixels;
        private static bool Scenery(CompiledComponent c)
        {
            string k=c.Descriptor.Kind;return k=="sprite"||k=="prop"||k=="scrollingImage";
        }
        private string LayerOf(CompiledComponent c)
        {
            if(Scenery(c)){
                if(Number(c.Id,"ignoreCamera")!=0)return "hud";
                if(Number(c.Id,"ignoreDarkness")!=0)return "afterDarkness";
                if(Number(c.Id,"ignoreLighting")!=0)return "afterLights";
            }
            return Text(c.Id,"layer");
        }
        private BlendState SceneryBlend(string material)
        {
            if(sceneryId!=null)switch(Text(sceneryId,"blend")){
                case "additive":case "add":return emissionBlend;
                case "screen":return screenBlend;
                case "multiply":return multiplyBlend;
                case "alpha":return BlendState.AlphaBlend;
            }
            return Blend(material);
        }
        private Texture2D LocalMask(string id,int w,int h)
        {
            Texture2D cached;if(localMasks.TryGetValue(id,out cached))return cached;
            string image=Text(id,"mask"),clip=Text(id,"clip"),rect=Text(id,"clipRect");
            if(clip==""&&rect==""){
                cached=PrepareMask(image);localMasks[id]=cached;return cached;
            }
            if((maskPixels+=(long)w*h)>16777216)throw new InvalidDataException(id+": scenery masks exceed 16 million pixels");
            var polygon=clip==""?null:GeometryMath.Points(clip);
            var r=rect==""?new double[]{0,0,w,h}:ClipRect(rect);
            var src=image==""?null:assets.Bitmaps[image];
            var pixels=new Color[w*h];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                if(x+.5<r[0]||y+.5<r[1]||x+.5>=r[0]+r[2]||y+.5>=r[1]+r[3])continue;
                if(polygon!=null&&!GeometryMath.Contains(polygon,x+.5,y+.5))continue;
                byte a=src==null?(byte)255:src.Pixels[(y*src.Texture.Height/h)*src.Texture.Width+x*src.Texture.Width/w].A;
                pixels[y*w+x]=new Color(a,a,a,a);
            }
            cached=resources.Own(new Texture2D(device,w,h));cached.SetData(pixels);
            localMasks.Add(id,cached);return cached;
        }
        internal static double[] ClipRect(string text)
        {
            var values=text.Split(',').Select(v=>double.Parse(v,CultureInfo.InvariantCulture)).ToArray();
            if(values.Length!=4||values.Any(x=>!SceneValue.Finite(x))||values[2]<=0||values[3]<=0)throw new InvalidDataException("clipRect requires x,y,width,height");
            return values;
        }
        internal void NativeCopy(NativeControllers.PlacedProp copy)
        {
            Game1.instance.EndBatch();
            try{sceneryId=copy.Id;DrawCopy(copy,copy.Screen);FlushQuads();}
            finally{sceneryId=null;Game1.instance.StartBatch();}
        }
        internal void IfLayer(string layer,int screen)
        {
            if(layers.ContainsKey(layer+"/"+screen)||layers.ContainsKey(layer+"/0"))DrawLayer(layer,screen);
        }
    }
}
