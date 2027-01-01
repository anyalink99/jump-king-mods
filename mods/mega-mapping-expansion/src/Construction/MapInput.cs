using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion.Api;
using Microsoft.Xna.Framework.Input;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class PlacementCompiler
    {
        private bool InteractiveElement(XElement e)
        {
            if(e.Name=="Dialogue")return Dialogue(e);
            if(e.Name=="Character")return Character(e);
            if(e.Name=="SpawnPool")return Pool(e);
            if(e.Name!="InputAction"&&e.Name!="InputSequence")return false;
            var p=Part(id,"mapInput","screen",screen);
            if(e.Name=="InputSequence"&&Attr(e,"steps")=="")throw new InvalidDataException(id+": missing steps");
            foreach(var a in e.Attributes().ToArray())Field(p,a.Name.LocalName,Take(e,a.Name.LocalName));
            Empty(e);return true;
        }
    }
    internal static partial class PrimitiveRegistry
    {
        private static void InteractiveFields(ComponentRegistry r)
        {
            r.Add(new ComponentDescriptor("mapInput",SceneStateScope.Attempt,Room(),T("key"),T("pad"),T("steps"),N("hold",.5,.01,60),N("window",.3,.01,60)));
            DialogueFields(r);PoolFields(r);
        }
    }
    internal sealed partial class SceneProgram
    {
        private sealed class MapAction
        {
            internal string Id,Key,Pad;
            internal Keys[] Keys;
            internal Buttons[] Buttons;
            internal string[] Steps;
            internal bool Injected;
            internal void Bind(string key,string pad)
            {
                Key=key;Pad=pad;
                Keys=ParseChord<Keys>(key);Buttons=ParseChord<Buttons>(pad);
            }
            private static T[] ParseChord<T>(string text) where T:struct
            {
                if(text=="")return new T[0];
                var values=text.Split('+');
                if(values.Length>4)throw new InvalidDataException("Input chord exceeds four buttons");
                return values.Select(k=>{
                    T value;
                    if(!Enum.TryParse<T>(k.Trim(),true,out value)||!Enum.IsDefined(typeof(T),value)||Convert.ToInt32(value)==0)
                        throw new InvalidDataException("Unknown "+typeof(T).Name+" button "+k);
                    return value;
                }).ToArray();
            }
        }
        private readonly Dictionary<string,MapAction> actions23=new Dictionary<string,MapAction>();
        internal void InjectInput(string id,bool down){actions23[id].Injected=down;}
        internal void Remap(XElement bindings)
        {
            foreach(var bind in bindings.Elements("Bind")){
                MapAction a;
                if(!actions23.TryGetValue((string)bind.Attribute("id")??"",out a)||a.Steps.Length>0)continue;
                var copy=new MapAction{Id=a.Id,Steps=a.Steps};
                copy.Bind((string)bind.Attribute("key")??a.Key,(string)bind.Attribute("pad")??a.Pad);
                actions23[a.Id]=copy;
                Observe(a.Id+".label",SceneValue.String(copy.Key==""?copy.Pad:copy.Key));
            }
        }
        private bool readDevice;
        internal void ActivateInputs()
        {
            if(actions23.Count==0)return;
            string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MegaMappingExpansion","bindings.xml");
            if(File.Exists(file)){
                try{Remap(XElement.Load(file));}
                catch(Exception ex){System.Diagnostics.Trace.WriteLine("MME bindings: "+ex.Message);}
            }
            readDevice=true;
        }
        private void PrepareInteractive()
        {
            foreach(var c in Components.Values)if(c.Descriptor.Kind=="mapInput"){
                string k=c.Id;
                var a=new MapAction{Id=k,Steps=Word(k,"steps").Split(new[]{',',';'},StringSplitOptions.RemoveEmptyEntries).Select(s=>s.Trim()).ToArray()};
                a.Bind(Word(k,"key"),Word(k,"pad"));
                if(a.Steps.Length==0&&a.Keys.Length+a.Buttons.Length==0)throw new InvalidDataException(k+": specify key or pad");
                actions23.Add(k,a);
                foreach(string edge in new[]{"pressed","held","released","longPress","doubleTap","longHeld"})Register(k+"."+edge,SceneValue.Boolean(false));
                Register(k+".label",SceneValue.String(a.Key==""?a.Pad:a.Key));Register(k+".seconds",SceneValue.Number(0));
                Register(k+".deadline",SceneValue.Number(-1));Register(k+".step",SceneValue.Number(0));
            }
            PrepareDialogue();PreparePools();
        }
        private void ValidateInteractive()
        {
            foreach(var a in actions23.Values)foreach(string step in a.Steps)
                if(!actions23.ContainsKey(step)||actions23[step].Steps.Length!=0)throw new InvalidDataException(a.Id+": unknown input action "+step);
            ValidateDialogue();ValidatePools();
        }
        private void Edge(string id,string name,bool value)
        {
            Observe(id+"."+name,SceneValue.Boolean(value));
            if(value&&name!="held"&&name!="longHeld")Cue(id,name,CurrentRoom);
        }
        private void ReadAction(MapAction a,bool down)
        {
            string k=a.Id;
            bool held=Sample(k+".held")!=0,pressed=down&&!held;
            double seconds=down?Sample(k+".seconds")+inputDelta:0;
            bool longer=seconds>=Amount(k,"hold");
            bool twice=pressed&&gameplayTime<=Sample(k+".deadline");
            if(pressed)Observe(k+".deadline",SceneValue.Number(twice?-1:gameplayTime+Amount(k,"window")));
            Edge(k,"pressed",pressed);Edge(k,"held",down);Edge(k,"released",held&&!down);
            Edge(k,"longPress",longer&&Sample(k+".longHeld")==0);Edge(k,"longHeld",longer);Edge(k,"doubleTap",twice);
            Observe(k+".seconds",SceneValue.Number(seconds));
        }
        private double inputDelta;
        private void StepInteractive(double dt)
        {
            if(dt<=0)return;
            inputDelta=dt;
            if(actions23.Count!=0){
                bool poll=readDevice&&JumpKing.Game1.instance.IsActive;
                var keys=poll?Keyboard.GetState():default(KeyboardState);
                var pad=poll?GamePad.GetState(Microsoft.Xna.Framework.PlayerIndex.One):default(GamePadState);
                bool any=false;
                foreach(var a in actions23.Values)if(a.Steps.Length==0){
                    bool kb=a.Keys.Length!=0,gp=a.Buttons.Length!=0;
                    foreach(var key in a.Keys)kb&=keys.IsKeyDown(key);
                    foreach(var button in a.Buttons)gp&=pad.IsButtonDown(button);
                    if(kb||gp)Observe(a.Id+".label",SceneValue.String(gp?a.Pad:a.Key));
                    int room=(int)Amount(a.Id,"screen");
                    ReadAction(a,(room==0||room==CurrentRoom)&&(kb||gp||a.Injected));any|=Sample(a.Id+".pressed")!=0;
                }
                foreach(var a in actions23.Values)if(a.Steps.Length!=0){
                    string k=a.Id;int room=(int)Amount(k,"screen");
                    int i=gameplayTime>Sample(k+".deadline")?0:(int)Sample(k+".step");
                    if(room!=0&&room!=CurrentRoom)i=0;
                    else if(any){
                        i=Sample(a.Steps[i]+".pressed")!=0?i+1:Sample(a.Steps[0]+".pressed")!=0?1:0;
                        Observe(k+".deadline",SceneValue.Number(gameplayTime+Amount(k,"window")));
                    }
                    bool hit=i==a.Steps.Length;Observe(k+".step",SceneValue.Number(hit?0:i));Edge(k,"released",Sample(k+".held")!=0&&!hit);Edge(k,"pressed",hit);Edge(k,"held",hit);
                }
            }
            StepDialogue(dt);StepPools(dt);
        }
        private bool InteractiveAction(ActionData a,SceneEventSample cause){return ConversationAction(a,cause)||PoolAction(a,cause);}
    }
}
