using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class MeshDeformer : MonoBehaviour
{
    [Tooltip("Nur verformbares Blech zuweisen. Die Meshes benötigen Read/Write.")]
    [SerializeField] private MeshFilter[] deformableMeshes = new MeshFilter[0];
    [SerializeField, Min(.01f)] private float deformRadius = .85f;
    [SerializeField, Min(0f)] private float maxDeform = .38f;
    [Tooltip("Eindrücktiefe in Metern pro m/s Relativgeschwindigkeit am Kontaktpunkt.")]
    [SerializeField, Min(0f)] private float deformationPerVelocity = .023f;

    private sealed class Surface
    {
        public MeshFilter filter;
        public Renderer renderer;
        public Mesh source, instance;
        public Vector3[] original, vertices;
    }

    private readonly List<Surface> surfaces = new List<Surface>();
    private bool initialized;
    public bool IsDeformed { get; private set; }

    internal void Configure(MeshFilter[] filters)
    {
        ResetMeshes();
        surfaces.Clear();
        initialized = false;
        deformableMeshes = filters;
    }

    private void Start() => CaptureOriginals();

    private void CaptureOriginals()
    {
        if (initialized || deformableMeshes == null) return;
        initialized = true;
        var seen = new HashSet<MeshFilter>();
        foreach (var filter in deformableMeshes)
        {
            if (!filter || !seen.Add(filter) || !filter.sharedMesh) continue;
            if (!filter.sharedMesh.isReadable)
            {
                Debug.LogWarning("Fahrzeugdellen benötigen Read/Write am Mesh " + filter.sharedMesh.name, filter);
                continue;
            }
            surfaces.Add(new Surface { filter = filter, renderer = filter.GetComponent<Renderer>(), source = filter.sharedMesh, original = filter.sharedMesh.vertices });
        }
    }

    // impactVelocity zeigt in das Blech. Radius und maximale Dellentiefe gelten in Weltmetern.
    public void DeformAtPoint(Vector3 worldHitPoint, Vector3 impactVelocity)
    {
        CaptureOriginals();
        if (deformRadius <= 0 || maxDeform <= 0 || impactVelocity.sqrMagnitude == 0) return;
        foreach (var surface in surfaces)
        {
            var filter = surface.filter;
            if (!filter || !filter.gameObject.activeInHierarchy || !filter.transform.IsChildOf(transform)) continue;
            // Ein Modell mit LOD-Wechsel kann zwischen Start und Aufprall ein anderes Mesh einsetzen.
            if (!surface.instance && filter.sharedMesh != surface.source)
            {
                var mesh = filter.sharedMesh;
                if (!mesh || !mesh.isReadable) continue;
                surface.source = mesh;
                surface.original = mesh.vertices;
            }
            if (surface.renderer && surface.renderer.bounds.SqrDistance(worldHitPoint) >
                (deformRadius + maxDeform) * (deformRadius + maxDeform)) continue;
            var toWorld = filter.transform.localToWorldMatrix;
            var toLocal = filter.transform.worldToLocalMatrix;
            bool changed = false;
            for (int i = 0; i < surface.original.Length; i++)
            {
                Vector3 rest = toWorld.MultiplyPoint3x4(surface.original[i]);
                float distance = Vector3.Distance(worldHitPoint, rest);
                if (distance >= deformRadius) continue;
                if (surface.vertices == null) surface.vertices = (Vector3[])surface.original.Clone();
                float weight = 1f - distance / deformRadius;
                Vector3 offset = toWorld.MultiplyPoint3x4(surface.vertices[i]) - rest;
                offset += impactVelocity * (deformationPerVelocity * weight * weight);
                surface.vertices[i] = toLocal.MultiplyPoint3x4(rest + Vector3.ClampMagnitude(offset, maxDeform));
                changed = true;
            }
            if (!changed) continue;
            IsDeformed = true;
            if (!surface.instance)
            {
                // Das Import-Asset bleibt für andere Fahrzeuge und die exakte Reparatur erhalten.
                surface.instance = Instantiate(surface.source);
                surface.instance.MarkDynamic();
                filter.sharedMesh = surface.instance;
            }
            surface.instance.vertices = surface.vertices;
            surface.instance.RecalculateNormals();
            surface.instance.RecalculateBounds();
        }
    }

    public void ResetMeshes()
    {
        IsDeformed = false;
        foreach (var surface in surfaces)
        {
            if (!surface.instance) continue;
            if (surface.filter && surface.filter.sharedMesh == surface.instance)
                surface.filter.sharedMesh = surface.source;
            Destroy(surface.instance);
            surface.instance = null;
            surface.vertices = null;
        }
    }

    private void OnDestroy() => ResetMeshes();
}
