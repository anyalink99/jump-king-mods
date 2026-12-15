using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed class SceneHandles
    {
        internal readonly CanvasObject Owner;
        internal readonly List<Point> Points=new List<Point>();
        internal readonly string Anchor,Extent;
        readonly string position;
        readonly Point origin;
        readonly bool polygon;
        static string Pair(double x,double y)
        {
            return x.ToString(CultureInfo.InvariantCulture)+","+y.ToString(CultureInfo.InvariantCulture);
        }
        internal SceneHandles(SceneIndex graph,CanvasObject item)
        {
            Owner=item;
            var e=item.Element;
            string key=(string)e.Attribute("recipe")??(string)e.Attribute("preset");
            var schema=key==null ? null : SceneSchema.All(graph).FirstOrDefault(s=>s.Id==key && !s.Basic && (e.Name=="Instance")==s.Recipe);
            if(schema==null && (e.Parent==null || e.Parent.Name!="Screen" && e.Parent.Name!="Screens"))return;
            Anchor=schema==null ? (e.Attribute("rect")!=null ? "rect" : "position") : schema.Anchor;
            if(Anchor==null && schema!=null)
            {
                var defined=schema.Candidates.Where(k=>SceneObject.Field(e,k)!=null).ToArray();
                if(defined.Length==1)Anchor=defined[0];
            }
            if(Anchor==null)return;
            Func<string,string> read=name=>SceneObject.Field(e,name)??(schema==null?null:schema.Slots.Where(p=>p.Name==name).Select(p=>p.Default).FirstOrDefault());
            position=read(Anchor);
            if (string.IsNullOrEmpty(position) || position.Contains("{"))return;
            var values=position.Split(',');
            if(values.Length<2)return;
            origin=PreviewSpec.Pair(values[0]+","+values[1]);
            polygon=schema!=null && schema.Polygon;
            Extent=schema==null?null:schema.Extent;
            if(polygon)
            {
                foreach(var xy in (read("outline")??"").Split(';'))
                    if(xy.Contains(","))Points.Add(origin+(Vector)PreviewSpec.Pair(xy));
            }
            else if(Anchor=="rect" && values.Length==4) Points.Add(origin+(Vector)PreviewSpec.Pair(values[2]+","+values[3]));
            else if(Extent!=null && !String.IsNullOrEmpty(read(Extent)))Points.Add(origin+(Vector)PreviewSpec.Pair(read(Extent)));
            Points.Add(origin);
        }
        internal void Edit(Drawing drawing,int index,Vector delta)
        {
            if(index<0 || index>=Points.Count)throw new IOException("Select the handle again.");
            if(delta.X==0 && delta.Y==0)return;
            CanvasObject.Change(drawing,Owner.Source,Owner.Element,node=>{
                if(index==Points.Count-1)
                {
                    var xy=Pair(origin.X+delta.X,origin.Y+delta.Y);
                    SceneSchema.Write(node,Anchor,Anchor=="rect"?xy+","+string.Join(",",position.Split(',').Skip(2)):xy);
                }
                else if(polygon)
                {
                    var local=Points.Take(Points.Count-1).Select(p=>p-origin).ToArray();
                    local[index]+=delta;
                    SceneSchema.Write(node,"outline",string.Join(";",local.Select(v=>Pair(v.X,v.Y))));
                }
                else
                {
                    var extent=Points[index]+delta-origin;
                    var size=Pair(Math.Max(1,extent.X),Math.Max(Extent=="area"?0:1,extent.Y));
                    if(Anchor=="rect")SceneSchema.Write(node,"rect",Pair(origin.X,origin.Y)+","+size);
                    else SceneSchema.Write(node,Extent,size);
                }
            });
        }
    }

    internal sealed partial class Viewport
    {
        SceneHandles handles;
        int handleIndex=-1;
        SceneHandles Handles()
        {
            if(Selected.Count!=1 || !ShowObjects || !Doc.Map)return null;
            var item=Selected[0];
            if(item.Element==null || !D.Texts.ContainsKey(item.Source) || !CurrentScene.IsVisible(item))return null;
            if(handles==null || handles.Owner!=item)handles=new SceneHandles(Doc.Project.Index(D),item);
            return handles;
        }
        bool BeginHandle(Point p)
        {
            var set=Handles();
            if(set==null)return false;
            handleIndex=set.Points.FindIndex(q=>(q-p).Length<Math.Max(1.5,5/Z));
            return handleIndex>=0;
        }
        void DrawEditHandles(DrawingContext g,RoomPane pane)
        {
            var set=Handles();
            if(set==null)return;
            for(int i=0;i<set.Points.Count;i++)
            {
                Point point=set.Points[i];
                if(inspecting && (i==handleIndex || handleIndex==set.Points.Count-1))point+=last-anchor;
                var center=pane.Canvas(new Rect(point,new Size())).TopLeft;
                g.DrawEllipse(Ui.Brush(i==set.Points.Count-1?"#FFE287":"#B6FFF7"),PenOf("#122338"),center,4,4);
            }
        }
    }
}