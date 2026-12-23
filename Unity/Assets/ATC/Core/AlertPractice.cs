using System;
using System.Collections.Generic;
using System.Linq;

namespace ATC.Core
{
    public enum AlertPracticeKind { Traffic, LowAltitude, Terrain, WrongRunway }
    public enum AlertPracticeStep { Acknowledge, Resolve, Verify, Completed, Retry }

    public sealed class AlertPractice
    {
        private const int VerificationSeconds = 3;
        private readonly RadarAlert alert;
        private readonly Aircraft partner;
        private long? clearSince;
        private bool acknowledged;
        private bool vectorIssued;

        public Simulation Model { get; }
        public AlertPracticeKind Kind { get; }
        public Aircraft Primary { get; }
        public AlertPracticeStep Step { get; private set; }
        public string Name => TitleFor(Kind);

        public AlertPractice(AlertPracticeKind kind, bool addBackgroundTraffic = false)
        {
            Kind = kind;
            (Primary, alert) = kind switch
            {
                AlertPracticeKind.Traffic => (new Aircraft("BAY11", new Position(-4, 14), 90, 4000, 240), RadarAlert.Traffic),
                AlertPracticeKind.LowAltitude => (new Aircraft("LOW21", new Position(12, 10), 180, 1600, 160), RadarAlert.LowAltitude),
                AlertPracticeKind.Terrain => (new Aircraft("RIDGE31", new Position(-15, 9), 90, 2500, 180), RadarAlert.Terrain),
                AlertPracticeKind.WrongRunway => (new Aircraft("RWY41", RunwayEnd.Runway36.AtDistance(7), 0, 2000, 160), RadarAlert.RunwayVerification),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            var flights = new List<Aircraft> { Primary };
            if (kind == AlertPracticeKind.Traffic)
            {
                partner = new Aircraft("CAPE12", new Position(4, 14), 270, 4000, 240);
                flights.Add(partner);
            }
            if (addBackgroundTraffic)
                for (int i = 0; flights.Count < 40; i++)
                    flights.Add(new Aircraft($"BG{i + 1:00}", new Position(-24 + i % 7 * 7, -27 + i / 7 * 5), 90, 12000, 160));
            Model = new Simulation(flights) { Paused = true };
        }

        public static string TitleFor(AlertPracticeKind kind) => kind switch
        {
            AlertPracticeKind.Traffic => "Traffic",
            AlertPracticeKind.LowAltitude => "Low altitude",
            AlertPracticeKind.Terrain => "Terrain",
            AlertPracticeKind.WrongRunway => "Wrong runway",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public string CorrectionPrompt => Kind switch
        {
            AlertPracticeKind.Traffic => "Vector BAY11 or CAPE12 to separate their paths. Resume to verify.",
            AlertPracticeKind.LowAltitude => "Vector LOW21 to climb above the displayed altitude floor. Resume to verify.",
            AlertPracticeKind.Terrain => "Vector RIDGE31 above the terrain floor or away from West Ridge. Resume to verify.",
            _ => "Vector RWY41 off the Runway 36 final and resume to verify."
        };

        public CommandResult IssueVector(Aircraft flight, double? heading, double? altitude, double? speed)
        {
            Observe();
            bool changed = heading.HasValue && Math.Abs(Navigation.HeadingDelta(flight.TargetHeading, heading.Value)) > 0.01 ||
                altitude.HasValue && Math.Abs(flight.TargetAltitude - altitude.Value) > 0.01 ||
                speed.HasValue && Math.Abs(flight.TargetSpeed - speed.Value) > 0.01;
            CommandResult result = Model.AmendClearance(flight.Callsign, heading, altitude, speed);
            if (result.Accepted && changed && (flight == Primary || flight == partner)) vectorIssued = true;
            Observe();
            return result;
        }

        public void Observe()
        {
            if (Step is AlertPracticeStep.Completed or AlertPracticeStep.Retry) return;
            if (!Primary.IsAirborne || (partner != null && !partner.IsAirborne) ||
                (Kind == AlertPracticeKind.WrongRunway && RunwayEnd.Runway36.DistanceToThreshold(Primary.Position.North) <= 0))
            {
                End(AlertPracticeStep.Retry);
                return;
            }

            SeparationStatus traffic = SeparationStatus.Clear;
            if (Kind == AlertPracticeKind.Traffic)
            {
                if (Model.Conflicts.Any(pair => pair.First == Primary.Callsign && pair.Second == partner.Callsign))
                    traffic = SeparationStatus.Breach;
                else if (Model.Warnings.Any(pair => pair.First == Primary.Callsign && pair.Second == partner.Callsign))
                    traffic = SeparationStatus.Warning;
            }
            bool active = Kind == AlertPracticeKind.Traffic ? traffic != SeparationStatus.Clear :
                (Model.GetRadarAlerts(Primary) & alert) != 0;
            if (active)
            {
                clearSince = null;
                acknowledged = Kind == AlertPracticeKind.Traffic ? Model.IsTrafficAlertAcknowledged(Primary, partner, traffic) :
                    (Model.GetAcknowledgedRadarAlerts(Primary) & alert) != 0;
                Step = acknowledged ? AlertPracticeStep.Resolve : AlertPracticeStep.Acknowledge;
                return;
            }

            if (!acknowledged || !vectorIssued)
            {
                End(AlertPracticeStep.Retry);
                return;
            }
            clearSince ??= Model.ElapsedTicks;
            Step = AlertPracticeStep.Verify;
            if (Model.ElapsedTicks - clearSince.Value >= VerificationSeconds / Simulation.StepSeconds)
                End(AlertPracticeStep.Completed);
        }

        private void End(AlertPracticeStep result)
        {
            Step = result;
            Model.Paused = true;
        }
    }
}
