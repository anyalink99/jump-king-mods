using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class PlacementCompiler
    {
        private readonly List<string> slots=new List<string>();
        private bool Pool(XElement e)
        {
            string recipe=Take(e,"recipe");int capacity=int.Parse(Take(e,"capacity"),CultureInfo.InvariantCulture);
            if(capacity<1||capacity>128||slots.Count+capacity>512)throw new InvalidDataException(id+": use 1..128 slots per pool and up to 512 per map");
            var p=Part(id,"spawnPool","screen",screen,"capacity",capacity.ToString());
            foreach(string attr in new[]{"radius","offscreen","lifetime","position","velocity","spread","overflow"})
                if(e.Attribute(attr)!=null)Field(p,attr,Take(e,attr));
            for(int i=1;i<=capacity;i++){
                string slot=id+".s"+i;slots.Add(slot);
                var instance=E("Instance","id",slot,"recipe",recipe);
                foreach(var arg in e.Attributes())instance.SetAttributeValue(arg.Name,arg.Value);
                foreach(var arg in e.Elements("Arg"))instance.Add(new XElement(arg));
                var definition=root.Elements("Recipes").Elements("Recipe").FirstOrDefault(d=>Attr(d,"id")==recipe);
                if(definition!=null)foreach(var parameter in definition.Elements("Parameters").Elements("Param")){
                    string key=Attr(parameter,"name");
                    if((key=="screen"||key=="position")&&!instance.Elements("Arg").Any(a=>Attr(a,"name")==key))
                        instance.Add(E("Arg","name",key,"value",key=="screen"?"1":"0,0"));
                }
                Section("Instances").Add(instance);
                foreach(var ev in e.Elements().Where(x=>x.Name!="Arg")){
                    var trigger=new XElement(ev);trigger.Name="On";
                    if(!new[]{"OnSpawn","OnDespawn","OnContact","OnLeave"}.Contains(ev.Name.LocalName))throw new InvalidDataException("Unknown pool event "+ev.Name);
                    trigger.SetAttributeValue("event",slot+"."+ev.Name.LocalName.Substring(2).ToLowerInvariant());
                    foreach(var a in trigger.DescendantsAndSelf().Attributes())a.Value=a.Value.Replace("self.",slot+".").Replace("@self",slot);
                    Trigger(trigger,slot);
                }
            }
            return true;
        }
        internal void AttachSlots()
        {
            if(slots.Count==0)return;
            var parts=Section("Components").Elements().Where(c=>Attr(c,"kind")=="transform").ToArray();
            foreach(var slot in slots){
                var roots=parts.Where(c=>Attr(c,"id").StartsWith(slot+".",StringComparison.Ordinal)&&!c.Elements().Any(v=>Attr(v,"name")=="parent")).ToArray();
                if(roots.Length==0)throw new InvalidDataException(slot+": pooled recipes need a root transform");
                Part(slot,"transform","screen",Braces(slot+".room"),"position",Braces(slot+".location"),"visible",Braces(slot+".active"));
                foreach(var transform in roots){
                    transform.Elements().Where(v=>Attr(v,"name")=="screen").Remove();
                    Field(transform,"parent",slot);
                }
            }
        }
        private XElement SpawnAction(XElement item)
        {
            string target=Attr(item,"pool",Attr(item,"target")),request=Unique();
            var p=Part(request,"spawnRequest","pool",target);
            foreach(var a in item.Attributes())if(a.Name!="target"&&a.Name!="pool")Field(p,a.Name.LocalName,a.Value);
            return E("Action","op","spawn","target",request);
        }
    }
    internal static partial class PrimitiveRegistry
    {
        private static void PoolFields(ComponentRegistry r)
        {
            r.Add(new ComponentDescriptor("spawnPool",SceneStateScope.Attempt,Room(),I("capacity",1,1,128),V("position"),V("velocity"),V("spread"),
                N("radius",12,0,1024),N("lifetime",0,0,86400),B("offscreen"),Options("overflow","reject","oldest")));
            r.Add(new ComponentDescriptor("spawnRequest",SceneStateScope.Attempt,T("pool"),V("position"),V("velocity"),V("spread"),I("count",1,1,128),N("lifetime",0,0,86400)));
        }
    }
}
