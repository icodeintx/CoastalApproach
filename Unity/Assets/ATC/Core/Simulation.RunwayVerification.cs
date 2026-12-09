using System;
using System.Collections.Generic;

namespace ATC.Core
{
    public readonly struct RunwayVerificationAlert
    {
        public RunwayEnd ExpectedRunway { get; }
        public RunwayEnd AlignedRunway { get; }

        internal RunwayVerificationAlert(RunwayEnd expected, RunwayEnd aligned)
        {
            ExpectedRunway = expected;
            AlignedRunway = aligned;
        }
    }

    public sealed partial class Simulation
    {
        // Use a narrow threshold corridor to distinguish a lineup from a crossing or intercept.
        private const double VerificationThresholdHalfWidthNm = 0.35;
        private const double VerificationCourseToleranceDegrees = 15;
        private Dictionary<Aircraft, RunwayVerificationAlert> runwayAlerts = new Dictionary<Aircraft, RunwayVerificationAlert>();
        private Dictionary<Aircraft, RunwayVerificationAlert> previousRunwayAlerts = new Dictionary<Aircraft, RunwayVerificationAlert>();

        public int RunwayVerificationAlertCount => runwayAlerts.Count;

        public RunwayVerificationAlert? GetRunwayVerificationAlert(Aircraft flight) =>
            flight != null && runwayAlerts.TryGetValue(flight, out RunwayVerificationAlert alert) ? alert : (RunwayVerificationAlert?)null;

        private void UpdateRunwayVerificationAlerts()
        {
            (runwayAlerts, previousRunwayAlerts) = (previousRunwayAlerts, runwayAlerts);
            runwayAlerts.Clear();
            foreach (SeparationProjection projection in projections)
            {
                Aircraft flight = projection.Flight;
                if (flight.DepartureGate != null || flight.Hold != null ||
                    (flight.Status != FlightStatus.Controlled && flight.Status != FlightStatus.Approach)) continue;

                RunwayEnd expected = flight.Status == FlightStatus.Approach ? flight.AssignedRunway : ArrivalRunway(flight);
                RunwayEnd other = Facility == ApproachFacility.BayField
                    ? (expected == RunwayEnd.Runway18 ? RunwayEnd.Runway36 : RunwayEnd.Runway18)
                    : (expected == FacilityRunways[0] ? FacilityRunways[1] : FacilityRunways[0]);
                if (!IsLinedUp(flight, other)) continue;

                runwayAlerts.Add(flight, new RunwayVerificationAlert(expected, other));
                if (!previousRunwayAlerts.TryGetValue(flight, out RunwayVerificationAlert previous) ||
                    previous.ExpectedRunway != expected)
                    Log($"{flight.Callsign}: ARV · lined up RWY {other.Designator()}, expected RWY {expected.Designator()}.");
            }
        }

        private static bool IsLinedUp(Aircraft flight, RunwayEnd runway)
        {
            double distance = runway.DistanceToThreshold(flight.Position);
            if (distance <= 0 || distance > ApproachFix.OuterGateNm ||
                Math.Abs(runway.LateralOffset(flight.Position)) > ApproachFix.GateHalfWidthNm ||
                flight.Altitude > Math.Min(4000, distance * 300 + 900) ||
                Math.Abs(Navigation.HeadingDelta(flight.GroundTrack, runway.Course())) > VerificationCourseToleranceDegrees)
                return false;

            Position velocity = flight.GroundVelocity;
            double inbound = runway.InboundComponent(velocity);
            if (inbound <= 1e-6) return false;
            Position crossing = Navigation.AdvanceWithVelocity(flight.Position, velocity, distance * 3600 / inbound);
            return Math.Abs(runway.LateralOffset(crossing)) <= VerificationThresholdHalfWidthNm;
        }
    }
}
