using System;
using System.Collections.Generic;
using JKRuntime;
using JumpKing;
using JumpKing.Level;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class NativeControllers
    {
        private readonly Dictionary<int,string> nativeLayers=new Dictionary<int,string>();
        private void PrepareLayers()
        {
            foreach(var id in Ids("layer")){
                string name=Text(id,"name");
                int key=(int)Number(id,"screen")*3+(name=="background"?0:name=="midground"?1:2);
                if(nativeLayers.ContainsKey(key))throw new System.IO.InvalidDataException(id+": duplicate control for "+name+" on this screen");
                nativeLayers.Add(key,id);
            }
            if(nativeLayers.Count>0)PreparedNativeHooks.Acquire("mega-mapping-expansion.layers",resources,InstallLayers);
        }
        internal static void InstallLayers(OwnedPatches hooks)
        {
            // the foreground pass also draws weather and scrolling images. keep those calls intact
            var draw=typeof(SpriteBatch).GetMethod("Draw",new[]{typeof(Texture2D),typeof(Rectangle),typeof(Color)});
            string[] methods={"DrawBG","DrawMG","DrawForeground"};
            for(int i=0;i<methods.Length;i++)
                hooks.ReplaceCalls(typeof(LevelScreen).GetMethod(methods[i],OwnedPatches.Members),draw,Callback("Paint"+methods[i]),1);
        }
        private static void PaintDrawBG(SpriteBatch batch,Texture2D texture,Rectangle rect,Color color){PaintLayer(batch,texture,rect,color,0);}
        private static void PaintDrawMG(SpriteBatch batch,Texture2D texture,Rectangle rect,Color color){PaintLayer(batch,texture,rect,color,1);}
        private static void PaintDrawForeground(SpriteBatch batch,Texture2D texture,Rectangle rect,Color color){PaintLayer(batch,texture,rect,color,2);}
        private static void PaintLayer(SpriteBatch batch,Texture2D texture,Rectangle rect,Color color,int index)
        {
            var c=Current;string id;
            if(c!=null&&MappingSettings.Enabled&&c.nativeLayers.TryGetValue(Camera.CurrentScreenIndex1*3+index,out id)){
                if(!c.Flag(id,"visible"))return;
                var offset=c.scene.Properties.Read(id,"offset");
                var ratio=c.scene.Properties.Read(id,"parallax");
                var eye=c.scene.Signals.Read("camera.center").Value;
                rect.X+=(int)Math.Round(offset.X+(eye.X-240)*ratio.X);
                rect.Y+=(int)Math.Round(offset.Y+(eye.Y-180)*ratio.Y);
                var tint=c.scene.Properties.Read(id,"tint");
                color=new Color((float)tint.X,(float)tint.Y,(float)tint.Z,1f)*(float)(tint.W*c.Number(id,"opacity"));
            }
            batch.Draw(texture,rect,color);
        }
    }
}
