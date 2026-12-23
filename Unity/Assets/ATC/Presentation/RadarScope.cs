using System;
using System.Collections.Generic;
using System.Linq;
using ATC.Core;
using Position = ATC.Core.Position;
using UnityEngine;
using UnityEngine.UIElements;

namespace ATC.Presentation
{
    internal sealed partial class RadarScope : VisualElement
    {
        internal static readonly (FlightPlanCondition Flag, string Label, string Caption)[] SpecialConditions =
        {
            (FlightPlanCondition.Emergency, "Emergency", "EMERGENCY"),
            (FlightPlanCondition.RadioFailure, "Radio failure", "RADIO FAILURE"),
            (FlightPlanCondition.Medevac, "MEDEVAC", "MEDEVAC"),
            (FlightPlanCondition.SearchAndRescue, "Search and rescue", "SAR")
        };

        internal static string SpecialConditionCaption(FlightPlanCondition conditions) =>
            string.Join(" · ", SpecialConditions.Where(entry => (conditions & entry.Flag) != 0).Select(entry => entry.Caption));

        private static readonly Color ScopeBackground = new Color(0.027f, 0.066f, 0.077f);
        internal static readonly Color LowAltitudeColor = new Color(0.86f, 0.67f, 1f);
        internal static readonly Color RunwayVerificationColor = new Color(0.96f, 0.97f, 1f);
        private readonly Color cyan = new Color(0.35f, 0.91f, 0.85f);
        private readonly Color muted = new Color(0.48f, 0.64f, 0.69f);
        private readonly Color amber = new Color(1f, 0.73f, 0.34f);
        private readonly Color yellow = new Color(1f, 0.90f, 0.36f);
        private readonly Color red = new Color(1f, 0.35f, 0.40f);
        private readonly Color runwayClear = new Color(0.50f, 0.87f, 0.63f);
        private readonly Color missedRoute = new Color(0.82f, 0.66f, 1f);
        private readonly Color outboundRoute = new Color(0.53f, 0.80f, 1f);
        private readonly Color holdRoute = new Color(0.38f, 0.86f, 0.68f);
        private readonly Color grid = new Color(0.14f, 0.30f, 0.31f);
        private readonly Color graduation = new Color(0.33f, 0.59f, 0.58f);
        private readonly Color coastLine = new Color(0.27f, 0.45f, 0.45f, 0.54f);
        private readonly Color airportLine = new Color(0.34f, 0.53f, 0.52f, 0.68f);
        private readonly Color airfieldEdge = new Color(0.26f, 0.43f, 0.43f, 0.53f);
        private readonly Color airfieldFill = new Color(0.14f, 0.27f, 0.28f, 0.55f);
        private readonly List<(Aircraft Flight, Vector2 Point, Rect Tag, Vector2 Leader)> scopeTargets
            = new List<(Aircraft, Vector2, Rect, Vector2)>();
        private readonly List<AlertDisplayPriority> targetPriorities = new List<AlertDisplayPriority>();
        private readonly List<int> newTags = new List<int>();
        private readonly List<Rect> tagObstacles = new List<Rect>(80);
        private readonly List<Rect> fixCaptions = new List<Rect>(16);
        private readonly List<Rect> runwayVerificationMarkers = new List<Rect>();
        private readonly Dictionary<Aircraft, (Vector2 Offset, Vector2 Size)> tagOffsets = new();
        private readonly List<Aircraft> visibleFlights = new List<Aircraft>();
        private SurveillanceMode surveillanceMode;
        private static readonly Rect ScopeBounds = new Rect(24, 116, 850, 740);
        private static readonly Rect LeftHud = new Rect(0, 0, 250, 79);
        private static readonly Rect RightHud = new Rect(620, 0, 230, 79);
        private static readonly Vector2 HomeCenter = new Vector2(425, 357);
        private static readonly Position RunwayThreshold = new Position(0, 0);
        private const float DetailZoom = 1.45f;
        private const int RangeRingNm = 30;
        private const float BasePixelsPerNm = 10.2f;
        private float TagWidth => 132 * textScale;
        private float TagHeight => 56 * textScale;
        private Vector2 BlockSize(Aircraft flight) =>
            (flight.OwnedByApproach ? new Vector2(116, 54) : new Vector2(100, 38)) * textScale;
        private float PixelsPerNm => BasePixelsPerNm * zoom;
        private Vector2 ScopeCenter => HomeCenter + pan;
        private readonly List<Vertex> vertices = new List<Vertex>(2400);
        private readonly List<ushort> indices = new List<ushort>(3600);
        private readonly List<Label> labels = new List<Label>();
        private readonly List<Aircraft> hits = new List<Aircraft>(4);
        private readonly Action<Aircraft> select;
        private readonly Action<ApproachFix> direct;
        private Action<Aircraft> inspect;
        private Aircraft inspected;
        private Simulation simulation;
        private string selected;
        private long renderedRevision;
        private bool viewDirty = true;
        private bool filtersDirty;
        private int? altitudeFloor, altitudeCeiling;
        private ScopeTraffic trafficFilter;
        private ulong beaconBanks;
        private ScopeLayer layers = ScopeLayer.All;
        private ScopeDisplaySettings display = ScopeDisplaySettings.Default;
        private Vector2 preferredLeaderDirection;
        private float mapOpacity = 1;
        private int radarTargetCount;
        private float zoom = 1, textScale = 1;
        private Vector2 pan, pointer = new Vector2(-1, -1), dragStart;
        private Vector2 layoutPan;
        private float layoutZoom;
        private int firstTargetObstacle;
        private Rect selectedTagBounds;
        private int dragPointer = -1, labelCount;
        public long TargetLayoutRevision { get; private set; }
        internal (int Live, int Coasting, int LastKnown) VisibleTrackCounts { get; private set; }
        internal float ViewZoom => zoom;
        internal Vector2 ViewPan => pan;
        private enum TextKind { Heading, Data, TagTitle, TagMarker, AlertMarker, Map, Bearing }
        private enum AlertDisplayPriority { Normal, Acknowledged, Unacknowledged, AcknowledgedBreach, UnacknowledgedBreach }
        private const TextKind headingStyle = TextKind.Heading, tagData = TextKind.Data,
            tagTitle = TextKind.TagTitle, mapLabel = TextKind.Map, bearingStyle = TextKind.Bearing;


        public RadarScope(Action<Aircraft> select, Action<ApproachFix> direct)
        {
            this.select = select;
            this.direct = direct;
            style.overflow = Overflow.Hidden;
            style.backgroundColor = ScopeBackground;
            generateVisualContent += DrawMesh;
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCaptureOutEvent>(_ => dragPointer = -1);
            RegisterCallback<PointerLeaveEvent>(_ => SetPointer(new Vector2(-1, -1)));
            RegisterCallback<WheelEvent>(OnWheel);
        }

        public void ResetView()
        {
            pan = Vector2.zero;
            zoom = 1;
            layoutZoom = 0;
            tagOffsets.Clear();
            viewDirty = true;
        }

        internal void SetRecordedView(float recordedZoom, Vector2 recordedPan)
        {
            if (zoom == recordedZoom && pan.Equals(recordedPan)) return;
            zoom = Mathf.Clamp(recordedZoom, 0.72f, 2.5f);
            pan = recordedPan;
            ClampPan();
            viewDirty = true;
        }

        public void PanBy(Vector2 delta)
        {
            pan += delta;
            ClampPan();
            viewDirty = true;
        }

        public void SetFilters(int? floor, int? ceiling, ScopeTraffic traffic, ulong banks, ScopeLayer visibleLayers)
        {
            if (altitudeFloor == floor && altitudeCeiling == ceiling && trafficFilter == traffic &&
                beaconBanks == banks && layers == visibleLayers) return;
            altitudeFloor = floor;
            altitudeCeiling = ceiling;
            trafficFilter = traffic;
            beaconBanks = banks;
            layers = visibleLayers;
            filtersDirty = viewDirty = true;
        }

        public void SetDisplay(ScopeDisplaySettings settings)
        {
            if (display.LeaderLength != settings.LeaderLength || display.LeaderDirection != settings.LeaderDirection)
            {
                tagOffsets.Clear();
                filtersDirty = true;
                float angle = ((int)settings.LeaderDirection - 1) * 45f * Mathf.Deg2Rad;
                preferredLeaderDirection = settings.LeaderDirection == LeaderDirection.Auto
                    ? Vector2.zero : new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));
            }
            filtersDirty |= (display.RingsBrightness == 0) != (settings.RingsBrightness == 0) ||
                (display.CoastlineBrightness == 0) != (settings.CoastlineBrightness == 0) ||
                (display.AirportBrightness == 0) != (settings.AirportBrightness == 0) ||
                (display.FixesBrightness == 0) != (settings.FixesBrightness == 0) ||
                (display.GatesBrightness == 0) != (settings.GatesBrightness == 0);
            display = settings;
            viewDirty = true;
        }

        public void SetSurveillanceMode(SurveillanceMode mode)
        {
            if (surveillanceMode == mode) return;
            surveillanceMode = mode;
            filtersDirty = viewDirty = true;
        }

        private bool RetainTrack(Aircraft flight) => simulation.GetSeparationStatus(flight) != SeparationStatus.Clear ||
            simulation.GetApproachMonitorAlert(flight).HasValue ||
            simulation.GetRunwayVerificationAlert(flight).HasValue ||
            simulation.GetTerrainAlert(flight).HasValue || simulation.GetLowAltitudeAlertFloor(flight).HasValue || flight.TrackTerminated ||
            flight.Handoff != TrackHandoff.None || flight.PointOut != TrackPointOut.None;

        private SurveillanceTrack? DisplayTrack(Aircraft flight) => flight?.IsActive == true
            ? simulation.GetSurveillanceTrack(flight, surveillanceMode, flight.Callsign == selected || RetainTrack(flight))
            : null;

        private bool UsesFallback(SurveillanceReport report) => surveillanceMode switch
        {
            SurveillanceMode.Radar => report.Source != SurveillanceSource.Radar,
            SurveillanceMode.Adsb => report.Source != SurveillanceSource.Adsb,
            _ => false
        };

        private bool TrafficFilterActive => altitudeFloor.HasValue || altitudeCeiling.HasValue ||
            trafficFilter != ScopeTraffic.All || beaconBanks != 0;
        private bool LayerOn(ScopeLayer layer) =>
            (simulation.Profile.Map.Layers & layers & layer) != 0 && display.Brightness(layer) > 0;
        private float LeaderGapAdjustment => display.LeaderLength == 0 ? -5 : display.LeaderLength == 2 ? 22 : 0;

        public void SetQuickLook(Action<Aircraft> inspection) => inspect = inspection;

        public void SetInspectedAircraft(Aircraft flight)
        {
            if (inspected == flight) return;
            inspected = flight;
            viewDirty = true;
        }

        public void CopyVisibleAircraft(List<Aircraft> flights)
        {
            flights.Clear();
            foreach (var target in scopeTargets) flights.Add(target.Flight);
        }

        public Aircraft AircraftUnderPointer() => dragPointer < 0 ? InspectionTarget(pointer) : null;

        private Aircraft InspectionTarget(Vector2 point)
        {
            if (point.x < 0 || point.x >= ScopeBounds.width || point.y < 0 || point.y >= 701) return null;
            Aircraft nearest = null;
            float distance = 12 * 12;
            foreach (var target in scopeTargets)
            {
                float candidate = (target.Point - point).sqrMagnitude;
                if (candidate >= distance) continue;
                distance = candidate;
                nearest = target.Flight;
            }
            if (nearest != null) return nearest;

            Aircraft tag = null;
            int priority = -1;
            foreach (var target in scopeTargets)
            {
                bool isSelected = target.Flight.Callsign == selected;
                Rect bounds = isSelected ? selectedTagBounds : target.Tag;
                if (!bounds.Contains(point)) continue;
                int candidate = 2 * (int)DisplayPriority(target.Flight) + (isSelected ? 1 : 0);
                if (candidate <= priority) continue;
                priority = candidate;
                tag = target.Flight;
            }
            return tag;
        }

        public void Refresh(Simulation model, Aircraft selection, float scale)
        {
            string callsign = selection?.Callsign;
            if (!viewDirty && simulation == model && renderedRevision == model.StateRevision &&
                selected == callsign && textScale == scale) return;

            bool selectionChangesVisibility = callsign != selected &&
                (TrafficFilterActive || surveillanceMode == SurveillanceMode.Adsb ||
                 !model.GetSurveillanceStatus(SurveillanceSource.Radar).Online ||
                 !model.GetSurveillanceStatus(SurveillanceSource.Adsb).Online || selection?.Status == FlightStatus.HoldingShort ||
                 simulation?.Find(selected)?.Status == FlightStatus.HoldingShort);
            bool relayout = filtersDirty || selectionChangesVisibility || simulation != model ||
                renderedRevision != model.StateRevision || layoutZoom != zoom || layoutPan != pan || textScale != scale;
            simulation = model;
            renderedRevision = model.StateRevision;
            selected = callsign;
            viewDirty = false;
            if (textScale != scale)
            {
                textScale = scale;
                tagOffsets.Clear();
            }
            vertices.Clear();
            indices.Clear();
            labelCount = 0;
            if (relayout)
            {
                LayoutTargets();
                TargetLayoutRevision++;
                filtersDirty = false;
                layoutZoom = zoom;
                layoutPan = pan;
            }
            selectedTagBounds = default;
            foreach (var target in scopeTargets)
            {
                if (target.Flight.Callsign != selected) continue;
                selectedTagBounds = target.Flight.OwnedByApproach ? ExpandTag(target.Flight, target.Tag, target.Leader) :
                    target.Tag;
                break;
            }
            mapOpacity = 1;
            fixCaptions.Clear();
            DrawPrecipitation();
            DrawTerrainContours();
            bool reciprocal = simulation.Profile.AllowsRunwayChanges;
            if (LayerOn(ScopeLayer.Coastline))
            {
                mapOpacity = display.CoastlineBrightness / 100f;
                foreach (var shoreline in simulation.Profile.Map.Shorelines) DrawMapPath(shoreline, coastLine);
            }
            if (LayerOn(ScopeLayer.AirportDetail))
            {
                mapOpacity = display.AirportBrightness / 100f;
                DrawAirportDetail();
            }
            if (LayerOn(ScopeLayer.RangeRings))
            {
                mapOpacity = display.RingsBrightness / 100f;
                DrawRangeScale();
            }
            mapOpacity = 1;
            DrawSectorBoundary();
            if (reciprocal) DrawRunway();
            else DrawMonitoringRunways();
            if (LayerOn(ScopeLayer.ApproachFixes))
            {
                mapOpacity = display.FixesBrightness / 100f;
                if (reciprocal) DrawApproachReferences(simulation.ActiveRunway, selection);
                else foreach (RunwayEnd runway in simulation.FacilityRunways) DrawApproachReferences(runway, selection);
                foreach (HoldingPattern hold in simulation.Profile.Map.Holds)
                {
                    Vector2 fixPoint = Map(hold.Fix);
                    DrawFixSymbol(fixPoint, graduation);
                    DrawFixCaption(fixPoint, hold.Name + " HOLD", muted, selection);
                }
            }
            if (LayerOn(ScopeLayer.ExitGates))
            {
                mapOpacity = display.GatesBrightness / 100f;
                DrawExitGates(selection);
            }
            mapOpacity = 1;
            DrawEntryNotice();
            double firstWarning = double.PositiveInfinity;
            foreach (SeparationWarning warning in simulation.Warnings)
            {
                DrawWarningLink(warning);
                firstWarning = Math.Min(firstWarning, warning.SecondsToLoss);
            }
            foreach (Conflict conflict in simulation.Conflicts)
                DrawBreachLink(conflict);
            if (display.HistoryPoints > 0)
                foreach (var target in scopeTargets) DrawTrack(target.Flight);
            DrawSelectedRoute();
            ArrivalSpacing? arrivalSpacing = VisibleArrivalSpacing(selection);
            if (arrivalSpacing.HasValue) DrawArrivalSpacingRuler(arrivalSpacing.Value);
            DrawPrioritizedTargets();
            DrawScopeStatus(firstWarning, arrivalSpacing);
            for (int i = labelCount; i < labels.Count; i++) labels[i].style.display = DisplayStyle.None;
            MarkDirtyRepaint();
        }

        private void OnPointerDown(PointerDownEvent input)
        {
            Vector2 point = this.WorldToLocal((Vector2)input.position);
            SetPointer(point);
            if (point.y >= 701) return;
            if (input.button == 1 || input.button == 2)
            {
                dragPointer = input.pointerId;
                dragStart = point;
                this.CapturePointer(input.pointerId);
                input.StopPropagation();
                return;
            }
            if (input.button != 0 || simulation == null) return;
            if (inspect != null)
            {
                Aircraft target = InspectionTarget(point);
                if (target != null) inspect(target);
                input.StopPropagation();
                return;
            }
            hits.Clear();
            foreach (var target in scopeTargets)
                if ((point - target.Point).sqrMagnitude < 12 * 12) hits.Add(target.Flight);
            Aircraft selectedFlight = simulation.Find(selected);
            if (hits.Count == 0 && LayerOn(ScopeLayer.ApproachFixes) &&
                selectedFlight?.IsAirborne == true && selectedFlight.OwnedByApproach && selectedFlight.DepartureGate == null)
            {
                RunwayEnd runway = simulation.ArrivalRunway(selectedFlight);
                foreach (ApproachFix fix in simulation.Profile.ArrivalFixes(runway))
                {
                    if (!ApproachFixContains(fix, runway, selectedFlight, point)) continue;
                    direct(fix);
                    input.StopPropagation();
                    return;
                }
            }
            bool hitTags = hits.Count == 0;
            if (hitTags)
                foreach (var target in scopeTargets)
                    if ((target.Flight.Callsign == selected ? selectedTagBounds : target.Tag).Contains(point))
                        hits.Add(target.Flight);
            if (hits.Count == 0) return;
            int index = hits.FindIndex(flight => flight.Callsign == selected);
            select(hitTags && index < 0 && hits.Count > 1 ? InspectionTarget(point) : hits[(index + 1) % hits.Count]);
            input.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent input)
        {
            SetPointer(this.WorldToLocal((Vector2)input.position));
            if (dragPointer != input.pointerId) return;
            PanBy(pointer - dragStart);
            dragStart = pointer;
            input.StopPropagation();
        }

        private void SetPointer(Vector2 point)
        {
            if (pointer == point) return;
            pointer = point;
            viewDirty = true;
        }

        private void OnPointerUp(PointerUpEvent input)
        {
            if (dragPointer != input.pointerId) return;
            this.ReleasePointer(input.pointerId);
            dragPointer = -1;
        }

        private void OnWheel(WheelEvent input)
        {
            Vector2 point = this.WorldToLocal(input.mousePosition);
            if (point.y >= 701) return;
            float next = Mathf.Clamp(zoom * Mathf.Pow(1.12f, -input.delta.y / 3), 0.72f, 2.5f);
            pan += (point - ScopeCenter) * (1 - next / zoom);
            zoom = next;
            ClampPan();
            viewDirty = true;
            input.StopPropagation();
        }

        private void ClampPan()
        {
            float limit = RangeRingNm * PixelsPerNm;
            pan.x = Mathf.Clamp(pan.x, -limit, limit);
            pan.y = Mathf.Clamp(pan.y, -limit, limit);
        }

        private void DrawRangeScale()
        {
            float radius = RangeRingNm * PixelsPerNm;
            Line(BearingPoint(0, radius), BearingPoint(180, radius), grid);
            Line(BearingPoint(90, radius), BearingPoint(270, radius), grid);
            for (int range = 10; range <= RangeRingNm; range += 10)
            {
                float ringRadius = range * PixelsPerNm;
                Circle(ScopeCenter, ringRadius, range == RangeRingNm ? graduation : grid);
                Vector2 marker = BearingPoint(225, ringRadius - 13);
                Text(marker.x - 27, marker.y - 10, 54, 20, $"{range} NM", bearingStyle, muted);
            }
            for (int bearing = 0; bearing < 360; bearing += 5)
            {
                bool labeled = bearing % 30 == 0;
                float length = labeled ? 12 : bearing % 10 == 0 ? 8 : 4;
                Line(BearingPoint(bearing, radius), BearingPoint(bearing, radius + length),
                    labeled ? graduation : grid, labeled ? 1.5f : 1f);
                if (!labeled) continue;
                string cardinal = bearing switch { 0 => " N", 90 => " E", 180 => " S", 270 => " W", _ => "" };
                Rect label = BearingLabel(bearing);
                Text(label.x, label.y, label.width, label.height,
                    $"{bearing:000}°{cardinal}", bearingStyle, cardinal.Length > 0 ? cyan : muted);
            }
        }

        private void DrawSectorBoundary()
        {
            SectorBounds sector = simulation.Profile.Airspace;
            Vector2 northwest = Map(new Position(sector.West, sector.North));
            Vector2 northeast = Map(new Position(sector.East, sector.North));
            Vector2 southeast = Map(new Position(sector.East, sector.South));
            Vector2 southwest = Map(new Position(sector.West, sector.South));
            Color boundary = new Color(graduation.r, graduation.g, graduation.b, 0.55f);
            Line(northwest, northeast, boundary);
            Line(northeast, southeast, boundary);
            Line(southeast, southwest, boundary);
            Line(southwest, northwest, boundary);
        }

        private void DrawApproachReferences(RunwayEnd runway, Aircraft flight)
        {
            float halfWidth = (float)ApproachFix.GateHalfWidthNm;
            double firstDistance = runway == RunwayEnd.Runway36 ? ApproachFix.InnerGateNm : ApproachFix.OuterGateNm;
            double secondDistance = runway == RunwayEnd.Runway36 ? ApproachFix.OuterGateNm : ApproachFix.InnerGateNm;
            Quad(Map(runway.AtDistance(firstDistance, -halfWidth)), Map(runway.AtDistance(firstDistance, halfWidth)),
                Map(runway.AtDistance(secondDistance, halfWidth)), Map(runway.AtDistance(secondDistance, -halfWidth)),
                new Color(0.20f, 0.60f, 0.50f, 0.13f));
            bool drawLeft = runway == RunwayEnd.Runway18Right;
            for (int nm = 1; nm <= ApproachFix.OuterGateNm; nm++)
                Line(Map(runway.AtDistance(nm)), Map(runway.AtDistance(nm + 0.45)), graduation);
            foreach (ApproachFix fix in simulation.Profile.ArrivalFixes(runway))
            {
                Vector2 point = Map(fix.Position);
                double miles = Math.Round(runway.DistanceToThreshold(fix.Position));
                if (miles == ApproachFix.InnerGateNm || miles == ApproachFix.OuterGateNm)
                    Line(Map(runway.AtDistance(miles, -halfWidth)), Map(runway.AtDistance(miles, halfWidth)), airportLine);
                bool highlighted = flight != null && flight.IsActive &&
                    flight.DepartureGate == null && simulation.ArrivalRunway(flight) == runway &&
                    (flight.DirectFix == fix || ApproachFixContains(fix, runway, flight, pointer));
                DrawFixSymbol(point, highlighted ? amber : graduation);
                DrawFixCaption(point, ApproachCaption(fix, runway), highlighted ? amber : muted, flight, drawLeft);
            }
        }

        private static string ApproachCaption(ApproachFix fix, RunwayEnd runway) =>
            $"{fix.Name}  {Math.Round(runway.DistanceToThreshold(fix.Position)):0} NM";

        private bool ApproachFixContains(ApproachFix fix, RunwayEnd runway, Aircraft flight, Vector2 pointer)
        {
            Vector2 marker = Map(fix.Position);
            return FixSymbolBounds(marker, 9).Contains(pointer) ||
                FixCaptionBounds(marker, ApproachCaption(fix, runway), flight, runway == RunwayEnd.Runway18Right).Contains(pointer);
        }

        private static Rect FixSymbolBounds(Vector2 point, float radius = 6) =>
            new Rect(point.x - radius, point.y - radius, radius * 2, radius * 2);

        private Rect FixCaptionBounds(Vector2 point, string caption, Aircraft flight, bool left)
        {
            float width = (caption.Length * 7 + 4) * textScale;
            float height = 18 * textScale;
            var bounds = new Rect(left ? point.x - width - 9 : point.x + 19, point.y - 9, width, height);
            if (flight?.Status != FlightStatus.GoAround || !OverlapsMissedFix(bounds, flight)) return bounds;
            var raised = new Rect(bounds.x, bounds.y - height, width, height);
            return MapCaptionAvailable(raised) && !OverlapsMissedFix(raised, flight) ? raised : bounds;
        }

        private bool OverlapsMissedFix(Rect bounds, Aircraft flight)
        {
            IReadOnlyList<ApproachFix> route = flight.AssignedRunway.MissedFixes();
            for (int leg = flight.MissedApproachLeg; leg < route.Count; leg++)
                if (bounds.Overlaps(FixSymbolBounds(Map(route[leg].Position)))) return true;
            return false;
        }

        private void DrawFixCaption(Vector2 point, string caption, Color color, Aircraft flight, bool left = false)
        {
            fixCaptions.Add(FixSymbolBounds(point));
            Rect bounds = FixCaptionBounds(point, caption, flight, left);
            if (!MapCaptionAvailable(bounds)) return;
            fixCaptions.Add(bounds);
            Text(bounds.x, bounds.y, bounds.width, bounds.height, caption, mapLabel, color,
                backplate: flight?.Status == FlightStatus.GoAround);
        }

        private void DrawMissedFixCaption(Vector2 point, string caption, Color color, bool preferLeft)
        {
            float width = (caption.Length * 7 + 4) * textScale;
            float height = 18 * textScale;
            // Try beside the fix first, then above if a nearby fix or tag occupies both sides.
            for (int i = 0; i < 4; i++)
            {
                bool left = i % 2 == 0 ? preferLeft : !preferLeft;
                var bounds = new Rect(left ? point.x - width - 9 : point.x + 10,
                    i < 2 ? point.y + 4 : point.y - height - 5, width, height);
                if (bounds.xMin < 0 || bounds.xMax > ScopeBounds.width || bounds.yMin < 0 ||
                    !MapCaptionAvailable(bounds) || fixCaptions.Exists(other => other.Overlaps(bounds))) continue;
                fixCaptions.Add(bounds);
                Text(bounds.x, bounds.y, bounds.width, bounds.height, caption, mapLabel, color, backplate: true);
                return;
            }
        }

        private void DrawRunway()
        {
            RunwayEnd runway = simulation.ActiveRunway;
            Vector2 threshold = Map(runway.Threshold());
            Color runwayColor = RunwayColor();
            Vector2 north = Map(RunwayThreshold);
            Vector2 south = Map(RunwayEnd.Runway36.Threshold());
            if (zoom < DetailZoom || !LayerOn(ScopeLayer.AirportDetail))
                Line(north, south, runwayColor, 3);
            else
            {
                Vector2 edge = Vector2.right * (0.11f * PixelsPerNm);
                Line(north, south, airfieldFill, 2 * edge.x);
                Line(north - edge, south - edge, airfieldEdge);
                Line(north + edge, south + edge, airfieldEdge);
                Vector2 oppositeThreshold = runway == RunwayEnd.Runway18 ? south : north;
                Line(oppositeThreshold - edge, oppositeThreshold + edge, airfieldEdge);
                for (int i = 1; i <= 3; i++)
                {
                    float along = i * 0.25f;
                    Line(Vector2.Lerp(north, south, along - 0.05f), Vector2.Lerp(north, south, along + 0.05f),
                        runwayColor, 1.25f);
                }
            }
            Line(threshold + Vector2.left * 3, threshold + Vector2.right * 3, runwayColor);
            if (simulation.ActiveRunwayStatus == RunwayStatus.Closed)
            {
                Vector2 center = (north + south) * 0.5f;
                var diagonal = new Vector2(6, 6);
                Line(center - diagonal, center + diagonal, runwayColor, 2);
                diagonal.x = -diagonal.x;
                Line(center - diagonal, center + diagonal, runwayColor, 2);
            }
            Rect caption = FieldCaption();
            Text(caption.x, caption.y, caption.width, caption.height, "BAY FIELD  18/36", mapLabel, muted);
        }

        private Rect FieldCaption()
        {
            Vector2 field = Map(RunwayThreshold);
            return new Rect(field.x + 18, field.y + 2, 124 * textScale, 18 * textScale);
        }

        private void DrawExitGates(Aircraft flight)
        {
            if (simulation.DepartureCount == 0) return;
            foreach (ExitGate gate in simulation.Profile.DepartureGates)
            {
                Vector2 point = Map(gate.Position);
                Color color = flight?.DepartureGate == gate && flight.IsActive ? outboundRoute : muted;
                DrawFixSymbol(point, color);
                Rect label = ExitGateLabel(gate, point);
                Text(label.x, label.y, label.width, label.height, gate.Name, mapLabel, color);
            }
        }

        private static Rect ExitGateLabel(ExitGate gate, Vector2 point) =>
            new Rect(point.x - 29, point.y + (gate.Position.East == 0 ? -23 : 5), 100, 18);

        private void DrawAirportDetail()
        {
            FacilityMap map = simulation.Profile.Map;
            var apron = map.AirportApron;
            if (apron.HasValue)
                MapFootprint(apron.Value.Northwest, apron.Value.Southeast, airfieldFill);
            foreach (var path in map.AirportPaths) DrawMapPath(path.Points, airfieldEdge, path.Width);

            if (zoom < DetailZoom) return;
            foreach (var footprint in map.AirportDetailFootprints)
                MapFootprint(footprint.Northwest, footprint.Southeast, footprint.Accent ? airfieldEdge : airfieldFill);
            foreach (var path in map.AirportDetailPaths) DrawMapPath(path, airfieldEdge);
        }

        private void MapFootprint(Position northwest, Position southeast, Color color)
        {
            Vector2 topLeft = Map(northwest);
            Vector2 bottomRight = Map(southeast);
            Fill(Rect.MinMaxRect(topLeft.x, topLeft.y, bottomRight.x, bottomRight.y), color);
        }

        private void DrawMapPath(IReadOnlyList<Position> path, Color color, float width = 1)
        {
            for (int i = 1; i < path.Count; i++)
                Line(Map(path[i - 1]), Map(path[i]), color, width);
        }

        private void DrawFixSymbol(Vector2 point, Color color, float radius = 4, bool dashed = false, float width = 1)
        {
            Vector2 north = point + Vector2.up * radius;
            Vector2 east = point + Vector2.right * radius;
            Vector2 south = point + Vector2.down * radius;
            Vector2 west = point + Vector2.left * radius;
            DrawEdge(north, east);
            DrawEdge(east, south);
            DrawEdge(south, west);
            DrawEdge(west, north);

            void DrawEdge(Vector2 from, Vector2 to)
            {
                if (dashed) Line(Vector2.Lerp(from, to, 0.24f), Vector2.Lerp(from, to, 0.76f), color, width);
                else Line(from, to, color, width);
            }
        }

        private static Rect FixHitArea(Vector2 point, bool drawLeft = false) =>
            new Rect(point.x - (drawLeft ? 93 : 9), point.y - 10, drawLeft ? 102 : 114, 20);

        private void DrawWarningLink(SeparationWarning warning)
        {
            Aircraft firstFlight = simulation.Find(warning.First), secondFlight = simulation.Find(warning.Second);
            if (!(DisplayTrack(firstFlight) is SurveillanceTrack first) ||
                !(DisplayTrack(secondFlight) is SurveillanceTrack second)) return;
            bool acknowledged = simulation.IsTrafficAlertAcknowledged(firstFlight, secondFlight, SeparationStatus.Warning);
            Color color = acknowledged ? Color.Lerp(ScopeBackground, yellow, 0.65f) : yellow;
            Vector2 from = Map(first.Position);
            Vector2 to = Map(second.Position);
            int dashes = Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(from, to) / 14), 2, 5);
            for (int i = 0; i < dashes; i++)
                Line(Vector2.Lerp(from, to, (i + 0.2f) / dashes),
                    Vector2.Lerp(from, to, (i + 0.75f) / dashes), color, acknowledged ? 1.2f : 1.9f);
        }

        private void DrawBreachLink(Conflict conflict)
        {
            Aircraft firstFlight = simulation.Find(conflict.First), secondFlight = simulation.Find(conflict.Second);
            if (!(DisplayTrack(firstFlight) is SurveillanceTrack first) ||
                !(DisplayTrack(secondFlight) is SurveillanceTrack second)) return;
            bool acknowledged = simulation.IsTrafficAlertAcknowledged(firstFlight, secondFlight, SeparationStatus.Breach);
            Line(Map(first.Position), Map(second.Position), acknowledged ? Color.Lerp(ScopeBackground, red, 0.75f) : red,
                acknowledged ? 1.7f : 2.5f);
        }

        private void DrawScopeStatus(double firstWarning, ArrivalSpacing? arrivalSpacing)
        {
            int approachCount = 0;
            int coastingCount = 0;
            int lastKnownCount = 0;
            bool hasVisibleCondition = false;
            foreach (var target in scopeTargets)
            {
                if (target.Flight.Status == FlightStatus.Approach) approachCount++;
                var state = DisplayTrack(target.Flight).Value.State;
                if (state == SurveillanceTrackState.Coasting) coastingCount++;
                if (state == SurveillanceTrackState.LastKnown) lastKnownCount++;
                if (HasSpecialCondition(target.Flight)) hasVisibleCondition = true;
            }
            VisibleTrackCounts = (scopeTargets.Count - coastingCount - lastKnownCount, coastingCount, lastKnownCount);
            Fill(LeftHud, ScopeBackground);
            Fill(RightHud, ScopeBackground);
            if (display.Precipitation != ScopePrecipitation.Off)
                Text(17, 0, 225, 18, $"WX · {display.Precipitation.ToString().ToUpperInvariant()}", tagData, muted);
            if (simulation.TerrainAlertCount > 0)
                Text(132, 0, 125, 18, $"TERRAIN  {simulation.TerrainAlertCount:00}", tagData, TerrainAlertColor);
            Text(17, 14, 235, 24, "SECTOR 01 / APPROACH", headingStyle, cyan);
            Text(17, 39, 236, 20, LayerOn(ScopeLayer.RangeRings) ? "NORTH UP · 10 NM RINGS" : "NORTH UP", tagData, muted);
            DrawBeaconSymbol(new Vector2(275, 44), muted, true);
            Text(288, 34, 81, 20, "MATCHED", tagData, muted);
            DrawBeaconSymbol(new Vector2(384, 44), muted, false);
            Text(398, 34, 103, 20, "UNMATCHED", tagData, muted);
            if (hasVisibleCondition)
            {
                DrawSpecialConditionMarker(new Vector2(515, 31));
                Text(517, 34, 103, 20, "CONDITION", tagData, outboundRoute);
            }
            DrawSensorStatus(SurveillanceSource.Radar, "RADAR", 267);
            DrawSensorStatus(SurveillanceSource.Adsb, "ADS-B", 476);
            if (simulation.Facility != ApproachFacility.BayField)
                Text(476, 17, 142, 18, $"MONITOR  {simulation.ApproachMonitorAlertCount:00}", tagData,
                    simulation.ApproachMonitorAlertCount > 0 ? MonitorColor : muted);
            if (simulation.RunwayVerificationAlertCount > 0)
                Text(267, 17, 145, 18, $"WRONG RWY  {simulation.RunwayVerificationAlertCount:00}", tagData, RunwayVerificationColor);
            if (simulation.LowAltitudeAlertCount > 0)
                Text(628, 0, 208, 18, $"LOW ALTITUDE  {simulation.LowAltitudeAlertCount:00}", tagData, LowAltitudeColor);
            string traffic = TrafficFilterActive || surveillanceMode == SurveillanceMode.Adsb || scopeTargets.Count != radarTargetCount
                ? $"SHOWN {scopeTargets.Count:00}/{radarTargetCount:00}" : $"ACTIVE  {scopeTargets.Count:00}";
            string coasts = coastingCount > 0 ? $"   C {coastingCount:00}" : "";
            Text(628, 14, 208, 24, $"{traffic}   FINAL {approachCount:00}{coasts}", tagData, cyan);
            int conflicts = simulation.Conflicts.Count;
            Text(628, 39, 208, 20, $"{(conflicts > 0 ? "▲ " : "")}SEP BREACHES  {conflicts:00}", tagData, conflicts > 0 ? red : muted);
            int warnings = simulation.Warnings.Count;
            string warningSummary = simulation.LookAheadSeconds == 0 ? "SEP WARNINGS  OFF" :
                warnings == 0 ? $"SEP WARNINGS  00 · {simulation.LookAheadSeconds}s LOOK" :
                $"SEP WARNINGS  {warnings:00} · {Math.Ceiling(firstWarning):0}s";
            Text(628, 58, 218, 20, warningSummary, tagData, warnings > 0 ? yellow : muted);
            if (simulation.Paused && !simulation.Finished)
                Text(17, 63, 220, 22, "PAUSED · CLEARANCES ENABLED", tagData, amber);

            Fill(new Rect(0, 701, ScopeBounds.width, 39), new Color(0.037f, 0.091f, 0.102f));
            Fill(new Rect(0, 701, ScopeBounds.width, 1), grid);
            Aircraft flight = simulation.Find(selected);
            RunwayEnd selectedRunway = simulation.ArrivalRunway(flight);
            string activeRunway = selectedRunway.Designator();
            if (flight != null && flight.IsActive && DisplayTrack(flight) is SurveillanceTrack track)
            {
                if (HasSpecialCondition(flight))
                {
                    Fill(new Rect(260, 56, 352, 23), ScopeBackground);
                    Text(267, 57, 350, 22, SpecialConditionCaption(flight.Plan.Conditions), tagData, outboundRoute);
                }
                SurveillanceReport report = track.Report;
                Position threshold = selectedRunway.Threshold();
                double range = threshold.DistanceTo(track.Position);
                string bearing = range < 0.05 ? "—" : FormatBearing(Navigation.Bearing(threshold, track.Position));
                string source = report.Source == SurveillanceSource.Adsb ? "ADS-B" : "RADAR";
                double age = (simulation.ElapsedTicks - report.Tick) * Simulation.StepSeconds;
                string timing = track.State switch
                {
                    SurveillanceTrackState.Coasting => $"COAST {source} · {Math.Ceiling(track.CoastSecondsRemaining):0}s LEFT",
                    SurveillanceTrackState.LastKnown => $"LAST {source} {age:0.0}s",
                    _ when UsesFallback(report) => $"{source} FALLBACK {age:0.0}s",
                    _ => $"{source} {age:0.0}s"
                };
                Text(15, 702, 547, 20,
                    $"{flight.Callsign}    RWY {activeRunway}  {bearing} / {range:0.0} NM    {report.Altitude:0} FT    {timing}",
                    tagData, amber);
                string target = flight.DepartureGate != null
                    ? $"{(flight.OwnedByApproach && simulation.CanHandOff(flight) ? "HANDOFF READY" : flight.Status == FlightStatus.HoldingShort ? "HOLDING SHORT" : "EXIT")} · {flight.DepartureGate.Name}"
                    : flight.Status == FlightStatus.GoAround ? $"GO-AROUND VIA {flight.DirectFix.Name}" :
                    flight.Hold != null ? $"{(flight.EstablishedInHold ? "HOLD" : "TO HOLD")} {flight.Hold.Name}" :
                    flight.DirectFix == null ? "TARGET" : $"DIRECT {flight.DirectFix.Name}";
                if (arrivalSpacing.HasValue) DrawArrivalSpacingReadout(arrivalSpacing.Value);
                else
                    Text(15, 721, 547, 18,
                        $"{target}    {FormatBearing(flight.TargetHeading)} HDG   {flight.TargetAltitude:0} FT   {flight.TargetSpeed:0} KT AIR",
                        tagData, flight.Status == FlightStatus.GoAround ? missedRoute : muted);
            }
            else if (flight != null)
                Text(15, 708, 547, 24, $"{flight.Callsign}    " +
                    (flight.IsActive ? "NO SENSOR REPORT" :
                     flight.Status == FlightStatus.HandedOff ? "HANDED OFF" : flight.Status.ToString().ToUpperInvariant()), tagData, amber);
            if (simulation.Facility != ApproachFacility.BayField)
            {
                DrawMonitoringRunwayStatus();
                return;
            }
            double remaining = Math.Ceiling(simulation.ActiveRunwayStatusSecondsRemaining);
            string runway = simulation.ActiveRunwayStatus switch
            {
                RunwayStatus.Closed => "RWY 18/36 CLOSED",
                RunwayStatus.Occupied => $"RWY {activeRunway} OCCUPIED · {simulation.ActiveRunwayOccupant.Callsign} · {remaining:0}s",
                RunwayStatus.Spacing => simulation.DepartureCount == 0 ? $"RWY {activeRunway} SPACING · CLEAR IN {remaining:0}s" :
                    $"RWY {activeRunway} SPACING · ARRIVALS IN {remaining:0}s",
                _ => simulation.DepartureCount == 0 ? $"RWY {activeRunway} CLEAR FOR NEXT ARRIVAL" : $"RWY {activeRunway} CLEAR"
            };
            Text(540, 702, 308, 20, runway, tagData, RunwayColor());
            if (simulation.ActiveRunwayStatus == RunwayStatus.Closed)
                Text(540, 721, 295, 18, $"REOPENS IN {remaining:0}s", tagData, red);
            else if (simulation.SecondsUntilRunwayClosure is double untilClosure)
                Text(540, 721, 295, 18, $"RWY 18/36 CLOSES IN {Math.Ceiling(untilClosure):0}s", tagData, amber);
            else
                Text(540, 721, 295, 18, LayerOn(ScopeLayer.ApproachFixes) ? "ALT ×100 FT   ↑↓ TREND   CLICK FIX" :
                    "ALT ×100 FT   ↑↓ TREND", tagData, muted);
        }

        private void DrawSensorStatus(SurveillanceSource source, string name, float x)
        {
            SurveillanceStatus status = simulation.GetSurveillanceStatus(source);
            string caption = status.Online ? $"{name} ONLINE · {status.IntervalSeconds:0.0}s" :
                $"{name} OUT · {Math.Ceiling(status.RemainingOutageSeconds):0}s";
            Text(x, 0, 141, 20, caption, tagData, status.Online ? muted : amber);
        }

        private Color RunwayColor() => RunwayColor(simulation.ActiveRunwayStatus);

        private Color RunwayColor(RunwayStatus status) => status switch
        {
            RunwayStatus.Occupied => red,
            RunwayStatus.Closed => red,
            RunwayStatus.Spacing => amber,
            _ => runwayClear
        };

        private void DrawEntryNotice()
        {
            if (!simulation.TryGetNextArrival(out ArrivalNotice notice)) return;
            Vector2 point = Map(notice.Position);
            Color color = new Color(amber.r, amber.g, amber.b, 0.75f);
            Vector2 apex = point + Vector2.up * 8;
            Vector2 left = point + new Vector2(-6, 5);
            Vector2 right = point + new Vector2(6, 5);
            Line(apex, left, color);
            Line(left, right, color);
            Line(right, apex, color);
            Text(point.x + 10, point.y - 10, 105, 20, notice.Callsign, mapLabel, color);
        }

        private void LayoutTargets()
        {
            scopeTargets.Clear();
            newTags.Clear();
            tagObstacles.Clear();
            runwayVerificationMarkers.Clear();
            visibleFlights.Clear();
            if (LayerOn(ScopeLayer.RangeRings))
                for (int bearing = 0; bearing < 360; bearing += 30)
                    tagObstacles.Add(BearingLabel(bearing));
            if (simulation.Profile.AllowsRunwayChanges) tagObstacles.Add(FieldCaption());
            else AddMonitoringRunwayObstacles();
            if (LayerOn(ScopeLayer.ApproachFixes))
            {
                if (simulation.Profile.AllowsRunwayChanges)
                {
                    foreach (ApproachFix fix in simulation.Profile.ArrivalFixes(simulation.ActiveRunway)) tagObstacles.Add(FixHitArea(Map(fix.Position)));
                }
                else foreach (RunwayEnd runway in simulation.FacilityRunways)
                    foreach (ApproachFix fix in simulation.Profile.ArrivalFixes(runway))
                        tagObstacles.Add(FixHitArea(Map(fix.Position), runway == RunwayEnd.Runway18Right));
                foreach (HoldingPattern hold in simulation.Profile.Map.Holds)
                    tagObstacles.Add(FixHitArea(Map(hold.Fix)));
            }
            if (LayerOn(ScopeLayer.ExitGates) && simulation.DepartureCount > 0)
                foreach (ExitGate gate in simulation.Profile.DepartureGates)
                    tagObstacles.Add(ExitGateLabel(gate, Map(gate.Position)));
            firstTargetObstacle = tagObstacles.Count;
            radarTargetCount = 0;
            Aircraft pinned = null;
            foreach (Aircraft flight in simulation.Aircraft)
            {
                if (!flight.IsActive) continue;
                bool isSelected = flight.Callsign == selected;
                bool alerted = simulation.GetSeparationStatus(flight) != SeparationStatus.Clear;
                if (flight.Status == FlightStatus.HoldingShort && !isSelected && !alerted) continue;
                radarTargetCount++;
                bool retainTrack = RetainTrack(flight);
                if (!(simulation.GetSurveillanceTrack(flight, surveillanceMode, isSelected || retainTrack) is SurveillanceTrack track)) continue;
                if (retainTrack || InTrafficFilter(flight, track.Report.Altitude))
                    visibleFlights.Add(flight);
                else if (isSelected) pinned = flight;
                else continue;

                Vector2 point = Map(track.Position);
                tagObstacles.Add(new Rect(point.x - 13, point.y - 13, 26, 26));
                if (simulation.GetApproachMonitorAlert(flight).HasValue) tagObstacles.Add(MonitorMarkerBounds(point));
                if (simulation.GetLowAltitudeAlertFloor(flight).HasValue) tagObstacles.Add(LowAltitudeMarkerBounds(point));
                if (simulation.GetTerrainAlert(flight).HasValue) tagObstacles.Add(TerrainMarkerBounds(point));
                if (simulation.GetRunwayVerificationAlert(flight).HasValue)
                {
                    Rect marker = RunwayVerificationMarkerBounds(point);
                    tagObstacles.Add(marker);
                    runwayVerificationMarkers.Add(marker);
                }
            }
            foreach (Aircraft flight in visibleFlights) PlaceTag(flight);
            if (pinned != null) PlaceTag(pinned);
            UncrossNewTags();
        }

        private bool InTrafficFilter(Aircraft flight, double reportedAltitude) =>
            flight.Status != FlightStatus.HoldingShort &&
            (!altitudeFloor.HasValue || reportedAltitude >= altitudeFloor.Value) &&
            (!altitudeCeiling.HasValue || reportedAltitude <= altitudeCeiling.Value) &&
            (beaconBanks == 0 || MatchesBeaconBank(flight.ObservedBeaconCode)) &&
            (trafficFilter switch
            {
                ScopeTraffic.Arrivals => flight.DepartureGate == null,
                ScopeTraffic.Departures => flight.DepartureGate != null,
                _ => true
            });

        private bool MatchesBeaconBank(string observedCode)
        {
            int bank = (observedCode[0] - '0') * 8 + observedCode[1] - '0';
            return (beaconBanks & (1UL << bank)) != 0;
        }

        private void PlaceTag(Aircraft flight)
        {
            Vector2 point = Map(DisplayTrack(flight).Value.Position);
            Vector2 size = BlockSize(flight);
            bool anchored = tagOffsets.TryGetValue(flight, out var saved);
            Vector2 offset = saved.Offset;
            if (!anchored)
            {
                offset = new Vector2(19 + LeaderGapAdjustment, -size.y - 8 - LeaderGapAdjustment);
                newTags.Add(scopeTargets.Count);
            }
            else if (saved.Size != size)
            {
                if (offset.x <= -saved.Size.x) offset.x -= size.x - saved.Size.x;
                if (offset.y <= -saved.Size.y) offset.y -= size.y - saved.Size.y;
            }

            Rect compact = CompactTagRect(point, offset, size);
            // A valid anchor stays in place as the view updates. Selection only expands the compact tag.
            if ((!anchored || !TagIsClear(compact, firstTargetObstacle)) && TryFindTagPosition(point, size, out Vector2 clearOffset))
            {
                offset = clearOffset;
                compact = CompactTagRect(point, offset, size);
            }
            tagOffsets[flight] = (offset, size);
            scopeTargets.Add((flight, point, compact, LeaderEndpoint(point, compact)));
        }

        private void UncrossNewTags()
        {
            // A pair can trade slots before its tags are first shown. Published anchors stay put.
            for (int i = 0; i < newTags.Count; i++)
            for (int j = 0; j < i; j++)
            {
                int firstIndex = newTags[i], secondIndex = newTags[j];
                var first = scopeTargets[firstIndex];
                var second = scopeTargets[secondIndex];
                if (first.Tag.size != second.Tag.size) continue;
                if (!LeadersCross(first.Point, first.Leader, second.Point, second.Leader)) continue;

                Vector2 firstOffset = second.Tag.position - first.Point;
                Vector2 secondOffset = first.Tag.position - second.Point;
                if ((CompactTagRect(first.Point, firstOffset, first.Tag.size).position - second.Tag.position).sqrMagnitude > 0.01f ||
                    (CompactTagRect(second.Point, secondOffset, second.Tag.size).position - first.Tag.position).sqrMagnitude > 0.01f) continue;

                Vector2 firstLeader = LeaderEndpoint(first.Point, second.Tag);
                Vector2 secondLeader = LeaderEndpoint(second.Point, first.Tag);
                if (LeadersCross(first.Point, firstLeader, second.Point, secondLeader)) continue;
                int before = CountCrossingsAgainstOthers(first.Point, first.Leader, second.Point, second.Leader, firstIndex, secondIndex);
                int after = CountCrossingsAgainstOthers(first.Point, firstLeader, second.Point, secondLeader, firstIndex, secondIndex);
                if (after > before) continue;

                scopeTargets[firstIndex] = (first.Flight, first.Point, second.Tag, firstLeader);
                scopeTargets[secondIndex] = (second.Flight, second.Point, first.Tag, secondLeader);
                tagOffsets[first.Flight] = (firstOffset, first.Tag.size);
                tagOffsets[second.Flight] = (secondOffset, second.Tag.size);
            }
        }

        private int CountCrossingsAgainstOthers(Vector2 firstPoint, Vector2 firstLeader, Vector2 secondPoint,
            Vector2 secondLeader, int firstIndex, int secondIndex)
        {
            int count = 0;
            for (int i = 0; i < scopeTargets.Count; i++)
            {
                if (i == firstIndex || i == secondIndex) continue;
                var target = scopeTargets[i];
                if (LeadersCross(firstPoint, firstLeader, target.Point, target.Leader)) count++;
                if (LeadersCross(secondPoint, secondLeader, target.Point, target.Leader)) count++;
            }
            return count;
        }

        private static Vector2 LeaderEndpoint(Vector2 point, Rect tag)
        {
            const float cornerInset = 10;
            if (point.x >= tag.xMin && point.x <= tag.xMax)
                return new Vector2(Mathf.Clamp(point.x, tag.xMin + cornerInset, tag.xMax - cornerInset),
                    point.y < tag.center.y ? tag.yMin : tag.yMax);
            return new Vector2(point.x < tag.xMin ? tag.xMin : tag.xMax,
                Mathf.Clamp(point.y, tag.yMin + cornerInset, tag.yMax - cornerInset));
        }

        private bool TryFindTagPosition(Vector2 point, Vector2 size, out Vector2 offset)
        {
            const int searchStep = 20;
            const int maxSteps = 5;
            float gapAdjustment = LeaderGapAdjustment;
            int alignments = display.LeaderDirection == LeaderDirection.Auto ? 6 : 8;
            offset = default;
            float bestScore = float.PositiveInfinity;
            // Local positions come first. Dense groups can spread farther without reordering existing tags.
            for (int steps = 0; steps <= maxSteps; steps++)
            for (int horizontal = 0; horizontal <= steps; horizontal++)
            for (int side = 0; side < alignments; side++)
            {
                int alignment = side >= 6 ? side - 6 : side % 3;
                if (alignment == 2 && horizontal != 0) continue;
                int extraWidth = horizontal * searchStep;
                int gap = (steps - horizontal) * searchStep;
                float x = alignment switch
                {
                    0 => 19 + gapAdjustment + extraWidth,
                    1 => -size.x - 19 - gapAdjustment - extraWidth,
                    _ => -size.x / 2
                };
                float y = side >= 6 ? -size.y / 2 :
                    side < 3 ? -size.y - 8 - gapAdjustment - gap : 12 + gapAdjustment + gap;
                var candidateOffset = new Vector2(x, y);
                Rect candidate = CompactTagRect(point, candidateOffset, size);
                Vector2 endpoint = LeaderEndpoint(point, candidate);
                float distance = (endpoint - point).sqrMagnitude;
                if (distance >= bestScore) continue;
                // A new position needs a little extra clearance to avoid repeated switches.
                var padded = new Rect(candidate.x - 3, candidate.y - 3, candidate.width + 6, candidate.height + 6);
                if (!TagIsClear(padded)) continue;
                float score = LeaderPlacementScore(point, candidate.center, endpoint, distance, bestScore);
                if (score >= bestScore) continue;
                bestScore = score;
                offset = candidateOffset;
            }
            if (!float.IsPositiveInfinity(bestScore)) return true;

            // When local space runs out, keep the text readable and give way to other targets before map captions.
            for (float y = 77; y + size.y <= 696; y += 16)
            for (float x = 8; x + size.x <= ScopeBounds.width - 8; x += 20)
            {
                Vector2 candidateOffset = new Vector2(x - point.x, y - point.y);
                Rect candidate = CompactTagRect(point, candidateOffset, size);
                Vector2 endpoint = LeaderEndpoint(point, candidate);
                float distance = (endpoint - point).sqrMagnitude;
                if (distance >= bestScore || !TagIsClear(candidate, firstTargetObstacle)) continue;
                float score = LeaderPlacementScore(point, candidate.center, endpoint, distance, bestScore);
                if (score >= bestScore) continue;
                bestScore = score;
                offset = candidateOffset;
            }
            return !float.IsPositiveInfinity(bestScore);
        }

        private float LeaderPlacementScore(Vector2 point, Vector2 tagCenter, Vector2 endpoint, float score, float bestScore)
        {
            const float crossingPenalty = 64 * 64;
            if (display.LeaderDirection != LeaderDirection.Auto)
            {
                float alignment = Vector2.Dot((tagCenter - point).normalized, preferredLeaderDirection);
                score += (1 - alignment) * crossingPenalty;
            }
            foreach (var target in scopeTargets)
            {
                if (!LeadersCross(point, endpoint, target.Point, target.Leader)) continue;
                score += crossingPenalty;
                if (score >= bestScore) break;
            }
            return score;
        }

        private bool TagIsClear(Rect candidate, int firstObstacle = 0)
        {
            foreach (var placed in scopeTargets)
                if (candidate.Overlaps(placed.Tag)) return false;
            for (int i = firstObstacle; i < tagObstacles.Count; i++)
                if (candidate.Overlaps(tagObstacles[i])) return false;
            return true;
        }

        public int CountLeaderCrossings()
        {
            int count = 0;
            for (int i = 0; i < scopeTargets.Count; i++)
            {
                var first = scopeTargets[i];
                for (int j = 0; j < i; j++)
                {
                    var second = scopeTargets[j];
                    if (LeadersCross(first.Point, first.Leader, second.Point, second.Leader)) count++;
                }
            }
            return count;
        }

        private static bool LeadersCross(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            if (Mathf.Max(a.x, b.x) <= Mathf.Min(c.x, d.x) || Mathf.Max(c.x, d.x) <= Mathf.Min(a.x, b.x) ||
                Mathf.Max(a.y, b.y) <= Mathf.Min(c.y, d.y) || Mathf.Max(c.y, d.y) <= Mathf.Min(a.y, b.y)) return false;
            return OppositeSides(a, b, c, d) && OppositeSides(c, d, a, b);
        }

        private static bool OppositeSides(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            Vector2 direction = b - a;
            return (direction.x * (c.y - a.y) - direction.y * (c.x - a.x)) *
                (direction.x * (d.y - a.y) - direction.y * (d.x - a.x)) < 0;
        }

        private Rect CompactTagRect(Vector2 point, Vector2 offset, Vector2 size)
        {
            float extraWidth = TagWidth - size.x;
            return new Rect(
                Mathf.Clamp(point.x + offset.x, offset.x > 0 ? 8 : 8 + extraWidth,
                    ScopeBounds.width - 8 - (offset.x > 0 ? TagWidth : size.x)),
                Mathf.Clamp(point.y + offset.y, 79, 694 - size.y), size.x, size.y);
        }

        private Rect ExpandTag(Aircraft flight, Rect compact, Vector2 leader)
        {
            float x = leader.x == compact.xMin ? compact.xMin : leader.x == compact.xMax ? compact.xMax - TagWidth :
                Mathf.Clamp(compact.center.x - TagWidth / 2, 8, ScopeBounds.width - TagWidth - 8);
            float extraHeight = TagHeight - compact.height;
            var above = new Rect(x, compact.y - extraHeight, TagWidth, TagHeight);
            var below = new Rect(x, compact.y, TagWidth, TagHeight);
            if (leader.y == compact.yMax) return above;
            if (leader.y == compact.yMin) return below;
            float aboveOverlap = TagOverlap(above, flight);
            float belowOverlap = TagOverlap(below, flight);
            return aboveOverlap < belowOverlap || (aboveOverlap == belowOverlap && leader.y > compact.center.y) ? above : below;
        }

        private float TagOverlap(Rect candidate, Aircraft flight)
        {
            float overlap = 0;
            foreach (Rect obstacle in tagObstacles) overlap += OverlapArea(candidate, obstacle);
            foreach (var target in scopeTargets)
                if (target.Flight != flight) overlap += 4 * OverlapArea(candidate, target.Tag);
            return overlap;
        }

        private static float OverlapArea(Rect first, Rect second)
        {
            float width = Mathf.Min(first.xMax, second.xMax) - Mathf.Max(first.xMin, second.xMin);
            float height = Mathf.Min(first.yMax, second.yMax) - Mathf.Max(first.yMin, second.yMin);
            return Mathf.Max(0, width) * Mathf.Max(0, height);
        }

        private void DrawTrack(Aircraft flight)
        {
            Color color = TargetColor(flight);
            var trail = flight.Trail;
            int newest = flight.LatestTrailIndexAt(DisplayTrack(flight).Value.Report.Tick);
            if (newest < 0) return;
            int stride = display.HistoryStride;
            int count = Mathf.Min(display.HistoryPoints, newest / stride + 1);
            int oldest = newest - (count - 1) * stride;
            for (int i = 0; i < count; i++)
            {
                Vector2 dot = Map(trail[oldest + i * stride]);
                Fill(new Rect(dot.x - 1, dot.y - 1, 3, 3), new Color(color.r, color.g, color.b, 0.17f + 0.55f * i / count));
            }
        }

        private void DrawSelectedRoute()
        {
            Aircraft flight = simulation.Find(selected);
            if (flight?.IsActive != true || flight.Status == FlightStatus.HoldingShort ||
                !(DisplayTrack(flight) is SurveillanceTrack track)) return;
            Vector2 point = Map(track.Position);
            bool showsRoute = flight.Hold != null || flight.DirectFix != null ||
                (flight.DepartureGate != null && (flight.FollowsExitRoute || flight.Status == FlightStatus.TakingOff));
            if (flight.IsAirborne && display.PredictionSeconds > 0 && track.State == SurveillanceTrackState.Live)
                DrawPredictedTrack(flight, track.Report, point, showsRoute);
            if (flight.Hold != null)
            {
                IReadOnlyList<Position> route = flight.Hold.Waypoints;
                Color circuit = new Color(holdRoute.r, holdRoute.g, holdRoute.b, 0.42f);
                for (int i = 0; i < route.Count; i++)
                {
                    int next = (i + 1) % route.Count;
                    if (!flight.EstablishedInHold || next != flight.HoldingLeg)
                        DrawDashedLeg(Map(route[i]), Map(route[next]), circuit);
                }
                Vector2 target = Map(route[flight.HoldingLeg]);
                DrawDashedLeg(point, target, holdRoute);
                DrawFixSymbol(target, holdRoute);
                return;
            }
            if (flight.DepartureGate != null && (flight.FollowsExitRoute || flight.Status == FlightStatus.TakingOff))
            {
                if (!flight.InitialClimbComplete)
                {
                    Vector2 climbEnd = Map(flight.AssignedRunway.AtDistance(-ExitGate.InitialClimbNm));
                    DrawDashedLeg(point, climbEnd, outboundRoute);
                    point = climbEnd;
                }
                Vector2 gate = Map(flight.DepartureGate.Position);
                DrawDashedLeg(point, gate, outboundRoute);
                if (!LayerOn(ScopeLayer.ExitGates)) DrawFixSymbol(gate, outboundRoute);
                return;
            }
            if (flight.Status == FlightStatus.GoAround)
            {
                IReadOnlyList<ApproachFix> route = flight.AssignedRunway.MissedFixes();
                for (int i = flight.MissedApproachLeg; i < route.Count; i++)
                {
                    ApproachFix waypoint = route[i];
                    Vector2 next = Map(waypoint.Position);
                    Color legColor = i == flight.MissedApproachLeg ? missedRoute :
                        new Color(missedRoute.r, missedRoute.g, missedRoute.b, 0.62f);
                    DrawDashedLeg(point, next, legColor);
                    DrawFixSymbol(next, legColor);
                    DrawMissedFixCaption(next, waypoint.Name, legColor, flight.AssignedRunway != simulation.ActiveRunway);
                    point = next;
                }
                return;
            }
            ApproachFix fix = flight.DirectFix;
            if (fix != null)
            {
                Vector2 waypoint = Map(fix.Position);
                DrawDashedLeg(point, waypoint, amber);
                if (!LayerOn(ScopeLayer.ApproachFixes)) DrawFixSymbol(waypoint, amber);
            }
        }

        private void DrawPredictedTrack(Aircraft flight, SurveillanceReport report, Vector2 point, bool showsRoute)
        {
            Color color = TargetColor(flight);
            if (showsRoute) color.a *= 0.5f;
            Vector2 end = Map(Navigation.AdvanceWithVelocity(report.Position, report.GroundVelocity, display.PredictionSeconds));
            Vector2 direction = (end - point).normalized;
            Vector2 cross = new Vector2(-direction.y, direction.x);
            Line(point, end, color);
            Line(end - cross * 4, end + cross * 4, color, 1.3f);
        }

        private void DrawDashedLeg(Vector2 from, Vector2 to, Color color)
        {
            Vector2 delta = to - from;
            float length = delta.magnitude;
            Vector2 direction = delta.normalized;
            for (float offset = 0; offset < length; offset += 12)
                Line(from + direction * offset, from + direction * Mathf.Min(offset + 7, length), color, 1.4f);
        }

        private AlertDisplayPriority DisplayPriority(Aircraft flight)
        {
            RadarAlert active = simulation.GetRadarAlerts(flight);
            if (active == RadarAlert.None) return AlertDisplayPriority.Normal;
            bool hasUnacknowledged = active != simulation.GetAcknowledgedRadarAlerts(flight);
            if (simulation.GetSeparationStatus(flight) == SeparationStatus.Breach)
                return hasUnacknowledged ? AlertDisplayPriority.UnacknowledgedBreach : AlertDisplayPriority.AcknowledgedBreach;
            return hasUnacknowledged ? AlertDisplayPriority.Unacknowledged : AlertDisplayPriority.Acknowledged;
        }

        private void DrawPrioritizedTargets()
        {
            targetPriorities.Clear();
            foreach (var target in scopeTargets) targetPriorities.Add(DisplayPriority(target.Flight));

            int selectedIndex = -1;
            for (var priority = AlertDisplayPriority.Normal; priority <= AlertDisplayPriority.UnacknowledgedBreach; priority++)
            {
                for (int i = scopeTargets.Count - 1; i >= 0; i--)
                {
                    if (targetPriorities[i] != priority) continue;
                    var target = scopeTargets[i];
                    if (target.Flight.Callsign == selected)
                        selectedIndex = i;
                    else
                        DrawTag(target.Flight, target.Point, target.Tag, target.Leader, priority, false);
                }
                if (selectedIndex < 0) continue;
                var selectedTarget = scopeTargets[selectedIndex];
                DrawTag(selectedTarget.Flight, selectedTarget.Point, selectedTarget.Tag, selectedTarget.Leader, priority, true);
                selectedIndex = -1;
            }

            for (var priority = AlertDisplayPriority.Normal; priority <= AlertDisplayPriority.UnacknowledgedBreach; priority++)
                for (int i = scopeTargets.Count - 1; i >= 0; i--)
                    if (targetPriorities[i] == priority)
                    {
                        var target = scopeTargets[i];
                        DrawTargetSymbol(target.Flight, target.Point);
                    }
        }

        private Rect BlockBody(Rect tag, Vector2 leader)
        {
            float height = 36 * textScale;
            float y = leader.y > tag.center.y ? tag.yMax - height : tag.yMin;
            return new Rect(tag.x, y, tag.width, height);
        }

        private void DrawTag(Aircraft flight, Vector2 point, Rect tag, Vector2 leader, AlertDisplayPriority priority, bool selectedTag)
        {
            Color color = TargetColor(flight);
            SeparationStatus separation = simulation.GetSeparationStatus(flight);
            Rect body = flight.OwnedByApproach ? BlockBody(tag, leader) : tag;
            Rect bounds = selectedTag ? selectedTagBounds : tag;
            Color frame = color;
            if (separation == SeparationStatus.Clear && priority == AlertDisplayPriority.Unacknowledged)
            {
                RadarAlert unacknowledged = simulation.GetRadarAlerts(flight) & ~simulation.GetAcknowledgedRadarAlerts(flight);
                if ((unacknowledged & RadarAlert.RunwayVerification) != 0) frame = RunwayVerificationColor;
                else if ((unacknowledged & RadarAlert.Terrain) != 0) frame = TerrainAlertColor;
                else if ((unacknowledged & RadarAlert.LowAltitude) != 0) frame = LowAltitudeColor;
            }
            DrawTagConnection(point, bounds, leader, frame, selectedTag, priority);
            SurveillanceReport report = DisplayTrack(flight).Value.Report;
            double altitudeDifference = flight.TargetAltitude - report.Altitude;
            string trend = altitudeDifference > 1 ? "↑" : altitudeDifference < -1 ? "↓" : "–";
            float contentX = tag.x + 8 * textScale;
            float contentWidth = tag.width - 13 * textScale;
            float altitudeY = body.y + 18 * textScale;
            float titleY = body.y + textScale;
            bool hasHandoff = flight.Handoff != TrackHandoff.None;
            bool hasPointOut = flight.PointOut != TrackPointOut.None;
            float markerWidth = (hasHandoff || hasPointOut ? 37 : 25) * textScale;
            Text(contentX, titleY, contentWidth - markerWidth,
                18 * textScale, flight.Callsign, tagTitle, color);
            Text(contentX, altitudeY, 44 * textScale, 18 * textScale, $"{report.Altitude / 100:000} {trend}", tagData, color);
            Text(tag.xMax - markerWidth, titleY, 24 * textScale, 18 * textScale, OwnerAbbreviation(flight.Owner),
                TextKind.TagMarker, color);

            if (flight.OwnedByApproach)
            {
                float detailsY = body.yMin > tag.yMin ? tag.yMin : body.yMax;
                string mode = flight.Status == FlightStatus.Approach ? "FINAL" : flight.DirectFix != null ? "DCT" : "VECT";
                if (flight.Status == FlightStatus.GoAround) mode = "GA";
                else if (flight.Hold != null) mode = flight.EstablishedInHold ? "HOLD" : "TO HLD";
                else if (flight.DepartureGate != null)
                    mode = flight.Status == FlightStatus.HoldingShort ? "H/S" :
                        flight.Status == FlightStatus.TakingOff ? "ROLL" : simulation.CanHandOff(flight) ? "XFER" : "DEP";
                Text(bounds.x + 8 * textScale, detailsY, bounds.width - 13 * textScale, 18 * textScale,
                    $"{FormatBearing(report.GroundTrack)} {report.GroundSpeed:000}GS {mode}", tagData, color);
            }
            if (hasHandoff)
            {
                string marker = flight.Handoff switch
                {
                    TrackHandoff.InboundPending => "I?",
                    TrackHandoff.OutboundPending => "O?",
                    TrackHandoff.InboundAccepted => "I+",
                    _ => "O+"
                };
                Color handoffColor = flight.Handoff is TrackHandoff.InboundPending or TrackHandoff.OutboundPending
                    ? missedRoute : runwayClear;
                Text(tag.xMax - 14 * textScale, titleY, 13 * textScale, 18 * textScale, marker, TextKind.TagMarker, handoffColor);
            }

            if (hasPointOut)
            {
                bool acknowledged = flight.PointOut == TrackPointOut.Acknowledged;
                float pointOutX = hasHandoff ? contentX + 36 * textScale : tag.xMax - 14 * textScale;
                Text(pointOutX, hasHandoff ? altitudeY : titleY, 16 * textScale, 18 * textScale,
                    acknowledged ? "P+" : "P?", TextKind.TagMarker, acknowledged ? outboundRoute : muted);
            }

            if (separation != SeparationStatus.Clear || (!flight.OwnedByApproach && flight.Status == FlightStatus.GoAround))
            {
                bool acknowledged = (simulation.GetAcknowledgedRadarAlerts(flight) & RadarAlert.Traffic) != 0;
                string badge = separation == SeparationStatus.Breach ? (acknowledged ? "SEP✓" : "SEP") :
                    separation == SeparationStatus.Warning ? (acknowledged ? "WARN✓" : "WARN") : "GA";
                Text(tag.xMax - 50 * textScale, altitudeY, 46 * textScale, 18 * textScale, badge,
                    acknowledged ? TextKind.TagMarker : tagTitle, color);
            }
        }

        internal static string OwnerAbbreviation(TrackOwner owner) => owner switch
        {
            TrackOwner.Approach => "APP",
            TrackOwner.Tower => "TWR",
            TrackOwner.Departure => "DEP",
            TrackOwner.Adjacent => "ADJ",
            _ => "UN"
        };

        private void DrawTagConnection(Vector2 point, Rect tag, Vector2 anchor, Color color, bool selectedTag, AlertDisplayPriority priority)
        {
            float emphasis = priority switch
            {
                AlertDisplayPriority.UnacknowledgedBreach => 1f,
                AlertDisplayPriority.AcknowledgedBreach => 0.78f,
                AlertDisplayPriority.Unacknowledged => 0.73f,
                AlertDisplayPriority.Acknowledged => 0.46f,
                _ => 0.36f
            };
            float stroke = priority switch
            {
                AlertDisplayPriority.UnacknowledgedBreach => 2.6f,
                AlertDisplayPriority.AcknowledgedBreach or AlertDisplayPriority.Unacknowledged => 1.8f,
                _ => 1.2f
            };
            if (selectedTag)
            {
                emphasis = Mathf.Max(emphasis, 0.9f);
                stroke = Mathf.Max(stroke, 1.9f);
            }
            Color leader = new Color(color.r, color.g, color.b, Mathf.Max(0.6f, emphasis));
            float inset = priority == AlertDisplayPriority.UnacknowledgedBreach ? 1.8f : 1f;
            Color fill = new Color(0.033f, 0.077f, 0.088f);
            if (priority == AlertDisplayPriority.UnacknowledgedBreach) fill = Color.Lerp(fill, color, 0.13f);

            Line(point, anchor, ScopeBackground, stroke + 2);
            Line(point, anchor, leader, stroke);
            Fill(tag, Color.Lerp(ScopeBackground, color, emphasis));
            Fill(new Rect(tag.x + inset, tag.y + inset, tag.width - 2 * inset, tag.height - 2 * inset), fill);

            Vector2 edge = (anchor.x == tag.xMin || anchor.x == tag.xMax ? Vector2.up : Vector2.right) * 8;
            Line(anchor - edge, anchor + edge, leader, 2);
            Fill(new Rect(anchor.x - 2, anchor.y - 2, 4, 4), color);
        }

        private void DrawTargetSymbol(Aircraft flight, Vector2 point)
        {
            Color color = TargetColor(flight);
            if (flight.Callsign == selected) Circle(point, 11, color);
            if (flight == inspected)
            {
                Vector2 left = point + Vector2.left * 14, right = point + Vector2.right * 14;
                Line(left + Vector2.up * 6, left + Vector2.down * 6, cyan, 2);
                Line(right + Vector2.up * 6, right + Vector2.down * 6, cyan, 2);
            }
            SeparationStatus separation = simulation.GetSeparationStatus(flight);
            RadarAlert acknowledged = simulation.GetAcknowledgedRadarAlerts(flight);
            if (separation != SeparationStatus.Clear)
            {
                bool trafficAcknowledged = (acknowledged & RadarAlert.Traffic) != 0;
                float width = separation == SeparationStatus.Breach ? (trafficAcknowledged ? 1.6f : 2.2f) :
                    (trafficAcknowledged ? 1.1f : 1.8f);
                DrawFixSymbol(point, color, 8, dashed: separation == SeparationStatus.Warning, width: width);
            }
            DrawBeaconSymbol(point, color, flight.FlightPlanMatched);
            if (simulation.GetApproachMonitorAlert(flight) is ApproachMonitorAlert monitor)
                DrawApproachMonitorMarker(point, monitor);
            if (simulation.GetTerrainAlert(flight).HasValue)
                DrawTerrainMarker(point, (acknowledged & RadarAlert.Terrain) != 0);
            if (simulation.GetRunwayVerificationAlert(flight).HasValue)
                DrawRunwayVerificationMarker(point, (acknowledged & RadarAlert.RunwayVerification) != 0);
            if (simulation.GetLowAltitudeAlertFloor(flight).HasValue)
            {
                Rect marker = LowAltitudeMarkerBounds(point);
                Vector2 tip = point + new Vector2(8, 15);
                bool altitudeAcknowledged = (acknowledged & RadarAlert.LowAltitude) != 0;
                float width = altitudeAcknowledged ? 1.4f : 2.1f;
                Line(tip + new Vector2(-4, -5), tip, LowAltitudeColor, width);
                Line(tip, tip + new Vector2(4, -5), LowAltitudeColor, width);
                Text(marker.x + 9, marker.y, marker.width - 9, marker.height,
                    altitudeAcknowledged ? "LA✓" : "LA", altitudeAcknowledged ? TextKind.TagMarker : TextKind.AlertMarker, LowAltitudeColor);
            }
            SurveillanceTrack track = DisplayTrack(flight).Value;
            if (track.State != SurveillanceTrackState.Live)
                Text(point.x + 7, point.y - 20, 18 * textScale, 16 * textScale,
                    track.State == SurveillanceTrackState.Coasting ? "C" : "L", TextKind.TagMarker, amber);
            else if (UsesFallback(track.Report))
                Text(point.x + 7, point.y - 20, 18 * textScale, 16 * textScale,
                    track.Report.Source == SurveillanceSource.Radar ? "R" : "A", TextKind.TagMarker, outboundRoute);
            if (HasSpecialCondition(flight)) DrawSpecialConditionMarker(point);
            if (simulation.IsIdentActive(flight))
            {
                const float inner = 11, outer = 18;
                Line(point + Vector2.up * inner, point + Vector2.up * outer, cyan, 2);
                Line(point + Vector2.down * inner, point + Vector2.down * outer, cyan, 2);
                Line(point + Vector2.left * inner, point + Vector2.left * outer, cyan, 2);
                Line(point + Vector2.right * inner, point + Vector2.right * outer, cyan, 2);
            }
        }

        private Rect LowAltitudeMarkerBounds(Vector2 point) =>
            new Rect(point.x + 4, point.y + 4, 9 + 30 * textScale, Mathf.Max(12, 17 * textScale));

        private Rect RunwayVerificationMarkerBounds(Vector2 point) =>
            new Rect(point.x - 15 - 39 * textScale, point.y + 15, 12 + 39 * textScale, Mathf.Max(12, 17 * textScale));

        private void DrawRunwayVerificationMarker(Vector2 point, bool acknowledged)
        {
            Rect bounds = RunwayVerificationMarkerBounds(point);
            Vector2 marker = point + new Vector2(-8, 22);
            float width = acknowledged ? 1.4f : 2.1f;
            Line(marker + new Vector2(-3, -3), marker + new Vector2(3, 3), RunwayVerificationColor, width);
            Line(marker + new Vector2(-3, 3), marker + new Vector2(3, -3), RunwayVerificationColor, width);
            float inset = acknowledged ? 0 : 9 * textScale;
            Text(bounds.x + inset, bounds.y, bounds.width - 12 - inset, bounds.height,
                acknowledged ? "ARV✓" : "ARV", acknowledged ? TextKind.TagMarker : TextKind.AlertMarker, RunwayVerificationColor);
        }

        private static bool HasSpecialCondition(Aircraft flight) =>
            flight.Plan != null && flight.Plan.Conditions != FlightPlanCondition.None;

        private void DrawSpecialConditionMarker(Vector2 point) =>
            Line(point + new Vector2(-12, 13), point + new Vector2(-4, 13), outboundRoute, 2);

        private void DrawBeaconSymbol(Vector2 point, Color color, bool matched)
        {
            if (matched)
            {
                Fill(new Rect(point.x - 4, point.y - 4, 8, 8), color);
                Fill(new Rect(point.x - 2, point.y - 2, 4, 4), ScopeBackground);
            }
            else Circle(point, 5, color);
        }

        private Color TargetColor(Aircraft flight) => simulation.GetSeparationStatus(flight) switch
        {
            SeparationStatus.Breach => red,
            SeparationStatus.Warning => yellow,
            _ => flight.Status == FlightStatus.GoAround ? missedRoute : flight.Callsign == selected ? amber :
                flight.DepartureGate != null ? outboundRoute : cyan
        };
        private static string FormatBearing(double bearing) => $"{Math.Round(bearing) % 360:000}°";

        private Vector2 BearingPoint(int bearing, float radius)
        {
            float radians = bearing * Mathf.Deg2Rad;
            return ScopeCenter + new Vector2(Mathf.Sin(radians), -Mathf.Cos(radians)) * radius;
        }

        private Rect BearingLabel(int bearing)
        {
            float offset = bearing == 90 || bearing == 270 ? 38 : 26;
            Vector2 point = BearingPoint(bearing, RangeRingNm * PixelsPerNm + offset);
            return new Rect(point.x - 30, point.y - 10, 60, 20);
        }


        private Vector2 Map(Position point) => ScopeCenter + new Vector2((float)point.East, -(float)point.North) * PixelsPerNm;

        private void DrawMesh(MeshGenerationContext context)
        {
            if (indices.Count == 0) return;
            MeshWriteData mesh = context.Allocate(vertices.Count, indices.Count);
            foreach (Vertex vertex in vertices) mesh.SetNextVertex(vertex);
            foreach (ushort index in indices) mesh.SetNextIndex(index);
        }

        private bool MapCaptionAvailable(Rect bounds)
        {
            if (LeftHud.Contains(bounds.center) || RightHud.Contains(bounds.center) || bounds.yMax > 701 ||
                bounds.Overlaps(selectedTagBounds)) return false;
            foreach (Rect marker in runwayVerificationMarkers)
                if (bounds.Overlaps(marker)) return false;
            foreach (var target in scopeTargets)
                if (bounds.Overlaps(target.Tag)) return false;
            return true;
        }

        private void Text(float x, float y, float width, float height, string text, TextKind kind, Color color,
            bool backplate = false)
        {
            if ((kind == TextKind.Map || kind == TextKind.Bearing) && !MapCaptionAvailable(new Rect(x, y, width, height))) return;
            if (labelCount == labels.Count)
            {
                var newLabel = new Label { pickingMode = PickingMode.Ignore };
                newLabel.style.position = UnityEngine.UIElements.Position.Absolute;
                newLabel.style.marginLeft = 0;
                newLabel.style.marginRight = 0;
                newLabel.style.marginTop = 0;
                newLabel.style.marginBottom = 0;
                newLabel.style.paddingLeft = 0;
                newLabel.style.paddingRight = 0;
                Add(newLabel);
                labels.Add(newLabel);
            }
            Label label = labels[labelCount++];
            label.style.display = DisplayStyle.Flex;
            label.style.left = x;
            label.style.top = y;
            label.style.width = width;
            label.style.height = height;
            color.a *= mapOpacity;
            label.style.color = color;
            label.style.backgroundColor = backplate ? new Color(ScopeBackground.r, ScopeBackground.g, ScopeBackground.b, 0.86f) : Color.clear;
            label.style.unityTextAlign = kind == TextKind.Bearing ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            label.style.unityFontStyleAndWeight = kind is TextKind.Heading or TextKind.TagTitle or TextKind.AlertMarker or TextKind.Bearing
                ? FontStyle.Bold : FontStyle.Normal;
            int size = kind == TextKind.Heading ? 17 : kind == TextKind.TagTitle ? 15 :
                kind is TextKind.Map or TextKind.TagMarker or TextKind.AlertMarker ? 12 : 13;
            label.style.fontSize = size * textScale;
            label.text = text;
        }

        private void Fill(Rect rect, Color color)
        {
            Quad(new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMax, rect.yMin),
                new Vector2(rect.xMax, rect.yMax), new Vector2(rect.xMin, rect.yMax), color);
        }

        private void Line(Vector2 from, Vector2 to, Color color, float width = 1)
        {
            Vector2 direction = (to - from).normalized;
            if (direction == Vector2.zero) return;
            Vector2 side = new Vector2(-direction.y, direction.x) * (width / 2);
            Quad(from - side, to - side, to + side, from + side, color);
        }

        private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            color.a *= mapOpacity;
            ushort start = (ushort)vertices.Count;
            vertices.Add(new Vertex { position = new Vector3(a.x, a.y, Vertex.nearZ), tint = color });
            vertices.Add(new Vertex { position = new Vector3(b.x, b.y, Vertex.nearZ), tint = color });
            vertices.Add(new Vertex { position = new Vector3(c.x, c.y, Vertex.nearZ), tint = color });
            vertices.Add(new Vertex { position = new Vector3(d.x, d.y, Vertex.nearZ), tint = color });
            indices.Add(start);
            indices.Add((ushort)(start + 1));
            indices.Add((ushort)(start + 2));
            indices.Add(start);
            indices.Add((ushort)(start + 2));
            indices.Add((ushort)(start + 3));
        }

        private void Circle(Vector2 center, float radius, Color color)
        {
            const int segments = 96;
            Vector2 previous = center + new Vector2(radius, 0);
            for (int i = 1; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2 / segments;
                Vector2 point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                Line(previous, point, color);
                previous = point;
            }
        }
    }
}
