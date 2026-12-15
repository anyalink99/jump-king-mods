using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal static partial class PrimitiveRegistry
    {
        internal static readonly string[] Policies=("pause autoPause restart exitToMenu closeRequest timer hideMenu movement jump left right invert facing walk visible footsteps sounds equipment pickups npc pose crown gear areaName statistics skip").Split(' ');
        internal static readonly string[] Rates={"worldSpeed","visualSpeed","physicsSpeed","audioSpeed"};
        private static void PolicyFields(ComponentRegistry r)
        {
            var fields=new List<FieldDescriptor>{Room(),T("zone",reference:ReferenceKind.Component),B("enabled",true),N("priority"),N("hold",0,0,86400)};
            foreach(string k in Policies){
                if(k=="closeRequest")fields.Add(Options(k,"","allow","confirm","defer","restartTrial","restoreCheckpoint"));
                else if(k=="skip")fields.Add(Options(k,"","enabled","disabled","force"));
                else if(k=="facing"||k=="walk")fields.Add(Options(k,"","left","right","none"));
                else if(k=="hideMenu"||k=="pose")fields.Add(T(k));
                else fields.Add(Options(k,"","true","false","enabled","disabled","show","hide","inherit"));
            }
            foreach(string k in Rates)fields.Add(N(k,-1,-1,4));
            r.Add(new ComponentDescriptor("gameplay",SceneStateScope.Attempt,fields.ToArray()));
        }
    }
    internal sealed partial class PlacementCompiler
    {
        private bool PolicyElement(XElement e)
        {
            if(e.Name!="Gameplay"&&e.Name!="Player"&&e.Name!="TimeControl")return false;
            if(e.Attribute("when")!=null)e.SetAttributeValue("enabled",Braces(Take(e,"when")));
            if(e.Attribute("freeze")!=null)e.SetAttributeValue("worldSpeed",Take(e,"freeze")=="true"?"0":"1");
            var p=Part(id,"gameplay","screen",screen);
            foreach(var a in e.Attributes().ToArray())Field(p,a.Name.LocalName,Take(e,a.Name.LocalName));
            Empty(e);return true;
        }
    }
    internal sealed partial class SceneProgram
    {
        private string[] policies;
        private readonly Dictionary<string,string> policySources=new Dictionary<string,string>();
        internal IEnumerable<KeyValuePair<string,string>> PolicySources{get{return policySources;}}
        internal bool HasPolicies{get{return policies.Length!=0;}}
        internal bool Emergency;
        internal string Policy(string key,string fallback="")
        {
            string owner;
            if(Emergency||!policySources.TryGetValue(key,out owner))return fallback;
            string v=Word(owner,key);
            return v=="false"||v=="hide"?"disabled":v=="true"||v=="show"?"enabled":v;
        }
        internal bool Blocks(string key){return Policy(key)=="disabled";}
        internal double Rate(string key)
        {
            if(!HasPolicies||Emergency)return 1;
            if((key=="worldSpeed"||key=="physicsSpeed")&&Sample("scene.hitstop")>0)return 0;
            string id;return policySources.TryGetValue(key,out id)?Amount(id,key):1;
        }
        private void PreparePolicies()
        {
            policies=Components.Values.Where(c=>c.Descriptor.Kind=="gameplay").Select(c=>c.Id)
                .OrderBy(k=>Word(k,"zone")!=""?2:Amount(k,"screen")>0?1:0).ThenBy(k=>Amount(k,"priority")).ToArray();
            if(!HasPolicies)return;
            Register("scene.hitstop",SceneValue.Number(0));
            foreach(string id in policies){Register(id+".override",SceneValue.Number(-1));Register(id+".expires",SceneValue.Number(0));}
        }
        private void ValidatePolicies()
        {
            foreach(string id in policies){
                string zone=Word(id,"zone");
                if(zone!=""&&Components[zone].Descriptor.Kind!="sensor")throw new InvalidDataException(id+": zone must be a sensor");
                foreach(var k in Word(id,"hideMenu").Split(',')){
                    int n;if(k!=""&&(!int.TryParse(k,out n)||n<1||n>128))throw new InvalidDataException(id+": hideMenu expects one-based indices");
                }
            }
            StepPolicies(0);
        }
        private void StepPolicies(double dt)
        {
            if(!HasPolicies)return;
            double remaining=Sample("scene.hitstop");if(remaining>0)Observe("scene.hitstop",SceneValue.Number(Math.Max(0,remaining-dt)));
            policySources.Clear();
            foreach(string id in policies){
                string zone=Word(id,"zone");double active=Sample(id+".override"),left=Sample(id+".expires");
                if(left>0){left=Math.Max(0,left-dt);Observe(id+".expires",SceneValue.Number(left));if(left==0)Observe(id+".override",SceneValue.Number(active=-1));}
                if(!InRoom(id)||(active<0?Amount(id,"enabled"):active)==0||zone!=""&&Sample(zone+".touching")==0)continue;
                foreach(string k in PrimitiveRegistry.Policies)if(Word(id,k)!="")policySources[k]=id;
                foreach(string k in PrimitiveRegistry.Rates)if(Amount(id,k)>=0)policySources[k]=id;
            }
        }
        private bool PolicyAction(ActionData a,SceneEventSample cause)
        {
            if(!policies.Contains(a.Target))return false;
            if(a.Operation=="hitstop"){
                if(a.Duration<=0||a.Duration>2)throw new InvalidDataException("Hitstop needs a duration in (0,2]");
                if(cause!=null)Observe("scene.hitstop",SceneValue.Number(a.Duration));return true;
            }
            if(a.Operation!="enable"&&a.Operation!="disable"&&a.Operation!="release")throw new InvalidDataException(a.Target+": expected enable, disable or release");
            if(cause!=null){
                Observe(a.Target+".override",SceneValue.Number(a.Operation=="enable"?1:a.Operation=="disable"?0:-1));
                Observe(a.Target+".expires",SceneValue.Number(a.Duration>0?a.Duration:Amount(a.Target,"hold")));StepPolicies(0);
            }
            return true;
        }
    }
}
