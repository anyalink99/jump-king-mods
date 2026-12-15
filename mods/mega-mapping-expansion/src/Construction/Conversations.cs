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
        private readonly List<string> people=new List<string>(),conversations=new List<string>();
        private readonly Dictionary<string,List<string>> speech=new Dictionary<string,List<string>>();
        private static readonly List<string> emptySpeech=new List<string>();
        private List<string> Lines(string k){List<string> l;return speech.TryGetValue(k,out l)?l:emptySpeech;}
        private void PrepareDialogue()
        {
            foreach(var c in Components.Values){
                string k=c.Id;
                switch(c.Descriptor.Kind){
                    case "mapActor":
                        people.Add(k);string sprite=Word(k,"sprite");
                        foreach(string state in new[]{"near","talking","moving"})Register(sprite+"."+state,SceneValue.Boolean(false));
                        Register(sprite+".location",SceneValue.Vector(0,0));break;
                    case "conversation":
                        conversations.Add(k);
                        Register(k+".active",SceneValue.Boolean(false));Register(k+".line",SceneValue.String(""));Register(k+".text",SceneValue.String(""));
                        foreach(string state in new[]{"cursor","typed","direction"})Register(k+"."+state,SceneValue.Number(0));break;
                    case "speech":
                        string owner=Word(k,"owner");
                        if(!speech.ContainsKey(owner))speech[owner]=new List<string>();
                        speech[owner].Add(k);break;
                }
            }
        }
        private void ValidateDialogue()
        {
            foreach(string k in people)if(Word(k,"dialogue")!=""&&!conversations.Contains(Word(k,"dialogue")))throw new InvalidDataException(k+": unknown dialogue");
            foreach(string k in conversations){
                if(Lines(k).Count==0)throw new InvalidDataException(k+": missing dialogue lines");
                foreach(string action in new[]{"input","up","down"})if(Word(k,action)!=""&&!actions23.ContainsKey(Word(k,action)))throw new InvalidDataException(k+": unknown "+action+" action");
                foreach(var line in Lines(k))foreach(var row in Lines(line).Concat(new[]{line})){
                    string guard=Word(row,"guard"),next=Word(row,"next");
                    if(guard!=""&&Graph.Describe(guard).Kind!=SceneValueKind.Boolean)throw new InvalidDataException(row+": expected boolean guard");
                    if(next!=""&&next!="end"&&!Lines(k).Contains(k+"."+next))throw new InvalidDataException(row+": unknown next line "+next);
                }
            }
        }
        private bool AvailableLine(string id){string g=Word(id,"guard");return g==""||Graph.Read(g).X!=0;}
        private string LocalLine(string id)
        {
            string lang=Signals.Read("language.culture").Value.Text;
            foreach(string loc in Lines(id))if(Word(loc,"type")=="translation"&&(lang.Equals(Word(loc,"tag"),StringComparison.OrdinalIgnoreCase)||lang.StartsWith(Word(loc,"tag")+"-",StringComparison.OrdinalIgnoreCase)))return Word(loc,"message");
            return Word(id,"message");
        }
        private string CurrentLine(string k){return k+"."+Signals.Read(k+".line").Value.Text;}
        private bool conversationClosed;
        private void Speak(string k,string next,bool first)
        {
            var list=Lines(k);
            int i=first?0:next=="end"?list.Count:next!=""?list.IndexOf(k+"."+next):list.IndexOf(CurrentLine(k))+1;
            while(i<list.Count&&!AvailableLine(list[i]))i++;
            bool active=i<list.Count;
            Observe(k+".active",SceneValue.Boolean(active));Observe(k+".line",SceneValue.String(active?Word(list[i],"tag"):""));
            Observe(k+".typed",SceneValue.Number(0));Observe(k+".cursor",SceneValue.Number(0));Observe(k+".text",SceneValue.String(""));
            if(active)Cue(list[i],"spoken",CurrentRoom);
            else {conversationClosed=true;SetVariable(k+".visits",SceneValue.Number(ReadVariable(k+".visits").X+1));Cue(k,"completed",CurrentRoom);}
        }
        private bool ConversationAction(ActionData a,SceneEventSample cause)
        {
            string k=a.Target;
            if(!conversations.Contains(k))return false;
            if(!new[]{"talk","advance","selectNext","selectPrevious","endTalk"}.Contains(a.Operation))throw new InvalidDataException(k+": invalid dialogue action "+a.Operation);
            if(cause==null)return true;
            if(a.Operation=="talk"){
                if(!conversationClosed&&!conversations.Any(c=>Sample(c+".active")!=0)&&(Amount(k,"screen")==0||Amount(k,"screen")==CurrentRoom))Speak(k,"",true);
            }else if(a.Operation=="endTalk"){if(Sample(k+".active")!=0)Speak(k,"end",false);}
            else if(Sample(k+".active")!=0)ShowLine(k,0,a.Operation=="advance",a.Operation=="selectNext"?1:a.Operation=="selectPrevious"?-1:0);
            return true;
        }
        private void ShowLine(string k,double dt,bool advance,int move)
        {
            string row=CurrentLine(k),text=LocalLine(row);
            double speed=Amount(k,"speed"),typed=Sample(k+".typed");
            if(advance&&typed<text.Length&&speed>0){typed=text.Length;advance=false;}
            typed=speed==0?text.Length:Math.Min(text.Length,typed+speed*dt);
            Observe(k+".typed",SceneValue.Number(typed));
            if(typed<text.Length){
                int n=(int)typed;if(n>0&&char.IsHighSurrogate(text[n-1]))n--;
                Observe(k+".text",SceneValue.String(text.Substring(0,n)));return;
            }
            var options=Lines(row).Where(o=>Word(o,"type")=="choice"&&AvailableLine(o)).ToArray();
            int cursor=options.Length==0?0:((int)Sample(k+".cursor")+move+options.Length)%options.Length;
            Observe(k+".cursor",SceneValue.Number(cursor));
            if(advance){
                string next=Word(row,"next");
                if(options.Length>0){string choice=options[cursor];Cue(choice,"chosen",CurrentRoom);next=Word(choice,"next");}
                Speak(k,next,false);return;
            }
            for(int i=0;i<options.Length;i++)text+="\n"+(cursor==i?"> ":"  ")+LocalLine(options[i]);
            Observe(k+".text",SceneValue.String(text));
        }
        private bool Hit(string k,string field){string a=Word(k,field);return a!=""&&Sample(a+".pressed")!=0;}
        private void StepDialogue(double dt)
        {
            conversationClosed=false;
            foreach(var k in conversations)if(Sample(k+".active")!=0){
                if(Amount(k,"screen")!=0&&Amount(k,"screen")!=CurrentRoom){Observe(k+".active",SceneValue.Boolean(false));Cue(k,"cancelled",CurrentRoom);continue;}
                int direction=Math.Sign(Signals.Read("input.direction").Value.Y);
                int move=Hit(k,"up")?-1:Hit(k,"down")?1:Word(k,"up")==""&&Word(k,"down")==""&&Sample(k+".direction")!=direction?direction:0;
                Observe(k+".direction",SceneValue.Number(direction));ShowLine(k,dt,Hit(k,"input"),move);
            }
            if(people.Count==0)return;
            ObservationPoses.Refresh();
            foreach(var actor in people){
                string key=Word(actor,"sprite"),dialogue=Word(actor,"dialogue");var p=Location(key);
                var old=Signals.Read(key+".location").Value;
                Observe(key+".moving",SceneValue.Boolean(old.X!=p.X||old.Y!=p.Y));
                Observe(key+".location",SceneValue.Vector(p.X,p.Y));
                Observe(key+".near",SceneValue.Boolean(Sample("player.present")!=0&&p.Visible&&p.Screen==CurrentRoom&&Distance22(p,Location("actor:player"))<=Amount(actor,"radius")));
                Observe(key+".talking",SceneValue.Boolean(dialogue!=""&&Sample(dialogue+".active")!=0));
            }
        }
    }
}
