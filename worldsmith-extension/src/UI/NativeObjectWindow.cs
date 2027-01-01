using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;

namespace WorldsmithExtension
{
    internal sealed class NativeObjectWindow:Window
    {
        private readonly ScenePlacements model;
        private readonly ListBox objects=new ListBox{MinWidth=260,Margin=new Thickness(6)};
        private readonly TextBlock details=Label(""),caption=Label(""),message=Label("");
        private readonly Image preview=new Image{Height=154,Stretch=Stretch.Uniform};
        private readonly Slider frame=new Slider{Minimum=0,Maximum=0,TickFrequency=1,IsSnapToTickEnabled=true,Width=215,Margin=new Thickness(6)};
        private readonly DispatcherTimer timer=new DispatcherTimer();
        private readonly TextBox id=Input(""),speed=Input("1"),tint=Input("#ffffff"),opacity=Input("1"),offset=Input("0,0");
        private readonly TextBox xml=new TextBox{IsReadOnly=true,MinHeight=95,TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Consolas"),Margin=new Thickness(6)};
        private readonly ComboBox start=Options("screenEnter","load","firstEnter","event"),mode=Options("once","loop","pingpong","manual"),
            layer=Options("native","background","midground","world","behindProps","aboveProps","behindPlayer","abovePlayer","surface","foreground","composite"),
            blend=Options("normal","alpha","add","multiply","screen");
        private readonly CheckBox reset=new CheckBox{Content="Reset travel on restart",Foreground=Brushes.White,Margin=new Thickness(8)};
        private BitmapSource sheet;
        private NativeObject current;
        private static TextBlock Label(string text){return new TextBlock{Text=text,Foreground=Brushes.Gainsboro,Margin=new Thickness(6),TextWrapping=TextWrapping.Wrap};}
        private static TextBox Input(string value){return new TextBox{Text=value,Width=125,Margin=new Thickness(6)};}
        private static ComboBox Options(params string[] values){return new ComboBox{ItemsSource=values,SelectedIndex=0,Width=125,Margin=new Thickness(6)};}
        private static void Field(System.Windows.Controls.Panel group,string label,Control input)
        {
            var row=new StackPanel();row.Children.Add(Label(label));row.Children.Add(input);group.Children.Add(row);
        }
        internal NativeObjectWindow(string root,int screen,ScenePlacements scene)
        {
            model=scene;
            Title="Native Objects   /   Screen "+screen;Width=1030;Height=795;MinWidth=800;MinHeight=580;EditorUI.Theme(this);
            var view=new DockPanel{Margin=new Thickness(12),Background=new SolidColorBrush(Color.FromRgb(28,32,41))};Content=view;
            var actions=new WrapPanel();
            actions.Children.Add(EditorUI.Button("Copy XML",()=>Guard(()=>{Clipboard.SetText(Build().ToString());message.Text="Copied the Screen block.";})));
            actions.Children.Add(EditorUI.Button("Insert into scene",()=>Guard(()=>{model.InsertNative(Build());Close();})));
            actions.Children.Add(EditorUI.Button("Cancel",Close));
            DockPanel.SetDock(actions,Dock.Bottom);view.Children.Add(actions);
            DockPanel.SetDock(message,Dock.Bottom);view.Children.Add(message);
            DockPanel.SetDock(objects,Dock.Left);objects.MaxWidth=365;view.Children.Add(objects);
            var body=new StackPanel{Margin=new Thickness(8)};
            view.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            body.Children.Add(details);
            RenderOptions.SetBitmapScalingMode(preview,BitmapScalingMode.NearestNeighbor);
            body.Children.Add(new Border{Background=Brushes.Black,Child=preview,Margin=new Thickness(6)});
            var playback=new WrapPanel();body.Children.Add(playback);
            playback.Children.Add(EditorUI.Button("Play / stop",()=>{if(timer.IsEnabled)timer.Stop();else if(current!=null&&sheet!=null&&current.Frames>1){ShowFrame();timer.Start();}}));
            playback.Children.Add(frame);playback.Children.Add(caption);
            var controls=new WrapPanel();body.Children.Add(controls);
            Field(controls,"Scene ID",id);Field(controls,"Start",start);Field(controls,"Playback",mode);Field(controls,"Layer",layer);
            Field(controls,"Speed",speed);Field(controls,"Offset X,Y",offset);Field(controls,"Tint",tint);Field(controls,"Opacity",opacity);Field(controls,"Blend",blend);
            body.Children.Add(reset);body.Children.Add(Label("XML preview   /   Insert adds an undoable placement. Save XML in the scene editor to write the file."));body.Children.Add(xml);
            foreach(var input in new[]{id,speed,tint,opacity,offset})input.TextChanged+=delegate{Refresh();};
            foreach(var box in new[]{start,mode,layer,blend})box.SelectionChanged+=delegate{Refresh();};
            reset.Checked+=delegate{Refresh();};reset.Unchecked+=delegate{Refresh();};
            objects.SelectionChanged+=delegate{Guard(SelectObject);};
            frame.ValueChanged+=delegate{ShowFrame();Refresh();};
            timer.Tick+=delegate{frame.Value=frame.Value>=frame.Maximum?0:frame.Value+1;};
            Closed+=delegate{timer.Stop();};
            objects.ItemsSource=NativeObjects.Scan(root,screen);
            if(objects.Items.Count>0)objects.SelectedIndex=0;
            else message.Text="No saved native objects on this screen. Save the map in Worldsmith and reopen this list.";
        }
        private void Guard(Action action)
        {
            try{action();}catch(Exception error){message.Text=error.GetBaseException().Message;}
        }
        private void SelectObject()
        {
            timer.Stop();sheet=null;preview.Source=null;
            current=objects.SelectedItem as NativeObject;if(current==null)return;
            details.Text=current.File+"   /   "+current.Name+"   /   "+current.Position+Environment.NewLine+current.Details+
                "   "+current.Columns+" × "+current.Rows+" cells";
            frame.Maximum=current.Frames-1;frame.Value=0;
            var ids=ScenePlacements.Parse(model.Text).Descendants().Attributes("id").Select(a=>a.Value).ToList();
            int number=1;string prefix="ws"+current.Kind;
            while(ids.Contains(prefix+number))number++;
            id.Text=prefix+number;
            start.IsEnabled=mode.IsEnabled=layer.IsEnabled=speed.IsEnabled=blend.IsEnabled=current.Animation;
            offset.IsEnabled=tint.IsEnabled=current.Animation||current.Kind=="Npc";
            opacity.IsEnabled=current.Kind!="Item";reset.IsEnabled=current.Kind=="ScrollingImage";
            Refresh();ShowFrame();
            if(current.Image==null){details.Text+="   /   No source PNG";return;}
            using(var file=File.OpenRead(current.Image)){
                var image=BitmapFrame.Create(file,BitmapCreateOptions.IgnoreImageCache,BitmapCacheOption.OnLoad);
                if(image.PixelWidth%current.Columns!=0||image.PixelHeight%current.Rows!=0)throw new InvalidDataException("The sheet doesn't match the cell grid.");
                sheet=image;
            }
            ShowFrame();
        }
        private void ShowFrame()
        {
            if(current==null)return;
            int n=(int)frame.Value;
            double seconds=current.Seconds!=null&&n<current.Seconds.Length?current.Seconds[n]:0;
            caption.Text="Frame "+n+" of "+(current.Frames-1)+(seconds>0?"   "+seconds.ToString("0.###")+" s":"   preview 8 fps");
            timer.Interval=TimeSpan.FromSeconds(seconds>0?Math.Max(.016,seconds):.125);
            if(sheet==null)return;
            int w=sheet.PixelWidth/current.Columns,h=sheet.PixelHeight/current.Rows;
            preview.Source=new CroppedBitmap(sheet,new Int32Rect(n%current.Columns*w,n/current.Columns*h,w,h));
        }
        private XElement Build()
        {
            if(current==null)throw new InvalidOperationException("Select an object first.");
            var group=current.Controller(id.Text,(string)start.SelectedItem,(string)mode.SelectedItem,(string)layer.SelectedItem,tint.Text,opacity.Text,speed.Text,offset.Text,(string)blend.SelectedItem,reset.IsChecked==true);
            if(current.Animation&&(string)mode.SelectedItem=="manual")group.Elements().Single().SetAttributeValue("frame",(int)frame.Value);
            return group;
        }
        private void Refresh()
        {
            xml.Text="";message.Text="";
            Guard(()=>xml.Text=Build().ToString());
        }
    }
}
