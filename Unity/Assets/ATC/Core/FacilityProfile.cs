using System;
using System.Collections.Generic;

namespace ATC.Core
{
    public enum ApproachFacility { BayField, Parallel, Converging }

    [Flags]
    public enum ScopeLayer
    {
        RangeRings = 1,
        Coastline = 2,
        AirportDetail = 4,
        ApproachFixes = 8,
        ExitGates = 16,
        All = RangeRings | Coastline | AirportDetail | ApproachFixes | ExitGates
    }

    public readonly struct SectorBounds
    {
        public static SectorBounds Standard { get; } = new SectorBounds(-Simulation.SectorHalfWidthNm, Simulation.SectorHalfWidthNm,
            -Simulation.SectorHalfWidthNm, Simulation.SectorHalfWidthNm);
        public double West { get; }
        public double East { get; }
        public double South { get; }
        public double North { get; }

        internal SectorBounds(double west, double east, double south, double north)
        {
            West = west;
            East = east;
            South = south;
            North = north;
        }

        public bool Contains(Position point) =>
            point.East >= West && point.East <= East && point.North >= South && point.North <= North;

        internal double SecondsToExit(Position point, double eastRate, double northRate) =>
            Math.Min(TimeToEdge(point.East, eastRate, West, East), TimeToEdge(point.North, northRate, South, North));

        private static double TimeToEdge(double position, double rate, double lower, double upper) =>
            rate == 0 ? double.PositiveInfinity : ((rate > 0 ? upper : lower) - position) / rate;
    }

    public sealed class FacilityProfile
    {
        internal const double TwinBayZoneHalfWidthNm = 0.45;
        public static FacilityProfile BayField { get; } = new FacilityProfile(
            ApproachFacility.BayField, "bay-field", "Bay Field",
            new[] { RunwayEnd.Runway18, RunwayEnd.Runway36 }, allowsRunwayChanges: true,
            independentRunways: false, SectorBounds.Standard, FacilityMap.BayField, ExitGate.All);

        public static FacilityProfile TwinBay { get; } = new FacilityProfile(
            ApproachFacility.Parallel, "parallel-monitoring", "Twin Bay",
            new[] { RunwayEnd.Runway18Left, RunwayEnd.Runway18Right }, allowsRunwayChanges: false,
            independentRunways: true, SectorBounds.Standard, FacilityMap.Monitoring, Array.Empty<ExitGate>(),
            protectedFinalZone: new SectorBounds(-TwinBayZoneHalfWidthNm, TwinBayZoneHalfWidthNm, 0, ApproachFix.OuterGateNm));

        public static FacilityProfile CapeJunction { get; } = new FacilityProfile(
            ApproachFacility.Converging, "converging-monitoring", "Cape Junction",
            new[] { RunwayEnd.Runway18, RunwayEnd.Runway23 }, allowsRunwayChanges: false,
            independentRunways: false, SectorBounds.Standard, FacilityMap.Monitoring, Array.Empty<ExitGate>(),
            runwayIntersection: CapeJunctionIntersection());

        public ApproachFacility Kind { get; }
        public string Id { get; }
        public string Name { get; }
        public IReadOnlyList<RunwayEnd> Runways { get; }
        public RunwayEnd DefaultRunway => Runways[0];
        public bool AllowsRunwayChanges { get; }
        public bool IndependentRunways { get; }
        public SectorBounds Airspace { get; }
        public FacilityMap Map { get; }
        public IReadOnlyList<ExitGate> DepartureGates { get; }
        public SectorBounds? ProtectedFinalZone { get; }
        public Position? RunwayIntersection { get; }

        private FacilityProfile(ApproachFacility kind, string id, string name, RunwayEnd[] runways,
            bool allowsRunwayChanges, bool independentRunways, SectorBounds airspace, FacilityMap map,
            IReadOnlyList<ExitGate> departureGates, SectorBounds? protectedFinalZone = null, Position? runwayIntersection = null)
        {
            Kind = kind;
            Id = id;
            Name = name;
            Runways = Array.AsReadOnly(runways);
            AllowsRunwayChanges = allowsRunwayChanges;
            IndependentRunways = independentRunways;
            Airspace = airspace;
            Map = map;
            DepartureGates = departureGates;
            ProtectedFinalZone = protectedFinalZone;
            RunwayIntersection = runwayIntersection;
        }

        public static FacilityProfile For(ApproachFacility facility) => facility switch
        {
            ApproachFacility.BayField => BayField,
            ApproachFacility.Parallel => TwinBay,
            ApproachFacility.Converging => CapeJunction,
            _ => throw new ArgumentOutOfRangeException(nameof(facility))
        };

        public RunwayEnd OtherRunway(RunwayEnd runway) => runway == Runways[0] ? Runways[1] : Runways[0];

        public IReadOnlyList<ApproachFix> ArrivalFixes(RunwayEnd runway) =>
            runway == Runways[0] || runway == Runways[1] ? runway.ArrivalFixes() : Array.Empty<ApproachFix>();

        private static Position CapeJunctionIntersection()
        {
            Position start = RunwayEnd.Runway23.Threshold();
            Position next = RunwayEnd.Runway23.AtDistance(-1);
            return RunwayEnd.Runway23.AtDistance(start.East / (next.East - start.East));
        }
    }
}
