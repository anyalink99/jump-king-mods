using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class SceneProgram
    {
        internal Action<int,SceneValue,bool> RouteTravel;
        internal bool RouteCondition(string key)
        {
            return Signals.HasSignal(key)&&Signals.Read(key).Value.X!=0;
        }
        internal static SceneValue ExitPoint(string edge,double x,double y,bool mirror)
        {
            x=Math.Max(0,Math.Min(462,mirror?462-x:x));y=Math.Max(0,Math.Min(334,mirror?334-y:y));
            switch(edge){
                case "top":return SceneValue.Vector(x,331);
                case "bottom":return SceneValue.Vector(x,3);
                case "left":return SceneValue.Vector(459,y);
                case "right":return SceneValue.Vector(3,y);
                default:throw new InvalidDataException("Relative arrival needs an edge");
            }
        }
        internal void NoteRoute(int source,int target)
        {
            var history=Signals.Read("route.history").Value.Text.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries).ToList();
            if(history.Count==0||history.Last()!=source.ToString())history.Add(source.ToString());
            history.Add(target.ToString());
            Observe("route.history",SceneValue.String(string.Join(",",history.Skip(Math.Max(0,history.Count-64)))));
            Observe("route.last",SceneValue.Integer(target));
        }
        private void TakeRoute(string id)
        {
            var p=Setting(id,"position");int to=(int)Amount(id,"to");
            if(Amount(id,"relative")!=0){
                var pos=Signals.Read("player.position").Value;
                p=ExitPoint(Word(id,"edge"),pos.X,pos.Y,Amount(id,"mirror")!=0);
            }
            if(p.X<0||p.X>462||p.Y<0||p.Y>334)throw new InvalidDataException(id+": arrival outside room");
            if(RouteTravel!=null)RouteTravel(to,p,Word(id,"velocity")=="keep");else Go(to,p);
            NoteRoute(CurrentRoom,to);Cue(id,"crossed",CurrentRoom);
        }
    }
}
