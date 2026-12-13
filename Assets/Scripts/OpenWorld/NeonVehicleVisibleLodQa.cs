using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Explicit diagnostic only. LOD1 quality must be reviewed before any normal
// game integration. Materials, renderer identity, transforms and colliders stay.
public sealed class NeonVehicleVisibleLodQa : MonoBehaviour
{
    sealed class Binding
    {
        public MeshFilter filter;
        public MeshRenderer renderer;
        public Mesh original, candidate;
        public short originalForceLod;
    }
    readonly List<Binding> bindings = new List<Binding>();
    public int RendererCount => bindings.Count;
    public long OriginalTriangles { get; private set; }
    public long CandidateTriangles { get; private set; }

    public static NeonVehicleVisibleLodQa Create(Transform car)
    {
        if (!NeonSaveSystem.IsDiagnosticRun) throw new InvalidOperationException("Diagnostic save protection required");
        var result = new GameObject("Opt-in visible native LOD experiment").AddComponent<NeonVehicleVisibleLodQa>();
        result.transform.SetParent(car, false);
        return result;
    }

    public IEnumerator Prepare(Transform model)
    {
        var bank = Resources.Load<NeonVehicleMeshLodBank>("NeonF82NativeMeshLods");
        if (bank == null || bank.sourceResource != VillaVehicleSelection.ResourcePath("bmw_m4_f82"))
            throw new InvalidOperationException("Native LOD bank does not match the actual F82 resource");
        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
        {
            if (!renderer.enabled || renderer.forceRenderingOff) continue;
            var filter = renderer.GetComponent<MeshFilter>();
            var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || mesh.blendShapeCount != 0) continue;
            bool opaque = true;
            foreach (var material in renderer.sharedMaterials)
                opaque &= material != null && material.renderQueue < 2450 &&
                    !material.IsKeywordEnabled("_ALPHATEST_ON") && !material.IsKeywordEnabled("_ALPHATEST") &&
                    !material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT");
            if (!opaque) continue;
            var entry = bank.Find(mesh);
            if (entry == null || entry.lod == null || entry.lod.lodCount < 2) continue;
            bindings.Add(new Binding { filter = filter, renderer = renderer, original = mesh,
                candidate = entry.lod, originalForceLod = renderer.forceMeshLod });
            OriginalTriangles += entry.originalTriangles;
            CandidateTriangles += entry.shadowTriangles;
            if (bindings.Count % 16 == 0) yield return null;
        }
        Debug.Log($"VISIBLE NATIVE LOD QA: renderers={RendererCount}; original={OriginalTriangles}; candidate={CandidateTriangles}; normal-game activation off; visible quality unapproved");
    }

    public void SetActive(bool active)
    {
        foreach (var binding in bindings)
        {
            if (binding.filter == null || binding.renderer == null) continue;
            if (active)
            {
                if (binding.filter.sharedMesh != binding.original && binding.filter.sharedMesh != binding.candidate)
                    throw new InvalidOperationException("A diagnostic source mesh changed after preparation");
                binding.filter.sharedMesh = binding.candidate;
                binding.renderer.forceMeshLod = 1;
            }
            else if (binding.filter.sharedMesh == binding.candidate)
            {
                binding.filter.sharedMesh = binding.original;
                binding.renderer.forceMeshLod = binding.originalForceLod;
            }
        }
    }
    void OnDestroy() { SetActive(false); }
}
