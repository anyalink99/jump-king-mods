using System;
using System.Reflection;
using System.Runtime.InteropServices;
using JKRuntime;
using JumpKing;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SharpDX.DXGI;
using D3D = SharpDX.Direct3D11;
using Wire = WorldsmithExtension.Live.LiveChannel;

namespace God
{
    internal sealed class Readback
    {
        internal sealed class Stamp
        {
            internal long When;
            internal int Room, Attempt, Revision;
            internal Rectangle Area;
            internal readonly float[] Charts = new float[24];
            internal void Project(int count)
            {
                if (FrameComposition.Style.Effects != SpriteEffects.None)
                    return;
                for (int i = 0; i < 3; i++)
                {
                    int room = Room + (i == 0 ? 0 : i == 1 ? 1 : -1);
                    if (room < 1 || room > count)
                        continue;
                    Vector2 center = new Vector2(240, 180 - (room - 1) * 360);
                    var p = FrameComposition.ProjectWorld(center);
                    var dx = (FrameComposition.ProjectWorld(center + new Vector2(100, 0)) - p) / 100;
                    var dy = (FrameComposition.ProjectWorld(center + new Vector2(0, 100)) - p) / 100;
                    var test = FrameComposition.ProjectWorld(center - new Vector2(160, 140));
                    if (Vector2.Distance(test, p - 160 * dx - 140 * dy) > 1)
                        continue;
                    int at = i * 8;
                    Charts[at] = room;
                    Charts[at + 1] = p.X;
                    Charts[at + 2] = p.Y;
                    Charts[at + 3] = dx.X;
                    Charts[at + 4] = dx.Y;
                    Charts[at + 5] = dy.X;
                    Charts[at + 6] = dy.Y;
                }
            }
        }

        private static readonly FieldInfo Chain = typeof(GraphicsDevice).GetField("_swapChain", OwnedPatches.Members);
        private static readonly FieldInfo Device = typeof(GraphicsDevice).GetField("_d3dDevice", OwnedPatches.Members);
        private static readonly FieldInfo Context = typeof(GraphicsDevice).GetField("_d3dContext", OwnedPatches.Members);
        private static readonly FieldInfo Target = typeof(Game1).GetField("m_render_target", OwnedPatches.Members);
        private static readonly FieldInfo Texture = typeof(Microsoft.Xna.Framework.Graphics.Texture).GetField("_texture", OwnedPatches.Members);
        // allocate the extra slots only if a copy takes longer than one capture interval
        private readonly D3D.Texture2D[] staging = new D3D.Texture2D[3];
        private readonly Stamp[] pending = new Stamp[3];
        private int head, queued, limit;
        private D3D.Texture2DDescription layout;
        private IntPtr owner;
        private long retry, backBufferUntil;
        private int[] line, fallback;
        private readonly int[] pixels = new int[Wire.Pixels];
        internal int Mode;

        internal bool Flush(GraphicsDevice game)
        {
            if (staging[0] == null || Device == null || Context == null) return false;
            var device = Device.GetValue(game) as D3D.Device;
            var context = Context.GetValue(game) as D3D.DeviceContext;
            // let MonoGame handle a reset or swap to a different device
            if (device == null || device.NativePointer != owner || context == null || context.IsDisposed) return false;
            lock (context) context.Flush();
            return true;
        }

        internal void Reset()
        {
            for (int i = 0; i < staging.Length; ++i)
            {
                if (staging[i] != null) staging[i].Dispose();
                staging[i] = null;
                pending[i] = null;
            }
            queued = head = 0;
            Mode = 0;
            line = fallback = null;
        }

        // a camera or a late HUD can draw outside m_render_target. those need the final backbuffer
        internal static bool SimpleBlit(long draws, long sprites, bool camera, FrameStyle style)
        {
            return draws == 1 && sprites == 1 && !camera && style.Tint == Color.White && style.Effects == SpriteEffects.None;
        }

        private D3D.Texture2D LogicalFrame(bool simple)
        {
            if (!simple)
                backBufferUntil = Wire.Now + TimeSpan.TicksPerSecond / 2;
            if (Wire.Now < backBufferUntil || Target == null || Texture == null) return null;
            var source = Target.GetValue(Game1.instance) as RenderTarget2D;
            if (source == null || source.IsDisposed || source.Width != 480 || source.Height != 360 ||
                source.MultiSampleCount > 1 || source.LevelCount != 1 ||
                (source.Format != SurfaceFormat.Color && source.Format != SurfaceFormat.Bgra32)) return null;
            return Texture.GetValue(source) as D3D.Texture2D;
        }

        internal bool Draw(GraphicsDevice game, Stamp stamp, Action<Stamp, int[]> publish, bool simple)
        {
            var p = game.PresentationParameters;
            int width = p.BackBufferWidth, height = p.BackBufferHeight;
            if (width <= 0 || height <= 0 || stamp.Area.Width <= 0 || stamp.Area.Height <= 0)
                throw new NotSupportedException("Unsupported game window size.");
            if (Wire.Now >= retry)
            {
                try
                {
                    var device = (D3D.Device)Device.GetValue(game);
                    var context = (D3D.DeviceContext)Context.GetValue(game);
                    var target = LogicalFrame(simple);
                    if (target != null)
                    {
                        // this is the game's texture. never dispose it or retain it across draws
                        Rectangle area = stamp.Area;
                        stamp.Area = new Rectangle(0, 0, 480, 360);
                        try
                        {
                            bool submitted;
                            lock (context) submitted = Stage(device, context, target, 480, 360, stamp, publish);
                            Mode = 3;
                            return submitted;
                        }
                        catch
                        {
                            stamp.Area = area;
                            Reset();
                            backBufferUntil = Wire.Now + 30 * TimeSpan.TicksPerSecond;
                        }
                    }
                    if (width > 4096 || height > 2560) throw new NotSupportedException("Unsupported game window size.");
                    var chain = (SwapChain)Chain.GetValue(game);
                    lock (context)
                    using (var back = D3D.Resource.FromSwapChain<D3D.Texture2D>(chain, 0))
                        return Stage(device, context, back, width, height, stamp, publish);
                }
                catch (Exception e)
                {
                    Reset();
                    retry = Wire.Now + TimeSpan.TicksPerSecond * 30;
                    Console.WriteLine("[Studio] Using MonoGame readback: " + e.GetBaseException().Message);
                }
            }
            Mode = 1;
            if (width > 4096 || height > 2560) throw new NotSupportedException("Unsupported game window size.");
            if (fallback == null || fallback.Length != width * height)
                fallback = new int[width * height];
            game.GetBackBufferData(fallback);
            Scale(stamp.Area, width, height, p.BackBufferFormat != SurfaceFormat.Bgra32, fallback, null, IntPtr.Zero, 0, pixels);
            publish(stamp, pixels);
            return true;
        }

        internal bool Stage(D3D.Device device, D3D.DeviceContext context, D3D.Texture2D back, int width, int height,
            Stamp stamp, Action<Stamp, int[]> publish)
        {
            var desc = back.Description;
            bool rgba = desc.Format == Format.R8G8B8A8_UNorm;
            if ((!rgba && desc.Format != Format.B8G8R8A8_UNorm) || desc.SampleDescription.Count != 1 ||
                desc.Width != width || desc.Height != height)
                throw new NotSupportedException("Using MonoGame frame capture.");
            if (staging[0] == null || owner != device.NativePointer || layout.Width != width ||
                layout.Height != height || layout.Format != desc.Format)
            {
                Reset();
                desc.CpuAccessFlags = D3D.CpuAccessFlags.Read;
                desc.Usage = D3D.ResourceUsage.Staging;
                desc.BindFlags = D3D.BindFlags.None;
                desc.OptionFlags = D3D.ResourceOptionFlags.None;
                layout = desc;
                limit = Math.Max(1, Math.Min(staging.Length, 64 * 1024 * 1024 / (width * height * 4)));
                owner = device.NativePointer;
                line = new int[width];
            }
            Mode = 2;
            // a single busy texture used to block the next copy even when the GPU could queue it
            // pick the newest complete frame. older copies on this immediate context are done too
            for (int offset = queued - 1; offset >= 0; --offset)
            {
                int slot = (head + offset) % limit;
                var mapped = context.MapSubresource(staging[slot], 0, D3D.MapMode.Read, D3D.MapFlags.DoNotWait);
                if (mapped.IsEmpty) continue;
                try
                {
                    if (mapped.RowPitch < width * 4)
                        throw new NotSupportedException("Unexpected GPU row stride.");
                    Scale(pending[slot].Area, width, height, rgba, null, line, mapped.DataPointer, mapped.RowPitch, pixels);
                }
                finally { context.UnmapSubresource(staging[slot], 0); }
                publish(pending[slot], pixels);
                queued -= offset + 1;
                head = queued == 0 ? 0 : (slot + 1) % limit;
                break;
            }
            if (queued >= limit) return false;
            int next = (head + queued) % limit;
            if (staging[next] == null) staging[next] = new D3D.Texture2D(device, layout);
            context.CopyResource(back, staging[next]);
            pending[next] = stamp;
            ++queued;
            return true;
        }

        internal static void Scale(Rectangle area, int width, int height, bool rgba, int[] source, int[] row, IntPtr pointer, int pitch, int[] pixels)
        {
            if (width == 480 && height == 360 && area == new Rectangle(0, 0, 480, 360))
            {
                if (source != null) Array.Copy(source, pixels, Wire.Pixels);
                else if (pitch == width * 4) Marshal.Copy(pointer, pixels, 0, Wire.Pixels);
                else for (int y = 0; y < height; y++) Marshal.Copy(IntPtr.Add(pointer, y * pitch), pixels, y * width, width);
                if (rgba)
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        int value = pixels[i];
                        pixels[i] = unchecked((int)0xff000000) | (value & 0xff00) | ((value & 255) << 16) | ((value >> 16) & 255);
                    }
                else
                    for (int i = 0; i < pixels.Length; i++) pixels[i] |= unchecked((int)0xff000000);
                return;
            }
            for (int y = 0; y < 360; y++)
            {
                int v = area.Y + (2 * y + 1) * area.Height / 720;
                bool bounded = (uint)v < (uint)height;
                if (bounded && source == null)
                    Marshal.Copy(IntPtr.Add(pointer, v * pitch), row, 0, width);
                for (int x = 0; x < 480; x++)
                {
                    int u = area.X + (2 * x + 1) * area.Width / 960;
                    int value = !bounded || (uint)u >= (uint)width ? 0 : source == null ? row[u] : source[v * width + u];
                    if (rgba)
                        value = (value & 0xff00) | ((value & 255) << 16) | ((value >> 16) & 255);
                    pixels[y * 480 + x] = unchecked((int)0xff000000) | value;
                }
            }
        }
    }
}
