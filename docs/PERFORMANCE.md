# Windows radar performance

## 40-aircraft result

Measured on Windows 11 26H2, AMD Ryzen AI 9 HX 370, integrated Radeon 890M, with Unity 6.3.0f1. Both versions used the Windows x64 release player at 1440 × 900 with Direct3D 11, VSync off, and no frame-rate cap. The baseline is commit `b722ad1`.

| Metric | Baseline | Optimized | Change |
|---|---:|---:|---:|
| Mean frame time | 2.790 ms | 1.300 ms | 53.4% lower |
| 95th-percentile frame time | 3.576 ms | 2.198 ms | 38.5% lower |
| Mean UI refresh CPU time | 2.186 ms | 0.448 ms | 79.5% lower |
| Mean radar scope refresh CPU time | 2.094 ms | 0.407 ms | 80.6% lower |
| Mean simulation advance CPU time | 0.028 ms | 0.026 ms | 0.002 ms lower |

Numbers are medians of three runs per build. Mean frame times ranged from 2.709–2.852 ms before and 1.299–1.695 ms after. Each run warms up for 240 frames and records the next 1,800. The same 40 mixed-profile aircraft advance at two simulation seconds per 60 input frames. Each run ends at simulation tick 680 with 40 active aircraft, six predictive warnings, and 18 active breaches. Scope time is part of UI refresh time. The release player did not expose Unity's per-frame allocation counter, so GC bytes are unreported.

The scope dominated baseline UI time. The player now reuses the scope's drawing when the model and view are unchanged, computes tag obstacles once per redraw, and skips unchanged flight-strip updates. It also reuses the read-only views of aircraft trails and event log messages.

All 51 simulation checks passed. In the optimized Windows player, issuing a direct-to-HARBX clearance, changing aircraft selection, and panning the map updated the radar while the simulation clock stayed paused.

## Reproduce

Build **ATC → Build Windows Game** in Unity, then run from the repository root:

```powershell
.\scripts\profile-radar.ps1 -Output Artifacts/RadarProfile-New
```

The script runs the player three times, writing per-frame CSVs, player logs, and a summary CSV. To repeat the baseline, build commit `b722ad1` in a separate checkout and run the script there.

To inspect the same traffic and switch aircraft while the final benchmark frame is paused, launch the Windows player with `-radarPlaytest`. One 1440 × 900 run with compact tags averaged 0.39 ms per scope update and finished with 40 active aircraft, six predictive warnings, and 18 breaches. In the paused view, switching between ATC01 and ATC02 expanded their tags without moving their callsigns or leader endpoints. Both retained red breach markings when ATC25 was selected. After resuming, predictive pairs displayed yellow WARN tags separately from the remaining breaches.

With crossing-aware placement, the same paused 40-aircraft snapshot went from five crossings between aircraft leader lines to zero. Changing selection kept the leader endpoints and compact tags in place. A separate run of the moving 40-aircraft benchmark averaged 0.38 ms per scope update.

Scope filters were exercised in the Windows player at 1440 × 900. A 10,000 ft minimum and departures-only filter left 37 of the 40 original targets visible, including 36 alerted aircraft and the selected arrival at 5,100 ft. As the shift advanced, both endpoints of the predictive alerts remained visible. Bay Operations verified arrivals-only and departures-only views, selection of a hidden departure through its flight strip, an upper altitude limit, and a selected exit route with the exit-gate layer hidden.

The Windows display-controls test used the same 40-aircraft snapshot. A named profile restored north-facing long leaders, six history points at ten-second spacing, a 180-second projection, hidden range rings, and dimmed coastline after relaunch. Loading Default restored the original display. Turning the projection off left the assigned route to HARBX and separation alerts on the scope. The moving benchmark with default settings averaged 0.40 ms per scope update.

Quick Look listed all 40 aircraft in the paused Windows snapshot at 1440 × 900. Inspection from a list row and directly from an on-scope tag left ATC01 selected, with the existing tag positions and leader endpoints. Dwell revealed ATC25 after a hover while ATC01 remained selected, and the readout cleared when the pointer left. The Quick Look list scrolled through ATC40 and returned to the original clearance panel when closed.

In the 40-aircraft Windows beacon test, ATC01 rejected ATC02's assigned code, accepted 0456, and regained its match when 0456 was observed two simulation seconds later. IDENT remained visible when ATC02 was selected, then expired as the shift continued. Quick Look showed the unfiled ATC10 on code 1200 as Unmatched.

The Windows code-bank test showed 36 of 40 targets with bank 04 while ATC25 still squawked 4227. The count rose to 37 when the scope observed 0456. Departures Only hid ATC25 again, with the alerted targets still visible. Selecting banks 04 and 42 restored all 40 targets. An invalid bank preserved the applied filter, and Reset Filters cleared it.

The Windows track ownership test used 20 Approach-owned, 10 adjacent-owned, and 10 unowned tracks. Selecting ATC02 kept its limited block and disabled clearance controls. Acquiring ATC04 expanded its block in place, enabled clearance controls, and preserved both breach markings for the pair. One moving 40-aircraft run averaged 0.53 ms per scope update.

The Windows handoff playtest kept 40 aircraft active while ATC02 changed from I? to I+ and ATC01 changed from O? to O+. Inbound acceptance enabled Approach clearances and expanded the data block. Outbound acceptance disabled Approach clearances and reduced the block. Cancelling an outbound offer cleared its marker while Approach retained control. Both tracks kept their separation breach labels throughout the transfers. Some unrelated tags still overlapped as the dense traffic moved.

In the 40-aircraft Windows point-out test, ATC01 displayed P? and then P+ alongside its separation breach label. Its full data block stayed visible, and the player issued a vector while the point-out was pending. Departures Only kept the unselected arrival ATC25 visible through both point-out states. The event log recorded both acknowledgments.

The Windows track termination test used 40 active aircraft. Terminating ATC01 replaced its full block with a limited UN block and disabled clearances while the breach markings on both aircraft remained visible. Reacquisition restored its full block and clearance controls. Departures Only kept the unselected, terminated arrival ATC25 visible. After reacquisition and deselection, the filter hid ATC25 again and the visible count dropped from 37 to 36.

Launch the Windows player with -coordinationPlaytest to repeat the 40-aircraft Tower and Departure test. The fixture starts with ATC03 cleared for final, ATC04 ready at WEST OUT, and ATC05 offered by Departure. In the Windows playtest, ATC03 and ATC04 displayed APP while the offers were pending, then TWR and DEP in limited blocks after acceptance. A runway change triggered ATC03's missed approach and an inbound offer from Tower. Accepting both that offer and ATC05's inbound offer restored Approach ownership and clearance controls.

The 40-aircraft Windows flight-plan test filed ATC20 from an unowned target on code 1200. The editor rejected 5,050 ft, accepted 5,000 ft, assigned code 4245, and showed a match after the simulated beacon reply. Changing the filed route to DCT INLET and the requested altitude to 6,200 ft retained that match. Reopening the editor restored the amendment. Adjacent-owned ATC02 opened read-only.

The 40-aircraft Windows special-condition check added Radio failure and MEDEVAC to ATC01's scenario plan. The blue target tick and condition names appeared while the original tag and separation marker stayed readable. Quick Look showed both entries while ATC03 remained selected. A second pass verified that all four entries fit in the scope readout.

The 40-aircraft Windows surveillance test displayed all 40 targets in Fused and Radar. ADS-B displayed 38 with ATC02 selected, including three fallback tracks marked R, and 39 when the radar-only ATC25 was selected. The selected readout showed RADAR 0.8s, ADS-B 0.0s, or RDR FALLBACK 0.8s according to the source. Switching back to Fused restored all tracks.

In the 40-aircraft Windows sensor test, the scope displayed 2.0s radar and 0.5s ADS-B intervals after applying the settings. A five-second radar outage left 38 targets displayed in Fused. With both sensors offline the scope displayed 36 retained last positions with L markers and both countdowns. Restore Now brought ADS-B back immediately. Radar returned when its timer expired and all 40 targets were visible again.

The 40-aircraft Windows coasting test stopped both sensors. All 40 tracks displayed C and moved along their last reported velocity, with ATC01's remaining coast time shown in the scope readout. After expiry the scope kept 32 selected, alerted, or coordinated tracks at their last measured positions with L markers. Restoring radar reacquired all 40 live plots while ADS-B was still offline.

The Windows precipitation check used the paused 40-aircraft scope. Light, Moderate, and Heavy changed the return coverage and intensity while the tags and separation alerts remained readable. Off removed the returns and the WX label.

The 40-aircraft Windows conflict-alert check displayed yellow WARN tags with broken target outlines and dashed links alongside red SEP tags with solid outlines and links. Both counts stayed separate as the shift advanced. The core 40-aircraft regression verified that an assigned turn and an acceleration produced warnings before any actual breach, and that changing the turn could clear its warning while paused.

The Windows low-altitude check used 40 active aircraft with -lowAltitudePlaytest. ATC01 showed a violet LA marker alongside its red SEP data block and the clearance panel displayed the 2,000 ft floor. Departures Only retained low-altitude arrival ATC09. When ATC01 climbed through the floor, its LA marker cleared while SEP stayed active.

The Windows terrain check started with 40 active aircraft using `-terrainPlaytest`. ATC27 showed a copper TER marker over West Ridge, ATC10 showed TER and LA together over South Hills, and yellow WARN and red SEP remained distinguishable across the scope. The departures filter retained both alerted arrivals. ATC27's terrain indicator cleared after it climbed through the terrain clearance floor. The 40-aircraft simulation check also covered projected clearance loss and verified that an amended vector removed that forecast alert.

The Windows runway verification check used 40 active aircraft with `-runwayVerificationPlaytest`. With runway 18 active, ATC29 showed a white ARV marker and the clearance panel identified its runway 36 lineup. CLEAR APPROACH named both runways when rejecting the clearance. Switching to runway 36 cleared ATC29's alert and flagged ATC13, which was lined up for runway 18. The 40-aircraft simulation check also covered turning away, crosswind alignment, and a cleared arrival sent around during a runway change.

The Windows acknowledgment check used the same 40-aircraft fixture. LA, SEP, WARN, TER, and ARV kept their colors and markers after acknowledgment, with check marks added. Acknowledging the ATC01 breach also marked the ATC02 tag. A runway switch cleared the old acknowledged ARV and raised a fresh one without a check mark. The 40-aircraft simulation check covered warning escalation, clearance, recurrence, and separation scoring.

The Windows display-priority check used 40 active aircraft with `-runwayVerificationPlaytest`. The unacknowledged breaches used heavier red borders and leaders. Acknowledging ATC01's breach and ATC12's warning reduced the emphasis on their tags and links while leaving red SEP and yellow WARN visible with check marks. The active alert counts stayed the same.

The Windows Alert Practice check used `-alertPractice40` to start each exercise with 40 active aircraft. All four exercises reached the Alert resolved screen after acknowledgment and a corrective vector. Replay Exercise restored the traffic drill's initial positions, clock, and unacknowledged warning. The 40-aircraft simulation check also verified that clearing an alert before acknowledging it prompts a retry.

The Windows arrival-spacing check used `-arrivalSpacingPlaytest` with 40 active aircraft. The heavy/light pair started 6.5 NM apart against a 6 NM target, with a 4.8 NM projected gap at the leader's touchdown and an 87-second estimated touchdown interval. Slowing the follower to 140 kt increased the projected gap to 6.7 NM and the touchdown interval to 171 seconds. The scope changed from WAKE CLOSING to WAKE GAP, and the traffic and low-altitude cues remained visible.

The Windows multi-runway check used `-approachMonitoring40` with 40 active aircraft at each facility. At Twin Bay, a corrective vector cleared the initial DRIFT cue without a separation breach. At Cape Junction, XING marked both arrivals, and runway 23 rejected the close reservation until runway 18's arrival was vectored away. The 40-aircraft simulation checks also verified independent landing windows at Twin Bay and shared occupancy at Cape Junction.

The Windows facility-profile check used `-radarPlaytest -approachMonitoring40` with 40 active aircraft per facility. Bay Field retained its coastline, airport detail, and reciprocal runway switch. Twin Bay showed the parallel monitoring chart and disabled unavailable layers in Scope Filters. Cape Junction kept the XING cues and runway 23 fixes.

The Windows controller-position check used `-approachMonitoring40` at Twin Bay. Combining Adjacent moved its background traffic under Approach and disabled point-outs. Combining Tower kept ELM42 under Approach on final. Cape Junction retained its own settings, and restarting Twin Bay preserved the original staffing after its saved defaults were restored. The 40-aircraft simulation check covered combined Departure handoff and saved-shift restoration.

The Windows degraded-mode check used `-degradedPractice40`. During a radar outage, selecting Fused changed the scope from 40 coasting tracks to 26 live and 14 coasting. In dual outage, RAD21 remained visible at its last known position after coasting expired. Restoring radar brought all 40 plots back while ADS-B was still offline. Both exercises reached Surveillance restored, and a replay reset the traffic and outage timers.

The Windows session-recording check saved a 40-aircraft dual-outage drill. Seeking showed the selected track's last known plot before radar returned, then reproduced the range-ring toggle, the 160-degree vector, and both sensor restorations. Playback finished with 40 live tracks and the original controller action times.
