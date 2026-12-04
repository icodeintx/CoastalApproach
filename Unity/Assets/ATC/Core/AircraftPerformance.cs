namespace ATC.Core
{
    public sealed class AircraftPerformance
    {
        public static AircraftPerformance Light { get; } = new AircraftPerformance("Light", "LGT", 4.5, 2300, 2400, 3, 20, 115, 2100);
        public static AircraftPerformance Medium { get; } = new AircraftPerformance("Medium", "MED", 3, 1800, 1800, 2, 27, 130, 1600);
        public static AircraftPerformance Heavy { get; } = new AircraftPerformance("Heavy", "HVY", 2.2, 1250, 1350, 1.3, 34, 145, 1100);

        public string Name { get; }
        public string Abbreviation { get; }
        public double TurnDegreesPerSecond { get; }
        public double ClimbFeetPerMinute { get; }
        public double DescentFeetPerMinute { get; }
        public double AccelerationKnotsPerSecond { get; }
        public int TakeoffRollSeconds { get; }
        public double LiftoffKnots { get; }
        public double DepartureClimbFeetPerMinute { get; }

        private AircraftPerformance(string name, string abbreviation, double turnDegreesPerSecond,
            double climbFeetPerMinute, double descentFeetPerMinute, double accelerationKnotsPerSecond,
            int takeoffRollSeconds, double liftoffKnots, double departureClimbFeetPerMinute)
        {
            Name = name;
            Abbreviation = abbreviation;
            TurnDegreesPerSecond = turnDegreesPerSecond;
            ClimbFeetPerMinute = climbFeetPerMinute;
            DescentFeetPerMinute = descentFeetPerMinute;
            AccelerationKnotsPerSecond = accelerationKnotsPerSecond;
            TakeoffRollSeconds = takeoffRollSeconds;
            LiftoffKnots = liftoffKnots;
            DepartureClimbFeetPerMinute = departureClimbFeetPerMinute;
        }
    }
}
