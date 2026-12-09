using System;
using System.Globalization;
using ATC.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace ATC.Presentation
{
    internal enum ScopeTraffic { All, Arrivals, Departures }

    public sealed partial class RadarController
    {
        private VisualElement scopeFilterPanel;
        private Button scopeFilterButton;
        private TextField minimumScopeAltitude, maximumScopeAltitude, beaconBankField;
        private Label altitudeFilterMessage, beaconBankMessage;
        private readonly Button[] trafficChoices = new Button[3];
        private static readonly (ScopeLayer Layer, string Label)[] ScopeLayers =
        {
            (ScopeLayer.RangeRings, "Range rings and bearings"),
            (ScopeLayer.Coastline, "Coastline"),
            (ScopeLayer.AirportDetail, "Airport detail"),
            (ScopeLayer.ApproachFixes, "Approach and hold fixes"),
            (ScopeLayer.ExitGates, "Exit gates")
        };
        private readonly Button[] layerChoices = new Button[ScopeLayers.Length];
        private int? scopeFloor, scopeCeiling;
        private ScopeTraffic scopeTraffic;
        private ulong scopeBeaconBanks;
        private ScopeLayer scopeLayers = ScopeLayer.All;

        private void BuildScopeFilters()
        {
            scopeFilterButton = AddButton(game, "SCOPE FILTERS", 456, 23, 158, 35,
                () => ShowScopeFilters(scopeFilterPanel.style.display.value != DisplayStyle.Flex), 13);
            scopeFilterPanel = Place(game, new VisualElement(), 898, 116, 518, 740);
            scopeFilterPanel.style.backgroundColor = Panel;
            AddLabel(scopeFilterPanel, "SCOPE FILTERS", 22, 17, 346, 35, 23, Cyan, true);
            AddButton(scopeFilterPanel, "DONE", 395, 18, 99, 34, () => ShowScopeFilters(false), 13);
            AddLabel(scopeFilterPanel, "Selected tracks, alerts, handoffs, point-outs, and terminated tracks stay visible.",
                22, 63, 472, 43, 14, Muted, wrap: true);

            AddLabel(scopeFilterPanel, "ALTITUDE", 22, 112, 472, 24, 16, Color.white, true);
            AddLabel(scopeFilterPanel, "Minimum ft", 22, 145, 164, 22, 14, Muted);
            AddLabel(scopeFilterPanel, "Maximum ft", 201, 145, 164, 22, 14, Muted);
            minimumScopeAltitude = AddFilterField(22, 172, 167, 10, "No minimum");
            maximumScopeAltitude = AddFilterField(201, 172, 167, 10, "No maximum");
            AddButton(scopeFilterPanel, "APPLY", 387, 172, 107, 35, ApplyScopeAltitude, 13);
            altitudeFilterMessage = AddLabel(scopeFilterPanel, "", 22, 216, 472, 25, 13, Muted);

            AddLabel(scopeFilterPanel, "TRAFFIC", 22, 259, 472, 26, 16, Color.white, true);
            string[] names = { "ALL TRAFFIC", "ARRIVALS", "DEPARTURES" };
            for (int i = 0; i < names.Length; i++)
            {
                ScopeTraffic choice = (ScopeTraffic)i;
                trafficChoices[i] = AddButton(scopeFilterPanel, names[i], 22 + 160 * i, 293, 152, 36, () =>
                {
                    scopeTraffic = choice;
                    RefreshScopeFilters();
                }, 13);
            }

            AddLabel(scopeFilterPanel, "BEACON CODE BANKS", 22, 345, 472, 24, 16, Color.white, true);
            beaconBankField = AddFilterField(22, 375, 346, 320, "All banks · e.g. 12, 42");
            AddButton(scopeFilterPanel, "APPLY", 387, 375, 107, 35, ApplyBeaconBanks, 13);
            beaconBankMessage = AddLabel(scopeFilterPanel, "", 22, 413, 472, 25, 13, Muted);

            AddLabel(scopeFilterPanel, "MAP LAYERS", 22, 446, 472, 26, 16, Color.white, true);
            for (int i = 0; i < ScopeLayers.Length; i++)
            {
                var (layer, label) = ScopeLayers[i];
                int y = 478 + 39 * i;
                AddLabel(scopeFilterPanel, label, 22, y, 345, 35, 15, Muted);
                layerChoices[i] = AddButton(scopeFilterPanel, "", 387, y, 107, 35, () =>
                {
                    scopeLayers ^= layer;
                    RefreshScopeFilters();
                }, 13);
            }
            AddButton(scopeFilterPanel, "RESET FILTERS", 22, 686, 472, 34, () => ResetScopeFilters(), 13);
            ResetScopeFilters();
            ShowScopeFilters(false);
        }

        private TextField AddFilterField(int x, int y, int width, int maxLength, string placeholder)
        {
            var field = Place(scopeFilterPanel, new TextField { maxLength = maxLength }, x, y, width, 35);
            field.textEdition.placeholder = placeholder;
            Normalize(field);
            field.AddToClassList("atc-field");
            TrackText(field, 15);
            return field;
        }

        private void ApplyBeaconBanks()
        {
            ulong banks = 0;
            if (!string.IsNullOrWhiteSpace(beaconBankField.value))
            {
                foreach (string entry in beaconBankField.value.Split(','))
                {
                    string bank = entry.Trim();
                    if (bank.Length != 2 || bank[0] < '0' || bank[0] > '7' || bank[1] < '0' || bank[1] > '7')
                    {
                        beaconBankMessage.text = "Enter two digits from 0 to 7 per bank, separated by commas.";
                        beaconBankMessage.style.color = Alert;
                        return;
                    }
                    banks |= 1UL << ((bank[0] - '0') * 8 + bank[1] - '0');
                }
            }
            scopeBeaconBanks = banks;
            UpdateBeaconBankMessage();
            RefreshScopeFilters();
        }

        private void UpdateBeaconBankMessage()
        {
            beaconBankMessage.text = scopeBeaconBanks == 0 ? "Showing all beacon banks" : "Filtering by the first two digits of the observed code";
            beaconBankMessage.style.color = Muted;
        }

        private void ApplyScopeAltitude()
        {
            if (!TryAltitudeLimit(minimumScopeAltitude.value, out var floor) ||
                !TryAltitudeLimit(maximumScopeAltitude.value, out var ceiling) ||
                (floor.HasValue && ceiling.HasValue && floor.Value > ceiling.Value))
            {
                altitudeFilterMessage.text = "Enter whole feet with minimum at or below maximum.";
                altitudeFilterMessage.style.color = Alert;
                return;
            }

            scopeFloor = floor;
            scopeCeiling = ceiling;
            UpdateAltitudeFilterMessage();
            RefreshScopeFilters();
        }

        private static bool TryAltitudeLimit(string input, out int? altitude)
        {
            altitude = null;
            if (string.IsNullOrWhiteSpace(input)) return true;
            if (!int.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out int feet) || feet < 0)
                return false;
            altitude = feet;
            return true;
        }

        private void ShowScopeFilters(bool show)
        {
            SetVisible(scopeFilterPanel, show);
            if (show)
            {
                ShowSensorPanel(false);
                CloseFlightPlan();
                SetQuickLook(false);
                ShowScopeDisplay(false);
            }
            else canvas.Focus();
        }

        private void ResetScopeFilters(bool updateRadar = true, bool resetLayers = true)
        {
            scopeFloor = scopeCeiling = null;
            scopeTraffic = ScopeTraffic.All;
            scopeBeaconBanks = 0;
            if (resetLayers) scopeLayers = ScopeLayer.All;
            minimumScopeAltitude.SetValueWithoutNotify("");
            maximumScopeAltitude.SetValueWithoutNotify("");
            beaconBankField.SetValueWithoutNotify("");
            UpdateAltitudeFilterMessage();
            UpdateBeaconBankMessage();
            RefreshScopeFilters(updateRadar);
        }

        private void UpdateAltitudeFilterMessage()
        {
            altitudeFilterMessage.text = (scopeFloor, scopeCeiling) switch
            {
                (int floor, int ceiling) => $"Altitude band {floor:N0}–{ceiling:N0} ft",
                (int floor, null) => $"Altitude {floor:N0} ft and above",
                (null, int ceiling) => $"Altitude {ceiling:N0} ft and below",
                _ => "Showing all altitudes"
            };
            altitudeFilterMessage.style.color = Muted;
        }

        private void RefreshScopeFilters(bool updateRadar = true)
        {
            ScopeLayer available = simulation?.Profile.Map.Layers ?? ScopeLayer.All;
            bool active = scopeFloor.HasValue || scopeCeiling.HasValue || scopeTraffic != ScopeTraffic.All ||
                scopeBeaconBanks != 0 || (scopeLayers & available) != available;
            scopeFilterButton.text = active ? "FILTERS ACTIVE" : "SCOPE FILTERS";
            scopeFilterButton.EnableInClassList("selected", active);
            for (int i = 0; i < trafficChoices.Length; i++)
                trafficChoices[i].EnableInClassList("selected", (int)scopeTraffic == i);
            for (int i = 0; i < ScopeLayers.Length; i++)
            {
                bool supported = (available & ScopeLayers[i].Layer) != 0;
                bool enabled = supported && (scopeLayers & ScopeLayers[i].Layer) != 0;
                layerChoices[i].SetEnabled(supported);
                layerChoices[i].text = supported ? (enabled ? "ON" : "OFF") : "UNAVAILABLE";
                layerChoices[i].EnableInClassList("selected", enabled);
            }
            scope.SetFilters(scopeFloor, scopeCeiling, scopeTraffic, scopeBeaconBanks, scopeLayers);
            if (updateRadar && simulation != null) Refresh();
        }
    }
}
