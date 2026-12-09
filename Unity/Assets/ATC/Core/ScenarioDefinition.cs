using System;
using System.Collections.Generic;
using System.Linq;

namespace ATC.Core
{
    public enum ShiftDifficulty { Relaxed, Standard, Expert }

    public sealed class ScenarioDefinition
    {
        private readonly IReadOnlyList<ScenarioArrival> arrivals;
        private readonly ScenarioDeparture[] departures;

        public string Id { get; }
        public string Name { get; }
        public int ArrivalCount => arrivals.Count;
        public int DepartureCount => departures.Length;
        public int AdvanceNoticeSeconds { get; }
        public Wind Wind { get; }

        public ScenarioDefinition(string id, string name, int advanceNoticeSeconds, IEnumerable<ScenarioArrival> arrivals,
            IEnumerable<ScenarioDeparture> departures = null, Wind wind = default)
        {
            if (string.IsNullOrWhiteSpace(id) || id.Length > 40)
                throw new ArgumentException("Scenario id must be 1–40 characters.");
            if (string.IsNullOrWhiteSpace(name) || name.Length > 60)
                throw new ArgumentException("Scenario name must be 1–60 characters.");
            if (advanceNoticeSeconds < 1 || advanceNoticeSeconds > 120)
                throw new ArgumentException("Advance notice must be 1–120 seconds.");
            if (arrivals == null) throw new ArgumentException("Supply a scenario arrivals list.");

            ScenarioArrival[] ordered = arrivals.OrderBy(entry => entry?.AtSeconds).ToArray();
            this.departures = departures?.OrderBy(entry => entry?.AtSeconds).ToArray() ?? Array.Empty<ScenarioDeparture>();
            int total = ordered.Length + this.departures.Length;
            if (total == 0 || total > 64 || ordered.Any(entry => entry == null) || this.departures.Any(entry => entry == null))
                throw new ArgumentException("Provide 1–64 nonempty scheduled flights.");
            if (ordered.Select(entry => entry.Callsign).Concat(this.departures.Select(entry => entry.Callsign))
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() != total)
                throw new ArgumentException("Scheduled flights must have unique callsigns.");

            Id = id;
            Name = name;
            AdvanceNoticeSeconds = advanceNoticeSeconds;
            Wind = wind;
            this.arrivals = Array.AsReadOnly(ordered);
            ValidateEntries(ResolveEntries(null, ShiftDifficulty.Standard, Wind));
        }

        public Simulation CreateSimulation(int seed, ShiftDifficulty difficulty = ShiftDifficulty.Standard,
            Wind? windOverride = null, RunwayClosure closure = default, ControllerPositions positions = ControllerPositions.All)
        {
            Wind wind = windOverride ?? Wind;
            ScheduledEntry[] schedule = ResolveEntries(new Random(seed), difficulty, wind);
            ValidateEntries(schedule);
            var outbound = departures.Select(entry => new ScheduledEntry(new Aircraft(entry.Callsign, entry.Gate, entry.Performance),
                ScaleEntryTime(entry.AtSeconds, difficulty), entry.Gate.Name));
            return new Simulation(schedule, NoticeSeconds(difficulty), outbound, wind, closure, positions);
        }

        public int NoticeSeconds(ShiftDifficulty difficulty) => difficulty switch
        {
            ShiftDifficulty.Relaxed => Math.Min(120, AdvanceNoticeSeconds + 15),
            ShiftDifficulty.Standard => AdvanceNoticeSeconds,
            ShiftDifficulty.Expert => Math.Max(1, AdvanceNoticeSeconds - 15),
            _ => throw new ArgumentOutOfRangeException(nameof(difficulty))
        };

        private static int ScaleEntryTime(int seconds, ShiftDifficulty difficulty)
        {
            double spacing = difficulty switch
            {
                ShiftDifficulty.Relaxed => 1.25,
                ShiftDifficulty.Standard => 1,
                ShiftDifficulty.Expert => 0.85,
                _ => throw new ArgumentOutOfRangeException(nameof(difficulty))
            };
            return (int)Math.Round(seconds * spacing);
        }

        private ScheduledEntry[] ResolveEntries(Random random, ShiftDifficulty difficulty, Wind wind)
        {
            return arrivals.Select(entry =>
            {
                double Offset() => random == null || entry.JitterNm == 0
                    ? 0 : (random.NextDouble() * 2 - 1) * entry.JitterNm;
                var position = new Position(entry.Position.East + Offset(), entry.Position.North + Offset());
                var flight = new Aircraft(entry.Callsign, position, entry.Heading, entry.Altitude, entry.Speed,
                    entry.Performance, entry.HasFlightPlan, entry.InboundHandoff ? TrackOwner.Adjacent : TrackOwner.Approach,
                    entry.HasAdsb);
                flight.SetWind(wind);
                return new ScheduledEntry(flight, ScaleEntryTime(entry.AtSeconds, difficulty), entry.Gate);
            }).ToArray();
        }

        private static void ValidateEntries(ScheduledEntry[] schedule)
        {
            for (int i = 0; i < schedule.Length; i++)
            for (int j = i + 1; j < schedule.Length; j++)
            {
                ScheduledEntry earlier = schedule[i], later = schedule[j];
                Aircraft first = earlier.Flight, second = later.Flight;
                Position projected = Navigation.AdvanceWithVelocity(first.Position, first.GroundVelocity,
                    later.AtSeconds - earlier.AtSeconds);
                if (FacilityProfile.BayField.Airspace.Contains(projected) && ScheduledEntry.ConflictsAtEntry(first, projected, second))
                    throw new ArgumentException($"Unsafe entry at {later.AtSeconds}s: {second.Callsign} enters too close to {first.Callsign} on its initial track.");
            }
        }
    }

    public sealed class ScenarioDeparture
    {
        public string Callsign { get; }
        public int AtSeconds { get; }
        public ExitGate Gate { get; }
        public AircraftPerformance Performance { get; }

        public ScenarioDeparture(string callsign, int atSeconds, string exitGate, AircraftPerformance performance = null)
        {
            if (string.IsNullOrWhiteSpace(callsign) || callsign.Trim().Length > 12)
                throw new ArgumentException("Departure callsign must be 1–12 characters.");
            if (atSeconds < 0 || atSeconds > 3600)
                throw new ArgumentException($"{callsign}: departure ready time must be 0–3600 seconds.");
            Gate = ExitGate.Find(exitGate) ?? throw new ArgumentException($"{callsign}: unknown exit gate '{exitGate}'.");
            Callsign = callsign.Trim();
            AtSeconds = atSeconds;
            Performance = performance ?? AircraftPerformance.Medium;
        }
    }

    public sealed class ScenarioArrival
    {
        public string Callsign { get; }
        public int AtSeconds { get; }
        public string Gate { get; }
        public Position Position { get; }
        public double Heading { get; }
        public double Altitude { get; }
        public double Speed { get; }
        public double JitterNm { get; }
        public AircraftPerformance Performance { get; }
        public bool HasFlightPlan { get; }
        public bool InboundHandoff { get; }
        public bool HasAdsb { get; }

        public ScenarioArrival(string callsign, int atSeconds, string gate, Position position, double heading,
            double altitude, double speed, double jitterNm = 0, AircraftPerformance performance = null, bool hasFlightPlan = true,
            bool inboundHandoff = false, bool hasAdsb = true)
        {
            string description = string.IsNullOrWhiteSpace(callsign) ? "Arrival" : callsign.Trim();
            if (string.IsNullOrWhiteSpace(callsign) || description.Length > 12)
                throw new ArgumentException("Arrival callsign must be 1–12 characters.");
            if (string.IsNullOrWhiteSpace(gate) || gate.Trim().Length > 24)
                throw new ArgumentException($"{description}: entry gate must be 1–24 characters.");
            if (atSeconds < 0 || atSeconds > 3600)
                throw new ArgumentException($"{description}: entry time must be 0–3600 seconds.");
            SectorBounds airspace = FacilityProfile.BayField.Airspace;
            if (!InRange(jitterNm, 0, 5) ||
                !InRange(position.East, airspace.West + jitterNm, airspace.East - jitterNm) ||
                !InRange(position.North, airspace.South + jitterNm, airspace.North - jitterNm))
                throw new ArgumentException($"{description}: use 0–5 NM of jitter and keep all possible entry positions inside the sector.");
            if (!InRange(heading, 0, 360) || !InRange(altitude, 2000, 15000) || !InRange(speed, 120, 300))
                throw new ArgumentException($"{description}: use heading 0–360°, altitude 2000–15000 ft, and speed 120–300 kt.");

            Callsign = description;
            AtSeconds = atSeconds;
            Gate = gate.Trim();
            Position = position;
            Heading = heading;
            Altitude = altitude;
            Speed = speed;
            JitterNm = jitterNm;
            Performance = performance ?? AircraftPerformance.Medium;
            HasFlightPlan = hasFlightPlan;
            InboundHandoff = inboundHandoff;
            HasAdsb = hasAdsb;
        }

        private static bool InRange(double value, double min, double max) => value >= min && value <= max;
    }

    public readonly struct ArrivalNotice
    {
        public string Callsign { get; }
        public string Gate { get; }
        public Position Position { get; }
        public int AtSeconds { get; }
        public bool Holding { get; }

        internal ArrivalNotice(ScheduledEntry entry)
        {
            Callsign = entry.Flight.Callsign;
            Gate = entry.Gate;
            Position = entry.Flight.Position;
            AtSeconds = entry.AtSeconds;
            Holding = entry.Holding;
        }
    }

    internal sealed class ScheduledEntry
    {
        public Aircraft Flight { get; }
        public int AtSeconds { get; }
        public string Gate { get; }
        public bool Announced { get; set; }
        public bool Holding { get; set; }

        public ScheduledEntry(Aircraft flight, int atSeconds, string gate)
        {
            Flight = flight;
            AtSeconds = atSeconds;
            Gate = gate;
        }

        // Protect the initial entry for 12 seconds at the aircraft's current courses and altitudes.
        internal static bool ConflictsAtEntry(Aircraft traffic, Position trafficPosition, Aircraft arrival)
        {
            if (Math.Abs(traffic.Altitude - arrival.Altitude) >= Simulation.VerticalSeparationFeet) return false;
            Position relative = new Position(trafficPosition.East - arrival.Position.East,
                trafficPosition.North - arrival.Position.North);
            const double lookAhead = 12;
            double east = (traffic.GroundVelocity.East - arrival.GroundVelocity.East) * (lookAhead / 3600);
            double north = (traffic.GroundVelocity.North - arrival.GroundVelocity.North) * (lookAhead / 3600);
            double squared = east * east + north * north;
            double fraction = squared == 0 ? 0 : Math.Max(0, Math.Min(1,
                -(relative.East * east + relative.North * north) / squared));
            var closest = new Position(relative.East + east * fraction, relative.North + north * fraction);
            return closest.DistanceTo(default) < Simulation.HorizontalSeparationNm;
        }
    }
}
