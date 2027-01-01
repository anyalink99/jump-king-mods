using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;

namespace WorldsmithExtension.Studio
{
    // feet in world coordinates, room numbers start at one
    [Flags]
    internal enum JumpEvent
    {
        None = 0,
        Wall = 1,
        Ceiling = 2,
        Landing = 4,
        Crossing = 8,
        Supported = 16,
        Takeoff = 32,
        Slide = 64,
        Splat = 128
    }

    internal struct JumpPoint
    {
        public int Room;
        public float X, Y, VX, VY;
        public JumpEvent Flags;
        public bool Is(JumpEvent f)
        {
            return (Flags & f) != 0;
        }

        public float LocalY
        {
            get
            {
                return Y + (Room - 1) * 360;
            }
        }

        public void Write(BinaryWriter w)
        {
            w.Write(Room);
            w.Write(X);
            w.Write(Y);
            w.Write(VX);
            w.Write(VY);
            w.Write((int)Flags);
        }

        public static JumpPoint Read(BinaryReader r)
        {
            return new JumpPoint
            {
                Room = r.ReadInt32(),
                X = r.ReadSingle(),
                Y = r.ReadSingle(),
                VX = r.ReadSingle(),
                VY = r.ReadSingle(),
                Flags = (JumpEvent)r.ReadInt32()
            };
        }
    }

    internal sealed class JumpPath
    {
        public readonly List<JumpPoint> Points = new List<JumpPoint>();
        internal double Exact;
        internal double Frames { get {return Exact>0?Exact:F;} }
        public int F, Offset, Impact = -1, Launch = -1;
        public string Note = "";
        public bool Stable, Sliding;
        public float Strength;
        public void Write(BinaryWriter w)
        {
            w.Write(F);
            w.Write(Offset);
            w.Write(Impact);
            w.Write(Launch);
            w.Write(Note);
            w.Write(Stable);
            w.Write(Sliding);
            w.Write(Strength);
            w.Write(Points.Count);
            foreach (var p in Points)
                p.Write(w);
        }

        public static JumpPath Read(BinaryReader r)
        {
            var path = new JumpPath
            {
                F = r.ReadInt32(),
                Offset = r.ReadInt32(),
                Impact = r.ReadInt32(),
                Launch = r.ReadInt32(),
                Note = r.ReadString(),
                Stable = r.ReadBoolean(),
                Sliding = r.ReadBoolean(),
                Strength = r.ReadSingle()
            };
            int n = r.ReadInt32();
            if (n < 0 || n > 2048 || path.Impact >= n || path.Launch >= n)
                throw new InvalidDataException("Invalid jump result.");
            for (int i = 0; i < n; i++)
                path.Points.Add(JumpPoint.Read(r));
            return path;
        }
    }

    internal sealed class JumpRoom
    {
        public int Number, Step, Left, Right, WindDirection;
        public bool Wind;
        public float Intensity;
        public byte[] Cells;
        public void Write(BinaryWriter w)
        {
            w.Write(Number);
            w.Write(Step);
            w.Write(Left);
            w.Write(Right);
            w.Write(Wind);
            w.Write(Intensity);
            w.Write(WindDirection);
            w.Write(Cells);
        }

        public static JumpRoom Read(BinaryReader r)
        {
            var room = new JumpRoom
            {
                Number = r.ReadInt32(),
                Step = r.ReadInt32(),
                Left = r.ReadInt32(),
                Right = r.ReadInt32(),
                Wind = r.ReadBoolean(),
                Intensity = r.ReadSingle(),
                WindDirection = r.ReadInt32()
            };
            if (!new[]
            {
                1,
                2,
                4,
                8
            }.Contains(room.Step))
                throw new InvalidDataException("Unexpected cell size.");
            int size = 480 * 360 / room.Step / room.Step;
            room.Cells = r.ReadBytes(size);
            if (room.Cells.Length != size)
                throw new EndOfStreamException();
            return room;
        }
    }

    internal struct JumpStart
    {
        internal int Held, History, Flags, LastScreen, Ticks;
        internal float Timer, AirTime, VX, VY;
        internal bool Active
        {
            get
            {
                return (Flags & 1) != 0;
            }
        }

        internal void Write(BinaryWriter w)
        {
            w.Write(Held);
            w.Write(History);
            w.Write(Flags);
            w.Write(LastScreen);
            w.Write(Ticks);
            w.Write(Timer);
            w.Write(AirTime);
            w.Write(VX);
            w.Write(VY);
        }

        internal static JumpStart Read(BinaryReader r)
        {
            return new JumpStart
            {
                Held = r.ReadInt32(),
                History = r.ReadInt32(),
                Flags = r.ReadInt32(),
                LastScreen = r.ReadInt32(),
                Ticks = r.ReadInt32(),
                Timer = r.ReadSingle(),
                AirTime = r.ReadSingle(),
                VX = r.ReadSingle(),
                VY = r.ReadSingle()
            };
        }
    }

    internal sealed class JumpSeed
    {
        public JumpPoint Feet;
        public JumpStart Start;
        public bool Air, Subframe;
        public int Count, Direction, Ticks, Width = 18, Height = 26, Settle;
        public readonly List<JumpRoom> Rooms = new List<JumpRoom>();
        public void Write(BinaryWriter w)
        {
            Feet.Write(w);
            Start.Write(w);
            w.Write(Air);
            w.Write(Subframe);
            w.Write(Count);
            w.Write(Direction);
            w.Write(Ticks);
            w.Write(Width);
            w.Write(Height);
            w.Write(Settle);
            w.Write(Rooms.Count);
            foreach (var room in Rooms)
                room.Write(w);
        }

        public static JumpSeed Read(BinaryReader r)
        {
            var seed = new JumpSeed
            {
                Feet = JumpPoint.Read(r),
                Start = JumpStart.Read(r),
                Air = r.ReadBoolean(),
                Subframe = r.ReadBoolean(),
                Count = r.ReadInt32(),
                Direction = r.ReadInt32(),
                Ticks = r.ReadInt32(), Width = r.ReadInt32(),
                Height = r.ReadInt32(), Settle = r.ReadInt32()
            };
            if (seed.Width < 1 || seed.Width > 480 || seed.Height < 1 || seed.Height > 360 || seed.Settle < 0 || seed.Settle > 480)
                throw new InvalidDataException("Invalid jump dimensions or timing.");
            int count = r.ReadInt32();
            if (count < 1 || count > 32 || seed.Count < 1 || seed.Count > 4096 || seed.Feet.Room < 1 || seed.Feet.Room > seed.Count)
                throw new InvalidDataException("Invalid jump inputs.");
            for (int i = 0; i < count; i++)
                seed.Rooms.Add(JumpRoom.Read(r));
            return seed;
        }
    }
}
