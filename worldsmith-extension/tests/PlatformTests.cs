using System;
using System.Drawing;
using System.IO;
using System.Linq;
using MegaMappingExpansion;

namespace WorldsmithExtension
{
    internal static class PlatformTests
    {
        internal static void Run(string directory,Action<bool,string> check,Action<Action,string> fails)
        {
            string root=Path.Combine(directory,"platform-authoring");Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root,"mapping_settings.xml"),"<MappingSettings version='1'><MapLayout version='2' source='atlas' screens='1' columns='1' rows='1' cellWidth='480' cellHeight='360'/></MappingSettings>");
            using(var image=new Bitmap(480,360))using(var graphics=Graphics.FromImage(image))
            {graphics.Clear(Color.Transparent);graphics.FillRectangle(new SolidBrush(Color.FromArgb(96,160,208)),120,280,48,8);image.Save(Path.Combine(root,"level+.png"));}
            string scenes=Path.Combine(directory,"scene-placement");Directory.CreateDirectory(scenes);
            string entry=Path.Combine(scenes,"mapping_settings.xml");
            string handwritten="<MappingSettings version='1'><!-- keep --><Include src='extra.xml'/></MappingSettings>";
            File.WriteAllText(entry,handwritten);
            var editor=new ScenePlacements(scenes);
            editor.Place(1,"Light",90,90,120,90,"");
            editor.Place(1,"Sound",80,80,100,100,"audio/example.wav");
            editor.Change(1,new[]{1,2},e=>ScenePlacements.Translate(e,8,-8));
            check(editor.Text.Contains("98,82")&&editor.Text.Contains("<!-- keep --><Include src='extra.xml'/>"),"multi move keeps untouched XML");
            editor.CopyTo(1,new[]{1,2},2);
            check(ScenePlacements.Items(editor.Text,2).Count(n=>n.Name!="Include")==2,"copy selected objects");
            editor.Change(1,new[]{1,2},e=>{},true);
            check(ScenePlacements.Items(editor.Text,1).Length==1,"delete selected objects");
            fails(()=>editor.Change(1,new[]{0},e=>{},true),"read-only includes");
            while(editor.Undo.Count!=0)editor.Revert();
            check(editor.Text==handwritten,"restore original room source");
            var curve=SceneLogic.Build("Animate","pulse",1,"","loop","","lamp","intensity",new[]{"0 1","2 3 smooth"});
            check(SceneLogic.Preview(curve,1)==2,"motion preview");
            editor.InsertLogic(curve);check(editor.Text.Contains("lamp/intensity")&&editor.Text.Contains("<!-- keep -->"),"insert motion without rewriting project");
            editor.Revert();check(editor.Text==handwritten,"undo logic edit");
            fails(()=>SceneLogic.Build("Animate","bad",1,"","loop","","lamp","intensity",new[]{"1 0","1 2"}),"duplicate key time");
            var fsm=SceneLogic.Build("StateMachine","door",1,"","","off","","",new[]{"off button.enter on","on button.enter off"});
            check(fsm.Elements("State").Count()==2,"state editor");
            Directory.CreateDirectory(Path.Combine(scenes,"props/textures/old_man"));
            Directory.CreateDirectory(Path.Combine(scenes,"screens/scrolling"));
            Directory.CreateDirectory(Path.Combine(scenes,"props/hidden_walls"));
            Directory.CreateDirectory(Path.Combine(scenes,"props/worlditems"));
            File.WriteAllText(Path.Combine(scenes,"props/prop1.xml"),"<PropCollection><Props><PropData><type>gate</type><Position><X>11</X><Y>12</Y></Position></PropData></Props></PropCollection>");
            File.WriteAllText(Path.Combine(scenes,"props/textures/prop_settings.xml"),"<PropSettings><settings><PropSetting><name>gate</name><fps>4</fps><sheet_cells><X>2</X><Y>3</Y></sheet_cells></PropSetting></settings></PropSettings>");
            string strip="<Layer><texture>mist</texture><position>100</position><animation><sheet_cells><X>2</X></sheet_cells><frames><float>0.1</float><float>0.3</float></frames></animation></Layer>";
            string scroll=Path.Combine(scenes,"screens/scrolling/scroll1.xml");
            File.WriteAllText(scroll,"<ScrollingBGdata><layers>"+strip+strip+"</layers></ScrollingBGdata>");
            File.WriteAllText(Path.Combine(scenes,"props/hidden_walls/hidden_wall1.xml"),"<RaymanCollection><walls><RaymanData><texture_name>secret</texture_name></RaymanData></walls></RaymanCollection>");
            File.WriteAllText(Path.Combine(scenes,"props/textures/old_man/guide.xml"),"<OldManSettings><name>guide</name><home_screen>1</home_screen></OldManSettings>");
            File.WriteAllText(Path.Combine(scenes,"props/worlditems/worlditems.xml"),"<WorldItemsSave><items><WorldItemState><item>Cap</item><screen>1</screen><_x>6</_x><_y>4</_y></WorldItemState></items></WorldItemsSave>");
            var objects=NativeObjects.Scan(scenes,1);var gate=objects.Single(o=>o.Kind=="Prop");var mist=objects.Last(o=>o.Kind=="ScrollingImage");
            check(objects.Count==6&&NativeObjects.Scan(scenes,2).Count==0&&gate.Frames==6&&gate.Seconds[0]==.25&&gate.Position=="11,12"&&mist.Seconds[1]==.3,"native object screen scope, FPS and frame durations");
            var block=mist.Controller("sky","screenEnter","once","foreground","#ffee99",".75","1","0,0","normal",true);
            editor.InsertNative(block);
            check(editor.Text.Contains("index=\"2\"")&&editor.Text.Contains("resetScroll=\"true\"")&&File.ReadAllText(entry)==handwritten,"native object insertion targets an exact copy without saving");
            fails(()=>editor.InsertNative(block),"duplicate native controller");
            editor.Revert();check(editor.Text==handwritten,"native object undo preserves handwritten source");
            File.WriteAllText(scroll,"<!DOCTYPE x [<!ENTITY hi 'unsafe'>]><x/>");
            fails(()=>NativeObjects.Scan(scenes,1),"native object DTD");
            editor.Place(1,"Mirror",200,110,120,70,"");
            check(editor.Text.Contains("120,70,80,40")&&editor.Text.Contains("<!-- keep --><Include src='extra.xml'/>"),"scene placement keeps untouched XML");
            editor.Revert();check(editor.Text==handwritten,"scene undo is exact");
            foreach(string kind in new[]{"Light","Sound","Camera","Darkness","Sensor","Water","Puddle","Mirror"})editor.Place(1,kind,30,40,90,120,"audio/chime.wav");
            editor.Save();check(File.ReadAllText(entry+".worldsmith-backup")==handwritten&&ScenePlacements.Parse(File.ReadAllText(entry)).Elements("Screen").Count()==8,"scene round trip preserves a backup");
            editor.Place(2,"Light",2,3,4,5,"");File.WriteAllText(entry,handwritten);
            fails(()=>editor.Save(),"scene saves reject concurrent edits");
            File.WriteAllText(entry,"<?xml version='1.0' encoding='utf-16'?>"+handwritten,System.Text.Encoding.Unicode);
            editor=new ScenePlacements(scenes);editor.Place(1,"Light",90,90,120,90,"");editor.Save();
            check(System.Xml.Linq.XDocument.Load(entry).Root.Element("Screen")!=null,"scene save preserves declared UTF-16 encoding");
            var plan=PlatformAuthoring.Validate(root,PlatformAuthoring.Example,1);
            check(plan.Platforms.Count==2&&plan.Platforms.Single(p=>p.Id.StartsWith("paint-")).Parts.Count==1,"pixel marker rows merge into a single editable platform rectangle");
            PlatformAuthoring.Save(root,PlatformAuthoring.Example,1);string path=Path.Combine(root,MovingPlatformPlan.PathName),before=File.ReadAllText(path);
            fails(()=>PlatformAuthoring.Save(root,before.Replace("speed=\"40\"","speed=\"NaN\""),1),"invalid platform edits are rejected before saving");
            check(File.ReadAllText(path)==before,"a failed platform save preserves source bytes");
            PlatformAuthoring.Save(root,before.Replace("speed=\"40\"","speed=\"50\""),1);check(File.ReadAllText(path+".worldsmith-backup")==before,"platform settings keep an atomic rollback copy");
            fails(()=>PlatformAuthoring.Validate(root,before.Replace("distance=\"-96\"","distance=\"-1000\""),1),"editor validation catches routes leaving the map");
            fails(()=>MovingPlatformPlan.Parse("<!DOCTYPE x [<!ENTITY v 'x'>]><MovingPlatforms version='1'>&v;</MovingPlatforms>",1),"the platform parser prohibits document types and entity expansion");
            var motion=new PlatformMotionPlayer(plan.Motions["lift"]);motion.Advance(.75,false);check(Math.Abs(motion.Position.Y+10)<1e-8,"editor preview includes the authored initial wait and speed");
            string metadata=Path.Combine(root,"mapping_settings.xml");File.WriteAllText(metadata,File.ReadAllText(metadata).Replace("source='atlas'","source='atlas' image='level'"));
            File.Copy(Path.Combine(root,"level+.png"),Path.Combine(root,"level.png"),true);
            string painted="<MovingPlatforms version='1'><Motion id='up' axis='vertical' distance='-8'/><Profile id='lift' motion='up'/><Paint id='platform' color='#60A0D0'><Platform id='${paint.id}' profile='lift' screen='${paint.screen}' rect='${paint.rect}'/></Paint></MovingPlatforms>";
            var fromColor=PlatformAuthoring.Validate(root,painted,1);check(fromColor.Platforms.Count==1&&fromColor.Platforms[0].Parts[0].X==120&&fromColor.Platforms[0].Parts[0].Width==48,"Platform templates read the selected level.png and preserve painted rectangles");
            var layout=Layout.Read(root,1);layout.SaveMetadata(root);check(Layout.Read(root,1).Image=="level","Saving layout preserves the selected authored collision image");
        }
    }
}
