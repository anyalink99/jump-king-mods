using System;
using System.Reflection;
using JumpKing;
using JumpKing.API;
using JumpKing.BodyCompBehaviours;
using JumpKing.Level;
using JumpKing.Player;
using Microsoft.Xna.Framework;

namespace WorldsmithExtension.JumpPreview
{
    // shared by the draft worker and the live shadow. never move the real camera
    internal sealed partial class NativeWorld : ICollisionQuery
    {
        internal const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        private delegate bool CheckNative(int index, LevelScreen[] screens, int total, Rectangle box, out Rectangle overlap, out AggregateCollisionInfo info);
        private static readonly CheckNative Check = (CheckNative)Delegate.CreateDelegate(typeof(CheckNative),
            typeof(LevelManager).GetMethod("CheckCollisionInternal", Flags));
        internal readonly LevelScreen[] Screens;
        internal int Screen;
        internal NativeWorld(LevelScreen[] screens, int screen) { Screens = screens; Screen = screen; }

        internal bool TryTeleport(BehaviourContext context)
        {
            var body = context.BodyComp;
            var center = body.GetHitbox().Center;
            var room = Screens[Screen];
            if (!room.CanTeleport || center.X >= 0 && center.X <= 480)
                return false;
            bool left = center.X < 0;
            var link = room.IsTwoTeleports ? room.teleport[left ? 0 : 1] : Array.Find(room.teleport, t => t != null && t.IsEnabled);
            int next = link == null ? -1 : link.GetIndex0();
            if (next < 0 || next >= Screens.Length)
                throw new NotSupportedException("Invalid teleport target");
            int offset = 360 * (next - (int)(-(body.Position.Y - 360f) / 360f));
            body.Position.X += left ? 480 : -480;
            body.Position.Y = (int)body.Position.Y - offset;
            Screen = Math.Max(0, Math.Min(Screens.Length - 1, -(int)Math.Floor((center.Y - offset) / 360f)));
            context["TeleportedPlayer"] = new object();
            return true;
        }

        public void AdvanceCamera(BodyComp body)
        {
            if (body.IsOnBlock(typeof(SandBlock))) return;
            int target = -(int)Math.Floor(body.GetHitbox().Center.Y / 360f); float vy = body.Velocity.Y;
            if (target == Screen || vy == 0 || Math.Sign(target - Screen) != Math.Sign(-vy) || (vy < 0 && Math.Abs(vy) < 3)) return;
            Screen = Math.Max(0, Math.Min(Screens.Length - 1, target));
        }
        public AdvCollisionInfo GetCollisionInfo(Rectangle hitbox)
        {
            AggregateCollisionInfo result = null;
            for (int i = Math.Max(0, Screen - 1); i <= Math.Min(Screens.Length - 1, Screen + 1); i++)
            {
                var info = Screens[i].GetCollisionInfo(hitbox);
                if (result == null) { result = new AggregateCollisionInfo(info); continue; }
                result.AggregateCollidingBlocks(info.GetCollidedBlocks());
                if (i == Screen) result.AggregateWind = info.IsInWind();
                if (info.SlopeType != SlopeType.None) result.OverrideSlopeType = info.SlopeType;
                if (info.SlopeNormal != Vector2.Zero) result.OverrideSlopeNormal = info.SlopeNormal;
                result.AggregateIce |= info.Ice; result.AggregateSnow |= info.Snow;
                result.AggregateWater |= info.Water; result.AggregateSand |= info.Sand; result.AggregateQuark |= info.Quark;
            }
            return result;
        }
        public bool CheckCollision(Rectangle box, out Rectangle overlap, out AggregateCollisionInfo info)
        { return Check(Screen, Screens, Screens.Length, box, out overlap, out info); }
        public bool CheckCollision(Rectangle box, out Rectangle overlap, out AdvCollisionInfo info)
        { AggregateCollisionInfo aggregate; bool hit = CheckCollision(box, out overlap, out aggregate); info = aggregate; return hit; }
        public bool IsInWater(Rectangle box)
        {
            for (int i = Math.Max(0, Screen - 1); i <= Math.Min(Screens.Length - 1, Screen + 1); i++)
                if (Screens[i].GetCollisionInfo(box).Water) return true;
            return false;
        }
    }
}
