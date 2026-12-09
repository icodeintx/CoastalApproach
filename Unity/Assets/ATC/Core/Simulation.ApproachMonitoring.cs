using System;
using System.Collections.Generic;

namespace ATC.Core
{
    public enum ApproachMonitorKind { ParallelDrift, ParallelZone, ConvergingGap }

    public readonly struct ApproachMonitorAlert
    {
        public ApproachMonitorKind Kind { get; }
        public double Seconds { get; }
        public Aircraft Other { get; }

        internal ApproachMonitorAlert(ApproachMonitorKind kind, double seconds, Aircraft other = null)
        {
            Kind = kind;
            Seconds = seconds;
            Other = other;
        }
    }

    public sealed partial class Simulation
    {
        public const double ParallelZoneHalfWidthNm = FacilityProfile.TwinBayZoneHalfWidthNm;
        private const int ParallelDriftLookAheadSeconds = 20;
        private readonly Dictionary<Aircraft, ApproachMonitorAlert> approachMonitorAlerts =
            new Dictionary<Aircraft, ApproachMonitorAlert>();
        private readonly RunwayWindow sharedRunwayWindow = new RunwayWindow();
        private readonly RunwayWindow rightRunwayWindow = new RunwayWindow();

        private sealed class RunwayWindow
        {
            public long ReadyAt, VacatesAt;
            public Aircraft Occupant, LandingBlocker;
        }

        public ApproachFacility Facility => Profile.Kind;
        public string FacilityName => Profile.Name;
        public IReadOnlyList<RunwayEnd> FacilityRunways => Profile.Runways;
        public int ApproachMonitorAlertCount => approachMonitorAlerts.Count;

        public RunwayEnd ArrivalRunway(Aircraft flight) =>
            !Profile.AllowsRunwayChanges && flight != null ? flight.AssignedRunway : ActiveRunway;

        private RunwayWindow LandingWindowFor(RunwayEnd runway) =>
            Profile.IndependentRunways && runway == Profile.Runways[1] ? rightRunwayWindow : sharedRunwayWindow;

        public RunwayStatus GetRunwayStatus(RunwayEnd runway)
        {
            RunwayWindow window = LandingWindowFor(runway);
            return RunwayClosed ? RunwayStatus.Closed : ticks < window.VacatesAt ? RunwayStatus.Occupied :
                ticks < window.ReadyAt ? RunwayStatus.Spacing : RunwayStatus.Clear;
        }

        public Aircraft GetRunwayOccupant(RunwayEnd runway)
        {
            RunwayWindow window = LandingWindowFor(runway);
            return ticks < window.VacatesAt ? window.Occupant : null;
        }

        public double GetRunwayStatusSecondsRemaining(RunwayEnd runway)
        {
            RunwayWindow window = LandingWindowFor(runway);
            return RunwayClosed ? (closureEndsAt - ticks) * StepSeconds :
                Math.Max(0, (ticks < window.VacatesAt ? window.VacatesAt : window.ReadyAt) - ticks) * StepSeconds;
        }

        public ApproachMonitorAlert? GetApproachMonitorAlert(Aircraft flight) =>
            flight != null && approachMonitorAlerts.TryGetValue(flight, out ApproachMonitorAlert alert) ?
                alert : (ApproachMonitorAlert?)null;

        public static Simulation CreateApproachPractice(ApproachFacility facility, bool addBackgroundTraffic = false,
            ControllerPositions positions = ControllerPositions.All)
        {
            if (facility != ApproachFacility.Parallel && facility != ApproachFacility.Converging)
                throw new ArgumentOutOfRangeException(nameof(facility));
            bool parallel = facility == ApproachFacility.Parallel;
            FacilityProfile profile = FacilityProfile.For(facility);
            RunwayEnd first = parallel ? profile.Runways[1] : profile.Runways[0];
            RunwayEnd second = profile.OtherRunway(first);
            var flights = new List<Aircraft>
            {
                Arrival(parallel ? "PINE21" : "CAPE21", first, parallel ? 8 : 6, parallel ? 1.18 : 0, parallel ? 155 : first.Course()),
                Arrival(parallel ? "ELM42" : "MARSH42", second, parallel ? 10.7 : 7, 0, second.Course())
            };
            if (addBackgroundTraffic)
                for (int i = 0; flights.Count < 40; i++)
                {
                    var flight = new Aircraft($"BG{i + 1:00}", new Position(-24 + i % 7 * 7, -27 + i / 7 * 5), 90, 12000, 160,
                        owner: TrackOwner.Adjacent);
                    flight.AssignArrivalRunway(i % 2 == 0 ? first : second);
                    flights.Add(flight);
                }
            return new Simulation(flights, default, default, profile, positions) { Paused = true };
        }

        private static Aircraft Arrival(string callsign, RunwayEnd runway, double distance, double offset, double heading)
        {
            var flight = new Aircraft(callsign, runway.AtDistance(distance, offset), heading, 300 * distance, 160);
            flight.AssignArrivalRunway(runway);
            return flight;
        }

        private void UpdateApproachMonitors()
        {
            if (Facility == ApproachFacility.BayField) return;
            approachMonitorAlerts.Clear();
            if (Profile.ProtectedFinalZone is SectorBounds zone)
            {
                foreach (SeparationProjection projection in projections) MonitorParallel(projection.Flight, zone);
                return;
            }

            foreach (SeparationProjection projection in projections)
            {
                Aircraft lead = projection.Flight;
                if (lead.AssignedRunway != Profile.Runways[0] || !IsSequencedOnFinal(lead, out double leadDistance)) continue;
                foreach (SeparationProjection other in projections)
                {
                    Aircraft follow = other.Flight;
                    if (follow.AssignedRunway != Profile.Runways[1] || !IsSequencedOnFinal(follow, out double followDistance)) continue;
                    double gap = Math.Abs(SecondsToThreshold(lead, leadDistance) - SecondsToThreshold(follow, followDistance));
                    if (gap >= MinimumLandingIntervalSeconds) continue;
                    AddConvergingAlert(lead, follow, gap);
                    AddConvergingAlert(follow, lead, gap);
                }
            }
        }

        private void AddConvergingAlert(Aircraft flight, Aircraft other, double gap)
        {
            if (!approachMonitorAlerts.TryGetValue(flight, out ApproachMonitorAlert current) || gap < current.Seconds)
                approachMonitorAlerts[flight] = new ApproachMonitorAlert(ApproachMonitorKind.ConvergingGap, gap, other);
        }

        private void MonitorParallel(Aircraft flight, SectorBounds zone)
        {
            if (flight.DepartureGate != null || flight.Hold != null ||
                (flight.Status != FlightStatus.Approach && flight.Status != FlightStatus.Controlled)) return;
            double north = flight.Position.North;
            if (north <= zone.South || north > zone.North ||
                Math.Abs(flight.Altitude - north * 300) > 900) return;
            double direction = flight.AssignedRunway == Profile.DefaultRunway ? 1 : -1;
            double side = direction * flight.Position.East;
            double boundary = direction > 0 ? zone.East : -zone.West;
            if (side < -2.55) return;
            if (side <= boundary)
            {
                approachMonitorAlerts[flight] = new ApproachMonitorAlert(ApproachMonitorKind.ParallelZone, 0);
                return;
            }
            double closingKnots = -direction * flight.GroundVelocity.East;
            if (closingKnots <= 0) return;
            double seconds = (side - boundary) * 3600 / closingKnots;
            double entryNorth = north + flight.GroundVelocity.North * seconds / 3600;
            if (seconds <= ParallelDriftLookAheadSeconds && entryNorth > zone.South && entryNorth <= zone.North)
                approachMonitorAlerts[flight] = new ApproachMonitorAlert(ApproachMonitorKind.ParallelDrift, seconds);
        }
    }
}
