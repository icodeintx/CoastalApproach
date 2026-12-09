using System;
using ATC.Core;
using UnityEngine;

namespace ATC.Presentation
{
    internal sealed partial class RadarScope
    {
        private static readonly Color SpacingColor = new Color(0.47f, 0.73f, 0.86f);
        private static readonly Color ShortSpacingColor = new Color(0.64f, 0.86f, 1f);

        private ArrivalSpacing? VisibleArrivalSpacing(Aircraft flight)
        {
            if (!(simulation.GetArrivalSpacing(flight) is ArrivalSpacing spacing) ||
                !scopeTargets.Exists(target => target.Flight == spacing.Leader) ||
                !scopeTargets.Exists(target => target.Flight == spacing.Follower) ||
                DisplayTrack(spacing.Leader)?.State != SurveillanceTrackState.Live ||
                DisplayTrack(spacing.Follower)?.State != SurveillanceTrackState.Live)
                return null;
            return spacing;
        }

        private void DrawArrivalSpacingRuler(ArrivalSpacing spacing)
        {
            RunwayEnd runway = simulation.ArrivalRunway(spacing.Leader);
            double leadDistance = runway.DistanceToThreshold(spacing.Leader.Position);
            double followDistance = runway.DistanceToThreshold(spacing.Follower.Position);
            const double rulerOffset = -1.6;
            Vector2 lead = Map(runway.AtDistance(leadDistance, rulerOffset));
            Vector2 follow = Map(runway.AtDistance(followDistance, rulerOffset));
            Color color = spacing.ShortNow || spacing.ShortAtLeadTouchdown ? ShortSpacingColor : SpacingColor;
            Line(lead, follow, color, 1.25f);
            Line(lead, lead + new Vector2(8, 0), color, 1.25f);
            Line(follow, follow + new Vector2(8, 0), color, 1.25f);

            Vector2 minimum = Map(runway.AtDistance(leadDistance + spacing.MinimumGapNm, rulerOffset));
            Line(minimum - new Vector2(5, 0), minimum + new Vector2(5, 0), color, 1.75f);
            Text(minimum.x - 61, minimum.y - 8, 55, 16, $"{spacing.MinimumGapNm:0} NM MIN", mapLabel, color);
        }

        private void DrawArrivalSpacingReadout(ArrivalSpacing spacing)
        {
            string gapType = spacing.UsesWakeSpacing ? "WAKE" : "TRAIL";
            string status = spacing.ShortNow ? $"{gapType} SHORT" :
                spacing.ShortAtLeadTouchdown ? $"{gapType} CLOSING" :
                spacing.ShortTouchdownInterval ? "TD SHORT" : $"{gapType} GAP";
            string touchdown = spacing.TouchdownIntervalSeconds < 0 ? "TD ORDER REVERSED" :
                $"TD {Math.Floor(spacing.TouchdownIntervalSeconds):0}/{Simulation.MinimumLandingIntervalSeconds}s";
            Color color = spacing.ShortNow || spacing.ShortAtLeadTouchdown || spacing.ShortTouchdownInterval ? ShortSpacingColor : SpacingColor;
            Text(15, 721, 525, 18,
                $"{status} {spacing.GapNm:0.0}/{spacing.MinimumGapNm:0} NM · AT LEAD TD {spacing.GapAtLeadTouchdownNm:0.0} · {touchdown}",
                tagData, color);
        }
    }
}
