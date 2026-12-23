using System;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using ATC.Core;
using UnityEngine;
using UnityEngine.UIElements;
using Position = ATC.Core.Position;

namespace ATC.Presentation
{
    public sealed partial class RadarController
    {
        private enum SessionKind { Coastal, Tutorial, Scheduled, Operations, AlertPractice, ApproachPractice, DegradedPractice, Training }

        [Serializable]
        private sealed class SessionOrigin
        {
            public SessionKind Kind;
            public int Seed;
            public int Variant;
            public bool Dense;
            public ControllerPositions Positions;
            public string ScenarioAsset;
            public ShiftDifficulty Difficulty;
        }

        [Serializable]
        private struct RecordedView : IEquatable<RecordedView>
        {
            public ScopeDisplaySettings Display;
            public SurveillanceMode Source;
            public ScopeLayer Layers;
            public ScopeTraffic Traffic;
            public string BeaconBanks;
            public int MinimumAltitude, MaximumAltitude;
            public float TextScale, Zoom;
            public Vector2 Pan;
            public string Callsign;

            public bool Equals(RecordedView other) =>
                Display.Equals(other.Display) && Source == other.Source && Layers == other.Layers && Traffic == other.Traffic &&
                BeaconBanks == other.BeaconBanks && MinimumAltitude == other.MinimumAltitude && MaximumAltitude == other.MaximumAltitude &&
                TextScale == other.TextScale && Zoom == other.Zoom && Pan.Equals(other.Pan) && Callsign == other.Callsign;
        }

        private SessionCapture capture;
        private SessionOrigin captureOrigin;
        private ShiftCheckpoint captureCheckpoint;
        private RecordedView? lastRecordedView;
        private string sessionReplayPath;
        private Button saveReplayButton, debriefSaveReplay, sessionReplayMenuButton, resultSaveReplayButton;

        private VisualElement replayCard;
        private RadarScope replayScope;
        private Label replayClock, replayError, seekCaption;
        private Button replayPause, replaySpeedButton;
        private SliderInt replaySeek;
        private readonly Label[] replayActions = new Label[10];
        private SessionRecording replayRecording;
        private SessionPlayer replayPlayer;
        private string appliedReplayView;
        private bool replayRunning;
        private int replaySpeed = 1, replaySeekTick = -1;
        private double replayRemainder;

        private void BuildSessionReplay()
        {
            string progressOverride = Environment.GetEnvironmentVariable("COASTAL_APPROACH_PROGRESS_PATH");
            sessionReplayPath = string.IsNullOrWhiteSpace(progressOverride)
                ? Path.Combine(Application.persistentDataPath, "last-session.atcr") : progressOverride + ".atcr";
            saveReplayButton = AddButton(game, "SAVE REPLAY", 501, 61, 115, 35, SaveSessionReplay, 12);
            debriefSaveReplay = AddButton(debriefCard, "SAVE SESSION REPLAY", 363, 652, 294, 45, SaveSessionReplay, 14);

            replayCard = Place(canvas, new VisualElement(), 0, 0, 1440, 900);
            replayCard.style.backgroundColor = Background;
            AddLabel(replayCard, "SESSION REPLAY", 24, 19, 305, 49, 29, Cyan, true);
            replayClock = AddLabel(replayCard, "", 340, 20, 525, 49, 18, Color.white, true);
            AddButton(replayCard, "MENU", 1307, 31, 106, 35, ExitSessionReplay);
            replayScope = Place(replayCard, new RadarScope(_ => { }, _ => { }) { pickingMode = PickingMode.Ignore },
                24, 116, 850, 740);
            replayPause = AddButton(replayCard, "PLAY", 24, 72, 110, 34, ToggleSessionReplay);
            replaySpeedButton = AddButton(replayCard, "TIME 1x", 145, 72, 110, 34, () =>
            {
                replaySpeed = replaySpeed == 4 ? 1 : replaySpeed * 2;
                replaySpeedButton.text = $"TIME {replaySpeed}x";
            });
            AddButton(replayCard, "RESTART", 267, 72, 116, 34, () => SeekSessionReplay(0));
            replaySeek = Place(replayCard, new SliderInt(0, 1), 402, 73, 286, 33);
            replaySeek.RegisterValueChangedCallback(evt => seekCaption.text = FormatReplayTime(evt.newValue));
            seekCaption = AddLabel(replayCard, "", 698, 72, 64, 34, 13, Muted);
            AddButton(replayCard, "SEEK", 769, 72, 104, 34, () => SeekSessionReplay(replaySeek.value));
            var actions = Place(replayCard, new VisualElement(), 898, 116, 518, 740);
            actions.style.backgroundColor = Panel;
            AddLabel(actions, "CONTROLLER ACTIONS", 22, 17, 473, 37, 21, Cyan, true);
            replayError = AddLabel(actions, "", 22, 59, 474, 55, 15, Alert, wrap: true);
            for (int i = 0; i < replayActions.Length; i++)
                replayActions[i] = AddLabel(actions, "", 22, 120 + i * 57, 474, 55, 14, Muted, wrap: true);
            SetVisible(replayCard, false);
        }

        private void BeginReplayCapture(bool enabled, int? coastalSeed)
        {
            capture = null;
            lastRecordedView = null;
            SetVisible(saveReplayButton, enabled);
            SetVisible(debriefSaveReplay, enabled);
            if (!enabled) return;
            var origin = new SessionOrigin { Positions = simulation.StaffedPositions, Dense = simulation.Aircraft.Count == 40 };
            if (scheduledSeed.HasValue)
            {
                origin.Kind = SessionKind.Scheduled;
                origin.ScenarioAsset = ScenarioAssets[scenarioIndex];
                origin.Difficulty = difficulty;
            }
            else if (alertPractice != null)
            {
                origin.Kind = SessionKind.AlertPractice;
                origin.Variant = (int)alertPractice.Kind;
            }
            else if (degradedPractice != null)
            {
                origin.Kind = SessionKind.DegradedPractice;
                origin.Variant = (int)degradedPractice.Kind;
            }
            else if (simulation.Facility != ApproachFacility.BayField)
            {
                origin.Kind = SessionKind.ApproachPractice;
                origin.Variant = (int)simulation.Facility;
            }
            else if (operationsMode != OperationsMode.None) origin.Kind = SessionKind.Operations;
            else if (lesson != null) origin.Kind = SessionKind.Tutorial;
            else if (trainingExercise.HasValue)
            {
                origin.Kind = SessionKind.Training;
                origin.Variant = (int)trainingExercise.Value;
            }
            else
            {
                origin.Kind = SessionKind.Coastal;
                origin.Seed = coastalSeed ?? throw new InvalidOperationException("A coastal recording requires its traffic seed.");
            }
            captureOrigin = origin;
            captureCheckpoint = scheduledSeed.HasValue ? simulation.CreateCheckpoint(scheduledSeed.Value) : null;
            capture = simulation.StartSessionRecording();
            saveReplayButton.text = "SAVE REPLAY";
            debriefSaveReplay.text = "SAVE SESSION REPLAY";
            resultSaveReplayButton.text = "SAVE REPLAY";
        }

        private void CaptureReplayView()
        {
            if (capture == null || capture.AtLimit(simulation.ElapsedTicks)) return;
            var view = new RecordedView
            {
                Display = scopeDisplay, Source = surveillanceMode, Layers = scopeLayers, Traffic = scopeTraffic,
                BeaconBanks = scopeBeaconBanks.ToString(CultureInfo.InvariantCulture),
                MinimumAltitude = scopeFloor ?? -1, MaximumAltitude = scopeCeiling ?? -1,
                Zoom = scope.ViewZoom, Pan = scope.ViewPan, TextScale = textScale, Callsign = selection.Flight?.Callsign
            };
            if (lastRecordedView.HasValue && lastRecordedView.Value.Equals(view)) return;
            capture.View(simulation.ElapsedTicks, JsonUtility.ToJson(view));
            lastRecordedView = view;
        }

        private void CaptureReplayAction(CommandResult result) =>
            capture?.Note(simulation.ElapsedTicks, result.Message, result.Accepted);

        private void SaveSessionReplay()
        {
            if (capture == null) return;
            CaptureReplayView();
            try
            {
                capture.Snapshot(JsonUtility.ToJson(captureOrigin), captureCheckpoint, simulation.ElapsedTicks).Save(sessionReplayPath);
                saveReplayButton.text = "REPLAY SAVED";
                debriefSaveReplay.text = "REPLAY SAVED";
                resultSaveReplayButton.text = "REPLAY SAVED";
                SetFeedback(capture.AtLimit(simulation.ElapsedTicks) ? "Replay saved up to the recording limit." : "Session replay saved.", true);
            }
            catch (Exception error) when (IsReplayError(error))
            {
                SetFeedback($"Could not save replay. {error.Message}", false);
                debriefSaveReplay.text = "SAVE FAILED";
                resultSaveReplayButton.text = "SAVE FAILED";
            }
        }

        private void OpenSessionReplay()
        {
            try
            {
                replayRecording = SessionRecording.Load(sessionReplayPath);
                replayCard.BringToFront();
                SetVisible(replayCard, true);
                replaySpeed = 1;
                replaySpeedButton.text = "TIME 1x";
                replaySeek.highValue = (int)(replayRecording.EndTick - replayRecording.StartTick);
                SeekSessionReplay(0);
            }
            catch (Exception error) when (IsReplayError(error))
            {
                overlayBody.text = $"Could not open the saved replay. {error.Message}";
            }
        }

        private Simulation RecreateSession(SessionRecording recording)
        {
            SessionOrigin origin = JsonUtility.FromJson<SessionOrigin>(recording.Origin);
            if (origin == null) throw new FormatException("The replay start is missing.");
            return origin.Kind switch
            {
                SessionKind.Coastal => Simulation.CoastalArrival(origin.Seed, origin.Positions),
                SessionKind.Tutorial => CreateTutorialSimulation(),
                SessionKind.Scheduled => RestoreReplayCheckpoint(recording, origin),
                SessionKind.Operations => OperationsLesson.CreateSimulation(origin.Positions),
                SessionKind.AlertPractice => new AlertPractice((AlertPracticeKind)origin.Variant, origin.Dense).Model,
                SessionKind.ApproachPractice => Simulation.CreateApproachPractice((ApproachFacility)origin.Variant, origin.Dense, origin.Positions),
                SessionKind.DegradedPractice => new DegradedPractice((DegradedPracticeKind)origin.Variant, origin.Dense).Model,
                SessionKind.Training when Enum.IsDefined(typeof(TrainingExercise), origin.Variant) =>
                    TrainingExercises.Create((TrainingExercise)origin.Variant),
                _ => throw new FormatException("The replay uses an unknown shift type.")
            };
        }

        private static Simulation RestoreReplayCheckpoint(SessionRecording recording, SessionOrigin origin)
        {
            if (recording.InitialCheckpoint == null || Array.IndexOf(ScenarioAssets, origin.ScenarioAsset) < 0)
                throw new FormatException("The recorded scheduled shift is unavailable.");
            TextAsset asset = Resources.Load<TextAsset>($"Scenarios/{origin.ScenarioAsset}");
            if (asset == null) throw new FormatException("The recorded scenario is unavailable.");
            return recording.InitialCheckpoint.Restore(ScenarioJson.Parse(asset.text), origin.Difficulty);
        }

        private void SeekSessionReplay(int target)
        {
            try
            {
                replayRunning = false;
                replayRemainder = 0;
                replayError.text = "";
                if (replayPlayer == null || target <= replayPlayer.Model.ElapsedTicks - replayRecording.StartTick)
                {
                    replayPlayer = new SessionPlayer(replayRecording, RecreateSession(replayRecording));
                    replayScope.ResetView();
                    appliedReplayView = null;
                }
                replaySeekTick = target;
                RenderSessionReplay();
            }
            catch (Exception error) when (IsReplayError(error))
            {
                FailSessionReplay(error);
            }
        }

        private void ToggleSessionReplay()
        {
            if (replayPlayer == null || replaySeekTick >= 0) return;
            if (replayPlayer.RemainingTicks == 0 && !replayRunning) return;
            replayRunning = !replayRunning;
            RenderSessionReplay();
        }

        private void UpdateSessionReplay()
        {
            if (replayPlayer == null || (!replayRunning && replaySeekTick < 0)) return;
            try
            {
                long elapsed = replayPlayer.Model.ElapsedTicks - replayRecording.StartTick;
                if (replaySeekTick >= 0)
                {
                    replayPlayer.Advance((int)Math.Min(100, replaySeekTick - elapsed));
                    if (replayPlayer.Model.ElapsedTicks - replayRecording.StartTick >= replaySeekTick) replaySeekTick = -1;
                }
                else
                {
                    replayRemainder += Math.Min(Time.unscaledDeltaTime, 0.25f) * replaySpeed / Simulation.StepSeconds;
                    int ticks = (int)replayRemainder;
                    replayRemainder -= ticks;
                    if (ticks == 0) return;
                    replayPlayer.Advance(ticks);
                    if (replayPlayer.RemainingTicks == 0) replayRunning = false;
                }
                RenderSessionReplay();
            }
            catch (Exception error) when (IsReplayError(error))
            {
                FailSessionReplay(error);
            }
        }

        private void RenderSessionReplay()
        {
            if (string.IsNullOrEmpty(replayPlayer.View)) throw new FormatException("The replay is missing its display settings.");
            if (appliedReplayView != replayPlayer.View) ApplySessionView();
            Simulation model = replayPlayer.Model;
            replayScope.Refresh(model, model.Find(playbackView.Callsign), Mathf.Clamp(playbackView.TextScale, 1, 1.2f));
            int elapsed = (int)(model.ElapsedTicks - replayRecording.StartTick);
            string source = playbackView.Source == SurveillanceMode.Adsb ? "ADS-B" : playbackView.Source.ToString().ToUpperInvariant();
            replayClock.text = $"{model.FacilityName.ToUpperInvariant()}    {FormatReplayTime(elapsed)} / {FormatReplayTime(replaySeek.highValue)}    {source}";
            replaySeek.SetValueWithoutNotify(elapsed);
            seekCaption.text = FormatReplayTime(elapsed);
            replayPause.text = replayRunning ? "PAUSE" : "PLAY";
            replayPause.SetEnabled(replaySeekTick < 0 && replayPlayer.RemainingTicks > 0);
            replaySeek.SetEnabled(!replayRunning && replaySeekTick < 0);
            for (int i = 0; i < replayActions.Length; i++)
            {
                if (i >= replayPlayer.RecentActions.Count)
                {
                    replayActions[i].text = "";
                    continue;
                }
                SessionNote action = replayPlayer.RecentActions[i];
                replayActions[i].text = $"{FormatReplayTime(action.Tick - replayRecording.StartTick)}    {action.Text}";
                replayActions[i].style.color = action.Accepted ? Muted : Alert;
            }
        }

        private RecordedView playbackView;

        private void ApplySessionView()
        {
            appliedReplayView = replayPlayer.View;
            playbackView = JsonUtility.FromJson<RecordedView>(appliedReplayView);
            playbackView.Display.Clamp();
            ulong.TryParse(playbackView.BeaconBanks, NumberStyles.None, CultureInfo.InvariantCulture, out ulong banks);
            replayScope.SetRecordedView(playbackView.Zoom, playbackView.Pan);
            replayScope.SetDisplay(playbackView.Display);
            replayScope.SetFilters(playbackView.MinimumAltitude < 0 ? (int?)null : playbackView.MinimumAltitude,
                playbackView.MaximumAltitude < 0 ? (int?)null : playbackView.MaximumAltitude,
                playbackView.Traffic, banks, playbackView.Layers);
            replayScope.SetSurveillanceMode(playbackView.Source);
        }

        private void FailSessionReplay(Exception error)
        {
            replayPlayer = null;
            replayRunning = false;
            replaySeekTick = -1;
            replayPause.SetEnabled(false);
            replayError.text = $"Playback stopped. {error.Message}";
        }

        private void ExitSessionReplay()
        {
            replayPlayer = null;
            replayRecording = null;
            replaySeekTick = -1;
            replayRunning = false;
            SetVisible(replayCard, false);
            canvas.Focus();
        }

        private static string FormatReplayTime(long ticks) => TimeSpan.FromSeconds(ticks * Simulation.StepSeconds).ToString(@"mm\:ss");

        private static bool IsReplayError(Exception error) => error is IOException or UnauthorizedAccessException or
            SerializationException or FormatException or ArgumentException or InvalidOperationException;
    }
}
