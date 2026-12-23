using ATC.Core;

var checks = new (string Name, Action Run)[]
{
    ("Approach controls its tracks and can acquire unowned traffic", () =>
    {
        var unowned = new Aircraft("FREE", new Position(0, 15), 180, 3000, 180, owner: TrackOwner.Unowned);
        var adjacent = new Aircraft("ADJ", new Position(10, 15), 180, 4000, 180, owner: TrackOwner.Adjacent);
        var simulation = new Simulation(new[] { unowned, adjacent }) { Paused = true };
        True(!simulation.IssueVector("FREE", 180, 3000, 170).Accepted);
        True(!simulation.AcquireTrack("ADJ").Accepted && !simulation.ClearDirect("ADJ", "HARBX").Accepted);
        True(!simulation.AssignBeaconCode("ADJ", "0456").Accepted && !simulation.RequestIdent("ADJ").Accepted);
        True(simulation.AcquireTrack("FREE").Accepted && unowned.OwnedByApproach);
        True(simulation.IssueVector("FREE", 180, 3000, 170).Accepted);
        True(adjacent.Owner == TrackOwner.Adjacent);
    }),
    ("Partial clearances preserve untouched assignments and routes through saves and replay", () =>
    {
        var definition = new ScenarioDefinition("partial-clearance", "Partial Clearance", 30, new[]
        {
            new ScenarioArrival("TEST21", 0, "NORTH", new Position(-2, 16), 160, 4000, 190)
        });
        var model = definition.CreateSimulation(42);
        var capture = model.StartSessionRecording();
        var flight = model.Find("TEST21");
        True(model.ClearDirect(flight.Callsign, "HARBX").Accepted);
        double directHeading = flight.TargetHeading;
        var speed = model.AmendClearance(flight.Callsign, null, null, 160);
        True(speed.Accepted && speed.Message == "TEST21: speed 160 kt.");
        True(flight.DirectFix?.Name == "HARBX" && flight.TargetHeading == directHeading && flight.TargetAltitude == 4000);
        True(!model.AmendClearance(flight.Callsign, 210, double.NaN, null).Accepted);
        True(flight.DirectFix?.Name == "HARBX" && flight.TargetSpeed == 160);
        True(model.AmendClearance(flight.Callsign, null, 3500, null).Accepted && flight.DirectFix?.Name == "HARBX");

        var serializer = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(ShiftCheckpoint));
        using var saved = new MemoryStream();
        serializer.WriteObject(saved, model.CreateCheckpoint(42));
        saved.Position = 0;
        var restored = ((ShiftCheckpoint)serializer.ReadObject(saved)!).Restore(definition, ShiftDifficulty.Standard);
        var restoredFlight = restored.Find(flight.Callsign);
        True(restoredFlight.DirectFix?.Name == "HARBX" && restoredFlight.TargetAltitude == 3500 && restoredFlight.TargetSpeed == 160);

        True(model.AmendClearance(flight.Callsign, 0, null, 150).Accepted);
        True(flight.DirectFix == null && flight.TargetHeading == 0 && flight.TargetAltitude == 3500 && flight.TargetSpeed == 150);
        var player = new SessionPlayer(capture.Snapshot("partial clearance", null, model.ElapsedTicks),
            definition.CreateSimulation(42));
        var replayFlight = player.Model.Find(flight.Callsign);
        True(replayFlight.DirectFix == null && replayFlight.TargetHeading == 0 &&
            replayFlight.TargetAltitude == 3500 && replayFlight.TargetSpeed == 150);
    }),
    ("Terminating ownership keeps the track, guidance and beacon, and replays reacquisition", () =>
    {
        var scenario = new ScenarioDefinition("terminate-track", "Terminate Track", 30, new[]
        {
            new ScenarioArrival("APP", 0, "WEST", new Position(-10, 15), 90, 5500, 180),
            new ScenarioArrival("ADJ", 0, "EAST", new Position(20, 15), 270, 7500, 180, inboundHandoff: true)
        }, new[] { new ScenarioDeparture("GROUND", 0, "WEST OUT") });
        var sim = scenario.CreateSimulation(42, ShiftDifficulty.Standard);
        var flight = sim.Find("APP");
        string beacon = flight.ObservedBeaconCode;
        True(!sim.TerminateTrack("GROUND").Accepted && !sim.TerminateTrack("ADJ").Accepted);
        True(sim.OfferTrackHandoff("APP").Accepted && sim.PointOutTrack("APP").Accepted);
        True(sim.ClearDirect("APP", "HARBX").Accepted && sim.TerminateTrack("APP").Accepted);
        True(flight.IsActive && flight.TrackTerminated && flight.Owner == TrackOwner.Unowned);
        True(flight.DirectFix.Name == "HARBX" && flight.FlightPlanMatched && flight.ObservedBeaconCode == beacon);
        True(flight.Handoff == TrackHandoff.None && flight.PointOut == TrackPointOut.None);
        True(!sim.TerminateTrack("APP").Accepted && !sim.IssueVector("APP", 90, 5000, 180).Accepted);
        True(!sim.ClearApproach("APP").Accepted && !sim.OfferTrackHandoff("APP").Accepted);

        sim.Advance(20);
        True(flight.Position.East > -10 && flight.DirectFix.Name == "HARBX");
        True(flight.Owner == TrackOwner.Unowned && sim.HandedOff == 0 && sim.Exited == 0 && sim.Score == 0);
        var restored = sim.CreateCheckpoint(42).Restore(scenario, ShiftDifficulty.Standard).Find("APP");
        True(restored.TrackTerminated && restored.Owner == TrackOwner.Unowned && restored.DirectFix.Name == "HARBX");
        Near(flight.Position.East, restored.Position.East);
        True(sim.AcquireTrack("APP").Accepted && !flight.TrackTerminated);
        True(sim.IssueVector("APP", 90, 5000, 180).Accepted);
        restored = sim.CreateCheckpoint(42).Restore(scenario, ShiftDifficulty.Standard).Find("APP");
        True(restored.OwnedByApproach && !restored.TrackTerminated && restored.TargetAltitude == 5000);
    }),
    ("Flight-plan filing and amendment preserve clearances and replay beacon correlation", () =>
    {
        var definition = new ScenarioDefinition("flight-plans", "Flight Plans", 30, new[]
        {
            new ScenarioArrival("NEW", 0, "WEST", new Position(-10, 15), 90, 5500, 180, hasFlightPlan: false),
            new ScenarioArrival("FILED", 0, "EAST", new Position(20, 15), 270, 7500, 180),
            new ScenarioArrival("OTHER", 0, "SOUTH", new Position(0, -10), 0, 6500, 180, inboundHandoff: true)
        });
        var sim = definition.CreateSimulation(42);
        var track = sim.Find("NEW");
        var filed = sim.Find("FILED");
        string existingCode = filed.AssignedBeaconCode;
        True(!track.HasFlightPlan && track.ObservedBeaconCode == "1200");
        True(!sim.SaveFlightPlan("NEW", "XX", "KBAY", "DCT", 5000).Accepted);
        True(!sim.SaveFlightPlan("NEW", "KDAL", "KBAY", "DCT @", 5000).Accepted);
        True(!sim.SaveFlightPlan("NEW", "KDAL", "KBAY", "DCT", 5050).Accepted);
        True(!sim.SaveFlightPlan("OTHER", "KDAL", "KBAY", "DCT", 5000).Accepted);
        True(track.AssignedBeaconCode == null && !track.HasFlightPlan);
        True(sim.ClearDirect("NEW", "HARBX").Accepted);
        True(sim.SaveFlightPlan("NEW", " kdal ", "kbay", "dct\n harbx", 5000).Accepted);
        string? assigned = track.AssignedBeaconCode;
        True(track.HasFlightPlan && Simulation.IsDiscreteBeaconCode(assigned) && assigned != existingCode);
        True(track.BeaconChangePending && !track.FlightPlanMatched && track.ObservedBeaconCode == "1200");
        True(track.Plan.Origin == "KDAL" && track.Plan.Route == "DCT HARBX" &&
            track.TargetAltitude == 5500 && track.DirectFix.Name == "HARBX");
        True(sim.SaveFlightPlan("FILED", "KAUS", "KBAY", "DCT", 6600).Accepted &&
            filed.AssignedBeaconCode == existingCode && filed.FlightPlanMatched);
        sim.Advance(Simulation.BeaconReplySeconds);
        True(track.FlightPlanMatched && track.ObservedBeaconCode == assigned);
        True(sim.SaveFlightPlan("NEW", "KDAL", "KSEA", "DCT INLET", 7200).Accepted);
        True(track.FlightPlanMatched && track.AssignedBeaconCode == assigned && !track.BeaconChangePending &&
            track.TargetAltitude == 5500 && track.DirectFix.Name == "HARBX");

        var serializer = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(ShiftCheckpoint));
        using var saved = new MemoryStream();
        serializer.WriteObject(saved, sim.CreateCheckpoint(42));
        saved.Position = 0;
        var restored = ((ShiftCheckpoint)serializer.ReadObject(saved)!).Restore(definition, ShiftDifficulty.Standard).Find("NEW");
        True(restored.Plan.Destination == "KSEA" && restored.Plan.RequestedAltitude == 7200 &&
            restored.FlightPlanMatched && restored.AssignedBeaconCode == assigned && restored.DirectFix.Name == "HARBX");
    }),
    ("Surveillance reports sample independently and fusion uses the freshest report across 40 tracks", () =>
    {
        var arrivals = Enumerable.Range(0, 40).Select(i => new ScenarioArrival($"ATC{i + 1:00}", 0, "SECTOR",
            new Position(-24.47 + i % 8 * 7, -20 + i / 8 * 10), 90, 5500, 180, hasAdsb: i % 8 != 0));
        var sim = new ScenarioDefinition("surveillance", "Surveillance", 30, arrivals).CreateSimulation(42);
        var equipped = sim.Find("ATC02");
        var radarOnly = sim.Find("ATC01");
        var firstRadar = sim.GetSurveillanceReport(equipped, SurveillanceMode.Radar)!.Value;
        Near(-17.45, firstRadar.Position.East);
        Near(equipped.Position.East, sim.GetSurveillanceReport(equipped, SurveillanceMode.Fused)!.Value.Position.East);
        True(sim.Aircraft.Count(item => sim.GetSurveillanceReport(item, SurveillanceMode.Radar).HasValue) == 40);
        True(sim.Aircraft.Count(item => sim.GetSurveillanceReport(item, SurveillanceMode.Adsb).HasValue) == 35);
        True(sim.GetSurveillanceReport(radarOnly, SurveillanceMode.Fused)!.Value.Source == SurveillanceSource.Radar);

        sim.Advance(Simulation.AdsbUpdateSeconds);
        True(sim.GetSurveillanceReport(equipped, SurveillanceMode.Radar)!.Value.Tick == 0);
        var adsb = sim.GetSurveillanceReport(equipped, SurveillanceMode.Fused)!.Value;
        True(adsb.Source == SurveillanceSource.Adsb && adsb.Tick == sim.ElapsedTicks && adsb.Position.East > firstRadar.Position.East);
        sim.Advance(Simulation.RadarSweepSeconds - Simulation.AdsbUpdateSeconds);
        var sweep = sim.GetSurveillanceReport(equipped, SurveillanceMode.Fused)!.Value;
        True(sweep.Source == SurveillanceSource.Radar && sweep.Tick == sim.ElapsedTicks);
        sim.Advance(0.2);
        True(sim.GetSurveillanceReport(equipped, SurveillanceMode.Fused)!.Value.Source == SurveillanceSource.Adsb);
        True(sim.GetSurveillanceReport(radarOnly, SurveillanceMode.Adsb) == null);
        sim.Paused = true;
        sim.Advance(5);
        True(sim.GetSurveillanceReport(equipped, SurveillanceMode.Radar)!.Value.Tick == sweep.Tick);
    }),
    ("Configurable sensor timing, overlapping outages, and recovery replay across a 40-flight shift", () =>
    {
        var arrivals = Enumerable.Range(0, 40).Select(i => new ScenarioArrival($"ATC{i + 1:00}", i == 39 ? 2 : 0, "SECTOR",
            new Position(-24.5 + i % 8 * 7, -20 + i / 8 * 10), 90, 5500, 180, hasAdsb: i != 0));
        var definition = new ScenarioDefinition("sensor-outages", "Sensor Outages", 30, arrivals);
        var sim = definition.CreateSimulation(42);
        var equipped = sim.Find("ATC02");
        var radarOnly = sim.Find("ATC01");
        var radar = SurveillanceSource.Radar;
        var adsb = SurveillanceSource.Adsb;
        True(!sim.SetSurveillanceIntervals(2, 0.35).Accepted && !sim.SetSurveillanceOutage(radar, 301).Accepted);
        True(sim.SetSurveillanceIntervals(2, 0.5).Accepted);
        sim.Advance(1);
        True(sim.GetSurveillanceReport(equipped, SurveillanceMode.Adsb)!.Value.Tick == 10);
        True(sim.GetSurveillanceReport(equipped, SurveillanceMode.Radar)!.Value.Tick == 0);

        True(sim.SetSurveillanceOutage(radar, 4).Accepted);
        True(sim.GetSurveillanceReport(radarOnly, SurveillanceMode.Fused) == null &&
            sim.GetLastSurveillanceReport(radarOnly)!.Value.Tick == 0);
        True(sim.SetSurveillanceOutage(adsb, 3).Accepted);
        sim.Advance(1);
        True(sim.Aircraft.Count == 40 && sim.GetLastSurveillanceReport(sim.Find("ATC40")) == null);
        True(sim.GetSurveillanceReport(equipped, SurveillanceMode.Fused) == null);
        True(sim.GetLastSurveillanceReport(equipped)!.Value.Tick == 10);
        Near(3, sim.GetSurveillanceStatus(radar).RemainingOutageSeconds);
        sim.Paused = true;
        sim.Advance(2);
        Near(2, sim.GetSurveillanceStatus(adsb).RemainingOutageSeconds);

        var serializer = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(ShiftCheckpoint));
        using var saved = new MemoryStream();
        serializer.WriteObject(saved, sim.CreateCheckpoint(42));
        saved.Position = 0;
        var replay = ((ShiftCheckpoint)serializer.ReadObject(saved)!).Restore(definition, ShiftDifficulty.Standard);
        True(!replay.GetSurveillanceStatus(radar).Online && !replay.GetSurveillanceStatus(adsb).Online);
        Near(0.5, replay.GetSurveillanceStatus(adsb).IntervalSeconds);
        replay.Paused = false;
        replay.Advance(2);
        True(replay.GetSurveillanceStatus(adsb).Online && !replay.GetSurveillanceStatus(radar).Online);
        True(replay.GetSurveillanceReport(replay.Find("ATC40"), SurveillanceMode.Adsb)!.Value.Tick == 40);
        replay.Advance(1);
        True(replay.GetSurveillanceReport(replay.Find("ATC01"), SurveillanceMode.Radar)!.Value.Tick == 50);

        True(sim.SetSurveillanceOutage(radar, 0).Accepted);
        True(sim.GetSurveillanceReport(sim.Find("ATC40"), SurveillanceMode.Radar)!.Value.Tick == 20);
        True(!sim.GetSurveillanceStatus(adsb).Online);
    }),
    ("A 40-aircraft shift coasts from measured velocity, expires estimates and reacquires on a live report", () =>
    {
        var arrivals = Enumerable.Range(0, 40).Select(i => new ScenarioArrival($"ATC{i + 1:00}", i == 39 ? 2 : 0, "SECTOR",
            new Position(-24.5 + i % 8 * 7, -20 + i / 8 * 10), 90, 5500, 180, hasAdsb: i != 0));
        var definition = new ScenarioDefinition("coasting", "Coasting", 30, arrivals);
        var sim = definition.CreateSimulation(42);
        var equipped = sim.Find("ATC02");
        var radarOnly = sim.Find("ATC01");
        sim.Advance(1);
        True(sim.SetSurveillanceOutage(SurveillanceSource.Radar, 30).Accepted);
        True(sim.GetSurveillanceTrack(equipped, SurveillanceMode.Fused)!.Value.State == SurveillanceTrackState.Live);
        True(sim.GetSurveillanceTrack(equipped, SurveillanceMode.Radar, retainTrack: true)!.Value.Report.Source == SurveillanceSource.Adsb);
        True(sim.GetSurveillanceTrack(equipped, SurveillanceMode.Radar)!.Value.State == SurveillanceTrackState.Coasting);
        True(sim.GetSurveillanceTrack(radarOnly, SurveillanceMode.Adsb) == null);
        True(sim.SetSurveillanceOutage(SurveillanceSource.Adsb, 30).Accepted);
        SurveillanceTrack start = sim.GetSurveillanceTrack(equipped, SurveillanceMode.Fused)!.Value;
        True(start.State == SurveillanceTrackState.Coasting && start.Report.Tick == 10);
        True(sim.IssueVector("ATC02", 0, 5000, 160).Accepted);
        sim.Advance(8);
        True(sim.Aircraft.Count == 40 && sim.GetSurveillanceTrack(sim.Find("ATC40"), SurveillanceMode.Fused, true) == null);
        SurveillanceTrack coast = sim.GetSurveillanceTrack(equipped, SurveillanceMode.Fused)!.Value;
        Near(start.Report.Position.East + 0.4, coast.Position.East);
        Near(start.Report.Position.North, coast.Position.North);
        Near(7, coast.CoastSecondsRemaining);
        True(equipped.Position.DistanceTo(coast.Position) > 0.05);
        var replay = sim.CreateCheckpoint(42).Restore(definition, ShiftDifficulty.Standard);
        var replayCoast = replay.GetSurveillanceTrack(replay.Find("ATC02"), SurveillanceMode.Fused)!.Value;
        Near(coast.Position.East, replayCoast.Position.East);
        Near(coast.CoastSecondsRemaining, replayCoast.CoastSecondsRemaining);

        True(sim.SetSurveillanceOutage(SurveillanceSource.Radar, 30).Accepted);
        sim.Advance(7);
        True(sim.GetSurveillanceTrack(equipped, SurveillanceMode.Fused) == null);
        True(sim.GetSurveillanceTrack(radarOnly, SurveillanceMode.Fused) == null);
        var last = sim.GetSurveillanceTrack(equipped, SurveillanceMode.Fused, true)!.Value;
        True(last.State == SurveillanceTrackState.LastKnown && last.Position.Equals(start.Report.Position));
        True(sim.SetSurveillanceOutage(SurveillanceSource.Adsb, 0).Accepted);
        var acquired = sim.GetSurveillanceTrack(equipped, SurveillanceMode.Fused)!.Value;
        True(acquired.State == SurveillanceTrackState.Live && acquired.Report.Tick == sim.ElapsedTicks);
        Near(equipped.Position.East, acquired.Position.East);
        True(sim.GetSurveillanceTrack(radarOnly, SurveillanceMode.Fused) == null);
        True(sim.SetSurveillanceOutage(SurveillanceSource.Radar, 0).Accepted);
        True(sim.GetSurveillanceTrack(radarOnly, SurveillanceMode.Fused)!.Value.State == SurveillanceTrackState.Live);
    }),
    ("Special conditions coexist, survive checkpoint replay and can be cleared", () =>
    {
        var arrivals = Enumerable.Range(0, 40).Select(i => new ScenarioArrival($"ATC{i + 1:00}", 0, "SECTOR",
            new Position(-24.5 + i % 8 * 7, -20 + i / 8 * 10), 90, 5500, 180));
        var definition = new ScenarioDefinition("conditions", "Conditions", 30, arrivals);
        var sim = definition.CreateSimulation(42);
        var flight = sim.Find("ATC01");
        string? code = flight.AssignedBeaconCode;
        var marked = FlightPlanCondition.Medevac | FlightPlanCondition.RadioFailure;
        True(sim.Aircraft.Count == 40 && flight.Plan.Conditions == FlightPlanCondition.None);
        True(!sim.SaveFlightPlan("ATC01", "", "", "", 0, (FlightPlanCondition)16).Accepted);
        True(sim.SaveFlightPlan("ATC01", "", "", "", 0, marked).Accepted);
        True(flight.Plan.Conditions == marked && flight.FlightPlanMatched && flight.AssignedBeaconCode == code);
        True(sim.SaveFlightPlan("ATC01", "KDAL", "KBAY", "DCT HARBX", 6200).Accepted);
        True(flight.Plan.Conditions == marked && flight.TargetAltitude == 5500);
        True(sim.SaveFlightPlan("ATC02", "", "", "", 0, FlightPlanCondition.Emergency).Accepted);
        True(sim.SaveFlightPlan("ATC02", "", "", "", 0, FlightPlanCondition.None).Accepted);

        var serializer = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(ShiftCheckpoint));
        using var saved = new MemoryStream();
        serializer.WriteObject(saved, sim.CreateCheckpoint(42));
        saved.Position = 0;
        var restored = ((ShiftCheckpoint)serializer.ReadObject(saved)!).Restore(definition, ShiftDifficulty.Standard);
        True(restored.Find("ATC01").Plan.Conditions == marked && restored.Find("ATC01").Plan.Route == "DCT HARBX");
        True(restored.Find("ATC02").Plan.Conditions == FlightPlanCondition.None);
    }),
    ("Filing an unowned track with a correlated squawk preserves its code and ownership", () =>
    {
        var track = new Aircraft("FREE", new Position(0, 15), 180, 3000, 180, hasFlightPlan: false, owner: TrackOwner.Unowned);
        var sim = new Simulation(new[] { track });
        True(sim.AssignBeaconCode("FREE", "0456").Accepted);
        sim.Advance(Simulation.BeaconReplySeconds);
        True(!track.FlightPlanMatched);
        True(sim.SaveFlightPlan("FREE", "KDAL", "KBAY", "DCT", 3000).Accepted);
        True(track.FlightPlanMatched && !track.BeaconChangePending && track.Owner == TrackOwner.Unowned);
    }),
    ("Discrete beacon codes are unique and correlation follows the simulated reply", () =>
    {
        var filed = new Aircraft("FILED", new Position(0, 10), 180, 3000, 180);
        var other = new Aircraft("OTHER", new Position(10, 10), 180, 4000, 180);
        var unfiled = new Aircraft("UNFILED", new Position(-10, 10), 180, 5000, 180, hasFlightPlan: false);
        var s = new Simulation(new[] { filed, other, unfiled });
        string old = filed.ObservedBeaconCode;
        True(filed.FlightPlanMatched && other.FlightPlanMatched && old != other.ObservedBeaconCode);
        True(unfiled.ObservedBeaconCode == "1200" && !unfiled.FlightPlanMatched);
        True(!s.AssignBeaconCode(filed.Callsign, "4281").Accepted);
        True(!s.AssignBeaconCode(filed.Callsign, "4200").Accepted);
        True(!s.AssignBeaconCode(filed.Callsign, other.ObservedBeaconCode).Accepted);
        True(s.AssignBeaconCode(filed.Callsign, "0456").Accepted);
        True(filed.BeaconChangePending && !filed.FlightPlanMatched && filed.ObservedBeaconCode == old);
        True(!s.AssignBeaconCode(other.Callsign, old).Accepted);
        True(!s.AssignBeaconCode(other.Callsign, "0456").Accepted);
        s.Advance(Simulation.BeaconReplySeconds);
        True(!filed.BeaconChangePending && filed.FlightPlanMatched && filed.ObservedBeaconCode == "0456");
        True(s.AssignBeaconCode(unfiled.Callsign, old).Accepted);
        s.Advance(Simulation.BeaconReplySeconds);
        True(unfiled.ObservedBeaconCode == old && !unfiled.FlightPlanMatched);
    }),
    ("Beacon changes and IDENT replay through a saved checkpoint and respect simulation time", () =>
    {
        var scenario = ScenarioJson.Parse("""
            {"version":1,"id":"beacon-check","name":"Beacon check","advanceNoticeSeconds":10,"arrivals":[
            {"callsign":"FILED","atSeconds":0,"gate":"N","eastNm":0,"northNm":18,"heading":180,"altitudeFt":3000,"speedKt":180},
            {"callsign":"UNFILED","hasFlightPlan":false,"atSeconds":0,"gate":"N","eastNm":10,"northNm":18,"heading":180,"altitudeFt":3000,"speedKt":180}
            ]}
            """);
        var model = scenario.CreateSimulation(42);
        var flight = model.Find("FILED");
        True(flight.FlightPlanMatched && !model.Find("UNFILED").HasFlightPlan);
        True(!model.RequestIdent("MISSING").Accepted);
        True(model.AssignBeaconCode("FILED", "0456").Accepted && model.RequestIdent("UNFILED").Accepted);
        model.Advance(1);
        var serializer = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(ShiftCheckpoint));
        using var saved = new MemoryStream();
        serializer.WriteObject(saved, model.CreateCheckpoint(42));
        saved.Position = 0;
        var checkpoint = (ShiftCheckpoint)serializer.ReadObject(saved)!;
        var replay = checkpoint.Restore(scenario, ShiftDifficulty.Standard);
        True(replay.Paused && replay.Find("FILED").BeaconChangePending);
        True(replay.IsIdentActive(replay.Find("UNFILED")) && !replay.Find("UNFILED").FlightPlanMatched);
        replay.Advance(Simulation.IdentSeconds);
        True(replay.IsIdentActive(replay.Find("UNFILED")));
        replay.Paused = false;
        replay.Advance(Simulation.IdentSeconds - 1);
        True(!replay.IsIdentActive(replay.Find("UNFILED")));
        True(replay.Find("FILED").FlightPlanMatched && replay.Find("FILED").ObservedBeaconCode == "0456");
    }),
    ("Cardinal headings and knots-to-NM conversion", () =>
    {
        foreach (var (h, east, north) in new[] { (0, 0, 1), (90, 1, 0), (180, 0, -1), (270, -1, 0) })
        {
            var p = Navigation.Advance(new Position(0, 0), h, 120, 30);
            Near(east, p.East); Near(north, p.North);
        }
    }),
    ("Wind changes ground track and speed while vectors still assign heading and airspeed", () =>
    {
        var wind = new Wind(270, 30);
        var s = One(x: 0, y: 0, heading: 0, wind: wind);
        var flight = s.Find("TEST1");
        True(s.IssueVector("TEST1", 0, 3000, 180).Accepted);
        s.Advance(60);
        Near(0, flight.Heading);
        Near(180, flight.Airspeed);
        Near(Math.Atan2(30, 180) * 180 / Math.PI, flight.GroundTrack);
        Near(Math.Sqrt(180 * 180 + 30 * 30), flight.GroundSpeed);
        Near(0.5, flight.Position.East);
        Near(3, flight.Position.North);
        var intoWind = One(heading: 180, wind: new Wind(180, 30));
        var downwind = One(heading: 180, wind: new Wind(0, 30));
        Near(150, intoWind.Find("TEST1").GroundSpeed);
        Near(210, downwind.Find("TEST1").GroundSpeed);
    }),
    ("Heading normalization and shortest turn across north", () =>
    {
        Near(350, Navigation.Normalize(-10)); Near(0, Navigation.Normalize(360));
        Near(20, Navigation.HeadingDelta(350, 10)); Near(-20, Navigation.HeadingDelta(10, 350));
        var s = One(heading: 350); s.IssueVector("TEST1", 10, 3000, 180); s.Advance(1);
        Near(353, s.Find("TEST1").Heading);
    }),
    ("Altitude and speed change at bounded rates", () =>
    {
        var s = One(); s.IssueVector("TEST1", 180, 6000, 220); s.Advance(10);
        Near(3300, s.Find("TEST1").Altitude); Near(200, s.Find("TEST1").Speed);
    }),
    ("Targets do not overshoot", () =>
    {
        var s = One(); s.IssueVector("TEST1", 182, 3100, 185); s.Advance(10);
        var a = s.Find("TEST1"); Near(182, a.Heading); Near(3100, a.Altitude); Near(185, a.Speed);
    }),
    ("Invalid commands are atomic", () =>
    {
        var s = One(); var a = s.Find("TEST1");
        foreach (var (h, alt, spd) in new[] { (-1d, 3000d, 180d), (361d, 3000d, 180d),
            (180d, 1999d, 180d), (180d, 15001d, 180d), (180d, 3000d, 119d),
            (180d, 3000d, 301d), (double.NaN, 3000d, 180d), (180d, double.PositiveInfinity, 180d),
            (180d, 3000d, double.NaN) })
            True(!s.IssueVector("TEST1", h, alt, spd).Accepted);
        Near(180, a.TargetHeading); Near(3000, a.TargetAltitude); Near(180, a.TargetSpeed);
    }),
    ("Unknown flight is rejected; lookup ignores case", () =>
    {
        var s = One(); True(!s.IssueVector("MISSING", 180, 3000, 180).Accepted);
        True(s.IssueVector("test1", 360, 4000, 200).Accepted); Near(0, s.Find("TEST1").TargetHeading);
    }),
    ("Pause freezes position and simulation clock", () =>
    {
        var s = One(); s.Paused = true; s.Advance(20, 4);
        Near(0, s.ElapsedSeconds); Near(20, s.Find("TEST1").Position.North);
        s.Paused = false; s.Advance(1); Near(1, s.ElapsedSeconds);
    }),
    ("Scope state changes on clearance, pause, prediction settings, and complete ticks", () =>
    {
        var s = One();
        long revision = s.StateRevision;
        s.Advance(0.05);
        True(s.StateRevision == revision);
        s.Advance(0.05);
        True(s.StateRevision > revision);
        revision = s.StateRevision;
        s.Paused = true;
        True(s.StateRevision > revision);
        revision = s.StateRevision;
        s.Advance(5);
        True(s.StateRevision == revision);
        True(s.ClearDirect("TEST1", "HARBX").Accepted && s.StateRevision > revision);
        revision = s.StateRevision;
        s.LookAheadSeconds = 30;
        True(s.StateRevision > revision && s.ElapsedTicks == 1);
    }),
    ("Fixed steps produce frame-partition independent results", () =>
    {
        var a = One(heading: 350); var b = One(heading: 350);
        a.IssueVector("TEST1", 90, 5000, 250); b.IssueVector("TEST1", 90, 5000, 250);
        for (int i = 0; i < 600; i++) a.Advance(1.0 / 60);
        b.Advance(10);
        Near(a.ElapsedSeconds, b.ElapsedSeconds); Near(a.Find("TEST1").Position.East, b.Find("TEST1").Position.East);
        Near(a.Find("TEST1").Altitude, b.Find("TEST1").Altitude);
    }),
    ("Fractional frames accumulate into complete ticks", () =>
    {
        var s = One(); s.Advance(.04); Near(0, s.ElapsedSeconds);
        s.Advance(.06); Near(.1, s.ElapsedSeconds);
    }),
    ("Time acceleration preserves flight dynamics", () =>
    {
        var a = One(); var b = One(); a.Advance(5, 4); b.Advance(20);
        Near(a.Find("TEST1").Position.North, b.Find("TEST1").Position.North); Near(20, a.ElapsedSeconds);
    }),
    ("Invalid time inputs fail explicitly", () =>
    {
        var s = One(); Throws<ArgumentOutOfRangeException>(() => s.Advance(-1));
        Throws<ArgumentOutOfRangeException>(() => s.Advance(double.NaN));
        Throws<ArgumentOutOfRangeException>(() => s.Advance(61));
        Throws<ArgumentOutOfRangeException>(() => s.Advance(1, 3));
    }),
    ("Separation requires BOTH horizontal and vertical breach", () =>
    {
        True(Pair(2.9, 999).Conflicts.Count == 1);
        True(Pair(3, 999).Conflicts.Count == 0);
        True(Pair(2.9, 1000).Conflicts.Count == 0);
        True(Pair(10, 0).Conflicts.Count == 0);
    }),
    ("Sustained conflict is penalized once; recurrence is new event", () =>
    {
        var s = Pair(1, 0); s.Advance(10);
        True(s.SeparationEvents == 1); True(s.Score == -25);
        s.IssueVector("TEST2", 180, 5000, 180); s.Advance(40);
        True(s.Conflicts.Count == 0);
        s.IssueVector("TEST2", 180, 3000, 180); s.Advance(40);
        True(s.SeparationEvents == 2); True(s.Score == -50);
    }),
    ("A converging pair warns within the selected horizon and then becomes a breach", () =>
    {
        var s = new Simulation(new[]
        {
            new Aircraft("WEST", new Position(-5, 20), 90, 3000, 180),
            new Aircraft("EAST", new Position(5, 20), 270, 3000, 180)
        }) { Paused = true };
        var west = s.Find("WEST");
        True(s.LookAheadSeconds == 90 && s.Warnings.Count == 1 && s.Conflicts.Count == 0);
        True(s.Warnings[0].First == "WEST" && s.Warnings[0].Second == "EAST");
        Near(70, s.Warnings[0].SecondsToLoss);
        True(s.GetSeparationStatus(west) == SeparationStatus.Warning);
        s.LookAheadSeconds = 60;
        True(s.Warnings.Count == 0 && s.GetSeparationStatus(west) == SeparationStatus.Clear);
        s.LookAheadSeconds = 75;
        True(s.Warnings.Count == 1 && s.ElapsedSeconds == 0 && s.Score == 0 && s.SeparationEvents == 0);
        Throws<ArgumentOutOfRangeException>(() => s.LookAheadSeconds = -1);
        Throws<ArgumentOutOfRangeException>(() => s.LookAheadSeconds = Simulation.MaximumLookAheadSeconds + 1);
        s.Paused = false;
        Fly(s, 71);
        True(s.Conflicts.Count == 1 && s.Warnings.Count == 0 && s.GetSeparationStatus(west) == SeparationStatus.Breach);
        s.LookAheadSeconds = 0;
        Fly(s, 5);
        True(s.Conflicts.Count == 1 && s.SeparationEvents == 1 && s.Score == -25);
        Fly(s, 60);
        True(s.Warnings.Count == 0 && s.Conflicts.Count == 0 && s.GetSeparationStatus(west) == SeparationStatus.Clear);
    }),
    ("A 40-aircraft warning forecast includes assigned turns and speed changes", () =>
    {
        var traffic = new List<Aircraft>
        {
            new("TURN", new Position(-4, 15), 0, 5000, 180),
            new("CROSS", new Position(0, 14), 0, 5000, 180),
            new("FAST", new Position(-10, 0), 90, 7000, 160),
            new("LEAD", new Position(-6, 0), 90, 7000, 160)
        };
        for (int i = 0; i < 36; i++)
            traffic.Add(new Aircraft($"BG{i:00}", new Position(-25 + i % 6 * 10, -28 + i / 6 * 4), 90, 15000, 120));
        var sim = new Simulation(traffic) { Paused = true };
        True(sim.Aircraft.Count == 40 && sim.Warnings.Count == 0 && sim.Conflicts.Count == 0);
        True(sim.IssueVector("TURN", 90, 5000, 180).Accepted);
        double turnWarning = sim.Warnings.Single(w => w.First == "TURN" && w.Second == "CROSS").SecondsToLoss;
        True(turnWarning > 15 && turnWarning < 90);
        True(sim.GetSeparationStatus(sim.Find("TURN")) == SeparationStatus.Warning && sim.Score == 0);
        True(sim.IssueVector("TURN", 0, 5000, 180).Accepted && sim.Warnings.Count == 0);
        True(sim.IssueVector("TURN", 90, 5000, 180).Accepted && sim.IssueVector("FAST", 90, 7000, 300).Accepted);
        True(sim.Warnings.Any(w => w.First == "FAST" && w.Second == "LEAD"));
        True(sim.SeparationEvents == 0 && sim.Conflicts.Count == 0);
        sim.Paused = false;
        sim.Advance(Math.Ceiling(turnWarning) + 2);
        True(sim.Conflicts.Any(w => w.First == "TURN" && w.Second == "CROSS"));
        True(!sim.Warnings.Any(w => w.First == "TURN" && w.Second == "CROSS"));
        True(sim.GetSeparationStatus(sim.Find("TURN")) == SeparationStatus.Breach);
    }),
    ("Low-altitude alerts are independent of separation and account for cleared final in a 40-aircraft shift", () =>
    {
        var traffic = new List<Aircraft>
        {
            new("LOW", new Position(15, 10), 180, 1700, 180),
            new("PEER", new Position(16, 10), 180, 2400, 180),
            new("FINAL", new Position(0, 5), 180, 1500, 140),
            new("OFFSET", new Position(1.4, 8.9), 180, 1850, 140)
        };
        for (int i = 0; i < 36; i++)
            traffic.Add(new Aircraft($"BG{i:00}", new Position(-25 + i % 6 * 10, -28 + i / 6 * 4), 90, 15000, 120));
        var sim = new Simulation(traffic) { Paused = true, LookAheadSeconds = 0 };
        var low = sim.Find("LOW");
        var final = sim.Find("FINAL");
        var offset = sim.Find("OFFSET");
        True(sim.Aircraft.Count == 40 && sim.LowAltitudeAlertCount == 3);
        True(sim.GetLowAltitudeAlertFloor(low) == Simulation.SectorMinimumAltitudeFeet);
        True(sim.GetSeparationStatus(low) == SeparationStatus.Breach && sim.Warnings.Count == 0);
        True(sim.GetLowAltitudeAlertFloor(sim.Find("PEER")) == null && sim.Score == -Simulation.SeparationPenalty);
        True(sim.ClearApproach("FINAL").Accepted && sim.GetLowAltitudeAlertFloor(final) == null);

        // An offset aircraft is eligible for approach capture, but its low-altitude floor still applies.
        True(sim.ClearApproach("OFFSET").Accepted && sim.GetLowAltitudeAlertFloor(offset) == Simulation.SectorMinimumAltitudeFeet);
        sim.Paused = false;
        sim.Advance(18);
        True(sim.GetLowAltitudeAlertFloor(final) == null && sim.GetLowAltitudeAlertFloor(low).HasValue);
        True(sim.Messages.Count(entry => entry.Contains("LOW: LOW ALTITUDE")) == 1);
        True(sim.IssueVector("FINAL", 90, 2200, 140).Accepted && sim.GetLowAltitudeAlertFloor(final).HasValue);
        True(sim.IssueVector("LOW", 180, 2600, 180).Accepted);
        sim.Advance(20);
        True(sim.GetLowAltitudeAlertFloor(low) == null);
        True(sim.Messages.Count(entry => entry.Contains("LOW: LOW ALTITUDE")) == 1);
    }),
    ("Terrain detects current and projected clearance independently in a 40-aircraft shift", () =>
    {
        var traffic = new List<Aircraft>
        {
            new("RIDGE", new Position(-15, 9), 90, 2600, 180),
            new("PRED", new Position(-7, 9), 270, 2200, 240),
            new("LOW", new Position(20, 10), 180, 1600, 180),
            new("SAFE", new Position(-15, 15), 180, 5000, 180)
        };
        for (int i = 0; i < 36; i++)
            traffic.Add(new Aircraft($"BG{i:00}", new Position(-25 + i % 6 * 10, -28 + i / 6 * 4), 90, 15000, 120));
        var sim = new Simulation(traffic) { Paused = true, LookAheadSeconds = 0 };
        var ridge = sim.Find("RIDGE");
        var predicted = sim.Find("PRED");
        True(sim.Aircraft.Count == 40 && sim.TerrainAlertCount == 2);
        True(sim.GetTerrainAlert(ridge) is { Feature: "West Ridge", SecondsAhead: 0, RequiredAltitudeFeet: 3200 });
        True(sim.GetTerrainAlert(predicted) is { SecondsAhead: > 0 and <= Simulation.TerrainLookAheadSeconds });
        True(sim.GetLowAltitudeAlertFloor(ridge) == null && sim.GetLowAltitudeAlertFloor(predicted) == null);
        True(sim.GetTerrainAlert(sim.Find("LOW")) == null && sim.LowAltitudeAlertCount == 1);
        True(sim.GetTerrainAlert(sim.Find("SAFE")) == null && sim.Score == 0 && sim.Conflicts.Count == 0);

        True(sim.IssueVector("PRED", 0, 3000, 240).Accepted && sim.GetTerrainAlert(predicted) == null);
        True(sim.IssueVector("RIDGE", 90, 4500, 180).Accepted && sim.GetTerrainAlert(ridge).HasValue);
        sim.Paused = false;
        sim.Advance(30);
        True(sim.TerrainAlertCount == 0 && sim.LowAltitudeAlertCount == 1);
        True(sim.Messages.Count(entry => entry.Contains("RIDGE: TERRAIN")) == 1);
    }),
    ("Runway verification follows ground track and the active runway in a 40-aircraft shift", () =>
    {
        var wind = new Wind(270, 35);
        double north = wind.HeadingForTrack(0, 160), south = wind.HeadingForTrack(180, 160);
        var traffic = new List<Aircraft>
        {
            new("WRONG", RunwayEnd.Runway36.AtDistance(8), north, 2300, 160),
            new("TURN", RunwayEnd.Runway36.AtDistance(11.5), north, 3000, 160),
            new("RIGHT", RunwayEnd.Runway18.AtDistance(8), south, 2400, 160),
            new("DRIFT", RunwayEnd.Runway36.AtDistance(7, 0.8), 0, 2300, 160),
            new("CROSS", RunwayEnd.Runway36.AtDistance(6), 90, 2300, 160),
            new("HIGH", RunwayEnd.Runway36.AtDistance(6), north, 5000, 160)
        };
        for (int i = 0; i < 34; i++)
            traffic.Add(new Aircraft($"BG{i:00}", new Position(-25 + i % 6 * 10, -28 + i / 6 * 4), 90, 15000, 120));
        var sim = new Simulation(traffic, wind) { Paused = true };
        var wrong = sim.Find("WRONG");
        var turn = sim.Find("TURN");
        var right = sim.Find("RIGHT");
        True(sim.Aircraft.Count == 40 && sim.RunwayVerificationAlertCount == 2);
        True(sim.GetRunwayVerificationAlert(wrong) is
            { AlignedRunway: RunwayEnd.Runway36, ExpectedRunway: RunwayEnd.Runway18 });
        var rejected = sim.ClearApproach("WRONG");
        True(!rejected.Accepted && rejected.Message.Contains("lined up RWY 36"));
        True(sim.ClearApproach("RIGHT").Accepted && sim.GetRunwayVerificationAlert(right) == null);
        True(sim.IssueVector("TURN", 90, 3000, 160).Accepted && sim.GetRunwayVerificationAlert(turn).HasValue);
        sim.Paused = false;
        sim.Advance(10);
        True(sim.GetRunwayVerificationAlert(turn) == null && sim.RunwayVerificationAlertCount == 1);
        True(sim.Messages.Count(entry => entry.Contains("WRONG: ARV")) == 1);
        True(sim.ChangeRunway(RunwayEnd.Runway36).Accepted);
        True(right.Status == FlightStatus.GoAround && sim.RunwayVerificationAlertCount == 0);
        True(sim.ClearApproach("WRONG").Accepted && sim.GetRunwayVerificationAlert(wrong) == null);
    }),
    ("Acknowledged radar alerts stay active and rearm on clearance or escalation in a 40-aircraft shift", () =>
    {
        var traffic = new List<Aircraft>
        {
            new("LEFT", new Position(-4, 20), 90, 1750, 240),
            new("RIGHT", new Position(4, 20), 270, 2300, 240),
            new("RIDGE", new Position(-15, 9), 90, 2500, 180),
            new("RWY", RunwayEnd.Runway36.AtDistance(8), 0, 2300, 160)
        };
        for (int i = 0; i < 36; i++)
            traffic.Add(new Aircraft($"BG{i:00}", new Position(-25 + i % 6 * 10, -28 + i / 6 * 4), 90, 15000, 120));
        var sim = new Simulation(traffic) { Paused = true };
        var left = sim.Find("LEFT");
        var right = sim.Find("RIGHT");
        var ridge = sim.Find("RIDGE");
        var runway = sim.Find("RWY");
        const RadarAlert leftAlerts = RadarAlert.Traffic | RadarAlert.LowAltitude;
        True(sim.Aircraft.Count == 40 && sim.GetRadarAlerts(left) == leftAlerts);
        True(sim.GetSeparationStatus(left) == SeparationStatus.Warning && sim.Warnings.Count == 1);
        True(!sim.AcknowledgeRadarAlerts("BG00").Accepted && !sim.AcknowledgeRadarAlerts(null).Accepted);
        long revision = sim.StateRevision;
        True(sim.AcknowledgeRadarAlerts("LEFT").Accepted && sim.StateRevision == revision + 1);
        True(!sim.AcknowledgeRadarAlerts("LEFT").Accepted && sim.StateRevision == revision + 1);
        True(sim.GetRadarAlerts(left) == leftAlerts && sim.GetAcknowledgedRadarAlerts(left) == leftAlerts);
        True(sim.GetAcknowledgedRadarAlerts(right) == RadarAlert.Traffic && sim.Warnings.Count == 1 && sim.Score == 0);
        True(sim.IsTrafficAlertAcknowledged(right, left, SeparationStatus.Warning));
        True(sim.AcknowledgeRadarAlerts("RIDGE").Accepted && sim.GetAcknowledgedRadarAlerts(ridge) == RadarAlert.Terrain);
        True(sim.AcknowledgeRadarAlerts("RWY").Accepted && sim.GetAcknowledgedRadarAlerts(runway) == RadarAlert.RunwayVerification);
        True(sim.ChangeRunway(RunwayEnd.Runway36).Accepted && sim.GetRadarAlerts(runway) == RadarAlert.None);
        True(sim.ChangeRunway(RunwayEnd.Runway18).Accepted && sim.GetRadarAlerts(runway) == RadarAlert.RunwayVerification &&
            sim.GetAcknowledgedRadarAlerts(runway) == RadarAlert.None);
        True(sim.GetAcknowledgedRadarAlerts(left) == leftAlerts && sim.GetAcknowledgedRadarAlerts(ridge) == RadarAlert.Terrain);
        True(sim.IssueVector("LEFT", 90, 2000, 240).Accepted && sim.IssueVector("RIDGE", 90, 4500, 180).Accepted);
        sim.Paused = false;
        sim.Advance(42);
        True(sim.GetRadarAlerts(left) == RadarAlert.Traffic && sim.GetAcknowledgedRadarAlerts(left) == RadarAlert.None);
        True(sim.GetRadarAlerts(ridge) == RadarAlert.None && sim.GetAcknowledgedRadarAlerts(ridge) == RadarAlert.None);
        True(sim.GetSeparationStatus(left) == SeparationStatus.Breach && sim.Conflicts.Count == 1);
        True(!sim.IsTrafficAlertAcknowledged(left, right, SeparationStatus.Breach));
        True(sim.AcknowledgeRadarAlerts("RIGHT").Accepted && sim.GetAcknowledgedRadarAlerts(left) == RadarAlert.Traffic);
        True(sim.IsTrafficAlertAcknowledged(left, right, SeparationStatus.Breach));
        True(sim.Conflicts.Count == 1 && sim.Score == -Simulation.SeparationPenalty);
        sim.Advance(50);
        True(sim.GetRadarAlerts(left) == RadarAlert.None && sim.GetAcknowledgedRadarAlerts(left) == RadarAlert.None);
    }),
    ("A saved 40-aircraft session replays actual reports, view changes, and controller actions", () =>
    {
        var exercise = new DegradedPractice(DegradedPracticeKind.DualOutage, addBackgroundTraffic: true);
        Simulation model = exercise.Model;
        var capture = model.StartSessionRecording();
        capture.View(model.ElapsedTicks, "fused and coasting");
        model.Paused = false;
        model.Advance(16);
        capture.View(model.ElapsedTicks, "fused and last known");
        model.Advance(2);
        var restored = model.SetSurveillanceOutage(SurveillanceSource.Radar, 0);
        capture.Note(model.ElapsedTicks, restored.Message, restored.Accepted);
        var vector = model.IssueVector("RAD21", 160, 4200, 170);
        True(vector.Accepted);
        capture.Note(model.ElapsedTicks, vector.Message, vector.Accepted);
        model.LookAheadSeconds = 45;
        capture.View(model.ElapsedTicks, "radar, new leader length");
        model.Advance(8);
        var source = model.GetSurveillanceReport(exercise.Primary, SurveillanceMode.Fused) ??
            throw new Exception("Missing original radar report.");
        string path = Path.Combine(Path.GetTempPath(), $"coastal-replay-{Guid.NewGuid():N}.atcr");
        try
        {
            capture.Snapshot("dual-outage", null, model.ElapsedTicks).Save(path);
            var replay = new SessionPlayer(SessionRecording.Load(path),
                new DegradedPractice(DegradedPracticeKind.DualOutage, addBackgroundTraffic: true).Model);
            True(replay.Model.Aircraft.Count == 40 && replay.View == "fused and coasting");
            replay.Advance(160);
            True(replay.View == "fused and last known" && replay.Model.Coverage == SurveillanceCoverage.NoLiveSources);
            True(replay.Model.GetSurveillanceTrack(replay.Model.Find("RAD21"), SurveillanceMode.Fused, true)?.State ==
                SurveillanceTrackState.LastKnown);
            replay.Advance(20);
            True(replay.View == "radar, new leader length" && replay.Model.Coverage == SurveillanceCoverage.RadarOnly);
            True(replay.Model.LookAheadSeconds == 45 && replay.Model.Find("RAD21").TargetHeading == 160 &&
                replay.RecentActions.Count == 2 && replay.RecentActions[0].Text == vector.Message);
            replay.Advance(80);
            var recorded = replay.Model.GetSurveillanceReport(replay.Model.Find("RAD21"), SurveillanceMode.Fused) ??
                throw new Exception("Missing recorded radar report.");
            True(recorded.Source == source.Source && recorded.Tick == source.Tick && recorded.Position.DistanceTo(source.Position) == 0);
            True(recorded.Altitude == source.Altitude && recorded.GroundSpeed == source.GroundSpeed && replay.RemainingTicks == 0);
        }
        finally { File.Delete(path); }
    }),
    ("Degraded-mode drills verify fallback, coasting, and recovery with 40 aircraft", () =>
    {
        const SurveillanceMode fused = SurveillanceMode.Fused;
        var radar = new DegradedPractice(DegradedPracticeKind.RadarOutage, addBackgroundTraffic: true);
        True(radar.Model.Aircraft.Count == 40 && radar.Model.Paused && radar.Model.Coverage == SurveillanceCoverage.AdsbOnly);
        True(radar.InitialMode == SurveillanceMode.Radar && !radar.Restore(SurveillanceSource.Radar).Accepted);
        radar.Observe(fused, radar.AdsbTrack);
        True(radar.Step == DegradedPracticeStep.UseFused);
        radar.Observe(fused, radar.Primary);
        True(radar.Step == DegradedPracticeStep.RestoreRadar &&
            radar.Model.GetSurveillanceTrack(radar.AdsbTrack, fused)?.State == SurveillanceTrackState.Live);
        True(radar.Restore(SurveillanceSource.Radar).Accepted && radar.Model.Coverage == SurveillanceCoverage.Full);
        radar.Observe(fused, radar.Primary);
        True(radar.Step == DegradedPracticeStep.Verify && radar.Model.Paused);
        radar.Model.Paused = false;
        radar.Model.Advance(2);
        radar.Observe(fused, radar.Primary);
        True(radar.Step == DegradedPracticeStep.Completed && radar.Model.Paused);

        var dual = new DegradedPractice(DegradedPracticeKind.DualOutage, addBackgroundTraffic: true);
        True(dual.Model.Aircraft.Count == 40 && dual.Model.Coverage == SurveillanceCoverage.NoLiveSources);
        True(dual.InitialMode == fused && dual.Model.GetSurveillanceTrack(dual.Primary, fused, retainTrack: true)?.State ==
            SurveillanceTrackState.Coasting);
        dual.Model.Paused = false;
        dual.Model.Advance(Simulation.MaximumTrackCoastSeconds);
        dual.Observe(fused, dual.Primary);
        True(dual.Step == DegradedPracticeStep.RestoreRadar &&
            dual.Model.GetSurveillanceTrack(dual.Primary, fused, retainTrack: true)?.State == SurveillanceTrackState.LastKnown);
        True(!dual.Restore(SurveillanceSource.Adsb).Accepted);
        True(dual.Restore(SurveillanceSource.Radar).Accepted && dual.Model.Coverage == SurveillanceCoverage.RadarOnly);
        True(dual.Model.Aircraft.All(flight => dual.Model.GetSurveillanceTrack(flight, fused)?.State == SurveillanceTrackState.Live));
        True(dual.Restore(SurveillanceSource.Adsb).Accepted);
        dual.Observe(fused, dual.Primary);
        dual.Model.Advance(2);
        dual.Observe(fused, dual.Primary);
        True(dual.Step == DegradedPracticeStep.Completed && dual.Model.Coverage == SurveillanceCoverage.Full);

        var replay = new DegradedPractice(DegradedPracticeKind.DualOutage, addBackgroundTraffic: true);
        True(replay.Model.Aircraft.Count == 40 && replay.Step == DegradedPracticeStep.WatchCoast &&
            replay.Model.Coverage == SurveillanceCoverage.NoLiveSources && replay.Model.Paused);
        replay.Model.Paused = false;
        replay.Model.Advance(60);
        replay.Model.Advance(60);
        replay.Observe(fused, replay.Primary);
        True(replay.Step == DegradedPracticeStep.Retry && replay.Model.Paused);
    }),
    ("All four alert exercises can be acknowledged, resolved, and replayed with 40 aircraft", () =>
    {
        foreach (var (kind, alert, heading, altitude, speed) in new[]
        {
            (AlertPracticeKind.Traffic, RadarAlert.Traffic, 0, 4000, 240),
            (AlertPracticeKind.LowAltitude, RadarAlert.LowAltitude, 180, 2600, 160),
            (AlertPracticeKind.Terrain, RadarAlert.Terrain, 90, 4200, 180),
            (AlertPracticeKind.WrongRunway, RadarAlert.RunwayVerification, 90, 2000, 160)
        })
        {
            var practice = new AlertPractice(kind, addBackgroundTraffic: true);
            var model = practice.Model;
            var flight = practice.Primary;
            var replay = new AlertPractice(kind, addBackgroundTraffic: true);
            True(model.Aircraft.Count == 40 && model.Paused && practice.Step == AlertPracticeStep.Acknowledge);
            True(flight.Position.DistanceTo(replay.Primary.Position) == 0 && flight.Altitude == replay.Primary.Altitude);
            True(model.GetRadarAlerts(flight) == alert && model.GetAcknowledgedRadarAlerts(flight) == RadarAlert.None);
            True(model.Aircraft.Skip(kind == AlertPracticeKind.Traffic ? 2 : 1)
                .All(background => model.GetRadarAlerts(background) == RadarAlert.None));
            string ackCallsign = kind == AlertPracticeKind.Traffic ? "CAPE12" : flight.Callsign;
            True(model.AcknowledgeRadarAlerts(ackCallsign).Accepted);
            practice.Observe();
            True(practice.Step == AlertPracticeStep.Resolve && model.GetRadarAlerts(flight) == alert);
            True(practice.IssueVector(flight, heading, altitude, speed).Accepted);
            True(practice.Step != AlertPracticeStep.Completed);
            model.Paused = false;
            for (int second = 0; second < 50 && !model.Paused; second++)
            {
                model.Advance(1);
                practice.Observe();
            }
            True(practice.Step == AlertPracticeStep.Completed && model.Paused &&
                model.GetRadarAlerts(flight) == RadarAlert.None && model.SeparationEvents == 0);
            True(replay.Step == AlertPracticeStep.Acknowledge && replay.Model.GetRadarAlerts(replay.Primary) == alert);
            True(replay.IssueVector(replay.Primary, heading, altitude, speed).Accepted);
            replay.Model.Paused = false;
            for (int second = 0; second < 50 && !replay.Model.Paused; second++)
            {
                replay.Model.Advance(1);
                replay.Observe();
            }
            True(replay.Step == AlertPracticeStep.Retry);
        }
    }),
    ("Arrival spacing projects wake and touchdown gaps with 40 aircraft on either runway", () =>
    {
        foreach (RunwayEnd runway in new[] { RunwayEnd.Runway18, RunwayEnd.Runway36 })
        {
            var wind = new Wind(270, 20);
            double leadHeading = wind.HeadingForTrack(runway.Course(), 150);
            double followHeading = wind.HeadingForTrack(runway.Course(), 200);
            var traffic = new List<Aircraft>
            {
                new("HEAVY", runway.AtDistance(5), leadHeading, 1500, 150, AircraftPerformance.Heavy),
                new("LIGHT", runway.AtDistance(11.5), followHeading, 3450, 200, AircraftPerformance.Light),
                new("OFFSET", runway.AtDistance(8, 2), followHeading, 2400, 200)
            };
            for (int i = 0; i < 37; i++)
                traffic.Add(new Aircraft($"BG{i:00}", new Position(-24 + i % 7 * 7, -27 + i / 7 * 5), 90, 12000, 160));
            var sim = new Simulation(traffic, wind);
            True(sim.Profile == FacilityProfile.BayField && sim.Profile.Map.Layers == ScopeLayer.All &&
                sim.Profile.Map.Shorelines.Count == 2 && sim.Profile.ArrivalFixes(RunwayEnd.Runway18)[0].Name == "HARBX");
            True(sim.Profile.Airspace.Contains(new Position(30, -30)) &&
                !sim.Profile.Airspace.Contains(new Position(30.01, -30)));
            if (runway == RunwayEnd.Runway36) True(sim.ChangeRunway(runway).Accepted);
            var lead = sim.Find("HEAVY");
            var follow = sim.Find("LIGHT");
            True(sim.Aircraft.Count == 40 && sim.GetArrivalSpacing(sim.Find("OFFSET")) == null);
            ArrivalSpacing spacing = sim.GetArrivalSpacing(follow) ?? throw new Exception("Missing arrival pair.");
            True(spacing.Leader == lead && spacing.Follower == follow && sim.GetArrivalSpacing(lead)?.Follower == follow);
            True(spacing.UsesWakeSpacing && spacing.MinimumGapNm == 6 && Math.Abs(spacing.GapNm - 6.5) < 0.001);
            True(!spacing.ShortNow && spacing.ShortAtLeadTouchdown && spacing.ShortTouchdownInterval);
            True(spacing.GapAtLeadTouchdownNm > 4 && spacing.GapAtLeadTouchdownNm < 5);
            True(sim.IssueVector("LIGHT", wind.HeadingForTrack(runway.Course(), 140), 3450, 140).Accepted);
            sim.Advance(22);
            spacing = sim.GetArrivalSpacing(follow) ?? throw new Exception("Arrival pair lost after speed adjustment.");
            True(!spacing.ShortNow && !spacing.ShortAtLeadTouchdown && !spacing.ShortTouchdownInterval);
            True(sim.Score == 0 && sim.SeparationEvents == 0);
            True(sim.ChangeRunway(runway == RunwayEnd.Runway18 ? RunwayEnd.Runway36 : RunwayEnd.Runway18).Accepted);
            True(sim.GetArrivalSpacing(follow) == null);
        }
    }),
    ("Parallel monitoring warns of drift and keeps each runway's reservations separate with 40 tracks", () =>
    {
        var crossing = Simulation.CreateApproachPractice(ApproachFacility.Parallel, addBackgroundTraffic: true);
        var drift = crossing.Find("PINE21");
        True(crossing.Aircraft.Count == 40 && crossing.Paused && crossing.SeparationEvents == 0);
        True(crossing.Profile == FacilityProfile.TwinBay && crossing.Profile.ProtectedFinalZone.HasValue &&
            crossing.Profile.IndependentRunways && crossing.Profile.ArrivalFixes(drift.AssignedRunway)[0].Name == "PINEW");
        True((crossing.Profile.Map.Layers & ScopeLayer.Coastline) == 0 && crossing.Profile.DepartureGates.Count == 0);
        True(crossing.GetApproachMonitorAlert(drift) is { Kind: ApproachMonitorKind.ParallelDrift, Seconds: > 0 });
        True(crossing.GetArrivalSpacing(drift) == null);
        crossing.Paused = false;
        crossing.Advance(15);
        True(crossing.GetApproachMonitorAlert(drift) is { Kind: ApproachMonitorKind.ParallelZone });
        True(crossing.IssueVector("PINE21", 225, 2400, 160).Accepted);
        crossing.Advance(45);
        True(crossing.GetApproachMonitorAlert(drift) == null);

        var parallel = Simulation.CreateApproachPractice(ApproachFacility.Parallel, addBackgroundTraffic: true);
        True(!parallel.ChangeRunway(RunwayEnd.Runway36).Accepted);
        True(!parallel.ClearDirect("PINE21", "PINEE").Accepted);
        True(parallel.ClearApproach("PINE21").Accepted && parallel.ClearApproach("ELM42").Accepted);
        True(parallel.Find("PINE21").AssignedRunway == RunwayEnd.Runway18Right);
        True(parallel.Find("ELM42").AssignedRunway == RunwayEnd.Runway18Left);
        parallel.Paused = false;
        for (int i = 0; i < 290 && parallel.Landed < 2; i++) parallel.Advance(1);
        True(parallel.Landed == 2 && parallel.SeparationEvents == 0 &&
            parallel.GetRunwayOccupant(RunwayEnd.Runway18Left) == parallel.Find("ELM42"));
    }),
    ("Converging approaches monitor both tracks and share crossing runway occupancy with 40 tracks", () =>
    {
        var sim = Simulation.CreateApproachPractice(ApproachFacility.Converging, addBackgroundTraffic: true);
        var cape = sim.Find("CAPE21");
        var marsh = sim.Find("MARSH42");
        True(sim.Profile == FacilityProfile.CapeJunction && sim.Profile.RunwayIntersection.HasValue &&
            !sim.Profile.IndependentRunways && sim.Profile.ArrivalFixes(marsh.AssignedRunway)[0].Name == "CROSS");
        True(sim.Aircraft.Count == 40 && sim.GetApproachMonitorAlert(cape) is
            { Kind: ApproachMonitorKind.ConvergingGap, Other: var other } && other == marsh);
        True(sim.GetApproachMonitorAlert(marsh)?.Other == cape);
        True(sim.ClearApproach("CAPE21").Accepted && !sim.ClearApproach("MARSH42").Accepted);
        True(sim.IssueVector("CAPE21", 270, 2800, 160).Accepted && sim.ClearApproach("MARSH42").Accepted);
        sim.Paused = false;
        sim.Advance(40);
        True(sim.GetApproachMonitorAlert(marsh) == null && sim.GetApproachMonitorAlert(cape) == null);
        for (int i = 0; i < 160 && marsh.Status == FlightStatus.Approach; i++) sim.Advance(1);
        True(marsh.Status == FlightStatus.Landed && marsh.AssignedRunway == RunwayEnd.Runway23);
        True(sim.GetRunwayOccupant(RunwayEnd.Runway18) == marsh && sim.GetRunwayStatus(RunwayEnd.Runway23) == RunwayStatus.Occupied);
    }),
    ("Predictive separation excludes diverging, tangent, and vertically separated tracks", () =>
    {
        var diverging = new Simulation(new[]
        {
            new Aircraft("WEST", new Position(-2, 20), 270, 3000, 180),
            new Aircraft("EAST", new Position(2, 20), 90, 3000, 180)
        });
        var tangent = new Simulation(new[]
        {
            new Aircraft("FAST", new Position(0, 10), 0, 3000, 300),
            new Aircraft("SLOW", new Position(3, 14), 0, 3000, 120)
        });
        var lateDescent = new Simulation(new[]
        {
            new Aircraft("WEST", new Position(-2, 20), 90, 3000, 180),
            new Aircraft("EAST", new Position(2, 20), 270, 7000, 180)
        }) { LookAheadSeconds = 180 };
        True(lateDescent.IssueVector("EAST", 270, 3000, 180).Accepted);
        True(diverging.Warnings.Count == 0 && tangent.Warnings.Count == 0 && lateDescent.Warnings.Count == 0);
        True(Pair(2, 1000).Warnings.Count == 0 && Pair(4, 0).Warnings.Count == 0);
    }),
    ("Vertical warnings respect profile rates, level-off, and changes to a paused clearance", () =>
    {
        var s = new Simulation(new[]
        {
            new Aircraft("LOW", new Position(0, 20), 180, 3000, 180, AircraftPerformance.Light),
            new Aircraft("HIGH", new Position(1, 20), 180, 6000, 180, AircraftPerformance.Heavy)
        }) { Paused = true };
        True(s.IssueVector("LOW", 180, 4000, 180).Accepted);
        True(s.IssueVector("HIGH", 180, 5000, 180).Accepted);
        True(s.Warnings.Count == 0);
        True(s.IssueVector("LOW", 180, 6000, 180).Accepted);
        True(s.IssueVector("HIGH", 180, 3000, 180).Accepted);
        True(s.Warnings.Count == 1);
        Near(2000 * 60 / (2300d + 1350), s.Warnings[0].SecondsToLoss);
        s.LookAheadSeconds = 0;
        True(s.Warnings.Count == 0 && s.Score == 0 && s.ElapsedSeconds == 0);
        s.LookAheadSeconds = 90;
        True(s.Warnings.Count == 1);
        True(s.IssueVector("LOW", 180, 3000, 180).Accepted);
        True(s.IssueVector("HIGH", 180, 6000, 180).Accepted);
        True(s.Warnings.Count == 0);
    }),
    ("Predictions stop at the sector edge and an unrelated exit keeps breach identity", () =>
    {
        var exitBeforeLoss = new Simulation(new[]
        {
            new Aircraft("LOW", new Position(0, 29), 0, 3000, 180),
            new Aircraft("HIGH", new Position(1, 29), 0, 5000, 180)
        });
        True(exitBeforeLoss.IssueVector("HIGH", 0, 3000, 180).Accepted);
        True(exitBeforeLoss.Warnings.Count == 0);
        var ongoingBreach = new Simulation(new[]
        {
            new Aircraft("EXIT", new Position(29.99, -10), 90, 3000, 180),
            new Aircraft("LOW", new Position(0, 20), 180, 3000, 180),
            new Aircraft("HIGH", new Position(1, 20), 180, 3000, 180)
        });
        Fly(ongoingBreach, 2);
        True(ongoingBreach.Exited == 1 && ongoingBreach.Conflicts.Count == 1);
        True(ongoingBreach.SeparationEvents == 1 && ongoingBreach.Score == -75);
    }),
    ("Wind-adjusted separation prediction clips tracks at the sector boundary", () =>
    {
        Simulation PairAtEdge(Wind wind) => new(new[]
        {
            new Aircraft("NORTH", new Position(29, 5), 180, 3000, 180),
            new Aircraft("SOUTH", new Position(29, -5), 0, 3000, 180)
        }, wind);
        var calm = PairAtEdge(default);
        var drifting = PairAtEdge(new Wind(270, 60));
        True(calm.Warnings.Count == 1);
        Near(70, calm.Warnings[0].SecondsToLoss);
        True(drifting.Warnings.Count == 0);
        Fly(drifting, 80);
        True(drifting.Exited == 2 && drifting.SeparationEvents == 0);
    }),
    ("Headwind changes the projected descent time to a separation loss on final", () =>
    {
        Simulation ParallelOnFinal(Wind wind) => new(new[]
        {
            new Aircraft("FINAL", new Position(0, 8), 180, 2400, 140),
            new Aircraft("LOW", new Position(2, 8), 180, 1000, 140)
        }, wind);
        var calm = ParallelOnFinal(default);
        var headwind = ParallelOnFinal(new Wind(180, 20));
        True(calm.ClearApproach("FINAL").Accepted && headwind.ClearApproach("FINAL").Accepted);
        True(calm.Warnings.Count == 1 && headwind.Warnings.Count == 1);
        Near(400 * 3600.0 / (140 * 300), calm.Warnings[0].SecondsToLoss);
        Near(40, headwind.Warnings[0].SecondsToLoss);
    }),
    ("Approach gate rejects each unsafe condition", () =>
    {
        foreach (var (x, y, h, a, v) in new[] { (2d, 8d, 180d, 2400d, 180d),
            (0d, 13d, 180d, 3900d, 180d), (0d, 3d, 180d, 2000d, 180d),
            (0d, 8d, 140d, 2400d, 180d), (0d, 8d, 180d, 5000d, 180d),
            (0d, 8d, 180d, 2400d, 220d), (0d, 4d, 180d, 4000d, 180d) })
        {
            var s = One(x, y, h, a, v); True(!s.ClearApproach("TEST1").Accepted);
            True(s.Find("TEST1").Status == FlightStatus.Controlled);
        }
    }),
    ("Aligned approach lands and awards exactly one score", () =>
    {
        var s = One(0, 8, 180, 2400, 180); True(s.ClearApproach("TEST1").Accepted);
        True(!s.ClearApproach("TEST1").Accepted);
        Fly(s, 240);
        True(s.Find("TEST1").Status == FlightStatus.Landed); True(s.Landed == 1); True(s.Score == 100);
        True(s.Finished); double time = s.ElapsedSeconds; s.Advance(60);
        True(s.Score == 100); Near(time, s.ElapsedSeconds);
        True(!s.IssueVector("TEST1", 180, 3000, 180).Accepted);
    }),
    ("Runway counts down occupancy and spacing while safely staggered finals land", () =>
    {
        var s = new Simulation(new[]
        {
            new Aircraft("FIRST", new Position(0, 4), 180, 1200, 140),
            new Aircraft("SECOND", new Position(0, 8), 180, 2400, 140)
        });
        True(s.ActiveRunwayStatus == RunwayStatus.Clear && s.ActiveRunwayOccupant == null);
        True(s.ClearApproach("SECOND").Accepted && s.ClearApproach("FIRST").Accepted);
        while (s.Landed == 0 && s.ElapsedSeconds < 120) s.Advance(0.1);
        double firstTouchdown = s.ElapsedSeconds;
        True(s.Landed == 1 && s.ActiveRunwayStatus == RunwayStatus.Occupied);
        True(s.ActiveRunwayOccupant?.Callsign == "FIRST");
        Near(Simulation.RunwayOccupancySeconds, s.ActiveRunwayStatusSecondsRemaining);
        s.Paused = true;
        s.Advance(20, 4);
        Near(firstTouchdown, s.ElapsedSeconds);
        Near(Simulation.RunwayOccupancySeconds, s.ActiveRunwayStatusSecondsRemaining);
        s.Paused = false;
        s.Advance((Simulation.RunwayOccupancySeconds - 0.1) / 4, 4);
        True(s.ActiveRunwayStatus == RunwayStatus.Occupied);
        s.Advance(0.1);
        True(s.ActiveRunwayStatus == RunwayStatus.Spacing && s.ActiveRunwayOccupant == null);
        Near(Simulation.MinimumLandingIntervalSeconds - Simulation.RunwayOccupancySeconds, s.ActiveRunwayStatusSecondsRemaining);
        s.Advance(Simulation.MinimumLandingIntervalSeconds - Simulation.RunwayOccupancySeconds);
        True(s.ActiveRunwayStatus == RunwayStatus.Clear);
        Near(0, s.ActiveRunwayStatusSecondsRemaining);
        Fly(s, 30);
        True(s.Landed == 2 && s.Score == 200 && s.Finished && s.ActiveRunwayOccupant?.Callsign == "SECOND");
        True(s.ElapsedSeconds - firstTouchdown >= Simulation.MinimumLandingIntervalSeconds);
    }),
    ("Unsafe touchdown slots are rejected and vectors or direct clearances release reservations", () =>
    {
        var s = new Simulation(new[]
        {
            new Aircraft("FIRST", new Position(0, 5), 180, 1500, 140),
            new Aircraft("SECOND", new Position(0, 8), 180, 3000, 140)
        }) { Paused = true };
        True(s.ClearApproach("FIRST").Accepted);
        var rejected = s.ClearApproach("SECOND");
        True(!rejected.Accepted && rejected.Message.Contains("FIRST") && s.Find("SECOND").Status == FlightStatus.Controlled);
        True(!s.IssueVector("FIRST", 361, 3000, 140).Accepted);
        True(!s.ClearApproach("SECOND").Accepted);
        True(s.IssueVector("FIRST", 90, 3000, 140).Accepted && s.ClearApproach("SECOND").Accepted);
        True(!s.ClearApproach("FIRST").Accepted);
        True(s.ClearDirect("SECOND", "HARBX").Accepted && s.ClearApproach("FIRST").Accepted);
    }),
    ("An occupied runway rejects a short interval and accepts an arrival landing after the interval", () =>
    {
        var s = new Simulation(new[]
        {
            new Aircraft("FIRST", new Position(0, 4), 180, 1200, 140),
            new Aircraft("FAST", new Position(0, 10.0045), 180, 1300, 210, AircraftPerformance.Heavy),
            new Aircraft("LATER", new Position(0, 12), 180, 2500, 140)
        });
        True(s.ClearApproach("FIRST").Accepted);
        while (s.Landed == 0 && s.ElapsedSeconds < 120) s.Advance(0.1);
        True(s.ActiveRunwayStatus == RunwayStatus.Occupied);
        var rejected = s.ClearApproach("FAST");
        True(!rejected.Accepted && rejected.Message.Contains("landed recently") && s.Find("FAST").Status == FlightStatus.Controlled);
        True(s.ClearApproach("LATER").Accepted);
    }),
    ("Crosswind final crabs onto the centerline and excessive tailwind triggers a go-around", () =>
    {
        var crosswind = new Wind(270, 60);
        var crossing = One(0.8, 8, crosswind.HeadingForTrack(180, 130), 2400, 130, wind: crosswind);
        var flight = crossing.Find("TEST1");
        True(Math.Abs(flight.Heading - 180) > 25 && crossing.ClearApproach("TEST1").Accepted);
        Fly(crossing, 165);
        True(flight.Status == FlightStatus.Approach && Math.Abs(flight.Heading - 180) > 15);
        True(Math.Abs(flight.GroundTrack - 180) < 2 && Math.Abs(flight.Position.East) < 0.06);
        Fly(crossing, 140);
        True(crossing.Landed == 1 && crossing.GoArounds == 0);

        var tailwind = One(0, 8, 180, 2400, 140, wind: new Wind(0, 35));
        True(tailwind.ClearApproach("TEST1").Accepted);
        Fly(tailwind, 200);
        True(tailwind.GoArounds == 1 && tailwind.Landed == 0 && tailwind.Find("TEST1").Status == FlightStatus.GoAround);
    }),
    ("Wind-adjusted touchdown predictions protect landing intervals", () =>
    {
        Simulation Finals(Wind wind) => new(new[]
        {
            new Aircraft("FIRST", new Position(0, 4), 180, 1200, 140),
            new Aircraft("SECOND", new Position(0, 7.65), 180, 2295, 140)
        }, wind);
        var calm = Finals(default);
        var tailwind = Finals(new Wind(0, 15));
        True(calm.ClearApproach("FIRST").Accepted && calm.ClearApproach("SECOND").Accepted);
        True(tailwind.ClearApproach("FIRST").Accepted);
        True(!tailwind.ClearApproach("SECOND").Accepted);
        Fly(calm, 300);
        Fly(tailwind, 100);
        True(calm.Landed == 2 && tailwind.Landed == 1);
    }),
    ("Offset approach captures centerline before landing", () =>
    {
        var s = One(1.4, 10, 170, 3000, 200); True(s.ClearApproach("TEST1").Accepted);
        Fly(s, 360); True(s.Landed == 1);
    }),
    ("A high, fast, aligned inner-gate arrival can stabilize and land", () =>
    {
        var s = One(0, 4, 180, 2000, 210); True(s.ClearApproach("TEST1").Accepted);
        Fly(s, 240);
        var a = s.Find("TEST1");
        if (s.Landed != 1) throw new Exception($"Status {a.Status}; position {a.Position.East:F3}/{a.Position.North:F3}; heading {a.Heading:F1}; altitude {a.Altitude:F1}");
    }),
    ("Direct clearance preserves assigned altitude and speed and holds heading at the fix", () =>
    {
        var s = One(0, 16);
        var a = s.Find("TEST1");
        True(s.IssueVector("TEST1", 140, 3200, 210).Accepted);
        True(s.ClearDirect("test1", "harbx").Accepted);
        True(a.DirectFix?.Name == "HARBX" && a.Status == FlightStatus.Controlled);
        Near(3200, a.TargetAltitude);
        Near(210, a.TargetSpeed);
        for (int i = 0; i < 180 && a.DirectFix != null; i++) s.Advance(1);
        True(a.DirectFix == null && a.Position.DistanceTo(ApproachFix.Runway18[0].Position) < 0.35);
        True(s.Messages.Count(message => message.Contains("reached HARBX")) == 1);
        double heading = a.Heading;
        s.Advance(30);
        Near(heading, a.Heading);
        True(a.Status == FlightStatus.Controlled && s.Landed == 0);
    }),
    ("Direct-to-fix guidance corrects for wind and captures the fix", () =>
    {
        var s = One(2, 17, 195, wind: new Wind(270, 35));
        var flight = s.Find("TEST1");
        True(s.ClearDirect("TEST1", "HARBX").Accepted);
        for (int i = 0; i < 180 && flight.DirectFix != null; i++) s.Advance(1);
        True(flight.IsActive && flight.DirectFix == null);
        True(flight.Position.DistanceTo(ApproachFix.Runway18[0].Position) < 0.35);
    }),
    ("Performance profiles apply distinct rates to vectors and speed reductions", () =>
    {
        foreach (var (profile, turn, climb, descent, acceleration) in new[]
        {
            (AircraftPerformance.Light, 4.5, 2300d, 2400d, 3d),
            (AircraftPerformance.Medium, 3d, 1800d, 1800d, 2d),
            (AircraftPerformance.Heavy, 2.2, 1250d, 1350d, 1.3)
        })
        {
            var outbound = One(performance: profile);
            True(outbound.IssueVector("TEST1", 270, 6000, 250).Accepted);
            Fly(outbound, 10);
            var climbing = outbound.Find("TEST1");
            Near(180 + turn * 10, climbing.Heading);
            Near(3000 + climb / 6, climbing.Altitude);
            Near(180 + acceleration * 10, climbing.Speed);

            var inbound = One(altitude: 6000, speed: 220, performance: profile);
            True(inbound.IssueVector("TEST1", 90, 3000, 180).Accepted);
            Fly(inbound, 10);
            var descending = inbound.Find("TEST1");
            Near(180 - turn * 10, descending.Heading);
            Near(6000 - descent / 6, descending.Altitude);
            Near(220 - acceleration * 10, descending.Speed);
        }
        True(One().Find("TEST1").Performance == AircraftPerformance.Medium);
    }),
    ("Direct clearance captures fixes through close and wide turns", () =>
    {
        foreach (var profile in new[] { AircraftPerformance.Light, AircraftPerformance.Medium, AircraftPerformance.Heavy })
        foreach (double distance in new[] { 0.30, 0.8, 1.5, 2.4, 4.0, 10.0 })
        foreach (int radial in new[] { 0, 45, 90, 135, 180, 225, 270, 315 })
        foreach (int heading in new[] { 0, 45, 90, 135, 180, 225, 270, 315 })
        foreach (double speed in new[] { 120d, 300d })
        {
            // At 3600 seconds, distance in NM equals the knots passed to Advance.
            Position start = Navigation.Advance(new Position(0, 8), radial, distance, 3600);
            var s = One(start.East, start.North, heading, speed: speed, performance: profile);
            var a = s.Find("TEST1");
            True(s.ClearDirect("TEST1", "DUNES").Accepted);
            for (int i = 0; i < 450 && a.DirectFix != null; i++) s.Advance(1);
            if (a.DirectFix != null || !a.IsActive)
                throw new Exception($"{profile.Name} missed DUNES at {distance} NM, radial {radial}, heading {heading}, {speed} kt.");
        }
    }),
    ("Direct, vector and approach clearances replace the prior guidance only when valid", () =>
    {
        var s = One(0, 8, 180, 2400);
        var a = s.Find("TEST1");
        True(!s.ClearDirect("UNKNOWN", "HARBX").Accepted);
        True(s.ClearDirect("TEST1", "HARBX").Accepted);
        True(!s.ClearDirect("TEST1", "UNKNOWN").Accepted && a.DirectFix?.Name == "HARBX");
        True(!s.IssueVector("TEST1", 361, 3000, 180).Accepted && a.DirectFix?.Name == "HARBX");
        True(s.ClearDirect("TEST1", "INLET").Accepted && a.DirectFix?.Name == "INLET");
        True(s.IssueVector("TEST1", 180, 2400, 180).Accepted && a.DirectFix == null);
        True(s.ClearDirect("TEST1", "HARBX").Accepted);
        True(s.ClearApproach("TEST1").Accepted && a.Status == FlightStatus.Approach && a.DirectFix == null);
        s.Advance(10);
        double altitude = a.Altitude;
        double speed = a.Speed;
        True(s.ClearDirect("TEST1", "INLET").Accepted && a.Status == FlightStatus.Controlled);
        Near(altitude, a.TargetAltitude);
        Near(speed, a.TargetSpeed);
    }),
    ("Manual vector cancels approach", () =>
    {
        var s = One(0, 8, 180, 2400, 180); s.ClearApproach("TEST1");
        s.IssueVector("TEST1", 90, 3000, 200); True(s.Find("TEST1").Status == FlightStatus.Controlled);
        s.Advance(1); Near(177, s.Find("TEST1").Heading);
    }),
    ("Accepted approach envelope produces a landing or go-around across sampled extremes", () =>
    {
        foreach (var profile in new[] { AircraftPerformance.Light, AircraftPerformance.Medium, AircraftPerformance.Heavy })
        foreach (double x in new[] { -1.5, 0, 1.5 })
        foreach (double y in new[] { 4d, 8d, 12d })
        foreach (double h in new[] { 155d, 180d, 205d })
        foreach (double offset in new[] { -900d, 0, 900d })
        foreach (double v in new[] { 120d, 180d, 210d })
        {
            double a = y * 300 + offset;
            var s = One(x, y, h, a, v, profile);
            if (!s.ClearApproach("TEST1").Accepted) continue;
            var flight = s.Find("TEST1");
            for (int i = 0; i < 420 && flight.Status == FlightStatus.Approach; i++) s.Advance(1);
            if (flight.Status != FlightStatus.Landed && flight.Status != FlightStatus.GoAround)
                throw new Exception($"{profile.Name} failed approach x={x}, y={y}, h={h}, alt={a}, speed={v}");
        }
    }),
    ("An unstable final goes around automatically, flies all legs, and can be resequenced to land", () =>
    {
        var s = One(-1.5, 4, 155, 300, 120, AircraftPerformance.Light);
        True(s.ClearApproach("TEST1").Accepted);
        var flight = s.Find("TEST1");
        for (int i = 0; i < 120 && flight.Status == FlightStatus.Approach; i++) s.Advance(1);
        True(flight.Status == FlightStatus.GoAround && flight.Position.North > 0);
        True(s.Landed == 0 && s.Score == 0 && s.ActiveRunwayStatus == RunwayStatus.Clear);
        True(flight.DirectFix?.Name == "BAYMS" && flight.TargetAltitude == 3000);
        var legs = new HashSet<string>();
        for (int i = 0; i < 850 && flight.Status == FlightStatus.GoAround; i++)
        {
            legs.Add(flight.DirectFix!.Name);
            s.Advance(1);
        }
        True(legs.SetEquals(new[] { "BAYMS", "SHELF", "RELAY" }));
        True(flight.Status == FlightStatus.Controlled && flight.DirectFix == null && flight.Position.DistanceTo(new Position(8, 12)) < 0.35);
        True(s.Messages.Count(message => message.Contains("GO-AROUND: unstable final")) == 1);
        True(s.Messages.Any(message => message.Contains("ready for vectors")));
        Near(0, flight.TargetHeading);
        Near(3000, flight.Altitude);

        True(s.IssueVector("TEST1", 270, 3300, 160).Accepted);
        for (int i = 0; i < 240 && flight.Position.East > 0.9; i++) s.Advance(1);
        True(s.IssueVector("TEST1", 180, 3300, 160).Accepted);
        for (int i = 0; i < 150 && (flight.Position.North > 11.6 || Math.Abs(flight.Heading - 180) > 1); i++) s.Advance(1);
        True(s.ClearApproach("TEST1").Accepted);
        Fly(s, 360);
        True(s.Landed == 1 && s.Score == 100);
    }),
    ("An instructed go-around releases its runway slot and accepts a sequencing vector", () =>
    {
        var s = new Simulation(new[]
        {
            new Aircraft("FIRST", new Position(0, 5), 180, 1500, 140),
            new Aircraft("SECOND", new Position(0, 8), 180, 3000, 140)
        }) { Paused = true };
        True(!s.GoAround("FIRST").Accepted);
        True(s.ClearApproach("FIRST").Accepted && !s.ClearApproach("SECOND").Accepted);
        True(s.GoAround("FIRST").Accepted && s.ClearApproach("SECOND").Accepted);
        True(!s.GoAround("FIRST").Accepted && !s.ClearApproach("FIRST").Accepted);
        True(s.Find("FIRST").Status == FlightStatus.GoAround);
        True(s.IssueVector("FIRST", 90, 3000, 180).Accepted);
        True(s.Find("FIRST").Status == FlightStatus.Controlled && s.Find("FIRST").DirectFix == null);
        True(s.ActiveRunwayStatus == RunwayStatus.Clear && s.ElapsedSeconds == 0);
    }),
    ("Changing runway on short final cancels the landing and preserves the original missed route", () =>
    {
        var s = One(0, 4, 180, 1200, 140);
        var flight = s.Find("TEST1");
        True(s.ClearApproach("TEST1").Accepted);
        Fly(s, 95);
        True(flight.Status == FlightStatus.Approach && flight.Position.North < 0.4);
        s.Paused = true;
        long revision = s.StateRevision;
        True(s.ChangeRunway(RunwayEnd.Runway36).Accepted && s.StateRevision > revision);
        True(flight.Status == FlightStatus.GoAround && flight.AssignedRunway == RunwayEnd.Runway18);
        True(flight.DirectFix?.Name == "BAYMS" && flight.GoArounds == 1 && s.GoArounds == 1);
        True(s.ActiveRunwayStatus == RunwayStatus.Clear && s.Landed == 0 && s.Score == 0);
        True(!s.ChangeRunway(RunwayEnd.Runway36).Accepted && !s.ChangeRunway((RunwayEnd)27).Accepted);
        True(!s.ClearApproach("TEST1").Accepted && s.ElapsedSeconds == 95);
        s.Paused = false;
        var legs = new HashSet<string>();
        for (int i = 0; i < 720 && flight.Status == FlightStatus.GoAround; i++)
        {
            legs.Add(flight.DirectFix!.Name);
            s.Advance(1);
        }
        True(legs.SetEquals(new[] { "BAYMS", "SHELF", "RELAY" }));
        True(s.Landed == 0 && flight.Status == FlightStatus.Controlled && s.ActiveRunway == RunwayEnd.Runway36);
        True(!s.ClearDirect("TEST1", "HARBX").Accepted && s.ClearDirect("TEST1", "SANDS").Accepted);
    }),
    ("Runway 36 final projects descent northbound and can be sent around when switching back", () =>
    {
        var runway = RunwayEnd.Runway36;
        var s = new Simulation(new[]
        {
            new Aircraft("FINAL", runway.AtDistance(8), 0, 2400, 140),
            new Aircraft("LOW", runway.AtDistance(8, 2), 0, 1000, 140)
        });
        True(s.ChangeRunway(runway).Accepted && s.ClearApproach("FINAL").Accepted);
        True(s.Warnings.Count == 1);
        Near(400d / (140d / 3600 * 300), s.Warnings[0].SecondsToLoss);
        True(s.ChangeRunway(RunwayEnd.Runway18).Accepted);
        var flight = s.Find("FINAL");
        True(flight.Status == FlightStatus.GoAround && flight.DirectFix?.Name == "COVEM");
        True(s.Warnings.Count == 0);
    }),
    ("Published holds repeat in wind and accept altitude changes without restarting the circuit", () =>
    {
        foreach (HoldingPattern hold in HoldingPattern.Published)
        foreach (AircraftPerformance profile in new[] { AircraftPerformance.Light, AircraftPerformance.Medium, AircraftPerformance.Heavy })
        foreach (Wind wind in new[] { new Wind(20, 60), new Wind(270, 45), default })
        {
            var s = One(hold.Fix.East, hold.Fix.North, 210, 4200, 185, profile, wind);
            var flight = s.Find("TEST1");
            True(!s.ClearHold("TEST1", "invalid", 4000).Accepted);
            True(!s.ClearHold("TEST1", hold.Name, double.NaN).Accepted);
            True(!s.ClearHold("TEST1", hold.Name, 2999).Accepted);
            True(s.ClearHold("TEST1", hold.Name, 4000).Accepted && !s.ClearApproach("TEST1").Accepted);

            int transitions = 0;
            int previousLeg = flight.HoldingLeg;
            for (int i = 0; i < 1850 && transitions < 9 && flight.IsActive; i++)
            {
                s.Advance(1);
                if (flight.HoldingLeg == previousLeg) continue;
                transitions++;
                True(flight.EstablishedInHold && flight.HoldingLeg == (previousLeg + 1) % hold.Waypoints.Count);
                previousLeg = flight.HoldingLeg;
                if (transitions == 2)
                    True(s.ClearHold("TEST1", hold.Name, 5000).Accepted && flight.HoldingLeg == previousLeg);
            }
            if (transitions < 9)
                throw new Exception($"{profile.Name} at {hold.Name} with {wind.Knots} kt from {wind.FromDegrees}: completed {transitions} legs.");
            True(s.Messages.Count(message => message.Contains("established in the")) == 1);
            Near(5000, flight.Altitude);
            Near(170, flight.Airspeed);
            s.Paused = true;
            double heading = flight.Heading;
            True(s.ReleaseHold("TEST1").Accepted && !s.ReleaseHold("TEST1").Accepted);
            True(flight.Hold == null && flight.CanVector && flight.IsAirborne);
            Near(heading, flight.TargetHeading);
            Near(5000, flight.TargetAltitude);
        }
    }),
    ("A vector or direct clearance cancels a hold and a hold cannot replace final", () =>
    {
        var s = One(0, 8, 180, 2400, 140);
        var flight = s.Find("TEST1");
        True(s.ClearHold("TEST1", "BUOYS", 3500).Accepted);
        True(s.ClearDirect("TEST1", "HARBX").Accepted && flight.Hold == null && flight.DirectFix?.Name == "HARBX");
        True(s.ClearHold("TEST1", "ANCHR", 4500).Accepted);
        True(s.IssueVector("TEST1", 180, 3000, 140).Accepted && flight.Hold == null);
        True(s.ClearApproach("TEST1").Accepted && !s.ClearHold("TEST1", "ANCHR", 4500).Accepted);
        True(flight.Status == FlightStatus.Approach);
        True(s.GoAround("TEST1").Accepted && s.ClearHold("TEST1", "ANCHR", 4500).Accepted && flight.DirectFix == null);
    }),
    ("Every performance profile completes the published missed approach route", () =>
    {
        foreach (var profile in new[] { AircraftPerformance.Light, AircraftPerformance.Medium, AircraftPerformance.Heavy })
        {
            var s = One(1.4, 10, 170, 3500, 200, profile);
            True(s.ClearApproach("TEST1").Accepted && s.GoAround("TEST1").Accepted);
            var flight = s.Find("TEST1");
            Near(3500, flight.TargetAltitude);
            for (int i = 0; i < 930 && flight.Status == FlightStatus.GoAround; i++) s.Advance(1);
            True(flight.Status == FlightStatus.Controlled && flight.Position.DistanceTo(new Position(8, 12)) < 0.35);
            Near(3500, flight.Altitude);
            True(s.Landed == 0 && s.Exited == 0);
        }
    }),
    ("Flying over runway without clearance does not land", () =>
    {
        var s = One(0, 1, 180, 100, 140); s.Advance(40);
        True(s.Landed == 0); True(s.Find("TEST1").IsActive);
    }),
    ("Sector exit is counted once and rejects later commands", () =>
    {
        var s = One(29.99, 0, 90); s.Advance(1);
        True(s.Exited == 1); True(s.Score == -50); True(s.Finished);
        s.Advance(60); True(s.Exited == 1); True(!s.ClearApproach("TEST1").Accepted);
    }),
    ("Trails and message history remain bounded", () =>
    {
        var s = One(); s.IssueVector("TEST1", 0, 3000, 120); Fly(s, 120);
        True(s.Find("TEST1").Trail.Count == 12);
        for (int i = 0; i < 50; i++) s.IssueVector("MISSING", 0, 3000, 120);
        True(s.Messages.Count == 30);
    }),
    ("Seeded arrival positions reproduce exactly and vary by seed", () =>
    {
        var first = Simulation.CoastalArrival(42);
        var replay = Simulation.CoastalArrival(42);
        var different = Simulation.CoastalArrival(43);
        for (int i = 0; i < first.Aircraft.Count; i++)
        {
            var position = first.Aircraft[i].Position;
            Near(position.East, replay.Aircraft[i].Position.East);
            Near(position.North, replay.Aircraft[i].Position.North);
            True(position.DistanceTo(different.Aircraft[i].Position) > 0);
        }
    }),
    ("Randomized arrivals start inside the sector with horizontal separation", () =>
    {
        for (int seed = 0; seed < 256; seed++)
        {
            var shift = Simulation.CoastalArrival(seed);
            True(shift.Aircraft.Count == 4 && shift.Conflicts.Count == 0 && shift.Score == 0);
            for (int i = 0; i < shift.Aircraft.Count; i++)
            {
                var position = shift.Aircraft[i].Position;
                True(Math.Abs(position.East) < 30 && Math.Abs(position.North) < 30);
                for (int j = i + 1; j < shift.Aircraft.Count; j++)
                    True(position.DistanceTo(shift.Aircraft[j].Position) >= Simulation.HorizontalSeparationNm);
            }

            True(shift.IssueVector("GULF21", 180, 3000, 180).Accepted);
            while (shift.Find("GULF21").Position.North > 11 && shift.ElapsedSeconds < 240)
                shift.Advance(1);
            True(shift.ClearApproach("GULF21").Accepted);
            Fly(shift, 420);
            True(shift.Find("GULF21").Status == FlightStatus.Landed);
        }
    }),
    ("Track handoffs preserve clearance authority until accepted and replay pending and accepted states", () =>
    {
        var definition = new ScenarioDefinition("track-transfer", "Track Transfer", 30, new[]
        {
            new ScenarioArrival("IN", 0, "EAST", new Position(20, 15), 270, 5500, 180, inboundHandoff: true),
            new ScenarioArrival("OUT", 0, "WEST", new Position(-20, 15), 270, 5500, 180)
        });
        var sim = definition.CreateSimulation(42, ShiftDifficulty.Standard);
        var inbound = sim.Find("IN");
        var outbound = sim.Find("OUT");
        True(inbound.Handoff == TrackHandoff.InboundPending && !inbound.OwnedByApproach);
        True(!sim.IssueVector("IN", 270, 5000, 180).Accepted && !sim.AcquireTrack("IN").Accepted);
        True(sim.AcceptTrackHandoff("IN").Accepted && inbound.OwnedByApproach);
        True(inbound.Handoff == TrackHandoff.InboundAccepted && !sim.AcceptTrackHandoff("IN").Accepted);
        True(sim.IssueVector("IN", 270, 5000, 180).Accepted);
        True(sim.OfferTrackHandoff("OUT").Accepted && outbound.OwnedByApproach);
        True(!sim.OfferTrackHandoff("OUT").Accepted && !sim.AcceptTrackHandoff("OUT").Accepted);
        True(sim.CancelTrackHandoff("OUT").Accepted && outbound.Handoff == TrackHandoff.None);
        True(sim.OfferTrackHandoff("OUT").Accepted);
        sim.Advance(Simulation.AdjacentHandoffResponseSeconds - Simulation.StepSeconds);
        True(outbound.Handoff == TrackHandoff.OutboundPending && outbound.OwnedByApproach);
        var pending = sim.CreateCheckpoint(42).Restore(definition, ShiftDifficulty.Standard);
        True(pending.Find("OUT").Handoff == TrackHandoff.OutboundPending && pending.Find("IN").OwnedByApproach);
        True(sim.IssueVector("OUT", 270, 5500, 180).Accepted);
        sim.Advance(Simulation.StepSeconds);
        True(outbound.Handoff == TrackHandoff.OutboundAccepted && outbound.Owner == TrackOwner.Adjacent);
        True(!sim.IssueVector("OUT", 0, 5500, 180).Accepted && !sim.CancelTrackHandoff("OUT").Accepted);
        var accepted = sim.CreateCheckpoint(42).Restore(definition, ShiftDifficulty.Standard);
        True(accepted.Find("OUT").Handoff == TrackHandoff.OutboundAccepted && !accepted.Find("OUT").OwnedByApproach);
        sim.Advance(Simulation.AcceptedHandoffDisplaySeconds);
        True(inbound.Handoff == TrackHandoff.None && outbound.Handoff == TrackHandoff.None);
        True(outbound.Owner == TrackOwner.Adjacent);
        Fly(sim, 205);
        True(outbound.Status == FlightStatus.HandedOff && sim.Exited == 0 && sim.Score == 0);
    }),
    ("Point-outs acknowledge and expire on simulation time without changing control or replay", () =>
    {
        var definition = new ScenarioDefinition("point-out", "Point-out", 30, new[]
        {
            new ScenarioArrival("APP", 0, "WEST", new Position(-10, 15), 90, 5500, 180),
            new ScenarioArrival("ADJ", 0, "EAST", new Position(20, 15), 270, 7500, 180, inboundHandoff: true)
        });
        var sim = definition.CreateSimulation(42, ShiftDifficulty.Standard);
        var flight = sim.Find("APP");
        True(!sim.PointOutTrack("ADJ").Accepted && !sim.PointOutTrack("MISSING").Accepted);
        True(sim.PointOutTrack("APP").Accepted && !sim.PointOutTrack("APP").Accepted);
        True(flight.PointOut == TrackPointOut.Pending && flight.OwnedByApproach && flight.Handoff == TrackHandoff.None);
        True(sim.IssueVector("APP", 90, 5000, 175).Accepted);
        sim.Paused = true;
        sim.Advance(Simulation.PointOutResponseSeconds);
        True(flight.PointOut == TrackPointOut.Pending);
        sim.Paused = false;
        sim.Advance(Simulation.PointOutResponseSeconds - Simulation.StepSeconds);
        var pending = sim.CreateCheckpoint(42).Restore(definition, ShiftDifficulty.Standard);
        True(pending.Find("APP").PointOut == TrackPointOut.Pending && pending.Find("APP").OwnedByApproach);
        sim.Advance(Simulation.StepSeconds);
        True(flight.PointOut == TrackPointOut.Acknowledged && flight.OwnedByApproach && flight.Handoff == TrackHandoff.None);
        True(sim.IssueVector("APP", 90, 4500, 180).Accepted && !sim.PointOutTrack("APP").Accepted);
        True(sim.Messages.Count(entry => entry.Contains("point-out acknowledged")) == 1);
        var acknowledged = sim.CreateCheckpoint(42).Restore(definition, ShiftDifficulty.Standard);
        True(acknowledged.Find("APP").PointOut == TrackPointOut.Acknowledged && acknowledged.Find("APP").OwnedByApproach);
        sim.Advance(Simulation.PointOutDisplaySeconds);
        True(flight.PointOut == TrackPointOut.None && sim.PointOutTrack("APP").Accepted);
    }),
    ("Combined controller positions fold ownership and survive checkpoints in a 40-aircraft shift", () =>
    {
        var arrivals = new List<ScenarioArrival>
        {
            new("INBOUND", 0, "EAST", new Position(10, 10), 180, 5000, 160, inboundHandoff: true),
            new("FINAL", 0, "NORTH", new Position(0, 8), 180, 2400, 140)
        };
        for (int i = 0; i < 37; i++)
            arrivals.Add(new ScenarioArrival($"BG{i:00}", 0, "WEST",
                new Position(-24 + i % 7 * 7, -27 + i / 7 * 5), 90, 12000, 160));
        var scenario = new ScenarioDefinition("position-check", "Position Check", 30, arrivals,
            new[] { new ScenarioDeparture("DEP", 0, "SOUTH OUT") });

        var baseline = scenario.CreateSimulation(42);
        True(baseline.Aircraft.Count == 40 && baseline.Find("INBOUND").Handoff == TrackHandoff.InboundPending &&
            baseline.Find("INBOUND").Owner == TrackOwner.Adjacent);
        True(baseline.CreateCheckpoint(42).StaffedPositions == null);

        var sim = scenario.CreateSimulation(42, positions: ControllerPositions.None);
        var inbound = sim.Find("INBOUND");
        var final = sim.Find("FINAL");
        var departure = sim.Find("DEP");
        True(sim.Aircraft.Count == 40 && inbound.OwnedByApproach && inbound.Handoff == TrackHandoff.None);
        True(!sim.CanPointOutTrack(inbound) && !sim.PointOutTrack("INBOUND").Accepted &&
            !sim.OfferTrackHandoff("INBOUND").Accepted);
        True(sim.ClearApproach("FINAL").Accepted && final.OwnedByApproach &&
            !sim.OfferTrackHandoff("FINAL", TrackOwner.Tower).Accepted);
        True(sim.ClearTakeoff("DEP").Accepted && !sim.OfferTrackHandoff("DEP", TrackOwner.Departure).Accepted);
        sim.Advance(30);

        var serializer = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(ShiftCheckpoint));
        using var saved = new MemoryStream();
        serializer.WriteObject(saved, sim.CreateCheckpoint(42));
        saved.Position = 0;
        var restored = ((ShiftCheckpoint)serializer.ReadObject(saved)!).Restore(scenario, ShiftDifficulty.Standard);
        True(restored.StaffedPositions == ControllerPositions.None && restored.Find("INBOUND").OwnedByApproach &&
            restored.Find("FINAL").Status == FlightStatus.Approach && restored.Find("DEP").Status == departure.Status);
        for (int second = 0; second < 650 && !sim.CanHandOff(departure); second++)
            sim.Advance(1);
        True(sim.CanHandOff(departure) && sim.HandOff("DEP").Accepted && sim.HandedOff == 1 && sim.Landed == 1);
    }),
    ("An accepted handoff clears the point-out when ownership changes", () =>
    {
        var sim = One();
        var flight = sim.Find("TEST1");
        True(sim.OfferTrackHandoff("TEST1").Accepted && sim.PointOutTrack("TEST1").Accepted);
        sim.Advance(Simulation.PointOutResponseSeconds);
        True(flight.PointOut == TrackPointOut.Acknowledged && flight.Handoff == TrackHandoff.OutboundPending);
        sim.Advance(Simulation.AdjacentHandoffResponseSeconds - Simulation.PointOutResponseSeconds);
        True(!flight.OwnedByApproach && flight.PointOut == TrackPointOut.None &&
            flight.Handoff == TrackHandoff.OutboundAccepted && !sim.PointOutTrack("TEST1").Accepted);
    }),
    ("Tower owns the final after acceptance and offers missed approaches back to Approach", () =>
    {
        var definition = new ScenarioDefinition("tower", "Tower", 30,
            new[] { new ScenarioArrival("FINAL", 0, "NORTH", new Position(0, 9), 180, 2700, 160) });
        var sim = definition.CreateSimulation(42);
        var flight = sim.Find("FINAL");
        True(!sim.OfferTrackHandoff("FINAL", TrackOwner.Tower).Accepted);
        True(sim.ClearApproach("FINAL").Accepted && sim.OfferTrackHandoff("FINAL", TrackOwner.Tower).Accepted);
        True(flight.OwnedByApproach && flight.HandoffPartner == TrackOwner.Tower);
        var serializer = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(ShiftCheckpoint));
        using var saved = new MemoryStream();
        serializer.WriteObject(saved, sim.CreateCheckpoint(42));
        saved.Position = 0;
        var restored = ((ShiftCheckpoint)serializer.ReadObject(saved)!).Restore(definition, ShiftDifficulty.Standard);
        True(restored.Find("FINAL").HandoffPartner == TrackOwner.Tower);
        restored.Paused = false;
        restored.Advance(Simulation.AdjacentHandoffResponseSeconds);
        True(restored.Find("FINAL").Owner == TrackOwner.Tower);

        sim.Advance(Simulation.AdjacentHandoffResponseSeconds);
        True(flight.Owner == TrackOwner.Tower && flight.Handoff == TrackHandoff.OutboundAccepted);
        True(!sim.AcquireTrack("FINAL").Accepted && !sim.RequestIdent("FINAL").Accepted);
        True(sim.ChangeRunway(RunwayEnd.Runway36).Accepted);
        True(flight.Owner == TrackOwner.Tower && flight.Status == FlightStatus.GoAround &&
            flight.Handoff == TrackHandoff.InboundPending);
        True(!sim.IssueVector("FINAL", 180, 3000, 160).Accepted);
        True(sim.AcceptTrackHandoff("FINAL").Accepted && flight.OwnedByApproach);
        True(sim.IssueVector("FINAL", 180, 3000, 160).Accepted);

        Fly(restored, 320);
        True(restored.Landed == 1 && restored.Find("FINAL").Owner == TrackOwner.Tower);
    }),
    ("An outbound offer expires if the track is no longer ready", () =>
    {
        var sim = One();
        True(sim.OfferTrackHandoff("TEST1").Accepted && sim.ClearDirect("TEST1", "HARBX").Accepted);
        sim.Advance(Simulation.AdjacentHandoffResponseSeconds);
        True(sim.Find("TEST1").Handoff == TrackHandoff.None && sim.Find("TEST1").OwnedByApproach);
    }),
    ("Coastal shift can land all four arrivals without a separation breach", () =>
    {
        var shift = Simulation.CoastalArrival(49484);
        True(shift.AcquireTrack("BAY315").Accepted);
        True(shift.AcceptTrackHandoff("LONE42").Accepted);
        True(shift.AcceptTrackHandoff("COAST7").Accepted);
        var actions = new (int Time, string Flight, (int Heading, int Altitude, int Speed)? Vector)[]
        {
            (0, "GULF21", (180, 3000, 180)),
            (0, "LONE42", (270, 7000, 170)),
            (0, "COAST7", (0, 6000, 140)),
            (0, "BAY315", (90, 9000, 140)),
            (135, "GULF21", null),
            (260, "BAY315", (180, 3000, 140)),
            (264, "LONE42", (180, 3300, 170)),
            (300, "COAST7", (90, 6000, 140)),
            (400, "LONE42", null),
            (625, "BAY315", null),
            (770, "COAST7", (180, 3000, 140)),
            (920, "COAST7", null),
        };
        int previousTime = 0;
        foreach (var (time, callsign, vector) in actions)
        {
            Fly(shift, time - previousTime);
            previousTime = time;
            CommandResult result = vector is { } target
                ? shift.IssueVector(callsign, target.Heading, target.Altitude, target.Speed)
                : shift.ClearApproach(callsign);
            if (!result.Accepted)
            {
                var flight = shift.Find(callsign);
                throw new Exception($"At {time}s, {callsign} at {flight.Position.East:F2} E / {flight.Position.North:F2} N, {flight.Heading:F0}°, {flight.Altitude:F0} ft: {result.Message}");
            }
        }
        Fly(shift, 420);
        True(shift.Finished && shift.Landed == 4 && shift.Exited == 0);
        True(shift.SeparationEvents == 0 && shift.Score == 400);
    }),
    ("Uncontrolled coastal shift ends with all four arrivals accounted for as exits", () =>
    {
        var shift = Simulation.CoastalArrival(49484);
        Fly(shift, 1500);
        True(shift.Finished && shift.Landed == 0 && shift.Exited == 4);
        True(shift.Score == -200 - 25 * shift.SeparationEvents);
        double finishTime = shift.ElapsedSeconds;
        shift.Advance(60);
        Near(finishTime, shift.ElapsedSeconds);
    }),
    ("Harbor Flow JSON reproduces seeded check-ins independent of frame timing", () =>
    {
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "HarborFlow.json"));
        var definition = ScenarioJson.Parse(json);
        True(definition.Id == "harbor-flow" && definition.Name == "Harbor Flow" && definition.ArrivalCount == 6);
        var first = definition.CreateSimulation(42);
        var replay = definition.CreateSimulation(42);
        var different = definition.CreateSimulation(43);
        True(first.TotalFlights == 6 && first.PendingArrivals == 5 && first.Aircraft.Count == 1);
        True(first.Find("GULF21").Position.DistanceTo(different.Find("GULF21").Position) > 0);
        True(!first.TryGetNextArrival(out _));
        Fly(first, 30);
        True(first.TryGetNextArrival(out var notice) && notice.Callsign == "LONE42" && notice.Gate == "EAST" && notice.AtSeconds == 75);
        Fly(first, 45);
        replay.Advance(18.75, 4);
        True(first.Aircraft.Count == 2 && first.PendingArrivals == 4 && first.TotalFlights == 6);
        Near(75, first.ElapsedSeconds);
        for (int i = 0; i < first.Aircraft.Count; i++)
            Near(0, first.Aircraft[i].Position.DistanceTo(replay.Aircraft[i].Position));
        True(first.Messages.SequenceEqual(replay.Messages));
        Fly(first, 1500);
        True(first.Finished && first.Exited == 6 && first.PendingArrivals == 0);
        True(first.Find("GULF21").Performance == AircraftPerformance.Medium);
        True(first.Find("LONE42").Performance == AircraftPerformance.Heavy);
        True(first.Find("COAST7").Performance == AircraftPerformance.Light);
    }),
    ("Scenario profile is optional and unknown names are rejected", () =>
    {
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "HarborFlow.json"));
        var legacy = ScenarioJson.Parse(json.Replace("\"performance\": \"heavy\", ", "")).CreateSimulation(42);
        Fly(legacy, 75);
        True(legacy.Find("LONE42").Performance == AircraftPerformance.Medium);
        Throws<FormatException>(() => ScenarioJson.Parse(json.Replace("\"heavy\"", "\"unknown\"")));
    }),
    ("Departures roll on the runway and climb at their profile rates", () =>
    {
        foreach (var (profile, roll, liftoff, climb) in new[]
        {
            (AircraftPerformance.Light, 20, 115d, 2100d),
            (AircraftPerformance.Medium, 27, 130d, 1600d),
            (AircraftPerformance.Heavy, 34, 145d, 1100d)
        })
        {
            var scenario = new ScenarioDefinition("outbound", "Outbound", 45, Array.Empty<ScenarioArrival>(),
                new[] { new ScenarioDeparture("DEP1", 0, "WEST OUT", profile), new ScenarioDeparture("DEP2", 0, "EAST OUT") });
            var s = scenario.CreateSimulation(42);
            var flight = s.Find("DEP1");
            True(flight.Status == FlightStatus.HoldingShort && !flight.IsAirborne && !s.Finished);
            True(!s.IssueVector("DEP1", 180, 5000, 190).Accepted && !s.HandOff("DEP1").Accepted);
            True(s.ClearTakeoff("DEP1").Accepted && s.ActiveRunwayOccupant == flight);
            True(!s.ClearTakeoff("DEP2").Accepted && !s.ClearTakeoff("DEP1").Accepted);
            Fly(s, roll - 1);
            True(flight.Status == FlightStatus.TakingOff && s.Conflicts.Count == 0);
            Near(liftoff * (roll - 1) / roll, flight.Speed);
            Fly(s, 1);
            True(flight.Status == FlightStatus.Departure && flight.IsAirborne);
            Near(liftoff, flight.Speed);
            True(!s.ClearTakeoff("DEP2").Accepted && !s.ResumeDepartureRoute("DEP1").Accepted);
            Fly(s, 10);
            Near(climb / 6, flight.Altitude);
            Near(180, flight.Heading);
            True(s.ActiveRunwayStatus == RunwayStatus.Spacing && s.ActiveRunwayOccupant == null);
        }
    }),
    ("A takeoff waits for imminent arrivals and uses the gap after runway occupancy", () =>
    {
        var scenario = new ScenarioDefinition("runway-pair", "Runway Pair", 45,
            new[] { new ScenarioArrival("ARR", 0, "NORTH", new Position(0, 8), 180, 2400, 140) },
            new[] { new ScenarioDeparture("DEP", 0, "SOUTH OUT", AircraftPerformance.Heavy) });
        var s = scenario.CreateSimulation(42);
        True(s.ClearApproach("ARR").Accepted);
        Fly(s, 175);
        True(!s.ClearTakeoff("DEP").Accepted && s.Find("DEP").Status == FlightStatus.HoldingShort);
        Fly(s, 55);
        True(s.Landed == 1 && s.ActiveRunwayStatus == RunwayStatus.Occupied && !s.ClearTakeoff("DEP").Accepted);
        Fly(s, 21);
        True(s.ActiveRunwayStatus == RunwayStatus.Spacing && s.ClearTakeoff("DEP").Accepted);
        True(s.ActiveRunwayOccupant == s.Find("DEP"));
    }),
    ("Operations tutorial pauses for each clearance and its prompt-free replay uses identical traffic", () =>
    {
        var guided = OperationsLesson.CreateSimulation();
        var practice = OperationsLesson.CreateSimulation();
        var lesson = new OperationsLesson(guided);
        var steps = new HashSet<OperationsLesson.Step>();
        const string arrival = OperationsLesson.ArrivalCallsign;
        const string lead = OperationsLesson.LeadCallsign;
        const string departure = OperationsLesson.DepartureCallsign;
        var hold = HoldingPattern.Published[0];
        True(guided.Paused && practice.Paused);
        True(!lesson.AllowsRunwayAction(guided.Find(departure)));
        True(!lesson.AllowsHold(guided.Find(lead), hold));
        True(!lesson.AllowsHold(guided.Find(arrival), HoldingPattern.Published[1]));

        void Command(Func<Simulation, CommandResult> clearance)
        {
            CommandResult result = clearance(guided);
            if (!result.Accepted) throw new Exception($"{lesson.Current}: {result.Message}");
            True(clearance(practice).Accepted);
        }

        for (int frame = 0; frame < 2000 && !guided.Finished; frame++)
        {
            var step = lesson.Current;
            steps.Add(step);
            True(guided.Paused == !lesson.IsWaiting);
            switch (step)
            {
                case OperationsLesson.Step.Hold:
                    True(lesson.AllowsHold(guided.Find(arrival), hold));
                    Command(s => s.ClearHold(arrival, hold.Name, OperationsLesson.HoldAltitude));
                    break;
                case OperationsLesson.Step.LeadApproach:
                    True(lesson.AllowsRunwayAction(guided.Find(lead)));
                    Command(s => s.ClearApproach(lead));
                    break;
                case OperationsLesson.Step.Takeoff:
                    True(guided.Landed == 1 && guided.Find(arrival).EstablishedInHold);
                    Command(s => s.ClearTakeoff(departure));
                    break;
                case OperationsLesson.Step.Release:
                    True(lesson.AllowsRelease(guided.Find(arrival)) && guided.Find(departure).IsAirborne);
                    Command(s => s.ReleaseHold(arrival));
                    break;
                case OperationsLesson.Step.WestVector:
                case OperationsLesson.Step.SouthVector:
                    int heading = lesson.VectorHeading;
                    True(heading == (step == OperationsLesson.Step.WestVector ? 268 : 187));
                    True(lesson.AllowsVector(guided.Find(arrival)));
                    True(lesson.MatchesVector(heading, OperationsLesson.VectorAltitude, OperationsLesson.VectorSpeed));
                    True(!lesson.MatchesVector(heading + 1, OperationsLesson.VectorAltitude, OperationsLesson.VectorSpeed));
                    Command(s => s.IssueVector(arrival, heading, OperationsLesson.VectorAltitude, OperationsLesson.VectorSpeed));
                    lesson.VectorIssued();
                    break;
                case OperationsLesson.Step.ArrivalApproach:
                    Command(s => s.ClearApproach(arrival));
                    break;
                case OperationsLesson.Step.Handoff:
                    Command(s => s.OfferTrackHandoff(departure, TrackOwner.Departure));
                    break;
                case OperationsLesson.Step.WaitForAcceptance:
                    True(guided.Find(departure).Handoff == TrackHandoff.OutboundPending);
                    goto default;
                default:
                    practice.Paused = false;
                    guided.Advance(0.25, 4);
                    practice.Advance(0.25, 4);
                    break;
            }
            lesson.Observe();
        }
        if (!guided.CleanShift || steps.Count != Enum.GetValues<OperationsLesson.Step>().Length)
            throw new Exception($"Lesson stopped at {lesson.Current}. Landed {guided.Landed}, handed off {guided.HandedOff}, exited {guided.Exited}, breaches {guided.SeparationEvents}.");

        True(practice.CleanShift && practice.Score == guided.Score && practice.ElapsedTicks == guided.ElapsedTicks);
        True(practice.Landed == 2 && practice.HandedOff == 1 && practice.Score == 300);
        True(guided.Aircraft.Zip(practice.Aircraft).All(pair =>
            pair.First.Position.DistanceTo(pair.Second.Position) < 1e-9));
    }),
    ("Training exercises start paused and support the operations described in the guide", () =>
    {
        var solo = TrainingExercises.Create(TrainingExercise.FirstSolo);
        True(solo.Paused && solo.ArrivalCount == 2 && solo.StaffedPositions == ControllerPositions.None);
        solo.Paused = false;
        for (int second = 0; second < 700 && !solo.Finished; second++)
        {
            foreach (Aircraft flight in solo.Aircraft.Where(flight => flight.Status == FlightStatus.Controlled &&
                RunwayEnd.Runway18.DistanceToThreshold(flight.Position) <= 11.5))
                True(solo.ClearApproach(flight.Callsign).Accepted);
            solo.Advance(1);
        }
        True(solo.CleanShift && solo.Landed == 2 && solo.Score == 200);

        var tracks = TrainingExercises.Create(TrainingExercise.TrackData);
        True(tracks.Paused && tracks.Find("BAY315").Plan == null);
        True(tracks.AcceptTrackHandoff("LONE42").Accepted && tracks.AcceptTrackHandoff("COAST7").Accepted);
        True(tracks.AcquireTrack("BAY315").Accepted);
        True(tracks.SaveFlightPlan("BAY315", "KORG", "KBAY", "DCT HARBX", 5000).Accepted);
        True(tracks.AssignBeaconCode("BAY315", "0456").Accepted);
        True(tracks.PointOutTrack("GULF21").Accepted);
        tracks.Paused = false;
        tracks.Advance(5);
        True(tracks.Find("BAY315").FlightPlanMatched && tracks.Find("GULF21").PointOut == TrackPointOut.Acknowledged);
        True(tracks.TerminateTrack("GULF21").Accepted && tracks.AcquireTrack("GULF21").Accepted);
        True(tracks.ClearApproach("GULF21").Accepted && tracks.OfferTrackHandoff("GULF21", TrackOwner.Tower).Accepted);

        var wake = TrainingExercises.Create(TrainingExercise.WakeSpacing);
        True(wake.Paused && wake.GetArrivalSpacing(wake.Find("BAY42"))?.ShortAtLeadTouchdown == true);
        True(wake.IssueVector("BAY42", 180, 3450, 140).Accepted);
        wake.Paused = false;
        wake.Advance(22);
        True(wake.GetArrivalSpacing(wake.Find("BAY42"))?.ShortAtLeadTouchdown == false);

        var closure = TrainingExercises.Create(TrainingExercise.RunwayClosure);
        True(closure.Paused && closure.SecondsUntilRunwayClosure == 15);
        closure.Paused = false;
        closure.Advance(15);
        True(closure.ActiveRunwayStatus == RunwayStatus.Closed && !closure.ClearTakeoff("CAPE12").Accepted);
        closure.Advance(45);
        True(closure.ActiveRunwayStatus == RunwayStatus.Clear && closure.ClearTakeoff("CAPE12").Accepted);

        var change = TrainingExercises.Create(TrainingExercise.RunwayChange);
        True(change.Paused && change.ClearApproach("GULF21").Accepted && change.GoAround("GULF21").Accepted);
        change = TrainingExercises.Create(TrainingExercise.RunwayChange);
        True(change.ClearApproach("GULF21").Accepted && change.ChangeRunway(RunwayEnd.Runway36).Accepted);
        True(change.Find("GULF21").DirectFix.Name == "BAYMS" && change.ClearApproach("BAY42").Accepted);
    }),
    ("A windy mixed shift uses a hold to sequence a departure and replays the circuit and release", () =>
    {
        var hold = HoldingPattern.Published[0];
        var wind = new Wind(250, 20);
        var definition = new ScenarioDefinition("hold-gap", "Hold for a departure", 45, new[]
        {
            new ScenarioArrival("LEAD", 0, "NORTH", new Position(0, 8), 180, 2400, 140),
            new ScenarioArrival("HELD", 0, "EAST", hold.Fix, 0, 3500, 170)
        }, new[] { new ScenarioDeparture("DEP", 0, "SOUTH OUT") }, wind: wind);
        var s = definition.CreateSimulation(42);
        var held = s.Find("HELD");
        var dep = s.Find("DEP");
        True(!s.ClearHold("DEP", hold.Name, 3500).Accepted);
        True(s.ClearHold("HELD", hold.Name, 3500).Accepted && s.ClearApproach("LEAD").Accepted);
        for (int i = 0; i < 300 && s.Landed == 0; i++) s.Advance(1);
        True(s.Landed == 1 && held.EstablishedInHold && !s.ClearTakeoff("DEP").Accepted);
        Fly(s, Simulation.RunwayOccupancySeconds);
        True(s.ClearTakeoff("DEP").Accepted);

        var replay = s.CreateCheckpoint(42).Restore(definition, ShiftDifficulty.Standard);
        True(replay.Find("HELD").Hold == hold && replay.Find("HELD").HoldingLeg == held.HoldingLeg);
        Near(0, replay.Find("HELD").Position.DistanceTo(held.Position));
        True(replay.Find("DEP").Status == FlightStatus.TakingOff);

        for (int i = 0; i < 520 && (held.HoldingLeg != 0 || held.Position.East > 12.6); i++)
            s.Advance(1);
        True(held.HoldingLeg == 0 && held.Position.East < 12.7 && s.ReleaseHold("HELD").Accepted);
        replay = s.CreateCheckpoint(42).Restore(definition, ShiftDifficulty.Standard);
        True(replay.Find("HELD").Hold == null && replay.Find("HELD").Status == FlightStatus.Controlled);
        True(s.IssueVector("HELD", wind.HeadingForTrack(270, 160), 3300, 160).Accepted);
        for (int i = 0; i < 360 && held.Position.East > 0.8; i++)
        {
            if (s.CanHandOff(dep)) True(s.HandOff("DEP").Accepted);
            s.Advance(1);
        }
        True(s.IssueVector("HELD", wind.HeadingForTrack(180, 160), 3300, 160).Accepted);
        for (int i = 0; i < 160 && (held.Position.North > 11.6 ||
            Math.Abs(Navigation.HeadingDelta(held.GroundTrack, 180)) > 3); i++)
        {
            if (s.CanHandOff(dep)) True(s.HandOff("DEP").Accepted);
            s.Advance(1);
        }
        CommandResult approach = s.ClearApproach("HELD");
        if (!approach.Accepted) throw new Exception(approach.Message);
        for (int i = 0; i < 420 && !s.Finished; i++)
        {
            if (s.CanHandOff(dep)) True(s.HandOff("DEP").Accepted);
            s.Advance(1);
        }
        True(s.CleanShift && s.Landed == 2 && s.HandedOff == 1);
        True(s.Score == 2 * Simulation.LandingPoints + Simulation.HandoffPoints);
    }),
    ("A windy mixed shift switches to 36 for landing and takeoff and keeps physical runway protection", () =>
    {
        var runway = RunwayEnd.Runway36;
        var wind = new Wind(250, 20);
        var definition = new ScenarioDefinition("runway-change", "Runway Change", 45,
            new[]
            {
                new ScenarioArrival("NORTH", 0, "NORTH", new Position(0, 7), 180, 2100, 140),
                new ScenarioArrival("SOUTH", 0, "SOUTH", runway.AtDistance(10), wind.HeadingForTrack(0, 140), 3000, 140)
            },
            new[] { new ScenarioDeparture("DEP", 0, "WEST OUT") }, wind: wind);
        var s = definition.CreateSimulation(42);
        True(s.ClearApproach("NORTH").Accepted);
        Fly(s, 55);
        True(s.Find("NORTH").Status == FlightStatus.Approach && s.ChangeRunway(runway).Accepted);
        True(s.ClearApproach("SOUTH").Accepted && s.Find("SOUTH").AssignedRunway == runway);
        var restored = s.CreateCheckpoint(42).Restore(definition, ShiftDifficulty.Standard);
        True(restored.ActiveRunway == runway && restored.Find("NORTH").DirectFix?.Name == "BAYMS");
        True(restored.Find("SOUTH").Status == FlightStatus.Approach && restored.GoArounds == 1);

        var arrival = s.Find("SOUTH");
        for (int i = 0; i < 300 && s.Landed == 0; i++) s.Advance(1);
        True(s.Landed == 1 && arrival.Status == FlightStatus.Landed && s.ActiveRunwayOccupant == arrival);
        True(Math.Abs(arrival.Position.North - runway.Threshold().North) < 0.01);
        True(!s.ChangeRunway(RunwayEnd.Runway18).Accepted && !s.ClearTakeoff("DEP").Accepted);
        Fly(s, Simulation.RunwayOccupancySeconds);
        True(s.ActiveRunwayStatus == RunwayStatus.Spacing);
        double remaining = s.ActiveRunwayStatusSecondsRemaining;
        True(s.ChangeRunway(RunwayEnd.Runway18).Accepted && s.ChangeRunway(runway).Accepted);
        Near(remaining, s.ActiveRunwayStatusSecondsRemaining);
        var dep = s.Find("DEP");
        True(dep.AssignedRunway == runway && s.ClearTakeoff("DEP").Accepted);
        True(s.GetLowAltitudeAlertFloor(dep) == null);
        Near(runway.Threshold().North, dep.Position.North);
        True(!s.ChangeRunway(RunwayEnd.Runway18).Accepted);
        Fly(s, (int)dep.Performance.TakeoffRollSeconds + 1);
        True(dep.Status == FlightStatus.Departure && dep.Position.North > runway.Threshold().North);
        True(dep.Altitude < Simulation.SectorMinimumAltitudeFeet && s.GetLowAltitudeAlertFloor(dep) == null);
        True(!s.ChangeRunway(RunwayEnd.Runway18).Accepted);
        var missed = s.Find("NORTH");
        for (int i = 0; i < 660 && missed.Status == FlightStatus.GoAround; i++) s.Advance(1);
        True(missed.Status == FlightStatus.Controlled && s.ChangeRunway(RunwayEnd.Runway18).Accepted);
        True(s.IssueVector("NORTH", wind.HeadingForTrack(270, 160), 3300, 160).Accepted);
        for (int i = 0; i < 260 && missed.Position.East > 0.8; i++)
        {
            if (s.CanHandOff(dep)) True(s.HandOff("DEP").Accepted);
            s.Advance(1);
        }
        True(s.IssueVector("NORTH", wind.HeadingForTrack(180, 160), 3300, 160).Accepted);
        for (int i = 0; i < 200 && (missed.Position.North > 11.6 ||
            Math.Abs(Navigation.HeadingDelta(missed.GroundTrack, 180)) > 3); i++)
        {
            if (s.CanHandOff(dep)) True(s.HandOff("DEP").Accepted);
            s.Advance(1);
        }
        True(s.ClearApproach("NORTH").Accepted);
        for (int i = 0; i < 420 && !s.Finished; i++)
        {
            if (s.CanHandOff(dep)) True(s.HandOff("DEP").Accepted);
            s.Advance(1);
        }
        True(s.CleanShift && s.Landed == 2 && s.HandedOff == 1 && s.GoArounds == 1);
        True(s.Score == 2 * Simulation.LandingPoints + Simulation.HandoffPoints);
    }),
    ("Only an outbound, altitude-qualified gate handoff earns points, once", () =>
    {
        var scenario = new ScenarioDefinition("handoff", "Handoff", 45, Array.Empty<ScenarioArrival>(),
            new[] { new ScenarioDeparture("DEP", 0, "EAST OUT", AircraftPerformance.Heavy) });
        var s = scenario.CreateSimulation(12);
        True(s.ClearTakeoff("DEP").Accepted);
        Fly(s, 160);
        var flight = s.Find("DEP");
        True(!s.HandOff("DEP").Accepted && flight.CanVector);
        True(s.IssueVector("DEP", 180, 5000, 190).Accepted && !flight.FollowsExitRoute);
        True(s.ResumeDepartureRoute("DEP").Accepted && flight.FollowsExitRoute);
        for (int i = 0; i < 700 && !s.CanHandOff(flight) && !s.Finished; i++) s.Advance(1);
        True(s.CanHandOff(flight) && s.HandOff("DEP").Accepted);
        True(s.Finished && s.CleanShift && s.HandedOff == 1 && s.Landed == 0 && s.Score == Simulation.HandoffPoints);
        True(flight.Status == FlightStatus.HandedOff && !s.HandOff("DEP").Accepted && s.Score == Simulation.HandoffPoints);

        var coordinated = scenario.CreateSimulation(12);
        True(coordinated.ClearTakeoff("DEP").Accepted && !coordinated.OfferTrackHandoff("DEP").Accepted);
        var transferring = coordinated.Find("DEP");
        for (int i = 0; i < 700 && !coordinated.CanHandOff(transferring) && !coordinated.Finished; i++)
            coordinated.Advance(1);
        True(coordinated.OfferTrackHandoff("DEP", TrackOwner.Departure).Accepted && !coordinated.HandOff("DEP").Accepted);
        coordinated.Advance(Simulation.AdjacentHandoffResponseSeconds);
        True(transferring.Handoff == TrackHandoff.OutboundAccepted && transferring.IsActive &&
            transferring.Owner == TrackOwner.Departure && !coordinated.RequestIdent("DEP").Accepted);
        coordinated.Advance(Simulation.AcceptedHandoffDisplaySeconds);
        True(coordinated.CleanShift && coordinated.HandedOff == 1 && coordinated.Score == Simulation.HandoffPoints &&
            transferring.Owner == TrackOwner.Departure);

        var missed = scenario.CreateSimulation(12);
        True(missed.ClearTakeoff("DEP").Accepted);
        Fly(missed, 250);
        var low = missed.Find("DEP");
        True(missed.IssueVector("DEP", low.Heading, 2000, 190).Accepted);
        for (int i = 0; i < 700 && !missed.Finished && low.Position.DistanceTo(low.DepartureGate!.Position) > 3; i++)
            missed.Advance(1);
        True(low.IsAirborne && low.Position.DistanceTo(low.DepartureGate!.Position) <= 3);
        True(low.Altitude < 4000 && !missed.HandOff("DEP").Accepted);
        Fly(missed, 120);
        True(missed.Finished && !missed.CleanShift && missed.Exited == 1 && missed.Score == -Simulation.ExitPenalty);
    }),
    ("Runway closure timing protects both ends and preserves a departure buffer when it reopens", () =>
    {
        var scenario = new ScenarioDefinition("closure-roll", "Closure near takeoff", 45, Array.Empty<ScenarioArrival>(),
            new[] { new ScenarioDeparture("DEP1", 0, "WEST OUT"), new ScenarioDeparture("DEP2", 0, "EAST OUT") });
        Throws<ArgumentOutOfRangeException>(() => new RunwayClosure(-1, 90));
        Throws<ArgumentOutOfRangeException>(() => new RunwayClosure(0, 0));
        Throws<ArgumentOutOfRangeException>(() => new RunwayClosure(int.MaxValue, 90));
        var tooLate = scenario.CreateSimulation(42, closure: new RunwayClosure(26, 60));
        CommandResult lateTakeoff = tooLate.ClearTakeoff("DEP1");
        True(!lateTakeoff.Accepted && lateTakeoff.BlockedByRunwayClosure && tooLate.Find("DEP1").Status == FlightStatus.HoldingShort);
        var s = scenario.CreateSimulation(42, closure: new RunwayClosure(27, 5));
        True(s.ChangeRunway(RunwayEnd.Runway36).Accepted && s.ClearTakeoff("DEP1").Accepted);
        Near(27, s.SecondsUntilRunwayClosure!.Value);
        s.Advance(26.9);
        Near(0.1, s.SecondsUntilRunwayClosure!.Value);
        True(s.ActiveRunwayStatus == RunwayStatus.Occupied);
        s.Advance(0.1);
        True(s.ActiveRunwayStatus == RunwayStatus.Closed && s.Find("DEP1").Status == FlightStatus.Departure);
        CommandResult closedTakeoff = s.ClearTakeoff("DEP2");
        CommandResult closedSwitch = s.ChangeRunway(RunwayEnd.Runway18);
        True(!closedTakeoff.Accepted && closedTakeoff.BlockedByRunwayClosure);
        True(!closedSwitch.Accepted && closedSwitch.BlockedByRunwayClosure);
        Near(5, s.ActiveRunwayStatusSecondsRemaining);
        s.Paused = true;
        s.Advance(4, 4);
        Near(5, s.ActiveRunwayStatusSecondsRemaining);
        s.Paused = false;
        Fly(s, 5);
        True(s.ActiveRunwayStatus == RunwayStatus.Spacing && s.SecondsUntilRunwayClosure == null);
        Near(Simulation.TakeoffBufferSeconds - 5, s.ActiveRunwayStatusSecondsRemaining);
        CommandResult climbCorridor = s.ClearTakeoff("DEP2");
        True(!climbCorridor.Accepted && !climbCorridor.BlockedByRunwayClosure);
        True(s.Messages.Count(message => message.Contains("Runway closed for")) == 1);
        True(s.Messages.Count(message => message.Contains("Runway reopened")) == 1);
    }),
    ("The closure blocks touchdowns in its window, sends an unreserved final around and keeps a later final", () =>
    {
        Simulation Final(RunwayClosure closure) => new(new[]
        {
            new Aircraft("FINAL", new Position(0, 8), 180, 2400, 140)
        }, closure: closure);
        var blocked = Final(new RunwayClosure(180, 60));
        CommandResult touchdownConflict = blocked.ClearApproach("FINAL");
        True(!touchdownConflict.Accepted && touchdownConflict.BlockedByRunwayClosure &&
            blocked.Find("FINAL").Status == FlightStatus.Controlled);
        var later = Final(new RunwayClosure(0, 1));
        CommandResult closedApproach = later.ClearApproach("FINAL");
        True(later.ActiveRunwayStatus == RunwayStatus.Closed && !closedApproach.Accepted && closedApproach.BlockedByRunwayClosure);
        Fly(later, 1);
        True(later.ActiveRunwayStatus == RunwayStatus.Clear && later.ClearApproach("FINAL").Accepted);
        var retained = Final(new RunwayClosure(30, 60));
        True(retained.ClearApproach("FINAL").Accepted);
        Fly(retained, 30);
        True(retained.ActiveRunwayStatus == RunwayStatus.Closed && retained.Find("FINAL").Status == FlightStatus.Approach);
        Fly(retained, 210);
        True(retained.Landed == 1 && retained.GoArounds == 0);

        var unstable = new Simulation(new[]
        {
            new Aircraft("FINAL", new Position(-1.5, 4), 155, 300, 120, AircraftPerformance.Light)
        }, closure: new RunwayClosure(1, 60));
        True(unstable.ClearApproach("FINAL").Accepted);
        Fly(unstable, 1);
        True(unstable.GoArounds == 1 && unstable.Find("FINAL").DirectFix?.Name == "BAYMS");
        True(unstable.Messages.Any(message => message.Contains("GO-AROUND: runway closed")));
    }),
    ("Bay Operations completes the default closure exercise and restores its reopening countdown", () =>
    {
        var definition = ReadScenario("BayOperations");
        var s = definition.CreateSimulation(42, closure: new RunwayClosure(180, 90));
        for (int i = 0; i < 1500 && !s.Finished; i++)
        {
            if (i == 180)
                True(s.ActiveRunwayStatus == RunwayStatus.Closed && !s.ClearTakeoff("CAPE12").Accepted);
            if (i == 215)
            {
                var replay = s.CreateCheckpoint(42).Restore(definition, ShiftDifficulty.Standard);
                True(replay.Closure.StartSeconds == 180 && replay.ActiveRunwayStatus == RunwayStatus.Closed);
                Near(55, replay.ActiveRunwayStatusSecondsRemaining);
                True(replay.Find("GULF27").Status == FlightStatus.Approach);
            }
            foreach (Aircraft flight in s.Aircraft)
            {
                if (s.ActiveRunwayStatus != RunwayStatus.Closed && flight.Status == FlightStatus.Controlled &&
                    flight.Position.North >= 7 && flight.Position.North <= 11.9)
                    s.ClearApproach(flight.Callsign);
                if (s.ActiveRunwayStatus != RunwayStatus.Closed && flight.Status == FlightStatus.HoldingShort && s.Landed > 0)
                    s.ClearTakeoff(flight.Callsign);
                if (s.CanHandOff(flight)) True(s.HandOff(flight.Callsign).Accepted);
            }
            s.Advance(1);
        }
        True(s.CleanShift && s.Landed == 3 && s.HandedOff == 2 && s.Score == 500);
    }),
    ("Windy Bay Operations lands and hands off all flights without a breach and replays checkpoints", () =>
    {
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "BayOperations.json"));
        Throws<FormatException>(() => ScenarioJson.Parse(json.Replace("WEST OUT", "UNLISTED")));
        Throws<FormatException>(() => ScenarioJson.Parse(json.Replace("CAPE12", "GULF27")));
        Throws<FormatException>(() => ScenarioJson.Parse(json.Replace("\"knots\": 20", "\"knots\": 61")));
        var definition = ReadScenario("BayOperations");
        True(definition.ArrivalCount == 3 && definition.DepartureCount == 2);
        var s = definition.CreateSimulation(42);
        Near(250, s.Wind.FromDegrees);
        Near(20, s.Wind.Knots);
        var oldCalm = definition.CreateSimulation(42, windOverride: default(Wind));
        Fly(oldCalm, 12);
        var restoredCalm = oldCalm.CreateCheckpoint(42).Restore(definition, ShiftDifficulty.Standard);
        True(restoredCalm.Wind.IsCalm);
        Near(0, oldCalm.Find("GULF27").Position.DistanceTo(restoredCalm.Find("GULF27").Position));
        bool checkedHandoffReplay = false;
        for (int i = 0; i < 1350 && !s.Finished; i++)
        {
            foreach (Aircraft flight in s.Aircraft)
            {
                if (flight.Status == FlightStatus.Controlled && flight.Position.North >= 7 && flight.Position.North <= 11.9)
                    s.ClearApproach(flight.Callsign);
                if (flight.Status == FlightStatus.HoldingShort && s.Landed > 0)
                    s.ClearTakeoff(flight.Callsign);
                if (s.CanHandOff(flight)) True(s.HandOff(flight.Callsign).Accepted);
            }
            if (i == 480)
            {
                var restored = s.CreateCheckpoint(42).Restore(definition, ShiftDifficulty.Standard);
                Aircraft original = s.Find("CAPE12"), replay = restored.Find("CAPE12");
                True(restored.Paused && original.Status == FlightStatus.Departure && replay.Status == original.Status);
                Near(20, restored.Wind.Knots);
                Near(0, original.Position.DistanceTo(replay.Position));
                Near(original.Altitude, replay.Altitude);
                Near(s.ActiveRunwayStatusSecondsRemaining, restored.ActiveRunwayStatusSecondsRemaining);
            }
            if (!checkedHandoffReplay && s.HandedOff == 1 && !s.Finished)
            {
                var replay = s.CreateCheckpoint(42).Restore(definition, ShiftDifficulty.Standard);
                True(replay.HandedOff == 1 && replay.Find("CAPE12").Status == FlightStatus.HandedOff);
                True(replay.Score == s.Score && replay.ElapsedTicks == s.ElapsedTicks);
                checkedHandoffReplay = true;
            }
            s.Advance(1);
        }
        if (!s.CleanShift)
            throw new Exception($"Bay Operations: {s.Landed} landed, {s.HandedOff} handed off, {s.Exited} exits, {s.SeparationEvents} breaches. " +
                string.Join(", ", s.Aircraft.Select(f => $"{f.Callsign} {f.Status} ({f.SeparationEvents} breaches)")));
        True(checkedHandoffReplay && s.Landed == 3 && s.HandedOff == 2 && s.Score == 500);
    }),
    ("All authored scenarios open on every difficulty across representative seeds", () =>
    {
        foreach (var (file, arrivals, departures) in new[] { ("NorthFeeder", 5, 0), ("HarborFlow", 6, 0), ("BusyBay", 7, 0), ("BayOperations", 3, 2) })
        {
            var definition = ReadScenario(file);
            True(definition.ArrivalCount == arrivals && definition.DepartureCount == departures);
            foreach (var difficulty in Enum.GetValues<ShiftDifficulty>())
            for (int seed = 0; seed < 64; seed++)
            {
                var s = definition.CreateSimulation(seed, difficulty);
                True(s.TotalFlights == arrivals + departures && s.Aircraft.Count == (departures == 0 ? 1 : 2) && s.Conflicts.Count == 0);
            }
        }
        var harbor = ReadScenario("HarborFlow");
        var relaxed = harbor.CreateSimulation(42, ShiftDifficulty.Relaxed);
        var standard = harbor.CreateSimulation(42);
        var expert = harbor.CreateSimulation(42, ShiftDifficulty.Expert);
        Fly(relaxed, 75); Fly(standard, 75); Fly(expert, 75);
        True(relaxed.Find("LONE42") == null);
        Near(75, standard.Find("LONE42").CheckInSeconds);
        Near(64, expert.Find("LONE42").CheckInSeconds);
        True(harbor.NoticeSeconds(ShiftDifficulty.Relaxed) == 60 && harbor.NoticeSeconds(ShiftDifficulty.Expert) == 30);
    }),
    ("North Feeder and Busy Bay can land every arrival in a standard shift", () =>
    {
        foreach (string file in new[] { "NorthFeeder", "BusyBay" })
        {
            var s = ReadScenario(file).CreateSimulation(42);
            var vectored = new HashSet<string>();
            while (!s.Finished && s.ElapsedSeconds < 1200)
            {
                foreach (var flight in s.Aircraft)
                {
                    if (!flight.IsActive || flight.Status == FlightStatus.Approach) continue;
                    if (vectored.Add(flight.Callsign))
                        True(s.IssueVector(flight.Callsign, flight.Heading, 3300, 180).Accepted);
                    if (flight.Position.North <= 11.9 && flight.Position.North > 9 && Math.Abs(flight.Position.East) <= 1.5)
                        s.ClearApproach(flight.Callsign);
                }
                s.Advance(1);
            }
            if (!s.Finished || s.ElapsedSeconds < 600 || s.Landed != s.TotalFlights || s.SeparationEvents != 0)
                throw new Exception($"{file} at {s.ElapsedSeconds}s: {s.Landed}/{s.TotalFlights} landed, {s.Exited} exits, " +
                    $"{s.SeparationEvents} breaches. " + string.Join(", ", s.Aircraft.Select(f => $"{f.Callsign} {f.Status} {f.Position.East:0.0}/{f.Position.North:0.0}")));
        }
    }),
    ("Harbor Flow can land all six arrivals in a standard shift", () =>
    {
        var s = ReadScenario("HarborFlow").CreateSimulation(42);
        var routed = new HashSet<string>();
        var turned = new HashSet<string>();
        var intercepts = new Dictionary<string, (int North, int Speed, double Turn)>
        {
            ["LONE42"] = (9, 260, 1.2),
            ["COAST7"] = (8, 255, 0.65),
            ["BAY315"] = (9, 175, 0.45),
            ["WAVE64"] = (9, 170, 0.65)
        };
        while (!s.Finished && s.ElapsedSeconds < 1200)
        {
            foreach (Aircraft flight in s.Aircraft)
            {
                if (flight.Status != FlightStatus.Controlled) continue;
                if (routed.Add(flight.Callsign))
                {
                    if (intercepts.TryGetValue(flight.Callsign, out var intercept))
                        True(s.IssueVector(flight.Callsign, Navigation.Bearing(flight.Position, new Position(0, intercept.North)),
                            2600, intercept.Speed).Accepted);
                    else if (flight.Callsign == "JETTY8")
                        True(s.IssueVector(flight.Callsign, 0, 4600, 120).Accepted);
                }
                if (intercepts.TryGetValue(flight.Callsign, out var vector) &&
                    Math.Abs(flight.Position.East) <= vector.Turn && turned.Add(flight.Callsign))
                    True(s.IssueVector(flight.Callsign, 180, 2400, 180).Accepted);
                if (flight.Callsign == "JETTY8" && s.ElapsedSeconds - flight.CheckInSeconds >= 115 && turned.Add(flight.Callsign))
                    True(s.IssueVector(flight.Callsign, 180, 3000, 120).Accepted);
                if ((flight.Callsign == "GULF21" || turned.Contains(flight.Callsign)) &&
                    flight.Position.North <= 11.5 && flight.Position.North >= 4.5 &&
                    Math.Abs(flight.Position.East) < 1.05 && Math.Abs(flight.Heading - 180) < 10 && flight.Speed <= 205)
                    s.ClearApproach(flight.Callsign);
            }
            s.Advance(1);
        }
        if (!s.Finished || s.Landed != 6 || s.SeparationEvents != 0)
            throw new Exception($"Harbor Flow: {s.Landed}/6 landed, {s.SeparationEvents} breaches. " +
                string.Join(", ", s.Aircraft.Select(f => $"{f.Callsign} {f.Status} {f.CompletionSeconds:0}s " +
                    $"{f.Position.East:0.0}/{f.Position.North:0.0}")) + " " + string.Join(" / ",
                    s.Messages.Where(m => m.Contains("SEPARATION") || m.Contains("landed"))));
    }),
    ("Versioned progress preserves checkpoint commands, results, and a usable backup", () =>
    {
        string path = Path.Combine(Path.GetTempPath(), $"atc-progress-{Guid.NewGuid():N}.json");
        try
        {
            var file = new ProgressFile(path);
            var data = file.Load();
            var definition = new ScenarioDefinition("replay", "Replay", 45, new[]
            {
                new ScenarioArrival("ONE", 0, "NORTH", new Position(0, 10), 180, 3000, 180)
            }, wind: new Wind(250, 20));
            var original = definition.CreateSimulation(73, ShiftDifficulty.Expert, closure: new RunwayClosure(25, 20));
            True(original.IssueVector("ONE", 180, 3000, 180).Accepted);
            True(original.ClearApproach("ONE").Accepted);
            Fly(original, 9);
            True(original.ChangeRunway(RunwayEnd.Runway36).Accepted);
            True(original.ChangeRunway(RunwayEnd.Runway18).Accepted);
            True(original.ClearHold("ONE", "ANCHR", 4000).Accepted);
            Fly(original, 8);
            True(original.ReleaseHold("ONE").Accepted);
            True(original.ClearDirect("ONE", "HARBX").Accepted);
            original.Advance(12.5, 2);
            var entry = data.GetOrCreate(definition.Id, ShiftDifficulty.Expert);
            entry.Checkpoint = original.CreateCheckpoint(73);
            file.Save(data);
            var loaded = new ProgressFile(path).Load();
            var restored = loaded.Find(definition.Id, ShiftDifficulty.Expert).Checkpoint.Restore(definition, ShiftDifficulty.Expert);
            True(restored.Paused && restored.ElapsedTicks == original.ElapsedTicks && restored.RecordedCommandCount == 7);
            True(restored.GoArounds == 1 && restored.Find("ONE").GoArounds == 1);
            Near(250, restored.Wind.FromDegrees);
            Near(20, restored.Wind.Knots);
            True(restored.Closure.DurationSeconds == 20 && restored.ActiveRunwayStatus == RunwayStatus.Closed);
            Near(3, restored.ActiveRunwayStatusSecondsRemaining);
            Near(0, restored.Find("ONE").Position.DistanceTo(original.Find("ONE").Position));
            Near(original.Find("ONE").Altitude, restored.Find("ONE").Altitude);
            True(restored.Find("ONE").DirectFix == original.Find("ONE").DirectFix);
            True(restored.Messages.SequenceEqual(original.Messages));
            True(loaded.Find(definition.Id, ShiftDifficulty.Standard) == null);

            var completed = One(0, 8, 180, 2400, 180);
            True(completed.ClearApproach("TEST1").Accepted);
            Fly(completed, 240);
            loaded.Find(definition.Id, ShiftDifficulty.Expert).RecordResult(completed);
            file.Save(loaded);
            var saved = new ProgressFile(path).Load().Find(definition.Id, ShiftDifficulty.Expert);
            True(saved.Completed == 1 && saved.CleanShifts == 1 && saved.BestScore == 100 && saved.Checkpoint == null);
            File.WriteAllText(path, "{truncated");
            var recovery = new ProgressFile(path);
            var backup = recovery.Load();
            True(recovery.CanWrite && recovery.LoadNotice.Contains("backup"));
            True(backup.Find(definition.Id, ShiftDifficulty.Expert).Checkpoint.Seed == 73);
            recovery.Save(loaded);
            True(new ProgressFile(path).Load().Find(definition.Id, ShiftDifficulty.Expert).Completed == 1);
            string future = File.ReadAllText(path).Replace("\"Version\":1", "\"Version\":2");
            File.WriteAllText(path, future);
            var newer = new ProgressFile(path);
            newer.Load();
            True(!newer.CanWrite && newer.LoadNotice.Contains("version 2"));
            newer.Save(data);
            True(File.ReadAllText(path) == future);
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".bak");
        }
    }),
    ("Malformed scenario JSON, missing fields, incompatible versions, and invalid entries are rejected", () =>
    {
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "HarborFlow.json"));
        Throws<FormatException>(() => ScenarioJson.Parse("{"));
        Throws<FormatException>(() => ScenarioJson.Parse(json + "garbage"));
        Throws<FormatException>(() => ScenarioJson.Parse(json.Replace("\"version\": 1", "\"version\": 2")));
        Throws<FormatException>(() => ScenarioJson.Parse(json.Replace("\"eastNm\": 0,", "")));
        Throws<FormatException>(() => ScenarioJson.Parse(json.Replace("\"northNm\": 17.5", "\"northNm\": 30")));
        Throws<FormatException>(() => ScenarioJson.Parse(json.Replace("JETTY8", "gulf21")));
        Throws<ArgumentException>(() => new ScenarioDefinition("unsafe", "Unsafe entry", 30, new[]
        {
            new ScenarioArrival("EARLY", 0, "WEST", new Position(-5, 10), 90, 3000, 180),
            new ScenarioArrival("LATE", 60, "EAST", new Position(0, 10), 270, 3000, 180)
        }));
    }),
    ("An empty sector remains open for announced traffic and emits check-in exactly at its tick", () =>
    {
        var definition = new ScenarioDefinition("later", "Delayed traffic", 10, new[]
        {
            new ScenarioArrival("LATE1", 30, "EAST", new Position(15, 10), 270, 3000, 180)
        });
        var shift = definition.CreateSimulation(0);
        True(!shift.Finished && shift.Aircraft.Count == 0 && shift.Find("LATE1") == null);
        shift.Paused = true;
        shift.Advance(30, 4);
        Near(0, shift.ElapsedSeconds);
        shift.Paused = false;
        shift.Advance(20);
        True(shift.TryGetNextArrival(out var notice) && notice.Callsign == "LATE1" && !notice.Holding);
        shift.Advance(9.9);
        True(shift.Aircraft.Count == 0);
        shift.Advance(0.1);
        True(shift.Aircraft.Count == 1 && shift.PendingArrivals == 0 && !shift.TryGetNextArrival(out _));
        Near(15, shift.Find("LATE1").Position.East);
        True(shift.Messages.Count(message => message.Contains("LATE1 checked in")) == 1);
    }),
    ("A blocked arrival holds once, while another gate can release traffic independently", () =>
    {
        var definition = new ScenarioDefinition("hold", "Entry hold", 20, new[]
        {
            new ScenarioArrival("EARLY", 0, "CENTER", new Position(0, 0), 90, 3000, 180),
            new ScenarioArrival("BLOCKED", 120, "NORTH", new Position(0, 4), 180, 3000, 180),
            new ScenarioArrival("OTHER", 120, "WEST", new Position(-22, 18), 90, 5000, 180)
        });
        var shift = definition.CreateSimulation(0);
        True(shift.IssueVector("EARLY", 0, 3000, 180).Accepted);
        Fly(shift, 120);
        True(shift.Find("BLOCKED") == null && shift.Find("OTHER") != null && shift.PendingArrivals == 1);
        True(shift.TryGetNextArrival(out var hold) && hold.Holding && hold.Callsign == "BLOCKED");
        Fly(shift, 90);
        True(shift.Find("BLOCKED") != null && shift.PendingArrivals == 0 && shift.SeparationEvents == 0);
        True(shift.Messages.Count(message => message.Contains("BLOCKED holding")) == 1);
        True(shift.Messages.Count(message => message.Contains("BLOCKED checked in")) == 1);
    }),
    ("Rejects duplicate callsigns and invalid initial values", () =>
    {
        Throws<ArgumentException>(() => new Simulation(Array.Empty<Aircraft>()));
        Throws<ArgumentException>(() => new Simulation(new[] { new Aircraft("A", new Position(), 0, 3000, 180), new Aircraft("a", new Position(), 0, 3000, 180) }));
        Throws<ArgumentOutOfRangeException>(() => new Aircraft("A", new Position(double.NaN, 0), 0, 3000, 180));
        Throws<ArgumentOutOfRangeException>(() => new Aircraft("A", new Position(), 0, -1, 180));
    })
};
int failures = 0;
foreach (var check in checks)
{
    try { check.Run(); Console.WriteLine("PASS " + check.Name); }
    catch (Exception e) { failures++; Console.Error.WriteLine("FAIL " + check.Name + ": " + e.Message); }
}
Console.WriteLine($"\n{checks.Length - failures}/{checks.Length} checks passed.");
return failures == 0 ? 0 : 1;

static Simulation One(double x = 0, double y = 20, double heading = 180, double altitude = 3000,
    double speed = 180, AircraftPerformance? performance = null, Wind wind = default)
    => new(new[] { new Aircraft("TEST1", new Position(x, y), heading, altitude, speed, performance) }, wind);
static ScenarioDefinition ReadScenario(string asset) =>
    ScenarioJson.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, asset + ".json")));
static Simulation Pair(double horizontal, double vertical) => new(new[]
{
    new Aircraft("TEST1", new Position(0, 20), 180, 3000, 180),
    new Aircraft("TEST2", new Position(horizontal, 20), 180, 3000 + vertical, 180)
});
static void Fly(Simulation s, int seconds) { for (int i = 0; i < seconds; i++) s.Advance(1); }
static void Near(double expected, double actual)
{ if (Math.Abs(expected - actual) > 1e-7) throw new Exception($"Expected {expected}, got {actual}."); }
static void True(bool condition) { if (!condition) throw new Exception("Condition failed."); }
static void Throws<T>(Action action) where T : Exception
{
    try { action(); } catch (T) { return; }
    throw new Exception("Expected " + typeof(T).Name);
}
