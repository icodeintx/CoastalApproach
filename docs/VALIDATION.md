# Simulation and Windows player validation

## Verified locally

The initial .NET 8 verification run compiled the canonical simulation source as .NET Standard 2.1 with warnings treated as errors and completed **61 of 61 behavioral checks**. It exercised both the four-arrival landing sequence and the all-exits outcome. Across 256 seeds, all flights started inside the sector with horizontal separation and GULF21 landed after the standard opening vector. Direct-to-fix checks cover turn capture, heading hold at the fix, and transitions between vector, direct, and approach guidance.

Covered: navigation and units, shortest turns, bounded performance, target convergence, invalid commands, finite input validation, pause, fractional/fixed timesteps, acceleration equivalence, separation thresholds and episode recurrence, approach gate rejection, centerline and offset landing, the inner-gate energy case, sampled extremes of the accepted approach envelope, manual approach cancellation, runway crossing without clearance, sector exits, bounded histories, initial scenario safety and reproducibility, and invalid initial state.

The approach envelope check samples lateral position, distance, heading, altitude offset and speed combinations; it is regression coverage, not a mathematical proof of all possible trajectories. During verification it exposed a near-threshold guidance issue. Final guidance now uses a look-ahead point continuing past the runway threshold, avoiding the singularity of steering directly at the threshold as the aircraft crosses it.

Unity 6.3.0f1 imported the project and built the Windows x64 player after the unavailable text-rendering package was removed from the manifest. The standalone player rendered the radar at 1440 × 900 and 1920 × 1080, cycled through 1x, 2x, and 4x, and completed an all-exits shift at 16:14 with four exits, zero separation events, and −200 points. Restart reset the shift. GULF21 accepted a vector, rejected an early approach request, then accepted clearance inside the gate and landed for 100 points. In a second run, issuing a vector during final returned GULF21 to Controlled status.

In the editor, Play, Stop, Play created one radar camera and one radar controller on each start. The scaled Game view confirmed the radar transform and wrapped log fixes. The clock froze while paused, and selecting a flight strip updated the clearance fields. In the rebuilt 1920 × 1080 player, clicking a target under a neighboring label selected the intended flight. Editing its heading and issuing an out-of-range value produced readable rejection feedback without advancing the clock.

In the final 1440 × 900 build, a test vector intentionally brought two simulated aircraft below separation minima. Both targets and their connecting line turned red, the event log named the pair, and the score dropped by 25 points.

In the direct-to build, both fix symbols and labels accepted clicks while paused. Two aircraft retained separate clearances. Switching selection hid the other aircraft's route, and GULF21 reported reaching HARBX after the shift resumed.

The M2 Windows tutorial was played from the start screen through aircraft selection, vector entry, the separation question, direct to HARBX, and runway 18 approach clearance. It produced a successful debrief with one landing, zero exits, zero separation events, and 100 points. The four-arrival shift, options, and radar zoom were also exercised at 1280 × 720 with text set to 120%. At 1920 × 1080, the player reopened with effects muted and 120% text, and keyboard pan and aircraft selection worked. The test settings were returned to their original values afterward.

The M3 scenario checks load the bundled Harbor Flow JSON, replay check-ins with the same seed under different frame timing, reject invalid scenario data, and release traffic at unrelated gates while an entry is held. In the Windows player, LONE42 was announced at 00:30, appeared at 01:15, and could be selected by its flight strip. Restart reset the clock and pending arrivals and reused the displayed seed.

Performance checks cover the four distinct rates and deceleration, direct-to-fix capture, and sampled runway approach outcomes for all three profiles. Scenario checks confirm that Harbor Flow loads all three profiles, older entries default to Medium, and unknown names are rejected. At 1440 × 900 in the Windows player, the flight strips and clearance panel showed the correct profile for GULF21, LONE42, and COAST7.

Predictive separation checks cover head-on, parallel, diverging, and tangent tracks, climbing and descending aircraft, level-off, horizon changes while paused, and sector exits. They verify that a warning does not affect the score and that an actual breach is penalized once even if another aircraft exits during the episode.

In the 1440 × 900 Windows player, GULF21 and BAY315 showed a dashed yellow warning with 43 seconds to projected loss and a score of zero. The same pair switched to a solid red breach, its strips updated, and the score dropped to −25. The Options slider accepted Off while the breach was active and was then restored to 90 seconds.

Runway checks verify the countdowns at pause and accelerated time, safe overlapping approaches, rejection of landings too close to booked or actual touchdowns, and the release of a reservation when a vector or direct clearance cancels an approach.

In the 1440 × 900 Windows player, GULF21 landed at 07:07. The scope showed the red occupancy countdown with its callsign, changed to amber during the spacing interval, and returned to green after 90 seconds had elapsed.

Go-around checks cover automatic detection before touchdown, controller instruction, runway slot release, and missed approach route completion for all three profiles. One replay flies an unstable arrival through all three fixes, vectors it back into the approach gate, and lands it for 100 points.

In the 1440 × 900 Windows player, the **Go Around** button sent GULF21 onto the published route. Its purple **GA** radar tag and flight strip remained visible when COAST7 was selected, and the route and fix labels disappeared with the selection change.

All three authored scenarios load in each difficulty across 64 seeds. Standard replays for seed 42 land every arrival without a breach in North Feeder, Harbor Flow, and Busy Bay. Progress checks round-trip a paused checkpoint containing vectors, approach, go-around, and direct commands. They also verify completion records, recovery from a damaged primary using its backup, and preservation of an unsupported future save.

The 1440 × 900 Windows player changed Harbor Flow's notice from 45 to 30 seconds when switching from Standard to Expert. With an isolated save file, it resumed North Feeder paused at 16:35, landed the final arrival, and displayed a five-flight debrief at 17:38. The file stored the 500-point personal best and one clean completion, and the finished checkpoint was removed.

Bay Operations seed 42 at Standard completes with three landings, two handoffs, zero separation breaches, and 500 points. Departure checks cover all three roll and climb profiles, takeoff rejection for an occupied runway or an imminent arrival, the protected initial climb corridor, the handoff altitude and gate limits, and replay of clearance and handoff commands from checkpoints.

The Windows player restored a Bay Operations checkpoint at 10:20. CAPE12 handed off through WEST OUT and earned 100 points. Clearing OCEAN87 for takeoff showed the EAST OUT route and occupied runway 18 for its 34-second heavy-aircraft roll.

The wind-enabled Bay Operations replay with seed 42 completed under wind from 250° at 20 kt with three landings, two handoffs, zero separation breaches, and 500 points. Separate checks cover crosswind drift, headwind and tailwind groundspeeds, wind-adjusted alerts and sector exits, a crabbed crosswind landing, a tailwind go-around, landing reservations, direct-to capture, and restoration of both calm and windy checkpoints.

The runway-change checks switch at less than 0.4 NM on runway 18 final, verify that the aircraft flies all three original missed-approach legs, and test the reverse switch and northbound descent forecasts. A windy mixed-traffic replay switches to runway 36 for a landing and takeoff, verifies shared runway protection, hands off the departure, and resequences the missed arrival to runway 18. The shift finishes with two landings, one handoff, one go-around, zero separation breaches, and 300 points. Checkpoints replay the selected runway and the missed route.

In the 1440 × 900 Windows player, switching to runway 36 with GULF27 cleared and established on runway 18 final replaced the approach fixes with SANDS, TIDAL, and JETTY. GULF27 changed from FINAL to GA, and the selected route and event log showed the runway 18 missed approach via BAYMS, SHELF, and RELAY.

Hold checks fly both published circuits across all three performance profiles in calm air and winds up to 60 kt. They cover repeat laps, altitude changes without restarting a leg, release, replacement with vectors or direct-to, and checkpoint replay. A windy mixed shift holds an arrival at ANCHR, launches and hands off a departure, then resequences the held arrival. It finishes with two landings, one handoff, zero separation breaches, and 300 points.

In the 1440 × 900 Windows player, GULF27 accepted an ANCHR hold at 3,100 ft. Its strip continued to show the hold when CAPE12 was selected for takeoff, while the scope switched to drawing only CAPE12's route. Reselecting GULF27 restored the hold route. Release returned GULF27 to vectors on its current heading.

The operations tutorial check exercises every prompt and clearance, including pausing after LEAD21 vacates, releasing BAY42 after CAPE12 lifts off, entering the displayed vectors, and handing off CAPE12 at SOUTH OUT. The same commands and timing in prompt-free practice reproduce the aircraft positions and finish with two landings, one handoff, zero breaches, and 300 points.

Closure checks cover both runway directions, a rejected takeoff roll that would overlap the closure, a final cleared to land after reopening, a go-around when there is no valid touchdown reservation, and a remaining departure buffer after reopening. Bay Operations seed 42 finished the default 03:00 closure with three landings, two handoffs, zero breaches, and 500 points. Checkpoint replay restores the active closure countdown.

Run `.\scripts\check.ps1` to reproduce. No third-party test packages are required.

## M5 radar and controller operations

The simulation suite contained **98 behavioral checks** when PR #13 merged. Run `.\scripts\check.ps1` from the repository root to reproduce the suite. GitHub Actions runs the same command on Windows for PRs targeting `main`.

### Automated checks

- Track and flight data cover beacon correlation and IDENT timing, flight-plan filing and amendments, special conditions, ownership changes, and track reacquisition after termination.
- Surveillance and alert checks cover overlapping sensor outages, coasting expiry, reacquisition, predictive traffic conflicts, low altitude, terrain, and wrong-runway lineups. The suite verifies that acknowledgment persists while an alert is active and rearms after the condition clears or escalates. The four alert exercises also check resolution and reset.
- Approach checks cover projected wake and touchdown spacing, independent runway reservations at Twin Bay, and shared crossing occupancy at Cape Junction. Staffing checks verify combined controller positions and restoration from saved shifts.
- Recovery and replay checks cover fallback to ADS-B, restoring surveillance after a dual outage, and playback of recorded sensor reports, display changes, and controller actions.

### Windows player checks with 40 aircraft

| Area | Player launch options | Observed result |
|---|---|---|
| Scope display | `-radarPlaytest` | Selection expanded tags without moving their callsigns or leader endpoints. Filters retained selected and alerted traffic. Display profiles restored their settings, and Quick Look and dwell left the selected track in place. |
| Controller coordination | `-coordinationPlaytest` | Tower and Departure transfers updated ownership and changed full blocks to limited blocks after acceptance. Inbound acceptance restored Approach clearances. |
| Alert exercises | `-alertPractice40` | All four exercises finished after acknowledgment and a corrective vector. Replay restored the traffic exercise's initial positions, clock, and unacknowledged warning. |
| Arrival spacing | `-arrivalSpacingPlaytest` | Slowing the trailing arrival increased the projected touchdown gap and changed `WAKE CLOSING` to `WAKE GAP`. Traffic and low-altitude cues stayed visible. |
| Approach monitoring and facility configuration | `-radarPlaytest -approachMonitoring40` | Corrective vectors cleared Twin Bay's `DRIFT` cue. Cape Junction marked both arrivals with `XING` and blocked the close runway reservation. Each facility showed its own map layers, and staffing settings remained isolated by facility. |
| Sensor recovery and session replay | `-degradedPractice40` | Fused mode used ADS-B during radar loss. Dual-outage playback reproduced RAD21's last known plot, the range-ring toggle, the 160-degree vector, and both sensor restorations. Playback finished with 40 live tracks. |

See the [Windows performance and playtest notes](PERFORMANCE.md) for detailed observations and benchmark results.

## In-game training

The training checks verify that the guided Operations lesson and prompt-free replay use the same traffic and finish with both arrivals landed, one accepted Departure transfer, and no separation breaches. The supplemental exercises start paused and exercise flight-plan correlation and handoffs, improved wake spacing after a speed change, a runway closure and reopening, and the original missed route after a runway switch.

The First Solo check clears each arrival just inside HARBX using the approach workflow from First Arrival. Both aircraft land for 200 points with no separation breaches. A first-time player test remains open. The success criterion is completing First Arrival and First Solo from the in-game instructions without outside coaching.

In the 1280 × 720 Windows player, the Training menu opened the flight-data exercise. Help restored its instructions and returned to the same paused scope. BAY315 could be acquired and filed with the values in the guide. The closure exercise showed the red runway marker, disabled takeoff and runway switching, and displayed the same reopening countdown beside both controls and on the scope.

## Playtest follow-up

- The partial-clearance check round-trips a direct-to speed and altitude amendment through a scheduled checkpoint and verifies the combined heading and speed command in session replay. In the Windows player, resetting an edited heading left the speed edit intact. Issuing it changed only the assigned speed and started the Windows speech process. Audible output was not independently checked.
- With Run in background enabled, the clock advanced while another window had focus. After manually pausing, it held at 00:28 across another focus switch. The test returned the option to Off.
- With a missed approach selected in the runway-change exercise, HARBX, RELAY, and ANCHR HOLD were readable together. Clicking the repositioned HARBX caption still issued the direct clearance.
- The training exit warning kept Resume Shift available and restored the same aircraft and speed clearance. Save & Main Menu in Bay Operations wrote a checkpoint at 00:04, and Resume Shift reopened it paused at 00:04.
- The Windows speech worker synthesized a speed-only exchange followed by a heading-and-altitude exchange. Each controller transmission preceded its pilot reply by a 450 ms break. The pilot used the second installed Windows voice and repeated only the fields in the command.
- The Windows speech synthesis check also rendered approach, takeoff, direct-to, hold, and go-around exchanges. The Windows player accepted an approach clearance and a subsequent go-around in the runway-change exercise, assigning the published missed approach.

## Four-arrival replay

The core checks use seed 49484 and the schedule below to verify **four landed, zero exited, zero separation events, and 400 points**. In the editor or player, starting positions vary each shift. Use the flight positions and approach fixes to time turns and clearances.

| Clock | Flight | Clearance |
|---|---|---|
| 00:00 | GULF21 | Vector 180° / 3,000 ft / 180 kt |
| 00:00 | LONE42 | Vector 270° / 7,000 ft / 170 kt |
| 00:00 | COAST7 | Vector 000° / 6,000 ft / 140 kt |
| 00:00 | BAY315 | Vector 090° / 9,000 ft / 140 kt |
| 02:15 | GULF21 | Clear approach runway 18 |
| 04:20 | BAY315 | Vector 180° / 3,000 ft / 140 kt |
| 04:24 | LONE42 | Vector 180° / 3,300 ft / 170 kt |
| 05:00 | COAST7 | Vector 090° / 6,000 ft / 140 kt |
| 06:40 | LONE42 | Clear approach runway 18 |
| 10:25 | BAY315 | Clear approach runway 18 |
| 12:50 | COAST7 | Vector 180° / 3,000 ft / 140 kt |
| 15:20 | COAST7 | Clear approach runway 18 |

For the exit debrief, restart and let all four flights leave the sector on their initial headings. Expect zero landed and four exited, with 50 points deducted per exit and 25 per separation event. Verify that elapsed time freezes when the shift ends and that restarting resets time, score, and the selected flight.

## Still pending

- Full four-aircraft manual playthrough, including the landing debrief through the radar controls.
- Interactive 2560 × 1440 layout checks. The local display cropped the oversized window.
- Accessibility testing.

M1 remains open until the editor and player gates in the implementation plan pass.
