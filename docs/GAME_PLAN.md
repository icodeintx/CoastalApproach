# Coastal Approach — comprehensive game plan

## 1. Vision and working assumptions

Build a satisfying single-player ATC game where the player creates order from converging traffic. Success comes from anticipating conflicts, sequencing arrivals, and giving clear instructions. Start with a readable 2D radar scope and believable aircraft behavior; visual spectacle is a later option.

These are starting decisions, open to revision through playtesting:

- Windows desktop first; mouse and keyboard.
- Unity 6.3 LTS presentation with a separate C# simulation.
- Fictional coastal airspace and airport, loosely inspired by the Texas Gulf Coast. Initial scenario uses a zero-elevation runway 18 called Bay Field; no claim of geographical accuracy.
- Accessible operational realism: headings, altitudes, speed, separation, approach sequencing. Avoid requiring actual ATC qualifications.
- Offline, single-player, no account or backend requirement.
- No monetization decision or commercial release commitment yet.

## 2. Player experience and core loop

1. Inspect inbound flight strips and identify the aircraft's state and arrival intent.
2. Select an aircraft on the scope or in its strip.
3. Assign heading, altitude, and speed to sequence it safely.
4. Monitor convergence, aircraft response, and approaching workload.
5. Clear a stabilized arrival onto final; its automatic guidance flies the approach.
6. Receive landing feedback and continue sequencing the remaining traffic.
7. Review the shift: throughput, safe handling, missed aircraft, and separation events.

The interesting decision is how to trade space, time, and altitude for an orderly sequence. Commands take effect through aircraft response rates rather than immediate repositioning. Every alert should explain which aircraft are involved and what needs attention.

## 3. Development milestones

| Stage | Included | Completion gate |
|---|---|---|
| M0 foundation | Repository, plans, core model, repeatable checks | Core compiles independently of Unity |
| M1 prototype | Four arrivals, one runway, vectors, final guidance, scoring, current conflicts, radar | Editor playtest and standalone build can finish a four-aircraft shift |
| M2 usable vertical slice | Production radar UI, tutorial, pause/help/settings, readable alerts, basic audio, debrief | New player lands aircraft without source-code knowledge |
| M3 playable MVP | Data-driven scenarios, scheduled arrivals, predictive alerts, runway occupancy, go-arounds, difficulty, progress saving | Three scenarios support repeatable 10–20 minute sessions |
| M4 expanded operations | Departures, handoffs, aircraft types, wind, alternate runway, disruptions | Mixed traffic creates meaningful choices with predictable rules |
| M5 radar and controller operations | Configurable scope and display profiles, flight plans and beacon codes, controller coordination, simulated surveillance and outages, radar alerts, wake spacing, multi-runway monitoring, and session replay | Selected and alerted traffic stays readable in dense scenarios. Practice shifts exercise coordination, runway monitoring, and sensor recovery. Saved sessions reproduce the reports, display changes, and controller actions. |
| Later options | Real-airport-inspired maps, voice commands/readbacks, 3D tower view, workshop content, multiplayer | Evaluate only after the core game proves enjoyable |

No 3D aircraft models, live traffic feeds, speech APIs, multiplayer server, or campaign economy are required for the initial game.

Release preparation and packaging are deferred. The [implementation plan](IMPLEMENTATION_PLAN.md#m5--stars-capabilities-in-the-simulator) tracks the M5 capabilities, and the [validation guide](VALIDATION.md#m5-radar-and-controller-operations) records how they were checked.

## 4. Flight and airspace systems

### Flight state

Each aircraft has an identity, position, heading, altitude, speed, assigned targets, a performance profile, operational state, and recent radar trail. Light, Medium, and Heavy profiles set the turn, climb, descent, and speed change rates.

Use nautical miles, feet, knots, and simulated seconds internally. The runway threshold is the origin; east and north are positive. Convert to Unity screen coordinates only at the presentation boundary. Use kinematic movement without Rigidbody aerodynamics.

### Commands and clearances

Initial commands are a combined heading/altitude/speed vector and approach clearance. Each command returns acceptance or a useful rejection reason. Manual vectors cancel automatic final guidance. Later add command-specific controls, directed left/right turns, hold, approach cancellation, go-around, departure clearance, and handoff.

Prototype turn direction is the shortest turn. Vertical and speed targets change gradually. Initial manual minimum altitude is 2,000 ft; only automatic final guidance descends below it.

### Approach and runway

The first approach uses a documented capture envelope and a simple descent profile. Landing requires an actual threshold crossing in the correct state. A subsequent milestone adds approach failure detection, go-arounds, runway occupancy, landing separation, and alternative runway configuration. The current final guidance is gameplay automation, not an instrument-flight model.

### Separation and alerts

Current breach requires both horizontal and vertical proximity. Penalize the onset of a conflict episode once; sustained proximity must not drain score every frame. Later predictive alerts examine closest approach over a configurable look-ahead and distinguish potential conflict from actual separation loss.

The production UI should pair color with symbols, callsigns, explanatory text, and optional audio. Avoid alerts that obscure targets or punish the player without enough reaction time.

## 5. Scenarios, pacing, and difficulty

The initial scenario is deterministic with four arrivals already in the sector. It ends when every flight has landed or exited; the debrief distinguishes success from losing all traffic.

For MVP, scenario data defines airport geometry, entry gates, arrival schedules, flight parameters, runway configuration, duration, difficulty, and objectives. Validate that entries are in bounds, callsigns are unique, and arrival schedules do not create unavoidable breaches.

Difficulty should first change arrival spacing and traffic count, then add varying aircraft performance and weather. Keep rules consistent. Provide a relaxed mode with pause, slower time, and generous warnings before adding a timed challenge mode. Seeded variation must be reproducible for debugging.

Playable scheduled scenarios:

| Scenario | Teaching focus | Traffic |
|---|---|---|
| North Feeder | Approach capture and landing intervals | Five arrivals from the north |
| Harbor Flow | Sequencing and altitude separation | Six arrivals from five gates |
| Busy Bay | Merging traffic and runway pacing | Seven mixed-performance arrivals |

## 6. UI and art direction

Use a dark navy/green radar scope, restrained cyan targets, amber selection, and red separation warnings. Emphasize readable flight data and clean geometry over decorative radar effects. No externally sourced art is needed for the prototype.

Primary layout: radar at left, flight strips and clearance panel at right, session state at the top, event log and contextual guidance alongside controls. Show current state and assigned state clearly. Production features include pan/zoom, label placement, overlapping-target selection, keyboard shortcuts, configurable text size, and unit explanations.

The vertical slice uses Unity UI Toolkit with a custom radar mesh, independent target selection and clearance state, and an engine-independent simulation.

## 7. Audio and accessibility

M2 adds a restrained separation tone, selection/accept/reject feedback, independent volume sliders, and mute. No synthesized radio chatter is necessary initially. Later optional scripted readbacks can reinforce instructions without delaying gameplay.

Use scalable text, color-independent warning markers, keyboard access, visible command acknowledgement, a persistent pause control, and a tutorial that defines aviation terms. Any future voice input must remain optional with equivalent mouse/keyboard controls.

## 8. Scoring and progression

Prototype: +100 per landing, −50 per sector exit, −25 per new separation episode. These are starting balance values. Show raw event counts as well as score.

MVP debrief tracks landed flights, exits, separation losses, go-arounds, handling time, and scenario completion. Avoid optimizing throughput at the expense of safety. Store local progress and settings with a versioned format; allow replaying a scenario without grinding. Career unlocks can wait for evidence that players want them.

## 9. Technical quality goals

- Repeatable fixed-step simulation independent of rendering frame rate.
- No Unity references in the core assembly.
- Validated commands; no partial updates on invalid input.
- Explicit finite-value validation and bounded history buffers.
- No external service needed to play or run core checks.
- Performance target: steady 60 FPS at 1920×1080 with 40 active aircraft. The [Windows benchmark](PERFORMANCE.md#40-aircraft-result) records the hardware and measured results at 1440×900.
- Versioned saves, graceful settings recovery, and no loss of user progress on a failed load.
- Validate each milestone in an actual Windows player, not just in the editor.

## 10. Risks and mitigations

| Risk | Mitigation |
|---|---|
| Learning Unity consumes more effort than the simulation | Keep scene wiring minimal; isolate presentation; document editor steps |
| Prototype looks operational but lacks complete rules | Clearly document abstractions; implement runway occupancy/go-around before MVP |
| Game becomes repetitive or overwhelming | Test short scenarios early; vary schedules; add guided difficulty |
| Units or timing produce subtle motion bugs | One unit convention, fixed ticks, navigation and timestep checks |
| UI becomes unreadable with many targets | Prioritize label placement, zoom, selection, and non-color warning cues |
| Scope expands into a flight simulator | Gate 3D, speech, live data, and multiplayer behind a successful MVP |
| Unity upgrade or dependency churn disrupts work | Select an installed LTS patch; retain generated project settings and package lock |
| Third-party licensing creates release issues | Start with generated geometry; track every later asset's origin and license |

## 11. Decisions to revisit after the first playtest

How realistic should procedures be? Should the eventual focus remain approach control or include tower/ground operations? Are sessions more fun relaxed or under time pressure? Does the player prefer typed commands, dedicated controls, or both? Should the setting use fictional airports or carefully licensed/verified real-world data?

These questions do not block the current implementation. Decide them using a playable shift, then revise this plan around the answer.
