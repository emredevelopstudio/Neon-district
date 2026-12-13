using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Explicit diagnostic only. Original visible geometry, materials, transforms
// and colliders stay untouched. Native Unity LOD meshes supply shadows only.
public sealed class NeonVehicleShadowProxyQa : MonoBehaviour
{
    sealed class Binding { public MeshRenderer source, proxy; public ShadowCastingMode original; }
    readonly List<Binding> bindings = new List<Binding>();
    readonly List<GameObject> outputs = new List<GameObject>();
    readonly List<Mesh> packedMeshes = new List<Mesh>();
    public long OriginalTriangles { get; private set; }
    public long ProxyTriangles { get; private set; }
    public int RendererCount => bindings.Count;
    public static NeonVehicleShadowProxyQa Create(Transform car)
    {
        var result = new GameObject("Opt-in native mesh LOD shadow experiment").AddComponent<NeonVehicleShadowProxyQa>();
        result.transform.SetParent(car, false); return result;
    }
    public IEnumerator Prepare(Transform model)
    {
        bool packed = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-compact-shadow-meshes") >= 0;
        var bank = Resources.Load<NeonVehicleMeshLodBank>("NeonF82NativeMeshLods");
        if (bank == null) throw new InvalidOperationException("Bake the opt-in F82 native LOD bank before this diagnostic");
        string expectedResource = VillaVehicleSelection.ResourcePath("bmw_m4_f82");
        if (bank.sourceResource != expectedResource)
            throw new InvalidOperationException("Shadow bank resource mismatch: baked=" + bank.sourceResource + "; selected=" + expectedResource);
        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
        {
            if (!renderer.enabled || renderer.forceRenderingOff || renderer.shadowCastingMode != ShadowCastingMode.On) continue;
            var filter = renderer.GetComponent<MeshFilter>(); var source = filter != null ? filter.sharedMesh : null;
            if (source == null || source.blendShapeCount != 0 || source.name.IndexOf("needle", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            bool opaque = true;
            foreach (var material in renderer.sharedMaterials)
                opaque &= material != null && material.renderQueue < 2450 && !material.IsKeywordEnabled("_ALPHATEST_ON") &&
                    !material.IsKeywordEnabled("_ALPHATEST") && !material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT");
            if (!opaque) continue;
            var entry = bank.Find(source);
            if (entry == null || entry.lod == null || entry.lod.lodCount < 2) continue;
            var owner = new GameObject("Native LOD shadow only / " + renderer.name);
            owner.layer = renderer.gameObject.layer; owner.transform.SetParent(renderer.transform, false);
            Mesh shadowMesh = packed ? NeonShadowMeshPackingQa.Extract(entry.lod, 1) : entry.lod;
            if (packed) packedMeshes.Add(shadowMesh);
            owner.AddComponent<MeshFilter>().sharedMesh = shadowMesh;
            var output = owner.AddComponent<MeshRenderer>(); output.sharedMaterials = renderer.sharedMaterials;
            output.shadowCastingMode = ShadowCastingMode.ShadowsOnly; output.receiveShadows = false;
            output.forceMeshLod = packed ? (short)0 : (short)1;
            output.lightProbeUsage = LightProbeUsage.Off; output.reflectionProbeUsage = ReflectionProbeUsage.Off;
            output.enabled = false; outputs.Add(owner);
            bindings.Add(new Binding { source = renderer, proxy = output, original = renderer.shadowCastingMode });
            OriginalTriangles += entry.originalTriangles; ProxyTriangles += entry.shadowTriangles;
            if (bindings.Count % 16 == 0) yield return null;
        }
        Debug.Log($"NATIVE SHADOW LOD QA: renderers={RendererCount}; originalTriangles={OriginalTriangles}; proxyTriangles={ProxyTriangles}; nativeLOD=1; visible meshes/materials/colliders unchanged; no normal-game activation");
        Debug.Log("SHADOW PACKING QA: enabled=" + packed + "; identical LOD1 oriented surfaces and vertex attributes; compact single-LOD buffers; source bounds retained");
    }
    public void SetActive(bool active)
    {
        foreach (var binding in bindings)
        {
            if (binding.source != null) binding.source.shadowCastingMode = active ? ShadowCastingMode.Off : binding.original;
            if (binding.proxy != null) binding.proxy.enabled = active && binding.source != null && binding.source.enabled && !binding.source.forceRenderingOff;
        }
    }
    void OnDestroy() { SetActive(false); foreach (var output in outputs) if (output != null) Destroy(output); foreach (var mesh in packedMeshes) if (mesh != null) Destroy(mesh); }
}
