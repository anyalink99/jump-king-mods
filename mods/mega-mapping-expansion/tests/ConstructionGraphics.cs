using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows.Forms;
using JumpKing;
using JumpKing.Level;
using JumpKing.Level.Data;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MegaMappingExpansion.Construction;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion
{
    internal static class ConstructionGraphics
    {
        private const BindingFlags All=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        private static void WallChecks(Game1 game,GraphicsDevice device,RenderTarget2D target,string root)
        {
            var total=typeof(LevelManager).GetField("_total_screens",All);
            var prior=total.GetValue(null);var props=game.contentManager.props;
            try{
                total.SetValue(null,1);game.contentManager.props=new JKContentManager.Props();
                game.contentManager.props.RaymanScreens=new System.Collections.Generic.Dictionary<string,JumpKing.Props.RaymanWall.RaymanCollection>{
                    {"hidden_wall1",new JumpKing.Props.RaymanWall.RaymanCollection{walls=new[]{new JumpKing.Props.RaymanWall.RaymanData{texture_name="secret",Position=new Microsoft.Xna.Framework.Point(10,10)}}}}};
                var xml=System.Xml.Linq.XDocument.Parse(@"<MappingSettings version='1'>
                    <Assets><Asset id='open' path='stamp.png'/></Assets>
                    <Screen number='1'><Light id='lamp' position='14,14' radius='30' cone='60'/>
                        <Wall id='door' texture='secret' revealBy='light:lamp' fadeIn='.1' restoreDelay='.2' fadeOut='.2' openTexture='open'/>
                    </Screen></MappingSettings>");
                using(var scene=new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Compile(xml)))
                using(var renderer=new NativeRenderer(scene,device,root))
                using(var pool=new NativeSoundPool())
                using(var c=new NativeControllers(scene,root,pool))
                using(var closed=new Texture2D(device,9,9)){
                    closed.SetData(Enumerable.Repeat(Color.Blue,81).ToArray());
                    var type=c.GetType();
                    var sprites=(System.Collections.Generic.Dictionary<string,Sprite>)type.GetField("wallSprites",All).GetValue(c);
                    sprites.Add("door",Sprite.CreateSprite(closed));
                    type.GetMethod("PrepareWalls",All).Invoke(c,null);
                    var pixels=new Color[480*360];
                    Action<double> draw=dt=>{
                        type.GetMethod("TickScenery",All).Invoke(c,new object[]{dt,true,false});
                        device.SetRenderTarget(target);device.Clear(Color.Black);game.StartBatch();
                        type.GetMethod("DrawWall",All).Invoke(c,new object[]{"door"});game.EndBatch();target.GetData(pixels);
                    };
                    draw(.1);var edge=pixels[14*480+17];
                    Check(edge.R>120&&edge.B>120&&pixels[14*480+11]==Color.Blue,"Wall fades only in the cone");
                    draw(.1);Check(pixels[14*480+17]==Color.Yellow,"The revealed wall uses its second texture");
                    scene.Properties.Set(new PropertyContribution{Owner="test",Id="switch",Mode="set",Target="lamp/enabled",Value=SceneValue.Boolean(false)});
                    scene.Properties.Compose();draw(.1);Check(pixels[14*480+17]==Color.Yellow,"Wall holds after the lamp goes out");
                    draw(.11);Check(pixels[14*480+17]==Color.Blue,"The native texture returns after the delay");
                }
            }finally{total.SetValue(null,prior);game.contentManager.props=props;}
        }
        private static void ScrollingChecks(Game1 game,GraphicsDevice device,RenderTarget2D target,string root)
        {
            var screens=typeof(LevelManager).GetField("m_screens",All);
            var saved=screens.GetValue(null);var textures=game.contentManager.ScrollingBackgrounds;
            var current=typeof(NativeScene).GetProperty("Current",All);var previous=NativeScene.Current;
            using(var column=new Texture2D(device,8,360))
            using(var strip=new Texture2D(device,480,16)){
                try{
                    strip.SetData(Enumerable.Range(0,480*16).Select(i=>i<480*8?Color.Red:Color.Lime).ToArray());
                    column.SetData(Enumerable.Repeat(Color.Blue,8*360).ToArray());
                    game.contentManager.ScrollingBackgrounds=new System.Collections.Generic.Dictionary<string,Texture2D>{{"strip",strip},{"falls",column}};
                    var animation=new ScrollingBGdata.LayerAnimation{sheet_cells=new Point(1,2),fps=4};
                    var bg=new ScrollingBackground(new ScrollingBGdata{scroll_speed=20,layers=new[]{
                        new ScrollingBGdata.Layer{texture="strip",position=100,animation=animation,scroll_multiplier=1},
                        new ScrollingBGdata.Layer{texture="strip",position=150,animation=animation,scroll_multiplier=2},
                        new ScrollingBGdata.Layer{texture="falls",position=300,scroll_multiplier=1,direction=LayerDirection.Vertical,layer_mode=LayerMode.Foreground}}});
                    var level=(LevelScreen)FormatterServices.GetUninitializedObject(typeof(LevelScreen));
                    var field=typeof(LevelScreen).GetField("m_graphics",All);
                    var graphics=Activator.CreateInstance(field.FieldType);
                    field.FieldType.GetField("scrolling_background",All).SetValue(graphics,bg);
                    field.SetValue(level,graphics);screens.SetValue(null,new[]{level});
                    var xml=System.Xml.Linq.XDocument.Parse(@"<MappingSettings version='1'><Assets><Asset id='dot' path='stamp.png'/></Assets><Screen number='1'>
                        <Sprite id='halo' asset='dot' position='10,10' ignoreDarkness='true' clipRect='1,0,6,9' clip='0,0;9,0;0,9' tint='#ff8000' opacity='.5' blend='screen'/>
                        <ScrollingImage id='sky' texture='strip' index='1' startOn='screenEnter' playback='once' resetScroll='true'/>
                        <ScrollingImage id='mist' texture='strip' index='2' layer='foreground' animationSpeed='0'/>
                        <ScrollingImage texture='falls' scrollSpeed='-1'/>
                        <Light id='cursor' follow='scroll:sky' enabled='false'/>
                    </Screen></MappingSettings>");
                    using(var s=new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Compile(xml)))
                    using(var renderer=new NativeRenderer(s,device,root))
                    using(var pool=new NativeSoundPool())
                    using(var controllers=new NativeControllers(s,root,pool))
                    using(var scope=new JKRuntime.RuntimeScope()){
                        var active=(NativeScene)FormatterServices.GetUninitializedObject(typeof(NativeScene));
                        typeof(NativeScene).GetField("Controllers",All).SetValue(active,controllers);
                        controllers.Activate(scope);
                        s.Signals.Publish("player.present",SceneValue.Boolean(true),ObservationQuality.Exact);
                        s.Tick(.1,.1);renderer.Tick();
                        var native=new Color[480*360];var pixels=new Color[native.Length];
                        device.SetRenderTarget(target);device.Clear(Color.Black);
                        game.StartBatch();bg.DrawBackground();game.EndBatch();target.GetData(native);
                        current.SetValue(null,active,null);
                        device.Clear(Color.Black);game.StartBatch();bg.DrawBackground();game.EndBatch();target.GetData(pixels);
                        Check(pixels.Take(120*480).SequenceEqual(native.Take(120*480))&&pixels.Contains(Color.Red)&&
                            !pixels.Skip(120*480).Contains(Color.Red)&&native.Skip(120*480).Contains(Color.Red),"Native scrolling coordinates and no duplicate foreground copy");
                        s.Tick(.3,.3);renderer.Tick();
                        device.Clear(Color.Black);game.StartBatch();bg.DrawBackground();renderer.DrawLayer("foreground",1);game.EndBatch();target.GetData(pixels);
                        var anchor=s.ObservationPoses.Resolve("cursor.pose");
                        Check(anchor.Visible&&anchor.X==246&&anchor.Y==96,"Follow a scrolling center across the native seam");
                        Check(pixels.Count(p=>p==Color.Lime)==480*8&&pixels.Count(p=>p==Color.Red)==480*8&&
                            Math.Abs(s.Signals.Read("sky.scrollOffset").Value.X-6)<.001&&Math.Abs(s.Signals.Read("mist.scrollOffset").Value.X-16)<.001,
                            "Native scrolling FPS, two independent multipliers, full-width wrap and foreground placement");
                        device.Clear(Color.Black);game.StartBatch();bg.DrawForeground();game.EndBatch();target.GetData(pixels);
                        Check(pixels.Count(p=>p==Color.Blue)==8*360&&pixels[299]==Color.Blue&&pixels[359*480+292]==Color.Blue,
                            "A vertical native foreground wraps across both edges with negative travel");
                        device.Clear(Color.Blue);game.StartBatch();renderer.DrawLayer("afterDarkness",1);game.EndBatch();target.GetData(pixels);
                        var dot=pixels[11*480+12];
                        Check(dot.R>120&&dot.R<130&&dot.G>60&&dot.G<70&&dot.B==255&&pixels[11*480+10]==Color.Blue&&pixels[18*480+16]==Color.Blue,
                            "Late sprite layer, rectangle, polygon, screen blend, tint and opacity");
                    }
                }finally{
                    current.SetValue(null,previous,null);screens.SetValue(null,saved);
                    game.contentManager.ScrollingBackgrounds=textures;device.SetRenderTarget(null);
                }
            }
        }
        private static void OutfitChecks(Game1 game,GraphicsDevice device,string root)
        {
            GC.KeepAlive(typeof(HarmonyLib.Harmony));
            var skins=typeof(Game1).Assembly.GetType("JumpKing.Player.Skins.SkinManager").GetField("m_king_sprites",All);
            var prior=skins.GetValue(null);var oldPlayer=game.contentManager.playerSprites;
            var oldNpc=game.contentManager.oldMan;
            var stock=JKContentManager.PlayerTexture;
            try{
                using(var sheet=new Texture2D(device,512,512))
                using(var custom=new Texture2D(device,512,512))
                using(var crown=new Texture2D(device,512,512)){
                    JKContentManager.PlayerTexture=sheet;
                    game.contentManager.playerSprites=new JKContentManager.PlayerSprites{_CurrentSprites=new JumpKing.JKMemory.LayeredKingSprites(sheet)};
                    var gear=new System.Collections.Generic.Dictionary<JumpKing.MiscEntities.WorldItems.Items,JumpKing.JKMemory.KingSprites>();
                    gear.Add(JumpKing.MiscEntities.WorldItems.Items.Crown,new JumpKing.JKMemory.KingSprites(crown));
                    skins.SetValue(null,gear);
                    var library=game.contentManager.oldMan=new JKContentManager.OldMan();
                    var field=library.GetType().GetField("_settings",All);
                    var dataType=field.FieldType.GetGenericArguments()[1];
                    var table=(System.Collections.IDictionary)Activator.CreateInstance(field.FieldType);
                    field.SetValue(library,table);
                    var record=FormatterServices.GetUninitializedObject(dataType);
                    var settings=new JumpKing.MiscEntities.OldMan.OldManSettings{name="Guide",home_screen=1};
                    var frames=new[]{game.contentManager.playerSprites.idle,game.contentManager.playerSprites.jump_up};
                    dataType.GetField("settings",All).SetValue(record,settings);
                    dataType.GetField("all_sprites",All).SetValue(record,frames);table.Add("Guide",record);
                    var xml=System.Xml.Linq.XDocument.Parse(@"<MappingSettings version='1'>
                      <Assets><Asset id='skin' path='test.png'/></Assets>
                      <Screen number='1'><Npc id='guide' animation='manual' name='Guide' frame='1'/>
                      <Weather visible='false' overrideWind='true' wind='.012' physics='true'/>
                      <Appearance id='outfit' skin='skin' equipment='Crown' tint='#ff8080'/></Screen>
                      <Rules><Rule id='pause' event='screen.enter'><Action op='pause' target='guide'/></Rule></Rules>
                    </MappingSettings>");
                    using(var scene=new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Compile(xml))){
                    scene.Sensors.Images=new System.Collections.Generic.Dictionary<string,PreparedBitmap>{
                        {"skin",new PreparedBitmap(new AssetData{Id="skin",Path="test.png",Columns=1,Rows=1},custom)}};
                    using(var pool=new NativeSoundPool())using(var controller=new NativeControllers(scene,root,pool)){
                        scene.Signals.Publish("player.present",SceneValue.Boolean(true),ObservationQuality.Exact);scene.Tick(.05,.05);
                        var type=typeof(NativeControllers);
                        var current=typeof(NativeScene).GetProperty("Current",All);
                        var previous=NativeScene.Current;
                        try{
                            var active=(NativeScene)FormatterServices.GetUninitializedObject(typeof(NativeScene));
                            typeof(NativeScene).GetField("Controllers",All).SetValue(active,controller);
                            current.SetValue(null,active,null);
                            var args=new object[]{.005f};
                            type.GetMethod("ApplyWind",All).Invoke(null,args);
                            Check(!NativeControllers.ShowWeather()&&Math.Abs((float)args[0]-.012)<.00001&&
                                Math.Abs(NativeControllers.ParticleWind(1,0)-.012)<.00001&&NativeControllers.ParticleWind(2,.005)==.005,
                                "Weather controls stay on the selected screen and apply the requested wind");
                        }finally{current.SetValue(null,previous,null);}
                        type.GetMethod("RebuildOutfits",All).Invoke(controller,null);
                        var draw=type.GetMethod("PresentOutfit",All);
                        var live=game.contentManager.playerSprites;
                        var before=JKRuntime.Presentation.PlayerAppearance.Layers(live.idle);
                        var pose=(Sprite)draw.Invoke(controller,new object[]{live.idle});
                        var layers=JKRuntime.Presentation.PlayerAppearance.Layers(pose);
                        Check(layers.Length==2&&layers[0].texture==custom&&layers[1].texture==crown&&layers[0].GetColor().G==128&&
                            JKRuntime.Presentation.PlayerAppearance.Layers(live.idle).SequenceEqual(before),"Outfit changes a copy of the active King pose");
                        var npcs=(System.Collections.IDictionary)type.GetField("npcs",All).GetValue(controller);
                        var shown=(Sprite)type.GetMethod("NpcPose",All).Invoke(controller,new object[]{npcs["Guide"],live.idle});
                        Check(shown==frames[1]&&scene.Signals.Read("guide.running").Value.X==0,"Native NPC manual pose and command clock");
                    }
                    }
                }
            }finally{skins.SetValue(null,prior);game.contentManager.playerSprites=oldPlayer;game.contentManager.oldMan=oldNpc;JKContentManager.PlayerTexture=stock;}
        }
        private sealed class DeviceService:IGraphicsDeviceService
        {
            public GraphicsDevice GraphicsDevice{get;set;}
            public event EventHandler<EventArgs> DeviceCreated{add{}remove{}}
            public event EventHandler<EventArgs> DeviceDisposing{add{}remove{}}
            public event EventHandler<EventArgs> DeviceReset{add{}remove{}}
            public event EventHandler<EventArgs> DeviceResetting{add{}remove{}}
        }
        private static void Check(bool condition,string message){if(!condition)throw new Exception(message);Console.WriteLine("PASS: "+message);}
        private static int Main(string[] args)
        {
            try{Run(Path.GetFullPath(args[0]),args[1],args[2],args.Length>3?args[3]:null);return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}
        }
        private static void Run(string root,string gameDir,string exampleDir,string platformLab)
        {
            Directory.CreateDirectory(root);
            using(var image=new System.Drawing.Bitmap(64,32))
            {
                for(int y=0;y<32;y++)for(int x=0;x<64;x++)image.SetPixel(x,y,x<32?System.Drawing.Color.FromArgb(255,48,196,128):System.Drawing.Color.FromArgb(255,220,80,64));
                image.Save(Path.Combine(root,"surface.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            using(var image=new System.Drawing.Bitmap(9,9))
            {for(int y=0;y<9;y++)for(int x=0;x<9;x++)image.SetPixel(x,y,System.Drawing.Color.Yellow);image.Save(Path.Combine(root,"stamp.png"),System.Drawing.Imaging.ImageFormat.Png);}
            using(var image=new System.Drawing.Bitmap(480,360))
            {for(int y=100;y<109;y++)for(int x=100;x<=y;x++)image.SetPixel(x,y,System.Drawing.Color.FromArgb(255,32,180,80));image.Save(Path.Combine(root,"mask.png"),System.Drawing.Imaging.ImageFormat.Png);}
            using(var image=new System.Drawing.Bitmap(2,1))
            {image.SetPixel(0,0,System.Drawing.Color.White);image.Save(Path.Combine(root,"window.png"),System.Drawing.Imaging.ImageFormat.Png);}
            using(var window=new Form{ShowInTaskbar=false})
            using(var device=new GraphicsDevice(GraphicsAdapter.DefaultAdapter,GraphicsProfile.HiDef,new PresentationParameters{DeviceWindowHandle=window.Handle,BackBufferWidth=480,BackBufferHeight=360}))
            using(var target=new RenderTarget2D(device,480,360))
            using(var white=new Texture2D(device,1,1))
            using(var glyph=new Texture2D(device,9,9))
            using(var batch=new SpriteBatch(device))
            {
                var services=new GameServiceContainer();services.AddService(typeof(IGraphicsDeviceService),new DeviceService{GraphicsDevice=device});
                var game=(Game1)FormatterServices.GetUninitializedObject(typeof(Game1));typeof(Game1).GetField("_instance",All).SetValue(null,game);typeof(Game).GetField("_services",All).SetValue(game,services);
                foreach(var field in typeof(Game).GetFields(All).Where(f=>f.FieldType==typeof(IGraphicsDeviceService)))field.SetValue(game,services.GetService(typeof(IGraphicsDeviceService)));
                game.contentManager=new JKContentManager();Game1.spriteBatch=batch;
                PlatformGraphics.Run(device,target,root);
                NativeAdapterGraphics.Run(game,root,gameDir,exampleDir);
                OutfitChecks(game,device,root);
                glyph.SetData(Enumerable.Repeat(Color.White,81).ToArray());game.contentManager.font=new JKContentManager.Font{MenuFont=new SpriteFont(glyph,new System.Collections.Generic.List<Rectangle>{new Rectangle(0,0,9,9)},new System.Collections.Generic.List<Rectangle>{new Rectangle(0,0,9,9)},new System.Collections.Generic.List<char>{'X'},9,0,new System.Collections.Generic.List<Vector3>{new Vector3(0,9,0)},'X')};
                var pixel=(PixelTexture)FormatterServices.GetUninitializedObject(typeof(PixelTexture));GC.SuppressFinalize(pixel);white.SetData(new[]{Color.White});typeof(PixelTexture).GetField("_texture",All).SetValue(pixel,white);game.contentManager.Pixel=pixel;
                NativeResultGraphics.Run(game,device,target,root,gameDir);
                ScrollingChecks(game,device,target,root);
                WallChecks(game,device,target,root);
                if(!string.IsNullOrWhiteSpace(platformLab))PlatformGraphics.Lab(device,target,root,platformLab,gameDir);
                var early=System.Xml.Linq.XDocument.Parse("<MappingSettings version='1'><Components><Component id='lamp' kind='light'/><Component id='caption' kind='text'><Value name='value' value='X'/></Component></Components></MappingSettings>");
                var readyFont=game.contentManager.font.MenuFont;game.contentManager.Pixel=null;game.contentManager.font.MenuFont=null;
                try
                {
                    using(var scene=new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Compile(early)))
                    using(var renderer=new NativeRenderer(scene,device,root))renderer.Prime();
                    Check(true,"Graphics preparation needs no native Pixel or menu font before IntroState");
                }
                finally{game.contentManager.Pixel=pixel;game.contentManager.font.MenuFont=readyFont;}
                var xml=System.Xml.Linq.XDocument.Parse("<MappingSettings version='1'><Assets><Asset id='surface' path='surface.png'/><Asset id='stamp' path='stamp.png'/><Asset id='mask' path='mask.png'/></Assets><Components><Component id='mark' kind='stamp'><Value name='asset' value='stamp'/><Value name='mask' value='mask'/></Component></Components><Instances><Instance id='orb' recipe='planet'><Arg name='surface' value='surface'/><Arg name='size' value='160,160'/><Arg name='rate' value='0.5'/></Instance></Instances></MappingSettings>");
                using(var scene=new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Compile(xml)))
                using(var renderer=new NativeRenderer(scene,device,root))
                {
                    device.SetRenderTarget(target);device.Clear(new Color(8,12,24));renderer.Prime();
                    var preparedPixels=new Color[480*360];target.GetData(preparedPixels);
                    Check(scene.GameplayTime==0&&scene.PresentationTime==0,"Graphics preparation doesn't advance scene clocks");
                    Check(device.GetRenderTargets().Length==1&&ReferenceEquals(device.GetRenderTargets()[0].RenderTarget,target)&&preparedPixels.All(p=>p==new Color(8,12,24)),"Graphics preparation preserves the borrowed target and its pixels");
                    device.SetRenderTarget(target);device.Clear(new Color(8,12,24));scene.Tick(.01,.01);renderer.Tick();game.StartBatch();renderer.DrawLayer("background",1);game.EndBatch();
                    var pixels=new Color[480*360];target.GetData(pixels);
                    Check(pixels[180*480+240]!=new Color(8,12,24),"PNG material renders through a general spherical mesh projection");
                    Check(pixels[20*480+20]==new Color(8,12,24),"Projection leaves the area outside its geometry intact");
                    Color before=pixels[180*480+240];using(var file=File.Create(Path.Combine(root,"projection-before.png")))target.SaveAsPng(file,480,360);
                    scene.Tick(1,1);renderer.Tick();device.Clear(new Color(8,12,24));game.StartBatch();renderer.DrawLayer("background",1);game.EndBatch();target.GetData(pixels);
                    Check(pixels[180*480+240]!=before,"UV phase binding rotates the PNG without a semantic planet renderer");
                    Check(renderer.MeshUVUpdates>0&&renderer.MeshVertexUpdates==0&&renderer.MeshProjectionUpdates==0,"Animated UVs reuse sphere projection, normals, positions and colors");
                    var rotated=(Color[])pixels.Clone();
                    string sphere=scene.Components.Values.First(c=>c.Descriptor.Kind=="mesh"&&scene.Properties.Read(c.Id,"asset").Text=="surface").Id;
                    scene.Properties.Set(new PropertyContribution{Id="tilt",Owner="test",Target=sphere+"/projectionTilt",Mode="set",Value=MegaMappingExpansion.Api.SceneValue.Vector(15,25)});scene.Properties.Compose();
                    renderer.Tick();device.Clear(new Color(8,12,24));game.StartBatch();renderer.DrawLayer("background",1);game.EndBatch();
                    Check(renderer.MeshProjectionUpdates>0,"Changing projection tilt invalidates the cached sphere");
                    target.GetData(pixels);Check(!pixels.SequenceEqual(rotated),"Changed tilt changes the projected image");
                    scene.Properties.Set(new PropertyContribution{Id="tilt",Owner="test",Target=sphere+"/projectionTilt",Mode="set",Value=MegaMappingExpansion.Api.SceneValue.Vector(0,0)});scene.Properties.Compose();
                    renderer.Tick();device.Clear(new Color(8,12,24));game.StartBatch();renderer.DrawLayer("background",1);game.EndBatch();target.GetData(pixels);
                    Check(pixels.SequenceEqual(rotated),"Restoring projection tilt restores the exact prior pixels");
                    using(var file=File.Create(Path.Combine(root,"projection-after.png")))target.SaveAsPng(file,480,360);
                    renderer.HandleAction(new NativeSceneAction{Operation="stamp",Target="mark",Event=new MegaMappingExpansion.Api.SceneEventSample("hit","wall","player",1,1,scene.GameplayTime,
                        new[]{new MegaMappingExpansion.Api.SignalSample("position",MegaMappingExpansion.Api.SceneValue.Vector(104,104),MegaMappingExpansion.Api.ObservationQuality.Sampled,1)})});
                    game.StartBatch();renderer.DrawLayer("world",1);game.EndBatch();target.GetData(pixels);
                    Check(pixels[106*480+102].R>200&&pixels[106*480+102].G>200,"GPU stamp masking uses alpha without tinting the PNG by mask RGB");
                    Check(pixels[102*480+106]==new Color(8,12,24),"GPU stamp remains outside the empty half of a slope mask");
                    using(var file=File.Create(Path.Combine(root,"masked-stamp.png")))target.SaveAsPng(file,480,360);
                }
                var pixelScene=System.Xml.Linq.XDocument.Parse(@"<MappingSettings version='1'><Assets><Asset id='surface' path='surface.png'/></Assets><Components>
<Component id='pose' kind='transform'><Value name='position' value='80.3,100.6'/><Value name='scale' value='1.15,1.07'/><Value name='rotation' value='13.3'/></Component>
<Component id='material' kind='material'><Value name='sampling' value='linear'/></Component>
<Component id='image' kind='sprite'><Value name='transform' value='pose'/><Value name='asset' value='surface'/><Value name='material' value='material'/><Value name='origin' value='0.3,0.7'/></Component>
<Component id='mesh-pose' kind='transform'><Value name='position' value='340,100'/></Component><Component id='static' kind='mesh'><Value name='transform' value='mesh-pose'/><Value name='asset' value='surface'/><Value name='size' value='64,32'/></Component>
</Components></MappingSettings>");
                using(var scene=new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Compile(pixelScene)))
                using(var renderer=new NativeRenderer(scene,device,root))
                {
                    var pixels=new Color[480*360];device.SetRenderTarget(target);device.Clear(new Color(8,12,24));scene.Tick(.01,.01);renderer.Tick();game.StartBatch();renderer.DrawLayer("world",1);game.EndBatch();target.GetData(pixels);
                    Func<Color,bool> palette=p=>p==new Color(8,12,24)||p==new Color(48,196,128)||p==new Color(220,80,64);
                    Check(pixels.All(palette),"Default pixel policy preserves the PNG palette through fractional origin, scale and rotation");
                    scene.Properties.Set(new PropertyContribution{Id="smooth",Owner="test",Target="pose/pixelSnap",Mode="set",Value=MegaMappingExpansion.Api.SceneValue.Boolean(false)});scene.Properties.Compose();
                    renderer.Tick();device.Clear(new Color(8,12,24));game.StartBatch();renderer.DrawLayer("world",1);game.EndBatch();target.GetData(pixels);
                    Check(pixels.Any(p=>!palette(p)),"Linear subpixel rendering requires an explicit pixelSnap=false opt-in");
                    Check(renderer.MeshVertexUpdates==0,"An unchanged mesh reuses prepared vertices on the next frame");
                }
                var nativeLabel=System.Xml.Linq.XDocument.Parse(@"<MappingSettings version='1'><Assets><Asset id='mask' path='mask.png'/></Assets><Components>
<Component id='pose' kind='transform'><Value name='position' value='104.3,104.7'/></Component>
<Component id='material' kind='material'><Value name='mask' value='mask'/><Value name='maskSpace' value='screen'/></Component>
<Component id='label' kind='text'><Value name='transform' value='pose'/><Value name='material' value='material'/><Value name='value' value='X'/></Component>
</Components></MappingSettings>");
                using(var scene=new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Compile(nativeLabel)))
                using(var renderer=new NativeRenderer(scene,device,root))
                {
                    var pixels=new Color[480*360];device.SetRenderTarget(target);device.Clear(new Color(8,12,24));scene.Tick(.01,.01);renderer.Tick();game.StartBatch();renderer.DrawLayer("world",1);game.EndBatch();target.GetData(pixels);
                    Check(pixels[106*480+102]==Color.White&&pixels[102*480+106]==new Color(8,12,24),"Native font text uses the same alpha-mask material path as PNG sprites");
                }
                var reveal=System.Xml.Linq.XDocument.Parse(@"<MappingSettings version='1'><Variables><Variable id='count' kind='Number' value='1'/></Variables>
<Components><Component id='pose' kind='transform'><Value name='position' value='240.3,180.7'/></Component>
<Component id='label' kind='text'><Value name='transform' value='pose'/><Value name='value' value='XX'/></Component></Components>
<Graph><Node id='count' op='input' source='variable:count' units='characters'/></Graph><Bindings><Bind id='show' source='count' target='label/visibleCharacters'/></Bindings></MappingSettings>");
                using(var scene=new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Compile(reveal)))
                using(var renderer=new NativeRenderer(scene,device,root))
                {
                    var pixels=new Color[480*360];var full=new Color[480*360];
                    device.SetRenderTarget(target);device.Clear(Color.Transparent);scene.Tick(.01,.01);renderer.Tick();game.StartBatch();renderer.DrawLayer("world",1);game.EndBatch();target.GetData(pixels);
                    scene.SetVariable("count",MegaMappingExpansion.Api.SceneValue.Number(2));scene.Tick(.01,.01);renderer.Tick();device.Clear(Color.Transparent);game.StartBatch();renderer.DrawLayer("world",1);game.EndBatch();target.GetData(full);
                    Check(pixels.Count(p=>p.A>0)==81&&full.Count(p=>p.A>0)==162,"Native text reveals exactly one glyph at a time");
                    Check(pixels.Select((p,i)=>p.A==0||p==full[i]).All(v=>v),"Revealing a centered label keeps previously visible glyphs fixed");
                    Check(full.All(p=>p.A==0||p.A==255),"Default text reveal preserves whole opaque pixels at fractional authored positions");
                    using(var file=File.Create(Path.Combine(root,"text-reveal.png")))target.SaveAsPng(file,480,360);
                }
                var streamScene=System.Xml.Linq.XDocument.Parse(@"<MappingSettings version='1'><Assets><Asset id='mote' path='stamp.png'/></Assets><Components>
<Component id='pose' kind='transform'><Value name='position' value='240,300'/></Component>
<Component id='stream' kind='emitter'><Value name='transform' value='pose'/><Value name='asset' value='mote'/><Value name='rate' value='12'/><Value name='lifetime' value='3'/><Value name='area' value='40,0'/><Value name='shape' value='line'/><Value name='velocity' value='0,-80'/><Value name='clock' value='presentation'/></Component>
</Components></MappingSettings>");
                using(var scene=new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Compile(streamScene)))
                using(var renderer=new NativeRenderer(scene,device,root))
                {
                    var pixels=new Color[480*360];device.SetRenderTarget(target);device.Clear(new Color(8,12,24));scene.Tick(0,1);renderer.Tick();game.StartBatch();renderer.DrawLayer("world",1);game.EndBatch();target.GetData(pixels);
                    Check(pixels.Where((p,i)=>i/480<290&&p.R>100).Any(),"Presentation-clock particles travel upward while the gameplay clock is held");
                    Check(renderer.QuadDrawCalls==1,"Compatible particles share one GPU draw instead of one draw per particle");
                    var snapshot=scene.Capture();var original=(Color[])pixels.Clone();
                    for(int i=0;i<3;i++)
                    {
                        scene.Tick(0,.2);scene.Restore(snapshot);renderer.ClearTransient();renderer.Tick();device.Clear(new Color(8,12,24));game.StartBatch();renderer.DrawLayer("world",1);game.EndBatch();target.GetData(pixels);
                        Check(pixels.SequenceEqual(original),"Continuous particles reconstruct exactly after restore "+(i+1));
                    }
                    scene.Tick(0,.2);renderer.Tick();device.Clear(new Color(8,12,24));game.StartBatch();renderer.DrawLayer("world",1);game.EndBatch();target.GetData(pixels);
                    Check(!pixels.SequenceEqual(original),"Reconstructed particles keep advancing after restoration");
                    using(var file=File.Create(Path.Combine(root,"restored-updraft.png")))target.SaveAsPng(file,480,360);
                }
                var stress=new RecipeCompiler(PrimitiveRegistry.Create()).Compile(streamScene);
                var particleDefinition=stress.Components.First(c=>c.Kind=="emitter");
                foreach(var value in particleDefinition.Values)if(value.Name=="rate")value.Value="4096";
                particleDefinition.Values=particleDefinition.Values.Concat(new[]{new ComponentValueData{Name="capacity",Value="4096"}}).ToArray();
                using(var scene=new SceneProgram(stress))using(var renderer=new NativeRenderer(scene,device,root))
                {
                    scene.Tick(0,1);var times=new double[40];bool batched=true;
                    for(int frame=0;frame<45;frame++)
                    {
                        var watch=System.Diagnostics.Stopwatch.StartNew();scene.Tick(0,1.0/60);renderer.Tick();device.SetRenderTarget(target);device.Clear(new Color(8,12,24));game.StartBatch();renderer.DrawLayer("world",1);game.EndBatch();watch.Stop();
                        batched&=renderer.QuadDrawCalls==1;
                        if(frame>=5)times[frame-5]=watch.Elapsed.TotalMilliseconds;
                    }
                    Check(batched,"4096 steady particles stay within one prepared quad batch across advancing frames");
                    Array.Sort(times);string report="4096 PNG particles, 480x360 target; CPU update and submission, excluding readback/present. Median="+times[20].ToString("0.000",System.Globalization.CultureInfo.InvariantCulture)+" ms; p95="+times[37].ToString("0.000",System.Globalization.CultureInfo.InvariantCulture)+" ms; quad draws=1.\n";
                    File.WriteAllText(Path.Combine(root,"performance.txt"),report);Console.WriteLine(report);
                }
                var surfaces=System.Xml.Linq.XDocument.Parse(@"<MappingSettings version='1'>
<Assets><Asset id='surface' path='surface.png'/><Asset id='font' path='surface.png' columns='2'/><Asset id='window' path='window.png'/></Assets>
<Components>
<Component id='source-left' kind='transform'><Value name='position' value='80,100'/></Component>
<Component id='source-right' kind='transform'><Value name='position' value='300,100'/></Component>
<Component id='left' kind='sprite'><Value name='transform' value='source-left'/><Value name='asset' value='surface'/></Component>
<Component id='right' kind='sprite'><Value name='transform' value='source-right'/><Value name='asset' value='surface'/></Component>
<Component id='source' kind='capture'><Value name='selection' value='left;right'/></Component>
<Component id='mirror-mat' kind='material'><Value name='capture' value='source'/><Value name='mask' value='window'/></Component>
<Component id='shadow-mat' kind='material'><Value name='capture' value='source'/><Value name='color' value='#3040FF'/></Component>
<Component id='plane' kind='transform'><Value name='position' value='0,180'/></Component>
<Component id='mirror' kind='receiver'><Value name='transform' value='plane'/><Value name='material' value='mirror-mat'/><Value name='mode' value='reflection'/><Value name='opacity' value='1'/><Value name='projection' value='0,1'/><Value name='outline' value='0,0;200,0;200,180;0,180'/></Component>
<Component id='shadow' kind='receiver'><Value name='transform' value='plane'/><Value name='material' value='shadow-mat'/><Value name='opacity' value='1'/><Value name='projection' value='0,1'/><Value name='outline' value='200,0;480,0;480,180;200,180'/></Component>
<Component id='label-pose' kind='transform'><Value name='position' value='100,300'/></Component>
<Component id='label' kind='text'><Value name='transform' value='label-pose'/><Value name='font' value='font'/><Value name='characters' value='AB'/><Value name='value' value='BA'/><Value name='width' value='40'/><Value name='layer' value='foreground'/></Component>
</Components></MappingSettings>");
                using(var scene=new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Compile(surfaces)))
                using(var renderer=new NativeRenderer(scene,device,root))
                {
                    var pixels=new Color[480*360];device.SetRenderTarget(target);device.Clear(new Color(8,12,24));scene.Tick(.01,.01);renderer.Tick();game.StartBatch();renderer.DrawLayer("world",1);renderer.CaptureStage("world",target,1);renderer.DrawLayer("surface",1);renderer.DrawLayer("foreground",1);game.EndBatch();target.GetData(pixels);
                    using(var file=File.Create(Path.Combine(root,"surface-captures.png")))target.SaveAsPng(file,480,360);
                    Check(pixels[244*480+90]==new Color(48,196,128),"General receiver reflects a selected PNG capture about its authored plane: "+pixels[244*480+90]);
                    Check(pixels[244*480+110]==new Color(8,12,24),"Projected receivers obey the same material alpha mask as other drawing components");
                    Check(pixels[244*480+310]==new Color(48,64,255),"Shadow projection uses captured alpha without carrying source RGB");
                    Check(pixels[280*480+90]==new Color(220,80,64)&&pixels[312*480+90]==new Color(48,196,128),"PNG font wraps and centers each line with whole pixel cells");
                    using(var file=File.Create(Path.Combine(root,"surface-captures.png")))target.SaveAsPng(file,480,360);
                    Check(pixels[340*480+400]==new Color(8,12,24),"Transparent capture borders don't smear the last captured pixels across the receiver: "+pixels[340*480+400]);
                }
                var retained=System.Xml.Linq.XDocument.Parse(@"<MappingSettings version='1'><Assets><Asset id='art' path='surface.png'/></Assets><Components>
<Component id='pose' kind='transform'><Value name='position' value='80,80'/></Component>
<Component id='source' kind='sprite'><Value name='transform' value='pose'/><Value name='asset' value='art'/><Value name='captureOnly' value='true'/></Component>
<Component id='held' kind='capture'><Value name='selection' value='source'/><Value name='mode' value='hold'/></Component>
<Component id='output' kind='material'><Value name='capture' value='held'/></Component>
<Component id='portrait' kind='sprite'><Value name='material' value='output'/><Value name='layer' value='ending'/></Component>
</Components></MappingSettings>");
                using(var scene=new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Compile(retained)))
                using(var renderer=new NativeRenderer(scene,device,root))
                {
                    scene.Tick(0,0);renderer.Tick();device.SetRenderTarget(target);device.Clear(Color.Black);renderer.CaptureHeld("held");
                    scene.Properties.Set(new PropertyContribution{Id="move",Owner="test",Target="pose/position",Mode="set",Value=Api.SceneValue.Vector(200,80)});scene.Properties.Compose();renderer.Tick();
                    device.Clear(Color.Black);game.StartBatch();renderer.DrawLayer("ending",1);game.EndBatch();
                    var pixels=new Color[480*360];target.GetData(pixels);
                    Check(pixels[85*480+85]==new Color(48,196,128)&&pixels[85*480+205]==Color.Black,"Held captures retain selected pixels after the source moves and render under credits");
                    renderer.ClearTransient();device.Clear(Color.Black);game.StartBatch();renderer.DrawLayer("ending",1);game.EndBatch();target.GetData(pixels);
                    Check(pixels[85*480+85]==Color.Black,"Resetting transient state clears held GPU pixels");
                }
                var lighting=System.Xml.Linq.XDocument.Parse(@"<MappingSettings version='1'><Components>
<Component id='lamp-pose' kind='transform'><Value name='position' value='240,180'/></Component>
<Component id='wall' kind='receiver'><Value name='mode' value='occlusion'/><Value name='outline' value='280,150;300,150;300,210;280,210'/></Component>
<Component id='lamp' kind='light'><Value name='transform' value='lamp-pose'/><Value name='radius' value='140'/><Value name='cone' value='90'/><Value name='softness' value='0'/><Value name='occluders' value='wall'/></Component>
</Components></MappingSettings>");
                using(var scene=new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Compile(lighting)))
                using(var renderer=new NativeRenderer(scene,device,root))
                {
                    var pixels=new Color[480*360];device.SetRenderTarget(target);device.Clear(new Color(8,12,24));scene.Tick(.01,.01);renderer.Tick();game.StartBatch();renderer.DrawLayer("world",1);game.EndBatch();target.GetData(pixels);
                    Check(pixels[180*480+260].R>60,"General light illuminates the area before a selected occlusion contour");
                    Check(pixels[180*480+320]==new Color(8,12,24),"Occlusion contour blocks light beyond the surface");
                    Check(pixels[180*480+180]==new Color(8,12,24),"Light cone respects its transform direction");
                    using(var file=File.Create(Path.Combine(root,"cone-occlusion.png")))target.SaveAsPng(file,480,360);
                }
                var rooms=System.Xml.Linq.XDocument.Parse(@"<MappingSettings version='1'>
<Assets><Asset id='floor' path='surface.png'/><Asset id='depth' path='window.png'/></Assets>
<Screen number='1'>
  <Light position='240,150' style='smooth' radius='72' layer='midground'/>
  <Water rect='0,240,480,120' ripple='1' depthFade='.75' projection='0,1' glint='.2' foam='.3' refraction='.2' breaker='5' depthMap='depth' underwater='floor'/>
  <View letterbox='12' zoom='1.1' bloom='.4' blendDuration='.25'/>
</Screen>
<Screen number='3'><Light position='120,50' radius='48' occluders='native.midground' staticOccluders='true'/></Screen>
<Screen number='2'><Flashlight radius='160' cone='58' amount='.95' playerAmount='.95'/></Screen>
</MappingSettings>");
                using(var scene=new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Compile(rooms)))
                using(var renderer=new NativeRenderer(scene,device,root)){
                    var pixels=new Color[480*360];scene.ObserveView(1,SceneValue.Vector(240,180));scene.Tick(.05,.05);renderer.Tick();
                    device.SetRenderTarget(target);device.Clear(Color.Black);game.StartBatch();renderer.DrawLayer("midground",1);game.EndBatch();target.GetData(pixels);
                    Check(pixels[150*480+240].R>180&&pixels[150*480+340].R==0,"Filtered light stays centered in the midground");
                    device.Clear(Color.White);game.StartBatch();renderer.CaptureStage("world",target,1);renderer.DrawLayer("surface",1);game.EndBatch();
                    game.StartBatch();renderer.Compose(target,1);game.EndBatch();target.GetData(pixels);
                    Check(pixels[5*480+30].R==0&&pixels[30*480+30].R>220,"Grade keeps the center and adds black bars");
                    scene.Signals.Publish("player.center",SceneValue.Vector(160,160),ObservationQuality.Exact);
                    scene.Signals.Publish("player.screen",SceneValue.Integer(2),ObservationQuality.Exact);
                    scene.Signals.Publish("player.present",SceneValue.Boolean(true),ObservationQuality.Exact);
                    scene.Signals.Publish("player.facingLeft",SceneValue.Boolean(false),ObservationQuality.Exact);
                    scene.ObserveView(2,SceneValue.Vector(240,180));scene.Tick(.1,.1);renderer.Tick();
                    device.SetRenderTarget(target);device.Clear(Color.White);
                    game.StartBatch();renderer.CaptureStage("world",target,2);renderer.DrawLayer("surface",2);renderer.CaptureStage("foreground",target,2);renderer.DrawLayer("composite",2);game.EndBatch();
                    target.GetData(pixels);
                    Check(pixels[162*480+190].R>135&&pixels[162*480+60].R<20&&pixels[162*480+295].R<pixels[162*480+190].R,"Flashlight restores the cone with distance falloff and 95 percent darkness elsewhere");
                    int reads=0;
                    renderer.DrawNativeSelection=(token,screen)=>{if(token=="native.midground")reads++;};
                    scene.ObserveView(3,SceneValue.Vector(240,180));
                    renderer.ShowRanges=true;
                    for(int pass=0;pass<2;pass++){
                        scene.Tick(.02,.02);renderer.Tick();device.Clear(Color.Black);game.StartBatch();
                        renderer.DrawLayer("world",3);renderer.OverlayRanges(3);game.EndBatch();
                    }
                    target.GetData(pixels);
                    Check(reads==1&&pixels[50*480+168].R>0,"Static shadows reuse a readback and ranges overlay the live frame");
                    Console.WriteLine("[PERF] Shadow mask: "+renderer.ReadbackStats);
                    renderer.ClearTransient();renderer.Tick();game.StartBatch();renderer.DrawLayer("world",3);game.EndBatch();
                    Check(reads==2,"A reset drops cached static silhouettes");
                }
                var playerLight=System.Xml.Linq.XDocument.Parse(@"<MappingSettings version='1'><Components>
<Component id='aim' kind='transform'><Value name='position' value='200,60'/><Value name='rotation' value='90'/><Value name='screen' value='0'/></Component>
<Component id='mirror' kind='capture'><Value name='selection' value='actor:player'/><Value name='stage' value='background'/></Component>
<Component id='wall' kind='receiver' tags='solid'><Value name='mode' value='occlusion'/><Value name='outline' value='223,118;237,118;237,128;223,128'/></Component>
<Component id='beam' kind='light'><Value name='transform' value='aim'/><Value name='radius' value='180'/><Value name='cone' value='90'/><Value name='nearClip' value='40'/><Value name='softness' value='0'/><Value name='occluders' value='actor:player;tag:solid'/></Component>
<Component id='bulb' kind='light'><Value name='transform' value='aim'/><Value name='radius' value='24'/><Value name='occluders' value='actor:player'/></Component>
</Components></MappingSettings>");
                using(var scene=new SceneProgram(new RecipeCompiler(PrimitiveRegistry.Create()).Compile(playerLight)))
                using(var renderer=new NativeRenderer(scene,device,root))
                {
                    int draws=0,x=200;
                    renderer.DrawNativeSelection=(id,screen)=>{
                        if(id!="actor:player"||screen!=1)throw new Exception("Unexpected light selector");
                        draws++;batch.Begin();
                        batch.Draw(white,new Rectangle(x-12,120,8,6),Color.Black);
                        batch.Draw(white,new Rectangle(x+4,120,8,6),Color.Black);
                        batch.End();
                    };
                    var pixels=new Color[480*360];var bg=new Color(8,12,24);
                    Action<int,bool> render=(screen,present)=>{
                        scene.Signals.Publish("player.present",SceneValue.Boolean(present),ObservationQuality.Sampled);
                        scene.Signals.Publish("player.screen",SceneValue.Integer(1),ObservationQuality.Sampled);
                        scene.Tick(.01,.01);renderer.Tick();device.SetRenderTarget(target);device.Clear(bg);
                        game.StartBatch();
                        if(draws==0)renderer.CaptureStage("background",target,screen);
                        renderer.DrawLayer("world",screen);game.EndBatch();target.GetData(pixels);
                    };
                    render(1,true);
                    Check(draws==1&&pixels[180*480+184]==bg&&pixels[180*480+216]==bg&&pixels[180*480+200].R>60,"Two lights reuse the mirror silhouette and light passes through its transparent gap");
                    Check(pixels[99*480+200]==bg&&pixels[100*480+200].R>100&&pixels[180*480+260]==bg,"The cone starts on the fixture plane and still respects tagged walls");
                    x=208;render(1,true);
                    Check(draws==2&&pixels[180*480+184].R>60&&pixels[180*480+200]==bg,"The next frame follows the moving outline");
                    render(2,true);
                    Check(draws==2&&pixels[180*480+200].R>60,"The player casts no shadow on another screen");
                    render(1,false);
                    Check(draws==2&&pixels[180*480+200].R>60,"The player leaves no shadow after removal");
                }
            }
        }
    }
}
