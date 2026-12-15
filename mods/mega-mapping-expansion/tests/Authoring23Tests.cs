using System;
using System.IO;
using System.Xml.Linq;
using MegaMappingExpansion.Api;
using MegaMappingExpansion.Construction;

namespace MegaMappingExpansion
{
    internal static partial class Tests
    {
        private static void Authoring23Checks()
        {
            using(var s=RoomScene(@"<Assets><Asset id='sheet' path='test.png' columns='4' fps='4'/></Assets>
                <Screen number='2'><Sprite id='fan' asset='sheet' clock='visible'/></Screen>")){
                s.Signals.Publish("player.present",SceneValue.Boolean(true),ObservationQuality.Exact);
                for(int i=0;i<5;i++){s.DrawnTile(1);s.DrawnTile(2);s.ObserveView(1,SceneValue.Vector(240,180));s.Tick(.1,.1);}
                var frame=s.Signals.Read("fan.frame").Value.X;
                Require(frame>0&&s.Signals.Read("screen.current").Value.X==1,"visible neighbor sprite animates independently");
                s.SingleView();s.ObserveView(1,SceneValue.Vector(240,180));s.Tick(.4,.4);
                Require(s.Signals.Read("fan.frame").Value.X==frame,"switching off camera clears stitched coverage");
            }
            using(var s=RoomScene(@"<Screens numbers='1-2'><Object id='switch'><Variable name='on' kind='Boolean' value='true'/>
                <Light id='light{screen}' enabledWhen='self.on'/></Object></Screens>")){
                Require(s.ReadVariable("switch.s2.on").X==1&&s.Components.ContainsKey("light2"),"room-local object state");
            }
            var plan=Routes("<Pool id='rooms' screens='2,3' mode='random' avoidLast='1'/><Exit screen='1' side='top' from='60' to='200' pool='rooms'/><Exit screen='1' side='bottom' pool='rooms'/>");
            var engine=new TransitionEngine(plan,123);
            var exit=plan.Exits[0];
            Require(NativeTransitions.Crossing(exit,new Microsoft.Xna.Framework.Rectangle(101,6,18,26),new Microsoft.Xna.Framework.Vector2(0,-8))&&!NativeTransitions.Crossing(exit,new Microsoft.Xna.Framework.Rectangle(205,6,18,26),new Microsoft.Xna.Framework.Vector2(0,-8)),"vertical crossing segments");
            var pick=engine.PrepareExit(exit,0,2);pick.Commit();var next=engine.PrepareExit(exit,0,2);Require(next.Target!=pick.Target,"portal history");next.Cancel();
            BadRoute(()=>Routes("<Pool id='rooms' screens='2,3'/><Exit screen='1' side='top' to='200' pool='rooms'/><Exit screen='1' side='top' from='100' pool='rooms'/>"),"overlapping top exits");
            using(var s=RoomScene(@"<Timer id='delay' duration='2'/><SavePoint id='snap' include='delay'/>
                <On event='start'><Start target='delay'/><SavePoint target='snap'/></On>
                <On event='stop'><Stop target='delay'/><RestorePoint target='snap'/></On>")){
                Fire22(s,"start");Fire22(s,"stop");Require(s.Signals.Read("delay.active").Value.X==1,"restore timer state");
            }
            using(var s=RoomScene(@"<Assets><Asset id='sheet' path='a.png' columns='4' fps='4'/></Assets>
                <InputAction id='use' key='E'/><Dialogue id='chat' input='use'><Line text='Test'/></Dialogue>
                <Screen number='1'><Character id='host' asset='sheet' face='player' dialogue='chat' input='use' prompt='{use.label}' position='10,10'>
                <Idle frame='0'/><Talk frame='1'/></Character></Screen>")){
                s.Signals.Publish("player.present",SceneValue.Boolean(true),ObservationQuality.Exact);s.Tick(.1,.1);
                s.InjectInput("use",true);s.Tick(.1,.1);s.Tick(.1,.1);
                Require(s.Signals.Read("host.talking").Value.X==1,"character proximity interaction");
            }
            using(var s=RoomScene(@"<Screen number='2'><Clock id='tile' source='visible'/><Clock id='entered' source='gameplay'/></Screen>")){
                s.Signals.Publish("player.present",SceneValue.Boolean(true),ObservationQuality.Exact);
                s.DrawnTile(1);s.DrawnTile(2);s.ObserveView(1,SceneValue.Vector(240,180));s.Tick(.1,.1);
                Require(s.Signals.Read("tile.time").Value.X>0&&s.Signals.Read("entered.time").Value.X==0,"neighbor is visible without player entry");
                s.ObserveView(1,SceneValue.Vector(240,180));s.Tick(.1,.1);
                s.DrawnTile(1);s.ObserveView(1,SceneValue.Vector(240,180));s.Tick(.1,.1);
                Require(s.Signals.Read("tile.time").Value.X==.2,"neighbor freezes on leaving view");
            }
            using(var s=RoomScene(@"<InputAction id='use' key='LeftShift+E' pad='X' hold='.08'/><InputAction id='jumpKey' key='Space'/>
                <InputSequence id='combo' steps='use,jumpKey'/>
                <Quest id='stage'><Stage id='new'/><Stage id='done'/></Quest>
                <Dialogue id='host' input='use' speed='0'>
                  <Line id='intro' text='Key?'><Translation lang='ru' text='Key RU'/>
                    <Choice text='Yes' next='end'><SetState target='stage' value='done'/></Choice>
                    <Choice text='Later' when='use.longHeld'/></Line></Dialogue>
                <On event='start'><Talk target='host'/></On>")){
                s.Remap(XElement.Parse("<Bindings><Bind id='use' key='Q'/></Bindings>"));
                s.InjectInput("use",true);s.Tick(.05,.05);
                Require(s.Signals.Read("use.pressed").Value.X==1&&s.Signals.Read("use.label").Value.Text=="Q","remapped press");
                s.Tick(.05,.05);Require(s.Signals.Read("use.longPress").Value.X==1,"long press");
                s.InjectInput("use",false);s.InjectInput("jumpKey",true);s.Tick(.05,.05);
                Require(s.Signals.Read("use.released").Value.X==1&&s.Signals.Read("combo.pressed").Value.X==1,"release and combo");
                s.Signals.Publish("language.culture",SceneValue.String("ru-RU"),ObservationQuality.Exact);
                Fire22(s,"start");s.Tick(.05,.05);
                Require(s.Signals.Read("host.text").Value.Text=="Key RU\n> Yes","localized dialogue choice");
                s.InjectInput("use",true);s.Tick(.05,.05);s.Tick(.05,.05);
                Require(s.ReadVariable("stage.state").Text=="done"&&s.ReadVariable("host.visits").X==1,"conversation memory and quest");
            }
            using(var s=RoomScene(@"<RoomTemplate id='hotel'><Param name='shade' default='#ffffff'/>
                <Object id='lamp{screen}'><Light id='bulb{screen}' color='${shade}' enabledWhen='player.present' fade='.3'/></Object>
                </RoomTemplate><Screen number='1' template='hotel'/><Screen number='2' template='hotel' shade='#ff0000'/>
                <Screen number='3'><Object id='door'><Variable name='open' kind='Boolean' value='false'/>
                <Button id='push' position='10,10'><OnPress><Set target='self.open' value='true'/></OnPress></Button></Object></Screen>")){
                Require(s.Components.ContainsKey("bulb2")&&s.ReadVariable("door.open").X==0,"template parameters and local variable");
            }
            using(var s=RoomScene(@"<Recipes><Recipe id='coin'><Components><Component id='pose' kind='transform'/>
                <Component id='lamp' kind='light'><Value name='transform' value='@pose'/></Component></Components></Recipe></Recipes>
                <SpawnPool id='coins' recipe='coin' capacity='2' lifetime='.4'><OnContact><SetLocal target='@self' value='3'/></OnContact></SpawnPool>
                <On event='make'><Spawn pool='coins' position='0,0' count='3'/></On>
                <On event='drop'><Destroy target='coins.nearest'/></On>")){
                s.Signals.Publish("player.present",SceneValue.Boolean(true),ObservationQuality.Exact);
                Fire22(s,"make");s.Tick(.05,.05);
                Require(s.Signals.Read("coins.count").Value.X==2&&s.Signals.Read("coins.s1.state").Value.X==3,"pool budget and contact");
                var packet=s.CaptureWorld();var snap=s.Capture();Fire22(s,"drop");Require(s.Signals.Read("coins.count").Value.X==1,"destroy nearest");
                s.Restore(snap);Require(s.Signals.Read("coins.count").Value.X==2,"pool snapshot");
                s.Tick(.5,.5);Require(s.Signals.Read("coins.count").Value.X==0,"pool lifetime");
                s.RestoreWorld(packet);Require(s.Signals.Read("coins.s1.state").Value.X==3&&s.Signals.Read("coins.count").Value.X==2,"pool world packet");
            }
        }
    }
}
