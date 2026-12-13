#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using UnityEngine;

// Stable IDs are part of the save format. Add new destinations here without
// changing the IDs of existing destinations.
public static class NeonFastTravelPoints
{
    public const string KeyPrefix = "NeonDistrict.FastTravel.v1.";
    internal const string SuzukaId = "suzuka";
    public sealed class Point
    {
        public readonly string Id, Name;
        public readonly Vector3 Position;
        public readonly float Heading;
        public readonly bool AlwaysUnlocked;
        public readonly bool RoadTarget;
        public Point(string id, string name, Vector3 position, float heading, bool alwaysUnlocked = false, bool roadTarget = false)
        { Id = id; Name = name; Position = position; Heading = heading; AlwaysUnlocked = alwaysUnlocked; RoadTarget = roadTarget; }
        public string Key => KeyPrefix + Id;
        public bool Unlocked => AlwaysUnlocked || PlayerPrefs.GetInt(Key, 0) == 1;
    }

    static Point[] resolved;static bool resolvedRelocated,resolvedMapRebuilt;
    public static Point[] All
    {
        get
        {
            bool relocated=NeonExactPoiLayout.Enabled;
            bool rebuilt=NeonMapRebuildMode.Enabled;
            if(resolved==null||resolvedRelocated!=relocated||resolvedMapRebuilt!=rebuilt){resolved=Create();resolvedRelocated=relocated;resolvedMapRebuilt=rebuilt;}
            return resolved;
        }
    }
    // Lane centres of today's city grid, in the middle of a block and following
    // the lane. The former points lie beside (west) and across (east) the streets.
    private static Vector3 CityWestPosition=>new Vector3(250f,NeonOpenWorldRoads.RoadHeight+.8f,67.25f);
    private static float CityWestHeading=>-90f;
    private static Vector3 CityEastPosition=>new Vector3(500f,NeonOpenWorldRoads.RoadHeight+.8f,352.75f);
    private static float CityEastHeading=>90f;

    static Point[] Create()=>new[] {
        new Point(NeonFontanellesHouse.PropertyId, "Fontanelles House", NeonFontanellesHouse.RoadArrival, 90f, true),
        new Point("villa", "Villa / Garage", NeonExactPoiLayout.Enabled?NeonExactPoiLayout.HomeRoadAnchor+Vector3.up*.8f:new Vector3(0f, .8f, 40f), 0f, true),
        new Point("workshop", "Tuningwerkstatt", NeonExactPoiLayout.Enabled?NeonExactPoiLayout.WorkshopRoadAnchor+Vector3.up*.8f:new Vector3(0f, .8f, -75f), -90f),
        new Point("raceway", "Neon Ridge Raceway – Zufahrt", NeonMapRebuildMode.Enabled?NeonMapFastTravelTargets.RacewayPosition:new Vector3(2000f, .8f, 630f), NeonMapRebuildMode.Enabled?NeonMapFastTravelTargets.RacewayHeading:0f),
        new Point("neon_ring", "Neon Ring Circuit – Zufahrt", NeonRingSite.FastTravelPosition, NeonRingSite.FastTravelHeading),
        new Point("city_west", "Innenstadt West", NeonMapRebuildMode.Enabled?CityWestPosition:new Vector3(250f, .8f, 100f), NeonMapRebuildMode.Enabled?CityWestHeading:0f),
        new Point("city_east", "Innenstadt Ost", NeonMapRebuildMode.Enabled?CityEastPosition:new Vector3(500f, .8f, 350f), NeonMapRebuildMode.Enabled?CityEastHeading:0f),
        new Point(SuzukaId, "Suzuka Circuit – Startaufstellung", NeonSuzukaCircuit.StartGridPosition, NeonSuzukaCircuit.StartGridRotation.eulerAngles.y, true)
    };

    public static void Discover(Vector3 position)
    {
        foreach (Point point in All)
        {
            if (point.Unlocked) continue;
            Vector2 delta = new Vector2(position.x - point.Position.x, position.z - point.Position.z);
            if (delta.sqrMagnitude > 70f * 70f || Mathf.Abs(position.y - point.Position.y) > 15f) continue;
            PlayerPrefs.SetInt(point.Key, 1);
            NeonSaveSystem.LocalGarage?.Reward(NeonGarageInventory.DiscoveryBonus);
            PlayerPrefs.Save();
            NeonSaveSystem.RequestAutosave();
        }
    }
}
