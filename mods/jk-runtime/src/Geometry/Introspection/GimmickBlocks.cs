using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using JumpKing.API;
using JumpKing.Level;
using Microsoft.Xna.Framework;

namespace JKRuntime.Inspection
{
    // core block copying and factory/hook helpers used by both MaterialBlocks and Inspector
    internal static class GimmickBlocks
    {
        internal static readonly FieldInfo Screens = typeof(LevelManager).GetField("m_screens", OwnedPatches.Members);
        internal static readonly FieldInfo Hitboxes = typeof(LevelScreen).GetField("m_hitboxes", OwnedPatches.Members);
        private static readonly FieldInfo Factories = typeof(LevelManager).GetField("BlockFactories", OwnedPatches.Members);
        private static readonly MethodInfo Clone = typeof(object).GetMethod("MemberwiseClone", OwnedPatches.Members);
        private static readonly HashSet<MethodInfo> hooked = new HashSet<MethodInfo>();
        private static JKRuntime.OwnedPatches harmony;
        private static bool installed;
        internal static string HookStatus = "Block observation has not started";

        internal static IBlockFactory[] ReadFactories()
        { return ((IEnumerable<IBlockFactory>)Factories.GetValue(null)).ToArray(); }

        internal static void Install()
        {
            if (installed) return;
            try { BlockObservation.Install(); installed = true; HookStatus = BlockObservation.Status; }
            catch (Exception error) { HookStatus = "Loaded geometry only: " + error.GetBaseException().Message; }
        }

        internal static void HookGetter(MethodInfo target, MethodInfo callback)
        {
            if (hooked.Contains(target)) return;
            if (harmony == null) harmony = new OwnedPatches("jk-runtime.inspector.overrides");
            harmony.Add(target, postfix: callback); hooked.Add(target);
        }

        internal static string RGB(Color c) { return c.R + "," + c.G + "," + c.B; }

        internal static bool CanCopy(IBlock block, out string reason)
        {
            reason = null;
            if (block == null) { reason = "Metadata-only factory result. Inspect its live screen state; no collider to copy."; return false; }
            if (block.GetType() == typeof(SlopeBlock)) return true;
            var rectangles = new List<FieldInfo>();
            for (Type type = block.GetType(); type != null && type != typeof(object); type = type.BaseType)
                foreach (var field in type.GetFields(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (field.FieldType == typeof(Rectangle)) rectangles.Add(field);
                    else if (!Scalar(field.FieldType)) { reason = "Block owns non-scalar instance state: " + field.Name; return false; }
            if (rectangles.Count == 0 || rectangles.Any(f => (Rectangle)f.GetValue(block) != block.GetRect()))
            { reason = "Block does not expose one consistent rectangular collider."; return false; }
            return true;
        }

        private static bool Scalar(Type type)
        { return (type.IsPrimitive && type != typeof(IntPtr) && type != typeof(UIntPtr)) || type.IsEnum || type == typeof(decimal) || type == typeof(Color) || type == typeof(string); }

        internal static IBlock Copy(IBlock source, Rectangle rect)
        {
            string reason; if (!CanCopy(source, out reason)) throw new InvalidOperationException(reason);
            if (source.GetType() == typeof(SlopeBlock)) {
                var slope = (SlopeBlock)source;
                var copySlope = Geometry.NativeWorldGeometry.CopySlopeCollision(slope);
                var old = slope.GetRect();
                if (old == rect) return copySlope;
                if (old.Width <= 0 || old.Height <= 0) throw new InvalidOperationException("Cannot resize an empty slope");
                var field = typeof(SlopeBlock).GetField("m_lines", OwnedPatches.Members);
                var lines = (ErikMaths.Line[])field.GetValue(copySlope);
                for (int i = 0; i < lines.Length; i++) {
                    lines[i].p0 = Scale(lines[i].p0, old, rect);
                    lines[i].p1 = Scale(lines[i].p1, old, rect);
                }
                typeof(SlopeBlock).GetField("m_box", OwnedPatches.Members).SetValue(copySlope, rect);
                return copySlope;
            }
            var copy = (IBlock)Clone.Invoke(source, null);
            for (Type type = copy.GetType(); type != null && type != typeof(object); type = type.BaseType)
                foreach (var field in type.GetFields(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (field.FieldType == typeof(Rectangle)) field.SetValue(copy, rect);
            return copy;
        }

        private static Point Scale(Point point, Rectangle from, Rectangle to)
        { return new Point(to.X + (int)Math.Round((double)(point.X - from.X) * to.Width / from.Width),
            to.Y + (int)Math.Round((double)(point.Y - from.Y) * to.Height / from.Height)); }
    }
}
