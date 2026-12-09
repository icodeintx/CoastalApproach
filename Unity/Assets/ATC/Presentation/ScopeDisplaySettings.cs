using System;
using ATC.Core;
using UnityEngine;

namespace ATC.Presentation
{
    internal enum LeaderDirection { Auto, North, NorthEast, East, SouthEast, South, SouthWest, West, NorthWest }
    internal enum ScopePrecipitation { Off, Light, Moderate, Heavy }

    [Serializable]
    internal struct ScopeDisplaySettings
    {
        public int LeaderLength;
        public LeaderDirection LeaderDirection;
        public int HistoryPoints;
        public int HistoryStride;
        public int PredictionSeconds;
        public int RingsBrightness;
        public int CoastlineBrightness;
        public int AirportBrightness;
        public int FixesBrightness;
        public int GatesBrightness;
        public ScopePrecipitation Precipitation;

        public static ScopeDisplaySettings Default => new ScopeDisplaySettings
        {
            LeaderLength = 1,
            HistoryPoints = 12,
            HistoryStride = 1,
            PredictionSeconds = 60,
            RingsBrightness = 100,
            CoastlineBrightness = 100,
            AirportBrightness = 100,
            FixesBrightness = 100,
            GatesBrightness = 100
        };

        public int Brightness(ScopeLayer layer) => layer switch
        {
            ScopeLayer.RangeRings => RingsBrightness,
            ScopeLayer.Coastline => CoastlineBrightness,
            ScopeLayer.AirportDetail => AirportBrightness,
            ScopeLayer.ApproachFixes => FixesBrightness,
            ScopeLayer.ExitGates => GatesBrightness,
            _ => 100
        };

        public void SetBrightness(ScopeLayer layer, int value)
        {
            switch (layer)
            {
                case ScopeLayer.RangeRings: RingsBrightness = value; break;
                case ScopeLayer.Coastline: CoastlineBrightness = value; break;
                case ScopeLayer.AirportDetail: AirportBrightness = value; break;
                case ScopeLayer.ApproachFixes: FixesBrightness = value; break;
                case ScopeLayer.ExitGates: GatesBrightness = value; break;
            }
        }

        public void Clamp()
        {
            LeaderLength = Mathf.Clamp(LeaderLength, 0, 2);
            LeaderDirection = (LeaderDirection)Mathf.Clamp((int)LeaderDirection, 0, 8);
            HistoryPoints = Mathf.Clamp(HistoryPoints, 0, 12);
            HistoryStride = Mathf.Clamp(HistoryStride, 1, 3);
            PredictionSeconds = Mathf.Clamp(Mathf.RoundToInt(PredictionSeconds / 15f), 0, 12) * 15;
            RingsBrightness = Mathf.Clamp(RingsBrightness, 0, 100);
            CoastlineBrightness = Mathf.Clamp(CoastlineBrightness, 0, 100);
            AirportBrightness = Mathf.Clamp(AirportBrightness, 0, 100);
            FixesBrightness = Mathf.Clamp(FixesBrightness, 0, 100);
            GatesBrightness = Mathf.Clamp(GatesBrightness, 0, 100);
            Precipitation = (ScopePrecipitation)Mathf.Clamp((int)Precipitation, 0, (int)ScopePrecipitation.Heavy);
        }
    }
}
