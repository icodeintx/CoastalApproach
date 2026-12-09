using System;
using ATC.Core;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace ATC.Presentation
{
    public sealed partial class RadarController
    {
        private const string DefaultDisplayName = "Default";
        private const string DisplayProfilesKey = PreferencePrefix + "ScopeDisplayProfiles";

        [Serializable]
        private sealed class DisplayProfile
        {
            public string Name;
            public ScopeDisplaySettings Settings;
            public ScopeLayer Layers;
        }

        [Serializable]
        private sealed class DisplayProfileStore
        {
            public List<DisplayProfile> Profiles = new List<DisplayProfile>();
            public string Active = DefaultDisplayName;
        }

        private ScopeDisplaySettings scopeDisplay = ScopeDisplaySettings.Default;
        private DisplayProfileStore displayProfiles;
        private VisualElement scopeDisplayPanel;
        private DropdownField profileChoice, leaderDirectionChoice, leaderLengthChoice, historySpacingChoice, precipitationChoice;
        private TextField profileName;
        private Label displayMessage;
        private readonly List<Action> syncDisplayControls = new List<Action>();

        private void BuildScopeDisplay()
        {
            AddButton(game, "DISPLAY", 762, 861, 103, 31,
                () => ShowScopeDisplay(scopeDisplayPanel.style.display.value != DisplayStyle.Flex), 13);
            scopeDisplayPanel = Place(game, new VisualElement(), 898, 116, 518, 740);
            scopeDisplayPanel.style.backgroundColor = Panel;
            AddLabel(scopeDisplayPanel, "SCOPE DISPLAY", 22, 17, 346, 35, 23, Cyan, true);
            AddButton(scopeDisplayPanel, "DONE", 395, 18, 99, 34, () => ShowScopeDisplay(false), 13);

            AddLabel(scopeDisplayPanel, "DISPLAY PROFILE", 22, 59, 470, 23, 14, Muted, true);
            profileChoice = AddDisplayChoice(22, 88, 344, new List<string> { DefaultDisplayName });
            AddButton(scopeDisplayPanel, "LOAD", 387, 88, 107, 30, () => LoadDisplayProfile(profileChoice.value), 13);
            profileName = Place(scopeDisplayPanel, new TextField { maxLength = 24 }, 22, 127, 344, 30);
            Normalize(profileName);
            profileName.textEdition.placeholder = "Profile name";
            profileName.AddToClassList("atc-field");
            TrackText(profileName, 14);
            AddButton(scopeDisplayPanel, "SAVE", 387, 127, 107, 30, SaveDisplayProfile, 13);
            displayMessage = AddLabel(scopeDisplayPanel, "", 22, 164, 472, 24, 13, Muted);

            AddLabel(scopeDisplayPanel, "Leader direction", 22, 208, 225, 30, 15, Color.white);
            leaderDirectionChoice = AddDisplayChoice(250, 208, 244,
                new List<string> { "Auto", "North", "Northeast", "East", "Southeast", "South", "Southwest", "West", "Northwest" });
            leaderDirectionChoice.RegisterValueChangedCallback(_ =>
            {
                scopeDisplay.LeaderDirection = (LeaderDirection)leaderDirectionChoice.index;
                UpdateScopeDisplay();
            });

            AddLabel(scopeDisplayPanel, "Leader length", 22, 249, 225, 30, 15, Color.white);
            leaderLengthChoice = AddDisplayChoice(250, 249, 244, new List<string> { "Short", "Standard", "Long" });
            leaderLengthChoice.RegisterValueChangedCallback(_ =>
            {
                scopeDisplay.LeaderLength = leaderLengthChoice.index;
                UpdateScopeDisplay();
            });

            AddDisplaySlider("History points (max)", 291, 12, () => scopeDisplay.HistoryPoints,
                value => scopeDisplay.HistoryPoints = value, value => value == 0 ? "Off" : value.ToString());
            AddLabel(scopeDisplayPanel, "History spacing", 22, 332, 225, 30, 15, Color.white);
            historySpacingChoice = AddDisplayChoice(250, 332, 244, new List<string> { "5 seconds", "10 seconds", "15 seconds" });
            historySpacingChoice.RegisterValueChangedCallback(_ =>
            {
                scopeDisplay.HistoryStride = historySpacingChoice.index + 1;
                UpdateScopeDisplay();
            });
            AddDisplaySlider("Predicted track", 373, 12, () => scopeDisplay.PredictionSeconds / 15,
                value => scopeDisplay.PredictionSeconds = value * 15, value => value == 0 ? "Off" : $"{value * 15} s");

            AddLabel(scopeDisplayPanel, "Precipitation", 22, 414, 225, 30, 15, Color.white);
            precipitationChoice = AddDisplayChoice(250, 414, 244, new List<string> { "Off", "Light", "Moderate", "Heavy" });
            precipitationChoice.RegisterValueChangedCallback(_ =>
            {
                scopeDisplay.Precipitation = (ScopePrecipitation)precipitationChoice.index;
                UpdateScopeDisplay();
            });

            AddLabel(scopeDisplayPanel, "LAYER BRIGHTNESS", 22, 470, 470, 26, 16, Cyan, true);
            for (int i = 0; i < ScopeLayers.Length; i++)
            {
                var (layer, label) = ScopeLayers[i];
                AddDisplaySlider(label, 505 + 41 * i, 100, () => scopeDisplay.Brightness(layer),
                    value => scopeDisplay.SetBrightness(layer, value), value => $"{value}%");
            }
            SetVisible(scopeDisplayPanel, false);
            displayProfiles = ReadDisplayProfiles();
            LoadDisplayProfile(displayProfiles.Active, false);
        }

        private DropdownField AddDisplayChoice(int x, int y, int width, List<string> choices)
        {
            var choice = Place(scopeDisplayPanel, new DropdownField(choices, 0), x, y, width, 30);
            Normalize(choice);
            choice.AddToClassList("atc-choice");
            TrackText(choice, 14);
            return choice;
        }

        private void AddDisplaySlider(string title, int y, int maximum, Func<int> get, Action<int> set, Func<int, string> format)
        {
            AddLabel(scopeDisplayPanel, title, 22, y, 216, 30, 15, Color.white);
            var slider = Place(scopeDisplayPanel, new SliderInt(0, maximum), 240, y, 188, 30);
            var value = AddLabel(scopeDisplayPanel, "", 444, y, 53, 30, 14, Cyan, true);
            syncDisplayControls.Add(() =>
            {
                slider.SetValueWithoutNotify(get());
                value.text = format(get());
            });
            slider.RegisterValueChangedCallback(evt =>
            {
                set(evt.newValue);
                value.text = format(evt.newValue);
                UpdateScopeDisplay();
            });
        }

        private static DisplayProfileStore ReadDisplayProfiles()
        {
            string saved = PlayerPrefs.GetString(DisplayProfilesKey);
            try
            {
                if (!string.IsNullOrEmpty(saved))
                {
                    var store = JsonUtility.FromJson<DisplayProfileStore>(saved);
                    if (store?.Profiles != null)
                    {
                        store.Profiles.RemoveAll(profile => profile == null || string.IsNullOrWhiteSpace(profile.Name) ||
                            string.Equals(profile.Name, DefaultDisplayName, StringComparison.OrdinalIgnoreCase));
                        return store;
                    }
                }
            }
            catch (ArgumentException) { }
            return new DisplayProfileStore();
        }

        private DisplayProfile FindDisplayProfile(string name) => displayProfiles.Profiles.Find(profile =>
            string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase));

        private void SaveDisplayProfile()
        {
            string name = profileName.value.Trim();
            if (name.Length == 0 || string.Equals(name, DefaultDisplayName, StringComparison.OrdinalIgnoreCase))
            {
                displayMessage.text = "Enter a profile name other than Default.";
                displayMessage.style.color = Alert;
                return;
            }
            DisplayProfile profile = FindDisplayProfile(name);
            if (profile == null)
            {
                profile = new DisplayProfile { Name = name };
                displayProfiles.Profiles.Add(profile);
            }
            profile.Settings = scopeDisplay;
            profile.Layers = scopeLayers;
            displayProfiles.Active = profile.Name;
            SaveDisplayProfiles();
            UpdateProfileChoices(profile.Name);
            displayMessage.text = $"Saved profile {profile.Name}";
            displayMessage.style.color = Muted;
        }

        private void LoadDisplayProfile(string name, bool remember = true)
        {
            DisplayProfile profile = FindDisplayProfile(name);
            displayProfiles.Active = profile?.Name ?? DefaultDisplayName;
            scopeDisplay = profile?.Settings ?? ScopeDisplaySettings.Default;
            scopeDisplay.Clamp();
            scopeLayers = (profile?.Layers ?? ScopeLayer.All) & ScopeLayer.All;
            UpdateProfileChoices(displayProfiles.Active);
            profileName.SetValueWithoutNotify(profile?.Name ?? "");
            leaderDirectionChoice.SetValueWithoutNotify(leaderDirectionChoice.choices[(int)scopeDisplay.LeaderDirection]);
            leaderLengthChoice.SetValueWithoutNotify(leaderLengthChoice.choices[scopeDisplay.LeaderLength]);
            historySpacingChoice.SetValueWithoutNotify(historySpacingChoice.choices[scopeDisplay.HistoryStride - 1]);
            precipitationChoice.SetValueWithoutNotify(precipitationChoice.choices[(int)scopeDisplay.Precipitation]);
            foreach (var sync in syncDisplayControls) sync();
            scope.SetDisplay(scopeDisplay);
            RefreshScopeFilters();
            if (remember) SaveDisplayProfiles();
            displayMessage.text = $"Loaded profile {displayProfiles.Active}";
            displayMessage.style.color = Muted;
        }

        private void UpdateProfileChoices(string name)
        {
            var choices = new List<string> { DefaultDisplayName };
            foreach (var profile in displayProfiles.Profiles) choices.Add(profile.Name);
            profileChoice.choices = choices;
            profileChoice.SetValueWithoutNotify(name);
        }

        private void SaveDisplayProfiles()
        {
            PlayerPrefs.SetString(DisplayProfilesKey, JsonUtility.ToJson(displayProfiles));
            PlayerPrefs.Save();
        }

        private void UpdateScopeDisplay()
        {
            scope.SetDisplay(scopeDisplay);
            if (simulation != null) Refresh();
            displayMessage.text = "Unsaved display changes";
            displayMessage.style.color = Muted;
        }

        private void ShowScopeDisplay(bool show)
        {
            SetVisible(scopeDisplayPanel, show);
            if (show)
            {
                ShowSensorPanel(false);
                CloseFlightPlan();
                SetQuickLook(false);
                ShowScopeFilters(false);
            }
            else canvas.Focus();
        }
    }
}
