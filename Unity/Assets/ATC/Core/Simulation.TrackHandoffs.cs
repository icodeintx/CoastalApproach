namespace ATC.Core
{
    public sealed partial class Simulation
    {
        public const int AdjacentHandoffResponseSeconds = 8;
        public const int AcceptedHandoffDisplaySeconds = 12;

        public bool CanOfferTrackHandoff(Aircraft flight) => flight?.OwnedByApproach == true &&
            flight.Handoff != TrackHandoff.OutboundPending && IsTransferReady(flight);

        private bool IsTransferReady(Aircraft flight) => flight.Status == FlightStatus.Controlled && flight.DirectFix == null ||
            CanHandOff(flight);

        public CommandResult ReceiveTrackHandoff(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (flight?.IsAirborne != true || flight.Owner != TrackOwner.Adjacent ||
                flight.Handoff == TrackHandoff.InboundPending || flight.DepartureGate != null)
                return Result(false, "Select an airborne adjacent-owned arrival without a pending inbound handoff.");
            Record(ShiftCommandKind.ReceiveTrackHandoff, flight);
            return OfferInboundHandoff(flight);
        }

        private CommandResult OfferInboundHandoff(Aircraft flight)
        {
            SetHandoff(flight, TrackHandoff.InboundPending);
            return Result(true, $"{flight.Callsign}: inbound handoff offered by Adjacent.");
        }

        public CommandResult AcceptTrackHandoff(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (flight?.IsAirborne != true || flight.Handoff != TrackHandoff.InboundPending)
                return Result(false, "Select a track with a pending inbound handoff.");
            flight.Owner = TrackOwner.Approach;
            flight.TransferredToAdjacent = false;
            SetHandoff(flight, TrackHandoff.InboundAccepted, AcceptedHandoffDisplaySeconds);
            Record(ShiftCommandKind.AcceptTrackHandoff, flight);
            return Result(true, $"{flight.Callsign}: inbound handoff accepted by Approach.");
        }

        public CommandResult OfferTrackHandoff(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (!CanOfferTrackHandoff(flight))
                return Result(false, "Select an Approach-owned arrival on vectors or a departure ready at its exit gate.");
            SetHandoff(flight, TrackHandoff.OutboundPending, AdjacentHandoffResponseSeconds);
            Record(ShiftCommandKind.OfferTrackHandoff, flight);
            return Result(true, $"{flight.Callsign}: outbound handoff offered to Adjacent.");
        }

        public CommandResult CancelTrackHandoff(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (flight?.IsActive != true || flight.Handoff != TrackHandoff.OutboundPending)
                return Result(false, "Select a track with a pending outbound handoff.");
            SetHandoff(flight, TrackHandoff.None);
            Record(ShiftCommandKind.CancelTrackHandoff, flight);
            return Result(true, $"{flight.Callsign}: outbound handoff cancelled. Approach retains the track.");
        }

        private void SetHandoff(Aircraft flight, TrackHandoff handoff, int seconds = 0)
        {
            flight.Handoff = handoff;
            flight.HandoffUpdateTick = seconds == 0 ? 0 : ticks + ToTicks(seconds);
            StateRevision++;
        }

        private void UpdateTrackHandoff(Aircraft flight)
        {
            if (flight.HandoffUpdateTick == 0 || ticks < flight.HandoffUpdateTick) return;
            if (flight.Handoff == TrackHandoff.OutboundPending)
            {
                if (!IsTransferReady(flight))
                {
                    SetHandoff(flight, TrackHandoff.None);
                    Log($"{flight.Callsign}: outbound handoff expired. Track is no longer ready for transfer.");
                    return;
                }
                flight.Owner = TrackOwner.Adjacent;
                flight.TransferredToAdjacent = true;
                ClearPointOut(flight);
                SetHandoff(flight, TrackHandoff.OutboundAccepted, AcceptedHandoffDisplaySeconds);
                Log($"{flight.Callsign}: outbound handoff accepted by Adjacent.");
                return;
            }
            if (flight.Handoff == TrackHandoff.OutboundAccepted && flight.DepartureGate != null)
                CompleteDepartureHandoff(flight);
            SetHandoff(flight, TrackHandoff.None);
        }
    }
}
