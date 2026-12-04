using System;

namespace ATC.Core
{
    // Coordinates: nautical miles east/north of runway 18's threshold.
    // Headings and tracks: degrees clockwise from north.
    public readonly struct Position
    {
        public double East { get; }
        public double North { get; }
        public Position(double east, double north) { East = east; North = north; }
        public double DistanceTo(Position other)
        {
            double x = East - other.East, y = North - other.North;
            return Math.Sqrt(x * x + y * y);
        }
    }

    public static class Navigation
    {
        public static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        public static double Normalize(double heading) => ((heading % 360) + 360) % 360;
        public static double HeadingDelta(double current, double target) => Normalize(target - current + 180) - 180;
        public static double MoveTowards(double current, double target, double maxDelta)
            => current + Math.Sign(target - current) * Math.Min(Math.Abs(target - current), maxDelta);
        public static double Bearing(Position from, Position to)
            => Normalize(Math.Atan2(to.East - from.East, to.North - from.North) * 180 / Math.PI);
        public static Position Advance(Position position, double heading, double knots, double seconds)
        {
            double radians = heading * Math.PI / 180, distance = knots * seconds / 3600;
            return new Position(position.East + Math.Sin(radians) * distance,
                position.North + Math.Cos(radians) * distance);
        }

        public static Position AdvanceWithVelocity(Position position, Position velocityKnots, double seconds) =>
            new Position(position.East + velocityKnots.East * (seconds / 3600),
                position.North + velocityKnots.North * (seconds / 3600));
    }
}
