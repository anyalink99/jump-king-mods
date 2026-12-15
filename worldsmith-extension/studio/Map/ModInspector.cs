using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal static class AuthorMods
    {
        internal static readonly Dictionary<string,string> Items = new Dictionary<string,string> {
            {"SwitchBlocks","3188962826"},{"MoreTextOptions","3275249832"},
            {"HitboxResizer","3180199536"},{"ForcedSlopeBlocks","3353090188"},{"CheckpointBlock","3444736257"},
            {"MovementControlBlocks","3315144485"},{"AntiBlocks","3276018062"},{"TrapSand","3271465840"},
            {"MuteJumpSfxBlock","3545167426"},{"MoreEntityOptions","3324218062"},{"MoreEndingOptions","3325498611"},
            {"LessGameSFX","3461262674"},{"Sprinting","3779149753"}
        };
        internal static void SetTag(XElement xml,string key,string text)
        {
            var existing=xml.Elements("Tags").Elements("string").Where(t=>t.Value==key || t.Value.StartsWith(key+"=",StringComparison.Ordinal)).ToArray();
            if(text==""){foreach(var item in existing)item.Remove();return;}
            string value=text=="true"?key:key+"="+text;
            if(existing.Length==0)MapContent.Find(xml,"Tags",true).Add(new XElement("string",value));
            else
            {
                existing[0].Value=value;
                foreach(var extra in existing.Skip(1))extra.Remove();
            }
        }
        internal static string Tag(XElement xml,string key)
        {
            var tag=xml.Elements("Tags").Elements("string").FirstOrDefault(t=>t.Value==key||t.Value.StartsWith(key+"=",StringComparison.Ordinal));
            return tag==null?"":tag.Value==key?"true":tag.Value.Substring(key.Length+1);
        }
        internal static void CheckTags(XElement xml,int count)
        {
            foreach(var key in new[]{"KingCustomHitboxWidth","KingCustomHitboxHeight"})
            {
                string text=Tag(xml,key);
                if(text!="") Ui.Int(text,1,key.EndsWith("Width")?480:360);
            }
            foreach(string who in new[]{"Main","New","Ghost"})
            {
                string text=Tag(xml,who+"BabeHitbox");
                if(text!=""&&!Regex.IsMatch(text,@"^\(\d+,\s*\d+,\s*[1-9]\d*,\s*[1-9]\d*\)$"))throw new IOException("Expected (x, y, width, height) for "+who+".");
            }
        }
    }

    internal sealed partial class Shell
    {
        void MapMods()
        {
            RequireMap();
            var page=new ContentPage(this);
            var xml=page.Xml(MapContent.Level,null);
            var registry=page.Xml(BuildMods.FileName,"<MapMods version='1'/>");
            BuildMods.Validate(registry);
            var tools=new Dictionary<string,Action>{{"Switch Blocks",SwitchEditor},{"Visuals",SwitchVisuals},{"Text",TextLanguages},
                {"Blocks",BlockLibrary},{"Endings",EndingSequences}};
            foreach(var item in tools)page.Top.Children.Add(B(item.Key,()=>{
                if(page.Pending)throw new IOException("Apply the changes before switching tools.");
                item.Value();
            }));
            Action<string,string> toggle=(key,caption)=>{
                var box=new CheckBox { Content=caption, ToolTip=key, Foreground=Ui.Brush(Ui.Text),
                    Margin=new Thickness(5,5,4,5),IsChecked=AuthorMods.Tag(xml,key)!="" };
                box.Click+=(s,e)=>AuthorMods.SetTag(xml,key,box.IsChecked==true?"true":"");
                page.Fields.Children.Add(box);
            };
            Action<string,string> input=(key,caption)=>{
                var field=page.Field(caption,AuthorMods.Tag(xml,key),v=>AuthorMods.SetTag(xml,key,v.Trim()));
                field.ToolTip=key+" · Clear to use the default";
            };
            Action<string,string> ranges=(key,caption)=>{
                string original=AuthorMods.Tag(xml,key);
                var field=page.Field(caption,original=="true"?"All":original.Trim('(',')'),v=> {
                    string value=v.Trim();
                    AuthorMods.SetTag(xml,key,value==""?"":value.Equals("All",StringComparison.OrdinalIgnoreCase)?"true":"("+value+")");
                });
                field.ToolTip="All, a room list like 1, 4-6 or empty";
            };
            page.Group("PLAYER");
            input("KingCustomHitboxWidth","Width · 18 px");
            input("KingCustomHitboxHeight","Height · 26 px");
            toggle("AllowSprinting","Allow sprinting");
            toggle("FixMySlopes","Fix forced slopes");
            toggle("CheckpointsIgnoreStart","Checkpoints ignore start");
            toggle("ShowAntiSnakeRingIcon","Show anti-ring icon");
            page.Group("ENTITIES AND WEATHER");
            toggle("MoveBirdBeforeProps","Change bird draw order");
            ranges("MoveWallsBeforePlayer","Wall order");
            toggle("FlipWindParticles","Flip wind particles");
            var sync=page.Field("Sync ravens",AuthorMods.Tag(xml,"SyncRavens"),v=>AuthorMods.SetTag(xml,"SyncRavens",v.Trim()));
            sync.ToolTip="(name1,name2) or (name1,name2)UntilPosition(3)";
            var ravens=new StackPanel();
            page.Fields.Children.Add(ravens);
            Action redraw=null;
            redraw=()=>{
                ravens.Children.Clear();
                foreach(var tag in xml.Elements("Tags").Elements("string").Where(t=>Regex.IsMatch(t.Value,@"^Hide.+(At|Until)Position=")))
                    ravens.Children.Add(B("×  "+tag.Value,()=>{tag.Remove();redraw();},"Remove this rule"));
            };
            redraw();
            page.Fields.Children.Add(B("+ Raven rule",()=>{
                var values=Ui.Ask(this,"Hide raven","Raven","Raven","When","Until|At","Positions","1,2");
                if(values==null)return;
                if(!Regex.IsMatch(values[2],@"^\d+(\s*,\s*\d+)*$")||String.IsNullOrWhiteSpace(values[0]))throw new IOException("Enter a raven name and positions.");
                AuthorMods.SetTag(xml,"Hide"+values[0]+values[1]+"Position","("+values[2]+")");redraw();
            }));
            page.Group("AUDIO");
            ranges("MuteHiddenWallSFX","Mute walls");
            toggle("MuteWaterSplash","Mute splash");
            toggle("MuteTrapSandUp","Mute upward sand");
            toggle("MuteTrapSandDown","Mute downward sand");
            page.Group("TEXT AND ENDINGS");
            toggle("DisableStandStillRequirement","Allow text while moving");
            foreach(string name in new[]{"Main","New","Ghost"})
            {
                input(name+"BabeEndingName",name+" name");
                input(name+"BabeHitbox",name+" bounds");
                toggle("Mute"+name+"Babe","Mute "+name);
                toggle("Short"+name+"Babe","Short "+name+" ending");
            }
            page.Group("REQUIRED MODS");
            var installed=MapRequirements.Versions(AuthorMods.Items.Keys,registry);
            foreach(var pair in AuthorMods.Items)
            {
                Version version;
                var entry=registry.Elements("Mod").FirstOrDefault(m=>(string)m.Attribute("assembly")==pair.Key);
                var box=new CheckBox {Content=pair.Key+"    "+(installed.TryGetValue(pair.Key,out version)?version.ToString():"Missing"),
                    Margin=new Thickness(4),Foreground=Ui.Brush(Ui.Text),ToolTip="Workshop "+pair.Value+" · Require for Play and build",
                    IsChecked=entry!=null,IsEnabled=entry==null||!entry.HasElements&&entry.Attributes().All(a=>a.Name=="assembly"||a.Name=="workshop")};
                box.Click+=(s,e)=>{
                    if(box.IsChecked==true)registry.Add(new XElement("Mod",new XAttribute("assembly",pair.Key),new XAttribute("workshop",pair.Value)));
                    else registry.Elements("Mod").Where(m=>(string)m.Attribute("assembly")==pair.Key).Remove();
                };
                page.Fields.Children.Add(box);
            }
            page.Bottom.Children.Add(B("Files",()=>BrowseAssets("switchBlocksMod/")));
            page.Show("Map mods",BuildMods.FileName,root=>{
                if(root==xml)
                {
                    AuthorMods.CheckTags(root,Doc.Project.Count);
                    foreach(var tag in new[]{"MuteHiddenWallSFX","MoveWallsBeforePlayer"})
                    {
                        var rooms=AuthorMods.Tag(xml,tag);
                        if(rooms!=""&&rooms!="true")MapContent.Screens(rooms.Trim('(',')'),Doc.Project.Count);
                    }
                }
                else BuildMods.Validate(root);
            });
        }

        void EndingSequences()
        {
            RequireMap();
            string[] targets="main_babe main_cherub main_ending main_king nbp_babe nbp_cherubs nbp_crow nbp_ending nbp_hanging_babe nbp_king owl_babe owl_bird owl_ending owl_gargoyle owl_king".Split(' ');
            string target=Pick("Ending sequence",targets);
            if(target==null)return;
            var page=new ContentPage(this);
            string file="ending/custom_"+target+".xml";
            var root=page.Xml(file,"<Sequencer/>");
            var list=new ListBox { Height=285, Background=Ui.Brush(Ui.Dark), Foreground=Ui.Brush(Ui.Text) };
            var editor=new StackPanel();
            page.Fields.Children.Add(list);
            page.Fields.Children.Add(editor);
            string[] containers="SequenceOnce Sequencer Selector Simultaneous".Split(' ');
            Func<XElement> current=()=>list.SelectedItem==null ? root : (XElement)((ListBoxItem)list.SelectedItem).Tag;
            Action<XElement> refresh=pick=>{
                list.Items.Clear();
                foreach(var node in root.DescendantsAndSelf())
                {
                    var item=new ListBoxItem {Tag=node,Content=new string(' ',node.Ancestors().Count()*3)+node.Name.LocalName};
                    list.Items.Add(item);
                    if(node==pick)list.SelectedItem=item;
                }
            };
            list.SelectionChanged+=(s,e)=>{
                editor.Children.Clear();
                var node=current();
                if(node.HasElements || containers.Contains(node.Name.LocalName) || node.Name=="PlayMusic")return;
                editor.Children.Add(Ui.Label(node.Name.LocalName,Ui.Muted));
                var field=Ui.Entry(node.Value);
                field.TextChanged+=(sender,args)=>node.Value=field.Text;
                editor.Children.Add(field);
            };
            page.Top.Children.Add(B("+ Node",()=>{
                var parent=current();
                if(!containers.Contains(parent.Name.LocalName))parent=parent.Parent;
                if(parent==null || !containers.Contains(parent.Name.LocalName))throw new IOException("Select a sequence or selector first.");
                string name=Pick("Add node",containers.Concat(new[]{"PauseNode","BroadcastNode","ReceiverWaitNode","PlayMusic","SetSpriteNode"}));
                if(name==null)return;
                var next=new XElement(name,name=="PauseNode"?"1":name=="PlayMusic"||containers.Contains(name)?"":"event");
                parent.Add(next);refresh(next);
            }));
            foreach(int offset in new[]{-1,1})page.Top.Children.Add(B(offset<0?"↑":"↓",()=>{
                var node=current();if(node==root)return;
                var other=offset<0?node.ElementsBeforeSelf().LastOrDefault():node.ElementsAfterSelf().FirstOrDefault();
                if(other==null)return;
                node.Remove();if(offset<0)other.AddBeforeSelf(node);else other.AddAfterSelf(node);
                refresh(node);
            }));
            page.Top.Children.Add(B("Remove",()=>{
                var node=current();
                if(node!=root){var parent=node.Parent;node.Remove();refresh(parent);}
            }));
            refresh(root);
            page.Show("Ending · "+target,file,xml=>{
                foreach(var node in xml.DescendantsAndSelf())
                {
                    double duration;
                    if(node.Name=="PauseNode" && (!JumpTool.Number(node.Value,out duration)||duration<0 || node.Value.Contains(",")))
                        throw new IOException("Use a duration in seconds with a decimal point.");
                    if(containers.Contains(node.Name.LocalName)&&!node.HasElements)
                        throw new IOException("Add at least one node to each sequence.");
                }
            });
        }
    }
}
