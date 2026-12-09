using System;
using System.Collections.Generic;

namespace ATC.Core
{
    public enum RunwayEnd { Runway18 = 18, Runway23 = 23, Runway36 = 36, Runway18Left = 181, Runway18Right = 182 }

    public static class RunwayGeometry
    {
        public const double LengthNm = 1.4;
        private static readonly Position Inbound23 = new Position(Math.Sin(230 * Math.PI / 180), Math.Cos(230 * Math.PI / 180));

        public static string Designator(this RunwayEnd runway) => runway switch
        {
            RunwayEnd.Runway18Left => "18L",
            RunwayEnd.Runway18Right => "18R",
            RunwayEnd.Runway23 => "23",
            RunwayEnd.Runway36 => "36",
            _ => "18"
        };

        public static double Course(this RunwayEnd runway) => runway switch
        {
            RunwayEnd.Runway23 => 230,
            RunwayEnd.Runway36 => 0,
            _ => 180
        };

        public static Position Threshold(this RunwayEnd runway) => runway switch
        {
            RunwayEnd.Runway18Left => new Position(1.8, 0),
            RunwayEnd.Runway18Right => new Position(-1.8, 0),
            RunwayEnd.Runway23 => new Position(0.9, -0.15),
            RunwayEnd.Runway36 => new Position(0, -LengthNm),
            _ => default
        };

        private static Position Inbound(RunwayEnd runway) => runway switch
        {
            RunwayEnd.Runway23 => Inbound23,
            RunwayEnd.Runway36 => new Position(0, 1),
            _ => new Position(0, -1)
        };

        private static Position Lateral(RunwayEnd runway) => runway == RunwayEnd.Runway23
            ? new Position(-Inbound23.North, Inbound23.East) : new Position(1, 0);

        public static Position AtDistance(this RunwayEnd runway, double distance, double lateral = 0)
        {
            Position threshold = runway.Threshold(), inbound = Inbound(runway), side = Lateral(runway);
            return new Position(threshold.East - inbound.East * distance + side.East * lateral,
                threshold.North - inbound.North * distance + side.North * lateral);
        }

        public static double DistanceToThreshold(this RunwayEnd runway, Position position)
        {
            Position threshold = runway.Threshold();
            return -runway.InboundComponent(new Position(position.East - threshold.East, position.North - threshold.North));
        }

        public static double LateralOffset(this RunwayEnd runway, Position position)
        {
            Position threshold = runway.Threshold(), side = Lateral(runway);
            return (position.East - threshold.East) * side.East + (position.North - threshold.North) * side.North;
        }

        public static double InboundComponent(this RunwayEnd runway, Position velocity)
        {
            Position inbound = Inbound(runway);
            return inbound.East * velocity.East + inbound.North * velocity.North;
        }

        public static double DistanceToThreshold(this RunwayEnd runway, double north) =>
            runway.DistanceToThreshold(new Position(0, north));

        public static IReadOnlyList<ApproachFix> ArrivalFixes(this RunwayEnd runway) => runway switch
        {
            RunwayEnd.Runway18Left => ApproachFix.Runway18Left,
            RunwayEnd.Runway18Right => ApproachFix.Runway18Right,
            RunwayEnd.Runway23 => ApproachFix.Runway23,
            RunwayEnd.Runway36 => ApproachFix.Runway36,
            _ => ApproachFix.Runway18
        };

        public static IReadOnlyList<ApproachFix> MissedFixes(this RunwayEnd runway) => runway switch
        {
            RunwayEnd.Runway18Left => ApproachFix.Runway18LeftMissed,
            RunwayEnd.Runway18Right => ApproachFix.Runway18RightMissed,
            RunwayEnd.Runway23 => ApproachFix.Runway23Missed,
            RunwayEnd.Runway36 => ApproachFix.Runway36Missed,
            _ => ApproachFix.Runway18Missed
        };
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
        internal static readonly IReadOnlyList<ApproachFix> Runway18Left = Gates(RunwayEnd.Runway18Left, "PINEE", "CEDRE", "ELMEE");
        internal static readonly IReadOnlyList<ApproachFix> Runway18Right = Gates(RunwayEnd.Runway18Right, "PINEW", "CEDRW", "ELMEW");
        internal static readonly IReadOnlyList<ApproachFix> Runway23 = Gates(RunwayEnd.Runway23, "CROSS", "MARSH", "POINT");
        internal static readonly IReadOnlyList<ApproachFix> Runway18LeftMissed = Missed(RunwayEnd.Runway18Left, "ELMMS", 3);
        internal static readonly IReadOnlyList<ApproachFix> Runway18RightMissed = Missed(RunwayEnd.Runway18Right, "PINMS", -3);
        internal static readonly IReadOnlyList<ApproachFix> Runway23Missed = Missed(RunwayEnd.Runway23, "CRSMS", 3);

        private static IReadOnlyList<ApproachFix> Gates(RunwayEnd runway, string outer, string middle, string inner) =>
            Array.AsReadOnly(new[]
            {
                new ApproachFix(outer, runway.AtDistance(OuterGateNm)),
                new ApproachFix(middle, runway.AtDistance(8)),
                new ApproachFix(inner, runway.AtDistance(InnerGateNm))
            });

        private static IReadOnlyList<ApproachFix> Missed(RunwayEnd runway, string name, double lateral) =>
            Array.AsReadOnly(new[]
            {
                new ApproachFix(name, runway.AtDistance(-4, lateral)),
                new ApproachFix(name + "2", runway.AtDistance(-8, lateral))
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
