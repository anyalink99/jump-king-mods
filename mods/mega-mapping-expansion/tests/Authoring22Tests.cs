using System;
using System.IO;
using MegaMappingExpansion.Api;
using MegaMappingExpansion.Construction;

namespace MegaMappingExpansion
{
    internal static partial class Tests
    {
        private static void Fire22(SceneProgram s,string name)
        {
            s.Signals.Emit(name,"test","player",1,0);s.Tick(.05,.05);
        }
        private static void Authoring22Checks()
        {
            Authoring23Checks();
            Authoring25Checks();
            using(var s=RoomScene(@"<TimeControl id='hold' freeze='true'/>
                <After seconds='.2' clock='Presentation'><Disable target='hold'/></After>
                <After seconds='.1'><Increment target='count'/></After><Counter id='count'/>")){
                Require(s.Rate("worldSpeed")==0,"scene starts frozen");
                s.Tick(0,.25,true);
                Require(s.Rate("worldSpeed")==1&&s.Signals.Read("count.value").Value.X==0,"presentation releases a freeze without advancing gameplay");
            }
            using(var s=RoomScene(@"<Counter id='ticks' max='100'/><Counter id='hits'/>
                <RoomState id='unit'><State id='ready'><Exit><Increment target='hits'/></Exit></State>
                <State id='active'><Enter><Increment target='hits'/></Enter></State></RoomState>
                <Every seconds='.1'><Increment target='ticks'/></Every>
                <On event='go'><SetState target='unit' value='active'/></On>
                <Assets><Asset id='sheet' path='a.png' columns='10'/></Assets>
                <Screen number='1'><NumberDisplay id='num' asset='sheet' digits='2' source='ticks.value'/></Screen>")){
                s.Tick(.95,.95);Fire22(s,"go");s.Tick(.05,.05);
                Require(s.Signals.Read("ticks.value").Value.X==10&&s.Properties.Read("num.digit0","frame").X==1,"catch up and carry on a digit sheet");
                s.Tick(.01,.01);
                Require(s.Signals.Read("hits.value").Value.X==2,"manual state transition runs exit and entry");
            }
            using(var s=RoomScene(@"<StateMachine id='route' initial='idle'><State id='idle'>
                <Transition after='.1' to='a'/><Transition after='.1' to='b'/>
                </State><State id='a'/><State id='b'/></StateMachine>")){
                s.Tick(.2,.2);
                Require(s.ReadVariable("route.state").Text=="a","first matching transition owns this departure");
            }
            var floors=new System.Collections.Generic.List<Microsoft.Xna.Framework.Rectangle>{
                new Microsoft.Xna.Framework.Rectangle(0,40,40,4),new Microsoft.Xna.Framework.Rectangle(4,20,8,2)};
            var drop=SceneValue.Vector(20,50);
            Require(NativeRenderer.LandParticle(floors,SceneValue.Vector(0,0),ref drop,1,false)&&drop.X==8&&drop.Y==19,"snow rests on the first crossed ledge");
            drop=SceneValue.Vector(20,50);
            Require(!NativeRenderer.LandParticle(floors,SceneValue.Vector(0,0),ref drop,1,true),"splash expires");
            using(var s=RoomScene(@"<Screen number='1'>
                <Emitter preset='surface-snow' position='240,0'/><Weather id='fog' opacity='.4'/>
                <Light id='halo' preset='ceiling-lamp' position='100,80'/>
                <Interactable id='gate' preset='interactive-door' position='50,50'/>
                <Prop id='lift' type='lift' preset='play-on-entry'/>
                <Light id='bulb' preset='wall-lamp' position='240,100'/>
                <Camera id='cam' position='{lerp(player.center,vec(240,180),.5)}'/>
                </Screen>")){
                s.Tick(.1,.1);
                Require(s.Properties.Read("halo","sourceWidth").X==32&&s.Properties.Read("fog","opacity").X==.4,"weather, blended camera target and bundled presets");
            }
            using(var s=RoomScene(@"<Screen number='1'><Light id='light' position='120,50' enabled='{not player.grounded}'/>
                <Text id='readout' value='{time.gameplay:mm:ss}'/>
                <AreaName id='title' value='Level 1'/></Screen>
                <On event='fail' chance='0'><Increment target='n'/></On>
                <Counter id='n' max='2'/><OnTrue when='player.grounded'><Increment target='n'/></OnTrue>")){
                s.Signals.Publish("player.grounded",SceneValue.Boolean(true),ObservationQuality.Exact);Fire22(s,"fail");Fire22(s,"fail");
                Require(s.Signals.Read("n.value").Value.X==1&&s.Properties.Read("readout","value").Text=="00:00","edge trigger, zero chance and clock text");
            }
            using(var s=RoomScene(@"<Screen number='1'>
                <Light id='lamp' position='100,80' cone='60'/>
                <Receiver id='block' mode='occlusion' position='110,70' outline='0,0;1,0;1,30;0,30'/>
                <Light id='end' position='120,80'/>
                <Light id='sight' enabled='{visibleTo(lamp,end)}'/>
                <Light id='inBeam' enabled='{inCone(lamp,end)}'/>
                </Screen>")){
                s.Tick(.1,.1);Require(s.Properties.Read("sight","enabled").X==0&&s.Properties.Read("inBeam","enabled").X==1,"obstructed line vs cone geometry");
            }
            using(var s=RoomScene(@"<Screen number='1'><Light id='lamp'>
                <Animate id='track' property='color' duration='1' playback='once'><Key time='0' value='#ff0000'/><Key time='1' value='#0000ff'/></Animate>
                </Light></Screen>")){
                s.Tick(.5,.5);var snapshot=s.Capture();s.Tick(.5,.5);s.Restore(snapshot);
                Require(Math.Abs(s.Properties.Read("lamp","color").Z-.5)<.001,"restore color keyframe");
            }
            Require(Math.Abs(NativeControllers.GainCurve(GraphInstruction.ParseCurve("0:1;.5:.25;1:0"),.75)-.125)<1e-8,"custom sound rolloff");
            using(var s=RoomScene(@"<RoomState id='status'><State id='off'/><State id='on'/></RoomState>
                <Screen number='1'><LightSensor id='cell' position='20,20' threshold='.25'/>
                <Light id='light' position='20,20'/><Interactable id='panel' position='50,50' radius='20' input='up' prompt='Use'/></Screen>
                <Pulse target='light/intensity' amount='.15' period='4'/>
                <Timeline id='test' event='run'><At time='.1' action='set' target='status.state' value='on'/></Timeline>")){
                Fire22(s,"run");s.Tick(.2,.2);
                Require(s.ReadVariable("status.state").Text=="on"&&s.Signals.Read("cell.enabled").Value.X==1,"absolute cue, local state and light sensor");
            }
            using(var s=RoomScene(@"<Counter id='a' max='8'/><Switch id='b'/><TriggerGroup id='both' require='a.enabled,b.enabled'/>
                <Meter id='air' max='10' drain='2' recovery='1' draining='{b.active}'/>
                <On event='go'><Increment target='a'/><Toggle target='b'/><Flash target='lamp' duration='.2'/></On>
                <Screen number='1'><Light id='lamp' position='10,10'/><Light id='other' color='{lerp(#ff0000,#00ff00,a.progress)}'/></Screen>
                <OnChanged source='a.value'><Increment target='total'/></OnChanged>
                <Counter id='total' max='10'/>
                <WeightedChoice id='choice' options='low,high' weights='0,1'/><On event='pick'><Choose target='choice'/></On>
                <Every seconds='.5'><Increment target='total'/></Every>")){
                s.Tick(.1,.1);Fire22(s,"go");s.Tick(.4,.4);s.Tick(.1,.1);
                Require(s.Signals.Read("air.value").Value.X<10&&s.Signals.Read("both.enabled").Value.X==1,"meter and grouped requirements");
                Require(s.Signals.Read("total.value").Value.X==2,"timer and change event");
                var before=s.Capture();Fire22(s,"pick");Require(s.Signals.Read("choice.choice").Value.Text=="high","weighted draw");
                s.Restore(before);Require(s.Signals.Read("choice.draw").Value.X==0,"restore draw cursor");
            }
            using(var s=RoomScene(@"<Counter id='seen' max='8'/><Every seconds='.2'><Increment target='seen'/></Every>
                <OnReached source='seen.value' value='2'><Enable target='speed' duration='.2'/></OnReached>
                <TimeControl id='speed' enabled='false' worldSpeed='.5' physicsSpeed='.25' audioSpeed='.75'/>
                <Screen number='1'><Light id='hot'/></Screen><Binding id='control' source='seen.value' target='hot/intensity'/>")){
                s.Tick(.2,.2);s.Tick(.2,.2);s.Tick(.05,.05);
                Require(s.Rate("worldSpeed")==.5&&s.Rate("physicsSpeed")==.25&&s.Properties.Read("hot","intensity").X==2,"timed speed and direct binding");
            }
            using(var s=RoomScene(@"<Recorder id='trace' capacity='8' delay='.1'/><History id='past' source='player.screen' delay='.1'/>
                <Screen number='1'><Echo id='ghost' recorder='trace' opacity='.4' tint='#88ccff'/></Screen>")){
                s.Signals.Publish("player.screen",SceneValue.Integer(1),ObservationQuality.Exact);
                for(int i=0;i<5;i++){s.Signals.Publish("player.position",SceneValue.Vector(i*10,3),ObservationQuality.Exact);s.Tick(.1,.1);}
                Require(s.Signals.Read("trace.position").Value.X==30&&s.Signals.Read("past.previous").Value.Text=="1","recorder and history delay");
            }
            var checkpoint=System.Xml.Linq.XDocument.Parse(@"<MappingSettings version='1' saveId='test'>
                <Counter id='wins' max='8' scope='Save'/><Checkpoint id='start' position='80,200' screen='7' include='wins'/>
                <Trial id='challenge' checkpoint='start' onReload='restart' startOn='begin'/>
                <On event='advance'><Increment target='wins'/></On>
                <Route id='gate' to='{wins.value + 1}' position='100,100'/>
                <On event='leave'><Teleport target='gate'/></On></MappingSettings>");
            var doc=new RecipeCompiler(PrimitiveRegistry.Create()).Compile(checkpoint);
            using(var s=new SceneProgram(doc))using(var next=new SceneProgram(doc)){
                int room=0;s.Travel=(n,p)=>room=n;next.Travel=(n,p)=>room=n;
                Fire22(s,"advance");Fire22(s,"begin");Fire22(s,"advance");Fire22(s,"leave");
                Require(room==3,"conditional destination");
                next.LoadVariables(s.SavedVariables());next.Tick(.1,.1);
                Require(room==7&&next.Signals.Read("wins.value").Value.X==1&&next.Signals.Read("challenge.active").Value.X==1,"trial restore without a closing event");
            }
            using(var s=RoomScene(@"<Counter id='events' max='10'/>
                <Cutscene id='test' event='go' skippable='true'><Lock movement='true' pause='true'/>
                <Parallel><Wait seconds='.5'/><If when='true'><Increment target='events'/></If></Parallel><Unlock/></Cutscene>
                <Screen number='1'><Group id='g' opacity='.5'><Light id='bulb' intensity='2'/></Group>
                <Repeat count='3' offset='10,0'><Light id='repeated' enabled='{events.value > index}'/></Repeat>
                <ProgressBar source='events.progress' rect='0,0,50,5'/></Screen>")){
                Fire22(s,"go");Require(s.Blocks("pause")&&s.Signals.Read("events.value").Value.X==1,"scene lock and parallel action");
                s.SkipScenes(false);Require(!s.Blocks("pause"),"skipping releases lock");
                s.Tick(.1,.1);Require(s.Properties.Read("bulb","intensity").X==1&&s.Properties.Read("repeated.i1","enabled").X==0,"group opacity and repeat indices");
            }
            using(var s=RoomScene(@"<KeyframeTrack id='path' duration='2'><Key time='0' value='0,0'/><Key time='2' value='100,80' easing='smooth'/></KeyframeTrack>
                 <Screen number='1'><Light id='lamp' position='10,10'><Oscillate property='intensity' amplitude='.2' period='4'/></Light>
                 <Light id='other'><Animate property='position' track='path' playback='pingpong'/></Light>
                 <Light id='indicator' enabled='{near(lamp, 20) and illuminated(player)}'/></Screen>")){
                s.Tick(1,1);
                Require(Math.Abs(s.Properties.Read("lamp","intensity").X-1.2)<.00001,"property oscillator");
                Require(s.Properties.Read("other.pose","position").X==50,"shared keyframes");
                Require(s.Properties.Read("indicator","enabled").X==1,"spatial query");
            }
            using(var scope=new JKRuntime.RuntimeScope())GameplayHooks.Prepare(scope);
            using(var s=RoomScene(@"<Gameplay timer='hide' pause='disabled' autoPause='false' closeRequest='confirm'/>
                <Screen number='1'><Player jump='disabled' invert='true'/><Gameplay id='safe' pause='enabled' enabled='false'/></Screen>
                <On event='safe'><Enable target='safe' duration='.1'/></On>")){
                var input=new JumpKing.Player.InputComponent.State{left=true,jump=true};
                GameplayHooks.FilterInput(s,ref input);
                Require(input.right&&!input.left&&!input.jump&&s.Blocks("timer")&&s.Blocks("pause")&&s.Blocks("autoPause"),"gameplay input policy");
                Fire22(s,"safe");Require(!s.Blocks("pause"),"temporary policy");
                s.Tick(.2,.2);Require(s.Blocks("pause"),"policy expiration");
                s.Emergency=true;Require(!s.Blocks("pause"),"emergency release");
                Require(GameplayHooks.Intercept("confirm",false,true)&&!GameplayHooks.Intercept("confirm",true,true)&&!GameplayHooks.Intercept("defer",false,false),"bounded close");
            }
            using(var s=RoomScene(@"<Counter id='a' mode='pingpong' max='2'/><Counter id='b' mode='loop' max='2' scope='Screen'/>
                <On event='step'><Increment target='a'/><Increment target='b'/></On>")){
                for(int i=0;i<3;i++)Fire22(s,"step");
                Require(s.Signals.Read("a.value").Value.X==1&&s.Signals.Read("b.value").Value.X==0,"pingpong and loop");
                Fire22(s,"step");s.Signals.Publish("player.screen",SceneValue.Integer(2),ObservationQuality.Exact);s.Tick(.1,.1);
                Require(s.Signals.Read("b.value").Value.X==0,"screen reset");
            }
            using(var s=RoomScene(@"<Counter id='keys' max='2' unique='true'/><Flag id='power' initial='true'/>
                <Condition id='ready' when='keys.value >= 2 and power.enabled'/>
                <On event='one'><Increment target='keys' value='a'/></On>
                <On event='two'><Increment target='keys' value='b'/></On>
                <Screen number='1'><Text id='label' value='Keys {keys.value:00} / 2' visible='{ready}'/></Screen>
                <StateMachine id='door' initial='closed'><State id='closed'><Transition when='ready' to='open'/></State>
                <State id='open'><Transition after='.2' to='done'/></State><State id='done'/></StateMachine>")){
                Fire22(s,"one");Fire22(s,"one");
                Require(s.Signals.Read("keys.value").Value.X==1,"unique switches");
                Fire22(s,"two");s.Tick(.05,.05);
                Require(s.ReadVariable("door.state").Text=="open"&&s.Properties.Read("label","value").Text=="Keys 02 / 2","state guard and formatted text");
                s.Tick(.3,.3);Require(s.ReadVariable("door.state").Text=="done","timed transition");
            }
            using(var s=RoomScene(@"<Sequence id='code' order='a,b'/><Timer id='delay' duration='.2' startOn='code.completed'/>
                <On event='a'><Submit target='code' value='a'/></On><On event='b'><Submit target='code' value='b'/></On>
                <Counter id='count' max='10'/><OnCompleted target='delay'><Increment target='count'/></OnCompleted>
                <ShuffleBag id='bag' options='red,blue,green'/><On event='draw'><Next target='bag'/></On>")){
                Fire22(s,"a");Fire22(s,"a");Require(s.Signals.Read("code.value").Value.X==0,"wrong sequence resets");
                Fire22(s,"a");Fire22(s,"b");s.Tick(.3,.3);s.Tick(.3,.3);
                Require(s.Signals.Read("count.value").Value.X==1,"timer completes once");
                var colors=new System.Collections.Generic.HashSet<string>();
                for(int i=0;i<3;i++){Fire22(s,"draw");colors.Add(s.Signals.Read("bag.choice").Value.Text);}
                Require(colors.Count==3,"shuffle without replacement");
            }
        }
    }
}
