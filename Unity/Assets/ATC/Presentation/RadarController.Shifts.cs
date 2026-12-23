using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using ATC.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace ATC.Presentation
{
    public sealed partial class RadarController
    {
        private static readonly string[] ScenarioAssets = { "NorthFeeder", "HarborFlow", "BusyBay", "BayOperations" };
        private static readonly Color DebriefHeader = new Color32(24, 47, 59, 255);
        private static readonly Color DebriefStripe = new Color32(19, 38, 49, 255);
        private static readonly string[] ScenarioNames = { "North Feeder", "Harbor Flow", "Busy Bay", "Bay Operations" };
        private static readonly string[] ScenarioDescriptions =
        {
            "Sequence arrivals from the north and leave room between touchdowns.",
            "Bring mixed traffic in from five gates and build a landing sequence.",
            "Merge faster arrivals from both sides of final while keeping the runway moving.",
            "Share the runway between incoming traffic and departures headed for the exit gates."
        };
        private static readonly (string Label, int Width)[] DebriefColumns =
        {
            ("Callsign", 134), ("Profile", 107), ("Outcome", 110), ("Check-in", 105),
            ("Finished", 105), ("Time in sector", 150), ("GA", 70), ("SEP", 65)
        };

        private readonly Button[] scenarioButtons = new Button[ScenarioAssets.Length];
        private readonly Button[] difficultyButtons = new Button[3];
        private readonly List<Label[]> debriefRows = new List<Label[]>();
        private VisualElement setupCard, debriefCard, shiftMenuCard;
        private Label shiftMenuTitle, shiftMenuMessage;
        private Button leaveShiftButton, resumeCurrentShiftButton;
        private bool confirmLeavingShift;
        private Label setupTitle, setupDetails, setupProgress, setupNotice;
        private Label debriefTitle, debriefContext, debriefTotals, debriefScore, debriefProgress;
        private Button startScheduledButton, resumeScheduledButton, debriefReplay, debriefReturn;
        private TextField seedInput;
        private VisualElement closureControls;
        private Button closureToggle;
        private TextField closureStartInput, closureDurationInput;
        private bool closureEnabled;
        private bool SupportsClosure => scheduledScenario?.Id == "bay-operations";
        private ScrollView debriefTable;
        private ScenarioDefinition scheduledScenario;
        private ShiftDifficulty difficulty = ShiftDifficulty.Standard;
        private int scenarioIndex = 1;
        private ProgressFile progressFile;
        private ProgressDocument progress;
        private string progressNotice;
        private float nextCheckpointTime;
        private long lastSavedTick;
        private int lastSavedCommandCount;

        private void BuildShiftMenus()
        {
            string progressPath = Environment.GetEnvironmentVariable("COASTAL_APPROACH_PROGRESS_PATH");
            progressFile = new ProgressFile(string.IsNullOrWhiteSpace(progressPath)
                ? Path.Combine(Application.persistentDataPath, "progress.json") : progressPath);
            progress = progressFile.Load();
            progressNotice = progressFile.LoadNotice;
            scenarioIndex = Mathf.Clamp(PlayerPrefs.GetInt(PreferencePrefix + "Scenario", 1), 0, ScenarioAssets.Length - 1);
            difficulty = (ShiftDifficulty)Mathf.Clamp(PlayerPrefs.GetInt(PreferencePrefix + "Difficulty", 1), 0, 2);

            setupCard = Place(overlay, new VisualElement(), 280, 125, 880, 650);
            setupCard.style.backgroundColor = Panel;
            Place(setupCard, new VisualElement(), 0, 0, 880, 3).style.backgroundColor = Cyan;
            AddLabel(setupCard, "SCHEDULED SHIFT", 40, 27, 800, 35, 21, Cyan, true);
            setupTitle = AddLabel(setupCard, "", 40, 68, 800, 51, 36, Color.white, true);
            setupDetails = AddLabel(setupCard, "", 40, 125, 800, 56, 17, Muted, wrap: true);
            for (int i = 0; i < ScenarioAssets.Length; i++)
            {
                int index = i;
                scenarioButtons[i] = AddButton(setupCard, ScenarioNames[i], 40 + i * 202, 198, 194, 48, () =>
                {
                    scenarioIndex = index;
                    ReloadScheduledSetup();
                }, 17);
            }
            AddLabel(setupCard, "DIFFICULTY", 40, 270, 180, 33, 15, Cyan, true);
            for (int i = 0; i < difficultyButtons.Length; i++)
            {
                var selectedDifficulty = (ShiftDifficulty)i;
                difficultyButtons[i] = AddButton(setupCard, selectedDifficulty.ToString(), 221 + i * 206, 266, 191, 41, () =>
                {
                    difficulty = selectedDifficulty;
                    RefreshScheduledSetup();
                });
            }
            AddLabel(setupCard, "TRAFFIC SEED", 40, 333, 180, 32, 15, Cyan, true);
            seedInput = Place(setupCard, new TextField { maxLength = 11 }, 221, 333, 191, 34);
            Normalize(seedInput);
            seedInput.AddToClassList("atc-field");
            TrackText(seedInput, 16);
            AddLabel(setupCard, "Reuse a seed to replay the same traffic.", 430, 333, 405, 34, 15, Muted);
            closureControls = Place(setupCard, new VisualElement(), 40, 382, 800, 36);
            AddLabel(closureControls, "RUNWAY CLOSURE", 0, 0, 180, 34, 15, Cyan, true);
            closureToggle = AddButton(closureControls, "", 181, 0, 105, 34, () =>
            {
                closureEnabled = !closureEnabled;
                RefreshScheduledSetup();
            });
            AddLabel(closureControls, "START (SEC)", 306, 0, 102, 34, 14, Muted);
            closureStartInput = AddClosureField(411, "180");
            AddLabel(closureControls, "DURATION (SEC)", 540, 0, 133, 34, 14, Muted);
            closureDurationInput = AddClosureField(679, "90");
            setupProgress = AddLabel(setupCard, "", 40, 431, 800, 53, 18, Color.white, wrap: true);
            setupNotice = AddLabel(setupCard, "", 40, 487, 800, 62, 16, Amber, wrap: true);
            AddButton(setupCard, "BACK", 40, 555, 156, 47, ShowStart);
            startScheduledButton = AddButton(setupCard, "START SHIFT", 223, 555, 297, 47, StartScheduledFromSetup);
            resumeScheduledButton = AddButton(setupCard, "RESUME SHIFT", 544, 555, 297, 47, ResumeScheduled);

            debriefCard = Place(overlay, new VisualElement(), 190, 83, 1060, 734);
            debriefCard.style.backgroundColor = Panel;
            Place(debriefCard, new VisualElement(), 0, 0, 1060, 3).style.backgroundColor = Cyan;
            AddLabel(debriefCard, "SHIFT DEBRIEF", 42, 25, 976, 33, 20, Cyan, true);
            debriefTitle = AddLabel(debriefCard, "", 42, 60, 976, 57, 36, Color.white, true);
            debriefContext = AddLabel(debriefCard, "", 42, 122, 976, 35, 18, Muted);
            debriefTotals = AddLabel(debriefCard, "", 42, 169, 976, 32, 17, Color.white, true);
            debriefScore = AddLabel(debriefCard, "", 42, 205, 976, 32, 17, Cyan);
            VisualElement header = Place(debriefCard, new VisualElement(), 42, 267, 976, 38);
            header.style.backgroundColor = DebriefHeader;
            BuildDebriefRow(header, true);
            debriefTable = Place(debriefCard, new ScrollView(ScrollViewMode.Vertical), 42, 305, 976, 240);
            debriefTable.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            debriefProgress = AddLabel(debriefCard, "", 42, 573, 976, 58, 16, Muted, wrap: true);
            debriefReturn = AddButton(debriefCard, "RETURN TO MENU", 42, 652, 260, 45, () =>
            {
                if (lesson != null && simulation.CleanShift)
                {
                    trainingTopic = FirstSoloTopic;
                    StartTrainingExercise(TrainingExercise.FirstSolo);
                }
                else if (trainingExercise == TrainingExercise.FirstSolo && simulation.CleanShift)
                    ReturnToTraining(OperationsTrainingTopic);
                else if (lesson != null || operationsLesson != null || trainingExercise.HasValue)
                    ReturnToTraining();
                else ShowStart();
            });
            debriefReplay = AddButton(debriefCard, "REPLAY SEED", 718, 652, 300, 45, () =>
            {
                if (operationsMode == OperationsMode.Guided && simulation.CleanShift)
                    StartOperations(OperationsMode.Practice, simulation.StaffedPositions);
                else RestartShift();
            });

            shiftMenuCard = Place(overlay, new VisualElement(), 390, 270, 660, 360);
            shiftMenuCard.style.backgroundColor = Panel;
            Place(shiftMenuCard, new VisualElement(), 0, 0, 660, 3).style.backgroundColor = Cyan;
            shiftMenuTitle = AddLabel(shiftMenuCard, "", 38, 47, 584, 53, 30, Color.white, true);
            shiftMenuMessage = AddLabel(shiftMenuCard, "", 38, 119, 584, 122, 18, Muted, wrap: true);
            resumeCurrentShiftButton = AddButton(shiftMenuCard, "RESUME SHIFT", 38, 261, 272, 46, CloseShiftMenu, 15);
            leaveShiftButton = AddButton(shiftMenuCard, "MAIN MENU", 350, 261, 272, 46, LeaveShift, 15);
        }

        private TextField AddClosureField(int x, string initial)
        {
            var field = Place(closureControls, new TextField { maxLength = 5 }, x, 0, 105, 34);
            Normalize(field);
            field.AddToClassList("atc-field");
            field.SetValueWithoutNotify(initial);
            TrackText(field, 16);
            return field;
        }

        private void ShowOverlayCard(VisualElement card)
        {
            SetVisible(startCard, card == startCard);
            SetVisible(setupCard, card == setupCard);
            SetVisible(debriefCard, card == debriefCard);
            SetVisible(alertPracticeCard, card == alertPracticeCard);
            SetVisible(trainingCard, card == trainingCard);
            SetVisible(shiftMenuCard, card == shiftMenuCard);
            SetVisible(overlay, true);
        }

        private void ShowScheduledSetup()
        {
            ReloadScheduledSetup();
            ShowOverlayCard(setupCard);
            scenarioButtons[scenarioIndex].Focus();
        }

        private void OpenShiftMenu()
        {
            if (simulation == null) return;
            confirmLeavingShift = false;
            shiftMenuTitle.text = "Shift paused";
            shiftMenuMessage.text = scheduledSeed.HasValue
                ? "Resume to keep playing. Save & Main Menu keeps a checkpoint for this scenario and difficulty."
                : "Resume to return to your scope. Leaving for the main menu ends this session.";
            leaveShiftButton.text = scheduledSeed.HasValue ? "SAVE & MAIN MENU" : "MAIN MENU";
            ShowOverlayCard(shiftMenuCard);
            resumeCurrentShiftButton.Focus();
        }

        private void CloseShiftMenu()
        {
            SetVisible(shiftMenuCard, false);
            SetVisible(overlay, false);
            canvas.Focus();
        }

        private void LeaveShift()
        {
            if (confirmLeavingShift || scheduledSeed.HasValue && SaveActiveCheckpoint())
            {
                ShowStart();
                return;
            }
            confirmLeavingShift = true;
            shiftMenuTitle.text = "Leave this shift?";
            shiftMenuMessage.text = scheduledSeed.HasValue
                ? "The latest checkpoint could not be saved. You can resume this session or leave and lose progress since the last successful save."
                : "This session has no saved checkpoint. Leaving discards the current shift or lesson and its progress.";
            leaveShiftButton.text = "LEAVE SHIFT";
            resumeCurrentShiftButton.Focus();
        }

        private void ReloadScheduledSetup()
        {
            string errorMessage = null;
            scheduledScenario = null;
            try
            {
                TextAsset asset = Resources.Load<TextAsset>($"Scenarios/{ScenarioAssets[scenarioIndex]}");
                if (asset == null) throw new FormatException("The selected scenario file is missing.");
                scheduledScenario = ScenarioJson.Parse(asset.text);
            }
            catch (FormatException error) { errorMessage = error.Message; }
            seedInput.SetValueWithoutNotify(Guid.NewGuid().GetHashCode().ToString(CultureInfo.InvariantCulture));
            RefreshScheduledSetup(errorMessage);
        }

        private void RefreshScheduledSetup(string errorMessage = null)
        {
            for (int i = 0; i < scenarioButtons.Length; i++) scenarioButtons[i].EnableInClassList("selected", i == scenarioIndex);
            for (int i = 0; i < difficultyButtons.Length; i++) difficultyButtons[i].EnableInClassList("selected", i == (int)difficulty);
            setupTitle.text = ScenarioNames[scenarioIndex];
            SetVisible(closureControls, SupportsClosure);
            closureToggle.text = closureEnabled ? "ON" : "OFF";
            closureToggle.EnableInClassList("selected", closureEnabled);
            closureStartInput.SetEnabled(closureEnabled);
            closureDurationInput.SetEnabled(closureEnabled);
            setupDetails.text = scheduledScenario == null ? "" :
                $"{ScenarioDescriptions[scenarioIndex]}\n{scheduledScenario.ArrivalCount} arrivals" +
                (scheduledScenario.DepartureCount == 0 ? "" : $" · {scheduledScenario.DepartureCount} departures") +
                $" · {scheduledScenario.NoticeSeconds(difficulty)}s check-in notice · {DescribeWind(scheduledScenario.Wind)}";
            ShiftProgress record = scheduledScenario == null ? null : progress.Find(scheduledScenario.Id, difficulty);
            ShiftCheckpoint checkpoint = record?.Checkpoint;
            setupProgress.text = RecordSummary(record) + (checkpoint == null ? "" :
                $"\nSaved at {FormatDuration(checkpoint.Tick * Simulation.StepSeconds)} · Seed {checkpoint.Seed}" +
                (checkpoint.ClosureDurationSeconds > 0
                    ? $" · Closure {FormatDuration(checkpoint.ClosureStartSeconds)} / {checkpoint.ClosureDurationSeconds}s" : ""));
            setupNotice.text = errorMessage ?? (scheduledScenario == null ? "Scenario unavailable." :
                string.Join("\n", new[] { DifficultySummary(difficulty), progressNotice }).TrimEnd());
            startScheduledButton.SetEnabled(scheduledScenario != null);
            startScheduledButton.text = checkpoint == null ? "START SHIFT" : "REPLACE SAVED SHIFT";
            SetVisible(resumeScheduledButton, checkpoint != null);
        }

        private void StartScheduledFromSetup()
        {
            if (!int.TryParse(seedInput.value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seed))
            {
                setupNotice.text = "Enter a whole-number traffic seed from −2,147,483,648 to 2,147,483,647.";
                return;
            }
            RunwayClosure closure = default;
            if (SupportsClosure && closureEnabled)
            {
                if (!int.TryParse(closureStartInput.value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int start) ||
                    !int.TryParse(closureDurationInput.value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int duration) ||
                    !RunwayClosure.IsValid(start, duration))
                {
                    setupNotice.text = $"Enter a nonnegative start and positive duration in whole seconds, ending by {RunwayClosure.MaximumEndSeconds}s.";
                    return;
                }
                closure = new RunwayClosure(start, duration);
            }
            StartScheduled(seed, closure: closure);
        }

        private void StartScheduled(int seed, Wind? windOverride = null, RunwayClosure closure = default,
            ControllerPositions? staffing = null)
        {
            try
            {
                LaunchScheduled(scheduledScenario.CreateSimulation(seed, difficulty, windOverride, closure,
                    staffing ?? SavedStaffing(FacilityProfile.BayField)), seed, false);
            }
            catch (ArgumentException error)
            {
                if (setupCard.style.display.value == DisplayStyle.Flex) setupNotice.text = error.Message;
                else SetFeedback(error.Message, false);
            }
        }

        private void ResumeScheduled()
        {
            ShiftCheckpoint checkpoint = progress.Find(scheduledScenario.Id, difficulty)?.Checkpoint;
            if (checkpoint == null) return;
            try { LaunchScheduled(checkpoint.Restore(scheduledScenario, difficulty), checkpoint.Seed, true); }
            catch (Exception error) when (error is FormatException || error is ArgumentException)
            {
                setupNotice.text = $"Unable to resume. Your saved shift was kept. {error.Message}";
            }
        }

        private void LaunchScheduled(Simulation model, int seed, bool resumed)
        {
            PlayerPrefs.SetInt(PreferencePrefix + "Scenario", scenarioIndex);
            PlayerPrefs.SetInt(PreferencePrefix + "Difficulty", (int)difficulty);
            PlayerPrefs.Save();
            StartRun(model, null, seed);
            SaveActiveCheckpoint();
            if (resumed)
                SetFeedback($"Resumed {scheduledScenario.Name} at {FormatDuration(model.ElapsedSeconds)}. Press Resume to continue.", true);
        }

        private void OnApplicationQuit() => SaveActiveCheckpoint();

        private bool SaveActiveCheckpoint()
        {
            nextCheckpointTime = Time.unscaledTime + 15;
            if (simulation == null || simulation.Finished || !scheduledSeed.HasValue ||
                (simulation.ElapsedTicks == lastSavedTick && simulation.RecordedCommandCount == lastSavedCommandCount)) return true;
            ShiftProgress record = progress.GetOrCreate(scheduledScenario.Id, difficulty);
            record.Checkpoint = simulation.CreateCheckpoint(scheduledSeed.Value);
            if (!SaveProgress()) return false;
            lastSavedTick = simulation.ElapsedTicks;
            lastSavedCommandCount = simulation.RecordedCommandCount;
            return true;
        }

        private bool SaveProgress()
        {
            try
            {
                progressFile.Save(progress);
                return true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                error is FormatException || error is SerializationException)
            {
                progressNotice = $"Progress could not be saved. {error.Message}";
                return false;
            }
        }

        private void ShowDebrief()
        {
            ShowSensorPanel(false);
            CloseFlightPlan();
            bool success = simulation.CleanShift;
            string id = operationsMode switch
            {
                OperationsMode.Guided => "operations-tutorial",
                OperationsMode.Practice => "operations-practice",
                _ => scheduledSeed.HasValue ? scheduledScenario.Id : lesson == null ? "coastal-shift" : "tutorial"
            };
            string name = operationsMode switch
            {
                OperationsMode.Guided => "Operations Tutorial",
                OperationsMode.Practice => "Operations Practice",
                _ => scheduledSeed.HasValue ? scheduledScenario.Name : lesson == null ? "Coastal Shift" : "Tutorial"
            };
            if (simulation.Facility != ApproachFacility.BayField)
            {
                id = simulation.Profile.Id;
                name = $"{simulation.FacilityName} Approach Monitoring";
            }
            if (trainingExercise.HasValue)
            {
                id = $"training-{trainingExercise.Value}";
                name = trainingExercise.Value switch
                {
                    TrainingExercise.TrackData => "Track and Flight Data Practice",
                    TrainingExercise.WakeSpacing => "Wake Spacing Practice",
                    TrainingExercise.RunwayClosure => "Runway Closure Practice",
                    TrainingExercise.FirstSolo => "First Solo",
                    _ => "Runway Change Practice"
                };
            }
            ShiftProgress record = progress.GetOrCreate(id, scheduledSeed.HasValue ? difficulty : ShiftDifficulty.Standard);
            record.RecordResult(simulation);
            SaveProgress();
            debriefTitle.text = success ? "Shift successful" : "Shift unsuccessful";
            string seedDetails = scheduledSeed.HasValue ? $" · {difficulty} · Seed {scheduledSeed.Value}" : "";
            string closureDetails = simulation.Closure.Enabled
                ? $" · Closure {FormatDuration(simulation.Closure.StartSeconds)} / {simulation.Closure.DurationSeconds}s" : "";
            debriefContext.text = $"{name}{seedDetails}{closureDetails} · Elapsed {FormatDuration(simulation.ElapsedSeconds)}";
            string handoffs = simulation.DepartureCount == 0 ? "" : $" · {simulation.HandedOff}/{simulation.DepartureCount} handed off";
            string handoffScore = simulation.DepartureCount == 0 ? "" : $" · +{Simulation.HandoffPoints * simulation.HandedOff} handoffs";
            debriefTotals.text = $"{simulation.Landed}/{simulation.ArrivalCount} landed{handoffs} · {simulation.Exited} exited · " +
                $"{simulation.GoArounds} go-arounds · {simulation.SeparationEvents} breaches · {simulation.ArrivalHolds} entry holds";
            debriefScore.text = $"Score {simulation.Score} · +{Simulation.LandingPoints * simulation.Landed} landings{handoffScore} · " +
                $"−{Simulation.ExitPenalty * simulation.Exited} exits · −{Simulation.SeparationPenalty * simulation.SeparationEvents} separation";
            debriefProgress.text = RecordSummary(record) + (string.IsNullOrEmpty(progressNotice) ? "" : $"\n{progressNotice}");
            PopulateDebriefRows();
            debriefReplay.text = operationsMode switch
            {
                OperationsMode.Guided => success ? "REPLAY WITHOUT PROMPTS" : "RESTART LESSON",
                OperationsMode.Practice => "REPLAY WITHOUT PROMPTS",
                _ => scheduledSeed.HasValue ? "REPLAY SEED" : lesson == null ? "RESTART SHIFT" : "RESTART TUTORIAL"
            };
            debriefReturn.text = lesson != null && success ? "TRY FIRST SOLO" :
                trainingExercise == TrainingExercise.FirstSolo && success ? "CONTINUE TRAINING" :
                lesson != null || operationsLesson != null || trainingExercise.HasValue ? "RETURN TO TRAINING" : "RETURN TO MENU";
            ShowOverlayCard(debriefCard);
            debriefReplay.Focus();
        }

        private void PopulateDebriefRows()
        {
            for (int i = 0; i < simulation.Aircraft.Count; i++)
            {
                if (i == debriefRows.Count)
                {
                    var row = new VisualElement();
                    row.style.height = 35;
                    row.style.flexShrink = 0;
                    row.style.backgroundColor = i % 2 == 0 ? DebriefStripe : Panel;
                    debriefTable.Add(row);
                    debriefRows.Add(BuildDebriefRow(row, false));
                }
                Aircraft flight = simulation.Aircraft[i];
                Label[] rowLabels = debriefRows[i];
                SetVisible(rowLabels[0].parent, true);
                rowLabels[0].text = flight.Callsign;
                rowLabels[1].text = flight.Performance.Name;
                rowLabels[2].text = flight.Status == FlightStatus.HandedOff ? "Handed off" : flight.Status.ToString();
                rowLabels[2].style.color = flight.Status is FlightStatus.Landed or FlightStatus.HandedOff ? Cyan : Alert;
                rowLabels[3].text = FormatDuration(flight.CheckInSeconds);
                rowLabels[4].text = FormatDuration(flight.CompletionSeconds);
                rowLabels[5].text = FormatDuration(flight.CompletionSeconds - flight.CheckInSeconds);
                rowLabels[6].text = flight.GoArounds.ToString();
                rowLabels[7].text = flight.SeparationEvents.ToString();
            }
            for (int i = simulation.Aircraft.Count; i < debriefRows.Count; i++)
                SetVisible(debriefRows[i][0].parent, false);
            debriefTable.scrollOffset = Vector2.zero;
        }

        private Label[] BuildDebriefRow(VisualElement row, bool header)
        {
            var labels = new Label[DebriefColumns.Length];
            int x = 12;
            for (int i = 0; i < labels.Length; i++)
            {
                var column = DebriefColumns[i];
                labels[i] = AddLabel(row, header ? column.Label : "", x, 0, column.Width, 35, 15,
                    header ? Cyan : Color.white, header || i == 0);
                x += column.Width;
            }
            return labels;
        }

        private static string DifficultySummary(ShiftDifficulty value) => value switch
        {
            ShiftDifficulty.Relaxed => "Relaxed spaces arrivals 25% farther apart.",
            ShiftDifficulty.Expert => "Expert brings arrivals 15% closer together.",
            _ => "Standard uses the scenario’s published arrival spacing."
        };

        private static string DescribeWind(Wind wind) =>
            wind.IsCalm ? "Wind calm" : $"Wind from {Math.Round(wind.FromDegrees) % 360:000}° at {wind.Knots:0.#} kt";

        private static string RecordSummary(ShiftProgress record) => record == null || record.Completed == 0
            ? "No completed shifts yet."
            : $"Personal best {record.BestScore} · {record.CleanShifts} clean / {record.Completed} completed";

        private static string FormatDuration(double seconds)
        {
            var time = TimeSpan.FromSeconds(Math.Max(0, seconds));
            return $"{(int)time.TotalMinutes:00}:{time.Seconds:00}";
        }
    }
}
