using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class NativeRenderer
    {
        private int waterVertices;
        private bool WaterGrid(string id)
        {
            foreach(string name in new[]{"breaker","glint","foam","refraction","ripple","depthFade","perspective"}){
                if(Number(id,name)!=0||Array.Exists(scene.Definition.Bindings,b=>b.Target==id+"/"+name))return true;
            }
            return Text(id,"waveField")!=""||Text(id,"depthMap")!=""||Text(id,"underwater")!="";
        }
        private void PrepareWater(string id,SurfaceBuffer b)
        {
            var p=b.Local;
            if(p.Length!=4||p[0].Y!=p[1].Y||p[2].Y!=p[3].Y||p[0].X!=p[3].X||p[1].X!=p[2].X||p[2].X<=p[0].X||p[2].Y<=p[0].Y)
                throw new InvalidDataException(id+": water needs a rectangle in clockwise order from top left");
            string field=Text(id,"waveField");
            if(field!=""&&scene.Components[field].Descriptor.Kind!="field")throw new InvalidDataException(id+": waveField needs a field");
            b.Columns=Math.Min(60,Math.Max(1,(int)Math.Ceiling((p[2].X-p[0].X)/8)));
            b.Rows=Math.Min(120,Math.Max(1,(int)Math.Ceiling(p[2].Y-p[0].Y)));
            int count=(b.Columns+1)*(b.Rows+1);
            if((waterVertices+=count)>262144)throw new InvalidDataException("Water surfaces exceed the 262144 vertex budget");
            b.Vertices=new VertexPositionColorTexture[count];b.MaskedVertices=new DualVertex[count];
            b.Highlights=new VertexPositionColorTexture[count];b.Transmission=new VertexPositionColorTexture[count];
            b.Indices=new short[b.Columns*b.Rows*6];int cursor=0;
            for(int y=0;y<b.Rows;y++)for(int x=0;x<b.Columns;x++){
                int a=y*(b.Columns+1)+x,c=a+b.Columns+1;
                b.Indices[cursor++]=(short)a;b.Indices[cursor++]=(short)(a+1);b.Indices[cursor++]=(short)c;
                b.Indices[cursor++]=(short)c;b.Indices[cursor++]=(short)(a+1);b.Indices[cursor++]=(short)(c+1);
            }
        }
        private void DrawWater(string id,SurfaceBuffer b,ComponentPose pose,string material,Texture2D texture,Color tint,SceneValue projection,Texture2D mask,bool screenMask)
        {
            var corner=b.Local[0];double width=b.Local[2].X-corner.X,height=b.Local[2].Y-corner.Y;
            double time=scene.GameplayTime,amount=Number(id,"ripple"),fade=Number(id,"depthFade"),perspective=Number(id,"perspective");
            double foam=Number(id,"foam"),glint=Number(id,"glint"),glintX=Number(id,"glintX"),refraction=Number(id,"refraction");
            string field=Text(id,"waveField");
            PreparedBitmap floor,depth;
            assets.Bitmaps.TryGetValue(Text(id,"underwater"),out floor);
            assets.Bitmaps.TryGetValue(Text(id,"depthMap"),out depth);
            double breaking=Number(id,"breaker"),length=Number(id,"wavelength"),travel=Number(id,"waveSpeed")*time;
            for(int x=0;x<=b.Columns;x++){
                double u=x/(double)b.Columns,px=corner.X+u*width;
                double wave=field==""?0:fields.Sample(field,pose.Point(SceneValue.Vector(px,corner.Y))).Y;
                double phase=(px-travel)*2*Math.PI/length;
                double peak=Math.Pow((1+Math.Cos(phase))*.5,4);
                double lip=breaking*peak*(Number(id,"waveSpeed")<0?-1:1);
                wave-=breaking*(peak-.2734375);
                for(int y=0;y<=b.Rows;y++){
                    double v=y/(double)b.Rows,dy=height*v;
                    double ripple=amount*(Math.Sin(dy*.32+time*2.3)+.45*Math.Sin(px*.055+dy*.57-time*1.7));
                    double sy=-dy/Math.Abs(projection.Y),sx=px-sy*projection.X+(0.5-u)*width*perspective*v+ripple;
                    double curl=lip*Math.Exp(-dy/Math.Max(1,breaking));
                    var point=pose.Point(SceneValue.Vector(px+curl,corner.Y+dy+wave*(1-v)));
                    var source=pose.Point(SceneValue.Vector(sx,corner.Y+sy+wave*(1-v)+ripple*.25));
                    var vertex=new VertexPositionColorTexture(new Vector3((float)point.X,(float)point.Y,0),tint*(float)(1-v*fade),new Vector2((float)((source.X+1)/482),(float)((source.Y+1)/362)));
                    int index=y*(b.Columns+1)+x;b.Vertices[index]=vertex;
                    if(refraction>0){
                        var uv=new Vector2((float)((point.X+1+ripple+wave*.3)/482),(float)((point.Y+1+ripple*.4)/362));
                        if(depth!=null||floor!=null){
                            double d=depth==null?v:depth.Pixels[(int)(v*(depth.Texture.Height-1))*depth.Texture.Width+(int)(u*(depth.Texture.Width-1))].R/255.0;
                            // deeper features move farther under the same surface slope
                            double offset=d*(ripple+wave*.3+lip*Math.Sin(phase)*2);
                            double du=Math.Min(1,Math.Max(0,u+offset/width)),dv=Math.Min(1,Math.Max(0,v+offset*.4/height));
                            var ray=pose.Point(SceneValue.Vector(corner.X+du*width,corner.Y+dv*height));
                            uv=floor==null?new Vector2((float)((ray.X+1)/482),(float)((ray.Y+1)/362)):new Vector2((float)du,(float)dv);
                        }
                        b.Transmission[index]=new VertexPositionColorTexture(vertex.Position,Color.White*(float)refraction,uv);
                    }
                    if(foam>0||glint>0){
                        double dx=(point.X-glintX)/(10+v*34);
                        double spark=glint*Math.Exp(-dx*dx)*Math.Max(0,Math.Sin(dy*.71+time*2.6+Math.Sin(px*.3))-.45)*(1-v);
                        double crest=foam*Math.Max(0,1-dy/(1+Math.Abs(wave)))*Math.Min(1,Math.Abs(wave)*.36);
                        crest+=foam*Math.Min(1,Math.Abs(lip)*.25)*Math.Max(0,1-dy/Math.Max(1,breaking));
                        b.Highlights[index]=new VertexPositionColorTexture(vertex.Position,new Color(199,226,255)*(float)Math.Min(1,spark+crest),Vector2.Zero);
                    }
                    if(mask!=null)b.MaskedVertices[index]=new DualVertex{Position=vertex.Position,Color=vertex.Color,UV=vertex.TextureCoordinate,MaskUV=screenMask?new Vector2((float)point.X/mask.Width,(float)point.Y/mask.Height):new Vector2((float)u,(float)v)};
                }
            }
            if(refraction>0)WaterPass(floor==null?texture:floor.Texture,b,b.Transmission,BlendState.AlphaBlend,mask);
            RenderSurface(b,pose,material,texture,mask);
            if(foam>0||glint>0)WaterPass(whiteTexture,b,b.Highlights,emissionBlend,mask);
        }
        private void WaterPass(Texture2D texture,SurfaceBuffer b,VertexPositionColorTexture[] vertices,BlendState blend,Texture2D mask)
        {
            device.BlendState=blend;device.DepthStencilState=DepthStencilState.None;device.RasterizerState=RasterizerState.CullNone;
            if(mask==null){
                effect.Texture=texture;effect.DiffuseColor=Vector3.One;
                foreach(var pass in effect.CurrentTechnique.Passes){
                    pass.Apply();device.SamplerStates[0]=SamplerState.PointClamp;
                    device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList,vertices,0,vertices.Length,b.Indices,0,b.Indices.Length/3);
                }
                return;
            }
            for(int i=0;i<vertices.Length;i++){b.MaskedVertices[i].Color=vertices[i].Color;b.MaskedVertices[i].UV=vertices[i].TextureCoordinate;}
            dualEffect.Texture=texture;dualEffect.Texture2=mask;dualEffect.DiffuseColor=new Vector3(.5f);
            foreach(var pass in dualEffect.CurrentTechnique.Passes){
                pass.Apply();device.SamplerStates[0]=SamplerState.PointClamp;device.SamplerStates[1]=SamplerState.PointClamp;
                device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList,b.MaskedVertices,0,b.MaskedVertices.Length,b.Indices,0,b.Indices.Length/3);
            }
            for(int i=0;i<vertices.Length;i++){b.MaskedVertices[i].Color=b.Vertices[i].Color;b.MaskedVertices[i].UV=b.Vertices[i].TextureCoordinate;}
        }
    }
}
