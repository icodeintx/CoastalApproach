using System;

namespace ATC.Core
{
    public readonly struct ArrivalSpacing
    {
        public Aircraft Leader { get; }
        public Aircraft Follower { get; }
        public double GapNm { get; }
        public double MinimumGapNm { get; }
        public double GapAtLeadTouchdownNm { get; }
        public double TouchdownIntervalSeconds { get; }
        public bool UsesWakeSpacing => MinimumGapNm > Simulation.HorizontalSeparationNm;
        public bool ShortNow => GapNm < MinimumGapNm;
        public bool ShortAtLeadTouchdown => GapAtLeadTouchdownNm < MinimumGapNm;
        public bool ShortTouchdownInterval => TouchdownIntervalSeconds < Simulation.MinimumLandingIntervalSeconds;

        internal ArrivalSpacing(Aircraft leader, Aircraft follower, double gapNm, double minimumGapNm,
            double gapAtLeadTouchdownNm, double touchdownIntervalSeconds)
        {
            Leader = leader;
            Follower = follower;
            GapNm = gapNm;
            MinimumGapNm = minimumGapNm;
            GapAtLeadTouchdownNm = gapAtLeadTouchdownNm;
            TouchdownIntervalSeconds = touchdownIntervalSeconds;
        }
    }

    public sealed partial class Simulation
    {
        public ArrivalSpacing? GetArrivalSpacing(Aircraft selected)
        {
            if (selected == null || !aircraft.Contains(selected) || !IsSequencedOnFinal(selected, out double selectedDistance))
                return null;

            Aircraft ahead = null, behind = null;
            double aheadDistance = 0, behindDistance = double.PositiveInfinity;
            foreach (Aircraft flight in aircraft)
            {
                if (flight == selected || ArrivalRunway(flight) != ArrivalRunway(selected) ||
                    !IsSequencedOnFinal(flight, out double distance)) continue;
                if (distance < selectedDistance ||
                    (distance == selectedDistance && string.CompareOrdinal(flight.Callsign, selected.Callsign) < 0))
                {
                    if (distance < aheadDistance) continue;
                    ahead = flight;
                    aheadDistance = distance;
                }
                else if (distance < behindDistance)
                {
                    behind = flight;
                    behindDistance = distance;
                }
            }

            if (ahead != null) return BuildArrivalSpacing(ahead, aheadDistance, selected, selectedDistance);
            if (behind != null) return BuildArrivalSpacing(selected, selectedDistance, behind, behindDistance);
            return null;
        }

        private bool IsSequencedOnFinal(Aircraft flight, out double distance)
        {
            RunwayEnd runway = ArrivalRunway(flight);
            distance = runway.DistanceToThreshold(flight.Position);
            return flight.DepartureGate == null && flight.Hold == null &&
                (flight.Status == FlightStatus.Controlled || (flight.Status == FlightStatus.Approach && flight.AssignedRunway == runway)) &&
                distance > 0 && distance <= ApproachFix.OuterGateNm &&
                Math.Abs(runway.LateralOffset(flight.Position)) <= 0.75 &&
                Math.Abs(flight.Altitude - 300 * distance) <= 900 &&
                Math.Abs(Navigation.HeadingDelta(flight.GroundTrack, runway.Course())) <= 15;
        }

        private ArrivalSpacing BuildArrivalSpacing(Aircraft lead, double leadDistance, Aircraft follow, double followDistance)
        {
            double leadEta = SecondsToThreshold(lead, leadDistance);
            double followEta = SecondsToThreshold(follow, followDistance);
            double gapAtLeadTouchdown = Math.Max(0, followDistance - ArrivalRunway(follow).InboundComponent(follow.GroundVelocity) * leadEta / 3600);
            return new ArrivalSpacing(lead, follow, followDistance - leadDistance,
                WakeSpacingNm(lead.Performance, follow.Performance), gapAtLeadTouchdown, followEta - leadEta);
        }

        private double SecondsToThreshold(Aircraft flight, double distance) =>
            scheduledTouchdowns.TryGetValue(flight, out long touchdown) ? Math.Max(0, touchdown - ticks) * StepSeconds :
                distance * 3600 / ArrivalRunway(flight).InboundComponent(flight.GroundVelocity);

        private static double WakeSpacingNm(AircraftPerformance lead, AircraftPerformance follow)
        {
            // Three training profiles model only a subset of runway wake-spacing combinations.
            if (lead == AircraftPerformance.Heavy)
            {
                if (follow == AircraftPerformance.Light) return 6;
                if (follow == AircraftPerformance.Medium) return 5;
                return 4;
            }
            return lead == AircraftPerformance.Medium && follow == AircraftPerformance.Light ? 4 : HorizontalSeparationNm;
        }
    }
}
