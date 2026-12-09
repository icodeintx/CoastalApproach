namespace ATC.Core
{
    public sealed partial class Simulation
    {
        private SessionCapture sessionCapture;
        private bool useRecordedSurveillance;

        public SessionCapture StartSessionRecording()
        {
            sessionCapture = new SessionCapture(ticks);
            sessionCapture.Command(ShiftCommand.ForLookAhead(ticks, lookAheadSeconds));
            foreach (Aircraft flight in aircraft)
            {
                if (!flight.IsActive) continue;
                if (flight.RadarReport is SurveillanceReport radar) sessionCapture.Report(ticks, flight, radar);
                if (flight.AdsbReport is SurveillanceReport adsb) sessionCapture.Report(ticks, flight, adsb);
            }
            return sessionCapture;
        }

        private void RecordCommand(ShiftCommand command)
        {
            if (recordsCommands) commands.Add(command);
            sessionCapture?.Command(command);
        }

        internal void UseRecordedSurveillance() => useRecordedSurveillance = true;

        internal void ApplyRecordedReport(string callsign, SurveillanceReport report)
        {
            Aircraft flight = Find(callsign);
            if (flight == null) return;
            if (report.Source == SurveillanceSource.Radar) flight.RadarReport = report;
            else flight.AdsbReport = report;
            StateRevision++;
        }
    }
}
