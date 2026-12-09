using System;
using System.Collections.Generic;

namespace ATC.Core
{
    public enum ApproachFacility { BayField, Parallel, Converging }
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
        public const double ParallelZoneHalfWidthNm = 0.45;
        private const int ParallelDriftLookAheadSeconds = 20;
        private static readonly IReadOnlyList<RunwayEnd> ParallelRunways =
            Array.AsReadOnly(new[] { RunwayEnd.Runway18Left, RunwayEnd.Runway18Right });
        private static readonly IReadOnlyList<RunwayEnd> ConvergingRunways =
            Array.AsReadOnly(new[] { RunwayEnd.Runway18, RunwayEnd.Runway23 });
        private static readonly IReadOnlyList<RunwayEnd> BayRunways =
            Array.AsReadOnly(new[] { RunwayEnd.Runway18, RunwayEnd.Runway36 });
        private readonly Dictionary<Aircraft, ApproachMonitorAlert> approachMonitorAlerts =
            new Dictionary<Aircraft, ApproachMonitorAlert>();
        private readonly RunwayWindow sharedRunwayWindow = new RunwayWindow();
        private readonly RunwayWindow rightRunwayWindow = new RunwayWindow();

        private sealed class RunwayWindow
        {
            public long ReadyAt, VacatesAt;
            public Aircraft Occupant, LandingBlocker;
        }

        public ApproachFacility Facility { get; }
        public string FacilityName => Facility switch
        {
            ApproachFacility.Parallel => "Twin Bay",
            ApproachFacility.Converging => "Cape Junction",
            _ => "Bay Field"
        };
        public IReadOnlyList<RunwayEnd> FacilityRunways => Facility switch
        {
            ApproachFacility.Parallel => ParallelRunways,
            ApproachFacility.Converging => ConvergingRunways,
            _ => BayRunways
        };
        public int ApproachMonitorAlertCount => approachMonitorAlerts.Count;

        public RunwayEnd ArrivalRunway(Aircraft flight) =>
            Facility != ApproachFacility.BayField && flight != null ? flight.AssignedRunway : ActiveRunway;

        private RunwayWindow LandingWindowFor(RunwayEnd runway) =>
            Facility == ApproachFacility.Parallel && runway == RunwayEnd.Runway18Right ? rightRunwayWindow : sharedRunwayWindow;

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

        public static Simulation CreateApproachPractice(ApproachFacility facility, bool addBackgroundTraffic = false)
        {
            if (facility != ApproachFacility.Parallel && facility != ApproachFacility.Converging)
                throw new ArgumentOutOfRangeException(nameof(facility));
            bool parallel = facility == ApproachFacility.Parallel;
            RunwayEnd first = parallel ? RunwayEnd.Runway18Right : RunwayEnd.Runway18;
            RunwayEnd second = parallel ? RunwayEnd.Runway18Left : RunwayEnd.Runway23;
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
            return new Simulation(flights, default, default, facility) { Paused = true };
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
            if (Facility == ApproachFacility.Parallel)
            {
                foreach (SeparationProjection projection in projections) MonitorParallel(projection.Flight);
                return;
            }

            foreach (SeparationProjection projection in projections)
            {
                Aircraft lead = projection.Flight;
                if (lead.AssignedRunway != RunwayEnd.Runway18 || !IsSequencedOnFinal(lead, out double leadDistance)) continue;
                foreach (SeparationProjection other in projections)
                {
                    Aircraft follow = other.Flight;
                    if (follow.AssignedRunway != RunwayEnd.Runway23 || !IsSequencedOnFinal(follow, out double followDistance)) continue;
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

        private void MonitorParallel(Aircraft flight)
        {
            if (flight.DepartureGate != null || flight.Hold != null ||
                (flight.Status != FlightStatus.Approach && flight.Status != FlightStatus.Controlled)) return;
            double north = flight.Position.North;
            if (north <= 0 || north > ApproachFix.OuterGateNm ||
                Math.Abs(flight.Altitude - north * 300) > 900) return;
            double direction = flight.AssignedRunway == RunwayEnd.Runway18Left ? 1 : -1;
            double side = direction * flight.Position.East;
            if (side < -2.55) return;
            if (side <= ParallelZoneHalfWidthNm)
            {
                approachMonitorAlerts[flight] = new ApproachMonitorAlert(ApproachMonitorKind.ParallelZone, 0);
                return;
            }
            double closingKnots = -direction * flight.GroundVelocity.East;
            if (closingKnots <= 0) return;
            double seconds = (side - ParallelZoneHalfWidthNm) * 3600 / closingKnots;
            double entryNorth = north + flight.GroundVelocity.North * seconds / 3600;
            if (seconds <= ParallelDriftLookAheadSeconds && entryNorth > 0 && entryNorth <= ApproachFix.OuterGateNm)
                approachMonitorAlerts[flight] = new ApproachMonitorAlert(ApproachMonitorKind.ParallelDrift, seconds);
        }
    }
}
