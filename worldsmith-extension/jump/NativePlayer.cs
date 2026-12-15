using System;
using System.Collections.Generic;
using JKRuntime.Simulation;
using JumpKing;
using JumpKing.API;
using JumpKing.BlockBehaviours;
using JumpKing.BodyCompBehaviours;
using JumpKing.Level;
using JumpKing.Player;
using Microsoft.Xna.Framework;

namespace WorldsmithExtension.JumpPreview
{
    internal sealed class NativeMemory
    {
        internal Vector2 LastVelocity;
        internal int LastScreen, History0, History1, History2, History3;
        internal bool Knocked, Water, PrevWater, Sand, Ice, Snow, Wind, JumpHeld, CanJump, Charging, WasGrounded, Splat, SplatDone;
        internal float Charge, AirCharge, SplatTime;
        internal bool Subframe, Buffered;
        internal int HeldTicks, Width = 18, Height = 26;
        internal double ExactHold;
    }

    // one controller per trace. only the body and its contact handlers are short lived
    internal sealed class NativePlayer
    {
        private const float Delta = 1f / 60;
        private const double Clock = .017;
        private readonly NativeWorld world;
        private readonly NativeMemory memory;
        private BodyComp body;
        private IsolatedIce ice;
        private float? takeoff;
        private long tick;

        internal Vector2 Position, Velocity;
        internal bool Grounded;

        internal NativePlayer(NativeWorld room, NativeMemory start, Vector2 position, Vector2 velocity, long ticks)
        {
            world = room;
            memory = start;
            Position = position;
            Velocity = velocity;
            Grounded = start.WasGrounded;
            tick = ticks;
        }

        internal static T Field<T>(object obj, string name) { return (T)obj.GetType().GetField(name, NativeWorld.Flags).GetValue(obj); }
        internal static void Set(object obj, string name, object value) { obj.GetType().GetField(name, NativeWorld.Flags).SetValue(obj, value); }
        internal static IBlockBehaviour Block(BodyComp body, Type type)
        { return Field<Dictionary<Type, IBlockBehaviour>>(body, "m_blockBehaviourLookup")[type]; }

        internal float? Step(int direction = 0, bool jump = false)
        {
            if (direction < -1 || direction > 1 || tick < 0 || tick == long.MaxValue)
                throw new ArgumentOutOfRangeException("Invalid jump direction or start tick");
            ++tick;
            takeoff = null;
            // reset the native frame context, including all transient slope and contact flags
            body = new BodyComp(Position, memory.Width, memory.Height) { Velocity = Velocity };
            Set(body, "_is_on_ground", Grounded);
            Set(body, "_last_velocity", memory.LastVelocity);
            Set(body, "_knocked", memory.Knocked);
            Set(body, "<LastScreen>k__BackingField", memory.LastScreen);
            var blocks = Field<LinkedList<IBlockBehaviour>>(body, "m_blockBehaviours");
            var lookup = Field<Dictionary<Type, IBlockBehaviour>>(body, "m_blockBehaviourLookup");
            ice = new IsolatedIce(body) { IsPlayerOnBlock = memory.Ice };
            blocks.Find(lookup[typeof(IceBlock)]).Value = ice;
            lookup[typeof(IceBlock)] = ice;
            lookup[typeof(SandBlock)].IsPlayerOnBlock = memory.Sand;
            lookup[typeof(SnowBlock)].IsPlayerOnBlock = memory.Snow;
            var water = (WaterBlockBehaviour)lookup[typeof(WaterBlock)];
            water.IsPlayerOnBlock = memory.Water;
            water.PrevIsPlayerOnBlock = memory.PrevWater;
            foreach (var block in blocks) ReplaceQuery(block);
            var context = Field<BehaviourContext>(body, "m_behaviourContext");
            context.FrameDelta = Delta;
            foreach (var stage in Field<LinkedList<IBodyCompBehaviour>>(body, "m_behaviours"))
            {
                string name = stage.GetType().Name;
                if (stage is WindVelocityUpdateBehaviour) { ApplyWind(); continue; }
                if (name == "CacheLastScreenBehaviour" || name == "WaterParticleSpawningBehaviour" || name == "PlayBumpSFXBehaviour") continue;
                if (name == "CapPositionBehaviour" || name == "HandlePlayerTeleportBehaviour") continue;
                ReplaceQuery(stage);
                if (!NativeResolution.Run(stage, context, world, 1.5f)) break;
                if (stage is UpdateXPositionFromVelocityBehaviour) CapAndTeleport(context);
            }
            Controls(direction, jump);
            world.AdvanceCamera(body);
            memory.LastVelocity = body.LastVelocity;
            memory.LastScreen = body.LastScreen;
            memory.Knocked = body.IsKnocked;
            memory.Water = water.IsPlayerOnBlock;
            memory.PrevWater = water.PrevIsPlayerOnBlock;
            memory.Ice = ice.IsPlayerOnBlock;
            memory.Snow = body.IsOnBlock(typeof(SnowBlock));
            memory.Sand = body.IsOnBlock(typeof(SandBlock));
            Position = body.Position;
            Velocity = body.Velocity;
            Grounded = body.IsOnGround;
            return takeoff;
        }

        private void ReplaceQuery(object value)
        {
            foreach (var field in value.GetType().GetFields(NativeWorld.Flags))
                if (field.FieldType == typeof(ICollisionQuery)) field.SetValue(value, world);
        }

        private void ApplyWind()
        {
            var screen = world.Screens[world.Screen];
            if (!screen.WindEndabled) memory.Wind = false;
            else if (body.IsOnGround || body.LastScreen > world.Screen) memory.Wind = true;
            if (memory.Wind && !body.IsOnBlock(typeof(SnowBlock)) && world.GetCollisionInfo(body.GetHitbox()).IsInWind())
                body.Velocity.X += NativeWind.Velocity(tick, Clock, 0, true, screen.WindIntensity, screen.WindDirection);
            Set(body, "<LastScreen>k__BackingField", world.Screen);
        }

        private void CapAndTeleport(BehaviourContext context)
        {
            if (world.Screens[world.Screen].CanTeleport)
            {
                world.TryTeleport(context);
                return;
            }
            float x = body.Position.X;
            int width = body.GetHitbox().Width;
            body.Position.X = Math.Max(-width / 2f, Math.Min(480 - width / 2, x));
            if (x != body.Position.X) context["CappedXPosition"] = new object();
        }

        private void Controls(int direction, bool jump)
        {
            var m = memory;
            if (m.Subframe) m.HeldTicks = m.JumpHeld ? Math.Min(10000, m.HeldTicks + 1) : 0;
            if (jump && !m.JumpHeld) m.CanJump = true;
            if (!jump) m.CanJump = false;
            m.JumpHeld = jump;
            bool ground = body.IsOnGround || body.IsOnBlock(typeof(SandBlock));
            if (ground && !m.WasGrounded && body.LastVelocity.Y == PlayerValues.MAX_FALL)
            { m.Splat = true; m.SplatTime = 0; m.SplatDone = false; m.Charging = false; m.Charge = 0; }
            m.WasGrounded = ground;
            if (m.Splat)
            {
                if (!ice.IsPlayerOnBlock) body.Velocity.X = 0;
                if (!m.SplatDone && body.IsOnGround) { m.SplatTime += Delta; m.SplatDone = m.SplatTime >= PlayerValues.SPLAT_TIME; }
                if (m.SplatDone && (jump || direction != 0)) { m.Splat = false; m.SplatTime = 0; }
                return;
            }
            if (!ground)
            {
                if (!m.Charging) return;
                m.AirCharge += Delta;
                if (m.AirCharge > 1f / 30f) { m.Charging = false; m.Charge = 0; return; }
            }
            else m.AirCharge = 0;
            m.History3 = m.History2; m.History2 = m.History1; m.History1 = m.History0; m.History0 = direction;
            if (m.Charging || m.CanJump)
            {
                if (!m.Charging) { m.Buffered = m.HeldTicks > 0; m.CanJump = false; m.Charge = 0; m.Charging = true; if (!ice.IsPlayerOnBlock) body.Velocity.X = 0; }
                if (!ice.IsPlayerOnBlock && body.IsOnGround) body.Velocity.X = 0;
                float multiplier = ((WaterBlockBehaviour)Block(body, typeof(WaterBlock))).GetWaterMultiplier();
                if (m.ExactHold > 0 && !m.Buffered && !jump)
                    m.Charge = SubframeTimer.FromFrames(m.ExactHold, multiplier, Delta * multiplier);
                else if (m.Subframe && !m.Buffered && !jump)
                    m.Charge = SubframeTimer.BeforeRelease(m.HeldTicks * Clock, multiplier, (double)(Delta * multiplier));
                m.Charge += Delta * multiplier;
                if (m.Charge >= PlayerValues.JUMP_TIME || !jump)
                {
                    float power = Math.Min(1, m.Charge / PlayerValues.JUMP_TIME);
                    int launchDirection = m.History0 != 0 ? m.History0 : m.History1 != 0 ? m.History1 : m.History2 != 0 ? m.History2 : m.History3;
                    m.Charging = false; m.Charge = 0; m.History0 = m.History1 = m.History2 = m.History3 = 0;
                    if (body.IsOnBlock(typeof(SnowBlock)) && power < .3f) { if (power <= .2f) return; power = .3f; }
                    body.Velocity.Y = PlayerValues.JUMP * power;
                    body.Velocity.X = Math.Max(-PlayerValues.SPEED, Math.Min(PlayerValues.SPEED, body.Velocity.X + launchDirection * PlayerValues.SPEED));
                    takeoff = power;
                }
                return;
            }
            if (!ground || (body.Velocity.Y < 0 && body.IsOnBlock(typeof(SandBlock)))) return;
            float target = direction * 1.5f;
            if (body.IsOnBlock(typeof(SnowBlock))) body.Velocity.X = 0;
            else if (ice.IsPlayerOnBlock)
            {
                if (target != 0 && (Math.Sign(target) != Math.Sign(body.Velocity.X) || Math.Abs(target) > Math.Abs(body.Velocity.X)))
                    body.Velocity.X = Approach(body.Velocity.X, target, PlayerValues.ICE_FRICTION * 2);
            }
            else body.Velocity.X = target;
        }

        private static float Approach(float value, float target, float step)
        { return value < target ? Math.Min(target, value + step) : Math.Max(target, value - step); }
        private sealed class IsolatedIce : IBlockBehaviour
        {
            private readonly BodyComp body;
            internal IsolatedIce(BodyComp value) { body = value; }
            public float BlockPriority { get { return 2; } }
            public bool IsPlayerOnBlock { get; set; }
            public float ModifyXVelocity(float x, BehaviourContext c) { return x; }
            public float ModifyYVelocity(float y, BehaviourContext c) { return y; }
            public float ModifyGravity(float g, BehaviourContext c) { return g; }
            public bool AdditionalXCollisionCheck(AdvCollisionInfo info, BehaviourContext c) { return false; }
            public bool AdditionalYCollisionCheck(AdvCollisionInfo info, BehaviourContext c) { return false; }
            public bool ExecuteBlockBehaviour(BehaviourContext c)
            { if (IsPlayerOnBlock) body.Velocity.X = Approach(body.Velocity.X, 0, PlayerValues.ICE_FRICTION); return true; }
        }
    }
}
