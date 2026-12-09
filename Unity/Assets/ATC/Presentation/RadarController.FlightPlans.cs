using System.Globalization;
using ATC.Core;
using UnityEngine.UIElements;

namespace ATC.Presentation
{
    public sealed partial class RadarController
    {
        private VisualElement flightPlanPanel;
        private Aircraft flightPlanSubject;
        private Button openFlightPlanButton, saveFlightPlanButton, closeFlightPlanButton;
        private TextField planOrigin, planDestination, planRoute, planAltitude;
        private Label planTitle, planState, planBeacon, planMessage;
        private readonly Button[] planConditionButtons = new Button[RadarScope.SpecialConditions.Length];
        private FlightPlanCondition planConditions;

        private void BuildFlightPlanEditor()
        {
            flightPlanPanel = Place(game, new VisualElement(), 898, 116, 518, 740);
            flightPlanPanel.style.backgroundColor = Panel;
            planTitle = AddLabel(flightPlanPanel, "", 22, 17, 365, 35, 21, Cyan, true);
            closeFlightPlanButton = AddButton(flightPlanPanel, "DONE", 395, 18, 99, 34, CloseFlightPlan, 13);
            planState = AddLabel(flightPlanPanel, "", 22, 64, 472, 26, 15, Muted);
            planBeacon = AddLabel(flightPlanPanel, "", 22, 93, 472, 26, 14, Cyan);
            planOrigin = AddPlanField("ORIGIN", 22, 140, 225, 4);
            planDestination = AddPlanField("DESTINATION", 269, 140, 225, 4);
            planRoute = AddPlanField("FILED ROUTE", 22, 227, 472, FlightPlan.MaximumRouteLength, multiline: true);
            planAltitude = AddPlanField("REQUESTED ALTITUDE (FT)", 22, 350, 225, 5);
            AddLabel(flightPlanPanel, "SPECIAL CONDITIONS", 22, 419, 472, 22, 13, Muted, true);
            for (int i = 0; i < planConditionButtons.Length; i++)
            {
                int index = i;
                planConditionButtons[i] = AddButton(flightPlanPanel, "", 22 + i % 2 * 247, 449 + i / 2 * 39, 225, 34,
                    () => TogglePlanCondition(index), 14);
            }
            AddLabel(flightPlanPanel, "Use the clearance panel to change the aircraft’s assigned route or altitude.",
                22, 535, 472, 42, 14, Muted, wrap: true);
            saveFlightPlanButton = AddButton(flightPlanPanel, "FILE PLAN", 22, 585, 472, 43, SaveFlightPlan, 15);
            planMessage = AddLabel(flightPlanPanel, "", 22, 646, 472, 67, 15, Cyan, wrap: true);
            SetVisible(flightPlanPanel, false);
        }

        private TextField AddPlanField(string label, int x, int y, int width, int maxLength, bool multiline = false)
        {
            AddLabel(flightPlanPanel, label, x, y, width, 22, 13, Muted, true);
            var input = Place(flightPlanPanel, new TextField { maxLength = maxLength, multiline = multiline },
                x, y + 27, width, multiline ? 68 : 36);
            Normalize(input);
            input.AddToClassList("atc-field");
            TrackText(input, 16);
            return input;
        }

        private void OpenFlightPlan()
        {
            if (selection.Flight?.IsActive != true) return;
            flightPlanSubject = selection.Flight;
            planTitle.text = $"FLIGHT PLAN  /  {flightPlanSubject.Callsign}";
            planMessage.text = "";
            LoadFlightPlanFields();
            RefreshFlightPlanControls();
            SetVisible(clearanceSidebar, false);
            SetVisible(flightPlanPanel, true);
            if (simulation.CanEditFlightPlan(flightPlanSubject)) planOrigin.Focus();
            else closeFlightPlanButton.Focus();
        }

        private void CloseFlightPlan()
        {
            if (flightPlanSubject == null) return;
            flightPlanSubject = null;
            SetVisible(flightPlanPanel, false);
            SetVisible(clearanceSidebar, true);
            canvas.Focus();
        }

        private void RefreshFlightPlanControls()
        {
            Aircraft selected = selection.Flight;
            bool show = selected?.IsActive == true && lesson == null && operationsLesson == null;
            SetVisible(openFlightPlanButton, show);
            feedback.style.width = show ? 343 : 482;
            if (show)
                openFlightPlanButton.text = !simulation.CanEditFlightPlan(selected) ? "VIEW PLAN" :
                    selected.HasFlightPlan ? "EDIT PLAN" : "FILE PLAN";
            if (flightPlanSubject == null) return;

            bool canEdit = simulation.CanEditFlightPlan(flightPlanSubject);
            planState.text = !flightPlanSubject.IsActive ? "TRACK COMPLETE" :
                !canEdit ? $"READ ONLY  ·  OWNED BY {flightPlanSubject.Owner.ToString().ToUpperInvariant()}" :
                !flightPlanSubject.HasFlightPlan ? "NO FLIGHT PLAN FILED" :
                flightPlanSubject.Plan.RequestedAltitude == 0 ? "SCENARIO FLIGHT PLAN" : "FLIGHT PLAN FILED";
            planBeacon.text = BeaconCaption(flightPlanSubject);
            saveFlightPlanButton.text = flightPlanSubject.HasFlightPlan ? "SAVE AMENDMENT" : "FILE PLAN";
            SetVisible(saveFlightPlanButton, canEdit);
            planOrigin.isReadOnly = planDestination.isReadOnly = planRoute.isReadOnly = planAltitude.isReadOnly = !canEdit;
            foreach (Button button in planConditionButtons) button.SetEnabled(canEdit);
        }

        private void LoadFlightPlanFields()
        {
            FlightPlan plan = flightPlanSubject.Plan;
            planOrigin.SetValueWithoutNotify(plan?.Origin ?? "");
            planDestination.SetValueWithoutNotify(plan?.Destination ?? "");
            planRoute.SetValueWithoutNotify(plan?.Route ?? "");
            planAltitude.SetValueWithoutNotify(plan == null || plan.RequestedAltitude == 0 ? "" :
                plan.RequestedAltitude.ToString(CultureInfo.InvariantCulture));
            planConditions = plan?.Conditions ?? FlightPlanCondition.None;
            RefreshPlanConditionButtons();
        }

        private void TogglePlanCondition(int index)
        {
            planConditions ^= RadarScope.SpecialConditions[index].Flag;
            RefreshPlanConditionButtons();
        }

        private void RefreshPlanConditionButtons()
        {
            for (int i = 0; i < planConditionButtons.Length; i++)
            {
                var (flag, label, _) = RadarScope.SpecialConditions[i];
                bool marked = (planConditions & flag) != 0;
                planConditionButtons[i].text = $"{(marked ? "✓" : "○")}  {label}";
                planConditionButtons[i].EnableInClassList("selected", marked);
            }
        }

        private void SaveFlightPlan()
        {
            if (!simulation.CanEditFlightPlan(flightPlanSubject)) return;
            if (!int.TryParse(planAltitude.value, NumberStyles.None, CultureInfo.InvariantCulture, out int altitude) &&
                !string.IsNullOrWhiteSpace(planAltitude.value))
                altitude = -1;
            CommandResult result = simulation.SaveFlightPlan(flightPlanSubject.Callsign, planOrigin.value,
                planDestination.value, planRoute.value, altitude, planConditions);
            CaptureReplayAction(result);
            planMessage.text = result.Message;
            planMessage.style.color = result.Accepted ? Cyan : Alert;
            if (result.Accepted)
            {
                LoadFlightPlanFields();
                beaconEntry.SetValueWithoutNotify(flightPlanSubject.AssignedBeaconCode ?? "");
            }
            Play(result.Accepted ? acceptedTone : rejectedTone);
        }
    }
}
