using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MegaMappingExpansion.Api;
using JumpKing;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class NativeRenderer
    {
        private readonly Dictionary<int,string> views=new Dictionary<int,string>();
        private RenderTarget2D gradeTarget;
        private int heldView,previousScreen;
        private double blendStart=-100;
        private RenderTarget2D highlights,previousView;
        private BlendState thresholdBlend;
        private sealed class FrozenImage
        {
            internal int Room;
            internal long Frame;
            internal RenderTarget2D Target;
        }
        private readonly List<FrozenImage> frozenImages=new List<FrozenImage>();
        private RenderTarget2D Frozen(int room,out bool ready)
        {
            FrozenImage oldest=null;
            foreach(var item in frozenImages){
                if(item.Room==room){item.Frame=renderFrame;ready=true;return item.Target;}
                if(oldest==null||oldest.Frame>item.Frame)oldest=item;
            }
            if(frozenImages.Count<8){
                oldest=new FrozenImage{Target=resources.Own(new RenderTarget2D(device,480,360,false,SurfaceFormat.Color,DepthFormat.None,0,RenderTargetUsage.PreserveContents))};
                frozenImages.Add(oldest);
            }
            oldest.Room=room;oldest.Frame=renderFrame;ready=false;return oldest.Target;
        }
        private void PrepareViews()
        {
            foreach(var component in scene.Components.Values)
            {
                if(component.Descriptor.Kind!="view")continue;int screen=(int)Number(component.Id,"screen");
                if(views.ContainsKey(screen))throw new InvalidDataException("Only one view is allowed for each screen, including the global screen 0");views.Add(screen,component.Id);
            }
            if(views.Count==0)return;
            previousView=resources.Own(new RenderTarget2D(device,480,360,false,SurfaceFormat.Color,DepthFormat.None,0,RenderTargetUsage.PreserveContents));
            highlights=resources.Own(new RenderTarget2D(device,120,90,false,SurfaceFormat.Color,DepthFormat.None,0,RenderTargetUsage.PreserveContents));
            thresholdBlend=resources.Own(new BlendState{ColorSourceBlend=Microsoft.Xna.Framework.Graphics.Blend.One,ColorDestinationBlend=Microsoft.Xna.Framework.Graphics.Blend.One,ColorBlendFunction=BlendFunction.ReverseSubtract,AlphaSourceBlend=Microsoft.Xna.Framework.Graphics.Blend.Zero,AlphaDestinationBlend=Microsoft.Xna.Framework.Graphics.Blend.One});
            gradeTarget=resources.Own(new RenderTarget2D(device,480,360,false,SurfaceFormat.Color,DepthFormat.None,0,RenderTargetUsage.PreserveContents));
        }
        private string View(int screen){string id;return views.TryGetValue(screen,out id)||views.TryGetValue(0,out id)?id:null;}
        internal double VisualSpeed(int screen){string id=View(screen);return id==null?1:Number(id,"visualSpeed");}
        internal bool AnimateWhilePaused(int screen){string id=View(screen);return id!=null&&scene.Properties.Read(id,"animateWhilePaused").X!=0;}
        internal string Timer(int screen){string id=View(screen);return id==null?"inherit":Text(id,"timer");}
        internal string Intro(int screen){string id=View(screen);return id==null?"":Text(id,"intro");}
        internal JKRuntime.FrameStyle Style(int screen)
        {
            string id=View(screen);string mirror=id==null?"none":Text(id,"mirror");
            var effects=SpriteEffects.None;if(mirror=="horizontal"||mirror=="both")effects|=SpriteEffects.FlipHorizontally;if(mirror=="vertical"||mirror=="both")effects|=SpriteEffects.FlipVertically;
            return new JKRuntime.FrameStyle(Color.White,effects);
        }
        internal void Compose(RenderTarget2D frame,int screen)
        {
            FlushQuads();
            bool stitched=JKRuntime.FrameComposition.InScreenPass;
            if(stitched){previousScreen=heldView=0;blendStart=-100;}
            string id=View(screen);if(id==null){previousScreen=heldView=0;return;}
            var ambient=Value(id,"ambient");var tint=Value(id,"tint");double amount=Number(id,"tintAmount"),exposure=Number(id,"exposure");
            double r=ambient.X*(1+(tint.X-1)*amount)*exposure,g=ambient.Y*(1+(tint.Y-1)*amount)*exposure,b=ambient.Z*(1+(tint.Z-1)*amount)*exposure;
            bool freeze=Number(id,"freeze")!=0;
            if(!freeze){
                heldView=0;
                foreach(var frozen in frozenImages)if(frozen.Room==screen)frozen.Room=0;
            }
            double zoom=Number(id,"zoom"),shake=Number(id,"shake"),rate=Number(id,"shakeRate");
            double time=scene.PresentationTime,distortion=Number(id,"distortion");
            int bars=(int)Number(id,"letterbox");double fade=Number(id,"fade"),flash=Number(id,"flash"),iris=Number(id,"iris");
            double bloom=Number(id,"bloom"),blend=Number(id,"blendDuration");
            // the next tile in this frame isn't a room change
            if(stitched)blend=0;
            if(bloom==0&&blend==0&&r==1&&g==1&&b==1&&zoom==1&&shake==0&&bars==0&&fade==0&&flash==0&&iris==1&&!freeze&&distortion==0){previousScreen=0;return;}
            var focus=Value(id,"focus");
            int w=(int)Math.Round(480*zoom),h=(int)Math.Round(360*zoom);
            int x=(int)Math.Round(Math.Min(0,Math.Max(480-w,240-focus.X*zoom))+shake*(ScenicMath.Noise(time*rate)*2-1));
            int y=(int)Math.Round(Math.Min(0,Math.Max(360-h,180-focus.Y*zoom))+shake*(ScenicMath.Noise(time*rate+72)*2-1));
            if(frame.Width!=480||frame.Height!=360)throw new InvalidOperationException("Construction composition requires a logical 480x360 screen target");
            var targets=device.GetRenderTargets();var viewport=device.Viewport;Game1.instance.EndBatch();
            try
            {
                if(!stitched&&previousScreen!=screen){
                    blendStart=-100;
                    if(previousScreen!=0&&blend>0){
                        device.SetRenderTarget(previousView);device.Clear(Color.Black);
                        Game1.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.Opaque,SamplerState.PointClamp,DepthStencilState.None,RasterizerState.CullNone);
                        try{Game1.spriteBatch.Draw(gradeTarget,Vector2.Zero,Color.White);}finally{Game1.spriteBatch.End();}
                        blendStart=time;
                    }
                    previousScreen=screen;
                }
                bool ready=heldView==screen;
                var source=stitched&&freeze?Frozen(screen,out ready):gradeTarget;
                if(!ready){
                device.SetRenderTarget(source);device.Clear(Color.Transparent);
                Game1.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.Opaque,SamplerState.PointClamp,DepthStencilState.None,RasterizerState.CullNone);
                try{Game1.spriteBatch.Draw(frame,new Rectangle(0,0,480,360),Color.White);}finally{Game1.spriteBatch.End();}
                if(freeze&&!stitched)heldView=screen;
                }
                if(bloom>0){
                    device.SetRenderTarget(highlights);device.Clear(Color.Black);
                    var small=new Rectangle(0,0,120,90);
                    Game1.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.Opaque,SamplerState.LinearClamp,DepthStencilState.None,RasterizerState.CullNone);
                    try{Game1.spriteBatch.Draw(source,small,Color.White);}finally{Game1.spriteBatch.End();}
                    Game1.spriteBatch.Begin(SpriteSortMode.Deferred,thresholdBlend,SamplerState.PointClamp,DepthStencilState.None,RasterizerState.CullNone);
                    try{Game1.spriteBatch.Draw(whiteTexture,small,Color.White*(float)Number(id,"threshold"));}finally{Game1.spriteBatch.End();}
                }
                device.SetRenderTarget(frame);device.Clear(Color.Black);
                int count=Math.Max(1,(int)Math.Ceiling(Math.Max(r,Math.Max(g,b))));
                for(int pass=0;pass<count;pass++)
                {
                    Game1.spriteBatch.Begin(SpriteSortMode.Deferred,pass==0?BlendState.Opaque:emissionBlend,SamplerState.PointClamp,DepthStencilState.None,RasterizerState.CullNone);
                    try{
                        var grade=new Color((float)Math.Max(0,Math.Min(1,r-pass)),(float)Math.Max(0,Math.Min(1,g-pass)),(float)Math.Max(0,Math.Min(1,b-pass)),1);
                        if(distortion==0)Game1.spriteBatch.Draw(source,new Rectangle(x,y,w,h),grade);
                        else for(int row=0;row<360;row+=2){
                            int shift=(int)Math.Round(distortion*Math.Sin(row*.12+time*3));
                            Game1.spriteBatch.Draw(source,new Rectangle(x+shift,y+h*row/360,w,h*(row+2)/360-h*row/360),new Rectangle(0,row,480,2),grade);
                        }
                    }finally{Game1.spriteBatch.End();}
                }
                if(bloom>0){
                    Game1.spriteBatch.Begin(SpriteSortMode.Deferred,emissionBlend,SamplerState.LinearClamp,DepthStencilState.None,RasterizerState.CullNone);
                    try{
                        for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++)
                            Game1.spriteBatch.Draw(highlights,new Rectangle(x+i*3,y+j*3,w,h),Color.White*(float)(bloom/9));
                    }finally{Game1.spriteBatch.End();}
                }
                Game1.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.PointClamp,DepthStencilState.None,RasterizerState.CullNone);
                try{
                    if(blend>0&&time>=blendStart&&time-blendStart<blend)Game1.spriteBatch.Draw(previousView,Vector2.Zero,Color.White*(float)(1-(time-blendStart)/blend));
                    if(flash>0){var c=Value(id,"flashColor");Game1.spriteBatch.Draw(whiteTexture,new Rectangle(0,0,480,360),new Color((float)c.X,(float)c.Y,(float)c.Z)*(float)(c.W*flash));}
                    if(fade>0)Game1.spriteBatch.Draw(whiteTexture,new Rectangle(0,0,480,360),Color.Black*(float)fade);
                    if(iris<1){
                        double radius=300*iris;
                        for(int row=0;row<360;row++){
                            double d=row-179.5;int edge=240-(int)Math.Min(240,Math.Sqrt(Math.Max(0,radius*radius-d*d)));
                            if(edge==0)continue;
                            Game1.spriteBatch.Draw(whiteTexture,new Rectangle(0,row,edge,1),Color.Black);
                            Game1.spriteBatch.Draw(whiteTexture,new Rectangle(480-edge,row,edge,1),Color.Black);
                        }
                    }
                    if(bars>0){
                        Game1.spriteBatch.Draw(whiteTexture,new Rectangle(0,0,480,bars),Color.Black);
                        Game1.spriteBatch.Draw(whiteTexture,new Rectangle(0,360-bars,480,bars),Color.Black);
                    }
                }finally{
                    Game1.spriteBatch.End();
                }
            }
            finally{device.SetRenderTargets(targets);device.Viewport=viewport;Game1.instance.StartBatch();}
        }
    }
}
