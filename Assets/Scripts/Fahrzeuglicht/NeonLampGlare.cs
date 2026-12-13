using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Camera-facing lamp glow for player and traffic vehicles at night.
// Night bloom is deliberately weak (Ultra .08), so a lit LED lens alone reads
// as a flat decal. Two layers, both additive, main camera only:
//  - shape glow: dense soft blobs over each lamp's real lit faces, so a light
//    guide, ring or band blooms along its own form like a real LED;
//  - dazzle: one hard core with halo and faint streak on the low-beam
//    projector, strong only when looking (almost) into the beam.
[DefaultExecutionOrder(32000)]
public sealed class NeonLampGlare : MonoBehaviour
{
    public sealed class Source
    {
        internal Transform anchor;
        internal Vector3 local, localForward;
        // Light colour (linear, normalised) and base glare diameter in metres.
        public Color Colour;
        public float Size;
        // 0 = off. 1 = normal lamp. Values above 1 brighten (high beam, brake).
        public float Power;
        // Beam width: -1 visible from the side (tail lamps), ~.2 narrow front beam.
        public float ConeStart = -.05f, ConeFull = .55f;
        internal float shown, share = 1f;
        // Shape points: no on-axis dazzle boost, faint streak, and their
        // combined brightness converges to one lamp at a distance.
        internal bool point;
        internal Group group;
    }

    static NeonLampGlare instance;
    static readonly List<Source> sources = new List<Source>(256);
    static readonly List<Group> emitterGroups = new List<Group>(32);
    static Material emitterMaterial;
    // Lamp elements redrawn exactly by NeonLampLensDetail (corona rings,
    // projector lenses): the coarse source faces there get no HDR boost.
    struct Cover { public Transform anchor; public Vector3 centre, normal; public float radius; }
    static readonly List<Cover> covers = new List<Cover>();
    static int coverVersion;
    public static void AddCover(Transform anchor, Vector3 centre, Vector3 normal, float radius)
    { covers.Add(new Cover { anchor = anchor, centre = centre, normal = normal.normalized, radius = radius }); coverVersion++; }
    // Exact faces that stay unlit (lamp parts that do not glow on the real
    // car): their HDR boost is removed by face centroid (anchor space, 1 mm).
    static readonly Dictionary<Transform, HashSet<Vector3Int>> darkFaces = new Dictionary<Transform, HashSet<Vector3Int>>();
    static Vector3Int Cell(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
    public static void AddDarkFace(Transform anchor, Vector3 a, Vector3 b, Vector3 c)
    {
        if (!darkFaces.TryGetValue(anchor, out var set)) darkFaces[anchor] = set = new HashSet<Vector3Int>();
        if (set.Add(Cell((a + b + c) / 3f))) coverVersion++;
    }
    // Moves the single front dazzle point of one side (beam glare) to the
    // real low-beam optic of the model (anchor space).
    public static void MoveFrontDazzle(Transform anchor, bool left, Vector3 local)
    {
        foreach (var s in sources)
            if (s.anchor == anchor && s.group == null && s.localForward.z > .5f && (s.local.x < 0f) == left)
                s.local = local;
    }
    public static void ClearCovers(Transform anchor)
    {
        if (covers.RemoveAll(c => c.anchor == anchor || c.anchor == null) > 0) coverVersion++;
        if (anchor != null && darkFaces.Remove(anchor)) coverVersion++;
    }
    static bool Covered(Transform anchor, Vector3 p)
    {
        if (darkFaces.TryGetValue(anchor, out var set))
        {
            var cell = Cell(p);
            for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
                if (set.Contains(cell + new Vector3Int(x, y, z))) return true;
        }
        foreach (var c in covers)
        {
            if (c.anchor != anchor) continue;
            Vector3 d = p - c.centre; float depth = Vector3.Dot(d, c.normal);
            if (Mathf.Abs(depth) < .06f && (d - c.normal * depth).sqrMagnitude < c.radius * c.radius) return true;
        }
        return false;
    }
    // HDR boost on lit lamp faces: drives the URP bloom (threshold 1.2,
    // clamp 8) to a clear, pixel-exact glow.
    const float EmitterBoost = 9f;
    const float RedEmitterBoost = .5f;   // red HDR above ~1.6 turns orange in ACES
    internal static float RedLampBoost = .8f;   // replaces the constant above (was .5)
    // Far glow points of lamps (the lamp faces themselves are too small for bloom there).
    internal static float PointGain = 1.6f;
    internal static float RedEveningGain = 1.5f;
    static Material material, softMaterial;
    sealed class Batch
    {
        public Mesh mesh;
        public readonly List<Vector3> vertices = new List<Vector3>(1024);
        public readonly List<Color> colours = new List<Color>(1024);
        public readonly List<Vector2> uvs = new List<Vector2>(1024);
        public readonly List<int> indices = new List<int>(1536);
        public void Clear() { vertices.Clear(); colours.Clear(); uvs.Clear(); indices.Clear(); }
    }
    readonly Batch dazzleBatch = new Batch(), softBatch = new Batch();
    float nightBlend, nextCitySearch;
    NeonCityLighting city;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; sources.Clear(); emitterGroups.Clear(); }

    public static Source Register(Transform anchor, Vector3 localPosition, Vector3 localForward, Color colour, float size)
    {
        if (anchor == null) return null;
        EnsureInstance();
        var source = new Source { anchor = anchor, local = localPosition, localForward = localForward.normalized, Colour = colour, Size = size };
        sources.Add(source);
        return source;
    }

    public static void Unregister(Source source) { if (source != null) sources.Remove(source); }

    // Several glow points spread over one lamp's real lit faces: an LED
    // guide glows along its own shape (ring, Y, band, four cubes).
    public sealed class Group
    {
        internal readonly List<Source> items = new List<Source>();
        public int Count => items.Count;
        // Exact lit faces of this lamp (anchor space). With bloom active they
        // are redrawn as an HDR boost on the lamp itself, so the camera bloom
        // glows in exactly the visible emitter shape; hidden faces stay hidden.
        internal Mesh emitter; internal Transform emitterAnchor; internal MaterialPropertyBlock block;
        // Large bulb-lamp lenses glow far less per area than LED guides.
        public float EmitterScale = 1f;
        public bool HasEmitter => emitter != null;
        internal List<Vector3> emitterSource; internal Vector3 emitterAxis; internal int emitterCoverVersion;
        public void SetEmitter(Transform anchor, IList<Vector3> triangles, Vector3 axis)
        {
            if (anchor == null || triangles == null || triangles.Count < 3) return;
            emitterSource = new List<Vector3>(triangles); emitterAxis = axis; emitterAnchor = anchor;
            BuildEmitter();
            block = new MaterialPropertyBlock();
            if (!emitterGroups.Contains(this)) emitterGroups.Add(this);
        }
        internal void BuildEmitter()
        {
            emitterCoverVersion = coverVersion;
            var triangles = emitterSource;
            var vertices = new List<Vector3>(triangles.Count); var indices = new List<int>(triangles.Count);
            Vector3 lift = emitterAxis.normalized * .0025f;
            for (int i = 0; i + 2 < triangles.Count; i += 3)
            {
                if ((covers.Count > 0 || darkFaces.Count > 0) && Covered(emitterAnchor, (triangles[i] + triangles[i + 1] + triangles[i + 2]) / 3f)) continue;
                indices.Add(vertices.Count); vertices.Add(triangles[i] + lift); indices.Add(vertices.Count); vertices.Add(triangles[i + 1] + lift); indices.Add(vertices.Count); vertices.Add(triangles[i + 2] + lift);
            }
            if (emitter == null) emitter = new Mesh { name = "Lamp emitter boost" };
            emitter.Clear();
            emitter.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            emitter.SetVertices(vertices); emitter.SetTriangles(indices, 0); emitter.RecalculateBounds();
        }
        public void Set(float power) { foreach (var s in items) s.Power = power; }
        public void SetColour(Color colour) { foreach (var s in items) s.Colour = colour; }
        public void Unregister()
        {
            foreach (var s in items) sources.Remove(s); items.Clear();
            emitterGroups.Remove(this); if (emitter != null) Destroy(emitter); emitter = null;
        }
        // Lit point closest to a reference (e.g. the beam origin).
        public bool TryNearest(Vector3 reference, out Vector3 point)
        {
            point = reference; float best = float.MaxValue;
            foreach (var s in items) { float d = (s.local - reference).sqrMagnitude; if (d < best) { best = d; point = s.local; } }
            return items.Count > 0;
        }
        public Vector3 Centre { get { var c = Vector3.zero; foreach (var s in items) c += s.local; return items.Count > 0 ? c / items.Count : c; } }
    }

    public static void Unregister(Group group) { if (group != null) group.Unregister(); }

    // Fine samples over one lit triangle (about every 1.2 cm). Lamp meshes
    // are coarse; sampling only their face centres left visible "beads".
    public static int AddTriangleSamples(List<Vector3> centres, List<float> areas, Vector3 a, Vector3 b, Vector3 c, float area)
    {
        float edge = Mathf.Max((b - a).magnitude, Mathf.Max((c - b).magnitude, (a - c).magnitude));
        int n = Mathf.Clamp(Mathf.CeilToInt(edge / .012f), 1, 24);
        float each = area / (n * n); int added = 0;
        for (int i = 0; i < n; i++)
        for (int j = 0; j < n - i; j++)
        {
            float u = (i + 1f / 3f) / n, v = (j + 1f / 3f) / n;
            centres.Add(a + (b - a) * u + (c - a) * v); areas.Add(each); added++;
            if (j < n - i - 1)
            {
                u = (i + 2f / 3f) / n; v = (j + 2f / 3f) / n;
                centres.Add(a + (b - a) * u + (c - a) * v); areas.Add(each); added++;
            }
        }
        return added;
    }

    // centres/areas: lit lamp triangles in anchor space. Farthest-point
    // sampling keeps points evenly spaced along thin guides and rings.
    public static Group RegisterShape(Transform anchor, IList<Vector3> centres, IList<float> areas, Vector3 forward, Color colour,
        float spacing, int max, float coneStart, float coneFull, float pointSize = 0f)
    {
        var group = new Group();
        if (anchor == null || centres == null || centres.Count == 0) return group;
        Vector3 weighted = Vector3.zero; float total = 0f;
        for (int i = 0; i < centres.Count; i++) { weighted += centres[i] * areas[i]; total += areas[i]; }
        weighted /= Mathf.Max(total, 1e-9f);
        int first = 0; float best = float.MaxValue;
        for (int i = 0; i < centres.Count; i++) { float d = (centres[i] - weighted).sqrMagnitude; if (d < best) { best = d; first = i; } }
        var chosen = new List<int> { first };
        var nearest = new float[centres.Count];
        for (int i = 0; i < centres.Count; i++) nearest[i] = Vector3.Distance(centres[i], centres[first]);
        while (chosen.Count < max)
        {
            int far = -1; float farDistance = spacing;
            for (int i = 0; i < centres.Count; i++) if (nearest[i] > farDistance) { farDistance = nearest[i]; far = i; }
            if (far < 0) break;
            chosen.Add(far);
            for (int i = 0; i < centres.Count; i++) nearest[i] = Mathf.Min(nearest[i], Vector3.Distance(centres[i], centres[far]));
        }
        // One point on a small lamp scales with the lamp; several points
        // overlap slightly so the guide reads as one continuous glow.
        float extent = 0f; foreach (int i in chosen) extent = Mathf.Max(extent, Vector3.Distance(centres[i], centres[first]));
        float size = pointSize > 0f ? pointSize : chosen.Count == 1 ? Mathf.Clamp(Mathf.Sqrt(total) * 2.2f, .06f, .2f) : Mathf.Clamp(spacing * 3.5f, .05f, .08f);
        float share = 1f / chosen.Count;
        Vector3 axis = forward.normalized;
        foreach (int i in chosen)
        {
            // Sit on the outermost lens face at this spot, not on a reflector
            // bowl or bulb inside the housing that the lens glass would hide.
            Vector3 p = centres[i]; float outer = Vector3.Dot(p, axis);
            for (int j = 0; j < centres.Count; j++)
            {
                Vector3 d = centres[j] - p; d -= axis * Vector3.Dot(d, axis);
                if (d.sqrMagnitude < .0064f) outer = Mathf.Max(outer, Vector3.Dot(centres[j], axis));
            }
            p += axis * (outer - Vector3.Dot(p, axis));
            var s = Register(anchor, p + axis * .015f, forward, colour, size);
            s.ConeStart = coneStart; s.ConeFull = coneFull; s.share = share; s.point = true; s.group = group;
            group.items.Add(s);
        }
        return group;
    }

    static void EnsureInstance()
    {
        if (instance != null) return;
        var go = new GameObject("Vehicle lamp glare");
        // Survives scene loads: sources registered in the next scene keep a drawer.
        DontDestroyOnLoad(go);
        instance = go.AddComponent<NeonLampGlare>();
    }

    void OnDestroy() { if (instance == this) instance = null; if (dazzleBatch.mesh != null) Destroy(dazzleBatch.mesh); if (softBatch.mesh != null) Destroy(softBatch.mesh); }

    static Material GlareMaterial => material != null ? material : material = MakeMaterial("Vehicle lamp glare", false);
    static Material EmitterMaterial
    {
        get
        {
            if (emitterMaterial != null) return emitterMaterial;
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) return null;
            var m = new Material(shader) { name = "Vehicle lamp emitter boost", hideFlags = HideFlags.DontUnloadUnusedAsset };
            m.SetColor("_BaseColor", Color.white); m.SetFloat("_Surface", 1f); m.SetFloat("_Cull", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.One); m.SetFloat("_DstBlend", (float)BlendMode.One);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.Zero); m.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_ZWrite", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = (int)RenderQueue.Transparent + 40;
            return emitterMaterial = m;
        }
    }
    // True while the camera bloom actually runs (Ultra night look or the
    // user's bloom option). Without it the sprite glow stands in.
    static bool BloomActive()
    {
        var stack = VolumeManager.instance.stack;
        var bloom = stack != null ? stack.GetComponent<Bloom>() : null;
        return bloom != null && bloom.active && bloom.intensity.value > .01f;
    }
    static Material SoftMaterial => softMaterial != null ? softMaterial : softMaterial = MakeMaterial("Vehicle lamp shape glow", true);
    static Material MakeMaterial(string name, bool soft)
    {
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) return null;
            var material = new Material(shader) { name = name, hideFlags = HideFlags.DontUnloadUnusedAsset };
            material.SetTexture("_BaseMap", MakeTexture(soft));
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Surface", 1f); material.SetFloat("_Blend", 1f);
            // Pure additive with the profile in RGB: independent of the shader
            // variant (a stripped transparent variant would ignore alpha).
            material.SetFloat("_SrcBlend", (float)BlendMode.One); material.SetFloat("_DstBlend", (float)BlendMode.One);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.Zero); material.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_ZWrite", 0f); material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent + 50;
            return material;
        }
    }

    // Premultiplied: RGB and alpha both carry the profile; vertex colour tints.
    // Half floats avoid visible rings in the faint outer halo.
    static Texture2D MakeTexture(bool soft)
    {
        const int size = 128;
        bool half = SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf);
        var t = new Texture2D(size, size, half ? TextureFormat.RGBAHalf : TextureFormat.RGBA32, true, true)
        { name = soft ? "Vehicle lamp shape glow" : "Vehicle lamp glare", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontUnloadUnusedAsset };
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = (x + .5f) / size * 2f - 1f, v = (y + .5f) / size * 2f - 1f;
            float r = Mathf.Sqrt(u * u + v * v);
            float edge = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - r) / .3f));
            float a;
            if (soft)
                // Bloom hugging the emitter: one smooth bell of moderate width.
                // No peaked centre (reads as glitter) and no wide cloud.
                a = Mathf.Exp(-r * r / .12f) * edge;
            else
            {
                // Projector: small hard core, soft halo, faint lens streak.
                float core = Mathf.Exp(-r * r / .0045f);
                // No horizontal streak: it is a camera artefact and read as fake.
                float inner = Mathf.Exp(-r * r / .05f) * .5f;
                float halo = Mathf.Exp(-r / .18f) * .12f;
                a = Mathf.Clamp01((core + inner + halo) * edge);
            }
            px[y * size + x] = new Color(a, a, a, a);
        }
        t.SetPixels(px); t.Apply(true, true);
        return t;
    }

    void LateUpdate()
    {
        float target = NeonCityLighting.NightActive ? 1f : 0f;
        if (city == null && Time.unscaledTime >= nextCitySearch) { city = FindAnyObjectByType<NeonCityLighting>(); nextCitySearch = Time.unscaledTime + 2f; }
        // Follow the dusk transition gently; an instant day/night switch snaps.
        nightBlend = city != null && city.IsTransitioning ? Mathf.MoveTowards(nightBlend, target, Time.unscaledDeltaTime * .8f) : target;
        Camera cam = Camera.main;
        if (cam == null || sources.Count == 0 || Hidden || GlareMaterial == null || SoftMaterial == null) return;
        dazzleBatch.Clear(); softBatch.Clear();
        bool bloom = BloomActive() && EmitterMaterial != null;
        Transform view = cam.transform;
        Vector3 eye = view.position, right = view.right, up = view.up;
        float dt = Time.unscaledDeltaTime;
        for (int i = sources.Count - 1; i >= 0; i--)
        {
            var s = sources[i];
            if (s.anchor == null) { sources.RemoveAt(i); continue; }
            float wanted = s.anchor.gameObject.activeInHierarchy ? s.Power * nightBlend : 0f;
            // LEDs switch fast but not in a single frame.
            s.shown = Mathf.MoveTowards(s.shown, wanted, dt * 12f);
            if (s.shown <= .002f) continue;
            Vector3 position = s.anchor.TransformPoint(s.local);
            Vector3 toEye = eye - position;
            float distance = toEye.magnitude;
            if (distance < .4f || distance > 420f) continue;
            toEye /= distance;
            Vector3 forward = s.anchor.TransformDirection(s.localForward);
            float facing = Vector3.Dot(forward, toEye);
            float visible = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(s.ConeStart, s.ConeFull, facing));
            if (visible <= .002f) continue;
            // Looking straight into the beam dazzles noticeably more.
            float axis = s.point ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.80f, .985f, facing));
            float intensity = s.shown * visible * (s.point ? 1f : .6f + .55f * axis);
            // Dense shape blobs overlap; far away they merge and together must
            // not exceed one lamp.
            if (s.point) intensity *= Mathf.Lerp(Mathf.Min(1f, .2f + s.share), s.share * 1.5f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 60f, distance)));
            // With real bloom on the lamp faces, sprite points only help where
            // a far lamp is too small for bloom to resolve.
            if (s.point && bloom && s.group != null && s.group.HasEmitter) intensity *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(18f, 45f, distance));
            // Grows slower than distance: far lamps still read as points of
            // light. Close up the projector halo shrinks to the lens itself.
            // The core stays wide enough to round off a projector lens's
            // polygon edge into a soft glowing disc.
            float near = s.point ? 1f : Mathf.Lerp(.55f, 1f, Mathf.Clamp01(distance / 7f));
            float size = s.Size * near * Mathf.Pow(Mathf.Max(1f, distance / 7f), .72f) * (.8f + .35f * axis) * Mathf.Lerp(.75f, 1f, Mathf.Min(1f, s.Power));
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(260f, 420f, distance));
            intensity *= fade;
            // Lift the quad toward the viewer so the car body and lens glass
            // never cut it; buildings and other cars still occlude it.
            Vector3 centre = position + toEye * Mathf.Min(.15f, distance * .05f);
            Vector3 rx = right * size * .5f, ry = up * size * .5f;
            var batch = s.point ? softBatch : dazzleBatch;
            int b = batch.vertices.Count;
            batch.vertices.Add(centre - rx - ry); batch.vertices.Add(centre - rx + ry); batch.vertices.Add(centre + rx + ry); batch.vertices.Add(centre + rx - ry);
            // Gain lifts the hard projector core above the bloom threshold
            // (1.2); the halo and the shape glow stay well below it.
            Color c = s.Colour * (intensity * (s.point ? 1.1f * Mathf.Lerp(1f, PointGain, Mathf.InverseLerp(25f, 70f, distance)) : 2f)); c.a = Mathf.Clamp01(intensity);
            batch.colours.Add(c); batch.colours.Add(c); batch.colours.Add(c); batch.colours.Add(c);
            batch.uvs.Add(new Vector2(0, 0)); batch.uvs.Add(new Vector2(0, 1)); batch.uvs.Add(new Vector2(1, 1)); batch.uvs.Add(new Vector2(1, 0));
            batch.indices.Add(b); batch.indices.Add(b + 1); batch.indices.Add(b + 2); batch.indices.Add(b); batch.indices.Add(b + 2); batch.indices.Add(b + 3);
        }
        if (bloom && nightBlend > .001f)
            for (int g = emitterGroups.Count - 1; g >= 0; g--)
            {
                var group = emitterGroups[g];
                if (group.emitter == null || group.emitterAnchor == null) { emitterGroups.RemoveAt(g); continue; }
                if (group.items.Count == 0 || !group.emitterAnchor.gameObject.activeInHierarchy) continue;
                if (group.emitterCoverVersion != coverVersion && group.emitterSource != null) group.BuildEmitter();
                var first = group.items[0];
                float level = first.shown * nightBlend;
                if (level <= .002f) continue;
                // Red lamps: pure red and a gentler boost. Strong red HDR is
                // pushed toward yellow by the ACES tonemapper.
                Color tint = first.Colour; float boost = EmitterBoost;
                if (tint.r > 4f * tint.g)
                {
                    tint = new Color(1f, .004f, .002f); boost = RedLampBoost;
                    // Blue hour: the lit faces themselves glow a little more, so the camera
                    // bloom follows the exact lamp signature. The night keeps its value.
                    if (NeonCityLighting.EveningActive) boost *= RedEveningGain;
                }
                group.block.SetColor("_BaseColor", tint * (level * boost * group.EmitterScale));
                var rp = new RenderParams(EmitterMaterial)
                {
                    camera = cam, matProps = group.block,
                    shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
                    lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off, layer = 0
                };
                Graphics.RenderMesh(rp, group.emitter, 0, group.emitterAnchor.localToWorldMatrix);
            }
        Draw(softBatch, SoftMaterial, cam, eye, "Vehicle lamp shape glow quads");
        Draw(dazzleBatch, GlareMaterial, cam, eye, "Vehicle lamp glare quads");
    }
    static void Draw(Batch batch, Material mat, Camera cam, Vector3 eye, string name)
    {
        if (batch.indices.Count == 0) return;
        if (batch.mesh == null) { batch.mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 }; batch.mesh.MarkDynamic(); }
        var mesh = batch.mesh;
        mesh.Clear();
        mesh.SetVertices(batch.vertices); mesh.SetColors(batch.colours); mesh.SetUVs(0, batch.uvs); mesh.SetTriangles(batch.indices, 0, false);
        mesh.bounds = new Bounds(eye, Vector3.one * 900f);
        var rp = new RenderParams(mat)
        {
            camera = cam,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
            lightProbeUsage = LightProbeUsage.Off,
            reflectionProbeUsage = ReflectionProbeUsage.Off,
            worldBounds = mesh.bounds,
            layer = 0
        };
        Graphics.RenderMesh(rp, mesh, 0, Matrix4x4.identity);
    }

    public static int ActiveSourceCount => sources.Count;
    // Read access for the evening halo layer (NeonLightHalos); it draws with the same
    // soft glow material, so no further shader program is needed.
    internal static List<Source> RegisteredSources => sources;
    internal static Material SharedSoftMaterial => SoftMaterial;
    // Plain additive HDR colour without a texture (brake disc glow).
    internal static Material SharedEmitterMaterial => EmitterMaterial;
    // Diagnostics: suppress drawing for glare-off comparison photos.
    public static bool Hidden;
    public static string DescribeSources(Transform root)
    {
        var text = new System.Text.StringBuilder();
        foreach (var s in sources)
            if (s.anchor != null && s.anchor.IsChildOf(root))
                text.Append(System.FormattableString.Invariant($"[{s.anchor.name}:{s.local.x:F3},{s.local.y:F3},{s.local.z:F3} p={s.Power:F2}]"));
        return text.ToString();
    }
    // Diagnostics: world centre of one lamp's glow points (front/rear, left/right).
    public static bool TryLampCentre(Transform root, bool front, bool left, out Vector3 centre)
    {
        centre = Vector3.zero; int count = 0;
        foreach (var s in sources)
        {
            if (!s.point || s.anchor == null || !s.anchor.IsChildOf(root)) continue;
            if ((s.localForward.z > 0f) != front || (s.local.x < 0f) != left) continue;
            centre += s.anchor.TransformPoint(s.local); count++;
        }
        if (count > 0) centre /= count;
        return count > 0;
    }
}
