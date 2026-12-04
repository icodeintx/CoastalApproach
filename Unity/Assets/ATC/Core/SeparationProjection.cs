using System;

namespace ATC.Core
{
    internal readonly struct SeparationProjection
    {
        public Aircraft Flight { get; }
        private readonly Position velocity;
        private readonly double verticalSpeed;
        private readonly double levelOffSeconds;
        private readonly double sectorExitSeconds;

        public SeparationProjection(Aircraft flight)
        {
            Flight = flight;
            velocity = Navigation.AdvanceWithVelocity(default, flight.GroundVelocity, 1);
            sectorExitSeconds = Math.Min(TimeToEdge(flight.Position.East, velocity.East),
                TimeToEdge(flight.Position.North, velocity.North));

            if (flight.Status == FlightStatus.Approach)
            {
                // Project the glide slope along the assigned runway's inbound direction.
                double distanceRate = flight.AssignedRunway == RunwayEnd.Runway18 ? velocity.North : -velocity.North;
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
            double distanceSquared = east * east + north * north;
            double limitSquared = Simulation.HorizontalSeparationNm * Simulation.HorizontalSeparationNm;
            double relativeSpeedSquared = eastRate * eastRate + northRate * northRate;
            if (relativeSpeedSquared == 0)
            {
                if (distanceSquared >= limitSquared) return false;
            }
            else
            {
                // The roots bound the period inside the horizontal minimum. A tangent never breaches it.
                double dot = east * eastRate + north * northRate;
                double discriminant = dot * dot - relativeSpeedSquared * (distanceSquared - limitSquared);
                if (discriminant <= 0) return false;
                double halfSpan = Math.Sqrt(discriminant) / relativeSpeedSquared;
                double closest = -dot / relativeSpeedSquared;
                start = Math.Max(start, closest - halfSpan);
                end = Math.Min(end, closest + halfSpan);
            }

            // The relative vertical rate is constant between the two level-off times.
            while (start < end)
            {
                double segmentEnd = end;
                if (levelOffSeconds > start) segmentEnd = Math.Min(segmentEnd, levelOffSeconds);
                if (other.levelOffSeconds > start) segmentEnd = Math.Min(segmentEnd, other.levelOffSeconds);
                double difference = AltitudeAt(start) - other.AltitudeAt(start);
                double rate = RateAt(start) - other.RateAt(start);
                double minimum = Simulation.VerticalSeparationFeet;
                if (Math.Abs(difference) < minimum)
                {
                    secondsToLoss = start;
                    return true;
                }
                if ((difference >= minimum && rate < 0) || (difference <= -minimum && rate > 0))
                {
                    double boundary = difference > 0 ? minimum : -minimum;
                    double entry = start + (boundary - difference) / rate;
                    if (entry < segmentEnd)
                    {
                        secondsToLoss = entry;
                        return true;
                    }
                }
                start = segmentEnd;
            }
            return false;
        }

        private double AltitudeAt(double seconds) => Flight.Altitude + verticalSpeed * Math.Min(seconds, levelOffSeconds);
        private double RateAt(double seconds) => seconds < levelOffSeconds ? verticalSpeed : 0;

        private static double TimeToEdge(double position, double rate)
        {
            if (rate == 0) return double.PositiveInfinity;
            return (Math.Sign(rate) * Simulation.SectorHalfWidthNm - position) / rate;
        }
    }
}
