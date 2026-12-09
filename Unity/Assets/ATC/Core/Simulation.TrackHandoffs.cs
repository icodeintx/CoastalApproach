namespace ATC.Core
{
    public sealed partial class Simulation
    {
        public const int HandoffResponseSeconds = 8;
        public const int AdjacentHandoffResponseSeconds = HandoffResponseSeconds;
        public const int AcceptedHandoffDisplaySeconds = 12;

        public bool CanOfferTrackHandoff(Aircraft flight, TrackOwner target = TrackOwner.Adjacent) =>
            flight?.OwnedByApproach == true && flight.Handoff != TrackHandoff.OutboundPending &&
            IsPositionStaffed(target) && IsTransferReady(flight, target);

        internal static bool IsHandoffPosition(TrackOwner owner) =>
            owner is TrackOwner.Adjacent or TrackOwner.Tower or TrackOwner.Departure;

        private bool IsTransferReady(Aircraft flight, TrackOwner target) => target switch
        {
            TrackOwner.Tower => flight.Status == FlightStatus.Approach,
            TrackOwner.Departure => CanHandOff(flight),
            TrackOwner.Adjacent => flight.Status == FlightStatus.Controlled && flight.DirectFix == null || CanHandOff(flight),
            _ => false
        };

        public CommandResult ReceiveTrackHandoff(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (flight?.IsAirborne != true || !IsHandoffPosition(flight.Owner) || !IsPositionStaffed(flight.Owner) ||
                flight.Handoff == TrackHandoff.InboundPending || flight.DepartureGate != null ||
                flight.Owner == TrackOwner.Tower && flight.Status != FlightStatus.GoAround)
                return Result(false, "No inbound handoff is available for that track.");
            Record(ShiftCommandKind.ReceiveTrackHandoff, flight);
            return OfferInboundHandoff(flight);
        }

        private CommandResult OfferInboundHandoff(Aircraft flight)
        {
            SetHandoff(flight, TrackHandoff.InboundPending, partner: flight.Owner);
            return Result(true, $"{flight.Callsign}: inbound handoff offered by {flight.Owner}.");
        }

        public CommandResult AcceptTrackHandoff(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (flight?.IsAirborne != true || flight.Handoff != TrackHandoff.InboundPending)
                return Result(false, "Select a track with a pending inbound handoff.");
            flight.Owner = TrackOwner.Approach;
            flight.TransferredOutOfApproach = false;
            SetHandoff(flight, TrackHandoff.InboundAccepted, AcceptedHandoffDisplaySeconds);
            Record(ShiftCommandKind.AcceptTrackHandoff, flight);
            return Result(true, $"{flight.Callsign}: Approach accepted the handoff from {flight.HandoffPartner}.");
        }

        public CommandResult OfferTrackHandoff(string callsign, TrackOwner target = TrackOwner.Adjacent)
        {
            Aircraft flight = Find(callsign);
            if (IsHandoffPosition(target) && !IsPositionStaffed(target))
                return Result(false, $"{target} is combined with Approach for this shift.");
            if (!CanOfferTrackHandoff(flight, target))
                return Result(false, target switch
                {
                    TrackOwner.Tower => "Select an Approach-owned arrival cleared for final.",
                    TrackOwner.Departure => "Select an Approach-owned departure ready at its exit gate.",
                    _ => "Select an Approach-owned arrival on vectors or a departure ready at its exit gate."
                });
            SetHandoff(flight, TrackHandoff.OutboundPending, HandoffResponseSeconds, target);
            Record(ShiftCommandKind.OfferTrackHandoff, flight, handoffPosition: target);
            return Result(true, $"{flight.Callsign}: outbound handoff offered to {target}.");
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

        private void SetHandoff(Aircraft flight, TrackHandoff handoff, int seconds = 0, TrackOwner? partner = null)
        {
            flight.Handoff = handoff;
            flight.HandoffPartner = handoff == TrackHandoff.None ? null : partner ?? flight.HandoffPartner;
            flight.HandoffUpdateTick = seconds == 0 ? 0 : ticks + ToTicks(seconds);
            StateRevision++;
        }

        private void UpdateTrackHandoff(Aircraft flight)
        {
            if (flight.HandoffUpdateTick == 0 || ticks < flight.HandoffUpdateTick) return;
            if (flight.Handoff == TrackHandoff.OutboundPending)
            {
                TrackOwner target = flight.HandoffPartner.Value;
                if (!IsTransferReady(flight, target))
                {
                    SetHandoff(flight, TrackHandoff.None);
                    Log($"{flight.Callsign}: outbound handoff expired. Track is no longer ready for transfer.");
                    return;
                }
                flight.Owner = target;
                flight.TransferredOutOfApproach = target != TrackOwner.Tower;
                ClearPointOut(flight);
                SetHandoff(flight, TrackHandoff.OutboundAccepted, AcceptedHandoffDisplaySeconds);
                Log($"{flight.Callsign}: outbound handoff accepted by {target}.");
                return;
            }
            if (flight.Handoff == TrackHandoff.OutboundAccepted && flight.DepartureGate != null)
                CompleteDepartureHandoff(flight);
            SetHandoff(flight, TrackHandoff.None);
        }
    }
}
