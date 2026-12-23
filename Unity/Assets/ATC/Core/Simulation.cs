using System;
using System.Collections.Generic;
using System.Linq;

namespace ATC.Core
{
    public readonly struct CommandResult
    {
        public bool Accepted { get; }
        public string Message { get; }
        public bool BlockedByRunwayClosure { get; }

        public CommandResult(bool accepted, string message, bool blockedByRunwayClosure = false)
        {
            Accepted = accepted;
            Message = message;
            BlockedByRunwayClosure = blockedByRunwayClosure;
        }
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
    public enum RunwayStatus { Clear, Occupied, Spacing, Closed }

    public sealed partial class Simulation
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
        private readonly Dictionary<Aircraft, SeparationForecast> forecasts = new Dictionary<Aircraft, SeparationForecast>();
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
        private readonly long closureStartsAt, closureEndsAt;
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
        public FacilityProfile Profile { get; }
        public RunwayEnd ActiveRunway { get; private set; }
        public RunwayClosure Closure { get; }
        private bool RunwayClosed => IsClosureTick(ticks);
        public double? SecondsUntilRunwayClosure => ticks < closureStartsAt ? (closureStartsAt - ticks) * StepSeconds : (double?)null;
        public RunwayStatus ActiveRunwayStatus => GetRunwayStatus(ActiveRunway);
        public Aircraft ActiveRunwayOccupant => GetRunwayOccupant(ActiveRunway);
        public double ActiveRunwayStatusSecondsRemaining => GetRunwayStatusSecondsRemaining(ActiveRunway);

        public int LookAheadSeconds
        {
            get => lookAheadSeconds;
            set
            {
                if (value < 0 || value > MaximumLookAheadSeconds) throw new ArgumentOutOfRangeException(nameof(value));
                if (value == lookAheadSeconds) return;
                lookAheadSeconds = value;
                if (sessionCapture != null) sessionCapture.Command(ShiftCommand.ForLookAhead(ticks, value));
                DetectSeparation();
            }
        }

        private Simulation(Wind wind, RunwayClosure closure, FacilityProfile profile, ControllerPositions positions)
        {
            if (!ArePositionsValid(positions)) throw new ArgumentOutOfRangeException(nameof(positions));
            StaffedPositions = positions;
            Profile = profile;
            ActiveRunway = profile.DefaultRunway;
            Wind = wind;
            Closure = closure;
            closureStartsAt = ToTicks(closure.StartSeconds);
            closureEndsAt = ToTicks(closure.EndSeconds);
            Conflicts = conflicts.AsReadOnly();
            Warnings = warnings.AsReadOnly();
            Messages = messages.AsReadOnly();
        }

        public Simulation(IEnumerable<Aircraft> flights, Wind wind = default, RunwayClosure closure = default,
            ControllerPositions positions = ControllerPositions.All)
            : this(flights, wind, closure, FacilityProfile.BayField, positions)
        {
        }

        private Simulation(IEnumerable<Aircraft> flights, Wind wind, RunwayClosure closure, FacilityProfile profile,
            ControllerPositions positions)
            : this(wind, closure, profile, positions)
        {
            if (flights == null) throw new ArgumentNullException(nameof(flights));
            aircraft = flights.ToList();
            if (aircraft.Count == 0 || aircraft.Any(a => a == null) ||
                aircraft.Select(a => a.Callsign).Distinct(StringComparer.OrdinalIgnoreCase).Count() != aircraft.Count)
                throw new ArgumentException("Provide nonempty flights with unique callsigns.", nameof(flights));
            aircraftView = aircraft.AsReadOnly();
            DepartureCount = aircraft.Count(flight => flight.DepartureGate != null);
            foreach (Aircraft flight in aircraft)
            {
                AssignCombinedPosition(flight);
                flight.SetWind(Wind);
                flight.SetAirspace(Profile.Airspace);
                InitializeBeacon(flight);
                InitializeSurveillance(flight);
            }
            Log("Sector open. Select an aircraft and issue a clearance.");
            UpdateRunwayClosure();
            DetectSeparation();
        }

        internal Simulation(IEnumerable<ScheduledEntry> schedule, int advanceNoticeSeconds,
            IEnumerable<ScheduledEntry> departures, Wind wind, RunwayClosure closure, ControllerPositions positions)
            : this(wind, closure, FacilityProfile.BayField, positions)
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
            UpdateRunwayClosure();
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

        public static Simulation CoastalArrival(int? seed = null, ControllerPositions positions = ControllerPositions.All)
        {
            var random = new Random(seed ?? Guid.NewGuid().GetHashCode());
            double Between(double min, double max) => min + random.NextDouble() * (max - min);

            // Separate entry areas preserve room to plan and keep GULF21 close to north final.
            var model = new Simulation(new[]
            {
                new Aircraft("GULF21", new Position(Between(-1, 1), Between(16, 21)), 180, 4000, 200),
                new Aircraft("LONE42", new Position(Between(10, 18), Between(11, 19)), 225, 7000, 230,
                    owner: TrackOwner.Adjacent),
                new Aircraft("COAST7", new Position(Between(-24, -16), Between(0, 8)), 90, 6000, 210,
                    owner: TrackOwner.Departure, hasAdsb: false),
                new Aircraft("BAY315", new Position(Between(-16, -8), Between(19, 27)), 155, 9000, 240,
                    owner: TrackOwner.Unowned)
            }, positions: positions);
            if (model.IsPositionStaffed(TrackOwner.Adjacent)) model.OfferInboundHandoff(model.Find("LONE42"));
            if (model.IsPositionStaffed(TrackOwner.Departure)) model.OfferInboundHandoff(model.Find("COAST7"));
            return model;
        }

        public Aircraft Find(string callsign) => aircraft.FirstOrDefault(a =>
            string.Equals(a.Callsign, callsign, StringComparison.OrdinalIgnoreCase));

        public CommandResult AcquireTrack(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (flight?.IsActive != true) return Result(false, "Select an active track to acquire.");
            if (flight.OwnedByApproach) return Result(true, $"{flight.Callsign} is already owned by Approach.");
            if (flight.Owner != TrackOwner.Unowned) return OwnershipRejection(flight);
            flight.Owner = TrackOwner.Approach;
            flight.TrackTerminated = false;
            Record(ShiftCommandKind.AcquireTrack, flight);
            StateRevision++;
            return Result(true, $"{flight.Callsign}: track acquired by Approach.");
        }

        public bool CanTerminateTrack(Aircraft flight) => flight?.IsAirborne == true && flight.OwnedByApproach;

        public CommandResult TerminateTrack(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (!CanTerminateTrack(flight))
                return Result(false, "Select an airborne track owned by Approach to terminate.");
            flight.Owner = TrackOwner.Unowned;
            flight.TrackTerminated = true;
            ClearPointOut(flight);
            SetHandoff(flight, TrackHandoff.None);
            Record(ShiftCommandKind.TerminateTrack, flight);
            return Result(true, $"{flight.Callsign}: ownership dropped. Radar tracking continues.");
        }

        private static bool HasOtherOwner(Aircraft flight) => flight?.IsActive == true && !flight.OwnedByApproach;
        private CommandResult OwnershipRejection(Aircraft flight) => Result(false, flight.Owner == TrackOwner.Unowned
            ? $"Acquire {flight.Callsign} before issuing a clearance."
            : $"{flight.Callsign} is owned by {flight.Owner}.");

        public CommandResult IssueVector(string callsign, double heading, double altitude, double speed)
        {
            Aircraft flight = Find(callsign);
            if (HasOtherOwner(flight)) return OwnershipRejection(flight);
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

        public CommandResult AmendClearance(string callsign, double? heading, double? altitude, double? speed)
        {
            Aircraft flight = Find(callsign);
            if (HasOtherOwner(flight)) return OwnershipRejection(flight);
            if (flight?.CanVector != true) return Result(false, "Select an airborne aircraft clear of its initial departure climb.");
            if (!heading.HasValue && !altitude.HasValue && !speed.HasValue)
                return Result(false, "Change at least one assigned value.");
            if (heading.HasValue && (!Navigation.IsFinite(heading.Value) || heading.Value < 0 || heading.Value > 360) ||
                altitude.HasValue && (!Navigation.IsFinite(altitude.Value) || altitude.Value < 2000 || altitude.Value > 15000) ||
                speed.HasValue && (!Navigation.IsFinite(speed.Value) || speed.Value < 120 || speed.Value > 300))
                return Result(false, "Use heading 000-360, altitude 2000-15000 ft, airspeed 120-300 kt.");
            if (!heading.HasValue && flight.Status == FlightStatus.Approach)
                return Result(false, "Final guidance controls altitude and speed. Use Go Around before changing either.");
            if (!heading.HasValue && speed.HasValue && flight.Hold != null)
                return Result(false, "The published hold uses 170 kt. Release the hold before changing speed.");
            if (!heading.HasValue && flight.Hold != null && altitude < HoldingPattern.MinimumAltitudeFeet)
                return Result(false, $"Use at least {HoldingPattern.MinimumAltitudeFeet:0} ft in the published hold.");

            var instructions = new List<string>(3);
            if (heading.HasValue)
            {
                flight.Assign(heading.Value, altitude ?? flight.TargetAltitude, speed ?? flight.TargetSpeed);
                scheduledTouchdowns.Remove(flight);
                instructions.Add($"fly {flight.TargetHeading:000}");
            }
            else flight.AmendTargets(altitude, speed);
            if (altitude.HasValue) instructions.Add($"maintain {altitude:0} ft");
            if (speed.HasValue) instructions.Add($"speed {speed:0} kt");
            if (recordsCommands || sessionCapture != null)
                RecordCommand(ShiftCommand.ForClearance(ticks, flight.Callsign, heading, altitude, speed));
            DetectSeparation();
            return Result(true, $"{callsign}: {string.Join(", ", instructions)}.");
        }

        public CommandResult ChangeRunway(RunwayEnd runway)
        {
            if (!Profile.AllowsRunwayChanges) return Result(false, "The monitoring facility has a fixed runway configuration.");
            if (!Profile.Runways.Contains(runway))
                return Result(false, "Choose runway 18 or 36.");
            if (Finished) return Result(false, "The shift has ended.");
            if (RunwayClosed) return RejectClosedRunway();
            if (runway == ActiveRunway) return Result(false, $"Runway {runway.Designator()} is already active.");
            if (ActiveRunwayOccupant != null)
                return Result(false, $"Wait for {ActiveRunwayOccupant.Callsign} to clear the runway before switching.");
            if (aircraft.Any(flight => flight.Status == FlightStatus.Departure && !flight.InitialClimbComplete))
                return Result(false, "Wait for the departure to finish its initial climb before switching.");

            string previous = ActiveRunway.Designator();
            ActiveRunway = runway;
            int sentAround = 0;
            foreach (Aircraft flight in aircraft)
            {
                if (flight.Status == FlightStatus.HoldingShort) flight.SetHoldingRunway(runway);
                if (flight.Status != FlightStatus.Approach) continue;
                StartGoAround(flight, $"RWY {previous} closed for direction change");
                sentAround++;
            }
            if (recordsCommands || sessionCapture != null)
                RecordCommand(new ShiftCommand(ticks, ShiftCommandKind.RunwayChange, null, 0, 0, 0, null, runway));
            DetectSeparation();
            return Result(true, $"Runway {runway.Designator()} active." +
                (sentAround == 0 ? "" : $" Sent {sentAround} {(sentAround == 1 ? "arrival" : "arrivals")} around on the published missed approach."));
        }

        public CommandResult ClearApproach(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (HasOtherOwner(flight)) return OwnershipRejection(flight);
            if (flight == null || !flight.IsActive) return Result(false, "Select an active aircraft.");
            if (flight.DepartureGate != null) return Result(false, "Select an arrival for approach clearance.");
            if (RunwayClosed) return RejectClosedRunway();
            if (flight.Status == FlightStatus.Approach) return Result(false, "Approach already cleared.");
            if (flight.Hold != null) return Result(false, "Release the hold or issue a vector before clearing approach.");
            if (flight.Status == FlightStatus.GoAround)
                return Result(false, "Aircraft is on the missed approach route. Vector it back to final before clearing approach.");
            if (GetRunwayVerificationAlert(flight) is RunwayVerificationAlert alert)
                return Result(false, $"{callsign} lined up RWY {alert.AlignedRunway.Designator()}. Vector for RWY {alert.ExpectedRunway.Designator()}.");
            RunwayEnd end = ArrivalRunway(flight);
            string runway = end.Designator();
            double distance = end.DistanceToThreshold(flight.Position);
            if (distance < ApproachFix.InnerGateNm || distance > ApproachFix.OuterGateNm ||
                Math.Abs(end.LateralOffset(flight.Position)) > ApproachFix.GateHalfWidthNm ||
                Math.Abs(Navigation.HeadingDelta(flight.GroundTrack, end.Course())) > 25 || flight.Altitude > 4000 ||
                Math.Abs(flight.Altitude - distance * 300) > 900 || flight.Speed > 210)
                return Result(false, $"RWY{runway}: 4-12 NM on final, within 1.5 NM of centerline, track within 25° of {end.Course():000}°, airspeed <=210, altitude <=4000 and within 900 ft of 300 ft/NM.");
            int stepsToLanding = flight.PredictLandingStep(end);
            if (stepsToLanding == 0)
            {
                flight.ClearApproach(end);
                Record(ShiftCommandKind.Approach, flight);
                DetectSeparation();
                return Result(true, $"{callsign}: cleared approach runway {runway}. Approach may be unstable. Expect a go-around if it does not recover.");
            }
            long touchdown = ticks + stepsToLanding;
            if (IsClosureTick(touchdown))
                return Result(false, $"RWY {runway}: projected touchdown falls during the scheduled closure.", blockedByRunwayClosure: true);
            RunwayWindow window = LandingWindowFor(end);
            if (touchdown < window.ReadyAt)
            {
                string cause = window.LandingBlocker.DepartureGate == null ? "landed recently" : "is using the departure window";
                return Result(false, $"RWY{runway}: {window.LandingBlocker.Callsign} {cause}. Add {Math.Ceiling((window.ReadyAt - touchdown) * StepSeconds):0}s before touchdown.");
            }
            foreach (var slot in scheduledTouchdowns)
            {
                if (LandingWindowFor(slot.Key.AssignedRunway) == window && Math.Abs(touchdown - slot.Value) < LandingIntervalTicks)
                {
                    if (Facility == ApproachFacility.Converging && slot.Key.AssignedRunway != end)
                        return Result(false, $"RWY {runway}: {slot.Key.Callsign} on crossing RWY {slot.Key.AssignedRunway.Designator()}. Allow {MinimumLandingIntervalSeconds}s between touchdowns.");
                    return Result(false, $"RWY{runway}: projected touchdown too close to {slot.Key.Callsign}. Allow {MinimumLandingIntervalSeconds}s between landings.");
                }
            }
            scheduledTouchdowns.Add(flight, touchdown);
            flight.ClearApproach(end);
            Record(ShiftCommandKind.Approach, flight);
            DetectSeparation();
            return Result(true, $"{callsign}: cleared approach runway {runway}. Automatic final guidance active.");
        }

        public CommandResult GoAround(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (HasOtherOwner(flight)) return OwnershipRejection(flight);
            if (flight?.Status != FlightStatus.Approach)
                return Result(false, "Select an aircraft cleared for approach.");
            StartGoAround(flight, "controller instruction");
            Record(ShiftCommandKind.GoAround, flight);
            DetectSeparation();
            return new CommandResult(true, $"{flight.Callsign}: go around via {MissedRouteText(flight, ", ")}.");
        }

        public CommandResult ClearDirect(string callsign, string fixName)
        {
            Aircraft flight = Find(callsign);
            if (HasOtherOwner(flight)) return OwnershipRejection(flight);
            if (flight == null || !flight.IsActive) return Result(false, "Select an active aircraft.");
            if (flight.DepartureGate != null) return Result(false, "Arrival fixes are for inbound aircraft. Vector the departure or resume its exit route.");
            RunwayEnd runway = ArrivalRunway(flight);
            ApproachFix fix = Profile.ArrivalFixes(runway).FirstOrDefault(candidate =>
                string.Equals(candidate.Name, fixName, StringComparison.OrdinalIgnoreCase));
            if (fix == null) return Result(false, $"Select an arrival fix for runway {runway.Designator()}.");
            if (flight.DirectFix == fix) return Result(true, $"{flight.Callsign}: already cleared direct {fix.Name}.");
            flight.AssignDirect(fix);
            scheduledTouchdowns.Remove(flight);
            Record(ShiftCommandKind.Direct, flight, fix: fix.Name);
            DetectSeparation();
            return Result(true, $"{flight.Callsign}: cleared direct {fix.Name}.");
        }

        public CommandResult ClearHold(string callsign, string fixName, double altitude)
        {
            Aircraft flight = Find(callsign);
            if (HasOtherOwner(flight)) return OwnershipRejection(flight);
            if (flight?.IsAirborne != true || flight.DepartureGate != null)
                return Result(false, "Select an airborne arrival to issue a hold.");
            if (flight.Status == FlightStatus.Approach)
                return Result(false, "Send the aircraft around before assigning a hold.");
            HoldingPattern pattern = Profile.Map.Holds.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, fixName, StringComparison.OrdinalIgnoreCase));
            if (pattern == null) return Result(false, "Choose published hold ANCHR or BUOYS.");
            if (!Navigation.IsFinite(altitude) || altitude < HoldingPattern.MinimumAltitudeFeet ||
                altitude > HoldingPattern.MaximumAltitudeFeet)
                return Result(false, $"Use a hold altitude from {HoldingPattern.MinimumAltitudeFeet:0} to {HoldingPattern.MaximumAltitudeFeet:0} ft.");
            if (flight.Hold == pattern && flight.TargetAltitude == altitude)
                return new CommandResult(true, $"{flight.Callsign} already cleared to hold at {pattern.Name}.");

            flight.BeginHold(pattern, altitude);
            Record(ShiftCommandKind.Hold, flight, altitude: altitude, fix: pattern.Name);
            DetectSeparation();
            return Result(true, $"{flight.Callsign}: hold at {pattern.Name}, maintain {altitude:0} ft and {HoldingPattern.AirspeedKnots:0} kt.");
        }

        public CommandResult ReleaseHold(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (HasOtherOwner(flight)) return OwnershipRejection(flight);
            if (flight?.Hold == null) return Result(false, "Select an arrival cleared to hold.");
            string fix = flight.Hold.Name;
            flight.Assign(flight.Heading, flight.TargetAltitude, flight.TargetSpeed);
            Record(ShiftCommandKind.ReleaseHold, flight);
            DetectSeparation();
            return Result(true, $"{flight.Callsign}: released from {fix}. Maintain heading {flight.Heading:000}° and standby for vectors.");
        }

        public CommandResult ClearTakeoff(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (HasOtherOwner(flight)) return OwnershipRejection(flight);
            string runway = ActiveRunway.Designator();
            if (flight?.Status != FlightStatus.HoldingShort)
                return Result(false, $"Select a departure holding short of runway {runway}.");
            if (RunwayClosed) return RejectClosedRunway();
            if (ActiveRunwayStatus == RunwayStatus.Occupied)
                return Result(false, $"RWY{runway} occupied by {ActiveRunwayOccupant.Callsign}.");
            if (aircraft.Any(other => other.Status == FlightStatus.Departure &&
                other.AssignedRunway.DistanceToThreshold(other.Position) > -ExitGate.InitialClimbNm &&
                Math.Abs(other.AssignedRunway.LateralOffset(other.Position)) < HorizontalSeparationNm))
                return Result(false, "The initial departure corridor is occupied. Wait for the previous departure to clear it.");

            long vacatesAt = ticks + ToTicks(flight.Performance.TakeoffRollSeconds);
            if (ticks < closureStartsAt && vacatesAt > closureStartsAt)
                return Result(false, $"RWY {runway}: scheduled closure begins before the takeoff roll would finish.", blockedByRunwayClosure: true);
            long safeTouchdown = vacatesAt + ToTicks(TakeoffBufferSeconds);
            foreach (var slot in scheduledTouchdowns)
                if (slot.Value < safeTouchdown)
                    return Result(false, $"RWY{runway}: {slot.Key.Callsign} is due to land before the departure window closes.");
            if (aircraft.Any(other => other.Status == FlightStatus.Approach &&
                ActiveRunway.DistanceToThreshold(other.Position) <= ATC.Core.Aircraft.StabilityGateNm && !scheduledTouchdowns.ContainsKey(other)))
                return Result(false, $"RWY{runway}: wait for the aircraft on short final to go around.");

            RunwayWindow window = LandingWindowFor(ActiveRunway);
            window.Occupant = flight;
            window.VacatesAt = vacatesAt;
            if (safeTouchdown > window.ReadyAt)
            {
                window.ReadyAt = safeTouchdown;
                window.LandingBlocker = flight;
            }
            flight.BeginTakeoff(ActiveRunway);
            Record(ShiftCommandKind.Takeoff, flight);
            DetectSeparation();
            return Result(true, $"{flight.Callsign}: cleared for takeoff RWY{runway}, climb to {ExitGate.ClimbTargetFeet:0} ft, {flight.DepartureGate.Name}.");
        }

        public CommandResult ResumeDepartureRoute(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (HasOtherOwner(flight)) return OwnershipRejection(flight);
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
            if (HasOtherOwner(flight)) return OwnershipRejection(flight);
            if (flight?.Status != FlightStatus.Departure) return Result(false, "Select an airborne departure.");
            if (!CanHandOff(flight))
                return Result(false, $"{flight.DepartureGate.Name}: hand off within {ExitGate.HandoffRangeNm:0} NM, at or above " +
                    $"{ExitGate.HandoffMinimumFeet:0} ft, on course through the gate.");
            if (flight.Handoff == TrackHandoff.OutboundPending)
                return Result(false, $"Wait for {flight.HandoffPartner} to accept the pending handoff.");
            flight.Owner = IsPositionStaffed(TrackOwner.Adjacent) ? TrackOwner.Adjacent : TrackOwner.Unowned;
            CompleteDepartureHandoff(flight);
            Record(ShiftCommandKind.Handoff, flight);
            DetectSeparation();
            return Result(true, $"{flight.Callsign} handed off via {flight.DepartureGate.Name}. +{HandoffPoints}");
        }

        private void CompleteDepartureHandoff(Aircraft flight)
        {
            flight.HandOff();
            ClearPointOut(flight);
            flight.CompletionSeconds = ElapsedSeconds;
            HandedOff++;
            Score += HandoffPoints;
        }

        private static long ToTicks(int seconds) => (long)(seconds / StepSeconds);

        private bool IsClosureTick(long tick) => tick >= closureStartsAt && tick < closureEndsAt;

        private CommandResult RejectClosedRunway() =>
            Result(false, $"RWY {ActiveRunway.Designator()} closed.", blockedByRunwayClosure: true);

        private void UpdateRunwayClosure()
        {
            if (!Closure.Enabled) return;
            if (ticks == closureEndsAt)
            {
                Log("Runway reopened.");
                return;
            }
            if (ticks != closureStartsAt) return;

            Log($"Runway closed for {Closure.DurationSeconds}s. Both runway directions unavailable.");
            foreach (Aircraft flight in aircraft)
            {
                if (flight.Status == FlightStatus.Approach &&
                    (!scheduledTouchdowns.TryGetValue(flight, out long touchdown) || touchdown < closureEndsAt))
                    StartGoAround(flight, "runway closed");
            }
        }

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
                UpdateRunwayClosure();
                bool radarSweep = AdvanceSensor(radarSensor, SurveillanceSource.Radar);
                bool adsbUpdate = AdvanceSensor(adsbSensor, SurveillanceSource.Adsb);
                foreach (Aircraft flight in aircraft)
                {
                    bool active = flight.IsActive;
                    if (active) UpdateTrackHandoff(flight);
                    if (active && !flight.IsActive)
                    {
                        Log($"{flight.Callsign} handed off via {flight.DepartureGate.Name}. +{HandoffPoints}");
                        continue;
                    }
                    ReceiveBeaconReply(flight);
                    bool rolling = flight.Status == FlightStatus.TakingOff;
                    ApproachFix fix = flight.DirectFix;
                    bool wasGoingAround = flight.Status == FlightStatus.GoAround;
                    bool wasEstablishedInHold = flight.EstablishedInHold;
                    ApproachOutcome outcome = flight.Tick(StepSeconds, ticks);
                    if ((radarSweep || adsbUpdate) && flight.IsActive) UpdateSurveillance(flight, radarSweep, adsbUpdate);
                    if (!wasEstablishedInHold && flight.EstablishedInHold)
                        Log($"{flight.Callsign} established in the {flight.Hold.Name} hold.");
                    if (rolling && flight.Status == FlightStatus.Departure)
                        Log($"{flight.Callsign} airborne. Climbing for {flight.DepartureGate.Name}.");
                    if (outcome == ApproachOutcome.Touchdown)
                    {
                        scheduledTouchdowns.Remove(flight);
                        RunwayWindow window = LandingWindowFor(flight.AssignedRunway);
                        if (!RunwayClosed && ticks >= window.ReadyAt)
                        {
                            flight.Land();
                            ClearPointOut(flight);
                            SetHandoff(flight, TrackHandoff.None);
                            flight.CompletionSeconds = ElapsedSeconds;
                            window.Occupant = window.LandingBlocker = flight;
                            window.VacatesAt = ticks + OccupancyTicks;
                            window.ReadyAt = ticks + LandingIntervalTicks;
                            Landed++;
                            Score += LandingPoints;
                            Log($"{flight.Callsign} landed. RWY{flight.AssignedRunway.Designator()} occupied for {RunwayOccupancySeconds}s. +{LandingPoints}");
                        }
                        else
                        {
                            StartGoAround(flight, RunwayClosed ? "runway closed" : "runway unavailable");
                        }
                        continue;
                    }
                    if (outcome == ApproachOutcome.Unstable || outcome == ApproachOutcome.Missed)
                        StartGoAround(flight, outcome == ApproachOutcome.Unstable ? "unstable final" : "no safe touchdown");
                    if (wasGoingAround && flight.Status == FlightStatus.Controlled)
                    {
                        string heading = Facility == ApproachFacility.BayField
                            ? flight.AssignedRunway == RunwayEnd.Runway18 ? "north" : "south"
                            : $"{Navigation.Normalize(flight.AssignedRunway.Course() + 180):000}°";
                        Log($"{flight.Callsign} reached {flight.AssignedRunway.MissedFixes().Last().Name}. Heading {heading} and ready for vectors.");
                    }
                    else if (fix != null && flight.DirectFix == null && flight.IsActive)
                        Log($"{flight.Callsign} reached {fix.Name}. Holding {flight.Heading:000}°.");
                    if (flight.IsActive)
                    {
                        UpdatePointOut(flight);
                        continue;
                    }
                    if (!active) continue;
                    scheduledTouchdowns.Remove(flight);
                    flight.CompletionSeconds = ElapsedSeconds;
                    SetHandoff(flight, TrackHandoff.None);
                    ClearPointOut(flight);
                    if (flight.TransferredOutOfApproach)
                    {
                        if (flight.DepartureGate != null)
                        {
                            CompleteDepartureHandoff(flight);
                            Log($"{flight.Callsign} handed off via {flight.DepartureGate.Name}. +{HandoffPoints}");
                        }
                        else
                        {
                            flight.HandOff();
                            Log($"{flight.Callsign} left the sector under adjacent control.");
                        }
                        continue;
                    }
                    Exited++;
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
            Log($"{flight.Callsign} GO-AROUND: {reason}. {MissedRouteText(flight, " → ")}.");
            if (flight.Owner == TrackOwner.Tower) OfferInboundHandoff(flight);
        }

        private static string MissedRouteText(Aircraft flight, string separator) =>
            string.Join(separator, flight.AssignedRunway.MissedFixes().Select(fix => fix.Name));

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
                AssignCombinedPosition(entry.Flight);
                entry.Flight.SetAirspace(Profile.Airspace);
                InitializeBeacon(entry.Flight);
                InitializeSurveillance(entry.Flight);
                aircraft.Add(entry.Flight);
                pending.RemoveAt(i);
                Log($"{entry.Flight.Callsign} checked in via {entry.Gate} at {entry.Flight.Altitude:0} ft.");
                if (entry.Flight.Owner == TrackOwner.Adjacent) OfferInboundHandoff(entry.Flight);
            }
        }

        private void ProcessDepartures()
        {
            while (pendingDepartures.Count > 0 && pendingDepartures[0].AtSeconds <= ElapsedSeconds)
            {
                ScheduledEntry entry = pendingDepartures[0];
                pendingDepartures.RemoveAt(0);
                entry.Flight.CheckInSeconds = ElapsedSeconds;
                entry.Flight.SetAirspace(Profile.Airspace);
                entry.Flight.SetHoldingRunway(ActiveRunway);
                InitializeBeacon(entry.Flight);
                InitializeSurveillance(entry.Flight);
                aircraft.Add(entry.Flight);
                Log($"{entry.Flight.Callsign} holding short RWY{ActiveRunway.Designator()} for {entry.Gate}.");
            }
        }

        private void DetectSeparation()
        {
            StateRevision++;
            UpdateLowAltitudeAlerts();
            conflicts.Clear();
            warnings.Clear();
            currentConflicts.Clear();
            activeTrafficAlerts.Clear();
            warnedAircraft.Clear();
            breachedAircraft.Clear();
            projections.Clear();
            foreach (Aircraft flight in aircraft)
                if (flight.IsAirborne) projections.Add(new SeparationProjection(flight));
            UpdateTerrainAlerts();
            UpdateRunwayVerificationAlerts();
            UpdateApproachMonitors();
            double maximumClosingDistance = 2 * (300 + Wind.Knots) * lookAheadSeconds / 3600;
            for (int i = 0; i < projections.Count; i++)
            for (int j = i + 1; j < projections.Count; j++)
            {
                Aircraft a = projections[i].Flight, b = projections[j].Flight;
                double distance = a.Position.DistanceTo(b.Position);
                if (Math.Abs(a.Altitude - b.Altitude) >= VerticalSeparationFeet || distance >= HorizontalSeparationNm)
                {
                    if (lookAheadSeconds > 0 && distance < HorizontalSeparationNm + maximumClosingDistance &&
                        TryPredictSeparation(projections[i], projections[j], out double time))
                    {
                        warnings.Add(new SeparationWarning(a, b, time));
                        warnedAircraft.Add(a);
                        warnedAircraft.Add(b);
                        activeTrafficAlerts.Add((a, b, SeparationStatus.Warning));
                    }
                    continue;
                }
                conflicts.Add(new Conflict(a, b));
                breachedAircraft.Add(a);
                breachedAircraft.Add(b);
                activeTrafficAlerts.Add((a, b, SeparationStatus.Breach));
                var key = (a, b);
                currentConflicts.Add(key);
                if (previousConflicts.Contains(key)) continue;
                SeparationEvents++; Score -= SeparationPenalty;
                a.SeparationEvents++;
                b.SeparationEvents++;
                Log($"SEPARATION: {a.Callsign} / {b.Callsign}. -{SeparationPenalty}");
            }
            (previousConflicts, currentConflicts) = (currentConflicts, previousConflicts);
            UpdateAlertAcknowledgments();
        }

        private bool TryPredictSeparation(SeparationProjection first, SeparationProjection second, out double secondsToLoss)
        {
            SeparationForecast firstPath = first.NeedsForecast ? ForecastFor(first.Flight) : null;
            SeparationForecast secondPath = second.NeedsForecast ? ForecastFor(second.Flight) : null;
            return firstPath == null && secondPath == null
                ? first.TryPredict(second, lookAheadSeconds, out secondsToLoss)
                : first.TryPredictManeuver(second, lookAheadSeconds, firstPath, secondPath, out secondsToLoss);
        }

        private SeparationForecast ForecastFor(Aircraft flight)
        {
            if (!forecasts.TryGetValue(flight, out SeparationForecast forecast))
                forecasts.Add(flight, forecast = new SeparationForecast());
            forecast.Refresh(flight, Math.Max(lookAheadSeconds, TerrainLookAheadSeconds), StateRevision);
            return forecast;
        }

        private CommandResult Result(bool accepted, string message, bool blockedByRunwayClosure = false)
        {
            Log((accepted ? "" : "Unable: ") + message);
            return new CommandResult(accepted, message, blockedByRunwayClosure);
        }

        public ShiftCheckpoint CreateCheckpoint(int seed) =>
            new ShiftCheckpoint(seed, ticks, commands.ToArray(), Wind, Closure, StaffedPositions);

        private void Record(ShiftCommandKind kind, Aircraft flight, double heading = 0, double altitude = 0,
            double speed = 0, string fix = null, string beaconCode = null, TrackOwner? handoffPosition = null,
            FlightPlan plan = null)
        {
            if (recordsCommands || sessionCapture != null)
                RecordCommand(new ShiftCommand(ticks, kind, flight.Callsign, heading, altitude, speed, fix,
                    beaconCode: beaconCode, handoffPosition: handoffPosition, plan: plan));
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
