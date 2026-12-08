using System;
using System.Collections.Generic;

namespace ATC.Core
{
    public readonly struct TerrainFeature
    {
        public string Name { get; }
        public Position Center { get; }
        public double EastRadiusNm { get; }
        public double NorthRadiusNm { get; }
        public double PeakFeet { get; }

        internal TerrainFeature(string name, Position center, double eastRadiusNm, double northRadiusNm, double peakFeet)
        {
            Name = name;
            Center = center;
            EastRadiusNm = eastRadiusNm;
            NorthRadiusNm = northRadiusNm;
            PeakFeet = peakFeet;
        }

        internal double ElevationAt(Position position)
        {
            double east = (position.East - Center.East) / EastRadiusNm;
            double north = (position.North - Center.North) / NorthRadiusNm;
            return Math.Max(0, PeakFeet * (1 - east * east - north * north));
        }

        internal bool WithinReach(Position position, double distance) =>
            Math.Abs(position.East - Center.East) <= EastRadiusNm + distance &&
            Math.Abs(position.North - Center.North) <= NorthRadiusNm + distance;
    }

    public static class TerrainMap
    {
        public static IReadOnlyList<TerrainFeature> Features { get; } = Array.AsReadOnly(new[]
        {
            new TerrainFeature("West Ridge", new Position(-15, 9), 11, 9, 2700),
            new TerrainFeature("South Hills", new Position(-14, -13), 9, 7, 1900)
        });
    }
}
