using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace ATC.Presentation
{
    internal enum ScopeTraffic { All, Arrivals, Departures }

    [Flags]
    internal enum ScopeLayer
    {
        RangeRings = 1,
        Coastline = 2,
        AirportDetail = 4,
        ApproachFixes = 8,
        ExitGates = 16,
        All = RangeRings | Coastline | AirportDetail | ApproachFixes | ExitGates
    }

    public sealed partial class RadarController
    {
        private VisualElement scopeFilterPanel;
        private Button scopeFilterButton;
        private TextField minimumScopeAltitude, maximumScopeAltitude;
        private Label altitudeFilterMessage;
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
        private ScopeLayer scopeLayers = ScopeLayer.All;

        private void BuildScopeFilters()
        {
            scopeFilterButton = AddButton(game, "SCOPE FILTERS", 456, 23, 158, 35,
                () => ShowScopeFilters(scopeFilterPanel.style.display.value != DisplayStyle.Flex), 13);
            scopeFilterPanel = Place(game, new VisualElement(), 898, 116, 518, 740);
            scopeFilterPanel.style.backgroundColor = Panel;
            AddLabel(scopeFilterPanel, "SCOPE FILTERS", 22, 17, 346, 35, 23, Cyan, true);
            AddButton(scopeFilterPanel, "DONE", 395, 18, 99, 34, () => ShowScopeFilters(false), 13);
            AddLabel(scopeFilterPanel, "Selected and alerted aircraft stay visible.", 22, 63, 472, 26, 14, Muted);

            AddLabel(scopeFilterPanel, "ALTITUDE", 22, 112, 472, 24, 16, Color.white, true);
            AddLabel(scopeFilterPanel, "Minimum ft", 22, 145, 164, 22, 14, Muted);
            AddLabel(scopeFilterPanel, "Maximum ft", 201, 145, 164, 22, 14, Muted);
            minimumScopeAltitude = AddAltitudeFilterField(22, "No minimum");
            maximumScopeAltitude = AddAltitudeFilterField(201, "No maximum");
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

            AddLabel(scopeFilterPanel, "MAP LAYERS", 22, 358, 472, 26, 16, Color.white, true);
            for (int i = 0; i < ScopeLayers.Length; i++)
            {
                var (layer, label) = ScopeLayers[i];
                int y = 394 + 44 * i;
                AddLabel(scopeFilterPanel, label, 22, y, 345, 35, 15, Muted);
                layerChoices[i] = AddButton(scopeFilterPanel, "", 387, y, 107, 35, () =>
                {
                    scopeLayers ^= layer;
                    RefreshScopeFilters();
                }, 13);
            }
            AddButton(scopeFilterPanel, "RESET FILTERS", 22, 647, 472, 40, () => ResetScopeFilters(), 13);
            ResetScopeFilters();
            ShowScopeFilters(false);
        }

        private TextField AddAltitudeFilterField(int x, string placeholder)
        {
            var field = Place(scopeFilterPanel, new TextField { maxLength = 10 }, x, 172, 167, 35);
            field.textEdition.placeholder = placeholder;
            Normalize(field);
            field.AddToClassList("atc-field");
            TrackText(field, 15);
            return field;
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
                SetQuickLook(false);
                ShowScopeDisplay(false);
            }
            else canvas.Focus();
        }

        private void ResetScopeFilters(bool updateRadar = true, bool resetLayers = true)
        {
            scopeFloor = scopeCeiling = null;
            scopeTraffic = ScopeTraffic.All;
            if (resetLayers) scopeLayers = ScopeLayer.All;
            minimumScopeAltitude.SetValueWithoutNotify("");
            maximumScopeAltitude.SetValueWithoutNotify("");
            UpdateAltitudeFilterMessage();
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
            bool active = scopeFloor.HasValue || scopeCeiling.HasValue || scopeTraffic != ScopeTraffic.All || scopeLayers != ScopeLayer.All;
            scopeFilterButton.text = active ? "FILTERS ACTIVE" : "SCOPE FILTERS";
            scopeFilterButton.EnableInClassList("selected", active);
            for (int i = 0; i < trafficChoices.Length; i++)
                trafficChoices[i].EnableInClassList("selected", (int)scopeTraffic == i);
            for (int i = 0; i < ScopeLayers.Length; i++)
            {
                bool enabled = (scopeLayers & ScopeLayers[i].Layer) != 0;
                layerChoices[i].text = enabled ? "ON" : "OFF";
                layerChoices[i].EnableInClassList("selected", enabled);
            }
            scope.SetFilters(scopeFloor, scopeCeiling, scopeTraffic, scopeLayers);
            if (updateRadar && simulation != null) Refresh();
        }
    }
}
