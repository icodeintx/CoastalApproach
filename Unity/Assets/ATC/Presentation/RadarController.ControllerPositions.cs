using ATC.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace ATC.Presentation
{
    public sealed partial class RadarController
    {
        private static readonly FacilityProfile[] PositionFacilities =
            { FacilityProfile.BayField, FacilityProfile.TwinBay, FacilityProfile.CapeJunction };
        private static readonly (ControllerPositions Position, string Name, string Responsibility)[] PositionChoices =
        {
            (ControllerPositions.Adjacent, "Adjacent", "Inbound offers, outbound handoffs, and point-outs"),
            (ControllerPositions.Tower, "Tower", "Arrival handoffs on final"),
            (ControllerPositions.Departure, "Departure", "Outbound handoffs at the exit gates")
        };

        private readonly Button[] positionFacilityButtons = new Button[PositionFacilities.Length];
        private readonly Button[] staffingButtons = new Button[PositionChoices.Length];
        private VisualElement optionsCard, controllerPositionsCard;
        private FacilityProfile staffingFacility;

        private static string StaffingPreference(FacilityProfile facility) => $"{PreferencePrefix}Positions.{facility.Id}";

        private static ControllerPositions SavedStaffing(FacilityProfile facility) =>
            (ControllerPositions)(PlayerPrefs.GetInt(StaffingPreference(facility), (int)ControllerPositions.All) &
            (int)ControllerPositions.All);

        private void BuildControllerPositionOptions()
        {
            controllerPositionsCard = Place(options, new VisualElement(), 385, 158, 670, 584);
            controllerPositionsCard.style.backgroundColor = Panel;
            AddLabel(controllerPositionsCard, "CONTROLLER POSITIONS", 38, 29, 594, 52, 29, Cyan, true);
            AddLabel(controllerPositionsCard, "Choose which positions are staffed separately for each facility. Combined positions are handled by Approach.",
                38, 92, 594, 57, 17, Muted, wrap: true);

            for (int i = 0; i < PositionFacilities.Length; i++)
            {
                FacilityProfile facility = PositionFacilities[i];
                positionFacilityButtons[i] = AddButton(controllerPositionsCard, facility.Name, 38 + 200 * i, 161, 194, 40, () =>
                {
                    staffingFacility = facility;
                    RefreshControllerPositions();
                });
            }

            AddLabel(controllerPositionsCard, "Approach", 38, 219, 400, 31, 16, Color.white, true);
            AddLabel(controllerPositionsCard, "Always staffed by you", 462, 219, 170, 31, 14, Muted);
            for (int i = 0; i < PositionChoices.Length; i++)
            {
                var (position, name, responsibility) = PositionChoices[i];
                int y = 265 + i * 63;
                AddLabel(controllerPositionsCard, name, 38, y, 396, 25, 16, Color.white, true);
                AddLabel(controllerPositionsCard, responsibility, 38, y + 24, 398, 23, 13, Muted);
                staffingButtons[i] = AddButton(controllerPositionsCard, "", 462, y + 2, 170, 36, () =>
                {
                    var staffing = SavedStaffing(staffingFacility) ^ position;
                    PlayerPrefs.SetInt(StaffingPreference(staffingFacility), (int)staffing);
                    PlayerPrefs.Save();
                    RefreshControllerPositions();
                }, 13);
            }
            AddLabel(controllerPositionsCard, "Applies to new shifts. Replays and resumed shifts keep their original staffing.",
                38, 463, 594, 39, 14, Muted, wrap: true);
            AddButton(controllerPositionsCard, "BACK TO OPTIONS", 38, 521, 594, 40, () => ShowControllerPositionOptions(false));
            SetVisible(controllerPositionsCard, false);
        }

        private void ShowControllerPositionOptions(bool show)
        {
            SetVisible(optionsCard, !show);
            SetVisible(controllerPositionsCard, show);
            if (show)
            {
                staffingFacility = simulation?.Profile ?? FacilityProfile.BayField;
                RefreshControllerPositions();
                positionFacilityButtons[System.Array.IndexOf(PositionFacilities, staffingFacility)].Focus();
            }
        }

        private void RefreshControllerPositions()
        {
            ControllerPositions staffing = SavedStaffing(staffingFacility);
            for (int i = 0; i < PositionFacilities.Length; i++)
                positionFacilityButtons[i].EnableInClassList("selected", PositionFacilities[i] == staffingFacility);
            for (int i = 0; i < PositionChoices.Length; i++)
            {
                bool staffed = (staffing & PositionChoices[i].Position) != 0;
                staffingButtons[i].text = staffed ? "STAFFED" : "COMBINED";
                staffingButtons[i].EnableInClassList("selected", staffed);
            }
        }
    }
}
