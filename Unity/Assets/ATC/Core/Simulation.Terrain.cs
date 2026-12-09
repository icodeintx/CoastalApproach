using System;
using System.Collections.Generic;

namespace ATC.Core
{
    public readonly struct TerrainAlert
    {
        public string Feature { get; }
        public double RequiredAltitudeFeet { get; }
        public int SecondsAhead { get; }

        internal TerrainAlert(TerrainFeature feature, double requiredAltitudeFeet, int secondsAhead)
        {
            Feature = feature.Name;
            RequiredAltitudeFeet = requiredAltitudeFeet;
            SecondsAhead = secondsAhead;
        }
    }

    public sealed partial class Simulation
    {
        public const int TerrainLookAheadSeconds = 30;
        public const int TerrainClearanceFeet = 500;
        private Dictionary<Aircraft, TerrainAlert> terrainAlerts = new Dictionary<Aircraft, TerrainAlert>();
        private Dictionary<Aircraft, TerrainAlert> previousTerrainAlerts = new Dictionary<Aircraft, TerrainAlert>();

        public int TerrainAlertCount => terrainAlerts.Count;

        public TerrainAlert? GetTerrainAlert(Aircraft flight) =>
            flight != null && terrainAlerts.TryGetValue(flight, out TerrainAlert alert) ? alert : (TerrainAlert?)null;

        private void UpdateTerrainAlerts()
        {
            (terrainAlerts, previousTerrainAlerts) = (previousTerrainAlerts, terrainAlerts);
            terrainAlerts.Clear();
            double reach = (300 + Wind.Knots) * TerrainLookAheadSeconds / 3600;
            foreach (SeparationProjection projection in projections)
            {
                Aircraft flight = projection.Flight;
                if (!CanReachTerrain(flight.Position, reach)) continue;

                TerrainAlert? alert = CheckTerrain(new SeparationSample(flight.Position, flight.Altitude), 0) ??
                    PredictTerrainAlert(projection);
                if (!(alert is TerrainAlert active)) continue;
                terrainAlerts.Add(flight, active);
                if (!previousTerrainAlerts.ContainsKey(flight))
                    Log($"{flight.Callsign}: TERRAIN {(active.SecondsAhead == 0 ? "NOW" : "AHEAD")}. " +
                        $"{active.Feature}, clearance floor {Math.Ceiling(active.RequiredAltitudeFeet):0} ft.");
            }
        }

        private bool CanReachTerrain(Position position, double reach)
        {
            var terrain = Profile.Map.Terrain;
            for (int i = 0; i < terrain.Count; i++)
                if (terrain[i].WithinReach(position, reach)) return true;
            return false;
        }

        private TerrainAlert? PredictTerrainAlert(SeparationProjection projection)
        {
            SeparationForecast forecast = projection.NeedsForecast ? ForecastFor(projection.Flight) : null;
            double end = Math.Min(TerrainLookAheadSeconds, forecast?.EndSeconds ?? projection.SectorExitSeconds);
            for (int second = 1; second <= end; second++)
                if (CheckTerrain(projection.SampleAt(second, forecast), second) is TerrainAlert alert) return alert;
            return null;
        }

        private TerrainAlert? CheckTerrain(SeparationSample sample, int secondsAhead)
        {
            TerrainAlert? alert = null;
            var terrain = Profile.Map.Terrain;
            for (int i = 0; i < terrain.Count; i++)
            {
                TerrainFeature feature = terrain[i];
                double surface = feature.ElevationAt(sample.Position);
                double floor = surface + TerrainClearanceFeet;
                if (surface > 0 && sample.Altitude < floor &&
                    (!alert.HasValue || floor > alert.Value.RequiredAltitudeFeet))
                    alert = new TerrainAlert(feature, floor, secondsAhead);
            }
            return alert;
        }
    }
}
