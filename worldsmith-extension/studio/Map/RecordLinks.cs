using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        string RoomTitle(int number)
        {
            if(number<1 || number>Doc.Project.Count)return "Outside map";
            return entries==null || entries.Length<number?"Room "+number:"Room "+entries[number-1];
        }
        void RoomPreview(int number)
        {
            var room=Doc.Session.Room(number);
            var view=new Image{Source=Storage.Bitmap(480,360,room.Data.Art(room.Data.Frame)),Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(view,BitmapScalingMode.NearestNeighbor);
            Ui.Dialog(this,RoomTitle(number),view,520,422).ShowDialog();
        }

        string RoomChoice()
        {
            var options=Enumerable.Range(1,Doc.Project.Count).ToDictionary(n=>RoomTitle(n));
            string key=Pick("Room",options.Keys);
            return key==null?null:options[key].ToString();
        }

        void RoomLinks(ContentPage page,TextBox input)
        {
            var links=new WrapPanel();
            var preview=B("",()=>RoomPreview(Ui.Int(input.Text,1,Doc.Project.Count)),"Preview room");
            Action render=()=>{
                int n;
                bool valid=int.TryParse(input.Text,out n) && n>0 && n<=Doc.Project.Count;
                preview.IsEnabled=valid;
                preview.Content=valid?RoomTitle(n):"Inactive";
                preview.MaxWidth=215;
            };
            input.TextChanged+=(s,e)=>render();
            render();
            links.Children.Add(preview);
            links.Children.Add(B("…",()=>{var chosen=RoomChoice();if(chosen!=null)input.Text=chosen;},"Choose room"));
            page.Fields.Children.Add(links);
        }

        void AssetLink(Panel panel,Func<string> path,Func<bool> pending=null)
        {
            var actions=new WrapPanel();
            actions.Children.Add(B("Preview",()=>PreviewAsset(path())));
            actions.Children.Add(B("Source",()=>{
                string local=path();
                if (pending!=null && pending())throw new IOException("Apply or cancel the current edits before opening another tool.");
                BrowseAssets(local);
            },"Open in Assets and inspect uses"));
            actions.Children.Add(B("Copy path",()=>Clipboard.SetText(path())));
            panel.Children.Add(actions);
        }

        void PreviewAsset(string local)
        {
            string path=Doc.Project.FileAt(local);
            if (Directory.Exists(path))
            {
                path=Directory.GetFiles(path,"*.png").OrderBy(p=>p).FirstOrDefault();
                if(path==null)throw new IOException("No PNG in "+local);
            }
            if(path.EndsWith(".png",StringComparison.OrdinalIgnoreCase))
            {
                var image=new Image{Source=new PreviewTextures().Sheet(Doc,path,0xffffff,Asset),Stretch=Stretch.Uniform};
                RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.NearestNeighbor);
                Ui.Dialog(this,local,image,520,400).ShowDialog();
            }
            else if(File.Exists(path))SoundPreview(path);
            else throw new IOException("Missing "+local+". Check the project and its dependencies.");
        }

        void SoundPreview(string path)
        {
            if(path.EndsWith(".xnb",StringComparison.OrdinalIgnoreCase))throw new IOException("Preview compiled audio in Play.  "+path);
            var audio=new MediaPlayer();
            var pane=new StackPanel();
            var title=Ui.Label(path,Ui.Muted);
            title.TextWrapping=TextWrapping.Wrap;
            pane.Children.Add(title);
            var buttons=Ui.Row();pane.Children.Add(buttons);
            buttons.Children.Add(B("▶ Play",()=>{audio.Position=TimeSpan.Zero;audio.Play();}));
            buttons.Children.Add(B("Stop",audio.Stop));
            buttons.Children.Add(B("Copy path",()=>Clipboard.SetText(path)));
            audio.MediaFailed+=(s,e)=>title.Text=e.ErrorException.Message;
            try
            {
                audio.Open(new Uri(path)); audio.Play();
                Ui.Dialog(this,"Sound",pane,446,190).ShowDialog();
            }
            finally{audio.Close();}
        }

        FrameworkElement SoundControl(XElement entry,string field,string[] names)
        {
            var row=Ui.Grid("* Auto Auto","Auto");
            var choice=SoundChoice(entry,field,names);
            bool music=field=="song_name";
            Func<string> resolve=()=>{
                string game=PreparedMap.Game(AppDomain.CurrentDomain.BaseDirectory);
                var dir=Doc.Project.FileAt(music?"audio/music/event_music":"audio/background");
                var folders=new[]{dir,game==null?null:Path.Combine(game,"Content",music?"audio/event_sfx":"audio/background")};
                foreach(var folder in folders.Where(Directory.Exists))
                    foreach(var path in Directory.GetFiles(folder))
                        if(string.Equals(Path.GetFileNameWithoutExtension(path),choice.Text,StringComparison.OrdinalIgnoreCase) &&
                           new[]{".wav",".mp3",".ogg",".xnb"}.Contains(Path.GetExtension(path).ToLowerInvariant()))return path;
                throw new IOException("No local sound file for "+choice.Text);
            };
            Ui.Put(row,choice,0,0);
            Ui.Put(row,B("▶",()=>SoundPreview(resolve()),"Preview"),1,0);
            Ui.Put(row,B("↗",()=>SourceView(choice.Text,resolve()+"\n\n"+entry),"Resolved file and source"),2,0);
            return row;
        }

        void LinkTarget(CanvasObject item)
        {
            var el=item.Element;
            string relative=(string)el.Attribute("path");
            if(relative!=null && (el.Name=="Asset" || el.Name=="Sound" || el.Name=="AudioZone" || el.Name=="SurfaceSound"))
                AssetLink(side,()=>relative);
            if(el.Name=="PropData" || el.Name=="Layer" && el.Element("texture")!=null || el.Name=="RaymanData")
                AssetLink(side,()=>el.Name=="PropData"?"props/textures/"+el.Element("type").Value+".png":
                    el.Name=="Layer"?"screens/scrolling/textures/"+el.Element("texture").Value+".png":
                    "props/hidden_walls/textures/"+(string)el.Element("texture_name")+".png");
            if(el.Name=="SideLink")
            {
                var n=(int?)el.Attribute("target")??0;
                if(n>0 && n<=Doc.Project.Count)side.Children.Add(B("→ "+RoomTitle(n),()=>{RememberObject();Screen(n);}));
            }
            if(el.Name=="Platform" && el.Attribute("profile")!=null)
            {
                var path=new ObjectPath(item);
                var ids=el.Parent.Elements("Profile").Where(p=>(string)p.Attribute("motion")== (string)path.Motion.Attribute("id")).Attributes("id").Select(a=>a.Value).ToArray();
                var records=el.Parent.Elements("Platform").Where(p=>ids.Contains((string)p.Attribute("profile"))).ToArray();
                side.Children.Add(B("Uses of "+(string)path.Motion.Attribute("id")+" · "+records.Length,()=>{
                    var title=records.ToDictionary(n=>RoomTitle((int)n.Attribute("screen"))+"   ·   "+(string)n.Attribute("id"));
                    var key=Pick("Shared motion",title.Keys);
                    if(key!=null){RememberObject();RevealRecord(SceneIndex.Record(item.Source,title[key]),true);}
                }));
            }
        }
        string liveObjectState;
        TextBlock objectState;
        void SyncObjectState()
        {
            if (objectState==null || Doc==null || !Doc.Map)return;
            string stage=Doc.Dirty?"Draft":"Saved";
            if(LiveLink.Matches(Doc))stage+="   ·   "+(LiveLink.OfferRestart?"Restart required":
                !LiveLink.Connected || !LiveLink.WorldReady?LiveLink.Status:LiveLink.Pending?
                    (String.IsNullOrEmpty(LiveLink.PendingCaption)?LiveLink.Status:LiveLink.PendingCaption):"Applied in Play");
            var selected=View.Selected.FirstOrDefault();
            var hidden=selected!=null && (!View.ShowObjects || !View.CurrentScene.IsVisible(selected));
            string next=(hidden?"Editor hidden   ·   ":"")+stage;
            if(next!=liveObjectState){liveObjectState=next;objectState.Text=next;}
        }
    }
}