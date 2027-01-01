using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        SceneSchema brushSchema;
        XElement brushItem;
        Document brushOwner;
        string brushSource;
        bool repeatBrush;
        readonly List<string> recentObjects=new List<string>();
        readonly HashSet<string> pinnedObjects=new HashSet<string>();
        string catalogQuery="";
        void AddCatalog()
        {
            RequireMap();
            var graph=Doc.Project.Index(D);
            var catalog=SceneSchema.All(graph).ToArray();
            var panel=Ui.Grid("* *","Auto * Auto");
            var list=AuthorList();
            var find=Ui.Entry(catalogQuery);
            var details=new StackPanel{Margin=new Thickness(10)};
            var footer=new WrapPanel();
            var repeat=new CheckBox{Content="Keep placing",IsChecked=repeatBrush,Foreground=Ui.Brush(Ui.Text),Margin=new Thickness(5)};
            Ui.Put(panel,find,0,0);
            Ui.Put(panel,list,0,1);
            Ui.Put(panel,Ui.Scroll(details),1,1);
            Ui.Put(panel,repeat,1,0);
            Ui.Put(panel,footer,0,2,2);
            var dialog=Ui.Dialog(this,"Add to room "+Doc.Project.Screen,panel,700,535);
            SceneSchema selected=null;
            Action draw=()=>{
                catalogQuery=find.Text;
                list.ItemsSource=catalog.Where(c=>Matches(c+" "+c.Description+" "+c.Source+" "+(c.Id=="precipitation"?"rain snow":c.Id=="surface-reflection"?"mirror glass":"")+" "+
                    (pinnedObjects.Contains(c.Key)?"favorite ":"")+(recentObjects.Contains(c.Key)?"recent ":""),find.Text))
                    .OrderByDescending(c=>pinnedObjects.Contains(c.Key)).ThenByDescending(c=>recentObjects.IndexOf(c.Key)).ThenBy(c=>c.Key).ToArray();
                if (list.Items.Count>0)list.SelectedIndex=0;
            };
            bool copy=false;
            list.SelectionChanged+=(s,e)=>{
                selected=list.SelectedItem as SceneSchema;
                details.Children.Clear();
                if(selected==null)return;
                details.Children.Add(Ui.Label(selected.Id,Ui.Accent,16,true));
                var text=Ui.Label(selected.Description,Ui.Text);
                text.TextWrapping=TextWrapping.Wrap;
                details.Children.Add(text);
                details.Children.Add(Ui.Label(selected.Source??(selected.Basic?"Studio":"MME built-in"),Ui.Muted));
                details.Children.Add(SymbolPreview(selected));
                details.Children.Add(B(pinnedObjects.Contains(selected.Key)?"★ Favorite":"☆ Favorite",()=>{
                    var keep=selected;
                    if(!pinnedObjects.Add(keep.Key)) pinnedObjects.Remove(keep.Key);
                    draw();list.SelectedItem=keep;
                }));
                if(selected.Basic)return;
                foreach(var field in selected.Slots)
                    details.Children.Add(Ui.Label(field.Name+"    "+(field.Default??"required")+"   "+field.Unit,field.Default==null?Ui.Accent:Ui.Muted));
                details.Children.Add(B("Definition",()=>SourceView(selected.Key,selected.Definition.ToString())));
                if(!selected.Project) details.Children.Add(B("Copy to project",()=>{copy=true;dialog.DialogResult=true;}));
            };
            footer.Children.Add(B("Choose",()=>{if(selected!=null) dialog.DialogResult=true;},"",true));
            footer.Children.Add(B("Cancel",dialog.Close));
            find.TextChanged+=(s,e)=>draw();
            list.MouseDoubleClick+=(s,e)=>{if(selected!=null)dialog.DialogResult=true;};
            dialog.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Enter && selected!=null)dialog.DialogResult=true;
                if(e.Key==Key.Escape)dialog.Close();
            };
            dialog.Loaded+=(s,e)=>find.Focus();
            draw();
            if(dialog.ShowDialog()!=true || selected==null)return;
            if(copy){CopyDefinition(selected);return;}
            repeatBrush=repeat.IsChecked==true;
            recentObjects.Remove(selected.Key); recentObjects.Add(selected.Key);
            if(recentObjects.Count>8)recentObjects.RemoveAt(0);
            if(selected.Basic){ Run(selected.Id); return; }
            if(selected.Anchor==null && selected.Candidates.Count>0)
            {
                var choice=Pick("Canvas anchor",selected.Candidates.Concat(new[]{"Form only"}));
                if(choice==null)return;
                if(choice!="Form only")selected.Anchor=choice;
            }
            var item=selected.New(graph.Free(selected.Id+"-"+Doc.Project.Screen),Doc.Project.Screen);
            var needed=selected.Slots.Where(slot=>slot.Default==null && slot.Name!=selected.Anchor && slot.Name!=selected.Extent &&
                (!selected.Polygon || slot.Name!="outline") && SceneObject.Field(item,slot.Name)==null).ToArray();
            if(needed.Length!=0 && !SlotDialog(selected,item,needed))return;
            Mode("Scene");
            brushSchema=selected;brushItem=item;brushOwner=Doc;brushSource=D.Texts[MapProject.Scene];
            View.Vertices.Clear();
            if(!selected.Spatial){CommitBrush(item);return;}
            View.Placement="Catalog";
            View.Ghost=selected;
            Options();SetToolActive();View.Focus();
        }

        static FrameworkElement SymbolPreview(SceneSchema schema)
        {
            var group=new DrawingGroup();
            var type=schema.Kind;
            using(var g=group.Open())
            {
                g.DrawRectangle(Ui.Brush(Ui.Dark),null,new Rect(0,0,234,84));
                var ink=Ui.Brush(Ui.Accent);
                var edge=new Pen(ink,1);
                var center=new Point(117,40);
                if(type=="Light" || type=="Flashlight")
                {
                    Color color=Colors.LightYellow;
                    var value=schema.Slots.FirstOrDefault(p=>p.Name=="color");
                    if(value!=null && value.Default!=null && System.Text.RegularExpressions.Regex.IsMatch(value.Default,"^#[a-fA-F0-9]{6}$"))
                        color=(Color)ColorConverter.ConvertFromString(value.Default);
                    g.DrawEllipse(new RadialGradientBrush(color,Colors.Transparent),null,center,41,41);
                }
                else if(schema.Id=="precipitation" || type=="Emitter")
                    for(int i=1;i<34;i++)g.DrawLine(edge,new Point(i*7,i*17%73),new Point(i*7-3,i*17%73+9));
                else if(type=="Sound" || type=="SurfaceSound")
                    for(int i=1;i<=4;i++)g.DrawEllipse(null,edge,center,9*i,9*i);
                else if(schema.Extent!=null || schema.Anchor=="rect" || schema.Polygon)
                    g.DrawRectangle(Ui.Brush("#40369EAA"),edge,new Rect(50,16,134,52));
                else
                {
                    g.DrawLine(edge,new Point(60,40),new Point(174,40));
                    g.DrawEllipse(ink,null,center,6,6);
                }
            }
            return new Image{Source=new DrawingImage(group),Height=88,Margin=new Thickness(0,8,0,8),ToolTip="Placement guide"};
        }

        void CopyDefinition(SceneSchema schema)
        {
            var graph=Doc.Project.Index(D);
            string id=graph.Free(schema.Id+"-local");
            var copy=new XElement(schema.Definition);copy.SetAttributeValue("id",id);
            Change(d=>{
                var root=MapProject.Parse(d.Texts[MapProject.Scene]);
                SceneSchema.Section(root.Root,schema.Recipe?"Recipes":"Presets").Add(copy);
                d.Texts[MapProject.Scene]=root.ToString(SaveOptions.DisableFormatting);
            });
            Mode("Scene");RevealRecord(Doc.Project.Index(D).Records.First(r=>r.Id==id),false);
        }

        void CancelCatalog()
        {
            View.Vertices.Clear();View.Ghost=null;brushItem=null;brushOwner=null;brushSchema=null;brushSource=null;
            if(View.Placement=="Catalog")View.Placement="Inspect";
            View.InvalidateVisual();
        }

        void BrushOptions()
        {
            options.Children.Add(B(brushSchema.Id,AddCatalog));
            options.Children.Add(B("Coordinates…",()=>{
                var values=Ui.Ask(this,"Place precisely","X","240","Y","180","End X","300","End Y","224");
                if(values!=null)DropCatalog(Ui.Int(values[0],0,479),Ui.Int(values[1],0,359),Ui.Int(values[2],0,479),Ui.Int(values[3],0,359));
            }));
            if(brushSchema.Polygon)
            {
                options.Children.Add(B("Undo vertex",()=>{if(View.Vertices.Count>0) View.Vertices.RemoveAt(View.Vertices.Count-1);View.InvalidateVisual();}));
                options.Children.Add(B("Finish polygon",FinishPolygon));
            }
            options.Children.Add(B("Repeat",()=>{repeatBrush=!repeatBrush;Options();},"Keep placing",repeatBrush));
            options.Children.Add(B("Snap",()=>{View.Snap=!View.Snap;Options();},"Snap to grid",View.Snap));
            options.Children.Add(B("Cancel",()=>{CancelCatalog();Options();SetToolActive();},"Escape"));
        }

        void DropCatalog(int x,int y,int x2,int y2)
        {
            if(brushOwner!=Doc){CancelCatalog();return;}
            int step=View.Snap?Math.Max(1,D.Grid):1;
            x=x/step*step;y=y/step*step;x2=x2/step*step;y2=y2/step*step;
            if(brushSchema.Polygon)
            {
                var p=new Point(x,y);
                if(View.Vertices.Count>=3 && (View.Vertices.First()==p || View.Vertices.Last()==p)){FinishPolygon();return;}
                if(!View.Vertices.Contains(p)) View.Vertices.Add(p);
                View.InvalidateVisual();return;
            }
            var copy=new XElement(brushItem);
            brushSchema.Position(copy,x,y,x2,y2);
            CommitBrush(copy);
        }

        void FinishPolygon()
        {
            var points=View.Vertices;
            if(points.Count<3)throw new IOException("Click at least three corners.");
            var copy=new XElement(brushItem);
            var origin=points.First();
            if(brushSchema.Anchor!=null) SceneSchema.Write(copy,brushSchema.Anchor,(int)origin.X+","+(int)origin.Y);
            else origin=new Point();
            SceneSchema.Write(copy,"outline",string.Join(";",points.Select(p=>(int)(p.X-origin.X)+","+(int)(p.Y-origin.Y))));
            CommitBrush(copy);
        }

        void CommitBrush(XElement item)
        {
            if(brushOwner!=Doc || brushSource!=D.Texts[MapProject.Scene]){CancelCatalog();Options();throw new IOException("Scene changed. Choose the brush again.");}
            brushSchema.Validate(item);
            var id=(string)item.Attribute("id");
            if(Doc.Project.Index(D).Ids.Contains(id))throw new IOException("That ID is already in use.");
            int room=Doc.Project.Screen;
            Change(d=>{
                var xml=MapProject.Parse(d.Texts[MapProject.Scene]);
                var placement=new XElement(item);
                RegisterImages(Doc.Project.Index(D),xml.Root,placement);
                SceneSchema.Append(xml.Root,placement,room);
                d.Texts[MapProject.Scene]=xml.ToString(SaveOptions.DisableFormatting);
            });
            var graph=Doc.Project.Index(D);
            View.Vertices.Clear();
            if(!repeatBrush || !brushSchema.Spatial)CancelCatalog();
            else
            {
                brushSource=D.Texts[MapProject.Scene];
                brushItem.SetAttributeValue("id",graph.Free(brushSchema.Id+"-"+room));
            }
            objectFilter=""; objectScope=0;objectMode="All";
            var row=graph.Records.First(r=>r.Id==id);
            View.Select(View.CurrentScene.Items.FirstOrDefault(i=>i.Key==row.Item.Key)??row.Item,false);
            Options();SetToolActive();
        }
    }

    internal sealed partial class Viewport
    {
        public SceneSchema Ghost;
        public readonly List<Point> Vertices=new List<Point>();
        void DrawPlacement(DrawingContext g)
        {
            if (Ghost==null || Placement!="Catalog" || !IsMouseOver) return;
            var step=Snap?Math.Max(1,D.Grid):1;
            Func<Point,Point> canvas=p=>new Point(Left+(int)p.X/step*step*Z,Top+(int)p.Y/step*step*Z);
            var cursor=canvas(new Point(CursorX,CursorY));
            var pen=PenOf("#FFE287");
            var start=IsMouseCaptured?canvas(anchor):cursor;
            if(Ghost.Polygon)
            {
                var pts=Vertices.Select(canvas).Concat(new[]{cursor}).ToArray();
                for(int i=1;i<pts.Length;i++)g.DrawLine(pen,pts[i-1],pts[i]);
                if(pts.Length>=3) g.DrawLine(pen,pts.Last(),pts.First());
                foreach(var p in pts)g.DrawEllipse(pen.Brush,null,p,3,3);
            }
            else if(Ghost.Anchor=="rect" || Ghost.Extent!=null)g.DrawRectangle(Ui.Brush("#30FFE287"),pen,new Rect(start,cursor));
            else
            {
                double radius;
                if(!Double.TryParse((string)Ghost.Definition.Attribute("radius"),NumberStyles.Float,CultureInfo.InvariantCulture,out radius)) radius=6;
                g.DrawEllipse(Ui.Brush("#28FFE287"),pen,start,radius*Z,radius*Z);
            }
            g.DrawEllipse(pen.Brush,null,start,3,3);
        }
    }
}
