using System;
using System.Runtime.Serialization;
using EntityComponent;
using God;
using JKRuntime;
using JumpKing;
using JumpKing.GameManager;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Wire = WorldsmithExtension.Live.LiveChannel;

internal static class PointerChecks
{
    static void Check(bool success, string text)
    {
        if (!success) throw new Exception(text);
    }

    internal static void Run()
    {
        var player = GameLoop.m_player;
        var body = player.m_body;
        var before = body.Position;
        var speed = body.Velocity;
        try
        {
            var mouse = new LivePointer();
            var point = new PointerSample { Generation = 1, World = new Point(77, 42), Down = new Point(116, -41), Buttons = 8, Press = 1 };
            body.Velocity = new Vector2(1, 2);
            mouse.Move(body, point, true);
            Check(body.GetHitbox().Center == point.Down && Camera.CurrentScreen == 1 && body.Velocity == Vector2.Zero, "short click uses the displayed world center");
            body.Position.X++;
            mouse.Move(body, point, true);
            Check(body.GetHitbox().Center.X == 117, "a completed click can't replay");
            point.Buttons = 9;
            point.Press++;
            mouse.Move(body, point, true);
            Check(body.GetHitbox().Center == point.World && Camera.CurrentScreen == 0, "drag through a camera seam");
            point.Wheel = 60;
            mouse.Move(body, point, true);
            Check(Camera.CurrentScreen == 0, "wheel fraction");
            point.Wheel += 60;
            mouse.Move(body, point, true);
            mouse.Move(body, point, true);
            Check(Camera.CurrentScreen == 1 && body.GetHitbox().Center == new Point(77, -318), "wheel over a held click keeps the new room");
            point.Wheel += 120;
            mouse.Move(body, point, true);
            Check(Camera.CurrentScreen == 1, "don't leave the map");
            point.Buttons = 8;
            point.Wheel -= 120;
            mouse.Move(body, point, true);
            Check(Camera.CurrentScreen == 0 && body.GetHitbox().Center == point.World, "reverse wheel keeps the local point");
            point.Wheel += 120;
            point.World = new Point(277, 300);
            point.Buttons = 9;
            point.Press++;
            mouse.Move(body, point, false);
            mouse.Move(body, point, true);
            Check(Camera.CurrentScreen == 0 && body.GetHitbox().Center.X == 77, "no delayed pointer after menu or focus loss");
            point.Generation++;
            point.Wheel = 120;
            point.Press = 0;
            point.Buttons = 8;
            mouse.Move(body, point, true);
            Check(Camera.CurrentScreen == 1 && body.GetHitbox().Center.X == 77, "first wheel after capture");
            point.Local = new Point(35, 162);
            point.RightPress = 1;
            var area = new Rectangle(192, 36, 1440, 1080);
            var size = new Point(1824, 1152);
            var client = new Point(1216, 768);
            var prompt = new LivePointer();
            var state = prompt.Prompt(point, true, area, size, client);
            Check(state.Position == new Point(198, 348) && state.RightButton == ButtonState.Pressed, "debug charge over a letterboxed scaled image");
            Check(prompt.Prompt(point, true, area, size, client).RightButton == ButtonState.Released, "short right click edge");
            using (var wire = new Wire(Guid.NewGuid(), true))
            {
                var data = wire.Data;
                data.Write(Wire.PointerGeneration, 4);
                data.Write(Wire.PointerSeq, 1);
                data.Write(Wire.PointerButtons, 9);
                data.Write(Wire.PointerX, 37);
                data.Write(Wire.PointerY, -29);
                PointerSample packet;
                Check(!PointerSample.Read(data, out packet), "torn packet");
                data.Write(Wire.PointerSeq, 2);
                Check(PointerSample.Read(data, out packet) && packet.Generation == 4 && packet.World == new Point(37, -29), "published pointer packet");
                data.Write(Wire.Identity, Wire.Fingerprint(Environment.CurrentDirectory, 0));
                using (var session = new Session(Environment.CurrentDirectory, wire, false))
                using (var patches = new OwnedPatches("studio.live.pointer.probe"))
                {
                    var current = typeof(Entry).GetField("current", OwnedPatches.Members);
                    current.SetValue(null, session);
                    try
                    {
                        typeof(Entry).GetMethod("InstallPointer", OwnedPatches.Members).Invoke(null, new object[] { patches });
                        Check(session.pointerEnabled && session.promptEnabled, "installed debug component and prompt hooks");
                        session.viewing = true;
                        var debug = typeof(Game1).Assembly.GetType("JumpKing.Player.DebugTeleport", true);
                        var component = (Component)FormatterServices.GetUninitializedObject(debug);
                        typeof(Component).GetMethod("InitializeComponent", OwnedPatches.Members).Invoke(component, new object[] { player, false });
                        debug.GetMethod("Update", OwnedPatches.Members).Invoke(component, new object[] { .017f });
                        Check(session.pointerEnabled && body.GetHitbox().Center.X == 77, "view-only suppresses the physical debug mouse");
                    }
                    finally { current.SetValue(null, null); }
                }
            }
        }
        finally
        {
            body.Position = before;
            body.Velocity = speed;
            Camera.UpdateCamera(body.GetHitbox().Center);
        }
        Console.WriteLine("[OK] Native debug pointer, wheel, short clicks, seam, handoff guards and jump prompt");
    }
}
