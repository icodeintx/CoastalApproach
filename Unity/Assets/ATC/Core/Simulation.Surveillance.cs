using System;

namespace ATC.Core
{
    public enum SurveillanceMode { Fused, Radar, Adsb }
    public enum SurveillanceSource { Radar, Adsb }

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

        private static double RadarCoordinate(double miles) => Math.Round(miles * 20) / 20;
    }

    public sealed partial class Simulation
    {
        public const double RadarSweepSeconds = 4.8;
        public const double AdsbUpdateSeconds = 1;
        private const int RadarSweepTicks = (int)(RadarSweepSeconds / StepSeconds + 0.5);
        private const int AdsbUpdateTicks = (int)(AdsbUpdateSeconds / StepSeconds + 0.5);

        public SurveillanceReport? GetSurveillanceReport(Aircraft flight, SurveillanceMode mode)
        {
            if (flight?.IsActive != true) return null;
            return mode switch
            {
                SurveillanceMode.Radar => flight.RadarReport,
                SurveillanceMode.Adsb => flight.AdsbReport,
                SurveillanceMode.Fused => flight.AdsbReport is SurveillanceReport adsb && adsb.Tick >= flight.RadarReport.Tick
                    ? adsb : flight.RadarReport,
                _ => throw new ArgumentOutOfRangeException(nameof(mode))
            };
        }

        private void UpdateSurveillance(Aircraft flight, bool radarSweep, bool adsbUpdate)
        {
            if (radarSweep) flight.RadarReport = new SurveillanceReport(SurveillanceSource.Radar, ticks, flight);
            if (adsbUpdate && flight.HasAdsb) flight.AdsbReport = new SurveillanceReport(SurveillanceSource.Adsb, ticks, flight);
        }
    }
}
