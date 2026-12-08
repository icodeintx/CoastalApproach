using System;
using System.Linq;
using System.Runtime.Serialization;

namespace ATC.Core
{
    [DataContract]
    public sealed class FlightPlan
    {
        public const int MaximumRouteLength = 80;
        internal static readonly FlightPlan FiledWithoutDetails = new FlightPlan("", "", "", 0);

        [DataMember(IsRequired = true)] public string Origin { get; private set; }
        [DataMember(IsRequired = true)] public string Destination { get; private set; }
        [DataMember(IsRequired = true)] public string Route { get; private set; }
        [DataMember(IsRequired = true)] public int RequestedAltitude { get; private set; }

        private FlightPlan(string origin, string destination, string route, int requestedAltitude)
        {
            Origin = origin;
            Destination = destination;
            Route = route;
            RequestedAltitude = requestedAltitude;
        }

        internal static string Validate(string origin, string destination, string route, int altitude, out FlightPlan plan)
        {
            plan = null;
            origin = origin?.Trim().ToUpperInvariant();
            destination = destination?.Trim().ToUpperInvariant();
            if (!IsAirportCode(origin) || !IsAirportCode(destination))
                return "Enter a 3- or 4-character airport code for both origin and destination.";

            route = route == null ? "" :
                string.Join(" ", route.ToUpperInvariant().Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            if (route.Length > MaximumRouteLength || !route.Any(IsCodeCharacter) ||
                route.Any(c => !IsCodeCharacter(c) && c != ' ' && c != '/' && c != '-' && c != '.'))
                return $"Enter a route of up to {MaximumRouteLength} characters. Use letters, numbers, spaces, slashes, hyphens, or dots.";
            if (altitude < 1000 || altitude > 60000 || altitude % 100 != 0)
                return "Enter a requested altitude from 1,000 to 60,000 ft in 100-ft steps.";

            plan = new FlightPlan(origin, destination, route, altitude);
            return null;
        }

        private static bool IsAirportCode(string code) => code != null && (code.Length == 3 || code.Length == 4) &&
            code.All(IsCodeCharacter);

        private static bool IsCodeCharacter(char value) =>
            value >= 'A' && value <= 'Z' || value >= '0' && value <= '9';
    }
}
