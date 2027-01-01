using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class NativeRenderer
    {
        private readonly System.Collections.Generic.Dictionary<string,PlayerMask> silhouettes=new System.Collections.Generic.Dictionary<string,PlayerMask>(StringComparer.Ordinal);

        internal string ReadbackStats
        {
            get{
                long count=0,ticks=0,hits=0;
                foreach(var mask in silhouettes.Values){count+=mask.Reads;ticks+=mask.Ticks;hits+=mask.Hits;}
                return count+" reads / "+(ticks*1000.0/System.Diagnostics.Stopwatch.Frequency).ToString("F2")+" ms / "+hits+" reused";
            }
        }
        private PlayerMask PlayerOccluder(int screen,PlayerMask playerMask)
        {
            if(priming||playerMask.Selection=="actor:player"&&(scene.Signals.Read("player.present").Value.X==0||
                scene.Signals.Read("player.screen").Value.X!=screen))return null;
            if(playerMask.Screen==screen&&playerMask.Frame>=0&&(playerMask.Frame==renderFrame||playerMask.Static)){
                playerMask.Hits++;return playerMask;
            }

            // a mirror may already have the exact body pixels for this frame
            foreach(var entry in captures)
            {
                var capture=entry.Value;
                if(capture.Frame==renderFrame&&capture.Screen==screen&&Text(entry.Key,"mode")=="live"&&
                    capture.Selection==playerMask.Selection&&Number(entry.Key,"enabled")!=0)
                    return playerMask.Read(capture.Target,1,screen,renderFrame);
            }

            var targets=device.GetRenderTargets();
            var viewport=device.Viewport;
            var scissor=device.ScissorRectangle;
            bool saved=false;
            try
            {
                saved=SaveBorrowedFrame(targets);
                device.SetRenderTarget(playerMask.Target);
                device.Clear(Color.Transparent);
                foreach(string token in playerMask.Tokens)DrawSelection(token,screen);
            }
            finally
            {
                device.SetRenderTargets(targets);
                device.Viewport=viewport;
                device.ScissorRectangle=scissor;
                RestoreBorrowedFrame(saved);
            }
            return playerMask.Read(playerMask.Target,0,screen,renderFrame);
        }

        private sealed class PlayerMask
        {
            internal readonly RenderTarget2D Target;
            internal bool Static;
            internal long Frame=-1,Reads,Ticks,Hits;
            internal int Screen;
            private readonly Color[] pixels=new Color[480*360];
            private int left,top,right,bottom;

            internal readonly string Selection;
            internal readonly string[] Tokens;
            internal PlayerMask(RenderTarget2D target,string selection){Target=target;Selection=selection;Tokens=selection.Split(';');}

            internal PlayerMask Read(RenderTarget2D source,int border,int screen,long frame)
            {
                var start=System.Diagnostics.Stopwatch.GetTimestamp();
                source.GetData(0,new Rectangle(border,border,480,360),pixels,0,pixels.Length);
                Ticks+=System.Diagnostics.Stopwatch.GetTimestamp()-start;Reads++;
                left=480;top=360;right=bottom=0;
                for(int y=0;y<360;y++)
                    for(int x=0;x<480;x++)
                    {
                        if(pixels[y*480+x].A==0)continue;
                        left=Math.Min(left,x);top=Math.Min(top,y);
                        right=Math.Max(right,x+1);bottom=Math.Max(bottom,y+1);
                    }
                Screen=screen;Frame=frame;
                return this;
            }

            private static bool Slice(double origin,double direction,int low,int high,ref double enter,ref double exit)
            {
                if(Math.Abs(direction)<1e-10)return origin>=low&&origin<high;
                double a=(low-origin)/direction,b=(high-origin)/direction;
                enter=Math.Max(enter,Math.Min(a,b));
                exit=Math.Min(exit,Math.Max(a,b));
                return enter<exit;
            }

            internal double Clip(double x,double y,double dx,double dy,double limit)
            {
                double enter=0,exit=limit;
                if(left>=right||!Slice(x,dx,left,right,ref enter,ref exit)||!Slice(y,dy,top,bottom,ref enter,ref exit))return limit;

                // walk pixel boundaries inside the crop so thin details and gaps both survive
                int sx=dx<0?-1:1,sy=dy<0?-1:1;
                int px=(int)Math.Floor(x+dx*(enter+1e-8)),py=(int)Math.Floor(y+dy*(enter+1e-8));
                double stepX=Math.Abs(dx)<1e-10?double.PositiveInfinity:Math.Abs(1/dx);
                double stepY=Math.Abs(dy)<1e-10?double.PositiveInfinity:Math.Abs(1/dy);
                double nextX=double.IsInfinity(stepX)?stepX:(px+(sx>0?1:0)-x)/dx;
                double nextY=double.IsInfinity(stepY)?stepY:(py+(sy>0?1:0)-y)/dy;
                while(px>=left&&px<right&&py>=top&&py<bottom&&enter<exit)
                {
                    if(pixels[py*480+px].A!=0)return enter;
                    enter=Math.Min(nextX,nextY);
                    if(nextX==enter){px+=sx;nextX+=stepX;}
                    if(nextY==enter){py+=sy;nextY+=stepY;}
                }
                return limit;
            }
        }
    }
}
