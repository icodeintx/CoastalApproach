using System;
using System.IO;
using System.Diagnostics;
using ATC.Core;
using Unity.Profiling;
using UnityEngine;

namespace ATC.Presentation
{
    internal sealed class RadarBenchmark
    {
        private const int WarmupFrames = 240;
        private const int SampleFrames = 1800;
        public const double FrameStep = 1.0 / 60;
        public const int TimeScale = 2;
        private readonly string outputPath;
        private readonly Sample[] samples = new Sample[SampleFrames];
        private ProfilerRecorder allocations;
        private int frame;
        public long ScopeTicks { get; private set; }

        private RadarBenchmark(string outputPath)
        {
            this.outputPath = outputPath;
            allocations = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        }

        public static RadarBenchmark TryStart(out Simulation model)
        {
            model = null;
            if (Application.isEditor) return null;
            string[] args = Environment.GetCommandLineArgs();
            int flag = Array.IndexOf(args, "-profileRadar");
            bool profile = flag >= 0 && flag + 1 < args.Length;
            bool coordinationPlaytest = Array.IndexOf(args, "-coordinationPlaytest") >= 0;
            bool lowAltitudePlaytest = !profile && Array.IndexOf(args, "-lowAltitudePlaytest") >= 0;
            bool terrainPlaytest = !profile && Array.IndexOf(args, "-terrainPlaytest") >= 0;
            bool runwayVerificationPlaytest = !profile && Array.IndexOf(args, "-runwayVerificationPlaytest") >= 0;
            bool arrivalSpacingPlaytest = !profile && Array.IndexOf(args, "-arrivalSpacingPlaytest") >= 0;
            if (!profile && !coordinationPlaytest && !lowAltitudePlaytest && !terrainPlaytest && !runwayVerificationPlaytest && !arrivalSpacingPlaytest &&
                Array.IndexOf(args, "-radarPlaytest") < 0) return null;

            var flights = new Aircraft[40];
            var profiles = new[] { AircraftPerformance.Light, AircraftPerformance.Medium, AircraftPerformance.Heavy };
            for (int i = 0; i < flights.Length; i++)
            {
                int row = i / 8, column = i % 8;
                int altitude = row * 700 + i % 3 * 200 + 3000;
                if (lowAltitudePlaytest || terrainPlaytest || runwayVerificationPlaytest)
                    altitude = i switch { 0 => 1750, 1 => 2400, 8 => 1600, _ => altitude };
                if (terrainPlaytest || runwayVerificationPlaytest)
                    altitude = i switch { 9 => 1400, 26 => 2500, _ => altitude };
                flights[i] = new Aircraft($"ATC{i + 1:00}", new Position(column * 7 - 24.5, row * 10 - 20),
                    (row + column) % 2 == 0 ? 90 : 270, altitude, 185 + i % 5 * 10,
                    profiles[i % profiles.Length], hasFlightPlan: i % 10 != 9,
                    owner: (i % 4) switch { 1 => TrackOwner.Adjacent, 3 => TrackOwner.Unowned, _ => TrackOwner.Approach },
                    hasAdsb: i % 8 != 0);
            }
            if (runwayVerificationPlaytest)
            {
                flights[28] = new Aircraft("ATC29", RunwayEnd.Runway36.AtDistance(10), 0, 2400, 160);
                flights[12] = new Aircraft("ATC13", RunwayEnd.Runway18.AtDistance(10), 180, 2400, 160);
            }
            if (arrivalSpacingPlaytest)
            {
                flights[0] = new Aircraft("ATC01", RunwayEnd.Runway18.AtDistance(5), 180, 1500, 150, AircraftPerformance.Heavy);
                flights[1] = new Aircraft("ATC02", RunwayEnd.Runway18.AtDistance(11.5), 180, 3450, 200, AircraftPerformance.Light);
            }
            model = new Simulation(flights);
            if (!profile)
            {
                // Freeze the end-of-benchmark traffic for repeatable inspection and selection.
                if (!arrivalSpacingPlaytest) model.Advance((WarmupFrames + SampleFrames) * FrameStep, TimeScale);
                if (coordinationPlaytest) model = CreateCoordinationPlaytest(flights);
                if (!arrivalSpacingPlaytest) model.ReceiveTrackHandoff("ATC02");
                model.Paused = true;
                return null;
            }
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Application.runInBackground = true;
            return new RadarBenchmark(Path.GetFullPath(args[flag + 1]));
        }

        private static Simulation CreateCoordinationPlaytest(Aircraft[] flights)
        {
            flights[2] = new Aircraft("ATC03", new Position(0, 9), 180, 2700, 160);
            var departureScenario = new ScenarioDefinition("coordination-playtest", "Coordination Playtest", 30,
                Array.Empty<ScenarioArrival>(), new[] { new ScenarioDeparture("ATC04", 0, "WEST OUT") });
            Simulation departureRun = departureScenario.CreateSimulation(42);
            Aircraft departure = departureRun.Find("ATC04");
            departureRun.ClearTakeoff(departure.Callsign);
            for (int second = 0; second < 900 && !departureRun.CanHandOff(departure) && !departureRun.Finished; second++)
                departureRun.Advance(1);
            flights[3] = departure;
            Aircraft inbound = flights[4];
            flights[4] = new Aircraft(inbound.Callsign, inbound.Position, inbound.Heading, inbound.Altitude,
                inbound.Airspeed, inbound.Performance, owner: TrackOwner.Departure, hasAdsb: inbound.HasAdsb);
            var model = new Simulation(flights);
            model.ClearApproach("ATC03");
            model.ReceiveTrackHandoff("ATC05");
            return model;
        }

        public long StartFrame()
        {
            ScopeTicks = 0;
            return Stopwatch.GetTimestamp();
        }

        public void FinishScope(long start) => ScopeTicks = Stopwatch.GetTimestamp() - start;

        public void FinishFrame(long start, long afterCore, long afterRefresh, Simulation model)
        {
            if (frame >= WarmupFrames)
            {
                samples[frame - WarmupFrames] = new Sample(Time.unscaledDeltaTime * 1000,
                    ToMilliseconds(afterCore - start), ToMilliseconds(afterRefresh - afterCore),
                    ToMilliseconds(ScopeTicks), allocations.Valid && allocations.Count > 0 ? allocations.LastValue : -1);
            }
            frame++;
            if (frame == WarmupFrames + SampleFrames)
            {
                WriteResults(model);
                allocations.Dispose();
                Application.Quit();
            }
        }

        private void WriteResults(Simulation model)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            using var output = new StreamWriter(outputPath);
            output.WriteLine("frame_ms,core_ms,refresh_ms,scope_ms,gc_frame_bytes");
            foreach (Sample sample in samples)
                output.WriteLine(FormattableString.Invariant($"{sample.Frame:F6},{sample.Core:F6},{sample.Refresh:F6},{sample.Scope:F6},{sample.Bytes}"));

            int active = 0;
            foreach (Aircraft flight in model.Aircraft)
                if (flight.IsActive) active++;
            UnityEngine.Debug.Log($"Radar benchmark complete. {active}/{model.TotalFlights} active, {model.ElapsedTicks} ticks, " +
                $"{model.Warnings.Count} warnings, {model.Conflicts.Count} breaches. " +
                $"{Screen.width}x{Screen.height}, {SystemInfo.processorType}, {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}.");
        }

        private static double ToMilliseconds(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        private readonly struct Sample
        {
            public readonly double Frame, Core, Refresh, Scope;
            public readonly long Bytes;
            public Sample(double frame, double core, double refresh, double scope, long bytes)
            {
                Frame = frame;
                Core = core;
                Refresh = refresh;
                Scope = scope;
                Bytes = bytes;
            }
        }
    }
}
