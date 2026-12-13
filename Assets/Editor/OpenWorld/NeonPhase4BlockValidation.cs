#if UNITY_EDITOR
using System;
using UnityEditor.SceneManagement;
using UnityEngine;

// Editor-only structural check; no gameplay or visual-quality claim.
public static class NeonPhase4BlockValidation
{
    public static void Run()
    {
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        var parent = new GameObject("TEMP phase 4 block validation");
        NeonPhase4StreetBlock.Build(parent.transform);
        var block = parent.GetComponentInChildren<NeonPhase4StreetBlock>();
        if (block == null) throw new InvalidOperationException("PHASE4 BLOCK FAIL: baked prefab did not load");
        var lods = block.GetComponentsInChildren<LODGroup>();
        var filters = block.GetComponentsInChildren<MeshFilter>();
        if (lods.Length != 5 || filters.Length < 6)
            throw new InvalidOperationException("PHASE4 BLOCK FAIL: incomplete baked building geometry");
        foreach (float x in new[] { -17.1f, 17.1f })
        {
            var lot = GameObject.Find(x < 0 ? "Northern west frontage" : "Northern east frontage");
            var collider = lot == null ? null : lot.GetComponent<BoxCollider>();
            if (collider == null || !collider.enabled || Mathf.Abs(collider.bounds.center.x - x) > .01f ||
                Mathf.Abs(collider.bounds.center.z - 130f) > .01f ||
                Mathf.Abs(collider.bounds.center.x) - collider.bounds.extents.x <= 9f ||
                collider.bounds.min.z <= 113f)
                throw new InvalidOperationException("PHASE4 BLOCK FAIL: northern lot collider missing or overlaps road/curb at " + x);
            var volume = lot.transform.Find("Reused modular house/Building volume");
            var volumeRenderer = volume == null ? null : volume.GetComponent<Renderer>();
            var tiling = new MaterialPropertyBlock();
            if (volumeRenderer == null) throw new InvalidOperationException("PHASE4 BLOCK FAIL: northern building volume missing");
            volumeRenderer.GetPropertyBlock(tiling);
            Vector4 scale = tiling.GetVector("_BaseMap_ST");
            if (Mathf.Abs(scale.x - 6f) > .01f || Mathf.Abs(scale.y - 6f) > .01f)
                throw new InvalidOperationException("PHASE4 BLOCK FAIL: northern brick texture scale not applied");
        }
        int verified = 0;
        foreach (var renderer in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (renderer.name != "Street building") continue;
            Vector3 p = renderer.transform.position;
            if (Mathf.Abs(p.x - 17f) > .1f || (Mathf.Abs(p.z - 21f) > .1f &&
                Mathf.Abs(p.z - 41f) > .1f && Mathf.Abs(p.z - 61f) > .1f)) continue;
            var collider = renderer.GetComponent<Collider>();
            if (renderer.enabled || collider == null || !collider.enabled)
                throw new InvalidOperationException("PHASE4 BLOCK FAIL: source visual/collider swap incorrect at " + p);
            verified++;
        }
        if (verified != 3) throw new InvalidOperationException("PHASE4 BLOCK FAIL: expected three preserved building colliders, found " + verified);
        Debug.Log($"PHASE4 BLOCK PASS: three source visuals hidden, original colliders retained; two northern lots clear of road; {lods.Length} LOD groups and {filters.Length} baked mesh filters; no manual driving or visual claim");
        UnityEngine.Object.DestroyImmediate(parent);
    }
}
#endif
