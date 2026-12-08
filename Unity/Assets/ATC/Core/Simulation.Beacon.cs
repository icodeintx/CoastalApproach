using System;

namespace ATC.Core
{
    public sealed partial class Simulation
    {
        public const int BeaconReplySeconds = 2;
        public const int IdentSeconds = 15;
        private const int BeaconCodeCount = 4096;
        private int nextBeaconCode = 4 * 512 + 2 * 64 + 1;

        public static bool IsDiscreteBeaconCode(string code)
        {
            if (code == null || code.Length != 4 || (code[2] == '0' && code[3] == '0')) return false;
            foreach (char digit in code)
                if (digit < '0' || digit > '7') return false;
            return true;
        }

        public bool IsIdentActive(Aircraft flight) => flight?.IsActive == true && flight.IdentUntilTick > ticks;

        public CommandResult AssignBeaconCode(string callsign, string code)
        {
            Aircraft flight = Find(callsign);
            if (flight?.IsActive != true) return Result(false, "Select an active aircraft to assign its beacon code.");
            if (IsHandoffPosition(flight.Owner)) return OwnershipRejection(flight);
            if (!IsDiscreteBeaconCode(code))
                return Result(false, "Use four digits from 0 to 7. A discrete code cannot end in 00.");
            if (BeaconCodeInUse(code, flight))
                return Result(false, $"Beacon code {code} is in use by another active aircraft.");
            if (flight.AssignedBeaconCode == code)
                return Result(true, $"{flight.Callsign} already has beacon code {code} assigned.");

            flight.AssignedBeaconCode = code;
            flight.BeaconReplyTick = flight.ObservedBeaconCode == code ? 0 : ticks + ToTicks(BeaconReplySeconds);
            Record(ShiftCommandKind.BeaconCode, flight, beaconCode: code);
            StateRevision++;
            return Result(true, $"{flight.Callsign}: squawk {code}.");
        }

        public CommandResult RequestIdent(string callsign)
        {
            Aircraft flight = Find(callsign);
            if (flight?.IsActive != true) return Result(false, "Select an active aircraft to request IDENT.");
            if (IsHandoffPosition(flight.Owner)) return OwnershipRejection(flight);
            flight.IdentUntilTick = ticks + ToTicks(IdentSeconds);
            Record(ShiftCommandKind.Ident, flight);
            StateRevision++;
            return Result(true, $"{flight.Callsign}: IDENT reply.");
        }

        private bool BeaconCodeInUse(string code, Aircraft subject)
        {
            foreach (Aircraft flight in aircraft)
                if (flight != subject && flight.IsActive &&
                    (flight.AssignedBeaconCode == code || flight.ObservedBeaconCode == code))
                    return true;
            return false;
        }

        private void InitializeBeacon(Aircraft flight)
        {
            flight.ObservedBeaconCode = "1200";
            flight.AssignedBeaconCode = null;
            flight.BeaconReplyTick = flight.IdentUntilTick = 0;
            if (!flight.HasFlightPlan || !flight.IsActive) return;
            string code = FindAvailableBeaconCode(flight);
            if (code != null) flight.AssignedBeaconCode = flight.ObservedBeaconCode = code;
        }

        private string FindAvailableBeaconCode(Aircraft flight)
        {
            for (int i = 0; i < BeaconCodeCount; i++)
            {
                int candidate = nextBeaconCode;
                nextBeaconCode = (nextBeaconCode + 1) % BeaconCodeCount;
                if ((candidate & 63) == 0) continue;
                string code = Convert.ToString(candidate, 8).PadLeft(4, '0');
                if (!BeaconCodeInUse(code, flight)) return code;
            }
            return null;
        }

        private void ReceiveBeaconReply(Aircraft flight)
        {
            if (!flight.IsActive || flight.BeaconReplyTick != ticks) return;
            flight.ObservedBeaconCode = flight.AssignedBeaconCode;
            flight.BeaconReplyTick = 0;
            Log($"{flight.Callsign} squawking {flight.ObservedBeaconCode}.");
        }
    }
}
