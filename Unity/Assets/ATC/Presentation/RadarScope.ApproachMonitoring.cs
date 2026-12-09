using System;
using ATC.Core;
using UnityEngine;

namespace ATC.Presentation
{
    internal sealed partial class RadarScope
    {
        private static readonly Color MonitorColor = new Color(0.61f, 0.88f, 1f);
        private static readonly Color MonitorZoneColor = new Color(0.35f, 0.61f, 0.73f, 0.15f);

        private void DrawMonitoringRunways()
        {
            if (simulation.Facility == ApproachFacility.Parallel)
            {
                float halfWidth = (float)Simulation.ParallelZoneHalfWidthNm;
                Vector2 northWest = Map(new Position(-halfWidth, ApproachFix.OuterGateNm));
                Vector2 southEast = Map(new Position(halfWidth, 0));
                Fill(Rect.MinMaxRect(northWest.x, northWest.y, southEast.x, southEast.y), MonitorZoneColor);
                Line(northWest, new Vector2(northWest.x, southEast.y), graduation);
                Line(new Vector2(southEast.x, northWest.y), southEast, graduation);
                Text(northWest.x - 51, northWest.y - 20, 112, 18, "PROTECTED ZONE", mapLabel, muted);
            }
            foreach (RunwayEnd runway in simulation.FacilityRunways)
            {
                Vector2 threshold = Map(runway.Threshold());
                Vector2 end = Map(runway.AtDistance(-RunwayGeometry.LengthNm));
                Color color = RunwayColor(simulation.GetRunwayStatus(runway));
                Line(threshold, end, color, 3);
                Vector2 across = (end - threshold).normalized;
                across = new Vector2(-across.y, across.x) * 5;
                Line(threshold - across, threshold + across, color, 1.5f);
                Rect caption = MonitoringRunwayCaption(runway);
                Text(caption.x, caption.y, caption.width, caption.height, $"RWY {runway.Designator()}", mapLabel, color);
            }
            if (simulation.Facility == ApproachFacility.Converging)
            {
                Position start = RunwayEnd.Runway23.Threshold(), next = RunwayEnd.Runway23.AtDistance(-1);
                Position crossing = RunwayEnd.Runway23.AtDistance(start.East / (next.East - start.East));
                DrawFixSymbol(Map(crossing), MonitorColor, 5);
            }
        }

        private Rect MonitoringRunwayCaption(RunwayEnd runway)
        {
            Vector2 end = Map(runway.AtDistance(-RunwayGeometry.LengthNm));
            float x = runway == RunwayEnd.Runway18Right || runway == RunwayEnd.Runway18 ? end.x - 59 : end.x + 9;
            return new Rect(x, end.y + 3, 52, 18);
        }

        private void AddMonitoringRunwayObstacles()
        {
            foreach (RunwayEnd runway in simulation.FacilityRunways)
            {
                Vector2 threshold = Map(runway.Threshold());
                Vector2 end = Map(runway.AtDistance(-RunwayGeometry.LengthNm));
                tagObstacles.Add(Rect.MinMaxRect(Mathf.Min(threshold.x, end.x) - 6, Mathf.Min(threshold.y, end.y) - 6,
                    Mathf.Max(threshold.x, end.x) + 6, Mathf.Max(threshold.y, end.y) + 6));
                tagObstacles.Add(MonitoringRunwayCaption(runway));
            }
        }

        private void DrawMonitoringRunwayStatus()
        {
            int y = 702;
            foreach (RunwayEnd runway in simulation.FacilityRunways)
            {
                RunwayStatus status = simulation.GetRunwayStatus(runway);
                double seconds = Math.Ceiling(simulation.GetRunwayStatusSecondsRemaining(runway));
                string state = status switch
                {
                    RunwayStatus.Occupied => MonitoringOccupancy(runway, seconds),
                    RunwayStatus.Spacing => $"SPACING · {seconds:0}s",
                    _ => "CLEAR"
                };
                Text(540, y, 300, 19, $"RWY {runway.Designator()} {state}", tagData, RunwayColor(status));
                y += 19;
            }
        }

        private string MonitoringOccupancy(RunwayEnd runway, double seconds)
        {
            Aircraft occupant = simulation.GetRunwayOccupant(runway);
            string state = occupant.AssignedRunway == runway ? "OCCUPIED" : "BLOCKED";
            return $"{state} · {occupant.Callsign} · {seconds:0}s";
        }

        private Rect MonitorMarkerBounds(Vector2 point) =>
            new Rect(point.x - 16 - 41 * textScale, point.y - 35, 41 * textScale + 10, 17 * textScale);

        private void DrawApproachMonitorMarker(Vector2 point, ApproachMonitorAlert alert)
        {
            Rect bounds = MonitorMarkerBounds(point);
            string caption = alert.Kind switch
            {
                ApproachMonitorKind.ParallelZone => "ZONE",
                ApproachMonitorKind.ParallelDrift => "DRIFT",
                _ => "XING"
            };
            Line(new Vector2(bounds.xMax - 3, bounds.y + 4), new Vector2(bounds.xMax - 3, bounds.yMax - 3), MonitorColor, 2);
            Text(bounds.x, bounds.y, bounds.width - 6, bounds.height, caption, TextKind.AlertMarker, MonitorColor);
        }
    }
}
