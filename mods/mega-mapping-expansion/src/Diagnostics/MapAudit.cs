using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal static class MapAudit
    {
        internal static IEnumerable<string> Check(string root,SceneDocument doc,int screens)
        {
            var source=RecipeCompiler.RawSource(root);
            if(source==null)yield break;
            var elements=source.Descendants().ToArray();
            Func<XElement,string> where=e=>{
                var origin=e==null?null:e.Annotation<PlacementCompiler.Location>();
                return origin!=null?origin.Path+"("+origin.Line+")":Path.Combine(root,MappingFiles.Settings)+"("+(e==null?1:((System.Xml.IXmlLineInfo)e).LineNumber)+")";
            };
            var ids=elements.Where(e=>e.Attribute("id")!=null).ToLookup(e=>(string)e.Attribute("id"));
            Func<string,string> at=id=>where(ids[id].FirstOrDefault());
            yield return where(source.Root)+" [requirements] Mega Mapping Expansion 2.3.0, JK Runtime >= 2.11.0";
            foreach(var group in doc.Bindings.GroupBy(b=>b.Target).Where(g=>g.Count()>1))
                yield return at(group.Key.Split('/')[0])+" [conflict] Multiple bindings for "+group.Key;
            var reads=new HashSet<string>(doc.Graph.Select(g=>g.Source??""));
            foreach(var variable in doc.Variables){
                if(variable.Scope==SceneStateScope.Save)yield return at(variable.Id)+" [save] "+variable.Id+" in "+doc.SaveId;
                if(!reads.Contains("variable:"+variable.Id)&&ids[variable.Id].Any(x=>x.Name=="Variable")&&!doc.Rules.Any(r=>r.Actions.Any(a=>a.Target==variable.Id))&&!elements.Any(e=>((string)e.Attribute("include")??"").Contains(variable.Id)))
                    yield return at(variable.Id)+" [unused] No direct reads or writes for "+variable.Id;
            }
            var edges=doc.Rules.Where(r=>!r.Once&&r.Cooldown==0).SelectMany(r=>r.Actions.Where(a=>a.Operation=="emit"&&a.Delay==0).Select(a=>new{From=r.Event,To=a.Target,Rule=r.Id})).ToLookup(a=>a.From);
            var done=new HashSet<string>();
            foreach(var group in edges){
                if(done.Contains(group.Key))continue;
                var stop=new HashSet<string>();var queue=new Queue<string>();queue.Enqueue(group.Key);
                while(queue.Count>0){
                    var key=queue.Dequeue();if(!stop.Add(key))continue;
                    foreach(var next in edges[key]){
                        if(next.To==group.Key){yield return at(next.Rule)+" [loop] Possible immediate event cycle through "+next.To;done.UnionWith(stop);queue.Clear();break;}
                        if(!done.Contains(next.To))queue.Enqueue(next.To);
                    }
                }
                done.Add(group.Key);
            }
            foreach(var machine in elements.Where(e=>e.Name=="Quest"||e.Name=="StateMachine"||e.Name=="RoomState"||e.Name=="Dialogue")){
                var states=machine.Elements().Where(s=>s.Name=="Stage"||s.Name=="State"||s.Name=="Line").ToArray();
                if(states.Length==0)continue;
                var seen=new HashSet<string>{(string)machine.Attribute("initial")??(string)states[0].Attribute("id")};
                foreach(var set in elements.Where(e=>e.Name=="SetState"&&(string)e.Attribute("target")== (string)machine.Attribute("id")))seen.Add((string)set.Attribute("value"));
                bool again=true;
                while(again){
                    again=false;
                    for(int i=0;i<states.Length;i++)if(seen.Contains((string)states[i].Attribute("id"))){
                        foreach(var a in states[i].DescendantsAndSelf().Attributes().Where(a=>a.Name=="to"||a.Name=="next"))again|=seen.Add(a.Value);
                        if(machine.Name=="Dialogue"&&states[i].Attribute("next")==null&&i+1<states.Length)again|=seen.Add((string)states[i+1].Attribute("id"));
                    }
                }
                foreach(var state in states)if(!seen.Contains((string)state.Attribute("id")))yield return where(state)+" [reachability] No static path to "+(string)state.Attribute("id");
            }
            foreach(var zone in elements.Where(e=>e.Name=="Zone"||e.Name=="Sensor")){
                string rect=(string)zone.Attribute("rect");if(rect==null)continue;
                var parts=rect.Split(',');if(parts.Length!=4||rect.Contains("{"))continue;
                var r=parts.Select(v=>double.Parse(v,CultureInfo.InvariantCulture)).ToArray();
                if(r[0]<0||r[1]<0||r[0]+r[2]>480||r[1]+r[3]>360)yield return where(zone)+" [zone] Region extends outside 480 x 360";
            }
            foreach(var e in elements.Where(e=>e.Name=="Gameplay"||e.Name=="Player"||e.Name=="TimeControl"))
                yield return where(e)+" [restriction] Review release on room exit for "+e.Name+" "+(string)e.Attribute("id");
            foreach(var group in elements.Where(e=>e.Name=="Screen").GroupBy(e=>(string)e.Attribute("number"))){
                var room=group.SelectMany(e=>e.Descendants()).ToArray();
                int lights=room.Count(e=>e.Name=="Light"),surfaces=room.Count(e=>e.Name=="Water"||e.Name=="Mirror"),slots=room.Where(e=>e.Name=="SpawnPool").Sum(e=>(int?)e.Attribute("capacity")??0);
                if(int.Parse(group.Key)>screens)yield return where(group.First())+" [screen] Outside map layout";
                yield return where(group.First())+(lights>16||surfaces>4||slots>64||room.Length>256?" [budget] ":" [screen] ")+group.Key+" · "+lights+" lights, "+surfaces+" surfaces, "+slots+" slots, "+room.Length+" XML elements";
            }
        }
    }
}
