using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Xml.Linq;

namespace WorldsmithExtension
{
    internal sealed class LogicWindow:Window
    {
        private readonly ScenePlacements model;
        private readonly int screen;
        private readonly ComboBox kind=Choice(),source=Choice(),op=Choice(),target=Choice(),property=Choice();
        private readonly TextBox id=new TextBox(),value=new TextBox(),rows=new TextBox{AcceptsReturn=true,Height=105,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBox xml=new TextBox{FontFamily=new FontFamily("Consolas"),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock hint=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,8,4,8)};
        private readonly Canvas canvas=new Canvas{Width=360,Height=125,Background=new SolidColorBrush(Color.FromRgb(22,25,32)),ClipToBounds=true};
        private readonly Line playhead=new Line{Y1=0,Y2=125,Stroke=Brushes.Gold,StrokeThickness=2};
        private readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(33)};
        private readonly System.Diagnostics.Stopwatch clock=new System.Diagnostics.Stopwatch();
        private static ComboBox Choice(){return new ComboBox{IsEditable=true,IsTextSearchEnabled=true};}
        private static void Field(StackPanel box,string title,Control control)
        {
            box.Children.Add(new TextBlock{Text=title,Margin=new Thickness(0,5,0,2)});
            control.MinHeight=25;box.Children.Add(control);
        }
        internal LogicWindow(ScenePlacements data,int room)
        {
            model=data;screen=room;Title="MME   /   Logic & motion   /   Screen "+room;Width=865;Height=740;MinWidth=820;MinHeight=590;EditorUI.Theme(this);
            var dock=new DockPanel{Margin=new Thickness(16)};Content=dock;
            var footer=new WrapPanel{Margin=new Thickness(0,10,0,0)};DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);
            var fields=new StackPanel{Width=375,Margin=new Thickness(0,0,15,0)};
            var scroll=new ScrollViewer{Content=fields,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Left);dock.Children.Add(scroll);
            Field(fields,"Tool",kind);Field(fields,"ID",id);Field(fields,"Source or event",source);Field(fields,"Operation",op);
            Field(fields,"Value",value);Field(fields,"Target ID",target);Field(fields,"Property",property);Field(fields,"Keyframes or transitions",rows);
            var right=new DockPanel{Margin=new Thickness(12,0,0,0)};dock.Children.Add(right);
            DockPanel.SetDock(hint,Dock.Top);right.Children.Add(hint);DockPanel.SetDock(canvas,Dock.Bottom);right.Children.Add(canvas);right.Children.Add(xml);
            footer.Children.Add(EditorUI.Button("Preview XML",()=>Preview(false)));
            footer.Children.Add(EditorUI.Button("Copy",()=>{if(Preview(false))Clipboard.SetText(xml.Text);}));
            footer.Children.Add(EditorUI.Button("Add to scene",()=>Preview(true)));
            footer.Children.Add(EditorUI.Button("Undo",()=>{model.Revert();Sources();hint.Text="Undid the last scene edit.";}));
            footer.Children.Add(EditorUI.Button("Done",Close));
            property.ItemsSource=SceneLogic.Properties;property.SelectedIndex=0;
            Sources();kind.ItemsSource=SceneLogic.Kinds;kind.IsEditable=false;op.IsEditable=false;
            kind.SelectionChanged+=(s,e)=>Defaults();kind.SelectedIndex=0;
            Closed+=(s,e)=>timer.Stop();
            timer.Tick+=(s,e)=>{double p=clock.Elapsed.TotalSeconds/duration;if(op.Text=="once")p=Math.Min(1,p);else if(op.Text=="pingpong")p=1-Math.Abs(p%2-1);else p%=1;playhead.X1=playhead.X2=360*p;};
        }
        private double duration=1;
        private void Sources(){source.ItemsSource=target.ItemsSource=SceneLogic.Suggestions(model.Text);}
        private void Defaults()
        {
            string tool=(string)kind.SelectedItem;
            string[] options=tool=="Condition"?new[]{"==","!=",">=",">","<","<="}:tool=="Zone"?new[]{"pause","movement","jump","pickups","restart","npc"}:
                tool=="Animate"?new[]{"loop","once","pingpong"}:tool=="On"?new[]{"Increment","Decrement","Toggle","Reset","Play","Stop","Start"}:new string[0];
            op.ItemsSource=options;op.SelectedIndex=options.Length>0?0:-1;op.IsEnabled=options.Length>0;
            id.Text="my"+tool;rows.IsEnabled=tool=="Animate"||tool=="StateMachine";
            rows.Text=tool=="Animate"?"0 0\n1 1 smooth\n2 0 smooth":tool=="StateMachine"?"off button.enter on\non button.enter off":"";
            target.IsEnabled=tool=="Binding"||tool=="Animate"||tool=="On";property.IsEnabled=tool=="Animate"||tool=="Binding";
            source.IsEnabled=tool=="Condition"||tool=="Binding"||tool=="On";source.Text=tool=="On"?"screen.enter":tool=="Condition"?"player.grounded":"screen.elapsed";
            value.IsEnabled=!target.IsEnabled;value.Text=tool=="Switch"?"false":tool=="Condition"?"true":tool=="Zone"?"80,120,240,40":tool=="Sequence"?"red,blue,green":tool=="StateMachine"?"off":"10";
            hint.Text=tool=="StateMachine"?"Enter the initial state above. Each row uses state, event, next state.":tool=="Animate"?"Enter seconds, value and optional easing per line. Preview plots the first channel.":tool=="Zone"?"Enter x, y, width, height. Choose the restriction under Operation.":"Choose a source or type an ID. Build the map to check references and units.";
            timer.Stop();canvas.Children.Clear();xml.Clear();
        }
        private bool Preview(bool insert)
        {
            try{
                var item=SceneLogic.Build((string)kind.SelectedItem,id.Text.Trim(),screen,source.Text.Trim(),op.Text,value.Text.Trim(),target.Text.Trim(),property.Text,rows.Text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries));
                xml.Text=item.ToString();timer.Stop();canvas.Children.Clear();
                if(item.Name=="Animate"){
                    duration=(double)item.Attribute("duration");
                    var values=Enumerable.Range(0,181).Select(i=>SceneLogic.Preview(item,duration*i/180)).ToArray();
                    var line=new Polyline{Stroke=Brushes.Turquoise,StrokeThickness=2};double lo=values.Min(),scale=105/Math.Max(.0001,values.Max()-lo);
                    for(int i=0;i<values.Length;i++)line.Points.Add(new Point(i*2,115-(values[i]-lo)*scale));
                    canvas.Children.Add(line);canvas.Children.Add(playhead);clock.Restart();timer.Start();
                }
                if(insert){model.InsertLogic(item);Sources();}
                hint.Text=insert?"Added. Use Save XML in Scene placement to write the file.":"Preview only. Build the map to check references and units.";
                return true;
            }catch(Exception error){hint.Text=error.GetBaseException().Message;return false;}
        }
    }
}
