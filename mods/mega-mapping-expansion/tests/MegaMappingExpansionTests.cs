using System;
using System.IO;
using System.Linq;
using MegaMappingExpansion.Construction;
using MegaMappingExpansion.Api;
namespace MegaMappingExpansion
{
    internal static partial class Tests
    {
        private static int checks;
        private static void Require(bool value,string message){checks++;if(!value)throw new Exception("FAILED: "+message);}
        private static void WriteLayout(string path,string layout){File.WriteAllText(path,"<MappingSettings version='1'>"+layout+"</MappingSettings>");}
        private static int Main(string[] args)
        {
            try
            {
                string scratch=Path.GetFullPath(args[0]);Directory.CreateDirectory(scratch);
                if(args.Length>2&&args[2]=="physics-native-original"){Console.WriteLine(PhysicsNativeTrace());return 0;}
                if(args.Length>=3&&args[2]=="quick"){
                    string[] focus=args.Length>3?args[3].ToLowerInvariant().Split(','):new string[0];
                    if(focus.Contains("lighting"))AtmosphereChecks(scratch);
                    else Authoring22Checks();
                    FlexibleConfigChecks(scratch);
                    if(focus.Contains("audio"))NativeEventAudioChecks();
                    if(focus.Contains("physics")){
                        NativePhysicsFrame.Install();PhysicsCoordinates.Install();
                        PhysicsFrameChecks(true);SymmetricPhysicsChecks(scratch,true);
                    }
                    if(focus.Length>0)Console.WriteLine("[OK] MME focus: "+args[3]);
                    var sample=new RecipeCompiler(PrimitiveRegistry.Create()).Read(args[1]);
                    using(var scene=new SceneProgram(sample))scene.Tick(.016,.016);
                    Console.WriteLine("[OK] MME Quick: "+checks+" checks, scene load and tick");
                    return 0;
                }
                if(args.Length==2)AtmosphereChecks(scratch);
                NativePhysicsFrame.Install();PhysicsCoordinates.Install();
                if(args.Length>2&&args[2]=="physics-native-patched"){Console.WriteLine(PhysicsNativeTrace());return 0;}
                if(args.Length>2&&args[2]=="physics"){PhysicsFrameChecks();SymmetricPhysicsChecks(scratch);return 0;}
                if(args.Length>4&&args[2]=="pixel-compatibility"){PixelCompatibilityChecks(scratch,args[3],args[4]=="first");return 0;}
                if(args.Length>3&&args[2]=="pixel-native"){PixelCompiledAtlasChecks(scratch,args[3],args.Length>4?args[4]:null);return 0;}
                if(args.Length>3&&args[2]=="ending-late"){EndingLatePatchChecks(scratch,args[3]);return 0;}
                if(args.Length>3&&args[2]=="ending-compatibility"){EndingCompatibilityChecks(scratch,args[3]);return 0;}
                if(args.Length>3&&args[2]=="warp-shapes"){NativeWarpShapeChecks(args[3]);return 0;}
                if(args.Length>3&&args[2]=="material-provider"){MaterialProviderChecks(args[3]);return 0;}
                if(args.Length>3&&args[2]=="material-checkpoint"){PixelCollision.Install();MovingCheckpointChecks(args[3]);return 0;}
                if(args.Length>2&&args[2]=="materials"){PixelCollision.Install();MaterialChecks(scratch);return 0;}
                ConstructionChecks();LargeSceneChecks(scratch);SceneLifecycleChecks();ChargeChecks();NativeAdapterChecks();NativeDialogueChecks();NativeVictoryChecks();NativeEventAudioChecks();NativeResultChecks();EndingPresentationChecks();EndingCallbackDiscoveryChecks();AuthoringContracts(scratch);
                NativeSceneAdapter.AssertContracts();NativeMapLayout.AssertContracts();Endings.NativeEndings.AssertContracts();
                using(var hooks=new SceneHooks())
                {
                    var method=typeof(JumpKing.Level.LevelScreen).GetMethod("DrawForeground");Require(HarmonyLib.Harmony.GetPatchInfo(method).Owners.Contains("mega-mapping-expansion.construction"),"Construction rendering hooks match the installed native game");
                }
                var patch=HarmonyLib.Harmony.GetPatchInfo(typeof(JumpKing.Level.LevelScreen).GetMethod("DrawForeground"));Require(patch==null||!patch.Owners.Contains("mega-mapping-expansion.construction"),"World teardown releases the construction hooks");
                PixelCollisionChecks(scratch);CollisionShapeChecks(scratch);TransitionChecks(scratch);PhysicsFrameChecks();SymmetricPhysicsChecks(scratch);MovingPlatformChecks(scratch);GimmickChecks(scratch);MaterialChecks(scratch);
                if(args.Length>1&&File.Exists(Path.Combine(args[1],MappingFiles.Settings)))
                {var document=new RecipeCompiler(PrimitiveRegistry.Create()).Read(args[1]);using(var scene=new SceneProgram(document))Require(scene.Components.Count>0,"The PNG-first SDK example validates through the runtime constructor");}
                Console.WriteLine("[OK] Mega Mapping Expansion: "+checks+" construction, state, native geometry and topology checks");return 0;
            }
            catch(Exception error){Console.Error.WriteLine(error);return 1;}
        }
        private static void AuthoringContracts(string scratch)
        {
            FlexibleConfigChecks(scratch);
            SceneCacheChecks(scratch);
            string root=Path.Combine(scratch,"authoring");Directory.CreateDirectory(root);string entry=Path.Combine(root,MappingFiles.Settings);bool refused;
            File.WriteAllText(entry,"<MappingSettings version='1'><MapLayout version='2' source='native' screens='2'/></MappingSettings>");var layout=MapLayout.Read(root);layout.ValidateAtlas(780,585);Require(!layout.Pixel&&layout.AtlasSide==13,"Native collision capacity is inferred from its actual atlas");
            WriteLayout(entry,"<MapLayout version='2' source='native' screens='5'><PhysicsFrame screen='5' referenceScreen='1'/></MapLayout>");
            Require(MapLayout.Read(root).PhysicsFrames[4]==0,"Physics frame screen addresses are one-based in XML");
            foreach(string frames in new[]{"<PhysicsFrame screen='6' referenceScreen='1'/>","<PhysicsFrame screen='5' referenceScreen='0'/>","<PhysicsFrame screen='5' referenceScreen='1'/><PhysicsFrame screen='5' referenceScreen='2'/>"})
            {
                WriteLayout(entry,"<MapLayout version='2' source='native' screens='5'>"+frames+"</MapLayout>");
                refused=false;try{MapLayout.Read(root);}catch(InvalidDataException){refused=true;}Require(refused,"Invalid or duplicate physics-frame declarations are rejected");
            }
            WriteLayout(entry,"<MapLayout version='1' screens='2' atlasSide='13'/>");refused=false;try{MapLayout.Read(root);}catch(InvalidDataException){refused=true;}Require(refused,"The removed layout format has no fallback reader");
            var compiler=new RecipeCompiler(PrimitiveRegistry.Create());foreach(string section in new[]{"Options","Flags","Props","Planets","Bushes","Rains"})
            {refused=false;try{compiler.Compile(System.Xml.Linq.XDocument.Parse("<MappingSettings version='1'><"+section+"/></MappingSettings>"));}catch(InvalidDataException){refused=true;}Require(refused,"Removed semantic sections aren't accepted: "+section);}
            string source="<MappingSettings version='1'><Include src='part.xml'/></MappingSettings>";File.WriteAllText(entry,source);File.WriteAllText(Path.Combine(root,"part.xml"),"<MappingFragment version='1'><Components><Component id='nested' kind='transform'/></Components></MappingFragment>");
            Require(compiler.Read(root).Components[0].Id=="nested","Safe include fragments compile into one component scene");File.WriteAllText(Path.Combine(root,"part.xml"),"<MappingFragment version='1'><Include src='mapping_settings.xml'/></MappingFragment>");refused=false;try{compiler.Read(root);}catch(InvalidDataException){refused=true;}Require(refused,"Include cycles fail before recursive expansion");
            string saveRoot=Path.Combine(scratch,"variables");Directory.CreateDirectory(saveRoot);var store=new ScenePersistence("constructor",()=>saveRoot);store.Save(new System.Collections.Generic.Dictionary<string,string>{{"count","17"},{"text",new string('x',4096)}});
            Require(store.Load()["count"]=="17"&&store.Load()["text"].Length==4096,"Saved typed variable payloads preserve counters and bounded text");ScenePersistence.ResetContext(saveRoot);refused=false;try{store.Save(new System.Collections.Generic.Dictionary<string,string>{{"count","99"}});}catch(InvalidOperationException){refused=true;}Require(refused,"A stale save owner can't resurrect values after native reset");
        }
        private static void FlexibleConfigChecks(string scratch)
        {
            var compiler=new RecipeCompiler(PrimitiveRegistry.Create());
            // 1. All-in-one mapping_settings.xml with embedded Transitions, Materials, MovingPlatforms, CollisionShapes
            string single=Path.Combine(scratch,"flex-single");if(Directory.Exists(single))Directory.Delete(single,true);Directory.CreateDirectory(single);
            File.WriteAllText(Path.Combine(single,"mapping_settings.xml"),
                "<MappingSettings version='1'>" +
                "<MapLayout version='2' source='native' screens='3'/>" +
                "<Transitions version='1'><SideLink screen='1' side='right' target='2'/></Transitions>" +
                "<Materials version='1'><Source id='a' color='#1F2933' sizing='rectangle'/><Material id='sticky' collision='trigger'><Use id='u' source='a'/></Material></Materials>" +
                "<MovingPlatforms version='1'><Motion id='m' axis='horizontal' distance='40'/><Profile id='p' motion='m'/></MovingPlatforms>" +
                "<CollisionShapes version='1'><Slope color='#010203' source='#FFFFFF' shape='TopLeft'/></CollisionShapes>" +
                "<Components><Component id='t' kind='transform'/></Components>" +
                "</MappingSettings>");
            var sceneDoc=compiler.Read(single);
            Require(sceneDoc!=null&&sceneDoc.Components.Any(c=>c.Id=="t"),"Single-file MappingSettings with embedded plan sections compiles cleanly");
            var layout=MapLayout.ReadForScreens(single,3);
            Require(layout!=null&&layout.Links.ContainsKey(0)&&layout.Links[0][1]==2,"Embedded Transitions inside MappingSettings load into MapLayout");
            var mats=MaterialPlan.Read(single,3);
            Require(mats.Materials.ContainsKey("sticky"),"Embedded Materials inside MappingSettings load cleanly");
            var plats=MovingPlatformPlan.Read(single,3);
            Require(plats.Motions.ContainsKey("m"),"Embedded MovingPlatforms inside MappingSettings load cleanly");
            var shapes=CollisionShapes.Read(single);
            Require(shapes.Find(new Microsoft.Xna.Framework.Color(1,2,3,255))!=null,"Embedded CollisionShapes inside MappingSettings load cleanly");

            // 2. Duplicate conflict between embedded section and separate file
            File.WriteAllText(Path.Combine(single,"materials.xml"),"<Materials version='1'/>");
            bool dupFailed=false;try{MaterialPlan.Read(single,3);}catch(InvalidDataException){dupFailed=true;}
            Require(dupFailed,"Embedded Materials plus separate materials.xml rejects as duplicate");

            // 3. Subfolder placement + ./ relative asset paths + custom ending script outside ending/
            string sub=Path.Combine(scratch,"flex-sub");if(Directory.Exists(sub))Directory.Delete(sub,true);
            Directory.CreateDirectory(Path.Combine(sub,"mods","tower"));
            File.WriteAllText(Path.Combine(sub,"mods","tower","scene.xml"),
                "<MappingSettings version='1'><Assets><Asset id='door' path='./door.png'/></Assets><Components><Component id='t' kind='transform'/></Components></MappingSettings>");
            File.WriteAllText(Path.Combine(sub,"mods","links.xml"),"<Transitions version='1'><SideLink screen='1' side='left' target='2'/></Transitions>");
            File.WriteAllText(Path.Combine(sub,"custom_main_ending.xml"),"<Sequencer><EndNode/></Sequencer>");
            var subDoc=compiler.Read(sub);
            Require(subDoc.Assets.Length==1&&subDoc.Assets[0].Path=="mods/tower/door.png","Relative ./ asset path resolves against declaring XML folder");
            var subLayout=MapLayout.ReadForScreens(sub,3);
            Require(subLayout!=null&&subLayout.Links[0][0]==2,"Transitions in arbitrary subfolder load cleanly");
            var endings=Endings.NativeEndings.Read(sub);
            Require(endings.ContainsKey("JumpKing.GameManager.MultiEnding.NormalEnding.NormalEnding"),"Custom ending script loads from map root");

            // 4. MapConfig container holding MappingSettings + Transitions
            string container=Path.Combine(scratch,"flex-container");if(Directory.Exists(container))Directory.Delete(container,true);Directory.CreateDirectory(container);
            File.WriteAllText(Path.Combine(container,"map-config.xml"),
                "<MapConfig version='1'>" +
                "<MappingSettings version='1'><Components><Component id='c1' kind='transform'/></Components></MappingSettings>" +
                "<Transitions version='1'><SideLink screen='2' side='right' target='3'/></Transitions>" +
                "</MapConfig>");
            var containerDoc=compiler.Read(container);
            Require(containerDoc!=null&&containerDoc.Components.Any(c=>c.Id=="c1"),"MappingSettings embedded in MapConfig compiles cleanly");
            var containerLayout=MapLayout.ReadForScreens(container,3);
            Require(containerLayout!=null&&containerLayout.Links[1][1]==3,"Transitions embedded in MapConfig load cleanly");

            // Update keeps the same root. a file added mid-load belongs to the next read
            string nested=Path.Combine(container,"mods","custom");
            Directory.CreateDirectory(nested);
            string extra=Path.Combine(nested,"new.xml");
            using(MappingFiles.BeginRead())
            {
                Require(MappingFiles.Exists(container),"first lookup finds the map container");
                File.WriteAllText(extra,"<Transitions version='1'/>");
                Require(MapLayout.ReadForScreens(container,3).Links[1][1]==3,"one load shares discovery across different tags");
                Require(MappingFiles.FindSettings(sub).RelativePath=="mods/tower/scene.xml","debug candidates keep separate indexes");
            }
            bool rejected=false;
            try{using(MappingFiles.BeginRead())MapLayout.ReadForScreens(container,3);}
            catch(InvalidDataException error){rejected=error.Message.Contains("Duplicate Transitions");}
            Require(rejected,"the next load finds a new conflicting file in an existing folder");
            File.Delete(extra);
            Require(MapLayout.ReadForScreens(container,3).Links[1][1]==3,"a failed read doesn't keep a removed config");
        }
    }
}
