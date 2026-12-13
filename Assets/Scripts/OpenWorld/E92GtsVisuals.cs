using System;
using System.Collections.Generic;
using UnityEngine;

// The supplied GTS has a cockpit, but combines all four wheels into four
// material meshes. Split only those known wheel meshes; retain their source
// vertices, materials and UVs, and bind each group to the existing chassis.
public sealed class E92GtsVisuals : MonoBehaviour
{
    private sealed class Wheel
    {
        public NeonWheelVisualPose pose;
        public WheelCollider collider;
        public Transform steer, roll;
        public Vector3 rest;
        public float angle;
    }
    private sealed class Split
    {
        public MeshFilter filter;
        public MeshRenderer renderer;
        public readonly List<int>[] triangles = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
        public bool stationary, brakeDisc;
    }
    private readonly List<Wheel> wheels = new List<Wheel>();
    private readonly List<Mesh> ownedMeshes = new List<Mesh>();
    private PrototypeCarController car;
    private readonly Renderer[] discs = new Renderer[4];
    private Material thermalDisc;
    private MaterialPropertyBlock discProperties;
    private static readonly int EmissiveFactor = Shader.PropertyToID("emissiveFactor");
    private float heat;
    private Transform steeringWheel;
    private float steeringAngle;
    public bool WheelsReady => wheels.Count == 4;
    public bool SteeringReady => steeringWheel != null;

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || controller.wheels == null || controller.wheels.Length != 4) return;
        car = controller;
        MeshFilter[] filters = GetComponentsInChildren<MeshFilter>();
        var sources = new List<Split>();
        foreach (MeshFilter filter in filters)
        {
            string n = filter.name.ToLowerInvariant();
            bool tire = n.Contains("m_tire_high_"), rim = n.Contains("m_rim_high_");
            bool disc = n.Contains("m_brakedisc_high_"), caliper = n.Contains("m_caliper_high_");
            if (!tire && !rim && !disc && !caliper) continue;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable || filter.sharedMesh.subMeshCount != 1) return;
            sources.Add(new Split { filter = filter, renderer = renderer, stationary = caliper, brakeDisc = disc });
        }
        if (sources.Count != 4) { Debug.LogWarning("E92 GTS wheel meshes are incomplete; leaving the original asset intact."); return; }
        var centres = new Vector3[4];
        var colliderCentres = new Vector3[4];
        for (int i = 0; i < 4; i++)
        {
            var collider = controller.wheels[i]?.collider;
            if (collider == null) return;
            colliderCentres[i] = transform.InverseTransformPoint(collider.transform.TransformPoint(collider.center));
        }
        var mins = new[] { Vector3.positiveInfinity, Vector3.positiveInfinity, Vector3.positiveInfinity, Vector3.positiveInfinity };
        var maxs = new[] { Vector3.negativeInfinity, Vector3.negativeInfinity, Vector3.negativeInfinity, Vector3.negativeInfinity };
        foreach (Split source in sources)
        {
            Mesh mesh = source.filter.sharedMesh;
            if (mesh.GetTopology(0) != MeshTopology.Triangles) return;
            Vector3[] vertices = mesh.vertices; int[] indices = mesh.GetTriangles(0);
            Matrix4x4 toHolder = transform.worldToLocalMatrix * source.filter.transform.localToWorldMatrix;
            bool tire = source.filter.name.ToLowerInvariant().Contains("m_tire_high_");
            for (int t = 0; t + 2 < indices.Length; t += 3)
            {
                Vector3 a = toHolder.MultiplyPoint3x4(vertices[indices[t]]);
                Vector3 b = toHolder.MultiplyPoint3x4(vertices[indices[t + 1]]);
                Vector3 c = toHolder.MultiplyPoint3x4(vertices[indices[t + 2]]);
                Vector3 p = (a + b + c) / 3f; int nearest = -1; float best = float.PositiveInfinity;
                for (int i = 0; i < 4; i++)
                {
                    float dx = p.x - colliderCentres[i].x, dz = p.z - colliderCentres[i].z;
                    float distance = dx * dx + dz * dz;
                    if (distance < best) { best = distance; nearest = i; }
                }
                if (nearest < 0 || best > 1.1f * 1.1f) { Debug.LogWarning("E92 GTS wheel geometry does not match the chassis."); return; }
                source.triangles[nearest].Add(indices[t]); source.triangles[nearest].Add(indices[t + 1]); source.triangles[nearest].Add(indices[t + 2]);
                if (tire)
                {
                    mins[nearest] = Vector3.Min(mins[nearest], Vector3.Min(a, Vector3.Min(b, c)));
                    maxs[nearest] = Vector3.Max(maxs[nearest], Vector3.Max(a, Vector3.Max(b, c)));
                }
            }
            for (int i = 0; i < 4; i++) if (source.triangles[i].Count == 0) { Debug.LogWarning("E92 GTS wheel corner is missing."); return; }
        }
        for (int i = 0; i < 4; i++)
        {
            centres[i] = (mins[i] + maxs[i]) * .5f;
            if (float.IsInfinity(centres[i].x) || Vector2.Distance(new Vector2(centres[i].x, centres[i].z),
                new Vector2(colliderCentres[i].x, colliderCentres[i].z)) > .8f) return;
        }
        for (int i = 0; i < 4; i++)
        {
            var steer = new GameObject("GTS steering pivot " + (i + 1)).transform;
            steer.SetParent(transform, false); steer.localPosition = centres[i];
            var roll = new GameObject("GTS rolling pivot " + (i + 1)).transform; roll.SetParent(steer, false);
            wheels.Add(new Wheel { collider = controller.wheels[i].collider, steer = steer, roll = roll, rest = steer.localPosition });
        }
        foreach (Split source in sources)
        {
            for (int i = 0; i < 4; i++)
            {
                Mesh mesh = Instantiate(source.filter.sharedMesh); mesh.name = source.filter.sharedMesh.name + " GTS wheel " + (i + 1);
                mesh.SetTriangles(source.triangles[i], 0); mesh.RecalculateBounds(); ownedMeshes.Add(mesh);
                Transform part = new GameObject(source.filter.name + " wheel " + (i + 1)).transform;
                part.SetParent(source.filter.transform.parent, false);
                part.localPosition = source.filter.transform.localPosition; part.localRotation = source.filter.transform.localRotation; part.localScale = source.filter.transform.localScale;
                part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var copy = part.gameObject.AddComponent<MeshRenderer>(); copy.sharedMaterials = source.renderer.sharedMaterials;
                if (source.brakeDisc && copy.sharedMaterial && copy.sharedMaterial.HasProperty(EmissiveFactor))
                {
                    if (!thermalDisc)
                    {
                        thermalDisc = new Material(copy.sharedMaterial) { name = copy.sharedMaterial.name + " thermal" };
                        thermalDisc.EnableKeyword("_EMISSIVE");
                        thermalDisc.SetColor(EmissiveFactor, Color.black);
                        discProperties = new MaterialPropertyBlock();
                    }
                    copy.sharedMaterial = thermalDisc;
                    discs[i] = copy;
                }
                copy.shadowCastingMode = source.renderer.shadowCastingMode; copy.receiveShadows = source.renderer.receiveShadows;
                part.SetParent(source.stationary ? wheels[i].steer : wheels[i].roll, true);
            }
            source.renderer.enabled = false;
        }
        SplitSteeringWheel(filters);
        // The shared chassis leaves its wheels lower at the suspension rest
        // position. Lower only the body and cockpit after detaching the wheels,
        // so the GTS retains its original low stance in the wheel arches.
        if (transform.childCount > 0) transform.GetChild(0).localPosition += Vector3.down * .09f;
        if (steeringWheel != null) steeringWheel.localPosition += Vector3.down * .09f;
        Debug.Log("E92 GTS visual: four wheel groups connected; steering=" + SteeringReady);
    }

    // The wheel and its buttons share cabin material meshes. Select only the
    // small three-dimensional wheel area, leaving dashboard and stalks fixed.
    private void SplitSteeringWheel(MeshFilter[] filters)
    {
        Vector3 centre = new Vector3(-.35f, .195f, .38f);
        var candidates = new List<(MeshFilter filter, MeshRenderer renderer, List<int> fixedTriangles, List<int> movingTriangles)>();
        bool mainWheelFound = false;
        foreach (MeshFilter filter in filters)
        {
            string n = filter.name.ToLowerInvariant();
            if (!n.Contains("m_internal_engine_high_internal") && !n.Contains("m_badges_high_") && !n.Contains("m_opaque_plasticsmoothblack_high_") &&
                !n.Contains("m_opaque_plasticroughblack_high_") && !n.Contains("m_internaltiled_high_")) continue;
            Mesh mesh = filter.sharedMesh; var renderer = filter.GetComponent<MeshRenderer>();
            if (mesh == null || !mesh.isReadable || mesh.subMeshCount != 1 || renderer == null || !renderer.enabled || mesh.GetTopology(0) != MeshTopology.Triangles) continue;
            Vector3[] vertices = mesh.vertices; int[] indices = mesh.GetTriangles(0);
            Matrix4x4 matrix = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            // Weld coincident UV-seam vertices for component detection. A
            // whole connected part follows the wheel, rather than cutting
            // through rim triangles at a rectangular boundary.
            int[] parent = new int[vertices.Length]; var positions = new Vector3[vertices.Length];
            var welded = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < vertices.Length; i++)
            {
                parent[i] = i; positions[i] = matrix.MultiplyPoint3x4(vertices[i]);
                Vector3 p = positions[i]; var key = new Vector3Int(Mathf.RoundToInt(p.x * 10000), Mathf.RoundToInt(p.y * 10000), Mathf.RoundToInt(p.z * 10000));
                if (welded.TryGetValue(key, out int other)) Union(parent, i, other); else welded.Add(key, i);
            }
            for (int t = 0; t + 2 < indices.Length; t += 3) { Union(parent, indices[t], indices[t + 1]); Union(parent, indices[t], indices[t + 2]); }
            var bounds = new Dictionary<int, Bounds>();
            for (int i = 0; i < vertices.Length; i++)
            {
                int root = Find(parent, i);
                if (bounds.TryGetValue(root, out Bounds box)) { box.Encapsulate(positions[i]); bounds[root] = box; }
                else bounds.Add(root, new Bounds(positions[i], Vector3.zero));
            }
            var movingRoots = new HashSet<int>();
            foreach (var pair in bounds)
            {
                Vector3 min = pair.Value.min - centre, max = pair.Value.max - centre;
                if (min.x >= -.24f && max.x <= .24f && min.y >= -.225f && max.y <= .225f && min.z >= -.14f && max.z <= .14f)
                {
                    movingRoots.Add(pair.Key);
                    if (n.Contains("m_internal_engine_high_internal") && pair.Value.size.x > .30f && pair.Value.size.y > .28f)
                        mainWheelFound = true;
                }
            }
            var fixedTriangles = new List<int>(); var movingTriangles = new List<int>();
            for (int t = 0; t + 2 < indices.Length; t += 3)
            {
                bool onWheel = movingRoots.Contains(Find(parent, indices[t]));
                var list = onWheel ? movingTriangles : fixedTriangles;
                list.Add(indices[t]); list.Add(indices[t + 1]); list.Add(indices[t + 2]);
            }
            if (movingTriangles.Count > 0 && fixedTriangles.Count > 0) candidates.Add((filter, renderer, fixedTriangles, movingTriangles));
        }
        if (!mainWheelFound || candidates.Count == 0) { Debug.LogWarning("E92 GTS steering wheel geometry unavailable."); return; }
        steeringWheel = new GameObject("GTS steering wheel pivot").transform; steeringWheel.SetParent(transform, false); steeringWheel.localPosition = centre;
        foreach (var source in candidates)
        {
            Mesh fixedMesh = Instantiate(source.filter.sharedMesh), movingMesh = Instantiate(source.filter.sharedMesh);
            fixedMesh.SetTriangles(source.fixedTriangles, 0); movingMesh.SetTriangles(source.movingTriangles, 0);
            fixedMesh.RecalculateBounds(); movingMesh.RecalculateBounds(); ownedMeshes.Add(fixedMesh); ownedMeshes.Add(movingMesh);
            source.filter.sharedMesh = fixedMesh;
            Transform part = new GameObject(source.filter.name + " steering wheel").transform;
            part.SetParent(source.filter.transform.parent, false); part.localPosition = source.filter.transform.localPosition;
            part.localRotation = source.filter.transform.localRotation; part.localScale = source.filter.transform.localScale;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = movingMesh;
            var renderer = part.gameObject.AddComponent<MeshRenderer>(); renderer.sharedMaterials = source.renderer.sharedMaterials;
            renderer.shadowCastingMode = source.renderer.shadowCastingMode; renderer.receiveShadows = source.renderer.receiveShadows;
            part.SetParent(steeringWheel, true);
        }
    }
    private static int Find(int[] parent, int i)
    {
        while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; }
        return i;
    }
    private static void Union(int[] parent, int a, int b)
    {
        a = Find(parent, a); b = Find(parent, b); if (a != b) parent[b] = a;
    }
    private void LateUpdate()
    {
        if (thermalDisc && car && !NeonPauseMenu.IsPaused)
            UpdateBrakeHeat(car.isActiveAndEnabled ? car.BrakeDemand01 : 0f, car.SpeedKmh, Time.deltaTime);
        foreach (var wheel in wheels)
        {
            if (wheel.collider == null) continue;
            if (wheel.pose == null) wheel.pose = new NeonWheelVisualPose(wheel.collider, wheel.steer, wheel.roll);
            wheel.pose.Update();
        }
        if (steeringWheel != null && car != null)
        {
            steeringAngle = Mathf.Lerp(steeringAngle, car.SteeringAngle * 14f, 1f - Mathf.Exp(-20f * Time.deltaTime));
            steeringWheel.localRotation = Quaternion.AngleAxis(steeringAngle, new Vector3(0, .35f, -.94f).normalized);
        }
    }
    internal void UpdateBrakeHeat(float brakeDemand, float speedKmh, float dt)
    {
        float hardBraking = Mathf.InverseLerp(.48f, 1f, brakeDemand) * Mathf.InverseLerp(45f, 135f, speedKmh);
        float next = Mathf.Clamp01(heat + (.42f * hardBraking - .055f) * dt);
        if (next == heat || !thermalDisc) return;
        heat = next;
        float glow = heat * heat;
        var emission = new Vector4(1.18f * glow, .104f * glow * heat, .012f * glow * heat, 1);
        foreach (var disc in discs)
        {
            if (!disc) continue;
            disc.GetPropertyBlock(discProperties, 0);
            discProperties.SetVector(EmissiveFactor, emission);
            disc.SetPropertyBlock(discProperties, 0);
        }
    }
    private void OnDestroy()
    {
        foreach (Mesh mesh in ownedMeshes) if (mesh != null) Destroy(mesh);
        if (thermalDisc) Destroy(thermalDisc);
    }
}
