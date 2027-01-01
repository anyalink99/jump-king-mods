using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class PlacementCompiler
    {
        internal string AssetRoot;
        private int[] Dimensions(string relative)
        {
            if(AssetRoot==null)throw new InvalidDataException("Image dimensions require a map directory");
            var path=Path.GetFullPath(Path.Combine(AssetRoot,relative));
            if(!path.StartsWith(AssetRoot+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!path.EndsWith(".png",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Expected a PNG inside the map");
            int[] size=new int[2];
            if(File.Exists(path)){
                using(var file=new BinaryReader(File.OpenRead(path))){
                    if(file.ReadUInt64()!=0x0a1a0a0d474e5089UL||file.ReadUInt32()!=0x0d000000||file.ReadUInt32()!=0x52444849)
                        throw new InvalidDataException("Invalid PNG header in "+relative);
                    for(int i=0;i<2;i++)size[i]=System.Net.IPAddress.NetworkToHostOrder(file.ReadInt32());
                }
            }else CollisionXnb.ReadTexture(Path.ChangeExtension(path,".xnb"),(reader,w,h)=>{
                size[0]=w;size[1]=h;reader.BaseStream.Position=reader.BaseStream.Length;
            });
            if(size.Min()<1||size.Max()>32768)throw new InvalidDataException("Invalid atlas dimensions");
            return size;
        }
        private void ExpandAssets()
        {
            var known=new Dictionary<string,string>();
            foreach(var e in root.Descendants().Where(x=>(x.Name=="Sprite"||x.Name=="Animation"||x.Name=="Notification")&&x.Attribute("src")!=null).ToArray()){
                string path=Take(e,"src");
                if(path.Contains("*"))throw new InvalidDataException("Build PNG sequences in Worldsmith Extension first");
                var asset=E("Asset","path",path);
                foreach(var name in new[]{"grid","cellSize","frames","fps","columns","rows"})
                    if(e.Attribute(name)!=null)asset.SetAttributeValue(name,Take(e,name));
                string key=asset.ToString(),nameId;
                if(!known.TryGetValue(key,out nameId)){
                    known.Add(key,nameId=Unique());asset.SetAttributeValue("id",nameId);Section("Assets").Add(asset);
                }
                e.SetAttributeValue("asset",nameId);
            }
            foreach(var asset in root.Elements("Assets").Elements("Asset")){
                if(asset.Attribute("src")!=null)asset.SetAttributeValue("path",Take(asset,"src"));
                bool cells=asset.Attribute("cellSize")!=null;
                if(!cells&&asset.Attribute("grid")==null)continue;
                var size=Take(asset,cells?"cellSize":"grid").Split(',').Select(int.Parse).ToArray();
                if(size.Length!=2||size.Min()<1)throw new InvalidDataException("Expected two positive dimensions");
                if(cells){
                    var image=Dimensions(Attr(asset,"path"));
                    for(int i=0;i<2;i++){
                        if(image[i]%size[i]!=0)throw new InvalidDataException("Partial atlas cell in "+Attr(asset,"path"));
                        size[i]=image[i]/size[i];
                    }
                }
                asset.SetAttributeValue("columns",size[0]);asset.SetAttributeValue("rows",size[1]);
                if(asset.Attribute("frames")==null)asset.SetAttributeValue("frames",checked(size[0]*size[1]));
            }
        }
    }
}
