using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class PlacementCompiler
    {
        private static readonly Dictionary<string,XElement> Defaults=DefaultPlacements();
        private static Dictionary<string,XElement> DefaultPlacements()
        {
            var result=new Dictionary<string,XElement>(StringComparer.Ordinal);
            var library=XElement.Parse(@"<Presets>
<Light id='wall-lamp' color='#fff9a6' intensity='.22' radius='45' pulse='.015' period='4' occluders='actor:player'/>
<Light id='ceiling-lamp' color='#fffce1' direction='90' sourceWidth='32' cone='38' radius='122' intensity='.64' occluders='actor:player' shadowSoftness='.25' edgeSoftness='0'/>
<Flashlight id='player-flashlight' amount='.95' playerAmount='.95' radius='146' cone='52' softness='.25'/>
<Light id='flickering-light' color='#ffac46' radius='34' flicker='.28' flickerRate='12'/>
<Light id='player-shadow' occluders='actor:player' shadowSoftness='.15'/>
<Mirror id='wall-mirror' offset='5,-6' opacity='.62' color='#cbe8ee'/>
<Water id='water-surface' ripple='1.45' perspective='.045' depthFade='.62' projection='0,.41'/>
<Puddle id='puddle' color='#abbcce' opacity='.35' ripple='.3'/>
<Sound id='spatial-audio' spatial='stereo' playing='true' loop='true' radius='190' innerRadius='22' panStrength='.6' fadeIn='.3' fadeOut='.45'/>
<AudioZone id='audio-zone' size='128,80' fadeIn='.45' fadeOut='.65'/>
<Prop id='animated-prop' playback='loop' startOn='screenEnter'/>
<Prop id='play-on-entry' startOn='screenEnter' onExit='reset' playback='once'/>
<Proximity id='proximity-fade' near='20' far='100' from='1' to='0'/>
<Text id='screen-caption' layer='foreground' width='360' align='center'/>
<View id='camera-shake' shake='2' shakeRate='18' zoom='1.02'/>
<Emitter id='ambient-fog' shape='box' area='480,100' velocity='9,-1' spread='3,1' lifetime='12' rate='3' size='2'/>
<Emitter id='floating-dust' shape='box' area='460,210' velocity='2,-3' spread='3,3' lifetime='7' rate='6'/>
<Emitter id='fireflies' shape='box' area='250,90' velocity='0,-6' spread='12,6' lifetime='7' rate='3'/>
<View id='lightning' flash='.5' flashColor='#e0eaff' bloom='.32' threshold='.74'/>
<Emitter id='player-trail' follow='actor:player.feet' lifetime='.45' rate='26' velocity='0,-6'/>
<Interactable id='interactive-door' input='up' radius='24' prompt='Open'/>
<SurfaceSound id='footstep-sounds' on='step' pitchVariation='.08' volumeVariation='.16'/>
<Oscillate id='moving-elevator' amplitude='0,48' period='5' clock='Gameplay'/>
<Emitter id='surface-rain' shape='line' area='480,0' velocity='-20,220' lifetime='1.8' rate='94' landOn='collision:*' impact='splash'/>
<Emitter id='surface-snow' shape='line' area='480,0' velocity='8,36' lifetime='11' rate='16' spread='8,4' landOn='collision:*' impact='settle'/>
</Presets>");
            foreach(var entry in library.Elements()){
                string key=Take(entry,"id");
                result.Add(key,entry);
            }
            return result;
        }
    }
}
