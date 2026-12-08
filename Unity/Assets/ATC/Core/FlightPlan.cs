using System;
using System.Linq;
using System.Runtime.Serialization;

namespace ATC.Core
{
    [Flags]
    public enum FlightPlanCondition
    {
        None = 0,
        Emergency = 1,
        RadioFailure = 2,
        Medevac = 4,
        SearchAndRescue = 8
    }

    [DataContract]
    public sealed class FlightPlan
    {
        public const int MaximumRouteLength = 80;
        internal static readonly FlightPlan FiledWithoutDetails = new FlightPlan("", "", "", 0, FlightPlanCondition.None);

        [DataMember(IsRequired = true)] public string Origin { get; private set; }
        [DataMember(IsRequired = true)] public string Destination { get; private set; }
        [DataMember(IsRequired = true)] public string Route { get; private set; }
        [DataMember(IsRequired = true)] public int RequestedAltitude { get; private set; }
        [DataMember(EmitDefaultValue = false)] public FlightPlanCondition Conditions { get; private set; }

        private FlightPlan(string origin, string destination, string route, int requestedAltitude, FlightPlanCondition conditions)
        {
            Origin = origin;
            Destination = destination;
            Route = route;
            RequestedAltitude = requestedAltitude;
            Conditions = conditions;
        }

        internal static string Validate(string origin, string destination, string route, int altitude,
            FlightPlanCondition conditions, bool scenarioPlan, out FlightPlan plan)
        {
            plan = null;
            const FlightPlanCondition supported = FlightPlanCondition.Emergency | FlightPlanCondition.RadioFailure |
                FlightPlanCondition.Medevac | FlightPlanCondition.SearchAndRescue;
            if ((conditions & ~supported) != FlightPlanCondition.None)
                return "Choose from the listed special conditions.";
            if (scenarioPlan && altitude == 0 && string.IsNullOrWhiteSpace(origin) &&
                string.IsNullOrWhiteSpace(destination) && string.IsNullOrWhiteSpace(route))
            {
                plan = new FlightPlan("", "", "", 0, conditions);
                return null;
            }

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

            plan = new FlightPlan(origin, destination, route, altitude, conditions);
            return null;
        }

        private static bool IsAirportCode(string code) => code != null && (code.Length == 3 || code.Length == 4) &&
            code.All(IsCodeCharacter);

        private static bool IsCodeCharacter(char value) =>
            value >= 'A' && value <= 'Z' || value >= '0' && value <= '9';
    }
}
