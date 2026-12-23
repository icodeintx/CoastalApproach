using System;

namespace ATC.Core
{
    public enum TrainingExercise { TrackData, WakeSpacing, RunwayClosure, RunwayChange, FirstSolo }

    public static class TrainingExercises
    {
        public static Simulation Create(TrainingExercise exercise)
        {
            Simulation model = exercise switch
            {
                TrainingExercise.TrackData => new Simulation(new[]
                {
                    new Aircraft("GULF21", new Position(0, 9), 180, 2700, 160),
                    new Aircraft("LONE42", new Position(12, 15), 225, 7000, 210, owner: TrackOwner.Adjacent),
                    new Aircraft("COAST7", new Position(-15, 4), 90, 6000, 210, owner: TrackOwner.Departure, hasAdsb: false),
                    new Aircraft("BAY315", new Position(-10, 20), 155, 9000, 200,
                        hasFlightPlan: false, owner: TrackOwner.Unowned)
                }),
                TrainingExercise.WakeSpacing => new Simulation(new[]
                {
                    new Aircraft("LEAD21", RunwayEnd.Runway18.AtDistance(5), 180, 1500, 150, AircraftPerformance.Heavy),
                    new Aircraft("BAY42", RunwayEnd.Runway18.AtDistance(11.5), 180, 3450, 200, AircraftPerformance.Light)
                }),
                TrainingExercise.RunwayClosure => new ScenarioDefinition("closure-training", "Runway Closure Training", 30,
                    new[] { new ScenarioArrival("GULF21", 0, "NORTH", new Position(0, 11.5), 180, 3450, 160) },
                    new[] { new ScenarioDeparture("CAPE12", 0, "SOUTH OUT") })
                    .CreateSimulation(42, closure: new RunwayClosure(15, 45)),
                TrainingExercise.RunwayChange => new Simulation(new[]
                {
                    new Aircraft("GULF21", RunwayEnd.Runway18.AtDistance(9), 180, 2700, 160),
                    new Aircraft("BAY42", RunwayEnd.Runway36.AtDistance(9), 0, 2700, 160)
                }),
                TrainingExercise.FirstSolo => new Simulation(new[]
                {
                    new Aircraft("GULF21", RunwayEnd.Runway18.AtDistance(13), 180, 3300, 170),
                    new Aircraft("BAY42", RunwayEnd.Runway18.AtDistance(21), 180, 3300, 170)
                }, positions: ControllerPositions.None),
                _ => throw new ArgumentOutOfRangeException(nameof(exercise))
            };
            if (exercise == TrainingExercise.TrackData)
            {
                model.ReceiveTrackHandoff("LONE42");
                model.ReceiveTrackHandoff("COAST7");
            }
            model.Paused = true;
            return model;
        }
    }
}
