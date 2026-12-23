# Coastal Approach — ATC

A single-player air traffic control game built in C# and Unity. Sequence arrivals, keep aircraft separated, and land traffic at the fictional Bay Field.

![Coastal Approach radar with aircraft tags, approach fixes, and the clearance panel](docs/images/radar-scope.jpg)

[Play in Unity](#start-in-unity) · [Run the simulation checks](#verify-without-unity) · [Contribute](CONTRIBUTING.md)

Start with the guided tutorial, work four arrivals in Coastal Shift, or choose a scheduled scenario with adjustable difficulty. Issue vectors and direct-to clearances, watch for predicted separation losses, and manage runway occupancy and go-arounds. In Bay Operations, share the active runway with departures and transfer them at their exit gates. Scheduled shifts can be resumed from local checkpoints, and each completed shift has an aircraft-by-aircraft debrief.

This is an entertainment simulation with simplified rules. The [validation notes](docs/VALIDATION.md) describe verified behavior, and the [implementation plan](docs/IMPLEMENTATION_PLAN.md) tracks the roadmap.

## Start in Unity

1. Install Unity Hub and **Unity 6.3 LTS**, including Windows Build Support. A recent 6.3 patch is preferable to the baseline version recorded here. Let Hub select the installed patch when opening; retain its updated `ProjectVersion.txt` afterward.
2. In Hub, choose **Add project from disk** and select this repository's **`Unity`** folder, not the repository root.
3. Let Unity import the project. Choose **ATC > Open Radar Scene**.
4. Press **Play** and choose **Training → First Arrival** to learn the controls or **Coastal Shift** to manage all four arrivals. The interface preserves its proportions when the window changes size.
5. In Coastal Shift, select GULF21. Enter **180 / 3000 / 180** in the clearance fields and click the Issue button. The clearance panel shows actual and assigned values separately.
6. When it is 10–12 NM north of the runway, just inside HARBX, click **Clear Approach**. Final guidance will align, slow, descend, and land the aircraft automatically.
7. Vector the remaining aircraft onto the north final, separating them by altitude or distance. Land all four before they leave the sector. Starting locations change each shift, so time instructions by watching the targets and their distance from runway 18.

The scene deliberately has no manually wired components: `RadarController.Bootstrap` creates the radar controller and camera on entering Play Mode. No asset packs, API keys, cloud services, or paid plugins are needed.

Use **ATC > Build Windows Game** to produce `Unity/Builds/Windows/CoastalApproach.exe` and its supporting files. Distribute the complete build folder. The Windows build support module is required.

In the Windows player, use the title bar's **Maximize** button to enlarge the window. Press **F11** or use the in-game **Fullscreen** button to fill the display. Press **F11** again or choose **Windowed** to return.

Scroll on the radar to zoom, right-drag to pan, and click **Center Map** to reset the view. Click repeatedly on overlapping targets to cycle through them. **N** selects the next active aircraft, **V** focuses the clearance fields, **Ctrl+Enter** issues the edited clearance, **A** clears approach, and **P** pauses. **Options** keeps text size, volumes, and separation look-ahead between launches.

The Issue button sends only the edited clearance fields and names what will be sent. The **×** in an edited field returns it to the assigned value without affecting other edits. A speed or altitude change keeps a direct-to route. A new heading replaces existing guidance. On automatic final, use **Go Around** before issuing a speed-only or altitude-only clearance.

On Windows, turn on **Radio Readbacks** in **Options** to hear accepted clearances and the simulated pilot's reply. This includes heading, altitude, speed, approach, takeoff, direct-to, go-around, entering and leaving a hold, resuming an exit route, and direct handoffs. The pilot repeats the clearance with their callsign, using a second Windows voice when available and a slower cadence on systems with one voice. Radio audio uses the Master and Effects volume settings. Readbacks start off and the game remembers your choice.

**Menu** during a shift pauses the clock and offers **Resume Shift**. Leaving an unsaved lesson or shift requires confirmation. For scheduled shifts, **Save & Main Menu** saves a checkpoint. Switching Windows to another app freezes a running shift by default. Turn on **Options → Run in background** to keep it running while unfocused. Manually paused shifts stay paused.

## In-game training

Choose **Training** on the main menu. Start with **First Arrival**, then try **First Solo** with two arrivals already lined up and spaced for runway 18. First Solo starts paused and offers live guidance as each arrival reaches the approach gate. Next, use **Holds & Departures** to practice mixed traffic, or pick a radar, runway, sensor, or replay topic.

The scope, flight-data, and coordination topics share a four-aircraft exercise. Separate exercises cover wake spacing, runway closure, and runway switching with an arrival on final. **Help** or **H** opens the current guide and stops the simulation clock while you read. **Return to Scope** resumes the shift in its previous pause state. Use **Restart** for the original exercise traffic.

### Predictive separation

Predictive traffic warnings follow assigned turns, speed changes, and published routing through holds, missed approaches, and departure routes. Yellow **WARN** tags, broken outlines, and dashed links mark expected losses within the configured look-ahead. Red **SEP** tags, solid outlines, and solid links mark an actual breach. Only actual breaches affect the score.

A violet **LA** and downward chevron flag an airborne track below the simulated altitude floor. The sector floor is 2,000 ft, with lower floors in the aligned final approach and initial climb corridors. The clearance panel shows the applicable floor for the selected aircraft. Low-altitude alerts can appear alongside **WARN** or **SEP** and clear when the track returns to its floor.

A copper **TER** and upward triangle flag a track with less than 500 ft of clearance over the fictional West Ridge or South Hills, either now or within 30 seconds on its projected path. Faint terrain contours give the alerts map context. Select the track to see the terrain name, clearance floor, and timing. **TER**, **LA**, **WARN**, and **SEP** can appear together.

A white **ARV** and cross mark an arrival whose ground track lines up with the opposite runway end. The clearance panel shows both runway numbers. The check uses the cleared runway when an approach has been issued and the active runway for arrivals still being vectored. The alert clears when the arrival turns away or the runway expectation changes to match its lineup.

Select an alerted aircraft and click **ACK ALERTS** above the event log. A check mark appears beside each acknowledged alert, and the alert keeps its radar color and stays visible until the underlying condition clears. Acknowledgment applies to both aircraft in a traffic alert. A new alert or a warning that escalates to a breach requires a fresh acknowledgment. Acknowledgments apply to the current session.

Separation breaches draw above other alerts. Unacknowledged alerts use stronger outlines and symbols. Acknowledged alerts keep their colors and check marks, with quieter outlines.

Open **Alert Practice** from the main menu for four short exercises covering traffic, low altitude, terrain, and wrong-runway alerts. Each starts paused with a target alert. Acknowledge it, issue a corrective vector, then resume to watch the alert clear. The exercise ends once the alert has stayed clear for three simulation seconds. **Replay Exercise** restores the same starting traffic.

Select an arrival lined up with the active runway to see its in-trail spacing when the adjacent arrival in sequence is also visible and reporting live. A blue ruler shows the gap and marks the target distance behind the leader. The scope footer compares the current and projected gap at the leader's touchdown, and shows the estimated touchdown interval against the runway's 90-second minimum. The estimate uses wind-adjusted ground speed and any reserved touchdown time. Wake distances use the simulator's three training profiles. These cues are advisory and do not change scoring or approach clearance rules.

Open **Approach Monitoring** from the main menu to practice at two fictional facilities. Both exercises start paused with two assigned arrivals. **Restart** restores the same traffic and runway configuration.

- **Twin Bay** has parallel runways **18L** and **18R**. **DRIFT** predicts entry into the protected center zone within 20 seconds. **ZONE** marks an arrival that has already crossed the boundary. Correct the drifting aircraft and clear each arrival to its assigned runway. Occupancy and landing intervals are tracked independently.
- **Cape Junction** has intersecting runways **18** and **23**. **XING** marks pairs with projected touchdowns less than 90 seconds apart. Select either aircraft to see the estimated gap and the other callsign. Stagger the arrivals so they share the intersection safely.

Each facility loads a named profile for its runway configuration, approach fixes, map layers, and airspace. Scope Filters shows which layers are available at the current facility. Bay Field includes the coast and airport detail. The monitoring facilities include both final courses and their own protected zone or runway crossing.

Use **Options → Controller Positions** to staff **Adjacent**, **Tower**, and **Departure** separately or combine them into **Approach**, the position you always play. A combined Adjacent checks in its arrivals directly with you and disables point-outs. A combined Tower leaves final arrivals under your control. A combined Departure lets you use **Hand Off** directly at the exit gate. Settings apply to new shifts at the selected facility. Saved shifts and replays keep their original staffing, and scripted tutorials keep their standard staffing.

Approach-owned tracks use full data blocks with callsign, altitude in hundreds of feet, altitude trend, ground track, ground speed, and clearance status. Limited blocks show callsign, altitude, and trend. All blocks show their owner as **APP** (Approach), **TWR** (Tower), **DEP** (Departure), **ADJ** (Adjacent), or **UN** (unowned), alongside any separation alerts.

Select an active track and use **File Plan** or **Edit Plan** to enter the origin, destination, route, and requested altitude. Plans on tracks owned by other controllers are available under **View Plan**. If the flight has no assigned discrete beacon code, filing assigns one and the track matches after its simulated reply. Use the clearance panel for tactical routing and altitude changes. Filed details are included in saved scheduled shifts.

Flight plans can carry any combination of **Emergency**, **Radio failure**, **MEDEVAC**, and **Search and rescue**. Select or clear the conditions and save the amendment. Scenario flights with basic plans can record conditions directly. A short blue tick beside the radar target marks a flight with conditions. Select the flight or inspect it in Quick Look to read the conditions by name.

Click **Source** to cycle **Fused**, **Radar**, and **ADS-B**. The default intervals are 4.8 seconds for radar and one second for ADS-B. Fused uses the newest report from an online source, with ADS-B taking precedence when both arrive together. The selected-track readout shows the source and age of the report. COAST7 in Coastal Shift is radar-only. Custom scenario arrivals can set `"hasAdsb": false`.

Open **Status** below the scope to see facility surveillance coverage, visible track counts, runway availability, and staffed positions. The panel also sets update intervals from 0.1 to 30 seconds and starts 1–300 second outages for either sensor. An outage ends on its own or when you choose **Restore Now**. **R** and **A** mark live fallback reports for selected tracks, separation alerts, or ongoing coordination. Timing changes and outages are included in saved scheduled shifts.

**Degraded-Mode Practice** has two replayable exercises. **Radar Outage** starts in Radar mode. Switch to Fused to use live ADS-B while the radar-only track loses updates, then restore Radar. **Dual Outage** lets you watch a selected track change from **C** (coasting) to **L** (last known) before restoring Radar and then ADS-B. The exercise ends after both practice tracks stay live for two simulation seconds.

**Save Replay** keeps the current session from its starting point through the time you save. The recording includes radar and ADS-B reports, source outages, display and filter changes, selection and map view, and controller actions with their results. From **Main Menu → Session Replay**, play the latest saved recording, change playback speed, or pause to seek. Replay uses simulation time, so time spent paused does not add dead time. Each save replaces the previous local recording. For a resumed shift, recording starts at the resumed checkpoint.

When a track loses live reports, **C** marks its estimated position based on its last reported ground track and speed. The estimate lasts up to 15 simulation seconds from the interruption. After that, selected, alerted, and coordination tracks show their last measured position as **L**. A fresh report automatically restores the live plot.

Select an unowned track and choose **Acquire Track** before issuing clearances. BAY315 starts unowned in Coastal Shift. Select an adjacent track to inspect it while its controller retains clearance authority.

In Coastal Shift, LONE42 starts with an inbound handoff from Adjacent and COAST7 starts with one from Departure. Select the track and accept the sender's offer to take control. Offer an arrival on vectors to Adjacent, a cleared final to Tower, or an aircraft ready at its exit gate to Departure. If a Tower-owned arrival goes around, Tower offers the missed approach back to Approach.

The simulated receiving controller responds after eight simulation seconds if the track is still eligible. Approach retains clearance authority and can cancel while the offer is pending. Radar tags show **I?** and **O?** for pending inbound and outbound transfers, then **I+** and **O+** for accepted transfers for 12 simulation seconds. Handoff markers stay visible through traffic filters.

Select an airborne Approach-owned track and choose **Point Out** to flag it to Adjacent. Approach keeps the full data block and clearance controls. **P?** marks a pending point-out. Adjacent acknowledges it after five simulation seconds, and **P+** remains on the scope for 15 simulation seconds. Traffic filters keep point-outs visible, and the event log records the acknowledgment.

Choose **Terminate Track** on an airborne Approach-owned track to drop ownership. The aircraft continues flying its existing clearance, and its limited **UN** data block stays visible through traffic filters and selection changes. Termination clears handoff and point-out markers for the track. Use **Acquire Track** to restore the full data block and issue clearances again.

**Scope Filters** sets an inclusive altitude band in feet and shows all traffic, arrivals, or departures. Leave either altitude field blank for an open limit. The selected aircraft and both aircraft in each separation alert stay visible. The scope shows the visible and total target counts, and flight strips remain available for selecting any flight.

Under **Beacon Code Banks**, enter comma-separated two-digit prefixes such as `12, 42` and choose **Apply**. The scope uses the observed beacon code and combines the bank selection with the altitude and traffic filters. Clear the field and apply to show all banks.

Toggle range rings and bearings, coastline, airport detail, approach and hold fixes, and exit gates independently. The runway, separation links, and the selected aircraft's route remain visible. With approach references off, use the clearance panel to send an arrival direct to a fix. **Reset Filters** restores all traffic and layers. Starting a new shift clears altitude, traffic, and beacon-bank filters and retains the map display.

Use **Display** beneath the radar to set preferred leader direction and length, show up to 12 history dots at 5-, 10-, or 15-second spacing, set the selected aircraft's ground-track projection up to 180 seconds, and dim individual map layers. History uses the scope's most recent minute of samples. A brightness of 0% hides that layer. The projection follows current ground track, and planned routes and separation alerts remain visible independently.

In **Display**, set **Precipitation** to **Off**, **Light**, **Moderate**, or **Heavy**. The radar paints the simulated returns behind map features, routes, alerts, and tags. The scope shows the active level, and saved display profiles include the precipitation setting.

Enter a name and select **Save** to store the display controls and map-layer visibility. Select a profile and choose **Load** to restore it. The game starts with the last loaded or saved profile. Choose **Default** to restore the original display. Saving with an existing name updates that profile.

Press **Q** or choose **Quick Look** to see a read-only list of traffic shown by the scope filters. Click a row, target, or tag to inspect current and assigned flight data. **Dwell** shows a temporary readout below the scope after you hover over a target or tag for half a second, even while paused. Both keep the current clearance selection, tag positions, and leader lines in place. Press **Q** or **Esc** to close Quick Look.

### Beacon codes and IDENT

Squares mark targets matched to a flight plan. Circles mark unmatched targets. The clearance panel and Quick Look show the observed beacon code and match status. Flights with a plan check in on a unique code. Unfiled arrivals initially show 1200.

Select an aircraft, enter four digits from 0 to 7, and choose **Squawk** to assign a discrete code. Codes ending in 00 and codes already used by another active aircraft are rejected. The new code appears after a two-second simulated reply. **IDENT** adds cyan ticks around that target for 15 simulation seconds, including when you select a different aircraft. The change and IDENT timer pause with the shift and are restored by saved-shift replay.

A dashed yellow line and **WARN** tags identify pairs forecast to come within both 3 NM horizontally and 1,000 ft vertically. The warning counter shows the time to the earliest projected loss. An actual breach uses a solid red line and **SEP** tags and costs 25 points once per episode. Both aircraft have outlined target symbols and tags, including when neither is selected.

In **Options → Separation warning look-ahead**, choose **Off** or 15–180 seconds in 15-second steps. The default is 90 seconds of simulation time. Forecasts update as aircraft move and when you change a clearance or the look-ahead while paused. They use wind-adjusted ground velocity, assigned climbs and descents through level-off, and a glide-slope descent based on ground progress on final. Switching warnings off keeps breach indications and penalties active.

## Scheduled Shift

Choose **Scheduled Shift** to select a scenario:

- **North Feeder** has five arrivals from the north to practice landing intervals.
- **Harbor Flow** has six mixed aircraft entering from five gates.
- **Busy Bay** has seven arrivals to merge and sequence from both sides of final.
- **Bay Operations** has three arrivals and two departures sharing runway 18 in a steady wind from 250° at 20 kt.

**Relaxed** spaces check-ins 25% farther apart and adds 15 seconds of notice. **Expert** spaces them 15% closer and subtracts 15 seconds of notice. **Standard** uses the authored schedule. Keep the scenario, difficulty, seed, and clearances the same to replay the shift. Traffic holds outside a gate whenever check-in would break separation. Other gates can continue to release traffic.

Each scenario and difficulty keeps its own best score, completed and clean shift counts, and one in-progress checkpoint. A clean shift lands every arrival and hands off every departure without a separation breach. Checkpoints save every 15 real seconds and when you return to the menu or quit normally. Choose **Resume Shift** in the same scenario and difficulty to continue from the saved time, initially paused. Tutorial and Coastal Shift also save completed results.

The debrief shows elapsed time, score by category, landings, successful handoffs, exits, go-arounds, separation events, and entry holds. The per-aircraft table includes check-in and finish times, time in sector, and each aircraft's go-arounds and separation events. Progress is stored in versioned local JSON at `%USERPROFILE%\AppData\LocalLow\DefaultCompany\Coastal Approach\progress.json` with a backup.

Scenario files live in [Scenarios](Unity/Assets/ATC/Presentation/Resources/Scenarios). Version 1 requires a scenario ID, display name, advance notice in seconds, and an arrivals array. Each entry specifies its callsign, gate, scheduled seconds, position east and north of runway 18 in NM, heading in degrees, altitude in feet, and speed in knots. Optional `jitterNm` bounds the seeded position variation on each axis. Optional `performance` accepts `light`, `medium`, or `heavy` and defaults to Medium. Use `"hasFlightPlan": false` for an unfiled arrival, as with TERN7 in Busy Bay. The loader rejects invalid entries, duplicate callsigns, and unsafe initial entry spacing.

Scenarios can also include a `departures` array. Each departure has a `callsign`, a hold-short ready time in `atSeconds`, an `exitGate` of `WEST OUT`, `SOUTH OUT`, or `EAST OUT`, and an optional `performance` profile.

An optional `wind` object defines steady wind for the whole sector with `fromDegrees` (0–360°) and `knots` (0–60 kt). Arrivals' `heading` and `speedKt` specify heading and airspeed. Missing wind settings and checkpoints written before wind use calm conditions.

### Aircraft performance

Harbor Flow includes all three profiles. Flight strips display LGT, MED, or HVY, and the clearance panel shows the selected aircraft's profile name. Tutorial and Coastal Shift use Medium.

| Profile | Turn | Climb | Descent | Acceleration and deceleration |
|---|---:|---:|---:|---:|
| Light | 4.5°/s | 2,300 ft/min | 2,400 ft/min | 3 kt/s |
| Medium | 3°/s | 1,800 ft/min | 1,800 ft/min | 2 kt/s |
| Heavy | 2.2°/s | 1,250 ft/min | 1,350 ft/min | 1.3 kt/s |

| Departure profile | Takeoff roll | Liftoff speed | Departure climb |
|---|---:|---:|---:|
| Light | 20 s | 115 kt | 2,100 ft/min |
| Medium | 27 s | 130 kt | 1,600 ft/min |
| Heavy | 34 s | 145 kt | 1,100 ft/min |

## Verify without Unity

With the .NET 8 SDK installed, run from the repository root:

```powershell
.\scripts\check.ps1
```

Or directly:

```powershell
dotnet run --project tests/ATC.Core.Checks --configuration Release
```

This is an executable test harness, so use `dotnet run`, not `dotnet test`. It exits nonzero if any check fails. `NuGet.Config` clears external package feeds because this starter requires no downloaded packages; revisit it when intentionally adding test frameworks or dependencies.

## Rules in this prototype

| Rule | Value |
|---|---|
| Coordinates | NM east/north of runway threshold; north is up |
| Heading | Degrees clockwise from north; 360 normalizes to 000 |
| Flight speed | Clearances use airspeed in knots. The expanded radar tag and flight strips show ground speed (GS). |
| Manual altitude / airspeed | 2,000–15,000 ft; 120–300 kt |
| Sector boundary | ±30 NM east/north (square boundary) |
| Separation breach | Less than 3 NM **and** less than 1,000 ft |
| Approach capture | 4–12 NM north; within ±1.5 NM laterally; ground track 155–205° |
| Approach energy | At most 210 kt airspeed and 4,000 ft; altitude within 900 ft of 300 ft/NM |
| Automatic final | 140 kt airspeed; wind-corrected centerline tracking and 300 ft/NM descent |
| Landing | Cleared, crossing threshold, within 0.3 NM laterally, ≤200 ft, airspeed and ground speed ≤160 kt, track within 15° of 180 |
| Runway 18 occupancy | 45 simulation seconds after touchdown |
| Runway 18 landing interval | At least 90 simulation seconds between touchdowns |
| Score | Landing +100; sector exit −50; new separation episode −25 |

Issuing a manual vector cancels approach guidance. You can issue commands while paused. The radar's circular range rings sit inside the square control sector, and targets near the corners remain inside the scope panel.

HARBX, DUNES, and INLET mark 12, 8, and 4 NM from the runway 18 threshold. The sector view shows the runway, parallel taxiway, and apron. Zoom in to see runway markings, the angled exit, holding lines, terminal, and hangars. Bay Field's layout is schematic.

The runway indicator at the bottom right of the scope shows **Occupied** with the aircraft and countdown, **Spacing** with the time until the runway is ready, or **Clear for next arrival**. The runway symbol also changes color. Approach clearance checks projected touchdowns, so you can clear the next arrival before the runway is free if it will land at least 90 seconds after the preceding aircraft. A vector or direct-to-fix clearance cancels the aircraft's previous approach and frees its slot.

### Changing runways

In Coastal Shift or a scheduled shift, use **Switch to RWY 36** above the flight strips to reverse the runway. Runway 36 arrivals approach from the south via SANDS, TIDAL, and JETTY. Arrivals already cleared for final go around on the runway they were cleared to land on. The radar draws that missed route when you select the aircraft. Vector it back toward the active approach when you have room to resequence it.

The runway must be unoccupied and any departure must finish its initial climb before you can switch. The landing spacing countdown carries across both ends of the same runway. Scheduled shifts preserve the active runway and missed approaches when resumed.

### Temporary runway closure

In **Scheduled Shift → Bay Operations**, turn **Runway Closure** on and enter the start and duration in whole seconds. The default closes runway 18/36 at 03:00 for 90 seconds of simulation time. Both ends close together. The radar announces the upcoming closure, marks the runway with a red X while closed, and counts down to reopening.

Takeoff rolls and projected touchdowns must fit outside the closure. While closed, the approach, takeoff, and runway switch controls are disabled and show the live reopening countdown. An already-cleared arrival can continue if its reserved touchdown is after reopening. Other finals are sent around on the published missed approach. Runway occupancy and spacing still count down, and any time left carries through reopening. **Resume Shift** and **Replay Seed** use the original closure settings.

### Holding arrivals

Select an airborne arrival, enter an altitude in **Hold FT**, and choose **ANCHR** northeast of Bay Field or **BUOYS** southwest of it. Both published circuits use 170 kt airspeed and accept altitudes from 3,000 to 15,000 ft. Flight strips distinguish aircraft flying to a hold from aircraft established in it. Select the aircraft to see its inbound leg or current leg and the circuit.

Use **Release** to leave the hold on the aircraft's current heading while maintaining assigned altitude and airspeed. A vector or direct-to clearance also replaces the hold. An aircraft on final needs a go-around before it can be assigned a hold. Scheduled checkpoints preserve hold entries, altitude changes, and releases. Separation warnings project current motion and update as the aircraft turns.

Choose **Operations Training → Guided Lesson** to hold BAY42 while LEAD21 lands, clear CAPE12 for takeoff after the runway vacates, then release and vector BAY42 back onto final and hand off CAPE12. The lesson pauses at clearance decisions. Choose **Replay Without Prompts** from the successful debrief or **Practice** from the training menu to fly the same traffic with regular controls. Practice starts paused and uses separate debrief records.

### Departures and handoffs

In **Scheduled Shift → Bay Operations**, select a departure marked **Holding short** and click **Clear Takeoff**. The departure occupies the active runway during its roll. A takeoff requires an unoccupied runway, a clear initial departure corridor, and room for 90 seconds between liftoff and the next scheduled touchdown. You can use a gap after the previous arrival vacates while its landing interval is still counting down.

The takeoff roll uses a fixed profile on the runway. Once airborne, the departure climbs toward 5,000 ft and 190 kt airspeed, tracks the runway centerline direction for the first 5 NM, then follows its assigned exit route. After the initial climb you can vector it or select **Resume Exit Route**. The selected route and exit gate appear on the scope.

Click **Offer to Departure** within 3 NM of the assigned exit gate, at or above 4,000 ft and on course through the gate. The guided Operations Training uses this same offer and acceptance. A successful handoff earns 100 points. Leaving the sector before handoff costs 50 points. If Departure is combined with Approach, the same gate uses **Hand Off**.

### Missed approaches

Inside 2 NM, an aircraft goes around if it is more than 0.35 NM from the centerline, has a ground track more than 15° off the runway bearing, exceeds 165 kt airspeed or ground speed, or is more than 200 ft above or below the glide path. It also goes around if it reaches the threshold without meeting the landing limits or the runway is unavailable. In a regular shift you can select an aircraft on final and click **Go Around**.

The radar marks the aircraft **GA** and the flight strip reads **Go-around**. Select it to see the purple route **BAYMS → SHELF → RELAY** for runway 18 or **COVEM → POINT → SHOAL** for runway 36. The aircraft climbs to at least 3,000 ft and targets 180 kt. You can resequence it after the last fix or issue a vector or direct-to-fix clearance earlier. Going around releases the runway slot.

Select an active aircraft, then click a fix symbol or its label to clear direct. The dashed line shows the selected aircraft's remaining leg. The aircraft holds its heading after reaching the fix. A vector, a new direct clearance, or a successful runway approach clearance replaces its current guidance.

## Repository map

| Location | Purpose |
|---|---|
| `docs/GAME_PLAN.md` | Game vision, scope, player experience, systems, roadmap, risks |
| `docs/IMPLEMENTATION_PLAN.md` | Architecture, ordered backlog, acceptance gates, validation |
| `Unity/Assets/ATC/Core` | Canonical engine-independent simulation source |
| `Unity/Assets/ATC/Presentation` | Unity adapter and prototype radar UI |
| `Unity/Assets/ATC/Editor` | Scene-open and Windows-build menu commands |
| `src/ATC.Core` | .NET project compiling the same source Unity uses |
| `tests/ATC.Core.Checks` | Behavioral verification without an editor |

## License

Coastal Approach's original source code, project assets, and documentation are available under the [MIT License](LICENSE). Unity's Editor and Runtime are governed separately by the [Unity Editor Software Terms](https://unity.com/legal/editor-terms-of-service/software).
