using System;
using System.Globalization;
using ATC.Core;
using UnityEngine.UIElements;

namespace ATC.Presentation
{
    public sealed partial class RadarController
    {
        private VisualElement sensorPanel;
        private Label sensorMessage;
        private bool sensorPanelOpen;
        private readonly SensorControls[] sensorControls = new SensorControls[2];

        private sealed class SensorControls
        {
            public readonly SurveillanceSource Source;
            public TextField Interval, Outage;
            public Label Status;
            public Button Restore;

            public SensorControls(SurveillanceSource source) => Source = source;
        }

        private void BuildSensorPanel()
        {
            AddButton(game, "SENSORS", 376, 861, 94, 31, () => ShowSensorPanel(!sensorPanelOpen), 12);
            sensorPanel = Place(game, new VisualElement(), 898, 116, 518, 740);
            sensorPanel.style.backgroundColor = Panel;
            AddLabel(sensorPanel, "SURVEILLANCE SENSORS", 22, 17, 365, 35, 21, Cyan, true);
            AddButton(sensorPanel, "DONE", 395, 18, 99, 34, () => ShowSensorPanel(false), 13);
            AddLabel(sensorPanel, "Intervals and outages use simulation time.", 22, 64, 472, 28, 14, Muted);
            sensorControls[0] = BuildSensorControls(SurveillanceSource.Radar, "RADAR", 22);
            sensorControls[1] = BuildSensorControls(SurveillanceSource.Adsb, "ADS-B", 269);
            AddButton(sensorPanel, "APPLY INTERVALS", 22, 229, 472, 38, ApplySensorIntervals, 14);
            sensorMessage = AddLabel(sensorPanel, "", 22, 492, 472, 64, 15, Cyan, wrap: true);
            AddLabel(sensorPanel, "C marks a coasting track. L marks a last known position. R and A mark live fallback reports.",
                22, 568, 472, 54, 14, Muted, wrap: true);
            SetVisible(sensorPanel, false);
        }

        private SensorControls BuildSensorControls(SurveillanceSource source, string title, int x)
        {
            var controls = new SensorControls(source);
            AddLabel(sensorPanel, title, x, 105, 225, 27, 17, Cyan, true);
            controls.Status = AddLabel(sensorPanel, "", x, 138, 225, 25, 14, Muted);
            controls.Interval = AddSensorField("UPDATE INTERVAL (SECONDS)", x, 167, 5);
            controls.Outage = AddSensorField("TEMPORARY OUTAGE (SECONDS)", x, 298, 3);
            controls.Outage.SetValueWithoutNotify("30");
            AddButton(sensorPanel, "START OUTAGE", x, 364, 225, 38, () => ChangeSensorOutage(controls, false), 14);
            controls.Restore = AddButton(sensorPanel, "RESTORE NOW", x, 412, 225, 38, () => ChangeSensorOutage(controls, true), 14);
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
            foreach (SensorControls controls in sensorControls)
            {
                SurveillanceStatus status = simulation.GetSurveillanceStatus(controls.Source);
                controls.Status.text = status.Online ? $"ONLINE · {status.IntervalSeconds:0.0}s" :
                    $"OFFLINE · BACK IN {Math.Ceiling(status.RemainingOutageSeconds):0}s";
                controls.Status.style.color = status.Online ? Cyan : Amber;
                controls.Restore.SetEnabled(!status.Online);
            }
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
            int seconds = 0;
            if (!restore && (!int.TryParse(controls.Outage.value, NumberStyles.None, CultureInfo.InvariantCulture, out seconds) || seconds == 0))
                seconds = -1;
            ShowSensorResult(simulation.SetSurveillanceOutage(controls.Source, seconds));
        }

        private void ShowSensorResult(CommandResult result)
        {
            sensorMessage.text = result.Message;
            sensorMessage.style.color = result.Accepted ? Cyan : Alert;
            Play(result.Accepted ? acceptedTone : rejectedTone);
        }
    }
}
