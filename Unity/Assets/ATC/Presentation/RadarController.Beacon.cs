using ATC.Core;
using UnityEngine.UIElements;

namespace ATC.Presentation
{
    public sealed partial class RadarController
    {
        private VisualElement beaconControls;
        private Label beaconReadout;
        private TextField beaconEntry;
        private Button squawkButton, identButton;

        private void BuildBeaconControls(VisualElement sidebar)
        {
            beaconControls = Place(sidebar, new VisualElement(), 18, 489, 482, 32);
            beaconReadout = AddLabel(beaconControls, "", 0, 0, 235, 32, 13, Cyan, true);
            beaconEntry = Place(beaconControls, new TextField { maxLength = 8 }, 239, 0, 65, 32);
            Normalize(beaconEntry);
            beaconEntry.AddToClassList("atc-field");
            beaconEntry.tooltip = "Enter a discrete beacon code of four digits from 0 to 7";
            TrackText(beaconEntry, 15);
            squawkButton = AddButton(beaconControls, "SQUAWK", 311, 0, 91, 32,
                () => Report(simulation.AssignBeaconCode(selection.Flight?.Callsign, beaconEntry.value)), 13);
            identButton = AddButton(beaconControls, "IDENT", 410, 0, 72, 32,
                () => Report(simulation.RequestIdent(selection.Flight?.Callsign)), 13);
            identButton.tooltip = $"Request an IDENT reply lasting {Simulation.IdentSeconds} simulation seconds";
        }

        private void RefreshBeaconControls(Aircraft flight, bool safetyAlert)
        {
            bool show = lesson == null && operationsLesson == null;
            SetVisible(beaconControls, show);
            int guidanceTop = !show ? 508 : safetyAlert ? 539 : 528;
            terrainLabel.style.top = show ? 522 : 490;
            runwayVerificationLabel.style.top = show ? 522 : 490;
            guidance.style.top = guidanceTop;
            guidance.style.height = 581 - guidanceTop;
            feedback.style.height = show ? 46 : 56;
            if (!show) return;

            bool active = flight?.IsActive == true;
            bool identifying = simulation.IsIdentActive(flight);
            beaconReadout.text = active ? BeaconCaption(flight) : "BEACON  —";
            beaconReadout.style.color = identifying ? Cyan : active && !flight.FlightPlanMatched ? Amber : Muted;
            identButton.EnableInClassList("selected", identifying);
            bool canRequest = active && (flight.OwnedByApproach || flight.Owner == TrackOwner.Unowned);
            beaconEntry.SetEnabled(canRequest);
            squawkButton.SetEnabled(canRequest);
            identButton.SetEnabled(canRequest);
        }

        private string BeaconCaption(Aircraft flight)
        {
            string code = flight.BeaconChangePending
                ? $"{flight.ObservedBeaconCode} → {flight.AssignedBeaconCode}"
                : flight.ObservedBeaconCode;
            return $"{code}  {(flight.FlightPlanMatched ? "MATCHED" : "UNMATCHED")}" +
                (simulation.IsIdentActive(flight) ? "  ·  ID" : "");
        }
    }
}
