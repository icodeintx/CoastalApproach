using System;

namespace ATC.Core
{
    internal readonly struct SeparationSample
    {
        public readonly Position Position;
        public readonly double Altitude;

        public SeparationSample(Position position, double altitude)
        {
            Position = position;
            Altitude = altitude;
        }
    }

    internal sealed class SeparationForecast
    {
        public readonly SeparationSample[] Samples = new SeparationSample[Simulation.MaximumLookAheadSeconds + 1];
        public double EndSeconds { get; private set; }
        private long revision = -1;

        public void Refresh(Aircraft flight, int horizon, long stateRevision)
        {
            if (revision == stateRevision) return;
            EndSeconds = flight.WriteSeparationForecast(Samples, horizon);
            revision = stateRevision;
        }
    }

    internal readonly struct SeparationProjection
    {
        public Aircraft Flight { get; }
        public bool NeedsForecast { get; }
        private readonly Position velocity;
        private readonly double verticalSpeed;
        private readonly double levelOffSeconds;
        private readonly double sectorExitSeconds;
        internal double SectorExitSeconds => sectorExitSeconds;

        public SeparationProjection(Aircraft flight)
        {
            Flight = flight;
            NeedsForecast = flight.NeedsManeuverForecast;
            velocity = Navigation.AdvanceWithVelocity(default, flight.GroundVelocity, 1);
            sectorExitSeconds = TimeToSectorEdge(flight.Position, velocity.East, velocity.North);

            if (flight.Status == FlightStatus.Approach)
            {
                // Project the glide slope along the assigned runway's inbound direction.
                double distanceRate = flight.AssignedRunway == RunwayEnd.Runway18 ? velocity.North : -velocity.North;
                if (distanceRate < 0)
                    sectorExitSeconds = Math.Min(sectorExitSeconds, -flight.AssignedRunway.DistanceToThreshold(flight.Position.North) / distanceRate);
                verticalSpeed = Math.Max(-flight.Performance.DescentFeetPerMinute / 60, Math.Min(0, distanceRate * 300));
                levelOffSeconds = verticalSpeed < 0 ? -flight.Altitude / verticalSpeed : 0;
            }
            else
            {
                double difference = flight.TargetAltitude - flight.Altitude;
                double climbRate = flight.DepartureGate == null ? flight.Performance.ClimbFeetPerMinute :
                    flight.Performance.DepartureClimbFeetPerMinute;
                verticalSpeed = difference >= 0 ? climbRate / 60 :
                    -flight.Performance.DescentFeetPerMinute / 60;
                levelOffSeconds = difference / verticalSpeed;
            }
        }

        public bool TryPredict(SeparationProjection other, double horizon, out double secondsToLoss)
        {
            secondsToLoss = 0;
            double start = 0;
            double end = Math.Min(horizon, Math.Min(sectorExitSeconds, other.sectorExitSeconds));
            double east = Flight.Position.East - other.Flight.Position.East;
            double north = Flight.Position.North - other.Flight.Position.North;
            double eastRate = velocity.East - other.velocity.East;
            double northRate = velocity.North - other.velocity.North;
            if (!TryHorizontalWindow(east, north, eastRate, northRate, ref start, ref end)) return false;

            // The relative vertical rate is constant between the two level-off times.
            while (start < end)
            {
                double segmentEnd = end;
                if (levelOffSeconds > start) segmentEnd = Math.Min(segmentEnd, levelOffSeconds);
                if (other.levelOffSeconds > start) segmentEnd = Math.Min(segmentEnd, other.levelOffSeconds);
                double difference = AltitudeAt(start) - other.AltitudeAt(start);
                double rate = RateAt(start) - other.RateAt(start);
                if (TryVerticalEntry(difference, rate, segmentEnd - start, out double entry))
                {
                    secondsToLoss = start + entry;
                    return true;
                }
                start = segmentEnd;
            }
            return false;
        }

        public bool TryPredictManeuver(SeparationProjection other, int horizon, SeparationForecast firstPath,
            SeparationForecast secondPath, out double secondsToLoss)
        {
            secondsToLoss = 0;
            double end = Math.Min(horizon, Math.Min(firstPath?.EndSeconds ?? sectorExitSeconds,
                secondPath?.EndSeconds ?? other.sectorExitSeconds));
            for (int second = 0; second < end; second++)
            {
                SeparationSample a = SampleAt(second, firstPath);
                SeparationSample b = other.SampleAt(second, secondPath);
                SeparationSample aNext = SampleAt(second + 1, firstPath);
                SeparationSample bNext = other.SampleAt(second + 1, secondPath);
                double east = a.Position.East - b.Position.East;
                double north = a.Position.North - b.Position.North;
                double eastRate = aNext.Position.East - bNext.Position.East - east;
                double northRate = aNext.Position.North - bNext.Position.North - north;
                if (Math.Abs(east) >= Simulation.HorizontalSeparationNm + Math.Abs(eastRate) ||
                    Math.Abs(north) >= Simulation.HorizontalSeparationNm + Math.Abs(northRate)) continue;
                double start = 0;
                double stop = Math.Min(1, end - second);
                if (!TryHorizontalWindow(east, north, eastRate, northRate, ref start, ref stop)) continue;

                double altitude = a.Altitude - b.Altitude;
                double verticalRate = aNext.Altitude - bNext.Altitude - altitude;
                if (TryVerticalEntry(altitude + verticalRate * start, verticalRate, stop - start, out double entry))
                {
                    secondsToLoss = second + start + entry;
                    return true;
                }
            }
            return false;
        }

        internal SeparationSample SampleAt(int second, SeparationForecast path) => path != null ? path.Samples[second] :
            new SeparationSample(new Position(Flight.Position.East + velocity.East * second,
                Flight.Position.North + velocity.North * second), AltitudeAt(second));

        private static bool TryHorizontalWindow(double east, double north, double eastRate, double northRate,
            ref double start, ref double end)
        {
            double distanceSquared = east * east + north * north;
            double limitSquared = Simulation.HorizontalSeparationNm * Simulation.HorizontalSeparationNm;
            double relativeSpeedSquared = eastRate * eastRate + northRate * northRate;
            if (relativeSpeedSquared == 0) return distanceSquared < limitSquared && start < end;

            // The roots bound the period inside the horizontal minimum. A tangent never breaches it.
            double dot = east * eastRate + north * northRate;
            double discriminant = dot * dot - relativeSpeedSquared * (distanceSquared - limitSquared);
            if (discriminant <= 0) return false;
            double halfSpan = Math.Sqrt(discriminant) / relativeSpeedSquared;
            double closest = -dot / relativeSpeedSquared;
            start = Math.Max(start, closest - halfSpan);
            end = Math.Min(end, closest + halfSpan);
            return start < end;
        }

        private static bool TryVerticalEntry(double difference, double rate, double duration, out double entry)
        {
            entry = 0;
            double minimum = Simulation.VerticalSeparationFeet;
            if (Math.Abs(difference) < minimum) return true;
            if ((difference >= minimum && rate < 0) || (difference <= -minimum && rate > 0))
            {
                double boundary = difference > 0 ? minimum : -minimum;
                entry = (boundary - difference) / rate;
                return entry < duration;
            }
            return false;
        }

        private double AltitudeAt(double seconds) => Flight.Altitude + verticalSpeed * Math.Min(seconds, levelOffSeconds);
        private double RateAt(double seconds) => seconds < levelOffSeconds ? verticalSpeed : 0;

        internal static double TimeToSectorEdge(Position position, double eastRate, double northRate) =>
            Math.Min(TimeToEdge(position.East, eastRate), TimeToEdge(position.North, northRate));

        private static double TimeToEdge(double position, double rate)
        {
            if (rate == 0) return double.PositiveInfinity;
            return (Math.Sign(rate) * Simulation.SectorHalfWidthNm - position) / rate;
        }
    }
}
