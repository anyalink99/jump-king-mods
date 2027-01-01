using System;

namespace JKRuntime.Simulation
{
    public struct SimulationInput
    {
        public readonly int Direction;
        public readonly bool Jump;
        public readonly uint ExtraButtons;
        public SimulationInput(int direction, bool jump, uint extraButtons = 0)
        {
            if (direction < -1 || direction > 1) throw new ArgumentOutOfRangeException("direction");
            Direction = direction; Jump = jump; ExtraButtons = extraButtons;
        }
    }
}
