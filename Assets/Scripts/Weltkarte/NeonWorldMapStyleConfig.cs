using System;
using UnityEngine;

// One inspector-editable look for the world map, the minimap palette, the map
// markers and the GPS route. Asset: Resources/NeonMap/WorldMapStyle.asset.
// Without that asset the defaults below are used, so the map never depends on it.
[CreateAssetMenu(menuName = "Neon District/World map style")]
public sealed class NeonWorldMapStyleConfig : ScriptableObject
{
    [Serializable] public sealed class RoadStyle
    {
        public Color fill = Color.white, casing = Color.black;
        [Tooltip("Mindestbreite in Pixeln in der Gesamtansicht (bei 1080p).")] [Range(.3f, 14f)] public float overviewPixels = 1.5f;
        [Tooltip("Mindestbreite in Pixeln im Nahzoom; darüber gilt die echte Straßenbreite.")] [Range(.5f, 24f)] public float closePixels = 5f;
        [Tooltip("Breite der dunklen Kontur je Seite in Pixeln.")] [Range(0f, 6f)] public float casingPixels = 1f;
        public RoadStyle() { }
        public RoadStyle(Color fill, Color casing, float overview, float close, float casingPixels)
        { this.fill = fill; this.casing = casing; overviewPixels = overview; closePixels = close; this.casingPixels = casingPixels; }
    }
    [Serializable] public sealed class ZoneStyle
    {
        [Tooltip("Teil des Bezirksnamens aus dem Masterplan, z. B. Hafen. Leer = Standard für alle übrigen Bezirke.")] public string districtContains = "";
        public Color ground = Color.gray, building = Color.white;
        public ZoneStyle() { }
        public ZoneStyle(string match, Color ground, Color building) { districtContains = match; this.ground = ground; this.building = building; }
    }

    [Header("Landschaft")]
    public Color outside = Rgb(12, 24, 33);
    public Color frameBorder = Rgb(150, 186, 196, .55f);
    public Color land = Rgb(88, 138, 79);
    public Color forest = Rgb(52, 104, 66);
    public Color hills = Rgb(116, 148, 82);
    public Color hillTop = Rgb(184, 178, 116);
    public Color tree = Rgb(37, 82, 52);
    [Range(0f, 1f)] public float hillShade = .42f;
    [Range(0f, 1f)] public float contourAlpha = .20f;
    [Range(0f, 1f)] public float gridAlpha = .075f;
    [Tooltip("Weiche helle und dunkle Flecken auf offenen Wiesen.")] [Range(0f, .3f)] public float meadowVariation = .075f;
    [Tooltip("Abstand der Baum-Symbole in Wäldern und Parks (Meter). 0 = aus.")] [Range(0f, 200f)] public float treeSpacing = 74f;

    [Header("Wasser")]
    public Color water = Rgb(20, 92, 158);
    public Color shallowWater = Rgb(64, 170, 212);
    public Color coast = Rgb(240, 221, 170);
    public Color pier = Rgb(150, 142, 130);
    [Range(0f, 200f)] public float shallowMetres = 95f;
    [Range(0f, 8f)] public float coastPixels = 2.2f;

    [Header("Stadt und Zonen")]
    [Tooltip("Reihenfolge zählt: der erste passende Eintrag gewinnt.")]
    public ZoneStyle[] zones =
    {
        new ZoneStyle("Innenstadt", Rgb(66, 60, 70), Rgb(176, 163, 160)),
        new ZoneStyle("Hafen", Rgb(92, 76, 58), Rgb(198, 158, 104)),
        new ZoneStyle("Industrie", Rgb(92, 76, 58), Rgb(198, 158, 104)),
        new ZoneStyle("Logistik", Rgb(92, 76, 58), Rgb(198, 158, 104)),
        new ZoneStyle("Gewerbe", Rgb(70, 74, 92), Rgb(154, 162, 196)),
        new ZoneStyle("", Rgb(80, 73, 68), Rgb(166, 152, 138))
    };
    [Tooltip("Wie deutlich sich Grundstücke vom Blockgrund abheben.")] [Range(0f, .6f)] public float lotContrast = .20f;
    public Color buildingShadow = Rgb(18, 14, 18, .40f);
    public Color districtLine = Rgb(255, 255, 255, .20f);
    public Color raceZone = Rgb(142, 132, 88);
    [Range(0f, 200f)] public float raceZoneMetres = 88f;

    [Header("Straßen")]
    public RoadStyle motorway = new RoadStyle(Rgb(255, 178, 44), Rgb(84, 45, 8), 4.6f, 12f, 1.5f);
    public RoadStyle main = new RoadStyle(Rgb(250, 246, 234), Rgb(44, 40, 44), 2.7f, 8.5f, 1.15f);
    public RoadStyle minor = new RoadStyle(Rgb(204, 204, 208), Rgb(48, 46, 52), 1.55f, 6f, .8f);
    public RoadStyle residential = new RoadStyle(Rgb(150, 148, 152), Rgb(52, 50, 55), .85f, 4.4f, .45f);
    public RoadStyle service = new RoadStyle(Rgb(160, 148, 130), Rgb(56, 48, 40), .85f, 4.2f, .45f);
    public RoadStyle track = new RoadStyle(Rgb(255, 96, 82), Rgb(96, 14, 22), 3.2f, 9f, 1.5f);

    [Header("GPS-Route")]
    public Color routeColor = Rgb(255, 46, 205);
    public Color routeCasing = Rgb(34, 4, 34);
    public Color routeArrow = Rgb(255, 255, 255, .95f);
    [Tooltip("Linienbreite in Pixeln (1080p) in der Gesamtansicht.")] [Range(2f, 20f)] public float routeOverviewPixels = 5.6f;
    [Tooltip("Linienbreite in Pixeln (1080p) im Nahzoom.")] [Range(2f, 30f)] public float routeClosePixels = 12f;
    [Range(0f, 8f)] public float routeCasingPixels = 2.6f;
    [Tooltip("Linienbreite der Route auf der Minimap in Pixeln.")] [Range(1f, 12f)] public float routeMinimapPixels = 5f;
    [Tooltip("Abstand der Richtungspfeile in Pixeln. 0 = keine Pfeile.")] [Range(0f, 200f)] public float routeArrowSpacing = 54f;
    [Range(4f, 30f)] public float routeArrowSize = 12f;
    [Tooltip("Laufgeschwindigkeit der Pfeile in Pixeln je Sekunde. 0 = stehend.")] [Range(0f, 120f)] public float routeArrowSpeed = 26f;

    [Header("Marker (Größen in Pixeln bei 1080p)")]
    [Range(20f, 90f)] public float iconSize = 42f;
    [Range(20f, 110f)] public float playerSize = 50f;
    [Tooltip("Skalierung der Icons in der Gesamtansicht.")] [Range(.4f, 1.5f)] public float iconOverviewScale = .86f;
    [Tooltip("Skalierung der Icons im Nahzoom.")] [Range(.6f, 2f)] public float iconCloseScale = 1.16f;
    [Range(1f, 1.8f)] public float iconHoverScale = 1.18f;
    [Tooltip("Abstand, ab dem benachbarte Icons zu einer Gruppe mit Zähler werden.")] [Range(0f, 40f)] public float iconSpacing = 8f;
    [Tooltip("Sichtbare Kartenbreite (Meter), unter der Gruppen aufgefächert werden.")] [Range(0f, 4000f)] public float spreadBelowMetres = 1500f;
    public Color playerColor = Rgb(64, 232, 255);
    public Color homeColor = Rgb(72, 176, 255);
    public Color garageColor = Rgb(32, 201, 214);
    public Color dealerColor = Rgb(164, 120, 255);
    public Color tuningColor = Rgb(255, 150, 40);
    public Color raceColor = Rgb(246, 68, 68);
    public Color eventColor = Rgb(255, 208, 58);
    public Color fastTravelColor = Rgb(58, 224, 150);
    public Color harborColor = Rgb(255, 104, 176);
    public Color placeColor = Rgb(150, 214, 82);

    [Header("Schnellreise-Modus")]
    public Color travelRing = Rgb(92, 255, 184);
    [Tooltip("Sichtbarkeit der Orte, zu denen nicht gereist werden kann.")] [Range(.15f, 1f)] public float dimmedAlpha = .62f;
    [Range(0f, 4f)] public float pulsesPerSecond = .85f;
    [Range(1f, 2.5f)] public float pulseScale = 1.75f;

    [Header("Bezirksnamen")]
    [Tooltip("Schriftgröße der Bezirke in der Gesamtansicht / im Nahzoom.")] public Vector2 districtLabelSize = new Vector2(13f, 17f);
    [Tooltip("Schriftgröße der Innenstadt in der Gesamtansicht / im Nahzoom.")] public Vector2 majorLabelSize = new Vector2(19f, 25f);
    [Range(8f, 30f)] public float roadLabelSize = 13f;
    public Color districtLabel = Rgb(255, 255, 255, .92f);
    public Color majorLabel = Rgb(255, 236, 190);
    public Color roadLabel = Rgb(240, 238, 226, .92f);
    public Color labelOutline = Rgb(10, 14, 16, .78f);
    [Tooltip("Sichtbare Kartenbreite (Meter), bei der Bezirksnamen im Nahzoom ausgeblendet sind / voll sichtbar werden.")]
    public Vector2 labelFadeMetres = new Vector2(700f, 1500f);
    [Tooltip("Zwischen diesen Kartenbreiten (Meter) wechseln die Namen weich von der großen zur kleinen Schrift.")]
    public Vector2 labelSizeMetres = new Vector2(6000f, 8200f);
    [Tooltip("Straßennamen erscheinen weich zwischen diesen Kartenbreiten (Meter).")]
    public Vector2 roadLabelFadeMetres = new Vector2(6500f, 9000f);

    // Raised by inspector edits; the map rebuilds its cached geometry once.
    [NonSerialized] internal int revision = 1;
    private void OnValidate() { revision++; }

    private static NeonWorldMapStyleConfig active;
    internal static NeonWorldMapStyleConfig Active
    {
        get
        {
            if (active != null) return active;
            active = Resources.Load<NeonWorldMapStyleConfig>("NeonMap/WorldMapStyle");
            if (active == null)
            { active = CreateInstance<NeonWorldMapStyleConfig>(); active.hideFlags = HideFlags.HideAndDontSave; }
            return active;
        }
    }

    internal RoadStyle Road(NeonMasterPlan.RoadClass cls)
    {
        switch (cls)
        {
            case NeonMasterPlan.RoadClass.Motorway: return motorway;
            case NeonMasterPlan.RoadClass.Main: return main;
            case NeonMasterPlan.RoadClass.Minor: return minor;
            case NeonMasterPlan.RoadClass.Service: return service;
            case NeonMasterPlan.RoadClass.Track: return track;
            default: return residential;
        }
    }

    internal ZoneStyle Zone(string district)
    {
        ZoneStyle fallback = null;
        foreach (var zone in zones)
        {
            if (string.IsNullOrEmpty(zone.districtContains)) { if (fallback == null) fallback = zone; continue; }
            if (district != null && district.IndexOf(zone.districtContains, StringComparison.OrdinalIgnoreCase) >= 0) return zone;
        }
        return fallback ?? (zones.Length > 0 ? zones[0] : new ZoneStyle());
    }

    internal Color Category(NeonMapCategory kind)
    {
        switch (kind)
        {
            case NeonMapCategory.Home: return homeColor;
            case NeonMapCategory.Garage: return garageColor;
            case NeonMapCategory.Dealer: return dealerColor;
            case NeonMapCategory.Tuning: return tuningColor;
            case NeonMapCategory.Race: return raceColor;
            case NeonMapCategory.Event: return eventColor;
            case NeonMapCategory.FastTravel: return fastTravelColor;
            case NeonMapCategory.Harbor: return harborColor;
            case NeonMapCategory.Waypoint: return routeColor;
            case NeonMapCategory.Player: return playerColor;
            default: return placeColor;
        }
    }

    private static Color Rgb(int r, int g, int b, float a = 1f) => new Color(r / 255f, g / 255f, b / 255f, a);
}
