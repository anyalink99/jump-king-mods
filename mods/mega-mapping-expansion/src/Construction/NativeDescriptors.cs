using System;
using System.IO;
using System.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal static partial class PrimitiveRegistry
    {
        private static void AddNativeAdapters(ComponentRegistry r)
        {
            r.Add(new ComponentDescriptor("playerControl",SceneStateScope.Attempt,
                T("transform",reference:ReferenceKind.Component),B("hidePlayer",false)));
            r.Add(new ComponentDescriptor("endingPresentation",SceneStateScope.Attempt,
                T("role","main",ReferenceKind.None,"main","nbp","owl"),B("credits",true),B("picture",true),B("statistics",true)));
            r.Add(new ComponentDescriptor("endingActor",SceneStateScope.Attempt,
                T("role","king",ReferenceKind.None,"king","babe","cherub","hanging_babe","crow","gargoyle","bird"),B("visible",true)));
            r.Add(new ComponentDescriptor("media",SceneStateScope.Transient,T("source"),B("active")));
            r.Add(new ComponentDescriptor("intro",SceneStateScope.Attempt,I("order",0,-1024,1024),
                new FieldDescriptor("value",SceneValue.String("")),T("font","menu"),C("color"),
                N("fadeIn",.7,0,60,"seconds"),N("stay",2.5,0,300,"seconds"),N("fadeOut",.7,0,60,"seconds"),B("enabled",true)));
            r.Add(new ComponentDescriptor("mixer",SceneStateScope.Attempt,I("screen",0,0,4096),
                T("ambience"),B("muted"),N("gain",1,0,4),N("pan",0,-1,1),N("pitch",0,-1,1),
                T("filter","off",ReferenceKind.None,"off","lowPass","bandPass","highPass"),N("cutoff",1200,20,20000),N("resonance",1,.667,10),B("bypass")));
            r.Add(new ComponentDescriptor("audio", SceneStateScope.Attempt,
                T("mixer",reference:ReferenceKind.Component),
                T("path"), T("bus", "SFX", ReferenceKind.None, "SFX", "Ambience", "Music"),
                T("transform",reference:ReferenceKind.Component),T("listener","player",ReferenceKind.None,"player","camera"),
                T("spatial","global",ReferenceKind.None,"global","distance","stereo","pan","ambient"),
                I("polyphony",1,1,8),N("pitchVariation",0,0,1),N("volumeVariation",0,0,1),
                T("duckBy",reference:ReferenceKind.Component),N("duckVolume",.4,0,1),N("duckAttack",.08,0,10),N("duckRelease",.4,0,10),
                N("pan",0,-1,1),N("pitch",0,-1,1),N("panStrength",.65,0,1),N("panRange",120,.01,10000,"px"),
                N("innerRadius",0,0,10000,"px"),N("radius",180,.01,10000,"px"),N("minVolume",0,0,1),
                N("smoothing",.06,0,10,"seconds"),B("crossScreen"),T("attenuation","smooth",ReferenceKind.None,"smooth","linear","quadratic","custom"),
                T("curve"),T("occluders",reference:ReferenceKind.Selection),T("exclude",reference:ReferenceKind.Selection),N("occludedVolume",.25,0,1),
                B("playing"), B("loop"), B("restartOnPlay"), N("volume", 1, 0, 1), N("fadeIn", 0, 0, 60, "seconds"), N("fadeOut", 0, 0, 60, "seconds")));
            r.Add(new ComponentDescriptor("appearance",SceneStateScope.Attempt,I("screen",0,0,4096),B("enabled",true),
                T("skin",reference:ReferenceKind.Asset),T("equipment","native"),C("tint"),N("opacity",1,0,1)));
            r.Add(new ComponentDescriptor("npc", SceneStateScope.Attempt,
                I("screen",0,0,4096),T("animation","native",ReferenceKind.None,"native","idle","talk","busy","manual"),B("animate",true),
                N("speed",1,0,32),I("frame",0,0,65535,impact:ResourceImpact.None),
                T("name"),T("facing","native",ReferenceKind.None,"native","left","right","player"), T("voice", reference: ReferenceKind.Component), B("muted"), N("linePause", -1, -1, 60, "seconds"),
                B("forceTalk"),B("interrupt"),B("quoteOverride"),new FieldDescriptor("quote",SceneValue.String("")),V("offset"),C("tint"),N("opacity",1,0,1),B("visible",true),B("textVisible",true)));
            r.Add(new ComponentDescriptor("item", SceneStateScope.Attempt, T("name"),I("screen",0,0,4096),B("visible",true),B("pickupEnabled",true),V("offset"),C("tint")));
            r.Add(new ComponentDescriptor("layer",SceneStateScope.Attempt,I("screen",1,1,4096),
                T("name","background",ReferenceKind.None,"background","midground","foreground"),B("visible",true),
                V("offset"),V("parallax"),C("tint"),N("opacity",1,0,1)));
            r.Add(new ComponentDescriptor("weather",SceneStateScope.Attempt,I("screen",0,0,4096),B("visible",true),N("opacity",1,0,1),B("overrideWind"),N("wind",0,-100,100),B("physics")));
            r.Add(new ComponentDescriptor("hiddenWall", SceneStateScope.Attempt,
                I("screen",0,0,4096),T("mode","native",ReferenceKind.None,"native","automatic","manual","permanentReveal","proximity","conditional"),
                T("revealBy"),T("viewer","shared",ReferenceKind.None,"shared","local"),N("restoreDelay",0,0,600,"seconds"),
                T("closedTexture",reference:ReferenceKind.Asset),T("openTexture",reference:ReferenceKind.Asset),T("collisionMaterial"),B("solid",true),
                B("revealed"),B("frozen"),B("muted"),N("opacity",1,0,1),N("hiddenOpacity",0,0,1),N("radius",80,1,4096,"px"),N("fadeIn",.5,0,60,"seconds"),N("fadeOut",.5,0,60,"seconds"),
                T("texture"), V("position",impact:ResourceImpact.Structural), new FieldDescriptor("matchPosition",SceneValue.Boolean(false),impact:ResourceImpact.Structural)));
            var propFields=SceneryFields(I("index",0,0,65535),B("all"),
                T("layer","native",ReferenceKind.None,"native","background","midground","world","surface","foreground","composite","behindPlayer","abovePlayer","behindProps","aboveProps"),Z(),T("type"),I("screen",1,1,4096),V("position",impact:ResourceImpact.Structural),B("matchPosition"),V("offset"),V("scale",1,1,"ratio"),N("rotation"),B("flipX"),B("flipY"),
                C("tint"),N("opacity",1,0,1),B("visible",true),N("frame",0,0,65535,"frame"),B("playing",true),
                T("playback","loop",ReferenceKind.None,"loop","once","pingpong","manual"),N("speed",1,0,100),B("reverse"),N("delay",0,0,86400,"seconds"),
                T("clock","gameplay",ReferenceKind.None,"gameplay","presentation","screen","visible"),T("startOn","load",ReferenceKind.None,"load","screenEnter","firstEnter","event"),T("onExit","continue",ReferenceKind.None,"continue","freeze","reset"),
                B("flipNative",true));
            r.Add(new ComponentDescriptor("prop",SceneStateScope.Attempt,propFields));
            // scrolling layers use a texture and one cross-axis coordinate instead of a prop type and XY
            var scrollFields=new[]{I("screen",1,1,4096),T("texture"),B("visible",true),N("scrollSpeed",1,-100,100),
                N("animationSpeed",1,0,100),B("paused"),B("scrollPaused"),B("resetScroll"),I("position",0,int.MinValue,int.MaxValue)};
            r.Add(new ComponentDescriptor("scrollingImage",SceneStateScope.Attempt,scrollFields.Concat(
                propFields.Where(f=>f.Name!="type"&&f.Name!="position"&&f.Name!="screen"&&f.Name!="visible")).ToArray()));
            r.Add(new ComponentDescriptor("camera", SceneStateScope.Attempt,
                I("screen", 1, 1, 4096), V("position", 240, 180), B("active"),
                V("minCenter",-100000,-100000),V("maxCenter",100000,100000),B("trackPlayer"),
                T("transition", "cut", ReferenceKind.None, "cut", "smooth"), N("duration", 1, 0, 60, "seconds"),
                N("returnDuration", .5, 0, 60, "seconds"), I("priority", 0, -1000, 1000),
                T("fallback", "cut", ReferenceKind.None, "cut", "error")));
            r.Add(new ComponentDescriptor("ending", SceneStateScope.Attempt,
                T("role", "main", ReferenceKind.None, "main", "nbp", "owl"),
                T("mode", "replace", ReferenceKind.None, "replace", "and", "or"), B("condition"),
                I("screen",0,0,4096),V("position"),new FieldDescriptor("size",SceneValue.Vector(0,0),0,1000000,"px"),B("requireGrounded",true)));
            r.Add(new ComponentDescriptor("result",SceneStateScope.Attempt,T("page","RESULTS"),
                T("role","any",ReferenceKind.None,"any","main","nbp","owl"),I("order",0,-1024,1024),
                new FieldDescriptor("label",SceneValue.String("")),new FieldDescriptor("value",SceneValue.String("")),C("color"),new FieldDescriptor("background",SceneValue.Color(0,0,0,1)),B("enabled",true)));
        }
    }

    internal static class NativeDescriptors
    {
        internal static void Declare(SceneProgram scene)
        {
            foreach (var component in scene.Components.Values)
            {
                string id=component.Id;
                switch(component.Descriptor.Kind)
                {
                    case "playerControl":
                        Signal(scene,id,"captured",SceneValue.Boolean(false));
                        Signal(scene,id,"entryVelocity",SceneValue.Vector(0,0),"px/s");break;
                    case "npc":
                        Signal(scene,id,"running",SceneValue.Boolean(true));
                        Signal(scene,id,"animationTime",SceneValue.Number(0),"seconds");
                        Signal(scene,id,"present",SceneValue.Boolean(false));
                        Signal(scene,id,"talking",SceneValue.Boolean(false));
                        Signal(scene,id,"line",SceneValue.String(""));
                        Signal(scene,id,"revealed",SceneValue.Integer(0));
                        Signal(scene,id,"position",SceneValue.Vector(0,0),"px");
                        Signal(scene,id,"screen",SceneValue.Integer(1),"screen");break;
                    case "item":
                        Signal(scene,id,"count",SceneValue.Integer(0));
                        Signal(scene,id,"owned",SceneValue.Boolean(false));
                        Signal(scene,id,"equipped",SceneValue.Boolean(false));break;
                    case "hiddenWall":Signal(scene,id,"hold",SceneValue.Number(0));Signal(scene,id,"touching",SceneValue.Boolean(false));Signal(scene,id,"alpha",SceneValue.Number(1));Signal(scene,id,"opened",SceneValue.Boolean(false));break;
                    case "prop":Signal(scene,id,"position",SceneValue.Vector(0,0),"px");Signal(scene,id,"screen",SceneValue.Integer(1),"screen");break;
                    case "audio":Signal(scene,id,"audible",SceneValue.Boolean(false));Signal(scene,id,"gain",SceneValue.Number(0));Signal(scene,id,"balance",SceneValue.Number(0));break;
                    case "camera":Signal(scene,id,"selected",SceneValue.Boolean(false));break;
                    case "text":
                        Signal(scene,id,"revealed",SceneValue.Integer(0));Signal(scene,id,"complete",SceneValue.Boolean(false));
                        Signal(scene,id,"content",SceneValue.String(""));break;
                }
            }
        }
        private static void Signal(SceneProgram scene,string id,string name,SceneValue value,string units="")
        { scene.Signals.Declare(new SignalDescriptor(id+"."+name,value.Kind,units,true),value); }
        internal static void Validate(SceneProgram scene)
        {
            NativeResults.Validate(scene);NativeNarrativeText.Validate(scene);
            foreach(string kind in new[]{"audio","camera","npc","item","hiddenWall","scrollingImage"})
                if(scene.Components.Values.Count(c=>c.Descriptor.Kind==kind)>64)throw new InvalidDataException("At most 64 "+kind+" components are supported per scene");
            var endings=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            var presentations=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            var actors=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            foreach(var component in scene.Components.Values)
            {
                string id=component.Id,kind=component.Descriptor.Kind;
                if(kind=="endingPresentation"&&!presentations.Add(scene.Properties.Read(id,"role").Text))throw new InvalidDataException("Only one presentation may own an ending role");
                if(kind=="endingActor"&&!actors.Add(scene.Properties.Read(id,"role").Text))throw new InvalidDataException("Only one presentation may own an actor role");
                if(kind=="media"&&string.IsNullOrWhiteSpace(scene.Properties.Read(id,"source").Text))throw new InvalidDataException(id+": media requires a source key");
                if(kind=="material"&&scene.Properties.Read(id,"source").Text!=""&&scene.Properties.Read(id,"capture").Text!="")throw new InvalidDataException(id+": material cannot use both a media source and a capture");
                if(kind=="audio"){
                    scene.Selection(id,"occluders");
                    if(scene.Properties.Read(id,"attenuation").Text=="custom")GraphInstruction.ParseCurve(scene.Properties.Read(id,"curve").Text);
                    string mixer=scene.Properties.Read(id,"mixer").Text;
                    if(mixer!=""&&scene.Components[mixer].Descriptor.Kind!="mixer")throw new InvalidDataException(id+": mixer must reference a mixer component");
                }
                if(kind=="camera"){
                    var min=scene.Properties.Read(id,"minCenter");var max=scene.Properties.Read(id,"maxCenter");
                    if(min.X>max.X||min.Y>max.Y)throw new InvalidDataException(id+": inverted camera bounds");
                }
                if(kind=="prop"||kind=="scrollingImage"||kind=="sprite"){
                    string rect=scene.Properties.Read(id,"clipRect").Text,clip=scene.Properties.Read(id,"clip").Text;
                    if(rect!="")NativeRenderer.ClipRect(rect);
                    if(clip!="")GeometryMath.Triangulate(GeometryMath.Points(clip));
                }
                if(kind=="capture"||kind=="light")scene.Selection(id,kind=="capture"?"selection":"occluders");
                if(kind=="capture")
                {
                    bool hold=scene.Properties.Read(id,"mode").Text=="hold";
                    if(hold&&string.IsNullOrWhiteSpace(scene.Properties.Read(id,"selection").Text))throw new InvalidDataException(id+": hold captures require an explicit selection");
                    if(!hold&&scene.Properties.Read(id,"onVictory").X!=0)throw new InvalidDataException(id+": onVictory requires hold mode");
                }
                if(kind=="npc"||kind=="item")
                    if(string.IsNullOrWhiteSpace(scene.Properties.Read(id,"name").Text))throw new InvalidDataException(id+": a native name is required");
                if(kind=="npc")
                {
                    string voice=scene.Properties.Read(id,"voice").Text;
                    if(voice!=""&&scene.Components[voice].Descriptor.Kind!="audio")throw new InvalidDataException(id+": voice must reference an audio component");
                }
                if(kind=="hiddenWall")NativeControllers.WallSource(scene,id);
                if((kind=="hiddenWall"||kind=="scrollingImage")&&string.IsNullOrWhiteSpace(scene.Properties.Read(id,"texture").Text))throw new InvalidDataException(id+": texture is required");
                if(kind=="audio")
                {
                    if(scene.Properties.Read(id,"spatial").Text!="global"&&(scene.Properties.Read(id,"transform").Text==""||scene.Properties.Read(id,"innerRadius").X>=scene.Properties.Read(id,"radius").X))throw new InvalidDataException(id+": spatial sound needs a transform and innerRadius < radius");
                    string duck=scene.Properties.Read(id,"duckBy").Text;
                    if(duck!=""&&(duck==id||scene.Components[duck].Descriptor.Kind!="audio"))throw new InvalidDataException(id+": duckBy requires a different audio source");
                    string path=scene.Properties.Read(id,"path").Text;
                    if(string.IsNullOrWhiteSpace(path)||!(path.EndsWith(".wav",StringComparison.OrdinalIgnoreCase)||path.EndsWith(".xnb",StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException(id+": audio path must name a map-relative .wav or .xnb sound");
                }
                if(kind=="ending"&&!endings.Add(scene.Properties.Read(id,"role").Text))throw new InvalidDataException("Only one condition adapter may own an ending role");
                if(kind=="ending")
                {
                    var size=scene.Properties.Read(id,"size");
                    if((size.X!=0||size.Y!=0)&&(size.X<1||size.Y<1))throw new InvalidDataException(id+": ending area needs dimensions of at least one pixel, or 0,0 to omit it");
                }
            }
        }
    }
}
