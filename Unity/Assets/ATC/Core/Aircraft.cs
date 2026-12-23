using System;
using System.Collections.Generic;

namespace ATC.Core
{
    public enum FlightStatus { Controlled, Approach, Landed, Exited, GoAround, HoldingShort, TakingOff, Departure, HandedOff, Holding }
    public enum TrackOwner { Approach, Adjacent, Unowned, Tower, Departure }
    public enum TrackHandoff { None, InboundPending, OutboundPending, InboundAccepted, OutboundAccepted }
    public enum TrackPointOut { None, Pending, Acknowledged }
    internal enum ApproachOutcome { Continuing, Touchdown, Unstable, Missed }

    public sealed class Aircraft
    {
        private const double FixCaptureNm = 0.25;
        private const double FinalSpeedKnots = 140;
        private const double FinalTimeLimitSeconds = 600;
        internal const double StabilityGateNm = 2;
        private readonly List<Position> trail = new List<Position>();
        private readonly List<long> trailTicks = new List<long>();
        private int directTurn;
        private double finalElapsed;
        private double takeoffElapsed;
        private bool followsExitRoute;
        public int MissedApproachLeg { get; private set; } = -1;
        public RunwayEnd AssignedRunway { get; private set; } = RunwayEnd.Runway18;
        public string Callsign { get; }
        public AircraftPerformance Performance { get; }
        internal SectorBounds Airspace { get; private set; } = SectorBounds.Standard;
        public Position Position { get; private set; }
        public double Heading { get; private set; }
        public double Altitude { get; private set; }
        public double Speed { get; private set; }
        public double Airspeed => Speed;
        public double GroundTrack => Wind.IsCalm || Status is FlightStatus.HoldingShort or FlightStatus.TakingOff
            ? Heading : Navigation.Bearing(default, GroundVelocity);
        public double GroundSpeed => Wind.IsCalm || Status is FlightStatus.HoldingShort or FlightStatus.TakingOff
            ? Airspeed : GroundVelocity.DistanceTo(default);
        // East and north velocity components in knots.
        public Position GroundVelocity { get; private set; }
        public Wind Wind { get; private set; }
        public double TargetHeading { get; private set; }
        public double TargetAltitude { get; private set; }
        public double TargetSpeed { get; private set; }
        public ApproachFix DirectFix { get; private set; }
        public HoldingPattern Hold { get; private set; }
        public int HoldingLeg { get; private set; }
        public bool EstablishedInHold { get; private set; }
        public FlightStatus Status { get; private set; }
        public ExitGate DepartureGate { get; }
        public bool FollowsExitRoute => followsExitRoute;
        public bool InitialClimbComplete { get; private set; }
        public double CheckInSeconds { get; internal set; }
        public double CompletionSeconds { get; internal set; }
        public int GoArounds { get; internal set; }
        public int SeparationEvents { get; internal set; }
        public bool IsAirborne => Status == FlightStatus.Controlled || Status == FlightStatus.Approach ||
            Status == FlightStatus.GoAround || Status == FlightStatus.Departure || Status == FlightStatus.Holding;
        public bool IsActive => IsAirborne || Status == FlightStatus.HoldingShort || Status == FlightStatus.TakingOff;
        public bool CanVector => IsAirborne && (DepartureGate == null || InitialClimbComplete);
        public IReadOnlyList<Position> Trail { get; }
        public long LastTrailTick { get; private set; }
        public bool HasAdsb { get; }
        internal SurveillanceReport? RadarReport { get; set; }
        internal SurveillanceReport? AdsbReport { get; set; }
        public FlightPlan Plan { get; internal set; }
        public bool HasFlightPlan => Plan != null;
        public TrackOwner Owner { get; internal set; }
        public bool OwnedByApproach => Owner == TrackOwner.Approach;
        public bool TrackTerminated { get; internal set; }
        public TrackHandoff Handoff { get; internal set; }
        public TrackOwner? HandoffPartner { get; internal set; }
        internal long HandoffUpdateTick { get; set; }
        internal bool TransferredOutOfApproach { get; set; }
        public TrackPointOut PointOut { get; internal set; }
        internal long PointOutUpdateTick { get; set; }
        public string ObservedBeaconCode { get; internal set; } = "1200";
        public string AssignedBeaconCode { get; internal set; }
        public bool BeaconChangePending => BeaconReplyTick != 0;
        public bool FlightPlanMatched => HasFlightPlan && AssignedBeaconCode != null && AssignedBeaconCode == ObservedBeaconCode;
        internal long BeaconReplyTick { get; set; }
        internal long IdentUntilTick { get; set; }
        private double trailElapsed;

        public Aircraft(string callsign, Position position, double heading, double altitude, double speed,
            AircraftPerformance performance = null, bool hasFlightPlan = true, TrackOwner owner = TrackOwner.Approach,
            bool hasAdsb = true)
            : this(callsign, position, heading, altitude, speed, performance, null, hasFlightPlan, hasAdsb)
        {
            if (!Enum.IsDefined(typeof(TrackOwner), owner)) throw new ArgumentOutOfRangeException(nameof(owner));
            Owner = owner;
        }

        internal Aircraft(string callsign, ExitGate gate, AircraftPerformance performance)
            : this(callsign, new Position(-0.75, 0), 180, 0, 0, performance, gate, true, true)
        {
        }

        private Aircraft(string callsign, Position position, double heading, double altitude, double speed,
            AircraftPerformance performance, ExitGate gate, bool hasFlightPlan, bool hasAdsb)
        {
            if (string.IsNullOrWhiteSpace(callsign)) throw new ArgumentException("Callsign required.", nameof(callsign));
            if (!Navigation.IsFinite(position.East) || !Navigation.IsFinite(position.North) ||
                !Navigation.IsFinite(heading) || !Navigation.IsFinite(altitude) || !Navigation.IsFinite(speed) ||
                altitude < 0 || altitude > 15000 || (gate == null && (speed < 120 || speed > 300)))
                throw new ArgumentOutOfRangeException(nameof(position), "Invalid initial aircraft state.");
            Callsign = callsign; Position = position;
            Performance = performance ?? AircraftPerformance.Medium;
            Plan = hasFlightPlan ? FlightPlan.FiledWithoutDetails : null;
            HasAdsb = hasAdsb;
            DepartureGate = gate;
            Heading = TargetHeading = Navigation.Normalize(heading);
            Altitude = TargetAltitude = altitude;
            Speed = TargetSpeed = speed;
            Status = gate == null ? FlightStatus.Controlled : FlightStatus.HoldingShort;
            SetWind(default);
            trail.Add(position);
            Trail = trail.AsReadOnly();
        }

        internal void SetWind(Wind wind)
        {
            Wind = wind;
            GroundVelocity = IsAirborne ? Wind.GroundVelocity(Heading, Airspeed) :
                default(Wind).GroundVelocity(Heading, Airspeed);
        }

        internal void Assign(double heading, double altitude, double speed)
        {
            TargetHeading = Navigation.Normalize(heading);
            TargetAltitude = altitude; TargetSpeed = speed;
            DirectFix = null;
            Hold = null;
            HoldingLeg = 0;
            EstablishedInHold = false;
            MissedApproachLeg = -1;
            directTurn = 0;
            followsExitRoute = false;
            Status = DepartureGate == null ? FlightStatus.Controlled : FlightStatus.Departure;
        }

        internal void AmendTargets(double? altitude, double? speed)
        {
            TargetAltitude = altitude ?? TargetAltitude;
            TargetSpeed = speed ?? TargetSpeed;
        }

        internal void BeginTakeoff(RunwayEnd runway)
        {
            AssignedRunway = runway;
            Position = runway.Threshold();
            Heading = TargetHeading = runway.Course();
            TargetSpeed = Performance.LiftoffKnots;
            Status = FlightStatus.TakingOff;
        }

        internal void SetHoldingRunway(RunwayEnd runway)
        {
            if (AssignedRunway == runway) return;
            AssignedRunway = runway;
            Position = runway.AtDistance(0, -0.75);
            Heading = TargetHeading = runway.Course();
            trail.Clear();
            trail.Add(Position);
            trailTicks.Add(0);
        }

        internal void ResumeExitRoute()
        {
            TargetHeading = HeadingTo(DepartureGate.Position);
            TargetAltitude = Math.Max(Altitude, ExitGate.ClimbTargetFeet);
            TargetSpeed = ExitGate.DepartureSpeedKnots;
            followsExitRoute = true;
        }

        internal void HandOff() => Status = FlightStatus.HandedOff;

        internal void AssignDirect(ApproachFix fix)
        {
            Assign(Heading, Status == FlightStatus.Approach ? Altitude : TargetAltitude,
                Status == FlightStatus.Approach ? Speed : TargetSpeed);
            GuideToFix(fix);
        }

        internal void BeginHold(HoldingPattern pattern, double altitude)
        {
            if (Hold == pattern)
            {
                TargetAltitude = altitude;
                return;
            }
            Assign(Heading, altitude, HoldingPattern.AirspeedKnots);
            Status = FlightStatus.Holding;
            Hold = pattern;
            GuideTo(pattern.Fix);
        }

        internal void BeginGoAround()
        {
            Assign(AssignedRunway.Course(), Math.Max(3000, Altitude), 180);
            Status = FlightStatus.GoAround;
            MissedApproachLeg = 0;
            GuideToFix(AssignedRunway.MissedFixes()[0]);
        }

        private void GuideToFix(ApproachFix fix)
        {
            DirectFix = fix;
            GuideTo(fix.Position);
        }

        private void GuideTo(Position waypoint)
        {
            TargetHeading = HeadingTo(waypoint);

            // Estimate the shorter turn in the air mass, translated by wind during the turn.
            double headingChange = Navigation.HeadingDelta(Heading, TargetHeading);
            int shortTurn = Math.Sign(headingChange);
            double maxSpeed = Math.Max(Speed, TargetSpeed);
            double secondsPerRadian = 180 / (Math.PI * Performance.TurnDegreesPerSecond);
            Position center = Navigation.Advance(Position, Heading + shortTurn * 90, maxSpeed, secondsPerRadian);
            if (!Wind.IsCalm) center = Wind.Drift(center, Math.Abs(headingChange) / Performance.TurnDegreesPerSecond);
            double radius = maxSpeed * secondsPerRadian / 3600;
            directTurn = center.DistanceTo(waypoint) < radius ? -shortTurn : 0;
        }

        private double HeadingTo(Position waypoint) =>
            Wind.HeadingForTrack(Navigation.Bearing(Position, waypoint), Airspeed);

        internal void ClearApproach(RunwayEnd runway)
        {
            AssignedRunway = runway;
            DirectFix = null;
            directTurn = 0;
            finalElapsed = 0;
            Status = FlightStatus.Approach;
        }

        internal void AssignArrivalRunway(RunwayEnd runway) => AssignedRunway = runway;
        internal void SetAirspace(SectorBounds airspace) => Airspace = airspace;

        internal void Land() => Status = FlightStatus.Landed;

        internal int PredictLandingStep(RunwayEnd runway)
        {
            var motion = new Motion(this);
            const int maximumSteps = (int)(FinalTimeLimitSeconds / Simulation.StepSeconds);
            for (int step = 1; step <= maximumSteps; step++)
            {
                Position previousPosition = motion.Position;
                AdvanceOnFinal(ref motion, runway, Simulation.StepSeconds);
                ApproachOutcome outcome = AssessFinal(previousPosition, motion, runway);
                if (outcome != ApproachOutcome.Continuing)
                    return outcome == ApproachOutcome.Touchdown ? step : 0;
                if (!Airspace.Contains(motion.Position)) return 0;
            }
            return 0;
        }

        internal ApproachOutcome Tick(double seconds, long tick) => AdvanceFlight(seconds, tick);

        internal bool NeedsManeuverForecast => Status == FlightStatus.Approach
            ? Math.Abs(AssignedRunway.LateralOffset(Position)) > 0.05 || Math.Abs(Navigation.HeadingDelta(GroundTrack, AssignedRunway.Course())) > 0.2 ||
                Math.Abs(Airspeed - FinalSpeedKnots) > 0.01 || GroundSpeed > 160
            : DirectFix != null || Hold != null || followsExitRoute ||
                Math.Abs(Navigation.HeadingDelta(Heading, TargetHeading)) > 0.01 || Math.Abs(Speed - TargetSpeed) > 0.01;

        internal double WriteSeparationForecast(SeparationSample[] samples, int horizon)
        {
            // Only motion and clearance state advance on the preview. The real track history is shared and read-only here.
            var preview = (Aircraft)MemberwiseClone();
            samples[0] = new SeparationSample(preview.Position, preview.Altitude);
            for (int second = 1; second <= horizon; second++)
            {
                Position previous = preview.Position;
                ApproachOutcome outcome = preview.AdvanceFlight(1, null);
                samples[second] = new SeparationSample(preview.Position, preview.Altitude);
                if (preview.Status == FlightStatus.Exited)
                    return second - 1 + Airspace.SecondsToExit(previous, preview.Position.East - previous.East,
                        preview.Position.North - previous.North);
                if (outcome == ApproachOutcome.Touchdown)
                {
                    double before = preview.AssignedRunway.DistanceToThreshold(previous);
                    double after = preview.AssignedRunway.DistanceToThreshold(preview.Position);
                    return second - 1 + before / (before - after);
                }
                if (outcome == ApproachOutcome.Unstable || outcome == ApproachOutcome.Missed)
                    preview.BeginGoAround();
            }
            return horizon;
        }

        private ApproachOutcome AdvanceFlight(double seconds, long? historyTick)
        {
            if (!IsActive || Status == FlightStatus.HoldingShort) return ApproachOutcome.Continuing;
            if (Status == FlightStatus.TakingOff)
            {
                takeoffElapsed = Math.Min(Performance.TakeoffRollSeconds, takeoffElapsed + seconds);
                Speed = Performance.LiftoffKnots * takeoffElapsed / Performance.TakeoffRollSeconds;
                Position = AssignedRunway.AtDistance(-Speed * takeoffElapsed / 7200);
                GroundVelocity = default(Wind).GroundVelocity(Heading, Speed);
                if (takeoffElapsed + 1e-8 >= Performance.TakeoffRollSeconds)
                {
                    Status = FlightStatus.Departure;
                    TargetAltitude = ExitGate.ClimbTargetFeet;
                    TargetSpeed = ExitGate.DepartureSpeedKnots;
                    followsExitRoute = true;
                    GroundVelocity = Wind.GroundVelocity(Heading, Airspeed);
                }
                return ApproachOutcome.Continuing;
            }
            var motion = new Motion(this);
            Position previousPosition = Position;
            CaptureRouteWaypoint();
            if (Status == FlightStatus.Approach)
            {
                finalElapsed += seconds;
                (TargetHeading, TargetAltitude) = AdvanceOnFinal(ref motion, AssignedRunway, seconds);
                TargetSpeed = FinalSpeedKnots;
            }
            else
            {
                if (DepartureGate != null && AssignedRunway.DistanceToThreshold(Position) <= -ExitGate.InitialClimbNm)
                    InitialClimbComplete = true;
                if (followsExitRoute)
                    TargetHeading = InitialClimbComplete ? HeadingTo(DepartureGate.Position) :
                        Wind.HeadingForTrack(AssignedRunway.Course(), Airspeed);
                Position? waypoint = Hold != null ? Hold.Waypoints[HoldingLeg] : DirectFix?.Position;
                if (waypoint.HasValue)
                {
                    TargetHeading = HeadingTo(waypoint.Value);
                    if (Math.Abs(Navigation.HeadingDelta(Heading, TargetHeading)) <= 1)
                        directTurn = 0;
                }
                AdvanceMotion(ref motion, TargetHeading, TargetAltitude, TargetSpeed, directTurn, seconds);
            }
            Position = motion.Position;
            Heading = motion.Heading;
            Altitude = motion.Altitude;
            Speed = motion.Speed;
            GroundVelocity = motion.GroundVelocity;
            CaptureRouteWaypoint();
            if (historyTick.HasValue)
            {
                trailElapsed += seconds;
                if (trailElapsed >= 5)
                {
                    trailElapsed -= 5; trail.Add(Position);
                    trailTicks.Add(historyTick.Value);
                    LastTrailTick = historyTick.Value;
                    if (trail.Count > 12)
                    {
                        trail.RemoveAt(0);
                        trailTicks.RemoveAt(0);
                    }
                }
            }
            if (!Airspace.Contains(Position))
            {
                Status = FlightStatus.Exited;
                DirectFix = null;
                MissedApproachLeg = -1;
                Hold = null;
                EstablishedInHold = false;
            }
            if (Status != FlightStatus.Approach) return ApproachOutcome.Continuing;
            ApproachOutcome outcome = AssessFinal(previousPosition, motion, AssignedRunway);
            return outcome == ApproachOutcome.Continuing && finalElapsed + 1e-8 >= FinalTimeLimitSeconds
                ? ApproachOutcome.Missed : outcome;
        }

        public int LatestTrailIndexAt(long tick)
        {
            for (int i = trailTicks.Count - 1; i >= 0; i--)
                if (trailTicks[i] <= tick) return i;
            return -1;
        }

        private (double Heading, double Altitude) AdvanceOnFinal(ref Motion motion, RunwayEnd runway, double seconds)
        {
            double distance = runway.DistanceToThreshold(motion.Position);
            double track = Navigation.Bearing(motion.Position, runway.AtDistance(distance - 1.5));
            double nextAirspeed = Navigation.MoveTowards(motion.Speed, FinalSpeedKnots, Performance.AccelerationKnotsPerSecond * seconds);
            double heading = Wind.HeadingForTrack(track, nextAirspeed);
            double altitude = Math.Max(0, distance * 300);
            AdvanceMotion(ref motion, heading, altitude, FinalSpeedKnots, 0, seconds);
            return (heading, altitude);
        }

        private void AdvanceMotion(ref Motion motion, double heading, double altitude, double speed, int forcedTurn, double seconds)
        {
            double turn = Navigation.HeadingDelta(motion.Heading, heading);
            double turnStep = Performance.TurnDegreesPerSecond * seconds;
            motion.Heading = Navigation.Normalize(motion.Heading + (forcedTurn == 0
                ? Math.Max(-turnStep, Math.Min(turnStep, turn))
                : forcedTurn * turnStep));
            double climbRate = DepartureGate == null ? Performance.ClimbFeetPerMinute : Performance.DepartureClimbFeetPerMinute;
            double verticalRate = altitude >= motion.Altitude ? climbRate : Performance.DescentFeetPerMinute;
            motion.Altitude = Navigation.MoveTowards(motion.Altitude, altitude, verticalRate / 60 * seconds);
            motion.Speed = Navigation.MoveTowards(motion.Speed, speed, Performance.AccelerationKnotsPerSecond * seconds);
            motion.GroundVelocity = Wind.GroundVelocity(motion.Heading, motion.Speed);
            motion.Position = Wind.IsCalm ? Navigation.Advance(motion.Position, motion.Heading, motion.Speed, seconds) :
                Navigation.AdvanceWithVelocity(motion.Position, motion.GroundVelocity, seconds);
        }

        private ApproachOutcome AssessFinal(Position previousPosition, Motion motion, RunwayEnd runway)
        {
            double lateral = Math.Abs(runway.LateralOffset(motion.Position));
            double track = Wind.IsCalm ? motion.Heading : Navigation.Bearing(default, motion.GroundVelocity);
            double groundSpeed = Wind.IsCalm ? motion.Speed : motion.GroundVelocity.DistanceTo(default);
            double alignment = Math.Abs(Navigation.HeadingDelta(track, runway.Course()));
            double distance = runway.DistanceToThreshold(motion.Position);
            if (distance <= 0)
            {
                return runway.DistanceToThreshold(previousPosition) > 0 && lateral <= 0.3 && alignment <= 15 &&
                    motion.Altitude <= 200 && motion.Speed <= 160 && groundSpeed <= 160 ? ApproachOutcome.Touchdown : ApproachOutcome.Missed;
            }
            if (distance <= StabilityGateNm && (lateral > 0.35 || alignment > 15 || motion.Speed > 165 || groundSpeed > 165 ||
                Math.Abs(motion.Altitude - distance * 300) > 200))
                return ApproachOutcome.Unstable;
            return ApproachOutcome.Continuing;
        }

        private struct Motion
        {
            public Position Position;
            public Position GroundVelocity;
            public double Heading, Altitude, Speed;

            public Motion(Aircraft flight)
            {
                Position = flight.Position;
                GroundVelocity = flight.GroundVelocity;
                Heading = flight.Heading;
                Altitude = flight.Altitude;
                Speed = flight.Speed;
            }
        }

        private void CaptureRouteWaypoint()
        {
            if (Hold != null)
            {
                if (Position.DistanceTo(Hold.Waypoints[HoldingLeg]) > FixCaptureNm) return;
                EstablishedInHold = true;
                HoldingLeg = (HoldingLeg + 1) % Hold.Waypoints.Count;
                GuideTo(Hold.Waypoints[HoldingLeg]);
                return;
            }
            if (DirectFix == null || Position.DistanceTo(DirectFix.Position) > FixCaptureNm) return;
            if (Status == FlightStatus.GoAround)
            {
                int nextLeg = MissedApproachLeg + 1;
                IReadOnlyList<ApproachFix> route = AssignedRunway.MissedFixes();
                if (nextLeg < route.Count)
                {
                    MissedApproachLeg = nextLeg;
                    GuideToFix(route[nextLeg]);
                }
                else Assign(Wind.HeadingForTrack(Navigation.Normalize(AssignedRunway.Course() + 180), TargetSpeed), TargetAltitude, TargetSpeed);
                return;
            }
            DirectFix = null;
            directTurn = 0;
            TargetHeading = Heading;
        }
    }
}
