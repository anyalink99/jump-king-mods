using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using JKRuntime.Simulation;
using JumpKing;
using JumpKing.Level;
using JumpKing.Player;
using JumpKing.API;
using JumpKing.BodyCompBehaviours;
using Microsoft.Xna.Framework;
using WorldsmithExtension.Studio;

namespace WorldsmithExtension.JumpPreview
{
    internal static class Worker
    {
        static int Main(string[] args)
        {
            try
            {
                string game = args[0];
                using (var hash = SHA256.Create())
                using (var stream = File.OpenRead(Path.Combine(game, "JumpKing.exe")))
                    if (!BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").Equals(NativeWind.AuditedGameSha256, StringComparison.OrdinalIgnoreCase))
                        throw new NotSupportedException("Unverified Jump King build. Check the game version.");
                AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
                {
                    string name = new AssemblyName(e.Name).Name;
                    if (name == "JumpKing" || name == "MonoGame.Framework" || name == "LanguageJK" || name == "Steamworks.NET")
                        return Assembly.LoadFrom(Path.Combine(game, name + (name == "JumpKing" ? ".exe" : ".dll")));
                    return null;
                };
                Run(args.Length > 1 && args[1] == "--check");
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.GetBaseException().Message);
                return 1;
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Run(bool test)
        {
            // same headless defaults as the controller fixture. never read the user's inventory
            var save = typeof(BodyComp).Assembly.GetType("JumpKing.SaveThread.SaveLube", true);
            var cache = (Dictionary<string, object>)save.GetField("loaded_objects", NativeWorld.Flags).GetValue(null);
            var folder = (string)save.GetField("PERMANENT_FOLDER", NativeWorld.Flags).GetValue(null);
            cache[folder + "inventory.inv"] = new JumpKing.MiscEntities.WorldItems.Inventory.Inventory().GetDefault();
            cache[folder + "general_settings.set"] = new JumpKing.SaveThread.GeneralSettings().GetDefault();
            if (test)
            {
                Check();
                return;
            }

            using (var r = new BinaryReader(Console.OpenStandardInput()))
            using (var w = new BinaryWriter(Console.OpenStandardOutput()))
            {
                Console.SetOut(TextWriter.Null);
                WorkerMap map = null;
                for (;;)
                {
                    int op;
                    try
                    {
                        op = r.ReadByte();
                    }
                    catch (EndOfStreamException)
                    {
                        return;
                    }

                    if (op == 0)
                        return;
                    if (op == 1)
                    {
                        map = new WorkerMap(JumpSeed.Read(r));
                        continue;
                    }

                    if (op != 2 || map == null)
                        throw new InvalidDataException("Unknown jump request.");
                    double frames = r.ReadDouble();
                    int held = (int)Math.Ceiling(frames), offset = r.ReadInt32();
                    if (!(frames >= 1 && frames <= 72) || offset < -8 || offset > 8)
                        throw new InvalidDataException("Invalid jump hold or origin.");
                    JumpPath path;
                    try
                    {
                        path = map.Trace(held, offset, frames);
                    }
                    catch (Exception e)
                    {
                        path = new JumpPath
                        {
                            F = held,
                            Offset = offset,
                            Note = e.GetBaseException().Message
                        };
                    }

                    path.Write(w);
                    w.Flush();
                }
            }
        }

        static void Check()
        {
            var seed = new JumpSeed
            {
                Count = 1,
                Direction = 1,
                Feet = new JumpPoint
                {
                    Room = 1,
                    X = 125,
                    Y = 320
                }
            };
            var room = new JumpRoom
            {
                Number = 1,
                Step = 8,
                Cells = new byte[60 * 45]
            };
            seed.Rooms.Add(room);
            for (int i = 40 * 60; i < room.Cells.Length; i++)
                room.Cells[i] = 1;
            var map = new WorkerMap(seed);
            foreach (int f in new[] { 1, 17, 35, 36 })
            {
                var path = map.Trace(f, 0);
                if (path.Launch < 0 || path.Impact < 0 || !path.Stable || path.Points[path.Impact].Y != 320 || Math.Abs(path.Strength - Math.Min(1, (f + 1) / 36f)) > .00001)
                    throw new Exception("Jump F" + f + " failed: " + path.Note + " launch=" + path.Launch + " landing=" + path.Impact);
                VerifyBody(map.Screens, path);
            }

            Array.Clear(room.Cells, 0, room.Cells.Length);
            for (int x = 20; x < 42; x++) room.Cells[40*60+x] = 1;
            foreach (int side in new[] { -1, 1 })
                foreach (int overlap in new[] { 0, 1, 2, 9, 18 })
                {
                    seed.Feet.X = side < 0 ? 160-9+overlap : 336+9-overlap;
                    var edge = new WorkerMap(seed).Trace(17,0);
                    if ((edge.Launch >= 0) != (overlap > 0))
                        throw new Exception("Edge contact " + side + " / " + overlap + " · " + edge.Note);
                }
            seed.Feet.X = 125;
            for (int i = 35*60; i < room.Cells.Length; i++)
                room.Cells[i] = (byte)(i < 40*60 ? 4 : 1);
            foreach (int y in new[] { 281, 300, 319 })
            {
                seed.Feet.Y = y;
                var sand = new WorkerMap(seed).Trace(17,0);
                if (sand.Launch < 0 || sand.Points[0].Y != y)
                    throw new Exception("Sand start at " + y + " · " + sand.Note);
            }
            seed.Feet.Y = 320;
            Array.Clear(room.Cells, 35*60, 5*60);
            seed.Subframe = true;
            var quarter = new WorkerMap(seed).Trace(18,0,17.25);
            if (quarter.Launch < 0 || Math.Abs(quarter.Strength-18.25/36)>.00001)
                throw new Exception("Quarter-step release mismatch " + quarter.Strength);
            seed.Subframe = false;
            for (int i = 40 * 60; i < room.Cells.Length; i++)
                room.Cells[i] = 3;
            if (new WorkerMap(seed).Trace(1, 0).Launch >= 0)
                throw new Exception("Snow allowed a short jump");
            for (int i = 0; i < room.Cells.Length; i++)
                room.Cells[i] = (byte)(i >= 40 * 60 ? 1 : 5);
            var wet = new WorkerMap(seed).Trace(17, 0);
            if (Math.Abs(wet.Strength - .25) > .00001)
                throw new Exception("Water " + wet.Strength + " " + wet.Note);
            Array.Clear(room.Cells, 0, room.Cells.Length);
            for (int i = 40 * 60; i < room.Cells.Length; i++)
                room.Cells[i] = 1;
            seed.Count = 2;
            seed.Feet = new JumpPoint
            {
                Room = 1,
                X = 451,
                Y = 320
            };
            room.Right = 2;
            seed.Rooms.Add(new JumpRoom { Number = 2, Step = 8, Cells = (byte[])room.Cells.Clone() });
            var linked = new WorkerMap(seed).Trace(17, 0);
            if (linked.Impact < 0 || linked.Points[linked.Impact].Room != 2)
                throw new Exception("Linked room: " + linked.Note);
            room.Right = 0;
            seed.Feet = new JumpPoint
            {
                Room = 1,
                X = 125,
                Y = 80
            };
            for (int i = 10 * 60; i < 10 * 60 + 22; i++)
                room.Cells[i] = 1;
            Array.Clear(seed.Rooms[1].Cells, 0, 60 * 45);
            var seam = new WorkerMap(seed).Trace(35, 0);
            if (!seam.Points.Any(p => p.Room == 2) || seam.Impact < 0 || seam.Points[seam.Impact].Room != 1)
                throw new Exception("Vertical seam: " + seam.Note);
            Console.WriteLine("[OK] Studio jump physics, native airborne ticks, release, cap, landing, ledge overlap, sand depths, snow, water, vertical and side seams");
        }

        static void VerifyBody(LevelScreen[] screens, JumpPath path)
        {
            // test process only. drive the installed body, bypassing our reconstructed stages
            typeof(LevelManager).GetField("m_screens", NativeWorld.Flags).SetValue(null, screens);
            typeof(LevelManager).GetField("_total_screens", NativeWorld.Flags).SetValue(null, screens.Length);
            typeof(Camera).GetField("_current_screen", NativeWorld.Flags).SetValue(null, 0);
            var p = path.Points[path.Launch];
            var body = new BodyComp(new Vector2(p.X - 9, p.Y - 26), 18, 26)
            {
                Velocity = new Vector2(p.VX, p.VY)
            };
            NativePlayer.Set(body, "_is_on_ground", true);
            var pipeline = NativePlayer.Field<LinkedList<IBodyCompBehaviour>>(body, "m_behaviours");
            foreach (var b in pipeline.ToArray())
                if (b.GetType().Name == "WaterParticleSpawningBehaviour" || b.GetType().Name == "PlayBumpSFXBehaviour")
                    pipeline.Remove(b);
            var advance = typeof(BodyComp).GetMethod("UpdateInternal", NativeWorld.Flags);
            for (int i = path.Launch + 1; i <= path.Impact; i++)
            {
                advance.Invoke(body, new object[] { 1f / 60f });
                p = path.Points[i];
                // the control tree brakes X after UpdateInternal on the landing tick
                if (body.Position.X + 9 != p.X || body.Position.Y + 26 != p.Y || i < path.Impact && body.Velocity.X != p.VX || body.Velocity.Y != p.VY || body.IsOnGround != (i == path.Impact))
                    throw new Exception("Native body mismatch at F" + path.F + " tick " + (i - path.Launch) + " / " + body.Position + " " + body.Velocity + " vs " + p.X + "," + p.Y + " " + p.VX + "," + p.VY);
            }
        }
    }

    internal sealed class WorkerMap
    {
        readonly JumpSeed seed;
        readonly LevelScreen[] screens;
        internal LevelScreen[] Screens
        {
            get
            {
                return screens;
            }
        }

        readonly Dictionary<int, JumpRoom> rooms;
        internal WorkerMap(JumpSeed input)
        {
            seed = input;
            rooms = input.Rooms.ToDictionary(r => r.Number);
            screens = new LevelScreen[input.Count];
            for (int i = 0; i < screens.Length; i++)
            {
                JumpRoom room;
                if (!rooms.TryGetValue(i + 1, out room))
                    room = new JumpRoom
                    {
                        Number = i + 1
                    };
                var links = new List<TeleportLink>();
                if (room.Left > 0 || room.Right > 0)
                {
                    links.Add(new TeleportLink(room.Left > 0 ? room.Left : -1));
                    links.Add(new TeleportLink(room.Right > 0 ? room.Right : -1));
                }

                screens[i] = new LevelScreen(i, Blocks(room).ToArray(), new LevelScreen.Graphics(), room.Wind, links.ToArray(), room.Intensity, room.WindDirection == 0 ? (bool? )null : room.WindDirection < 0);
            }
        }

        static IEnumerable<IBlock> Blocks(JumpRoom room)
        {
            if (room.Cells == null)
                yield break;
            var c = (byte[])room.Cells.Clone();
            int s = room.Step, w = 480 / s;
            for (int i = 0; i < c.Length; i++)
            {
                byte type = c[i];
                if (type == 0 || type > 11)
                    continue;
                int width = 1, height = 1;
                // keep diagonals on their original cells
                if (type < 8)
                {
                    while ((i + width) % w != 0 && c[i + width] == type)
                        width++;
                    for (; i + height * w < c.Length; height++)
                    {
                        int x = 0;
                        while (x < width && c[i + height * w + x] == type)
                            x++;
                        if (x != width)
                            break;
                    }

                    for (int y = 0; y < height; y++)
                        Array.Clear(c, i + y * w, width);
                }

                var box = new Rectangle(i % w * s, i / w * s - (room.Number - 1) * 360, width * s, height * s);
                switch (type)
                {
                    case 1:
                        yield return new BoxBlock(box);
                        break;
                    case 2:
                        yield return new IceBlock(box);
                        break;
                    case 3:
                        yield return new SnowBlock(box);
                        break;
                    case 4:
                        yield return new SandBlock(box);
                        break;
                    case 5:
                        yield return new WaterBlock(box);
                        break;
                    case 6:
                        yield return new NoWindBlock(box);
                        break;
                    case 7:
                        yield return new QuarkBlock(box);
                        break;
                    default:
                        yield return new SlopeBlock(box, new[] { SlopeType.TopLeft, SlopeType.TopRight, SlopeType.BottomLeft, SlopeType.BottomRight }[type - 8]);
                        break;
                }
            }
        }

        string Unknown(JumpPoint a, JumpPoint b)
        {
            int left = Math.Max(0, (int)Math.Min(a.X, b.X) - seed.Width/2 - 1), right = Math.Min(479, (int)Math.Max(a.X, b.X) + seed.Width-seed.Width/2);
            int top = (int)Math.Min(a.Y, b.Y) - seed.Height-1, bottom = (int)Math.Max(a.Y, b.Y) + 1;
            for (int n = Math.Max(1, 1 - (int)Math.Floor(bottom / 360.0)); n <= Math.Min(seed.Count, 1 - (int)Math.Floor(top / 360.0)); n++)
            {
                JumpRoom room;
                if (!rooms.TryGetValue(n, out room))
                    return "Room " + n + " outside the draft window";
                int s = room.Step, shift = (n - 1) * 360;
                for (int y = Math.Max(0, top + shift) / s; y <= Math.Min(359, bottom + shift) / s; y++)
                    for (int x = left / s; x <= right / s; x++)
                        if (room.Cells[y * (480 / s) + x] > 11)
                            return "Unknown contact in room " + n + " at " + x * s + ", " + y * s;
            }

            return "";
        }

        internal JumpPath Trace(int held, int offset, double exact = 0)
        {
            var path = new JumpPath
            {
                F = held,
                Offset = offset
            };
            var p = seed.Feet;
            p.X += offset;
            path.Points.Add(p);
            path.Note = Unknown(p, p);
            if (path.Note != "")
                return path;
            var world = new NativeWorld(screens, p.Room - 1);
            var bounds = new Rectangle((int)(p.X - seed.Width/2), (int)(p.Y - seed.Height), seed.Width, seed.Height);
            Rectangle overlap;
            AggregateCollisionInfo info;
            if (world.CheckCollision(bounds, out overlap, out info))
            {
                path.Note = "Blocked head or body";
                return path;
            }

            var memory = new NativeMemory
            {
                LastScreen = world.Screen,
                LastVelocity = new Vector2(p.VX, p.VY),
                WasGrounded = !seed.Air,
                Subframe = seed.Subframe, Width = seed.Width, Height = seed.Height,
                ExactHold = seed.Subframe ? exact : 0
            };
            memory.Water = memory.PrevWater = world.IsInWater(bounds);
            memory.Wind = !seed.Air && screens[world.Screen].WindEndabled;
            var start = seed.Start;
            if (start.Active)
            {
                memory.LastScreen = start.LastScreen;
                memory.LastVelocity = new Vector2(start.VX, start.VY);
                memory.Charging = memory.JumpHeld = start.Held > 0;
                memory.HeldTicks = Math.Max(0, start.Held - 1);
                memory.Charge = start.Timer;
                memory.AirCharge = start.AirTime;
                memory.History0 = (start.History & 3) - 1;
                memory.History1 = ((start.History >> 2) & 3) - 1;
                memory.History2 = ((start.History >> 4) & 3) - 1;
                memory.History3 = ((start.History >> 6) & 3) - 1;
                memory.Water = (start.Flags & 2) != 0;
                memory.PrevWater = (start.Flags & 4) != 0;
                memory.Snow = (start.Flags & 8) != 0;
                memory.Ice = (start.Flags & 16) != 0;
                memory.Sand = (start.Flags & 32) != 0;
                memory.Wind = (start.Flags & 64) != 0;
                memory.Knocked = (start.Flags & 128) != 0;
                memory.Buffered = (start.Flags & 256) != 0;
                memory.WasGrounded = (start.Flags & 512) != 0;
            }
            else if (!seed.Air)
            {
                bounds.Y++;
                bool supported = world.CheckCollision(bounds, out overlap, out info);
                if (!supported && !info.Sand)
                {
                    path.Note = "No support under the feet";
                    return path;
                }

                if (info.SlopeType != SlopeType.None)
                {
                    path.Note = "Sloped contact. Start on level ground.";
                    return path;
                }

                memory.Ice = info.Ice;
                memory.Sand = info.Sand;
                memory.Snow = info.Snow;
            }

            bool startsOnSnow = memory.Snow;
            var model = new NativePlayer(world, memory, new Vector2(p.X - seed.Width/2, p.Y - seed.Height), new Vector2(p.VX, p.VY), seed.Ticks);
            if (seed.Air)
                path.Launch = 0;
            if (!start.Active && !seed.Air && p.VY == 0 && p.VX == 0)
            {
                // wait for the native ground flag on a stationary floor, never sink a sand pin
                if (!memory.Sand)
                    for (int i = 0; i < 16; i++)
                    {
                        model.Step();
                        if (model.Grounded) break;
                    }
                for (int i = 0; i < seed.Settle; i++)
                {
                    model.Step();
                    path.Points.Add(new JumpPoint { Room = world.Screen + 1, X = model.Position.X + seed.Width/2,
                        Y = model.Position.Y + seed.Height, VX = model.Velocity.X, VY = model.Velocity.Y });
                }
            }

            int transitions = 0;
            for (int t = 0; t < 480; t++)
            {
                bool charge = path.Launch < 0;
                var launch = model.Step(charge ? seed.Direction : 0, charge && t + start.Held < held);
                var next = new JumpPoint
                {
                    X = model.Position.X + seed.Width/2,
                    Y = model.Position.Y + seed.Height,
                    VX = model.Velocity.X,
                    VY = model.Velocity.Y,
                    Room = world.Screen + 1
                };
                if (launch.HasValue)
                {
                    path.Strength = launch.Value;
                    path.Launch = path.Points.Count;
                    next.Flags |= JumpEvent.Takeoff;
                }
                else if (charge && t + start.Held >= held)
                {
                    path.Note = startsOnSnow ? "Too little charge for snow" : "Charge cancelled";
                    return path;
                }

                if (p.Room != next.Room)
                {
                    if (++transitions > 8)
                    {
                        path.Note = "Transition limit";
                        return path;
                    }

                    next.Flags |= JumpEvent.Crossing;
                }

                if (!rooms.ContainsKey(next.Room))
                {
                    path.Note = "Room " + next.Room + " outside the draft window";
                    return path;
                }

                path.Note = Unknown(Math.Abs(next.X - p.X) > 240 ? next : p, next);
                if (path.Note != "")
                    return path;
                if (!charge && p.VX * next.VX < 0 && memory.Knocked)
                    next.Flags |= JumpEvent.Wall;
                if (!charge && p.VY < -.6 && next.VY >= 0 && next.Y > p.Y + p.VY + .1f)
                    next.Flags |= JumpEvent.Ceiling;
                bool ground = model.Grounded && next.VY >= 0 && (!memory.Sand || Math.Abs(next.Y-p.Y) < .001f);
                if (ground)
                    next.Flags |= JumpEvent.Supported;
                if (memory.Splat)
                    next.Flags |= JumpEvent.Splat;
                if (!charge && ground && path.Impact < 0)
                {
                    path.Impact = path.Points.Count;
                    next.Flags |= JumpEvent.Landing;
                }

                path.Points.Add(next);
                if (path.Impact >= 0)
                {
                    int since = path.Points.Count - 1 - path.Impact;
                    if (!ground)
                    {
                        path.Stable = false;
                        path.Note = "Slide-off";
                        return path;
                    }

                    if (since >= 3)
                        path.Stable = true;
                    if (since >= 3 && Math.Abs(next.VX) < .001f)
                        return path;
                    if (since >= 3)
                        path.Sliding = true;
                    if (since >= 60)
                    {
                        path.Note = "Still sliding";
                        return path;
                    }
                }

                if (next.Y > 386)
                {
                    path.Note = "Fall below map";
                    return path;
                }

                if (next.Y < -(seed.Count - 1) * 360 - 180)
                {
                    path.Note = "Above map";
                    return path;
                }

                p = next;
            }

            path.Note = "Tick limit";
            return path;
        }
    }
}
