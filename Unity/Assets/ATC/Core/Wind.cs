using System;

namespace ATC.Core
{
    // One steady wind throughout the sector. Direction is where the wind comes from.
    public readonly struct Wind
    {
        public const double MaximumKnots = 60;
        public double FromDegrees { get; }
        public double Knots { get; }
        public bool IsCalm => Knots == 0;
        private readonly Position velocity;

        public Wind(double fromDegrees, double knots)
        {
            if (!Navigation.IsFinite(fromDegrees) || fromDegrees < 0 || fromDegrees > 360)
                throw new ArgumentOutOfRangeException(nameof(fromDegrees), "Wind direction must be 0–360°.");
            if (!Navigation.IsFinite(knots) || knots < 0 || knots > MaximumKnots)
                throw new ArgumentOutOfRangeException(nameof(knots), $"Wind speed must be 0–{MaximumKnots:0} kt.");
            FromDegrees = Navigation.Normalize(fromDegrees);
            Knots = knots;
            double radians = FromDegrees * Math.PI / 180;
            velocity = new Position(-Math.Sin(radians) * knots, -Math.Cos(radians) * knots);
        }

        public Position GroundVelocity(double heading, double airspeed)
        {
            double radians = heading * Math.PI / 180;
            return new Position(airspeed * Math.Sin(radians) + velocity.East,
                airspeed * Math.Cos(radians) + velocity.North);
        }

        public double HeadingForTrack(double track, double airspeed)
        {
            if (IsCalm) return track;
            double radians = track * Math.PI / 180;
            double crosswind = velocity.East * Math.Cos(radians) - velocity.North * Math.Sin(radians);
            double crab = Math.Asin(Math.Max(-1, Math.Min(1, -crosswind / airspeed))) * 180 / Math.PI;
            return Navigation.Normalize(track + crab);
        }

        internal Position Drift(Position position, double seconds) => Navigation.AdvanceWithVelocity(position, velocity, seconds);
    }
}
