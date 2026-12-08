namespace ATC.Core
{
    public sealed partial class Simulation
    {
        public bool CanEditFlightPlan(Aircraft flight) =>
            flight?.IsActive == true && (flight.OwnedByApproach || flight.Owner == TrackOwner.Unowned);

        public CommandResult SaveFlightPlan(string callsign, string origin, string destination, string route,
            int requestedAltitude, FlightPlanCondition? conditions = null)
        {
            Aircraft flight = Find(callsign);
            if (flight?.IsActive != true) return Result(false, "Select an active track to file or amend a flight plan.");
            if (!CanEditFlightPlan(flight)) return OwnershipRejection(flight);
            string error = FlightPlan.Validate(origin, destination, route, requestedAltitude,
                conditions ?? flight.Plan?.Conditions ?? FlightPlanCondition.None, flight.Plan?.RequestedAltitude == 0,
                out FlightPlan plan);
            if (error != null) return Result(false, error);

            bool amend = flight.HasFlightPlan;
            string reply = "";
            if (flight.AssignedBeaconCode == null)
            {
                string code = FindAvailableBeaconCode(flight);
                if (code == null) return Result(false, "No discrete beacon code is available.");
                flight.AssignedBeaconCode = code;
                flight.BeaconReplyTick = ticks + ToTicks(BeaconReplySeconds);
                reply = $" Squawk {code}.";
            }

            flight.Plan = plan;
            Record(ShiftCommandKind.SaveFlightPlan, flight, plan: plan);
            StateRevision++;
            return Result(true, $"{flight.Callsign}: flight plan {(amend ? "amended" : "filed")}.{reply}");
        }
    }
}
