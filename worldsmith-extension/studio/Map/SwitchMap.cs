using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal static partial class BlockNames
    {
        static readonly Lazy<Dictionary<int,string>> colors = new Lazy<Dictionary<int,string>>(Load);
        internal static Dictionary<int,string> ByColor { get { return colors.Value; } }
        internal static readonly string[] Families = "Basic Group Sequence Auto Countdown Jump Sand Threshold".Split(' ');
        static Dictionary<int,string> Load()
        {
            var codes=new Dictionary<int,string>();
            foreach(string item in Entries) codes.Add(Convert.ToInt32(item.Substring(0,6),16),item.Substring(7));
            foreach(var pair in new Dictionary<string,int>{{"Auto",110},{"Basic",120},{"Countdown",130},{"Jump",170}})
                for(int n=1;n<=30;n++)
                {
                    codes.Add(238<<16|pair.Value<<8|n,pair.Key+"ConveyorOn "+n);
                    codes.Add(n<<16|pair.Value<<8|238,pair.Key+"ConveyorOff "+n);
                }
            return codes;
        }
        internal static string Describe(int rgb,string fallback)
        {
            string label;
            return ByColor.TryGetValue(rgb&0xffffff,out label) ? label+"   "+fallback : fallback;
        }
    }

    internal sealed class SwitchMap
    {
        internal const string Config="switchBlocksMod/blocks.xml";
        internal const string Prefix="switchBlocksMod/saves/";
        internal bool Enabled, State=true;
        internal string Family="Basic";
        internal int Id=1;
        internal static bool Definition(string key)
        {
            if (!key.StartsWith(Prefix,StringComparison.OrdinalIgnoreCase)) return false;
            string name=key.Substring(Prefix.Length);
            return Regex.IsMatch(name,@"\A(?:(?:seeds|resets)_(?:basic|countdown|group|sequence)|cache_(?:group|sequence)|deactivates_group|durations_(?:auto|countdown)|warp_auto)\.sav\z",RegexOptions.IgnoreCase);
        }
        internal static string SeedPath(string family)
        {
            return Prefix+"seeds_"+family.ToLowerInvariant()+".sav";
        }
        internal static int Code(int room,int x,int y)
        {
            if(room<1||room>4096||x<0||x>=60||y<0||y>=45)throw new IOException("Choose a room and a tile inside its 60 × 45 grid.");
            return room*10000+x*100+y;
        }
        internal static void Assign(XElement file,int code,int id)
        {
            if(id<1)throw new IOException("Group IDs start at 1.");
            var seeds=MapContent.Find(file,"_seeds",true);
            var rows=seeds.Elements("_seed").Where(n=>MapContent.Number(n,"_position")==code).ToArray();
            if(rows.Length>1)throw new IOException("Duplicate switch seed at "+code);
            if(rows.Length==0)seeds.Add(new XElement("_seed",new XElement("_position",code),new XElement("_id",id)));
            else rows[0].SetElementValue("_id",id);
        }
        internal static void CheckRules(XElement file, int count, string element)
        {
            var used = new HashSet<int>();
            foreach (var row in file.Elements(element+"s").Elements(element))
            {
                int pos = MapContent.Number(row,"_position");
                if (pos/10000 < 1 || pos/10000 > count || pos%100 >= 45 || pos/100%100 >= 60 || !used.Add(pos))
                    throw new InvalidDataException("Invalid or duplicate tile in " + file.Name + " at " + pos);
                if (file.Name.LocalName.StartsWith("Durations"))
                    MapContent.DecimalField(row,"_duration",.001f,100000);
                else if (file.Name == "WarpsAuto")
                {
                    MapContent.DecimalField(row,"_warp/X",float.MinValue,float.MaxValue);
                    MapContent.DecimalField(row,"_warp/Y",float.MinValue,float.MaxValue);
                }
                else
                {
                    var ids = new HashSet<int>();
                    foreach (var id in row.Elements("_id"))
                    {
                        int n;
                        if (!int.TryParse(id.Value,out n) || n < 1 || !ids.Add(n))
                            throw new InvalidDataException("Check the IDs at " + pos);
                    }
                    if (ids.Count == 0 || element == "_seed" && ids.Count != 1)
                        throw new InvalidDataException("Choose a target ID at " + pos);
                }
            }
        }

        internal static void CheckSeeds(XElement file, int count)
        {
            CheckRules(file,count,"_seed");
        }

        internal static bool AtTime(string family,XElement entry,int tick,bool initial,int stat)
        {
            Func<string,int,int> ticks=(key,defaultValue)=>{
                double d;
                return JumpTool.Number(MapContent.Read(entry,key),out d) && d>=0 && d<100000 ?
                    Math.Max(1,(int)Math.Floor(d/.017+.5)) : defaultValue;
            };
            int duration=ticks("Duration",176);
            if(family=="Auto")return tick%(duration+ticks("DurationOff",duration))<duration;
            if(family=="Countdown")return initial && tick<duration;
            if(family=="Threshold")
            {
                string type=MapContent.Read(entry,"Stat","Falls");
                if(type=="Time")return tick>=ticks("Count",1);
                return stat>=("Victory Boots Ring BootsRing".Split(' ').Contains(type)?1:MapContent.Number(entry,"Count",1));
            }
            return initial;
        }

        sealed class Snapshot
        {
            internal int[] Input,Output;
            internal ImageSource Ink;
            internal string Seeds;
        }
        readonly Dictionary<int,Snapshot> frames=new Dictionary<int,Snapshot>();
        internal void Refresh() { frames.Clear(); }
        internal int[] Project(Document doc,int[] pixels)
        {
            int room=doc.Project.Screen;
            string seeds;
            doc.Data.Texts.TryGetValue(SeedPath(Family),out seeds);
            Snapshot frame;
            if(frames.TryGetValue(room,out frame)&&frame.Input==pixels&&frame.Seeds==seeds)return frame.Output;
            var result=(int[])pixels.Clone();
            var ink=new int[result.Length];
            bool groups=Family=="Group"||Family=="Sequence";
            int[] ids=new int[2700];
            if(groups && seeds!=null)
            {
                foreach(var row in MapProject.Parse(seeds).Descendants("_seed"))
                {
                    int pos=MapContent.Number(row,"_position");
                    if(pos/10000!=room || pos%100>=45 || pos/100%100>=60)continue;
                    int first=pos%100*60+pos/100%100;
                    int basePixel=pixels[first/60*3840+first%60*8];
                    string variant;
                    if(!BlockNames.ByColor.TryGetValue(basePixel&0xffffff,out variant) || !variant.StartsWith(Family))continue;
                    int group=MapContent.Number(row,"_id");
                    if(group<=0)continue;
                    var queue=new Queue<int>();queue.Enqueue(first);
                    while(queue.Count>0)
                    {
                        int n=queue.Dequeue();
                        if(ids[n]!=0)continue;
                        string code;
                        if(!BlockNames.ByColor.TryGetValue(pixels[n/60*3840+n%60*8]&0xffffff,out code) ||
                            !code.StartsWith(Family) || code.Last()!=variant.Last())continue;
                        ids[n]=group;
                        if(n%60>0)queue.Enqueue(n-1);
                        if(n%60<59)queue.Enqueue(n+1);
                        if(n>=60)queue.Enqueue(n-60);
                        if(n<2640)queue.Enqueue(n+60);
                    }
                }
            }
            for(int i=0;i<result.Length;i++)
            {
                string key;
                if(TerrainInk.Empty(pixels[i])||!BlockNames.ByColor.TryGetValue(pixels[i]&0xffffff,out key)||!key.StartsWith(Family))continue;
                int id=ids[i/3840*60+i%480/8];
                if(groups && id!=Id)continue;
                bool trigger=key.Contains("Lever")||key.Contains("Reset")||key.Contains("SingleUse")||key.Contains("Deactivate")||key.Contains("WindEnable")||key.Contains("ChangeDuration");
                bool solid=trigger ? key.Contains("Solid") : key.Contains("Off") ? !State : State;
                int material=key.Contains("Snow")?0xffff00:key.Contains("Ice")?0x00ffff:
                    key.Contains("Sand")&&!trigger?0xff6a00:key.Contains("Water")?0x00aaaa:key.Contains("Slope")?0xff0000:0;
                if(key.Contains("Warp")||key.Contains("MoveUp")||key.Contains("InfinityJump")||key.Contains("Conveyor"))
                    result[i]=solid?pixels[i]:0;
                else result[i]=solid ? unchecked((int)0xff000000)|material : 0;
                ink[i]=trigger ? unchecked((int)0xccffd66a) : solid ? unchecked((int)0xcb40dab0) : unchecked((int)0x64313c50);
            }
            if(frames.Count>=24)frames.Clear();
            frames[room]=new Snapshot {Input=pixels,Output=result,Seeds=seeds,Ink=Storage.Bitmap(480,360,ink)};
            return result;
        }
        internal void Draw(DrawingContext g,Document doc,int[] cells)
        {
            Project(doc,cells);
            g.DrawImage(frames[doc.Project.Screen].Ink,new Rect(0,0,480,360));
        }
    }
}
