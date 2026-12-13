using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Reproducible, disposable visual content for one kilometre of the prototype world.
/// The continuous height function is evaluated in world space, including at tile edges.
/// Nothing is written into an authored scene or asset by this generator.
/// </summary>
public static partial class OpenWorldLandscape
{
    public const float ChunkSize = 1000f;
    public const int WorldChunks = 10;
    private const float WorldMin = -5000f;
    private const int GridSteps = 50;
    private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();
    public static bool IsCityChunk(int x, int z) => (x == 4 || x == 5) && (z == 4 || z == 5);

    private struct District
    {
        public string Name;
        public Vector2 Center;
        public Color Ground;
        public Color Buildings;
        public int Density;
        public float MinHeight;
        public float MaxHeight;
        public bool Trees;

        public District(string name, float x, float z, Color ground, Color buildings,
            int density, float minHeight, float maxHeight, bool trees = false)
        {
            Name = name; Center = new Vector2(x, z); Ground = ground; Buildings = buildings;
            Density = density; MinHeight = minHeight; MaxHeight = maxHeight; Trees = trees;
        }
    }

    // Approximate district centres; these are deliberately simple placeholders for later authored areas.
    private static readonly District[] Districts =
    {
        new District("Downtown", 0, 0, new Color(.25f,.28f,.25f), new Color(.36f,.39f,.44f), 45, 35, 140),
        new District("Suburbs", -1800, 1100, new Color(.30f,.42f,.25f), new Color(.64f,.59f,.50f), 38, 5, 14),
        new District("Industrial", 2000, -1500, new Color(.34f,.32f,.29f), new Color(.43f,.43f,.41f), 35, 8, 26),
        new District("Highway", 0, 2800, new Color(.32f,.38f,.28f), new Color(.51f,.50f,.46f), 18, 8, 20),
        new District("Mountains", 3500, 3400, new Color(.30f,.35f,.28f), new Color(.24f,.37f,.22f), 30, 8, 22, true),
        new District("Forest", -3000, 3300, new Color(.22f,.36f,.20f), new Color(.20f,.34f,.18f), 45, 8, 20, true),
        new District("Coast", -4200, -2300, new Color(.48f,.46f,.34f), new Color(.66f,.61f,.51f), 18, 7, 20),
        new District("Airport", 3500, 0, new Color(.36f,.38f,.32f), new Color(.52f,.52f,.50f), 12, 8, 19),
        new District("Harbor", -1800, -3500, new Color(.35f,.35f,.32f), new Color(.44f,.46f,.47f), 30, 7, 20),
        new District("Motorsport", 2200, -3800, new Color(.34f,.39f,.30f), new Color(.52f,.50f,.47f), 16, 6, 17)
    };

    /// <summary>Create a chunk under parent. chunkX and chunkZ are both in [0,9].</summary>
    public static GameObject Generate(Transform parent, int chunkX, int chunkZ, Material groundMaterial = null, Material barkMaterial = null, Material foliageMaterial = null, Material buildingMaterial = null, Material windowMaterial = null)
    {
        var build = new IncrementalLandscape { Immediate = true };
        var steps = GenerateIncremental(build, parent, chunkX, chunkZ, groundMaterial, barkMaterial, foliageMaterial, buildingMaterial, windowMaterial);
        while (steps.MoveNext()) { }
        return build.Root;
    }

    /// <summary>
    /// The same chunk content as Generate, split over frames for streaming:
    /// terrain and its collider, then the large forest prefab loaded and
    /// instantiated asynchronously, then trees and buildings. The synchronous
    /// forest load used to block the main thread for 130-140 ms per new chunk.
    /// Setting Immediate completes the remaining work in the current call.
    /// </summary>
    public sealed class IncrementalLandscape
    {
        public bool Immediate;
        public GameObject Root;
    }

    public static System.Collections.IEnumerator GenerateIncremental(IncrementalLandscape build, Transform parent, int chunkX, int chunkZ, Material groundMaterial = null, Material barkMaterial = null, Material foliageMaterial = null, Material buildingMaterial = null, Material windowMaterial = null)
    {
        if (chunkX < 0 || chunkX >= WorldChunks || chunkZ < 0 || chunkZ >= WorldChunks)
            throw new ArgumentOutOfRangeException("Chunk coordinates must be in the range 0..9.");

        if(NeonMapRebuildMode.Enabled)
        {
            var mapped=new GameObject("Map landscape "+chunkX+","+chunkZ);
            build.Root=mapped;mapped.transform.SetParent(parent,false);
            var terrainSteps=NeonExactMapTerrain.BuildChunk(mapped.transform,chunkX,chunkZ);
            try{while(terrainSteps.MoveNext())if(!build.Immediate)yield return terrainSteps.Current;}
            finally{(terrainSteps as IDisposable)?.Dispose();}
            var vegetation=NeonMapVegetation.BuildChunk(mapped.transform,chunkX,chunkZ);
            try{while(vegetation.MoveNext())if(!build.Immediate)yield return vegetation.Current;}
            finally{(vegetation as IDisposable)?.Dispose();}
            yield break;
        }

        float x0 = WorldMin + chunkX * ChunkSize;
        float z0 = WorldMin + chunkZ * ChunkSize;
        District district = FindDistrict(x0 + ChunkSize * .5f, z0 + ChunkSize * .5f);
        GameObject root = new GameObject("Landscape " + district.Name);
        build.Root = root;
        root.transform.SetParent(parent, false);
        root.transform.position = new Vector3(x0, 0, z0);

        long sliceStart = System.Diagnostics.Stopwatch.GetTimestamp();
        Mesh terrain = null;
        // The refined Neon Ring ground is computed over several frames while streaming.
        if (!build.Immediate && !NeonLandscapeTile.TryMesh(x0, z0, out terrain) && !NeonRingTerrainCache.TryClone(x0, z0, out terrain) &&
            NeonRingSite.RefinesChunk(x0, z0))
        {
            var refinedTerrain = new Mesh[1];
            var refinedSteps = MakeLocallyRefinedTerrainIncremental(x0, z0, refinedTerrain, () => build.Immediate);
            while (refinedSteps.MoveNext()) if (!build.Immediate) { yield return null; sliceStart = System.Diagnostics.Stopwatch.GetTimestamp(); }
            terrain = refinedTerrain[0];
        }
        if (terrain == null) terrain = MakeTerrain(x0, z0);
        // A shared surface avoids hard colour seams where independently loaded districts meet.
        Material terrainMaterial=NeonLandscapeSurface.Ground != null ? NeonLandscapeSurface.Ground : groundMaterial != null ? groundMaterial : GetMaterial("ground", new Color(.30f, .37f, .27f));
        if(chunkX>=8 && chunkZ<=3)terrainMaterial=NeonRingGroundVisual.Material(terrainMaterial);
        double terrainMs = SliceMs(sliceStart);
        // Cook the ground collider on a worker thread; MeshCollider then reuses it.
        if (!build.Immediate)
        {
            yield return null;
            var bake = BakeCollider(terrain);
            while (!build.Immediate && !bake.IsCompleted) yield return null;
            bake.Complete();
            sliceStart = System.Diagnostics.Stopwatch.GetTimestamp();
        }
        AddMesh(root, "Ground", terrain, terrainMaterial, true);
        ReportSlice(chunkX, chunkZ, "terrain", terrainMs, SliceMs(sliceStart));
        // Hand-planned city plots and street furniture are created separately.
        // Do not place the old random blocks or trees in their street corridors.
        if (IsCityChunk(chunkX, chunkZ)) yield break;
        if (!build.Immediate) yield return null;

        bool planted = false;
        GameObject forestPrefab;
        if (build.Immediate) forestPrefab = Resources.Load<GameObject>(NeonForestChunk.ResourcePath(chunkX, chunkZ));
        else
        {
            var forestLoad = Resources.LoadAsync<GameObject>(NeonForestChunk.ResourcePath(chunkX, chunkZ));
            while (!build.Immediate && !forestLoad.isDone) yield return null;
            forestPrefab = forestLoad.asset as GameObject;   // completes synchronously if still loading
        }
        if (forestPrefab == null)
            Debug.LogError("Dense forest cache missing for "+chunkX+","+chunkZ+". Run NeonForestAssets.Prepare.");
        else
        {
            GameObject forest;
            if (build.Immediate) forest = UnityEngine.Object.Instantiate(forestPrefab, root.transform, false);
            else
            {
                var instantiate = UnityEngine.Object.InstantiateAsync(forestPrefab, root.transform);
                while (!build.Immediate && !instantiate.isDone) yield return null;
                if (!instantiate.isDone) instantiate.WaitForCompletion();
                forest = instantiate.Result[0];
            }
            NeonForestChunk.Adopt(forest, false);
            var refresh = forest.GetComponent<NeonForestChunk>().RefreshExpansionReservationsIncremental(() => build.Immediate);
            double worstRefresh = 0;
            while (true)
            {
                sliceStart = System.Diagnostics.Stopwatch.GetTimestamp();
                bool more = refresh.MoveNext();
                worstRefresh = System.Math.Max(worstRefresh, SliceMs(sliceStart));
                if (!more) break;
                if (!build.Immediate) yield return null;
            }
            ReportSlice(chunkX, chunkZ, "forest-reservations", 0, worstRefresh);
            planted = true;
            if (!build.Immediate) yield return null;
        }

        if (district.Trees && planted) yield break;
        if (!planted && barkMaterial != null && foliageMaterial != null)
        {
            OpenWorldTrees.Generate(root.transform, chunkX, chunkZ, barkMaterial, foliageMaterial, district.Trees);
            if (district.Trees) yield break;
        }
        sliceStart = System.Diagnostics.Stopwatch.GetTimestamp();
        Mesh buildings = MakeBuildings(x0, z0, chunkX, chunkZ, district, !district.Trees && windowMaterial != null,
            out Mesh windows, out Mesh roof, out Mesh tileRoof);
        if (buildings.vertexCount != 0 && !build.Immediate)
        {
            double meshMs = SliceMs(sliceStart);
            yield return null;
            var bake = BakeCollider(buildings);
            while (!build.Immediate && !bake.IsCompleted) yield return null;
            bake.Complete();
            ReportSlice(chunkX, chunkZ, "buildings-mesh", meshMs, 0);
            sliceStart = System.Diagnostics.Stopwatch.GetTimestamp();
        }
        if (buildings.vertexCount != 0)
        {
            AddMesh(root, district.Trees ? "Trees" : "Buildings", buildings,
                !district.Trees && buildingMaterial != null ? DistrictFacade(district, buildingMaterial) : GetMaterial("building_" + district.Name, district.Buildings), true);
            if (buildings.subMeshCount > 1)
            {
                var renderer = root.transform.Find("Buildings").GetComponent<Renderer>();
                Material fallback = renderer.sharedMaterial;
                renderer.sharedMaterials = new[] { fallback, NeonCity50Materials.Get("StoneWarm") ?? fallback,
                    NeonCity50Materials.Get("PlasterSage") ?? fallback, NeonCity50Materials.Get("StoneCool") ?? fallback };
            }
        }
        else
            if (Application.isPlaying) UnityEngine.Object.Destroy(buildings); else UnityEngine.Object.DestroyImmediate(buildings);
        if (windows != null) AddMesh(root, "Building windows", windows, NeonFacadeWindows.Get(windowMaterial), false);
        if (roof != null) AddMesh(root, "Building roofs", roof, NeonCity50Materials.Get("Roof") ?? buildingMaterial, false);
        if (tileRoof != null) AddMesh(root, "Pitched roofs", tileRoof,
            Resources.Load<Material>("NeonRegional/ClayTiles") ?? NeonCity50Materials.Get("Roof") ?? buildingMaterial, false);
        ReportSlice(chunkX, chunkZ, "buildings", 0, SliceMs(sliceStart));
    }

    // MeshCollider's default cooking; a matching Physics.BakeMesh result is reused
    // when the collider is assigned, so the main thread no longer cooks it.
    private const MeshColliderCookingOptions DefaultCooking = MeshColliderCookingOptions.CookForFasterSimulation |
        MeshColliderCookingOptions.EnableMeshCleaning | MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.UseFastMidphase;
    private struct ColliderBakeJob : Unity.Jobs.IJob
    {
        public EntityId meshId;
        public void Execute() => Physics.BakeMesh(meshId, false, DefaultCooking);
    }
    internal static Unity.Jobs.JobHandle BakeCollider(Mesh mesh)
    {
        return Unity.Jobs.IJobExtensions.Schedule(new ColliderBakeJob { meshId = mesh.GetEntityId() });
    }
    private static double SliceMs(long start) => (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    /// <summary>Largest main-thread step of the last streamed landscape (diagnostics).</summary>
    public static double LastLandscapeSliceMs { get; private set; }
    private static void ReportSlice(int x, int z, string step, double prepareMs, double attachMs)
    {
        double worst = System.Math.Max(prepareMs, attachMs);
        LastLandscapeSliceMs = worst;
        if (worst > 20) Debug.Log($"LANDSCAPE SLICE chunk={x},{z} step={step} prepareMs={prepareMs:F1} attachMs={attachMs:F1}");
    }

    private static District FindDistrict(float x, float z)
    {
        int nearest = 0;
        float best = float.MaxValue;
        for (int i = 0; i < Districts.Length; i++)
        {
            float distance = (Districts[i].Center - new Vector2(x, z)).sqrMagnitude;
            if (distance < best) { best = distance; nearest = i; }
        }
        return Districts[nearest];
    }

    public static bool HasForest(int chunkX,int chunkZ) =>
        FindDistrict(WorldMin+(chunkX+.5f)*ChunkSize,WorldMin+(chunkZ+.5f)*ChunkSize).Trees;

    /// <summary>Height is independent of tile identity, so neighbouring borders match exactly.</summary>
    private static readonly Dictionary<Vector2Int,float> RingVertexHeights = new Dictionary<Vector2Int,float>();
    public static float GroundHeight(float x, float z)
    {
        if(NeonMapRebuildMode.Enabled)return NeonExactMapTerrain.GroundHeight(x,z);
        // The survey is deterministic. Reuse shared integer mesh vertices and ground
        // queries across cell/chunk boundaries, with a hard bound on cache memory.
        bool cache=NeonRingSite.Contains(new Vector3(x,0f,z)) && x==Mathf.Floor(x) && z==Mathf.Floor(z);
        var key=new Vector2Int((int)x,(int)z);
        if(cache && RingVertexHeights.TryGetValue(key,out float found))return found;
        float result=NeonDestinations.Grade(x,z,CalculateGroundHeight(x,z));
        if(cache && RingVertexHeights.Count<131072)RingVertexHeights[key]=result;
        return result;
    }
    // This footprint is also used by the editor's focused terrain-cache rebake.
    public static bool IsMeadowHillChunk(int x,int z)
    {
        float x0=WorldMin+x*ChunkSize,z0=WorldMin+z*ChunkSize;
        float dx=3600f-Mathf.Clamp(3600f,x0,x0+ChunkSize);
        float dz=3500f-Mathf.Clamp(3500f,z0,z0+ChunkSize);
        return dx*dx+dz*dz<2800f*2800f;
    }
#if UNITY_EDITOR
    public static float GroundHeightBeforeMeadowHillsForValidation(float x,float z)=>CalculateGroundHeight(x,z,false);
#endif
    private static float CalculateGroundHeight(float x,float z,bool meadowHills=true)
    {
        NeonRingSite.GroundOverride(x,z,out float ringHeight,out float ringWeight);
        // Fully graded road support needs no legacy mountain/noise calculation.
        if(ringWeight>=1f)return ringHeight;
        float cityDistance = Mathf.Sqrt(x * x + z * z);
        float cityFactor = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(750f, 2400f, cityDistance));
        float hills = Mathf.PerlinNoise((x + 10861f) * .00063f, (z + 7342f) * .00063f) * 48f;
        float mountainDistance = Vector2.Distance(new Vector2(x, z), new Vector2(3600f, 3500f));
        float mountain = Mathf.Pow(Mathf.Clamp01(1f - mountainDistance / 2800f), 1.7f) * 220f;
        // Broaden only the mountain district's road-to-hill transition. The old
        // 160 m shoulders compressed a 200 m hill into an almost vertical wall.
        // Smoothly restoring the original width at the region boundary keeps
        // unaffected districts and their existing terrain caches identical.
        float meadowInfluence=meadowHills?1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(2200f,2800f,mountainDistance)):0f;
        float axisHillEnd=Mathf.Lerp(160f,360f,meadowInfluence);
        float curveHillEnd=Mathf.Lerp(160f,320f,meadowInfluence);
        float feature = (hills + mountain) * cityFactor;
        // The authored city covers [-1000,1000] on both axes. A world-space
        // transition keeps its roads flat while matching adjacent chunk edges.
        float cityEdge = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
        feature *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1000f, 1160f, cityEdge));

        // Every 1 km line is a road. Flatten the entire road footprint, then gradually blend
        // to the hills; the function is identical on both sides of each chunk boundary.
        float dx = Mathf.Abs(x - Mathf.Round(x / ChunkSize) * ChunkSize);
        float dz = Mathf.Abs(z - Mathf.Round(z / ChunkSize) * ChunkSize);
        float corridor = Mathf.Min(dx, dz);
        float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(25f, axisHillEnd, corridor));
        // The 40 m flat band covers every vertex of a 20 m terrain cell
        // touched by the 14 m curved road; blending is global across chunks.
        float curveBlend = Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(40f, curveHillEnd, NeonOpenWorldRoads.ConnectorDistance(x, z)));
        blend = Mathf.Min(blend, curveBlend);
        blend = Mathf.Min(blend, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(40f, curveHillEnd, NeonPhase5A2RegionalRoads.Distance(x, z))));
        blend = Mathf.Min(blend, NeonPhase5AIntegration.GroundBlend(x, z));
        blend = Mathf.Min(blend, NeonPhase5A3Highway.GroundBlend(x, z));
        blend = Mathf.Min(blend, NeonPhase5A3ResidentialRoads.GroundBlend(x, z));
        float original=NeonPhase5A3MountainRoad.AdaptGround(x,z,feature*blend-.20f);
        return ringWeight<=0f?original:Mathf.Lerp(original,ringHeight,ringWeight);
    }

    /// <summary>
    /// Height of the rendered and collidable terrain, between grid vertices as
    /// well as on them. The mesh uses a diagonal from (0,1) to (1,0), so its
    /// surface is piecewise planar rather than the original height function.
    /// </summary>
    public static float GroundSurfaceHeight(float x, float z)
    {
        return NeonLandscapeTerrain.TryHeight(x,z,out float graded) ? graded : BaseGroundSurfaceHeight(x,z);
    }
    public static float BaseGroundSurfaceHeight(float x, float z)
    {
        if(NeonMapRebuildMode.Enabled)return NeonExactMapTerrain.SurfaceHeight(x,z);
        const float coarse=20f;
        float cellX=Mathf.Floor((x-WorldMin)/coarse)*coarse+WorldMin;
        float cellZ=Mathf.Floor((z-WorldMin)/coarse)*coarse+WorldMin;
        bool refined=NeonRingSite.RefinesTerrainCell(cellX,cellZ);
        float step=refined?2f:coarse;
        float x0=Mathf.Floor((x-WorldMin)/step)*step+WorldMin;
        float z0=Mathf.Floor((z-WorldMin)/step)*step+WorldMin;
        float u=(x-x0)/step,v=(z-z0)/step;
        float h10=TerrainCellHeight(x0+step,z0,cellX,cellZ,refined);
        float h01=TerrainCellHeight(x0,z0+step,cellX,cellZ,refined);
        if(u+v<=1f)return TerrainCellHeight(x0,z0,cellX,cellZ,refined)*(1f-u-v)+h10*u+h01*v;
        return TerrainCellHeight(x0+step,z0+step,cellX,cellZ,refined)*(u+v-1f)+h10*(1f-v)+h01*(1f-u);
    }
    private static float TerrainCellHeight(float x,float z,float cellX,float cellZ,bool refined)
    {
        if(refined)
        {
            // A fine edge meeting a coarse neighbor lies on that neighbor's exact
            // straight edge. This prevents T-junction cracks without changing its mesh.
            if(Mathf.Abs(x-cellX)<.01f&&!NeonRingSite.RefinesTerrainCell(cellX-20f,cellZ))
                return Mathf.Lerp(GroundHeight(cellX,cellZ),GroundHeight(cellX,cellZ+20f),(z-cellZ)/20f);
            if(Mathf.Abs(x-cellX-20f)<.01f&&!NeonRingSite.RefinesTerrainCell(cellX+20f,cellZ))
                return Mathf.Lerp(GroundHeight(cellX+20f,cellZ),GroundHeight(cellX+20f,cellZ+20f),(z-cellZ)/20f);
            if(Mathf.Abs(z-cellZ)<.01f&&!NeonRingSite.RefinesTerrainCell(cellX,cellZ-20f))
                return Mathf.Lerp(GroundHeight(cellX,cellZ),GroundHeight(cellX+20f,cellZ),(x-cellX)/20f);
            if(Mathf.Abs(z-cellZ-20f)<.01f&&!NeonRingSite.RefinesTerrainCell(cellX,cellZ+20f))
                return Mathf.Lerp(GroundHeight(cellX,cellZ+20f),GroundHeight(cellX+20f,cellZ+20f),(x-cellX)/20f);
        }
        return GroundHeight(x,z);
    }
    private static Mesh MakeLocallyRefinedTerrain(float x0,float z0)
    {
        var result=new Mesh[1];var steps=MakeLocallyRefinedTerrainIncremental(x0,z0,result,null);
        while(steps.MoveNext()){}
        return result[0];
    }
    /// <summary>
    /// The refined Neon Ring ground, computed in main-thread steps of about 4 ms
    /// while streaming (one call used to take 87-158 ms). Identical output;
    /// with immediate==null or immediate()==true it runs to completion at once.
    /// </summary>
    private static System.Collections.IEnumerator MakeLocallyRefinedTerrainIncremental(float x0,float z0,Mesh[] result,Func<bool> immediate)
    {
        long sliceStart=System.Diagnostics.Stopwatch.GetTimestamp();
        bool Pause()=>immediate!=null && !immediate() && SliceMs(sliceStart)>4.0;
        var vertices=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();
        for(int cellZ=0;cellZ<GridSteps;cellZ++)for(int cellX=0;cellX<GridSteps;cellX++)
        {
            float wx=x0+cellX*20f,wz=z0+cellZ*20f;
            bool refined=NeonRingSite.RefinesTerrainCell(wx,wz);int divisions=refined?10:1;float step=20f/divisions;
            int first=vertices.Count,side=divisions+1;
            for(int z=0;z<=divisions;z++)for(int x=0;x<=divisions;x++)
            {
                float px=wx+x*step,pz=wz+z*step;
                vertices.Add(new Vector3(px-x0,TerrainCellHeight(px,pz,wx,wz,refined),pz-z0));uv.Add(new Vector2(px/2f,pz/2f));
            }
            for(int z=0;z<divisions;z++)for(int x=0;x<divisions;x++)
            {
                int i=first+z*side+x;
                triangles.Add(i);triangles.Add(i+side);triangles.Add(i+1);
                triangles.Add(i+1);triangles.Add(i+side);triangles.Add(i+side+1);
            }
            if(Pause()){yield return null;sliceStart=System.Diagnostics.Stopwatch.GetTimestamp();}
        }
        var mesh=new Mesh{name="Open World Ground",indexFormat=vertices.Count>65535?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16};
        mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);
        var normals=new Vector3[vertices.Count];var tangents=new Vector4[vertices.Count];
        var sharedNormals=new Dictionary<Vector2,Vector3>();
        for(int i=0;i<vertices.Count;i++)
        {
            var p=new Vector2(x0+vertices[i].x,z0+vertices[i].z);
            if(!sharedNormals.TryGetValue(p,out Vector3 normal))
            {
                // Duplicate cell-edge vertices share this world-space derivative of
                // the actual triangulated ground, so lighting cannot expose cell seams.
                normal=new Vector3(GroundSurfaceHeight(p.x-1f,p.y)-GroundSurfaceHeight(p.x+1f,p.y),2f,
                    GroundSurfaceHeight(p.x,p.y-1f)-GroundSurfaceHeight(p.x,p.y+1f)).normalized;
                sharedNormals[p]=normal;
            }
            normals[i]=normal;Vector3 tangent=Vector3.ProjectOnPlane(Vector3.right,normal).normalized;
            tangents[i]=new Vector4(tangent.x,tangent.y,tangent.z,-1f);
            if((i&255)==255 && Pause()){yield return null;sliceStart=System.Diagnostics.Stopwatch.GetTimestamp();}
        }
        mesh.normals=normals;mesh.tangents=tangents;mesh.RecalculateBounds();
        if(!(x0<3000f || z0> -2000f))
        {
            // Same as ApplyRingGroundColors, in steps.
            var colors=new Color[vertices.Count];
            for(int i=0;i<colors.Length;i++)
            {
                colors[i]=NeonRingGroundVisual.VertexColor(x0+vertices[i].x,z0+vertices[i].z);
                if((i&255)==255 && Pause()){yield return null;sliceStart=System.Diagnostics.Stopwatch.GetTimestamp();}
            }
            mesh.colors=colors;
        }
        result[0]=mesh;
    }
    private static void ApplyRingGroundColors(Mesh mesh,float x0,float z0)
    {
        if(x0<3000f || z0> -2000f)return;
        Vector3[] positions=mesh.vertices;var colors=new Color[positions.Length];
        for(int i=0;i<positions.Length;i++)colors[i]=NeonRingGroundVisual.VertexColor(x0+positions[i].x,z0+positions[i].z);
        mesh.colors=colors;
    }
    private static Mesh MakeTerrain(float x0, float z0)
    {
        if(NeonLandscapeTile.TryMesh(x0,z0,out Mesh graded))return graded;
        if(NeonRingTerrainCache.TryClone(x0,z0,out Mesh baked))return baked;
        if(NeonRingSite.RefinesChunk(x0,z0))return MakeLocallyRefinedTerrain(x0,z0);
        int side = GridSteps + 1;
        Vector3[] vertices = new Vector3[side * side];
        Vector3[] normals = new Vector3[vertices.Length];
        Vector4[] tangents = new Vector4[vertices.Length];
        Vector2[] uv = new Vector2[vertices.Length];
        int[] triangles = new int[GridSteps * GridSteps * 6];
        for (int z = 0; z < side; z++)
        for (int x = 0; x < side; x++)
        {
            float localX = x * ChunkSize / GridSteps, localZ = z * ChunkSize / GridSteps;
            float wx = x0 + localX, wz = z0 + localZ;
            int i = z * side + x;
            vertices[i] = new Vector3(localX, GroundHeight(wx, wz), localZ);
            // World-space finite differences give matching normals on neighbouring edges.
            normals[i] = new Vector3(GroundHeight(wx - 1f, wz) - GroundHeight(wx + 1f, wz), 2f,
                GroundHeight(wx, wz - 1f) - GroundHeight(wx, wz + 1f)).normalized;
            // The existing grass material has a normal map. Derive tangent
            // orientation from the shared world-space normal so it also matches
            // across chunk boundaries (UV V points along world +Z).
            Vector3 tangent = Vector3.ProjectOnPlane(Vector3.right, normals[i]).normalized;
            tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, -1f);
            // Match the workshop grass: one repeat per two metres. World-space
            // UVs give neighbouring chunks identical texture coordinates at their edges.
            uv[i] = new Vector2(wx / 2f, wz / 2f);
        }
        int t = 0;
        for (int z = 0; z < GridSteps; z++)
        for (int x = 0; x < GridSteps; x++)
        {
            int i = z * side + x;
            triangles[t++] = i; triangles[t++] = i + side; triangles[t++] = i + 1;
            triangles[t++] = i + 1; triangles[t++] = i + side; triangles[t++] = i + side + 1;
        }
        Mesh mesh = new Mesh { name = "Open World Ground" };
        mesh.vertices = vertices; mesh.normals = normals; mesh.tangents = tangents; mesh.uv = uv; mesh.triangles = triangles;
        mesh.RecalculateBounds();ApplyRingGroundColors(mesh,x0,z0);
        return mesh;
    }

    private static Material DistrictFacade(District district, Material fallback)
    {
        string finish = district.Name switch
        {
            "Coast" or "Suburbs" => "PlasterCream",
            "Industrial" or "Harbor" => "BrickRed",
            "Airport" or "Motorsport" => "StoneCool",
            "Highway" => "BrickPale",
            _ => null
        };
        return finish == null ? fallback : NeonCity50Materials.Get(finish) ?? fallback;
    }

    private static Mesh MakeBuildings(float x0, float z0, int chunkX, int chunkZ, District district, bool addWindows,
        out Mesh windowMesh, out Mesh roofMesh, out Mesh tileRoofMesh)
    {
        if(NeonMapRebuildMode.Enabled&&!district.Trees)
        {windowMesh=null;roofMesh=null;tileRoofMesh=null;return new Mesh{name="Map rebuild: old regional placement suppressed"};}
        // Local seeded random guarantees that revisiting a tile produces the same layout.
        var random = new System.Random(74191 + chunkX * 1299709 + chunkZ * 7919);
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        var uv = new List<Vector2>();
        var tangents = new List<Vector4>();
        var windowVertices = new List<Vector3>();
        var windowTriangles = new List<int>();
        var roofs = new RegionalBatch();
        var tiles = new RegionalBatch();
        var wallSlots = new[] { triangles, new List<int>(), new List<int>(), new List<int>() };
        bool residential = district.Name is "Coast" or "Suburbs";
        for (int i = 0; i < district.Density; i++)
        {
            float x = 65f + (float)random.NextDouble() * 870f;
            float z = 65f + (float)random.NextDouble() * 870f;
            float wx = x0 + x, wz = z0 + z;
            // Keep road verges and the original garage/start area clear.
            if (Mathf.Min(x, ChunkSize - x) < 70f || Mathf.Min(z, ChunkSize - z) < 70f ||
                wx * wx + wz * wz < 250f * 250f) continue;
            float height = Mathf.Lerp(district.MinHeight, district.MaxHeight, (float)random.NextDouble());
            float width = district.Trees ? 5f : Mathf.Lerp(14f, 40f, (float)random.NextDouble());
            float depth = district.Trees ? 5f : Mathf.Lerp(14f, 45f, (float)random.NextDouble());
            // Keep each entire footprint out of the connector, with a 5 m verge.
            // Consume the existing roof draw even when rejecting an object so the
            // rest of a seeded chunk remains stable.
            bool roof = !district.Trees && random.NextDouble() > .55;
            float footprintRadius = Mathf.Sqrt(width * width + depth * depth) * .5f;
            if (NeonOpenWorldRoads.ConnectorDistance(wx, wz) < footprintRadius + 12f ||
                NeonPhase5A2RegionalRoads.Distance(wx, wz) < footprintRadius + 12f ||
                NeonPhase5AIntegration.RoadClearance(wx, wz) < footprintRadius + 5f ||
                NeonPhase5A3Highway.Clearance(wx, wz) < footprintRadius + 10f ||
                NeonPhase5A3ResidentialRoads.Clearance(wx, wz) < footprintRadius + 5f ||
                NeonPhase5A3MountainRoad.Distance(wx, wz) < footprintRadius + 20f ||
                RegionalFrontageOccupies(wx, wz, footprintRadius) ||
                NeonDestinations.Reserves(wx, wz, footprintRadius)) continue;
            bool inRing = NeonRingSite.Contains(new Vector3(wx, 0, wz));
            int finish = 0;
            if (!district.Trees && !inRing)
            {
                int seed = unchecked((chunkX * 857 + chunkZ * 619 + i * 223) * 16777619);
                int style = (seed >> 9) & 7;
                finish = residential ? style % 3 : style < 3 ? 0 : style < 6 ? 3 : 1;
                if (district.Name == "Downtown")
                {
                    float skyline = Mathf.InverseLerp(1950f, 1010f, new Vector2(wx, wz).magnitude);
                    height *= style == 7 ? .67f : Mathf.Lerp(.28f, .64f, skyline);
                }
            }
            // Preserve accepted IDs, RNG, facade, height and roof choices.
            // Reconcile only geometry/location after those original decisions.
            if (!district.Trees)
            {
                NeonExactBuildingLayout.ResolveRegional(chunkX, chunkZ, ref wx, ref wz, ref width, ref depth);
                x=wx-x0; z=wz-z0;
            }
            float ground = (inRing ? GroundHeight(wx, wz) : GroundSurfaceHeight(wx, wz)) - 2f;
            float foundation = ground;
            if (!district.Trees && !inRing)
            {
                for (int corner = 0; corner < 4; corner++)
                {
                    float cornerX = wx + ((corner & 1) == 0 ? -width : width) * .5f;
                    float cornerZ = wz + ((corner & 2) == 0 ? -depth : depth) * .5f;
                    foundation = Mathf.Min(foundation, GroundSurfaceHeight(cornerX, cornerZ) - .25f);
                }
            }
            if (district.Trees)
            {
                AddBox(vertices, triangles, uv, tangents, new Vector3(x, ground + height * .5f, z),
                    new Vector3(width, height, depth));
            }
            else
            {
                List<int> wallTriangles = wallSlots[finish];
                AddBox(vertices, wallTriangles, uv, tangents, new Vector3(x, (foundation + ground + height) * .5f, z),
                    new Vector3(width, ground + height - foundation, depth));
                if (addWindows) AddWindows(windowVertices, windowTriangles, x, z, ground, width, depth, height);
                float top = ground + height;
                if (residential && !inRing && (finish != 0 || roof))
                    RegionalDistrictGable(tiles, roofs, x, z, top, width, depth, finish == 2);
                else if (roof)
                {
                    // The atlas reads the collision boxes by vertex stride.
                    float rise = inRing ? 2f : Mathf.Clamp(height * .10f, 1.3f, 4.3f);
                    float ratio = inRing ? .6f : height > 20f ? .65f : .36f;
                    AddBox(vertices, wallTriangles, uv, tangents, new Vector3(x, top + rise, z),
                        new Vector3(width * ratio, rise * 2f, depth * ratio));
                    if (!inRing)
                        roofs.Box(new Vector3(x, top + rise * 2f + .13f, z), new Vector3(width * ratio + .23f, .26f, depth * ratio + .23f));
                }
                if (!inRing)
                {
                    roofs.Box(new Vector3(x, top + .11f, z), new Vector3(width + .36f, .24f, depth + .36f));
                    if (height >= 15f)
                    {
                        float lintel = top - 1.15f;
                        roofs.Box(new Vector3(x, lintel, z), new Vector3(width + .24f, .30f, depth + .24f));
                    }
                }
            }
        }
        Mesh mesh = new Mesh { name = "Open World District Props" };
        mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTangents(tangents);
        mesh.subMeshCount = district.Trees || (wallSlots[1].Count + wallSlots[2].Count + wallSlots[3].Count == 0) ? 1 : wallSlots.Length;
        for (int slot = 0; slot < mesh.subMeshCount; slot++) mesh.SetTriangles(wallSlots[slot], slot);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        roofMesh = roofs.Build("Open World roof caps");
        tileRoofMesh = tiles.Build("Open World pitched roofs");
        windowMesh = null;
        if (windowVertices.Count > 0)
        {
            windowMesh = new Mesh { name = "Open World Building Windows" };
            windowMesh.indexFormat = windowVertices.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            windowMesh.SetVertices(windowVertices); windowMesh.SetTriangles(windowTriangles, 0);
            NeonFacadeWindows.ApplyCoordinates(windowMesh, windowVertices, new Vector3(x0, 0, z0));
            windowMesh.RecalculateNormals(); windowMesh.RecalculateBounds();
        }
        return mesh;
    }

    private static void AddBox(List<Vector3> v, List<int> t, List<Vector2> uv, List<Vector4> tangents, Vector3 center, Vector3 size)
    {
        Vector3 half = size * .5f;
        Vector3[] corners = {
            new Vector3(-half.x,-half.y,-half.z), new Vector3(half.x,-half.y,-half.z),
            new Vector3(half.x,-half.y,half.z), new Vector3(-half.x,-half.y,half.z),
            new Vector3(-half.x,half.y,-half.z), new Vector3(half.x,half.y,-half.z),
            new Vector3(half.x,half.y,half.z), new Vector3(-half.x,half.y,half.z)
        };
        int[,] faces = { {0,3,2,1}, {4,5,6,7}, {0,1,5,4}, {1,2,6,5}, {2,3,7,6}, {3,0,4,7} };
        for (int face = 0; face < 6; face++)
        {
            int start = v.Count;
            Vector3 a = corners[faces[face, 0]], b = corners[faces[face, 1]], c = corners[faces[face, 2]];
            Vector3 normal = Vector3.Cross(c - a, b - a).normalized;
            // Side faces map horizontal distance to U and height to V; roof/floor
            // use X/Z. Three metres per repeat matches the original brick house.
            Vector3 uAxis = Mathf.Abs(normal.y) > .5f || Mathf.Abs(normal.z) > .5f ? Vector3.right : Vector3.forward;
            Vector3 vAxis = Mathf.Abs(normal.y) > .5f ? Vector3.forward : Vector3.up;
            float handedness = Vector3.Dot(Vector3.Cross(normal, uAxis), vAxis) >= 0f ? 1f : -1f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 point = center + corners[faces[face, i]];
                v.Add(point);
                uv.Add(new Vector2(Vector3.Dot(point, uAxis) / 3f, Vector3.Dot(point, vAxis) / 3f));
                tangents?.Add(new Vector4(uAxis.x, uAxis.y, uAxis.z, handedness));
            }
            t.Add(start); t.Add(start + 2); t.Add(start + 1);
            t.Add(start); t.Add(start + 3); t.Add(start + 2);
        }
    }

    // Windows are combined per chunk and have no collision. The fixed upper
    // bounds keep renderer and geometry costs predictable for tall blocks.
    private static void AddWindows(List<Vector3> vertices, List<int> triangles, float x, float z,
        float ground, float width, float depth, float height)
    {
        int floors = Mathf.Clamp(Mathf.FloorToInt(height / 4f), 1, 12);
        int acrossX = Mathf.Clamp(Mathf.FloorToInt(width / 5f), 1, 5);
        int acrossZ = Mathf.Clamp(Mathf.FloorToInt(depth / 5f), 1, 5);
        float floorStep = height / (floors + 1f);
        float windowHeight = Mathf.Min(2.5f, floorStep * .55f);
        for (int floor = 1; floor <= floors; floor++)
        {
            float y = ground + floor * floorStep;
            for (int column = 1; column <= acrossX; column++)
            {
                float step = width / (acrossX + 1f), cx = x - width * .5f + column * step;
                float half = Mathf.Min(1.6f, step * .32f), front = z - depth * .5f - .04f;
                AddWindowQuad(vertices, triangles,
                    new Vector3(cx - half, y - windowHeight * .5f, front), new Vector3(cx - half, y + windowHeight * .5f, front),
                    new Vector3(cx + half, y + windowHeight * .5f, front), new Vector3(cx + half, y - windowHeight * .5f, front));
                float rear = z + depth * .5f + .04f;
                AddWindowQuad(vertices, triangles,
                    new Vector3(cx + half, y - windowHeight * .5f, rear), new Vector3(cx + half, y + windowHeight * .5f, rear),
                    new Vector3(cx - half, y + windowHeight * .5f, rear), new Vector3(cx - half, y - windowHeight * .5f, rear));
            }
            for (int column = 1; column <= acrossZ; column++)
            {
                float step = depth / (acrossZ + 1f), cz = z - depth * .5f + column * step;
                float half = Mathf.Min(1.6f, step * .32f), side = x + width * .5f + .04f;
                AddWindowQuad(vertices, triangles,
                    new Vector3(side, y - windowHeight * .5f, cz - half), new Vector3(side, y + windowHeight * .5f, cz - half),
                    new Vector3(side, y + windowHeight * .5f, cz + half), new Vector3(side, y - windowHeight * .5f, cz + half));
                float opposite = x - width * .5f - .04f;
                AddWindowQuad(vertices, triangles,
                    new Vector3(opposite, y - windowHeight * .5f, cz + half), new Vector3(opposite, y + windowHeight * .5f, cz + half),
                    new Vector3(opposite, y + windowHeight * .5f, cz - half), new Vector3(opposite, y - windowHeight * .5f, cz - half));
            }
        }
    }

    private static void AddWindowQuad(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        int i = vertices.Count;
        vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
        triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
        triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 3);
    }

    private static void AddMesh(GameObject parent, string name, Mesh mesh, Material material, bool collider)
    {
        GameObject child = new GameObject(name);
        child.transform.SetParent(parent.transform, false);
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        child.AddComponent<MeshRenderer>().sharedMaterial = material;
        if (collider) child.AddComponent<MeshCollider>().sharedMesh = mesh;
        child.AddComponent<OpenWorldGeneratedMesh>().mesh = mesh;
    }

    private static Material GetMaterial(string key, Color color)
    {
        if (Materials.TryGetValue(key, out Material material) && material != null) return material;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        material = new Material(shader) { name = "Open World " + key, color = color };
        material.SetFloat("_Smoothness", .05f);
        Materials[key] = material;
        return material;
    }
}

/// <summary>Owns the runtime mesh so unloading a tile also releases its geometry.</summary>
public sealed class OpenWorldGeneratedMesh : MonoBehaviour
{
    public Mesh mesh;
    Unity.Jobs.JobHandle collisionPreparation;
    bool collisionPreparationPending;
    public void TrackCollisionPreparation(Unity.Jobs.JobHandle preparation)
    {
        CompleteCollisionPreparation();
        collisionPreparation = preparation; collisionPreparationPending = true;
    }
    public void CompleteCollisionPreparation()
    {
        if (!collisionPreparationPending) return;
        collisionPreparation.Complete(); collisionPreparationPending = false;
    }
    private void OnDestroy()
    {
        // This same component owns both the job fence and mesh destruction.
        // No parent/child OnDestroy ordering is required for worker safety.
        CompleteCollisionPreparation();
        if (mesh != null) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
    }
}
