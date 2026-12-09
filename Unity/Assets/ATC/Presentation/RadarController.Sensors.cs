using System;
using System.Globalization;
using ATC.Core;
using UnityEngine.UIElements;

namespace ATC.Presentation
{
    public sealed partial class RadarController
    {
        private VisualElement sensorPanel;
        private Label sensorMessage, facilityCoverage, scopeTrackCounts, facilityRunwaysStatus, facilityStaffing, facilityObjective;
        private Button applyIntervals, fusedSource;
        private bool sensorPanelOpen;
        private readonly SensorControls[] sensorControls = new SensorControls[2];

        private sealed class SensorControls
        {
            public readonly SurveillanceSource Source;
            public TextField Interval, Outage;
            public Label Status;
            public Button StartOutage, Restore;

            public SensorControls(SurveillanceSource source) => Source = source;
        }

        private void BuildSensorPanel()
        {
            AddButton(game, "STATUS", 376, 861, 94, 31, () => ShowSensorPanel(!sensorPanelOpen), 12)
                .tooltip = "Facility status and surveillance sensor controls.";
            sensorPanel = Place(game, new VisualElement(), 898, 116, 518, 740);
            sensorPanel.style.backgroundColor = Panel;
            AddLabel(sensorPanel, "FACILITY STATUS", 22, 17, 365, 35, 21, Cyan, true);
            AddButton(sensorPanel, "DONE", 395, 18, 99, 34, () => ShowSensorPanel(false), 13);
            facilityCoverage = AddLabel(sensorPanel, "", 22, 59, 472, 28, 17, Cyan, true);
            scopeTrackCounts = AddLabel(sensorPanel, "", 22, 94, 358, 26, 13, Muted);
            fusedSource = AddButton(sensorPanel, "USE FUSED", 387, 92, 107, 30,
                () => SetSurveillanceMode(SurveillanceMode.Fused), 12);
            sensorControls[0] = BuildSensorControls(SurveillanceSource.Radar, "RADAR", 22);
            sensorControls[1] = BuildSensorControls(SurveillanceSource.Adsb, "ADS-B", 269);
            applyIntervals = AddButton(sensorPanel, "APPLY INTERVALS", 22, 257, 472, 38, ApplySensorIntervals, 14);
            facilityRunwaysStatus = AddLabel(sensorPanel, "", 22, 480, 472, 27, 14, Muted);
            facilityStaffing = AddLabel(sensorPanel, "", 22, 511, 472, 23, 14, Muted);
            facilityObjective = AddLabel(sensorPanel, "", 22, 547, 472, 63, 14, Cyan, wrap: true);
            sensorMessage = AddLabel(sensorPanel, "", 22, 624, 472, 70, 15, Cyan, wrap: true);
            SetVisible(sensorPanel, false);
        }

        private SensorControls BuildSensorControls(SurveillanceSource source, string title, int x)
        {
            var controls = new SensorControls(source);
            AddLabel(sensorPanel, title, x, 133, 225, 27, 17, Cyan, true);
            controls.Status = AddLabel(sensorPanel, "", x, 165, 225, 25, 14, Muted);
            controls.Interval = AddSensorField("UPDATE INTERVAL (SECONDS)", x, 194, 5);
            controls.Outage = AddSensorField("TEMPORARY OUTAGE (SECONDS)", x, 312, 3);
            controls.Outage.SetValueWithoutNotify("30");
            controls.StartOutage = AddButton(sensorPanel, "START OUTAGE", x, 374, 225, 38, () => ChangeSensorOutage(controls, false), 14);
            controls.Restore = AddButton(sensorPanel, "RESTORE NOW", x, 421, 225, 38, () => ChangeSensorOutage(controls, true), 14);
            return controls;
        }

        private TextField AddSensorField(string caption, int x, int y, int maxLength)
        {
            AddLabel(sensorPanel, caption, x, y, 225, 22, 13, Muted, true);
            var field = Place(sensorPanel, new TextField { maxLength = maxLength }, x, y + 25, 225, 32);
            Normalize(field);
            field.AddToClassList("atc-field");
            TrackText(field, 15);
            return field;
        }

        private void ShowSensorPanel(bool show)
        {
            if (sensorPanelOpen == show) return;
            if (show)
            {
                CloseFlightPlan();
                SetQuickLook(false);
                ShowScopeFilters(false);
                ShowScopeDisplay(false);
                sensorMessage.text = "";
                foreach (SensorControls controls in sensorControls)
                    controls.Interval.SetValueWithoutNotify(simulation.GetSurveillanceStatus(controls.Source)
                        .IntervalSeconds.ToString("0.0", CultureInfo.InvariantCulture));
            }
            sensorPanelOpen = show;
            SetVisible(sensorPanel, show);
            SetVisible(clearanceSidebar, !show);
            if (show) RefreshSensorPanel();
            canvas.Focus();
        }

        private void RefreshSensorPanel()
        {
            if (!sensorPanelOpen) return;
            string coverage = simulation.Coverage switch
            {
                SurveillanceCoverage.Full => "FULL SURVEILLANCE",
                SurveillanceCoverage.RadarOnly => "RADAR ONLY",
                SurveillanceCoverage.AdsbOnly => "ADS-B ONLY",
                _ => "NO LIVE SOURCES"
            };
            facilityCoverage.text = $"{simulation.FacilityName.ToUpperInvariant()} · {coverage}";
            facilityCoverage.style.color = simulation.Coverage == SurveillanceCoverage.Full ? Cyan : Amber;
            var (live, coasting, lastKnown) = scope.VisibleTrackCounts;
            scopeTrackCounts.text = $"ON SCOPE   LIVE {live:00}   COAST {coasting:00}   LAST {lastKnown:00}";
            fusedSource.SetEnabled(surveillanceMode != SurveillanceMode.Fused);
            bool practice = degradedPractice != null;
            applyIntervals.SetEnabled(!practice);
            foreach (SensorControls controls in sensorControls)
            {
                SurveillanceStatus status = simulation.GetSurveillanceStatus(controls.Source);
                controls.Status.text = status.Online ? $"ONLINE · {status.IntervalSeconds:0.0}s" :
                    $"OFFLINE · BACK IN {Math.Ceiling(status.RemainingOutageSeconds):0}s";
                controls.Status.style.color = status.Online ? Cyan : Amber;
                controls.Interval.SetEnabled(!practice);
                controls.Outage.SetEnabled(!practice);
                controls.StartOutage.SetEnabled(!practice);
                controls.Restore.SetEnabled(!status.Online && (!practice || degradedPractice.CanRestore(controls.Source)));
            }
            facilityRunwaysStatus.text = simulation.Profile.AllowsRunwayChanges ? RunwayStatusCaption(simulation.ActiveRunway) :
                $"{RunwayStatusCaption(simulation.FacilityRunways[0])}    {RunwayStatusCaption(simulation.FacilityRunways[1])}";
            facilityStaffing.text = "STAFFED   APP" + (simulation.IsPositionStaffed(TrackOwner.Adjacent) ? " · ADJ" : "") +
                (simulation.IsPositionStaffed(TrackOwner.Tower) ? " · TWR" : "") +
                (simulation.IsPositionStaffed(TrackOwner.Departure) ? " · DEP" : "");
            facilityObjective.text = practice ? DegradedPracticeGuidance() :
                "C marks coasting. L marks a last known position. R and A mark live fallback reports. Outages use simulation time.";
        }

        private string RunwayStatusCaption(RunwayEnd runway)
        {
            RunwayStatus state = simulation.GetRunwayStatus(runway);
            string caption = state == RunwayStatus.Occupied && simulation.GetRunwayOccupant(runway)?.AssignedRunway != runway
                ? "BLOCKED" : state.ToString().ToUpperInvariant();
            string remaining = state == RunwayStatus.Clear ? "" : $" {Math.Ceiling(simulation.GetRunwayStatusSecondsRemaining(runway)):0}s";
            return $"RWY {runway.Designator()} {caption}{remaining}";
        }

        private void ApplySensorIntervals()
        {
            const NumberStyles format = NumberStyles.AllowDecimalPoint;
            double.TryParse(sensorControls[0].Interval.value, format, CultureInfo.InvariantCulture, out double radar);
            double.TryParse(sensorControls[1].Interval.value, format, CultureInfo.InvariantCulture, out double adsb);
            ShowSensorResult(simulation.SetSurveillanceIntervals(radar, adsb));
        }

        private void ChangeSensorOutage(SensorControls controls, bool restore)
        {
            if (degradedPractice != null)
            {
                if (restore) ShowSensorResult(degradedPractice.Restore(controls.Source));
                return;
            }
            int seconds = 0;
            if (!restore && (!int.TryParse(controls.Outage.value, NumberStyles.None, CultureInfo.InvariantCulture, out seconds) || seconds == 0))
                seconds = -1;
            ShowSensorResult(simulation.SetSurveillanceOutage(controls.Source, seconds));
        }

        private void ShowSensorResult(CommandResult result)
        {
            CaptureReplayAction(result);
            sensorMessage.text = result.Message;
            sensorMessage.style.color = result.Accepted ? Cyan : Alert;
            Play(result.Accepted ? acceptedTone : rejectedTone);
        }
    }
}
