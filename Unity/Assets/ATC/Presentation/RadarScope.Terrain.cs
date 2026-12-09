using System;
using System.Collections.Generic;
using ATC.Core;
using Position = ATC.Core.Position;
using UnityEngine;

namespace ATC.Presentation
{
    internal sealed partial class RadarScope
    {
        internal static readonly Color TerrainAlertColor = new Color(1f, 0.57f, 0.38f);
        private static readonly Color TerrainContourColor = new Color(0.52f, 0.40f, 0.31f, 0.46f);
        private IReadOnlyList<TerrainFeature> chartTerrain;
        private Position[][] terrainContours;

        private static Position[][] BuildTerrainContours(IReadOnlyList<TerrainFeature> terrain)
        {
            const int segments = 40;
            var contours = new List<Position[]>();
            foreach (TerrainFeature feature in terrain)
            {
                for (int elevation = 1000; elevation < feature.PeakFeet; elevation += 1000)
                {
                    double scale = Math.Sqrt(1 - elevation / feature.PeakFeet);
                    var contour = new Position[segments + 1];
                    for (int i = 0; i <= segments; i++)
                    {
                        double angle = 2 * Math.PI * i / segments;
                        contour[i] = new Position(feature.Center.East + Math.Cos(angle) * feature.EastRadiusNm * scale,
                            feature.Center.North + Math.Sin(angle) * feature.NorthRadiusNm * scale);
                    }
                    contours.Add(contour);
                }
            }
            return contours.ToArray();
        }

        private void DrawTerrainContours()
        {
            if (chartTerrain != simulation.Profile.Map.Terrain)
            {
                chartTerrain = simulation.Profile.Map.Terrain;
                terrainContours = BuildTerrainContours(chartTerrain);
            }
            foreach (Position[] contour in terrainContours) DrawMapPath(contour, TerrainContourColor);
        }

        private Rect TerrainMarkerBounds(Vector2 point) =>
            new Rect(point.x - 15 - 39 * textScale, point.y - 21, 12 + 39 * textScale, Mathf.Max(12, 17 * textScale));

        private void DrawTerrainMarker(Vector2 point, bool acknowledged)
        {
            Rect bounds = TerrainMarkerBounds(point);
            Vector2 tip = point + new Vector2(-8, -18);
            Vector2 left = tip + new Vector2(-4, 7), right = tip + new Vector2(4, 7);
            float width = acknowledged ? 1.4f : 2.1f;
            Line(tip, left, TerrainAlertColor, width);
            Line(left, right, TerrainAlertColor, width);
            Line(right, tip, TerrainAlertColor, width);
            float inset = acknowledged ? 0 : 9 * textScale;
            Text(bounds.x + inset, bounds.y, bounds.width - 12 - inset, bounds.height,
                acknowledged ? "TER✓" : "TER", acknowledged ? TextKind.TagMarker : TextKind.AlertMarker, TerrainAlertColor);
        }
    }
}
