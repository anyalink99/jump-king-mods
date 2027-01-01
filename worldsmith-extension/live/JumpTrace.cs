using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Reflection;
using System.Threading;
using JumpKing;
using JumpKing.Level;
using JumpKing.Player;
using JumpKing.Controller;
using JumpKing.GameManager;
using JumpKing.BodyCompBehaviours;
using JumpKing.BlockBehaviours;
using JumpKing.API;
using JKRuntime.Simulation;
using WorldsmithExtension.JumpPreview;
using Wire = WorldsmithExtension.Live.LiveChannel;

namespace WorldsmithExtension.JumpPreview
{
    internal sealed partial class NativeWorld : INativeFlightWorld, INativeFlightWind, INativeFlightTeleports
    {
        readonly HashSet<int> approved = new HashSet<int>();
        internal long StartTick;
        internal float Legacy;
        internal double TickDuration;
        int INativeFlightWorld.Screen
        {
            get
            {
                return Screen;
            }
        }

        public bool HasTeleport
        {
            get
            {
                return Screens[Screen].CanTeleport;
            }
        }

        public bool WindEnabled
        {
            get
            {
                return Screens[Screen].WindEndabled;
            }
        }

        public float WindVelocity(int tick)
        {
            var room = Screens[Screen];
            return NativeWind.Velocity(StartTick + tick, TickDuration, Legacy, WindEnabled, room.WindIntensity, room.WindDirection);
        }

        public void ValidateScreen()
        {
            if (Screen < 0 || Screen >= Screens.Length)
                throw new NotSupportedException();
            for (int i = Math.Max(0, Screen - 1); i <= Math.Min(Screens.Length - 1, Screen + 1); i++)
            {
                if (approved.Contains(i))
                    continue;
                var blocks = JKRuntime.Geometry.NativeWorldGeometry.ReadBlocks(Screens[i]);
                if (blocks.Length > 12000)
                    throw new NotSupportedException();
                foreach (var block in blocks)
                {
                    var t = block.GetType();
                    if (t != typeof(BoxBlock) && t != typeof(SlopeBlock) && t != typeof(IceBlock) && t != typeof(SnowBlock) && t != typeof(SandBlock) && t != typeof(WaterBlock) && t != typeof(NoWindBlock) && t != typeof(QuarkBlock))
                        throw new NotSupportedException();
                }

                approved.Add(i);
            }
        }

        public void HandleTeleport(BehaviourContext context)
        {
            if (TryTeleport(context)) ValidateScreen();
        }
    }
}

namespace God
{
    internal sealed partial class Session
    {
        static readonly FieldInfo jumpState = typeof(PlayerEntity).GetField("m_jump_state", NativeWorld.Flags);
        static readonly FieldInfo timerInfo = typeof(JumpState).GetField("m_timer", NativeWorld.Flags);
        static readonly FieldInfo inputHistory = typeof(JumpState).GetField("m_left_right_input_buffer", NativeWorld.Flags);
        static readonly FieldInfo bodyBlocks = typeof(BodyComp).GetField("m_blockBehaviourLookup", NativeWorld.Flags);
        static readonly FieldInfo pipeline = typeof(BodyComp).GetField("m_behaviours", NativeWorld.Flags);
        static readonly FieldInfo windEnabled = typeof(WindVelocityUpdateBehaviour).GetField("m_wind_enabled", NativeWorld.Flags);
        int jumpSequence, priorAttempt, priorApplied, held, samples, forecastCount, afterContact, jumpSerial;
        bool charged, tracking;
        bool buffered;
        int pressed;
        float airCharge, previousY;
        void WriteStart(MemoryMappedViewAccessor data, BodyComp body, JumpState state)
        {
            int history = 85;
            if (charged)
            {
                var input = inputHistory.GetValue(state);
                var type = input.GetType();
                int count = (int)type.GetProperty("ValidCount", NativeWorld.Flags).GetValue(input, null);
                var get = type.GetMethod("GetItem", NativeWorld.Flags);
                for (int i = 0; i < Math.Min(4, count); i++)
                {
                    int dir = ((InputComponent.State)get.Invoke(input, new object[] { i })).dpad.X;
                    history = history & ~(3 << (2 * i)) | (dir + 1) << (2 * i);
                }
            }

            bool wind = false;
            foreach (var b in (LinkedList<IBodyCompBehaviour>)pipeline.GetValue(body))
                if (b is WindVelocityUpdateBehaviour)
                {
                    wind = (bool)windEnabled.GetValue(b);
                    break;
                }

            var lookup = (Dictionary<Type, IBlockBehaviour>)bodyBlocks.GetValue(body);
            var water = (WaterBlockBehaviour)lookup[typeof(WaterBlock)];
            int flags = 1 | (water.IsPlayerOnBlock ? 2 : 0) | (water.PrevIsPlayerOnBlock ? 4 : 0) | (body.IsOnBlock(typeof(SnowBlock)) ? 8 : 0) | (body.IsOnBlock(typeof(IceBlock)) ? 16 : 0) | (body.IsOnBlock(typeof(SandBlock)) ? 32 : 0) | (wind ? 64 : 0) | (body.IsKnocked ? 128 : 0) | (buffered ? 256 : 0) | (body.IsOnGround ? 512 : 0);
            data.Write(Wire.JumpHistory, history);
            data.Write(Wire.JumpFlags, flags);
            data.Write(Wire.JumpLastScreen, body.LastScreen);
            data.Write(Wire.JumpTicks, JKRuntime.State.GameClock.ReadCurrent().Ticks);
            data.Write(Wire.JumpTimer, charged ? (float)timerInfo.GetValue(state) : 0f);
            data.Write(Wire.JumpAirTime, airCharge);
            data.Write(Wire.JumpVx, body.LastVelocity.X);
            data.Write(Wire.JumpVy, body.LastVelocity.Y);
        }

        BodyComp ghost;
        NativeWorld flight;
        static void Pose(MemoryMappedViewAccessor data, int address, BodyComp body, int screen, int flags)
        {
            var hit = body.GetHitbox();
            data.Write(address, screen + 1);
            data.Write(address + 4, body.Position.X + hit.Width * .5f);
            data.Write(address + 8, body.Position.Y + hit.Height);
            data.Write(address + 12, body.Velocity.X);
            data.Write(address + 16, body.Velocity.Y);
            data.Write(address + 20, flags);
        }

        partial void SampleJump(MemoryMappedViewAccessor data, int attempt)
        {
            if (data.ReadInt32(Wire.Paused) != 0)
                return;
            data.Write(Wire.Jump, ++jumpSequence);
            Thread.MemoryBarrier();
            try
            {
                if (attempt != priorAttempt || priorApplied != applied)
                {
                    tracking = charged = false;
                    ghost = null;
                    flight = null;
                    pressed = 0;
                    airCharge = 0;
                    buffered = false;
                    held = samples = forecastCount = 0;
                    priorAttempt = attempt;
                    priorApplied = applied;
                }

                var player = GameLoop.m_player;
                var body = player.m_body;
                var state = jumpState == null ? null : jumpState.GetValue(player) as JumpState;
                bool charging = state != null && state.IsRunning();
                if (charging && !charged)
                    buffered = pressed > 1;
                pressed = ControllerManager.instance.GetPadState().jump ? Math.Min(4096, pressed + 1) : 0;
                bool lifted = charged && !charging && body.Velocity.Y < 0;
                bool ground = body.IsOnGround && body.Velocity.Y >= 0;
                bool settled = ground && (!body.IsOnBlock(typeof(SandBlock)) || Math.Abs(body.Position.Y - previousY) < .001f);
                previousY = body.Position.Y;
                if (lifted)
                {
                    tracking = true;
                    afterContact = samples = forecastCount = 0;
                    jumpSerial++;
                    ghost = null;
                    flight = null;
                    data.Write(Wire.JumpFrames, held);
                    data.Write(Wire.JumpCode, 0);
                    if (data.ReadInt32(Wire.JumpWatch) != 0)
                    {
                        try
                        {
                            var clock = JKRuntime.State.GameClock.ReadCurrent();
                            flight = new NativeWorld(JKRuntime.Geometry.NativeWorldGeometry.ReadScreens(), Camera.CurrentScreen)
                            {
                                StartTick = clock.Ticks,
                                TickDuration = Game1.instance.TargetElapsedTime.TotalSeconds,
                                Legacy = clock.Time
                            };
                            flight.ValidateScreen();
                            ghost = NativeFlightSimulation.CreateShadow(body, flight);
                            Pose(data, Wire.JumpForecast, ghost, flight.Screen, 32);
                            forecastCount = 1;
                        }
                        catch (Exception)
                        {
                            ghost = null;
                            flight = null;
                            data.Write(Wire.JumpCode, 1);
                        }
                    }
                }

                held = charging ? (charged ? held + 1 : 1) : 0;
                charged = charging;
                if (tracking)
                {
                    Pose(data, Wire.JumpActual + samples * Wire.JumpPointStride, body, Camera.CurrentScreen, lifted ? 32 : settled ? 16 | (afterContact == 0 ? 4 : 0) : 0);
                    samples++;
                    if (settled)
                        afterContact++;
                    else
                        afterContact = 0;
                    if (afterContact >= 4 || samples >= Wire.JumpMaxPoints)
                        tracking = false;
                }

                if (ghost != null)
                {
                    long stop = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 1200;
                    for (int i = 0; i < 8 && Stopwatch.GetTimestamp() < stop; i++)
                    {
                        float beforeY = ghost.Position.Y;
                        NativeFlightSimulation.AdvanceShadow(ghost, 1f / 60);
                        flight.AdvanceCamera(ghost);
                        bool hit = ghost.IsOnGround && ghost.LastVelocity.Y >= 0 && (!ghost.IsOnBlock(typeof(SandBlock)) || Math.Abs(ghost.Position.Y - beforeY) < .001f);
                        Pose(data, Wire.JumpForecast + forecastCount * Wire.JumpPointStride, ghost, flight.Screen, hit ? 20 : 0);
                        if (++forecastCount >= Wire.JumpMaxPoints || hit)
                        {
                            ghost = null;
                            flight = null;
                            break;
                        }
                    }
                }

                data.Write(Wire.JumpAttempt, attempt);
                data.Write(Wire.JumpRevision, applied);
                data.Write(Wire.JumpSerial, jumpSerial);
                data.Write(Wire.JumpCount, samples);
                data.Write(Wire.JumpEstimate, forecastCount);
                data.Write(Wire.JumpHeld, held);
                Pose(data, Wire.JumpFeet, body, Camera.CurrentScreen, ground ? 16 : 0);
                airCharge = charged && !ground ? airCharge + 1f / 60f : 0;
                data.Write(Wire.JumpFlags, 0);
                if (data.ReadInt32(Wire.JumpWatch) != 0)
                    try
                    {
                        WriteStart(data, body, state);
                    }
                    catch (Exception)
                    {
                        data.Write(Wire.JumpFlags, 0);
                    }
            }
            catch (Exception)
            {
                ghost = null;
                flight = null;
                data.Write(Wire.JumpCode, 2);
            }
            finally
            {
                Thread.MemoryBarrier();
                data.Write(Wire.Jump, ++jumpSequence);
            }
        }
    }
}
