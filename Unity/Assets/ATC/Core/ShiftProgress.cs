using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace ATC.Core
{
    public enum ShiftCommandKind
    {
        Vector, Approach, Direct, GoAround, Takeoff, Handoff, ResumeDeparture, RunwayChange, Hold, ReleaseHold,
        BeaconCode, Ident, AcquireTrack, OfferTrackHandoff, AcceptTrackHandoff, CancelTrackHandoff, ReceiveTrackHandoff,
        PointOutTrack, TerminateTrack, SaveFlightPlan, SensorIntervals, RadarOutage, AdsbOutage, AcknowledgeRadarAlerts, SeparationLookAhead,
        AmendClearance
    }

    [DataContract]
    public sealed class ShiftCommand
    {
        [DataMember(IsRequired = true)] public long Tick { get; private set; }
        [DataMember(IsRequired = true)] public ShiftCommandKind Kind { get; private set; }
        [DataMember(IsRequired = true)] public string Callsign { get; private set; }
        [DataMember] public double Heading { get; private set; }
        [DataMember] public double Altitude { get; private set; }
        [DataMember] public double Speed { get; private set; }
        [DataMember(EmitDefaultValue = false)] public string Fix { get; private set; }
        [DataMember(EmitDefaultValue = false)] public RunwayEnd Runway { get; private set; }
        [DataMember(EmitDefaultValue = false)] public string BeaconCode { get; private set; }
        [DataMember(EmitDefaultValue = false)] public TrackOwner? HandoffPosition { get; private set; }
        [DataMember(EmitDefaultValue = false)] public FlightPlan Plan { get; private set; }
        [DataMember(EmitDefaultValue = false)] public double RadarInterval { get; private set; }
        [DataMember(EmitDefaultValue = false)] public double AdsbInterval { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int OutageSeconds { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int LookAheadSeconds { get; private set; }
        [DataMember(EmitDefaultValue = false)] public double? HeadingChange { get; private set; }
        [DataMember(EmitDefaultValue = false)] public double? AltitudeChange { get; private set; }
        [DataMember(EmitDefaultValue = false)] public double? SpeedChange { get; private set; }

        internal bool IsSensorCommand => Kind is ShiftCommandKind.SensorIntervals or ShiftCommandKind.RadarOutage or ShiftCommandKind.AdsbOutage;

        internal ShiftCommand(long tick, ShiftCommandKind kind, string callsign, double heading,
            double altitude, double speed, string fix, RunwayEnd runway = default, string beaconCode = null,
            TrackOwner? handoffPosition = null, FlightPlan plan = null)
        {
            Tick = tick;
            Kind = kind;
            Callsign = callsign;
            Heading = heading;
            Altitude = altitude;
            Speed = speed;
            Fix = fix;
            Runway = runway;
            BeaconCode = beaconCode;
            HandoffPosition = handoffPosition;
            Plan = plan;
        }

        internal static ShiftCommand ForSensorIntervals(long tick, double radarSeconds, double adsbSeconds) =>
            new ShiftCommand(tick, ShiftCommandKind.SensorIntervals, null, 0, 0, 0, null)
            {
                RadarInterval = radarSeconds, AdsbInterval = adsbSeconds
            };

        internal static ShiftCommand ForSensorOutage(long tick, SurveillanceSource source, int seconds) =>
            new ShiftCommand(tick, source == SurveillanceSource.Radar ? ShiftCommandKind.RadarOutage : ShiftCommandKind.AdsbOutage,
                null, 0, 0, 0, null) { OutageSeconds = seconds };

        internal static ShiftCommand ForLookAhead(long tick, int seconds) =>
            new ShiftCommand(tick, ShiftCommandKind.SeparationLookAhead, null, 0, 0, 0, null) { LookAheadSeconds = seconds };

        internal static ShiftCommand ForClearance(long tick, string callsign, double? heading, double? altitude, double? speed) =>
            new ShiftCommand(tick, ShiftCommandKind.AmendClearance, callsign, 0, 0, 0, null)
            { HeadingChange = heading, AltitudeChange = altitude, SpeedChange = speed };

        internal CommandResult Apply(Simulation model) => Kind switch
        {
            ShiftCommandKind.Vector => model.IssueVector(Callsign, Heading, Altitude, Speed),
            ShiftCommandKind.AmendClearance => model.AmendClearance(Callsign, HeadingChange, AltitudeChange, SpeedChange),
            ShiftCommandKind.Approach => model.ClearApproach(Callsign),
            ShiftCommandKind.Direct => model.ClearDirect(Callsign, Fix),
            ShiftCommandKind.GoAround => model.GoAround(Callsign),
            ShiftCommandKind.Takeoff => model.ClearTakeoff(Callsign),
            ShiftCommandKind.Handoff => model.HandOff(Callsign),
            ShiftCommandKind.ResumeDeparture => model.ResumeDepartureRoute(Callsign),
            ShiftCommandKind.RunwayChange => model.ChangeRunway(Runway),
            ShiftCommandKind.Hold => model.ClearHold(Callsign, Fix, Altitude),
            ShiftCommandKind.ReleaseHold => model.ReleaseHold(Callsign),
            ShiftCommandKind.BeaconCode => model.AssignBeaconCode(Callsign, BeaconCode),
            ShiftCommandKind.Ident => model.RequestIdent(Callsign),
            ShiftCommandKind.AcquireTrack => model.AcquireTrack(Callsign),
            ShiftCommandKind.OfferTrackHandoff => model.OfferTrackHandoff(Callsign, HandoffPosition ?? TrackOwner.Adjacent),
            ShiftCommandKind.AcceptTrackHandoff => model.AcceptTrackHandoff(Callsign),
            ShiftCommandKind.CancelTrackHandoff => model.CancelTrackHandoff(Callsign),
            ShiftCommandKind.ReceiveTrackHandoff => model.ReceiveTrackHandoff(Callsign),
            ShiftCommandKind.PointOutTrack => model.PointOutTrack(Callsign),
            ShiftCommandKind.TerminateTrack => model.TerminateTrack(Callsign),
            ShiftCommandKind.SaveFlightPlan => model.SaveFlightPlan(Callsign, Plan.Origin, Plan.Destination, Plan.Route,
                Plan.RequestedAltitude, Plan.Conditions),
            ShiftCommandKind.SensorIntervals => model.SetSurveillanceIntervals(RadarInterval, AdsbInterval),
            ShiftCommandKind.RadarOutage => model.SetSurveillanceOutage(SurveillanceSource.Radar, OutageSeconds),
            ShiftCommandKind.AdsbOutage => model.SetSurveillanceOutage(SurveillanceSource.Adsb, OutageSeconds),
            ShiftCommandKind.AcknowledgeRadarAlerts => model.AcknowledgeRadarAlerts(Callsign),
            ShiftCommandKind.SeparationLookAhead => ApplyLookAhead(model),
            _ => throw new FormatException("Unrecognized clearance in the saved shift.")
        };

        private CommandResult ApplyLookAhead(Simulation model)
        {
            model.LookAheadSeconds = LookAheadSeconds;
            return new CommandResult(true, "");
        }
    }

    [DataContract]
    public sealed class ShiftCheckpoint
    {
        [DataMember(IsRequired = true)] public int Seed { get; private set; }
        [DataMember(IsRequired = true)] public long Tick { get; private set; }
        [DataMember(IsRequired = true)] private ShiftCommand[] commands;
        [DataMember(EmitDefaultValue = false)] public double WindFromDegrees { get; private set; }
        [DataMember(EmitDefaultValue = false)] public double WindKnots { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int ClosureStartSeconds { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int ClosureDurationSeconds { get; private set; }
        [DataMember(EmitDefaultValue = false)] public ControllerPositions? StaffedPositions { get; private set; }

        internal ShiftCheckpoint(int seed, long tick, ShiftCommand[] commands, Wind wind, RunwayClosure closure,
            ControllerPositions positions)
        {
            Seed = seed;
            Tick = tick;
            this.commands = commands;
            WindFromDegrees = wind.FromDegrees;
            WindKnots = wind.Knots;
            ClosureStartSeconds = closure.StartSeconds;
            ClosureDurationSeconds = closure.DurationSeconds;
            StaffedPositions = positions == ControllerPositions.All ? (ControllerPositions?)null : positions;
        }

        internal void Validate()
        {
            if (Tick < 0 || Tick > 216000 || commands == null || commands.Length > 8192)
                throw new FormatException("The saved shift exceeds the supported checkpoint size.");
            if (!Navigation.IsFinite(WindFromDegrees) || WindFromDegrees < 0 || WindFromDegrees > 360 ||
                !Navigation.IsFinite(WindKnots) || WindKnots < 0 || WindKnots > Wind.MaximumKnots)
                throw new FormatException("The saved shift contains invalid wind.");
            if ((ClosureStartSeconds != 0 || ClosureDurationSeconds != 0) &&
                !RunwayClosure.IsValid(ClosureStartSeconds, ClosureDurationSeconds))
                throw new FormatException("The saved shift contains an invalid runway closure.");
            if (StaffedPositions.HasValue && !Simulation.ArePositionsValid(StaffedPositions.Value))
                throw new FormatException("The saved shift contains invalid controller positions.");
            long previous = 0;
            foreach (ShiftCommand command in commands)
            {
                if (command == null || command.Tick < previous || command.Tick > Tick ||
                    command.Kind is ShiftCommandKind.AcknowledgeRadarAlerts or ShiftCommandKind.SeparationLookAhead ||
                    (command.Kind == ShiftCommandKind.RunwayChange
                        ? !Enum.IsDefined(typeof(RunwayEnd), command.Runway)
                        : !command.IsSensorCommand && (string.IsNullOrWhiteSpace(command.Callsign) || command.Callsign.Length > 12)) ||
                    !Enum.IsDefined(typeof(ShiftCommandKind), command.Kind) ||
                    (command.Kind == ShiftCommandKind.SensorIntervals &&
                        (!Simulation.IsSurveillanceIntervalValid(command.RadarInterval) || !Simulation.IsSurveillanceIntervalValid(command.AdsbInterval))) ||
                    (command.Kind is ShiftCommandKind.RadarOutage or ShiftCommandKind.AdsbOutage &&
                        (command.OutageSeconds < 0 || command.OutageSeconds > Simulation.MaximumSensorOutageSeconds)) ||
                    (command.HandoffPosition.HasValue && (command.Kind != ShiftCommandKind.OfferTrackHandoff ||
                        !Simulation.IsHandoffPosition(command.HandoffPosition.Value))) ||
                    (command.Kind == ShiftCommandKind.BeaconCode && !Simulation.IsDiscreteBeaconCode(command.BeaconCode)) ||
                    ((command.Kind == ShiftCommandKind.SaveFlightPlan) != (command.Plan != null)) ||
                    !Navigation.IsFinite(command.Heading) || !Navigation.IsFinite(command.Altitude) ||
                    !Navigation.IsFinite(command.Speed))
                    throw new FormatException("The saved shift contains an invalid clearance.");
                previous = command.Tick;
            }
        }

        public Simulation Restore(ScenarioDefinition scenario, ShiftDifficulty difficulty)
        {
            Validate();
            // Checkpoints written before wind have both fields set to zero, preserving their calm replay.
            RunwayClosure closure = ClosureDurationSeconds == 0 ? default :
                new RunwayClosure(ClosureStartSeconds, ClosureDurationSeconds);
            Simulation model = scenario.CreateSimulation(Seed, difficulty, new Wind(WindFromDegrees, WindKnots), closure,
                StaffedPositions ?? ControllerPositions.All);
            model.LookAheadSeconds = 0;
            foreach (ShiftCommand command in commands)
            {
                AdvanceTo(model, command.Tick);
                CommandResult result = command.Apply(model);
                if (!result.Accepted)
                    throw new FormatException($"Saved {command.Kind} command could not be replayed. {result.Message}");
            }
            AdvanceTo(model, Tick);
            if (model.Finished) throw new FormatException("The saved shift has already ended.");
            model.LookAheadSeconds = Simulation.DefaultLookAheadSeconds;
            model.Paused = true;
            return model;
        }

        private static void AdvanceTo(Simulation model, long tick)
        {
            while (model.ElapsedTicks < tick && !model.Finished)
                model.Advance(Math.Min(tick - model.ElapsedTicks, 600) * Simulation.StepSeconds);
            if (model.ElapsedTicks != tick)
                throw new FormatException("The saved shift ended before its checkpoint.");
        }
    }

    [DataContract]
    public sealed class ShiftProgress
    {
        [DataMember(IsRequired = true)] public string ScenarioId { get; private set; }
        [DataMember(IsRequired = true)] public ShiftDifficulty Difficulty { get; private set; }
        [DataMember(IsRequired = true)] public int Completed { get; private set; }
        [DataMember(IsRequired = true)] public int CleanShifts { get; private set; }
        [DataMember(IsRequired = true)] public int BestScore { get; private set; }
        [DataMember(EmitDefaultValue = false)] public ShiftCheckpoint Checkpoint { get; set; }

        internal ShiftProgress(string scenarioId, ShiftDifficulty difficulty)
        {
            ScenarioId = scenarioId;
            Difficulty = difficulty;
        }

        public void RecordResult(Simulation model)
        {
            if (!model.Finished) throw new InvalidOperationException("The shift is still active.");
            if (Completed == 0 || model.Score > BestScore) BestScore = model.Score;
            Completed++;
            if (model.CleanShift) CleanShifts++;
            Checkpoint = null;
        }

        internal void Validate()
        {
            if (string.IsNullOrWhiteSpace(ScenarioId) || ScenarioId.Length > 40 ||
                !Enum.IsDefined(typeof(ShiftDifficulty), Difficulty) || Completed < 0 ||
                CleanShifts < 0 || CleanShifts > Completed)
                throw new FormatException("The save contains an invalid scenario record.");
            Checkpoint?.Validate();
        }
    }

    [DataContract]
    public sealed class ProgressDocument
    {
        internal const int CurrentVersion = 1;
        [DataMember(IsRequired = true)] internal int Version { get; private set; } = CurrentVersion;
        [DataMember(IsRequired = true)] private List<ShiftProgress> shifts = new List<ShiftProgress>();

        public ShiftProgress Find(string id, ShiftDifficulty difficulty) =>
            shifts.FirstOrDefault(record => record.ScenarioId == id && record.Difficulty == difficulty);

        public ShiftProgress GetOrCreate(string id, ShiftDifficulty difficulty)
        {
            ShiftProgress record = Find(id, difficulty);
            if (record == null)
            {
                record = new ShiftProgress(id, difficulty);
                shifts.Add(record);
            }
            return record;
        }

        internal void Validate()
        {
            if (shifts == null || shifts.Count > 64 || shifts.Any(shift => shift == null))
                throw new FormatException("The save has an invalid scenario list.");
            foreach (ShiftProgress shift in shifts) shift.Validate();
            if (shifts.Select(shift => (shift.ScenarioId, shift.Difficulty)).Distinct().Count() != shifts.Count)
                throw new FormatException("The save contains duplicate scenario records.");
        }
    }

    public sealed class ProgressFile
    {
        private const int MaxBytes = 8 * 1024 * 1024;
        private readonly string path;
        private bool recoveredBackup;
        public bool CanWrite { get; private set; } = true;
        public string LoadNotice { get; private set; }

        public ProgressFile(string path) => this.path = Path.GetFullPath(path);

        public ProgressDocument Load()
        {
            if (!File.Exists(path) && !File.Exists(path + ".bak")) return new ProgressDocument();
            try { return Read(path); }
            catch (NotSupportedException ex)
            {
                CanWrite = false;
                LoadNotice = ex.Message;
            }
            catch (Exception ex) when (IsSaveError(ex))
            {
                try
                {
                    ProgressDocument backup = Read(path + ".bak");
                    recoveredBackup = true;
                    LoadNotice = "Recovered progress from its backup.";
                    return backup;
                }
                catch (Exception backupError) when (IsSaveError(backupError) || backupError is NotSupportedException)
                {
                    CanWrite = false;
                    LoadNotice = "Saved progress could not be read. The files were kept for recovery.";
                }
            }
            return new ProgressDocument();
        }

        public void Save(ProgressDocument document)
        {
            if (!CanWrite) return;
            document.Validate();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    Serializer().WriteObject(output, document);
                    if (output.Length > MaxBytes) throw new FormatException("Progress exceeds the supported save size.");
                    output.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temporary, path, recoveredBackup ? null : path + ".bak");
                else File.Move(temporary, path);
                recoveredBackup = false;
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static ProgressDocument Read(string file)
        {
            using var input = File.OpenRead(file);
            if (input.Length > MaxBytes) throw new FormatException("Progress file is too large.");
            var document = (ProgressDocument)Serializer().ReadObject(input);
            if (document == null) throw new FormatException("Progress file is empty.");
            if (document.Version != ProgressDocument.CurrentVersion)
                throw new NotSupportedException($"Progress version {document.Version} is unsupported. The save was kept.");
            document.Validate();
            return document;
        }

        private static bool IsSaveError(Exception ex) =>
            ex is IOException || ex is UnauthorizedAccessException || ex is FormatException || ex is SerializationException;

        private static DataContractJsonSerializer Serializer() => new DataContractJsonSerializer(typeof(ProgressDocument));
    }
}
