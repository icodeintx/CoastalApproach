using System;
using ATC.Core;

namespace ATC.Presentation
{
    public sealed partial class RadarController
    {
        private void ShowApproachMonitoringMenu()
        {
            ConfigureOverlay("Approach monitoring",
                "Twin Bay has parallel finals and a protected center zone. Cape Junction has intersecting runways that share a landing window. Both start paused.",
                "PARALLEL", () => StartApproachMonitoring(ApproachFacility.Parallel),
                "CONVERGING", () => StartApproachMonitoring(ApproachFacility.Converging), "BACK", ShowStart);
            SetVisible(operationsMenuButton, false);
            SetVisible(alertPracticeMenuButton, false);
            SetVisible(approachMonitoringMenuButton, false);
            SetVisible(degradedPracticeMenuButton, false);
        }

        private void StartApproachMonitoring(ApproachFacility facility, ControllerPositions? staffing = null)
        {
            bool dense = Array.IndexOf(Environment.GetCommandLineArgs(), "-approachMonitoring40") >= 0;
            StartRun(Simulation.CreateApproachPractice(facility, dense,
                staffing ?? SavedStaffing(FacilityProfile.For(facility))), null, null);
        }

        private string ApproachMonitoringGuidance(Aircraft flight)
        {
            RunwayEnd runway = simulation.ArrivalRunway(flight);
            if (simulation.GetApproachMonitorAlert(flight) is ApproachMonitorAlert alert)
                return alert.Kind switch
                {
                    ApproachMonitorKind.ParallelZone => $"Protected zone crossed. Vector {flight.Callsign} back toward RWY {runway.Designator()}.",
                    ApproachMonitorKind.ParallelDrift => $"Protected zone in {Math.Ceiling(alert.Seconds):0}s. Correct the track toward RWY {runway.Designator()}.",
                    _ => $"{alert.Other.Callsign} on the crossing runway. Projected gap {Math.Floor(alert.Seconds):0}s. Sequence for at least {Simulation.MinimumLandingIntervalSeconds}s."
                };
            if (flight.Status == FlightStatus.GoAround)
                return $"Missed approach for RWY {runway.Designator()}. Vector back when clear.";
            return $"RWY {runway.Designator()} assigned. " + (simulation.Facility == ApproachFacility.Parallel
                ? "Keep both arrivals on their side of the protected zone."
                : "Stagger touchdowns across the intersecting runways.");
        }
    }
}
