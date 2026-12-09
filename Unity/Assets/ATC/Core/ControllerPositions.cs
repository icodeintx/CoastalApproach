using System;

namespace ATC.Core
{
    [Flags]
    public enum ControllerPositions
    {
        None = 0,
        Adjacent = 1,
        Tower = 2,
        Departure = 4,
        All = Adjacent | Tower | Departure
    }

    public sealed partial class Simulation
    {
        public ControllerPositions StaffedPositions { get; }

        public bool IsPositionStaffed(TrackOwner position) => position switch
        {
            TrackOwner.Approach => true,
            TrackOwner.Adjacent => (StaffedPositions & ControllerPositions.Adjacent) != 0,
            TrackOwner.Tower => (StaffedPositions & ControllerPositions.Tower) != 0,
            TrackOwner.Departure => (StaffedPositions & ControllerPositions.Departure) != 0,
            _ => false
        };

        internal static bool ArePositionsValid(ControllerPositions positions) =>
            (positions & ~ControllerPositions.All) == 0;

        private void AssignCombinedPosition(Aircraft flight)
        {
            if (IsHandoffPosition(flight.Owner) && !IsPositionStaffed(flight.Owner))
                flight.Owner = TrackOwner.Approach;
        }
    }
}
