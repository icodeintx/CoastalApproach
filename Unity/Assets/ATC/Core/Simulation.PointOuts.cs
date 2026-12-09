namespace ATC.Core
{
    public sealed partial class Simulation
    {
        public const int PointOutResponseSeconds = 5;
        public const int PointOutDisplaySeconds = 15;

        public bool CanPointOutTrack(Aircraft flight) => IsPositionStaffed(TrackOwner.Adjacent) && flight?.IsAirborne == true &&
            flight.OwnedByApproach && flight.PointOut == TrackPointOut.None;

        public CommandResult PointOutTrack(string callsign)
        {
            if (!IsPositionStaffed(TrackOwner.Adjacent))
                return Result(false, "Adjacent is combined with Approach for this shift.");
            Aircraft flight = Find(callsign);
            if (flight?.IsAirborne != true || !flight.OwnedByApproach)
                return Result(false, "Select an airborne track owned by Approach to point out.");
            if (!CanPointOutTrack(flight))
                return Result(false, $"{flight.Callsign}: point-out is already pending or acknowledged.");

            flight.PointOut = TrackPointOut.Pending;
            flight.PointOutUpdateTick = ticks + ToTicks(PointOutResponseSeconds);
            Record(ShiftCommandKind.PointOutTrack, flight);
            StateRevision++;
            return Result(true, $"{flight.Callsign}: point-out sent to Adjacent.");
        }

        private void UpdatePointOut(Aircraft flight)
        {
            if (flight.PointOutUpdateTick == 0 || ticks < flight.PointOutUpdateTick) return;
            if (flight.PointOut == TrackPointOut.Pending)
            {
                flight.PointOut = TrackPointOut.Acknowledged;
                flight.PointOutUpdateTick = ticks + ToTicks(PointOutDisplaySeconds);
                Log($"{flight.Callsign}: point-out acknowledged by Adjacent.");
                return;
            }
            ClearPointOut(flight);
        }

        private static void ClearPointOut(Aircraft flight)
        {
            flight.PointOut = TrackPointOut.None;
            flight.PointOutUpdateTick = 0;
        }
    }
}
