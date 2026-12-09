using System;
using ATC.Core;
using UnityEngine.UIElements;

namespace ATC.Presentation
{
    public sealed partial class RadarController
    {
        private AlertPractice alertPractice;
        private VisualElement alertPracticeCard;
        private Button alertPracticeMenuButton, firstAlertExercise;

        private void BuildAlertPracticeMenu()
        {
            const int width = 780, height = 460;
            alertPracticeCard = Place(overlay, new VisualElement(), 330, 220, width, height);
            alertPracticeCard.style.backgroundColor = Panel;
            Place(alertPracticeCard, new VisualElement(), 0, 0, width, 3).style.backgroundColor = Cyan;
            AddLabel(alertPracticeCard, "Alert practice", 42, 38, 696, 52, 30, Cyan, true);
            AddLabel(alertPracticeCard, "Each exercise starts paused with an active alert and the same traffic on every replay.",
                42, 103, 696, 53, 17, Muted, wrap: true);

            var drills = new[]
            {
                (AlertPracticeKind.Traffic, "Separate two converging arrivals."),
                (AlertPracticeKind.LowAltitude, "Climb an arrival above its altitude floor."),
                (AlertPracticeKind.Terrain, "Restore terrain clearance over West Ridge."),
                (AlertPracticeKind.WrongRunway, "Correct a lineup for the opposite runway end.")
            };
            for (int i = 0; i < drills.Length; i++)
            {
                var (kind, description) = drills[i];
                int x = 42 + i % 2 * 360, y = 161 + i / 2 * 103;
                var button = AddButton(alertPracticeCard, AlertPractice.TitleFor(kind).ToUpperInvariant(), x, y, 336, 48,
                    () => StartAlertPractice(kind), 17);
                if (i == 0) firstAlertExercise = button;
                AddLabel(alertPracticeCard, description, x, y + 49, 336, 35, 14, Muted, wrap: true);
            }
            AddButton(alertPracticeCard, "BACK", 42, 389, 142, 42, ShowStart);
        }

        private void ShowAlertPracticeMenu()
        {
            simulation = null;
            alertPractice = null;
            SetVisible(game, false);
            ShowOverlayCard(alertPracticeCard);
            firstAlertExercise.Focus();
        }

        private void StartAlertPractice(AlertPracticeKind kind)
        {
            bool dense = Array.IndexOf(Environment.GetCommandLineArgs(), "-alertPractice40") >= 0;
            var practice = new AlertPractice(kind, dense);
            StartRun(practice.Model, null, null, practice: practice);
        }

        private string AlertPracticeGuidance() => alertPractice.Step switch
        {
            AlertPracticeStep.Acknowledge => $"Select {alertPractice.Primary.Callsign} and click ACK ALERTS above the event log.",
            AlertPracticeStep.Resolve => alertPractice.CorrectionPrompt,
            AlertPracticeStep.Verify => "Alert clear. Keep the radar running for three seconds to verify.",
            _ => ""
        };

        private void ShowAlertPracticeResult()
        {
            ShowSensorPanel(false);
            CloseFlightPlan();
            SetQuickLook(false);
            bool resolved = alertPractice.Step == AlertPracticeStep.Completed;
            AlertPracticeKind kind = alertPractice.Kind;
            int breaches = simulation.SeparationEvents;
            string result = resolved
                ? $"{alertPractice.Name} alert acknowledged and resolved. Clear for three seconds." +
                    (kind == AlertPracticeKind.Traffic ? $" {breaches} separation {(breaches == 1 ? "breach" : "breaches")} during this attempt." : "")
                : $"{alertPractice.Name} exercise incomplete. Acknowledge the alert and use a vector to resolve it while the aircraft is still in the exercise.";
            ConfigureOverlay(resolved ? "Alert resolved" : "Try again", result, "REPLAY EXERCISE",
                () => StartAlertPractice(kind), "OTHER ALERTS", ShowAlertPracticeMenu, "MAIN MENU", ShowStart);
            SetVisible(resultSaveReplayButton, capture != null);
            SetVisible(operationsMenuButton, false);
            SetVisible(alertPracticeMenuButton, false);
            SetVisible(approachMonitoringMenuButton, false);
            SetVisible(degradedPracticeMenuButton, false);
        }
    }
}
