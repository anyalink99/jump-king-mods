using System;
using System.Runtime.Serialization;
using ErikMaths;
using JumpKing.Level;
using Microsoft.Xna.Framework;

namespace JKRuntime.Geometry
{
    /// <summary>Native geometry access and observed factory construction. Arrays are copied, blocks remain live</summary>
    public static class NativeWorldGeometry
    {
        /// <summary>Creates a block through its registered factory and records its source for geometry readers.</summary>
        public static IBlock CreateBlock(JumpKing.API.IBlockFactory factory, Color colour, Rectangle bounds,
            JumpKing.Workshop.Level level, JumpKing.Level.Sampler.LevelTexture texture, int screen, int x, int y)
        {
            RuntimeApi.Kernel.CheckThread();
            if (factory == null) throw new ArgumentNullException("factory");
            return JKRuntime.Inspection.BlockObservation.CreateBlock(factory, colour, bounds, level, texture, screen, x, y);
        }

        /// <summary>Reads stored bounds of exact native block types without calling block code or boxing.
        /// False means unknown geometry, including subclasses, never use it as evidence of empty space</summary>
        public static bool TryReadNativeBounds(IBlock block, out Rectangle bounds)
        {
            RuntimeApi.Kernel.CheckThread();
            bounds = default(Rectangle);
            if (block == null) return false;
            var type = block.GetType();
            if (type == typeof(SlopeBlock))
            {
                if (NativeGameMembers.GetSlopeBox == null) return false;
                bounds = NativeGameMembers.GetSlopeBox((SlopeBlock)block);
                return true;
            }
            if (type == typeof(QuarkBlock))
            {
                if (NativeGameMembers.GetQuarkCollider == null) return false;
                bounds = NativeGameMembers.GetQuarkCollider((QuarkBlock)block);
                return true;
            }
            if (type == typeof(BoxBlock) || type == typeof(IceBlock) || type == typeof(SnowBlock)
                || type == typeof(SandBlock) || type == typeof(WaterBlock) || type == typeof(NoWindBlock))
            {
                if (NativeGameMembers.GetBoxCollider == null) return false;
                bounds = NativeGameMembers.GetBoxCollider((BoxBlock)block);
                return true;
            }
            return false;
        }

        public static void ValidateContract()
        {
            if (!NativeGameMembers.HasWorldGeometryContract)
                throw new NotSupportedException("Native world geometry contract unavailable");
        }

        public static LevelScreen[] ReadScreens()
        {
            RuntimeApi.Kernel.CheckThread();
            ValidateContract();
            var value = NativeGameMembers.GetLoadedScreens();
            if (value == null) throw new InvalidOperationException("No loaded native screens");
            return (LevelScreen[])value.Clone();
        }

        internal static LevelScreen[] LoadedScreens
        {
            get { RuntimeApi.Kernel.CheckThread(); ValidateContract(); return NativeGameMembers.GetLoadedScreens(); }
        }

        public static IBlock[] ReadBlocks(LevelScreen screen)
        { return (IBlock[])BlocksView(screen).Clone(); }

        // Runtime readers borrow the live array only for this synchronous query
        internal static IBlock[] BlocksView(LevelScreen screen)
        {
            RuntimeApi.Kernel.CheckThread();
            ValidateContract();
            if (screen == null) throw new ArgumentNullException("screen");
            var value = NativeGameMembers.GetScreenBlocks(screen);
            if (value == null) throw new InvalidOperationException("Native screen has no block array");
            return value;
        }

        /// <summary>Copies actual native lines, including loaded corrections, without calling constructors</summary>
        /// <remarks>A custom subclass must be separately audited before treating this native-only copy as its simulation</remarks>
        public static SlopeBlock CopySlopeCollision(SlopeBlock slope)
        {
            RuntimeApi.Kernel.CheckThread();
            ValidateContract();
            if (slope == null) throw new ArgumentNullException("slope");
            var lines = NativeGameMembers.GetSlopeLines(slope);
            if (lines == null) throw new InvalidOperationException("Native slope lines unavailable");
            var copy = (SlopeBlock)FormatterServices.GetUninitializedObject(typeof(SlopeBlock));
            NativeGameMembers.SetSlopeBox(copy, NativeGameMembers.GetSlopeBox(slope));
            NativeGameMembers.SetSlopeType(copy, NativeGameMembers.GetSlopeType(slope));
            NativeGameMembers.SetSlopeLines(copy, (Line[])lines.Clone());
            return copy;
        }

        /// <summary>returns native shape vertices, not a replacement for IBlock.Intersects or material rules</summary>
        public static Vector2[] ReadSlopeVertices(SlopeBlock slope)
        {
            RuntimeApi.Kernel.CheckThread();
            ValidateContract();
            if (slope == null) throw new ArgumentNullException("slope");
            var lines = NativeGameMembers.GetSlopeLines(slope);
            if (lines == null) throw new InvalidOperationException("Native slope lines unavailable");
            var vertices = new Vector2[lines.Length];
            for (int i = 0; i < lines.Length; i++) vertices[i] = lines[i].p0.ToVector2();
            return vertices;
        }

        /// <summary>Transform a detached copy of loaded slope lines, preserving native quirks and installed corrections.</summary>
        public static SlopeBlock TransformSlopeCollision(SlopeBlock slope, Rectangle destination)
        {
            if (slope == null || slope.GetType() != typeof(SlopeBlock)) throw new ArgumentException("An exact native slope is required");
            var from = slope.GetRect();
            if (from.Width <= 0 || from.Height <= 0 || destination.Width <= 0 || destination.Height <= 0) throw new ArgumentException("Empty slope bounds");
            var copy = CopySlopeCollision(slope);
            var lines = NativeGameMembers.GetSlopeLines(copy);
            for (int i = 0; i < lines.Length; i++)
            {
                lines[i].p0 = Transform(lines[i].p0, from, destination);
                lines[i].p1 = Transform(lines[i].p1, from, destination);
            }
            NativeGameMembers.SetSlopeBox(copy, destination);
            return copy;
        }

        private static Point Transform(Point p, Rectangle a, Rectangle b)
        { return new Point(b.X + (int)Math.Round((p.X - a.X) * (double)b.Width / a.Width), b.Y + (int)Math.Round((p.Y - a.Y) * (double)b.Height / a.Height)); }
    }
}
