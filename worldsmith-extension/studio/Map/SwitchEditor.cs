using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        void SwitchSound(ContentPage page, string sound)
        {
            page.RequireOwner();
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Switch sound|*.wav;*.xnb" };
            if (dialog.ShowDialog(this) != true) return;
            var dest = Doc.Project.FileAt("switchBlocksMod/audio/" + sound);
            foreach (string ext in new[] { ".wav", ".xnb" })
                if (File.Exists(dest+ext) || page.Imports.ContainsKey(dest+ext) || PreviewTextures.Staged(Doc,dest+ext) != null)
                    throw new IOException("Already assigned. Replace the source in switchBlocksMod/audio/" + sound + ext);
            page.Imports.Add(dest+Path.GetExtension(dialog.FileName).ToLowerInvariant(),File.ReadAllBytes(dialog.FileName));
        }

        void SwitchEditor()
        {
            RequireMap();
            var doc=Doc;
            var state=doc.Session.Switches;
            var page=new ContentPage(this);
            var xml=page.Xml(SwitchMap.Config,"<Blocks/>");
            if(xml.Name!="Blocks") throw new IOException("Expected Blocks in "+SwitchMap.Config);
            var family=new ComboBox {ItemsSource=BlockNames.Families, SelectedItem=state.Family,MinWidth=128,Height=28};
            page.Top.Children.Add(family);
            page.Top.Children.Add(B("Visuals…",()=>{
                if(page.Pending)throw new IOException("Apply the switch settings before editing visuals.");
                SwitchVisuals();
            }));
            Action<XElement> save=root=>{
                if(root!=xml)
                {
                    SwitchMap.CheckSeeds(root,doc.Project.Count);
                    return;
                }
                foreach(string kind in BlockNames.Families)
                {
                    if(root.Elements(kind).Count()>1)throw new IOException("Duplicate "+kind+" settings.");
                    foreach(var tag in root.Elements(kind).Descendants().Where(n=>new[]{"Duration","DurationOff","Cooldown","Multiplier","Count"}.Contains(n.Name.LocalName)))
                    {
                        double n;
                        if(!JumpTool.Number(tag.Value,out n)||n<0 || tag.Value.Contains(","))
                            throw new IOException(kind+" · "+tag.Name+" needs a positive number with a decimal point.");
                    }
                }
            };
            Action sync=()=>{ state.Refresh(); View.InvalidateVisual(); };
            Action redraw=null;
            redraw=()=>
            {
                page.RequireOwner();
                page.Fields.Children.Clear();
                string kind=state.Family=(string)family.SelectedItem;
                sync();
                var settings=xml.Element(kind)??new XElement(kind);
                // attach on first change so browsing the families leaves existing maps alone
                if(settings.Parent==null)
                    settings.Changed+=(s,e)=>{ if(settings.Parent==null)xml.Add(settings); };
                var names=BlockNames.ByColor.Where(kv=>kv.Value.StartsWith(kind,StringComparison.Ordinal)).ToArray();
                var brush=new ComboBox { MinHeight=28,MaxDropDownHeight=350,Margin=new Thickness(4),IsTextSearchEnabled=true };
                foreach(var item in names)
                {
                    var option=new ComboBoxItem {Content=item.Value+"   #"+item.Key.ToString("X6"),Tag=item.Key};
                    brush.Items.Add(option);
                    if((Paint.Color&0xffffff)==item.Key)brush.SelectedItem=option;
                }
                if(brush.SelectedIndex<0)brush.SelectedIndex=0;
                page.Fields.Children.Add(brush);
                var actions=new WrapPanel();
                page.Fields.Children.Add(actions);
                actions.Children.Add(B("Paint",()=>{
                    if(page.Pending)throw new IOException("Apply the pending settings before painting.");
                    Mode("Terrain");SetColor((int)((ComboBoxItem)brush.SelectedItem).Tag|unchecked((int)0xff000000));
                }));
                actions.Children.Add(B("Sample",()=>{
                    var l=D.Layers.Single(p=>p.Role=="Collision");
                    var index=Math.Max(0,Math.Min(359,View.CursorY))*480+Math.Max(0,Math.Min(479,View.CursorX));
                    int rgb=l.Cels[0][index]&0xffffff;
                    var match=brush.Items.Cast<ComboBoxItem>().FirstOrDefault(n=>(int)n.Tag==rgb);
                    if(match==null)throw new IOException("Point at a "+kind+" block first.");
                    brush.SelectedItem=match;
                }));
                var on=B("Preview",()=>{state.Enabled=!state.Enabled;sync();redraw();});
                on.Background=Ui.Brush(state.Enabled?Ui.Active:Ui.Body);
                actions.Children.Add(on);
                var status=Ui.Label("",Ui.Accent);
                status.Margin=new Thickness(4);
                page.Fields.Children.Add(status);
                int ticks=0, value=0;
                bool active=state.State;
                var timeline=new Slider {Minimum=0,Maximum=1200,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(5)};
                Action step=()=>{
                    state.Enabled=true;
                    state.State=SwitchMap.AtTime(kind,settings,ticks,active,value);
                    status.Text=(state.State?"On":"Off")+"   ·   "+ticks+" ticks   ·   "+(ticks*.017).ToString("0.000")+" s";
                    on.Background=Ui.Brush(Ui.Active);sync();
                };
                timeline.ValueChanged+=(s,e)=>{ticks=(int)timeline.Value;step();};
                page.Fields.Children.Add(timeline);
                var controls=new WrapPanel();
                controls.Children.Add(B(kind=="Jump"?"Jump":kind=="Sand"?"Contact":"Toggle",()=>{active=!active;ticks=0;timeline.Value=0;step();}));
                controls.Children.Add(B("+1 tick",()=>timeline.Value++));
                controls.Children.Add(B("Reset",()=>{active=true;value=0;ticks=0;timeline.Value=0;step();}));
                page.Fields.Children.Add(controls);
                if(kind=="Threshold") page.Field("Stat input","0",v=>{if(int.TryParse(v,out value))step();});
                if(state.Enabled)status.Text=state.State?"On":"Off";
                if(kind=="Group" || kind=="Sequence")
                {
                    page.Group(kind=="Group"?"GROUP SEEDS":"SEQUENCE ORDER");
                    var path=SwitchMap.SeedPath(kind);
                    var file=page.Xml(path,"<Seeds"+kind+"><_seeds/></Seeds"+kind+">");
                    if(file.Name!="Seeds"+kind)throw new IOException("Unexpected seed file "+path);
                    var id=page.Field(kind=="Group"?"Group ID":"Order",state.Id.ToString(),v=>{
                        int parsed;if(int.TryParse(v,out parsed)&&parsed>0){state.Id=parsed;sync();}
                    });
                    var x=page.Field("Tile X","0",v=>{});
                    var y=page.Field("Tile Y","0",v=>{});
                    int room=doc.Project.Screen;
                    var address=page.Field("Room",room.ToString(),v=>{});
                    var canvas=page.Preview((px,py)=>{x.Text=(px/8).ToString();y.Text=(py/8).ToString();});
                    var records=new ListBox {MaxHeight=128,Background=Ui.Brush(Ui.Dark),Foreground=Ui.Brush(Ui.Text)};
                    Action update=()=>{
                        page.DrawRoom(canvas,room);
                        var visible=doc.Session.Room(room);
                        var layer=visible.Data.Layers.FirstOrDefault(l=>l.Role=="Collision");
                        if(layer!=null)
                            ContentPage.Draw(canvas,Storage.Bitmap(480,360,TerrainInk.Build(layer.Cels[0],visible.Project.Step,"Overlay",null,null)),0,0);
                        records.Items.Clear();
                        foreach(var entry in file.Descendants("_seed").OrderBy(n=>MapContent.Number(n,"_id")))
                        {
                            int code=MapContent.Number(entry,"_position"),n=code/10000,a=code/100%100,b=code%100;
                            int group=MapContent.Number(entry,"_id");
                            records.Items.Add(new ListBoxItem {Content=group+"   ·   Room "+n+"   ·   "+a+", "+b,Tag=entry});
                            if(room==n)ContentPage.Box(canvas,a*8,b*8,8,8);
                        }
                    };
                    Action go=()=>{
                        room=Ui.Int(address.Text,1,doc.Project.Count);
                        update();
                    };
                    address.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;Try(go);}};
                    records.SelectionChanged+=(s,e)=>{
                        var selected=records.SelectedItem as ListBoxItem;
                        if(selected==null)return;
                        var entry=(XElement)selected.Tag;
                        int pos=MapContent.Number(entry,"_position");id.Text=MapContent.Read(entry,"_id");
                        if(pos/10000!=room && pos/10000>0 && pos/10000<=doc.Project.Count)
                        {
                            address.Text=(pos/10000).ToString();
                            go();
                            records.SelectedItem=records.Items.Cast<ListBoxItem>().FirstOrDefault(r=>r.Tag==entry);
                        }
                        if(pos/10000==room){x.Text=(pos/100%100).ToString();y.Text=(pos%100).ToString();}
                    };
                    var seeds=new WrapPanel();
                    seeds.Children.Add(B("View room",go));
                    seeds.Children.Add(B("Choose…",()=>{
                        var options=file.Descendants("_id").Select(n=>n.Value).Distinct().OrderBy(n=>n).ToArray();
                        var choice=Pick("Existing IDs",options);
                        if(choice!=null)id.Text=choice;
                    }));
                    seeds.Children.Add(B("Used by",()=>{
                        var hits=file.Descendants("_id").Where(n=>n.Value==id.Text).Select(n=>n.Parent).ToList();
                        var options=hits.Select((n,i)=>new{Entry=n,Code=MapContent.Number(n,"_position"),Index=i}).ToDictionary(p=>
                            RoomTitle(p.Code/10000)+" · "+(p.Code/100%100)+", "+(p.Code%100)+"  #"+(p.Index+1));
                        var pick=Pick("Group "+id.Text,options.Keys);
                        if(pick==null)return;
                        var pos=options[pick].Code;address.Text=(pos/10000).ToString();go();
                        records.SelectedItem=records.Items.Cast<ListBoxItem>().FirstOrDefault(r=>r.Tag==options[pick].Entry);
                    }));
                    seeds.Children.Add(B("Source",()=>SourceView(path,file.ToString()),path));
                    seeds.Children.Add(B("New ID",()=>{
                        id.Text=(file.Descendants("_seed").Select(r=>MapContent.Number(r,"_id")).DefaultIfEmpty().Max()+1).ToString();
                    }));
                    seeds.Children.Add(B("Assign",()=>{
                        if(room!=Ui.Int(address.Text,1,doc.Project.Count))throw new IOException("View the selected room first.");
                        int cx=Ui.Int(x.Text,0,59),cy=Ui.Int(y.Text,0,44);
                        var layer=doc.Session.Room(room).Data.Layers.Single(l=>l.Role=="Collision");
                        string label;
                        if(!BlockNames.ByColor.TryGetValue(layer.Cels[0][cy*3840+cx*8]&0xffffff,out label)||
                            !label.StartsWith(kind)||!"ABCD".Contains(label.Last()))
                            throw new IOException("Choose a "+kind+" A–D tile.");
                        SwitchMap.Assign(file,SwitchMap.Code(room,cx,cy),Ui.Int(id.Text,1,999999));update();
                    }));
                    seeds.Children.Add(B("Remove",()=>{
                        if(records.SelectedItem==null)return;
                        ((XElement)((ListBoxItem)records.SelectedItem).Tag).Remove();update();
                    }));
                    page.Fields.Children.Add(seeds);
                    page.Fields.Children.Add(records);update();
                }
                if(kind!="Jump" && kind!="Sand" && kind!="Threshold")
                {
                    page.Fields.Children.Add(B("Tile rules…",()=>{
                        if(page.Pending)throw new IOException("Apply the current changes first.");
                        SwitchRules(kind);
                    }));
                }
                var audio=new WrapPanel();
                string sound = kind.ToLowerInvariant();
                audio.Children.Add(B("Flip sound…",()=>SwitchSound(page,sound+"Flip")));
                if(kind=="Auto"||kind=="Countdown")audio.Children.Add(B("Warning sound…",()=>SwitchSound(page,sound+"Warn")));
                page.Fields.Children.Add(audio);
                page.Group("SETTINGS");
                if(kind=="Threshold")
                {
                    page.Select("Stat",settings,"Stat","Falls Jumps Time Session Victory Boots Ring BootsRing");
                    page.Field("Count",settings,"Count","1");
                }
                if("Auto Countdown Group Sequence".Split(' ').Contains(kind))
                    page.Field("Duration (s)",settings,"Duration",kind=="Auto"||kind=="Countdown"?"3":"0");
                if(kind=="Auto")page.Field("Off time (s)",settings,"DurationOff",MapContent.Read(settings,"Duration","3"));
                if(kind=="Auto"||kind=="Countdown")
                {
                    page.Field("Warnings",settings,"Warn/Count","2");
                    page.Field("Warning (s)",settings,"Warn/Duration","1");
                }
                if(kind=="Jump")page.Field("Cooldown",settings,"Cooldown","0");
                if(kind=="Sequence")page.Field("Active IDs",settings,"DefaultActive");
                page.Field("Multiplier",settings,"Multiplier","1");
                page.Field("Lever sides off",settings,"LeverSideDisable");
                if(kind=="Group"||kind=="Sequence")page.Field("Block sides off",settings,"PlatformSideDisable");
                if("Basic Auto Countdown Jump Threshold".Split(' ').Contains(kind))page.Flag("Force unsafe switches",settings,"ForceStateSwitch");
                if(kind=="Basic"){page.Flag("Carry over saves",settings,"SaveCarriesOver");page.Flag("Switch on press",settings,"CanSwitchOnPress");}
                if(kind=="Jump")page.Flag("Allow jumping in air",settings,"CanJumpInAir");
                if(kind=="Countdown")page.Flag("Reset single-use",settings,"SingleUseReset");
                if(kind=="Sand")page.Flag("Use sand v2",settings,"IsV2");
                if(kind=="Sequence")page.Flag("Disable on leaving",settings,"DisableOnLeaving");
            };
            family.SelectionChanged+=(s,e)=>Try(redraw);
            redraw();
            page.Show("Switch Blocks",SwitchMap.Config,save);
        }

        void SwitchRules(string family)
        {
            var kinds=new List<string>();
            if(family=="Basic" || family=="Countdown")kinds.Add("Single-use ID");
            if(family!="Auto")kinds.Add("Reset");
            if(family=="Group")kinds.Add("Deactivate");
            if(family=="Countdown" || family=="Auto")kinds.Add("Duration");
            if(family=="Auto")kinds.Add("Warp");
            string choice=kinds.Count==1?kinds[0]:Pick(family+" · Tile rules",kinds);
            if(choice==null)return;
            bool list=choice=="Reset" || choice=="Deactivate";
            string element=list?"_"+choice.ToLowerInvariant():"_seed";
            string prefix=choice=="Single-use ID"?"Seeds":choice+"s";
            string folder=choice=="Warp"?"warp":prefix.ToLowerInvariant();
            string path=SwitchMap.Prefix+folder+"_"+family.ToLowerInvariant()+".sav";
            var page=new ContentPage(this);
            var root=page.Xml(path,new XElement(prefix+family,new XElement(element+"s")).ToString());
            if(root.Name!=prefix+family || root.Element(element+"s")==null)
                throw new IOException("Check the saved format in "+path+" before editing.");
            int here=Doc.Project.Screen;
            page.Records(root,element+"s",element,()=>{
                var entry=new XElement(element,new XElement("_position",SwitchMap.Code(here,0,0)));
                if(choice=="Duration")entry.Add(new XElement("_duration","3"));
                else if(choice=="Warp")entry.Add(new XElement("_warp",new XElement("X",0),new XElement("Y",0)));
                else entry.Add(new XElement("_id",1));
                return entry;
            },entry=>{
                int pos=MapContent.Number(entry,"_position");
                return "Room "+pos/10000+"   ·   "+pos/100%100+", "+pos%100;
            },entry=>{
                int pos=MapContent.Number(entry,"_position");
                int selected=pos/10000;
                var screen=page.Field("Room",selected.ToString(),v=>{});
                var x=page.Field("Tile X",(pos/100%100).ToString(),v=>{});
                var y=page.Field("Tile Y",(pos%100).ToString(),v=>{});
                Action draw=null;
                var canvas=page.Preview((a,b)=>{x.Text=(a/8).ToString();y.Text=(b/8).ToString();});
                draw=()=>{
                    int room,cx,cy;
                    if(!int.TryParse(screen.Text,out room)||room<1||room>Doc.Project.Count ||
                        !int.TryParse(x.Text,out cx)||cx<0||cx>=60 || !int.TryParse(y.Text,out cy)||cy<0||cy>=45)
                    {
                        entry.SetElementValue("_position",-1);
                        canvas.Children.Clear();
                        return;
                    }
                    entry.SetElementValue("_position",SwitchMap.Code(room,cx,cy));
                    page.DrawRoom(canvas,room);
                    var other=Doc.Session.Room(room);
                    var layer=other.Data.Layers.Single(l=>l.Role=="Collision");
                    ContentPage.Draw(canvas,Storage.Bitmap(480,360,TerrainInk.Build(layer.Cels[0],other.Project.Step,"Overlay",null,null)),0,0);
                    ContentPage.Box(canvas,cx*8,cy*8,8,8);
                };
                foreach(var field in new[]{screen,x,y})field.TextChanged+=(s,e)=>Try(draw);
                draw();
                if(choice=="Duration")page.Field("Seconds",entry,"_duration");
                else if(choice=="Warp")
                {
                    page.Field("Body X (px)",entry,"_warp/X");
                    page.Field("Body Y (px)",entry,"_warp/Y");
                }
                else if(list)
                    page.Field("Target IDs",String.Join(", ",entry.Elements("_id").Select(n=>n.Value)),text=>{
                        entry.Elements("_id").Remove();
                        foreach(var id in text.Split(','))entry.Add(new XElement("_id",id.Trim()));
                    });
                else page.Field("ID",entry,"_id");
            });
            page.Show(family+" · "+choice,path,xml=>SwitchMap.CheckRules(xml,Doc.Project.Count,element));
        }

        void SwitchVisuals()
        {
            RequireMap();
            var state=Doc.Session.Switches;
            string[] roles=state.Family=="Basic"||state.Family=="Countdown" ? new[]{"Platform","Lever","SingleUse","Conveyor","Sand"} :
                state.Family=="Sand" ? new[]{"Platform","Lever"} : state.Family=="Jump"||state.Family=="Auto" ? new[]{"Platform","Conveyor","Sand"} : new[]{"Platform"};
            string tag=Pick(state.Family+" · Visual",roles);
            if(tag==null)return;
            string kind=state.Family.ToLowerInvariant(), stem=char.ToLowerInvariant(tag[0])+tag.Substring(1)+"s";
            int room=Doc.Project.Screen;
            string root="switchBlocksMod/", dir=root+kind+"/", legacy=root+stem+"/"+kind+"/";
            string file=stem+room+".xml";
            if(!Directory.Exists(Doc.Project.FileAt(dir))&&Directory.Exists(Doc.Project.FileAt(legacy)))dir=legacy;
            string path=dir+file, textures=(dir==legacy?dir:root)+"textures/";
            var page=new ContentPage(this);
            var data=page.Xml(path,"<"+tag+"s/>");
            if(data.Name!=tag+"s")throw new IOException("Check the root in "+file);
            bool scroll=tag=="Sand"||tag=="Conveyor";
            bool links=tag=="SingleUse"||tag=="Platform"&&(kind=="group"||kind=="sequence");
            page.Records(data,"",tag,()=>new XElement(tag,new XElement(scroll?"Scrolling":"Texture","image"),
                new XElement("Position",new XElement("X",0),new XElement("Y",0))),
                el=>MapContent.Read(el,scroll?"Scrolling":"Texture")+" · "+MapContent.Read(el,"Position/X")+", "+MapContent.Read(el,"Position/Y"), el=>
            {
                foreach(string key in scroll?new[]{"Background","Scrolling","Foreground"}:new[]{"Texture"})
                {
                    var field=page.Field(key,el,key);
                    var folder=Doc.Project.FileAt(textures);
                    if(Directory.Exists(folder))page.Fields.Children.Add(B("Choose "+key.ToLowerInvariant()+"…",()=>{
                        var name=Pick("Texture",Directory.GetFiles(folder).Where(p=>new[]{".xnb",".png"}.Contains(Path.GetExtension(p).ToLowerInvariant())).Select(Path.GetFileNameWithoutExtension).Distinct());
                        if(name!=null)field.Text=name;
                    }));
                }
                var x=page.Field("Pixel X",el,"Position/X");
                var y=page.Field("Pixel Y",el,"Position/Y");
                bool linking=false;
                int destination=room;
                Action draw=null;
                TextBox lx=null,ly=null,screen=null;
                if(links)
                {
                    screen=page.Field("Link room",el,"Link/Screen");
                    lx=page.Field("Link tile X",el,"Link/X");
                    ly=page.Field("Link tile Y",el,"Link/Y");
                    var mode=B("Pick link on map",()=>{
                        destination=String.IsNullOrWhiteSpace(screen.Text)?room:Ui.Int(screen.Text,1,Doc.Project.Count);
                        linking=true;
                        draw();
                    });
                    page.Fields.Children.Add(mode);
                }
                var canvas=page.Preview((a,b)=>{
                    if(linking){screen.Text=destination.ToString();lx.Text=(a/8).ToString();ly.Text=(b/8).ToString();linking=false;}
                    else{x.Text=a.ToString();y.Text=b.ToString();}
                    draw();
                });
                draw=()=>{
                    if(linking)
                    {
                        page.DrawRoom(canvas,destination);
                        var other=Doc.Session.Room(destination);
                        var collision=other.Data.Layers.Single(l=>l.Role=="Collision");
                        ContentPage.Draw(canvas,Storage.Bitmap(480,360,TerrainInk.Build(collision.Cels[0],other.Project.Step,"Overlay",null,null)),0,0);
                        return;
                    }
                    page.DrawRoom(canvas,room);
                    int a=MapContent.Number(el,"Position/X"),b=MapContent.Number(el,"Position/Y");
                    string name=MapContent.Read(el,scroll?"Scrolling":"Texture");
                    if(name!="" && name.IndexOfAny(new[]{'/','\\',':'})<0 && File.Exists(Doc.Project.FileAt(textures+name+".png")))
                        ContentPage.Draw(canvas,page.Image(textures+name+".png"),a,b);
                    ContentPage.Box(canvas,a,b,8,8);
                    if(links && MapContent.Number(el,"Link/Screen")==room)
                    {
                        int tx=MapContent.Number(el,"Link/X")*8,ty=MapContent.Number(el,"Link/Y")*8;
                        ContentPage.Box(canvas,tx,ty,8,8);
                        canvas.Children.Add(new System.Windows.Shapes.Line {X1=a+4,Y1=b+4,X2=tx+4,Y2=ty+4,Stroke=Ui.Brush(Ui.Accent),StrokeThickness=2});
                    }
                };
                draw();
                page.Flag("Foreground",el,"IsForeground");page.Flag("Background",el,"IsBackground");
                if(tag=="Platform"||scroll)page.Select("Start",el,"StartState","Off On Always");
                if(scroll)page.Field("Multiplier",el,"Multiplier","1");
                if(tag=="Platform")
                {
                    foreach(string node in new[]{"Animation","AnimationOut"})
                    {
                        page.Group(node=="Animation"?"APPEAR":"DISAPPEAR");
                        page.Select("Style",el,node+"/Style","Fade Top Bottom Left Right");
                        page.Select("Curve",el,node+"/Curve","Linear EaseIn EaseOut EaseInOut Stepped");
                    }
                    page.Field("Columns",el,"Sprites/Cells/X");page.Field("Rows",el,"Sprites/Cells/Y");page.Field("FPS",el,"Sprites/FPS");
                }
            });
            page.Show(state.Family+" · "+tag,path,xml=>{
                foreach(var el in xml.Elements(tag))
                {
                    if(links || el.Element("Link")!=null)
                    {
                        MapContent.Require(el,"Link/Screen",1,Doc.Project.Count);
                        MapContent.Require(el,"Link/X",0,59);MapContent.Require(el,"Link/Y",0,44);
                    }
                    if(String.IsNullOrWhiteSpace(MapContent.Read(el,scroll?"Scrolling":"Texture")) && !scroll)
                        throw new IOException("Choose a texture.");
                }
            });
        }
    }
}
