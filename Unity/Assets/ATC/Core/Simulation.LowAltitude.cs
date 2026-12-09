using System;
using System.Collections.Generic;

namespace ATC.Core
{
    public sealed partial class Simulation
    {
        public const double SectorMinimumAltitudeFeet = 2000;
        private const double RunwayCorridorHalfWidthNm = 0.75;
        private const double RunwayTrackToleranceDegrees = 25;
        private Dictionary<Aircraft, double> lowAltitudeAlerts = new Dictionary<Aircraft, double>();
        private Dictionary<Aircraft, double> previousLowAltitudeAlerts = new Dictionary<Aircraft, double>();

        public int LowAltitudeAlertCount => lowAltitudeAlerts.Count;

        public double? GetLowAltitudeAlertFloor(Aircraft flight) =>
            flight != null && lowAltitudeAlerts.TryGetValue(flight, out double floor) ? floor : (double?)null;

        private void UpdateLowAltitudeAlerts()
        {
            (lowAltitudeAlerts, previousLowAltitudeAlerts) = (previousLowAltitudeAlerts, lowAltitudeAlerts);
            lowAltitudeAlerts.Clear();
            foreach (Aircraft flight in aircraft)
            {
                if (!flight.IsAirborne) continue;
                double floor = LowAltitudeFloor(flight);
                if (flight.Altitude >= floor) continue;
                lowAltitudeAlerts.Add(flight, floor);
                if (!previousLowAltitudeAlerts.ContainsKey(flight))
                    Log($"{flight.Callsign}: LOW ALTITUDE. {flight.Altitude:0} ft below {Math.Ceiling(floor):0} ft floor.");
            }
        }

        private static double LowAltitudeFloor(Aircraft flight)
        {
            RunwayEnd runway = flight.AssignedRunway;
            if (Math.Abs(runway.LateralOffset(flight.Position)) > RunwayCorridorHalfWidthNm ||
                Math.Abs(Navigation.HeadingDelta(flight.GroundTrack, runway.Course())) > RunwayTrackToleranceDegrees)
                return SectorMinimumAltitudeFeet;

            double distance = runway.DistanceToThreshold(flight.Position);
            if (flight.Status == FlightStatus.Approach && distance >= 0 && distance <= ApproachFix.OuterGateNm)
                return Math.Max(0, Math.Min(SectorMinimumAltitudeFeet, 300 * distance - 300));

            bool initialDeparture = flight.Status == FlightStatus.Departure && !flight.InitialClimbComplete && distance <= 0;
            bool runwayMissedLeg = flight.Status == FlightStatus.GoAround && flight.MissedApproachLeg == 0 &&
                distance <= ATC.Core.Aircraft.StabilityGateNm;
            if ((initialDeparture || runwayMissedLeg) && distance >= -ExitGate.InitialClimbNm)
            {
                double procedureFloor = distance > 0 ? 300 * distance - 300 : -200 * distance - 300;
                return Math.Max(0, procedureFloor);
            }
            return SectorMinimumAltitudeFeet;
        }
    }
}
