using System;
using System.IO;
using System.Diagnostics;
using ATC.Core;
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
        private int frame;
        private long previousAllocation;
        public long ScopeTicks { get; private set; }

        private RadarBenchmark(string outputPath) => this.outputPath = outputPath;

        public static RadarBenchmark TryStart(out Simulation model)
        {
            model = null;
            if (Application.isEditor) return null;
            string[] args = Environment.GetCommandLineArgs();
            int flag = Array.IndexOf(args, "-profileRadar");
            if (flag < 0 || flag + 1 >= args.Length) return null;

            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Application.runInBackground = true;
            var flights = new Aircraft[40];
            var profiles = new[] { AircraftPerformance.Light, AircraftPerformance.Medium, AircraftPerformance.Heavy };
            for (int i = 0; i < flights.Length; i++)
            {
                int row = i / 8, column = i % 8;
                flights[i] = new Aircraft($"ATC{i + 1:00}", new Position(column * 7 - 24.5, row * 10 - 20),
                    (row + column) % 2 == 0 ? 90 : 270, 3000 + row * 700 + i % 3 * 200, 185 + i % 5 * 10,
                    profiles[i % profiles.Length]);
            }
            model = new Simulation(flights);
            return new RadarBenchmark(Path.GetFullPath(args[flag + 1]));
        }

        public long StartFrame()
        {
            ScopeTicks = 0;
            return Stopwatch.GetTimestamp();
        }

        public void FinishScope(long start) => ScopeTicks = Stopwatch.GetTimestamp() - start;

        public void FinishFrame(long start, long afterCore, long afterRefresh, Simulation model)
        {
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            if (frame >= WarmupFrames)
            {
                samples[frame - WarmupFrames] = new Sample(Time.unscaledDeltaTime * 1000,
                    ToMilliseconds(afterCore - start), ToMilliseconds(afterRefresh - afterCore),
                    ToMilliseconds(ScopeTicks), allocated - previousAllocation);
            }
            previousAllocation = allocated;
            frame++;
            if (frame == WarmupFrames + SampleFrames)
            {
                WriteResults(model);
                Application.Quit();
            }
        }

        private void WriteResults(Simulation model)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            using var output = new StreamWriter(outputPath);
            output.WriteLine("frame_ms,core_ms,refresh_ms,scope_ms,main_thread_bytes");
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
