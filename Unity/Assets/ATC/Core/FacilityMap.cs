using System;
using System.Collections.Generic;

namespace ATC.Core
{
    public sealed class FacilityMap
    {
        public ScopeLayer Layers { get; }
        public IReadOnlyList<IReadOnlyList<Position>> Shorelines { get; }
        public IReadOnlyList<TerrainFeature> Terrain { get; } = TerrainMap.Features;
        public IReadOnlyList<HoldingPattern> Holds { get; } = HoldingPattern.Published;
        public (Position Northwest, Position Southeast)? AirportApron { get; }
        public IReadOnlyList<(IReadOnlyList<Position> Points, float Width)> AirportPaths { get; }
        public IReadOnlyList<IReadOnlyList<Position>> AirportDetailPaths { get; }
        public IReadOnlyList<(Position Northwest, Position Southeast, bool Accent)> AirportDetailFootprints { get; }

        private FacilityMap(ScopeLayer layers, IReadOnlyList<IReadOnlyList<Position>> shorelines = null,
            (Position, Position)? airportApron = null,
            IReadOnlyList<(IReadOnlyList<Position>, float)> airportPaths = null,
            IReadOnlyList<IReadOnlyList<Position>> airportDetailPaths = null,
            IReadOnlyList<(Position, Position, bool)> airportDetailFootprints = null)
        {
            Layers = layers;
            Shorelines = shorelines ?? Array.Empty<IReadOnlyList<Position>>();
            AirportApron = airportApron;
            AirportPaths = airportPaths ?? Array.Empty<(IReadOnlyList<Position>, float)>();
            AirportDetailPaths = airportDetailPaths ?? Array.Empty<IReadOnlyList<Position>>();
            AirportDetailFootprints = airportDetailFootprints ?? Array.Empty<(Position, Position, bool)>();
        }

        internal static FacilityMap Monitoring { get; } = new FacilityMap(ScopeLayer.RangeRings | ScopeLayer.ApproachFixes);

        // Chart coordinates are nautical miles east and north of the profile origin.
        internal static FacilityMap BayField { get; } = new FacilityMap(ScopeLayer.All,
            shorelines: Array.AsReadOnly(new[]
            {
                Path(new Position(3, 31), new Position(4.1, 27), new Position(6.2, 23),
                    new Position(7.1, 20.6), new Position(6.4, 18.1), new Position(4.7, 15.6),
                    new Position(4.2, 13.4), new Position(5.1, 10.8), new Position(4.2, 8.1),
                    new Position(2.7, 6.6), new Position(2.3, 4.3), new Position(1.4, 1.6),
                    new Position(1.7, -0.8), new Position(2.3, -2.4), new Position(1.7, -3.8),
                    new Position(-0.2, -4.7), new Position(-0.8, -6.1), new Position(0.3, -7.6),
                    new Position(2.4, -7.1), new Position(3.3, -8.7), new Position(2.7, -10.6),
                    new Position(4.8, -13.3), new Position(5.8, -17.4), new Position(8.2, -20.5),
                    new Position(8.7, -23.4), new Position(9.9, -25.1), new Position(12.2, -27.7),
                    new Position(12.7, -31)),
                Path(new Position(4.2, -5.5), new Position(5.2, -5.8), new Position(6.4, -7.1),
                    new Position(7.1, -9.6), new Position(6.6, -10), new Position(5.8, -8.5), new Position(4.3, -6.7),
                    new Position(4.2, -5.5))
            }),
            airportApron: (new Position(-1.72, -0.36), new Position(-1.02, -1.03)),
            airportPaths: Array.AsReadOnly(new[]
            {
                (Path(new Position(-0.75, 0), new Position(-0.75, -1.4)), 1.25f),
                (Path(new Position(-0.75, 0), new Position(0, 0)), 1f),
                (Path(new Position(-0.75, -1.4), new Position(0, -1.4)), 1f),
                (Path(new Position(-1.04, -0.65), new Position(-0.75, -0.65)), 1f)
            }),
            airportDetailPaths: Array.AsReadOnly(new[]
            {
                Path(new Position(0.74, 0.37), new Position(-1.52, 0.43), new Position(-2.22, 0.03),
                    new Position(-2.22, -1.32), new Position(-1.69, -1.76), new Position(0.75, -1.76), new Position(0.74, 0.37)),
                Path(new Position(0, -0.72), new Position(-0.35, -0.9), new Position(-0.75, -0.9)),
                Path(new Position(-0.25, 0.08), new Position(-0.25, -0.08)),
                Path(new Position(-0.25, -1.32), new Position(-0.25, -1.48)),
                Path(new Position(-1.72, -0.52), new Position(-1.48, -0.52)),
                Path(new Position(-1.72, -0.81), new Position(-1.48, -0.81))
            }),
            airportDetailFootprints: Array.AsReadOnly(new[]
            {
                (new Position(-1.98, -0.43), new Position(-1.72, -0.95), true),
                (new Position(-1.74, -0.04), new Position(-1.39, -0.26), false),
                (new Position(-1.69, -1.22), new Position(-1.32, -1.56), false)
            }));

        private static IReadOnlyList<Position> Path(params Position[] points) => Array.AsReadOnly(points);
    }
}
