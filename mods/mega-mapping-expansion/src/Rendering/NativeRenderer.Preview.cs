using System;
using MegaMappingExpansion.Api;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using JumpKing;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class NativeRenderer
    {
        internal bool ShowRanges;
        internal void OverlayRanges(int screen)
        {
            if(ShowRanges)DrawPreview("",new Rectangle(0,0,480,360),screen,true);
        }
        internal IEnumerable<string> PreviewNames()
        {
            foreach(var pair in captures){yield return "Image / "+pair.Key;yield return "Alpha / "+pair.Key;}
            foreach(var pair in masks)yield return "Mask / "+pair.Key;
        }
        internal void DrawPreview(string key,Rectangle bounds,int screen,bool overlay=false)
        {
            if(disposed)return;
            double scale=Math.Min(bounds.Width/480.0,bounds.Height/360.0);
            int w=(int)(480*scale),h=(int)(360*scale);
            var box=new Rectangle(bounds.Center.X-w/2,bounds.Center.Y-h/2,w,h);
            if(!overlay)Game1.spriteBatch.Draw(whiteTexture,box,new Color(11,17,28));
            if(key!=""){
                int index=key.IndexOf(" / ",StringComparison.Ordinal);if(index<0)return;
                string name=key.Substring(index+3);Texture2D texture;CaptureFrame capture;
                if(key.StartsWith("Mask / ",StringComparison.Ordinal)){
                    if(masks.TryGetValue(name,out texture))Game1.spriteBatch.Draw(texture,box,Color.White);
                }else if(captures.TryGetValue(name,out capture)&&capture.Frame>=0){
                    texture=key.StartsWith("Alpha / ",StringComparison.Ordinal)?capture.Alpha:capture.Target;
                    Game1.spriteBatch.Draw(texture,box,new Rectangle(1,1,480,360),Color.White);
                }
                return;
            }
            foreach(var c in scene.Components.Values){
                if(c.Descriptor.Kind=="sensor"||c.Descriptor.Kind=="receiver"){
                    var p=Pose(c);if(!p.Visible||p.Screen!=0&&p.Screen!=screen)continue;
                    string shape=Text(c.Id,"outline");
                    var half=c.Descriptor.Kind=="sensor"?Value(c.Id,"size"):SceneValue.Vector(0,0);
                    var vertices=shape==""?new[]{SceneValue.Vector(-half.X/2,-half.Y/2),SceneValue.Vector(half.X/2,-half.Y/2),SceneValue.Vector(half.X/2,half.Y/2),SceneValue.Vector(-half.X/2,half.Y/2)}:
                        Array.ConvertAll(shape.Split(';'),v=>SceneValue.Parse(SceneValueKind.Vector2,v));
                    var last=p.Point(vertices[vertices.Length-1]);foreach(var v in vertices){var pt=p.Point(v);PreviewLine(box,scale,last.X,last.Y,pt.X,pt.Y,Color.LimeGreen);last=pt;}
                    continue;
                }
                bool sound=c.Descriptor.Kind=="audio";
                if(!sound&&c.Descriptor.Kind!="light"||sound&&Text(c.Id,"spatial")=="global")continue;
                var pose=Pose(c);if(!pose.Visible||pose.Screen!=0&&pose.Screen!=screen)continue;
                double radius=Number(c.Id,"radius")*(sound?1:Math.Max(Math.Abs(pose.ScaleX),Math.Abs(pose.ScaleY)));
                if(pose.X+radius<0||pose.X-radius>480||pose.Y+radius<0||pose.Y-radius>360)continue;
                var color=sound?JKRuntime.UI.UiTheme.Cyan:JKRuntime.UI.UiTheme.Gold;
                Dot(box,scale,pose.X,pose.Y,4,color);
                if(sound){
                    var listener=scene.Signals.Read(Text(c.Id,"listener")=="camera"?"camera.center":"player.center").Value;
                    PreviewLine(box,scale,pose.X,pose.Y,listener.X,listener.Y,color);
                }else if(Number(c.Id,"cone")<360)foreach(double side in new[]{-1.0,1.0}){
                    double angle=(pose.Rotation+side*Number(c.Id,"cone")/2+scene.PresentationTime*Number(c.Id,"spin"))*Math.PI/180;
                    PreviewLine(box,scale,pose.X,pose.Y,pose.X+radius*Math.Cos(angle),pose.Y+radius*Math.Sin(angle),color);
                }
                int steps=Math.Min(240,Math.Max(24,(int)(radius*2)));
                for(int i=0;i<steps;i++){
                    double a=Math.PI*2*i/steps;
                    Dot(box,scale,pose.X+radius*Math.Cos(a),pose.Y+radius*Math.Sin(a),1,color);
                }
            }
            foreach(var ray in scene.SightLines())PreviewLine(box,scale,ray[0].X,ray[0].Y,ray[1].X,ray[1].Y,ray[2].X==0?Color.Red:Color.LimeGreen);
            var player=scene.Signals.Read("player.center").Value;
            if(scene.Signals.Read("player.screen").Value.X==screen)Dot(box,scale,player.X,player.Y,5,Color.White);
        }
        private void PreviewLine(Rectangle box,double scale,double x,double y,double x2,double y2,Color color)
        {
            int steps=(int)Math.Min(256,Math.Max(1,Math.Max(Math.Abs(x2-x),Math.Abs(y2-y))/3));
            for(int i=0;i<=steps;i++)Dot(box,scale,x+(x2-x)*i/steps,y+(y2-y)*i/steps,1,color);
        }
        private void Dot(Rectangle box,double scale,double x,double y,int size,Color color)
        {
            var r=new Rectangle(box.X+(int)(x*scale)-size/2,box.Y+(int)(y*scale)-size/2,size,size);
            if(box.Contains(r))Game1.spriteBatch.Draw(whiteTexture,r,color);
        }
    }
}
