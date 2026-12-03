namespace ATC.Core
{
    public sealed class AircraftPerformance
    {
        public static AircraftPerformance Light { get; } = new AircraftPerformance("Light", "LGT", 4.5, 2300, 2400, 3);
        public static AircraftPerformance Medium { get; } = new AircraftPerformance("Medium", "MED", 3, 1800, 1800, 2);
        public static AircraftPerformance Heavy { get; } = new AircraftPerformance("Heavy", "HVY", 2.2, 1250, 1350, 1.3);

        public string Name { get; }
        public string Abbreviation { get; }
        public double TurnDegreesPerSecond { get; }
        public double ClimbFeetPerMinute { get; }
        public double DescentFeetPerMinute { get; }
        public double AccelerationKnotsPerSecond { get; }

        private AircraftPerformance(string name, string abbreviation, double turnDegreesPerSecond,
            double climbFeetPerMinute, double descentFeetPerMinute, double accelerationKnotsPerSecond)
        {
            Name = name;
            Abbreviation = abbreviation;
            TurnDegreesPerSecond = turnDegreesPerSecond;
            ClimbFeetPerMinute = climbFeetPerMinute;
            DescentFeetPerMinute = descentFeetPerMinute;
            AccelerationKnotsPerSecond = accelerationKnotsPerSecond;
        }
    }
}
