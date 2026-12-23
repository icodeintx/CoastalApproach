using System;
using System.Collections.Generic;
using System.Linq;
using ATC.Core;
using Position = ATC.Core.Position;
using UnityEngine;
using UnityEngine.UIElements;
using UiPosition = UnityEngine.UIElements.Position;

namespace ATC.Presentation
{
    public sealed partial class RadarController : MonoBehaviour
    {
        private static readonly Color Background = new Color32(7, 16, 23, 255);
        private static readonly Color Panel = new Color32(15, 30, 40, 255);
        private static readonly Color Cyan = new Color32(111, 232, 218, 255);
        private static readonly Color Muted = new Color32(157, 181, 191, 255);
        private static readonly Color Amber = new Color32(255, 194, 113, 255);
        private static readonly Color Alert = new Color32(255, 131, 132, 255);
        private const string PreferencePrefix = "CoastalApproach.";

        private readonly FlightSelection selection = new FlightSelection();
        private static readonly string[] ClearanceNames = { "HEADING", "ALTITUDE", "SPEED" };
        private readonly string[] clearanceAssigned = { "", "", "" };
        private readonly double?[] clearanceTargets = new double?[3];
        private readonly Button[] resetClearanceFields = new Button[3];
        private readonly List<(VisualElement Element, int Size)> text = new List<(VisualElement, int)>();
        private readonly List<Button> strips = new List<Button>();
        private readonly Button[] directButtons = new Button[3];
        private readonly TextField[] vectorFields = new TextField[3];
        private readonly Label[] currentValues = new Label[3];
        private readonly Label[] assignedValues = new Label[3];
        private readonly Label[] logLines = new Label[6];

        private PanelSettings panelSettings;
        private VisualElement canvas, game, overlay, options, startCard, clearanceSidebar;
        private RadarScope scope;
        private ScrollView stripList;
        private VisualElement activeStrips, completedStrips;
        private Button pauseButton, timeButton, fullscreenButton, vectorButton, approachButton, answerA, answerB;
        private Button surveillanceButton;
        private Button acknowledgeAlertsButton;
        private Label lowAltitudeLabel, terrainLabel, runwayVerificationLabel;
        private SurveillanceMode surveillanceMode;
        private Button resumeDepartureButton, runwayChangeButton;
        private Button releaseHoldButton;
        private readonly Button[] holdButtons = new Button[HoldingPattern.Published.Count];
        private VisualElement holdControls;
        private TextField holdAltitudeField;
        private Label directLabel;
        private Button trackOwnerButton, pointOutButton, terminateTrackButton;
        private Label windLabel, groundReadout, activeRunwayLabel, clearanceClosureLabel;
        private Label clock, clearanceTitle, guidance, feedback, overlayTitle, overlayBody, arrivalStatus;
        private Button primaryOverlay, secondaryOverlay, thirdOverlay;
        private Action primaryAction, secondaryAction, thirdAction;
        private Simulation simulation;
        private Simulation stripModel;
        private Aircraft stripSelection;
        private long stripRevision;
        private RadarBenchmark benchmark;
        private TrainingLesson lesson;
        private OperationsLesson operationsLesson;
        private enum OperationsMode { None, Guided, Practice }
        private OperationsMode operationsMode;
        private Button operationsMenuButton, approachMonitoringMenuButton;
        private int? scheduledSeed;
        private AudioSource audioSource;
        private AudioClip acceptedTone, rejectedTone, conflictTone;
        private readonly RadioReadbacks readbacks = new RadioReadbacks();
        private bool readbacksEnabled;
        private const string BackgroundRunKey = PreferencePrefix + "RunInBackground";
        private float master, effects, textScale;
        private int timeScale = 1, lastSeparationCount;
        private int lookAheadSeconds;
        private bool closureRejectionShown;
        private Vector2Int windowedSize = new Vector2Int(1440, 900);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindFirstObjectByType<RadarController>() != null) return;
            var camera = new GameObject("Radar Camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Background;
            camera.orthographic = true;
            camera.gameObject.AddComponent<AudioListener>();
            new GameObject("ATC Radar").AddComponent<RadarController>();
        }

        private void Awake()
        {
            Application.runInBackground = PlayerPrefs.GetInt(BackgroundRunKey, 0) == 1;
            master = Mathf.Clamp01(PlayerPrefs.GetFloat(PreferencePrefix + "Master", 0.65f));
            effects = Mathf.Clamp01(PlayerPrefs.GetFloat(PreferencePrefix + "Effects", 0.45f));
            readbacksEnabled = RadioReadbacks.Supported && PlayerPrefs.GetInt(PreferencePrefix + "RadioReadbacks", 0) == 1;
            textScale = Mathf.Clamp(PlayerPrefs.GetFloat(PreferencePrefix + "TextScale", 1), 1, 1.2f);
            lookAheadSeconds = Mathf.Clamp(PlayerPrefs.GetInt(PreferencePrefix + "LookAheadSeconds",
                Simulation.DefaultLookAheadSeconds), 0, Simulation.MaximumLookAheadSeconds);
            audioSource = gameObject.AddComponent<AudioSource>();
            acceptedTone = CreateTone("Clearance accepted", 720, 0.10f);
            rejectedTone = CreateTone("Clearance rejected", 275, 0.16f);
            conflictTone = CreateTone("Separation alert", 405, 0.28f);

            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("RadarTheme");
            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            VisualElement root = document.rootVisualElement;
            root.style.flexGrow = 1;
            root.style.backgroundColor = Background;
            canvas = Place(root, new VisualElement(), 0, 0, 1440, 900);
            StyleSheet controls = Resources.Load<StyleSheet>("RadarControls");
            if (controls != null) canvas.styleSheets.Add(controls);
            canvas.style.transformOrigin = new TransformOrigin(0, 0);
            canvas.focusable = true;
            canvas.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
            canvas.RegisterCallback<KeyUpEvent>(OnKeyUp, TrickleDown.TrickleDown);
            root.RegisterCallback<GeometryChangedEvent>(e => Resize(e.newRect.width, e.newRect.height));

            BuildGame();
            BuildScopeFilters();
            BuildScopeDisplay();
            BuildScopeInspection();
            BuildFlightPlanEditor();
            BuildSensorPanel();
            BuildOverlay();
            BuildShiftMenus();
            BuildAlertPracticeMenu();
            BuildTrainingGuide();
            BuildOptions();
            BuildSessionReplay();
            ShowStart();
            benchmark = RadarBenchmark.TryStart(out Simulation benchmarkModel);
            if (benchmarkModel != null)
            {
                StartRun(benchmarkModel, null, null, recordSession: false);
                simulation.LookAheadSeconds = Simulation.DefaultLookAheadSeconds;
                textScale = 1;
                foreach (var entry in text) entry.Element.style.fontSize = entry.Size;
                if (benchmark != null) timeScale = RadarBenchmark.TimeScale;
                else Debug.Log($"Radar playtest layout: {scope.CountLeaderCrossings()} leader crossings.");
            }
            canvas.Focus();
        }

        private void OnDestroy()
        {
            readbacks.Dispose();
            if (panelSettings != null) Destroy(panelSettings);
            if (acceptedTone != null) Destroy(acceptedTone);
            if (rejectedTone != null) Destroy(rejectedTone);
            if (conflictTone != null) Destroy(conflictTone);
        }

        private void Resize(float width, float height)
        {
            float ratio = Mathf.Min(width / 1440, height / 900);
            canvas.style.left = (width - 1440 * ratio) / 2;
            canvas.style.top = (height - 900 * ratio) / 2;
            canvas.style.scale = new Scale(new Vector3(ratio, ratio, 1));
        }

        private void BuildGame()
        {
            game = Place(canvas, new VisualElement(), 0, 0, 1440, 900);
            AddLabel(game, "COASTAL APPROACH", 24, 19, 650, 36, 30, Cyan, true);
            activeRunwayLabel = AddLabel(game, "", 24, 62, 286, 24, 15, Muted);
            windLabel = AddLabel(game, "", 318, 62, 290, 24, 15, Cyan, true);
            clock = AddLabel(game, "", 632, 28, 780, 28, 17, Color.white, true);
            pauseButton = AddButton(game, "PAUSE", 632, 61, 111, 35, TogglePause);
            timeButton = AddButton(game, "TIME 1x", 751, 61, 102, 35, CycleTime);
            AddButton(game, "CENTER MAP", 861, 61, 135, 35, () => scope.ResetView());
            AddButton(game, "HELP", 1004, 61, 79, 35, ToggleHelp);
            AddButton(game, "OPTIONS", 1091, 61, 112, 35, () => ShowOptions(true));
            AddButton(game, "MENU", 1211, 61, 88, 35, OpenShiftMenu);
            fullscreenButton = AddButton(game, "FULLSCREEN", 1307, 61, 105, 35, ToggleFullscreen, 12);
            fullscreenButton.tooltip = "Switch between fullscreen and windowed (F11)";
            fullscreenButton.SetEnabled(!Application.isEditor);

            scope = Place(game, new RadarScope(Select, fix => IssueDirect(fix.Name)), 24, 116, 850, 740);
            VisualElement sidebar = Place(game, new VisualElement(), 898, 116, 518, 740);
            clearanceSidebar = sidebar;
            sidebar.style.backgroundColor = Panel;
            AddLabel(sidebar, "FLIGHT STRIPS", 18, 11, 300, 29, 16, Muted, true);
            runwayChangeButton = AddButton(sidebar, "", 207, 12, 176, 28,
                () => Report(simulation.ChangeRunway(OtherRunway)), 13);
            runwayChangeButton.tooltip = "Reverse runway direction. Aircraft cleared for final will fly their current missed approach.";
            AddButton(sidebar, "RESTART", 390, 12, 110, 28, RestartShift, 13);
            arrivalStatus = AddLabel(sidebar, "", 18, 42, 482, 23, 13, Amber, true);
            stripList = Place(sidebar, new ScrollView(ScrollViewMode.Vertical), 18, 48, 482, 134);
            stripList.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            activeStrips = new VisualElement();
            completedStrips = new VisualElement();
            activeStrips.style.flexShrink = completedStrips.style.flexShrink = 0;
            stripList.Add(activeStrips);
            stripList.Add(completedStrips);

            clearanceTitle = AddLabel(sidebar, "", 18, 186, 347, 29, 18, Amber, true);
            clearanceTitle.style.overflow = Overflow.Hidden;
            clearanceTitle.style.textOverflow = TextOverflow.Ellipsis;
            trackOwnerButton = AddButton(sidebar, "", 371, 186, 129, 29, UseTrackOwnerButton, 12);
            groundReadout = AddLabel(sidebar, "", 18, 216, 211, 22, 14, Cyan);
            terminateTrackButton = AddButton(sidebar, "TERMINATE TRACK", 236, 216, 129, 23,
                () => Report(simulation.TerminateTrack(selection.Flight?.Callsign)), 12);
            terminateTrackButton.tooltip = "Drop Approach ownership and keep the radar target visible.";
            pointOutButton = AddButton(sidebar, "POINT OUT", 371, 216, 129, 23,
                () => Report(simulation.PointOutTrack(selection.Flight?.Callsign), showSuccessFeedback: false), 12);
            AddLabel(sidebar, "CURRENT", 18, 260, 100, 22, 13, Muted, true);
            AddLabel(sidebar, "ASSIGNED", 18, 284, 100, 19, 13, Muted, true);
            AddLabel(sidebar, "CLEARANCE", 18, 306, 100, 30, 13, Muted, true);
            string[] headers = { "HDG °", "ALT FT", "AIRSPEED KT" };
            for (int i = 0; i < headers.Length; i++)
            {
                int x = 120 + i * 127;
                AddLabel(sidebar, headers[i], x, 239, 114, 19, 13, Muted, true);
                currentValues[i] = AddLabel(sidebar, "", x, 260, 113, 22, 17, Color.white, true);
                assignedValues[i] = AddLabel(sidebar, "", x, 284, 113, 19, 15, Cyan);
                vectorFields[i] = Place(sidebar, new TextField { maxLength = 9 }, x, 305, 110, 35);
                Normalize(vectorFields[i]);
                vectorFields[i].AddToClassList("atc-field");
                vectorFields[i].AddToClassList("clearance-field");
                TrackText(vectorFields[i], 15);
                int fieldIndex = i;
                resetClearanceFields[i] = AddButton(sidebar, "×", x + 85, 310, 21, 25, () =>
                {
                    vectorFields[fieldIndex].SetValueWithoutNotify(clearanceAssigned[fieldIndex]);
                    RefreshClearanceControls();
                }, 14);
                resetClearanceFields[i].tooltip = $"Reset {ClearanceNames[i].ToLowerInvariant()} to its assigned value";
                resetClearanceFields[i].AddToClassList("clearance-reset");
                vectorFields[i].RegisterValueChangedCallback(_ => RefreshClearanceControls());
            }
            vectorButton = AddButton(sidebar, "ISSUE CLEARANCE", 18, 349, 228, 39, IssueVector, 14);
            approachButton = AddButton(sidebar, "CLEAR APPROACH", 254, 349, 246, 39, UseApproachButton);
            clearanceClosureLabel = AddLabel(sidebar, "", 254, 389, 246, 16, 12, Alert, true);
            clearanceClosureLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            lowAltitudeLabel = AddLabel(sidebar, "", 18, 389, 228, 16, 12, RadarScope.LowAltitudeColor, true);
            directLabel = AddLabel(sidebar, "DIRECT TO", 18, 401, 94, 34, 13, Muted, true);
            for (int i = 0; i < directButtons.Length; i++)
            {
                int fixIndex = i;
                directButtons[i] = AddButton(sidebar, "", 111 + 131 * i, 405, 127, 31,
                    () => IssueDirect(simulation.Profile.ArrivalFixes(simulation.ArrivalRunway(selection.Flight))[fixIndex].Name), 13);
            }

            resumeDepartureButton = AddButton(sidebar, "RESUME EXIT ROUTE", 111, 405, 258, 31,
                ResumeDepartureRoute, 13);
            feedback = AddLabel(sidebar, "", 18, 443, 482, 56, 14, Amber, wrap: true);
            openFlightPlanButton = AddButton(sidebar, "", 371, 443, 129, 30, OpenFlightPlan, 12);
            guidance = AddLabel(sidebar, "", 18, 508, 482, 73, 15, Cyan, wrap: true);
            guidance.style.overflow = Overflow.Hidden;
            terrainLabel = AddLabel(sidebar, "", 18, 522, 482, 17, 12, RadarScope.TerrainAlertColor, true);
            runwayVerificationLabel = AddLabel(sidebar, "", 18, 522, 482, 17, 12, RadarScope.RunwayVerificationColor, true);
            BuildBeaconControls(sidebar);
            holdControls = Place(sidebar, new VisualElement(), 18, 581, 482, 32);
            AddLabel(holdControls, "HOLD FT", 0, 0, 85, 32, 13, Muted, true);
            holdAltitudeField = Place(holdControls, new TextField { maxLength = 8 }, 87, 0, 82, 32);
            Normalize(holdAltitudeField);
            holdAltitudeField.AddToClassList("atc-field");
            holdAltitudeField.tooltip = "Altitude in feet for the hold clearance";
            TrackText(holdAltitudeField, 15);
            for (int i = 0; i < holdButtons.Length; i++)
            {
                HoldingPattern pattern = HoldingPattern.Published[i];
                holdButtons[i] = AddButton(holdControls, pattern.Name, 177 + i * 97, 0, 91, 32,
                    () => IssueHold(pattern), 13);
                holdButtons[i].tooltip = $"Clear to hold at {pattern.Name}";
            }
            releaseHoldButton = AddButton(holdControls, "RELEASE", 371, 0, 111, 32,
                ReleaseHold, 13);
            releaseHoldButton.tooltip = "Leave the hold on the current heading and maintain assigned altitude and airspeed";
            answerA = AddButton(sidebar, "3 NM HORIZONTAL", 18, 581, 228, 32, () => AnswerSeparation(true), 13);
            answerB = AddButton(sidebar, "500 FT VERTICAL", 254, 581, 246, 32, () => AnswerSeparation(false), 13);
            AddLabel(sidebar, "EVENT LOG", 18, 625, 170, 23, 14, Muted, true);
            acknowledgeAlertsButton = AddButton(sidebar, "ACK ALERTS", 364, 622, 136, 25,
                () => Report(simulation.AcknowledgeRadarAlerts(selection.Flight?.Callsign)), 12);
            acknowledgeAlertsButton.tooltip = "Acknowledge the selected aircraft's active radar alerts.";
            var log = Place(sidebar, new ScrollView(ScrollViewMode.Vertical), 18, 649, 482, 78);
            log.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            for (int i = 0; i < logLines.Length; i++)
            {
                var entry = new Label();
                Normalize(entry);
                entry.style.whiteSpace = WhiteSpace.Normal;
                entry.style.color = Color.white;
                entry.style.paddingRight = 8;
                entry.style.paddingBottom = 8;
                TrackText(entry, 12);
                log.Add(entry);
                logLines[i] = entry;
            }
            AddLabel(game, "Scroll to zoom  ·  Right-drag to pan  ·  H help", 24, 861, 341, 31, 13, Muted);
            surveillanceButton = AddButton(game, "SOURCE · FUSED", 480, 861, 134, 31, CycleSurveillanceMode, 12);
            surveillanceButton.tooltip = "Cycle fused, radar, and ADS-B. Fused plots the newest report from either source.";
        }

        private void BuildOverlay()
        {
            overlay = Place(canvas, new VisualElement(), 0, 0, 1440, 900);
            overlay.style.backgroundColor = Background;
            VisualElement card = startCard = Place(overlay, new VisualElement(), 330, 195, 780, 510);
            card.style.backgroundColor = Panel;
            var accent = Place(card, new VisualElement(), 0, 0, 780, 3);
            accent.style.backgroundColor = Cyan;
            AddLabel(card, "COASTAL APPROACH", 42, 46, 690, 42, 28, Cyan, true);
            overlayTitle = AddLabel(card, "", 42, 104, 690, 60, 34, Color.white, true);
            overlayBody = AddLabel(card, "", 42, 179, 690, 124, 19, Muted, wrap: true);
            primaryOverlay = AddButton(card, "", 42, 334, 336, 56, () => primaryAction?.Invoke(), 17);
            secondaryOverlay = AddButton(card, "", 402, 334, 336, 56, () => secondaryAction?.Invoke(), 17);
            thirdOverlay = AddButton(card, "", 516, 334, 222, 56, () => thirdAction?.Invoke(), 17);
            AddButton(card, "OPTIONS", 42, 419, 136, 42, () => ShowOptions(true));
            operationsMenuButton = AddButton(card, "OPERATIONS TRAINING", 193, 419, 216, 42, ShowOperationsMenu, 14);
            alertPracticeMenuButton = AddButton(card, "ALERT PRACTICE", 424, 419, 162, 42, ShowAlertPracticeMenu, 14);
            AddButton(card, "QUIT", 601, 419, 137, 42, Application.Quit);
            approachMonitoringMenuButton = AddButton(card, "APPROACH MONITORING", 42, 468, 222, 31, ShowApproachMonitoringMenu, 13);
            degradedPracticeMenuButton = AddButton(card, "DEGRADED-MODE PRACTICE", 279, 468, 222, 31, ShowDegradedPracticeMenu, 13);
            sessionReplayMenuButton = AddButton(card, "SESSION REPLAY", 516, 468, 222, 31, OpenSessionReplay, 13);
            resultSaveReplayButton = AddButton(card, "SAVE REPLAY", 516, 468, 222, 31, SaveSessionReplay, 13);
        }

        private void BuildOptions()
        {
            options = Place(canvas, new VisualElement(), 0, 0, 1440, 900);
            options.style.backgroundColor = new Color(0.02f, 0.035f, 0.055f, 0.94f);
            VisualElement card = optionsCard = Place(options, new VisualElement(), 385, 96, 670, 708);
            card.style.backgroundColor = Panel;
            AddLabel(card, "OPTIONS", 38, 35, 594, 52, 30, Cyan, true);
            AddSlider(card, "Master volume", 116, 0, 1, master, 0.05f, value =>
            {
                master = value;
                SavePreference("Master", value);
                readbacks.Cancel();
                Play(acceptedTone);
            }, value => $"{value:P0}");
            AddSlider(card, "Effects volume", 209, 0, 1, effects, 0.05f, value =>
            {
                effects = value;
                SavePreference("Effects", value);
                readbacks.Cancel();
                Play(acceptedTone);
            }, value => $"{value:P0}");
            AddSlider(card, "Text size", 302, 1, 1.2f, textScale, 0.1f, value =>
            {
                textScale = value;
                SavePreference("TextScale", value);
                foreach (var entry in text) entry.Element.style.fontSize = entry.Size * textScale;
            }, value => $"{value:P0}");
            AddSlider(card, "Separation warning look-ahead", 395, 0, Simulation.MaximumLookAheadSeconds,
                lookAheadSeconds, 15, value =>
                {
                    lookAheadSeconds = (int)value;
                    PlayerPrefs.SetInt(PreferencePrefix + "LookAheadSeconds", lookAheadSeconds);
                    PlayerPrefs.Save();
                    if (simulation != null && alertPractice?.Kind != AlertPracticeKind.Traffic)
                    {
                        simulation.LookAheadSeconds = lookAheadSeconds;
                        Refresh();
                    }
                }, value => value == 0 ? "Off" : $"{value:0} s");
            AddLabel(card, "Radio readbacks", 38, 488, 385, 34, 18, Color.white, true);
            var radioButton = AddButton(card, "", 450, 488, 182, 34, null);
            radioButton.SetEnabled(RadioReadbacks.Supported);
            radioButton.text = RadioReadbacks.Supported ? (readbacksEnabled ? "ON" : "OFF") : "WINDOWS ONLY";
            radioButton.clicked += () =>
            {
                readbacksEnabled = !readbacksEnabled;
                radioButton.text = readbacksEnabled ? "ON" : "OFF";
                PlayerPrefs.SetInt(PreferencePrefix + "RadioReadbacks", readbacksEnabled ? 1 : 0);
                PlayerPrefs.Save();
                if (!readbacksEnabled) readbacks.Dispose();
            };
            AddLabel(card, "Run in background", 38, 542, 385, 34, 18, Color.white, true);
            var backgroundButton = AddButton(card, Application.runInBackground ? "ON" : "OFF", 450, 542, 182, 34, null);
            backgroundButton.tooltip = "Keep a running shift active when you switch windows.";
            backgroundButton.clicked += () =>
            {
                Application.runInBackground = !Application.runInBackground;
                backgroundButton.text = Application.runInBackground ? "ON" : "OFF";
                PlayerPrefs.SetInt(BackgroundRunKey, Application.runInBackground ? 1 : 0);
                PlayerPrefs.Save();
            };
            AddButton(card, "CONTROLLER POSITIONS", 38, 619, 286, 43, () => ShowControllerPositionOptions(true), 14);
            AddButton(card, "DONE", 346, 619, 286, 43, () => ShowOptions(false));
            BuildControllerPositionOptions();
            SetVisible(options, false);
        }

        private void AddSlider(VisualElement parent, string title, int y, float min, float max,
            float initial, float step, Action<float> changed, Func<float, string> format)
        {
            AddLabel(parent, title, 38, y, 410, 28, 18, Color.white, true);
            Label value = AddLabel(parent, format(initial), 534, y, 94, 28, 16, Cyan, true);
            var slider = Place(parent, new Slider(min, max), 38, y + 33, 594, 33);
            slider.SetValueWithoutNotify(initial);
            slider.RegisterValueChangedCallback(evt =>
            {
                float rounded = Mathf.Clamp(Mathf.Round(evt.newValue / step) * step, min, max);
                slider.SetValueWithoutNotify(rounded);
                if (Mathf.Approximately(rounded, evt.previousValue)) return;
                value.text = format(rounded);
                changed(rounded);
            });
        }

        private void Update()
        {
            if (replayCard.style.display.value == DisplayStyle.Flex)
            {
                UpdateSessionReplay();
                return;
            }
            if (simulation == null || options.style.display.value == DisplayStyle.Flex ||
                trainingCard.style.display.value == DisplayStyle.Flex || shiftMenuCard.style.display.value == DisplayStyle.Flex) return;
            long start = benchmark?.StartFrame() ?? 0;
            simulation.Advance(benchmark == null ? Math.Min(Time.unscaledDeltaTime, 0.25f) : RadarBenchmark.FrameStep, timeScale);
            long afterCore = benchmark == null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
            if (scheduledSeed.HasValue && selection.Flight == null && simulation.Aircraft.Count > 0)
                Select(selection.NextActive(simulation.Aircraft));
            if (simulation.SeparationEvents > lastSeparationCount)
            {
                lastSeparationCount = simulation.SeparationEvents;
                readbacks.Cancel();
                Play(conflictTone);
            }
            if (lesson?.Current == TrainingLesson.Step.Intercept && simulation.Aircraft[0].Position.North <= 11.8)
            {
                simulation.Paused = true;
                lesson.Advance();
                SetFeedback("GULF21 is ready for approach clearance.", true);
            }
            operationsLesson?.Observe();
            alertPractice?.Observe();
            degradedPractice?.Observe(surveillanceMode, selection.Flight);
            Refresh();
            if (benchmark != null)
                benchmark.FinishFrame(start, afterCore, System.Diagnostics.Stopwatch.GetTimestamp(), simulation);
            if (degradedPractice != null && (degradedPractice.Step is DegradedPracticeStep.Completed or DegradedPracticeStep.Retry) &&
                overlay.style.display.value == DisplayStyle.None) ShowDegradedPracticeResult();
            else if (alertPractice != null && (alertPractice.Step is AlertPracticeStep.Completed or AlertPracticeStep.Retry) &&
                overlay.style.display.value == DisplayStyle.None) ShowAlertPracticeResult();
            else if (degradedPractice == null && alertPractice == null && simulation.Finished &&
                overlay.style.display.value == DisplayStyle.None) ShowDebrief();
            else if (Time.unscaledTime >= nextCheckpointTime) SaveActiveCheckpoint();
        }

        private RunwayEnd OtherRunway => simulation.Profile.OtherRunway(simulation.ActiveRunway);

        private void Refresh()
        {
            Aircraft flight = selection.Flight;
            bool active = flight?.IsActive == true && !simulation.Finished;
            bool canControl = active && flight.OwnedByApproach;
            SetVisible(trackOwnerButton, active);
            bool allowsHandoff = lesson == null && operationsLesson == null;
            bool separateDeparture = simulation.IsPositionStaffed(TrackOwner.Departure);
            SetVisible(terminateTrackButton, active && allowsHandoff && simulation.CanTerminateTrack(flight));
            TrackOwner arrivalHandoffTarget = ArrivalHandoffTarget(flight);
            bool canOfferHandoff = allowsHandoff && flight?.DepartureGate == null &&
                simulation.CanOfferTrackHandoff(flight, arrivalHandoffTarget);
            TrackHandoff handoff = flight?.Handoff ?? TrackHandoff.None;
            string partner = flight?.HandoffPartner?.ToString() ?? "";
            trackOwnerButton.text = handoff switch
            {
                TrackHandoff.InboundPending => $"ACCEPT {RadarScope.OwnerAbbreviation(flight.HandoffPartner.Value)}",
                TrackHandoff.OutboundPending => "CANCEL HANDOFF",
                TrackHandoff.InboundAccepted => "APP · ACCEPTED",
                TrackHandoff.OutboundAccepted => $"{RadarScope.OwnerAbbreviation(flight.Owner)} · ACCEPTED",
                _ when flight?.Owner == TrackOwner.Unowned => "ACQUIRE TRACK",
                _ when canOfferHandoff => $"OFFER TO {RadarScope.OwnerAbbreviation(arrivalHandoffTarget)}",
                _ => flight?.Owner.ToString().ToUpperInvariant() ?? ""
            };
            trackOwnerButton.tooltip = canOfferHandoff && handoff == TrackHandoff.None
                ? $"Approach owns this track. Offer it to {arrivalHandoffTarget}." : trackOwnerButton.text;
            trackOwnerButton.SetEnabled(active && (flight.Owner == TrackOwner.Unowned || allowsHandoff &&
                (handoff is TrackHandoff.InboundPending or TrackHandoff.OutboundPending ||
                 handoff == TrackHandoff.None && canOfferHandoff)));
            SetVisible(pointOutButton, active && allowsHandoff && flight.IsAirborne);
            pointOutButton.SetEnabled(active && simulation.CanPointOutTrack(flight));
            pointOutButton.text = flight?.PointOut switch
            {
                TrackPointOut.Pending => "PO · PENDING",
                TrackPointOut.Acknowledged => "PO · ACK",
                _ => "POINT OUT"
            };
            pointOutButton.tooltip = flight?.PointOut switch
            {
                TrackPointOut.Pending => "Point-out sent. Waiting for the adjacent controller.",
                TrackPointOut.Acknowledged => "Adjacent acknowledged the point-out. Approach retains control.",
                _ when !simulation.IsPositionStaffed(TrackOwner.Adjacent) => "Adjacent is combined with Approach for this shift.",
                _ => "Flag the selected Approach-owned track to the adjacent controller."
            };
            bool departure = flight?.DepartureGate != null;
            RunwayEnd runway = simulation.ArrivalRunway(flight);
            bool monitoring = simulation.Facility != ApproachFacility.BayField;
            bool runwayClosed = simulation.ActiveRunwayStatus == RunwayStatus.Closed;
            string reopening = runwayClosed ? $"REOPENS IN {Math.Ceiling(simulation.ActiveRunwayStatusSecondsRemaining):0}s" : "";
            if (closureRejectionShown && !runwayClosed && !simulation.SecondsUntilRunwayClosure.HasValue)
                SetFeedback("", true);
            bool allowsVector = operationsLesson?.AllowsVector(flight) ?? (lesson == null || lesson.Current == TrainingLesson.Step.Vector);
            bool allowsDirect = operationsLesson == null && (lesson == null || lesson.Current == TrainingLesson.Step.Direct);
            bool vectorAvailable = canControl && flight.CanVector && allowsVector;
            approachButton.text = flight?.Status switch
            {
                FlightStatus.HoldingShort => "CLEAR TAKEOFF",
                FlightStatus.TakingOff => "TAKEOFF ROLL",
                FlightStatus.Departure when separateDeparture => "OFFER TO DEPARTURE",
                FlightStatus.Departure => $"HAND OFF · {flight.DepartureGate.Name}",
                FlightStatus.HandedOff => "HANDED OFF",
                FlightStatus.Exited when departure => "DEPARTURE EXITED",
                FlightStatus.Approach when lesson == null => "GO AROUND",
                FlightStatus.Controlled when monitoring => $"CLEAR RWY {runway.Designator()}",
                _ => "CLEAR APPROACH"
            };
            bool runwayActionAvailable = canControl && flight.Hold == null && flight.Status != FlightStatus.GoAround &&
                flight.Status != FlightStatus.TakingOff &&
                (flight.Status != FlightStatus.Departure || (separateDeparture
                    ? simulation.CanOfferTrackHandoff(flight, TrackOwner.Departure)
                    : operationsLesson != null || simulation.CanHandOff(flight))) &&
                (operationsLesson?.AllowsRunwayAction(flight) ?? (lesson == null || lesson.Current == TrainingLesson.Step.Approach));
            bool clearanceBlockedByClosure = runwayClosed && runwayActionAvailable &&
                flight.Status is FlightStatus.Controlled or FlightStatus.HoldingShort;
            approachButton.SetEnabled(runwayActionAvailable && !clearanceBlockedByClosure);
            approachButton.EnableInClassList("lesson-action", runwayActionAvailable && !clearanceBlockedByClosure &&
                (lesson != null || operationsLesson != null));
            clearanceClosureLabel.text = reopening;
            SetVisible(clearanceClosureLabel, clearanceBlockedByClosure);
            double? lowAltitudeFloor = simulation.GetLowAltitudeAlertFloor(flight);
            lowAltitudeLabel.text = lowAltitudeFloor.HasValue ? $"LOW ALTITUDE · FLOOR {Math.Ceiling(lowAltitudeFloor.Value):0} FT" : "";
            SetVisible(holdControls, lesson == null && active && !departure);
            bool canHold = canControl && !departure && flight.Status != FlightStatus.Approach;
            holdAltitudeField.SetEnabled(canHold &&
                (operationsLesson?.AllowsHold(flight, HoldingPattern.Published[0]) ?? true));
            for (int i = 0; i < holdButtons.Length; i++)
            {
                bool enabled = canHold && (operationsLesson?.AllowsHold(flight, HoldingPattern.Published[i]) ?? true);
                holdButtons[i].SetEnabled(enabled);
                holdButtons[i].EnableInClassList("lesson-action", enabled && operationsLesson != null);
            }
            releaseHoldButton.SetEnabled(canControl && flight.Hold != null && (operationsLesson?.AllowsRelease(flight) ?? true));
            releaseHoldButton.EnableInClassList("lesson-action", operationsLesson != null && releaseHoldButton.enabledSelf);
            SetVisible(directLabel, !departure);
            SetVisible(resumeDepartureButton, departure);
            resumeDepartureButton.SetEnabled(departure && vectorAvailable && !flight.FollowsExitRoute);
            activeRunwayLabel.text = runwayClosed ? "BAY FIELD   /   RWY 18/36 CLOSED" : $"BAY FIELD   /   RUNWAY {runway.Designator()} ACTIVE";
            if (monitoring)
                activeRunwayLabel.text = $"{simulation.FacilityName.ToUpperInvariant()}   /   RWY " +
                    $"{simulation.FacilityRunways[0].Designator()} + {simulation.FacilityRunways[1].Designator()}";
            activeRunwayLabel.style.color = runwayClosed ? Alert : Muted;
            runwayChangeButton.text = runwayClosed ? reopening : $"SWITCH TO RWY {OtherRunway.Designator()}";
            SetVisible(runwayChangeButton, !monitoring && lesson == null && operationsLesson == null &&
                alertPractice?.Kind != AlertPracticeKind.WrongRunway);
            runwayChangeButton.SetEnabled(!simulation.Finished && !runwayClosed);
            IReadOnlyList<ApproachFix> fixes = simulation.Profile.ArrivalFixes(runway);
            for (int i = 0; i < directButtons.Length; i++)
            {
                Button button = directButtons[i];
                button.text = fixes[i].Name;
                SetVisible(button, !departure);
                button.SetEnabled(canControl && !departure && allowsDirect && (lesson == null || fixes[i].Name == "HARBX"));
                button.EnableInClassList("lesson-action", lesson != null && button.enabledSelf);
            }
            foreach (TextField field in vectorFields) field.SetEnabled(vectorAvailable);
            SyncClearanceFields(flight);
            RefreshClearanceControls();
            pauseButton.SetEnabled(!simulation.Finished && CanTogglePause);
            pauseButton.text = simulation.Paused ? "RESUME" : "PAUSE";
            timeButton.text = $"TIME {timeScale}x";
            fullscreenButton.text = Screen.fullScreen ? "WINDOWED" : "FULLSCREEN";
            string elapsed = $"{TimeSpan.FromSeconds(simulation.ElapsedSeconds):mm\\:ss}";
            clock.text = degradedPractice != null ? $"{elapsed}    DEGRADED MODE / {degradedPractice.Name.ToUpperInvariant()}" :
                monitoring ? $"{elapsed}    MONITORING    LANDED {simulation.Landed}/{simulation.ArrivalCount}" :
                alertPractice != null ? $"{elapsed}    ALERT PRACTICE / {alertPractice.Name.ToUpperInvariant()}" :
                $"{elapsed}    SCORE {simulation.Score}    LANDED {simulation.Landed}/{simulation.ArrivalCount}" +
                (simulation.DepartureCount == 0 ? "" : $"    HANDOFFS {simulation.HandedOff}/{simulation.DepartureCount}");
            clearanceTitle.text = flight == null ? "CLEARANCE" :
                $"CLEARANCE   /   {flight.Callsign} · {flight.Performance.Name.ToUpperInvariant()}";
            groundReadout.text = flight == null ? "" :
                $"{RadarScope.OwnerAbbreviation(flight.Owner)}  ·  TRK {Math.Round(flight.GroundTrack) % 360:000}°  ·  GS {flight.GroundSpeed:0} KT";
            TerrainAlert? terrainAlert = simulation.GetTerrainAlert(flight);
            RunwayVerificationAlert? runwayAlert = simulation.GetRunwayVerificationAlert(flight);
            RadarAlert activeAlerts = simulation.GetRadarAlerts(flight);
            bool allAlertsAcknowledged = activeAlerts == simulation.GetAcknowledgedRadarAlerts(flight);
            SetVisible(acknowledgeAlertsButton, activeAlerts != RadarAlert.None);
            acknowledgeAlertsButton.SetEnabled(!allAlertsAcknowledged);
            acknowledgeAlertsButton.text = allAlertsAcknowledged ? "ACKNOWLEDGED" : "ACK ALERTS";
            acknowledgeAlertsButton.EnableInClassList("lesson-action",
                alertPractice?.Step == AlertPracticeStep.Acknowledge && flight == alertPractice.Primary && !allAlertsAcknowledged);
            SetVisible(terrainLabel, terrainAlert.HasValue);
            if (terrainAlert is TerrainAlert terrain)
            {
                string timing = terrain.SecondsAhead == 0 ? "NOW" : $"IN {terrain.SecondsAhead}s";
                terrainLabel.text = $"TERRAIN {timing} · {terrain.Feature.ToUpperInvariant()} · FLOOR {Math.Ceiling(terrain.RequiredAltitudeFeet):0} FT";
            }
            SetVisible(runwayVerificationLabel, runwayAlert.HasValue);
            if (runwayAlert is RunwayVerificationAlert verification)
            {
                runwayVerificationLabel.style.left = terrainAlert.HasValue ? 300 : 18;
                runwayVerificationLabel.style.width = terrainAlert.HasValue ? 200 : 482;
                runwayVerificationLabel.text = terrainAlert.HasValue
                    ? $"ARV · RWY {verification.AlignedRunway.Designator()} / EXPECT {verification.ExpectedRunway.Designator()}"
                    : $"ARV · LINED UP RWY {verification.AlignedRunway.Designator()} · EXPECTED RWY {verification.ExpectedRunway.Designator()}";
            }
            RefreshBeaconControls(flight, terrainAlert.HasValue || runwayAlert.HasValue);
            RefreshFlightPlanControls();
            RefreshTraffic();

            currentValues[0].text = flight == null ? "—" : $"{Math.Round(flight.Heading) % 360:000}°";
            currentValues[1].text = flight == null ? "—" : $"{flight.Altitude:0}";
            currentValues[2].text = flight == null ? "—" : $"{flight.Airspeed:0}";
            assignedValues[0].text = flight == null ? "—" : $"{Math.Round(flight.TargetHeading) % 360:000}°";
            assignedValues[1].text = flight == null ? "—" : $"{flight.TargetAltitude:0}";
            assignedValues[2].text = flight == null ? "—" : $"{flight.TargetSpeed:0}";

            guidance.text = operationsLesson != null ? OperationsPrompt(operationsLesson) : departure ? DepartureGuidance(flight) : flight?.Hold != null
                ? $"{(flight.EstablishedInHold ? "Holding at" : "Direct to hold at")} {flight.Hold.Name} · {flight.TargetAltitude:0} ft. Release for vectors or issue a new clearance."
                : flight?.Status == FlightStatus.GoAround
                ? $"Following RWY {flight.AssignedRunway.Designator()} missed approach via {flight.DirectFix.Name}. Vector now or resequence after the route."
                : lesson?.Prompt ?? (simulation.DepartureCount > 0
                    ? $"Sequence landings and takeoffs on runway {runway.Designator()}, then hand off departures at their exit gates."
                    : $"Land all arrivals without a loss of separation. Runway {runway.Designator()} capture is between {fixes[0].Name} and {fixes[2].Name}.");
            if (active && !canControl)
                guidance.text = flight.Owner == TrackOwner.Unowned ? "Acquire this track to issue clearances." :
                    $"{flight.Owner} owns this track.";
            if (canOfferHandoff && arrivalHandoffTarget == TrackOwner.Tower)
                guidance.text = $"Cleared for RWY {flight.AssignedRunway.Designator()}. Offer the arrival to Tower.";
            if (active && handoff != TrackHandoff.None)
                guidance.text = handoff switch
                {
                    TrackHandoff.InboundPending => $"Inbound from {partner}. Accept to take control.",
                    TrackHandoff.OutboundPending => $"Offered to {partner}. Approach retains control until acceptance.",
                    TrackHandoff.InboundAccepted => $"Accepted from {partner}. Approach has control.",
                    _ => $"Accepted by {partner}. {partner} has control."
                };
            if (alertPractice != null) guidance.text = AlertPracticeGuidance();
            if (degradedPractice != null) guidance.text = DegradedPracticeGuidance();
            if (trainingExercise == TrainingExercise.FirstSolo) guidance.text = FirstSoloGuidance(flight);
            if (monitoring && canControl && handoff == TrackHandoff.None) guidance.text = ApproachMonitoringGuidance(flight);
            bool quiz = lesson?.Current == TrainingLesson.Step.Separation;
            SetVisible(answerA, quiz);
            SetVisible(answerB, quiz);
            var messages = simulation.Messages;
            for (int i = 0; i < logLines.Length; i++)
            {
                SetVisible(logLines[i], i < messages.Count);
                logLines[i].text = i < messages.Count ? messages[i] : "";
            }
            long scopeStart = benchmark == null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
            scope.Refresh(simulation, flight, textScale);
            CaptureReplayView();
            RefreshSensorPanel();
            benchmark?.FinishScope(scopeStart);
            RefreshQuickLook();
            RefreshDwell();
        }

        private void UseTrackOwnerButton()
        {
            Aircraft flight = selection.Flight;
            if (flight == null || !trackOwnerButton.enabledSelf) return;
            bool offering = flight.Handoff == TrackHandoff.None && flight.OwnedByApproach;
            Report(flight.Handoff switch
            {
                TrackHandoff.InboundPending => simulation.AcceptTrackHandoff(flight.Callsign),
                TrackHandoff.OutboundPending => simulation.CancelTrackHandoff(flight.Callsign),
                _ when flight.Owner == TrackOwner.Unowned => simulation.AcquireTrack(flight.Callsign),
                _ => simulation.OfferTrackHandoff(flight.Callsign, ArrivalHandoffTarget(flight))
            }, showSuccessFeedback: !offering);
        }

        private static TrackOwner ArrivalHandoffTarget(Aircraft flight) =>
            flight?.Status == FlightStatus.Approach ? TrackOwner.Tower : TrackOwner.Adjacent;

        private string DepartureGuidance(Aircraft flight)
        {
            if (flight.Status == FlightStatus.HandedOff) return $"Transferred via {flight.DepartureGate.Name}.";
            if (flight.Status == FlightStatus.Exited) return $"Left the sector without a handoff at {flight.DepartureGate.Name}.";
            if (flight.Status == FlightStatus.HoldingShort)
                return $"Holding short of runway {simulation.ActiveRunway.Designator()} for {flight.DepartureGate.Name}. Use Clear Takeoff when there is a gap in arrivals.";
            if (flight.Status == FlightStatus.TakingOff)
                return $"Runway {flight.AssignedRunway.Designator()} in use. After liftoff, climb to 5,000 ft and fly to {flight.DepartureGate.Name}.";
            if (simulation.CanHandOff(flight))
                return operationsLesson == null && simulation.IsPositionStaffed(TrackOwner.Departure)
                    ? $"Ready for handoff at {flight.DepartureGate.Name}. Offer the track to Departure."
                    : $"Ready for handoff at {flight.DepartureGate.Name}. Use Hand Off to transfer the flight.";
            return $"Exit gate {flight.DepartureGate.Name}. Hand off within 3 NM at or above 4,000 ft, on course through the gate.";
        }

        private void RefreshTraffic()
        {
            if (stripModel == simulation && stripRevision == simulation.StateRevision && stripSelection == selection.Flight) return;
            if (stripModel != simulation)
            {
                activeStrips.Clear();
                completedStrips.Clear();
            }
            stripModel = simulation;
            stripRevision = simulation.StateRevision;
            stripSelection = selection.Flight;
            if (scheduledSeed.HasValue)
            {
                if (simulation.TryGetNextArrival(out ArrivalNotice notice))
                {
                    int remaining = (int)Math.Ceiling(Math.Max(0, notice.AtSeconds - simulation.ElapsedSeconds));
                    arrivalStatus.text = notice.Holding
                        ? $"HOLDING   {notice.Callsign}  ·  {notice.Gate}"
                        : $"INBOUND   {notice.Callsign}  ·  {notice.Gate}  ·  {TimeSpan.FromSeconds(remaining):mm\\:ss}";
                }
                else if (simulation.PendingDepartures > 0)
                    arrivalStatus.text = $"{simulation.PendingArrivals} ARRIVALS PENDING · {simulation.PendingDepartures} DEPS PENDING";
                else arrivalStatus.text = simulation.PendingArrivals == 0
                    ? "ALL SCHEDULED TRAFFIC CHECKED IN"
                    : $"{simulation.PendingArrivals} SCHEDULED  ·  AWAITING CHECK-IN";
            }

            var flights = simulation.Aircraft;
            while (strips.Count < flights.Count)
            {
                int index = strips.Count;
                var button = new Button(() => Select(simulation.Aircraft[index]));
                Normalize(button);
                button.AddToClassList("atc-button");
                button.style.height = 29;
                button.style.flexShrink = 0;
                button.style.marginBottom = 4;
                button.style.unityTextAlign = TextAnchor.MiddleLeft;
                button.style.paddingLeft = 12;
                TrackText(button, 14);
                strips.Add(button);
            }
            for (int i = 0; i < flights.Count; i++)
            {
                Button strip = strips[i];
                Aircraft entry = flights[i];
                VisualElement group = entry.IsActive ? activeStrips : completedStrips;
                if (strip.parent != group) group.Add(strip);
                string intent = DescribeFlightIntent(entry);
                string alerts = InspectionAlert(entry);
                string status = alerts.Length == 0 ? intent : $"{alerts} · {intent}";
                strip.text = $"{entry.Callsign} {entry.Performance.Abbreviation}      {entry.Altitude:00000} FT      {entry.GroundSpeed:000} GS      {status}";
                strip.EnableInClassList("selected", selection.Flight == entry);
                strip.SetEnabled(entry.IsActive);
            }
        }

        private string DescribeFlightIntent(Aircraft flight) => flight.Status switch
        {
            _ when flight.Handoff == TrackHandoff.InboundPending => "IN PEND",
            _ when flight.Handoff == TrackHandoff.OutboundPending => "OUT PEND",
            _ when flight.Handoff == TrackHandoff.InboundAccepted => "IN ACCEPT",
            _ when flight.Handoff == TrackHandoff.OutboundAccepted => "OUT ACCEPT",
            _ when flight.PointOut == TrackPointOut.Pending => "PO PEND",
            _ when flight.PointOut == TrackPointOut.Acknowledged => "PO ACK",
            FlightStatus.Holding => (flight.EstablishedInHold ? "Hold " : "To hold ") + flight.Hold.Name,
            FlightStatus.GoAround => "GA " + flight.DirectFix.Name,
            FlightStatus.Approach => $"Final {flight.AssignedRunway.Designator()}",
            FlightStatus.Controlled => flight.DirectFix == null ? "Vectors" : "Direct " + flight.DirectFix.Name,
            FlightStatus.HoldingShort => "Holding short",
            FlightStatus.TakingOff => "Takeoff roll",
            FlightStatus.Departure when simulation.CanHandOff(flight) => "Handoff ready",
            FlightStatus.Departure => flight.FollowsExitRoute ? flight.DepartureGate.Name : "Vectors",
            FlightStatus.HandedOff => "Handed off",
            _ => flight.Status.ToString()
        };

        private void Begin(bool guided, ControllerPositions? staffing = null)
        {
            int seed = Guid.NewGuid().GetHashCode();
            Simulation model = guided
                ? CreateTutorialSimulation()
                : Simulation.CoastalArrival(seed, staffing ?? SavedStaffing(FacilityProfile.BayField));
            StartRun(model, guided ? new TrainingLesson() : null, null, coastalSeed: seed);
        }

        private static Simulation CreateTutorialSimulation() =>
            new Simulation(new[] { new Aircraft("GULF21", new Position(0, 13.5), 180, 3900, 200) }) { Paused = true };

        private void StartRun(Simulation model, TrainingLesson tutorial, int? seed, OperationsMode operations = OperationsMode.None,
            AlertPractice practice = null, DegradedPractice degraded = null, int? coastalSeed = null, bool recordSession = true,
            TrainingExercise? exercise = null)
        {
            readbacks.Cancel();
            ShowSensorPanel(false);
            CloseFlightPlan();
            SetQuickLook(false);
            ClearDwell();
            ShowScopeFilters(false);
            ShowScopeDisplay(false);
            lesson = tutorial;
            trainingExercise = exercise;
            operationsMode = operations;
            operationsLesson = operations == OperationsMode.Guided ? new OperationsLesson(model) : null;
            alertPractice = practice;
            degradedPractice = degraded;
            if (degraded == null) RestorePracticeScopeMode();
            else
            {
                surveillanceModeBeforePractice ??= surveillanceMode;
                SetSurveillanceMode(degraded.InitialMode);
            }
            simulation = model;
            ResetScopeFilters(false, false);
            windLabel.text = DescribeWind(model.Wind).ToUpperInvariant();
            simulation.LookAheadSeconds = practice?.Kind == AlertPracticeKind.Traffic
                ? Simulation.DefaultLookAheadSeconds : lookAheadSeconds;
            scheduledSeed = seed;
            nextCheckpointTime = Time.unscaledTime + 15;
            lastSavedTick = -1;
            lastSavedCommandCount = -1;
            bool guided = lesson != null;
            timeScale = guided || operationsLesson != null ? 4 : 1;
            lastSeparationCount = simulation.SeparationEvents;
            ResetSelection(degraded?.Primary ?? practice?.Primary ?? (guided ? null : selection.NextActive(simulation.Aircraft)));
            SetFeedback(exercise.HasValue ? "Exercise paused. Open Help for the practice steps." :
                degraded != null ? $"{degraded.Name} practice · Paused" :
                model.Facility != ApproachFacility.BayField ? $"{model.FacilityName} monitoring · Paused" :
                practice != null ? $"{practice.Name} practice · Paused" :
                operations == OperationsMode.Guided ? "The radar pauses at each clearance decision." :
                operations == OperationsMode.Practice ? "Operations practice · Paused" :
                guided ? "Training starts paused so you can issue your first clearance." :
                seed.HasValue ? $"{scheduledScenario.Name} · traffic seed {seed.Value}. Watch for entry notices above the strips." :
                "GULF21 is north of HARBX. Vector or clear direct using the radar.", true);
            SetVisible(arrivalStatus, seed.HasValue);
            stripList.style.top = seed.HasValue ? 67 : 48;
            stripList.style.height = seed.HasValue ? 115 : 134;
            stripList.scrollOffset = Vector2.zero;
            scope.ResetView();
            BeginReplayCapture(recordSession, coastalSeed);
            SetVisible(game, true);
            SetVisible(trainingCard, false);
            SetVisible(overlay, false);
            SetVisible(options, false);
            canvas.Focus();
            Refresh();
        }

        private void ShowStart()
        {
            SaveActiveCheckpoint();
            readbacks.Cancel();
            ShowSensorPanel(false);
            CloseFlightPlan();
            SetQuickLook(false);
            ClearDwell();
            ShowScopeFilters(false);
            ShowScopeDisplay(false);
            simulation = null;
            capture = null;
            alertPractice = null;
            degradedPractice = null;
            RestorePracticeScopeMode();
            SetVisible(game, false);
            ConfigureOverlay("Choose a shift",
                "Learn with one aircraft, manage four arrivals already on the radar, or choose a scheduled scenario." +
                (string.IsNullOrEmpty(progressNotice) ? "" : $"\n\n{progressNotice}"),
                "TRAINING", ShowTrainingGuide, "COASTAL SHIFT", () => Begin(false), "SCHEDULED SHIFT", ShowScheduledSetup);
            SetVisible(operationsMenuButton, true);
            SetVisible(alertPracticeMenuButton, true);
            SetVisible(approachMonitoringMenuButton, true);
            SetVisible(degradedPracticeMenuButton, true);
            SetVisible(sessionReplayMenuButton, true);
            sessionReplayMenuButton.SetEnabled(System.IO.File.Exists(sessionReplayPath));
        }

        private void ShowOperationsMenu()
        {
            ConfigureOverlay("Operations training",
                "Hold BAY42, use the runway gap to launch CAPE12, then release BAY42 and bring it back to land. Practice uses the same traffic with regular controls.",
                "GUIDED LESSON", () => StartOperations(OperationsMode.Guided),
                "PRACTICE", () => StartOperations(OperationsMode.Practice), "BACK", ShowStart);
            SetVisible(operationsMenuButton, false);
            SetVisible(alertPracticeMenuButton, false);
            SetVisible(approachMonitoringMenuButton, false);
            SetVisible(degradedPracticeMenuButton, false);
        }

        private void StartOperations(OperationsMode mode, ControllerPositions? staffing = null) =>
            StartRun(OperationsLesson.CreateSimulation(mode == OperationsMode.Guided ? ControllerPositions.All :
                staffing ?? SavedStaffing(FacilityProfile.BayField)), null, null, mode);

        private static string OperationsPrompt(OperationsLesson training) => training.Current switch
        {
            OperationsLesson.Step.Hold => "Select BAY42. In the clearance panel, set Hold FT to 3500 and click the highlighted ANCHR button.",
            OperationsLesson.Step.LeadApproach => "Select LEAD21 and click Clear Approach. BAY42 will enter the hold while LEAD21 lands.",
            OperationsLesson.Step.WaitForGap => "Watch the strips and runway status. Wait for BAY42 to establish in the hold and for LEAD21 to vacate the runway.",
            OperationsLesson.Step.Takeoff => "The runway is unoccupied. Select CAPE12 and click Clear Takeoff. The spacing timer still protects the next landing.",
            OperationsLesson.Step.WaitForRelease => "Wait for CAPE12 to lift off and for BAY42 to reach the inbound leg of its hold. That gives BAY42 a short turn toward final.",
            OperationsLesson.Step.Release => "Select BAY42 and click Release. It will leave ANCHR on its current heading, ready for a new vector.",
            OperationsLesson.Step.WestVector or OperationsLesson.Step.SouthVector =>
                $"Select BAY42. Set heading {training.VectorHeading:000}°, altitude 3300 ft and airspeed 160 kt. Issue the edited values.",
            OperationsLesson.Step.WaitForTurn => "BAY42 is moving west toward the centerline. The lesson will pause where it can turn south onto final.",
            OperationsLesson.Step.WaitForFinal => "Wait for BAY42 to align with runway 18 between HARBX and INLET.",
            OperationsLesson.Step.ArrivalApproach => "Select BAY42 and click Clear Approach. It is aligned inside the runway 18 capture gate.",
            OperationsLesson.Step.WaitForHandoff => "Watch BAY42 on final and CAPE12 climbing toward SOUTH OUT. The lesson pauses when the handoff is ready.",
            OperationsLesson.Step.Handoff => "Select CAPE12 and click Offer to Departure. It is within 3 NM of SOUTH OUT, at or above 4,000 ft, and on course through the gate.",
            OperationsLesson.Step.WaitForAcceptance => "O? marks the pending offer. Approach controls CAPE12 until Departure accepts and the marker changes to O+.",
            _ => "Watch BAY42 land, then check your debrief. You can fly the same traffic again in Practice."
        };

        private void RestartShift()
        {
            if (degradedPractice != null) StartDegradedPractice(degradedPractice.Kind);
            else if (simulation.Facility != ApproachFacility.BayField) StartApproachMonitoring(simulation.Facility, simulation.StaffedPositions);
            else if (alertPractice != null) StartAlertPractice(alertPractice.Kind);
            else if (trainingExercise.HasValue) StartTrainingExercise(trainingExercise.Value);
            else if (scheduledSeed.HasValue) StartScheduled(scheduledSeed.Value, simulation.Wind, simulation.Closure, simulation.StaffedPositions);
            else if (operationsMode != OperationsMode.None) StartOperations(operationsMode, simulation.StaffedPositions);
            else Begin(lesson != null, simulation.StaffedPositions);
        }

        private void ConfigureOverlay(string title, string body, string first, Action firstAction, string second, Action secondAction,
            string third = null, Action thirdButtonAction = null)
        {
            overlayTitle.text = title;
            overlayBody.text = body;
            primaryOverlay.text = first;
            secondaryOverlay.text = second;
            thirdOverlay.text = third;
            primaryAction = firstAction;
            secondaryAction = secondAction;
            thirdAction = thirdButtonAction;
            primaryOverlay.style.width = third == null ? 336 : 222;
            secondaryOverlay.style.left = third == null ? 402 : 279;
            secondaryOverlay.style.width = third == null ? 336 : 222;
            SetVisible(secondaryOverlay, second != null);
            SetVisible(thirdOverlay, third != null);
            SetVisible(sessionReplayMenuButton, false);
            SetVisible(resultSaveReplayButton, false);
            ShowOverlayCard(startCard);
            primaryOverlay.Focus();
        }

        private void ShowOptions(bool show)
        {
            SetVisible(options, show);
            if (show)
            {
                ShowControllerPositionOptions(false);
                options.focusable = true;
                options.Focus();
            }
            else canvas.Focus();
        }

        private void Select(Aircraft flight)
        {
            if (flight == null || selection.Flight == flight || flightPlanSubject != null) return;
            ResetSelection(flight);
            if (lesson?.Current == TrainingLesson.Step.Select) lesson.Advance();
            SetFeedback($"{flight.Callsign} selected.", true);
        }

        private void ResetSelection(Aircraft flight)
        {
            selection.Set(flight);
            beaconEntry.SetValueWithoutNotify(flight?.AssignedBeaconCode ?? "");
            SyncClearanceFields(flight, reset: true);
            holdAltitudeField.SetValueWithoutNotify(flight == null ? "" :
                Math.Max(HoldingPattern.MinimumAltitudeFeet, flight.TargetAltitude).ToString("0", System.Globalization.CultureInfo.InvariantCulture));
        }

        private void SyncClearanceFields(Aircraft flight, bool reset = false)
        {
            SyncClearanceField(0, flight?.TargetHeading, reset);
            SyncClearanceField(1, flight?.TargetAltitude, reset);
            SyncClearanceField(2, flight?.TargetSpeed, reset);
        }

        private void SyncClearanceField(int index, double? target, bool reset)
        {
            if (!reset && target == clearanceTargets[index]) return;
            bool keepEdit = !reset && ClearanceDraft.IsEdited(vectorFields[index].value, clearanceAssigned[index]);
            clearanceTargets[index] = target;
            clearanceAssigned[index] = target?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) ?? "";
            if (!keepEdit) vectorFields[index].SetValueWithoutNotify(clearanceAssigned[index]);
        }

        private void RefreshClearanceControls()
        {
            int changed = 0;
            for (int i = 0; i < vectorFields.Length; i++)
            {
                bool edited = ClearanceDraft.IsEdited(vectorFields[i].value, clearanceAssigned[i]);
                if (edited) changed |= 1 << i;
                vectorFields[i].EnableInClassList("clearance-edited", edited);
                SetVisible(resetClearanceFields[i], edited && vectorFields[i].enabledSelf);
            }
            bool available = vectorFields[0].enabledSelf;
            vectorButton.SetEnabled(available && changed != 0);
            vectorButton.EnableInClassList("lesson-action", available && changed != 0 && (lesson != null || operationsLesson != null));
            vectorButton.text = changed switch
            {
                1 => "ISSUE HEADING",
                2 => "ISSUE ALTITUDE",
                3 => "ISSUE HEADING + ALTITUDE",
                4 => "ISSUE SPEED",
                5 => "ISSUE HEADING + SPEED",
                6 => "ISSUE ALTITUDE + SPEED",
                7 => "ISSUE VECTOR",
                _ => "ISSUE CLEARANCE"
            };
        }

        private void IssueVector()
        {
            if (!vectorButton.enabledSelf || selection.Flight?.IsActive != true ||
                operationsLesson?.AllowsVector(selection.Flight) == false) return;
            if (!ClearanceDraft.TryReadChange(vectorFields[0].value, clearanceAssigned[0], out double? heading) ||
                !ClearanceDraft.TryReadChange(vectorFields[1].value, clearanceAssigned[1], out double? altitude) ||
                !ClearanceDraft.TryReadChange(vectorFields[2].value, clearanceAssigned[2], out double? speed))
            {
                SetFeedback("Enter a number in each edited clearance field.", false);
                Play(rejectedTone);
                return;
            }
            Aircraft flight = selection.Flight;
            double requestedHeading = heading ?? flight.TargetHeading;
            double requestedAltitude = altitude ?? flight.TargetAltitude;
            double requestedSpeed = speed ?? flight.TargetSpeed;
            if (lesson != null && (requestedHeading != 180 || requestedAltitude != 3000 || requestedSpeed != 180))
            {
                SetFeedback("For this exercise, use 180°, 3,000 ft, and 180 kt.", false);
                Play(rejectedTone);
                return;
            }
            if (operationsLesson != null && !operationsLesson.MatchesVector(requestedHeading, requestedAltitude, requestedSpeed))
            {
                Report(new CommandResult(false, $"Enter heading {operationsLesson.VectorHeading:000}°, altitude 3300 ft, and airspeed 160 kt."));
                return;
            }
            CommandResult result = alertPractice != null ? alertPractice.IssueVector(flight, heading, altitude, speed) :
                simulation.AmendClearance(flight.Callsign, heading, altitude, speed);
            (string Controller, string Pilot) spoken = default;
            if (result.Accepted)
            {
                spoken = RadioReadbacks.VectorPhrases(heading.HasValue ? flight.TargetHeading : (double?)null, altitude, speed);
                SyncClearanceFields(flight, reset: true);
                lesson?.Advance();
                operationsLesson?.VectorIssued();
            }
            ReportReadback(result, flight, spoken.Controller, spoken.Pilot);
            RefreshClearanceControls();
        }

        private void AnswerSeparation(bool correct)
        {
            if (lesson?.Current != TrainingLesson.Step.Separation) return;
            SetFeedback(correct ? "Correct. Keep 3 NM horizontally or 1,000 ft vertically." : "500 ft is below the vertical minimum. Try again.", correct);
            Play(correct ? acceptedTone : rejectedTone);
            if (correct) lesson.Advance();
        }

        private void IssueDirect(string fix)
        {
            if (sensorPanelOpen || flightPlanSubject != null || operationsLesson != null || selection.Flight?.IsActive != true ||
                (lesson != null && lesson.Current != TrainingLesson.Step.Direct)) return;
            if (lesson != null && fix != "HARBX")
            {
                SetFeedback("Start the approach at HARBX for this exercise.", false);
                Play(rejectedTone);
                return;
            }
            Aircraft flight = selection.Flight;
            CommandResult result = simulation.ClearDirect(flight.Callsign, fix);
            string spokenFix = RadioReadbacks.SpeakFix(fix);
            ReportReadback(result, flight, $"cleared direct {spokenFix}", $"direct {spokenFix}");
            if (result.Accepted && lesson != null)
            {
                lesson.Advance();
                simulation.Paused = false;
            }
        }

        private void UseApproachButton()
        {
            if (!approachButton.enabledSelf) return;
            Aircraft flight = selection.Flight;
            if (flight?.Status == FlightStatus.HoldingShort)
            {
                CommandResult result = simulation.ClearTakeoff(flight.Callsign);
                string runway = RadioReadbacks.SpeakRunway(flight.AssignedRunway.Designator());
                string route = FormattableString.Invariant($"climb to {ExitGate.ClimbTargetFeet:0} feet via {flight.DepartureGate.Name}");
                ReportReadback(result, flight, $"cleared for takeoff, runway {runway}, {route}",
                    $"cleared for takeoff, runway {runway}, {route}");
            }
            else if (flight?.Status == FlightStatus.Departure && simulation.IsPositionStaffed(TrackOwner.Departure))
                Report(simulation.OfferTrackHandoff(flight.Callsign, TrackOwner.Departure), showSuccessFeedback: false);
            else if (flight?.Status == FlightStatus.Departure)
                ReportReadback(simulation.HandOff(flight.Callsign), flight, $"leaving via {flight.DepartureGate.Name}",
                    $"leaving via {flight.DepartureGate.Name}");
            else if (lesson == null && flight?.Status == FlightStatus.Approach)
                IssueGoAround(flight);
            else IssueApproach();
        }

        private void ResumeDepartureRoute()
        {
            Aircraft flight = selection.Flight;
            string gate = flight.DepartureGate.Name;
            ReportReadback(simulation.ResumeDepartureRoute(flight.Callsign), flight,
                $"resume route to {gate}", $"resuming route to {gate}");
        }

        private void IssueGoAround(Aircraft flight)
        {
            CommandResult result = simulation.GoAround(flight.Callsign);
            string route = string.Join(", ", flight.AssignedRunway.MissedFixes().Select(fix => RadioReadbacks.SpeakFix(fix.Name)));
            ReportReadback(result, flight, $"go around, fly the missed approach via {route}",
                $"going around, missed approach via {route}");
        }

        private void IssueHold(HoldingPattern pattern)
        {
            if (operationsLesson?.AllowsHold(selection.Flight, pattern) == false) return;
            if (!ClearanceDraft.TryNumber(holdAltitudeField.value, out double altitude))
            {
                Report(new CommandResult(false, "Enter the hold altitude in feet."));
                return;
            }
            if (operationsLesson != null && altitude != OperationsLesson.HoldAltitude)
            {
                Report(new CommandResult(false, "Use 3,500 ft for this exercise."));
                return;
            }
            Aircraft flight = selection.Flight;
            string spokenFix = RadioReadbacks.SpeakFix(pattern.Name);
            string limits = FormattableString.Invariant($"{altitude:0.##} feet and {HoldingPattern.AirspeedKnots:0} knots");
            ReportReadback(simulation.ClearHold(flight.Callsign, pattern.Name, altitude), flight,
                $"hold at {spokenFix}, maintain {limits}", $"hold at {spokenFix}, maintaining {limits}");
        }

        private void ReleaseHold()
        {
            if (!releaseHoldButton.enabledSelf) return;
            Aircraft flight = selection.Flight;
            string heading = RadioReadbacks.SpeakIdentifier(FormattableString.Invariant($"{Math.Round(flight.Heading) % 360:000}"));
            ReportReadback(simulation.ReleaseHold(flight.Callsign), flight,
                $"leave the hold, maintain heading {heading}", $"leaving the hold, heading {heading}");
        }

        private void IssueApproach()
        {
            if (selection.Flight?.IsActive != true || (lesson != null && lesson.Current != TrainingLesson.Step.Approach) ||
                operationsLesson?.AllowsRunwayAction(selection.Flight) == false ||
                simulation.ActiveRunwayStatus == RunwayStatus.Closed) return;
            CommandResult result = simulation.ClearApproach(selection.Flight.Callsign);
            Aircraft flight = selection.Flight;
            string runway = RadioReadbacks.SpeakRunway(flight.AssignedRunway.Designator());
            ReportReadback(result, flight, $"cleared approach, runway {runway}", $"cleared approach, runway {runway}");
            if (result.Accepted && lesson != null)
            {
                lesson.Advance();
                simulation.Paused = false;
            }
        }

        private void SetFeedback(string message, bool accepted)
        {
            closureRejectionShown = false;
            feedback.text = message;
            feedback.style.color = accepted ? Amber : Alert;
        }

        private void ReportReadback(CommandResult result, Aircraft flight, string instruction, string pilotReply)
        {
            bool queued = false;
            if (result.Accepted && readbacksEnabled)
            {
                string callsign = RadioReadbacks.SpeakIdentifier(flight.Callsign);
                queued = readbacks.TrySpeak($"{callsign}, {instruction}.", Mathf.RoundToInt(master * effects * 100),
                    pilotReply == null ? null : $"{pilotReply}, {callsign}.");
            }
            Report(result, queued);
        }

        private void Report(CommandResult result, bool readbackQueued = false, bool showSuccessFeedback = true)
        {
            CaptureReplayAction(result);
            SetFeedback(result.Accepted ? (showSuccessFeedback ? result.Message : "") : $"▲ {result.Message}", result.Accepted);
            closureRejectionShown = result.BlockedByRunwayClosure;
            if (!readbackQueued) Play(result.Accepted ? acceptedTone : rejectedTone);
        }

        private bool CanTogglePause => operationsLesson?.IsWaiting ?? lesson?.CanPause ?? true;

        private void TogglePause()
        {
            if (CanTogglePause) simulation.Paused = !simulation.Paused;
        }

        private void CycleTime() => timeScale = timeScale == 4 ? 1 : timeScale * 2;

        private void CycleSurveillanceMode() => SetSurveillanceMode(surveillanceMode switch
        {
            SurveillanceMode.Fused => SurveillanceMode.Radar,
            SurveillanceMode.Radar => SurveillanceMode.Adsb,
            _ => SurveillanceMode.Fused
        });

        private void SetSurveillanceMode(SurveillanceMode mode)
        {
            surveillanceMode = mode;
            scope.SetSurveillanceMode(surveillanceMode);
            surveillanceButton.text = surveillanceMode switch
            {
                SurveillanceMode.Radar => "SOURCE · RADAR",
                SurveillanceMode.Adsb => "SOURCE · ADS-B",
                _ => "SOURCE · FUSED"
            };
            surveillanceButton.tooltip = surveillanceMode switch
            {
                SurveillanceMode.Radar => "Radar-only mode. Click for ADS-B.",
                SurveillanceMode.Adsb => "ADS-B-only mode. Click for fused.",
                _ => "Fused plots the newest report from either source. Click for radar."
            };
        }

        private void ToggleHelp() => ShowTrainingGuide();

        private void OnKeyDown(KeyDownEvent input)
        {
            if (input.keyCode == KeyCode.F11 || (input.ctrlKey && input.keyCode == KeyCode.Return))
                input.StopImmediatePropagation();
        }

        private void OnKeyUp(KeyUpEvent input)
        {
            if (replayCard.style.display.value == DisplayStyle.Flex && input.keyCode != KeyCode.F11)
            {
                if (input.keyCode == KeyCode.Escape) ExitSessionReplay();
                return;
            }
            if (input.keyCode == KeyCode.F11 && !Application.isEditor) ToggleFullscreen();
            else if (shiftMenuCard.style.display.value == DisplayStyle.Flex)
            {
                if (input.keyCode != KeyCode.Escape) return;
                CloseShiftMenu();
            }
            else if (trainingCard.style.display.value == DisplayStyle.Flex)
            {
                if (input.keyCode != KeyCode.Escape && input.keyCode != KeyCode.H) return;
                CloseTrainingGuide();
            }
            else if (input.keyCode == KeyCode.Escape && options.style.display.value == DisplayStyle.Flex)
            {
                if (controllerPositionsCard.style.display.value == DisplayStyle.Flex) ShowControllerPositionOptions(false);
                else ShowOptions(false);
            }
            else if (sensorPanelOpen)
            {
                if (input.keyCode != KeyCode.Escape) return;
                ShowSensorPanel(false);
            }
            else if (flightPlanSubject != null)
            {
                if (input.keyCode != KeyCode.Escape) return;
                CloseFlightPlan();
            }
            else if (scopeFilterPanel.style.display.value == DisplayStyle.Flex ||
                scopeDisplayPanel.style.display.value == DisplayStyle.Flex)
            {
                if (input.keyCode != KeyCode.Escape) return;
                ShowScopeFilters(false);
                ShowScopeDisplay(false);
            }
            else if (quickLookOpen)
            {
                if (simulation == null || overlay.style.display.value == DisplayStyle.Flex ||
                    options.style.display.value == DisplayStyle.Flex) return;
                if (input.keyCode == KeyCode.Q || input.keyCode == KeyCode.Escape) SetQuickLook(false);
                else if (input.keyCode == KeyCode.P) TogglePause();
                else if (!HandleScopeNavigationKey(input.keyCode)) return;
            }
            else
            {
                if (simulation == null || overlay.style.display.value == DisplayStyle.Flex ||
                    options.style.display.value == DisplayStyle.Flex) return;
                if (input.ctrlKey && input.keyCode == KeyCode.Return) IssueVector();
                else
                {
                    if (input.target is VisualElement element &&
                        (element is TextField || element.GetFirstAncestorOfType<TextField>() != null)) return;
                    switch (input.keyCode)
                    {
                        case KeyCode.N: Select(selection.NextActive(simulation.Aircraft)); break;
                        case KeyCode.V: if (vectorFields[0].enabledSelf) vectorFields[0].Focus(); break;
                        case KeyCode.A: IssueApproach(); break;
                        case KeyCode.P: TogglePause(); break;
                        case KeyCode.H: ToggleHelp(); break;
                        case KeyCode.Q: ToggleQuickLook(); break;
                        default: if (!HandleScopeNavigationKey(input.keyCode)) return; break;
                    }
                }
            }
            input.StopImmediatePropagation();
        }

        private bool HandleScopeNavigationKey(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.Home: scope.ResetView(); return true;
                case KeyCode.LeftArrow: scope.PanBy(new Vector2(30, 0)); return true;
                case KeyCode.RightArrow: scope.PanBy(new Vector2(-30, 0)); return true;
                case KeyCode.UpArrow: scope.PanBy(new Vector2(0, 30)); return true;
                case KeyCode.DownArrow: scope.PanBy(new Vector2(0, -30)); return true;
                default: return false;
            }
        }

        private void ToggleFullscreen()
        {
            if (Screen.fullScreen)
            {
                Screen.SetResolution(windowedSize.x, windowedSize.y, FullScreenMode.Windowed);
                return;
            }
            windowedSize = new Vector2Int(Screen.width, Screen.height);
            DisplayInfo display = Screen.mainWindowDisplayInfo;
            Screen.SetResolution(display.width, display.height, FullScreenMode.FullScreenWindow);
        }

        private void Play(AudioClip clip)
        {
            if (master * effects > 0) audioSource.PlayOneShot(clip, master * effects);
        }

        private static AudioClip CreateTone(string name, int frequency, float duration)
        {
            const int sampleRate = 22050;
            var samples = new float[Mathf.RoundToInt(sampleRate * duration)];
            for (int i = 0; i < samples.Length; i++)
            {
                float progress = (float)i / samples.Length;
                float envelope = Mathf.Min(1, progress * 20) * (1 - progress);
                samples[i] = Mathf.Sin(2 * Mathf.PI * frequency * i / sampleRate) * envelope * 0.32f;
            }
            var clip = AudioClip.Create(name, samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static void SavePreference(string name, float value)
        {
            PlayerPrefs.SetFloat(PreferencePrefix + name, value);
            PlayerPrefs.Save();
        }

        private static void SetVisible(VisualElement element, bool visible) =>
            element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

        private static T Place<T>(VisualElement parent, T element, float x, float y, float width, float height)
            where T : VisualElement
        {
            element.style.position = UiPosition.Absolute;
            element.style.left = x;
            element.style.top = y;
            element.style.width = width;
            element.style.height = height;
            parent.Add(element);
            return element;
        }

        private Label AddLabel(VisualElement parent, string value, int x, int y, int width, int height,
            int size, Color color, bool bold = false, bool wrap = false)
        {
            var label = Place(parent, new Label(value) { pickingMode = PickingMode.Ignore }, x, y, width, height);
            Normalize(label);
            label.style.whiteSpace = wrap ? WhiteSpace.Normal : WhiteSpace.NoWrap;
            label.style.unityTextAlign = wrap ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
            label.style.color = color;
            label.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            TrackText(label, size);
            return label;
        }

        private Button AddButton(VisualElement parent, string caption, int x, int y, int width, int height,
            Action clicked, int size = 15)
        {
            var button = Place(parent, new Button(clicked) { text = caption }, x, y, width, height);
            Normalize(button);
            button.AddToClassList("atc-button");
            TrackText(button, size);
            return button;
        }

        private void TrackText(VisualElement element, int size)
        {
            text.Add((element, size));
            element.style.fontSize = size * textScale;
        }

        private static void Normalize(VisualElement element)
        {
            element.style.marginLeft = 0;
            element.style.marginRight = 0;
            element.style.marginTop = 0;
            element.style.marginBottom = 0;
        }
    }
}
