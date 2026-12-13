using System.Collections.Generic;
using UnityEngine;

public sealed partial class NeonWorldMap
{
    public static double LastMinimapDrawMilliseconds { get; private set; }
    public static int LastMinimapDrawFrame { get; private set; } = -1;
    public static double LastRouteRefreshMilliseconds { get; private set; }
    public static int LastRouteRefreshFrame { get; private set; } = -1;
    public static long RouteRefreshCount { get; private set; }
    public static int LastMinimapIndexedTriangleCandidates { get; private set; }
    public static int LastMinimapRouteSegmentCandidates { get; private set; }
    public static int LastMinimapRouteJoinCandidates { get; private set; }
    private bool mapDrawDiagnosticActive;

    private readonly Dictionary<object, NeonMapDrawSpatialIndex> mapDrawIndices = new Dictionary<object, NeonMapDrawSpatialIndex>();
    private readonly List<int> visibleMapTriangles = new List<int>();
    readonly NeonMapRouteRenderRanges routeRenderRanges=new NeonMapRouteRenderRanges();
    // Keep the ninth value: sin(2*PI) is not bit-equal to sin(0) in float.
    static readonly Vector2[] routeJoinDirections=CreateRouteJoinDirections();
    static Vector2[] CreateRouteJoinDirections()
    {
        var values=new Vector2[9];for(int i=0;i<values.Length;i++)
        {float a=i*Mathf.PI*.25f;values[i]=new Vector2(Mathf.Cos(a),Mathf.Sin(a));}return values;
    }
    public static bool RouteBlockCullBypass {get;private set;}
    public static void SetDiagnosticRouteBlockCullBypass(bool value)
    {
        if(!NeonSaveSystem.IsDiagnosticRun)throw new System.InvalidOperationException("Route rendering comparison is diagnostic-only");
        RouteBlockCullBypass=value;
    }
    NeonMapRouteRenderRanges RouteRanges()
    {routeRenderRanges.Prepare(gps.Points,gps.PathRevision);return routeRenderRanges;}

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetMapDrawDiagnostics()
    {
        LastMinimapDrawMilliseconds = LastRouteRefreshMilliseconds = 0;
        LastMinimapDrawFrame = LastRouteRefreshFrame = -1; RouteRefreshCount = 0;
        LastMinimapIndexedTriangleCandidates = LastMinimapRouteSegmentCandidates = LastMinimapRouteJoinCandidates = 0;
        RouteBlockCullBypass=false;
    }

    private void DrawMini()
    {
        if (!NeonSaveSystem.IsDiagnosticRun) { DrawMiniContents(); return; }
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        LastMinimapIndexedTriangleCandidates = LastMinimapRouteSegmentCandidates = LastMinimapRouteJoinCandidates = 0;
        mapDrawDiagnosticActive = true;
        try { DrawMiniContents(); }
        finally
        {
            mapDrawDiagnosticActive = false;
            LastMinimapDrawMilliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            LastMinimapDrawFrame = Time.frameCount;
        }
    }

    private void RefreshRoute()
    {
        if (!NeonSaveSystem.IsDiagnosticRun) { RefreshRouteContents(); return; }
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        try { RefreshRouteContents(); }
        finally
        {
            LastRouteRefreshMilliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            LastRouteRefreshFrame = Time.frameCount; RouteRefreshCount++;
        }
    }

    private void PrepareMapDrawIndices()
    {
        // Prepare once during map startup, outside the driving repaint path.
        GetMapDrawIndex(geometry.Triangles);
        if (plan == null) return;
        if(NeonReferenceWorldRevision.Enabled)
        {
            PrepareReferenceMap();GetMapDrawIndex(referenceBuildingTriangles);GetMapDrawIndex(referenceMotorwayTriangles);
        }
        foreach (var fill in plan.Ground) GetMapDrawIndex(fill.triangles);
        foreach (var fill in plan.Waters) GetMapDrawIndex(fill.triangles);
    }

    private NeonMapDrawSpatialIndex GetMapDrawIndex(IReadOnlyList<Vector2> triangles)
    {
        if (!mapDrawIndices.TryGetValue(triangles, out var index))
            mapDrawIndices.Add(triangles, index = new NeonMapDrawSpatialIndex(triangles));
        return index;
    }

    private void DrawIndexedMapTriangles(IReadOnlyList<Vector2> triangles, Rect viewport, Vector2 mapCenter, float span, bool large, Rect world)
    {
        // Do not change the existing world bounds used to form land rectangles,
        // strokes or dash phases. This tighter box is only a read-side cull.
        Rect visibleWorld = MapVisibleWorldBounds(viewport, mapCenter, span, large);
        GetMapDrawIndex(triangles).Query(visibleWorld, visibleMapTriangles);
        if (mapDrawDiagnosticActive) LastMinimapIndexedTriangleCandidates += visibleMapTriangles.Count;
        for (int n = 0; n < visibleMapTriangles.Count; n++)
        {
            int i = visibleMapTriangles[n];
            DrawSurfaceTriangle(triangles[i], triangles[i + 1], triangles[i + 2], viewport, mapCenter, span, large);
        }
    }

    private static Rect MapVisibleWorldBounds(Rect viewport, Vector2 centerWorld, float span, bool large)
    {
        // The mini mask fits in a world-space circle of radius .47 * span,
        // independent of heading. Half-span is a conservative enclosing box.
        // Keep a rounding guard outside the final screen-space clipping planes.
        float halfX = span * .5f, halfY = large ? halfX * viewport.height / viewport.width : halfX;
        float guard = Mathf.Max(.002f, span * .00001f);
        return Rect.MinMaxRect(centerWorld.x - halfX - guard, centerWorld.y - halfY - guard,
            centerWorld.x + halfX + guard, centerWorld.y + halfY + guard);
    }
}
