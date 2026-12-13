using System.Collections.Generic;
using UnityEngine;

// This export groups all four wheels by material instead of by wheel. Keep its
// original geometry and textures, but give each wheel its own animated pivot.
public sealed class M5F90Visuals : MonoBehaviour
{
    sealed class Wheel
    {
        public WheelCollider collider;
        public Transform steer, roll;
        public NeonWheelVisualPose pose;
    }
    readonly List<Mesh> ownedMeshes = new List<Mesh>();
    readonly List<Wheel> wheels = new List<Wheel>();
    PrototypeCarController car;
    Transform steering;
    internal NeonVehicleWeather.OriginalWiper[] WeatherWipers { get; private set; }
    float steeringAngle;
    public int ConnectedWheelCount => wheels.Count;
    public bool SteeringConnected => steering != null;
    public bool WipersConnected => WeatherWipers != null;
    public bool WipersOn => NeonWeatherSettings.Wipers != NeonWeatherSettings.WiperMode.Off;

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || controller.wheels == null || controller.wheels.Length != 4) return;
        car = controller;
        BindWheels();
        BindSteering();
        BindWipers();
    }

    static bool IsWheelPiece(string name)
    {
        return name.Contains("_130_EXT_Tyre_") || name.Contains("_131_M_RimBadge_") ||
               name.Contains("_132_M_Rim_Secondary_") || name.Contains("_133_M_Rim_Main_") ||
               name.Contains("_134_M_Rim_NoTint_") || name.Contains("_135_rimsiulver_") ||
               name.Contains("_041_Brake_Caliper_") || name.Contains("_044_Brake_Disk_rear_") ||
               name.Contains("_045_Brake_Disk_");
    }

    void BindWheels()
    {
        var centres = new Vector3[4];
        var bounds = new Bounds[4];
        var has = new bool[4];
        foreach (var w in car.wheels) if (w == null || w.collider == null) return;
        MeshFilter tyre = null;
        var pieces = new List<MeshFilter>();
        foreach (var f in GetComponentsInChildren<MeshFilter>(true))
        {
            if (f.name.Contains("_137_Rim_Blurred_"))
            {
                // The export includes a separate blurred driving LOD at the
                // same position as the detailed stationary rim.
                var blur = f.GetComponent<Renderer>(); if (blur != null) blur.enabled = false;
            }
            if (!IsWheelPiece(f.name)) continue;
            var r = f.GetComponent<MeshRenderer>();
            if (r == null || !r.enabled || f.sharedMesh == null || !f.sharedMesh.isReadable || f.sharedMesh.subMeshCount != 1) continue;
            pieces.Add(f);
            if (f.name.Contains("_130_EXT_Tyre_")) tyre = f;
        }
        if (tyre == null) { Debug.LogWarning("M5 F90 original tyre mesh missing"); return; }
        var verts = tyre.sharedMesh.vertices;
        foreach (int index in tyre.sharedMesh.GetTriangles(0))
        {
            Vector3 p = tyre.transform.TransformPoint(verts[index]);
            int k = NearestWheel(p);
            if (!has[k]) { has[k] = true; bounds[k] = new Bounds(p, Vector3.zero); }
            else bounds[k].Encapsulate(p);
        }
        for (int k = 0; k < 4; k++)
        {
            if (!has[k]) { Debug.LogWarning("M5 F90 could not isolate all four tyres"); return; }
            centres[k] = bounds[k].center;
            Vector3 d = centres[k] - car.wheels[k].collider.transform.TransformPoint(car.wheels[k].collider.center); d.y = 0;
            if (d.sqrMagnitude > 1.25f * 1.25f) { Debug.LogWarning("M5 F90 wheel positions do not match chassis"); return; }
        }
        for (int k = 0; k < 4; k++)
        {
            var swivel = new GameObject("M5 F90 wheel steering " + k).transform; swivel.SetParent(transform, false); swivel.position = centres[k];
            var roll = new GameObject("M5 F90 wheel rolling " + k).transform; roll.SetParent(swivel, false);
            wheels.Add(new Wheel { collider = car.wheels[k].collider, steer = swivel, roll = roll });
        }
        foreach (var f in pieces) SplitWheelPiece(f);
    }

    int NearestWheel(Vector3 p)
    {
        int best = 0; float distance = float.PositiveInfinity;
        for (int k = 0; k < 4; k++)
        {
            var wc = car.wheels[k].collider;
            Vector3 d = p - wc.transform.TransformPoint(wc.center); d.y = 0;
            if (d.sqrMagnitude < distance) { best = k; distance = d.sqrMagnitude; }
        }
        return best;
    }

    void SplitWheelPiece(MeshFilter source)
    {
        var mesh = source.sharedMesh; var renderer = source.GetComponent<MeshRenderer>();
        var positions = mesh.vertices; var triangles = mesh.GetTriangles(0);
        var groups = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
        for (int i = 0; i + 2 < triangles.Length; i += 3)
        {
            Vector3 p = (positions[triangles[i]] + positions[triangles[i + 1]] + positions[triangles[i + 2]]) / 3f;
            var list = groups[NearestWheel(source.transform.TransformPoint(p))];
            list.Add(triangles[i]); list.Add(triangles[i + 1]); list.Add(triangles[i + 2]);
        }
        bool caliper = source.name.Contains("_041_Brake_Caliper_");
        for (int k = 0; k < 4; k++)
        {
            if (groups[k].Count == 0) continue;
            var copy = Instantiate(mesh); copy.name = "M5 F90 original wheel surface " + k;
            copy.SetTriangles(groups[k], 0); copy.RecalculateBounds(); ownedMeshes.Add(copy);
            var part = new GameObject(copy.name).transform; part.SetParent(source.transform.parent, false);
            part.localPosition = source.transform.localPosition; part.localRotation = source.transform.localRotation; part.localScale = source.transform.localScale;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = copy;
            var r = part.gameObject.AddComponent<MeshRenderer>(); r.sharedMaterials = renderer.sharedMaterials;
            r.shadowCastingMode = renderer.shadowCastingMode; r.receiveShadows = renderer.receiveShadows;
            part.SetParent(caliper ? wheels[k].steer : wheels[k].roll, true);
        }
        renderer.enabled = false;
    }

    sealed class SteeringPart
    {
        public MeshFilter filter; public MeshRenderer renderer;
        public List<int> fixedFaces, movingFaces;
    }
    void BindSteering()
    {
        MeshRenderer stitching = null;
        foreach (var r in GetComponentsInChildren<MeshRenderer>()) if (r.name.Contains("_110_steer_stiches_")) { stitching = r; break; }
        if (stitching == null) return;
        Vector3 center = transform.InverseTransformPoint(stitching.bounds.center);
        var candidates = new List<SteeringPart>(); bool foundRim = false;
        foreach (var f in GetComponentsInChildren<MeshFilter>())
        {
            var r = f.GetComponent<MeshRenderer>(); var mesh = f.sharedMesh;
            if (r == null || !r.enabled || mesh == null || !mesh.isReadable || mesh.subMeshCount != 1 || mesh.vertexCount > 250000) continue;
            if (!r.bounds.Intersects(new Bounds(stitching.bounds.center, Vector3.one * .55f))) continue;
            var vertices = mesh.vertices; var indices = mesh.GetTriangles(0);
            var matrix = transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
            var points = new Vector3[vertices.Length]; var parent = new int[vertices.Length]; var weld = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < vertices.Length; i++)
            {
                parent[i] = i; var p = matrix.MultiplyPoint3x4(vertices[i]); points[i] = p;
                var key = new Vector3Int(Mathf.RoundToInt(p.x * 10000), Mathf.RoundToInt(p.y * 10000), Mathf.RoundToInt(p.z * 10000));
                if (weld.TryGetValue(key, out int previous)) Union(parent, i, previous); else weld.Add(key, i);
            }
            for (int i = 0; i + 2 < indices.Length; i += 3) { Union(parent, indices[i], indices[i + 1]); Union(parent, indices[i], indices[i + 2]); }
            var boxes = new Dictionary<int, Bounds>();
            foreach (int i in indices)
            {
                int root = Root(parent, i);
                if (boxes.TryGetValue(root, out var box)) { box.Encapsulate(points[i]); boxes[root] = box; }
                else boxes.Add(root, new Bounds(points[i], Vector3.zero));
            }
            var moving = new HashSet<int>();
            foreach (var item in boxes)
            {
                Vector3 lo = item.Value.min - center, hi = item.Value.max - center;
                if (lo.x < -.22f || hi.x > .22f || lo.y < -.22f || hi.y > .22f || lo.z < -.16f || hi.z > .16f) continue;
                moving.Add(item.Key);
                if (item.Value.size.x > .25f && item.Value.size.y > .25f) foundRim = true;
            }
            var fixedFaces = new List<int>(); var movingFaces = new List<int>();
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                var list = moving.Contains(Root(parent, indices[i])) ? movingFaces : fixedFaces;
                list.Add(indices[i]); list.Add(indices[i + 1]); list.Add(indices[i + 2]);
            }
            if (movingFaces.Count > 0) candidates.Add(new SteeringPart { filter = f, renderer = r, fixedFaces = fixedFaces, movingFaces = movingFaces });
        }
        if (!foundRim) { Debug.LogWarning("M5 F90 original steering rim could not be isolated safely"); return; }
        steering = new GameObject("M5 F90 steering pivot").transform; steering.SetParent(transform, false); steering.localPosition = center;
        foreach (var source in candidates)
        {
            var fixedMesh = Instantiate(source.filter.sharedMesh); var movingMesh = Instantiate(source.filter.sharedMesh);
            fixedMesh.SetTriangles(source.fixedFaces, 0); movingMesh.SetTriangles(source.movingFaces, 0);
            fixedMesh.RecalculateBounds(); movingMesh.RecalculateBounds(); ownedMeshes.Add(fixedMesh); ownedMeshes.Add(movingMesh); source.filter.sharedMesh = fixedMesh;
            var part = new GameObject("M5 F90 steering surface").transform; part.SetParent(source.filter.transform.parent, false);
            part.localPosition = source.filter.transform.localPosition; part.localRotation = source.filter.transform.localRotation; part.localScale = source.filter.transform.localScale;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = movingMesh;
            part.gameObject.AddComponent<MeshRenderer>().sharedMaterials = source.renderer.sharedMaterials; part.SetParent(steering, true);
        }
    }
    void BindWipers()
    {
        MeshFilter source = null;
        foreach (var f in GetComponentsInChildren<MeshFilter>(true)) if (f.name.Contains("_007_BLACKSHINY_001_")) { source = f; break; }
        var renderer = source != null ? source.GetComponent<MeshRenderer>() : null;
        var mesh = source != null ? source.sharedMesh : null;
        if (renderer == null || !renderer.enabled || mesh == null || !mesh.isReadable || mesh.subMeshCount != 1) return;
        var vertices = mesh.vertices; var triangles = mesh.GetTriangles(0); var points = new Vector3[vertices.Length];
        var parent = new int[vertices.Length]; var weld = new Dictionary<Vector3Int, int>();
        var matrix = transform.worldToLocalMatrix * source.transform.localToWorldMatrix;
        for (int i = 0; i < vertices.Length; i++)
        {
            parent[i] = i; Vector3 p = matrix.MultiplyPoint3x4(vertices[i]); points[i] = p;
            var key = new Vector3Int(Mathf.RoundToInt(p.x * 10000), Mathf.RoundToInt(p.y * 10000), Mathf.RoundToInt(p.z * 10000));
            if (weld.TryGetValue(key, out int previous)) Union(parent, i, previous); else weld.Add(key, i);
        }
        for (int i = 0; i + 2 < triangles.Length; i += 3) { Union(parent, triangles[i], triangles[i + 1]); Union(parent, triangles[i], triangles[i + 2]); }
        var boxes = new Dictionary<int, Bounds>();
        foreach (int i in triangles)
        {
            int root = Root(parent, i);
            if (boxes.TryGetValue(root, out var box)) { box.Encapsulate(points[i]); boxes[root] = box; }
            else boxes.Add(root, new Bounds(points[i], Vector3.zero));
        }
        // The source has two blades and two arms as four connected components.
        // Match their measured dimensions and windscreen position, and refuse
        // to modify the source if any match is ambiguous.
        var expected = new[] { new Vector3(.462f,.024f,.117f), new Vector3(.496f,.061f,.151f), new Vector3(.655f,.029f,.016f), new Vector3(.409f,.110f,.096f) };
        int[] selected = { -1, -1, -1, -1 }; int[] hits = new int[4];
        foreach (var pair in boxes)
        {
            var b = pair.Value; var size = b.size;
            if (b.center.y < .15f || b.center.y > .38f || b.center.z < .80f || b.center.z > 1.15f) continue;
            for (int i = 0; i < expected.Length; i++)
            {
                Vector3 delta = size - expected[i];
                if (Mathf.Abs(delta.x) > .035f || Mathf.Abs(delta.y) > .025f || Mathf.Abs(delta.z) > .025f) continue;
                selected[i] = pair.Key; hits[i]++;
            }
        }
        for (int i = 0; i < hits.Length; i++) if (hits[i] != 1) { Debug.LogWarning("M5 F90 wiper geometry not uniquely identified: " + i + " / " + hits[i]); return; }
        var groups = new[] { new List<int>(), new List<int>(), new List<int>() };
        for (int i = 0; i + 2 < triangles.Length; i += 3)
        {
            int root = Root(parent, triangles[i]); int k = root == selected[0] || root == selected[1] ? 0 : root == selected[2] || root == selected[3] ? 1 : 2;
            groups[k].Add(triangles[i]); groups[k].Add(triangles[i + 1]); groups[k].Add(triangles[i + 2]);
        }
        var fixedMesh = Instantiate(mesh); fixedMesh.SetTriangles(groups[2], 0); fixedMesh.RecalculateBounds(); ownedMeshes.Add(fixedMesh); source.sharedMesh = fixedMesh;
        WeatherWipers = new NeonVehicleWeather.OriginalWiper[2];
        for (int i = 0; i < 2; i++)
        {
            var bounds = boxes[selected[i == 0 ? 0 : 2]]; bounds.Encapsulate(boxes[selected[i == 0 ? 1 : 3]]);
            var hinge = new Vector3(bounds.min.x, bounds.min.y, bounds.max.z);
            var pivot = new GameObject("M5 F90 original wiper " + i).transform; pivot.SetParent(transform, false); pivot.localPosition = hinge;
            var copy = Instantiate(mesh); copy.SetTriangles(groups[i], 0); copy.RecalculateBounds(); ownedMeshes.Add(copy);
            var part = new GameObject("M5 F90 wiper geometry").transform; part.SetParent(source.transform.parent, false);
            part.localPosition = source.transform.localPosition; part.localRotation = source.transform.localRotation; part.localScale = source.transform.localScale;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = copy; part.gameObject.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            part.SetParent(pivot, true);
            WeatherWipers[i] = new NeonVehicleWeather.OriginalWiper(pivot, boxes[selected[i * 2]], 102 * .55f);
        }
    }
    public void SetWipers(bool value) { NeonWeatherSettings.SetWipers(value ? NeonWeatherSettings.WiperMode.Slow : NeonWeatherSettings.WiperMode.Off); }
    static int Root(int[] p, int i) { while (p[i] != i) { p[i] = p[p[i]]; i = p[i]; } return i; }
    static void Union(int[] p, int a, int b) { a = Root(p, a); b = Root(p, b); if (a != b) p[b] = a; }
    void LateUpdate()
    {
        foreach (var wheel in wheels) { if (wheel.collider == null) continue; if (wheel.pose == null) wheel.pose = new NeonWheelVisualPose(wheel.collider, wheel.steer, wheel.roll); wheel.pose.Update(); }
        if (steering != null && car != null)
        {
            steeringAngle = Mathf.Lerp(steeringAngle, car.SteeringAngle * 14f, 1f - Mathf.Exp(-20f * Time.deltaTime));
            steering.localRotation = Quaternion.AngleAxis(steeringAngle, new Vector3(0, .35f, -.94f).normalized);
        }
    }
    void OnDestroy() { foreach (var mesh in ownedMeshes) if (mesh != null) Destroy(mesh); }
}
