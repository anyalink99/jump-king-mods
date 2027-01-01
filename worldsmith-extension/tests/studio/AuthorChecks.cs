using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        internal void CheckAuthoring(string home,string workspace)
        {
            string root=Path.Combine(home,"author");
            MapProject.Create(root,"Room editing",10,60);
            var locations=XElement.Parse("<LocationSettings><locations><Location><start>1</start><end>6</end><unlock>2</unlock><name>LOCATION_BLACK_SANCTUM</name></Location><Location><start>6</start><end>10</end><unlock>8</unlock><name>Second</name></Location></locations></LocationSettings>");
            Directory.CreateDirectory(Path.Combine(root,"gui"));
            locations.Save(Path.Combine(root,MapContent.Areas));
            File.WriteAllText(Path.Combine(root,MapProject.Scene),"<MappingSettings version='1'><Include src='scene.xml'/><Screen number='6'><Light id='first' position='20,30' radius='45' color='#ffeeaa'/></Screen></MappingSettings>");
            File.WriteAllText(Path.Combine(root,"scene.xml"),"<MappingFragment version='1'><Screen number='6'><Light id='second' position='60,30' radius='45' color='#ffeeaa'/><Light id='third' position='100,30' radius='45' color='#ffeeaa'/></Screen></MappingFragment>");
            var room=MapProject.Open(root,6);
            Add(room);
            var areas=AreaRows(6).ToArray();
            Expect(areas.Length==2 && areas[1].Key=="Second","address both overlapping ranges");
            EditArea(areas[1].Number,false);
            HideInspector();
            Expect(!room.Dirty,"opening areas didn't change the map");
            var page=new ContentPage(this);
            var xml=page.Xml(MapContent.Areas,null);
            xml.Descendants("Location").ElementAt(areas[1].Number).SetElementValue("name","Edited");
            page.Apply((sourceFile,value)=>{});
            var changed=MapProject.Parse(D.Texts[MapContent.Areas]);
            Expect(changed.Descendants("name").First().Value=="LOCATION_BLACK_SANCTUM" && changed.Descendants("name").Last().Value=="Edited" &&
                changed.Descendants("unlock").Last().Value=="8","area rename stays on its occurrence");
            room.Undo(false);Update();
            Expect(AreaRows(6).Last().Key=="Second","area undo");
            var words=XElement.Parse("<language><quote><english>Hi</english><russian>Привет</russian></quote></language>");
            var quote=XElement.Parse("<OldManSettings><intro_quote><lines><string>quote</string><string>quote</string></lines></intro_quote></OldManSettings>");
            var uses=Occurrences("a",quote,words,"english").Concat(Occurrences("b",XElement.Parse("<text><lines><string>quote</string></lines></text>"),words,"english")).ToList();
            var unique=LocalWord(words,"quote","english","Local","line_","");
            Expect(uses.Count==3 && uses[1].Number==1 && GameText.Resolve(unique,words,"russian")=="Привет" && GameText.Resolve("quote",words)=="Hi","translation identities and local copy");
            Expect(GameText.Resolve("LOCATION_BLACK_SANCTUM\n",null)=="Black Sanctum" && GameText.Resolve("A_LITERAL \n",null)=="A_LITERAL \n","recognized game key whitespace only");

            var translations=new ContentPage(this);
            var block=translations.Xml(GameText.FileName,words.ToString());
            var npc=MapContent.People+"lines/example.xml";
            var message=MapContent.Messages+"note.xml";
            var lines=translations.Xml(npc,quote.ToString());
            var line=translations.Xml(message,"<RattmanSettings><text><lines><string>quote</string></lines></text></RattmanSettings>");
            var references=Occurrences(npc,lines,block,"english").Concat(Occurrences(message,line,block,"english")).ToArray();
            RenameUses(translations,references,"quote","shared");
            block.Element("quote").Name="shared";
            translations.Apply((file,value)=>{});
            Expect(new[]{npc,message}.SelectMany(k=>MapProject.Parse(D.Texts[k]).Descendants("string")).Count(l=>l.Value=="shared")==3,"exact source updates");
            room.Undo(false); Update();
            Expect(MapProject.Parse(D.Texts[npc]).Descendants("string").All(n=>n.Value=="quote") && GameText.Dictionary(room).Element("quote")!=null,"dictionary and both files undo together");
            Mode("Scene");
            var graph=Doc.Project.Index(D);
            var lamps=graph.Records.Where(r=>r.Item.Element.Name=="Light").Select(r=>r.Item).ToArray();
            Expect(lamps.Length==3,"include closure");
            var independent=new RepeatPlan(D,graph,lamps,6,new[]{7},2,3,false);
            var separate=D.Snapshot();
            independent.Apply(separate);
            Expect(MapProject.Parse(separate.Texts[MapProject.Scene]).Descendants("Light").Any(l=>(string)l.Attribute("position")=="22,33" && l.Attribute("preset")==null),"independent placement and offset");
            var plan=new RepeatPlan(D,graph,lamps,6,RepeatPlan.Rooms("1-10,6",10),0,0,true);
            var prior=D.Texts[MapProject.Scene];
            string priorFragment=D.Texts["scene.xml"];
            Change(plan.Apply);
            graph=Doc.Project.Index(D);
            Expect(plan.Count==30 && graph.Records.Count(r=>r.Definition)==1 && graph.Records.Count(r=>!r.Definition)==30,"one preset for 30 placements");
            room.Undo(false);
            Expect(prior==D.Texts[MapProject.Scene] && priorFragment==D.Texts["scene.xml"],"atomic multi-file undo");
            room.Undo(true);Update();
            graph=Doc.Project.Index(D);
            var lamp=graph.Records.First(r=>!r.Definition);
            var local=RepeatPlan.Detach(lamp.Item.Element,graph);
            Expect(local.Attribute("preset")==null && (string)local.Attribute("color")=="#ffeeaa","detach settings");
            Change(d=>lamp.Item.Replace(d,local));
            graph=Doc.Project.Index(D);
            var catalog=SceneSchema.All(graph).ToArray();
            var rain=catalog.Single(s=>s.Id=="precipitation");
            var mirror=catalog.Single(s=>s.Id=="surface-reflection");
            var effect=rain.New("rain",6);
            rain.Position(effect,12,15,212,90);rain.Validate(effect);
            Expect(SceneObject.Field(effect,"area")=="200,75" && SceneObject.Field(effect,"rate")==null,"drag extent and preserve defaults");
            var reflection=mirror.New("mirror",6);
            mirror.Position(reflection,70,95,70,95);
            SceneSchema.Write(reflection,"outline","0,0;20,0;20,35;0,35");
            mirror.Validate(reflection);
            Change(d=>{
                var scene=MapProject.Parse(d.Texts[MapProject.Scene]);
                SceneSchema.Append(scene.Root,effect,6);SceneSchema.Append(scene.Root,reflection,6);
                d.Texts[MapProject.Scene]=scene.ToString(SaveOptions.DisableFormatting);
            });
            graph=Doc.Project.Index(D);
            RevealRecord(graph.Records.Single(r=>r.Id=="rain"),false);
            Expect(View.Selected.Count==1 && side.Children.OfType<ListBox>().Any(),"properties keep the object list");
            var handles=new SceneHandles(graph,graph.Records.First(r=>r.Id=="mirror").Item);
            var modified=D.Snapshot();
            handles.Edit(modified,1,new Vector(4,2));
            Expect(new SceneIndex(modified,6).Records.Single(r=>r.Id=="mirror").Item.Element.ToString().Contains("24,2;"),"move authored polygon corner");
            room.Project.Save(room);
            var reopened=MapProject.Open(root,6);
            Expect(reopened.Project.Index(reopened.Data).Records.Count(r=>r.Item.Element.Name=="Light")==31,"round trip placements and definition");
            var another=reopened.Project.Index(reopened.Data);
            var later=new RepeatPlan(reopened.Data,another,another.Records.Where(r=>!r.Definition && r.Item.Element.Name=="Light" && r.Rooms=="6").Select(r=>r.Item).ToList(),6,new[]{9},0,0,false);
            reopened.Edit(later.Apply);reopened.Undo(false);
            Expect(!reopened.Dirty,"repeat after save and reopen");
            var extra=Path.Combine(home,"invalid");
            MapProject.Create(extra,"Draft",2,60);
            File.WriteAllText(Path.Combine(extra,MapProject.Scene),"<MappingSettings version='1'><Include src='missing.xml'/></MappingSettings>");
            File.WriteAllText(Path.Combine(extra,GameText.FileName),"<language><bad>");
            var broken=MapProject.Open(extra,1);
            Expect(!broken.Dirty && broken.Project.Index(broken.Data).Notes.Any(n=>n.Contains("missing")) && GameText.Dictionary(broken)==null,"bad language or missing include still opens");
            var compiler=Path.Combine(workspace,"build","mega-mapping-expansion","_INTERNAL","SceneCacheCompiler.exe");
            if (File.Exists(compiler))
            {
                var info=new System.Diagnostics.ProcessStartInfo(compiler,"--validate \""+root+"\""){UseShellExecute=false,CreateNoWindow=true};
                using(var process=System.Diagnostics.Process.Start(info))
                {
                    if(!process.WaitForExit(30000) || process.ExitCode!=0)throw new IOException("MME failed to compile the authored scene.");
                }
            }

            var path=Path.Combine(workspace,"projects","mega-mapping-showcase","scene","props","mega-mapping-expansion","modules","watchful-hollow.xml");
            var draft=D.Snapshot();
            if(File.Exists(path))
            {
                draft.Texts["scene.xml"]=File.ReadAllText(path);
                var hollow=new SceneIndex(draft,2);
                Expect(hollow.Records.Count(r=>r.Type=="follow-offset" && r.Here(2))==4 && hollow.Uses("watcher-far-pupils.follow").Any(),"nonvisual instance and exported transform consumers");
            }
            draft.Texts["scene.xml"]="<MappingFragment version='1'><Include src='scene.xml'/><Include src='missing.xml'/><Screen number='6'>"+
                string.Concat(Enumerable.Range(1,270).Select(i=>"<Light id='extra"+i+"' position='10,10'/>"))+"</Screen></MappingFragment>";
            var large=new SceneIndex(draft,6);
            Expect(large.Notes.Any(n=>n.Contains("Cyclic")) && large.Notes.Any(n=>n.Contains("missing")) && large.Records.Any(r=>r.Id=="extra270"),"cycle, broken and large fragments");
            var many=new XDocument(new XElement("Settings",Enumerable.Range(1,270).Select(n=>new XElement("Entry","value-"+n))));
            Expect(ContentFields(many,"Entry value-270").Single().Value=="value-270","XML search includes the last page");
            var fixture=Path.Combine(workspace,"build","campaign-spire","EDITABLE_SOURCE");
            var archaeologist=MapContent.People+"lines/archaeologist_quotes.xml";
            if(File.Exists(Path.Combine(fixture,archaeologist)))
            {
                var raw=File.ReadAllBytes(Path.Combine(fixture,archaeologist));
                var archive=MapProject.Open(fixture,70);
                Add(archive);
                Mode("Scene");
                var actor=View.CurrentScene.Items.First(i=>i.Source==archaeologist);
                View.Select(actor,false);
                CharacterTools("Dialogue",archaeologist,0);
                HideInspector();
                var refs=ReadTextUses(new ContentPage(this));
                var first=refs.First(u=>u.File==archaeologist);
                Expect(first.Key.TrimEnd()=="ARCHAEOLOGISTS_QUOTES_INTRO_LINE_0" && GameText.Resolve(first.Key,null)!=first.Key,"archaeologist intro");
                Expect(!archive.Dirty && File.ReadAllBytes(Path.Combine(fixture,archaeologist)).SequenceEqual(raw),"read-only NPC navigation");
                Expect(AreaRows(6).Count()==2,"Campaign Spire overlap");
                TextDirectory();
                FollowText(new ContentPage(this),first);
                inspectorTrail.Pop()();
                HideInspector();
                Console.WriteLine("[OK] Campaign Spire · 2 ranges, room 70 NPC dialogue, "+refs.Count+" text entries and no writes");
            }
            Console.WriteLine("[OK] Area occurrence, text sources, active includes, recipe controls and 30 linked placements");
        }
    }
}