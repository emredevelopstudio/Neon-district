#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// One explicitly teleported unload/reload cycle; no real or automated driving.
// The scene is never saved and PlayerPrefs are never intentionally written.
[InitializeOnLoad]
public static class NeonPhase43StreamingValidation
{
    private const string Flag = "NeonPhase43StreamingValidation.Running";
    private const string Owned = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string Active = "NeonDistrict.Garage.ActiveVehicle.v1";
    [Serializable] private sealed class OwnedData { public List<string> vehicleIds; }
    static NeonPhase43StreamingValidation() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        OwnedData data;
        try { data = JsonUtility.FromJson<OwnedData>(PlayerPrefs.GetString(Owned, "{}")); }
        catch (Exception) { data = null; }
        if (data == null || data.vehicleIds == null || !data.vehicleIds.Contains("bmw") ||
            PlayerPrefs.GetString(Active, "bmw") != "bmw")
        { Debug.LogError("PHASE43 STREAM SKIP: scene bootstrap could change garage preferences"); EditorApplication.Exit(2); return; }
        foreach (string id in new[] { "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" })
            if (!data.vehicleIds.Contains(id) && Resources.Load<GameObject>("GarageVehicles/" + id) != null)
            { Debug.LogError("PHASE43 STREAM SKIP: scene bootstrap could add vehicle ownership"); EditorApplication.Exit(2); return; }
        Snapshot(Owned, "owned"); Snapshot(Active, "active");
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Snapshot(string key, string name)
    {
        SessionState.SetBool(Flag + "." + name + ".exists", PlayerPrefs.HasKey(key));
        SessionState.SetString(Flag + "." + name + ".value", PlayerPrefs.GetString(key, ""));
    }
    private static bool Same(string key, string name) =>
        PlayerPrefs.HasKey(key) == SessionState.GetBool(Flag + "." + name + ".exists", false) &&
        PlayerPrefs.GetString(key, "") == SessionState.GetString(Flag + "." + name + ".value", "");
    private static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Flag, false))
            new GameObject("TEMP streaming reload validation").AddComponent<NeonPhase43StreamingRunner>();
    }
    public static void Finish(bool pass, string detail)
    {
        bool unchanged = Same(Owned, "owned") && Same(Active, "active");
        Debug.Log("PHASE43 STREAM " + (pass && unchanged ? "PASS: " : "FAIL: ") + detail +
            "; garage preferences unchanged=" + unchanged +
            "; explicit setup teleports, no driving, no speed or FPS claim");
        SessionState.SetBool(Flag, false);
        EditorApplication.Exit(pass && unchanged ? 0 : 1);
    }
}

public sealed class NeonPhase43StreamingRunner : MonoBehaviour
{
    private static Transform Descendant(Transform root, string name)
    {
        if (root == null) return null;
        foreach (var child in root.GetComponentsInChildren<Transform>(true))
            if (child.name == name) return child;
        return null;
    }
    private static bool RowValid(Transform row)
    {
        if (row == null || !row.gameObject.activeInHierarchy) return false;
        for (int i = 1; i <= 3; i++)
        {
            var lot = Descendant(row, "Northern row lot " + i + " collider");
            var box = lot == null ? null : lot.GetComponent<BoxCollider>();
            if (box == null || !box.enabled || box.isTrigger) return false;
        }
        var court = Descendant(row, "Northern row paved frontage and rear court");
        var pavement = court == null ? null : court.GetComponent<MeshCollider>();
        if (pavement == null || !pavement.enabled || pavement.sharedMesh == null) return false;
        int visible = 0;
        foreach (var renderer in row.GetComponentsInChildren<MeshRenderer>(true))
            if (renderer.enabled && renderer.gameObject.activeInHierarchy) visible++;
        return visible >= 2;
    }
    private static void Teleport(Rigidbody body, Vector3 position, Quaternion rotation)
    {
        if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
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
        { NeonPhase43StreamingValidation.Finish(false, "main streamer or protected BMW fixture unavailable"); yield break; }
        int keep = Mathf.Max(Mathf.Clamp(streamer.loadRadius, 1, 3) + 1, streamer.unloadRadius);
        if (keep >= 5)
        { NeonPhase43StreamingValidation.Finish(false, "configured unload radius spans the test world; no reliable remote cell"); yield break; }
        var oldChunk = streamer.transform.Find("Chunk 05-05");
        var oldRow = Descendant(oldChunk, "Phase 4.3 northern street frontage");
        if (!RowValid(oldRow))
        { NeonPhase43StreamingValidation.Finish(false, "initial chunk or row/colliders missing"); yield break; }
        var ownedMeshes = new List<Mesh>();
        foreach (var item in oldRow.GetComponentsInChildren<OpenWorldGeneratedMesh>(true))
            if (item.mesh != null) ownedMeshes.Add(item.mesh);
        if (ownedMeshes.Count == 0)
        { NeonPhase43StreamingValidation.Finish(false, "generated row meshes unavailable"); yield break; }

        Vector3 originalPosition = body.position;
        Quaternion originalRotation = body.rotation;
        bool originalKinematic = body.isKinematic;
        bool originalCarEnabled = car.enabled;
        car.enabled = false;
        if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
        body.isKinematic = true;
        Teleport(body, new Vector3(-4500f, 3f, -4500f), originalRotation);
        Debug.Log("PHASE43 STREAM: explicit setup teleport from start to cell (0,0), waiting for chunk (5,5) unload");
        float deadline = Time.realtimeSinceStartup + 90f;
        while (oldChunk != null && Time.realtimeSinceStartup < deadline) yield return null;
        if (oldChunk != null)
        { NeonPhase43StreamingValidation.Finish(false, "chunk did not unload before timeout"); yield break; }
        yield return null; yield return null;
        foreach (var mesh in ownedMeshes)
            if (mesh != null)
            { NeonPhase43StreamingValidation.Finish(false, "a generated row mesh survived chunk unload"); yield break; }

        Teleport(body, originalPosition, originalRotation);
        Debug.Log("PHASE43 STREAM: explicit setup teleport back to start, waiting for chunk (5,5) reload");
        deadline = Time.realtimeSinceStartup + 90f;
        Transform newChunk = null, newRow = null;
        while (Time.realtimeSinceStartup < deadline)
        {
            newChunk = streamer.transform.Find("Chunk 05-05");
            newRow = Descendant(newChunk, "Phase 4.3 northern street frontage");
            if (RowValid(newRow)) break;
            yield return null;
        }
        if (!RowValid(newRow) || newChunk == oldChunk)
        { NeonPhase43StreamingValidation.Finish(false, "chunk or row/colliders did not reload"); yield break; }
        int rowCount = 0;
        foreach (var item in newChunk.GetComponentsInChildren<Transform>(true))
            if (item.name == "Phase 4.3 northern street frontage") rowCount++;
        Physics.SyncTransforms();
        bool road = false;
        foreach (var hit in Physics.RaycastAll(new Vector3(40f, 20f, 155f), Vector3.down, 40f))
            if (hit.collider != null && hit.collider.name.StartsWith("Roads ", StringComparison.Ordinal) &&
                Mathf.Abs(hit.point.y - NeonOpenWorldRoads.RoadHeight) < .01f) road = true;
        if (rowCount != 1 || !road)
        { NeonPhase43StreamingValidation.Finish(false, "reloaded row duplicated or side-road collider absent"); yield break; }
        body.isKinematic = originalKinematic; car.enabled = originalCarEnabled;
        NeonPhase43StreamingValidation.Finish(true,
            "one (5,5) chunk unload/reload; new row and three building colliders, paved court, road collider and generated-mesh release verified");
    }
}
#endif
