using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Daylight chase view only. The player car casts its sun shadow with a simplified
// hull instead of every part: the fixed body is clustered once per car into a mesh of
// roughly ten thousand triangles that lies just inside the real surfaces, and each
// wheel casts as a recessed tube. The visible car is never touched. Cockpit view,
// close range, interiors, open doors and the night use the real casters as before.
// The stand-ins are submitted per camera and never exist as scene objects.
internal static class NeonCarShadowProxy
{
    internal static bool Enabled = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-full-car-shadows") < 0;
    internal static int TriangleBudget = 14000;
    internal static float StartCell = .055f, CloseRange = 3.5f, PartSize = .12f;
    public static bool Casting { get; private set; }
    public static bool Ready => ready;
    /// <summary>The car has or will get a hull: nothing else may change its casters.</summary>
    public static bool Pending => Enabled && owner != null && !unsupported;
    public static int HullTriangles { get; private set; }
    public static int WheelTubes => wheels.Count;
    public static int SilencedRenderers => silenced.Count;

    sealed class Part { public Renderer renderer; public MeshFilter filter; public Transform transform; public Matrix4x4 pose; }
    struct Wheel { public Transform pivot; public Matrix4x4 local; public Mesh mesh; }

    static Transform owner, model;
    static readonly List<Renderer> scan = new List<Renderer>(1024);
    static readonly List<Part> body = new List<Part>(512), pending = new List<Part>(512);
    static readonly List<Renderer> small = new List<Renderer>(256), wheelParts = new List<Renderer>(128);
    static readonly List<Renderer> silenced = new List<Renderer>(512);
    static readonly HashSet<Renderer> silent = new HashSet<Renderer>();
    static readonly List<Wheel> wheels = new List<Wheel>(4);
    static Mesh hull;
    static Material material;
    static int signature, candidate, stable, layer;
    static float nextInspection, nextPoseCheck, cell;
    static bool ready, posesMatch, subscribed, unsupported;
    // Incremental clustering state.
    static int buildIndex = -1;
    static readonly Dictionary<long,int> cells = new Dictionary<long,int>(16384);
    static readonly List<Vector3> sums = new List<Vector3>(16384), normals = new List<Vector3>(16384);
    static readonly List<int> counts = new List<int>(16384), indices = new List<int>(65536);
    static readonly HashSet<(int,int,int)> faces = new HashSet<(int,int,int)>();
    static readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();

    /// <summary>Called every frame while the daylight chase view wants cheap car shadows.</summary>
    internal static bool Update(PrototypeCarController car, Transform view)
    {
        if (!Enabled || car == null || view == null) { Suspend(); return false; }
        if (owner != car.transform) { Discard(); wheelOwned.Clear(); owner = car.transform; layer = car.gameObject.layer; unsupported = false; }
        // A hidden player car (on foot at the dealer, prologue hand-over) casts no hull shadow (03.12.2026).
        if (!car.gameObject.activeInHierarchy || model != null && !model.gameObject.activeInHierarchy) { Suspend(); return false; }
        float now = Time.unscaledTime;
        if (now >= nextInspection) { nextInspection = now + 1f; Inspect(); }
        if (buildIndex >= 0) Build();
        bool tick = ready && now >= nextPoseCheck;
        if (tick) { nextPoseCheck = now + .25f; posesMatch = PosesMatch(); }
        bool cast = ready && posesMatch && (view.position - owner.position).sqrMagnitude >= CloseRange * CloseRange;
        if (cast != Casting) Switch(cast);
        else if (cast && tick) SilenceAll();   // parts another system switched back on
        return Casting;
    }

    /// <summary>Real casters again; the built hull is kept for the next daylight drive.</summary>
    internal static void Suspend() { if (Casting) Switch(false); }

    static void Discard()
    {
        Switch(false);
        if (hull) Object.Destroy(hull);
        foreach (var wheel in wheels) if (wheel.mesh) Object.Destroy(wheel.mesh);
        hull = null; wheels.Clear(); body.Clear(); pending.Clear(); small.Clear(); wheelParts.Clear();
        ready = false; buildIndex = -1; signature = candidate = stable = 0; model = null; HullTriangles = 0;
    }

    // Ruckler 13.12.2026: kept per transform until the car changes; the inspection read every ancestor's name each second.
    static readonly Dictionary<Transform, bool> wheelOwned = new Dictionary<Transform, bool>();
    static bool WheelOwned(Transform start)
    {
        if (wheelOwned.TryGetValue(start, out bool known)) return known;
        bool wheel = false;
        for (var t = start; t != null && t != owner; t = t.parent)
            if (t.name.IndexOf("steering pivot", System.StringComparison.OrdinalIgnoreCase) >= 0) { wheel = true; break; }
        wheelOwned[start] = wheel;
        return wheel;
    }

    static float Largest(Mesh mesh, Transform t)
    {
        Vector3 size = Vector3.Scale(mesh.bounds.size, t.lossyScale);
        return Mathf.Max(Mathf.Abs(size.x), Mathf.Max(Mathf.Abs(size.y), Mathf.Abs(size.z)));
    }

    // The set of sun casters of the car. A change (car swap, tuning part, loading) drops
    // the hull at once and builds a new one after the set has been stable for two seconds.
    static void Inspect()
    {
        owner.GetComponentsInChildren(false, scan);
        int hash = 17;
        pending.Clear(); small.Clear(); wheelParts.Clear();
        foreach (var renderer in scan)
        {
            if (!(renderer is MeshRenderer) || !renderer.enabled) continue;
            if (renderer.shadowCastingMode != ShadowCastingMode.On && !silent.Contains(renderer)) continue;
            if (!renderer.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;
            hash = unchecked(hash * 31 + renderer.GetHashCode());
            if (WheelOwned(renderer.transform)) { wheelParts.Add(renderer); continue; }
            if (!filter.sharedMesh.isReadable) continue;        // keeps casting by itself
            if (Largest(filter.sharedMesh, renderer.transform) < PartSize) { small.Add(renderer); continue; }
            pending.Add(new Part { renderer = renderer, filter = filter, transform = renderer.transform });
        }
        scan.Clear();
        if (hash == signature && (ready || buildIndex >= 0)) return;
        if (ready || buildIndex >= 0) { bool was = Casting; Discard(); if (was) nextInspection = Time.unscaledTime + .5f; }
        if (hash != candidate) { candidate = hash; stable = 0; unsupported = false; return; }
        if (++stable < 2) return;
        if (pending.Count < 8) { unsupported = true; return; }
        model = pending[0].transform.parent;
        foreach (var part in pending)
            while (model != null && model != owner && !part.transform.IsChildOf(model)) model = model.parent;
        if (model == null) model = owner;
        body.Clear(); body.AddRange(pending);
        foreach (var part in body) part.pose = Relative(part.transform, model);
        signature = hash; cell = StartCell; Restart();
    }

    // Pose below an ancestor from the local transforms alone: exact at any world position.
    static Matrix4x4 Relative(Transform t, Transform ancestor)
    {
        var pose = Matrix4x4.identity;
        for (; t != null && t != ancestor; t = t.parent) pose = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) * pose;
        return pose;
    }

    static void Restart()
    {
        cells.Clear(); sums.Clear(); normals.Clear(); counts.Clear(); indices.Clear(); faces.Clear();
        buildIndex = 0;
    }

    static long Key(Vector3 p)
    {
        const int Offset = 1 << 20;
        long x = Mathf.FloorToInt(p.x / cell) + Offset, y = Mathf.FloorToInt(p.y / cell) + Offset, z = Mathf.FloorToInt(p.z / cell) + Offset;
        return (x << 42) | (y << 21) | z;
    }

    // A few milliseconds per frame: no visible pause after a car has been selected.
    static void Build()
    {
        clock.Restart();
        while (buildIndex < body.Count && clock.Elapsed.TotalMilliseconds < 2.5)
        {
            var part = body[buildIndex++];
            if (part.transform == null || part.filter == null || part.filter.sharedMesh == null) { Discard(); return; }
            var mesh = part.filter.sharedMesh;
            var vertices = mesh.vertices; var vertexNormals = mesh.normals; var triangles = mesh.triangles;
            bool shaded = vertexNormals != null && vertexNormals.Length == vertices.Length;
            var remap = new int[vertices.Length];
            var matrix = part.pose;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = matrix.MultiplyPoint3x4(vertices[i]);
                Vector3 n = shaded ? matrix.MultiplyVector(vertexNormals[i]).normalized : Vector3.zero;
                long key = Key(p);
                if (!cells.TryGetValue(key, out int id))
                {
                    id = sums.Count; cells[key] = id;
                    sums.Add(p); normals.Add(n); counts.Add(1);
                }
                else { sums[id] += p; normals[id] += n; counts[id]++; }
                remap[i] = id;
            }
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                int a = remap[triangles[i]], b = remap[triangles[i + 1]], c = remap[triangles[i + 2]];
                if (a == b || b == c || a == c) continue;
                int low = Mathf.Min(a, Mathf.Min(b, c)), high = Mathf.Max(a, Mathf.Max(b, c));
                if (!faces.Add((low, a + b + c - low - high, high))) continue;
                indices.Add(a); indices.Add(b); indices.Add(c);
            }
        }
        if (buildIndex < body.Count) return;
        if (indices.Count / 3 > TriangleBudget && cell < .14f) { cell *= 1.25f; Restart(); return; }
        Finish();
    }

    static void Finish()
    {
        buildIndex = -1;
        if (indices.Count < 300) { ready = false; return; }
        // Every cluster moves slightly against its surface normal: the hull stays inside
        // the real panels and cannot shade them where it is coarser than they are.
        float inset = cell * .45f;
        var positions = new Vector3[sums.Count];
        for (int i = 0; i < positions.Length; i++)
        {
            Vector3 centre = sums[i] / counts[i];
            Vector3 normal = normals[i] / counts[i];
            float agreement = normal.magnitude;
            positions[i] = agreement > .55f ? centre - normal / agreement * inset : centre;
        }
        hull = new Mesh { name = "Player car daylight shadow hull", hideFlags = HideFlags.HideAndDontSave,
            indexFormat = positions.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        hull.SetVertices(positions);
        hull.SetTriangles(indices, 0, true);
        hull.UploadMeshData(true);
        HullTriangles = indices.Count / 3;
        if (material == null)
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            material = new Material(lit) { name = "Player car daylight shadow hull", hideFlags = HideFlags.HideAndDontSave };
            material.SetFloat("_Cull", (float)CullMode.Off);
        }
        BuildWheels();
        cells.Clear(); sums.Clear(); normals.Clear(); counts.Clear(); indices.Clear(); faces.Clear();
        ready = true; posesMatch = true;
        if (!subscribed) { RenderPipelineManager.beginCameraRendering += Draw; subscribed = true; }
        Debug.Log("CAR SHADOW HULL: " + owner.name + " parts=" + body.Count + " triangles=" + HullTriangles + " cell=" + cell.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) +
            " wheelTubes=" + wheels.Count + " wheelParts=" + wheelParts.Count + " smallParts=" + small.Count);
    }

    static void BuildWheels()
    {
        owner.GetComponentsInChildren(false, scan);
        var pivots = new HashSet<Transform>();
        foreach (var renderer in wheelParts)
            for (var t = renderer.transform; t != null && t != owner; t = t.parent)
                if (t.name.IndexOf("steering pivot", System.StringComparison.OrdinalIgnoreCase) >= 0) { pivots.Add(t); break; }
        scan.Clear();
        foreach (var pivot in pivots)
        {
            bool any = false; var bounds = new Bounds();
            foreach (var renderer in wheelParts)
            {
                if (!renderer.transform.IsChildOf(pivot) || !renderer.TryGetComponent<MeshFilter>(out var filter)) continue;
                bool rolling = false;
                for (var t = renderer.transform; t != null && t != pivot; t = t.parent)
                    if (t.name.IndexOf("rolling pivot", System.StringComparison.OrdinalIgnoreCase) >= 0) { rolling = true; break; }
                if (!rolling) continue;
                var local = Relative(renderer.transform, pivot);
                var b = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 p = local.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((corner & 1) * 2 - 1, (corner >> 1 & 1) * 2 - 1, (corner >> 2 & 1) * 2 - 1)));
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; } else bounds.Encapsulate(p);
                }
            }
            if (!any) continue;
            Vector3 size = bounds.size;
            int axis = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;
            float radius = .5f * Mathf.Max(size[(axis + 1) % 3], size[(axis + 2) % 3]) - .015f;
            float half = .5f * size[axis] - .012f;
            if (radius < .2f || half < .03f) continue;
            wheels.Add(new Wheel { pivot = pivot, local = Matrix4x4.Translate(bounds.center), mesh = Tube(axis, radius, half) });
        }
        // Without a tube a wheel keeps its own casters.
        if (wheels.Count == 0) wheelParts.Clear();
        else wheelParts.RemoveAll(r => !wheels.Exists(w => r.transform.IsChildOf(w.pivot)));
    }

    // Tread, both side walls down to the rim and one disc in the wheel plane. The rim
    // face and spokes lie outside that disc, so the sun still reaches them.
    static Mesh Tube(int axis, float radius, float half)
    {
        const int Segments = 28;
        float inner = radius * .66f;
        var vertices = new List<Vector3>(Segments * 5 + 1);
        var triangles = new List<int>(Segments * 21);
        Vector3 Place(float along, float r, float angle)
        {
            float c = Mathf.Cos(angle) * r, s = Mathf.Sin(angle) * r;
            return axis == 0 ? new Vector3(along, c, s) : axis == 1 ? new Vector3(s, along, c) : new Vector3(c, s, along);
        }
        for (int i = 0; i < Segments; i++)
        {
            float angle = i * Mathf.PI * 2 / Segments;
            vertices.Add(Place(-half, radius, angle)); vertices.Add(Place(half, radius, angle));
            vertices.Add(Place(-half, inner, angle)); vertices.Add(Place(half, inner, angle));
            vertices.Add(Place(0, inner, angle));
        }
        vertices.Add(Place(0, 0, 0));
        int centre = vertices.Count - 1;
        for (int i = 0; i < Segments; i++)
        {
            int a = i * 5, b = (i + 1) % Segments * 5;
            triangles.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });             // tread
            triangles.AddRange(new[] { a, a + 2, b, b, a + 2, b + 2 });             // side walls
            triangles.AddRange(new[] { a + 1, b + 1, a + 3, a + 3, b + 1, b + 3 });
            triangles.AddRange(new[] { a + 4, b + 4, centre });                    // wheel plane
        }
        var mesh = new Mesh { name = "Player wheel daylight shadow tube", hideFlags = HideFlags.HideAndDontSave };
        mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0, true); mesh.UploadMeshData(true);
        return mesh;
    }

    // Doors, bonnet and boot are part of the hull. While one of them is open the real
    // parts cast again.
    static bool PosesMatch()
    {
        if (model == null) { nextInspection = 0; return false; }
        foreach (var part in body)
        {
            if (part.transform == null) { nextInspection = 0; return false; }
            var now = Relative(part.transform, model); var then = part.pose;
            for (int i = 0; i < 12; i++)
            {
                float was = then[i % 3, i / 3];
                if (Mathf.Abs(now[i % 3, i / 3] - was) > .002f + .002f * Mathf.Abs(was)) return false;
            }
        }
        foreach (var wheel in wheels) if (wheel.pivot == null) { nextInspection = 0; return false; }
        return true;
    }

    static void Switch(bool cast)
    {
        Casting = cast;
        if (!cast)
        {
            foreach (var renderer in silenced)
                if (renderer != null && renderer.shadowCastingMode == ShadowCastingMode.Off) renderer.shadowCastingMode = ShadowCastingMode.On;
            silenced.Clear(); silent.Clear();
            return;
        }
        SilenceAll();
    }

    static void Silence(Renderer renderer)
    {
        if (renderer == null || renderer.shadowCastingMode != ShadowCastingMode.On) return;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        if (silent.Add(renderer)) silenced.Add(renderer);
    }
    static void SilenceAll()
    {
        foreach (var part in body) Silence(part.renderer);
        foreach (var renderer in small) Silence(renderer);
        foreach (var renderer in wheelParts) Silence(renderer);
    }

    static void Draw(ScriptableRenderContext context, Camera camera)
    {
        if (!Casting || !ready || hull == null || model == null || camera.cameraType != CameraType.Game || !camera.CompareTag("MainCamera")) return;
        Graphics.DrawMesh(hull, model.localToWorldMatrix, material, layer, camera, 0, null, ShadowCastingMode.ShadowsOnly, false, null, LightProbeUsage.Off);
        foreach (var wheel in wheels)
            if (wheel.pivot != null)
                Graphics.DrawMesh(wheel.mesh, wheel.pivot.localToWorldMatrix * wheel.local, material, layer, camera, 0, null, ShadowCastingMode.ShadowsOnly, false, null, LightProbeUsage.Off);
    }
}
