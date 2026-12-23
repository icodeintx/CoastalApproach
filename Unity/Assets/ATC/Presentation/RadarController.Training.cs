using System;
using ATC.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace ATC.Presentation
{
    public sealed partial class RadarController
    {
        private VisualElement trainingCard;
        private Label trainingTitle, trainingInstructions;
        private ScrollView trainingPages;
        private Button trainingPractice, trainingClose;
        private Button[] trainingTopics;
        private int trainingTopic;
        private bool trainingFromScope;
        private TrainingExercise? trainingExercise;
        private const int FirstSoloTopic = 1;
        private const int OperationsTrainingTopic = 2;

        private void BuildTrainingGuide()
        {
            trainingCard = Place(overlay, new VisualElement(), 170, 77, 1100, 746);
            trainingCard.style.backgroundColor = Panel;
            Place(trainingCard, new VisualElement(), 0, 0, 1100, 3).style.backgroundColor = Cyan;
            AddLabel(trainingCard, "TRAINING", 36, 28, 570, 47, 28, Cyan, true);
            AddLabel(trainingCard, "Start with First Arrival, then choose a topic and try it on the scope.",
                36, 78, 1028, 35, 16, Muted, wrap: true);

            trainingTopics = new Button[TrainingTopics.Length];
            for (int i = 0; i < TrainingTopics.Length; i++)
            {
                int index = i;
                trainingTopics[i] = AddButton(trainingCard, TrainingTopics[i].Title,
                    36, 128 + 41 * i, 252, 36, () => SelectTrainingTopic(index), 15);
            }

            trainingTitle = AddLabel(trainingCard, "", 324, 122, 740, 42, 24, Color.white, true);
            trainingPages = Place(trainingCard, new ScrollView(ScrollViewMode.Vertical), 324, 180, 740, 461);
            trainingPages.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            trainingInstructions = new Label();
            Normalize(trainingInstructions);
            trainingInstructions.style.whiteSpace = WhiteSpace.Normal;
            trainingInstructions.style.color = Color.white;
            trainingInstructions.style.paddingRight = 14;
            TrackText(trainingInstructions, 17);
            trainingPages.Add(trainingInstructions);

            trainingPractice = AddButton(trainingCard, "", 324, 664, 365, 43, StartTrainingTopic, 15);
            trainingClose = AddButton(trainingCard, "MAIN MENU", 844, 664, 220, 43, CloseTrainingGuide, 15);
            SetVisible(trainingCard, false);
        }

        private void ShowTrainingGuide()
        {
            trainingFromScope = simulation != null && overlay.style.display.value == DisplayStyle.None;
            trainingClose.text = trainingFromScope ? "RETURN TO SCOPE" : "MAIN MENU";
            ShowOverlayCard(trainingCard);
            SelectTrainingTopic(trainingTopic);
            trainingTopics[trainingTopic].Focus();
        }

        private void CloseTrainingGuide()
        {
            if (trainingFromScope)
            {
                SetVisible(trainingCard, false);
                SetVisible(overlay, false);
                canvas.Focus();
            }
            else ShowStart();
        }

        private void SelectTrainingTopic(int index)
        {
            trainingTopic = index;
            var topic = TrainingTopics[index];
            for (int i = 0; i < trainingTopics.Length; i++) trainingTopics[i].EnableInClassList("selected", i == index);
            trainingTitle.text = topic.Title;
            trainingInstructions.text = topic.Instructions;
            trainingPages.scrollOffset = Vector2.zero;
            trainingPractice.text = topic.Button;
            SetVisible(trainingPractice, !trainingFromScope);
        }

        private void StartTrainingTopic() => TrainingTopics[trainingTopic].Launch(this);

        private void StartTrainingExercise(TrainingExercise exercise) =>
            StartRun(TrainingExercises.Create(exercise), null, null, exercise: exercise);

        private string FirstSoloGuidance(Aircraft flight)
        {
            if (flight?.IsActive != true)
                return "Choose an active aircraft from the top of the flight strips. Start with whichever is closest to the runway.";
            if (flight.Status == FlightStatus.Approach)
                return $"{flight.Callsign} is flying final. Select the other arrival and check how far it is from HARBX.";
            if (flight.Status == FlightStatus.GoAround || simulation.ActiveRunway != RunwayEnd.Runway18)
                return "Follow the selected route and resequence the aircraft, or use Restart to try the original setup again.";
            double distance = RunwayEnd.Runway18.DistanceToThreshold(flight.Position);
            if (distance > ApproachFix.OuterGateNm)
                return $"{flight.Callsign} is {distance:0.0} NM out. Resume and watch it cross HARBX at 12 NM. You can pause to issue the clearance.";
            if (distance < ApproachFix.InnerGateNm)
                return "This aircraft has passed the approach gate. Use Restart for another try, or vector back north and set up another approach.";
            return $"{flight.Callsign} is between HARBX and INLET. If it is still lined up and on speed, use Clear Approach. Read the feedback after the clearance.";
        }

        private void ReturnToTraining(int? topic = null)
        {
            ShowStart();
            trainingTopic = topic ?? trainingTopic;
            ShowTrainingGuide();
        }

        private static readonly (string Title, string Button, Action<RadarController> Launch, string Instructions)[] TrainingTopics =
        {
            ("First Arrival", "START GUIDED LESSON", game => game.Begin(true),
                "Select GULF21 by clicking its radar target or flight strip. The connected tag names the aircraft. Active strips stay at the top. Completed flights move below them and remain in the debrief.\n\n" +
                "Use the clearance fields to assign heading in degrees, altitude in feet, and airspeed in knots. Only edited values are sent. Click × to reset one field. Current shows what the aircraft is doing and Assigned shows what it is working toward. Wind can make heading and airspeed differ from track and ground speed over the map.\n\n" +
                "Keep aircraft at least 3 NM apart horizontally or 1,000 ft apart vertically. Choose a named fix on the radar or in Direct To. The selected aircraft's planned route appears. Clear Approach when it is lined up inside the capture gate, at the right altitude and speed. The aircraft flies final and lands automatically.\n\n" +
                "Scroll to zoom, right-drag to pan, and use Center Map or Home to reset. P pauses, N selects the next active aircraft, V focuses the vector fields, Ctrl+Enter sends the vector, and A clears approach. Press F11 for fullscreen. Open Help to return to this guide during any shift."),

            ("First Solo", "START FIRST SOLO", game => game.StartTrainingExercise(TrainingExercise.FirstSolo),
                "Land GULF21 and BAY42. Both arrivals are already lined up with runway 18 and flying the same speed. The second starts far enough behind the first for a landing gap. Approach handles both aircraft throughout this exercise.\n\n" +
                "Select GULF21 and press Resume. Wait until it passes HARBX, the outer mark at 12 NM. Pause if you need time to read. Click Clear Approach before it reaches INLET at 4 NM. Resume and let the aircraft fly final automatically.\n\n" +
                "Select BAY42 and do the same as it passes HARBX. The runway can still have an arrival on final when you clear the next one if the projected touchdowns are spaced far enough apart. Use the runway status and read the feedback if a clearance is rejected.\n\n" +
                "Success is two landings and no separation breaches. Restart gives you the same traffic for another try. After the debrief, continue to Holds & Departures to learn how to share the runway with a departure."),

            ("Holds & Departures", "OPEN OPERATIONS TRAINING", game => game.ShowOperationsMenu(),
                "Select Guided Lesson. Use Hold FT and ANCHR to send BAY42 into its published hold. In regular play you can also use BUOYS and change a hold altitude. The strip shows when the plane is established. The selected route shows the circuit. Release leaves the hold on the aircraft's current heading, ready for a vector or Direct To.\n\n" +
                "Clear LEAD21 to land. Occupied means the runway is still in use. Spacing protects the next touchdown and can leave a takeoff gap once the runway vacates. Clear CAPE12 in that gap. Departure performance determines the roll and climb. After the initial climb, vector if needed or choose Resume Exit Route.\n\n" +
                "Release BAY42 and follow the wind-corrected vectors back toward the runway. At SOUTH OUT, Offer to Departure once CAPE12 is within 3 NM, at or above 4,000 ft, and on course. O? means pending. O+ means accepted. The handoff earns points. With Departure combined into Approach, use Hand Off instead.\n\n" +
                "Use Replay Without Prompts in the debrief to fly the same traffic with the regular controls."),

            ("Scope Display & Filters", "OPEN RADAR EXERCISE", game => game.StartTrainingExercise(TrainingExercise.TrackData),
                "Select one aircraft, then another. Their leader lines and tags stay anchored. The selected aircraft expands if Approach owns it. A limited tag identifies a track another controller owns or a track no one owns. Read the altitude in hundreds of feet and use the trend mark to see a climb or descent.\n\n" +
                "Open Scope Filters. Try a lower altitude limit of 8,000 ft, Arrivals Only, and a two-digit Beacon Code Bank from a visible track. Filters combine. The selected track and both aircraft in a separation alert stay visible. Use the strips to select hidden traffic. Toggle an available map layer, then Reset Filters.\n\n" +
                "Open Display and adjust the leader direction and length, trail count and spacing, projection length, and map brightness. The projection follows current ground track. The assigned route is a separate line. Try Light precipitation and then Off. Save a profile under a new name, change a setting, then Load the profile. Default restores the standard display.\n\n" +
                "With GULF21 selected, open Quick Look with Q and inspect another aircraft. Close Quick Look with Q or Esc, then hover over another target for the Dwell readout. Both inspections leave your clearance selection in place."),

            ("Plans, Squawk & IDENT", "OPEN FLIGHT DATA EXERCISE", game => game.StartTrainingExercise(TrainingExercise.TrackData),
                "Select BAY315. Its circle, 1200 code, and Unmatched readout indicate an unfiled flight. Acquire Track and open File Plan. Enter KORG as origin, KBAY as destination, DCT HARBX as route, and 5000 as requested altitude. Click File Plan at the bottom to submit. A filed route records intent. Use the clearance panel to change the aircraft's path.\n\n" +
                "Resume for at least two simulation seconds to see the assigned code return and the target become a matched square. Pause and amend the route. Add a special condition, such as Radio failure or MEDEVAC, and click Save Amendment. The blue tick flags the condition. Select or Quick Look at the flight to read it. Edit again to clear the condition.\n\n" +
                "Enter an available four-digit code using digits 0–7, such as 0456, then click Squawk. Codes ending in 00 are reserved. Resume for the simulated reply and compare the assigned and observed codes. Select IDENT to show cyan ticks for 15 simulation seconds. Select another flight and watch the ticks stay with BAY315.\n\n" +
                "Select a track still owned by another controller. Use View Plan to inspect its plan. Approach must own a track to amend its plan or issue clearances."),

            ("Controller Coordination", "OPEN COORDINATION EXERCISE", game => game.StartTrainingExercise(TrainingExercise.TrackData),
                "Select LONE42 with I? and choose Accept ADJ. I+ confirms Approach took ownership. The full tag and clearances become available. COAST7 has an inbound offer from Departure. Accept DEP to take it.\n\n" +
                "Select GULF21 and choose Point Out. Resume for five simulation seconds. P? changes to P+ when Adjacent acknowledges. APP remains on the tag and Approach keeps control. Click Terminate Track to see a limited UN tag while the aircraft continues flying. Acquire Track to regain control.\n\n" +
                "On an Approach-owned arrival still on vectors, try Offer to ADJ, then Cancel Handoff while O? is pending. For a Tower handoff, clear GULF21 for approach while it is inside the runway 18 gate, then choose Offer to TWR. Resume and watch O? change to O+. A missed approach can return as a Tower inbound offer.\n\n" +
                "In Options → Controller Positions, choose which positions are staffed separately at each facility. Combining Adjacent removes point-outs, combining Tower keeps final arrivals with Approach, and combining Departure gives you direct Hand Off at the gate. Changes apply to new shifts. This exercise starts with all positions staffed."),

            ("Alerts & Separation", "OPEN ALERT PRACTICE", game => game.ShowAlertPracticeMenu(),
                "Use the four practice exercises. WARN predicts a loss within the look-ahead. SEP marks an actual breach and can cost points. LA means the aircraft is below its altitude floor. TER means it is too close to terrain now or on its projected path. ARV means it is lined up with the wrong runway.\n\n" +
                "Select the alerted track and click ACK ALERTS. A traffic alert acknowledges both aircraft. A check mark appears and the alert stays visible while its cause remains. Breaches and unacknowledged alerts stand out. An escalation or a new alert needs acknowledgment again.\n\n" +
                "Follow each exercise's prompt. Vector traffic apart for WARN, climb for LA or TER, and turn away from the wrong final for ARV. Resume and watch the alert clear. Use Replay Exercise to try again.\n\n" +
                "In a regular shift, Options → Separation Warning Look-ahead changes the warning horizon. Turning predictive warnings off leaves actual breaches visible."),

            ("Wake & Landing Spacing", "OPEN SPACING EXERCISE", game => game.StartTrainingExercise(TrainingExercise.WakeSpacing),
                "Select BAY42 behind LEAD21. The blue ruler shows the current in-trail gap and the target behind the leader. At the bottom of the scope compare the current gap, the projected gap when LEAD21 lands, and the estimated touchdown interval. Both aircraft must be aligned, visible, and reporting live.\n\n" +
                "LEAD21 is Heavy and BAY42 is Light. Read the performance profile on the strip. Heavier aircraft turn and change speed more slowly, and a light aircraft behind a heavy one can need extra spacing. Try a vector for BAY42 of 180° / 3450 ft / 140 kt. Watch the projected gap grow while paused and the current gap change after resuming.\n\n" +
                "Wake targets are advisory. Clearance still checks runway occupancy, projected touchdown time, and the landing interval. Use speed, vectors, or a hold early enough to keep the next arrival from catching the leader."),

            ("Runway Closure", "OPEN CLOSURE EXERCISE", game => game.StartTrainingExercise(TrainingExercise.RunwayClosure),
                "Select CAPE12 at hold short. Resume to 00:15 and pause once the runway shows a red X. Both runway directions are closed. Clear Takeoff, Clear Approach, and Switch Runway are blocked while the closure is active. Read the reopening countdown beside the blocked action.\n\n" +
                "Use vectors or a hold to keep arrivals away from the threshold if their touchdown would overlap the closure. An approved final may continue if its reserved landing is after reopening. A missed approach frees the runway slot.\n\n" +
                "Resume until 01:00. The closure message clears on reopening. Check for occupancy, spacing, or an approaching arrival before issuing the next clearance. In Bay Operations setup, turn on Runway Closure and enter its start and duration in whole seconds to practice with traffic."),

            ("Runway Change", "OPEN RUNWAY CHANGE EXERCISE", game => game.StartTrainingExercise(TrainingExercise.RunwayChange),
                "While paused, select GULF21 and click Clear Approach. Select Go Around to send it onto the published missed approach. Look for GA on the tag and strip and the purple BAYMS → SHELF → RELAY route. Restart and clear GULF21 again. This time switch to runway 36 while GULF21 is on final. It goes around on its original runway's missed route.\n\n" +
                "Runway 36 uses SANDS, TIDAL, and JETTY from the south. Select BAY42 and clear it on the new final if its approach is stable and the runway interval allows. Vector GULF21 early if there is room to resequence it, or let it finish the missed route and bring it back from the south.\n\n" +
                "An unstable aircraft can go around automatically. The runway must be unoccupied and departures must clear the initial climb before you can switch ends. A switch keeps the physical runway's spacing timer."),

            ("Parallel & Crossing", "OPEN APPROACH MONITORING", game => game.ShowApproachMonitoringMenu(),
                "Choose Parallel for Twin Bay. Each aircraft has an assigned runway, 18L or 18R. DRIFT predicts entry into the protected center zone. ZONE indicates an actual crossing. Select the marked arrival, correct it toward its assigned final, and clear each approach once aligned. Each parallel runway keeps its own occupancy and landing intervals.\n\n" +
                "Choose Converging for Cape Junction. XING marks two arrivals expected at the shared intersection too close together. Select either aircraft to see the other callsign and estimated gap. Slow, vector, or hold one arrival to stagger the touchdowns. Runways 18 and 23 share crossing protection.\n\n" +
                "Use Scope Filters to see which map layers each facility provides. Restart restores the same traffic for another attempt."),

            ("Sensors & Outages", "OPEN DEGRADED-MODE PRACTICE", game => game.ShowDegradedPracticeMenu(),
                "Source cycles Fused, Radar, and ADS-B. Fused uses the newest live report available. R or A can identify a fallback report. Read the selected report's source and age below the scope. Open Status to see sensor intervals, coverage, counts, staffed positions, and runway availability.\n\n" +
                "In Radar Outage, select RAD21, switch to Fused, and compare it with the ADS-B-equipped LINK42. In Dual Outage, watch RAD21 coast along its last reported velocity. C becomes L when the estimate expires and the last known position remains.\n\n" +
                "Use Status → Restore Now to bring radar back, then restore ADS-B when the exercise asks. Resume in Fused and confirm both tracks are live. Try adjusting the update intervals or creating a timed outage in Status during a regular shift. An outage also ends when its timer reaches zero."),

            ("Shifts, Debrief & Replay", "OPEN SCHEDULED SHIFT SETUP", game => game.ShowScheduledSetup(),
                "After First Solo, try North Feeder on Relaxed, then Harbor Flow, Busy Bay, or Bay Operations. Difficulty changes spacing and advance notice. A seed reproduces starting traffic with the same scenario and settings. Notice when a flight is inbound or holding outside the sector. Select it when it checks in and review its strip.\n\n" +
                "Land arrivals and hand departures off to earn points. Sector exits and actual separation losses cost points. Read the debrief totals, then find individual check-in times, go-arounds, and breaches in the per-aircraft rows. Scheduled shifts autosave locally. Return to the same scenario and difficulty and use Resume Shift. Replay Seed starts the same traffic over.\n\n" +
                "During a shift or from the debrief, use Save Replay to keep its reports, display changes, and controller actions. Saving replaces the last local recording. Use Main Menu → Session Replay, press Play, or pause and move the time slider before clicking Seek. Use Time to change playback speed. This is playback. Use Replay Seed or Restart to fly again.\n\n" +
                "Options also saves text size, volume, and look-ahead. Turn on Windows Radio Readbacks to hear accepted clearances, or mute effects for silent play.")
        };
    }
}
