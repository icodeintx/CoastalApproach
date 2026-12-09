using System;
using System.Collections.Generic;

namespace ATC.Core
{
    public enum DegradedPracticeKind { RadarOutage, DualOutage }
    public enum DegradedPracticeStep { UseFused, WatchCoast, RestoreRadar, RestoreAdsb, Verify, Completed, Retry }

    public sealed class DegradedPractice
    {
        private const int OutageSeconds = 120;
        private const int VerificationSeconds = 2;
        private long? verificationStart;

        public Simulation Model { get; }
        public DegradedPracticeKind Kind { get; }
        public DegradedPracticeStep Step { get; private set; }
        public Aircraft Primary { get; }
        public Aircraft AdsbTrack { get; }
        public SurveillanceMode InitialMode => Kind == DegradedPracticeKind.RadarOutage ? SurveillanceMode.Radar : SurveillanceMode.Fused;
        public string Name => Kind == DegradedPracticeKind.RadarOutage ? "Radar outage" : "Dual outage";

        public DegradedPractice(DegradedPracticeKind kind, bool addBackgroundTraffic = false)
        {
            if (kind != DegradedPracticeKind.RadarOutage && kind != DegradedPracticeKind.DualOutage)
                throw new ArgumentOutOfRangeException(nameof(kind));
            Kind = kind;
            Step = kind == DegradedPracticeKind.RadarOutage ? DegradedPracticeStep.UseFused : DegradedPracticeStep.WatchCoast;
            Primary = new Aircraft("RAD21", new Position(-9, 13), 180, 4000, 170, hasAdsb: false);
            AdsbTrack = new Aircraft("LINK42", new Position(7, 4), 180, 5000, 180);
            var traffic = new List<Aircraft> { Primary, AdsbTrack };
            if (addBackgroundTraffic)
                for (int i = 0; traffic.Count < 40; i++)
                    traffic.Add(new Aircraft($"BG{i + 1:00}", new Position(-24 + i % 7 * 7, -27 + i / 7 * 5), 90, 12000, 160,
                        owner: TrackOwner.Adjacent, hasAdsb: i % 3 != 0));
            Model = new Simulation(traffic) { Paused = true };
            Model.SetSurveillanceOutage(SurveillanceSource.Radar, OutageSeconds);
            if (kind == DegradedPracticeKind.DualOutage) Model.SetSurveillanceOutage(SurveillanceSource.Adsb, OutageSeconds);
        }

        public bool CanRestore(SurveillanceSource source) =>
            (source == SurveillanceSource.Radar && Step == DegradedPracticeStep.RestoreRadar) ||
            (source == SurveillanceSource.Adsb && Step == DegradedPracticeStep.RestoreAdsb);

        public CommandResult Restore(SurveillanceSource source)
        {
            if (!CanRestore(source)) return new CommandResult(false, "Follow the exercise prompt before restoring this source.");
            CommandResult result = Model.SetSurveillanceOutage(source, 0);
            if (result.Accepted)
                Step = Kind == DegradedPracticeKind.DualOutage && source == SurveillanceSource.Radar
                    ? DegradedPracticeStep.RestoreAdsb : DegradedPracticeStep.Verify;
            return result;
        }

        public void Observe(SurveillanceMode mode, Aircraft selected)
        {
            switch (Step)
            {
                case DegradedPracticeStep.UseFused:
                    if (Model.Coverage != SurveillanceCoverage.AdsbOnly) End(DegradedPracticeStep.Retry);
                    else if (mode == SurveillanceMode.Fused && selected == Primary &&
                        Model.GetSurveillanceTrack(AdsbTrack, mode)?.State == SurveillanceTrackState.Live)
                        Step = DegradedPracticeStep.RestoreRadar;
                    break;
                case DegradedPracticeStep.WatchCoast:
                    if (Model.Coverage != SurveillanceCoverage.NoLiveSources) End(DegradedPracticeStep.Retry);
                    else if (mode == SurveillanceMode.Fused && selected == Primary &&
                        Model.GetSurveillanceTrack(Primary, mode, retainTrack: true)?.State == SurveillanceTrackState.LastKnown)
                        Step = DegradedPracticeStep.RestoreRadar;
                    break;
                case DegradedPracticeStep.RestoreRadar:
                    if (Model.GetSurveillanceStatus(SurveillanceSource.Radar).Online) End(DegradedPracticeStep.Retry);
                    break;
                case DegradedPracticeStep.RestoreAdsb:
                    if (Model.GetSurveillanceStatus(SurveillanceSource.Adsb).Online) End(DegradedPracticeStep.Retry);
                    break;
                case DegradedPracticeStep.Verify:
                    bool ready = mode == SurveillanceMode.Fused && Model.Coverage == SurveillanceCoverage.Full &&
                        Model.GetSurveillanceTrack(Primary, mode)?.State == SurveillanceTrackState.Live &&
                        Model.GetSurveillanceTrack(AdsbTrack, mode)?.State == SurveillanceTrackState.Live;
                    if (!ready)
                    {
                        verificationStart = null;
                        break;
                    }
                    verificationStart ??= Model.ElapsedTicks;
                    if (Model.ElapsedTicks - verificationStart.Value >= VerificationSeconds / Simulation.StepSeconds)
                        End(DegradedPracticeStep.Completed);
                    break;
            }
        }

        private void End(DegradedPracticeStep result)
        {
            Step = result;
            Model.Paused = true;
        }
    }
}
