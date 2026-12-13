#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// EditMode structure and collision checks. No claim of manual driving or of
// visual/performance approval. The test constructs and destroys temporary
// chunk contents; the project scene is never saved.
public static class NeonPhase43CityBlockValidation
{
    private static readonly float[] Centers = { 30.4f, 45.4f, 60.7f };
    private static readonly float[] Widths = { 14.4f, 15.6f, 15f };
    private static readonly float[] Heights = { 9f, 12f, 9f };

    public static void Run()
    {
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        var streamer = UnityEngine.Object.FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer == null || streamer.cityConcreteMaterial == null || streamer.roadMaterial == null)
            throw new InvalidOperationException("PHASE43 BLOCK FAIL: real scene streamer/materials missing");
        var chunk = new GameObject("TEMP Phase43 chunk 05-05 validation");
        chunk.transform.SetParent(streamer.transform, false);
        try
        {
            NeonOpenWorldRoads.BuildChunk(chunk.transform, 5, 5, streamer.roadMaterial, streamer.markingMaterial);
            NeonPhase4StreetBlock.Build(chunk.transform);
            Physics.SyncTransforms();
            var block = FindChild(chunk.transform, "Phase 4.3 northern street frontage");
            if (block == null) Fail("new row did not instantiate under its chunk");
            var oldLot = FindChild(chunk.transform, "Northern east frontage");
            var oldBox = oldLot == null ? null : oldLot.GetComponent<BoxCollider>();
            if (oldBox == null || !oldBox.enabled) Fail("existing north-east collider missing");

            var boxes = new List<BoxCollider>();
            for (int i = 0; i < Centers.Length; i++)
            {
                var lot = FindChild(block, "Northern row lot " + (i + 1) + " collider");
                var box = lot == null ? null : lot.GetComponent<BoxCollider>();
                if (box == null || !box.enabled || box.isTrigger) Fail("lot collider missing " + (i + 1));
                Bounds b = box.bounds;
                if (Mathf.Abs(b.center.x - Centers[i]) > .01f || Mathf.Abs(b.center.z - 125f) > .01f ||
                    Mathf.Abs(b.size.x - Widths[i]) > .01f || Mathf.Abs(b.size.z - 11.8f) > .01f ||
                    Mathf.Abs(b.size.y - Heights[i]) > .01f) Fail("unexpected lot footprint " + (i + 1));
                // The named villa/garage exclusion and the two road corridors
                // are deliberately larger than their physical surfaces.
                if (IntersectsXZ(b, -36f, -7f, -12f, 82f)) Fail("lot enters villa/garage exclusion");
                if (IntersectsXZ(b, -107f, 107f, 93f, 107f) ||
                    IntersectsXZ(b, -4f, 107f, 151f, 159f) ||
                    IntersectsXZ(b, 93f, 107f, 107f, 159f)) Fail("lot enters road corridor " + (i + 1));
                if (b.Intersects(oldBox.bounds)) Fail("lot overlaps the pre-existing north-east building");
                foreach (var prior in boxes)
                    if (StrictOverlapXZ(b, prior.bounds)) Fail("adjoining lot colliders overlap");
                boxes.Add(box);
            }

            var court = FindChild(block, "Northern row paved frontage and rear court");
            var courtCollider = court == null ? null : court.GetComponent<MeshCollider>();
            if (courtCollider == null || !courtCollider.enabled || courtCollider.sharedMesh == null) Fail("lot paving collider missing");
            int pavingSamples = 0, roadSamples = 0;
            foreach (float x in Centers)
            {
                CheckCourt(courtCollider, x, 115f, .075f); pavingSamples++;
                CheckCourt(courtCollider, x, 146f, .025f); pavingSamples++;
            }
            // Probe the middle of the proposed 8 m lane and both carriageway
            // edges. A row collider above the road is an immediate failure.
            for (float x = 24f; x <= 68f; x += 4f)
                foreach (float z in new[] {151.3f, 155f, 158.7f})
                {
                    if (Physics.CheckBox(new Vector3(x, 1f, z), new Vector3(.2f, .5f, .2f), Quaternion.identity,
                            ~0, QueryTriggerInteraction.Ignore))
                        Fail("obstruction above side street at " + x + "," + z);
                    roadSamples++;
                }

            int batchedMeshes = 0, frontVertices = 0, rearVertices = 0;
            var generated = block.GetComponentsInChildren<OpenWorldGeneratedMesh>(true);
            var meshes = new List<Mesh>();
            foreach (var lifetime in generated)
            {
                if (lifetime.mesh == null) Fail("generated mesh missing");
                meshes.Add(lifetime.mesh);
                if (!lifetime.name.StartsWith("Phase43 frontage batch", StringComparison.Ordinal)) continue;
                batchedMeshes++;
                foreach (Vector3 local in lifetime.mesh.vertices)
                {
                    Vector3 p = lifetime.transform.TransformPoint(local);
                    if (p.y < 1f || p.x < 23f || p.x > 69f) continue;
                    if (p.z >= 118f && p.z < 119f) frontVertices++;
                    if (p.z > 131f && p.z <= 132f) rearVertices++;
                }
            }
            if (batchedMeshes < 2 || frontVertices < 50 || rearVertices < 50)
                Fail("facade batches missing at street or courtyard side");

            // In EditMode the non-ExecuteAlways runtime lifetime component is
            // not guaranteed to receive OnDestroy. Clean these transient
            // meshes explicitly; runtime cleanup is a separate PlayMode check.
            UnityEngine.Object.DestroyImmediate(chunk);
            chunk = null;
            foreach (var mesh in meshes) if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh);
            Debug.Log($"PHASE43 BLOCK PASS: 3 touching non-overlapping lots, existing north-east collider preserved, {pavingSamples} paving rays, {roadSamples} side-street clearance checks, {batchedMeshes} material batches, street vertices={frontVertices}, rear vertices={rearVertices}; EditMode transient meshes cleaned explicitly; no runtime lifetime, driving, pixel-quality or FPS claim");
        }
        finally { if (chunk != null) UnityEngine.Object.DestroyImmediate(chunk); }
    }

    private static Transform FindChild(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }
    private static void CheckCourt(MeshCollider target, float x, float z, float y)
    {
        foreach (var hit in Physics.RaycastAll(new Vector3(x, 20f, z), Vector3.down, 40f))
            if (hit.collider == target && Mathf.Abs(hit.point.y - y) < .005f) return;
        Fail("paving collider missing at " + x + "," + z);
    }
    private static bool IntersectsXZ(Bounds b, float x0, float x1, float z0, float z1) =>
        b.min.x < x1 && b.max.x > x0 && b.min.z < z1 && b.max.z > z0;
    private static bool StrictOverlapXZ(Bounds a, Bounds b) =>
        a.min.x < b.max.x - .005f && a.max.x > b.min.x + .005f &&
        a.min.z < b.max.z - .005f && a.max.z > b.min.z + .005f;
    private static void Fail(string message) { throw new InvalidOperationException("PHASE43 BLOCK FAIL: " + message); }
}

// Run separately without -quit. Uses an empty temporary scene and never reads
// vehicle settings or PlayerPrefs. This verifies the actual runtime lifetime
// component, not a full streaming unload/reload cycle.
[InitializeOnLoad]
public static class NeonPhase43MeshLifetimeValidation
{
    private const string Flag = "NeonPhase43MeshLifetimeValidationRunning";
    static NeonPhase43MeshLifetimeValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SessionState.SetBool(Flag, true);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
        SessionState.SetBool(Flag, false);
        new GameObject("TEMP phase43 mesh lifetime test").AddComponent<NeonPhase43MeshLifetimeRunner>();
    }
}

public sealed class NeonPhase43MeshLifetimeRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        var chunk = new GameObject("TEMP phase43 owning chunk");
        var child = new GameObject("TEMP phase43 owned mesh");
        child.transform.SetParent(chunk.transform, false);
        var ownedMesh = new Mesh { name = "TEMP phase43 generated mesh" };
        child.AddComponent<OpenWorldGeneratedMesh>().mesh = ownedMesh;
        UnityEngine.Object.Destroy(chunk);
        // Destroy(chunk) and then Destroy(mesh) from OnDestroy are deferred.
        yield return null;
        yield return null;
        if (chunk != null || ownedMesh != null)
        {
            Debug.LogError("PHASE43 MESH LIFETIME FAIL: owned mesh survived runtime chunk destruction");
            EditorApplication.Exit(1);
        }
        else
        {
            Debug.Log("PHASE43 MESH LIFETIME PASS: runtime OpenWorldGeneratedMesh releases owned mesh after chunk destruction; empty-scene component test, no streaming-cycle claim");
            EditorApplication.Exit(0);
        }
    }
}
#endif
