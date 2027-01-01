using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace WorldsmithExtension
{
    internal static class SceneAtlases
    {
        internal static void Pack(string output, StudioBuildCache cache)
        {
            var source=MegaMappingExpansion.MappingFiles.FindSettings(output);
            if(source==null)return;
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var built=new HashSet<string>();
            var files=new Queue<string>();
            files.Enqueue(source.FilePath);
            string boundary=Path.GetFullPath(output).TrimEnd('\\','/')+Path.DirectorySeparatorChar;
            while(files.Count>0){
                string path=Path.GetFullPath(files.Dequeue());
                if(!path.StartsWith(boundary,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Scene include outside map");
                if(!seen.Add(path))continue;
                Files.RequirePhysicalPath(path);
                var doc=Files.Xml(path);
                bool changed=false;
                foreach(var include in doc.Descendants("Include").Where(x=>x.Parent.Name=="MappingSettings"||x.Parent.Name=="MappingFragment"))
                    files.Enqueue(Path.Combine(Path.GetDirectoryName(path),(string)include.Attribute("src")));
                foreach(var node in doc.Descendants().Where(x=>x.Name=="Animation"||x.Name=="Sprite"||x.Name=="Notification")){
                    string pattern=(string)node.Attribute("src");
                    if(pattern==null||!pattern.EndsWith("/*.png",StringComparison.OrdinalIgnoreCase))continue;
                    string folder=MegaMappingExpansion.MappingFiles.NormalizeAssetPath(output,path,pattern.Substring(0,pattern.Length-6));
                    string dir=Path.GetFullPath(Path.Combine(output,folder));
                    if(!dir.StartsWith(boundary,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Frames outside map");
                    Files.RequirePhysicalPath(dir);
                    var frames=Directory.EnumerateFiles(dir,"*.png").OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).Take(4097).ToArray();
                    if(frames.Length<1||frames.Length>4096)throw new InvalidDataException(pattern+" needs 1..4096 frames");
                    foreach(var frame in frames)Files.RequirePhysicalPath(frame);
                    string hash;
                    using(var sha=SHA256.Create())
                        hash=BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes("atlas1:"+string.Join(",",frames.Select(Files.Hash))))).Replace("-","");
                    string rel="mme-assets/atlas-"+hash+".png",dest=Path.Combine(output,rel);
                    Files.RequirePhysicalPath(dest);
                    int w,h;
                    using(var first=Image.FromFile(frames[0])){w=first.Width;h=first.Height;}
                    int cols=Math.Min(8192/w,Math.Max((int)Math.Ceiling(Math.Sqrt(frames.Length)),(int)Math.Ceiling((double)frames.Length*h/8192)));
                    if(cols<1||cols>256)throw new InvalidDataException("Atlas too wide");
                    int rows=(frames.Length+cols-1)/cols;
                    if(rows>256||rows*h>8192||(long)cols*w*rows*h>16777216)throw new InvalidDataException("Atlas exceeds texture budget");
                    if(built.Add(rel)){
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        if(File.Exists(dest))throw new InvalidDataException("Reserved generated atlas path "+rel);
                        if(cache==null||!cache.Atlas(rel,dest)){
                            using(var image=new Bitmap(cols*w,rows*h,PixelFormat.Format32bppArgb)){
                                using(var g=Graphics.FromImage(image)){
                                    g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                                    for(int i=0;i<frames.Length;i++)using(var cell=Image.FromFile(frames[i])){
                                        if(cell.Width!=w||cell.Height!=h)throw new InvalidDataException("Unequal frame sizes in "+pattern);
                                        g.DrawImageUnscaled(cell,i%cols*w,i/cols*h);
                                    }
                                }
                                image.Save(dest,ImageFormat.Png);
                            }
                        }
                    }
                    node.SetAttributeValue("src",rel);node.SetAttributeValue("grid",cols+","+rows);
                    node.SetAttributeValue("frames",frames.Length);changed=true;
                }
                // cached play builds can share files. replace the output link before writing
                if(changed){
                    string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                    try{doc.Save(tmp);File.Replace(tmp,path,null);}
                    finally{if(File.Exists(tmp))File.Delete(tmp);}
                }
            }
        }
    }
}
