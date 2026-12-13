using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Exact triangle/attribute merging for immutable, opaque same-material parts.
// Every original node remains present. A changed material, property block,
// active state or local pose relinquishes the entire affected batch.
[DefaultExecutionOrder(1000)]
public sealed class NeonF82Phase2Batch : MonoBehaviour
{
    sealed class Source { public MeshRenderer renderer; public MeshFilter filter; public Matrix4x4 pose; public Mesh installed; }
    sealed class Batch { public MeshRenderer renderer; public MeshFilter filter; public Mesh[] levels; public Material material; public readonly List<Source> sources = new List<Source>(); public bool released; }
    readonly List<Batch> batches = new List<Batch>();
    readonly HashSet<string> excluded = new HashSet<string>(StringComparer.Ordinal) { "Mesh.295", "Mesh.043", "Mesh.261", "Mesh.327", "Mesh.205", "Mesh.222", "Mesh.120", "Mesh.303", "Mesh.113", "Mesh.087", "Mesh.088", "Mesh.097" };
    NeonF82GraphicsLod lod;
    Transform model;
    float nextGuard;
    public int SourceCount { get; private set; }
    public int BatchCount => batches.Count;
    public int ReleasedCount { get; private set; }
    public bool Ready { get; private set; }
    public void Configure(GameObject visual) { model = visual.transform; lod = GetComponent<NeonF82GraphicsLod>(); StartCoroutine(Prepare()); }
    IEnumerator Prepare()
    {
        // Wheel/steering rigs and tuning bindings are created by the selector
        // immediately after CreateModel. Let them establish their ownership.
        for (int i = 0; i < 4; i++) yield return null;
        if (model == null || lod == null || !lod.Ready) yield break;
        var openings = Resources.Load<NeonVehicleOpeningCatalog>("VehicleOpenings/bmw_m4_f82");
        if (openings?.panels != null) foreach (var panel in openings.panels) if (panel?.parts != null)
            foreach (var part in panel.parts) if (part != null && !string.IsNullOrEmpty(part.renderer)) excluded.Add(part.renderer);
        var fitted = Resources.Load<NeonFittedVisualCatalog>("FittedOptics/bmw_m4_f82/Catalog");
        if (fitted?.variants != null) foreach (var variant in fitted.variants) if (variant?.attachments != null)
            foreach (var attachment in variant.attachments) if (attachment != null)
            { if (!string.IsNullOrEmpty(attachment.anchor)) excluded.Add(attachment.anchor); if (attachment.hiddenRenderers != null) foreach (string name in attachment.hiddenRenderers) excluded.Add(name); }
        var groups = new Dictionary<string, Batch>();
        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer.forceRenderingOff || renderer.HasPropertyBlock() || renderer.name.StartsWith("ND_P2_Stitch_", StringComparison.Ordinal)) continue;
            bool dynamic = false;
            for (var p = renderer.transform; p != null && p != transform; p = p.parent)
            {
                string n = p.name.ToLowerInvariant();
                if (excluded.Contains(p.name) || n.Contains("steer") || n.Contains("rolling") || n.Contains("wheel") || n.Contains("needle") || n.Contains("tuning")) { dynamic = true; break; }
            }
            if (dynamic) continue;
            var filter = renderer.GetComponent<MeshFilter>(); var mesh = filter != null ? filter.sharedMesh : null;
            var materials = renderer.sharedMaterials;
            if (mesh == null || !mesh.isReadable || mesh.subMeshCount != 1 || mesh.blendShapeCount != 0 || materials.Length != 1 || materials[0] == null) continue;
            var material = materials[0]; string label = material.name.ToLowerInvariant();
            if (NeonTuningProfile.MaterialKind("bmw_m4_f82", material.name) != 0 || material.renderQueue >= 2450 ||
                label.Contains("light") || label.Contains("reflector") || label.Contains("drl") || label.Contains("glass") || label.Contains("display") ||
                material.IsKeywordEnabled("_ALPHATEST_ON") || material.IsKeywordEnabled("_ALPHATEST") || material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT")) continue;
            if (material.HasProperty("baseColorFactor") && material.GetColor("baseColorFactor").a < .999f) continue;
            Matrix4x4 pose = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            if (pose.determinant <= 0) continue;
            string key = material.GetEntityId() + "/" + renderer.shadowCastingMode + "/" + renderer.receiveShadows + "/" + renderer.renderingLayerMask + "/" + renderer.lightProbeUsage + "/" + renderer.reflectionProbeUsage;
            if (!groups.TryGetValue(key, out var batch)) { batch = new Batch { material = material }; groups.Add(key, batch); }
            batch.sources.Add(new Source { renderer = renderer, filter = filter, pose = pose, installed = mesh });
        }
        foreach (var batch in groups.Values)
        {
            if (batch.sources.Count < 2) continue;
            batch.levels = new Mesh[3];
            for (int level = 0; level < 3; level++)
            {
                var combine = new List<CombineInstance>();
                foreach (var source in batch.sources) combine.Add(new CombineInstance { mesh = lod.MeshForLevel(source.filter, level), subMeshIndex = 0, transform = source.pose });
                var mesh = new Mesh { name = "F82 exact " + batch.material.name + " LOD" + level, indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(combine.ToArray(), true, true, false); mesh.RecalculateBounds(); batch.levels[level] = mesh;
            }
            var go = new GameObject("F82 Phase2 fixed parts - " + batch.material.name); go.transform.SetParent(transform, false);
            batch.filter = go.AddComponent<MeshFilter>(); batch.filter.sharedMesh = batch.levels[lod.ActiveLevel];
            batch.renderer = go.AddComponent<MeshRenderer>(); var template = batch.sources[0].renderer;
            batch.renderer.sharedMaterial = batch.material; batch.renderer.shadowCastingMode = template.shadowCastingMode; batch.renderer.receiveShadows = template.receiveShadows;
            batch.renderer.renderingLayerMask = template.renderingLayerMask; batch.renderer.lightProbeUsage = template.lightProbeUsage; batch.renderer.reflectionProbeUsage = template.reflectionProbeUsage;
            batch.renderer.probeAnchor = model;
            foreach (var source in batch.sources) source.renderer.enabled = false;
            SourceCount += batch.sources.Count; batches.Add(batch);
        }
        Ready = true; Debug.Log("F82 PHASE2 EXACT VISIBLE BATCH sources=" + SourceCount + " batches=" + BatchCount + "; protected, tuning, wheels, lamps and mutable meshes excluded");
    }
    void LateUpdate()
    {
        if (!Ready) return;
        bool guard = Time.unscaledTime >= nextGuard; if (guard) nextGuard = Time.unscaledTime + .25f;
        var worldToModel = guard ? transform.worldToLocalMatrix : default;
        foreach (var batch in batches)
        {
            if (batch.released) continue;
            if (guard) foreach (var source in batch.sources)
            {
                bool same = source.renderer != null && source.filter != null && source.renderer.gameObject.activeInHierarchy && !source.renderer.enabled &&
                    !source.renderer.HasPropertyBlock() && source.renderer.sharedMaterial == batch.material &&
                    Close(source.pose, worldToModel * source.filter.transform.localToWorldMatrix) && source.filter.sharedMesh == lod.MeshForLevel(source.filter, lod.ActiveLevel);
                if (!same) { Release(batch); break; }
            }
            if (!batch.released && batch.filter.sharedMesh != batch.levels[lod.ActiveLevel])
                batch.filter.sharedMesh = batch.levels[lod.ActiveLevel];
        }
    }
    static bool Close(Matrix4x4 a, Matrix4x4 b) { for (int i = 0; i < 16; i++) if (Mathf.Abs(a[i] - b[i]) > .001f) return false; return true; }
    void Release(Batch batch)
    {
        if (batch.released) return; batch.released = true; ReleasedCount++;
        if (batch.renderer != null) batch.renderer.enabled = false;
        foreach (var source in batch.sources) if (source.renderer != null) source.renderer.enabled = true;
    }
    void OnDisable() { foreach (var batch in batches) Release(batch); }
    void OnDestroy() { foreach (var batch in batches) { Release(batch); if (batch.levels != null) foreach (var mesh in batch.levels) if (mesh != null) Destroy(mesh); } }
}
