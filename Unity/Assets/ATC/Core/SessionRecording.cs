using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace ATC.Core
{
    [DataContract]
    public sealed class RecordedReport
    {
        [DataMember] internal long AtTick;
        [DataMember] internal string Callsign;
        [DataMember] private long reportTick;
        [DataMember] private SurveillanceSource source;
        [DataMember] private double east, north, altitude, track, speed, eastRate, northRate;

        internal RecordedReport(long tick, Aircraft flight, SurveillanceReport report)
        {
            AtTick = tick;
            Callsign = flight.Callsign;
            reportTick = report.Tick;
            source = report.Source;
            east = report.Position.East;
            north = report.Position.North;
            altitude = report.Altitude;
            track = report.GroundTrack;
            speed = report.GroundSpeed;
            eastRate = report.GroundVelocity.East;
            northRate = report.GroundVelocity.North;
        }

        internal SurveillanceReport Report => new SurveillanceReport(source, reportTick, new Position(east, north),
            altitude, track, speed, new Position(eastRate, northRate));
    }

    [DataContract]
    public sealed class SessionNote
    {
        [DataMember] public long Tick { get; private set; }
        [DataMember] public string Text { get; private set; }
        [DataMember] public bool Accepted { get; private set; }

        internal SessionNote(long tick, string text, bool accepted)
        {
            Tick = tick;
            Text = text;
            Accepted = accepted;
        }
    }

    [DataContract]
    public sealed class SessionView
    {
        [DataMember] internal long Tick;
        [DataMember] public string Data { get; private set; }

        internal SessionView(long tick, string data)
        {
            Tick = tick;
            Data = data;
        }
    }

    [DataContract]
    public sealed class SessionRecording
    {
        internal const int MaximumReports = 300000;
        internal const int MaximumEvents = 40000;
        private const int CurrentVersion = 1;

        [DataMember] private int version = CurrentVersion;
        [DataMember] public string Origin { get; private set; }
        [DataMember] public ShiftCheckpoint InitialCheckpoint { get; private set; }
        [DataMember] public long StartTick { get; private set; }
        [DataMember] public long EndTick { get; private set; }
        [DataMember] internal RecordedReport[] Reports;
        [DataMember] internal ShiftCommand[] Commands;
        [DataMember] internal SessionView[] Views;
        [DataMember] internal SessionNote[] Notes;

        internal SessionRecording(string origin, ShiftCheckpoint checkpoint, long start, long end,
            RecordedReport[] reports, ShiftCommand[] commands, SessionView[] views, SessionNote[] notes)
        {
            Origin = origin;
            InitialCheckpoint = checkpoint;
            StartTick = start;
            EndTick = end;
            Reports = reports;
            Commands = commands;
            Views = views;
            Notes = notes;
        }

        public void Save(string path)
        {
            Validate();
            string target = Path.GetFullPath(path), temporary = target + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            try
            {
                using (var file = File.Create(temporary))
                using (var zip = new GZipStream(file, CompressionLevel.Fastest))
                    Serializer().WriteObject(zip, this);
                if (File.Exists(target)) File.Replace(temporary, target, null);
                else File.Move(temporary, target);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        public static SessionRecording Load(string path)
        {
            using var file = File.OpenRead(path);
            using var zip = new GZipStream(file, CompressionMode.Decompress);
            if (!(Serializer().ReadObject(zip) is SessionRecording recording))
                throw new FormatException("The replay file is empty.");
            recording.Validate();
            return recording;
        }

        private static DataContractJsonSerializer Serializer() => new DataContractJsonSerializer(typeof(SessionRecording),
            new DataContractJsonSerializerSettings { MaxItemsInObjectGraph = 6000000 });

        private void Validate()
        {
            if (version != CurrentVersion || string.IsNullOrWhiteSpace(Origin) || Origin.Length > 2048 ||
                StartTick < 0 || EndTick < StartTick || EndTick - StartTick > SessionCapture.MaximumTicks ||
                Reports == null || Reports.Length > MaximumReports || Commands == null || Commands.Length > MaximumEvents ||
                Views == null || Views.Length == 0 || Views.Length > MaximumEvents || Notes == null || Notes.Length > MaximumEvents)
                throw new FormatException("The replay file has an unsupported format or size.");
            if (!Ordered(Reports, item => item.AtTick) || !Ordered(Commands, item => item.Tick) ||
                !Ordered(Views, item => item.Tick) || !Ordered(Notes, item => item.Tick) ||
                Views[0].Tick != StartTick || Views.Any(view => string.IsNullOrWhiteSpace(view.Data) || view.Data.Length > 4096))
                throw new FormatException("The replay timeline is invalid.");
        }

        private bool Ordered<T>(T[] timeline, Func<T, long> timestamp) where T : class
        {
            long previous = StartTick;
            foreach (T item in timeline)
            {
                if (item == null) return false;
                long tick = timestamp(item);
                if (tick < previous || tick > EndTick) return false;
                previous = tick;
            }
            return true;
        }
    }

    public sealed class SessionCapture
    {
        internal const long MaximumTicks = 36000;
        private readonly List<RecordedReport> reports = new List<RecordedReport>();
        private readonly List<ShiftCommand> commands = new List<ShiftCommand>();
        private readonly List<SessionView> views = new List<SessionView>();
        private readonly List<SessionNote> notes = new List<SessionNote>();
        private readonly long start;
        private long? cutoff;

        internal SessionCapture(long start) => this.start = start;

        public bool AtLimit(long tick) => cutoff.HasValue || tick - start >= MaximumTicks;

        private bool Accept(long tick, int count, int maximum)
        {
            if (AtLimit(tick)) return false;
            if (count < maximum) return true;
            cutoff = tick;
            return false;
        }

        internal void Report(long tick, Aircraft flight, SurveillanceReport report)
        {
            if (Accept(tick, reports.Count, SessionRecording.MaximumReports)) reports.Add(new RecordedReport(tick, flight, report));
        }

        internal void Command(ShiftCommand command)
        {
            if (Accept(command.Tick, commands.Count, SessionRecording.MaximumEvents)) commands.Add(command);
        }

        public void View(long tick, string data)
        {
            if (Accept(tick, views.Count, SessionRecording.MaximumEvents)) views.Add(new SessionView(tick, data));
        }

        public void Note(long tick, string text, bool accepted)
        {
            if (Accept(tick, notes.Count, SessionRecording.MaximumEvents)) notes.Add(new SessionNote(tick, text, accepted));
        }

        public SessionRecording Snapshot(string origin, ShiftCheckpoint checkpoint, long tick)
        {
            long end = Math.Min(tick, Math.Min(start + MaximumTicks - 1, (cutoff ?? long.MaxValue) - 1));
            return new SessionRecording(origin, checkpoint, start, end, reports.Where(item => item.AtTick <= end).ToArray(),
                commands.Where(item => item.Tick <= end).ToArray(), views.Where(item => item.Tick <= end).ToArray(),
                notes.Where(item => item.Tick <= end).ToArray());
        }
    }

    public sealed class SessionPlayer
    {
        private readonly SessionRecording recording;
        private int command, report, view, note;
        private readonly List<SessionNote> recent = new List<SessionNote>();

        public Simulation Model { get; }
        public string View { get; private set; }
        public IReadOnlyList<SessionNote> RecentActions => recent;
        public long RemainingTicks => recording.EndTick - Model.ElapsedTicks;

        public SessionPlayer(SessionRecording recording, Simulation model)
        {
            this.recording = recording;
            Model = model;
            if (model.ElapsedTicks != recording.StartTick)
                throw new FormatException("The replay start does not match the recorded shift.");
            model.UseRecordedSurveillance();
            model.Paused = false;
            ApplyAtCurrentTick();
        }

        public void Advance(int ticks)
        {
            long target = Model.ElapsedTicks + Math.Min(ticks, RemainingTicks);
            while (Model.ElapsedTicks < target)
            {
                long previous = Model.ElapsedTicks;
                Model.Advance(Simulation.StepSeconds);
                if (Model.ElapsedTicks == previous) throw new FormatException("The replay ended before its recorded time.");
                ApplyAtCurrentTick();
            }
        }

        private void ApplyAtCurrentTick()
        {
            long tick = Model.ElapsedTicks;
            while (command < recording.Commands.Length && recording.Commands[command].Tick == tick)
            {
                ShiftCommand item = recording.Commands[command++];
                if (!item.Apply(Model).Accepted)
                    throw new FormatException($"The recorded {item.Kind} action could not be replayed.");
            }
            while (report < recording.Reports.Length && recording.Reports[report].AtTick == tick)
            {
                RecordedReport item = recording.Reports[report++];
                Model.ApplyRecordedReport(item.Callsign, item.Report);
            }
            while (view < recording.Views.Length && recording.Views[view].Tick == tick)
                View = recording.Views[view++].Data;
            while (note < recording.Notes.Length && recording.Notes[note].Tick == tick)
            {
                recent.Insert(0, recording.Notes[note++]);
                if (recent.Count > 16) recent.RemoveAt(recent.Count - 1);
            }
        }
    }
}
