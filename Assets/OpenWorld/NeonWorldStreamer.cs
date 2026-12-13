using System.Collections;
using System.Collections.Generic;
using System;
using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

// Procedural chunks are created incrementally on the main thread. Persistent
// scene objects are never parented to a chunk. The extra unload ring prevents
// rapid load/unload oscillation at a boundary.
public sealed class NeonWorldStreamer : MonoBehaviour
{
    public Transform player;
    public Transform ObservationTarget => NeonDroneMode.IsActive && NeonDroneMode.Active.StreamingAnchor != null
        ? NeonDroneMode.Active.StreamingAnchor : player;
    public Material roadMaterial;
    public Material groundMaterial;
    public Material treeBarkMaterial;
    public Material treeFoliageMaterial;
    public Material buildingMaterial;
    public Material windowMaterial;
    public Material cityConcreteMaterial;
    public Material cityDarkMaterial;
    public Material cityAccentMaterial;
    public Material markingMaterial;
    [Range(1, 3)] public int loadRadius = 1;
    [Range(2, 5)] public int unloadRadius = 2;
    public const float ChunkSize = 1000f;
    public const float WorldMin = -5000f;
    private readonly Dictionary<Vector2Int, GameObject> loaded = new Dictionary<Vector2Int, GameObject>();
    private static readonly HashSet<Transform> preparingRoots = new HashSet<Transform>();
    private static readonly Dictionary<Transform, PendingChunk> preparingChunks = new Dictionary<Transform, PendingChunk>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetPreparingRoots() { preparingRoots.Clear(); preparingChunks.Clear(); }
    public static bool IsPreparingTransform(Transform owner)
    {
        if (preparingRoots.Count == 0) return false;
        for (var node = owner; node != null; node = node.parent)
            if (preparingRoots.Contains(node)) return true;
        return false;
    }
    public int LoadedCount => loaded.Count;
    public bool IsChunkLoaded(Vector2Int cell) => loaded.TryGetValue(cell, out var root) && root != null && root.activeInHierarchy;
    // Cumulative diagnostic count includes forcing a partially prepared chunk
    // to finish. Ordinary incremental streaming never enters BuildProfiled.
    public int EmergencySupportCount { get; private set; }
    public bool NeighborhoodReadyAt(Vector3 position, int radius)
    {
        Vector2Int center = Cell(position);
        for (int z = center.y - radius; z <= center.y + radius; z++)
            for (int x = center.x - radius; x <= center.x + radius; x++)
                if (Valid(x, z) && (!loaded.TryGetValue(new Vector2Int(x, z), out var root) || root == null || !root.activeInHierarchy)) return false;
        return true;
    }
    // Consumers can discover newly generated chunks without walking the same
    // hierarchy again on every physics step. Changes include same-count swaps.
    public int ChunkRevision { get; private set; }
    // Cost of the last indivisible construction slice, for opt-in hitch traces.
    public double LastBuildMs { get; private set; }
    public int LastBuildFrame { get; private set; } = -1;
    public Vector2Int LastBuildCell { get; private set; }
    public string LastBuildStage { get; private set; }
    public bool HasPendingBuild => pending != null;
    // Set while an opaque transition (fast travel) covers the screen. Frame
    // pacing is invisible then, so construction runs many slices per frame
    // instead of one, and the destination neighbourhood is ready much sooner.
    public bool CoveredBurst { get; set; }
    const double CoveredBurstBudgetMs = 45.0;
    bool deferHide;
    // Inside a covered burst nothing is presented, so waiting one engine frame
    // per asynchronously instantiated building only stretches the load (a city
    // cell took ~25 s wall for ~5 s of work). Use the existing synchronous
    // urban asset path, as spawn/emergency support already does.
    bool coveredSynchronousAssets;
    sealed class PendingChunk
    {
        public Vector2Int cell;
        public GameObject root;
        public Transform rootKey;
        public readonly Dictionary<Renderer, bool> renderStates = new Dictionary<Renderer, bool>();
        public readonly List<Renderer> rendererBuffer = new List<Renderer>(128);
        public readonly Dictionary<Light, float> lightRanges = new Dictionary<Light, float>();
        public readonly List<Light> lightBuffer = new List<Light>();
        public readonly List<Behaviour> behaviourBuffer = new List<Behaviour>();
        public Transform registeredUrbanRoot;
        public bool requiresFullVisibilityScan;
        public ResourceRequest terrain;
        public IEnumerator roads;
        public IEnumerator city;
        public IEnumerator expansion;
        public IEnumerator reconciliation;
        public IEnumerator landscape;
        public OpenWorldLandscape.IncrementalLandscape landscapeBuild;
        public int stage;
        public int visibilityScans;
        public double totalMs;
    }
    PendingChunk pending;
    private readonly List<Vector2Int> pendingRemoval = new List<Vector2Int>();
    private Transform cachedTarget;
    private Rigidbody targetBody;
    private const float SafetyMargin = 20f;

    private Vector3 TargetPosition()
    {
        Transform observer = ObservationTarget;
        if (cachedTarget != observer)
        {
            cachedTarget = observer;
            targetBody = observer != null ? observer.GetComponent<Rigidbody>() : null;
        }
        return targetBody != null ? targetBody.position : observer.position;
    }
    private bool profileStreaming;
    private Vector2Int profileLastCell;
    private readonly List<ProfileSample> profilePending = new List<ProfileSample>();
    private struct ProfileSample
    {
        public int x, z, frame, loaded;
        public float beforeFrameMs;
        public double buildMs;
        public Vector3 playerPosition;
        public bool startup;
    }

    private void Awake()
    {
        roadMaterial = NeonRoadSurface.Shared;
        if (player == null)
        {
            var car = FindFirstObjectByType<PrototypeCarController>();
            if (car != null) player = car.transform;
        }
        if (player == null || roadMaterial == null || groundMaterial == null || treeBarkMaterial == null || treeFoliageMaterial == null || buildingMaterial == null || windowMaterial == null || cityConcreteMaterial == null || cityDarkMaterial == null || cityAccentMaterial == null || markingMaterial == null)
        {
            Debug.LogError("Open world requires a player and shared ground and road materials.");
            enabled = false;
            return;
        }
        // Forest matrices and trunk colliders are filtered before regional
        // buildings are instantiated. Make the accepted placement registry
        // available to both producers before their first streamed chunk.
        if(NeonMapRebuildMode.Enabled){NeonExactMapTerrain.Prepare();NeonMapUrbanLayout.Prepare();}
        else if(NeonExactRoadWorld.Enabled)NeonWorldExpansionPlan.PrepareExactBuildings();
        profileStreaming = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-stream-profile") >= 0 ||
                           NeonStartupChunks.ProfileStartup;
        if (profileStreaming)
        {
            profileLastCell = Cell(player.position);
            Debug.Log("STREAM PROFILE START: optional diagnostics enabled; chunk timings are wall time on Unity's main thread");
        }
        // Build the car's immediate support before its first physics step,
        // including both sides of a seam. Stream the remaining cells normally.
        Vector2Int c = Cell(player.position);
        for (int z = c.y - 1; z <= c.y + 1; z++)
            for (int x = c.x - 1; x <= c.x + 1; x++)
                if (Valid(x, z) && NeonStartupChunks.BuildBeforeFirstFrame(player.position, x, z, SafetyMargin))
                    BuildProfiled(x, z, true);
        StartCoroutine(Stream());
    }

    private void Update()
    {
        if (!profileStreaming || player == null) return;
        Vector2Int current = Cell(player.position);
        if (current != profileLastCell)
        {
            Debug.Log($"STREAM PROFILE CROSS: from={profileLastCell.x},{profileLastCell.y}; to={current.x},{current.y}; position={player.position.ToString("F1")}; loaded={loaded.Count}; frameMs={Time.unscaledDeltaTime * 1000f:F2}; focused={Application.isFocused}; realtime={Time.realtimeSinceStartupAsDouble:F2}");
            profileLastCell = current;
        }
        // Samples wait for the next rendered frame. Its delta contains the prior
        // frame's work, including the synchronous chunk construction.
        for (int i = profilePending.Count - 1; i >= 0; i--)
        {
            ProfileSample sample = profilePending[i];
            if (Time.frameCount <= sample.frame) continue;
            Debug.Log($"STREAM PROFILE BUILD: chunk={sample.x},{sample.z}; startup={sample.startup}; buildMs={sample.buildMs:F2}; previousFrameMs={sample.beforeFrameMs:F2}; nextFrameMs={Time.unscaledDeltaTime * 1000f:F2}; player={sample.playerPosition.ToString("F1")}; loaded={sample.loaded}; focused={Application.isFocused}; realtime={Time.realtimeSinceStartupAsDouble:F2}");
            profilePending.RemoveAt(i);
        }
    }

    // Teleports and spawn changes can move the target into unloaded territory
    // between rendered frames. Create its immediate support before physics,
    // including both sides of a seam or all four corners of an intersection.
    private void FixedUpdate()
    {
        if (player == null) return;
        Vector3 p = TargetPosition();
        int minX = Mathf.FloorToInt((p.x - SafetyMargin - WorldMin) / ChunkSize);
        int maxX = Mathf.FloorToInt((p.x + SafetyMargin - WorldMin) / ChunkSize);
        int minZ = Mathf.FloorToInt((p.z - SafetyMargin - WorldMin) / ChunkSize);
        int maxZ = Mathf.FloorToInt((p.z + SafetyMargin - WorldMin) / ChunkSize);
        for (int z = minZ; z <= maxZ; z++)
            for (int x = minX; x <= maxX; x++)
                if (Valid(x, z) && !loaded.ContainsKey(new Vector2Int(x, z))) Build(x, z);
    }

    private IEnumerator Stream()
    {
        while (true)
        {
            if (player == null) { yield return null; continue; }
            long burstStarted = Stopwatch.GetTimestamp();
            bool burst = CoveredBurst || NeonStartupChunks.BoostCoveredStreaming;
            // This coroutine always hides once at the rendered-frame boundary.
            // Emergency AdvancePending calls outside it retain their inner hide.
            deferHide = true;
            coveredSynchronousAssets = burst;
            bool frameCompleted = false;
            try
            {
                // Unregistered subtrees retain the full rendered-frame hide.
                // City facades register their complete subtree before yielding.
                while (StreamStep() && burst &&
                    (Stopwatch.GetTimestamp() - burstStarted) * 1000.0 / Stopwatch.Frequency < CoveredBurstBudgetMs) { }
                frameCompleted = true;
            }
            finally
            {
                deferHide = false;
                coveredSynchronousAssets = false;
                if (pending != null && pending.stage <= 12) HidePending(pending, !frameCompleted);
            }
            yield return null;
        }
    }

    // One unit of streaming work. Returns false when nothing could progress
    // this frame (idle, or the terrain cache is still loading asynchronously).
    private bool StreamStep()
    {
        {
            Vector3 position = TargetPosition();
            Vector2Int c = Cell(position);
            int radius = Mathf.Clamp(loadRadius, 1, 3);
            int keep = Mathf.Max(radius + 1, unloadRadius);
            if (pending != null)
            {
                // A teleport may invalidate speculative work. Never publish a
                // half-built owner, or let it satisfy neighbourhood readiness.
                if (Mathf.Max(Mathf.Abs(pending.cell.x - c.x), Mathf.Abs(pending.cell.y - c.y)) > keep + 1)
                {
                    preparingRoots.Remove(pending.rootKey);
                    preparingChunks.Remove(pending.rootKey);
                    pending.root.SetActive(false);
                    (pending.landscape as IDisposable)?.Dispose();
                    (pending.roads as IDisposable)?.Dispose(); (pending.city as IDisposable)?.Dispose();
                    (pending.expansion as IDisposable)?.Dispose();
                    (pending.reconciliation as IDisposable)?.Dispose();
                    Destroy(pending.root); pending = null;
                    return true;
                }
                return AdvancePending(false);
            }
            // Always finish the nearer ring first; within a ring prefer the
            // direction of travel. This bounded scan allocates no candidate list.
            Vector3 predicted = position;
            if (targetBody != null)
            {
                Vector3 v = targetBody.linearVelocity;
                predicted += Vector3.ClampMagnitude(new Vector3(v.x, 0f, v.z) * 4f, 500f);
            }
            bool found = false;
            int bestRing = int.MaxValue;
            float bestDistance = float.MaxValue;
            Vector2Int best = default;
            for (int z = c.y - radius; z <= c.y + radius; z++)
                for (int x = c.x - radius; x <= c.x + radius; x++)
                {
                    var key = new Vector2Int(x, z);
                    if (!Valid(x, z) || loaded.ContainsKey(key)) continue;
                    int ring = Mathf.Max(Mathf.Abs(x - c.x), Mathf.Abs(z - c.y));
                    float x0 = WorldMin + x * ChunkSize, z0 = WorldMin + z * ChunkSize;
                    float dx = predicted.x - Mathf.Clamp(predicted.x, x0, x0 + ChunkSize);
                    float dz = predicted.z - Mathf.Clamp(predicted.z, z0, z0 + ChunkSize);
                    float distance = dx * dx + dz * dz;
                    if (ring > bestRing || (ring == bestRing && distance >= bestDistance)) continue;
                    best = key; bestRing = ring; bestDistance = distance; found = true;
                }
            if (found)
            {
                // Resource IO starts asynchronously; construction then runs one
                // complete subsystem per frame instead of an entire kilometre.
                var root = new GameObject($"Preparing world cell {best.x:D2}-{best.y:D2}");
                root.transform.SetParent(transform, false);
                root.SetActive(false);
                pending = new PendingChunk { cell = best, root = root,
                    rootKey = root.transform,
                    terrain = Resources.LoadAsync<NeonLandscapeTile>($"NeonLandscapeCache/Chunk{best.x}_{best.y}") };
                preparingRoots.Add(root.transform);
                preparingChunks.Add(root.transform, pending);
                return true;
            }
            // Do not unload until the desired neighborhood is complete. The
            // extra ring prevents churn when the target crosses a seam.
            pendingRemoval.Clear();
            foreach (var pair in loaded)
                if (Mathf.Max(Mathf.Abs(pair.Key.x - c.x), Mathf.Abs(pair.Key.y - c.y)) > keep &&
                    (!NeonDroneMode.IsActive || !NeonDroneMode.Active.PinsCell(pair.Key)))
                    pendingRemoval.Add(pair.Key);
            if (pendingRemoval.Count > 0)
            {
                // Native mesh/collider destruction also runs on the main
                // thread. Retire one owner per frame after the new ring is safe.
                var key = pendingRemoval[0];
                Destroy(loaded[key]);
                loaded.Remove(key);
                ChunkRevision++;
                // Unloading never needs to be hurried behind a cover.
                return false;
            }
            return false;
        }
    }

    private void Build(int x, int z) { BuildProfiled(x, z, false); }

    private void BuildProfiled(int x, int z, bool startup)
    {
        var key = new Vector2Int(x, z);
        if (loaded.ContainsKey(key)) return;
        if (!startup) EmergencySupportCount++;
        if (pending != null && pending.cell == key)
        {
            // Only emergency support (teleport/spawn) may finish immediately.
            // Ordinary driving has a full kilometre of advance neighbourhood.
            while (pending != null) AdvancePending(true);
            return;
        }
        long startTicks = Stopwatch.GetTimestamp();
        float beforeFrameMs = profileStreaming ? Time.unscaledDeltaTime * 1000f : 0f;
        var root = new GameObject($"Chunk {x:D2}-{z:D2}");
        root.transform.SetParent(transform, false);
        OpenWorldLandscape.Generate(root.transform, x, z, groundMaterial, treeBarkMaterial, treeFoliageMaterial, buildingMaterial, windowMaterial);
        NeonOpenWorldRoads.BuildChunk(root.transform, x, z, roadMaterial, markingMaterial);
        if(!NeonMapRebuildMode.Enabled)NeonPhase5A3ResidentialRoads.BuildChunk(root.transform, x, z, roadMaterial, cityConcreteMaterial, markingMaterial);
        if (!NeonMapRebuildMode.Enabled && x == NeonPhase5AIntegration.ChunkX && z == NeonPhase5AIntegration.ChunkZ)
            NeonPhase5ARoadMeshes.Build(NeonPhase5AIntegration.PilotNetwork, root.transform, roadMaterial, cityConcreteMaterial, markingMaterial, true);
        if(NeonMapRebuildMode.Enabled)
        {
            using(NeonMapUrbanGeometryCache.BeginSynchronousAssetLoading())
            {
                var cityWork=NeonMapUrbanLayout.BuildChunk(root.transform,x,z);
                try{while(cityWork.MoveNext()){}}finally{(cityWork as IDisposable)?.Dispose();}
            }
        }
        else if (OpenWorldLandscape.IsCityChunk(x, z))
            NeonCityBuildings.Build(root.transform, x, z, buildingMaterial, cityConcreteMaterial, windowMaterial, cityDarkMaterial, cityAccentMaterial);
        if(!NeonExactRoadWorld.Enabled)
        {NeonLandscapeSurface.Build(root.transform,x,z);NeonRoadGrounding.Build(root.transform);}
        if(!NeonMapRebuildMode.Enabled)OpenWorldLandscape.BuildRegionalFrontages(root.transform, x, z, buildingMaterial, windowMaterial);
        var expansion=OpenWorldLandscape.BuildExpansion(root.transform,x,z);
        try { while(expansion.MoveNext()) {} } finally { (expansion as IDisposable)?.Dispose(); }
        // Exact asphalt and junction cuts must exist before terrain grading
        // and its cache signature are evaluated.
        if(NeonExactRoadWorld.Enabled&&!NeonMapRebuildMode.Enabled)
        {NeonLandscapeSurface.Build(root.transform,x,z);NeonRoadGrounding.Build(root.transform);}
        NeonDestinations.BuildChunk(root.transform, x, z);
        NeonFontanellesHouse.BuildChunk(root.transform, x, z);
        if(NeonExactRoadWorld.Enabled)NeonExactRoadWorld.OpenLegacySurfaces(root.transform);
        loaded.Add(new Vector2Int(x, z), root);
        ChunkRevision++;
        NeonNaturePresentation.ObservePublishedRoot(root.transform);
        RecordSlice(startTicks, key, startup ? "Spawn support" : "Emergency support");
        if (profileStreaming)
        {
            profilePending.Add(new ProfileSample {
                x = x, z = z, frame = Time.frameCount, loaded = loaded.Count,
                beforeFrameMs = beforeFrameMs,
                buildMs = (Stopwatch.GetTimestamp() - startTicks) * 1000.0 / Stopwatch.Frequency,
                playerPosition = player.position, startup = startup
            });
        }
    }
    bool AdvancePending(bool immediate)
    {
        var work = pending;
        if (work == null) return false;
        if (work.stage == 0)
        {
            if (!immediate && !work.terrain.isDone) return false;
            work.stage = 1;
        }
        int x = work.cell.x, z = work.cell.y;
        long started = Stopwatch.GetTimestamp();
        string stage = null;
        bool sliceComplete = true;
        // Keep physics inserted once. Repeated SetActive(false/true) churns
        // native collider broadphase work in the following simulation frame.
        // Rendering and readiness remain suppressed until final publication.
        work.root.SetActive(true);
        try
        {
            switch (work.stage)
            {
                case 1:
                    stage = "Landscape and trees";
                    // Sliced: terrain, asynchronously loaded/instantiated forest,
                    // then trees and buildings (was one 130-140 ms main-thread frame).
                    if (work.landscape == null)
                    {
                        work.landscapeBuild = new OpenWorldLandscape.IncrementalLandscape();
                        work.landscape = OpenWorldLandscape.GenerateIncremental(work.landscapeBuild, work.root.transform, x, z, groundMaterial, treeBarkMaterial, treeFoliageMaterial, buildingMaterial, windowMaterial);
                    }
                    work.landscapeBuild.Immediate = immediate;
                    sliceComplete = !work.landscape.MoveNext();
                    if (immediate) while (!sliceComplete) sliceComplete = !work.landscape.MoveNext();
                    break;
                case 2:
                    stage = "Road network";
                    if (work.roads == null)
                        work.roads = NeonOpenWorldRoads.BuildChunkIncremental(work.root.transform, x, z, roadMaterial, markingMaterial);
                    string roadStep = null;
                    do
                    {
                        sliceComplete = !work.roads.MoveNext();
                        if (sliceComplete) break;
                        roadStep = work.roads.Current as string;
                    }
                    while (immediate || (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency < Mathf.Clamp(Time.unscaledDeltaTime * 60f, 2f, 6f));
                    if (roadStep != null) stage += " / " + roadStep;
                    break;
                case 3:
                    stage = "Residential roads";
                    if(!NeonMapRebuildMode.Enabled)NeonPhase5A3ResidentialRoads.BuildChunk(work.root.transform, x, z, roadMaterial, cityConcreteMaterial, markingMaterial);
                    break;
                case 4:
                    stage = "Pilot roads";
                    if (!NeonMapRebuildMode.Enabled && x == NeonPhase5AIntegration.ChunkX && z == NeonPhase5AIntegration.ChunkZ)
                        NeonPhase5ARoadMeshes.Build(NeonPhase5AIntegration.PilotNetwork, work.root.transform, roadMaterial, cityConcreteMaterial, markingMaterial, true);
                    break;
                case 5:
                    stage = "City buildings";
                    if(NeonMapRebuildMode.Enabled)
                    {
                        if(work.city==null)work.city=NeonMapUrbanLayout.BuildChunk(work.root.transform,x,z);
                        using(immediate||coveredSynchronousAssets?NeonMapUrbanGeometryCache.BeginSynchronousAssetLoading():null)
                            sliceComplete=!work.city.MoveNext();
                    }
                    else if (OpenWorldLandscape.IsCityChunk(x, z))
                    {
                        if (work.city == null)
                            work.city = NeonCityBuildings.BuildIncremental(work.root.transform, x, z, buildingMaterial, cityConcreteMaterial, windowMaterial, cityDarkMaterial, cityAccentMaterial);
                        sliceComplete = !work.city.MoveNext();
                    }
                    break;
                case 6:
                    stage = "Landscape finishing";
                    if(!NeonExactRoadWorld.Enabled)NeonLandscapeSurface.Build(work.root.transform, x, z);
                    break;
                case 7:
                    stage = "Road grounding";
                    if(!NeonExactRoadWorld.Enabled)NeonRoadGrounding.Build(work.root.transform);
                    break;
                case 8:
                    stage = "Regional frontages";
                    if(!NeonMapRebuildMode.Enabled)OpenWorldLandscape.BuildRegionalFrontages(work.root.transform, x, z, buildingMaterial, windowMaterial);
                    break;
                case 9:
                    stage = "Connected infill streets and parcels";
                    if(work.expansion==null)work.expansion=OpenWorldLandscape.BuildExpansion(work.root.transform,x,z);
                    sliceComplete=!work.expansion.MoveNext();
                    if(sliceComplete&&NeonExactRoadWorld.Enabled&&!NeonMapRebuildMode.Enabled)
                    {NeonLandscapeSurface.Build(work.root.transform,x,z);NeonRoadGrounding.Build(work.root.transform);}
                    break;
                case 10:
                    stage = "World destinations";
                    NeonDestinations.BuildChunk(work.root.transform, x, z);
                    break;
                case 11:
                    stage = "Property destination";
                    NeonFontanellesHouse.BuildChunk(work.root.transform, x, z);
                    break;
                case 12:
                    stage = "Private road surface reconciliation";
                    if(NeonExactRoadWorld.Enabled)
                    {
                        if(work.reconciliation==null)work.reconciliation=NeonExactRoadWorld.OpenLegacySurfacesIncremental(work.root.transform,2.0);
                        do { sliceComplete=!work.reconciliation.MoveNext(); }
                        while(immediate&&!sliceComplete);
                        if(sliceComplete){(work.reconciliation as IDisposable)?.Dispose();work.reconciliation=null;}
                    }
                    break;
            }
            if (sliceComplete) work.stage++;
        }
        finally
        {
            if (work.stage <= 12 && !deferHide) HidePending(work, immediate);
            RecordSlice(started, work.cell, stage);
            work.totalMs += LastBuildMs;
        }
        if (work.stage <= 12) return true;
        work.root.name = $"Chunk {x:D2}-{z:D2}";
        preparingRoots.Remove(work.rootKey);
        preparingChunks.Remove(work.rootKey);
        foreach (var state in work.renderStates)
            if (state.Key != null) state.Key.forceRenderingOff = state.Value;
        foreach (var light in work.lightRanges)
            if (light.Key != null) light.Key.range = light.Value;
        foreach (var replacement in work.root.GetComponentsInChildren<NeonPhase4StreetBlock>(true))
            replacement.CommitVisualSwap();
        // Drone flight pauses fixed physics. Publish only after new collider
        // transforms are queryable; the normal driving path keeps its budget.
        if (NeonDroneMode.IsActive) Physics.SyncTransforms();
        loaded.Add(work.cell, work.root);
        ChunkRevision++;
        NeonNaturePresentation.ObservePublishedRoot(work.root.transform);
        NeonMapWorldQaIsolation.RegisterLoadedChunk(work.root);
        pending = null;
        if (profileStreaming)
            Debug.Log($"STREAM PROFILE SLICED: chunk={x},{z}; cpuTotalMs={work.totalMs:F2}; lastSliceMs={LastBuildMs:F2}; seven subsystem slices; loaded={loaded.Count}");
        return true;
    }
    void RecordSlice(long started, Vector2Int cell, string stage)
    {
        LastBuildMs = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
        LastBuildFrame = Time.frameCount; LastBuildCell = cell; LastBuildStage = stage;
    }
    static PendingChunk PreparingChunk(Transform owner)
    {
        for (var node = owner; node != null; node = node.parent)
            if (preparingChunks.TryGetValue(node, out var work)) return work;
        return null;
    }
    // The native city iterator registers its empty owner before asset IO, then
    // each complete facade subtree before yielding back to the streamer. Native
    // partial async clones remain under their existing inactive staging parent.
    public static void RegisterPendingUrbanRoot(Transform owner)
    {
        var work = PreparingChunk(owner);
        if (work == null) return;
        if (work.stage != 5 || owner.parent != work.root.transform || work.registeredUrbanRoot != null && work.registeredUrbanRoot != owner)
            work.requiresFullVisibilityScan = true;
        work.registeredUrbanRoot = owner;
        AuditPendingUrbanBehaviours(work, owner);
        HidePending(work, true);
    }
    public static void RegisterPendingUrbanContent(Transform owner)
    {
        var work = PreparingChunk(owner);
        if (work == null) return;
        if (work.registeredUrbanRoot == null || !owner.IsChildOf(work.registeredUrbanRoot))
            work.requiresFullVisibilityScan = true;
        AuditPendingUrbanBehaviours(work, owner);
        HidePendingContent(work, owner.gameObject);
    }
    static void AuditPendingUrbanBehaviours(PendingChunk work, Transform owner)
    {
        // Unknown behaviours can create delayed renderers/lights after this
        // registration. Keep the original full-frame scan for such subtrees.
        work.behaviourBuffer.Clear();
        owner.GetComponentsInChildren<Behaviour>(true, work.behaviourBuffer);
        foreach (var behaviour in work.behaviourBuffer)
            if (behaviour != null && !(behaviour is Light)) work.requiresFullVisibilityScan = true;
    }
    static void HidePending(PendingChunk work, bool force = false)
    {
        if (!force && work.stage == 5 && work.registeredUrbanRoot != null && work.registeredUrbanRoot.parent == work.root.transform && !work.requiresFullVisibilityScan &&
            NeonMapRebuildMode.Enabled && !NeonMapUrbanGeometryCache.DiagnosticLiveGeometry && !NeonUrbanSpatialStaticBatching.Enabled)
        {
            // Only the explicitly registered city branch can be unchanged.
            // Earlier landscape/road siblings may have deferred behaviours and
            // retain their complete per-frame scan, without a type whitelist.
            HidePendingContent(work, work.root, false);
            for (int i = 0; i < work.root.transform.childCount; i++)
            {
                var child = work.root.transform.GetChild(i);
                if (child != work.registeredUrbanRoot) HidePendingContent(work, child.gameObject);
            }
            return;
        }
        HidePendingContent(work, work.root);
    }
    static void HidePendingContent(PendingChunk work, GameObject root, bool includeChildren = true)
    {
        work.visibilityScans++;
        work.rendererBuffer.Clear();
        if (includeChildren) root.GetComponentsInChildren<Renderer>(true, work.rendererBuffer);
        else root.GetComponents<Renderer>(work.rendererBuffer);
        foreach (var renderer in work.rendererBuffer)
            if (!work.renderStates.ContainsKey(renderer))
            {
                work.renderStates.Add(renderer, renderer.forceRenderingOff);
                renderer.forceRenderingOff = true;
            }
        work.lightBuffer.Clear();
        if (includeChildren) root.GetComponentsInChildren<Light>(true, work.lightBuffer);
        else root.GetComponents<Light>(work.lightBuffer);
        foreach (var light in work.lightBuffer)
            if (!work.lightRanges.ContainsKey(light))
            {
                work.lightRanges.Add(light, light.range);
                light.range = 0f;
            }
    }
    void OnDestroy()
    {
        if (pending == null) return;
        preparingRoots.Remove(pending.rootKey);
        preparingChunks.Remove(pending.rootKey);
        (pending.landscape as IDisposable)?.Dispose();
        (pending.roads as IDisposable)?.Dispose(); (pending.city as IDisposable)?.Dispose();
        (pending.expansion as IDisposable)?.Dispose();
        (pending.reconciliation as IDisposable)?.Dispose();
        if (pending.root != null)
        {
            pending.root.SetActive(false);
            Destroy(pending.root);
        }
    }
    public static Vector2Int Cell(Vector3 p) => new Vector2Int(
        Mathf.Clamp(Mathf.FloorToInt((p.x - WorldMin) / ChunkSize), 0, 9),
        Mathf.Clamp(Mathf.FloorToInt((p.z - WorldMin) / ChunkSize), 0, 9));
    // Only the 7 x 7 km world (and the Neon Ring precinct) is ever built.
    private static bool Valid(int x, int z) => x >= 0 && x < 10 && z >= 0 && z < 10 && NeonWorldBounds.StreamsChunk(x, z);
}






