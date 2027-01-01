using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JKRuntime;
using JKRuntime.Geometry;
using JumpKing.Level;
using JumpKing.GameManager;
using WorldsmithExtension.Live;
using Microsoft.Xna.Framework;

namespace God
{
    // compiled into the adapter only. the shipping God module never sees these materials
    internal sealed partial class ScreenEdit
    {
        private readonly Dictionary<int, int> liveMaterials = new Dictionary<int, int>();

        static partial void UseLoadedContour(SlopeBlock slope, ref VisualShape polygon)
        {
            if (slope.GetSlopeType() == SlopeType.BottomLeft)
                polygon = new VisualShape(NativeWorldGeometry.ReadSlopeVertices(slope));
        }

        internal int LiveMaterial(byte code, int step, int x, int y)
        {
            if (code == Tile.Empty)
                return 0;
            // different IDs across a slope seam keep the rectangle merger from stretching it
            int key = code;
            if (Tile.Slope(code))
                key += step * 32 + (((x / step + y / step) & 1) << 4);
            int id;
            if (liveMaterials.TryGetValue(key, out id))
                return id;
            var bounds = new Rectangle(0, 0, step, step);
            var template = new BlockTemplate(LiveTerrain.Native(code, bounds));
            if (template.Error != null)
                throw new InvalidOperationException(template.Error);
            var donor = Materials.FirstOrDefault(m => !m.Wall && !m.Untextured && m.FoundationSource == null && LiveTerrain.Code(m.Template.Source) == code);
            var material = new Material(Materials.Count + 1, donor == null ? new Region { Bounds = bounds } : donor.Region, VisualBaseline)
            {
                Template = template,
                FoundationSource = donor,
                Kind = 100200 + code,
                Untextured = donor == null
            };
            Materials.Add(material);
            Array.Resize(ref unchanged, Materials.Count + 1);
            liveMaterials.Add(key, material.Id);
            return material.Id;
        }

        internal void CheckLiveOwnership()
        {
            CheckOwnership();
            foreach (var original in originalBlocks)
                if (LiveTerrain.Code(original) == Tile.Foreign && !installedBlocks.Any(b => ReferenceEquals(b, original)))
                    throw new InvalidOperationException("Another module owns this collision. Reload the map.");
        }
    }

    // owns only the screens edited in this attempt. no God world, preferences or saved overlays
    internal sealed class CellConflict : InvalidOperationException
    {
        internal readonly int Room, X, Y, Size;
        internal CellConflict(int number, int x, int y, int step, string reason)
            : base("Room " + number + " (" + x + ", " + y + ") " + reason)
        {
            Room = number;
            X = x;
            Y = y;
            Size = step;
        }
    }

    internal sealed class LiveTerrain : IDisposable
    {
        private readonly LevelScreen[] screens;
        internal int Count { get { return screens.Length; } }
        private readonly Dictionary<int, ScreenEdit> touched = new Dictionary<int, ScreenEdit>();
        internal LiveTerrain()
        {
            ScreenEdit.ValidateContracts();
            screens = NativeWorldGeometry.ReadScreens();
        }

        private LevelScreen Screen(int number)
        {
            if (number < 1 || number > screens.Length || screens[number - 1] == null)
                throw new InvalidDataException("Room outside the loaded map.");
            var screen = screens[number - 1];
            if (screen.GetIndex0() != number - 1 || !ReferenceEquals(((LevelScreen[])ScreenEdit.Screens.GetValue(null))[number - 1], screen))
                throw new InvalidOperationException("The loaded map changed. Restart the test.");
            return screen;
        }

        internal IBlock[] Blocks(int number)
        {
            return (IBlock[])ScreenEdit.Blocks.GetValue(Screen(number));
        }

        internal static byte Code(IBlock block)
        {
            var type = block.GetType();
            if (type == typeof(BoxBlock)) return Tile.Solid;
            if (type == typeof(IceBlock)) return Tile.Ice;
            if (type == typeof(SnowBlock)) return Tile.Snow;
            if (type == typeof(SandBlock)) return Tile.Sand;
            if (type == typeof(WaterBlock)) return Tile.Water;
            if (type == typeof(NoWindBlock)) return Tile.NoWind;
            if (type == typeof(QuarkBlock)) return Tile.Quark;
            if (type == typeof(SlopeBlock))
            {
                switch (((SlopeBlock)block).GetSlopeType())
                {
                    case SlopeType.TopLeft: return Tile.TopLeft;
                    case SlopeType.TopRight: return Tile.TopRight;
                    case SlopeType.BottomLeft: return Tile.BottomLeft;
                    case SlopeType.BottomRight: return Tile.BottomRight;
                }
            }

            return Tile.Foreign;
        }

        internal static IBlock Native(byte code, Rectangle bounds)
        {
            switch (code)
            {
                case Tile.Solid: return new BoxBlock(bounds);
                case Tile.Ice: return new IceBlock(bounds);
                case Tile.Snow: return new SnowBlock(bounds);
                case Tile.Sand: return new SandBlock(bounds);
                case Tile.Water: return new WaterBlock(bounds);
                case Tile.NoWind: return new NoWindBlock(bounds);
                case Tile.Quark: return new QuarkBlock(bounds);
                case Tile.TopLeft: return new SlopeBlock(bounds, SlopeType.TopLeft);
                case Tile.TopRight: return new SlopeBlock(bounds, SlopeType.TopRight);
                case Tile.BottomLeft: return new SlopeBlock(bounds, SlopeType.BottomLeft);
                case Tile.BottomRight: return new SlopeBlock(bounds, SlopeType.BottomRight);
                default: throw new InvalidDataException("Unsupported native collision.");
            }
        }

        // reserve the whole slope tile for edits, but show the actual triangle to the artist
        internal static byte[] Mask(int number, IBlock[] blocks, bool visual)
        {
            byte[] mask = new byte[Terrain.Count];
            foreach (var block in blocks)
            {
                Rectangle bounds = block.GetRect();
                bounds.Y += (number - 1) * Terrain.Height;
                bounds = Rectangle.Intersect(bounds, Terrain.Screen);
                if (bounds.IsEmpty)
                    continue;
                byte kind = Code(block);
                VisualShape contour = null;
                if (visual && Tile.Slope(kind))
                    contour = new VisualShape(NativeWorldGeometry.ReadSlopeVertices((SlopeBlock)block));
                for (int y = bounds.Y; y < bounds.Bottom; y++)
                    for (int x = bounds.X, i = y * Terrain.Width + x; x < bounds.Right; x++, i++)
                    {
                        if (contour != null && !contour.Contains(new Vector2(x + .5f, y - (number - 1) * Terrain.Height + .5f)))
                            continue;
                        mask[i] = mask[i] == 0 ? kind : Tile.Overlap;
                    }
            }

            return mask;
        }

        internal Rectangle Destination(int number, int x, int y, int width, int height)
        {
            if (x < 0 || x > Terrain.Width || y < 0 || y > Terrain.Height || width < 1 || height < 1)
                throw new InvalidOperationException("Choose a point in the room.");
            Rectangle box = new Rectangle(x - width / 2, y - height, width, height);
            box.Y -= (number - 1) * Terrain.Height;
            for (int room = number; room <= Math.Min(Count,number+(y<height?1:0)); room++)
            foreach (var block in Blocks(room))
            {
                if (!block.GetRect().Intersects(box))
                    continue;
                Rectangle overlap;
                if (block is SandBlock) continue;
                if (block is SlopeBlock)
                {
                    overlap=Rectangle.Intersect(box,block.GetRect());
                    var shape=new VisualShape(NativeWorldGeometry.ReadSlopeVertices((SlopeBlock)block));
                    for (int py=overlap.Top;py<overlap.Bottom;py++)
                        for (int px=overlap.Left;px<overlap.Right;px++)
                            if(shape.Contains(new Vector2(px+.5f,py+.5f)))
                                throw new InvalidOperationException("Move the checkpoint clear of the slope.");
                    continue;
                }
                if (block.Intersects(box, out overlap) == BlockCollisionType.Collision_Blocking)
                    throw new InvalidOperationException("Move the checkpoint clear of collision.");
            }

            return box;
        }

        internal sealed class Change
        {
            internal Action Publish, Revert;
        }

        internal bool Unsafe { get; private set; }

        internal void Apply(int number, int step, byte[] delta, Action verify = null)
        {
            Publish(new[] { Stage(number, step, delta, Rectangle.Empty) }, verify);
        }

        internal void Publish(IList<Change> staged, Action verify = null)
        {
            int count = 0;
            try
            {
                while (count < staged.Count)
                    staged[count++].Publish();
                if (verify != null)
                    verify();
            }
            catch
            {
                while (count > 0)
                {
                    try { staged[--count].Revert(); }
                    catch (Exception error)
                    {
                        Unsafe = true;
                        Console.WriteLine("[Studio] Rollback failed: " + error.GetBaseException().Message);
                    }
                }
                if (Unsafe)
                    throw new InvalidOperationException("Collision rollback failed. Restart the test.");
                throw;
            }
        }

        internal Change Stage(int number, int step, byte[] delta, Rectangle checkpoint)
        {
            if (Unsafe)
                throw new InvalidOperationException("Collision needs a fresh test.");
            if ((step != 1 && step != 2 && step != 4 && step != 8) || delta.Length != Terrain.Count)
                throw new InvalidDataException("Invalid collision resolution.");
            var screen = Screen(number);
            var blocks = Blocks(number);
            var expected = Mask(number, blocks, false);
            var visual = Mask(number, blocks, true);
            var actor = GameLoop.m_player.m_body;
            var player = actor.GetHitbox();
            player.Y += (number - 1) * Terrain.Height;
            var changes = new List<int>();
            for (int y = 0; y < Terrain.Height; y += step)
                for (int x = 0; x < Terrain.Width; x += step)
                {
                    int origin = y * Terrain.Width + x;
                    byte action = delta[origin], target = (byte)(action & 15);
                    var rect = new Rectangle(x, y, step, step);
                    VisualShape shape = null;
                    if (action != 0)
                    {
                        Tile.Requires(action >> 4);
                        Tile.Requires(target);
                        if ((action >> 4) == target)
                            throw new InvalidDataException("Redundant collision change.");
                        if (player.Intersects(rect))
                            throw new CellConflict(number, x, y, step, "intersects the king. Move him or undo.");
                        if (target != Tile.Empty && !checkpoint.IsEmpty && checkpoint.Intersects(rect))
                            throw new CellConflict(number, x, y, step, "intersects the checkpoint. Set another or undo.");
                        if (Tile.Slope(target))
                            shape = new VisualShape(NativeWorldGeometry.ReadSlopeVertices((SlopeBlock)Native(target, rect)));
                        changes.Add(origin);
                    }

                    for (int v = 0; v < step; v++)
                        for (int u = 0; u < step; u++)
                        {
                            int i = origin + v * Terrain.Width + u;
                            if (delta[i] != action)
                                throw new InvalidDataException("Partial collision cell.");
                            if (action == 0)
                                continue;
                            if (expected[i] >= Tile.Foreign)
                                throw new CellConflict(number, x, y, step, "Overlap or external collision. Reload the map.");
                            if (expected[i] != action >> 4)
                                throw new CellConflict(number, x, y, step, "Collision differs in the running game. Reload the map.");
                            expected[i] = target;
                            visual[i] = shape != null && !shape.Contains(new Vector2(x + u + .5f, y + v + .5f)) ? Tile.Empty : target;
                        }
                }

            if (changes.Count == 0)
                throw new InvalidDataException("Empty collision change.");
            foreach (var block in blocks)
            {
                if (!Tile.Slope(Code(block)))
                    continue;
                var r = block.GetRect();
                r.Y += (number - 1) * Terrain.Height;
                if (r.Width == step && r.Height == step && r.X % step == 0 && r.Y % step == 0)
                    continue;
                var area = Rectangle.Intersect(r, Terrain.Screen);
                for (int y = area.Top; y < area.Bottom; y++)
                    for (int x = area.Left; x < area.Right; x++)
                        if (delta[y * Terrain.Width + x] != 0)
                            throw new InvalidOperationException("This slope spans a different grid. Reload the map.");
            }

            ScreenEdit edit;
            if (!touched.TryGetValue(number, out edit))
            {
                if (touched.Count >= 32)
                    throw new InvalidOperationException("32 edited rooms. Restart from the current draft.");
                edit = new ScreenEdit(screen);
                touched.Add(number, edit);
            }

            edit.CheckLiveOwnership();
            var before = edit.Cells;
            var next = (int[])before.Clone();
            foreach (int origin in changes)
            {
                byte target = expected[origin];
                int id = edit.LiveMaterial(target, step, origin % Terrain.Width, origin / Terrain.Width);
                for (int v = 0; v < step; v++)
                    for (int u = 0; u < step; u++)
                    {
                        int i = origin + v * Terrain.Width + u;
                        int old = before[i], original = edit.Baseline[i];
                        if ((old == 0 ? Tile.Empty : Code(edit.Materials[old - 1].Template.Source)) != delta[i] >> 4)
                            throw new InvalidOperationException("The native owner changed. Reload the map.");
                        // undo restores the exact original object and texture
                        next[i] = original != 0 && Code(edit.Materials[original - 1].Template.Source) == target ? original : id;
                    }
            }

            return new Change
            {
                Publish = delegate
                {
                    edit.Apply(next, true);
                    edit.CheckLiveOwnership();
                    var result = Blocks(number);
                    if (!Mask(number, result, false).SequenceEqual(expected) || !Mask(number, result, true).SequenceEqual(visual))
                        throw new InvalidOperationException("The game reported different geometry in room " + number + ".");
                },
                Revert = delegate
                {
                    if (!ReferenceEquals(edit.Cells, before))
                        edit.Apply(before, false);
                    edit.CheckLiveOwnership();
                    if (!edit.Cells.SequenceEqual(before))
                        throw new InvalidOperationException("Unexpected geometry after rollback in room " + number + ".");
                }
            };
        }

        public void Dispose()
        {
            foreach (var edit in touched.Values)
                edit.Dispose();
            if (touched.Count > 0)
            {
                RuntimeApi.Geometry.Invalidate();
                MapTopology.Invalidate();
            }

            touched.Clear();
        }
    }
}
