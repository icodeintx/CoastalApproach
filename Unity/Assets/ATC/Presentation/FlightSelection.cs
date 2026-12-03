using System.Collections.Generic;
using ATC.Core;

namespace ATC.Presentation
{
    internal sealed class FlightSelection
    {
        public Aircraft Flight { get; private set; }

        public void Set(Aircraft flight) => Flight = flight;

        public Aircraft NextActive(IReadOnlyList<Aircraft> flights)
        {
            int index = 0;
            for (int i = 0; i < flights.Count; i++)
                if (flights[i] == Flight) index = i + 1;
            for (int i = 0; i < flights.Count; i++)
            {
                Aircraft next = flights[(index + i) % flights.Count];
                if (next.IsActive) return next;
            }
            return null;
        }
    }
}
