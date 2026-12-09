using System;
using System.Collections.Generic;

namespace ATC.Core
{
    [Flags]
    public enum RadarAlert
    {
        None = 0,
        Traffic = 1,
        LowAltitude = 2,
        Terrain = 4,
        RunwayVerification = 8
    }

    public sealed partial class Simulation
    {
        private readonly HashSet<(Aircraft First, Aircraft Second, SeparationStatus Status)> activeTrafficAlerts =
            new HashSet<(Aircraft, Aircraft, SeparationStatus)>();
        private readonly HashSet<(Aircraft First, Aircraft Second, SeparationStatus Status)> acknowledgedTrafficAlerts =
            new HashSet<(Aircraft, Aircraft, SeparationStatus)>();
        private readonly HashSet<Aircraft> unacknowledgedTraffic = new HashSet<Aircraft>();
        private readonly HashSet<(Aircraft Flight, RadarAlert Kind)> acknowledgedTrackAlerts =
            new HashSet<(Aircraft, RadarAlert)>();

        public RadarAlert GetRadarAlerts(Aircraft flight)
        {
            RadarAlert active = RadarAlert.None;
            if (GetSeparationStatus(flight) != SeparationStatus.Clear) active |= RadarAlert.Traffic;
            if (GetLowAltitudeAlertFloor(flight).HasValue) active |= RadarAlert.LowAltitude;
            if (GetTerrainAlert(flight).HasValue) active |= RadarAlert.Terrain;
            if (GetRunwayVerificationAlert(flight).HasValue) active |= RadarAlert.RunwayVerification;
            return active;
        }

        public RadarAlert GetAcknowledgedRadarAlerts(Aircraft flight)
        {
            RadarAlert acknowledged = RadarAlert.None;
            if (GetSeparationStatus(flight) != SeparationStatus.Clear && !unacknowledgedTraffic.Contains(flight))
                acknowledged |= RadarAlert.Traffic;
            if (acknowledgedTrackAlerts.Contains((flight, RadarAlert.LowAltitude))) acknowledged |= RadarAlert.LowAltitude;
            if (acknowledgedTrackAlerts.Contains((flight, RadarAlert.Terrain))) acknowledged |= RadarAlert.Terrain;
            if (acknowledgedTrackAlerts.Contains((flight, RadarAlert.RunwayVerification))) acknowledged |= RadarAlert.RunwayVerification;
            return acknowledged;
        }

        public bool IsTrafficAlertAcknowledged(Aircraft first, Aircraft second, SeparationStatus status) =>
            acknowledgedTrafficAlerts.Contains((first, second, status)) ||
            acknowledgedTrafficAlerts.Contains((second, first, status));

        public CommandResult AcknowledgeRadarAlerts(string callsign)
        {
            Aircraft flight = Find(callsign);
            RadarAlert active = GetRadarAlerts(flight);
            if (active == RadarAlert.None) return new CommandResult(false, "Select an aircraft with an active radar alert.");
            if (active == GetAcknowledgedRadarAlerts(flight))
                return new CommandResult(false, $"{flight.Callsign}: alerts already acknowledged.");

            if ((active & RadarAlert.LowAltitude) != 0) acknowledgedTrackAlerts.Add((flight, RadarAlert.LowAltitude));
            if ((active & RadarAlert.Terrain) != 0) acknowledgedTrackAlerts.Add((flight, RadarAlert.Terrain));
            if ((active & RadarAlert.RunwayVerification) != 0) acknowledgedTrackAlerts.Add((flight, RadarAlert.RunwayVerification));
            foreach (var traffic in activeTrafficAlerts)
                if (traffic.First == flight || traffic.Second == flight) acknowledgedTrafficAlerts.Add(traffic);
            RefreshUnacknowledgedTraffic();
            StateRevision++;
            sessionCapture?.Command(new ShiftCommand(ticks, ShiftCommandKind.AcknowledgeRadarAlerts, flight.Callsign, 0, 0, 0, null));
            return Result(true, $"{flight.Callsign}: radar alerts acknowledged.");
        }

        private void UpdateAlertAcknowledgments()
        {
            acknowledgedTrafficAlerts.IntersectWith(activeTrafficAlerts);
            RefreshUnacknowledgedTraffic();
            if (acknowledgedTrackAlerts.Count > 0) acknowledgedTrackAlerts.RemoveWhere(TrackAlertChanged);
        }

        private void RefreshUnacknowledgedTraffic()
        {
            unacknowledgedTraffic.Clear();
            foreach (var traffic in activeTrafficAlerts)
            {
                if (acknowledgedTrafficAlerts.Contains(traffic)) continue;
                unacknowledgedTraffic.Add(traffic.First);
                unacknowledgedTraffic.Add(traffic.Second);
            }
        }

        private bool TrackAlertChanged((Aircraft Flight, RadarAlert Kind) entry)
        {
            Aircraft flight = entry.Flight;
            switch (entry.Kind)
            {
                case RadarAlert.LowAltitude:
                    return !lowAltitudeAlerts.ContainsKey(flight);
                case RadarAlert.Terrain:
                    return !terrainAlerts.TryGetValue(flight, out TerrainAlert terrain) ||
                        !previousTerrainAlerts.TryGetValue(flight, out TerrainAlert oldTerrain) ||
                        terrain.Feature != oldTerrain.Feature || (terrain.SecondsAhead == 0 && oldTerrain.SecondsAhead > 0);
                case RadarAlert.RunwayVerification:
                    return !runwayAlerts.TryGetValue(flight, out RunwayVerificationAlert runway) ||
                        !previousRunwayAlerts.TryGetValue(flight, out RunwayVerificationAlert oldRunway) ||
                        runway.ExpectedRunway != oldRunway.ExpectedRunway;
                default:
                    return true;
            }
        }
    }
}
