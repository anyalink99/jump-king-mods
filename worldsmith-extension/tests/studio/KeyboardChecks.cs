using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using God;
using HarmonyLib;
using JKRuntime;
using JKRuntime.Input;
using JumpKing;
using JumpKing.Controller;
using JumpKing.GameManager;
using JumpKing.JKMemory;
using JumpKing.JKMemory.KingSpriteLayers;
using JumpKing.Player;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Wire = WorldsmithExtension.Live.LiveChannel;

internal static class KeyboardChecks
{
    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }

    private static void KeysDown(Wire wire, bool down, params Keys[] keys)
    {
        foreach (var key in keys) wire.Key((int)key, down);
        wire.PublishKeys(true);
    }

    private static void Capture(Wire wire)
    {
        wire.PublishKeys(true);
        wire.Data.Write(Wire.InputGeneration, wire.Data.ReadInt32(Wire.Attempt));
        wire.Data.Write(Wire.Actions, Wire.Capture);
        wire.Data.Write(Wire.InputTime, Wire.Now);
        wire.Data.Write(Wire.Captured, wire.Data.ReadInt32(Wire.KeySession));
    }

    private sealed class Pose : Sprite
    {
        internal int Draws;
        public override void Draw(Vector2 position, Microsoft.Xna.Framework.Graphics.SpriteEffects effects) { Draws++; }
    }

    private static void FirstFrame(Session session)
    {
        var actor = GameLoop.m_player;
        var idle = new Pose();
        var moving = new Pose();
        var regular = new Regular();
        typeof(IKingSpriteGroup).GetField("m_key_sprites", OwnedPatches.Members).SetValue(regular,
            new Dictionary<int, Sprite> { { (int)Regular.SpriteKey.idle, idle } });
        var skin = (LayeredKingSprites)FormatterServices.GetUninitializedObject(typeof(LayeredKingSprites));
        typeof(KingSprites).GetField("regular", OwnedPatches.Members).SetValue(skin, regular);
        var sprites = new JKContentManager.PlayerSprites { _CurrentSprites = skin };

        try
        {
            Check(Entry.AllowGame(false) && !Entry.AllowPad(true) && !session.AcceptPointer(),
                "the first tick can activate the dock with no input");
            Check(!Entry.AllowGame(true), "startup can't keep a background game running");

            // call the game's actual Draw with a body but no first animation tick
            session.FirstPose(actor, sprites);
            actor.Draw();
            actor.SetSprite(moving);
            session.FirstPose(actor, sprites);
            actor.Draw();
            Check(idle.Draws == 1 && moving.Draws == 1, "paused first frame hands off to normal animation");

            var next = (PlayerEntity)FormatterServices.GetUninitializedObject(typeof(PlayerEntity));
            next.m_body = actor.m_body;
            next.SetSprite(moving);
            GameLoop.m_player = next;
            Check(Entry.AllowGame(false) && !Entry.AllowGame(false), "each new player gets one startup tick");
            session.FirstPose(next, sprites);
            next.Draw();
            Check(moving.Draws == 2, "an existing first pose survives");
        }
        finally
        {
            actor.SetSprite(null);
            GameLoop.m_player = actor;
        }
    }

    private sealed class TestPad : IPad
    {
        internal bool Held;
        public int[] GetPressedButtons() { return Held ? new[] { 1 } : new int[0]; }
        public PadBinding GetDefaultBind() { return new PadBinding { jump = new[] { 1 } }; }
        public string ButtonToString(int button) { return button.ToString(); }
        public string GetSaveIdentifier() { return "test-controller"; }
        public string GetPrintName() { return "Test"; }
        public bool IsConnected() { return true; }
    }

    private static void FastMenu(Harmony patch, ControllerManager manager, Session session, Wire wire)
    {
        var type = typeof(ResponsiveControls).Assembly.GetType("JKRuntime.Input.ResponsiveInput", true);
        var poll = type.GetMethod("Poll", OwnedPatches.Members);
        var edges = type.GetMethod("MenuEdges", OwnedPatches.Members);
        var previous = ControllerManager.instance;
        try
        {
            patch.Patch(poll, transpiler: new HarmonyMethod(typeof(Entry), "FastPoll"));
            ControllerManager.instance = manager;
            Capture(wire);
            session.keyboard.Read(wire.Data);
            poll.Invoke(null, null);
            KeysDown(wire, true, Keys.Escape, Keys.Up);
            KeysDown(wire, false, Keys.Escape);
            session.keyboard.Read(wire.Data);
            poll.Invoke(null, null);
            var input = (PadState)edges.Invoke(null, null);
            Check(input.pause && input.up && Entry.StudioKeys().IsKeyDown(Keys.Escape), "responsive menu and direct key polling");
            session.keyboard.Read(wire.Data);
            poll.Invoke(null, null);
            input = (PadState)edges.Invoke(null, null);
            Check(!input.pause && !input.up && Entry.StudioKeys().IsKeyDown(Keys.Up), "responsive menu consumes each tap once");
            session.controls = false;
            poll.Invoke(null, null);
            Check(!ResponsiveControls.HasPlayerInput && !Entry.StudioKeys().IsKeyDown(Keys.Up), "editing suppresses high-rate controls too");
        }
        finally
        {
            ControllerManager.instance = previous;
            ResponsiveControls.ClearPending();
            patch.Unpatch(poll, HarmonyPatchType.All, patch.Id);
            wire.PublishKeys(false);
            session.controls = true;
        }
    }

    internal static void Run()
    {
        var patch = new Harmony("studio.live.keyboard.probe");
        var type = typeof(PadInstance).Assembly.GetType("JumpKing.Controller.KeyboardPad", true);
        var buttons = type.GetMethod("GetPressedButtons", OwnedPatches.Members);
        var poll = typeof(PadInstance).GetMethod("GetPadState", OwnedPatches.Members);
        var instance = typeof(Game1).GetField("_instance", OwnedPatches.Members);
        var current = typeof(Entry).GetField("current", OwnedPatches.Members);
        var prevMenu = MenuController.instance;
        var prevGame = instance.GetValue(null);
        var prevSession = current.GetValue(null);
        // exercise the actual MonoGame focus getter without creating a window
        var game = (Game1)FormatterServices.GetUninitializedObject(typeof(Game1));
        var platform = FormatterServices.GetUninitializedObject(typeof(Game).Assembly.GetType("MonoGame.Framework.WinFormsGamePlatform", true));
        GC.SuppressFinalize(game);
        GC.SuppressFinalize(platform);
        typeof(Game).GetField("Platform", OwnedPatches.Members).SetValue(game, platform);
        var active = platform.GetType().BaseType.GetField("_isActive", OwnedPatches.Members);
        try
        {
            patch.Patch(buttons, prefix: new HarmonyMethod(typeof(Entry), "KeyboardButtons"));
            patch.Patch(poll, transpiler: new HarmonyMethod(typeof(Entry), "PadFocus"), postfix: new HarmonyMethod(typeof(Entry), "NeutralPad"));
            instance.SetValue(null, game);
            var pad = new PadInstance((IPad)Activator.CreateInstance(type, true));
            var manager = (ControllerManager)FormatterServices.GetUninitializedObject(typeof(ControllerManager));
            typeof(ControllerManager).GetField("m_pads", OwnedPatches.Members).SetValue(manager, new List<PadInstance> { pad });
            var menu = new MenuController(manager);
            using(var edges=new Wire(Guid.NewGuid(), true))
            {
                var keyboard=new LiveKeyboard();
                var bindings=new[]{new[]{(int)Keys.LeftShift,(int)Keys.Space}};
                Capture(edges);
                KeysDown(edges,true,Keys.LeftShift,Keys.Space);
                KeysDown(edges,false,Keys.Space,Keys.LeftShift);
                keyboard.Read(edges.Data);
                JKRuntime.Input.JumpInputTransition press,release;
                Check(keyboard.Next(bindings,out press)&&press.IsDown&&keyboard.Next(bindings,out release)&&!release.IsDown&&
                    release.Timestamp>=press.Timestamp&&!keyboard.Next(bindings,out press),"timed chord tap between frames");
                KeysDown(edges,true,Keys.LeftShift,Keys.Space);
                keyboard.Read(edges.Data);
                Check(keyboard.Next(bindings,out press)&&press.IsDown,"second charge");
                keyboard.Release();
                Check(keyboard.Next(bindings,out release)&&!release.Reliable,"lost focus cancels timing");
            }
            using (var wire = new Wire(Guid.NewGuid(), true))
            {
                string root = Environment.CurrentDirectory;
                wire.Data.Write(Wire.Identity, Wire.Fingerprint(root, 0));
                using (var session = new Session(root, wire, false))
                {
                    current.SetValue(null, session);
                    wire.Data.Write(Wire.DockWindow, 1234L);
                    active.SetValue(platform, true);
                    Check(game.IsActive && session.DockOwnsInput && !Entry.AllowPad(true) && Entry.PollDevice(pad.GetPad()) == "" &&
                        Entry.StudioKeys().GetPressedKeys().Length == 0 && session.DrivesPointer,
                        "docked launch blocks physical controls before the first frame");
                    FirstFrame(session);
                    session.Begin();
                    Check(!Entry.AllowGame(true) && !Entry.AllowPad(true), "ready still needs a watching editor");
                    active.SetValue(platform, false);
                    session.controls = session.viewing = true;
                    FastMenu(patch, manager, session, wire);
                    Capture(wire);
                    Action update = delegate { wire.Data.Write(Wire.InputTime, Wire.Now); session.keyboard.Read(wire.Data); pad.Update(); menu.Update(); };
                    KeysDown(wire, true, Keys.Left, Keys.Escape);
                    KeysDown(wire, false, Keys.Escape);
                    update();
                    Check(!game.IsActive && menu.GetPadState().pause && pad.GetState().left, "a short Esc press reaches the pause menu");
                    update();
                    Check(!pad.GetState().pause && pad.GetState().left && !menu.GetPadState().left, "no repeat or stuck pause");
                    KeysDown(wire, true, Keys.Down, Keys.Up, Keys.Right, Keys.Enter, Keys.Back, Keys.O, Keys.P);
                    update();
                    var press = menu.GetPadState();
                    Check(press.up && press.down && press.right && press.confirm && press.cancel && press.snake && press.boots &&
                        !press.pause && !press.jump, "menu navigation and equipment use the native keyboard bindings");
                    wire.PublishKeys(false);
                    Capture(wire);
                    KeysDown(wire, true, Keys.Space);
                    update();
                    Check(menu.GetPadState().jump && pad.GetState().confirm && !pad.GetState().left, "new capture clears the previous keys");
                    pad.GetBind().restart = new[] { (int)Keys.R };
                    pad.GetBind().pause = new[] { (int)Keys.F2 };
                    KeysDown(wire, false, Keys.Space);
                    KeysDown(wire, true, Keys.Escape, Keys.R);
                    update();
                    Check(!pad.GetState().pause && !pad.GetState().jump && menu.GetPadState().restart, "respect custom keyboard bindings");
                    KeysDown(wire, true, Keys.F2);
                    update();
                    Check(menu.GetPadState().pause, "custom pause");
                    pad.GetBind().Enabled = false;
                    update();
                    Check(!pad.GetState().ToArray().Any(v => v), "disabled pad stays disabled");
                    pad.GetBind().Enabled = true;
                    var physical = new TestPad { Held = true };
                    var device = new PadInstance(physical);
                    device.Update();
                    Check(!device.GetState().jump, "a held controller doesn't activate when clicking the game");
                    physical.Held = false;
                    device.Update();
                    physical.Held = true;
                    device.Update();
                    Check(device.GetPressed().jump, "a new controller press reaches Jump King");
                    session.Release();
                    active.SetValue(platform, true);
                    int oldSession = wire.Data.ReadInt32(Wire.KeySession);
                    Check(!Entry.AllowPad(true) && session.DockOwnsInput && session.DrivesPointer &&
                        wire.Data.ReadInt32(Wire.InputRevoked) == oldSession, "lost frames don't switch to native input");
                    session.controls = session.viewing = true;
                    KeysDown(wire, true, Keys.Down);
                    update();
                    Check(!pad.GetState().ToArray().Any(v => v) && !Entry.AllowPad(true), "expired capture cannot revive on return");
                    wire.PublishKeys(false);
                    Capture(wire);
                    update();
                    device.Update();
                    Check(!device.GetState().jump && !pad.GetState().ToArray().Any(v => v), "fresh capture starts without held actions");
                    session.Release();
                    wire.Data.Write(Wire.DockWindow, 0L);
                    Check(!session.DrivesPointer && Entry.AllowPad(true) && !Entry.AllowPad(false) &&
                        Entry.AllowGame(true) && !Entry.AllowGame(false), "external game keeps native focus");
                }
            }
        }
        finally
        {
            current.SetValue(null, prevSession);
            MenuController.instance = prevMenu;
            instance.SetValue(null, prevGame);
            patch.Unpatch(poll, HarmonyPatchType.All, patch.Id);
            patch.Unpatch(buttons, HarmonyPatchType.All, patch.Id);
        }
        Console.WriteLine("[OK] Native bindings, menu, Escape, short taps, custom keys and input release");
    }
}
