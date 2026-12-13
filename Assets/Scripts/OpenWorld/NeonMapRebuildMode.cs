/// <summary>The new world follows the supplied map. The original stock replay
/// exists only to preserve asset/style/POI identities and compare old saves;
/// it does not add the old road raster to the rebuilt world.</summary>
public static class NeonMapRebuildMode
{
    public static bool Enabled => NeonExactRoadWorld.Enabled && !NeonExactBuildingLayout.IsReadingOriginalStock;
}
