using System;
using System.Collections.Generic;

namespace ATC.Core
{
    public enum RunwayEnd { Runway18 = 18, Runway36 = 36 }

    public static class RunwayGeometry
    {
        private const double LengthNm = 1.4;

        public static string Designator(this RunwayEnd runway) => runway == RunwayEnd.Runway18 ? "18" : "36";
        public static double Course(this RunwayEnd runway) => runway == RunwayEnd.Runway18 ? 180 : 0;
        public static Position Threshold(this RunwayEnd runway) => runway.AtDistance(0);
        public static Position AtDistance(this RunwayEnd runway, double distance, double east = 0) =>
            new Position(east, runway == RunwayEnd.Runway18 ? distance : -LengthNm - distance);

        public static double DistanceToThreshold(this RunwayEnd runway, double north) =>
            runway == RunwayEnd.Runway18 ? north : -LengthNm - north;

        public static IReadOnlyList<ApproachFix> ArrivalFixes(this RunwayEnd runway) =>
            runway == RunwayEnd.Runway18 ? ApproachFix.Runway18 : ApproachFix.Runway36;

        public static IReadOnlyList<ApproachFix> MissedFixes(this RunwayEnd runway) =>
            runway == RunwayEnd.Runway18 ? ApproachFix.Runway18Missed : ApproachFix.Runway36Missed;
    }

    public sealed class ApproachFix
    {
        public const int OuterGateNm = 12;
        public const int InnerGateNm = 4;
        public const double GateHalfWidthNm = 1.5;

        public static IReadOnlyList<ApproachFix> Runway18 { get; } = Array.AsReadOnly(new[]
        {
            new ApproachFix("HARBX", OuterGateNm),
            new ApproachFix("DUNES", 8),
            new ApproachFix("INLET", InnerGateNm)
        });

        public static IReadOnlyList<ApproachFix> Runway18Missed { get; } = Array.AsReadOnly(new[]
        {
            new ApproachFix("BAYMS", -4),
            new ApproachFix("SHELF", -4, 8),
            new ApproachFix("RELAY", 12, 8)
        });

        public static IReadOnlyList<ApproachFix> Runway36 { get; } = Array.AsReadOnly(new[]
        {
            new ApproachFix("SANDS", RunwayEnd.Runway36.AtDistance(OuterGateNm)),
            new ApproachFix("TIDAL", RunwayEnd.Runway36.AtDistance(8)),
            new ApproachFix("JETTY", RunwayEnd.Runway36.AtDistance(InnerGateNm))
        });

        public static IReadOnlyList<ApproachFix> Runway36Missed { get; } = Array.AsReadOnly(new[]
        {
            new ApproachFix("COVEM", RunwayEnd.Runway36.AtDistance(-4)),
            new ApproachFix("POINT", RunwayEnd.Runway36.AtDistance(-4, -8)),
            new ApproachFix("SHOAL", RunwayEnd.Runway36.AtDistance(12, -8))
        });

        public string Name { get; }
        public Position Position { get; }

        private ApproachFix(string name, int northNm, int eastNm = 0)
            : this(name, new Position(eastNm, northNm))
        {
        }

        private ApproachFix(string name, Position position)
        {
            Name = name;
            Position = position;
        }
    }
}
