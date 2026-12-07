using System;
using System.Collections.Generic;

namespace ATC.Core
{
    public sealed class HoldingPattern
    {
        public const double AirspeedKnots = 170;
        public const double MinimumAltitudeFeet = 3000;
        public const double MaximumAltitudeFeet = 15000;

        public static IReadOnlyList<HoldingPattern> Published { get; } = Array.AsReadOnly(new[]
        {
            new HoldingPattern("ANCHR", new Position(12, 11), new Position(12, 17),
                new Position(17, 17), new Position(17, 11)),
            new HoldingPattern("BUOYS", new Position(-12, -11), new Position(-12, -17),
                new Position(-17, -17), new Position(-17, -11))
        });

        public string Name { get; }
        public Position Fix => Waypoints[0];
        public IReadOnlyList<Position> Waypoints { get; }

        private HoldingPattern(string name, params Position[] waypoints)
        {
            Name = name;
            Waypoints = Array.AsReadOnly(waypoints);
        }
    }
}
