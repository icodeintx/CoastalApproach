using System;

namespace ATC.Core
{
    public sealed class OperationsLesson
    {
        public const string LeadCallsign = "LEAD21";
        public const string ArrivalCallsign = "BAY42";
        public const string DepartureCallsign = "CAPE12";
        public const string HoldFix = "ANCHR";
        public const int HoldAltitude = 3500;
        public const int VectorAltitude = 3300;
        public const int VectorSpeed = 160;

        public enum Step { Hold, LeadApproach, WaitForGap, Takeoff, WaitForRelease, Release,
            WestVector, WaitForTurn, SouthVector, WaitForFinal, ArrivalApproach, WaitForHandoff, Handoff,
            WaitForAcceptance, Landing }

        public Step Current { get; private set; } = Step.Hold;
        public bool IsWaiting => Current is Step.WaitForGap or Step.WaitForRelease or Step.WaitForTurn or
            Step.WaitForFinal or Step.WaitForHandoff or Step.WaitForAcceptance or Step.Landing;
        public int VectorHeading => (int)Math.Round(WindCorrectedHeading) % 360;

        private readonly Simulation model;
        private readonly Aircraft lead, arrival, departure;
        private double WindCorrectedHeading => model.Wind.HeadingForTrack(Current == Step.WestVector ? 270 : 180, VectorSpeed);

        public OperationsLesson(Simulation model)
        {
            this.model = model;
            lead = model.Find(LeadCallsign);
            arrival = model.Find(ArrivalCallsign);
            departure = model.Find(DepartureCallsign);
        }

        public static Simulation CreateSimulation(ControllerPositions positions = ControllerPositions.All)
        {
            HoldingPattern hold = HoldingPattern.Published[0];
            var wind = new Wind(250, 20);
            var definition = new ScenarioDefinition("operations-practice", "Operations Practice", 45, new[]
            {
                new ScenarioArrival(LeadCallsign, 0, "NORTH", new Position(0, 8), 180, 2400, 140),
                new ScenarioArrival(ArrivalCallsign, 0, "EAST", new Position(hold.Fix.East + 2, hold.Fix.North),
                    wind.HeadingForTrack(270, HoldingPattern.AirspeedKnots), HoldAltitude, HoldingPattern.AirspeedKnots)
            }, new[] { new ScenarioDeparture(DepartureCallsign, 0, "SOUTH OUT") }, wind: wind);
            Simulation simulation = definition.CreateSimulation(42, positions: positions);
            simulation.Paused = true;
            return simulation;
        }

        public bool AllowsHold(Aircraft flight, HoldingPattern pattern) =>
            Current == Step.Hold && flight == arrival && pattern.Name == HoldFix;
        public bool AllowsRelease(Aircraft flight) => Current == Step.Release && flight == arrival;
        public bool AllowsVector(Aircraft flight) =>
            flight == arrival && Current is Step.WestVector or Step.SouthVector;
        public bool AllowsRunwayAction(Aircraft flight) => Current switch
        {
            Step.LeadApproach => flight == lead,
            Step.Takeoff or Step.Handoff => flight == departure,
            Step.ArrivalApproach => flight == arrival,
            _ => false
        };

        public bool MatchesVector(double heading, double altitude, double speed) =>
            Math.Abs(Navigation.HeadingDelta(heading, WindCorrectedHeading)) <= 0.5 &&
            altitude == VectorAltitude && speed == VectorSpeed;

        public void VectorIssued()
        {
            if (Current == Step.WestVector) MoveTo(Step.WaitForTurn);
            else if (Current == Step.SouthVector) MoveTo(Step.WaitForFinal);
        }

        public void Observe()
        {
            switch (Current)
            {
                case Step.Hold when arrival.Hold?.Name == HoldFix:
                    MoveTo(Step.LeadApproach);
                    break;
                case Step.LeadApproach when lead.Status == FlightStatus.Approach:
                    MoveTo(Step.WaitForGap);
                    break;
                case Step.WaitForGap when arrival.EstablishedInHold && lead.Status == FlightStatus.Landed &&
                    model.ActiveRunwayStatus != RunwayStatus.Occupied:
                    MoveTo(Step.Takeoff);
                    break;
                case Step.Takeoff when departure.Status == FlightStatus.TakingOff:
                    MoveTo(Step.WaitForRelease);
                    break;
                case Step.WaitForRelease when departure.Status == FlightStatus.Departure &&
                    arrival.HoldingLeg == 0 && arrival.Position.East <= 12.6:
                    MoveTo(Step.Release);
                    break;
                case Step.Release when arrival.Hold == null:
                    MoveTo(Step.WestVector);
                    break;
                case Step.WaitForTurn when arrival.Position.East <= 0.8:
                    MoveTo(Step.SouthVector);
                    break;
                case Step.WaitForFinal when arrival.Position.North <= 11.6 &&
                    Math.Abs(Navigation.HeadingDelta(arrival.GroundTrack, 180)) <= 3:
                    MoveTo(Step.ArrivalApproach);
                    break;
                case Step.ArrivalApproach when arrival.Status == FlightStatus.Approach:
                    MoveTo(Step.WaitForHandoff);
                    break;
                case Step.WaitForHandoff when model.CanHandOff(departure):
                    MoveTo(Step.Handoff);
                    break;
                case Step.Handoff when departure.Status == FlightStatus.HandedOff:
                    MoveTo(Step.Landing);
                    break;
                case Step.Handoff when departure.Handoff == TrackHandoff.OutboundPending:
                    MoveTo(Step.WaitForAcceptance);
                    break;
                case Step.WaitForAcceptance when departure.Status == FlightStatus.HandedOff ||
                    departure.Handoff == TrackHandoff.OutboundAccepted:
                    MoveTo(Step.Landing);
                    break;
                case Step.WaitForAcceptance when departure.Handoff == TrackHandoff.None:
                    MoveTo(Step.WaitForHandoff);
                    break;
            }
        }

        private void MoveTo(Step next)
        {
            Current = next;
            model.Paused = !IsWaiting;
        }
    }
}
