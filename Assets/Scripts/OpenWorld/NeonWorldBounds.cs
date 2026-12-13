using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// The playable world: 7 x 7 kilometre chunks of the original 10 x 10 grid
// (chunks x 3..9, z 1..7, world x -2000..5000, z -4000..3000). Chunk size,
// chunk indices and world coordinates are unchanged, so everything inside the
// window keeps its exact position and shape.
//
// Two circuit extensions stay reachable outside the square, as Suzuka always was:
// the southern end of the Neon Ring (it sits between surveyed buildings and
// cannot move without distortion) and the Suzuka site east of x = 5000.
public static class NeonWorldBounds
{
    public const int MinChunkX = 3, MaxChunkX = 9, MinChunkZ = 1, MaxChunkZ = 7;
    public const float ChunkSize = 1000f, GridMin = -5000f;
    public const float MinX = GridMin + MinChunkX * ChunkSize;          // -2000
    public const float MaxX = GridMin + (MaxChunkX + 1) * ChunkSize;    //  5000
    public const float MinZ = GridMin + MinChunkZ * ChunkSize;          // -4000
    public const float MaxZ = GridMin + (MaxChunkZ + 1) * ChunkSize;    //  3000
    public const float Size = MaxX - MinX;                              //  7000

    public static readonly Rect World = Rect.MinMaxRect(MinX, MinZ, MaxX, MaxZ);
    // The x = 4000 road down to the Neon Ring access and the circuit itself.
    public static readonly Rect RingPrecinct = Rect.MinMaxRect(3985f, -4930f, MaxX, MinZ);
    public const float RingPrecinctSouth = -4930f, RingPrecinctWest = 3985f;

    // Chunks the streamers may build. (8,0) carries the west half of the
    // x = 4000 road and its ground; a wall keeps the rest of it out of reach.
    public static bool StreamsChunk(int x, int z) =>
        (x >= MinChunkX && x <= MaxChunkX && z >= MinChunkZ && z <= MaxChunkZ) ||
        (z == 0 && (x == 8 || x == 9));

    public static bool InWorld(Vector2 p, float margin = 0f) =>
        p.x >= MinX - margin && p.x <= MaxX + margin && p.y >= MinZ - margin && p.y <= MaxZ + margin;

    // Everything a vehicle may legitimately stand on or route to.
    public static bool Playable(Vector2 p, float margin = 0f)
    {
        if (InWorld(p, margin)) return true;
        if(NeonExactWorldFringe.ContainsSupportedRoad(p)) return true;
        if (p.x >= RingPrecinct.xMin - margin && p.x <= RingPrecinct.xMax + margin &&
            p.y >= RingPrecinct.yMin - margin && p.y <= RingPrecinct.yMax + margin) return true;
        Rect suzuka = NeonSuzukaSite.Bounds;
        return p.x >= MaxX - margin && p.x <= suzuka.xMax + 200f + margin &&
               p.y >= suzuka.yMin - 200f - margin && p.y <= suzuka.yMax + 200f + margin;
    }
    public static bool Playable(Vector3 p, float margin = 0f) => Playable(new Vector2(p.x, p.z), margin);

    // A road part is kept when its whole centre line lies in playable ground.
    public static bool Playable(IReadOnlyList<Vector3> points, float margin = 0f)
    {
        for (int i = 0; i < points.Count; i++) if (!Playable(points[i], margin)) return false;
        return true;
    }

    public static Vector2 Clamp(Vector2 p) => Playable(p) ? p :
        new Vector2(Mathf.Clamp(p.x, MinX, MaxX), Mathf.Clamp(p.y, MinZ, MaxZ));

    // ---- invisible edge barriers --------------------------------------------
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= Loaded;
        SceneManager.sceneLoaded += Loaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallFirst() => Install(SceneManager.GetActiveScene());
    private static void Loaded(Scene scene, LoadSceneMode mode) => Install(scene);

    private static void Install(Scene scene)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (GameObject root in scene.GetRootGameObjects()) if (root.name == "World boundary (7 x 7 km)") return;
        var owner = new GameObject("World boundary (7 x 7 km)");
        SceneManager.MoveGameObjectToScene(owner, scene);
        BuildWalls(owner.transform);
    }
    public static void BuildWalls(Transform owner)
    {
        const float height = 400f, thickness = 6f, bottom = -150f;
        void Wall(string name, float x0, float z0, float x1, float z1)
        {
            var wall = new GameObject(name);
            wall.transform.SetParent(owner, false);
            var box = wall.AddComponent<BoxCollider>();
            box.center = new Vector3((x0 + x1) * .5f, bottom + height * .5f, (z0 + z1) * .5f);
            box.size = new Vector3(Mathf.Max(thickness, Mathf.Abs(x1 - x0)), height, Mathf.Max(thickness, Mathf.Abs(z1 - z0)));
        }
        float t = thickness * .5f;
        float fringe=NeonExactRoadWorld.Enabled?NeonExactWorldFringe.Width:0f;
        Wall("West edge", MinX - t - fringe, MinZ - t - fringe, MinX - t - fringe, MaxZ + t + fringe);
        Wall("North edge", MinX - t - fringe, MaxZ + t + fringe, MaxX + t + fringe, MaxZ + t + fringe);
        Wall("South edge", MinX - t - fringe, MinZ - t - fringe, RingPrecinctWest - t, MinZ - t - fringe);
        Wall("Neon Ring precinct west", RingPrecinctWest - t, RingPrecinctSouth - t, RingPrecinctWest - t, MinZ - t - fringe);
        Wall("Neon Ring precinct south", RingPrecinctWest - t, RingPrecinctSouth - t, MaxX + t, RingPrecinctSouth - t);
        if(NeonMapRebuildMode.Enabled)
        {
            // Distant map scenery is visual outside the playable window. Keep
            // the original eastern circuit access opening free of barriers.
            Rect site=NeonSuzukaSite.Bounds;
            Wall("East edge north of circuit",MaxX+t+fringe,site.yMax+200,MaxX+t+fringe,MaxZ+t+fringe);
            Wall("East edge south of circuit",MaxX+t+fringe,RingPrecinctSouth-t,MaxX+t+fringe,site.yMin-200);
        }
    }
}
