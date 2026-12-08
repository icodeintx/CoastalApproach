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

                RunwayEnd expected = flight.Status == FlightStatus.Approach ? flight.AssignedRunway : ActiveRunway;
                RunwayEnd opposite = expected == RunwayEnd.Runway18 ? RunwayEnd.Runway36 : RunwayEnd.Runway18;
                if (!IsLinedUp(flight, opposite)) continue;

                runwayAlerts.Add(flight, new RunwayVerificationAlert(expected, opposite));
                if (!previousRunwayAlerts.TryGetValue(flight, out RunwayVerificationAlert previous) ||
                    previous.ExpectedRunway != expected)
                    Log($"{flight.Callsign}: ARV · lined up RWY {opposite.Designator()}, expected RWY {expected.Designator()}.");
            }
        }

        private static bool IsLinedUp(Aircraft flight, RunwayEnd runway)
        {
            double distance = runway.DistanceToThreshold(flight.Position.North);
            if (distance <= 0 || distance > ApproachFix.OuterGateNm ||
                Math.Abs(flight.Position.East) > ApproachFix.GateHalfWidthNm ||
                flight.Altitude > Math.Min(4000, distance * 300 + 900) ||
                Math.Abs(Navigation.HeadingDelta(flight.GroundTrack, runway.Course())) > VerificationCourseToleranceDegrees)
                return false;

            Position velocity = flight.GroundVelocity;
            if (Math.Abs(velocity.North) < 1e-6) return false;
            double thresholdEast = flight.Position.East + velocity.East * (runway.Threshold().North - flight.Position.North) / velocity.North;
            return Math.Abs(thresholdEast) <= VerificationThresholdHalfWidthNm;
        }
    }
}
