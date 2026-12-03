using System;
using System.Collections.Generic;

namespace ATC.Core
{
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

        public string Name { get; }
        public Position Position { get; }

        private ApproachFix(string name, int northNm, int eastNm = 0)
        {
            Name = name;
            Position = new Position(eastNm, northNm);
        }
    }
}
