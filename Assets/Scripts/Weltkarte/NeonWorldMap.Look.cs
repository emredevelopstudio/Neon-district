using System.Collections.Generic;
using UnityEngine;

// Presentation of the large world map on top of the cached cartography:
// zoom-dependent names, route arrows, colour-coded markers, hover cards and
// the fast-travel highlight. Draw order is fixed: cartography, route, names
// below the route, markers, player, hover card. Input handling, zoom, GPS and
// travel stay in the existing map code.
public sealed partial class NeonWorldMap
{
    private sealed class MapName
    {
        internal GUIContent content;
        internal Vector2 position, sizeFar, sizeNear;
        internal NeonMasterPlan.LabelStyle style;
    }
    private NeonWorldMapCanvas canvas;
    private readonly List<MapName> mapNames = new List<MapName>(32);
    private readonly List<Rect> nameRects = new List<Rect>(32);
    private GUIStyle nameDistrictFar, nameDistrictNear, nameMajorFar, nameMajorNear, nameRoad, nameShield, hoverTitle, hoverLine, routeCaption, badgeCount;
    private int lookWidth, lookHeight, lookRevision = -1;
    private bool[] placeOpen = new bool[0];
    private float nextPlaceOpen;
    private int hoveredGroup = -1;
    private string hoverName, hoverDetail, hoverState, hoverKey;
    private readonly GUIContent lookContent = new GUIContent();
    private long routeCaptionRevision = long.MinValue;
    private Vector2 routeCaptionSize;
    private string routeCaptionText;
    private string statusText;
    private float nextStatusText;
    private int statusKey;
    // Test fixture only: replaces the mouse while pictures are taken.
    private Vector2? pointerOverride;
    private Vector2 MapPointer => pointerOverride ?? Event.current.mousePosition;

    internal static NeonWorldMapStyleConfig MapStyle => NeonWorldMapStyleConfig.Active;

    private void InitializeMapLook()
    {
        if (canvas != null) canvas.Dispose();
        canvas = plan != null && geometry != null && NeonReferenceWorldRevision.Enabled ? new NeonWorldMapCanvas(plan, geometry.Triangles) : null;
    }

    private void DisposeMapLook() { if (canvas != null) canvas.Dispose(); canvas = null; }
    private void ReleaseMapPicture() { if (canvas != null) canvas.Release(); }

    private void PrepareMapLook()
    {
        if (canvas == null) return;
        try { canvas.Prepare(); }
        catch (System.Exception e) { DisableMapLook(e); }
    }

    // The previous immediate drawing stays available as a safe fallback.
    private void DisableMapLook(System.Exception reason)
    {
        Debug.LogException(reason);
        Debug.LogWarning("World map cartography unavailable; plain map drawing is used.");
        DisposeMapLook();
    }

    // Zoom position 0 (close) .. 1 (whole world), independent of the resolution.
    private static float MapZoomBlend(Rect map, float span) => NeonWorldMapCanvas.ZoomBlend(span / map.width * MapScale);

    private static float IconPixels(Rect map, float span)
    {
        var style = MapStyle;
        return style.iconSize * MapScale * Mathf.Lerp(style.iconCloseScale, style.iconOverviewScale, MapZoomBlend(map, span));
    }

    private bool DrawMapLook(Rect viewport, Vector2 mapCenter, float span)
    {
        if (canvas == null) return false;
        if (Event.current.type != EventType.Repaint) return true;
        EnsureLookStyles();
        bool routed = HasWaypoint && routeAvailable && gps != null && gps.Points.Count > 1;
        try
        {
            canvas.Draw(viewport, mapCenter, span, MapScale,
                routed ? gps.Points : null, routed ? gps.PathRevision : 0L, Position(car.transform.position), Waypoint);
        }
        catch (System.Exception e) { DisableMapLook(e); return false; }
        DrawMapNames(viewport, mapCenter, span);
        if (routed) canvas.DrawRouteArrows(icons.Get("ARROW"), viewport, mapCenter, span, MapScale);
        if (fastTravelMode) DrawFrame(viewport, MapStyle.travelRing, 2f * Mathf.Max(1f, MapScale));
        return true;
    }

    private static void DrawFrame(Rect r, Color color, float width)
    {
        NeonGarageMenuTheme.Fill(new Rect(r.x, r.y, r.width, width), color);
        NeonGarageMenuTheme.Fill(new Rect(r.x, r.yMax - width, r.width, width), color);
        NeonGarageMenuTheme.Fill(new Rect(r.x, r.y, width, r.height), color);
        NeonGarageMenuTheme.Fill(new Rect(r.xMax - width, r.y, width, r.height), color);
    }

    private void EnsureLookStyles()
    {
        if (nameShield != null && lookWidth == Screen.width && lookHeight == Screen.height && lookRevision == MapStyle.revision) return;
        NeonGarageMenuTheme.Initialize();
        var style = MapStyle; float s = MapScale;
        lookWidth = Screen.width; lookHeight = Screen.height; lookRevision = style.revision;
        GUIStyle Text(float size, FontStyle weight, TextAnchor anchor) => new GUIStyle
        {
            font = NeonGarageMenuTheme.Body.font, fontSize = Mathf.Max(8, Mathf.RoundToInt(size * s)), fontStyle = weight,
            alignment = anchor, clipping = TextClipping.Overflow, wordWrap = false
        };
        nameDistrictFar = Text(style.districtLabelSize.x, FontStyle.Bold, TextAnchor.MiddleCenter);
        nameDistrictNear = Text(style.districtLabelSize.y, FontStyle.Bold, TextAnchor.MiddleCenter);
        nameMajorFar = Text(style.majorLabelSize.x, FontStyle.Bold, TextAnchor.MiddleCenter);
        nameMajorNear = Text(style.majorLabelSize.y, FontStyle.Bold, TextAnchor.MiddleCenter);
        nameRoad = Text(style.roadLabelSize, FontStyle.Italic, TextAnchor.MiddleCenter);
        nameShield = Text(13f, FontStyle.Bold, TextAnchor.MiddleCenter);
        hoverTitle = Text(17f, FontStyle.Bold, TextAnchor.MiddleLeft);
        hoverLine = Text(14f, FontStyle.Normal, TextAnchor.MiddleLeft);
        routeCaption = Text(15f, FontStyle.Bold, TextAnchor.MiddleCenter);
        badgeCount = Text(13f, FontStyle.Bold, TextAnchor.MiddleCenter);
        hoverTitle.normal.textColor = Color.white;
        hoverLine.normal.textColor = new Color(.80f, .87f, .90f);
        routeCaption.normal.textColor = Color.white;
        badgeCount.normal.textColor = new Color(.04f, .06f, .08f);
        mapNames.Clear();
        // Important names claim their space first.
        for (int rank = 0; rank < 4; rank++)
            foreach (var item in plan.Labels)
            {
                if (NameRank(item.style) != rank) continue;
                var entry = new MapName { content = new GUIContent(item.text), position = item.position, style = item.style };
                entry.sizeFar = NameStyle(item.style, false).CalcSize(entry.content);
                entry.sizeNear = NameStyle(item.style, true).CalcSize(entry.content);
                mapNames.Add(entry);
            }
        routeCaptionRevision = long.MinValue; hoverKey = null; statusKey = 0;
    }

    private static int NameRank(NeonMasterPlan.LabelStyle kind) => kind == NeonMasterPlan.LabelStyle.Shield ? 0 :
        kind == NeonMasterPlan.LabelStyle.Major ? 1 : kind == NeonMasterPlan.LabelStyle.District ? 2 : 3;

    private GUIStyle NameStyle(NeonMasterPlan.LabelStyle kind, bool near) => kind == NeonMasterPlan.LabelStyle.Major ? near ? nameMajorNear : nameMajorFar :
        kind == NeonMasterPlan.LabelStyle.District ? near ? nameDistrictNear : nameDistrictFar : kind == NeonMasterPlan.LabelStyle.Shield ? nameShield : nameRoad;

    private void DrawMapNames(Rect viewport, Vector2 mapCenter, float span)
    {
        var style = MapStyle; float s = MapScale;
        float close = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(style.labelFadeMetres.x, style.labelFadeMetres.y, span));
        float road = close * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(style.roadLabelFadeMetres.x, style.roadLabelFadeMetres.y, span)));
        float far = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(style.labelSizeMetres.x, style.labelSizeMetres.y, span));
        nameRects.Clear();
        for (int i = 0; i < mapNames.Count; i++)
        {
            var item = mapNames[i];
            bool shield = item.style == NeonMasterPlan.LabelStyle.Shield, major = item.style == NeonMasterPlan.LabelStyle.Major;
            bool twoSizes = major || item.style == NeonMasterPlan.LabelStyle.District;
            float alpha = shield ? 1f : item.style == NeonMasterPlan.LabelStyle.Road ? road : close;
            if (alpha < .01f) continue;
            Vector2 at = WorldToScreen(item.position, viewport, mapCenter, span), room = far > .5f ? item.sizeFar : item.sizeNear;
            Rect claim = new Rect(at.x - room.x * .5f - 5f * s, at.y - room.y * .5f, room.x + 10f * s, room.y);
            if (claim.xMin < viewport.xMin + 2f || claim.xMax > viewport.xMax - 2f || claim.yMin < viewport.yMin + 4f || claim.yMax > viewport.yMax - 4f)
            {
                // Names at the edge slide inwards while their place is still on the map.
                if (!viewport.Contains(at)) continue;
                claim.x = Mathf.Clamp(claim.x, viewport.xMin + 2f, viewport.xMax - 2f - claim.width);
                claim.y = Mathf.Clamp(claim.y, viewport.yMin + 4f, viewport.yMax - 4f - claim.height);
                at = claim.center;
            }
            bool free = true;
            for (int k = 0; k < nameRects.Count && free; k++) free = !nameRects[k].Overlaps(claim);
            if (!free) continue;
            nameRects.Add(claim);
            if (shield)
            {
                Rect rect = NameRect(at, item.sizeFar), plate = new Rect(rect.x - 7f * s, rect.y - 2f * s, rect.width + 14f * s, rect.height + 4f * s);
                NeonGarageMenuTheme.Fill(plate, Color.white);
                NeonGarageMenuTheme.Fill(new Rect(plate.x + 2f, plate.y + 2f, plate.width - 4f, plate.height - 4f), new Color(.06f, .33f, .70f));
                DrawText(rect, item.content, nameShield, Color.white);
                continue;
            }
            Color ink = major ? style.majorLabel : item.style == NeonMasterPlan.LabelStyle.Road ? style.roadLabel : style.districtLabel;
            float edge = Mathf.Max(1f, (major ? 1.5f : 1.15f) * s);
            if (!twoSizes) { DrawOutlined(NameRect(at, item.sizeFar), item.content, NameStyle(item.style, false), ink, alpha, edge); continue; }
            if (far > .01f) DrawOutlined(NameRect(at, item.sizeFar), item.content, NameStyle(item.style, false), ink, alpha * far, edge);
            if (far < .99f) DrawOutlined(NameRect(at, item.sizeNear), item.content, NameStyle(item.style, true), ink, alpha * (1f - far), edge);
        }
    }

    private static Rect NameRect(Vector2 at, Vector2 size) => new Rect(Mathf.Round(at.x - size.x * .5f), Mathf.Round(at.y - size.y * .5f), size.x, size.y);

    private static void DrawText(Rect rect, GUIContent content, GUIStyle style, Color color)
    { style.normal.textColor = color; style.Draw(rect, content, false, false, false, false); }

    private static void DrawOutlined(Rect rect, GUIContent content, GUIStyle style, Color ink, float alpha, float offset)
    {
        Color outline = MapStyle.labelOutline; outline.a *= alpha * alpha; ink.a *= alpha;
        for (int k = 0; k < 8; k++)
        {
            float dx = k == 0 || k == 1 || k == 7 ? 1f : k >= 3 && k <= 5 ? -1f : 0f, dy = k >= 1 && k <= 3 ? 1f : k >= 5 ? -1f : 0f;
            DrawText(new Rect(rect.x + dx * offset, rect.y + dy * offset, rect.width, rect.height), content, style, outline);
        }
        DrawText(rect, content, style, ink);
    }

    // ---------------------------------------------------------------- places
    // PlayerPrefs lookups build key strings; twice a second is plenty.
    private void RefreshPlaceOpen(bool force = false)
    {
        if (!force && placeOpen.Length == mapPlaces.Count && Time.unscaledTime < nextPlaceOpen) return;
        nextPlaceOpen = Time.unscaledTime + .5f;
        if (placeOpen.Length != mapPlaces.Count) placeOpen = new bool[mapPlaces.Count];
        for (int i = 0; i < placeOpen.Length; i++) placeOpen[i] = mapPlaces[i].Available;
    }

    private bool IsTravelTarget(int place) => mapPlaces[place].travel != null && place < placeOpen.Length && placeOpen[place];

    // Fast-travel points always stay on the map while a destination is chosen.
    private bool PlaceShown(int place) => visibleCategories[(int)mapPlaces[place].kind] || (fastTravelMode && mapPlaces[place].travel != null);

    private bool GroupHasTarget(MapGroup group)
    {
        for (int i = 0; i < group.items.Count; i++) if (IsTravelTarget(group.items[i])) return true;
        return false;
    }

    private int GroupLead(MapGroup group)
    {
        if (selectedPlace >= 0 && group.items.Contains(selectedPlace)) return selectedPlace;
        return group.items[0];
    }

    // Close up, places sharing one spot fan out into separate, readable icons.
    private void SpreadMarkerGroups(Rect inset, float distance)
    {
        int original = activeGroups;
        for (int g = 0; g < original; g++)
        {
            var group = markerGroups[g];
            int n = group.items.Count;
            if (n < 2 || n > 8) continue;
            Vector2 middle = group.screen;
            float radius = n == 2 ? distance * .52f : distance * .54f / Mathf.Sin(Mathf.PI / n);
            middle.x = Mathf.Clamp(middle.x, inset.xMin + radius, Mathf.Max(inset.xMin + radius, inset.xMax - radius));
            middle.y = Mathf.Clamp(middle.y, inset.yMin + radius, Mathf.Max(inset.yMin + radius, inset.yMax - radius));
            for (int k = n - 1; k >= 0; k--)
            {
                float angle = (n == 2 ? 0f : -Mathf.PI * .5f) + k * Mathf.PI * 2f / n;
                Vector2 at = middle + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                int item = group.items[k];
                if (k == 0) { group.items.Clear(); group.items.Add(item); group.screen = at; break; }
                if (markerGroups.Count <= activeGroups) markerGroups.Add(new MapGroup());
                var own = markerGroups[activeGroups++];
                own.items.Clear(); own.items.Add(item); own.screen = at;
            }
        }
    }

    private int MarkerGroupAt(Vector2 point, Rect map)
    {
        float icon = IconPixels(map, worldSpan), reach = icon * .5f + 6f * MapScale, best = reach; int found = -1;
        for (int i = activeGroups - 1; i >= 0; i--)
        {
            var group = markerGroups[i];
            float distance = Vector2.Distance(point, group.screen);
            if (group.items.Count > 1 && BadgeRect(group.screen, icon).Contains(point)) distance = Mathf.Min(distance, reach * .9f);
            if (distance < best) { best = distance; found = i; }
        }
        return found;
    }

    private static Rect BadgeRect(Vector2 p, float icon)
    { float size = Mathf.Max(16f * MapScale, icon * .46f); return new Rect(p.x + icon * .20f, p.y - icon * .62f, size, size); }

    private void DrawStyledMarkers(Rect map)
    {
        RefreshPlaceOpen();
        if (Event.current.type != EventType.Repaint) return;
        EnsureLookStyles();
        var style = MapStyle;
        Vector2 pointer = MapPointer;
        hoveredGroup = map.Contains(pointer) && !dragging ? MarkerGroupAt(pointer, map) : -1;
        float icon = IconPixels(map, worldSpan);
        for (int i = 0; i < activeGroups; i++)
        {
            Vector2 actual = Project(mapPlaces[GroupLead(markerGroups[i])].position, map, center, worldSpan, true);
            if (Vector2.Distance(actual, markerGroups[i].screen) > icon * .42f) DrawLeader(actual, markerGroups[i].screen);
        }
        // Dimmed places first, then targets, the hovered one always in front.
        int represented = -1;
        for (int pass = 0; pass < 3; pass++)
            for (int i = 0; i < activeGroups; i++)
            {
                bool target = !fastTravelMode || GroupHasTarget(markerGroups[i]);
                if ((i == hoveredGroup ? 2 : target ? 1 : 0) != pass) continue;
                if (DrawMarkerGroup(markerGroups[i], icon, i == hoveredGroup, target)) represented = i;
            }
        DrawRoadTravelTarget(map, icon);
        if (HasWaypoint) DrawDestination(map, icon, represented);
    }

    private static void DrawLeader(Vector2 a, Vector2 b)
    {
        Matrix4x4 old = GUI.matrix;
        Vector2 d = b - a; float width = Mathf.Max(1.5f, 2f * MapScale);
        GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
        NeonGarageMenuTheme.Fill(new Rect(a.x, a.y - width, d.magnitude, width * 2f), new Color(.03f, .05f, .07f, .75f));
        NeonGarageMenuTheme.Fill(new Rect(a.x, a.y - width * .5f, d.magnitude, width), new Color(1f, 1f, 1f, .85f));
        GUI.matrix = old;
        float dot = 4f * MapScale;
        NeonGarageMenuTheme.Fill(new Rect(a.x - dot, a.y - dot, dot * 2f, dot * 2f), new Color(.03f, .05f, .07f, .85f));
        NeonGarageMenuTheme.Fill(new Rect(a.x - dot * .55f, a.y - dot * .55f, dot * 1.1f, dot * 1.1f), Color.white);
    }

    private void DrawIcon(Vector2 p, float size, string key, Color tint)
    {
        Color old = GUI.color; GUI.color = tint;
        GUI.DrawTexture(new Rect(p.x - size * .5f, p.y - size * .5f, size, size), icons.Get(key));
        GUI.color = old;
    }

    // Returns true when the active waypoint belongs to this group.
    private bool DrawMarkerGroup(MapGroup group, float icon, bool hovered, bool target)
    {
        var style = MapStyle;
        int lead = GroupLead(group);
        var place = mapPlaces[lead];
        bool open = lead >= placeOpen.Length || placeOpen[lead], selected = group.items.Contains(selectedPlace);
        if (selectedTravelPoint >= 0 && fastTravelMode)
            for (int i = 0; i < group.items.Count; i++)
                if (mapPlaces[group.items[i]].travel == NeonFastTravelPoints.All[selectedTravelPoint]) selected = true;
        bool waypoint = false;
        if (HasWaypoint)
            for (int i = 0; i < group.items.Count; i++)
                if ((mapPlaces[group.items[i]].target - Waypoint).sqrMagnitude < 9f) { waypoint = true; break; }
        float size = icon * (hovered ? style.iconHoverScale : selected ? 1.10f : 1f);
        float alpha = fastTravelMode && !target && !hovered ? style.dimmedAlpha : 1f;
        if (!open && !hovered) alpha *= .72f;
        if (fastTravelMode && target)
        {
            float t = Mathf.Repeat(NeonWorldMapCanvas.Clock * style.pulsesPerSecond, 1f);
            Color ring = style.travelRing;
            if (style.pulsesPerSecond > .01f)
                DrawIcon(group.screen, icon * Mathf.Lerp(1.10f, style.pulseScale, t), "RING", new Color(ring.r, ring.g, ring.b, (1f - t) * .85f));
            DrawIcon(group.screen, icon * 1.85f, "HALO", new Color(ring.r, ring.g, ring.b, .40f));
            DrawIcon(group.screen, size * 1.20f, "RING", ring);
        }
        if (hovered) DrawIcon(group.screen, size * 1.75f, "HALO", new Color(1f, 1f, 1f, .42f));
        if (waypoint) DrawIcon(group.screen, size * 1.30f, "RING", style.routeColor);
        else if (selected) DrawIcon(group.screen, size * 1.22f, "RING", Color.white);
        DrawIcon(group.screen, size, markerConfig.Get(place.kind).icon, new Color(1f, 1f, 1f, alpha));
        if (!open) DrawIcon(group.screen + new Vector2(icon * .34f, icon * .34f), icon * .48f, "LOCK", new Color(1f, 1f, 1f, Mathf.Max(alpha, .85f)));
        if (group.items.Count > 1)
        {
            Rect badge = BadgeRect(group.screen, icon);
            NeonGarageMenuTheme.Fill(new Rect(badge.x - 1.5f, badge.y - 1.5f, badge.width + 3f, badge.height + 3f), new Color(.035f, .055f, .07f, alpha));
            NeonGarageMenuTheme.Fill(badge, new Color(1f, 1f, 1f, alpha));
            lookContent.text = CountText(group.items.Count);
            badgeCount.Draw(badge, lookContent, false, false, false, false);
        }
        return waypoint;
    }

    private static readonly string[] countTexts = new string[64];
    private static string CountText(int count) => count < countTexts.Length ? countTexts[count] ?? (countTexts[count] = count.ToString()) : count.ToString();

    // A freely chosen stretch of road has no catalogue icon of its own.
    private void DrawRoadTravelTarget(Rect map, float icon)
    {
        if (!fastTravelMode || selectedRoadTravelPoint == null) return;
        Vector2 p = Project(Position(selectedRoadTravelPoint.Position), map, center, worldSpan, true);
        if (!MarkerInset(map).Contains(p)) return;
        var style = MapStyle; Color ring = style.travelRing;
        float t = Mathf.Repeat(NeonWorldMapCanvas.Clock * Mathf.Max(.2f, style.pulsesPerSecond), 1f);
        DrawIcon(p, icon * Mathf.Lerp(.9f, style.pulseScale, t), "RING", new Color(ring.r, ring.g, ring.b, 1f - t));
        DrawIcon(p, icon, "F", Color.white);
    }

    private void DrawDestination(Rect map, float icon, int represented)
    {
        var style = MapStyle;
        Vector2 p = Project(Waypoint, map, center, worldSpan, true), foot = p;
        if (represented >= 0) foot = markerGroups[represented].screen + new Vector2(0f, icon * .62f);
        else if (MarkerInset(map).Contains(p))
        {
            float t = Mathf.Repeat(NeonWorldMapCanvas.Clock * .8f, 1f);
            DrawIcon(p, icon * Mathf.Lerp(.45f, 1.5f, t), "RING", new Color(style.routeColor.r, style.routeColor.g, style.routeColor.b, 1f - t));
            float size = icon * 1.22f;
            // The tip of the pin sits exactly on the target.
            GUI.DrawTexture(new Rect(p.x - size * .5f, p.y - size * .925f, size, size), icons.Get("PIN"));
            foot = p + new Vector2(0f, icon * .20f);
        }
        else return;
        if (!routeAvailable || gps == null) return;
        if (routeCaptionRevision != gps.PathRevision)
        {
            routeCaptionRevision = gps.PathRevision;
            routeCaptionText = FormatDistance(gps.Distance) + "  ·  ≈ " + Mathf.Max(1, Mathf.RoundToInt(gps.EstimatedSeconds / 60f)) + " min";
            lookContent.text = routeCaptionText; routeCaptionSize = routeCaption.CalcSize(lookContent);
        }
        float s = MapScale;
        Rect pill = new Rect(foot.x - routeCaptionSize.x * .5f - 10f * s, foot.y + 2f * s, routeCaptionSize.x + 20f * s, routeCaptionSize.y + 8f * s);
        pill.x = Mathf.Clamp(pill.x, map.xMin + 4f, map.xMax - pill.width - 4f); pill.y = Mathf.Clamp(pill.y, map.yMin + 4f, map.yMax - pill.height - 4f);
        NeonGarageMenuTheme.Fill(new Rect(pill.x - 2f, pill.y - 2f, pill.width + 4f, pill.height + 4f), style.routeColor);
        NeonGarageMenuTheme.Fill(pill, style.routeCasing);
        lookContent.text = routeCaptionText;
        routeCaption.Draw(pill, lookContent, false, false, false, false);
    }

    private string PlaceState(int place)
    {
        bool open = place >= placeOpen.Length || placeOpen[place];
        if (mapPlaces[place].travel != null)
            return !open ? "Gesperrt · wird beim ersten Besuch freigeschaltet" : fastTravelMode ? "Freigeschaltet · Klick wählt das Reiseziel" : "Schnellreise freigeschaltet";
        return fastTravelMode ? "Kein Schnellreiseziel · nur zur Orientierung" : "Freigeschaltet · per GPS erreichbar";
    }

    // Drawn last, so no marker can cover the description of another one.
    private void DrawMarkerHover(Rect map)
    {
        if (Event.current.type != EventType.Repaint || hoveredGroup < 0 || hoveredGroup >= activeGroups) return;
        var group = markerGroups[hoveredGroup];
        int lead = GroupLead(group);
        var place = mapPlaces[lead];
        bool open = lead >= placeOpen.Length || placeOpen[lead];
        string key = place.id;
        if (hoverKey != key || hoverName == null || hoverCount != group.items.Count || hoverTravel != fastTravelMode || hoverOpen != open)
        {
            hoverKey = key; hoverCount = group.items.Count; hoverTravel = fastTravelMode; hoverOpen = open;
            hoverName = place.name;
            hoverDetail = markerConfig.Get(place.kind).title + (string.IsNullOrEmpty(place.area) ? "" : "  ·  " + place.area);
            hoverState = PlaceState(lead);
            if (group.items.Count > 1) hoverState += "\n+ " + (group.items.Count == 2 ? "1 weiterer Ort" : group.items.Count - 1 + " weitere Orte") + " hier · erneut klicken zum Wechseln";
        }
        var style = MapStyle; float s = MapScale, icon = IconPixels(map, worldSpan);
        lookContent.text = hoverName; Vector2 title = hoverTitle.CalcSize(lookContent);
        lookContent.text = hoverDetail; Vector2 detail = hoverLine.CalcSize(lookContent);
        lookContent.text = hoverState; Vector2 state = hoverLine.CalcSize(lookContent);
        float width = Mathf.Max(title.x, Mathf.Max(detail.x, state.x)) + 34f * s, height = title.y + detail.y + state.y + 22f * s;
        Rect card = new Rect(group.screen.x + icon * .78f, group.screen.y - height * .5f, width, height);
        if (card.xMax > map.xMax - 6f) card.x = group.screen.x - icon * .78f - width;
        card.x = Mathf.Clamp(card.x, map.xMin + 6f, Mathf.Max(map.xMin + 6f, map.xMax - width - 6f));
        card.y = Mathf.Clamp(card.y, map.yMin + 6f, Mathf.Max(map.yMin + 6f, map.yMax - height - 6f));
        Color accent = open ? style.Category(place.kind) : new Color(1f, .80f, .30f);
        NeonGarageMenuTheme.Fill(new Rect(card.x + 3f, card.y + 4f, card.width, card.height), new Color(0f, 0f, 0f, .35f));
        NeonGarageMenuTheme.Fill(card, new Color(.035f, .06f, .075f, .97f));
        NeonGarageMenuTheme.Fill(new Rect(card.x, card.y, 4f * s, card.height), accent);
        float x = card.x + 18f * s, y = card.y + 8f * s;
        hoverTitle.normal.textColor = Color.white;
        lookContent.text = hoverName; hoverTitle.Draw(new Rect(x, y, title.x, title.y), lookContent, false, false, false, false); y += title.y + 3f * s;
        lookContent.text = hoverDetail; hoverLine.Draw(new Rect(x, y, detail.x, detail.y), lookContent, false, false, false, false); y += detail.y + 3f * s;
        Color before = hoverLine.normal.textColor;
        hoverLine.normal.textColor = Color.Lerp(accent, Color.white, .45f);
        lookContent.text = hoverState; hoverLine.Draw(new Rect(x, y, state.x, state.y), lookContent, false, false, false, false);
        hoverLine.normal.textColor = before;
    }
    private int hoverCount;
    private bool hoverTravel, hoverOpen;

    // Status line below the map; rebuilt only when something it names changed.
    private string MapStatusText()
    {
        int key = (HasWaypoint ? 1 : 0) | (routeAvailable ? 2 : 0) | (fastTravelMode ? 4 : 0) | (gps != null ? (int)(gps.PathRevision & 0xFFFFFF) << 4 : 0);
        if (travelNotice != null) return travelNotice;
        if (statusText != null && key == statusKey && Time.unscaledTime < nextStatusText) return statusText;
        statusKey = key; nextStatusText = Time.unscaledTime + 1f;
        if (fastTravelMode && SelectedTravelPoint == null)
            return statusText = "Schnellreise: leuchtendes Ziel anklicken oder eine Straße auf der Karte wählen.";
        if (!HasWaypoint) return statusText = "Kein Wegpunkt gesetzt";
        if (!routeAvailable) return statusText = gps != null && gps.DestinationAmbiguous ? "Mehrere Ebenen: Ebene wählen" : "Route nicht verfügbar";
        return statusText = "Aktive Route: " + PlanAreaName(Position(car.transform.position)) + " → " + PlanAreaName(Waypoint) + "   |   Distanz: " + FormatDistance(gps.Distance) +
            "   |   Fahrzeit: ≈ " + Mathf.Max(1, Mathf.RoundToInt(gps.EstimatedSeconds / 60)) + " min";
    }
}
