using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

// City townhouses instead of the generated residential blocks: every building of the generated
// residential templates (neo_compact_townhomes, neo_linear_apartment_homes, neo_l_corner_apartments,
// neo_courtyard_apartments, neo_stepped_terraces) outside industrial areas is rebuilt from the
// Poly Haven "Modular Urban Apartments Facade" kit (CC0) as a classic city house that fills its
// physical envelope exactly (same collider, same street line): plinth, tall ground-floor windows
// and doors, sill band, floor cornices, window bays with real frames, corner pilasters and a
// crown cornice on top, flat roof. The original model stays loaded but hidden (renderers and
// LOD group off), so nothing in the baked placement changes and the switch is reversible.
//
// Two meshes per house: a cheap one (walls with recessed glass, bands, simple crown) that always
// renders and casts the shadows, and within DetailRange a detailed one with the kit's window and
// door frames, pilasters and crown on the faces that look onto a street. Glass uses the building's
// own room-interior material (lit rooms at night), walls one of three facade finishes: the kit's
// terracotta plaster, or the game's white stucco or graphite concrete scan materials.
// Kit file: StreamingAssets/NeonStreet/kits/facade.nsk (Tools/Strassenbild20261201/gltf_kit.py).
// Off: -neon-no-townhouses.
internal static class NeonTownhouses
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-no-townhouses") < 0;
    internal static float Range = 520f, DetailRange = 105f, DetailRelease = 140f, CullHeight = .008f;
    public static int Houses { get; private set; }
    public static int Detailed { get; private set; }
    public static int Candidates { get; private set; }

    static readonly HashSet<string> Templates = new HashSet<string>(StringComparer.Ordinal)
        { "neo_compact_townhomes", "neo_linear_apartment_homes", "neo_l_corner_apartments", "neo_courtyard_apartments", "neo_stepped_terraces" };
    const int Wall = 0, Objects = 1, Glass = 2, Trim1 = 3, Trim2 = 4, Roof = 5, Fire1 = 6, Fire2 = 7, Air1 = 8, Air2 = 9, AirRust1 = 10, AirRust2 = 11, Gutter = 12, Slots = 13;
    static readonly Material[] kitMaterials = new Material[Slots]; static bool addOns;
    static List<int>[] IntLists() { var a = new List<int>[Slots]; for (int k = 0; k < Slots; k++) a[k] = new List<int>(); return a; }
    static List<CombineInstance>[] CombineLists() { var a = new List<CombineInstance>[Slots]; for (int k = 0; k < Slots; k++) a[k] = new List<CombineInstance>(); return a; }
    const float Bay = 3f, Storey = 3f, Crown = .75f;

    sealed class Part { public int slot; public Vector3[] v, n; public Vector4[] t; public Vector2[] uv; public int[] i; }
    sealed class Module { public string name; public Vector3 min, max; public Vector4[] holes; public Part[] parts; public Mesh mesh; public int[] sub; }
    sealed class House
    {
        public NeonMapUrbanLayout.Building b; public GameObject root; public MeshRenderer far, near; public Mesh farMesh, nearMesh;
        public List<Renderer> hidden = new List<Renderer>(); public LODGroup originalLod; public Vector3 centre; public Material[] materials;
        public bool[] streetFace = new bool[4];
        public bool detailed; public List<MeshRenderer> nearParts = new List<MeshRenderer>(); public List<Mesh> nearMeshes = new List<Mesh>();
    }
    // A detailed mesh is combined one material slot per frame (each slot its own renderer), so no frame pays for a whole house.
    sealed class Job { public House h; public CombineInstance[][] lists = new CombineInstance[Slots][]; public Mesh proc; public int next; public List<(int slot, Mesh mesh)> made = new List<(int, Mesh)>(); }
    static Job job;

    static bool loaded, failed;
    static readonly Dictionary<string, Module> modules = new Dictionary<string, Module>(StringComparer.Ordinal);
    static Material objects, trim1, trim2, terracotta; static Texture2D plasterDiffuse, plasterNormal, plasterArm;
    static NeonWorldStreamer streamer; static float nextStreamerSearch, nextScan;
    static NeonMasterPlan plan;
    static Dictionary<Vector2Int, List<NeonMapUrbanLayout.Building>> byChunk;
    static readonly Dictionary<Vector2Int, Transform> chunkRoots = new Dictionary<Vector2Int, Transform>();
    static readonly Dictionary<string, House> houses = new Dictionary<string, House>(StringComparer.Ordinal);
    static readonly HashSet<string> refused = new HashSet<string>(StringComparer.Ordinal);
    static readonly Dictionary<Material, Material> terracottaFor = new Dictionary<Material, Material>();
    static readonly List<(NeonMapUrbanLayout.Building b, Transform original)> queue = new List<(NeonMapUrbanLayout.Building, Transform)>();
    static readonly List<House> detailQueue = new List<House>();

    static bool shown = true;
    // Live switch (probe comparisons): hiding the townhouses shows the original blocks again.
    static void Show(bool on)
    {
        shown = on;
        foreach (var h in houses.Values)
        {
            if (h.root == null) continue;
            h.root.SetActive(on);
            foreach (var r in h.hidden) if (r != null) r.enabled = !on;
            if (h.originalLod != null) h.originalLod.enabled = !on;
        }
    }

    internal static void Tick()
    {
        if (!Enabled) { if (shown && houses.Count > 0) Show(false); return; }
        if (!shown) Show(true);
        if (failed || !NeonMapRebuildMode.Enabled || !NeonMapUrbanLayout.Ready) return;
        if (streamer == null && Time.unscaledTime >= nextStreamerSearch)
        {
            nextStreamerSearch = Time.unscaledTime + 2f;
            streamer = UnityEngine.Object.FindAnyObjectByType<NeonWorldStreamer>();
        }
        var view = Camera.main;
        if (streamer == null || view == null) return;
        if (!loaded)
        {
            loaded = true;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try { if (!Load()) { failed = true; return; } Index(); }
            catch (Exception e) { failed = true; Debug.LogWarning("NEON TOWNHOUSES: off, " + e.GetType().Name + ": " + e.Message); return; }
            loadMs = (float)watch.Elapsed.TotalMilliseconds;
        }
        Vector3 eye = view.transform.position;
        // One heavy step per frame at most: a new house, else a detail build.
        if (queue.Count > 0)
        {
            var (b, original) = queue[queue.Count - 1]; queue.RemoveAt(queue.Count - 1);
            if (original != null && !houses.ContainsKey(b.Id))
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var house = Create(b, original);
                createMs = Mathf.Max(createMs, (float)watch.Elapsed.TotalMilliseconds);
                if (house == null) refused.Add(b.Id); else houses[b.Id] = house;
            }
        }
        else
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (job != null) Step(eye);
            else if (detailQueue.Count > 0)
            {
                var h = detailQueue[detailQueue.Count - 1]; detailQueue.RemoveAt(detailQueue.Count - 1);
                if (h.root != null && !h.detailed && Vector3.Distance(eye, h.centre) < DetailRange) Begin(h);
            }
            detailMs = Mathf.Max(detailMs, (float)watch.Elapsed.TotalMilliseconds);
        }
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + .3f;
        // Forget houses whose chunk was unloaded; queue detail swaps by distance (nearest served first).
        var gone = new List<string>(); int detailed = 0; detailQueue.Clear();
        foreach (var pair in houses)
        {
            var h = pair.Value;
            if (h.root == null) { if (h.farMesh) UnityEngine.Object.Destroy(h.farMesh); foreach (var m in h.nearMeshes) if (m) UnityEngine.Object.Destroy(m); gone.Add(pair.Key); continue; }
            float d = Vector3.Distance(eye, h.centre);
            if (!h.detailed && d < DetailRange && (job == null || job.h != h)) detailQueue.Add(h);
            else if (h.detailed && d > DetailRelease) Release(h);
            if (h.detailed) detailed++;
        }
        foreach (var id in gone) houses.Remove(id);
        detailQueue.Sort((x, y) => Vector3.Distance(eye, y.centre).CompareTo(Vector3.Distance(eye, x.centre)));
        Detailed = detailed;
        // New houses in loaded chunks within range, nearest served first.
        queue.Clear();
        var eye2 = new Vector2(eye.x, eye.z);
        foreach (var pair in byChunk)
        {
            var list = pair.Value;
            if (list.Count == 0 || !streamer.IsChunkLoaded(pair.Key)) continue;
            foreach (var b in list)
            {
                if (houses.ContainsKey(b.Id) || refused.Contains(b.Id)) continue;
                if ((eye2 - b.Center).sqrMagnitude > Range * Range) continue;
                var original = Find(pair.Key, b);
                if (original == null) { misses++; if (lastMiss == null) lastMiss = Where(b); continue; }
                queue.Add((b, original));
            }
        }
        queue.Sort((x, y) => (y.b.Center - eye2).sqrMagnitude.CompareTo((x.b.Center - eye2).sqrMagnitude));
        Houses = houses.Count;
    }

    // ---------- loading ----------
    static string folder; static Material normalTemplate; static Shader lit;
    static bool Load()
    {
        folder = Path.Combine(Application.streamingAssetsPath, "NeonStreet", "kits");
        lit = Shader.Find("Universal Render Pipeline/Lit");
        if (!File.Exists(Path.Combine(folder, "facade.nsk")) || lit == null) { Debug.LogWarning("NEON TOWNHOUSES: kit missing in " + folder); return false; }
        foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            if (m != null && m.shader == lit && m.shaderKeywords.Length == 1 && m.shaderKeywords[0] == "_NORMALMAP" && !m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT")) { normalTemplate = m; break; }
        Kit("facade.nsk", name => name.EndsWith("_glass", StringComparison.Ordinal) ? Glass : name.EndsWith("_plaster", StringComparison.Ordinal) ? Wall :
            name.EndsWith("_objects", StringComparison.Ordinal) ? Objects : name.EndsWith("_trim_01", StringComparison.Ordinal) ? Trim1 : Trim2);
        objects = kitMaterials[Objects]; trim1 = kitMaterials[Trim1]; trim2 = kitMaterials[Trim2];
        // Add-ons on the detailed houses: fire escapes, wall air conditioners, downpipes (optional files).
        addOns = File.Exists(Path.Combine(folder, "fireescape.nsk")) && File.Exists(Path.Combine(folder, "aircon.nsk")) && File.Exists(Path.Combine(folder, "gutter.nsk"));
        if (addOns)
        {
            Kit("fireescape.nsk", name => name.EndsWith("_02", StringComparison.Ordinal) ? Fire2 : Fire1);
            Kit("aircon.nsk", name => name.Contains("rusted") ? (name.EndsWith("_02", StringComparison.Ordinal) ? AirRust2 : AirRust1) : (name.EndsWith("_02", StringComparison.Ordinal) ? Air2 : Air1));
            Kit("gutter.nsk", name => Gutter);
        }
        Debug.Log("NEON TOWNHOUSES: kits " + modules.Count + " modules, add-ons " + (addOns ? "on" : "off") + ", normal maps " + (normalTemplate != null ? "on" : "off"));
        return objects != null && trim1 != null && trim2 != null && plasterDiffuse != null && modules.ContainsKey("wall_standard_standard_01");
    }

    static Texture2D Texture(string name, bool linear)
    {
        if (string.IsNullOrEmpty(name)) return null;
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { name = name, anisoLevel = 4, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontUnloadUnusedAsset };
        if (!t.LoadImage(File.ReadAllBytes(Path.Combine(folder, name)), false)) return null;
        t.Compress(true); t.Apply(true, true);
        return t;
    }

    static void Kit(string fileName, Func<string, int> slotFor)
    {
        string file = Path.Combine(folder, fileName);
        using var reader = new BinaryReader(File.OpenRead(file));
        if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "NSK1") throw new InvalidDataException(file);
        string Str() => Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32()));
        int count = reader.ReadInt32(); var slotOf = new int[count];
        for (int m = 0; m < count; m++)
        {
            string name = Str(), diffuse = Str(), normal = Str(), arm = Str(); float metallic = reader.ReadSingle(), smoothness = reader.ReadSingle();
            int slot = slotOf[m] = slotFor(name);
            if (slot == Glass || kitMaterials[slot] != null) continue;
            if (slot == Wall) { if (plasterDiffuse == null) { plasterDiffuse = Texture(diffuse, false); plasterNormal = Texture(normal, true); plasterArm = Texture(arm, true); } continue; }
            var normalMap = normalTemplate != null ? Texture(normal, true) : null;
            var material = normalMap != null ? new Material(normalTemplate) : new Material(lit);
            material.name = "Townhouse " + name; material.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var baseMap = Texture(diffuse, false);
            // Air-conditioner grilles come with an opacity mask instead of a colour map: drawn opaque as grey bars over dark gaps.
            bool mask = diffuse.Contains("opacity");
            material.SetColor("_BaseColor", baseMap == null ? new Color(.2f, .21f, .22f) : mask ? new Color(.42f, .43f, .44f) : Color.white); material.SetTexture("_BaseMap", baseMap);
            if (normalMap != null) { material.SetTexture("_BumpMap", normalMap); material.SetFloat("_BumpScale", 1f); }
            material.SetFloat("_Metallic", metallic); material.SetFloat("_Smoothness", smoothness);
            kitMaterials[slot] = material;
        }
        int moduleCount = reader.ReadInt32();
        for (int k = 0; k < moduleCount; k++)
        {
            var module = new Module { name = Str() };
            module.min = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            module.max = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            module.holes = new Vector4[reader.ReadInt32()];
            for (int h = 0; h < module.holes.Length; h++) module.holes[h] = new Vector4(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            module.parts = new Part[reader.ReadInt32()];
            for (int p = 0; p < module.parts.Length; p++)
            {
                var part = new Part { slot = slotOf[reader.ReadInt32()] };
                int vc = reader.ReadInt32(), ic = reader.ReadInt32();
                part.v = new Vector3[vc]; part.n = new Vector3[vc]; part.t = new Vector4[vc]; part.uv = new Vector2[vc]; part.i = new int[ic];
                var f = Floats(reader, vc * 12);
                for (int j = 0; j < vc; j++) part.v[j] = new Vector3(f[j * 3], f[j * 3 + 1], f[j * 3 + 2]);
                for (int j = 0, o = vc * 3; j < vc; j++) part.n[j] = new Vector3(f[o + j * 3], f[o + j * 3 + 1], f[o + j * 3 + 2]);
                for (int j = 0, o = vc * 6; j < vc; j++) part.t[j] = new Vector4(f[o + j * 4], f[o + j * 4 + 1], f[o + j * 4 + 2], f[o + j * 4 + 3]);
                for (int j = 0, o = vc * 10; j < vc; j++) part.uv[j] = new Vector2(f[o + j * 2], f[o + j * 2 + 1]);
                Buffer.BlockCopy(reader.ReadBytes(ic * 4), 0, part.i, 0, ic * 4);
                module.parts[p] = part;
            }
            // One small readable mesh per module, one submesh per slot (parts of the same slot merged), for Mesh.CombineMeshes.
            module.sub = new int[Slots]; for (int j = 0; j < Slots; j++) module.sub[j] = -1;
            var mesh = new Mesh { name = "Townhouse module " + module.name, hideFlags = HideFlags.DontUnloadUnusedAsset };
            int total = 0; foreach (var part in module.parts) total += part.v.Length;
            if (total > 65000) mesh.indexFormat = IndexFormat.UInt32;
            var mv = new List<Vector3>(total); var mn = new List<Vector3>(total); var mt = new List<Vector4>(total); var mu = new List<Vector2>(total);
            var bySlot = new Dictionary<int, List<int>>(); int offset = 0;
            foreach (var part in module.parts)
            {
                mv.AddRange(part.v); mn.AddRange(part.n); mt.AddRange(part.t); mu.AddRange(part.uv);
                if (!bySlot.TryGetValue(part.slot, out var list)) bySlot.Add(part.slot, list = new List<int>());
                foreach (int j in part.i) list.Add(j + offset);
                offset += part.v.Length;
            }
            mesh.SetVertices(mv); mesh.SetNormals(mn); mesh.SetTangents(mt); mesh.SetUVs(0, mu);
            mesh.subMeshCount = bySlot.Count; int sub = 0;
            foreach (var pair in bySlot) { mesh.SetTriangles(pair.Value, sub, true); module.sub[pair.Key] = sub++; }
            module.mesh = mesh;
            modules[module.name] = module;
        }
    }

    static float[] Floats(BinaryReader reader, int count)
    {
        var bytes = reader.ReadBytes(count * 4); var f = new float[count];
        Buffer.BlockCopy(bytes, 0, f, 0, bytes.Length);
        return f;
    }

    static void Index()
    {
        plan = NeonMasterPlan.Load();
        byChunk = new Dictionary<Vector2Int, List<NeonMapUrbanLayout.Building>>();
        int candidates = 0;
        foreach (var b in NeonMapUrbanLayout.Shared.Buildings)
        {
            if (b == null || !b.Placed || b.DistrictProfile == "industry-hall") continue;
            if (!Templates.Contains(ModelId(b))) continue;
            string area = plan != null ? plan.AreaName(b.Center) ?? "" : "";
            if (area.Contains("Gewerbe") || area.Contains("Industrie") || area.Contains("Logistik") || area.Contains("Hafen")) continue;
            var shape = NeonMapBuildingPhysicalEnvelope.For(b);
            if (shape.Height < 5.5f || shape.Height > 27f || shape.Size.x < 5f || shape.Size.y < 5f || shape.Size.x > 75f || shape.Size.y > 75f) continue;
            var key = new Vector2Int(b.ChunkX, b.ChunkZ);
            if (!byChunk.TryGetValue(key, out var list)) byChunk.Add(key, list = new List<NeonMapUrbanLayout.Building>());
            list.Add(b); candidates++;
        }
        Candidates = candidates;
        Debug.Log("NEON TOWNHOUSES: " + candidates + " residential blocks in " + byChunk.Count + " chunks");
    }

    // The generated blocks sit in the external palette (SourceAssetId); variant templates are looked up as well.
    internal static string ModelId(NeonMapUrbanLayout.Building b)
    {
        if (b.ExternalModel) return b.SourceAssetId ?? "";
        return NeonMapBuildingVariants.TryGet(b, out var template, out _) && template != null ? template.Id : "";
    }

    static Transform Find(Vector2Int chunk, NeonMapUrbanLayout.Building b)
    {
        if (!chunkRoots.TryGetValue(chunk, out var root) || root == null)
        {
            var go = GameObject.Find("Map-native mixed district architecture " + chunk.x + "," + chunk.y);
            root = go != null ? go.transform : null; chunkRoots[chunk] = root;
            if (root == null) { rootMisses++; return null; }
        }
        string prefix = b.Id + " / ";
        for (int k = 0; k < root.childCount; k++)
        {
            var child = root.GetChild(k);
            if (child.name.StartsWith(prefix, StringComparison.Ordinal)) return child;
        }
        return null;
    }

    // ---------- houses ----------
    static uint Hash(string id) { uint h = 2166136261u; foreach (char ch in id) { h ^= ch; h *= 16777619u; } return h; }
    static float Unit(uint h, int salt)
    {
        uint x = h ^ (uint)(salt * 0x9E3779B9u); x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16;
        return (x & 0xFFFFFF) / 16777216f;
    }

    static House Create(NeonMapUrbanLayout.Building b, Transform original)
    {
        var renderers = original.GetComponentsInChildren<Renderer>(false);
        Material glass = null, stucco = null, concrete = null, roof = null; Renderer sample = null;
        foreach (var r in renderers)
        {
            if (!r.enabled) continue;
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                string s = m.shader != null ? m.shader.name : "";
                if (glass == null && s == "NeonDistrict/MapFacade/Rooms") glass = m;
                else if (s == "NeonDistrict/MapFacade/PBR" && m.name.Contains("stucco") && stucco == null) { stucco = m; sample = r; }
                else if (s == "NeonDistrict/MapFacade/PBR" && m.name.Contains("concrete") && concrete == null) concrete = m;
                else if (roof == null && m.name.Contains("bitumen")) roof = m;
            }
        }
        if (glass == null || stucco == null || roof == null) return null;
        uint h = Hash(b.Id);
        float pick = Unit(h, 1);
        Material wall = pick < .45f ? Terracotta(stucco) : pick < .8f || concrete == null ? stucco : concrete;
        var materials = (Material[])kitMaterials.Clone(); materials[Wall] = wall; materials[Glass] = glass; materials[Roof] = roof;
        var house = new House { b = b, materials = materials };
        var shape = NeonMapBuildingPhysicalEnvelope.For(b);
        float ground = NeonMapBuildingPhysicalEnvelope.Ground(b, shape, out float foundation);
        house.centre = new Vector3(shape.Center.x, ground + shape.Height * .5f, shape.Center.y);
        // Faces that look onto a street get the detailed frames when close.
        for (int f = 0; f < 4; f++)
        {
            Face(shape, f, out var n, out _, out _, out var start, out float length);
            Vector2 mid = new Vector2(start.x, start.z) + new Vector2(Vector3.Cross(Vector3.up, n).x, Vector3.Cross(Vector3.up, n).z) * (length * .5f);
            var foot = NeonExactRoadLayout.Shared.Nearest(mid + new Vector2(n.x, n.z) * 3f);
            Vector2 toRoad = foot.PositionXZ - mid;
            house.streetFace[f] = toRoad.magnitude < 30f && Vector2.Dot(toRoad, new Vector2(n.x, n.z)) > .5f;
        }
        house.root = new GameObject("Townhouse " + b.Id);
        house.root.layer = original.gameObject.layer;
        house.root.transform.SetParent(original.parent, false);
        house.root.transform.SetPositionAndRotation(new Vector3(shape.Center.x, ground, shape.Center.y), Quaternion.identity);
        house.farMesh = Build(b, shape, ground, foundation, false, house.streetFace);
        house.far = Renderer(house, "far", house.farMesh, slotsUsed, sample, ShadowCastingMode.On);
        var lod = house.root.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(CullHeight, new Renderer[] { house.far }) });
        lod.RecalculateBounds();
        // Hide the generated block (renderers and LOD switching); colliders stay.
        house.originalLod = original.GetComponent<LODGroup>();
        if (house.originalLod != null) house.originalLod.enabled = false;
        foreach (var r in renderers) if (r.enabled) { r.enabled = false; house.hidden.Add(r); }
        return house;
    }

    static MeshRenderer Renderer(House house, string name, Mesh mesh, int[] slots, Renderer sample, ShadowCastingMode shadows)
    {
        var go = new GameObject(name); go.layer = house.root.layer;
        go.transform.SetParent(house.root.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterials = Materials(house, slots);
        r.shadowCastingMode = shadows; r.receiveShadows = true;
        if (sample != null)
        {
            r.lightProbeUsage = sample.lightProbeUsage; r.reflectionProbeUsage = sample.reflectionProbeUsage;
            r.renderingLayerMask = sample.renderingLayerMask; r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
        }
        return r;
    }

    static Material[] Materials(House house, int[] slots)
    {
        var list = new Material[slots.Length];
        for (int k = 0; k < slots.Length; k++) list[k] = house.materials[slots[k]];
        return list;
    }

    static void Begin(House h)
    {
        var shape = NeonMapBuildingPhysicalEnvelope.For(h.b);
        float ground = NeonMapBuildingPhysicalEnvelope.Ground(h.b, shape, out float foundation);
        Build(h.b, shape, ground, foundation, true, h.streetFace, true);
        // Sized here, not in the field initialiser: grafted builds keep an existing nested type's old constructor.
        job = new Job { h = h, proc = lastProc, lists = new CombineInstance[Slots][] };
        for (int k = 0; k < Slots; k++) job.lists[k] = C[k].Count > 0 ? C[k].ToArray() : null;
    }

    static void Step(Vector3 eye)
    {
        var h = job.h;
        if (h.root == null || Vector3.Distance(eye, h.centre) > DetailRelease)
        {
            foreach (var (_, m) in job.made) UnityEngine.Object.Destroy(m);
            UnityEngine.Object.Destroy(job.proc); job = null; return;
        }
        while (job.next < Slots && job.lists[job.next] == null) job.next++;
        if (job.next < Slots)
        {
            var m = new Mesh { name = "Townhouse " + h.b.Id + " detail " + job.next, indexFormat = IndexFormat.UInt32 };
            m.CombineMeshes(job.lists[job.next], true, true, false);
            m.RecalculateBounds(); m.UploadMeshData(true);
            job.made.Add((job.next, m)); job.next++;
            return;
        }
        UnityEngine.Object.Destroy(job.proc);
        var sample = h.hidden.Count > 0 ? h.hidden[0] : null;
        foreach (var (slot, m) in job.made)
        {
            var r = Renderer(h, "near " + slot, m, new[] { slot }, sample, slot == Fire1 || slot == Fire2 ? ShadowCastingMode.On : ShadowCastingMode.Off);
            h.nearParts.Add(r); h.nearMeshes.Add(m);
        }
        var all = new List<Renderer> { h.far }; all.AddRange(h.nearParts);
        h.root.GetComponent<LODGroup>().SetLODs(new[] { new LOD(CullHeight, all.ToArray()) });
        // The cheap mesh keeps casting the shadow; the detailed one only draws.
        h.far.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        h.detailed = true; job = null;
    }

    static void Release(House h)
    {
        foreach (var r in h.nearParts) if (r != null) UnityEngine.Object.Destroy(r.gameObject);
        foreach (var m in h.nearMeshes) if (m != null) UnityEngine.Object.Destroy(m);
        h.nearParts.Clear(); h.nearMeshes.Clear(); h.detailed = false;
        if (h.root != null)
        {
            h.root.GetComponent<LODGroup>().SetLODs(new[] { new LOD(CullHeight, new Renderer[] { h.far }) });
            h.far.shadowCastingMode = ShadowCastingMode.On;
        }
    }

    static Material Terracotta(Material stucco)
    {
        if (terracottaFor.TryGetValue(stucco, out var known)) return known;
        var m = new Material(stucco) { name = "Townhouse terracotta plaster", hideFlags = HideFlags.DontUnloadUnusedAsset };
        // The scan path projects _DetailAlbedoMap in world space (scale in its _ST); arm and relief beside it.
        Vector4 st = m.HasProperty("_DetailAlbedoMap") ? m.GetVector("_DetailAlbedoMap_ST") : new Vector4(.33f, .33f, 0, 0);
        m.SetTexture("_DetailAlbedoMap", plasterDiffuse); m.SetVector("_DetailAlbedoMap_ST", new Vector4(1f / 3f, 1f / 3f, 0f, 0f));
        if (m.HasProperty("_WallDetailArm") && plasterArm != null) m.SetTexture("_WallDetailArm", plasterArm);
        if (m.HasProperty("_WallDetailNormal") && plasterNormal != null) m.SetTexture("_WallDetailNormal", plasterNormal);
        m.SetTexture("_BaseMap", plasterDiffuse); m.SetColor("_BaseColor", Color.white);
        if (plasterNormal != null) m.SetTexture("_BumpMap", plasterNormal);
        Debug.Log("NEON TOWNHOUSES: terracotta from " + stucco.name + " (stucco scan scale " + st.x.ToString("F3") + ")");
        return terracottaFor[stucco] = m;
    }

    // Face f of the envelope box: outward normal n, along-direction r (module +x), start corner on the ground plane.
    static void Face(NeonMapBuildingPhysicalEnvelope.Shape shape, int f, out Vector3 n, out Vector3 r, out float depth, out Vector3 start, out float length)
    {
        Vector3 R = new Vector3(shape.Right.x, 0f, shape.Right.y).normalized, F = new Vector3(shape.Front.x, 0f, shape.Front.y).normalized;
        float hw = shape.Size.x * .5f, hd = shape.Size.y * .5f;
        n = f == 0 ? F : f == 1 ? R : f == 2 ? -F : -R;
        r = Vector3.Cross(Vector3.up, n).normalized;
        depth = (f == 0 || f == 2) ? hd : hw;
        length = (f == 0 || f == 2) ? shape.Size.x : shape.Size.y;
        Vector3 c = new Vector3(shape.Center.x, 0f, shape.Center.y);
        start = c + n * depth - r * (length * .5f);
    }

    // ---------- mesh assembly ----------
    static readonly List<Vector3> V = new List<Vector3>(65536), N = new List<Vector3>(65536);
    static readonly List<Vector4> T = new List<Vector4>(65536); static readonly List<Vector2> U = new List<Vector2>(65536);
    static readonly List<int>[] I = IntLists();
    static Vector3 origin;

    static readonly List<CombineInstance>[] C = CombineLists();
    static void Put(string name, Vector3 at, Vector3 n, Vector3 r, Vector3 scale, int onlySlot = -1)
    {
        if (!modules.TryGetValue(name, out var module)) return;
        var matrix = Matrix4x4.TRS(at - origin, Quaternion.LookRotation(n, Vector3.up), scale);
        for (int slot = 0; slot < Slots; slot++)
            if (module.sub[slot] >= 0 && (onlySlot < 0 || slot == onlySlot))
                C[slot].Add(new CombineInstance { mesh = module.mesh, subMeshIndex = module.sub[slot], transform = matrix });
    }

    static void Quad(int slot, Vector3 a, Vector3 bx, Vector3 by, Vector3 normal, Vector2 uv0, Vector2 uvSize)
    {
        int k = V.Count; var t = bx.normalized; var tangent = new Vector4(t.x, t.y, t.z, 1f);
        V.Add(a - origin); V.Add(a + by - origin); V.Add(a + bx + by - origin); V.Add(a + bx - origin);
        for (int j = 0; j < 4; j++) { N.Add(normal); T.Add(tangent); }
        U.Add(uv0); U.Add(uv0 + new Vector2(0f, uvSize.y)); U.Add(uv0 + uvSize); U.Add(uv0 + new Vector2(uvSize.x, 0f));
        // Clockwise seen from the normal side (Unity front face).
        if (Vector3.Dot(Vector3.Cross(by, bx), normal) >= 0f) { I[slot].Add(k); I[slot].Add(k + 1); I[slot].Add(k + 2); I[slot].Add(k); I[slot].Add(k + 2); I[slot].Add(k + 3); }
        else { I[slot].Add(k); I[slot].Add(k + 2); I[slot].Add(k + 1); I[slot].Add(k); I[slot].Add(k + 3); I[slot].Add(k + 2); }
    }

    // Glass recessed into a wall hole plus the four reveal faces (cheap mesh, or behind the frames).
    static void Hole(Vector4 hole, Vector3 at, Vector3 n, Vector3 r, Vector3 scale, bool glass)
    {
        const float recess = .14f;
        Vector3 a = at + r * (hole.x * scale.x) + Vector3.up * (hole.y * scale.y), w = r * ((hole.z - hole.x) * scale.x), hgt = Vector3.up * ((hole.w - hole.y) * scale.y), back = -n * recess;
        if (glass) Quad(Glass, a + back, w, hgt, n, Vector2.zero, Vector2.one);
        Vector2 u = new Vector2(.2f, .2f);
        Quad(Wall, a, back, hgt, r, Vector2.zero, u);                 // left jamb faces +r
        Quad(Wall, a + w, hgt, back, -r, Vector2.zero, u);            // right jamb faces -r
        Quad(Wall, a + hgt, back, w, -Vector3.up, Vector2.zero, u);   // head faces down
        Quad(Wall, a, w, back, Vector3.up, Vector2.zero, u);          // sill faces up
    }

    static readonly List<(int face, int bay, int storey, bool plain)> spots = new List<(int, int, int, bool)>();
    // A kit part placed in a facade frame: local x along the face, y up, z out of the wall (wall plane z = 0).
    static void Attach(string name, Vector3 start, Vector3 n, Vector3 r, Vector3 local, Quaternion rotation, Vector3 scale)
    {
        if (!modules.TryGetValue(name, out var module)) return;
        var matrix = Matrix4x4.TRS(start - origin, Quaternion.LookRotation(n, Vector3.up), Vector3.one) * Matrix4x4.TRS(local, rotation, scale);
        for (int slot = 0; slot < Slots; slot++)
            if (module.sub[slot] >= 0) C[slot].Add(new CombineInstance { mesh = module.mesh, subMeshIndex = module.sub[slot], transform = matrix });
    }

    static void AddOns(NeonMapUrbanLayout.Building b, NeonMapBuildingPhysicalEnvelope.Shape shape, uint h, int floors, float sy, bool[] streetFace)
    {
        float storey = Storey * sy, top = floors * storey;
        // Fire escape on a side wall (the street side for corner houses): a platform with railing at every upper
        // floor, stairs from each platform down through its opening to the one below; none in front of the shops.
        if (Unit(h, 20) < .45f && floors >= 2)
        {
            int side = streetFace[1] ? 1 : streetFace[3] ? 3 : (Unit(h, 21) < .5f ? 1 : 3);
            Face(shape, side, out var n, out var r, out _, out var start, out float length);
            if (length >= 5.6f)
            {
                int bays = Mathf.Max(1, Mathf.RoundToInt(length / Bay)); float sx = length / (bays * Bay);
                float cx = Mathf.Clamp(Mathf.Round(bays * .5f) * Bay * sx, 2.7f, length - 2.7f), k = storey / 4f;
                for (int s = 1; s < floors; s++)
                {
                    float y = s * storey;
                    Attach(s == 1 ? "modular_fire_escape_platform_bottom" : "modular_fire_escape_platform_middle", start, n, r, new Vector3(cx + .1f, y - .05f, .87f), Quaternion.identity, Vector3.one);
                    Attach("modular_fire_escape_railing_middle", start, n, r, new Vector3(cx, y + .66f, 1.13f), Quaternion.identity, Vector3.one);
                    if (s >= 2) Attach("modular_fire_escape_stairs", start, n, r, new Vector3(cx, y + .02f - 1.6f * k, 1.10f), Quaternion.identity, new Vector3(1f, k, 1f));
                }
                FireEscapes++;
            }
        }
        // Downpipes at both ends of the street front: hopper under the crown, pipe, wall clamps, shoe at the bottom.
        {
            Face(shape, 0, out var n, out var r, out _, out var start, out float length);
            foreach (float x in new[] { .45f, length - .45f })
            {
                Attach("modular_metal_gutter_funnel", start, n, r, new Vector3(x, top - .36f, .2f), Quaternion.identity, Vector3.one);
                Attach("modular_metal_gutter_section", start, n, r, new Vector3(x, .3f, .2f), Quaternion.identity, new Vector3(1f, Mathf.Max(.5f, top - .31f - .3f), 1f));
                Attach("modular_metal_gutter_bend", start, n, r, new Vector3(x, .24f, .12f), Quaternion.identity, Vector3.one);
                Attach("modular_metal_gutter_bracing", start, n, r, new Vector3(x, 1.6f, 0f), Quaternion.identity, Vector3.one);
                Attach("modular_metal_gutter_bracing", start, n, r, new Vector3(x, top - 1.2f, 0f), Quaternion.identity, Vector3.one);
            }
        }
        // One to three wall air conditioners on the side and rear walls: on plain wall bays or under a window sill.
        int wanted = 1 + (int)(Unit(h, 22) * 3f), placed = 0;
        for (int i = 0; i < spots.Count && placed < wanted; i++)
        {
            int pick = (int)(Unit(h, 300 + i) * spots.Count) % spots.Count;
            var (face, bay, storeyIndex, plain) = spots[pick];
            Face(shape, face, out var n, out var r, out _, out var start, out float length);
            int bays = Mathf.Max(1, Mathf.RoundToInt(length / Bay)); float sx = length / (bays * Bay);
            float y = storeyIndex * storey + (plain ? 1.2f * sy : .3f * sy - .66f);
            // The kit unit has its wall bracket on +z: turned around, the bracket sits on the wall.
            Attach(Unit(h, 400 + i) < .4f ? "exterior_aircon_unit_rusted" : "exterior_aircon_unit", start, n, r, new Vector3((bay + .5f) * Bay * sx, y, .17f), Quaternion.Euler(0f, 180f, 0f), Vector3.one);
            placed++;
        }
        AirConditioners += placed;
    }
    public static int FireEscapes { get; private set; }
    public static int AirConditioners { get; private set; }

    static Mesh lastProc;
    static Mesh Build(NeonMapUrbanLayout.Building b, NeonMapBuildingPhysicalEnvelope.Shape shape, float ground, float foundation, bool detail, bool[] streetFace, bool gatherOnly = false)
    {
        V.Clear(); N.Clear(); T.Clear(); U.Clear(); foreach (var l in I) l.Clear(); foreach (var l in C) l.Clear(); spots.Clear();
        uint h = Hash(b.Id);
        origin = new Vector3(shape.Center.x, ground, shape.Center.y);
        float height = shape.Height;
        int floors = Mathf.Max(1, Mathf.RoundToInt((height - Crown) / 3.1f));
        float sy = (height - Crown) / (floors * Storey);
        if (sy > 1.22f) { floors++; sy = (height - Crown) / (floors * Storey); }
        string[] styles = { "centered_large", "centered_small", "centered_double", "offset_small" };
        string style = styles[(int)(Unit(h, 2) * styles.Length) % styles.Length];
        bool balconies = Unit(h, 3) < .35f && style != "offset_small";
        string[] doors = { "door_centered_large_01", "door_centered_small_01", "door_centered_small_02", "door_offset_small_01" };
        string door = doors[(int)(Unit(h, 4) * doors.Length) % doors.Length];
        bool pilasters = Unit(h, 5) < .6f;
        for (int f = 0; f < 4; f++)
        {
            Face(shape, f, out var n, out var r, out _, out var start, out float length);
            bool rich = detail && streetFace[f];
            int bays = Mathf.Max(1, Mathf.RoundToInt(length / Bay));
            float sx = length / (bays * Bay);
            // Foundation strip down to the lowest terrain corner.
            float below = foundation - ground;
            if (below < -.02f) Quad(Wall, start + Vector3.up * below, r * length, Vector3.up * -below, n, Vector2.zero, new Vector2(length / 3f, -below / 3f));
            for (int s = 0; s < floors; s++)
            {
                float y = s * Storey * sy;
                for (int k = 0; k < bays; k++)
                {
                    Vector3 at = start + r * (k * Bay * sx) + Vector3.up * y; var scale = new Vector3(sx, sy, 1f);
                    string wall, piece;
                    bool front = f == 0;
                    if (s == 0)
                    {
                        bool isDoor = front ? (bays <= 2 ? k == 0 : k % 3 == 1) : (k == bays / 2 && Unit(h, 10 + f) < .3f);
                        if (isDoor) piece = door;
                        else if (style == "offset_small") piece = "window_offset_small_0" + (k % 2 == 0 ? "1" : "2");
                        else piece = "window_" + style + "_01";
                        if (!front && !isDoor && Unit(h, 100 + f * 61 + k) < .25f) piece = null;
                    }
                    else
                    {
                        if (balconies && (front || f == 2) && k % 2 == 0) piece = "door_window_small_0" + (k % 4 == 0 ? "5" : "6");
                        else if (style == "offset_small") piece = "window_offset_small_0" + (k % 2 == 0 ? "3" : "4");
                        else piece = "window_" + style + "_02";
                        if (!front && f != 2 && Unit(h, 200 + f * 61 + k + s * 7) < .3f) piece = null;
                    }
                    wall = piece == null ? "wall_standard_standard_01" : "wall_" + piece;
                    if (detail && s > 0 && f != 0) spots.Add((f, k, s, piece == null));
                    if (!modules.ContainsKey(wall)) { wall = "wall_standard_standard_01"; piece = null; }
                    Put(wall, at, n, r, scale);
                    if (piece != null && modules.TryGetValue(wall, out var wm))
                    {
                        if (rich) { Put(piece, at, n, r, scale); foreach (var hole in wm.holes) Hole(hole, at, n, r, scale, false); }
                        else foreach (var hole in wm.holes) Hole(hole, at, n, r, scale, true);
                    }
                    // Plinth on the ground floor, sill band above it, cornice at every upper floor line.
                    if (s == 0) Put("base_standard_01", at, n, r, new Vector3(sx, 1f, 1f));
                    if (s == 1) Put("dado_standard_standard_01", at - Vector3.up * (.5f), n, r, new Vector3(sx, 1f, 1f));
                    else if (s > 1) Put("cornice_standard_standard_01", at - Vector3.up * .2f, n, r, new Vector3(sx, 1f, 1f));
                    if (rich && pilasters && front && k > 0) Put("wall_pier_standard_01", at, n, r, new Vector3(1f, sy, 1f));
                }
                if (rich) Put("wall_pier_corner_01", start + Vector3.up * y, n, r, new Vector3(1f, sy, 1f));
            }
            // Crown cornice along the top; corner caps.
            float top = floors * Storey * sy;
            for (int k = 0; k < bays; k++)
            {
                Vector3 at = start + r * (k * Bay * sx) + Vector3.up * top;
                if (rich) { Put("crown_standard_standard_01", at, n, r, new Vector3(sx, 1f, 1f)); if (pilasters && f == 0 && k > 0) Put("crown_pier_pedestal_01", at, n, r, Vector3.one); }
                else
                {
                    // Cheap crown: the plain cornice band stretched to the crown height, plus a top cap.
                    Put("cornice_standard_standard_01", at, n, r, new Vector3(sx, Crown / .2f, 1f));
                }
            }
            if (rich) Put("crown_pier_corner_01", start + Vector3.up * top, n, r, Vector3.one);
        }
        if (detail && addOns) AddOns(b, shape, h, floors, sy, streetFace);
        // Flat roof just below the crown's top edge.
        {
            Vector3 R = new Vector3(shape.Right.x, 0f, shape.Right.y).normalized, F = new Vector3(shape.Front.x, 0f, shape.Front.y).normalized;
            float hw = shape.Size.x * .5f, hd = shape.Size.y * .5f, y = floors * Storey * sy + Crown * .6f;
            Vector3 c = new Vector3(shape.Center.x, ground + y, shape.Center.y);
            Quad(Roof, c - R * hw - F * hd, R * (2f * hw), F * (2f * hd), Vector3.up, Vector2.zero, new Vector2(hw / 2f, hd / 2f));
        }
        // Own quads (foundation, glass, reveals, roof) as one more mesh, then everything combined natively per slot.
        var proc = new Mesh { indexFormat = IndexFormat.UInt32 };
        proc.SetVertices(V); proc.SetNormals(N); proc.SetTangents(T); proc.SetUVs(0, U);
        proc.subMeshCount = Slots;
        for (int s = 0; s < Slots; s++) proc.SetTriangles(I[s], s, false);
        for (int s = 0; s < Slots; s++) if (I[s].Count > 0) C[s].Add(new CombineInstance { mesh = proc, subMeshIndex = s, transform = Matrix4x4.identity });
        if (gatherOnly) { lastProc = proc; return null; }
        var parts = new List<CombineInstance>(); var slots = new List<int>(); var temp = new List<Mesh>();
        for (int s = 0; s < Slots; s++)
        {
            if (C[s].Count == 0) continue;
            var slotMesh = new Mesh { indexFormat = IndexFormat.UInt32 };
            slotMesh.CombineMeshes(C[s].ToArray(), true, true, false);
            temp.Add(slotMesh); parts.Add(new CombineInstance { mesh = slotMesh, transform = Matrix4x4.identity }); slots.Add(s);
        }
        var mesh = new Mesh { name = "Townhouse " + b.Id + (detail ? " detail" : ""), indexFormat = IndexFormat.UInt32 };
        mesh.CombineMeshes(parts.ToArray(), false, false, false);
        mesh.RecalculateBounds();
        mesh.UploadMeshData(true);
        UnityEngine.Object.Destroy(proc); foreach (var m in temp) UnityEngine.Object.Destroy(m);
        slotsUsed = slots.ToArray();
        return mesh;
    }
    static int[] slotsUsed;
    static int misses, rootMisses; static string lastMiss; static float loadMs, createMs, detailMs;

    internal static string Census() => "townhouses=" + Houses + " detailed=" + Detailed + " fireEscapes=" + FireEscapes + " airCon=" + AirConditioners + " candidates=" + Candidates + " refused=" + refused.Count + " misses=" + misses + " rootMisses=" + rootMisses + " loadMs=" + loadMs.ToString("F0") + " maxCreateMs=" + createMs.ToString("F1") + " maxDetailMs=" + detailMs.ToString("F1") + (lastMiss != null ? " lastMiss=" + lastMiss : "");
    // Diagnostics: where the scene keeps a building object that Find() missed.
    static string Where(NeonMapUrbanLayout.Building b)
    {
        string prefix = b.Id + " / ";
        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!t.name.StartsWith(prefix, StringComparison.Ordinal)) continue;
            string path = t.name; var p = t.parent; int depth = 0;
            while (p != null && depth++ < 4) { path = p.name + " > " + path; p = p.parent; }
            return "[" + b.ChunkX + "," + b.ChunkZ + "] " + path + (t.gameObject.activeInHierarchy ? "" : " (inactive)");
        }
        return "[" + b.ChunkX + "," + b.ChunkZ + "] " + b.Id + " not in scene";
    }

    // Photo spots for the probe: nearest replaced house to a point (street-facing front centre).
    internal static bool Nearest(Vector3 point, out Vector3 front, out Vector3 normal, out float height)
    {
        front = normal = Vector3.zero; height = 0f; float best = float.MaxValue;
        foreach (var hs in houses.Values)
        {
            if (hs.root == null) continue;
            float d = (hs.centre - point).sqrMagnitude;
            if (d >= best) continue;
            var shape = NeonMapBuildingPhysicalEnvelope.For(hs.b);
            Face(shape, 0, out var n, out var r, out _, out var start, out float length);
            best = d; normal = n; height = shape.Height;
            front = start + r * (length * .5f) + Vector3.up * (hs.centre.y - shape.Height * .5f);
        }
        return best < float.MaxValue;
    }
}
