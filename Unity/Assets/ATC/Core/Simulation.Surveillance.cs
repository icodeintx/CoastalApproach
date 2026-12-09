using System;

namespace ATC.Core
{
    public enum SurveillanceMode { Fused, Radar, Adsb }
    public enum SurveillanceSource { Radar, Adsb }
    public enum SurveillanceTrackState { Live, Coasting, LastKnown }
    public enum SurveillanceCoverage { Full, RadarOnly, AdsbOnly, NoLiveSources }

    public readonly struct SurveillanceTrack
    {
        public SurveillanceReport Report { get; }
        public SurveillanceTrackState State { get; }
        public Position Position { get; }
        public double CoastSecondsRemaining { get; }

        internal SurveillanceTrack(SurveillanceReport report, SurveillanceTrackState state, Position position,
            double coastSecondsRemaining = 0)
        {
            Report = report;
            State = state;
            Position = position;
            CoastSecondsRemaining = coastSecondsRemaining;
        }
    }

    public readonly struct SurveillanceStatus
    {
        public double IntervalSeconds { get; }
        public double RemainingOutageSeconds { get; }
        public bool Online => RemainingOutageSeconds == 0;

        internal SurveillanceStatus(double intervalSeconds, double remainingOutageSeconds)
        {
            IntervalSeconds = intervalSeconds;
            RemainingOutageSeconds = remainingOutageSeconds;
        }
    }

    public readonly struct SurveillanceReport
    {
        public SurveillanceSource Source { get; }
        public long Tick { get; }
        public Position Position { get; }
        public double Altitude { get; }
        public double GroundTrack { get; }
        public double GroundSpeed { get; }
        public Position GroundVelocity { get; }

        internal SurveillanceReport(SurveillanceSource source, long tick, Aircraft flight)
        {
            Source = source;
            Tick = tick;
            Position = source == SurveillanceSource.Radar
                ? new Position(RadarCoordinate(flight.Position.East), RadarCoordinate(flight.Position.North))
                : flight.Position;
            Altitude = flight.Altitude;
            GroundTrack = flight.GroundTrack;
            GroundSpeed = flight.GroundSpeed;
            GroundVelocity = flight.GroundVelocity;
        }

        internal SurveillanceReport(SurveillanceSource source, long tick, Position position, double altitude,
            double groundTrack, double groundSpeed, Position groundVelocity)
        {
            Source = source;
            Tick = tick;
            Position = position;
            Altitude = altitude;
            GroundTrack = groundTrack;
            GroundSpeed = groundSpeed;
            GroundVelocity = groundVelocity;
        }

        private static double RadarCoordinate(double miles) => Math.Round(miles * 20) / 20;
    }

    public sealed partial class Simulation
    {
        public const double RadarSweepSeconds = 4.8;
        public const double AdsbUpdateSeconds = 1;
        public const int MaximumSensorOutageSeconds = 300;
        public const int MaximumTrackCoastSeconds = 15;
        private readonly SensorSchedule radarSensor = new SensorSchedule(RadarSweepSeconds);
        private readonly SensorSchedule adsbSensor = new SensorSchedule(AdsbUpdateSeconds);

        public SurveillanceCoverage Coverage => (radarSensor.OutageEnds == 0, adsbSensor.OutageEnds == 0) switch
        {
            (true, true) => SurveillanceCoverage.Full,
            (true, false) => SurveillanceCoverage.RadarOnly,
            (false, true) => SurveillanceCoverage.AdsbOnly,
            _ => SurveillanceCoverage.NoLiveSources
        };

        public SurveillanceReport? GetSurveillanceReport(Aircraft flight, SurveillanceMode mode)
        {
            if (flight?.IsActive != true) return null;
            SurveillanceReport? radar = radarSensor.OutageEnds == 0 ? flight.RadarReport : null;
            SurveillanceReport? adsb = adsbSensor.OutageEnds == 0 ? flight.AdsbReport : null;
            return mode switch
            {
                SurveillanceMode.Radar => radar,
                SurveillanceMode.Adsb => adsb,
                SurveillanceMode.Fused => Newest(radar, adsb),
                _ => throw new ArgumentOutOfRangeException(nameof(mode))
            };
        }

        public SurveillanceReport? GetLastSurveillanceReport(Aircraft flight) =>
            flight?.IsActive == true ? Newest(flight.RadarReport, flight.AdsbReport) : null;

        public SurveillanceTrack? GetSurveillanceTrack(Aircraft flight, SurveillanceMode mode, bool retainTrack = false)
        {
            if (flight?.IsActive != true) return null;
            SurveillanceReport? live = GetSurveillanceReport(flight, mode);
            if (!live.HasValue && retainTrack && mode != SurveillanceMode.Fused)
                live = GetSurveillanceReport(flight, SurveillanceMode.Fused);
            if (live is SurveillanceReport current)
                return new SurveillanceTrack(current, SurveillanceTrackState.Live, current.Position);

            SurveillanceReport? last = retainTrack ? GetLastSurveillanceReport(flight) : mode switch
            {
                SurveillanceMode.Radar => flight.RadarReport,
                SurveillanceMode.Adsb => flight.AdsbReport,
                _ => GetLastSurveillanceReport(flight)
            };
            if (!(last is SurveillanceReport report)) return null;

            SensorSchedule sensor = GetSensor(report.Source);
            long coastTicksRemaining = sensor.OutageStarted + ToTicks(MaximumTrackCoastSeconds) - ticks;
            if (sensor.OutageEnds != 0 && coastTicksRemaining > 0)
            {
                double reportAge = (ticks - report.Tick) * StepSeconds;
                Position estimate = Navigation.AdvanceWithVelocity(report.Position, report.GroundVelocity, reportAge);
                return new SurveillanceTrack(report, SurveillanceTrackState.Coasting, estimate, coastTicksRemaining * StepSeconds);
            }
            return retainTrack ? new SurveillanceTrack(report, SurveillanceTrackState.LastKnown, report.Position) : (SurveillanceTrack?)null;
        }

        private static SurveillanceReport? Newest(SurveillanceReport? radar, SurveillanceReport? adsb) =>
            adsb.HasValue && (!radar.HasValue || adsb.Value.Tick >= radar.Value.Tick) ? adsb : radar;

        public SurveillanceStatus GetSurveillanceStatus(SurveillanceSource source)
        {
            SensorSchedule sensor = GetSensor(source);
            return new SurveillanceStatus(sensor.IntervalTicks * StepSeconds, Math.Max(0, sensor.OutageEnds - ticks) * StepSeconds);
        }

        public CommandResult SetSurveillanceIntervals(double radarSeconds, double adsbSeconds)
        {
            if (!IsSurveillanceIntervalValid(radarSeconds) || !IsSurveillanceIntervalValid(adsbSeconds))
                return Result(false, "Enter intervals from 0.1 to 30 seconds in 0.1-second steps.");
            radarSensor.SetInterval(radarSeconds, ticks);
            adsbSensor.SetInterval(adsbSeconds, ticks);
            if (recordsCommands || sessionCapture != null)
                RecordCommand(ShiftCommand.ForSensorIntervals(ticks, radarSeconds, adsbSeconds));
            StateRevision++;
            return Result(true, FormattableString.Invariant($"Sensor intervals set. Radar {radarSeconds:0.0}s · ADS-B {adsbSeconds:0.0}s."));
        }

        public CommandResult SetSurveillanceOutage(SurveillanceSource source, int seconds)
        {
            if (!Enum.IsDefined(typeof(SurveillanceSource), source) || seconds < 0 || seconds > MaximumSensorOutageSeconds)
                return Result(false, $"Choose a sensor and an outage from 1 to {MaximumSensorOutageSeconds} seconds, or restore it.");
            SensorSchedule sensor = GetSensor(source);
            if (seconds == 0 && sensor.OutageEnds == 0) return Result(true, $"{SensorName(source)} is already online.");

            if (sensor.OutageEnds == 0) sensor.OutageStarted = ticks;
            sensor.OutageEnds = seconds == 0 ? 0 : ticks + ToTicks(seconds);
            sensor.NextReport = seconds == 0 ? ticks + sensor.IntervalTicks : sensor.OutageEnds;
            if (seconds == 0)
                foreach (Aircraft flight in aircraft)
                    if (flight.IsActive) UpdateSurveillance(flight, source == SurveillanceSource.Radar, source == SurveillanceSource.Adsb);
            if (recordsCommands || sessionCapture != null)
                RecordCommand(ShiftCommand.ForSensorOutage(ticks, source, seconds));
            StateRevision++;
            return Result(true, seconds == 0 ? $"{SensorName(source)} restored." : $"{SensorName(source)} offline for {seconds}s.");
        }

        internal static bool IsSurveillanceIntervalValid(double seconds) => seconds >= StepSeconds && seconds <= 30 &&
            Math.Abs(seconds / StepSeconds - Math.Round(seconds / StepSeconds)) < 1e-8;

        private SensorSchedule GetSensor(SurveillanceSource source) => source switch
        {
            SurveillanceSource.Radar => radarSensor,
            SurveillanceSource.Adsb => adsbSensor,
            _ => throw new ArgumentOutOfRangeException(nameof(source))
        };

        private static string SensorName(SurveillanceSource source) => source == SurveillanceSource.Radar ? "Radar" : "ADS-B";

        private bool AdvanceSensor(SensorSchedule sensor, SurveillanceSource source)
        {
            if (ticks < sensor.NextReport) return false;
            if (sensor.OutageEnds != 0)
            {
                sensor.OutageEnds = 0;
                Log($"{SensorName(source)} restored.");
            }
            sensor.NextReport = ticks + sensor.IntervalTicks;
            return true;
        }

        private void InitializeSurveillance(Aircraft flight) =>
            UpdateSurveillance(flight, radarSensor.OutageEnds == 0, adsbSensor.OutageEnds == 0);

        private void UpdateSurveillance(Aircraft flight, bool radarSweep, bool adsbUpdate)
        {
            if (useRecordedSurveillance) return;
            if (radarSweep)
            {
                var report = new SurveillanceReport(SurveillanceSource.Radar, ticks, flight);
                flight.RadarReport = report;
                sessionCapture?.Report(ticks, flight, report);
            }
            if (adsbUpdate && flight.HasAdsb)
            {
                var report = new SurveillanceReport(SurveillanceSource.Adsb, ticks, flight);
                flight.AdsbReport = report;
                sessionCapture?.Report(ticks, flight, report);
            }
        }

        private sealed class SensorSchedule
        {
            public int IntervalTicks { get; private set; }
            public long NextReport { get; set; }
            public long OutageEnds { get; set; }
            public long OutageStarted { get; set; }

            public SensorSchedule(double intervalSeconds) => SetInterval(intervalSeconds, 0);

            public void SetInterval(double seconds, long tick)
            {
                int interval = (int)Math.Round(seconds / StepSeconds);
                if (IntervalTicks == interval) return;
                IntervalTicks = interval;
                if (OutageEnds == 0) NextReport = tick + interval;
            }
        }
    }
}
