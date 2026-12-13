#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;

// Opt-in headless Playmode diagnostics. The scene is never saved. Garage
// preflight prevents the existing scene bootstrap from rewriting ownership or
// selection, and the tests never commit a tuning profile.
[InitializeOnLoad]
public static class NeonPhase44StreamingValidation
{
    private const string Flag = "NeonPhase44StreamingValidation.Running";
    private const string Owned = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string Active = "NeonDistrict.Garage.ActiveVehicle.v1";
    private const string Profile = "NeonDistrict.Workshop.Profile.v1.bmw.";
    [Serializable] private sealed class OwnedData { public List<string> vehicleIds; }

    static NeonPhase44StreamingValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void RunCycles() { Begin("cycles"); }
    public static void RunFastDrive() { Begin("drive"); }

    private static void Begin(string mode)
    {
        // A separate Nitro test can arm an editor-only in-memory PlayerPrefs
        // store. Our guard must inspect the same preferences as the scene.
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
        { Debug.LogError("PHASE44 STREAM SKIP: isolated editor preferences already armed; no Playmode entered"); EditorApplication.Exit(2); return; }
        OwnedData owned;
        try { owned = JsonUtility.FromJson<OwnedData>(PlayerPrefs.GetString(Owned, "{}")); }
        catch (Exception) { owned = null; }
        if (owned == null || owned.vehicleIds == null || !owned.vehicleIds.Contains("bmw") ||
            PlayerPrefs.GetString(Active, "bmw") != "bmw")
        { Debug.LogError("PHASE44 STREAM SKIP: unsafe garage ownership or active vehicle; no Playmode entered"); EditorApplication.Exit(2); return; }
        foreach (string id in new[] { "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" })
            if (!owned.vehicleIds.Contains(id) && Resources.Load<GameObject>("GarageVehicles/" + id) != null)
            { Debug.LogError("PHASE44 STREAM SKIP: bootstrap would add garage ownership; no Playmode entered"); EditorApplication.Exit(2); return; }
        SnapshotText(Owned, "owned"); SnapshotText(Active, "active");
        for (int i = 0; i < 25; i++)
        {
            string name = Flag + ".profile." + i, key = Profile + i;
            SessionState.SetBool(name + ".exists", PlayerPrefs.HasKey(key));
            SessionState.SetInt(name + ".value", PlayerPrefs.GetInt(key, 0));
        }
        SessionState.SetString(Flag + ".mode", mode);
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    private static void SnapshotText(string key, string name)
    {
        SessionState.SetBool(Flag + "." + name + ".exists", PlayerPrefs.HasKey(key));
        SessionState.SetString(Flag + "." + name + ".value", PlayerPrefs.GetString(key, ""));
    }
    private static bool SameText(string key, string name) =>
        PlayerPrefs.HasKey(key) == SessionState.GetBool(Flag + "." + name + ".exists", false) &&
        PlayerPrefs.GetString(key, "") == SessionState.GetString(Flag + "." + name + ".value", "");
    private static bool PreferencesUnchanged()
    {
        if (!SameText(Owned, "owned") || !SameText(Active, "active")) return false;
        for (int i = 0; i < 25; i++)
        {
            string name = Flag + ".profile." + i, key = Profile + i;
            if (PlayerPrefs.HasKey(key) != SessionState.GetBool(name + ".exists", false) ||
                PlayerPrefs.GetInt(key, 0) != SessionState.GetInt(name + ".value", 0)) return false;
        }
        return true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
        var root = new GameObject("TEMP Phase44 streaming diagnostic");
        if (SessionState.GetString(Flag + ".mode", "") == "cycles") root.AddComponent<NeonPhase44CycleRunner>();
        else root.AddComponent<NeonPhase44FastDriveRunner>();
    }
    public static void Finish(bool pass, string detail)
    {
        bool unchanged = PreferencesUnchanged();
        Debug.Log("PHASE44 STREAM " + (pass && unchanged ? "PASS: " : "FAIL: ") + detail +
            "; garage and BMW profile preferences unchanged=" + unchanged);
        SessionState.SetBool(Flag, false);
        EditorApplication.Exit(pass && unchanged ? 0 : 1);
    }
}

public sealed class NeonPhase44CycleRunner : MonoBehaviour
{
    private static Transform Find(Transform parent, string name)
    {
        if (parent == null) return null;
        foreach (Transform t in parent.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }
    private static bool ValidRow(Transform chunk)
    {
        Transform row = Find(chunk, "Phase 4.3 northern street frontage");
        if (row == null || !row.gameObject.activeInHierarchy) return false;
        int count = 0;
        foreach (Transform t in chunk.GetComponentsInChildren<Transform>(true))
            if (t.name == "Phase 4.3 northern street frontage") count++;
        if (count != 1) return false;
        for (int i = 1; i <= 3; i++)
        {
            Transform lot = Find(row, "Northern row lot " + i + " collider");
            BoxCollider box = lot == null ? null : lot.GetComponent<BoxCollider>();
            if (box == null || !box.enabled || box.isTrigger) return false;
        }
        Transform court = Find(row, "Northern row paved frontage and rear court");
        MeshCollider collider = court == null ? null : court.GetComponent<MeshCollider>();
        return collider != null && collider.enabled && collider.sharedMesh != null;
    }
    private static bool RoadAt(float x, float z)
    {
        foreach (var hit in Physics.RaycastAll(new Vector3(x, 100f, z), Vector3.down, 150f))
            if (hit.collider != null && hit.collider.name.StartsWith("Roads ", StringComparison.Ordinal) &&
                Mathf.Abs(hit.point.y - NeonOpenWorldRoads.RoadHeight) < .04f) return true;
        return false;
    }
    private static void Teleport(Rigidbody body, Vector3 position, Quaternion rotation)
    {
        body.position = position; body.rotation = rotation;
        body.transform.SetPositionAndRotation(position, rotation);
        Physics.SyncTransforms();
    }
    private IEnumerator Start()
    {
        yield return null;
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var body = car == null ? null : car.GetComponent<Rigidbody>();
        var selection = car == null ? null : car.GetComponent<VillaVehicleSelection>();
        if (streamer == null || !streamer.enabled || car == null || body == null || selection == null ||
            selection.ActiveVehicleId != "bmw" || streamer.player != car.transform)
        { NeonPhase44StreamingValidation.Finish(false, "cycles: expected streamer or protected BMW fixture unavailable"); yield break; }
        int keep = Mathf.Max(Mathf.Clamp(streamer.loadRadius, 1, 3) + 1, streamer.unloadRadius);
        if (keep >= 5)
        { NeonPhase44StreamingValidation.Finish(false, "cycles: unload radius spans remote test cell"); yield break; }
        Vector3 initial = body.position; Quaternion rotation = body.rotation;
        car.enabled = false;
        if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
        body.isKinematic = true;
        long first = 0, last = 0, low = long.MaxValue, high = 0;
        for (int cycle = 1; cycle <= 3; cycle++)
        {
            Transform oldChunk = streamer.transform.Find("Chunk 05-05");
            if (!ValidRow(oldChunk))
            { NeonPhase44StreamingValidation.Finish(false, "cycles: initial/reloaded row missing at cycle " + cycle); yield break; }
            var owned = new List<Mesh>();
            Transform oldRow = Find(oldChunk, "Phase 4.3 northern street frontage");
            foreach (var item in oldRow.GetComponentsInChildren<OpenWorldGeneratedMesh>(true))
                if (item.mesh != null) owned.Add(item.mesh);
            if (owned.Count == 0)
            { NeonPhase44StreamingValidation.Finish(false, "cycles: no owned meshes at cycle " + cycle); yield break; }
            Teleport(body, new Vector3(-4500f, 3f, -4500f), rotation);
            float deadline = Time.realtimeSinceStartup + 90f;
            while (oldChunk != null && Time.realtimeSinceStartup < deadline) yield return null;
            if (oldChunk != null)
            { NeonPhase44StreamingValidation.Finish(false, "cycles: unload timeout at cycle " + cycle); yield break; }
            yield return null; yield return null;
            foreach (Mesh mesh in owned) if (mesh != null)
            { NeonPhase44StreamingValidation.Finish(false, "cycles: generated mesh survived unload at cycle " + cycle); yield break; }
            Teleport(body, initial, rotation);
            deadline = Time.realtimeSinceStartup + 90f;
            Transform next = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                next = streamer.transform.Find("Chunk 05-05");
                if (ValidRow(next)) break;
                yield return null;
            }
            Physics.SyncTransforms();
            if (!ValidRow(next) || !RoadAt(40f, 155f))
            { NeonPhase44StreamingValidation.Finish(false, "cycles: row or side-road collider missing at cycle " + cycle); yield break; }
            // Allow the desired neighborhood to settle before recording a
            // comparable diagnostic sample; this is not process/GPU memory.
            yield return new WaitForSecondsRealtime(1f);
            long allocated = Profiler.GetTotalAllocatedMemoryLong();
            if (cycle == 1) first = allocated;
            last = allocated; low = Math.Min(low, allocated); high = Math.Max(high, allocated);
            Debug.Log($"PHASE44 STREAM CYCLE: cycle={cycle}; loaded={streamer.LoadedCount}; unityAllocatedMiB={allocated / 1048576f:F2}; managedMiB={GC.GetTotalMemory(false) / 1048576f:F2}");
        }
        NeonPhase44StreamingValidation.Finish(true,
            $"cycles: 3 unload/reload cycles with row/colliders and mesh release; Unity allocated MiB first={first / 1048576f:F2} last={last / 1048576f:F2} range={low / 1048576f:F2}..{high / 1048576f:F2}; explicit teleports; not a driving, long-soak or FPS test");
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonPhase44FastDriveRunner : MonoBehaviour
{
    private PrototypeCarController car;
    private NeonWorldStreamer streamer;
    private Rigidbody body;
    private FieldInfo throttle, steering, brake, handbrake;
    private double started, nextSample;
    private Vector2Int previousCell;
    private readonly HashSet<Vector2Int> cells = new HashSet<Vector2Int>();
    private int roadSamples, missingRoad, fixedSteps, groundedSteps, fastCrossings;
    private float maxSpeed, maxX, nextProgress = 500f;
    private bool done;

    private void Start()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        streamer = FindFirstObjectByType<NeonWorldStreamer>();
        body = car == null ? null : car.GetComponent<Rigidbody>();
        var selection = car == null ? null : car.GetComponent<VillaVehicleSelection>();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        Type type = typeof(PrototypeCarController);
        throttle = type.GetField("throttle", flags); steering = type.GetField("steering", flags);
        brake = type.GetField("braking", flags); handbrake = type.GetField("handbraking", flags);
        if (car == null || body == null || streamer == null || !streamer.enabled || streamer.player != car.transform ||
            selection == null || selection.ActiveVehicleId != "bmw" || throttle == null || steering == null || brake == null || handbrake == null)
        { End(false, "drive: expected protected car, streamer or input fields unavailable"); return; }
        started = Time.realtimeSinceStartupAsDouble;
        previousCell = NeonWorldStreamer.Cell(body.position); cells.Add(previousCell);
        Debug.Log("PHASE44 FAST DRIVE START: actual WheelCollider physics with injected controller fields, no teleport; not manual input");
    }
    private void LateUpdate()
    {
        if (done || car == null) return;
        Vector3 p = body.position;
        float heading = Mathf.DeltaAngle(0f, body.rotation.eulerAngles.y);
        float correction = Mathf.Clamp(-.035f * p.x - .012f * heading - .015f * body.linearVelocity.x, -.35f, .35f);
        throttle.SetValue(car, 1f); steering.SetValue(car, correction);
        brake.SetValue(car, false); handbrake.SetValue(car, false);
        float speed = car.SpeedKmh; maxSpeed = Mathf.Max(maxSpeed, speed); maxX = Mathf.Max(maxX, Mathf.Abs(p.x));
        Vector2Int cell = NeonWorldStreamer.Cell(p);
        cells.Add(cell);
        if (cell != previousCell)
        {
            if (speed >= 100f) fastCrossings++;
            Debug.Log($"PHASE44 FAST CROSS: from={previousCell} to={cell}; speedKmh={speed:F1}; loaded={streamer.LoadedCount}");
            previousCell = cell;
        }
        double now = Time.realtimeSinceStartupAsDouble;
        if (now >= nextSample)
        {
            nextSample = now + .2;
            roadSamples++;
            if (!RoadAhead(p)) missingRoad++;
        }
        if (p.z >= nextProgress)
        {
            Debug.Log($"PHASE44 FAST PROGRESS: z={p.z:F1}; x={p.x:F1}; speedKmh={speed:F1}; loaded={streamer.LoadedCount}; roadSamples={roadSamples}; missingRoad={missingRoad}");
            nextProgress += 500f;
        }
        if (p.y < -5f) End(false, "drive: vehicle fell below world");
        else if (p.z > 150f && Mathf.Abs(p.x) > 12f) End(false, "drive: vehicle left straight road corridor");
        else if (p.z >= 2200f)
            End(missingRoad == 0 && cells.Count >= 3 && fastCrossings >= 2 && fixedSteps > 0 && groundedSteps >= fixedSteps * .9f,
                "drive: reached 2200m; requires >=2 crossings at >=100 km/h, >=3 cells, no missing road probes and >=90% grounded steps");
        else if (now - started > 240) End(false, "drive: timeout before reaching 2200m");
    }
    private void FixedUpdate()
    {
        if (done || car == null || car.wheels == null) return;
        fixedSteps++;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _))
            { groundedSteps++; break; }
    }
    private static bool RoadAhead(Vector3 p)
    {
        foreach (var hit in Physics.RaycastAll(new Vector3(0f, 100f, p.z + 35f), Vector3.down, 150f))
            if (hit.collider != null && (hit.collider.name.StartsWith("Roads ", StringComparison.Ordinal) ||
                hit.collider.name == "Original workshop road" || hit.collider.name == "Road") &&
                Mathf.Abs(hit.point.y - NeonOpenWorldRoads.RoadHeight) < .04f) return true;
        return false;
    }
    private void End(bool pass, string detail)
    {
        if (done) return;
        done = true;
        double elapsed = started == 0 ? 0 : Time.realtimeSinceStartupAsDouble - started;
        NeonPhase44StreamingValidation.Finish(pass,
            $"{detail}; position={(body == null ? "unavailable" : body.position.ToString("F2"))}; elapsed={elapsed:F1}s; maxSpeed={maxSpeed:F1}km/h; maxAbsX={maxX:F1}m; cells={cells.Count}; fastCrossings={fastCrossings}; roadSamples={roadSamples}; missingRoad={missingRoad}; groundedSteps={groundedSteps}/{fixedSteps}; Unity allocated MiB={Profiler.GetTotalAllocatedMemoryLong() / 1048576f:F2}; headless editor, injected controls, no teleport, not keyboard or GPU FPS");
    }
}
#endif
