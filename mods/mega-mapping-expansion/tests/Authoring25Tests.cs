using System;
using System.IO;
using System.Linq;
using MegaMappingExpansion.Api;
using MegaMappingExpansion.Construction;

namespace MegaMappingExpansion
{
    internal static partial class Tests
    {
        private static void Authoring25Checks()
        {
            using(var s=RoomScene(@"<Template id='lamp'><Light id='$key' position='$position'/></Template>
                <Global><Use template='lamp' key='sun' position='40,50'/></Global>
                <HUD><Text id='label' value='Hello' anchor='topRight' offset='-10,10'/></HUD>
                <Region id='cave' screens='1-3,6'><Light id='fire'/></Region>
                <ForEach><Data index='1'/><Data index='2'/><Screen number='$index'><Use template='lamp' key='lamp$index' position='5,9'/></Screen></ForEach>")){
                s.Signals.Publish("player.screen",SceneValue.Integer(2),ObservationQuality.Exact);s.Tick(.1,.1);
                Require(s.Properties.Read("sun.pose","screen").X==0&&s.Properties.Read("label.pose","position").X==470&&s.Properties.Read("lamp2.pose","screen").X==2,"scopes and nested templates");
                Require(s.Properties.Read("fire","enabled").X==1,"region shows its lamp");
                s.Signals.Publish("player.screen",SceneValue.Integer(4),ObservationQuality.Exact);s.Tick(.1,.1);
                Require(s.Properties.Read("fire","enabled").X==0,"region hides outside range");
            }
            using(var s=RoomScene(@"<Animation id='rise'><Enter step='.05'><Move from='0,0' to='20,10'/><Frames from='0' to='2'/><Opacity from='0' to='1'/></Enter><Hold seconds='.2'/><Exit reverse='enter'/></Animation>
                <Screen number='1'><Sprite id='bird' src='bird.png' grid='3,1' animation='rise' animationEvent='go'/></Screen>")){
                Fire22(s,"go");s.Tick(.05,.05);s.Tick(.05,.05);s.Tick(.05,.05);
                Require(s.Properties.Read("bird","frame").X==2&&s.Properties.Read("bird.pose","position").X==20,"clip tracks reach the same endpoint");
                for(int i=0;i<10;i++)s.Tick(.05,.05);
                Require(s.Properties.Read("bird","frame").X==0,"clip returns to baseline");
            }
            using(var s=RoomScene(@"<Variables><Variable id='hits' kind='Number' value='0'/></Variables>
                <OnLand id='land' once='attempt' delay='.1' commit='completed'><Increment target='hits' value='1'/></OnLand>
                <OnJump retrigger='queue'><Wait seconds='.1'/><Increment target='hits' value='1'/></OnJump>")){
                Fire22(s,"landed");Require(s.ReadVariable("land.played").X==0,"landing waits before commit");
                for(int i=0;i<4;i++)s.Tick(.05,.05);
                Fire22(s,"landed");Fire22(s,"jump");Fire22(s,"jump");
                for(int i=0;i<12;i++)s.Tick(.05,.05);
                Require(s.ReadVariable("hits").X==3,"one landing and two queued jumps");
            }
            using(var s=RoomScene(@"<Notifications><Style id='hint' duration='.2'/>
                <Notification id='one' style='hint' event='start' text='Hello'/>
                <Notification id='two' style='hint' event='next' text='World'/></Notifications>")){
                Fire22(s,"start");Fire22(s,"next");
                Require(s.Properties.Read("one.material","opacity").X==1&&s.Properties.Read("two.material","opacity").X==0,"notification queue");
                var local=s.Capture();var packet=s.CaptureWorld();
                for(int i=0;i<12;i++)s.Tick(.05,.05);
                s.Restore(local);
                for(int i=0;i<4;i++)s.Tick(.05,.05);
                Require(s.Properties.Read("two.material","opacity").X==1,"local snapshot keeps queue");
                s.RestoreWorld(packet);
                for(int i=0;i<4;i++)s.Tick(.05,.05);
                Require(s.Properties.Read("two.material","opacity").X==1,"next notification starts");
            }
            using(var s=RoomScene(@"<Variables><Variable id='visits' kind='Number' value='0'/></Variables>
                <Region id='forest' screens='1-2'/>
                <OnRegionEnter region='forest'><Increment target='visits' value='1'/></OnRegionEnter>
                <OnRegionExit region='forest'><Increment target='visits' value='10'/></OnRegionExit>
                <OnGrounded screen='2' once='visit'><Increment target='visits' value='100'/></OnGrounded>
                <OnIdle seconds='3'><Emit target='idle'/></OnIdle>
                <OnFall distance='3screens'><Shake strength='4' duration='.3'/></OnFall>
                <OnCharge frames='15'><Emit target='charging'/></OnCharge>
                <OnVisit count='5'><Say text='Hi'/></OnVisit>
                <OnReturn><Notify text='Again'/></OnReturn>
                <OnCollect target='ring'><Emit target='item'/></OnCollect>
                <OnDeath><Emit target='died'/></OnDeath>")){
                s.Signals.Publish("player.present",SceneValue.Boolean(true),ObservationQuality.Exact);
                s.Signals.Publish("player.grounded",SceneValue.Boolean(true),ObservationQuality.Exact);
                foreach(int room in new[]{3,1,2,3,2}){
                    s.Signals.Publish("player.screen",SceneValue.Integer(room),ObservationQuality.Exact);
                    for(int i=0;i<4;i++)s.Tick(.05,.05);
                }
                Require(s.ReadVariable("visits").X==212,"region crossings and grounded visits");
            }
            using(var s=RoomScene(@"<Screen number='1'><Object id='door'>
                <State name='closed'><Light id='red'/></State>
                <State name='open'><Light id='green'/></State>
                <Transition from='closed' to='open' event='key'/></Object></Screen>")){
                s.Signals.Publish("player.screen",SceneValue.Integer(1),ObservationQuality.Exact);
                Fire22(s,"key");s.Tick(.05,.05);
                Require(s.Properties.Read("red","enabled").X==0&&s.Properties.Read("green","enabled").X==1,"object switches visible parts");
            }
        }
    }
}
