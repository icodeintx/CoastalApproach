using System.Collections.Generic;
using ATC.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace ATC.Presentation
{
    public sealed partial class RadarController
    {
        private const double DwellSeconds = 0.5;
        private VisualElement quickLookPanel;
        private ScrollView quickLookList;
        private Button quickLookButton, dwellButton;
        private Label quickLookSummary, quickLookTitle, quickLookCurrent, quickLookAssigned, quickLookBeacon, quickLookConditions;
        private Label dwellTitle, dwellCurrent;
        private readonly List<Aircraft> quickLookFlights = new List<Aircraft>();
        private readonly List<(Button Button, Label[] Cells)> quickLookRows = new List<(Button, Label[])>();
        private Aircraft quickLookFlight, dwellCandidate, dwellFlight;
        private bool quickLookOpen, dwellEnabled = true;
        private double dwellStarted;
        private long quickLookRevision = -1, dwellRevision = -1;

        private void BuildScopeInspection()
        {
            quickLookButton = AddButton(game, "QUICK LOOK", 624, 861, 126, 31, ToggleQuickLook, 13);
            quickLookButton.tooltip = "Inspect visible traffic without changing selection (Q)";
            dwellButton = AddButton(game, "DWELL ON", 898, 861, 95, 31, ToggleDwell, 12);
            dwellButton.tooltip = "Hold the pointer over a target or tag for half a second";
            dwellButton.AddToClassList("selected");
            dwellTitle = AddLabel(game, "Hover over a target or tag", 1004, 860, 410, 17, 12, Muted, true);
            dwellCurrent = AddLabel(game, "", 1004, 877, 410, 17, 12, Muted);

            quickLookPanel = Place(game, new VisualElement(), 898, 116, 518, 740);
            quickLookPanel.style.backgroundColor = Panel;
            AddLabel(quickLookPanel, "QUICK LOOK", 22, 17, 345, 35, 23, Cyan, true);
            AddButton(quickLookPanel, "DONE", 395, 18, 99, 34, () => SetQuickLook(false), 13);
            quickLookSummary = AddLabel(quickLookPanel, "", 22, 60, 472, 25, 14, Muted);
            var readout = Place(quickLookPanel, new VisualElement(), 22, 96, 472, 137);
            readout.style.backgroundColor = Background;
            quickLookTitle = AddLabel(readout, "", 11, 6, 450, 28, 16, Cyan, true);
            quickLookCurrent = AddLabel(readout, "", 11, 35, 450, 24, 14, Color.white);
            quickLookAssigned = AddLabel(readout, "", 11, 63, 450, 23, 13, Muted);
            quickLookBeacon = AddLabel(readout, "", 11, 87, 450, 22, 13, Cyan);
            quickLookConditions = AddLabel(readout, "", 11, 110, 450, 22, 13, Cyan);

            var headings = Place(quickLookPanel, new VisualElement(), 22, 247, 452, 25);
            AddQuickLookColumns(headings, "CALLSIGN", "ALT FT", "TRK", "GS KT", "PLAN", "STATUS");
            quickLookList = Place(quickLookPanel, new ScrollView(ScrollViewMode.Vertical), 22, 277, 472, 441);
            quickLookList.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            SetVisible(quickLookPanel, false);
        }

        private Label[] AddQuickLookColumns(VisualElement row, params string[] names) => new[]
        {
            AddLabel(row, names[0], 10, 0, 88, 28, 13, Cyan, true),
            AddLabel(row, names[1], 102, 0, 61, 28, 13, Muted),
            AddLabel(row, names[2], 164, 0, 48, 28, 13, Muted),
            AddLabel(row, names[3], 216, 0, 50, 28, 13, Muted),
            AddLabel(row, names[4], 268, 0, 79, 28, 13, Muted),
            AddLabel(row, names[5], 350, 0, 103, 28, 13, Muted)
        };

        private void ToggleQuickLook() => SetQuickLook(!quickLookOpen);

        private void SetQuickLook(bool show)
        {
            if (quickLookOpen == show) return;
            if (show)
            {
                ShowSensorPanel(false);
                CloseFlightPlan();
            }
            quickLookOpen = show;
            SetVisible(quickLookPanel, show);
            SetVisible(clearanceSidebar, !show);
            quickLookButton.EnableInClassList("selected", show);
            if (show)
            {
                ShowScopeFilters(false);
                ShowScopeDisplay(false);
                quickLookList.scrollOffset = Vector2.zero;
                quickLookRevision = -1;
                scope.SetQuickLook(InspectFlight);
                RefreshQuickLook();
            }
            else
            {
                quickLookFlight = null;
                quickLookFlights.Clear();
                scope.SetQuickLook(null);
                scope.SetInspectedAircraft(dwellFlight);
            }
            canvas.Focus();
        }

        private void InspectFlight(Aircraft flight)
        {
            quickLookFlight = flight;
            quickLookRevision = -1;
            RefreshQuickLook();
            scope.SetInspectedAircraft(dwellFlight ?? quickLookFlight);
        }

        private void RefreshQuickLook()
        {
            if (!quickLookOpen || simulation == null || quickLookRevision == scope.TargetLayoutRevision) return;
            quickLookRevision = scope.TargetLayoutRevision;
            scope.CopyVisibleAircraft(quickLookFlights);
            if (!quickLookFlights.Contains(quickLookFlight)) quickLookFlight = null;
            quickLookSummary.text = $"{quickLookFlights.Count} visible · Click a row or scope target";
            quickLookTitle.text = quickLookFlight == null ? "Choose an aircraft to inspect" : InspectionTitle(quickLookFlight);
            quickLookTitle.style.color = InspectionColor(quickLookFlight);
            quickLookCurrent.text = quickLookFlight == null ? "" : InspectionMotion(quickLookFlight);
            quickLookAssigned.text = quickLookFlight == null ? "" :
                $"ASSIGNED   {InspectionBearing(quickLookFlight.TargetHeading)}   {quickLookFlight.TargetAltitude:N0} FT   {quickLookFlight.TargetSpeed:0} KT IAS";
            quickLookBeacon.text = quickLookFlight == null ? "" :
                $"BEACON   {BeaconCaption(quickLookFlight)}   ·   {quickLookFlight.Owner.ToString().ToUpperInvariant()}";
            quickLookConditions.text = RadarScope.SpecialConditionCaption(quickLookFlight?.Plan?.Conditions ?? FlightPlanCondition.None);

            while (quickLookRows.Count < quickLookFlights.Count)
            {
                int index = quickLookRows.Count;
                var row = new Button(() => InspectFlight(quickLookFlights[index]));
                Normalize(row);
                row.AddToClassList("atc-button");
                row.style.height = 28;
                row.style.flexShrink = 0;
                row.style.marginBottom = 3;
                Label[] cells = AddQuickLookColumns(row, "", "", "", "", "", "");
                quickLookList.Add(row);
                quickLookRows.Add((row, cells));
            }
            for (int i = 0; i < quickLookRows.Count; i++)
            {
                var (button, cells) = quickLookRows[i];
                bool visible = i < quickLookFlights.Count;
                SetVisible(button, visible);
                if (!visible) continue;
                Aircraft entry = quickLookFlights[i];
                cells[0].text = entry.Callsign;
                cells[1].text = $"{entry.Altitude:N0}";
                cells[2].text = InspectionBearing(entry.GroundTrack);
                cells[3].text = $"{entry.GroundSpeed:0}";
                cells[4].text = entry.FlightPlanMatched ? "Matched" : "Unmatched";
                cells[4].style.color = entry.FlightPlanMatched ? Muted : Amber;
                string alert = InspectionAlert(entry);
                cells[5].text = alert.Length == 0 ? DescribeFlightIntent(entry) : alert;
                cells[5].style.color = InspectionColor(entry);
                button.EnableInClassList("selected", entry == quickLookFlight);
            }
        }

        private void ToggleDwell()
        {
            dwellEnabled = !dwellEnabled;
            dwellButton.text = dwellEnabled ? "DWELL ON" : "DWELL OFF";
            dwellButton.EnableInClassList("selected", dwellEnabled);
            ClearDwell();
        }

        private void ClearDwell()
        {
            dwellCandidate = dwellFlight = null;
            dwellTitle.text = dwellEnabled ? "Hover over a target or tag" : "";
            dwellTitle.style.color = Muted;
            dwellCurrent.text = "";
            scope.SetInspectedAircraft(quickLookFlight);
        }

        private void RefreshDwell()
        {
            if (!dwellEnabled)
            {
                scope.SetInspectedAircraft(quickLookFlight);
                return;
            }
            double now = Time.unscaledTimeAsDouble;
            Aircraft candidate = scope.AircraftUnderPointer();
            if (candidate != dwellCandidate)
            {
                dwellCandidate = candidate;
                dwellStarted = now;
            }
            Aircraft flight = now - dwellStarted >= DwellSeconds ? candidate : null;
            if (flight != dwellFlight || (flight != null && dwellRevision != simulation.StateRevision))
            {
                dwellFlight = flight;
                dwellRevision = simulation.StateRevision;
                dwellTitle.text = flight == null ? "Hover over a target or tag" : InspectionTitle(flight);
                dwellTitle.style.color = flight == null ? Muted : InspectionColor(flight);
                dwellCurrent.text = flight == null ? "" : InspectionMotion(flight);
            }
            scope.SetInspectedAircraft(dwellFlight ?? quickLookFlight);
        }

        private string InspectionTitle(Aircraft flight)
        {
            string alert = InspectionAlert(flight);
            return $"{flight.Callsign}   {flight.Altitude:N0} FT   {DescribeFlightIntent(flight)}" +
                (alert.Length == 0 ? "" : $"   {alert}");
        }

        private string InspectionAlert(Aircraft flight)
        {
            RadarAlert acknowledged = simulation.GetAcknowledgedRadarAlerts(flight);
            string traffic = simulation.GetSeparationStatus(flight) switch
            {
                SeparationStatus.Warning => (acknowledged & RadarAlert.Traffic) != 0 ? "WARN✓" : "WARN",
                SeparationStatus.Breach => (acknowledged & RadarAlert.Traffic) != 0 ? "SEP✓" : "SEP",
                _ => ""
            };
            if (simulation.GetLowAltitudeAlertFloor(flight).HasValue)
                traffic = PrependInspectionAlert((acknowledged & RadarAlert.LowAltitude) != 0 ? "LA✓" : "LA", traffic);
            if (simulation.GetTerrainAlert(flight).HasValue)
                traffic = PrependInspectionAlert((acknowledged & RadarAlert.Terrain) != 0 ? "TER✓" : "TER", traffic);
            if (simulation.GetRunwayVerificationAlert(flight).HasValue)
                traffic = PrependInspectionAlert((acknowledged & RadarAlert.RunwayVerification) != 0 ? "ARV✓" : "ARV", traffic);
            return traffic;
        }

        private static string PrependInspectionAlert(string alert, string otherAlerts) =>
            otherAlerts.Length == 0 ? alert : $"{alert} · {otherAlerts}";

        private Color InspectionColor(Aircraft flight) => flight == null ? Cyan : simulation.GetSeparationStatus(flight) switch
        {
            SeparationStatus.Warning => Amber,
            SeparationStatus.Breach => Alert,
            _ when simulation.GetRunwayVerificationAlert(flight).HasValue => RadarScope.RunwayVerificationColor,
            _ when simulation.GetTerrainAlert(flight).HasValue => RadarScope.TerrainAlertColor,
            _ when simulation.GetLowAltitudeAlertFloor(flight).HasValue => RadarScope.LowAltitudeColor,
            _ => Cyan
        };

        private static string InspectionBearing(double heading) => $"{System.Math.Round(heading) % 360:000}°";
        private static string InspectionMotion(Aircraft flight) =>
            $"HDG {InspectionBearing(flight.Heading)}   {flight.Airspeed:0} KT IAS   TRK {InspectionBearing(flight.GroundTrack)}   {flight.GroundSpeed:0} KT GS";
    }
}
