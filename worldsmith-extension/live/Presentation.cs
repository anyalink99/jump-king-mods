using System;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Threading;
using HarmonyLib;
using JKRuntime;
using JKRuntime.Gameplay;
using JKRuntime.Presentation;
using JumpKing;
using JumpKing.Controller;
using JumpKing.GameManager;
using JumpKing.Player;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wire = WorldsmithExtension.Live.LiveChannel;

namespace God
{
    public static partial class Entry
    {
        private static MethodInfo Patch(string name)
        {
            return typeof(Entry).GetMethod(name, OwnedPatches.Members);
        }

        private static void InstallView(OwnedPatches patches)
        {
            try
            {
                patches.Add(typeof(Game1).GetMethod("Draw", OwnedPatches.Members), prefix: Patch("BeforeFrame"), postfix: Patch("Presented"), priority: 0);
                current.framesEnabled = true;
            }
            catch (Exception e)
            {
                Console.WriteLine("[Studio] External view: " + e.GetBaseException().Message);
                current.Error(Wire.FrameError);
            }
            if (current.framesEnabled)
            {
                try
                {
                    patches.Add(typeof(Game1).GetMethod("DrawRenderTarget", OwnedPatches.Members), prefix: Patch("BeforeBlit"), priority: 800);
                }
                catch (Exception e)
                {
                    Console.WriteLine("[Studio] Using display-sized frames: " + e.GetBaseException().Message);
                }
                try
                {
                    // MonoGame resets render stats in Present, before this swap-chain-only part
                    patches.Add(typeof(GraphicsDevice).GetMethod("PlatformPresent", OwnedPatches.Members), prefix: Patch("WindowPresent"));
                }
                catch (Exception e)
                {
                    Console.WriteLine("[Studio] Keeping native window presentation: " + e.GetBaseException().Message);
                }
            }
            try
            {
                var pad = typeof(PadInstance).GetMethod("GetPadState", OwnedPatches.Members);
                patches.Add(typeof(ControllerManager).GetMethod("Update"), prefix: Patch("BeforeInput"), priority: 800);
                patches.Add(KeyboardType.GetMethod("GetPressedButtons", OwnedPatches.Members), prefix: Patch("KeyboardButtons"), priority: 800);
                patches.Add(pad, transpiler: Patch("PadFocus"), postfix: Patch("NeutralPad"), priority: 0);
                // MME may already wrap the focus getter. keep its result and leave the getter itself alone.
                patches.Add(typeof(GameLoop).GetMethod("MyRun", OwnedPatches.Members), transpiler: Patch("GameFocus"), priority: 0);
                current.inputEnabled = true;
                InstallControlAdapters(patches);
            }
            catch (Exception e)
            {
                Console.WriteLine("[Studio] External controls: " + e.GetBaseException().Message);
                current.Error(Wire.InputError);
            }
        }

        internal static IEnumerable<CodeInstruction> GameFocus(IEnumerable<CodeInstruction> codes)
        {
            return Focus(codes, false);
        }

        internal static IEnumerable<CodeInstruction> PadFocus(IEnumerable<CodeInstruction> codes)
        {
            return Focus(codes, true);
        }

        private static IEnumerable<CodeInstruction> Focus(IEnumerable<CodeInstruction> codes, bool pad)
        {
            int count = 0;
            foreach (var instruction in codes)
            {
                yield return instruction;
                var method = instruction.operand as MethodInfo;
                if (method == null || (method != typeof(Game).GetProperty("IsActive").GetGetMethod() &&
                    (pad || method.Name != "Focused" || method.DeclaringType.FullName != "MegaMappingExpansion.Construction.GameplayHooks")))
                    continue;
                yield return new CodeInstruction(OpCodes.Call, Patch(pad ? "AllowPad" : "AllowGame"));
                count++;
            }
            if (count != 1)
                throw new NotSupportedException("Unexpected focus check. Use the external game window.");
        }

        private static readonly Type KeyboardType = typeof(PadInstance).Assembly.GetType("JumpKing.Controller.KeyboardPad");
        private static readonly FieldInfo SteamOverlay = typeof(PadInstance).GetField("_steam_overlay_active", OwnedPatches.Members);
        public static bool AllowGame(bool active)
        {
            return current != null && current.DockOwnsInput ? current.AllowUpdate(GameLoop.m_player) : active;
        }
        public static bool AllowPad(bool active)
        {
            return current != null && current.DockOwnsInput ? current.AcceptKeys : active;
        }

        private static void NeutralPad(PadInstance __instance, ref PadState __result)
        {
            if (current != null && current.DockOwnsInput && !current.AllowButtons(__instance, __result))
                __result = new PadState();
        }

        private static void BeforeInput()
        {
            ReadControls(false);
        }

        private static void ReadControls(bool fast)
        {
            if (current == null)
                return;
            try
            {
                current.Input(SteamOverlay != null && KeyboardType != null && !(bool)SteamOverlay.GetValue(null), fast);
            }
            catch (Exception e)
            {
                current.Release();
                current.inputEnabled = false;
                current.Error(Wire.InputError);
                Console.WriteLine("[Studio] Input unavailable: " + e.GetBaseException().Message);
            }
        }

        // feed virtual keys before Jump King looks up the current bindings, including pause and menu actions
        private static bool KeyboardButtons(ref int[] __result)
        {
            if (current == null || !current.DockOwnsInput) return true;
            __result = current.AcceptKeys ? current.keyboard.Buttons : LiveKeyboard.None;
            return false;
        }

        private static void BeforeFrame(Game1 __instance)
        {
            if (current != null && __instance.contentManager != null)
                current.FirstPose(GameLoop.m_player, __instance.contentManager.playerSprites);
        }

        private static void Presented()
        {
            if (current != null)
                current.Present();
        }

        private static void BeforeBlit(Game1 __instance)
        {
            if (current != null) current.BeforeBlit(__instance.GraphicsDevice.Metrics);
        }

        private static bool WindowPresent(GraphicsDevice __instance)
        {
            return current == null || !current.PresentInStudio(__instance);
        }
    }

    // Tick sleeps before any input hooks run. the dock needs a live clock even when editing
    internal sealed class DockTiming
    {
        private Game owner;
        private TimeSpan previousSleep;
        private PresentationParameters output;
        private PresentInterval previousInterval;

        internal bool Active { get { return owner != null; } }

        internal bool CanSkipWindow(PresentationParameters display, bool parked, int mode)
        {
            // the runtime's 240 Hz sampler still uses a bounded fixed-step clock
            return parked && mode >= 2 && owner != null && owner.IsFixedTimeStep &&
                owner.TargetElapsedTime >= PresentationScheduling.Interval && display != null && !display.IsFullScreen;
        }

        internal void Attach(Game game, PresentationParameters display, bool externalClock)
        {
            if (owner != game)
            {
                Restore();
                owner = game;
                previousSleep = game.InactiveSleepTime;
            }
            else if (game.InactiveSleepTime != TimeSpan.Zero)
                previousSleep = game.InactiveSleepTime;
            game.InactiveSleepTime = TimeSpan.Zero;

            // Studio presents the image. don't make the hidden swap chain wait on a second refresh
            // keep the game's own clock and leave variable-step or fullscreen renderers alone
            if (externalClock || !game.IsFixedTimeStep || game.TargetElapsedTime.Ticks < TimeSpan.TicksPerSecond / 60 ||
                (display != null && display.IsFullScreen)) display = null;
            if (display != output)
            {
                RestoreInterval();
                output = display;
                if (display != null) previousInterval = display.PresentationInterval;
            }
            if (output != null && output.PresentationInterval != PresentInterval.Immediate)
            {
                previousInterval = output.PresentationInterval;
                output.PresentationInterval = PresentInterval.Immediate;
            }
        }

        private void RestoreInterval()
        {
            if (output != null && output.PresentationInterval == PresentInterval.Immediate)
                output.PresentationInterval = previousInterval;
            output = null;
        }

        internal void Restore()
        {
            RestoreInterval();
            if (owner != null && owner.InactiveSleepTime == TimeSpan.Zero)
                owner.InactiveSleepTime = previousSleep;
            owner = null;
        }
    }

    internal sealed class PreviewCadence
    {
        private const long Period = TimeSpan.TicksPerSecond / 60;
        private long deadline, cost;

        internal bool Due(long now) { return now + Period / 4 >= deadline; }
        internal void Reset(long next) { deadline = next; cost = 0; }

        internal void Advance(long start, long elapsed, bool staged)
        {
            // follow the clock, not the last blit. a late draw shouldn't cost the next one too
            // one slow read or an editor repaint isn't a reason to drop to 20 Hz
            // D3D11 already drops a copy when the staging ring is full. only pace blocking reads by cost
            cost = staged ? 0 : (cost * 7 + Math.Min(elapsed, 2 * Period)) / 8;
            long period = staged ? Period : Math.Max(2 * Period, Math.Min(cost * 4, 4 * Period));
            if (deadline == 0 || start - deadline >= period) deadline = start;
            deadline += period;
        }
    }

    internal sealed partial class Session
    {
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

        internal bool controls, inputEnabled, framesEnabled, viewing;
        internal readonly LiveKeyboard keyboard = new LiveKeyboard();
        private readonly HashSet<PadInstance> armedPads = new HashSet<PadInstance>();
        internal bool fastInput;
        private long nextFocus, sampleTime, retryDisplay;
        private int sampleDraws, sampleFrames;
        private GraphicsMetrics beforeBlit;
        private bool measured;
        private int frameId, dropped, frameErrors;
        private readonly DockTiming timing = new DockTiming();
        private readonly PreviewCadence cadence = new PreviewCadence();
        private readonly Readback readback = new Readback();
        private int appearance, alphaVersion, alphaW, alphaH, alphaDX, alphaDY;
        private long alphaRetry;

        internal void Error(int field)
        {
            wire.Data.Write(field, 1);
        }

        internal void Release()
        {
            viewing = false;
            ReleaseKeys();
            ReleaseSleep();
            cadence.Reset(0);
            sampleTime = 0;
        }

        internal void ReleaseSleep()
        {
            if (!timing.Active) return;
            timing.Restore();
            if (Owned(wire.Data)) wire.Data.Write(Wire.SleepSuppressed, 0);
        }

        private void ReleaseKeys()
        {
            var data = wire.Data;
            if (controls)
            {
                // a stalled editor can still have keys down. don't accept this capture again
                data.Write(Wire.InputRevoked, data.ReadInt32(Wire.Captured));
                if (fastInput) JKRuntime.Input.ResponsiveControls.ClearPending();
            }
            controls = false;
            armedPads.Clear();
            keyboard.Release();
            data.Write(Wire.Captured, 0);
        }

        internal bool DockOwnsInput
        {
            get
            {
                // the dock owns input during startup and frame loss too, even if Windows activates the game
                return viewing || controls || WindowParked || (wire.Data.ReadInt64(Wire.DockWindow) != 0 &&
                    Wire.Fresh(wire.Data.ReadInt64(Wire.OwnerTime), 5));
            }
        }

        private PlayerEntity firstUpdate, firstDraw;
        private static readonly FieldInfo playerSprite = typeof(PlayerEntity).GetField("m_sprite", OwnedPatches.Members);

        internal bool AllowUpdate(PlayerEntity actor)
        {
            // debug mode pauses on focus loss. the first entity tick sets the pose
            // and activates the link, so it can't wait for the link to be ready
            if (ready || !Available || actor == null || ReferenceEquals(firstUpdate, actor)) return viewing;
            firstUpdate = actor;
            return true;
        }

        internal void FirstPose(PlayerEntity actor, JKContentManager.PlayerSprites sprites)
        {
            // a paused launch can draw before either the pixel texture or the first animation tick
            if (actor == null || ReferenceEquals(firstDraw, actor) || playerSprite == null) return;
            if (playerSprite.GetValue(actor) == null)
            {
                if (sprites == null || sprites._CurrentSprites == null || sprites._CurrentSprites.regular == null) return;
                var idle = sprites.idle;
                if (idle == null) return;
                actor.SetSprite(idle);
            }
            firstDraw = actor;
        }

        internal bool AcceptKeys
        {
            get
            {
                var data = wire.Data;
                return controls && viewing && data.ReadInt32(Wire.Captured) == data.ReadInt32(Wire.KeySession) &&
                    Wire.LiveCapture(data, attempt);
            }
        }

        internal bool AllowButtons(PadInstance pad, PadState state)
        {
            if (!AcceptKeys) return false;
            if (armedPads.Contains(pad)) return true;
            // Studio only sends fresh keyboard presses. a physical controller may already be held
            if (pad.GetPad().GetSaveIdentifier() != "pc_keyboard_jump_king" && state.ToArray().Any(v => v)) return false;
            armedPads.Add(pad);
            return true;
        }

        // the foreground game can hand focus back even when Windows refuses Studio's Activate()
        private bool EditorActive(IntPtr editor, IntPtr foreground, int focus)
        {
            if (focus == host) return foreground == editor;
            if (focus != pid || Wire.Now < nextFocus || Game1.instance == null || foreground != Game1.instance.Window.Handle)
                return false;
            nextFocus = Wire.Now + TimeSpan.TicksPerSecond / 4;
            int process;
            if (GetWindowThreadProcessId(editor, out process) == 0 || process != host || IsIconic(editor) ||
                !IsWindowVisible(editor) || !IsWindowEnabled(editor) || GetForegroundWindow() != foreground)
                return false;
            if (!SetForegroundWindow(editor)) return false;
            // leave the real game drawable. minimizing it can stop the swap chain
            SetWindowPos(foreground, new IntPtr(1), 0, 0, 0, 0, 19);
            return true;
        }

        // the first frame and a blocked controller both used to wait for each other
        internal void MaintainView()
        {
            var data = wire.Data;
            var game = Game1.instance;
            int focus;
            var foreground = GetForegroundWindow();
            // the dock belongs to the session. focus and frame demand only control playback
            bool linked = !invalid && !closing && framesEnabled && game != null && Owned(data) &&
                Wire.Age(data.ReadInt64(Wire.OwnerTime)) <= 1200 && data.ReadInt32(Wire.FrameError) == 0;
            IntPtr editor = linked ? new IntPtr(data.ReadInt64(Wire.DockWindow)) : IntPtr.Zero;
            bool active = editor != IntPtr.Zero && GetWindowThreadProcessId(foreground, out focus) != 0 &&
                EditorActive(editor, foreground, focus);
            UpdateWindow(editor == IntPtr.Zero ? IntPtr.Zero : game.Window.Handle, editor);
            viewing = ready && active && Wire.Age(data.ReadInt64(Wire.Watch)) <= 350;
            if (viewing)
            {
                bool attach = !timing.Active;
                bool externalClock = FrameComposition.HasExternalPresentation ||
                    PresentationScheduling.IsHighRefresh("smooth-camera") || PresentationScheduling.IsHighRefresh("jk-runtime.smooth-rendering") ||
                    PresentationScheduling.IsHighRefresh("jk-runtime.responsive-controls");
                timing.Attach(game, game.GraphicsDevice.PresentationParameters, externalClock);
                if (attach) data.Write(Wire.SleepSuppressed, 1);
            }
            else
            {
                ReleaseSleep();
                if (controls) ReleaseKeys();
            }
        }

        private bool FreshInput(MemoryMappedViewAccessor data)
        {
            return viewing && inputEnabled && ready && !invalid && !closing && Owned(data) &&
                Wire.LiveCapture(data, attempt) && Wire.Age(data.ReadInt64(Wire.FrameTime)) <= 400 &&
                Wire.Age(data.ReadInt64(Wire.OwnerTime)) <= 1200 &&
                GetForegroundWindow().ToInt64() == data.ReadInt64(Wire.DockWindow) &&
                JKRuntime.World.WorldControl.Owner == null;
        }

        internal bool AcceptPointer()
        {
            return AcceptKeys && FreshInput(wire.Data) &&
                !NativePause.IsPaused && !JKRuntime.UI.UIApi.IsOpen;
        }

        internal void Input(bool allowed, bool fast = false)
        {
            var data = wire.Data;
            int session = data.ReadInt32(Wire.KeySession);
            if (!allowed) viewing = false;
            if (controls && session != data.ReadInt32(Wire.Captured)) ReleaseKeys();
            if (!FreshInput(data) || session != data.ReadInt32(Wire.KeySession))
            {
                ReleaseKeys();
                return;
            }
            controls = true;
            // the fast menu samples before the simulation tick. don't consume a fresh edge in between
            if (fast || !fastInput || !JKRuntime.Input.ResponsiveControls.Active)
                keyboard.Read(data);
            data.Write(Wire.Captured, session);
        }

        // mirror the native Sprite.Draw center calculation, before the screen transform
        internal static void Composite(byte[] alpha, int stride, int left, int top, int width, int height,
            Color[] pixels, SpriteEffects flip, int opacity)
        {
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int u = (flip & SpriteEffects.FlipHorizontally) == 0 ? x : width - x - 1;
                    int v = (flip & SpriteEffects.FlipVertically) == 0 ? y : height - y - 1;
                    int a = pixels[v * width + u].A * opacity / 255, i = (top + y) * stride + left + x;
                    alpha[i] = (byte)(a + alpha[i] * (255 - a) / 255);
                }
        }

        private void Appearance(MemoryMappedViewAccessor data, int room)
        {
            if (Wire.Now < alphaRetry)
                return;
            try
            {
                var frame = PlayerAppearance.Resolve(GameLoop.m_player);
                data.Write(Wire.Facing, (frame.Facing & SpriteEffects.FlipHorizontally) != 0 ? 1 : 0);
                if (frame.Sprite == null || !PlayerAppearance.IsStatic(frame.Sprite))
                    throw new NotSupportedException();
                int key = PlayerAppearance.Signature(frame.Sprite) ^ (int)frame.Facing ^ frame.Revision.GetHashCode();
                if (appearance != key || alphaW == 0)
                {
                    var layers = PlayerAppearance.Layers(frame.Sprite).Where(s => s != null && s.texture != null).ToArray();
                    Rectangle union = Rectangle.Empty;
                    var areas = new List<Rectangle>();
                    foreach (var sprite in layers)
                    {
                        var r = sprite.source;
                        var pos = -(r.Size.ToVector2() * sprite.center);
                        r.Location = new Point((int)Math.Floor(pos.X), (int)Math.Floor(pos.Y));
                        union = union.IsEmpty ? r : Rectangle.Union(union, r);
                        areas.Add(r);
                    }
                    if (union.Width < 1 || union.Width > 256 || union.Height < 1 || union.Height > 256)
                        throw new NotSupportedException();
                    var alpha = new byte[union.Width * union.Height];
                    for (int i = 0; i < layers.Length; i++)
                    {
                        var layer = layers[i];
                        var area = areas[i];
                        var pixels = new Color[area.Width * area.Height];
                        layer.texture.GetData(0, layer.source, pixels, 0, pixels.Length);
                        Composite(alpha, union.Width, area.X - union.X, area.Y - union.Y, area.Width, area.Height, pixels, frame.Facing, layer.GetColor().A);
                    }
                    data.WriteArray(Wire.Alpha, alpha, 0, alpha.Length);
                    alphaDX = union.X;
                    alphaDY = union.Y;
                    alphaW = union.Width;
                    alphaH = union.Height;
                    appearance = key;
                    data.Write(Wire.AlphaVersion, ++alphaVersion);
                }
                data.Write(Wire.AlphaX, (int)frame.WorldAnchor.X + alphaDX);
                data.Write(Wire.AlphaY, (int)(frame.WorldAnchor.Y + (room - 1) * 360) + alphaDY);
                data.Write(Wire.AlphaW, alphaW);
                data.Write(Wire.AlphaH, alphaH);
            }
            catch
            {
                data.Write(Wire.AlphaW, 0);
                data.Write(Wire.AlphaH, 0);
                alphaW = 0;
                alphaRetry = Wire.Now + TimeSpan.TicksPerSecond / 2;
            }
        }

        private void Publish(Readback.Stamp frame, int[] pixels)
        {
            var data = wire.Data;
            if (frame.Attempt != attempt || Wire.Age(frame.When) > 400)
                return;
            int id = ++frameId;
            int slot = Wire.Frames + (id & 1) * Wire.Slot;
            data.Write(slot, -id);
            Thread.MemoryBarrier();
            data.Write(slot + 4, frame.Attempt);
            data.Write(slot + 8, frame.Room);
            data.Write(slot + 12, frame.Revision);
            data.Write(slot + 16, frame.When);
            data.Write(slot + 24, frame.Area.X);
            data.Write(slot + 28, frame.Area.Y);
            data.Write(slot + 32, frame.Area.Width);
            data.Write(slot + 36, frame.Area.Height);
            data.WriteArray(slot + 64, frame.Charts, 0, frame.Charts.Length);
            Wire.CopyFrame(data, slot, pixels, true);
            Thread.MemoryBarrier();
            data.Write(slot, id);
            data.Write(Wire.FrameTime, frame.When);
            data.Write(Wire.Frame, id);
            data.Write(Wire.FrameMode, readback.Mode);
            data.Write(Wire.FrameError, 0);
            frameErrors = 0;
            wire.FrameReady.Set();
        }

        internal void BeforeBlit(GraphicsMetrics metrics)
        {
            beforeBlit = metrics;
            measured = true;
        }

        internal bool PresentInStudio(GraphicsDevice device)
        {
            if (!timing.Active || !ready || closing || invalid || !framesEnabled)
                return false;
            try
            {
                var data = wire.Data;
                if (!Owned(data)) return false;
                int consumed = data.ReadInt32(Wire.Consumed);
                // even Present(0) can be throttled on a background swap chain. Studio already
                // has the frame, so submit just the GPU work while it's the only display
                bool submitted = viewing && Wire.Now >= retryDisplay && Game1.instance != null && Game1.instance.GraphicsDevice == device &&
                    timing.CanSkipWindow(device.PresentationParameters, WindowParked, readback.Mode) &&
                    data.ReadInt64(Wire.DockWindow) != 0 && consumed != 0 && unchecked((uint)(frameId - consumed)) <= 24 &&
                    Wire.Age(data.ReadInt64(Wire.Watch)) <= 350 && Wire.Age(data.ReadInt64(Wire.FrameTime)) <= 400 &&
                    Wire.Age(data.ReadInt64(Wire.OwnerTime)) <= 1200 && readback.Flush(device);
                data.Write(Wire.SleepSuppressed, submitted ? 2 : 1);
                return submitted;
            }
            catch (Exception e)
            {
                if (Wire.Now >= retryDisplay)
                {
                    retryDisplay = Wire.Now + TimeSpan.TicksPerSecond * 5;
                    Console.WriteLine("[Studio] Resuming window presentation: " + e.GetBaseException().Message);
                }
                return false;
            }
        }

        private void MeasureFrame(MemoryMappedViewAccessor data, long start)
        {
            long elapsed = start - sampleTime;
            if (sampleTime != 0 && elapsed < TimeSpan.TicksPerSecond) { ++sampleDraws; return; }
            if (sampleTime != 0)
            {
                double hz = TimeSpan.TicksPerSecond / (double)elapsed;
                data.Write(Wire.DrawRate, (int)Math.Round(sampleDraws * hz));
                data.Write(Wire.CaptureRate, (int)Math.Round((frameId - sampleFrames) * hz));
            }
            sampleDraws = 1;
            sampleTime = start;
            sampleFrames = frameId;
        }

        internal void Present()
        {
            bool observed = measured;
            measured = false;
            if (closing || !ready || invalid || !framesEnabled || !Owned(wire.Data))
                return;
            var data = wire.Data;
            long start = Wire.Now;
            MeasureFrame(data, start);
            if (!cadence.Due(start)) return;
            try
            {
                var game = Game1.instance;
                int room = Camera.CurrentScreen + 1;
                var area = game.GetGameRect();
                var frame = game.GetScreenSize();
                if (JumpGame.screenShakeManager != null)
                    area.Location += JumpGame.screenShakeManager.GetOffset();
                var center = new Vector2(240, 180);
                var offset = FrameComposition.ProjectWorld(center - new Vector2(0, (room - 1) * 360)) - center;
                data.Write(Wire.CameraX, offset.X);
                data.Write(Wire.CameraY, offset.Y);
                data.Write(Wire.FrameW, frame.X);
                data.Write(Wire.FrameH, frame.Y);
                data.Write(Wire.GameX, area.X);
                data.Write(Wire.GameY, area.Y);
                data.Write(Wire.GameW, area.Width);
                data.Write(Wire.GameH, area.Height);
                data.Write(Wire.ProcessTime, start);
                if (Wire.Age(data.ReadInt64(Wire.Watch)) > 350 || Wire.Age(data.ReadInt64(Wire.OwnerTime)) > 1200)
                {
                    readback.Reset();
                    cadence.Reset(start + TimeSpan.TicksPerSecond / 30);
                    return;
                }
                var stamp = new Readback.Stamp { When = start, Room = room, Area = area, Attempt = attempt, Revision = applied };
                stamp.Project(terrain.Count);
                var now = game.GraphicsDevice.Metrics;
                bool simple = observed && Readback.SimpleBlit(now.DrawCount - beforeBlit.DrawCount,
                    now.SpriteCount - beforeBlit.SpriteCount, FrameComposition.HasExternalPresentation, FrameComposition.Style);
                if (!readback.Draw(game.GraphicsDevice, stamp, Publish, simple))
                    data.Write(Wire.Dropped, ++dropped);
                long elapsed = Wire.Now - start;
                data.Write(Wire.FrameCost, (int)Math.Min(int.MaxValue, elapsed / 10));
                cadence.Advance(start, elapsed, readback.Mode >= 2);
            }
            catch (Exception e)
            {
                if (frameErrors++ == 0)
                    Console.WriteLine("[Studio] Frame unavailable: " + e.GetBaseException().Message);
                data.Write(Wire.FrameError, 1);
                Release();
                readback.Reset();
                cadence.Reset(start + TimeSpan.TicksPerSecond);
            }
        }
    }
}
