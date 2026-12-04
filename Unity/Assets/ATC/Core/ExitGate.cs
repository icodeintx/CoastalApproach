using System;
using System.Collections.Generic;
using System.Linq;

namespace ATC.Core
{
    public sealed class ExitGate
    {
        public const double HandoffRangeNm = 3;
        public const double HandoffMinimumFeet = 4000;
        public const double InitialClimbNm = 5;
        internal const double ClimbTargetFeet = 5000;
        internal const double DepartureSpeedKnots = 190;

        public static IReadOnlyList<ExitGate> All { get; } = Array.AsReadOnly(new[]
        {
            new ExitGate("WEST OUT", -16), new ExitGate("SOUTH OUT", 0), new ExitGate("EAST OUT", 16)
        });

        public string Name { get; }
        public Position Position { get; }

        private ExitGate(string name, double east)
        {
            Name = name;
            Position = new Position(east, -Simulation.SectorHalfWidthNm);
        }

        public static ExitGate Find(string name) =>
            All.FirstOrDefault(gate => string.Equals(gate.Name, name, StringComparison.OrdinalIgnoreCase));
    }
}
