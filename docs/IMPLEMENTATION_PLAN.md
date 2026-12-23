# Coastal Approach — implementation plan

## Current baseline

The .NET 8 harness verifies the simulation independently of Unity. The project has been imported and built for Windows x64 in Unity 6.3.0f1. See [validation](VALIDATION.md) for the completed player checks and remaining editor playtesting.

Use Unity 6.3 LTS and C# syntax compatible with C# 9. The independent project targets .NET Standard 2.1, matching Unity's supported compatibility profile. The verification executable targets .NET 8. The project pins the verified Unity 6.3.0f1 editor and revision.

## Architecture and boundaries

| Layer | Responsibilities | Dependencies |
|---|---|---|
| `ATC.Core` | Navigation, flight state, commands, fixed-step timing, approaches, separation, score, scenario factory | Standard C#/.NET only |
| `ATC.Presentation` | UI Toolkit panels and radar renderer, selection and clearance state, tutorial, inputs, settings | Unity + Core |
| `ATC.Editor` | Open scene and build Windows player | UnityEditor only |
| `ATC.Core.Checks` | Deterministic behavioral checks and failing process exit status | .NET + Core |

Canonical simulation source lives under `Unity/Assets/ATC/Core`. The .NET project references those source files; there is no second copy to drift. Assembly definitions enforce the Unity dependency boundary. Model coordinates never depend on Unity transforms.

The current `Simulation` orchestrates a small set of aircraft. Keep that simple until complexity warrants extracting traffic, runway, and alert services. Do not add repositories, dependency injection containers, networking, ECS, or persistence frameworks to the prototype.

## Runtime flow

1. Opening the radar scene and pressing Play invokes the runtime bootstrap.
2. Bootstrap creates a camera and `RadarController`. The controller mounts the UI Toolkit start screen. Choosing a mode creates a fresh simulation.
3. Update feeds elapsed unscaled time into the simulation at the selected 1x/2x/4x rate.
4. Simulation consumes complete 0.1-second ticks, updates flights, detects completed flights, evaluates conflicts, and records events.
5. UI Toolkit panels display current and assigned state. The scope draws geometry with a custom mesh, and UI actions call validated simulation commands.
6. Pause freezes simulation advancement but allows planning and issuing commands. Restart replaces the simulation entirely.

Presentation caps an individual frame contribution at 0.25 seconds to avoid a huge catch-up after editor stalls. Core accepts up to 60 seconds per call. Normal frame partitioning is deterministic within floating-point tolerance; this is not a promise of bit-identical cross-platform multiplayer lockstep.

## Ordered implementation backlog

### M0 — foundation (implemented; verify through core checks)

- Establish core and presentation assembly definitions and .NET project.
- Use explicit NM/ft/kt units and navigation conventions.
- Implement gradual heading, altitude, and speed response.
- Add validated command results and bounded logs/trails.
- Add deterministic clock, pause, and supported acceleration rates.
- Add independent verification command and developer setup guide.

Acceptance: core builds as .NET Standard 2.1 without Unity or downloaded dependencies; checks fail the process on regression; no generated build files enter source delivery.

### M1 — first playable shift (Windows build verified, playtesting in progress)

Implemented:

- Four arrivals with randomized starting positions, safe initial separation, and fictional runway 18.
- Heading/altitude/speed commands and approach-clearance validation.
- Automatic final guidance, threshold-based landing, exits, score, session finish.
- Current conflict highlighting and episode-based scoring.
- Radar rings, labels, trails, projected tracks, selection and flight strips.
- Input fields, feedback, pause, acceleration, restart, and event log.
- Radar scene and editor menu to build a standalone Windows player.

Verification checklist:

1. Install/select Unity 6.3 LTS with Windows Build Support and open the `Unity` directory. Verified on 6.3.0f1.
2. Resolve import/compiler errors against the real engine. Verified after removing the unavailable text-rendering package from the manifest.
3. Open the supplied scene and confirm exactly one camera/controller is created on Play. Repeat Play, Stop, Play with default domain reload settings.
4. Confirm mouse coordinates, field editing, target selection, command feedback, panel scaling, and no clipping at 1440×900 and 1920×1080.
5. Fly GULF21 through the documented approach. Then complete all four aircraft in one shift while maintaining separation. Record any unfair workload or unclear capture rejections.
6. Verify invalid commands, command cancellation of approach, pause/planning, acceleration, conflict colors, and shift-complete summary visually.
7. Build with **ATC > Build Windows Game**, launch the executable, and repeat a short shift outside the editor.

Acceptance: no Console errors; a four-aircraft landing session is achievable; all four exited also produces an accurate debrief; restart resets score/time/selection; player build includes supporting runtime files and works without the editor.

### M2 — usable vertical slice (implemented; verification recorded below)

1. Separate radar renderer, selection state, clearance view model, and controller adapter.
2. Replace IMGUI with UI Toolkit panels. Add visible current vs assigned values and command-specific actions.
3. Add label placement, selected-target priority, overlap cycling, pan/zoom and a clear square sector boundary.
4. Add a one-aircraft guided tutorial covering units, clearances, separation and approach capture. Gate tutorial progression on player actions, not a timer alone.
5. Add context help and keyboard selection/command shortcuts, with configurable text scaling and warning symbols.
6. Add optional generated/local audio cues and master/effects volume settings.
7. Add start screen, scenario restart, explicit success/unsuccessful debrief, and local settings persistence.

Acceptance: a novice can finish tutorial without opening code; controls work at 1280×720 through 2560×1440; warnings are identifiable without color; audio mute works; no repeating input caused by frame rate; Windows player smoke test passes.

The Windows tutorial, 1280 × 720 and 1920 × 1080 layouts, keyboard pan and selection, and settings persistence were exercised. Interactive 2560 × 1440 verification remains pending because the local display cropped the oversized window. See [validation](VALIDATION.md).

### M3 — playable MVP

1. Implemented versioned scenario DTOs and JSON loading at the boundary. The engine-independent loader converts validated data to Core objects.
2. Implemented deterministic scheduled traffic, entry validation, advance warnings, and holds for unsafe check-ins. Harbor Flow is the first authored scenario.
3. Implemented Light, Medium, and Heavy performance profiles with distinct turn, climb, descent, and acceleration rates. Harbor Flow uses all three.
4. Implemented predictive separation warnings using closest approach and vertical overlap. The radar distinguishes warnings from actual breaches, and Options saves the adjustable look-ahead. Checks cover parallel, converging, diverging, climbing, and descending tracks.
5. Implemented runway occupancy and minimum landing intervals. Approach clearance rejects projected touchdowns that would be too close, and the scope shows runway 18 status and countdowns.
6. Implemented automatic missed approaches, controller-issued go-arounds, and a charted route via BAYMS, SHELF, and RELAY. Aircraft return to vectors after RELAY.
7. Implemented North Feeder, Harbor Flow, and Busy Bay with three difficulty settings, versioned local progress and checkpoints, and a per-aircraft debrief.
8. Profiled the 40-aircraft Windows build, reduced redundant scope and strip refresh work, and recorded the hardware, benchmark, and before-and-after results in [Windows radar performance](PERFORMANCE.md).

Acceptance: three complete 10–20 minute scenarios; same seed and commands reproduce outcomes within tolerance; malformed scenario/save input produces useful errors without destroying progress; no repeated sustained-alert penalties; runway protection works; target performance is measured in a player build.

### M4 — expanded operations

1. Implemented runway 18 takeoffs, Light/Medium/Heavy departure profiles, routing and scored handoffs at exit gates, and the mixed Bay Operations shift.
2. Implemented steady scenario wind, separate heading and airspeed from ground track and speed, and applied wind to separation forecasts, procedures, and touchdown reservations. Bay Operations exercises wind in mixed traffic.
3. Implemented active runway 18/36 changes, reciprocal approaches and departures, and automatic missed approaches for aircraft cleared to the old runway. Checks cover a switch on short final, shared runway occupancy and spacing, and checkpoint restoration.
4. Implemented published holds, release and altitude clearances, selected-aircraft hold routes, and flight-strip intent. The windy mixed-shift replay exercises holding a second arrival while a departure uses the runway.
5. Implemented an operations tutorial with pauses for holding, runway sequencing, releasing and resequencing an arrival, and handing off a departure. The same traffic is available in prompt-free practice.
6. Implemented a configurable temporary runway closure in Bay Operations, with radar and clearance-panel countdowns, disabled runway clearances while closed, and deterministic checkpoint and replay support.
7. Added a zoom-dependent Bay Field map with runway markings, taxiway connections, apron, terminal, and hangars.
8. Added optional Windows radio readbacks for approach, takeoff, holding, release, and handoff clearances.

Acceptance: a mixed-arrival/departure shift can be completed safely; runway changes have predictable effects; wind changes do not break units, separation prediction or approach capture.

### M5 — STARS capabilities in the simulator

Use the FAA controller procedures and technical handbook as a capability inventory. Track each capability against the scenarios and facility configurations that exercise it. The simulator has scope filters, selectable map layers, compact and expanded tags, adjustable leaders and history trails, a configurable selected-aircraft track projection, per-layer brightness, and named display profiles. [FAA STARS controller procedures](https://www.faa.gov/air_traffic/publications/atpubs/atc_html/chap5_section_14.html) · [FAA technical handbook](https://www.faa.gov/documentLibrary/media/Notice/JO_6191.5_Standard_Terminal_Automation_Replacement_System_%28STARS%29_Maintenance_Technical_Handbook_%28MTHB%29_Generation4_%28G4%29.pdf)

| Order | Capability | Planned simulator work |
|---|---|---|
| 1 | Display controls | Implemented Quick Look for scope traffic and dwell for hover inspection. Saved display profiles capture map visibility and brightness as well as track, trail, and leader settings. Quick Look can be extended to controller-owned traffic as sector coordination is added. |
| 2 | Track and flight data | Implemented discrete beacon code assignment, IDENT, flight-plan entry, amendment, correlation, and special-condition entries, plus beacon code-bank filters, controller ownership, and ownership-based full and limited data blocks. |
| 3 | Sector coordination | Implemented track acquisition and termination, controller point-outs, and inbound and outbound handoffs with Adjacent, Tower, and Departure. Radar blocks show the current owner and coordination status. |
| 4 | Surveillance and weather | Implemented radar and ADS-B reports, fused and single-site scope modes, configurable sensor timing, temporary outages with live status, track coasting and reacquisition, and selectable precipitation levels with a subdued radar layer. |
| 5 | Safety alerts | Expanded predictive traffic warnings to cover assigned turns, speed changes, and procedure routing. Predictive warnings, actual breaches, low-altitude alerts, current or projected terrain alerts, and wrong-runway approach alerts have distinct scope indications and can be acknowledged without clearing their cues. Breaches draw above other alerts, with stronger cues for unacknowledged alerts. Four replayable Alert Practice exercises cover traffic, low altitude, terrain, and wrong-runway lineups. |
| 6 | Arrival spacing and approach monitoring | Implemented a selected-pair in-trail ruler, simulated wake-spacing targets, and projected threshold and touchdown gaps. Twin Bay exercises parallel approaches with a protected-zone monitor and independent runway windows. Cape Junction exercises converging approaches with crossing-gap advisories and shared runway protection. |
| 7 | Facility configuration and recording | Named profiles define Bay Field, Twin Bay, and Cape Junction runway configurations, map layers, and airspace for both the simulation and scope. Per-facility staffing can combine Adjacent, Tower, and Departure with Approach, with staffing stored in scheduled checkpoints. Facility Status shows surveillance coverage, track states, runway availability, and staffed positions. Replayable degraded-mode exercises cover radar fallback and dual-source recovery. Session replay records surveillance reports, scope settings, and controller actions and plays them back with timing and seek controls. |

Build and validate each capability in a playable scenario. Verify that display settings preserve access to selected and alerted traffic, that handoffs preserve ownership, and that failures appear in both the live scope and replay. [FAA STARS overview](https://www.faa.gov/air_traffic/technology/tamr) · [FAA parallel approach monitoring procedures](https://www.faa.gov/air_traffic/publications/atpubs/atc_html/chap5_section_9.html)

The point-out workflow uses a timed acknowledgment from the simulated adjacent controller. [FAA radar coordination and point-out procedures](https://www.faa.gov/air_traffic/publications/atpubs/atc_html/chap5_section_4.html)

The in-game Training menu brings the beginner and operations lessons together with M5 practice. Paused exercises cover track and flight data, wake spacing, closure recovery, and runway changes. Help opens the training material during a shift while preserving its state. See [training validation](VALIDATION.md#in-game-training).

## Verification strategy

| Area | Current check | Later expansion |
|---|---|---|
| Navigation | Cardinal headings, shortest turns, knots conversion | Wind and track calculations |
| Dynamics | Rate limits, target convergence, no overshoot, profile-specific go-around navigation | Per-type envelopes |
| Timing | Fractional steps, frame partitioning, pause, 4x equivalence | Recorded commands and reproducible sessions |
| Commands | Ranges, NaN/infinity, unknown aircraft, atomic rejection | Separate commands, directed turns |
| Separation | Both thresholds, exact boundaries, sustained episode, recurrence, predicted closest approach | |
| Approach | Gate rejection, centerline/offset/inner-gate landing, manual cancellation, runway occupancy and intervals, destabilization, go-around, resequencing | |
| Lifecycle | Exit once, land once, finish freezes, scenario reproducibility, spawn schedule, progress save and restore | |
| Unity adapter | Pending manual editor/player checks | PlayMode tests and input integration |

Core checks use a small dependency-free executable so they run immediately offline. Move to a standard test framework when richer fixtures, CI reporting or generated coverage are valuable; retain behavioral tests rather than testing private implementation details.

## Done criteria for every change

Keep the core engine-independent; validate external inputs; add relevant behavioral checks for meaningful simulation changes; run the core verification command; import and play-test presentation changes in Unity when available; document engine verification as pending when it cannot run; update README/backlog to reflect actual behavior.

## Sources used for initial engine decisions

- [Unity 6 release information](https://unity.com/releases/unity-6)
- [Unity .NET compatibility](https://docs.unity3d.com/6000.0/Documentation/Manual/dotnet-profile-support.html)
- [Runtime initialization](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/RuntimeInitializeOnLoadMethodAttribute.html)
- [Immediate-mode GUI API](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/GUI.html)

The chosen baseline favors stability and familiarity. Engine source was checked during planning; final compatibility still requires import into the selected installed patch.
