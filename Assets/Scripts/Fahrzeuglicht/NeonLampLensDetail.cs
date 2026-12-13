using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Exact light elements over coarse source lamp geometry. The imported lamp
// meshes are low-poly: BMW corona rings are 12-sided flat bands, projector
// lenses flat polygons and LED eyebrows flat strips, so their emission reads
// as white plastic shapes. This measures each lit element from the vehicle's
// own lamp surfaces and draws a light element exactly over it:
//  - corona ring: fitted circle (own plane per ring), light-guide profile;
//  - light guide (eyebrow): the original faces, shaded across their width;
//  - projector lens: round lens with hot centre, falloff and darker rim.
// It mirrors the lamp state of NeonVehicleLightingSystem (vehicle-only).
[DefaultExecutionOrder(31500)]
[DisallowMultipleComponent]
public sealed class NeonLampLensDetail : MonoBehaviour
{
    // Models whose real lamps carry these elements (reference: BMW M3 GTS
    // E92 corona rings + bi-xenon lens; Mercedes-AMG C63 C205 LED eyebrow
    // and projection lens).
    static readonly HashSet<string> RingModels = new HashSet<string> { "bmw" };
    static readonly HashSet<string> GuideModels = new HashSet<string> { "c63_coupe" };
    static readonly HashSet<string> LensModels = new HashSet<string> { "bmw", "c63_coupe" };
    // Mercedes-AMG C63 C205 coupe: two narrow curved light-guide bands per tail lamp.
    static readonly HashSet<string> RearGuideModels = new HashSet<string> { "c63_coupe" };

    enum Part { Ring, Guide, Lens }
    sealed class Element { public Renderer source; public MeshRenderer overlay; public Part part; public bool high, red, brake; }
    readonly List<Element> elements = new List<Element>();
    readonly List<Object> owned = new List<Object>();
    NeonVehicleLightingSystem lamps;
    VillaVehicleSelection selection;
    Transform rig;
    string modelId;
    MaterialPropertyBlock block;
    static Material ringMaterial, lensMaterial;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void InstallOnSceneLoad() { SceneManager.sceneLoaded -= Install; SceneManager.sceneLoaded += Install; }
    static void Install(Scene scene, LoadSceneMode mode)
    {
        foreach (var car in FindObjectsByType<PrototypeCarController>(FindObjectsInactive.Include))
            if (car.gameObject.scene == scene && car.GetComponent<NeonLampLensDetail>() == null)
                car.gameObject.AddComponent<NeonLampLensDetail>();
    }

    void LateUpdate()
    {
        if (lamps == null) { lamps = GetComponent<NeonVehicleLightingSystem>(); if (lamps == null) return; }
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        string id = selection != null ? selection.ActiveVehicleId : "bmw";
        var currentRig = transform.Find("Vehicle lights");
        if (id != modelId || currentRig != rig) Rebuild(id, currentRig);
        if (block == null) block = new MaterialPropertyBlock();
        foreach (var e in elements)
        {
            if (e.source == null || e.overlay == null) continue;
            bool on = e.source.enabled && e.source.gameObject.activeInHierarchy;
            e.overlay.enabled = on;
            if (!on) continue;
            // Rings / guides: daytime running light at full LED output,
            // dimmed with the low beam, low as position light (parking).
            if (e.red)
            {
                // Rear light guide: pure red (strong red HDR turns orange in
                // ACES), brake clearly brighter than the tail light.
                block.SetColor("_BaseColor", new Color(1f, .012f, .006f) * (e.brake ? 1.7f : .8f));
                e.overlay.SetPropertyBlock(block);
                continue;
            }
            float level = e.part == Part.Lens ? (e.high || lamps.HighBeamOn ? 2.1f : 1.7f)
                        : lamps.DaytimeRunningLightsOn ? 3.2f : lamps.HeadlightsOn ? 2.6f : 1.1f;
            block.SetColor("_BaseColor", new Color(.95f, .97f, 1f) * level);
            e.overlay.SetPropertyBlock(block);
        }
        UpdateModelRules(id);
        bool gtsNight = e92TailCore != null && NeonCityLighting.NightActive;
        UpdateRedLamps(gtsNight);
        if (id == "bmw")
        {
            if (chamberShades.Count == 0 && Time.unscaledTime >= nextChamberTry) { nextChamberTry = Time.unscaledTime + 1f; ShadeE92Chambers(); }
            bool braking = lamps.BrakeLightsOn;
            foreach (var shade in chamberShades) if (shade != null) shade.enabled = !braking;
            if (e92Bars.Count == 0 && Time.unscaledTime >= nextBarTry) { nextBarTry = Time.unscaledTime + 1f; BuildE92Bars(); }
            // Tail state as the GTS light visuals show it (their tail core).
            bool tail = e92TailCore != null && e92TailCore.HasProperty("emissiveFactor") && e92TailCore.GetColor("emissiveFactor").maxColorComponent > .01f;
            float barLevel = braking ? BrakeLevel + .2f : TailLevel + .35f;
            Color barColor = new Color(1f, .012f, .006f) * (gtsNight ? barLevel * GtsNightRearGain : barLevel);
            foreach (var bar in e92Bars)
            {
                if (bar == null) continue;
                bar.enabled = tail;
                block.SetColor("_BaseColor", barColor);
                bar.SetPropertyBlock(block);
            }
            if (e92Reverse.Count > 0 && rig != null && hiddenReverse.Count == 0)
                foreach (string lensName in ReverseLensNames)
                {
                    var lens = rig.Find(lensName); var lr = lens != null ? lens.GetComponent<Renderer>() : null;
                    if (lr != null) { lr.forceRenderingOff = true; hiddenReverse.Add(lr); }
                }
            bool reversing = lamps.ReverseLightsOn;
            foreach (var light in e92Reverse)
            {
                if (light == null) continue;
                light.enabled = reversing;
                block.SetColor("_BaseColor", new Color(1f, .97f, .92f) * 3f);
                light.SetPropertyBlock(block);
            }
        }
    }

    // E92 LCI tail light as on the real car (original BMW LCI rear lamps,
    // lit): two thick, evenly bright light bars in the outer lamp and two
    // more in the trunk-lid lamp; the chamber above stays dark. Outer-lamp
    // bars = the reflector parts behind the cluster's bar openings, trunk-lid
    // bars = the bar bodies of the cluster (measured on the model, left side
    // car space: outer bars y .014-.033 / .050-.066, trunk-lid bars
    // y .032-.050 / .065-.082). Each bar is redrawn 1 mm in front of its
    // surface as a light guide: bright core across the bar height, soft edges.
    readonly List<MeshRenderer> e92Bars = new List<MeshRenderer>();
    // Reverse light of the E92 LCI: white window at the bottom of the outer
    // lamp (reference photos of LCI cars reversing). The lamp system's own
    // reverse surface (over the upper bar) is hidden for this model.
    readonly List<MeshRenderer> e92Reverse = new List<MeshRenderer>();
    readonly List<Renderer> hiddenReverse = new List<Renderer>();
    public static bool DrawsReverse(string modelId) => modelId == "bmw";
    Material e92TailCore;
    float nextBarTry;
    // The upper bar of the real lamp turns upwards at its outer end (hook
    // along the outer edge of the chamber up to the top of the lamp). Path
    // measured on the model (left side, car space): outer end of the upper
    // bar x -.700 / y .050-.064, chamber edge from (-.689, .088) to
    // (-.648, .126). Drawn 1.5 mm in front of the lamp body, under the lens.
    static readonly Vector2[] E92HookPath =
    {
        new Vector2(-.695f, .056f), new Vector2(-.693f, .072f), new Vector2(-.687f, .088f),
        new Vector2(-.680f, .100f), new Vector2(-.669f, .113f), new Vector2(-.655f, .124f)
    };
    const float E92HookWidth = .012f;
    // Reverse window of the real LCI outer lamp: clear strip at the bottom,
    // below the lower bar (reference photos of LCI cars reversing). Model
    // span measured at the lamp bottom: x -.650..-.545, y -.006..+.007.
    static readonly Vector2[] E92ReversePath = { new Vector2(-.646f, .0005f), new Vector2(-.549f, .0005f) };
    const float E92ReverseHeight = .012f;
    static void AddE92Ribbon(Vector2[] shape, float width, Vector3[] carVerts, int[] tris, List<Vector3> outV, List<Vector2> outUv, List<int> outT, Matrix4x4 fromCar)
    {
        // Side from the faces in use (the split meshes share one vertex array).
        float side = 0f; foreach (int i in tris) side += carVerts[i].x;
        float sx = side < 0f ? 1f : -1f;
        // Foremost (towards the viewer, -z) lamp-body surface at (x, y).
        float Front(float x, float y)
        {
            float best = float.MaxValue;
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector3 a = carVerts[tris[t]], b = carVerts[tris[t + 1]], c = carVerts[tris[t + 2]];
                float d = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
                if (Mathf.Abs(d) < 1e-12f) continue;
                float l1 = ((b.y - c.y) * (x - c.x) + (c.x - b.x) * (y - c.y)) / d, l2 = ((c.y - a.y) * (x - c.x) + (a.x - c.x) * (y - c.y)) / d, l3 = 1f - l1 - l2;
                if (l1 < 0f || l2 < 0f || l3 < 0f) continue;
                best = Mathf.Min(best, l1 * a.z + l2 * b.z + l3 * c.z);
            }
            return best;
        }
        // Resample the path every 2.5 mm.
        var path = new List<Vector2>();
        for (int i = 0; i + 1 < shape.Length; i++)
        {
            Vector2 a = shape[i], b = shape[i + 1];
            int n = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / .0025f));
            for (int k = 0; k < n; k++) path.Add(Vector2.Lerp(a, b, k / (float)n));
        }
        path.Add(shape[shape.Length - 1]);
        const int across = 8;
        // Depth: the foremost lamp-body surface along the path, as one smooth
        // straight course (least squares over the arc length, outliers out),
        // so the guide stays continuous over the parts of the lamp body.
        var arc = new List<float>(); var depth = new List<float>(); float length = 0f;
        for (int i = 0; i < path.Count; i++)
        {
            if (i > 0) length += (path[i] - path[i - 1]).magnitude;
            float z = float.MaxValue;
            for (int j = -1; j <= 1; j++)
            {
                Vector2 tangent = (path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                Vector2 q = path[i] + new Vector2(-tangent.y, tangent.x) * (j * width * .5f);
                z = Mathf.Min(z, Front(q.x * sx, q.y));
            }
            if (z < float.MaxValue) { arc.Add(length); depth.Add(z); }
        }
        if (depth.Count < 3) return;
        var sorted = new List<float>(depth); sorted.Sort(); float median = sorted[sorted.Count / 2];
        double cnt = 0, sa = 0, sz = 0, saa = 0, saz = 0;
        for (int i = 0; i < depth.Count; i++)
        {
            if (Mathf.Abs(depth[i] - median) > .01f) continue;
            cnt++; sa += arc[i]; sz += depth[i]; saa += arc[i] * arc[i]; saz += arc[i] * depth[i];
        }
        double det = cnt * saa - sa * sa;
        float slope = cnt > 1 && System.Math.Abs(det) > 1e-12 ? (float)((cnt * saz - sa * sz) / det) : 0f;
        float offset = cnt > 0 ? (float)((sz - slope * sa) / cnt) : median;
        int start = outV.Count; length = 0f;
        for (int i = 0; i < path.Count; i++)
        {
            if (i > 0) length += (path[i] - path[i - 1]).magnitude;
            float z = offset + slope * length - .002f;
            Vector2 tangent = (path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
            Vector2 normal = new Vector2(-tangent.y, tangent.x);
            for (int j = 0; j <= across; j++)
            {
                float u = j / (float)across - .5f;
                Vector2 q = path[i] + normal * (u * width);
                outV.Add(fromCar.MultiplyPoint3x4(new Vector3(q.x * sx, q.y, z)));
                outUv.Add(new Vector2(0f, .5f * Mathf.Clamp01(2.5f * (1f - Mathf.Abs(u) * 2f))));
            }
        }
        for (int i = 0; i + 1 < path.Count; i++)
            for (int j = 0; j < across; j++)
            {
                int a = start + i * (across + 1) + j, b = a + across + 1;
                outT.Add(a); outT.Add(b); outT.Add(a + 1); outT.Add(a + 1); outT.Add(b); outT.Add(b + 1);
            }
    }

    void BuildE92Bars()
    {
        foreach (var r in GetComponentsInChildren<MeshRenderer>())
        {
            var mat = r.sharedMaterial; if (mat == null) continue;
            bool reflector = mat.name.Contains("GTS rear reflector"), cluster = mat.name.Contains("GTS rear cluster");
            if (!reflector && !cluster) continue;
            if (cluster) e92TailCore = mat;
            var filter = r.GetComponent<MeshFilter>(); var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || !mesh.isReadable) continue;
            Matrix4x4 toCar = transform.worldToLocalMatrix * r.transform.localToWorldMatrix, fromCar = toCar.inverse;
            var local = mesh.vertices; var tris = mesh.triangles;
            var v = new Vector3[local.Length]; for (int i = 0; i < local.Length; i++) v[i] = toCar.MultiplyPoint3x4(local[i]);
            // Connected parts (positions welded at 0.5 mm).
            var key = new Dictionary<Vector3Int, int>(); var parent = new int[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(v[i].x * 2000f), Mathf.RoundToInt(v[i].y * 2000f), Mathf.RoundToInt(v[i].z * 2000f));
                parent[i] = key.TryGetValue(k, out int first) ? first : (key[k] = i);
            }
            int Find(int a) { while (parent[a] != a) a = parent[a] = parent[parent[a]]; return a; }
            for (int t = 0; t + 2 < tris.Length; t += 3) { int a = Find(tris[t]); parent[Find(tris[t + 1])] = a; parent[Find(tris[t + 2])] = a; }
            var parts = new Dictionary<int, List<int>>();
            for (int t = 0; t + 2 < tris.Length; t += 3) { int c = Find(tris[t]); if (!parts.TryGetValue(c, out var list)) parts[c] = list = new List<int>(); list.Add(t); }
            var outV = new List<Vector3>(); var outUv = new List<Vector2>(); var outT = new List<int>();
            var revV = new List<Vector3>(); var revUv = new List<Vector2>(); var revT = new List<int>();
            int bars = 0;
            foreach (var part in parts.Values)
            {
                Vector3 min = Vector3.one * 99f, max = -min;
                foreach (int t in part) for (int j = 0; j < 3; j++) { min = Vector3.Min(min, v[tris[t + j]]); max = Vector3.Max(max, v[tris[t + j]]); }
                float height = max.y - min.y, width = max.x - min.x, outerX = Mathf.Max(Mathf.Abs(min.x), Mathf.Abs(max.x));
                if (height < .008f || height > .025f || width < .1f || (cluster && outerX > .535f)) continue;
                bars++;
                var tV = outV; var tUv = outUv; var tT = outT;
                float centre = (min.y + max.y) * .5f, half = Mathf.Max(.002f, height * .5f - .001f);
                foreach (int t in part)
                {
                    Vector3 A = v[tris[t]], B = v[tris[t + 1]], C = v[tris[t + 2]];
                    Vector3 n = Vector3.Cross(B - A, C - A);
                    if (n.sqrMagnitude < 1e-14f) continue;
                    // Cluster bar bodies: only their face towards the viewer.
                    if (cluster && Mathf.Abs(n.normalized.z) < .5f) continue;
                    float longest = Mathf.Max((B - A).magnitude, Mathf.Max((C - B).magnitude, (A - C).magnitude));
                    int m = Mathf.Clamp(Mathf.CeilToInt(longest / .003f), 1, 40);
                    int start = tV.Count;
                    for (int i = 0; i <= m; i++)
                        for (int j = 0; j <= m - i; j++)
                        {
                            float wb = i / (float)m, wc = j / (float)m, wa = 1f - wb - wc;
                            Vector3 pos = A * wa + B * wb + C * wc;
                            tUv.Add(new Vector2(0f, .5f * Mathf.Clamp01(2.5f * (1f - Mathf.Abs(pos.y - centre) / half))));
                            tV.Add(fromCar.MultiplyPoint3x4(pos + Vector3.back * .001f));
                        }
                    int Row(int i) => i * (m + 1) - i * (i - 1) / 2;
                    for (int i = 0; i < m; i++)
                        for (int j = 0; j < m - i; j++)
                        {
                            int p0 = start + Row(i) + j, p1 = start + Row(i + 1) + j, p2 = p0 + 1;
                            tT.Add(p0); tT.Add(p1); tT.Add(p2);
                            if (j < m - i - 1) { tT.Add(p2); tT.Add(p1); tT.Add(p1 + 1); }
                        }
                }
            }
            if (cluster)
            {
                AddE92Ribbon(E92HookPath, E92HookWidth, v, tris, outV, outUv, outT, fromCar);
                AddE92Ribbon(E92ReversePath, E92ReverseHeight, v, tris, revV, revUv, revT, fromCar);
            }
            if (revT.Count > 0)
            {
                var revMesh = new Mesh { name = "E92 LCI reverse light" };
                revMesh.SetVertices(revV); revMesh.SetUVs(0, revUv); revMesh.SetTriangles(revT, 0); revMesh.RecalculateNormals(); revMesh.RecalculateBounds();
                owned.Add(revMesh);
                var rgo = new GameObject(r.name + " LCI reverse light");
                rgo.transform.SetParent(r.transform, false);
                rgo.AddComponent<MeshFilter>().sharedMesh = revMesh;
                var rr = rgo.AddComponent<MeshRenderer>(); rr.sharedMaterial = RingMaterial;
                rr.shadowCastingMode = ShadowCastingMode.Off; rr.receiveShadows = false; rr.enabled = false;
                e92Reverse.Add(rr);
                Debug.Log("Lens detail E92 LCI reverse light " + r.name + ": " + revT.Count / 3 + " tris");
            }
            if (outT.Count == 0) continue;
            var barMesh = new Mesh { name = "E92 LCI light bars", indexFormat = outV.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            barMesh.SetVertices(outV); barMesh.SetUVs(0, outUv); barMesh.SetTriangles(outT, 0); barMesh.RecalculateNormals(); barMesh.RecalculateBounds();
            owned.Add(barMesh);
            var go = new GameObject(r.name + " LCI light bars");
            go.transform.SetParent(r.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = barMesh;
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = RingMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false; renderer.enabled = false;
            e92Bars.Add(renderer);
            Debug.Log("Lens detail E92 LCI bars " + r.name + ": " + bars + " bars, " + outT.Count / 3 + " tris");
        }
    }



    // ---- Tail and brake light colour/brightness (all cars) ---------------
    // Real tail lamps glow deep red; brake lamps are several times brighter
    // (tail 4-12 cd, brake 60-185 cd) and still red. The lamp data of the
    // models use very different levels and partly orange brake colours
    // (e.g. emission 4/.45/.25), which ACES turns orange-yellow. Every red
    // lamp segment gets a pure deep red: tail at one level for all cars,
    // segments that brighten or appear with the brake at about double.
    sealed class RedLamp { public Renderer renderer; public int index; public string prop; public float tailPeak; public bool litWithoutBrake, applied, gtsRear; public MaterialPropertyBlock block; }
    readonly Dictionary<(Renderer, int), RedLamp> redLamps = new Dictionary<(Renderer, int), RedLamp>();
    float nextRedScan;
    const float TailLevel = .7f, BrakeLevel = 1.05f;
    const float GtsNightRearGain = 1.22f;

    static bool RedEmission(Color e) => e.maxColorComponent > .02f && e.r > 3f * e.g && e.r > 3f * e.b && e.r >= e.maxColorComponent;

    bool Managed(Renderer r, int index)
    {
        foreach (var (dr, di) in darkened) if (dr == r && di == index) return true;
        foreach (var tg in texGuides) if (tg.renderer == r && tg.index == index) return true;
        return false;
    }

    // Ruckler 13.12.2026: per-frame material reads into one reused list instead of a new sharedMaterials array each
    // time; the scan reads each renderer's name once (the managed garbage triggered a 35-95 ms collection every ~12 s).
    static readonly List<Material> liveMats = new List<Material>(16);
    static readonly List<MeshRenderer> scanRenderers = new List<MeshRenderer>(512);
    static readonly string[] ReverseLensNames = { "Left reverse", "Right reverse" };
    static Material LiveMaterial(Renderer r, int index)
    {
        r.GetSharedMaterials(liveMats);
        return index < liveMats.Count ? liveMats[index] : null;
    }

    void UpdateRedLamps(bool gtsNight)
    {
        if (Time.unscaledTime >= nextRedScan)
        {
            nextRedScan = Time.unscaledTime + 1f;
            GetComponentsInChildren(scanRenderers);
            foreach (var r in scanRenderers)
            {
                string rn = r.name;
                if (rn.EndsWith(" exact light guide") || rn.EndsWith(" exact light element") || rn.EndsWith(" LCI light bars") || rn.EndsWith(" unlit chamber") || rn.EndsWith(" LCI reverse light")) continue;
                r.GetSharedMaterials(liveMats);
                var mats = liveMats;
                for (int i = 0; i < mats.Count; i++)
                {
                    if (redLamps.ContainsKey((r, i)) || mats[i] == null) continue;
                    if (!RedEmission(LiveEmission(mats[i])) || Managed(r, i)) continue;
                    bool urp = mats[i].HasProperty("_EmissionColor");
                    bool gtsRear = modelId == "bmw" && (mats[i].name.Contains("GTS rear cluster") ||
                        mats[i].name.Contains("GTS rear reflector") || rn == "GTS original center brake" ||
                        (r.transform.parent == rig && (rn == "Left brake" || rn == "Right brake")));
                    redLamps[(r, i)] = new RedLamp { renderer = r, index = i, prop = urp ? "_EmissionColor" : "emissiveFactor", gtsRear = gtsRear, block = new MaterialPropertyBlock() };
                }
            }
        }
        bool braking = lamps.BrakeLightsOn;
        foreach (var lamp in redLamps.Values)
        {
            if (lamp.renderer == null) continue;
            var lampMat = LiveMaterial(lamp.renderer, lamp.index);
            Color e = lampMat != null ? LiveEmission(lampMat) : Color.black;
            if (!RedEmission(e))
            {
                // Not lit (or not red at the moment): leave the material as it is.
                if (lamp.applied) { lamp.renderer.SetPropertyBlock(null, lamp.index); lamp.applied = false; }
                continue;
            }
            float peak = e.maxColorComponent, level;
            if (!braking)
            {
                lamp.litWithoutBrake = true;
                lamp.tailPeak = lamp.tailPeak <= 0f ? peak : Mathf.Min(lamp.tailPeak, peak);
                level = TailLevel;
            }
            else if (lamp.litWithoutBrake && lamp.tailPeak > 0f)
                level = peak > lamp.tailPeak * 1.15f ? BrakeLevel : TailLevel;   // shared tail/brake segment brightens, tail-only stays
            else
                level = BrakeLevel;                                                 // segment that only lights with the brake
            if (gtsNight && lamp.gtsRear) level *= GtsNightRearGain;
            lamp.block.SetColor(lamp.prop, new Color(1f, .012f, .006f) * level);
            lamp.renderer.SetPropertyBlock(lamp.block, lamp.index);
            lamp.applied = true;
        }
    }

    // ---- Model rules: real lamp signature per vehicle -------------------
    // Each rule names lamp segments of the imported model (by material and
    // optionally renderer name). Guide: the segment is redrawn exactly over
    // its own faces as a light guide (bright core, soft edges), brightness
    // and colour following the segment's live emission (tail/brake/DRL).
    // Dark: the segment does not glow on the real car; its emission and HDR
    // boost are switched off. Rules are measured per model (see the lighting
    // documentation for the reference of each car).
    // Dark: never lit on the real car; DarkUnlessBrake / DarkUnlessReverse:
    // only lit with the brake / reversing light.
    // Round: round lamp on its own lens faces (bright ring, softer centre),
    // switched by the lamp system's tail/brake surface of that side (driver).
    // Hide: a lamp-system surface replaced completely by Round elements.
    // TextureGuide: lamp whose light guides exist only in its texture; the
    // emission is masked to the texture's light-guide pixels.
    enum RuleKind { Guide, Dark, DarkUnlessBrake, DarkUnlessReverse, Round, Hide, DarkUnlessPosition, TextureGuide }
    sealed class Rule
    {
        public string model, material, renderer; public RuleKind kind; public float gain = 1f;
        public bool rig;   // a generated lamp surface of the lamp system (exact name)
        public bool seams; // guide built from segments: near-vertical joints are not its outline
        public string driver;   // lamp-system surface that switches a Round element ("tail")
        public bool centre;     // Round element that is a lamp centre (evenly softer glow)
    }
    static Rule T(string model, string material, float gain = 2.4f) => new Rule { model = model, material = material, kind = RuleKind.TextureGuide, gain = gain };
    static Rule Round(string model, string material, string driver = "tail") => new Rule { model = model, material = material, kind = RuleKind.Round, driver = driver };
    static Rule RoundCentre(string model, string material) => new Rule { model = model, material = material, kind = RuleKind.Round, driver = "tail", centre = true, gain = .75f };
    static Rule[] Rig(string model, string lens, RuleKind kind) => new[]
    {
        new Rule { model = model, material = "", renderer = "Left " + lens, kind = kind, rig = true },
        new Rule { model = model, material = "", renderer = "Right " + lens, kind = kind, rig = true }
    };
    static Rule G(string model, string material, float gain = 1f, string renderer = null) => new Rule { model = model, material = material, renderer = renderer, kind = RuleKind.Guide, gain = gain };
    static Rule D(string model, string material, string renderer = null, RuleKind kind = RuleKind.Dark) => new Rule { model = model, material = material, renderer = renderer, kind = kind };
    // Light guide on the lamp system's own surface of both sides ("Left tail" ...).
    static Rule[] L(string model, string lens, float gain = 1f, bool seams = false) => new[]
    {
        new Rule { model = model, material = "", renderer = "Left " + lens, kind = RuleKind.Guide, gain = gain, rig = true, seams = seams },
        new Rule { model = model, material = "", renderer = "Right " + lens, kind = RuleKind.Guide, gain = gain, rig = true, seams = seams }
    };
    // Models whose beam glare sits off the real low-beam optic: glare moved
    // onto the optic (left side, car space, measured on the model; mirrored).
    static readonly Dictionary<string, Vector3> DazzleOptic = new Dictionary<string, Vector3>
    {
        // 911 Turbo S (992): low-beam module in the centre of the round lamp.
        { "porsche_911_turbo_s", new Vector3(-.6975f, -.097f, 1.68f) },
    };
    float nextDazzle;
    static Rule[] Flat(params object[] items)
    {
        var list = new List<Rule>();
        foreach (var item in items) { if (item is Rule r) list.Add(r); else if (item is Rule[] rs) list.AddRange(rs); }
        return list.ToArray();
    }
    static readonly Rule[] Rules = Flat(
        // BMW M4 Coupe F82: DRL = two corona light guides + eyebrow; tail =
        // L-shaped 3D light guides, reflector bowls behind them unlit.
        G("bmw_m4_f82", "Front DRL"),
        G("bmw_m4_f82", "Tail lights F82"),
        D("bmw_m4_f82", "REFLECTOR - White F82"),
        // BMW M4 G82: two L-shaped DRL light guides per side; L-shaped tail guide.
        G("bmw_m4_g82", "Front DRL (G82"),
        G("bmw_m4_g82", "Tail light (G82"),
        // Lamborghini Aventador SVJ: Y-shaped DRL, three Y arrows per tail lamp.
        L("lamborghini_svj", "headlamp"), L("lamborghini_svj", "tail"), L("lamborghini_svj", "brake"),
        // Porsche 911 Turbo S (992): four-point DRL, full-width light bar.
        L("porsche_911_turbo_s", "headlamp"),
        // Porsche 911 GT3 RS (992): four-point DRL, light bar and tail lamps.
        G("porsche_911_gt3_rs_992", "TwiXeR_992_headlight"), G("porsche_911_gt3_rs_992", "TwiXeR_992_brakelight"),
        L("porsche_911_gt3_rs_992", "tail"), L("porsche_911_gt3_rs_992", "brake"),
        // Porsche 911 GT2 RS (991.2): LED strips in the bumper, slim tail lamps.
        L("porsche_911_gt2_rs", "headlamp"), L("porsche_911_gt2_rs", "tail"), L("porsche_911_gt2_rs", "brake"),
        // Mercedes-AMG S 65 (W222 facelift): three DRL bands; three tail bands.
        // BMW M5 F90: double L DRL guides; L-shaped tail guides, outer lens unlit.
        G("bmw_m5_f90", "Vehicle_Exterior_mm_lights M5", 1f, "Object_29"),
        G("bmw_m5_f90", "Vehicle_Exterior_mm_lights M5", 1f, "Object_39"),
        T("bmw_m5_f90", "M5 original outer tail", 1.25f),
        T("bmw_m5_f90", "Vehicle_Exterior_mm_lights M5", 1.25f),
        // Nissan GT-R Nismo (R35): boomerang DRL; four red light rings; the
        // white centre lamps are the reversing lights only.
        G("nissan_gtr_r35_nismo", "Red_Light"),
        G("nissan_gtr_r35_nismo", "Light", 1f, "LedStript_Light"),
        D("nissan_gtr_r35_nismo", "Light", "Taillights.002", RuleKind.DarkUnlessReverse),
        D("nissan_gtr_r35_nismo", "Light", "Taillights.003", RuleKind.DarkUnlessReverse),
        // Ferrari LaFerrari: vertical LED blades; round tail lamps with light ring.
        L("ferrari_laferrari", "headlamp"), L("ferrari_laferrari", "tail"), L("ferrari_laferrari", "brake"),
        // Mercedes-AMG GT 63 S 4-door: torch DRL contour; slim tail guides.
        L("mercedes_amg_gt63s", "headlamp"), L("mercedes_amg_gt63s", "tail"), L("mercedes_amg_gt63s", "brake"),
        // Audi R8 V10 GT (2023): horizontal tail light bar.
        L("audi_r8_v10_gt", "tail"), L("audi_r8_v10_gt", "brake"),
        // Nissan Skyline GT-R (BNR34): four round tail lamps, all lit as red
        // light rings with a softer centre (outer and inner lamp per side).
        Round("nissan_skyline_rb26", "LeftBrakeTaillight1Mtl"), Round("nissan_skyline_rb26", "RightBrakeTaillight1Mtl"),
        Round("nissan_skyline_rb26", "LeftBrakeTaillight2Mtl"), Round("nissan_skyline_rb26", "RightBrakeTaillight2Mtl"),
        RoundCentre("nissan_skyline_rb26", "LeftTaillight1Mtl"), RoundCentre("nissan_skyline_rb26", "RightTaillight1Mtl"),
        RoundCentre("nissan_skyline_rb26", "LeftTaillightReflector1Mtl"), RoundCentre("nissan_skyline_rb26", "RightTaillightReflector1Mtl"),
        Rig("nissan_skyline_rb26", "tail", RuleKind.Hide), Rig("nissan_skyline_rb26", "brake", RuleKind.Hide),
        // BMW M8 F92: twin hexagonal DRL guides; slim L-shaped LED tubes as
        // tail light, the inner lamp field only with the brake light.
        G("bmw_m8_f92", "Head Light Led Tube original Running"),
        G("bmw_m8_f92", "Tailight Led Tube"),
        Rig("bmw_m8_f92", "brake", RuleKind.DarkUnlessBrake),
        // Toyota Supra (A80): amber corner and outer tail lamps glow only as
        // indicators; white corner lamp = position light; inner rear lamp =
        // reversing light; round red tail lamps with bulb glow.
        D("toyota_supra_a80", "orange"),
        D("toyota_supra_a80", "Material.005", null, RuleKind.DarkUnlessPosition),
        D("toyota_supra_a80", "Material.004", "Object_140", RuleKind.DarkUnlessReverse),
        L("toyota_supra_a80", "tail"), L("toyota_supra_a80", "brake"),
        // RULES
        null);
    sealed class ModelGuide { public Renderer source; public int index; public MeshRenderer overlay; public float gain, basePeak; public Renderer tail, brake; }
    readonly List<Renderer> hiddenRig = new List<Renderer>();
    sealed class TexGuide { public Renderer renderer; public int index; public Texture2D mask; public string texProp, colorProp; public float gain; public MaterialPropertyBlock block; }
    readonly List<TexGuide> texGuides = new List<TexGuide>();
    static readonly Dictionary<Texture, Texture2D> guideMasks = new Dictionary<Texture, Texture2D>();
    // Light-guide mask of a lamp texture: the lit guides are the lightest red
    // structures of the lens texture; chambers and frame stay dark.
    static Texture2D GuideMask(Texture source)
    {
        if (guideMasks.TryGetValue(source, out var cached)) return cached;
        int w = source.width, h = source.height;
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var previous = RenderTexture.active;
        Graphics.Blit(source, rt); RenderTexture.active = rt;
        var read = new Texture2D(w, h, TextureFormat.RGBA32, true, false);
        read.ReadPixels(new Rect(0, 0, w, h), 0, 0); read.Apply(false);
        RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
        var px = read.GetPixels32();
        var reds = new List<float>();
        foreach (var c in px) if (c.r > 60 && c.r > 1.6f * c.g && c.r > 1.6f * c.b) reds.Add(c.r + .6f * (c.g + c.b));
        if (reds.Count < 64) { guideMasks[source] = null; Object.Destroy(read); return null; }
        reds.Sort();
        float lo = reds[(int)(reds.Count * .55f)], hi = reds[(int)(reds.Count * .9f)];
        if (hi - lo < 4f) hi = lo + 4f;
        var outPx = new Color32[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            var c = px[i];
            float k = c.r > 1.6f * c.g && c.r > 1.6f * c.b ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lo, hi, c.r + .6f * (c.g + c.b))) : 0f;
            byte v = (byte)(255f * k);
            outPx[i] = new Color32(v, v, v, 255);
        }
        read.SetPixels32(outPx); read.Apply(true, false);
        read.name = source.name + " light guide mask"; read.hideFlags = HideFlags.DontUnloadUnusedAsset;
        guideMasks[source] = read;
        string dump = null; var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-neon-glare-qa") dump = args[i + 1];
        if (dump != null) System.IO.File.WriteAllBytes(System.IO.Path.Combine(dump, "mask-" + source.name + ".png"), read.EncodeToPNG());
        Debug.Log("Lens detail guide mask " + source.name + " " + w + "x" + h + " lo " + lo + " hi " + hi);
        return read;
    }
    static Material roundMaterial;
    static Material RoundMaterial => roundMaterial != null ? roundMaterial : roundMaterial = MakeMaterial("Exact round lamp", RoundProfile());
    // Round tail lamp seen from behind: softer lit centre, bright light ring,
    // fall-off to the rim (u = 0 centre .. 1 rim).
    static Texture2D RoundProfile()
    {
        var t = new Texture2D(4, 128, TextureFormat.RGBA32, false, true) { name = "Round lamp profile", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontUnloadUnusedAsset };
        var px = new Color[4 * 128];
        for (int y = 0; y < 128; y++)
        {
            float r = (y + .5f) / 128f;
            float ring = Mathf.Exp(-Mathf.Pow((r - .74f) / .13f, 2f));
            float a = Mathf.Max(.5f * (1f - Mathf.SmoothStep(.55f, .7f, r)), ring) * (1f - Mathf.SmoothStep(.93f, 1f, r) * .85f);
            for (int x = 0; x < 4; x++) px[y * 4 + x] = new Color(a, a, a, 1f);
        }
        t.SetPixels(px); t.Apply(false, true); return t;
    }
    readonly List<ModelGuide> modelGuides = new List<ModelGuide>();
    readonly List<(Renderer, int)> darkened = new List<(Renderer, int)>();
    sealed class StateDark { public Renderer renderer; public int index; public RuleKind kind; public bool applied; }
    readonly List<StateDark> stateDark = new List<StateDark>();
    bool rulesBuilt; float nextRuleTry;
    MaterialPropertyBlock darkBlock, brakeBlock;

    static Color LiveEmission(Material m)
    {
        if (m == null) return Color.black;
        if (m.HasProperty("_EmissionColor") && m.IsKeywordEnabled("_EMISSION")) return m.GetColor("_EmissionColor");
        if (m.HasProperty("emissiveFactor")) return m.GetColor("emissiveFactor");
        // Lamp materials driven directly by a vehicle script (e.g. Chiron)
        // set the emission colour without the keyword.
        if (m.HasProperty("_EmissionColor")) return m.GetColor("_EmissionColor");
        return Color.black;
    }

    void UpdateModelRules(string id)
    {
        if (!rulesBuilt && Time.unscaledTime >= nextRuleTry) { nextRuleTry = Time.unscaledTime + 1f; BuildModelRules(id); }
        if (rig != null && DazzleOptic.TryGetValue(id, out Vector3 optic) && Time.unscaledTime >= nextDazzle)
        {
            nextDazzle = Time.unscaledTime + .5f;
            NeonLampGlare.MoveFrontDazzle(rig, true, optic);
            NeonLampGlare.MoveFrontDazzle(rig, false, new Vector3(-optic.x, optic.y, optic.z));
        }
        foreach (var tg in texGuides)
        {
            if (tg.renderer == null) continue;
            var tm = LiveMaterial(tg.renderer, tg.index);
            Color live = tm != null ? LiveEmission(tm) : Color.black;
            tg.block.SetTexture(tg.texProp, tg.mask);
            tg.block.SetColor(tg.colorProp, live * tg.gain);
            tg.renderer.SetPropertyBlock(tg.block, tg.index);
        }
        foreach (var d in stateDark)
        {
            if (d.renderer == null) continue;
            bool dark = d.kind == RuleKind.DarkUnlessBrake ? !lamps.BrakeLightsOn : d.kind == RuleKind.DarkUnlessReverse ? !lamps.ReverseLightsOn : !PositionLit();
            if (dark == d.applied) continue;
            // A brake-only field glows in the same deep brake red as the rest.
            if (!dark && d.kind == RuleKind.DarkUnlessBrake)
            {
                if (brakeBlock == null) { brakeBlock = new MaterialPropertyBlock(); brakeBlock.SetColor("_EmissionColor", new Color(1f, .012f, .006f) * BrakeLevel); brakeBlock.SetColor("emissiveFactor", new Color(1f, .012f, .006f) * BrakeLevel); }
                d.renderer.SetPropertyBlock(brakeBlock, d.index);
            }
            else d.renderer.SetPropertyBlock(dark ? darkBlock : null, d.index);
            d.applied = dark;
        }
        foreach (var g in modelGuides)
        {
            if (g.overlay == null || g.source == null) continue;
            if (g.tail != null || g.brake != null)
            {
                bool tailOn = g.tail != null && g.tail.enabled, brakeOn = g.brake != null && g.brake.enabled && lamps.BrakeLightsOn;
                g.overlay.enabled = tailOn || brakeOn;
                if (!g.overlay.enabled) continue;
                block.SetColor("_BaseColor", new Color(1f, .012f, .006f) * (brakeOn ? BrakeLevel + .4f : TailLevel + .45f) * g.gain);
                g.overlay.SetPropertyBlock(block);
                continue;
            }
            var gm = LiveMaterial(g.source, g.index);
            Color e = gm != null ? LiveEmission(gm) : Color.black;
            float peak = e.maxColorComponent;
            bool on = peak > .02f && g.source.enabled && g.source.gameObject.activeInHierarchy;
            g.overlay.enabled = on;
            if (!on) continue;
            // Colour class of the lit segment. Brightness is normalised per
            // model: the lamp data use very different levels, so the tail
            // light is always the same deep red (stronger red HDR turns
            // orange in ACES), the brake light up to twice as bright; white
            // light guides at full LED output, dimmed with their source.
            bool red = e.r > 3f * e.g, amber = !red && e.g < .75f * e.r;
            Color tint = red ? new Color(1f, .012f, .006f) : amber ? new Color(1f, .42f, .03f) : new Color(.95f, .97f, 1f);
            if (g.basePeak <= 0f) g.basePeak = peak;
            g.basePeak = red || amber ? Mathf.Min(g.basePeak, peak) : Mathf.Max(g.basePeak, peak);
            float ratio = peak / g.basePeak;
            float level = g.gain * (red ? (ratio > 1.15f ? BrakeLevel : TailLevel) : amber ? 1.2f * Mathf.Clamp(ratio, 1f, 2f) : 2.4f * Mathf.Clamp(ratio, .35f, 1f));
            block.SetColor("_BaseColor", tint * level);
            g.overlay.SetPropertyBlock(block);
        }
    }

    void BuildModelRules(string id)
    {
        bool any = false;
        foreach (var rule in Rules) if (rule != null && rule.model == id) { any = true; break; }
        if (!any) { rulesBuilt = true; return; }
        if (darkBlock == null) { darkBlock = new MaterialPropertyBlock(); darkBlock.SetColor("_EmissionColor", Color.black); darkBlock.SetColor("emissiveFactor", Color.black); }
        int found = 0;
        foreach (var r in GetComponentsInChildren<MeshRenderer>())
        {
            bool inRig = rig != null && r.transform.IsChildOf(rig);
            var filter = r.GetComponent<MeshFilter>(); var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || !mesh.isReadable) continue;
            var mats = r.sharedMaterials;
            for (int index = 0; index < mats.Length && index < mesh.subMeshCount; index++)
            {
                if (mats[index] == null) continue;
                Rule match = null;
                foreach (var rule in Rules)
                {
                    if (rule == null || rule.model != id || rule.rig != inRig) continue;
                    if (rule.rig ? r.name != rule.renderer : (rule.renderer != null && r.name.IndexOf(rule.renderer, System.StringComparison.OrdinalIgnoreCase) < 0)) continue;
                    if (mats[index].name.IndexOf(rule.material, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    match = rule; break;
                }
                if (match == null) continue;
                found++;
                Matrix4x4 toCar = transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                var tris = mesh.GetTriangles(index); var verts = mesh.vertices;
                if (match.kind == RuleKind.TextureGuide)
                {
                    var mat = mats[index];
                    Texture baseTex = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null;
                    if (baseTex == null && mat.HasProperty("baseColorTexture")) baseTex = mat.GetTexture("baseColorTexture");
                    if (baseTex == null && mat.HasProperty("_MainTex")) baseTex = mat.GetTexture("_MainTex");
                    var mask = baseTex != null ? GuideMask(baseTex) : null;
                    if (mask == null) continue;
                    bool urp = mat.HasProperty("_EmissionMap");
                    texGuides.Add(new TexGuide { renderer = r, index = index, mask = mask, gain = match.gain, block = new MaterialPropertyBlock(),
                        texProp = urp ? "_EmissionMap" : "emissiveTexture", colorProp = urp ? "_EmissionColor" : "emissiveFactor" });
                    // The flat HDR boost over the whole lens would hide the mask.
                    for (int t = 0; t + 2 < tris.Length; t += 3)
                    {
                        Vector3 a = toCar.MultiplyPoint3x4(verts[tris[t]]), b = toCar.MultiplyPoint3x4(verts[tris[t + 1]]), c = toCar.MultiplyPoint3x4(verts[tris[t + 2]]);
                        if (rig != null) NeonLampGlare.AddDarkFace(rig, a, b, c);
                        NeonLampGlare.AddDarkFace(transform, a, b, c);
                    }
                    continue;
                }
                if (match.kind == RuleKind.Hide)
                {
                    r.forceRenderingOff = true; hiddenRig.Add(r);
                    for (int t = 0; t + 2 < tris.Length; t += 3)
                    {
                        Vector3 a = toCar.MultiplyPoint3x4(verts[tris[t]]), b = toCar.MultiplyPoint3x4(verts[tris[t + 1]]), c = toCar.MultiplyPoint3x4(verts[tris[t + 2]]);
                        if (rig != null) NeonLampGlare.AddDarkFace(rig, a, b, c);
                        NeonLampGlare.AddDarkFace(transform, a, b, c);
                    }
                    continue;
                }
                if (match.kind == RuleKind.Round)
                {
                    var roundOverlay = BuildModelGuide(r, verts, mesh.normals, tris, toCar, false, true, match.centre);
                    if (roundOverlay == null || rig == null) continue;
                    float sx = 0f; foreach (int ti in tris) sx += toCar.MultiplyPoint3x4(verts[ti]).x;
                    string side = sx < 0f ? "Left " : "Right ";
                    var tailT = rig.Find(side + match.driver); var brakeT = rig.Find(side + "brake");
                    modelGuides.Add(new ModelGuide { source = r, index = index, overlay = roundOverlay, gain = match.gain,
                        tail = tailT != null ? tailT.GetComponent<Renderer>() : null, brake = brakeT != null ? brakeT.GetComponent<Renderer>() : null });
                    continue;
                }
                if (match.kind == RuleKind.DarkUnlessBrake || match.kind == RuleKind.DarkUnlessReverse || match.kind == RuleKind.DarkUnlessPosition)
                {
                    stateDark.Add(new StateDark { renderer = r, index = index, kind = match.kind });
                    darked(r, index);
                    // No HDR boost on these faces either (the lens itself
                    // still glows in its own state).
                    for (int t = 0; t + 2 < tris.Length; t += 3)
                    {
                        Vector3 a = toCar.MultiplyPoint3x4(verts[tris[t]]), b = toCar.MultiplyPoint3x4(verts[tris[t + 1]]), c = toCar.MultiplyPoint3x4(verts[tris[t + 2]]);
                        if (rig != null) NeonLampGlare.AddDarkFace(rig, a, b, c);
                        NeonLampGlare.AddDarkFace(transform, a, b, c);
                    }
                    continue;
                }
                if (match.kind == RuleKind.Dark)
                {
                    r.SetPropertyBlock(darkBlock, index); darked(r, index);
                    for (int t = 0; t + 2 < tris.Length; t += 3)
                    {
                        Vector3 a = toCar.MultiplyPoint3x4(verts[tris[t]]), b = toCar.MultiplyPoint3x4(verts[tris[t + 1]]), c = toCar.MultiplyPoint3x4(verts[tris[t + 2]]);
                        if (rig != null) NeonLampGlare.AddDarkFace(rig, a, b, c);
                        NeonLampGlare.AddDarkFace(transform, a, b, c);
                    }
                    continue;
                }
                var overlay = BuildModelGuide(r, verts, mesh.normals, tris, toCar, match.seams);
                if (overlay != null) modelGuides.Add(new ModelGuide { source = r, index = index, overlay = overlay, gain = match.gain });
            }
        }
        if (found > 0) { rulesBuilt = true; Debug.Log("Lens detail rules " + id + ": " + modelGuides.Count + " guides, " + darkened.Count + " dark segments"); }
    }
    void darked(Renderer r, int index) => darkened.Add((r, index));
    // Position (parking/tail) lights on: the lamp system shows its tail surface.
    Renderer positionProbe;
    bool PositionLit()
    {
        if (positionProbe == null && rig != null) { var t = rig.Find("Left tail"); positionProbe = t != null ? t.GetComponent<Renderer>() : null; }
        return positionProbe != null ? positionProbe.enabled : lamps.HeadlightsOn;
    }

    // Light guide over model faces (car space for all measures): subdivided
    // to ~4 mm, lifted 2.5 mm along the face normal (towards the viewer of
    // that lamp end), profile across by the distance to the part's outline.
    MeshRenderer BuildModelGuide(Renderer r, Vector3[] localVerts, Vector3[] localNormals, int[] tris, Matrix4x4 toCar, bool seams = false, bool round = false, bool centre = false)
    {
        if (tris.Length < 3) return null;
        Matrix4x4 fromCar = toCar.inverse;
        var v = new Vector3[localVerts.Length];
        for (int i = 0; i < v.Length; i++) v[i] = toCar.MultiplyPoint3x4(localVerts[i]);
        bool hasNormals = localNormals != null && localNormals.Length == localVerts.Length;
        Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 5000f), Mathf.RoundToInt(p.y * 5000f), Mathf.RoundToInt(p.z * 5000f));
        bool Less(Vector3Int x, Vector3Int y) => x.x != y.x ? x.x < y.x : x.y != y.y ? x.y < y.y : x.z < y.z;
        var edges = new Dictionary<(Vector3Int, Vector3Int), (int count, Vector3 p, Vector3 q)>();
        for (int t = 0; t + 2 < tris.Length; t += 3)
            for (int e = 0; e < 3; e++)
            {
                Vector3 p = v[tris[t + e]], q = v[tris[t + (e + 1) % 3]];
                Vector3Int kp = Key(p), kq = Key(q); if (kp == kq) continue;
                var key = Less(kp, kq) ? (kp, kq) : (kq, kp);
                edges[key] = edges.TryGetValue(key, out var old) ? (old.count + 1, p, q) : (1, p, q);
            }
        var outline = new List<(Vector3 p, Vector3 q)>();
        foreach (var kv in edges)
        {
            if (kv.Value.count != 1) continue;
            Vector3 d = kv.Value.q - kv.Value.p;
            if (seams && Mathf.Abs(d.y) > .7f * d.magnitude) continue;
            outline.Add((kv.Value.p, kv.Value.q));
        }
        if (outline.Count < 3 || outline.Count > 8000) return null;
        // Same nearest-segment distance as before, through a box tree (was ~8 s per SVJ setup).
        float Dist(Vector3 x) => NeonLensOutlineTree.Distance(outline, x);
        var outV = new List<Vector3>(); var outD = new List<float>(); var outT = new List<int>();
        for (int t = 0; t + 2 < tris.Length && outV.Count < 120000; t += 3)
        {
            int ia = tris[t], ib = tris[t + 1], ic = tris[t + 2];
            Vector3 A = v[ia], B = v[ib], C = v[ic];
            Vector3 face = Vector3.Cross(B - A, C - A);
            if (face.sqrMagnitude < 1e-14f) continue;
            bool front = (A.z + B.z + C.z) > 0f;
            float longest = Mathf.Max((B - A).magnitude, Mathf.Max((C - B).magnitude, (A - C).magnitude));
            int m = Mathf.Clamp(Mathf.CeilToInt(longest / .004f), 1, 24);
            int start = outV.Count;
            for (int i = 0; i <= m; i++)
                for (int j = 0; j <= m - i; j++)
                {
                    float wb = i / (float)m, wc = j / (float)m, wa = 1f - wb - wc;
                    Vector3 n = hasNormals ? toCar.MultiplyVector(localNormals[ia] * wa + localNormals[ib] * wb + localNormals[ic] * wc) : face;
                    n = n.sqrMagnitude > 1e-12f ? n.normalized : face.normalized;
                    if (front ? n.z < 0f : n.z > 0f) n = -n;
                    Vector3 pos = A * wa + B * wb + C * wc;
                    outD.Add(Dist(pos)); outV.Add(pos + n * .0025f);
                }
            int Row(int i) => i * (m + 1) - i * (i - 1) / 2;
            for (int i = 0; i < m; i++)
                for (int j = 0; j < m - i; j++)
                {
                    int p0 = start + Row(i) + j, p1 = start + Row(i + 1) + j, p2 = p0 + 1;
                    outT.Add(p0); outT.Add(p1); outT.Add(p2);
                    if (j < m - i - 1) { outT.Add(p2); outT.Add(p1); outT.Add(p1 + 1); }
                }
        }
        if (outT.Count == 0) return null;
        float half = Mathf.Max(.0015f, Percentile(new List<float>(outD), .92f));
        var uv = new List<Vector2>(outD.Count); var local = new List<Vector3>(outV.Count);
        Vector2 cmin = new Vector2(float.MaxValue, float.MaxValue), cmax = -cmin;
        if (round) foreach (var q in outV) { cmin = Vector2.Min(cmin, new Vector2(q.x, q.y)); cmax = Vector2.Max(cmax, new Vector2(q.x, q.y)); }
        Vector2 centre2 = (cmin + cmax) * .5f; float radius = Mathf.Max(.005f, Mathf.Max(cmax.x - cmin.x, cmax.y - cmin.y) * .5f);
        for (int i = 0; i < outV.Count; i++)
        {
            uv.Add(centre ? new Vector2(0f, .3f)
                 : round ? new Vector2(0f, Mathf.Clamp01((new Vector2(outV[i].x, outV[i].y) - centre2).magnitude / radius))
                         : new Vector2(0f, .5f * Mathf.Clamp01(1.6f * outD[i] / half)));
            local.Add(fromCar.MultiplyPoint3x4(outV[i]));
        }
        var guide = new Mesh { name = "Exact model light guide", indexFormat = local.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        guide.SetVertices(local); guide.SetUVs(0, uv); guide.SetTriangles(outT, 0); guide.RecalculateNormals(); guide.RecalculateBounds();
        owned.Add(guide);
        var go = new GameObject(r.name + " exact light guide");
        go.transform.SetParent(r.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = guide;
        var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = round ? RoundMaterial : RingMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false; renderer.enabled = false;
        return renderer;
    }

    // BMW E92 LCI rear lamp chamber. In the model one
    // reflector panel sits behind three openings of the lamp cluster: the
    // upper chamber and the two bars, and the GTS light visuals light all of
    // it. With the tail light only the bars glow; the upper chamber stays
    // unlit (it lights up with the brake light). The chamber part of the
    // reflector is redrawn 1 mm in front of it without emission. Opening
    // heights measured on the model (car space): chamber from y = .088 m,
    // upper bar up to y = .064 m; cut in between.
    const float E92ChamberCut = .076f;
    readonly List<MeshRenderer> chamberShades = new List<MeshRenderer>();
    float nextChamberTry;
    void ShadeE92Chambers()
    {
        foreach (var r in GetComponentsInChildren<MeshRenderer>())
        {
            var mat = r.sharedMaterial;
            if (mat == null || !mat.name.Contains("GTS rear reflector")) continue;
            var filter = r.GetComponent<MeshFilter>(); var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || !mesh.isReadable) continue;
            var v = mesh.vertices; var uv = mesh.uv; var tris = mesh.triangles;
            if (uv == null || uv.Length != v.Length) continue;
            Matrix4x4 toCar = transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
            Vector3 lift = r.transform.InverseTransformVector(transform.TransformVector(Vector3.back * .001f));
            var outV = new List<Vector3>(); var outUv = new List<Vector2>(); var outT = new List<int>();
            var poly = new List<(Vector3 p, Vector2 t, float y)>(4); var clipped = new List<(Vector3 p, Vector2 t, float y)>(5);
            for (int k = 0; k + 2 < tris.Length; k += 3)
            {
                poly.Clear(); clipped.Clear();
                for (int j = 0; j < 3; j++) { int i = tris[k + j]; poly.Add((v[i], uv[i], toCar.MultiplyPoint3x4(v[i]).y)); }
                // Keep the part above the cut (Sutherland-Hodgman, one plane).
                for (int j = 0; j < 3; j++)
                {
                    var a = poly[j]; var b = poly[(j + 1) % 3];
                    bool ina = a.y >= E92ChamberCut, inb = b.y >= E92ChamberCut;
                    if (ina) clipped.Add(a);
                    if (ina != inb)
                    {
                        float t = (E92ChamberCut - a.y) / (b.y - a.y);
                        clipped.Add((Vector3.Lerp(a.p, b.p, t), Vector2.Lerp(a.t, b.t, t), E92ChamberCut));
                    }
                }
                if (clipped.Count < 3) continue;
                int start = outV.Count;
                foreach (var c in clipped) { outV.Add(c.p + lift); outUv.Add(c.t); }
                for (int j = 1; j + 1 < clipped.Count; j++) { outT.Add(start); outT.Add(start + j); outT.Add(start + j + 1); }
            }
            if (outT.Count == 0) continue;
            var shadeMesh = new Mesh { name = "E92 unlit tail chamber" };
            shadeMesh.SetVertices(outV); shadeMesh.SetUVs(0, outUv); shadeMesh.SetTriangles(outT, 0);
            shadeMesh.RecalculateNormals(); shadeMesh.RecalculateBounds();
            var unlit = new Material(mat) { name = mat.name + " unlit chamber" };
            // Not black: the bars' light spills into the chamber through the
            // red lens (dim red, with the reflector structure visible).
            if (unlit.HasProperty("emissiveFactor")) unlit.SetColor("emissiveFactor", new Color(.07f, .0015f, .0008f, 1f));
            owned.Add(shadeMesh); owned.Add(unlit);
            var go = new GameObject(r.name + " unlit chamber");
            go.transform.SetParent(r.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = shadeMesh;
            var shade = go.AddComponent<MeshRenderer>(); shade.sharedMaterial = unlit;
            shade.shadowCastingMode = ShadowCastingMode.Off; shade.receiveShadows = r.receiveShadows;
            chamberShades.Add(shade);
            Debug.Log("Lens detail E92 tail chamber shade " + r.name + " " + outT.Count / 3 + " tris");
        }
    }

    void Rebuild(string id, Transform currentRig)
    {
        Clear();
        modelId = id; rig = currentRig;
        if (rig == null) return;
        foreach (string side in new[] { "Left ", "Right " })
        {
            if (RingModels.Contains(id)) AddRings(rig.Find(side + "headlamp"));
            if (GuideModels.Contains(id)) AddGuide(rig.Find(side + "headlamp"));
            if (RearGuideModels.Contains(id)) { AddGuide(rig.Find(side + "tail"), true, false); AddGuide(rig.Find(side + "brake"), true, true); }
            if (LensModels.Contains(id))
            {
                AddLens(rig.Find(side + "low beam projector"), false);
                AddLens(rig.Find(side + "high beam projector"), true);
            }
        }
    }

    void Clear()
    {
        foreach (var e in elements)
        {
            if (e.source != null) e.source.forceRenderingOff = false;
            if (e.overlay != null) Destroy(e.overlay.gameObject);
        }
        elements.Clear();
        foreach (var shade in chamberShades) if (shade != null) Destroy(shade.gameObject);
        chamberShades.Clear();
        foreach (var bar in e92Bars) if (bar != null) Destroy(bar.gameObject);
        e92Bars.Clear(); e92TailCore = null;
        foreach (var light in e92Reverse) if (light != null) Destroy(light.gameObject);
        e92Reverse.Clear();
        foreach (var lr in hiddenReverse) if (lr != null) lr.forceRenderingOff = false;
        hiddenReverse.Clear();
        foreach (var g in modelGuides) if (g.overlay != null) Destroy(g.overlay.gameObject);
        modelGuides.Clear();
        foreach (var (r, index) in darkened) if (r != null) r.SetPropertyBlock(null, index);
        darkened.Clear(); stateDark.Clear(); rulesBuilt = false; nextRuleTry = 0f; positionProbe = null;
        foreach (var lamp in redLamps.Values) if (lamp.renderer != null && lamp.applied) lamp.renderer.SetPropertyBlock(null, lamp.index);
        redLamps.Clear(); nextRedScan = 0f;
        foreach (var h in hiddenRig) if (h != null) h.forceRenderingOff = false;
        hiddenRig.Clear();
        foreach (var tg in texGuides) if (tg.renderer != null) tg.renderer.SetPropertyBlock(null, tg.index);
        texGuides.Clear();
        if (rig != null) NeonLampGlare.ClearCovers(rig);
        foreach (var o in owned) if (o != null) Destroy(o);
        owned.Clear();
    }
    void OnDestroy() { Clear(); }

    // Plane and in-plane axes of a point set (principal components).
    static void Plane(List<Vector3> pts, out Vector3 c, out Vector3 n, out Vector3 u, out Vector3 v)
    {
        c = Vector3.zero; foreach (var p in pts) c += p; c /= Mathf.Max(1, pts.Count);
        float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
        foreach (var p in pts) { var d = p - c; xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z; yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z; }
        Vector3 Mul(Vector3 a) => new Vector3(xx * a.x + xy * a.y + xz * a.z, xy * a.x + yy * a.y + yz * a.z, xz * a.x + yz * a.y + zz * a.z);
        Vector3 e1 = new Vector3(.8f, .5f, .3f).normalized;
        for (int i = 0; i < 40; i++) { var m = Mul(e1); if (m.sqrMagnitude < 1e-20f) break; e1 = m.normalized; }
        Vector3 e2 = Vector3.Cross(e1, new Vector3(.3f, .9f, .2f)).normalized;
        for (int i = 0; i < 40; i++) { var m = Mul(e2); m -= e1 * Vector3.Dot(m, e1); if (m.sqrMagnitude < 1e-20f) break; e2 = m.normalized; }
        n = Vector3.Cross(e1, e2);
        if (n.sqrMagnitude < 1e-8f) n = Vector3.forward;
        n.Normalize(); if (n.z < 0f) n = -n;
        u = Vector3.Cross(Vector3.up, n); if (u.sqrMagnitude < 1e-6f) u = Vector3.right; u.Normalize();
        v = Vector3.Cross(n, u);
    }

    // Least-squares circle (Kasa) through 2D points; returns the centre.
    static Vector2 Circle(List<Vector2> pts)
    {
        double sxx = 0, sxy = 0, syy = 0, sx = 0, sy = 0, sxz = 0, syz = 0, sz = 0; int count = pts.Count;
        foreach (var p in pts) { double x = p.x, y = p.y, z = x * x + y * y; sxx += x * x; sxy += x * y; syy += y * y; sx += x; sy += y; sxz += x * z; syz += y * z; sz += z; }
        double Det(double a, double b, double c, double d, double e, double f, double g, double h, double i) => a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        double det = Det(sxx, sxy, sx, sxy, syy, sy, sx, sy, count);
        if (System.Math.Abs(det) < 1e-24) return Vector2.zero;
        double a2 = Det(sxz, sxy, sx, syz, syy, sy, sz, sy, count) / det, b2 = Det(sxx, sxz, sx, sxy, syz, sy, sx, sz, count) / det;
        return new Vector2((float)(a2 * .5), (float)(b2 * .5));
    }

    static float Percentile(List<float> values, float q)
    {
        if (values.Count == 0) return 0f;
        values.Sort(); return values[Mathf.Clamp(Mathf.RoundToInt(q * (values.Count - 1)), 0, values.Count - 1)];
    }

    void AddRings(Transform source)
    {
        var filter = source != null ? source.GetComponent<MeshFilter>() : null;
        var mesh = filter != null ? filter.sharedMesh : null;
        if (mesh == null || mesh.vertexCount < 24) return;
        var vertices = mesh.vertices;
        Plane(new List<Vector3>(vertices), out Vector3 c, out _, out Vector3 u, out Vector3 v);
        // Two rings side by side: k-means split from the outermost points.
        var flat = new Vector2[vertices.Length];
        for (int i = 0; i < vertices.Length; i++) { var d = vertices[i] - c; flat[i] = new Vector2(Vector3.Dot(d, u), Vector3.Dot(d, v)); }
        Vector2 a = flat[0], b = flat[0];
        foreach (var p in flat) { if (p.x < a.x) a = p; if (p.x > b.x) b = p; }
        int[] label = new int[flat.Length];
        for (int iter = 0; iter < 8; iter++)
        {
            Vector2 sa = Vector2.zero, sb = Vector2.zero; int na = 0, nb = 0;
            for (int i = 0; i < flat.Length; i++)
            {
                label[i] = (flat[i] - a).sqrMagnitude <= (flat[i] - b).sqrMagnitude ? 0 : 1;
                if (label[i] == 0) { sa += flat[i]; na++; } else { sb += flat[i]; nb++; }
            }
            if (na == 0 || nb == 0) return;
            a = sa / na; b = sb / nb;
        }
        for (int k = 0; k < 2; k++)
        {
            // Each ring has its own plane (the rings sit at different depths
            // in the housing) and its own fitted circle.
            var pts = new List<Vector3>();
            for (int i = 0; i < vertices.Length; i++) if (label[i] == k) pts.Add(vertices[i]);
            if (pts.Count < 12) continue;
            Plane(pts, out Vector3 rc, out Vector3 rn, out Vector3 ru, out Vector3 rv);
            var p2 = new List<Vector2>(); float front = float.MinValue;
            foreach (var p in pts) { var d = p - rc; p2.Add(new Vector2(Vector3.Dot(d, ru), Vector3.Dot(d, rv))); front = Mathf.Max(front, Vector3.Dot(d, rn)); }
            Vector2 centre2 = Circle(p2);
            var radii = new List<float>(); foreach (var p in p2) radii.Add((p - centre2).magnitude);
            // Smallest/largest radius: the round ring covers the polygon.
            float inner = Percentile(radii, 0f), outer = Percentile(radii, 1f);
            if (outer <= .01f || outer > .12f || inner < .45f * outer) continue;   // not a ring
            Vector3 centre = rc + ru * centre2.x + rv * centre2.y + rn * (front + .003f);
            AddOverlay(source.GetComponent<Renderer>(), Annulus(centre, rn, ru, rv, inner, outer), RingMaterial, Part.Ring, false);
            NeonLampGlare.AddCover(rig, centre, rn, outer + .015f);
            Debug.Log("Lens detail " + modelId + " " + source.name + " ring " + k + " r=" + inner.ToString("0.000") + "-" + outer.ToString("0.000") + " n=" + rn.ToString("F2") + " pts " + pts.Count);
        }
    }

    // Light guide of any shape (eyebrow, strip): the original lit faces,
    // finely subdivided, lifted 3 mm and shaded across their width by the
    // distance to the guide's outline: bright core, soft dim edges.
    void AddGuide(Transform source, bool rear = false, bool brake = false)
    {
        var filter = source != null ? source.GetComponent<MeshFilter>() : null;
        var mesh = filter != null ? filter.sharedMesh : null;
        if (mesh == null || mesh.vertexCount < 3) return;
        var vertices = mesh.vertices; var normals = mesh.normals; var tris = mesh.triangles;
        if (normals == null || normals.Length != vertices.Length) return;
        // Outline = edges used by a single triangle (positions welded at 0.2 mm).
        Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 5000f), Mathf.RoundToInt(p.y * 5000f), Mathf.RoundToInt(p.z * 5000f));
        bool Less(Vector3Int x, Vector3Int y) => x.x != y.x ? x.x < y.x : x.y != y.y ? x.y < y.y : x.z < y.z;
        var edges = new Dictionary<(Vector3Int, Vector3Int), (int count, Vector3 p, Vector3 q)>();
        for (int t = 0; t + 2 < tris.Length; t += 3)
            for (int e = 0; e < 3; e++)
            {
                Vector3 p = vertices[tris[t + e]], q = vertices[tris[t + (e + 1) % 3]];
                Vector3Int kp = Key(p), kq = Key(q); if (kp == kq) continue;
                var key = Less(kp, kq) ? (kp, kq) : (kq, kp);
                edges[key] = edges.TryGetValue(key, out var old) ? (old.count + 1, p, q) : (1, p, q);
            }
        var outline = new List<(Vector3 p, Vector3 q)>();
        foreach (var kv in edges)
        {
            if (kv.Value.count != 1) continue;
            // Rear bands are modelled from segments; the joints between them
            // (near-vertical open edges) are not part of the guide's outline.
            Vector3 d = kv.Value.q - kv.Value.p;
            if (rear && Mathf.Abs(d.y) > .7f * d.magnitude) continue;
            outline.Add((kv.Value.p, kv.Value.q));
        }
        if (outline.Count < 3 || outline.Count > 6000) return;
        // Same nearest-segment distance as before, through a box tree (was ~8 s per SVJ setup).
        float Dist(Vector3 x) => NeonLensOutlineTree.Distance(outline, x);
        var outV = new List<Vector3>(); var outN = new List<Vector3>(); var outD = new List<float>(); var outT = new List<int>();
        for (int t = 0; t + 2 < tris.Length && outV.Count < 60000; t += 3)
        {
            int ia = tris[t], ib = tris[t + 1], ic = tris[t + 2];
            Vector3 A = vertices[ia], B = vertices[ib], C = vertices[ic];
            float longest = Mathf.Max((B - A).magnitude, Mathf.Max((C - B).magnitude, (A - C).magnitude));
            int m = Mathf.Clamp(Mathf.CeilToInt(longest / .004f), 1, 10);
            int start = outV.Count;
            for (int i = 0; i <= m; i++)
                for (int j = 0; j <= m - i; j++)
                {
                    float wb = i / (float)m, wc = j / (float)m, wa = 1f - wb - wc;
                    Vector3 nrm = (normals[ia] * wa + normals[ib] * wb + normals[ic] * wc).normalized;
                    if (rear ? nrm.z > 0f : nrm.z < 0f) nrm = -nrm;
                    Vector3 pos = A * wa + B * wb + C * wc;
                    outD.Add(Dist(pos)); outV.Add(pos + nrm * .003f); outN.Add(nrm);
                }
            int Row(int i) => i * (m + 1) - i * (i - 1) / 2;
            for (int i = 0; i < m; i++)
                for (int j = 0; j < m - i; j++)
                {
                    int p0 = start + Row(i) + j, p1 = start + Row(i + 1) + j, p2 = p0 + 1;
                    outT.Add(p0); outT.Add(p1); outT.Add(p2);
                    if (j < m - i - 1) { outT.Add(p2); outT.Add(p1); outT.Add(p1 + 1); }
                }
        }
        // Half width of the guide: typical largest distance to the outline.
        float half = Mathf.Max(.0015f, Percentile(new List<float>(outD), .92f));
        var uv = new List<Vector2>(outD.Count);
        foreach (float d in outD) uv.Add(new Vector2(0f, .5f * Mathf.Clamp01(d / half)));
        var guide = new Mesh { name = "Exact light guide", indexFormat = outV.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        guide.SetVertices(outV); guide.SetNormals(outN); guide.SetUVs(0, uv); guide.SetTriangles(outT, 0); guide.RecalculateBounds();
        AddOverlay(source.GetComponent<Renderer>(), guide, RingMaterial, Part.Guide, false);
        if (rear) { var last = elements[elements.Count - 1]; last.red = true; last.brake = brake; }
        Debug.Log("Lens detail " + modelId + " " + source.name + " guide " + outT.Count / 3 + " tris, half width " + half.ToString("0.0000") + ", outline " + outline.Count);
    }

    void AddLens(Transform source, bool high)
    {
        var filter = source != null ? source.GetComponent<MeshFilter>() : null;
        var mesh = filter != null ? filter.sharedMesh : null;
        if (mesh == null || mesh.vertexCount < 6) return;
        // The lens is the forward-facing front face of the optic (barrel and
        // reflector walls excluded): faces looking ahead, within 12 mm of
        // the foremost one.
        var vertices = mesh.vertices; var tris = mesh.triangles;
        var faces = new List<int>(); float maxZ = float.MinValue;
        for (int t = 0; t + 2 < tris.Length; t += 3)
        {
            Vector3 a = vertices[tris[t]], b = vertices[tris[t + 1]], c3 = vertices[tris[t + 2]];
            Vector3 fn = Vector3.Cross(b - a, c3 - a); if (fn.sqrMagnitude < 1e-14f) continue;
            if (Mathf.Abs(fn.normalized.z) < .6f) continue;
            faces.Add(t); maxZ = Mathf.Max(maxZ, (a.z + b.z + c3.z) / 3f);
        }
        var pts = new List<Vector3>();
        foreach (int t in faces)
        {
            Vector3 a = vertices[tris[t]], b = vertices[tris[t + 1]], c3 = vertices[tris[t + 2]];
            if ((a.z + b.z + c3.z) / 3f > maxZ - .012f) { pts.Add(a); pts.Add(b); pts.Add(c3); }
        }
        if (pts.Count < 6) return;
        Plane(pts, out Vector3 c, out Vector3 n, out Vector3 u, out Vector3 v);
        float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue, front = float.MinValue;
        foreach (var p in pts)
        {
            var d = p - c; float x = Vector3.Dot(d, u), y = Vector3.Dot(d, v);
            minU = Mathf.Min(minU, x); maxU = Mathf.Max(maxU, x); minV = Mathf.Min(minV, y); maxV = Mathf.Max(maxV, y); front = Mathf.Max(front, Vector3.Dot(d, n));
        }
        float width = maxU - minU, height = maxV - minV;
        // Round projection lens only (not reflector bowls or LED arrays).
        if (height <= 0f || width / height < .75f || width / height > 1.33f) { Debug.Log("Lens detail " + modelId + " " + source.name + " not round " + width.ToString("0.000") + "x" + height.ToString("0.000")); return; }
        Vector2 mid = new Vector2((minU + maxU) * .5f, (minV + maxV) * .5f);
        float radius = 0f; foreach (var p in pts) { var d = p - c; radius = Mathf.Max(radius, (new Vector2(Vector3.Dot(d, u), Vector3.Dot(d, v)) - mid).magnitude); }
        if (radius < .01f || radius > .06f) return;   // not a projector lens
        Vector3 centre = c + u * mid.x + v * mid.y + n * (front + .003f);
        AddOverlay(source.GetComponent<Renderer>(), Annulus(centre, n, u, v, 0f, radius), LensMaterial, Part.Lens, high);
        NeonLampGlare.AddCover(rig, centre, n, radius + .012f);
        Debug.Log("Lens detail " + modelId + " " + source.name + " lens r=" + radius.ToString("0.000") + " " + width.ToString("0.000") + "x" + height.ToString("0.000") + " pts " + pts.Count);
    }

    void AddOverlay(Renderer source, Mesh mesh, Material material, Part part, bool high)
    {
        if (source == null || material == null) return;
        owned.Add(mesh);
        var go = new GameObject(source.name + " exact light element");
        go.transform.SetParent(source.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
        r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.enabled = false;
        // Rings and lenses replace the coarse source faces completely; a
        // guide overlay covers exactly its own source faces anyway.
        if (part != Part.Guide) source.forceRenderingOff = true;
        elements.Add(new Element { source = source, overlay = r, part = part, high = high });
    }

    // Annulus (or disc for inner = 0) with u along the angle and v across
    // the radius, 96 segments: smooth where the source has 12 corners.
    static Mesh Annulus(Vector3 centre, Vector3 n, Vector3 u, Vector3 v, float inner, float outer)
    {
        const int segments = 96;
        var vertices = new List<Vector3>(); var uvs = new List<Vector2>(); var normals = new List<Vector3>(); var tris = new List<int>();
        for (int s = 0; s <= segments; s++)
        {
            float t = s / (float)segments, ang = t * Mathf.PI * 2f;
            Vector3 dir = u * Mathf.Cos(ang) + v * Mathf.Sin(ang);
            vertices.Add(centre + dir * inner); uvs.Add(new Vector2(t, 0f)); normals.Add(n);
            vertices.Add(centre + dir * outer); uvs.Add(new Vector2(t, 1f)); normals.Add(n);
            if (s < segments) { int i = s * 2; tris.Add(i); tris.Add(i + 1); tris.Add(i + 3); tris.Add(i); tris.Add(i + 3); tris.Add(i + 2); }
        }
        var mesh = new Mesh { name = inner > 0f ? "Exact corona ring" : "Exact projector lens" };
        mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetNormals(normals); mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
        return mesh;
    }

    static Material RingMaterial => ringMaterial != null ? ringMaterial : ringMaterial = MakeMaterial("Exact light guide", RingProfile());
    static Material LensMaterial => lensMaterial != null ? lensMaterial : lensMaterial = MakeMaterial("Exact projector lens light", LensProfile());
    static Material MakeMaterial(string name, Texture2D texture)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) return null;
        var m = new Material(shader) { name = name, hideFlags = HideFlags.DontUnloadUnusedAsset };
        m.SetTexture("_BaseMap", texture); m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 0f); m.SetFloat("_Cull", 0f); m.SetFloat("_ZWrite", 1f);
        m.SetFloat("_SrcBlend", (float)BlendMode.One); m.SetFloat("_DstBlend", (float)BlendMode.Zero);
        m.renderQueue = (int)RenderQueue.Geometry + 10;
        return m;
    }
    // Light guide cross-section: bright narrow core, soft fall-off to a
    // dim edge (the chrome housing shows through).
    static Texture2D RingProfile()
    {
        var t = new Texture2D(4, 64, TextureFormat.RGBA32, false, true) { name = "Light guide profile", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontUnloadUnusedAsset };
        var px = new Color[4 * 64];
        for (int y = 0; y < 64; y++)
        {
            float v = (y + .5f) / 64f, d = (v - .5f) / .17f;
            float a = .08f + .92f * Mathf.Exp(-d * d);
            for (int x = 0; x < 4; x++) px[y * 4 + x] = new Color(a, a, a, 1f);
        }
        t.SetPixels(px); t.Apply(false, true); return t;
    }
    // Projector lens seen in its beam: hot centre, smooth fall-off, darker
    // glass rim with a faint edge highlight.
    static Texture2D LensProfile()
    {
        var t = new Texture2D(4, 128, TextureFormat.RGBA32, false, true) { name = "Projector lens profile", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontUnloadUnusedAsset };
        var px = new Color[4 * 128];
        for (int y = 0; y < 128; y++)
        {
            float r = (y + .5f) / 128f;
            float a = Mathf.Lerp(1f, .32f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.15f, .8f, r)));
            a = Mathf.Lerp(a, .1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.84f, .93f, r)));
            a += .22f * Mathf.Exp(-Mathf.Pow((r - .96f) / .018f, 2f));
            for (int x = 0; x < 4; x++) px[y * 4 + x] = new Color(a, a, a, 1f);
        }
        t.SetPixels(px); t.Apply(false, true); return t;
    }
}
