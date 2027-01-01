using System;
using System.IO.MemoryMappedFiles;
using System.Threading;
using EntityComponent;
using JKRuntime;
using JKRuntime.Gameplay;
using JumpKing;
using JumpKing.GameManager;
using JumpKing.Level;
using JumpKing.Player;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Wire = WorldsmithExtension.Live.LiveChannel;

namespace God
{
    internal struct PointerSample
    {
        internal int Generation, Buttons, Wheel, Press, RightPress;
        internal Point World, Down, Local;

        internal bool Inside { get { return (Buttons & 8) != 0; } }

        internal static bool Read(MemoryMappedViewAccessor data, out PointerSample sample)
        {
            sample = new PointerSample();
            int seq = data.ReadInt32(Wire.PointerSeq);
            if ((seq & 1) != 0) return false;
            Thread.MemoryBarrier();
            sample.Generation = data.ReadInt32(Wire.PointerGeneration);
            sample.World = new Point(data.ReadInt32(Wire.PointerX), data.ReadInt32(Wire.PointerY));
            sample.Down = new Point(data.ReadInt32(Wire.PointerPressX), data.ReadInt32(Wire.PointerPressY));
            sample.Local = new Point(data.ReadInt32(Wire.PointerLocalX), data.ReadInt32(Wire.PointerLocalY));
            sample.Buttons = data.ReadInt32(Wire.PointerButtons);
            sample.Wheel = data.ReadInt32(Wire.PointerWheel);
            sample.Press = data.ReadInt32(Wire.PointerPress);
            sample.RightPress = data.ReadInt32(Wire.PointerRightPress);
            Thread.MemoryBarrier();
            return data.ReadInt32(Wire.PointerSeq) == seq && sample.Generation != 0;
        }
    }

    // the two native components poll separately, and either can run first
    internal sealed class LivePointer
    {
        private int generation, wheel, remainder, left, right, blocked;
        private bool held;
        private Point last, anchor;

        private int Poll(PointerSample sample, bool allow, out int steps)
        {
            if (generation != sample.Generation)
            {
                generation = sample.Generation;
                wheel = remainder = left = right = blocked = 0;
                held = false;
            }
            int buttons = sample.Buttons;
            int delta = unchecked(sample.Wheel - wheel);
            wheel = sample.Wheel;
            bool click = sample.Press != left, prompt = sample.RightPress != right;
            left = sample.Press;
            right = sample.RightPress;
            if (!allow || !sample.Inside)
            {
                steps = remainder = 0;
                blocked = buttons;
                held = false;
                return 0;
            }
            blocked &= buttons;
            if (click) { buttons |= 1; blocked &= ~1; }
            if (prompt) { buttons |= 2; blocked &= ~2; }
            // Windows can send a fraction of a detent. don't drop it between game updates
            long scroll = (long)remainder + delta;
            steps = (int)(scroll / 120);
            remainder = (int)(scroll % 120);
            return buttons & ~blocked;
        }

        internal void Move(BodyComp body, PointerSample sample, bool allow)
        {
            int steps;
            int buttons = Poll(sample, allow, out steps);
            Point point = (sample.Buttons & 1) == 0 ? sample.Down : sample.World;
            int count = LevelManager.TotalScreens;
            if ((buttons & 1) != 0 && point.X >= 0 && point.X < 480 && point.Y >= -(count - 1) * 360 && point.Y < 360)
            {
                // the editor already inverted the camera paired with the displayed frame
                if (!held || point != last) last = anchor = point;
                var hitbox = body.GetHitbox();
                body.Position = new Vector2(anchor.X - hitbox.Width / 2, anchor.Y - hitbox.Height / 2);
                body.Velocity = Vector2.Zero;
                Camera.UpdateCamera(body.GetHitbox().Center);
                held = (sample.Buttons & 1) != 0;
            }
            else held = false;
            int target = Camera.CurrentScreen + steps;
            if (steps == 0 || target < 0 || target >= count) return;
            body.Position.Y -= steps * 360;
            body.Velocity = Vector2.Zero;
            Camera.UpdateCamera(body.GetHitbox().Center);
            if (held) anchor.Y -= steps * 360;
        }

        internal MouseState Prompt(PointerSample sample, bool allow, Rectangle area, Point size, Point client)
        {
            int steps;
            int buttons = Poll(sample, allow, out steps);
            if (!allow || !sample.Inside || area.Width <= 0 || area.Height <= 0 ||
                size.X <= 0 || size.Y <= 0 || client.X <= 0 || client.Y <= 0 ||
                sample.Local.X < 0 || sample.Local.X >= 480 || sample.Local.Y < 0 || sample.Local.Y >= 360)
                return new MouseState();
            // DebugJumpPrompt converts client pixels back through GetScreenSize and GetGameRect
            int x = (int)Math.Ceiling((area.X + sample.Local.X * area.Width / 480.0) * client.X / size.X);
            int y = (int)Math.Ceiling((area.Y + sample.Local.Y * area.Height / 360.0) * client.Y / size.Y);
            return new MouseState(x, y, sample.Wheel, (ButtonState)(buttons & 1), (ButtonState)((buttons >> 2) & 1),
                (ButtonState)((buttons >> 1) & 1), ButtonState.Released, ButtonState.Released);
        }
    }

    public static partial class Entry
    {
        private static void InstallPointer(OwnedPatches patches)
        {
            try
            {
                var debug = typeof(Game1).Assembly.GetType("JumpKing.Player.DebugTeleport", true);
                if (debug.GetField("last_scroll", OwnedPatches.Members).FieldType != typeof(int))
                    throw new NotSupportedException("Unknown native wheel state.");
                // God or multiplayer can suppress this component before we see it
                patches.Add(debug.GetMethod("Update", OwnedPatches.Members), prefix: Patch("DebugPointer"), priority: 0);
                current.pointerEnabled = true;
            }
            catch (Exception error)
            {
                Console.WriteLine("[Studio] Debug pointer unavailable: " + error.GetBaseException().Message);
                return;
            }

            try
            {
                var prompt = typeof(DebugJumpPrompt).Assembly.GetType("JKRuntime.Gameplay.DebugJumpPrompt+Prompt", true);
                patches.ReplaceCalls(prompt.GetMethod("Update", OwnedPatches.Members), typeof(Mouse).GetMethod("GetState", Type.EmptyTypes),
                    Patch("PromptMouse"), 1);
                patches.ReplaceCalls(prompt.GetMethod("get_Available", OwnedPatches.Members), typeof(Game).GetProperty("IsActive").GetGetMethod(),
                    Patch("PromptActive"), 1);
                current.promptEnabled = true;
            }
            catch (Exception error)
            {
                Console.WriteLine("[Studio] Debug jump prompt unavailable: " + error.GetBaseException().Message);
            }
        }

        private static bool DebugPointer(Component __instance, ref int ___last_scroll)
        {
            if (current == null) return true;
            try { return current.DebugPointer(__instance, ref ___last_scroll); }
            catch (Exception error)
            {
                current.PointerFault(error);
                return false;
            }
        }

        public static bool PromptActive(Game game)
        {
            if (current == null || !current.DrivesPointer) return game.IsActive;
            return current.promptEnabled && current.AcceptPointer();
        }

        public static MouseState PromptMouse()
        {
            if (current == null || !current.DrivesPointer) return Mouse.GetState();
            try { return current.PromptMouse(); }
            catch (Exception error)
            {
                current.promptEnabled = false;
                Console.WriteLine("[Studio] Debug jump prompt disabled: " + error.GetBaseException().Message);
                return new MouseState();
            }
        }
    }

    internal sealed partial class Session
    {
        internal bool pointerEnabled, promptEnabled;
        private bool handoff;
        private readonly LivePointer debugPointer = new LivePointer(), promptPointer = new LivePointer();

        // native DebugTeleport.Update has no focus check. even a brush stroke in Studio can move the king
        internal bool DrivesPointer
        {
            get
            {
                return DockOwnsInput || Game1.instance == null || !Game1.instance.IsActive;
            }
        }

        internal void PointerFault(Exception error)
        {
            if (!pointerEnabled) return;
            pointerEnabled = promptEnabled = false;
            Console.WriteLine("[Studio] Debug pointer disabled: " + error.GetBaseException().Message);
        }

        private bool NextInput()
        {
            // capture can arrive between ControllerManager.Update and DebugTeleport.Update
            // leave that first packet unread until the controller can accept it
            var data = wire.Data;
            return !AcceptKeys && FreshInput(data) &&
                !NativePause.IsPaused && !JKRuntime.UI.UIApi.IsOpen;
        }

        internal bool DebugPointer(Component component, ref int nativeWheel)
        {
            if (!DrivesPointer)
            {
                if (!handoff) return true;
                var physical = Mouse.GetState();
                nativeWheel = physical.ScrollWheelValue / 120;
                handoff = physical.LeftButton == ButtonState.Pressed;
                return !handoff;
            }
            handoff = true;
            PointerSample sample;
            if (pointerEnabled && GameLoop.m_player != null && PointerSample.Read(wire.Data, out sample) && !NextInput())
            {
                var body = GameLoop.m_player.m_body;
                if (ReferenceEquals(body, component.GetComponent<BodyComp>()))
                    debugPointer.Move(body, sample, AcceptPointer());
            }
            return false;
        }

        internal MouseState PromptMouse()
        {
            PointerSample sample;
            if (!promptEnabled || !PointerSample.Read(wire.Data, out sample) || NextInput()) return new MouseState();
            var game = Game1.instance;
            return promptPointer.Prompt(sample, AcceptPointer(), game.GetGameRect(), game.GetScreenSize(), game.Window.ClientBounds.Size);
        }
    }
}
