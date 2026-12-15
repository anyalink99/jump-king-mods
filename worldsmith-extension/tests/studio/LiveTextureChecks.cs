using System;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using God;
using JumpKing;
using JumpKing.Level;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using WorldsmithExtension.Live;
using Wire = WorldsmithExtension.Live.LiveChannel;

internal static class LiveTextureChecks
{
    private static void Check(bool success, string detail)
    {
        if (!success) throw new Exception("Live textures: " + detail);
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        catch (InvalidOperationException) { return; }
        throw new Exception("Unexpected live artwork acceptance.");
    }

    private static byte[] Packet(int role, bool restore = false, byte[] collision = null)
    {
        using (var stream = new MemoryStream())
        using (var output = new BinaryWriter(stream))
        {
            output.Write(collision == null ? 0 : 1);
            if (collision != null)
            {
                output.Write(1);
                output.Write(8);
                output.Write(collision);
            }
            output.Write(1);
            output.Write(role);
            output.Write(restore ? 0 : Wire.Pixels * 4);
            if (!restore)
            {
                output.Write(0xff000000u);
                output.Write(0xff4289ddu);
                output.Write(new byte[Wire.Pixels * 4 - 8]);
            }
            return stream.ToArray();
        }
    }

    private sealed class Service : IGraphicsDeviceService
    {
        public GraphicsDevice GraphicsDevice { get; set; }
        public event EventHandler<EventArgs> DeviceCreated { add { } remove { } }
        public event EventHandler<EventArgs> DeviceDisposing { add { } remove { } }
        public event EventHandler<EventArgs> DeviceReset { add { } remove { } }
        public event EventHandler<EventArgs> DeviceResetting { add { } remove { } }
    }

    internal static void Run(LevelScreen[] screens)
    {
        using (var terrain = new LiveTerrain())
        using (var art = new LiveArtwork())
        {
            byte[] partial = Packet(0);
            Array.Resize(ref partial, partial.Length - 1);
            Reject(() => art.Apply(terrain, null, Command.Artwork, 0, 0, partial));
            Reject(() => art.Apply(terrain, null, Command.Artwork, 0, 0, Packet(3)));
            Reject(() => art.Apply(terrain, null, Command.Artwork, 0, 0, BitConverter.GetBytes(Int32.MaxValue)));
        }
        if (Environment.GetEnvironmentVariable("STUDIO_GPU_PROBE") != "1") return;
        var instance = typeof(Game1).GetField("_instance", JKRuntime.OwnedPatches.Members);
        object before = instance.GetValue(null);
        object original = ScreenEdit.Graphics.GetValue(screens[0]);
        try
        {
            // MonoGame needs a device handle. this fixture never shows the form or runs a game
            using (var form = new System.Windows.Forms.Form { ShowInTaskbar = false })
            using (var device = new GraphicsDevice(GraphicsAdapter.DefaultAdapter, GraphicsProfile.HiDef,
                new PresentationParameters { DeviceWindowHandle = form.Handle, BackBufferWidth = 480, BackBufferHeight = 360 }))
            using (var source = new Texture2D(device, 480, 360))
            {
                var game = (Game1)FormatterServices.GetUninitializedObject(typeof(Game1));
                GC.SuppressFinalize(game);
                instance.SetValue(null, game);
                var services = new GameServiceContainer();
                var provider = new Service { GraphicsDevice = device };
                services.AddService(typeof(IGraphicsDeviceService), provider);
                typeof(Game).GetField("_services", JKRuntime.OwnedPatches.Members).SetValue(game, services);
                foreach (var field in typeof(Game).GetFields(JKRuntime.OwnedPatches.Members))
                    if (field.FieldType == typeof(IGraphicsDeviceService)) field.SetValue(game, provider);
                source.SetData(new Color[Wire.Pixels]);
                var screen = screens[0];
                Func<LevelScreen.Graphics> current = () => (LevelScreen.Graphics)ScreenEdit.Graphics.GetValue(screen);
                ScreenEdit.Graphics.SetValue(screen, new LevelScreen.Graphics { background = source, foreground = source });
                using (var terrain = new LiveTerrain())
                using (var art = new LiveArtwork())
                {
                    Func<int, int, byte[], LiveTerrain.Change> stage = (room, step, data) =>
                        terrain.Stage(room, step, data, Rectangle.Empty);
                    Action<byte[]> apply = data => art.Apply(terrain, stage, Command.Artwork, 0, 0, data);
                    for (int role = 0; role < 3; role++) apply(Packet(role));
                    var edited = current();
                    foreach (var texture in new[] { edited.backbackground, edited.background, edited.foreground })
                    {
                        var pixels = new Color[Wire.Pixels];
                        texture.GetData(pixels);
                        Check(texture != source && pixels[0].PackedValue == 0xff000000 && pixels[1].PackedValue == 0xff4289dd,
                            "all three native slots read back the correct pixels");
                    }
                    var delta = new byte[Wire.Pixels];
                    for (int y = 8; y < 16; y++) for (int x = 16; x < 24; x++) delta[y * 480 + x] = 1;
                    Check(art.Apply(terrain, stage, Command.Terrain, 1, 8, delta) && current().background == edited.background,
                        "geometry can change under a painted midground");
                    Reject(() => apply(Packet(1, false, delta)));
                    Check(current().background == edited.background && !edited.background.IsDisposed,
                        "a rejected combined edit preserves the visible image");
                    for (int i = 0; i < delta.Length; i++) delta[i] <<= 4;
                    apply(Packet(1, true, delta));
                    apply(Packet(0, true));
                    Check(current().background == source && current().backbackground == null &&
                        edited.background.IsDisposed && edited.backbackground.IsDisposed, "combined undo restores exact textures");
                    var other = current();
                    other.foreground = null;
                    ScreenEdit.Graphics.SetValue(screen, other);
                    Reject(() => apply(Packet(2)));
                }
                Check(current().foreground == null && current().background == source && !source.IsDisposed,
                    "foreign replacement and borrowed texture survive cleanup");
            }
        }
        finally
        {
            ScreenEdit.Graphics.SetValue(screens[0], original);
            instance.SetValue(null, before);
        }
        Console.WriteLine("[OK] Live BG/MG/FG textures, native GPU readback, mixed terrain, rollback, undo and ownership");
    }
}
