using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion;

namespace WorldsmithExtension
{
    internal sealed class SceneWindow:Window
    {
        private readonly Canvas stage=new Canvas{Width=480,Height=360,Background=Brushes.Black,ClipToBounds=true};
        private readonly TextBox number=new TextBox{Width=55,Text="1"},sound=new TextBox{Width=186,Text="audio/chime.wav"};
        private readonly TextBlock status=new TextBlock{Foreground=Brushes.Gainsboro,Margin=new Thickness(8),TextWrapping=TextWrapping.Wrap};
        private readonly ComboBox tools=new ComboBox{Width=118,ItemsSource=new[]{"Light","Sound","Mirror","Water","Puddle","Darkness","Sensor","Zone","Camera"},SelectedIndex=0};
        private readonly TextBox source=new TextBox{Width=340,IsReadOnly=true,FontFamily=new FontFamily("Consolas"),TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly ScenePlacements model;
        private readonly string root;
        private readonly int screens;
        private Point? start;
        private BitmapSource custom;
        private int room=1;
        internal SceneWindow(string projectRoot)
        {
            root=projectRoot;model=new ScenePlacements(root);
            int n=Collision.SourceScreens(root);screens=Layout.Read(root,n==0?169:n).Screens;
            Title="MME 2  /  Scene placement";Width=1230;Height=800;MinWidth=960;MinHeight=570;EditorUI.Theme(this);
            var body=new DockPanel{Margin=new Thickness(12),Background=new SolidColorBrush(Color.FromRgb(28,32,41))};Content=body;
            var bar=new WrapPanel{Margin=new Thickness(6)};DockPanel.SetDock(bar,Dock.Top);body.Children.Add(bar);
            bar.Children.Add(new TextBlock{Text="Screen",Margin=new Thickness(6),Foreground=Brushes.White});bar.Children.Add(number);
            bar.Children.Add(EditorUI.Button("Load",()=>Guard(LoadRoom)));
            bar.Children.Add(EditorUI.Button("Edit room",()=>Guard(()=>{
                if(number.Text!=room.ToString())LoadRoom();
                new RoomWindow(root,model,room,screens,custom){Owner=this}.ShowDialog();Refresh();
            })));
            bar.Children.Add(EditorUI.Button("Reference PNG",()=>Guard(LoadPicture)));
            bar.Children.Add(EditorUI.Button("Native Objects",()=>Guard(()=>{
                if(number.Text!=room.ToString())LoadRoom();
                new NativeObjectWindow(root,room,model){Owner=this}.ShowDialog();Refresh();
            })));
            bar.Children.Add(EditorUI.Button("Logic & motion",()=>Guard(()=>{if(number.Text!=room.ToString())LoadRoom();new LogicWindow(model,room){Owner=this}.ShowDialog();Refresh();})));
            bar.Children.Add(tools);bar.Children.Add(sound);
            bar.Children.Add(EditorUI.Button("Undo",()=>Guard(()=>{model.Revert();Refresh();})));
            bar.Children.Add(EditorUI.Button("Save XML",()=>Guard(()=>{model.Save();Refresh();status.Text="Saved mapping_settings.xml. Build your test map to validate the scene."; })));
            DockPanel.SetDock(status,Dock.Bottom);body.Children.Add(status);DockPanel.SetDock(source,Dock.Right);body.Children.Add(source);
            var view=new Viewbox{Child=stage,Margin=new Thickness(8)};body.Children.Add(view);RenderOptions.SetBitmapScalingMode(stage,BitmapScalingMode.NearestNeighbor);
            stage.MouseLeftButtonDown+=(s,e)=>{start=e.GetPosition(stage);stage.CaptureMouse();};
            stage.MouseLeftButtonUp+=(s,e)=>{
                var point=e.GetPosition(stage);var anchor=start;start=null;stage.ReleaseMouseCapture();
                if(!anchor.HasValue)return;
                Guard(()=>{
                    if(number.Text!=room.ToString())throw new InvalidOperationException("Load the new screen before placing an object.");
                    model.Place(room,(string)tools.SelectedItem,(int)anchor.Value.X,(int)anchor.Value.Y,(int)Math.Max(0,Math.Min(479,point.X)),(int)Math.Max(0,Math.Min(359,point.Y)),sound.Text.Trim());
                    Refresh();
                });
            };
            stage.LostMouseCapture+=(s,e)=>{start=null;};
            Closing+=(s,e)=>{if(model.Dirty&&model.Undo.Count>0&&MessageBox.Show(this,"Discard unsaved placements?","Scene",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)e.Cancel=true;};
            Guard(LoadRoom);
        }
        private void Guard(Action action){try{action();}catch(Exception error){status.Text=error.GetBaseException().Message;}}
        private static BitmapImage ReadImage(string path)
        {
            var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.CreateOptions=BitmapCreateOptions.IgnoreImageCache;
            image.UriSource=new Uri(System.IO.Path.GetFullPath(path));image.EndInit();image.Freeze();return image;
        }
        private void LoadPicture()
        {
            var file=new Microsoft.Win32.OpenFileDialog{Filter="PNG image|*.png",InitialDirectory=root};
            if(file.ShowDialog(this)!=true)return;
            var image=ReadImage(file.FileName);
            if(image.PixelWidth!=480||image.PixelHeight!=360)throw new InvalidDataException("Choose a 480 by 360 room PNG");
            custom=image;Refresh();
        }
        private void LoadRoom()
        {
            int index;if(!int.TryParse(number.Text,out index)||index<1||index>screens)throw new InvalidDataException("Choose a screen from 1 to "+screens);
            room=index;number.Text=room.ToString();custom=null;
            var layout=Layout.Read(root,screens);
            string file=System.IO.Path.Combine(root,layout.Pixel?layout.Image+".png":layout.Source=="atlas"?"level.png":"visual_level.png");
            if(File.Exists(file)){
                var image=ReadImage(file);int w=layout.Pixel?layout.CellWidth:60,h=layout.Pixel?layout.CellHeight:45;
                int rows=Math.Max(1,image.PixelHeight/h),x=layout.Source=="atlas"?(room-1)/rows*w:0,y=layout.Source=="atlas"?(room-1)%rows*h:(screens-room)*h;
                if(x+w<=image.PixelWidth&&y>=0&&y+h<=image.PixelHeight)custom=new CroppedBitmap(image,new Int32Rect(x,y,w,h));
            }
            Refresh();
        }
        private void Refresh()
        {
            source.Text=model.Text;source.ScrollToEnd();
            stage.Children.Clear();
            if(custom!=null)stage.Children.Add(new Image{Source=custom,Width=480,Height=360,Stretch=Stretch.Fill,Opacity=.8});
            foreach(var e in ScenePlacements.Parse(model.Text).Elements("Screen").Where(e=>(string)e.Attribute("number")==room.ToString()).Elements()){
                var item=e.Element("Reveal")??e;
                var text=(string)item.Attribute("rect")??(string)item.Attribute("position");if(text==null)continue;
                int[] p;try{p=text.Split(',').Select(int.Parse).ToArray();}catch(FormatException){continue;}
                if(p.Length<2)continue;
                int radius;if(!int.TryParse((string)item.Attribute("radius"),out radius))radius=4;
                bool box=p.Length==4||item.Attribute("size")!=null;
                if(p.Length==2&&item.Attribute("size")!=null)p=p.Concat(((string)item.Attribute("size")).Split(',').Select(int.Parse)).ToArray();
                var tint=e.Name=="Light"?Colors.Gold:e.Name=="Sound"?Colors.MediumSpringGreen:Colors.DeepSkyBlue;
                Shape shape=box?(Shape)new Rectangle():new Ellipse();shape.Stroke=new SolidColorBrush(tint);shape.StrokeThickness=1;
                shape.Fill=new SolidColorBrush(Color.FromArgb(55,tint.R,tint.G,tint.B));
                shape.Width=box?p[2]:radius*2;shape.Height=box?p[3]:radius*2;
                bool centered=item.Name=="Sensor";
                Canvas.SetLeft(shape,p[0]-(box&&!centered?0:shape.Width/2));Canvas.SetTop(shape,p[1]-(box&&!centered?0:shape.Height/2));stage.Children.Add(shape);
                var label=new TextBlock{Text=(string)e.Attribute("id")??e.Name.LocalName,FontSize=8,Foreground=Brushes.White,Background=Brushes.Black};
                Canvas.SetLeft(label,p[0]);Canvas.SetTop(label,p[1]);stage.Children.Add(label);
            }
            status.Text="Screen "+room+" of "+screens+"   /   Drag a radius, rectangle or camera path. Sound uses the map-relative file in the toolbar. The outline shows placement only.   /   "+model.Undo.Count+" unsaved placements";
        }
    }
}
