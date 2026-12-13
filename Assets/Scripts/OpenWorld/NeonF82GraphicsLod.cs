using System;
using System.Collections.Generic;
using UnityEngine;

// Swaps geometry on the existing visual rig. Renderers, materials, transforms,
// lamps, tuning bindings and WheelColliders retain their existing owners.
public sealed class NeonF82GraphicsLod : MonoBehaviour
{
    public const string Phase1Resource = "F82Graphics/f82_lod0";
    public const string Phase2Resource = "F82GraphicsPhase2/f82_lod0";
    public static bool Phase1Reference => Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-f82-phase1") >= 0;
    public static bool Phase2Available => !Phase1Reference && Resources.Load<GameObject>(Phase2Resource) != null &&
        Resources.Load<GameObject>("F82GraphicsPhase2/f82_lod1") != null && Resources.Load<GameObject>("F82GraphicsPhase2/f82_lod2") != null;
    public static string Resource => Phase2Available ? Phase2Resource : Phase1Resource;
    private const float NearDistance = 10f, HighThreshold = .30f, MediumThreshold = .11f, Hysteresis = .12f;
    private sealed class Binding
    {
        public MeshFilter filter;
        public Mesh[] levels;
        public Mesh installed;
        public bool externalOwner;
    }

    private readonly List<Binding> bindings = new List<Binding>();
    private readonly Dictionary<MeshFilter, Binding> bindingByFilter = new Dictionary<MeshFilter, Binding>();
    private readonly HashSet<string> openingParts = new HashSet<string>(StringComparer.Ordinal);
    private readonly long[] triangles = new long[3];
    private Camera view;
    private PrototypeFollowCamera follow;
    private Vector3 localCentre;
    private float localHeight, nextCheck;
    private int forcedLevel = -1;
    private bool configured, drivingModel;
    private static readonly bool originalRequested = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-f82-original") >= 0;

    // The original source remains available for reproducible comparison runs.
    public static bool OriginalRequested => originalRequested;
    public int ActiveLevel { get; private set; }
    public bool Ready => configured;
    public int SwappableMeshCount => bindings.Count;
    public long ActiveTriangleCount => triangles[ActiveLevel];
    public long TriangleCount(int level) => level >= 0 && level < triangles.Length ? triangles[level] : 0;

    public void Configure(GameObject importedModel)
    {
        if (configured || importedModel == null || OriginalRequested) return;
        string folder = Phase2Available ? "F82GraphicsPhase2/" : "F82Graphics/";
        var low = Resources.Load<GameObject>(folder + "f82_lod1");
        var lowest = Resources.Load<GameObject>(folder + "f82_lod2");
        if (low == null || lowest == null) { Reject("lower-detail assets missing"); return; }
        if (!TryIndex(low.transform, out var level1) || !TryIndex(lowest.transform, out var level2))
        { Reject("ambiguous imported node paths"); return; }

        var openings = Resources.Load<NeonVehicleOpeningCatalog>("VehicleOpenings/bmw_m4_f82");
        if (openings != null && openings.panels != null)
            foreach (var panel in openings.panels)
                if (panel != null && panel.parts != null)
                    foreach (var part in panel.parts)
                        if (part != null && !string.IsNullOrEmpty(part.renderer)) openingParts.Add(part.renderer);

        var source = importedModel.GetComponentsInChildren<MeshFilter>(true);
        var staged = new List<Binding>();
        foreach (var filter in source)
        {
            Mesh original = filter.sharedMesh;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (original == null || renderer == null) continue;
            bool visible = renderer.enabled && renderer.gameObject.activeInHierarchy;
            if (Protected(filter, renderer))
            {
                long count = CountTriangles(original);
                if (visible) for (int i = 0; i < triangles.Length; ++i) triangles[i] += count;
                continue;
            }
            string path = RelativePath(filter.transform, importedModel.transform);
            if (!level1.TryGetValue(path, out var target1) || !level2.TryGetValue(path, out var target2) ||
                !Compatible(original, target1.sharedMesh) || !Compatible(original, target2.sharedMesh) ||
                !MaterialsMatch(renderer, target1.GetComponent<MeshRenderer>()) ||
                !MaterialsMatch(renderer, target2.GetComponent<MeshRenderer>()))
            { Reject("mesh/material layout mismatch: " + path); return; }
            Mesh[] levels = { original, target1.sharedMesh, target2.sharedMesh };
            staged.Add(new Binding { filter = filter, levels = levels, installed = original });
            if (visible) for (int i = 0; i < levels.Length; ++i) triangles[i] += CountTriangles(levels[i]);
        }
        if (staged.Count == 0) { Reject("no compatible visual meshes"); return; }
        bindings.AddRange(staged);
        bool first = true;
        Bounds bounds = default;
        foreach (var renderer in importedModel.GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            if (first) { bounds = renderer.bounds; first = false; }
            else bounds.Encapsulate(renderer.bounds);
        }
        if (first) { Reject("visible bounds missing"); return; }
        localCentre = transform.InverseTransformPoint(bounds.center);
        localHeight = bounds.size.y / Mathf.Max(.0001f, Mathf.Abs(transform.lossyScale.y));
        drivingModel = name == "Selected car - bmw_m4_f82";
        configured = true;
        foreach (var binding in bindings) bindingByFilter.Add(binding.filter, binding);
        ActiveLevel = 0;
        Debug.Log("F82 visual LOD ready: " + bindings.Count + " mesh bindings; protected lamp, glazing and display meshes unchanged; triangles " +
            triangles[0] + "/" + triangles[1] + "/" + triangles[2]);
    }

    private void Reject(string reason)
    {
        Restore();
        configured = false;
        bindings.Clear();
        Array.Clear(triangles, 0, triangles.Length);
        Debug.LogWarning("F82 visual LOD disabled: " + reason + "; retaining high-detail geometry");
    }

    private bool Protected(MeshFilter filter, MeshRenderer renderer)
    {
        // Preserve the source assemblies validated by the opening catalog and
        // the meshes split or deformed by the cockpit and optical systems.
        string node = filter.name;
        if (openingParts.Contains(node) || node == "Mesh.295" || node == "Mesh.043" || node == "Mesh.261" ||
            node == "Mesh.327" || node == "Mesh.205" || node == "Mesh.222" || node == "Mesh.303" ||
            node == "Mesh.113" || node == "Mesh.120" || node == "Mesh.087" || node == "Mesh.088") return true;
        foreach (var material in renderer.sharedMaterials)
        {
            if (material == null) continue;
            string label = material.name.ToLowerInvariant();
            if (label.Contains("light") || label.Contains("drl") || label.Contains("glass") ||
                label.StartsWith("window", StringComparison.Ordinal) || label == "display") return true;
        }
        return false;
    }

    private static bool TryIndex(Transform root, out Dictionary<string, MeshFilter> result)
    {
        result = new Dictionary<string, MeshFilter>(StringComparer.Ordinal);
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null) continue;
            string path = RelativePath(filter.transform, root);
            if (result.ContainsKey(path)) return false;
            result.Add(path, filter);
        }
        return true;
    }

    private static string RelativePath(Transform node, Transform root)
    {
        string path = "";
        while (node != null && node != root)
        { path = path.Length == 0 ? node.name : node.name + "/" + path; node = node.parent; }
        return path;
    }

    private static bool Compatible(Mesh original, Mesh candidate)
    {
        if (candidate == null || candidate.vertexCount == 0 || original.subMeshCount != candidate.subMeshCount ||
            candidate.blendShapeCount != original.blendShapeCount) return false;
        for (int i = 0; i < original.subMeshCount; ++i)
            if (original.GetTopology(i) != candidate.GetTopology(i)) return false;
        foreach (var attribute in new[] { UnityEngine.Rendering.VertexAttribute.Normal,
            UnityEngine.Rendering.VertexAttribute.Tangent, UnityEngine.Rendering.VertexAttribute.TexCoord0 })
            if (original.HasVertexAttribute(attribute) && !candidate.HasVertexAttribute(attribute)) return false;
        return true;
    }

    private static bool MaterialsMatch(MeshRenderer original, MeshRenderer candidate)
    {
        if (candidate == null) return false;
        Material[] a = original.sharedMaterials, b = candidate.sharedMaterials;
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; ++i)
            if (a[i] == null || b[i] == null || a[i].name != b[i].name) return false;
        return true;
    }

    private static long CountTriangles(Mesh mesh)
    {
        long result = 0;
        for (int i = 0; i < mesh.subMeshCount; ++i)
            if (mesh.GetTopology(i) == UnityEngine.MeshTopology.Triangles) result += mesh.GetIndexCount(i) / 3;
        return result;
    }

    private void LateUpdate()
    {
        if (!configured) return;
        if (forcedLevel >= 0) { Install(forcedLevel); return; }
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .15f;
        if (view == null || !view.isActiveAndEnabled)
        {
            view = Camera.main;
            follow = view != null ? view.GetComponent<PrototypeFollowCamera>() : null;
        }
        if (view == null) { Install(0); return; }
        Vector3 centre = transform.TransformPoint(localCentre);
        float distance = Vector3.Distance(view.transform.position, centre);
        bool chaseView = drivingModel && follow != null && !follow.IsFirstPerson && follow.target != null && transform.IsChildOf(follow.target);
        bool onFoot = follow == null || !follow.isActiveAndEnabled;
        bool parked = NeonGraphicsPresentation.NativeBudgetLevel >= 0 && (onFoot || !drivingModel);
        if (distance <= (chaseView || parked ? 3f : NearDistance) || (drivingModel && !onFoot && follow.IsFirstPerson))
        { Install(0); return; }
        float height = localHeight * Mathf.Abs(transform.lossyScale.y);
        float depth = Vector3.Dot(centre - view.transform.position, view.transform.forward);
        float projected = view.orthographic ? height / Mathf.Max(.01f, 2f * view.orthographicSize) :
            height / (2f * Mathf.Max(.1f, depth) * Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad));
        // The chase camera sees a roughly 200-pixel-high car at 1080p.
        // Use its actual screen coverage for the authored body meshes.
        float bias = Mathf.Max(.01f, QualitySettings.lodBias);
        projected *= chaseView ? Mathf.Min(1f, bias) : bias;
        int target = ActiveLevel;
        if (target == 0 && projected < HighThreshold * (1f - Hysteresis)) target = 1;
        if (target == 1 && projected < MediumThreshold * (1f - Hysteresis)) target = 2;
        if (target == 2 && projected > MediumThreshold * (1f + Hysteresis)) target = 1;
        if (target == 1 && projected > HighThreshold * (1f + Hysteresis)) target = 0;
        Install(target);
    }

    // Diagnostic override is instance-local; -1 restores normal camera selection.
    public bool ForceForValidation(int level)
    {
        if (!configured || level < -1 || level > 2) return false;
        forcedLevel = level;
        if (level >= 0) Install(level);
        return true;
    }

    // Geometry-only batching reads the prepared LOD buffers; renderer/material
    // and mutable optical/instrument ownership stay with the original systems.
    public Mesh MeshForLevel(MeshFilter filter, int level)
    {
        if (level < 0 || level > 2 || filter == null) return null;
        if (bindingByFilter.TryGetValue(filter, out var binding) && !binding.externalOwner) return binding.levels[level];
        return filter.sharedMesh;
    }

    private void Install(int level)
    {
        foreach (var binding in bindings)
        {
            if (binding.filter == null || binding.externalOwner) continue;
            if (binding.filter.sharedMesh != binding.installed)
            {
                // Optical/cockpit systems can install their own runtime copies.
                // Relinquish that filter rather than overwriting another owner.
                binding.externalOwner = true;
                continue;
            }
            Mesh wanted = binding.levels[level];
            if (binding.installed == wanted) continue;
            binding.filter.sharedMesh = wanted;
            binding.installed = wanted;
        }
        ActiveLevel = level;
    }

    private void Restore() { Install(0); }
    private void OnDisable() => Restore();
    private void OnDestroy() => Restore();
}
