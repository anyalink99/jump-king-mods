using System;
using System.IO;
using System.Xml.Linq;
using MegaMappingExpansion.Api;
using MegaMappingExpansion.Construction;

namespace MegaMappingExpansion
{
    internal static partial class Tests
    {
        private static SceneProgram RoomScene(string xml)
        {
            return new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Compile(XDocument.Parse("<MappingSettings version='1'>"+xml+"</MappingSettings>")));
        }
        private static void WallChecks()
        {
            using(var s=RoomScene(@"<Screen number='3'><Flashlight id='torch'/>
                  <Wall id='secret' texture='plaster' revealBy='flashlight' restoreDelay='.5' viewer='local'/>
                  <Wall id='gate' texture='door' mode='automatic' collisionMaterial='barrier'/>
                </Screen><Rules>
                  <Rule id='open' event='open'><Action op='open' target='gate'/><Action op='hide' target='gate/solid'/></Rule>
                  <Rule id='close' event='close'><Action op='close' target='gate'/></Rule>
                  <Rule id='auto' event='auto'><Action op='release' target='gate/revealed'/></Rule>
                </Rules>")){
                Require(NativeControllers.WallSource(s,"secret")=="torch.beam1","match the flashlight on the wall's screen");
                Action<string> send=name=>{s.Signals.Emit(name,"test","player",3,s.GameplayTime);s.Tick(.1,.1);};
                send("open");Require(s.WallOverride("gate")&&s.Properties.Read("gate","revealed").X==1&&s.Properties.Read("gate","solid").X==0,"open and disable material independently");
                send("close");Require(s.WallOverride("gate")&&s.Properties.Read("gate","revealed").X==0&&s.Properties.Read("gate","solid").X==0,"closing artwork leaves collision alone");
                send("auto");Require(!s.WallOverride("gate"),"release automatic wall override");
            }
            var b=new RevealBeam{Radius=100,Near=5,DX=1,Limit=.8,Intensity=1,Softness=.2};
            Require(b.Coverage(2,0)==0&&b.Coverage(-30,0)==0&&b.Coverage(30,0)==1&&b.Coverage(90,0)==.5&&b.Coverage(10,30)==0,"wall reveal follows a soft cone");
            Require(NativeControllers.FadeWall(.5,0,.1,.4)==.25&&NativeControllers.FadeWall(.5,1,0,0)==1,"wall fade and instant reset");
        }
        private static void AttachmentChecks()
        {
            using(var s=RoomScene(@"<Assets><Asset id='bg' path='a.png'/></Assets><Screen number='1'>
                <Light id='light' follow='sprite:flag' inheritScale='true' inheritRotation='true' offset='2,0' occluders='native.scrollingImages;sprite:flag' exclude='scroll:far'/>
                <Sprite id='flag' follow='actor:player.face' inheritFacing='true' asset='bg' offset='2,0' scale='2,1' rotation='90'/>
                <Light id='rim' follow='platform:lift' followSmoothing='.2'/>
                <Light id='trail' follow='actor:player.center' followDelay='.1' smoothing='.1' direction='motion'/>
                <ScrollingImage id='near' texture='clouds' index='1'/>
                <ScrollingImage id='far' texture='clouds' index='2'/>
                <Sound id='rain' path='x.wav' follow='scroll:near' occluders='sprite:flag'/>
            </Screen>")){
                s.Signals.Publish("player.present",SceneValue.Boolean(true),ObservationQuality.Exact);
                s.Signals.Publish("player.facingLeft",SceneValue.Boolean(true),ObservationQuality.Exact);
                s.Signals.Publish("player.center",SceneValue.Vector(50,60),ObservationQuality.Exact);s.Tick(.1,.1);
                var p=s.ObservationPoses.Resolve("light.pose");
                Require(p.Visible&&p.X==41&&p.Y==58&&p.ScaleX==2&&p.Rotation==90,"nested anchors, facing and local rotation");
                Require(s.Selection("light","occluders")=="scroll:near;sprite:flag","expand scroll selection before exclusion");
                s.Signals.Publish("player.center",SceneValue.Vector(30,60),ObservationQuality.Exact);s.Tick(.1,.1);
                Require(s.ObservationPoses.Resolve("trail.pose").X==50,"follow delay");
                s.Tick(.1,.1);p=s.ObservationPoses.Resolve("trail.pose");
                Require(p.X>30&&p.X<50&&p.Rotation==180,"smoothed motion angle");
            }
        }
        private static void SequenceChecks()
        {
            using(var s=RoomScene(@"<Assets><Asset id='sheet' path='a.png' columns='4' fps='4'/></Assets>
              <Screen number='1'>
                <Sprite id='a' asset='sheet' playback='once' clock='screen' startOn='event' hideBeforeStart='true'
                    startFrame='1' pauseOnFrame='2' markers='2:stopHere' hideOnFinish='true' onFinish='b' syncGroup='door'/>
                <Sprite id='b' asset='sheet' startOn='event' firstFrame='1' lastFrame='3' loopDelay='.5'/>
                <ScrollingImage id='c' texture='water' syncGroup='door'/>
              </Screen><Rules>
                <Rule id='open' event='open'><Action op='restart' target='a'/></Rule>
                <Rule id='resume' event='resume'><Action op='play' target='a'/></Rule>
                <Rule id='seek' event='seek'><Action op='seek' target='b' value='.5'/></Rule>
                <Rule id='step' event='step'><Action op='previousFrame' target='b'/></Rule>
                <Rule id='forward' event='forward'><Action op='nextFrame' target='b'/></Rule>
                <Rule id='back' event='back'><Action op='playReverse' target='b'/></Rule>
                <Rule id='hold' event='hold'><Action op='pauseScroll' target='c'/></Rule>
                <Rule id='go' event='go'><Action op='resumeScroll' target='c'/></Rule>
              </Rules>")){
                s.AttachScroll("c",new[]{.02f,.02f,.02f,.02f},4,10,false);
                Func<string,double> read=id=>s.Signals.Read(id).Value.X;
                Action<string> send=name=>{s.Signals.Emit(name,"test","player",1,s.GameplayTime);s.Tick(.01,.01);};
                int marks=0;s.Signals.SubscribeEvent("a.stopHere",e=>marks++);
                s.Signals.Publish("player.present",SceneValue.Boolean(true),ObservationQuality.Exact);s.Tick(.1,.1);
                Require(!s.PlaybackVisible("a"),"event start survives a screen clock");
                send("open");s.Tick(.01,.01);Require(read("a.frame")==1&&s.PlaybackVisible("a"),"explicit first pose");
                send("hold");double x=read("c.scrollOffset");s.Tick(.25,.25);
                Require(marks==1&&read("a.frame")==2&&read("c.frame")==2&&x==read("c.scrollOffset"),"sync drives different FPS while travel stays paused");
                send("go");send("resume");s.Tick(.6,.6);s.Tick(.01,.01);
                Require(!s.PlaybackVisible("a")&&read("b.frame")==1,"completion starts the next animation");
                s.Tick(.8,.8);Require(read("b.time")<0&&read("b.loops")==1,"loop delay");
                send("seek");Require(read("b.frame")==3,"seek by seconds");
                send("step");Require(read("b.frame")==2,"step back");send("forward");Require(read("b.frame")==3,"step ahead");
                send("back");s.Tick(.1,.1);s.Tick(.25,.25);Require(read("b.frame")==2,"play backwards");
            }
        }
        private static void ScrollChecks()
        {
            using(var s=RoomScene(@"
                <Screen number='12'>
                  <ScrollingImage id='strip' texture='clouds' position='122' startOn='screenEnter' playback='once'
                    layer='foreground' resetScroll='true' reverse='true' delay='.125' firstFrame='1' lastFrame='3' markers='2:middle'/>
                  <ScrollingImage id='river' texture='water' startOn='firstEnter' playback='pingpong'
                    repeat='1' scrollSpeed='-2' animationSpeed='.5' onExit='freeze'/>
                  <ScrollingImage id='hand' texture='clock' playback='manual' frame='1' scrollSpeed='0'/>
                  <ScrollingImage id='held' texture='banner' paused='true'/>
                </Screen>
                <Rules>
                  <Rule id='rewind' event='rewind'><Action op='resetScroll' target='strip'/></Rule>
                  <Rule id='go' event='go'><Action op='play' target='held'/></Rule>
                  <Rule id='wait' event='wait'><Action op='pause' target='held'/></Rule>
                  <Rule id='reset' event='reset'><Action op='restart' target='held'/></Rule>
                </Rules>")){
                s.AttachScroll("strip",new[]{.125f,.125f,.25f,.125f},4,40,false);
                s.AttachScroll("river",new[]{.125f,.125f,.125f},3,4,true);
                s.AttachScroll("hand",new[]{float.PositiveInfinity,float.PositiveInfinity},2,4,true);
                s.AttachScroll("held",new[]{.125f,.125f},2,8,false);
                int hits=0;s.Signals.SubscribeEvent("strip.middle",e=>hits++);
                Func<string,double> read=id=>s.Signals.Read(id).Value.X;
                Action<string> send=name=>s.Signals.Emit(name,"test","player",12,s.GameplayTime);
                s.Signals.Publish("player.present",SceneValue.Boolean(true),ObservationQuality.Exact);
                s.Tick(.125,.125);
                Require(read("strip.scrollOffset")==0&&read("held.scrollOffset")==0&&read("hand.frame")==1,"scroll waits for entry or play and supports manual poses");
                Require(s.Properties.Read("strip","matchPosition").X==1&&s.Properties.Read("river","layer").Text=="native","scroll selection and native layer default");
                s.Signals.Publish("player.screen",SceneValue.Integer(12),ObservationQuality.Exact);
                send("go");s.Tick(.125,.125);
                Require(read("strip.frame")==3&&read("strip.scrollOffset")==0,"reverse animation starts at the end of the range");
                s.Tick(.125,.125);
                Require(read("strip.frame")==3&&read("held.frame")==1&&read("held.scrollOffset")==1,"start delay and legacy paused play command");
                send("wait");s.Tick(.125,.125);
                Require(read("strip.frame")==2&&hits==1&&read("river.frame")==1&&read("river.scrollOffset")==357,"native timing, markers and independent vertical wrap");
                var state=s.Capture();s.Tick(.5,.5);
                Require(read("held.scrollOffset")==2&&read("strip.frame")==1&&s.Signals.Read("strip.state").Value.Text=="finished","pause freezes travel and once holds final pose");
                s.Restore(state);s.Tick(0,.1);
                Require(read("strip.frame")==2&&read("strip.scrollOffset")==10&&hits==1,"restore and pause retain both scrolling clocks");
                send("rewind");send("reset");s.Tick(.125,.125);
                Require(read("strip.scrollOffset")==0&&read("strip.frame")==2&&read("held.frame")==0&&read("held.scrollOffset")==2,"travel reset leaves the frame phase alone");
                s.Tick(.625,.625);
                Require(read("river.loops")==1&&read("river.frame")==1&&read("hand.scrollOffset")==0,"pingpong repeat and stationary manual layer");
                double river=read("river.scrollOffset");
                s.Signals.Publish("player.screen",SceneValue.Integer(1),ObservationQuality.Exact);s.Tick(.25,.25);
                Require(read("river.scrollOffset")==river,"freeze on exit keeps the travel phase");
                s.Signals.Publish("player.screen",SceneValue.Integer(12),ObservationQuality.Exact);s.Tick(.125,.125);
                Require(read("strip.frame")==3&&read("strip.scrollOffset")==0&&read("river.loops")==1,"each-entry and first-entry scrolling clocks");
            }
        }
        private static void AtmosphereChecks(string scratch)
        {
            Authoring22Checks();WallChecks();AttachmentChecks();SequenceChecks();ScrollChecks();
            using(var scope=new JKRuntime.RuntimeScope()){
                NativeControllers.InstallSceneryHooks(scope,true,true,true);
                NativeControllers.InstallInteractionHooks(scope,true,true);
                using(var hooks=new JKRuntime.OwnedPatches("mega-mapping-expansion.tests.environment")){
                    NativeControllers.InstallWind(hooks);
                    NativeControllers.InstallAmbience(hooks);
                }
                using(var hooks=new JKRuntime.OwnedPatches("mega-mapping-expansion.tests.layers"))NativeControllers.InstallLayers(hooks);
                using(var hooks=new JKRuntime.OwnedPatches("mega-mapping-expansion.tests.facing"))NativeControllers.InstallFacing(hooks);
                var prop=typeof(JumpKing.Game1).Assembly.GetType("JumpKing.Props.LoopingProp");
                var hook=HarmonyLib.Harmony.GetPatchInfo(prop.GetMethod("Draw",JKRuntime.OwnedPatches.Members));
                Require(hook!=null&&System.Linq.Enumerable.Contains(hook.Owners,"mega-mapping-expansion.props"),"native scenery hooks match the installed game");
            }
            string root=Path.Combine(scratch,"placements");Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root,"rooms.xml"),"<MappingFragment version='1'><Screen number='3'><Light preset='hall'/></Screen></MappingFragment>");
            File.WriteAllText(Path.Combine(root,"mapping_settings.xml"),"<MappingSettings version='1'><Include src='rooms.xml'/><Presets><Light id='hall' radius='37'/></Presets><Screen number='1'><Light/></Screen><Screen number='2'><Light/></Screen></MappingSettings>");
            MapLayout.Read(root);
            using(var loaded=new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Read(root)))
                Require(loaded.Components.Count==6&&loaded.Properties.Read("placement3","radius").X==37,"map layout and fragment readers retain repeated screen groups");
            File.WriteAllText(Path.Combine(root,"rooms.xml"),"<MappingFragment version='1'>\n<Screen number='3'><Light radiu='40'/></Screen></MappingFragment>");
            bool located=false;
            try{new RecipeCompiler(PrimitiveRegistry.Create()).Read(root);}catch(InvalidDataException ex){located=ex.Message.Contains("rooms.xml(2)")&&ex.Message.Contains("radiu");}
            Require(located,"include diagnostics point at the bad placement");
            using(var room=RoomScene(@"
                <Screen number='1'>
                  <Layer name='background' tint='#ffeecc' parallax='.5,0'/>
                  <Clock id='dial' rate='2' period='1'/>
                  <Light id='spot' position='100,100' parallax='.5,0' radius='25'/>
                  <Sensor id='beam' shape='light' light='spot'/>
                  <Sensor id='trip' shape='line' position='110,100' size='60,1'/>
                </Screen>
                <Rules><Rule id='hold' event='holdClock'><Action op='pause' target='dial'/><Action op='seek' target='dial' value='.45'/></Rule></Rules>")){
                int crossed=0,loops=0;
                room.Signals.SubscribeEvent("trip.crossPositive",e=>crossed++);
                room.Signals.SubscribeEvent("dial.looped",e=>loops++);
                room.ObserveView(1,SceneValue.Vector(260,180));
                room.Signals.Publish("player.present",SceneValue.Boolean(true),ObservationQuality.Exact);
                room.Tick(.1,.1);room.Tick(.45,.45);
                Require(Math.Abs(room.Properties.Read("spot.pose","position").X-110)<1e-6,"parallax follows camera delta");
                Require(loops==1&&Math.Abs(room.Signals.Read("dial.time").Value.X-.1)<1e-6,"shared clock rate wraps at period");
                room.Signals.Emit("holdClock","test","player",1,room.GameplayTime);room.Tick(.01,.01);room.Tick(.1,.1);
                Require(Math.Abs(room.Signals.Read("dial.time").Value.X-.45)<1e-6,"paused clock keeps its seek position");
                room.ObservationPoses.Refresh();
                var actor=new ActorObservation{Id="player",Screen=1,Bounds=new SceneBox{X=109,Y=91,Width=2,Height=2},Velocity=SceneValue.Vector(0,0)};
                room.Sensors.Observe(actor,new SurfaceObservation[0],"contact",.1);room.Tick(.1,.1);
                Require(room.Signals.Read("beam.touching").Value.X==1&&crossed==0,"a first sample in the light doesn't cross the line");
                actor.Bounds=new SceneBox{X=109,Y=160,Width=2,Height=2};
                room.Sensors.Observe(actor,new SurfaceObservation[0],"contact",.1);room.Tick(.1,.1);
                Require(room.Signals.Read("beam.touching").Value.X==0&&crossed==1,"fast crossing exits the light");
            }
            using(var floor=RoomScene(@"<Assets><Asset id='print' path='test.png'/></Assets><Screen number='1'>
                <Footprints id='foot' asset='print' selection='material:wood'/>
                <SurfaceSound id='boots' selection='material:wood' path='a.wav'/>
                <SurfaceSound id='thump' on='land' selection='material:wood' path='b.wav'/>
                </Screen>")){
                int steps=0,hits=0,prints=0;
                floor.InvokeNative=a=>{if(a.Target=="foot"&&a.Value.HasValue&&a.Value.Value.X==42)prints++;if(a.Target=="boots")steps++;if(a.Target=="thump")hits++;a.Succeeded=true;};
                floor.Signals.Publish("player.feet",SceneValue.Vector(42,99),ObservationQuality.Exact);
                foreach(string key in new[]{"player.present","player.grounded","player.walking"})
                    floor.Signals.Publish(key,SceneValue.Boolean(true),ObservationQuality.Exact);
                var actor=new ActorObservation{Id="player",Screen=1,Velocity=SceneValue.Vector(1,0)};
                var wood=new SurfaceObservation{Id="board",Material="wood",Type="block",Screen=1,Position=SceneValue.Vector(1,1),Velocity=actor.Velocity,Normal=SceneValue.Vector(0,-1)};
                floor.ObservationPoses.Refresh();floor.Sensors.Observe(actor,new[]{wood},"scene",.1);
                floor.Signals.Emit("landed","test","player",1,0);
                for(int i=0;i<6;i++)floor.Tick(.05,.05);
                Require(steps==2&&hits==1&&prints==2,"footsteps and landing sounds use the selected surface");
                wood.Material="stone";floor.Sensors.Observe(actor,new[]{wood},"scene",.1);
                floor.Signals.Emit("landed","test","player",1,.3);floor.Tick(.25,.25);floor.Tick(.05,.05);
                Require(steps==2&&hits==1&&prints==2,"other surfaces don't play the wood cues");
            }
            using(var scene=RoomScene(@"<Screen number='1'>
                <Item id='prize' name='Crown'/><Appearance equipment='Crown' tint='#ffcccc'/>
                <Mixer id='mix' ambience='cave' gain='.5' filter='bandPass'/>
                <Sound id='water' path='a.wav' mixer='mix' follow='platform:lift' occluders='material:rock'/>
                <Light id='rimlight' follow='item:prize' occluders='collision:*;platform:lift;item:prize;material:rock' exclude='item:prize'/>
                <Mirror rect='0,0,120,40' selection='platform:lift;material:rock'/>
                <Weather overrideWind='true' wind='8'/>
              </Screen><Graph>
                <Node id='alive' op='input' source='player.present'/>
                <Node id='up' op='edge' inputs='alive'/><Node id='down' op='fallingEdge' inputs='alive'/>
                <Node id='x' op='constant' value='-1'/><Node id='y' op='constant' value='4'/>
                <Node id='chosen' op='sequence' inputs='x;x;y'/>
                <Node id='sample' op='random' inputs='x;y'/>
                <Node id='distance' op='input' source='material:rock.distance'/>
              </Graph>")){
                Require(scene.Selection("rimlight","occluders")=="collision:*;material:rock;platform:lift","target filters share exclusion semantics");
                scene.Signals.Publish("player.present",SceneValue.Boolean(false),ObservationQuality.Exact);
                scene.Signals.Publish("item:prize.position",SceneValue.Vector(45,76),ObservationQuality.Exact);
                scene.Signals.Publish("item:prize.present",SceneValue.Boolean(true),ObservationQuality.Exact);
                scene.Tick(.01,.01);
                Require(scene.Graph.Read("chosen").X==4&&scene.Properties.Read("rimlight.pose","position").X==45,"negative indices wrap and the selected item drives the light");
                double sample=scene.Graph.Read("sample").X;
                Require(sample>=0&&sample<1&&scene.Graph.Read("down").X==0,"seeded sample is bounded and first sample is quiet");
                scene.Signals.Publish("player.present",SceneValue.Boolean(true),ObservationQuality.Exact);scene.Tick(.01,.01);
                Require(scene.Graph.Read("up").X==1&&scene.Graph.Read("down").X==0,"rising edge");
                var packet=scene.CaptureWorld();
                scene.Tick(.01,.01);Require(scene.Graph.Read("up").X==0,"edge lasts one tick");
                scene.RestoreWorld(packet);scene.Signals.Publish("player.present",SceneValue.Boolean(false),ObservationQuality.Exact);scene.Tick(.01,.01);
                Require(scene.Graph.Read("down").X==1&&scene.Graph.Read("sample").X==sample,"restored edge state and indexed sample");
            }
            var target=new NativeTarget("material:wood"){Screen=2};
            target.Add(new Microsoft.Xna.Framework.Rectangle(1,-330,8,10));target.Add(new Microsoft.Xna.Framework.Rectangle(86,-330,8,10));
            Microsoft.Xna.Framework.Point point;
            Require(target.Nearest(89,35,out point)==1&&point.X==90,"closest local area supplies the anchor");
            var origin=ComponentPose.Identity;origin.X=120;origin.Y=35;
            Require(target.Blocks(2,SceneValue.Vector(30,35),origin)&&!target.Blocks(1,SceneValue.Vector(30,35),origin),"native geometry blocks sound on its own screen");
            using(var picked=RoomScene("<Screen number='3'><Prop id='a' type='gate'/><Prop id='b' type='gate'/><Light id='lit' occluders='propType:gate' exclude='prop:b'/></Screen>"))
                Require(picked.Selection("lit","occluders")=="prop:a","prop type selectors support exclusions");
            using(var scene=RoomScene(@"
                <Presets><Light id='warm' radius='48' color='#ffeecc'/><Light id='red' extends='warm' color='#ff0000'/></Presets>
                <Screens numbers='1-2,12'><Light id='bulb' preset='red' position='132,91' tags='lamps' occluders='actor:player'/></Screens>
                <Screen number='12'>
                  <Outline id='rim'/><Prompt id='hint' position='10,10' value='Hello'/><Weather visible='false'/>
                  <Prop id='door' type='gate' position='30,50' startOn='screenEnter' playback='once' layer='midground' markers='1:click'/>
                  <Wall id='secret' texture='brick' mode='manual'/>
                  <ScrollingImage id='clouds' texture='sky' scrollSpeed='-1'/>
                  <Sound id='radio' path='radio.wav' position='160,180' radius='160'/>
                  <Mirror id='mirror' rect='166,175,95,31' offset='5,-6'/>
                  <Light id='lamp' follow='actor:player.head' direction='player.facing' offset='2,3'/>
                  <Water id='lake' rect='0,240,480,120'/>
                </Screen>
                <Screen number='8'><Flashlight id='torch' playerAmount='.95'/></Screen>
                <Graph><Node id='frame' op='input' source='door.frame'/></Graph>
                <Rules><Rule id='open' event='screen.enter' screen='12'>
                  <Action op='reveal' target='secret'/><Action op='tween' target='tag:lamps/intensity' duration='1' value='3' easing='smooth'/>
                </Rule></Rules>
                <Timeline id='pause' event='freeze' screen='12'><Action op='pause' target='door'/><Wait seconds='.5'/><Action op='play' target='door'/></Timeline>")){
                Require(scene.Properties.Read("bulb.s2.pose","screen").X==2&&scene.Properties.Read("bulb.s12","radius").X==48,"one placement per requested screen with preset inheritance");
                scene.AttachSequence("door",new[]{.25f,.5f,.25f},3);
                int entries=0,markers=0;scene.Signals.SubscribeEvent("screen.enter",e=>entries++);scene.Signals.SubscribeEvent("door.click",e=>markers++);
                scene.Signals.Publish("player.present",SceneValue.Boolean(true),ObservationQuality.Exact);
                scene.Tick(.1,.1);Require(scene.Properties.Read("secret","revealed").X==0,"room filter excludes other rooms");
                scene.Signals.Publish("player.screen",SceneValue.Integer(12),ObservationQuality.Exact);
                scene.ObserveView(12,SceneValue.Vector(240,180));scene.Tick(.1,.1);scene.Tick(.5,.5);
                Require(entries==2&&markers==1&&scene.Signals.Read("door.frame").Value.X==1,"native durations, frame markers and entry");
                Require(scene.Properties.Read("secret","revealed").X==1&&Math.Abs(scene.Properties.Read("bulb.s1","intensity").X-2)<1e-6,"group tween and manual reveal");
                var state=scene.Capture();scene.Tick(.5,.5);scene.Restore(state);scene.Tick(0,.1);
                Require(scene.Signals.Read("door.frame").Value.X==1&&entries==2&&Math.Abs(scene.Properties.Read("bulb.s2","intensity").X-2)<1e-6,"pause and restore keep phase without extra entries");
                scene.Signals.Emit("freeze","test","player",12,scene.GameplayTime);scene.Tick(.01,.01);scene.Tick(.24,.24);
                Require(scene.Signals.Read("door.state").Value.Text=="paused","timeline pauses the animation");
                scene.Signals.Publish("player.screen",SceneValue.Integer(1),ObservationQuality.Exact);scene.Tick(.1,.1);
                Require(scene.Signals.Read("screen.visitCount").Value.X==2&&scene.Signals.Read("screen.previous").Value.X==12,"return visits survive snapshots");
                Require(scene.Errors.Length==0,"room emitted no diagnostics: "+string.Join(", ",scene.Errors));
            }
            foreach(string bad in new[]{"<Screens numbers='0'><Light/></Screens>","<Screen number='2'><Prop/></Screen>","<Screen number='2'><Light occluders='prop:missing'/></Screen>","<Presets><Light id='a' extends='a'/></Presets>","<Screen number='2'><Sound path='a.wav' radius='10' innerRadius='20'/></Screen>"}){
                bool refused=false;try{using(RoomScene(bad)){} }catch(InvalidDataException){refused=true;}Require(refused,"rejected invalid placement "+bad);
            }
            Require(ScenicMath.Balance(-120,120,.5)==-.5&&ScenicMath.Balance(0,120,1)==0&&ScenicMath.Balance(240,120,.5)==.5,"stereo balance clamps and centers");
            Require(ScenicMath.Attenuation(4,8,100,.1,"smooth")==1&&ScenicMath.Attenuation(100,8,100,.1,"smooth")==.1,"sound boundaries");
            Require(ScenicMath.Profile(.5,"classic",1,1,3)==.5&&ScenicMath.Profile(.5,"current",1,1,3)==.0625,"legacy and classic light curves");
        }
    }
}
