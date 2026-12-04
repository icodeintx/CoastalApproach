using System;
using System.Collections.Generic;
using System.Linq;

namespace ATC.Core
{
    public readonly struct CommandResult
    {
        public bool Accepted { get; }
        public string Message { get; }
        public CommandResult(bool accepted, string message) { Accepted = accepted; Message = message; }
    }

    public sealed class Conflict
    {
        public string First { get; }
        public string Second { get; }
        public double HorizontalNm { get; }
        public double VerticalFeet { get; }
        public Conflict(Aircraft first, Aircraft second)
        {
            First = first.Callsign; Second = second.Callsign;
            HorizontalNm = first.Position.DistanceTo(second.Position);
            VerticalFeet = Math.Abs(first.Altitude - second.Altitude);
        }
    }

    public readonly struct SeparationWarning
    {
        public string First { get; }
        public string Second { get; }
        public double SecondsToLoss { get; }

        internal SeparationWarning(Aircraft first, Aircraft second, double secondsToLoss)
        {
            First = first.Callsign;
            Second = second.Callsign;
            SecondsToLoss = secondsToLoss;
        }
    }

    public enum SeparationStatus { Clear, Warning, Breach }
    public enum RunwayStatus { Clear, Occupied, Spacing }

    public sealed class Simulation
    {
        public const double StepSeconds = 0.1;
        public const double SectorHalfWidthNm = 30;
        public const double HorizontalSeparationNm = 3;
        public const double VerticalSeparationFeet = 1000;
        public const int DefaultLookAheadSeconds = 90;
        public const int MaximumLookAheadSeconds = 180;
        public const int RunwayOccupancySeconds = 45;
        public const int MinimumLandingIntervalSeconds = 90;
        public const int LandingPoints = 100;
        public const int HandoffPoints = 100;
        public const int TakeoffBufferSeconds = 90;
        public const int ExitPenalty = 50;
        public const int SeparationPenalty = 25;
        private const int OccupancyTicks = (int)(RunwayOccupancySeconds / StepSeconds);
        private const int LandingIntervalTicks = (int)(MinimumLandingIntervalSeconds / StepSeconds);
        private readonly List<Aircraft> aircraft;
        private readonly IReadOnlyList<Aircraft> aircraftView;
        private readonly List<ScheduledEntry> pending = new List<ScheduledEntry>();
        private readonly List<ScheduledEntry> pendingDepartures = new List<ScheduledEntry>();
        private readonly int advanceNoticeSeconds;
        private readonly List<Conflict> conflicts = new List<Conflict>();
        private readonly List<SeparationWarning> warnings = new List<SeparationWarning>();
        private readonly List<SeparationProjection> projections = new List<SeparationProjection>();
        private readonly HashSet<Aircraft> warnedAircraft = new HashSet<Aircraft>();
        private readonly HashSet<Aircraft> breachedAircraft = new HashSet<Aircraft>();
        private readonly List<string> messages = new List<string>();
        private readonly List<ShiftCommand> commands = new List<ShiftCommand>();
        private readonly Dictionary<Aircraft, long> scheduledTouchdowns = new Dictionary<Aircraft, long>();
        private HashSet<(Aircraft, Aircraft)> previousConflicts = new HashSet<(Aircraft, Aircraft)>();
        private HashSet<(Aircraft, Aircraft)> currentConflicts = new HashSet<(Aircraft, Aircraft)>();
        private int lookAheadSeconds = DefaultLookAheadSeconds;
        private double accumulator;
        private long ticks;
        private bool paused;
        private readonly bool recordsCommands;
        private long runwayVacatesAt, runwayReadyAt;
        private Aircraft runwayOccupant, landingBlocker;
        public IReadOnlyList<Aircraft> Aircraft => aircraftView;
        public IReadOnlyList<Conflict> Conflicts { get; }
        public IReadOnlyList<SeparationWarning> Warnings { get; }
        public IReadOnlyList<string> Messages { get; }
        public Wind Wind { get; }
        public double ElapsedSeconds => ticks * StepSeconds;
        public long ElapsedTicks => ticks;
        public int RecordedCommandCount => commands.Count;
        public long StateRevision { get; private set; }
        public bool Paused
        {
            get => paused;
            set
            {
                if (paused == value) return;
                paused = value;
                StateRevision++;
            }
        }
        public int Score { get; private set; }
        public int Landed { get; private set; }
        public int HandedOff { get; private set; }
        public int Exited { get; private set; }
        public int SeparationEvents { get; private set; }
        public int GoArounds { get; private set; }
        public int ArrivalHolds { get; private set; }
        public int TotalFlights => aircraft.Count + pending.Count + pendingDepartures.Count;
        public int PendingArrivals => pending.Count;
        public int DepartureCount { get; }
        public int ArrivalCount => TotalFlights - DepartureCount;
        public int PendingDepartures => pendingDepartures.Count;
        public bool Finished => pending.Count == 0 && pendingDepartures.Count == 0 && aircraft.All(a => !a.IsActive);
        public bool CleanShift => Finished && Landed + HandedOff == TotalFlights && SeparationEvents == 0;
        public RunwayStatus Runway18Status => ticks < runwayVacatesAt ? RunwayStatus.Occupied :
            ticks < runwayReadyAt ? RunwayStatus.Spacing : RunwayStatus.Clear;
        public Aircraft Runway18Occupant => ticks < runwayVacatesAt ? runwayOccupant : null;
        public double Runway18StatusSecondsRemaining =>
            Math.Max(0, (ticks < runwayVacatesAt ? runwayVacatesAt : runwayReadyAt) - ticks) * StepSeconds;

        public int LookAheadSeconds
        {
            get => lookAheadSeconds;
            set
            {
                if (value < 0 || value > MaximumLookAheadSeconds) throw new ArgumentOutOfRangeException(nameof(value));
                if (value == lookAheadSeconds) return;
                lookAheadSeconds = value;
                DetectSeparation();
            }
        }

        private Simulation(Wind wind)
        {
            Wind = wind;
            Conflicts = conflicts.AsReadOnly();
            Warnings = warnings.AsReadOnly();
            Messages = messages.AsReadOnly();
        }

        public Simulation(IEnumerable<Aircraft> flights, Wind wind = default) : this(wind)
        {
            if (flights == null) throw new ArgumentNullException(nameof(flights));
            aircraft = flights.ToList();
            if (aircraft.Count == 0 || aircraft.Any(a => a == null) ||
                aircraft.Select(a => a.Callsign).Distinct(StringComparer.OrdinalIgnoreCase).Count() != aircraft.Count)
                throw new ArgumentException("Provide nonempty flights with unique callsigns.", nameof(flights));
            aircraftView = aircraft.AsReadOnly();
            foreach (Aircraft flight in aircraft) flight.SetWind(Wind);
            Log("Sector open. Select an aircraft and issue a clearance.");
            DetectSeparation();
        }

        internal Simulation(IEnumerable<ScheduledEntry> schedule, int advanceNoticeSeconds,
            IEnumerable<ScheduledEntry> departures, Wind wind) : this(wind)
        {
            recordsCommands = true;
            aircraft = new List<Aircraft>();
            aircraftView = aircraft.AsReadOnly();
            pending.AddRange(schedule);
            pendingDepartures.AddRange(departures);
            foreach (ScheduledEntry entry in pendingDepartures) entry.Flight.SetWind(Wind);
            DepartureCount = pendingDepartures.Count;
            this.advanceNoticeSeconds = advanceNoticeSeconds;
            Log("Sector open. Scheduled traffic will check in at its entry gate.");
            ProcessArrivals();
            ProcessDepartures();
            DetectSeparation();
        }

        public SeparationStatus GetSeparationStatus(Aircraft flight) =>
            breachedAircraft.Contains(flight) ? SeparationStatus.Breach :
            warnedAircraft.Contains(flight) ? SeparationStatus.Warning : SeparationStatus.Clear;

        public bool TryGetNextArrival(out ArrivalNotice notice)
        {
            notice = default;
            if (pending.Count == 0 || !pending[0].Announced) return false;
            notice = new ArrivalNotice(pending[0]);
            return true;
        }

        internal static bool IsInSector(Position position) => Math.Abs(position.East) <= SectorHalfWidthNm &&
            Math.Abs(position.North) <= SectorHalfWidthNm;

        public static Simulation CoastalArrival(int? seed = null)
        {
            var random = new Random(seed ?? Guid.NewGuid().GetHashCode());
            double Between(double min, double max) => min + random.NextDouble() * (max - min);

            // Separate entry areas preserve room to plan and keep GULF21 close to north final.
            return new Simulation(new[]
            {
                new Aircraft("GULF21", new Position(Between(-1, 1), Between(16, 21)), 180, 4000, 200),
                new Aircraft("LONE42", new Position(Between(10, 18), Between(11, 19)), 225, 7000, 230),
                new Aircraft("COAST7", new Position(Between(-24, -16), Between(0, 8)), 90, 6000, 210),
                new Aircraft("BAY315", new Position(Between(-16, -8), Between(19, 27)), 155, 9000, 240)
            });
        }

        public Aircraft Find(string callsign) => aircraft.FirstOrDefault(a =>
            string.Equals(a.Callsign, callsign, StringComparison.OrdinalIgnoreCase));

        public CommandResult IssueVector(string callsign, double heading, double altitude, double speed)
        {
            Aircraft flight = Find(callsign);
            if (flight?.CanVector != true) return Result(false, "Select an airborne aircraft clear of its initial departure climb.");
            if (!Navigation.IsFinite(heading) || heading < 0 || heading > 360 ||
                !Navigation.IsFinite(altitude) || altitude < 2000 || altitude > 15000 ||
                !Navigation.IsFinite(speed) || speed < 120 || speed > 300)
                return Result(false, "Use heading 000-360, altitude 2000-15000 ft, airspeed 120-300 kt.");
            flight.Assign(heading, altitude, speed);
            scheduledTouchdowns.Remove(flight);
            Record(ShiftCommandKind.Vector, flight, heading, altitude, speed);
            DetectSeparation();
            return Result(true, $"{callsign}: fly {flight.TargetHeading:000}, maintain {altitude:0} ft, {speed:0} kt.");
        }

        public CommandResult ClearApproach(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (flight == null || !flight.IsActive) return Result(false, "Select an active aircraft.");
            if (flight.DepartureGate != null) return Result(false, "Select an arrival for approach clearance.");
            if (flight.Status == FlightStatus.Approach) return Result(false, "Approach already cleared.");
            if (flight.Status == FlightStatus.GoAround)
                return Result(false, "Aircraft is on the missed approach route. Vector it back to final before clearing approach.");
            if (flight.Position.North < ApproachFix.InnerGateNm || flight.Position.North > ApproachFix.OuterGateNm ||
                Math.Abs(flight.Position.East) > ApproachFix.GateHalfWidthNm ||
                Math.Abs(Navigation.HeadingDelta(flight.GroundTrack, 180)) > 25 || flight.Altitude > 4000 ||
                Math.Abs(flight.Altitude - flight.Position.North * 300) > 900 || flight.Speed > 210)
                return Result(false, "RWY18: 4-12 NM north, within 1.5 NM of centerline, track 155-205, airspeed <=210, altitude <=4000 and within 900 ft of 300 ft/NM.");
            int stepsToLanding = flight.PredictLandingStep();
            if (stepsToLanding == 0)
            {
                flight.ClearApproach();
                Record(ShiftCommandKind.Approach, flight);
                DetectSeparation();
                return Result(true, $"{callsign}: cleared approach runway 18. Approach may be unstable. Expect a go-around if it does not recover.");
            }
            long touchdown = ticks + stepsToLanding;
            if (touchdown < runwayReadyAt)
            {
                string cause = landingBlocker.DepartureGate == null ? "landed recently" : "is using the departure window";
                return Result(false, $"RWY18: {landingBlocker.Callsign} {cause}. Add {Math.Ceiling((runwayReadyAt - touchdown) * StepSeconds):0}s before touchdown.");
            }
            foreach (var slot in scheduledTouchdowns)
            {
                if (Math.Abs(touchdown - slot.Value) < LandingIntervalTicks)
                    return Result(false, $"RWY18: projected touchdown too close to {slot.Key.Callsign}. Allow {MinimumLandingIntervalSeconds}s between landings.");
            }
            scheduledTouchdowns.Add(flight, touchdown);
            flight.ClearApproach();
            Record(ShiftCommandKind.Approach, flight);
            DetectSeparation();
            return Result(true, $"{callsign}: cleared approach runway 18. Automatic final guidance active.");
        }

        public CommandResult GoAround(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (flight?.Status != FlightStatus.Approach)
                return Result(false, "Select an aircraft cleared for approach.");
            StartGoAround(flight, "controller instruction");
            Record(ShiftCommandKind.GoAround, flight);
            DetectSeparation();
            return new CommandResult(true, $"{flight.Callsign}: go around via BAYMS, SHELF, and RELAY.");
        }

        public CommandResult ClearDirect(string callsign, string fixName)
        {
            Aircraft flight = Find(callsign);
            if (flight == null || !flight.IsActive) return Result(false, "Select an active aircraft.");
            if (flight.DepartureGate != null) return Result(false, "Arrival fixes are for inbound aircraft. Vector the departure or resume its exit route.");
            ApproachFix fix = ApproachFix.Runway18.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, fixName, StringComparison.OrdinalIgnoreCase));
            if (fix == null) return Result(false, "Select HARBX, DUNES, or INLET.");
            if (flight.DirectFix == fix) return Result(true, $"{flight.Callsign}: already cleared direct {fix.Name}.");
            flight.AssignDirect(fix);
            scheduledTouchdowns.Remove(flight);
            Record(ShiftCommandKind.Direct, flight, fix: fix.Name);
            DetectSeparation();
            return Result(true, $"{flight.Callsign}: cleared direct {fix.Name}.");
        }

        public CommandResult ClearTakeoff(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (flight?.Status != FlightStatus.HoldingShort)
                return Result(false, "Select a departure holding short of runway 18.");
            if (Runway18Status == RunwayStatus.Occupied)
                return Result(false, $"RWY18 occupied by {Runway18Occupant.Callsign}.");
            if (aircraft.Any(other => other.Status == FlightStatus.Departure && other.Position.North > -ExitGate.InitialClimbNm &&
                Math.Abs(other.Position.East) < HorizontalSeparationNm))
                return Result(false, "The initial departure corridor is occupied. Wait for the previous departure to clear it.");

            long vacatesAt = ticks + ToTicks(flight.Performance.TakeoffRollSeconds);
            long safeTouchdown = vacatesAt + ToTicks(TakeoffBufferSeconds);
            foreach (var slot in scheduledTouchdowns)
                if (slot.Value < safeTouchdown)
                    return Result(false, $"RWY18: {slot.Key.Callsign} is due to land before the departure window closes.");
            if (aircraft.Any(other => other.Status == FlightStatus.Approach &&
                other.Position.North <= ATC.Core.Aircraft.StabilityGateNm && !scheduledTouchdowns.ContainsKey(other)))
                return Result(false, "RWY18: wait for the aircraft on short final to go around.");

            runwayOccupant = flight;
            runwayVacatesAt = vacatesAt;
            if (safeTouchdown > runwayReadyAt)
            {
                runwayReadyAt = safeTouchdown;
                landingBlocker = flight;
            }
            flight.BeginTakeoff();
            Record(ShiftCommandKind.Takeoff, flight);
            DetectSeparation();
            return Result(true, $"{flight.Callsign}: cleared for takeoff RWY18, climb to {ExitGate.ClimbTargetFeet:0} ft, {flight.DepartureGate.Name}.");
        }

        public CommandResult ResumeDepartureRoute(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (flight?.Status != FlightStatus.Departure || !flight.CanVector)
                return Result(false, "Select a departure clear of the initial climb corridor.");
            flight.ResumeExitRoute();
            Record(ShiftCommandKind.ResumeDeparture, flight);
            DetectSeparation();
            return Result(true, $"{flight.Callsign}: resume route to {flight.DepartureGate.Name}.");
        }

        public bool CanHandOff(Aircraft flight)
        {
            if (flight?.Status != FlightStatus.Departure || flight.Altitude < ExitGate.HandoffMinimumFeet ||
                flight.Position.DistanceTo(flight.DepartureGate.Position) > ExitGate.HandoffRangeNm) return false;
            Position velocity = flight.GroundVelocity;
            if (velocity.North >= 0) return false;
            double distanceSouth = flight.DepartureGate.Position.North - flight.Position.North;
            double crossingEast = flight.Position.East + velocity.East * distanceSouth / velocity.North;
            return Math.Abs(crossingEast - flight.DepartureGate.Position.East) <= ExitGate.HandoffRangeNm;
        }

        public CommandResult HandOff(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (flight?.Status != FlightStatus.Departure) return Result(false, "Select an airborne departure.");
            if (!CanHandOff(flight))
                return Result(false, $"{flight.DepartureGate.Name}: hand off within {ExitGate.HandoffRangeNm:0} NM, at or above " +
                    $"{ExitGate.HandoffMinimumFeet:0} ft, on course through the gate.");
            flight.HandOff();
            flight.CompletionSeconds = ElapsedSeconds;
            HandedOff++;
            Score += HandoffPoints;
            Record(ShiftCommandKind.Handoff, flight);
            DetectSeparation();
            return Result(true, $"{flight.Callsign} handed off via {flight.DepartureGate.Name}. +{HandoffPoints}");
        }

        private static long ToTicks(int seconds) => (long)(seconds / StepSeconds);

        // dt is real elapsed time. Speed changes affect simulation time, never flight rates.
        public void Advance(double realSeconds, int timeScale = 1)
        {
            if (!Navigation.IsFinite(realSeconds) || realSeconds < 0 || realSeconds > 60)
                throw new ArgumentOutOfRangeException(nameof(realSeconds));
            if (timeScale != 1 && timeScale != 2 && timeScale != 4)
                throw new ArgumentOutOfRangeException(nameof(timeScale));
            if (Paused || Finished) return;
            accumulator += realSeconds * timeScale;
            while (accumulator + 1e-9 >= StepSeconds && !Finished)
            {
                accumulator = Math.Max(0, accumulator - StepSeconds);
                ticks++;
                foreach (Aircraft flight in aircraft)
                {
                    bool active = flight.IsActive;
                    bool rolling = flight.Status == FlightStatus.TakingOff;
                    ApproachFix fix = flight.DirectFix;
                    bool wasGoingAround = flight.Status == FlightStatus.GoAround;
                    ApproachOutcome outcome = flight.Tick(StepSeconds);
                    if (rolling && flight.Status == FlightStatus.Departure)
                        Log($"{flight.Callsign} airborne. Climbing for {flight.DepartureGate.Name}.");
                    if (outcome == ApproachOutcome.Touchdown)
                    {
                        scheduledTouchdowns.Remove(flight);
                        if (ticks >= runwayReadyAt)
                        {
                            flight.Land();
                            flight.CompletionSeconds = ElapsedSeconds;
                            runwayOccupant = landingBlocker = flight;
                            runwayVacatesAt = ticks + OccupancyTicks;
                            runwayReadyAt = ticks + LandingIntervalTicks;
                            Landed++;
                            Score += LandingPoints;
                            Log($"{flight.Callsign} landed. RWY18 occupied for {RunwayOccupancySeconds}s. +{LandingPoints}");
                        }
                        else
                        {
                            StartGoAround(flight, "runway unavailable");
                        }
                        continue;
                    }
                    if (outcome == ApproachOutcome.Unstable || outcome == ApproachOutcome.Missed)
                        StartGoAround(flight, outcome == ApproachOutcome.Unstable ? "unstable final" : "no safe touchdown");
                    if (wasGoingAround && flight.Status == FlightStatus.Controlled)
                        Log($"{flight.Callsign} reached RELAY. Heading north and ready for vectors.");
                    else if (fix != null && flight.DirectFix == null && flight.IsActive)
                        Log($"{flight.Callsign} reached {fix.Name}. Holding {flight.Heading:000}°.");
                    if (!active || flight.IsActive) continue;
                    scheduledTouchdowns.Remove(flight);
                    Exited++;
                    flight.CompletionSeconds = ElapsedSeconds;
                    Score -= ExitPenalty;
                    Log(flight.DepartureGate == null ? $"{flight.Callsign} left the sector. -{ExitPenalty}" :
                        $"{flight.Callsign} left without handoff at {flight.DepartureGate.Name}. -{ExitPenalty}");
                }
                ProcessArrivals();
                ProcessDepartures();
                DetectSeparation();
            }
        }

        private void StartGoAround(Aircraft flight, string reason)
        {
            scheduledTouchdowns.Remove(flight);
            flight.BeginGoAround();
            flight.GoArounds++;
            GoArounds++;
            Log($"{flight.Callsign} GO-AROUND: {reason}. BAYMS → SHELF → RELAY.");
        }

        private void ProcessArrivals()
        {
            double time = ElapsedSeconds;
            for (int i = 0; i < pending.Count;)
            {
                ScheduledEntry entry = pending[i];
                if (time < entry.AtSeconds - advanceNoticeSeconds) break;
                if (!entry.Announced)
                {
                    entry.Announced = true;
                    if (time < entry.AtSeconds)
                        Log($"Inbound {entry.Flight.Callsign} via {entry.Gate} at {FormatLogTime(entry.AtSeconds)}.");
                }
                if (time < entry.AtSeconds) { i++; continue; }
                if (aircraft.Any(flight => flight.IsAirborne &&
                    ScheduledEntry.ConflictsAtEntry(flight, flight.Position, entry.Flight)))
                {
                    if (!entry.Holding)
                    {
                        entry.Holding = true;
                        ArrivalHolds++;
                        Log($"{entry.Flight.Callsign} holding outside {entry.Gate} for separation.");
                    }
                    i++;
                    continue;
                }

                entry.Flight.CheckInSeconds = ElapsedSeconds;
                aircraft.Add(entry.Flight);
                pending.RemoveAt(i);
                Log($"{entry.Flight.Callsign} checked in via {entry.Gate} at {entry.Flight.Altitude:0} ft.");
            }
        }

        private void ProcessDepartures()
        {
            while (pendingDepartures.Count > 0 && pendingDepartures[0].AtSeconds <= ElapsedSeconds)
            {
                ScheduledEntry entry = pendingDepartures[0];
                pendingDepartures.RemoveAt(0);
                entry.Flight.CheckInSeconds = ElapsedSeconds;
                aircraft.Add(entry.Flight);
                Log($"{entry.Flight.Callsign} holding short RWY18 for {entry.Gate}.");
            }
        }

        private void DetectSeparation()
        {
            StateRevision++;
            conflicts.Clear();
            warnings.Clear();
            currentConflicts.Clear();
            warnedAircraft.Clear();
            breachedAircraft.Clear();
            projections.Clear();
            foreach (Aircraft flight in aircraft)
                if (flight.IsAirborne) projections.Add(new SeparationProjection(flight));
            for (int i = 0; i < projections.Count; i++)
            for (int j = i + 1; j < projections.Count; j++)
            {
                Aircraft a = projections[i].Flight, b = projections[j].Flight;
                if (Math.Abs(a.Altitude - b.Altitude) >= VerticalSeparationFeet ||
                    a.Position.DistanceTo(b.Position) >= HorizontalSeparationNm)
                {
                    if (lookAheadSeconds > 0 && projections[i].TryPredict(projections[j], lookAheadSeconds, out double time))
                    {
                        warnings.Add(new SeparationWarning(a, b, time));
                        warnedAircraft.Add(a);
                        warnedAircraft.Add(b);
                    }
                    continue;
                }
                conflicts.Add(new Conflict(a, b));
                breachedAircraft.Add(a);
                breachedAircraft.Add(b);
                var key = (a, b);
                currentConflicts.Add(key);
                if (previousConflicts.Contains(key)) continue;
                SeparationEvents++; Score -= SeparationPenalty;
                a.SeparationEvents++;
                b.SeparationEvents++;
                Log($"SEPARATION: {a.Callsign} / {b.Callsign}. -{SeparationPenalty}");
            }
            (previousConflicts, currentConflicts) = (currentConflicts, previousConflicts);
        }

        private CommandResult Result(bool accepted, string message)
        {
            Log((accepted ? "" : "Unable: ") + message);
            return new CommandResult(accepted, message);
        }

        public ShiftCheckpoint CreateCheckpoint(int seed) => new ShiftCheckpoint(seed, ticks, commands.ToArray(), Wind);

        private void Record(ShiftCommandKind kind, Aircraft flight, double heading = 0, double altitude = 0,
            double speed = 0, string fix = null)
        {
            if (recordsCommands)
                commands.Add(new ShiftCommand(ticks, kind, flight.Callsign, heading, altitude, speed, fix));
        }

        private void Log(string message)
        {
            messages.Insert(0, $"{FormatLogTime(ElapsedSeconds)}  {message}");
            if (messages.Count > 30) messages.RemoveAt(messages.Count - 1);
        }

        private static string FormatLogTime(double seconds)
        {
            var time = TimeSpan.FromSeconds(seconds);
            return $"{(int)time.TotalMinutes:00}:{time.Seconds:00}";
        }
    }
}
