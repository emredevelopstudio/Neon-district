using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif
using Debug = UnityEngine.Debug;

// Optional streamer for scenes produced by NeonWorldChunkBake. The integrator
// must disable the old procedural streamer and include all 100 baked scenes in
// the Windows build. Unity scene activation and physics cooking are main-thread.
public sealed class NeonBakedWorldStreamer : MonoBehaviour
{
    public Transform player;
    [Range(1, 3)] public int loadRadius = 1;
    [Range(2, 5)] public int unloadRadius = 2;
    [Min(0f)] public float predictionSeconds = 8f;
    [Min(30f)] public float safetyDistance = 100f;
    public bool logDiagnostics = true;
    public float diagnosticIntervalSeconds = 30f;
    private const float Size = 1000f;
    private const float MinWorld = -5000f;
    private const string SceneFolder = "Assets/OpenWorld/Baked/Scenes/";
    private sealed class Chunk
    {
        public Scene scene;
        public bool groundReady;
    }
    private sealed class Activation
    {
        public Vector2Int key;
        public GameObject obj;
        public bool ground;
    }
    private readonly Dictionary<Vector2Int, Chunk> loaded = new Dictionary<Vector2Int, Chunk>();
    private readonly Queue<Activation> activations = new Queue<Activation>();
    private readonly HashSet<Vector2Int> failures = new HashSet<Vector2Int>();
    private readonly List<float> frameTimes = new List<float>(6000);
    private AsyncOperation loading;
    private Vector2Int loadingKey;
    private Stopwatch loadingWatch;
    private AsyncOperation unloading;
    private Vector2Int unloadingKey;
    private Rigidbody body;
    private RigidbodyConstraints originalConstraints;
    private bool held;
    private double worstActivationMs;
    private double worstLoadMs;
    private int completedLoads;
    private float nextLog;
    private bool valid;
    public int LoadedCount => loaded.Count;
    public bool SafetyHeld => held;

    public static string ScenePath(int x, int z) => $"{SceneFolder}Chunk_{x:D2}_{z:D2}.unity";

    private void Awake()
    {
        if (player == null)
        {
            var car = FindFirstObjectByType<PrototypeCarController>();
            if (car != null) player = car.transform;
        }
        body = player == null ? null : player.GetComponent<Rigidbody>();
        if (body == null)
        {
            Debug.LogError("Baked world needs a player with a Rigidbody; streaming is disabled.");
            enabled = false;
            return;
        }
        originalConstraints = body.constraints;
        valid = true;
        Hold(); // Do not allow physics to run before the start roads exist.
        nextLog = Time.realtimeSinceStartup + Mathf.Max(1f, diagnosticIntervalSeconds);
    }

    private void Update()
    {
        if (!valid || player == null) return;
        if (frameTimes.Count < 6000) frameTimes.Add(Time.unscaledDeltaTime * 1000f);
        else { frameTimes.RemoveAt(0); frameTimes.Add(Time.unscaledDeltaTime * 1000f); }
        FinishLoad();
        FinishUnload();
        ActivateOne();
        if (loading == null) StartNextLoad();
        if (unloading == null) StartNextUnload();
        if (logDiagnostics && Time.realtimeSinceStartup >= nextLog)
        {
            Debug.Log(Diagnostics());
            frameTimes.Clear();
            nextLog = Time.realtimeSinceStartup + Mathf.Max(1f, diagnosticIntervalSeconds);
        }
    }

    private void FixedUpdate()
    {
        if (!valid || body == null) return;
        if (HasSafeColliders()) Release(); else Hold();
    }

    private void Hold()
    {
        if (held || body == null) return;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.constraints = RigidbodyConstraints.FreezeAll;
        held = true;
    }
    private void Release()
    {
        if (!held || body == null) return;
        body.constraints = originalConstraints;
        body.WakeUp();
        held = false;
    }
    private bool HasSafeColliders()
    {
        Vector3 p = player.position;
        Vector3 v = body.linearVelocity;
        float d = Mathf.Clamp(Mathf.Max(safetyDistance, new Vector2(v.x, v.z).magnitude * 2f), 30f, 500f);
        // Include all cells within this square, not merely its corner cells.
        int x0 = Mathf.FloorToInt((p.x - d - MinWorld) / Size), x1 = Mathf.FloorToInt((p.x + d - MinWorld) / Size);
        int z0 = Mathf.FloorToInt((p.z - d - MinWorld) / Size), z1 = Mathf.FloorToInt((p.z + d - MinWorld) / Size);
        for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
        {
            if (!Valid(x, z)) continue; // existing world edge is a separate design issue
            var key = new Vector2Int(x, z);
            if (!loaded.TryGetValue(key, out Chunk c) || !c.groundReady || (unloading != null && unloadingKey == key)) return false;
        }
        return true;
    }

    private Vector2Int Center() => Cell(player.position);
    private Vector2Int Predicted()
    {
        Vector3 velocity = body.linearVelocity;
        Vector3 point = player.position + new Vector3(velocity.x, 0f, velocity.z) * Mathf.Max(0f, predictionSeconds);
        return Cell(point);
    }
    private static Vector2Int Cell(Vector3 p) => new Vector2Int(
        Mathf.Clamp(Mathf.FloorToInt((p.x - MinWorld) / Size), 0, 9),
        Mathf.Clamp(Mathf.FloorToInt((p.z - MinWorld) / Size), 0, 9));
    private static bool Valid(int x, int z) => x >= 0 && x < 10 && z >= 0 && z < 10 && NeonWorldBounds.StreamsChunk(x, z);
    private static int Distance(Vector2Int a, Vector2Int b) => Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));

    private void StartNextLoad()
    {
        Vector2Int center = Center(), predicted = Predicted();
        int radius = Mathf.Clamp(loadRadius, 1, 3);
        float best = float.MaxValue;
        Vector2Int selected = default;
        bool found = false;
        for (int z = 0; z < 10; z++) for (int x = 0; x < 10; x++)
        {
            var key = new Vector2Int(x, z);
            if (!Valid(x, z) || (Distance(key, center) > radius && Distance(key, predicted) > radius)) continue;
            if (loaded.ContainsKey(key) || failures.Contains(key) || (unloading != null && unloadingKey == key)) continue;
            // Nearest actual player first, with a smaller bonus for forward prediction.
            float score = Distance(key, center) * 10f + Distance(key, predicted);
            if (score >= best) continue;
            best = score; selected = key; found = true;
        }
        if (!found) return;
        string path = ScenePath(selected.x, selected.y);
        loadingKey = selected;
        loadingWatch = Stopwatch.StartNew();
#if UNITY_EDITOR
        // Test directly from the asset database without modifying global build settings.
        loading = EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Additive));
#else
        if (!Application.CanStreamedLevelBeLoaded(path))
        {
            failures.Add(selected);
            Debug.LogError("Baked chunk is missing from the build: " + path);
            return;
        }
        loading = SceneManager.LoadSceneAsync(path, LoadSceneMode.Additive);
#endif
        if (loading == null)
        {
            failures.Add(selected);
            Debug.LogError("Could not request baked scene: " + path);
        }
    }
    private void FinishLoad()
    {
        if (loading == null || !loading.isDone) return;
        loadingWatch.Stop();
        worstLoadMs = Math.Max(worstLoadMs, loadingWatch.Elapsed.TotalMilliseconds);
        completedLoads++;
        Scene scene = SceneManager.GetSceneByPath(ScenePath(loadingKey.x, loadingKey.y));
        loading = null;
        if (!scene.IsValid() || !scene.isLoaded)
        {
            failures.Add(loadingKey);
            Debug.LogError("Baked chunk load completed without a loaded scene: " + loadingKey);
            return;
        }
        GameObject holder = null;
        foreach (var root in scene.GetRootGameObjects()) if (root.name == "Baked Chunk") { holder = root; break; }
        Transform road = holder == null ? null : holder.transform.Find("Road");
        Transform landscape = holder == null ? null : holder.transform.Find("Landscape");
        Transform ground = landscape == null ? null : landscape.Find("Ground");
        if (road == null || road.GetComponent<MeshCollider>() == null || ground == null || ground.GetComponent<MeshCollider>() == null)
        {
            failures.Add(loadingKey);
            Debug.LogError("Baked chunk has missing road/ground colliders: " + loadingKey);
            SceneManager.UnloadSceneAsync(scene);
            return;
        }
        loaded.Add(loadingKey, new Chunk { scene = scene });
        // Ground first; other visual/collider groups follow one per frame.
        activations.Enqueue(new Activation { key = loadingKey, obj = ground.gameObject, ground = true });
        foreach (Transform child in landscape)
            if (child != ground) activations.Enqueue(new Activation { key = loadingKey, obj = child.gameObject });
    }
    private void ActivateOne()
    {
        while (activations.Count > 0)
        {
            Activation item = activations.Dequeue();
            if (item.obj == null || !loaded.TryGetValue(item.key, out Chunk chunk) || (unloading != null && unloadingKey == item.key)) continue;
            var watch = Stopwatch.StartNew();
            item.obj.SetActive(true);
            watch.Stop();
            worstActivationMs = Math.Max(worstActivationMs, watch.Elapsed.TotalMilliseconds);
            if (item.ground) chunk.groundReady = true;
            break;
        }
    }
    private void StartNextUnload()
    {
        Vector2Int center = Center(), predicted = Predicted();
        int keep = Mathf.Max(Mathf.Clamp(loadRadius, 1, 3) + 1, unloadRadius);
        foreach (var pair in loaded)
        {
            if (Distance(pair.Key, center) <= keep || Distance(pair.Key, predicted) <= keep) continue;
            unloadingKey = pair.Key;
            unloading = SceneManager.UnloadSceneAsync(pair.Value.scene);
            return;
        }
    }
    private void FinishUnload()
    {
        if (unloading == null || !unloading.isDone) return;
        loaded.Remove(unloadingKey);
        unloading = null;
    }
    public string Diagnostics()
    {
        var sorted = frameTimes.ToArray();
        Array.Sort(sorted);
        float p95 = Percentile(sorted, .95f), p99 = Percentile(sorted, .99f);
        float max = sorted.Length == 0 ? 0f : sorted[sorted.Length - 1];
        return $"BakedWorld: loaded={loaded.Count}, loads={completedLoads}, held={held}, frame_ms p95={p95:F1} p99={p99:F1} max={max:F1}, slowest_load_ms={worstLoadMs:F1}, slowest_activation_ms={worstActivationMs:F1}, managed_MB={GC.GetTotalMemory(false) / 1048576f:F1}";
    }
    private static float Percentile(float[] values, float p) => values.Length == 0 ? 0f : values[Mathf.Clamp(Mathf.CeilToInt(values.Length * p) - 1, 0, values.Length - 1)];
    private void OnDestroy() { if (held && body != null) body.constraints = originalConstraints; }
}

