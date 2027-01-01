using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Xml.Linq;

namespace WorldsmithExtension
{
    internal sealed class RoomWindow:Window
    {
        private readonly ScenePlacements model;
        private readonly string root;
        private readonly int screen,limit;
        private readonly BitmapSource image;
        private readonly ListBox objects=new ListBox{Width=215,SelectionMode=SelectionMode.Extended};
        private readonly TextBox details=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Consolas"),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBox snap=new TextBox{Width=32,Text="8"},destination=new TextBox{Width=40},angle=new TextBox{Width=42,Text="0"},scale=new TextBox{Width=55,Text="1,1"};
        private readonly Canvas stage=new Canvas{Width=480,Height=360,Background=Brushes.Black,ClipToBounds=true};
        private readonly TreeView children=new TreeView{Height=132};
        private readonly TextBox signal=new TextBox{Width=120,Text="screen.enter"};
        private string previewState;
        private int previewLine,previewChoice;
        private bool auditOpen;
        private readonly TextBlock status=new TextBlock{Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6)};
        private readonly Slider time=new Slider{Minimum=0,Maximum=10,Width=200};
        private readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(50)};
        private readonly CheckBox collision=new CheckBox{Content="Collision",IsChecked=true,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center};
        private readonly MediaPlayer player=new MediaPlayer();
        private XElement[] items;
        private Point? drag;
        private Point king=new Point(240,180);
        private bool updating;
        private int[] Selected { get{return objects.SelectedItems.Cast<ListBoxItem>().Select(row=>(int)row.Tag).ToArray();} }
        private void Run(Action action)
        {
            try{action();}catch(Exception ex){status.Text=ex.GetBaseException().Message;}
        }
        private static void Label(System.Windows.Controls.Panel p,string text){p.Children.Add(new TextBlock{Text=text,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6)});}
        private void Button(System.Windows.Controls.Panel p,string name,Action action){p.Children.Add(EditorUI.Button(name,()=>Run(action)));}
        internal RoomWindow(string path,ScenePlacements scene,int number,int screens,BitmapSource background)
        {
            root=path;model=scene;screen=number;limit=screens;image=background;
            Title="Room "+screen+"  /  Scene objects";Width=1300;Height=800;MinWidth=960;MinHeight=590;EditorUI.Theme(this);
            var body=new DockPanel{Margin=new Thickness(10),Background=new SolidColorBrush(Color.FromRgb(28,32,41))};Content=body;
            var bar=new WrapPanel();DockPanel.SetDock(bar,Dock.Top);body.Children.Add(bar);
            Label(bar,"Snap");bar.Children.Add(snap);Label(bar,"Copy to");destination.Text=Math.Min(number+1,screens).ToString();bar.Children.Add(destination);
            Button(bar,"Copy",()=>{int n=int.Parse(destination.Text);if(n<1||n>limit)throw new InvalidDataException("Choose a screen in the map.");model.CopyTo(screen,Selected,n);Refresh();status.Text="Copied to screen "+n;});
            Button(bar,"Delete",()=>{if(Selected.Length>0&&MessageBox.Show(this,"Remove the selected objects?","Scene",MessageBoxButton.OKCancel)==MessageBoxResult.OK){model.Change(screen,Selected,e=>{},true);Refresh();}});
            Button(bar,"Undo",()=>{model.Revert();Refresh();});
            Button(bar,"Save XML",()=>{model.Save();status.Text="Saved mapping_settings.xml";});
            Button(bar,"Audit saved map",Audit);
            bar.Children.Add(collision);collision.Click+=(s,e)=>Draw();
            var playback=new WrapPanel();DockPanel.SetDock(playback,Dock.Top);body.Children.Add(playback);
            Button(playback,"Play / pause",()=>timer.IsEnabled=!timer.IsEnabled);
            playback.Children.Add(time);time.ValueChanged+=(s,e)=>Run(Draw);timer.Tick+=(s,e)=>time.Value=(time.Value+.05)%10;
            Label(playback,"Rotation");playback.Children.Add(angle);Label(playback,"Scale");playback.Children.Add(scale);
            Button(playback,"Transform",()=>{
                SceneLogic.Number(angle.Text);
                if(scale.Text.Split(',').Select(SceneLogic.Number).Count()!=2)throw new InvalidDataException("Scale needs x,y.");
                model.Change(screen,Selected,e=>{
                    if(!new[]{"Group","Object","Character","Sprite","Text","Light","Emitter","Mesh"}.Contains(e.Name.LocalName))throw new InvalidDataException("Choose objects with transforms.");
                    e.SetAttributeValue("rotation",angle.Text);e.SetAttributeValue("scale",scale.Text);
                });Refresh();
            });
            Button(playback,"Listen",Listen);Button(playback,"Stop audio",player.Stop);
            Button(playback,"Logic / keys",()=>{new LogicWindow(model,screen){Owner=this}.ShowDialog();Refresh();});
            var side=new DockPanel{Width=335,Margin=new Thickness(6)};
            var actions=new WrapPanel();DockPanel.SetDock(actions,Dock.Top);side.Children.Add(actions);
            Button(actions,"Apply XML",Apply);
            Button(actions,"Dialogue",()=>Add("Dialogue"));Button(actions,"Timeline",()=>Add("Timeline"));
            Button(actions,"Keyframe",Keyframe);
            var test=new WrapPanel();DockPanel.SetDock(test,Dock.Top);side.Children.Add(test);
            test.Children.Add(signal);Button(test,"Send event",SendEvent);
            Button(test,"Next choice",()=>{previewChoice++;Draw();});
            Button(test,"Advance",Advance);Button(test,"Reset",Select);
            DockPanel.SetDock(children,Dock.Bottom);side.Children.Add(children);
            side.Children.Add(details);
            details.MouseDoubleClick+=(s,args)=>Run(JumpToFinding);
            DockPanel.SetDock(status,Dock.Bottom);body.Children.Add(status);
            DockPanel.SetDock(objects,Dock.Left);body.Children.Add(objects);DockPanel.SetDock(side,Dock.Right);body.Children.Add(side);
            var view=new Viewbox{Child=stage,Margin=new Thickness(8)};body.Children.Add(view);RenderOptions.SetBitmapScalingMode(stage,BitmapScalingMode.NearestNeighbor);
            objects.SelectionChanged+=(s,e)=>{if(!updating)Run(Select);};
            stage.MouseRightButtonDown+=(s,e)=>{king=e.GetPosition(stage);Run(Draw);};
            stage.MouseLeftButtonUp+=(s,e)=>Run(()=>{
                if(!drag.HasValue)return;
                Point origin=drag.Value;drag=null;stage.ReleaseMouseCapture();
                int unit=Math.Max(1,Math.Min(120,int.Parse(snap.Text)));
                var delta=e.GetPosition(stage)-origin;int dx=(int)Math.Round(delta.X/unit)*unit,dy=(int)Math.Round(delta.Y/unit)*unit;
                if(dx==0&&dy==0)return;
                var selection=Selected;model.Change(screen,selection,node=>ScenePlacements.Translate(node,dx,dy));Refresh(selection);
            });
            Closed+=(s,e)=>{timer.Stop();player.Close();};Refresh();
        }
        private void Refresh(params int[] selection)
        {
            updating=true;objects.Items.Clear();items=ScenePlacements.Items(model.Text,screen);
            for(int i=0;i<items.Length;i++){
                var node=items[i];string name=(string)node.Attribute("id")??(string)node.Attribute("src")??"";
                var row=new ListBoxItem{Content=node.Name+"  "+name,Tag=i,ToolTip=node.ToString()};
                objects.Items.Add(row);row.IsSelected=selection.Contains(i);
            }
            updating=false;Select();
        }
        private TreeViewItem Outline(XElement node)
        {
            string key=(string)node.Attribute("id")??(string)node.Attribute("target")??(string)node.Attribute("text")??"";
            var row=new TreeViewItem{Header=node.Name+" "+key,IsExpanded=true};
            foreach(var child in node.Elements())row.Items.Add(Outline(child));
            row.Selected+=(s,args)=>{
                args.Handled=true;
                var line=(System.Xml.IXmlLineInfo)node;
                int index=details.GetCharacterIndexFromLineIndex(line.LineNumber-1);
                if(index>=0){details.Select(index,details.GetLineLength(line.LineNumber-1));details.ScrollToLine(line.LineNumber-1);}
            };
            return row;
        }
        private void SendEvent()
        {
            if(Selected.Length!=1)return;
            var node=items[Selected[0]];
            var state=node.Elements().FirstOrDefault(n=>(string)n.Attribute("id")==previewState);
            var step=state==null?null:state.Elements("Transition").FirstOrDefault(t=>(string)t.Attribute("event")==signal.Text);
            if(step==null){status.Text="No explicit transition for this event.";return;}
            previewState=(string)step.Attribute("to");Draw();
        }
        private void Advance()
        {
            if(Selected.Length!=1)return;
            var lines=items[Selected[0]].Elements("Line").ToArray();if(lines.Length==0)return;
            timer.Stop();
            if(previewLine>=lines.Length){previewLine=0;previewChoice=0;Draw();return;}
            var line=lines[previewLine];var choices=line.Elements("Choice").ToArray();
            string next=choices.Length==0?null:(string)choices[previewChoice%choices.Length].Attribute("next");
            next=next??(string)line.Attribute("next");
            int index=next==null?previewLine+1:next=="end"?lines.Length:Array.FindIndex(lines,l=>(string)l.Attribute("id")==next);
            if(index<0)throw new InvalidDataException("Unknown line "+next);
            previewLine=index;previewChoice=0;Draw();
        }
        private void JumpToFinding()
        {
            if(!auditOpen)return;
            var row=details.GetLineText(details.GetLineIndexFromCharacterIndex(details.CaretIndex));
            var m=System.Text.RegularExpressions.Regex.Match(row,@"^(.+\.xml)\((\d+)\)");
            if(!m.Success)return;
            string file=m.Groups[1].Value;
            if(!System.IO.Path.GetFullPath(file).Equals(System.IO.Path.GetFullPath(System.IO.Path.Combine(root,"mapping_settings.xml")),StringComparison.OrdinalIgnoreCase)){
                details.Text=model.ReadInclude(new XElement("Include",new XAttribute("src",file)));
            }else details.Text=model.Text;
            auditOpen=false;details.IsReadOnly=true;
            int n=int.Parse(m.Groups[2].Value)-1;details.UpdateLayout();
            if(n>=0&&n<details.LineCount){details.ScrollToLine(n);details.Select(details.GetCharacterIndexFromLineIndex(n),details.GetLineLength(n));}
            status.Text=file+" · line "+(n+1);
        }
        private void Select()
        {
            auditOpen=false;children.Items.Clear();previewLine=previewChoice=0;previewState=null;
            details.IsReadOnly=Selected.Length!=1;details.Clear();
            status.Text="Ctrl-click to select several objects. Drag a marker to move. Right-click for a player proxy. Preview only.";
            if(Selected.Length==1){
                var item=items[Selected[0]];
                angle.Text=(string)item.Attribute("rotation")??"0";scale.Text=(string)item.Attribute("scale")??"1,1";
                if(item.Name=="Include"){details.IsReadOnly=true;details.Text=model.ReadInclude(item);status.Text="Shared fragment · read-only"; }
                else{
                    details.Text=item.ToString();
                    previewState=(string)item.Attribute("initial")??item.Elements().Select(c=>(string)c.Attribute("id")).FirstOrDefault();
                    children.Items.Add(Outline(XElement.Parse(details.Text,LoadOptions.SetLineInfo)));
                    status.Text="Line "+((System.Xml.IXmlLineInfo)item).LineNumber+"  "+string.Join(" · ",ScenePlacements.Dependencies(model.Text,item));
                }
            }
            Draw();
        }
        private void Apply()
        {
            if(details.IsReadOnly)throw new InvalidOperationException("Select one editable object");
            var replacement=XElement.Parse(details.Text,LoadOptions.PreserveWhitespace);
            var indices=Selected;model.Change(screen,indices,e=>{
                if(e.Name!=replacement.Name)throw new InvalidDataException("Keep the element type.");
                e.ReplaceAttributes(replacement.Attributes());e.ReplaceNodes(replacement.Nodes());
            });Refresh(indices);
        }
        private void Add(string kind)
        {
            int n=1;string id;do{id="ws"+kind+n++;}while(model.Text.Contains("\""+id+"\"")||model.Text.Contains("'"+id+"'"));
            var item=kind=="Dialogue"?XElement.Parse("<Dialogue><Line id='greeting' text='Hello'><Choice text='Continue' next='end'/></Line></Dialogue>"):
                XElement.Parse("<Timeline event='screen.enter'><Wait seconds='.5'/><Action op='emit' target='room.ready'/></Timeline>");
            item.SetAttributeValue("screen",screen);item.SetAttributeValue("id",id);model.InsertLogic(item);Refresh(ScenePlacements.Items(model.Text,screen).Length-1);
        }
        private void Keyframe()
        {
            if(Selected.Length!=1||items[Selected[0]].Name!="Animate")throw new InvalidOperationException("Choose an Animate track from Logic / keys.");
            var indices=Selected;
            model.Change(screen,indices,e=>{
                string t=time.Value.ToString("0.###",CultureInfo.InvariantCulture);
                var keys=e.Elements("Key").ToList();if(keys.Count==0)return;
                var prior=keys.LastOrDefault(k=>(double)k.Attribute("time")<=time.Value)??keys[0];
                if(keys.Any(k=>(double)k.Attribute("time")==double.Parse(t,CultureInfo.InvariantCulture)))throw new InvalidOperationException("Move the playhead to a new time");
                var key=new XElement(prior);key.SetAttributeValue("time",t);keys.Add(key);
                e.Elements("Key").Remove();e.Add(keys.OrderBy(k=>(double)k.Attribute("time")));e.SetAttributeValue("duration",keys.Max(k=>(double)k.Attribute("time")));
            });Refresh(indices);
        }
        private void Audit()
        {
            if(model.Dirty)throw new InvalidOperationException("Save the XML before auditing the project.");
            timer.Stop();children.Items.Clear();auditOpen=true;details.IsReadOnly=true;details.Text=Builder.Audit(root);
            status.Text="Double-click a file and line to view the saved source.";
        }
        private void Listen()
        {
            var e=items[Selected.Single()];string path=(string)e.Attribute("path")??(string)e.Attribute("voice");
            if(path==null)throw new InvalidOperationException("Select a sound with a local file.");
            string full=System.IO.Path.GetFullPath(System.IO.Path.Combine(root,path));
            if(!full.StartsWith(System.IO.Path.GetFullPath(root)+"\\",StringComparison.OrdinalIgnoreCase)||!File.Exists(full))throw new InvalidDataException("Choose a project sound.");
            var v=Values(e,"position");double radius=Num(e,"radius",180);
            if(v.Length>=2){double dx=v[0]-king.X,dy=v[1]-king.Y;player.Balance=Math.Max(-1,Math.Min(1,dx/radius));player.Volume=Math.Max(0,1-Math.Sqrt(dx*dx+dy*dy)/radius);}
            player.Open(new Uri(full));player.Play();
        }
        private static double[] Values(XElement e,string key)
        {
            try{return ((string)e.Attribute(key)??"").Split(',').Select(SceneLogic.Number).ToArray();}
            catch(InvalidDataException){return new double[0];}
        }
        private static double Num(XElement e,string key,double fallback)
        {
            var v=Values(e,key);return v.Length==1?v[0]:fallback;
        }
        private void Paint(FrameworkElement item,double x,double y)
        {
            Canvas.SetLeft(item,x);Canvas.SetTop(item,y);stage.Children.Add(item);
        }
        private void Draw()
        {
            if(items==null)return;
            stage.Children.Clear();
            if(collision.IsChecked==true&&image!=null)Paint(new Image{Source=image,Width=480,Height=360,Stretch=Stretch.Fill,Opacity=.65},0,0);
            var selection=Selected;
            for(int index=0;index<items.Length;index++){
                var node=items[index];var e=node.Element("Reveal")??node;
                var v=Values(e,"position");if(v.Length!=2)v=Values(e,"rect");
                if(v.Length<2)continue;
                double x=v[0],y=v[1],radius=Math.Max(1,Num(e,"radius",42)),w=v.Length==4?Math.Max(1,v[2]):10,h=v.Length==4?Math.Max(1,v[3]):10;
                foreach(var track in items.Where(t=>t.Name=="Animate"&&(string)t.Attribute("target")== (string)e.Attribute("id")+"/position")){
                    var keys=track.Elements("Key").ToArray();if(keys.Length<2)continue;
                    var left=keys.LastOrDefault(k=>Num(k,"time",0)<=time.Value)??keys[0];
                    var right=keys.FirstOrDefault(k=>Num(k,"time",0)>time.Value)??keys.Last();
                    var a=Values(left,"value");var b=Values(right,"value");
                    if(a.Length==2&&b.Length==2){
                        double t=Math.Max(0,Math.Min(1,(time.Value-Num(left,"time",0))/Math.Max(.001,Num(right,"time",0)-Num(left,"time",0))));
                        x=a[0]+t*(b[0]-a[0]);y=a[1]+t*(b[1]-a[1]);
                    }
                }
                bool selected=selection.Contains(index);
                if(e.Name=="Light"||e.Name=="Sound"||e.Name=="Reveal"){
                    Color color=e.Name=="Sound"?Colors.SkyBlue:Colors.LightYellow;
                    string hex=(string)e.Attribute("color");if(hex!=null&&System.Text.RegularExpressions.Regex.IsMatch(hex,"^#[0-9a-fA-F]{6}$"))color=(Color)ColorConverter.ConvertFromString(hex);
                    var glow=new Ellipse{Width=2*radius,Height=2*radius,Fill=new RadialGradientBrush(color,Colors.Transparent),Opacity=.62,IsHitTestVisible=false};
                    double cone=Num(e,"cone",360);
                    if(cone>0&&cone<360){
                        var fan=new StreamGeometry();using(var c=fan.Open()){
                            c.BeginFigure(new Point(radius,radius),true,true);
                            for(int i=0;i<=64;i++){
                                double t=(Num(e,"rotation",Num(e,"direction",0))+cone*(i/64d-.5))*Math.PI/180;
                                c.LineTo(new Point(radius+radius*Math.Cos(t),radius+radius*Math.Sin(t)),true,false);
                            }
                        }
                        glow.Clip=fan;
                    }
                    Paint(glow,x-radius,y-radius);
                    if(e.Name=="Light"&&e.Attribute("occluders")!=null){
                        double dx=king.X-x,dy=king.Y-y,d=Math.Sqrt(dx*dx+dy*dy);
                        if(d>1&&d<radius){
                            var shadow=new Polygon{Fill=Brushes.Black,Opacity=.45,IsHitTestVisible=false};
                            foreach(double sign in new[]{-1d,1d})shadow.Points.Add(new Point(king.X+sign*9*dy/d,king.Y-sign*9*dx/d));
                            foreach(double sign in new[]{1d,-1d})shadow.Points.Add(new Point(x+(dx+sign*9*dy/d)*radius/d,y+(dy-sign*9*dx/d)*radius/d));
                            Paint(shadow,0,0);
                        }
                    }
                }
                if(e.Name=="Water"||e.Name=="Puddle"){
                    var surface=new Polyline{Stroke=Brushes.Aquamarine,StrokeThickness=1};
                    for(int i=0;i<=Math.Min(480,w);i++)surface.Points.Add(new Point(i,2*Math.Sin(i*.24+time.Value*4)));
                    Paint(surface,x,y);
                }
                if(e.Name=="Camera")Paint(new Rectangle{Width=480,Height=360,Stroke=Brushes.Lime,IsHitTestVisible=false},x-240,y-180);
                double distance=Math.Sqrt((king.X-x)*(king.X-x)+(king.Y-y)*(king.Y-y));
                if(distance<=radius&&(e.Name=="Button"||e.Name=="Character"||e.Name=="Interactable"))
                    Paint(new TextBlock{Text=(string)e.Attribute("prompt")??"Interact",Foreground=Brushes.White,Background=Brushes.Black},x,y-28);
                var marker=new Rectangle{Width=w,Height=h,Fill=new SolidColorBrush(Color.FromArgb(62,60,160,248)),Stroke=selected?Brushes.Orange:Brushes.Aqua,ToolTip=e.Name+" "+(string)e.Attribute("id"),Cursor=Cursors.SizeAll};
                int captured=index;marker.MouseLeftButtonDown+=(s,args)=>{
                    if((Keyboard.Modifiers&ModifierKeys.Control)!=0){var row=(ListBoxItem)objects.Items[captured];row.IsSelected=!row.IsSelected;}
                    else if(!Selected.Contains(captured)){objects.UnselectAll();objects.SelectedIndex=captured;}
                    drag=args.GetPosition(stage);stage.CaptureMouse();args.Handled=true;
                };
                Paint(marker,v.Length==4?x:x-5,v.Length==4?y:y-5);
            }
            Paint(new Rectangle{Width=18,Height=26,Stroke=Brushes.White,Fill=Brushes.SlateGray,Opacity=.7,IsHitTestVisible=false},king.X-9,king.Y-13);
            if(selection.Length==1){
                var node=items[selection[0]];string caption=null;
                if(node.Name=="Dialogue"){
                    var lines=node.Elements("Line").ToArray();if(lines.Length>0){
                        if(previewLine==lines.Length){Paint(new TextBlock{Text="End of dialogue",Foreground=Brushes.White,Background=Brushes.Black},15,255);return;}
                        var line=lines[previewLine];string msg=(string)line.Attribute("text")??"";
                        int count=line.Elements("Choice").Count();
                        double speed=Num(node,"speed",32);
                        caption=timer.IsEnabled&&speed>0?msg.Substring(0,Math.Min(msg.Length,(int)(time.Value*speed))):msg;
                        caption+="\n"+string.Join("    ",line.Elements("Choice").Select((o,i)=>(i==previewChoice%count?"> ":"  ")+(string)o.Attribute("text")));
                    }
                }
                if(node.Name=="StateMachine"||node.Name=="Quest")caption=string.Join("   ",node.Elements().Select(s=>((string)s.Attribute("id")==previewState?"● ":"○ ")+(string)s.Attribute("id")));
                if(node.Name=="Timeline"){
                    double elapsed=0;var cues=new List<string>();
                    foreach(var step in node.Elements()){
                        if(step.Name=="Wait")elapsed+=Num(step,"seconds",0);
                        else cues.Add((elapsed<=time.Value?"● ":"○ ")+elapsed+"s  "+step.Name+" "+(string)step.Attribute("target"));
                    }
                    caption=string.Join("\n",cues);
                }
                if(caption!=null)Paint(new TextBlock{Text=caption,Foreground=Brushes.White,Background=Brushes.Black,MaxWidth=440,TextWrapping=TextWrapping.Wrap},15,255);
            }
        }
    }
}
