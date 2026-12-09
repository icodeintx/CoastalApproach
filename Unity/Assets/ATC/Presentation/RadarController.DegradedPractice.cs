using System;
using ATC.Core;
using UnityEngine.UIElements;

namespace ATC.Presentation
{
    public sealed partial class RadarController
    {
        private Button degradedPracticeMenuButton;
        private DegradedPractice degradedPractice;
        private SurveillanceMode? surveillanceModeBeforePractice;

        private void ShowDegradedPracticeMenu()
        {
            ConfigureOverlay("Degraded-mode practice",
                "Work through a radar outage with ADS-B coverage, or watch tracks coast during a dual outage and bring both sensors back. Both exercises start paused.",
                "RADAR OUTAGE", () => StartDegradedPractice(DegradedPracticeKind.RadarOutage),
                "DUAL OUTAGE", () => StartDegradedPractice(DegradedPracticeKind.DualOutage), "BACK", ShowStart);
            SetVisible(operationsMenuButton, false);
            SetVisible(alertPracticeMenuButton, false);
            SetVisible(approachMonitoringMenuButton, false);
            SetVisible(degradedPracticeMenuButton, false);
        }

        private void StartDegradedPractice(DegradedPracticeKind kind)
        {
            bool dense = Array.IndexOf(Environment.GetCommandLineArgs(), "-degradedPractice40") >= 0;
            var practice = new DegradedPractice(kind, dense);
            StartRun(practice.Model, null, null, degraded: practice);
        }

        private void RestorePracticeScopeMode()
        {
            if (!surveillanceModeBeforePractice.HasValue) return;
            SetSurveillanceMode(surveillanceModeBeforePractice.Value);
            surveillanceModeBeforePractice = null;
        }

        private string DegradedPracticeGuidance() => degradedPractice.Step switch
        {
            DegradedPracticeStep.UseFused => "Select RAD21 and use Fused. LINK42 has live ADS-B. RAD21 has no ADS-B.",
            DegradedPracticeStep.WatchCoast => "Resume in Fused with RAD21 selected. Watch COAST turn to LAST at bottom left.",
            DegradedPracticeStep.RestoreRadar => "In Status, choose Restore Now under Radar to reacquire RAD21.",
            DegradedPracticeStep.RestoreAdsb => "RAD21 has a radar plot again. In Status, restore ADS-B for full coverage.",
            DegradedPracticeStep.Verify => "Resume in Fused and confirm both practice tracks stay live.",
            _ => ""
        };

        private void ShowDegradedPracticeResult()
        {
            ShowSensorPanel(false);
            CloseFlightPlan();
            SetQuickLook(false);
            bool complete = degradedPractice.Step == DegradedPracticeStep.Completed;
            DegradedPracticeKind kind = degradedPractice.Kind;
            ConfigureOverlay(complete ? "Surveillance restored" : "Try again",
                complete ? $"{degradedPractice.Name} exercise complete. RAD21 and LINK42 both have live reports." :
                    "The automatic outage timer ran out. Replay to identify the degraded tracks and restore the sensors using Status.",
                "REPLAY EXERCISE", () => StartDegradedPractice(kind),
                "OTHER OUTAGES", ShowDegradedPracticeMenu, "MAIN MENU", ShowStart);
            SetVisible(resultSaveReplayButton, capture != null);
            SetVisible(operationsMenuButton, false);
            SetVisible(alertPracticeMenuButton, false);
            SetVisible(approachMonitoringMenuButton, false);
            SetVisible(degradedPracticeMenuButton, false);
        }
    }
}
