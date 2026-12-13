using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

// NDU licence plates on every fleet car (owner 03.12.2026: first "Nur NEONDISTRICT", then "zu lang, schreib nur NDU").
// The driven car, the cars parked at the villa and the dealer / used-car exhibits get one rear plate:
// a white EU-format face (texture drawn here with an own stroke font, no font asset) in a thin black holder.
// Each plate is fitted to the car's own meshes: parallel rays at the table height find the bumper or recess,
// the plate takes the surface pitch and sits just in front of it. Foreign or blank plate meshes of the models
// (Japanese plate on the SVJ, "Audi Sport", "70 Porsche", empty black plates) are hidden.
// The rear plate of the driven car glows softly while its position lights are on (plate lamp).
// Off with -neon-plates-off. NEON_PLATE_SPOTS (same format as Table) overrides entries for probe runs.
public sealed class NeonPlates : MonoBehaviour
{
    public static bool Off => Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-plates-off") >= 0;
    public const string Marker = "NEONDISTRICT Kennzeichen";
    public const float Width = .52f, Aspect = 110f / 520f, Depth = .008f, Rim = .006f;
    public static float LampGlow = .55f;

    // id:end:y[:w=width][:h=height][:x=offset][:p=pitch degrees][:o=1][:hide=name|name]  end r = rear, f = front, "-" as y removes the spot.
    // h=.11 keeps the EU height on a shorter plate (letters undistorted); without h the height follows the width.
    // o=1 mounts the plate in front of the outermost part (grille mesh, diffuser fins) instead of the bumper behind it.
    // y is the plate centre in the driven car's space (model bottom at -0.7, as VillaVehicleSelection builds it).
    // Rear plates only (owner 03.12.2026: "nur hinten, vorne nicht, da haben wir keinen Platz"); an f entry would still work.
    // 04.12.2026 checked against photos of the real cars: Turbo S below the camera, GT2 RS over its recess (no bumper cut),
    // R34 between the reverse lamps, Supra centred in its recess. Owner 04.12.2026: R34 plate shorter (330 mm, fits between the reverse lamps).
    // 13.12.2026 checked again against real rear photos: AMG GT 63 down into the bumper at reflector height (was on the
    // trunk edge), E46 up under the handle strip between the lamps, Chiron hides the model's US plate (bump_rear) and sits
    // centred on it, E92 7 mm lower (covers the model's holder clips), GT2 RS 15 mm higher (top level with the reflectors).
    const string Table =
        "bmw:r:.022:hide=M_LicensePlate_High;c63_coupe:r:-.215;" +
        "bmw_m4_f82:r:-.058;bmw_m4_g82:r:-.181;" +
        "lamborghini_svj:r:-.288:o=1:p=4:w=.38:hide=manufacturerplate;bugatti_chiron:r:-.185:w=.42:hide=bump_rear;" +
        "porsche_911_turbo_s:r:-.245;bmw_m8_f92:r:-.107:hide=Cube.017;" +
        "porsche_911_gt2_rs:r:-.155:p=6:o=1:hide=ManufacturerPlate;bmw_m5_f90:r:-.006;" +
        "nissan_skyline_rb26:r:-.30:o=1:p=0:w=.33:h=.11;audi_r8_v10_gt:r:-.091:hide=ManufacturerPlate;" +
        "ferrari_laferrari:r:-.33:p=10:w=.42;porsche_911_gt3_rs_992:r:-.16;" +
        "nissan_gtr_r35_nismo:r:-.078:hide=License Plate;toyota_supra_a80:r:-.15;" +
        "mercedes_amg_gt63s:r:-.245;bmw_m3_e46:r:.04";

    sealed class Spot { public string id; public bool rear; public float y, w = Width, h = float.NaN, x, pitch = float.NaN; public bool outer; public string[] hide = new string[0]; }

    sealed class Car
    {
        public Transform holder; public string id; public float lift; public NeonVehicleLightingSystem lamps;
        public float seen; public int signature = -1, tries, fits, reshown; public bool done;
        public readonly List<GameObject> plates = new List<GameObject>();
        public readonly List<Renderer> hidden = new List<Renderer>();
        public Material lamp;
    }

    const string Driven = "Selected car - ";
    // body drops only the driven car gets (E92GtsVisuals, VillaVehicleSelection C63, FerrariLaFerrariVisuals.Configure, Porsche911Visuals;
    // F82 and AMG measured from the logged model-root height, driven vs parked, 03.12.2026)
    static readonly Dictionary<string, float> DrivenDrop = new Dictionary<string, float>
    { { "bmw", .09f }, { "c63_coupe", .06f }, { "ferrari_laferrari", .07f }, { "porsche_911_turbo_s", .09f },
      { "bmw_m4_f82", .07f }, { "mercedes_amg_gt63s", .112f },
      // R34: parked copies show the red V-spec body too (NeonR34Parked), standing on its tyres: 5.9 cm higher than the driven body
      { "nissan_skyline_rb26", .059f } };
    static readonly string[] DisplayPrefixes = { "Villa parked - ", "Exhibition only / ", "Used car / " };
    static Dictionary<string, List<Spot>> spots;
    static Material frame;
    static readonly Dictionary<float, Material> faces = new Dictionary<float, Material>();
    static readonly Dictionary<Vector2, Mesh> meshes = new Dictionary<Vector2, Mesh>();
    readonly Dictionary<Transform, Car> cars = new Dictionary<Transform, Car>();
    readonly List<Transform> gone = new List<Transform>();
    readonly List<Renderer> scratch = new List<Renderer>();
    Type exhibitType;
    float nextScan;

    void Start()
    {
        if (Off) { enabled = false; return; }
        exhibitType = Type.GetType("NeonDealerExhibit, Assembly-CSharp");
        Load();
    }

    void Update()
    {
        if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + 1f;
            try { Scan(); } catch (Exception e) { Debug.LogException(e); nextScan = Time.unscaledTime + 10f; }
        }
        NeonNoBadges.WatchRims();
        foreach (var c in cars.Values)
            if (c.lamp != null && c.lamps != null)
            {
                float k = c.lamps.PositionLightsOn ? LampGlow : 0f;
                c.lamp.SetColor("_EmissionColor", new Color(k, k, k * .97f, 1f));
            }
    }

    void Scan()
    {
        foreach (var car in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            foreach (Transform t in car.transform)
                if (t.name.StartsWith(Driven, StringComparison.Ordinal))
                    Track(t, t.name.Substring(Driven.Length), 0f, car.GetComponent<NeonVehicleLightingSystem>());
        foreach (var d in FindObjectsByType<NeonParkedVehicleDetail>(FindObjectsSortMode.None)) TrackDisplay(d.transform);
        NeonNoBadges.FixScreens();
        if (exhibitType != null)
            foreach (var o in FindObjectsByType(exhibitType, FindObjectsSortMode.None))
                if (o is Component c) TrackDisplay(c.transform);

        gone.Clear();
        foreach (var pair in cars) if (pair.Key == null) gone.Add(pair.Key);
        foreach (var t in gone) cars.Remove(t);
        foreach (var c in cars.Values)
        {
            // other lamp and reflection helpers toggle forceRenderingOff too; a hidden foreign plate stays hidden
            foreach (var r in c.hidden)
                if (r != null && !r.forceRenderingOff)
                {
                    r.forceRenderingOff = true;
                    if (c.reshown++ < 3) Debug.Log("NEONPLATE " + c.id + ": " + r.name + " war wieder sichtbar (" + c.holder.name + ")");
                }
            if (!c.holder.gameObject.activeInHierarchy || Time.unscaledTime - c.seen < .6f) continue;
            c.holder.GetComponentsInChildren(true, scratch);
            int signature = 0;
            // only body meshes count (no particles or trails), so spray or smoke never triggers a refit
            foreach (var r in scratch)
                if ((r is MeshRenderer || r is SkinnedMeshRenderer) && !r.name.StartsWith(Marker, StringComparison.Ordinal)) signature++;
            if (c.done && signature == c.signature) continue;
            if (signature != c.signature) { c.signature = signature; c.tries = 0; }
            // donor parts settle within a few refits; a car that keeps changing parts is not refitted forever
            if (c.tries >= 4 || c.fits >= 12) continue;
            Fit(c);
            // Ruckler 13.12.2026: one car per frame. A dealer row fitted at once took 396 ms in one frame;
            // the next car follows a frame later.
            nextScan = Time.unscaledTime;
            break;
        }
    }

    void TrackDisplay(Transform t)
    {
        foreach (var prefix in DisplayPrefixes)
            if (t.name.StartsWith(prefix, StringComparison.Ordinal))
            {
                string id = t.name.Substring(prefix.Length);
                // displays keep the model bottom at 0 instead of -0.7, and their body is not lowered like the driven one
                Track(t, id, .7f + (DrivenDrop.TryGetValue(id, out float drop) ? drop : 0f), null);
                return;
            }
    }

    void Track(Transform t, string id, float lift, NeonVehicleLightingSystem lamps)
    {
        if (cars.ContainsKey(t) || !spots.ContainsKey(id)) return;
        cars[t] = new Car { holder = t, id = id, lift = lift, lamps = lamps, seen = Time.unscaledTime };
    }

    void Fit(Car car)
    {
        Clear(car);
        car.tries++; car.fits++;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        NeonNoBadges.Strip(car.holder.gameObject);   // donor parts (cabins, E46/R34 bodies) arrive after the prefab was loaded
        double stripMs = clock.Elapsed.TotalMilliseconds;
        var all = car.holder.GetComponentsInChildren<Renderer>(true);
        var list = spots[car.id];
        foreach (var s in list)
            foreach (var r in all)
                foreach (var h in s.hide)
                    if (r.name.IndexOf(h, StringComparison.OrdinalIgnoreCase) >= 0 && !r.forceRenderingOff) { r.forceRenderingOff = true; car.hidden.Add(r); }
        NeonNoBadges.HideParts(car.id, all, car.hidden);
        bool ok = true;
        double hideMs = clock.Elapsed.TotalMilliseconds - stripMs;
        foreach (var s in list) ok &= Place(car, s, all);
        car.done = ok;
        // Ruckler 13.12.2026: time of one fit (logo strip / hiding / plate placement) for the stutter log
        Debug.Log("NEONPLATE Zeit " + car.id + ": Logos " + stripMs.ToString("F1") + " ms, Ausblenden " + hideMs.ToString("F1") + " ms, Schilder " + (clock.Elapsed.TotalMilliseconds - stripMs - hideMs).ToString("F1") + " ms");
    }

    static void Clear(Car car)
    {
        foreach (var p in car.plates) if (p != null) Destroy(p);
        car.plates.Clear();
        foreach (var r in car.hidden) if (r != null) r.forceRenderingOff = false;
        car.hidden.Clear();
        if (car.lamp != null) Destroy(car.lamp);
        car.lamp = null;
    }

    void OnDestroy() { foreach (var c in cars.Values) if (c.holder != null) Clear(c); }

    // ---------------------------------------------------------------- fitting

    struct Ray2 { public float px, py, depth; public float best; public Renderer hit; }

    // Ruckler 13.12.2026: a fit is the same for every copy of one model (same id, lift and body part count),
    // so a second dealer, villa or used-car copy reuses it instead of casting through every body mesh again.
    struct Placed { public Vector3 position; public Quaternion rotation; public int layer; }
    static readonly Dictionary<string, Placed> placedCache = new Dictionary<string, Placed>();
    // A first fit casts through every body triangle (up to 135 ms per car at the dealer, 13.12.2026): the results are
    // kept on disk, so only the very first visit after an install or a model change pays for it.
    const int PlacedVersion = 2;   // raise whenever the fitting changes
    static bool placedLoaded;
    static string PlacedFile => Path.Combine(Application.persistentDataPath, "Cache", "Kennzeichen-v" + PlacedVersion + ".txt");
    static void LoadPlaced()
    {
        placedLoaded = true;
        try
        {
            if (!File.Exists(PlacedFile)) return;
            foreach (var line in File.ReadAllLines(PlacedFile))
            {
                var f = line.Split('\t');
                if (f.Length != 9) continue;
                var ic = CultureInfo.InvariantCulture;
                placedCache[f[0]] = new Placed {
                    position = new Vector3(float.Parse(f[1], ic), float.Parse(f[2], ic), float.Parse(f[3], ic)),
                    rotation = new Quaternion(float.Parse(f[4], ic), float.Parse(f[5], ic), float.Parse(f[6], ic), float.Parse(f[7], ic)),
                    layer = int.Parse(f[8], ic) };
            }
        }
        catch (Exception e) { Debug.LogWarning("NEONPLATE Cache nicht lesbar: " + e.Message); }
    }
    static void SavePlaced(string key, Placed p)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PlacedFile));
            var ic = CultureInfo.InvariantCulture;
            File.AppendAllText(PlacedFile, string.Join("\t", key, p.position.x.ToString("R", ic), p.position.y.ToString("R", ic), p.position.z.ToString("R", ic),
                p.rotation.x.ToString("R", ic), p.rotation.y.ToString("R", ic), p.rotation.z.ToString("R", ic), p.rotation.w.ToString("R", ic), p.layer.ToString(ic)) + "\n");
        }
        catch (Exception e) { Debug.LogWarning("NEONPLATE Cache nicht schreibbar: " + e.Message); }
    }
    // reused mesh buffers: the copies of big body meshes were megabytes of garbage per fit
    static readonly List<Vector3> castVertices = new List<Vector3>(1 << 16);
    static readonly List<int> castIndices = new List<int>(1 << 18);
    static Vector3[] castProjected = new Vector3[1 << 16];
    static readonly List<KeyValuePair<Renderer, Mesh>> castParts = new List<KeyValuePair<Renderer, Mesh>>(64);
    // Key of the cast's input: the meshes the rays can reach (name, vertex count, pose under the car to the millimetre).
    // Parts elsewhere on the car (cabins, lamps, parts loaded later) do not change it.
    static uint PartsHash(Transform h)
    {
        uint x = 2166136261u;
        void Add(int v) { unchecked { x = (x ^ (uint)v) * 16777619u; } }
        foreach (var kv in castParts)
        {
            foreach (char c in kv.Value.name) Add(c);
            Add(kv.Value.vertexCount);
            Vector3 at = h.InverseTransformPoint(kv.Key.transform.position);
            Add(Mathf.RoundToInt(at.x * 1000f)); Add(Mathf.RoundToInt(at.y * 1000f)); Add(Mathf.RoundToInt(at.z * 1000f));
        }
        return x;
    }

    bool Place(Car car, Spot s, Renderer[] all)
    {
        Transform h = car.holder;
        float y = s.y + car.lift, w = s.w, hh = float.IsNaN(s.h) ? w * Aspect : s.h;
        float dz = s.rear ? 1f : -1f, start = s.rear ? -8f : 8f;
        float sx = w * .5f - .05f, sy = hh * .5f - .025f;
        // 5 columns x 3 rows (top, middle, bottom): index row * 5 + column, centre = 7; dense enough to catch single grille bars
        const int Centre = 7;
        var samples = new Vector2[15];
        for (int row = 0; row < 3; row++)
            for (int col = 0; col < 5; col++)
                samples[row * 5 + col] = new Vector2(s.x + sx * (col - 2) * .5f, y + sy * (1 - row));
        var hitZ = new float[samples.Length]; var hitR = new Renderer[samples.Length];
        for (int i = 0; i < hitZ.Length; i++) hitZ[i] = float.NaN;

        // world-space box around the ray corridor
        Bounds corridor = new Bounds(h.TransformPoint(new Vector3(s.x, y, 0f)), Vector3.zero);
        foreach (float cx in new[] { s.x - w * .5f, s.x + w * .5f })
            foreach (float cy in new[] { y - hh, y + hh })
                foreach (float cz in new[] { -8f, 8f }) corridor.Encapsulate(h.TransformPoint(new Vector3(cx, cy, cz)));

        castParts.Clear();
        foreach (var r in all)
        {
            if (!(r is MeshRenderer) || !r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy) continue;
            if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
            if (r.name.StartsWith(Marker, StringComparison.Ordinal) || !r.bounds.Intersects(corridor)) continue;
            var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null;
            if (mesh == null || !mesh.isReadable) continue;
            castParts.Add(new KeyValuePair<Renderer, Mesh>(r, mesh));
        }
        var inv = CultureInfo.InvariantCulture;
        string key = car.id + "|" + car.lift.ToString("R", inv) + "|" + s.rear + "|" + s.x.ToString("R", inv) + "|" + s.y.ToString("R", inv) + "|" +
            (float.IsNaN(s.pitch) ? "-" : s.pitch.ToString("R", inv)) + "|" + s.outer + "|" + w.ToString("R", inv) + "|" + PartsHash(h).ToString("x8");
        if (!placedLoaded) LoadPlaced();
        if (placedCache.TryGetValue(key, out Placed known)) { MakePlate(car, s, known, w, hh); return true; }
        foreach (var kv in castParts) Cast(kv.Key, kv.Value, h, samples, start, dz, hitZ, hitR);

        int found = 0; Renderer surface = null;
        for (int i = 0; i < hitZ.Length; i++) if (!float.IsNaN(hitZ[i])) { found++; if (surface == null) surface = hitR[i]; }
        if (found < 8)
        {
            Debug.Log("NEONPLATE " + car.id + " " + (s.rear ? "hinten" : "vorne") + ": keine Flaeche bei y=" + y.ToString("F3") + " (" + h.name + ")");
            return false;
        }
        // pitch: surface slope dz/dy from the top and bottom rows (pairs across an edge are skipped)
        var slopes = new List<float>();
        for (int c = 0; c < 5; c++)
        {
            float top = hitZ[c], bottom = hitZ[10 + c];
            if (!float.IsNaN(top) && !float.IsNaN(bottom) && Mathf.Abs(top - bottom) < .06f) slopes.Add((top - bottom) / (2f * sy));
        }
        slopes.Sort();
        float slope = !float.IsNaN(s.pitch) ? Mathf.Tan(s.pitch * Mathf.Deg2Rad) : slopes.Count > 0 ? Mathf.Clamp(slopes[slopes.Count / 2], -.7f, .7f) : 0f;
        Vector3 up = new Vector3(0f, 1f, slope).normalized;
        Vector3 normal = s.rear ? Vector3.Cross(up, Vector3.right) : Vector3.Cross(Vector3.right, up);
        // plane through the outermost hit, ignoring parts that stand more than 3 cm proud of the median hit
        // (fins, hooks); a ray through an intake opening only pulls the median a little, never the plate in
        var depth = new List<float>();
        for (int i = 0; i < samples.Length; i++)
            if (!float.IsNaN(hitZ[i])) depth.Add(Vector3.Dot(new Vector3(samples[i].x, samples[i].y, hitZ[i]), normal));
        depth.Sort();
        float median = depth[depth.Count / 2], reach = median;
        int used = 0;
        foreach (float d in depth)
        {
            if (!s.outer && d > median + .03f) continue;
            used++; reach = Mathf.Max(reach, d);
        }
        float plane = reach + Depth * .5f + .002f;
        float z = (plane - s.x * normal.x - y * normal.y) / normal.z;

        var fitted = new Placed { position = new Vector3(s.x, y, z), rotation = Quaternion.LookRotation(normal, up),
            layer = surface != null ? surface.gameObject.layer : h.gameObject.layer };
        placedCache[key] = fitted;
        SavePlaced(key, fitted);
        MakePlate(car, s, fitted, w, hh);
        Debug.Log("NEONPLATE " + car.id + " " + (s.rear ? "hinten" : "vorne") + " y=" + y.ToString("F3") + " z=" + z.ToString("F3") +
            " neigung=" + (Mathf.Atan(slope) * Mathf.Rad2Deg).ToString("F1") + " treffer=" + used + "/" + samples.Length +
            " breite=" + w.ToString("F2") + " wurzel=" + (h.childCount > 0 ? h.GetChild(0).localPosition.y : 0f).ToString("F3") + " flaeche='" + (hitR[Centre] != null ? hitR[Centre].name : surface.name) + "' (" + h.name + ")");
        return true;
    }

    void MakePlate(Car car, Spot s, Placed at, float w, float hh)
    {
        var go = new GameObject(Marker + (s.rear ? " hinten" : " vorne"));
        go.layer = at.layer;
        go.transform.SetParent(car.holder, false);
        go.transform.localPosition = at.position;
        go.transform.localRotation = at.rotation;
        go.AddComponent<MeshFilter>().sharedMesh = PlateMesh(w, hh);
        var mr = go.AddComponent<MeshRenderer>();
        Ensure();
        Material f = Face(w);
        if (s.rear && car.lamps != null)
        {
            car.lamp = new Material(f) { name = "NEONDISTRICT Kennzeichen beleuchtet" };
            car.lamp.EnableKeyword("_EMISSION");
            car.lamp.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            car.lamp.SetTexture("_EmissionMap", f.GetTexture("_BaseMap"));
            car.lamp.SetColor("_EmissionColor", Color.black);
            f = car.lamp;
        }
        mr.sharedMaterials = new[] { frame, f };
        mr.receiveShadows = true;
        car.plates.Add(go);
    }

    // Parallel rays along holder z against one mesh: everything is projected onto the plane across the ray
    // direction in mesh space, so a triangle is tested with a 2D bounding box first and barycentrics after.
    static void Cast(Renderer r, Mesh mesh, Transform h, Vector2[] samples, float start, float dz, float[] hitZ, Renderer[] hitR)
    {
        Matrix4x4 m = r.transform.worldToLocalMatrix * h.localToWorldMatrix;
        Vector3 d = m.MultiplyVector(new Vector3(0f, 0f, dz * 16f));
        float len = d.magnitude; if (len < 1e-9f) return;
        Vector3 n = d / len;
        Vector3 e1 = Vector3.Cross(n, Mathf.Abs(n.y) < .9f ? Vector3.up : Vector3.right).normalized, e2 = Vector3.Cross(n, e1);
        float scale = 16f / len;   // mesh-space distance -> holder metres along the ray
        var rays = new Ray2[samples.Length];
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int i = 0; i < samples.Length; i++)
        {
            Vector3 o = m.MultiplyPoint3x4(new Vector3(samples[i].x, samples[i].y, start));
            rays[i] = new Ray2 { px = Vector3.Dot(o, e1), py = Vector3.Dot(o, e2), depth = Vector3.Dot(o, n), best = float.MaxValue };
            minX = Mathf.Min(minX, rays[i].px); maxX = Mathf.Max(maxX, rays[i].px); minY = Mathf.Min(minY, rays[i].py); maxY = Mathf.Max(maxY, rays[i].py);
        }
        mesh.GetVertices(castVertices);
        var v = castVertices;
        if (castProjected.Length < v.Count) castProjected = new Vector3[Mathf.NextPowerOfTwo(v.Count)];
        var p = castProjected;
        for (int i = 0; i < v.Count; i++) { var vi = v[i]; p[i] = new Vector3(Vector3.Dot(vi, e1), Vector3.Dot(vi, e2), Vector3.Dot(vi, n)); }
        for (int sub = 0; sub < mesh.subMeshCount; sub++)
        {
        if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
        mesh.GetTriangles(castIndices, sub);
        var tris = castIndices;
        for (int t = 0; t + 2 < tris.Count; t += 3)
        {
            Vector3 a = p[tris[t]], b = p[tris[t + 1]], c = p[tris[t + 2]];
            if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < minX || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > maxX) continue;
            if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < minY || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > maxY) continue;
            float det = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
            if (Mathf.Abs(det) < 1e-12f) continue;
            for (int i = 0; i < rays.Length; i++)
            {
                float l1 = ((b.y - c.y) * (rays[i].px - c.x) + (c.x - b.x) * (rays[i].py - c.y)) / det;
                float l2 = ((c.y - a.y) * (rays[i].px - c.x) + (a.x - c.x) * (rays[i].py - c.y)) / det;
                float l3 = 1f - l1 - l2;
                if (l1 < 0f || l2 < 0f || l3 < 0f) continue;
                float along = l1 * a.z + l2 * b.z + l3 * c.z - rays[i].depth;
                if (along > 0f && along < rays[i].best) rays[i].best = along;
            }
        }
        }
        for (int i = 0; i < rays.Length; i++)
        {
            if (rays[i].best == float.MaxValue) continue;
            float z = start + dz * rays[i].best * scale;
            if (float.IsNaN(hitZ[i]) || (dz > 0f ? z < hitZ[i] : z > hitZ[i])) { hitZ[i] = z; hitR[i] = r; }
        }
    }

    // ---------------------------------------------------------------- table

    static void Load()
    {
        spots = new Dictionary<string, List<Spot>>();
        Parse(Table);
        Parse(Environment.GetEnvironmentVariable("NEON_PLATE_SPOTS"));
    }

    static void Parse(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        foreach (var entry in text.Split(';'))
        {
            var part = entry.Trim().Split(':');
            if (part.Length < 3) continue;
            bool rear = part[1] == "r";
            if (!spots.TryGetValue(part[0], out var list)) spots[part[0]] = list = new List<Spot>();
            list.RemoveAll(o => o.rear == rear);
            if (part[2] == "-") continue;
            var s = new Spot { id = part[0], rear = rear, y = F(part[2]) };
            for (int i = 3; i < part.Length; i++)
            {
                int eq = part[i].IndexOf('='); if (eq < 0) continue;
                string key = part[i].Substring(0, eq), value = part[i].Substring(eq + 1);
                if (key == "w") s.w = F(value);
                else if (key == "h") s.h = F(value);
                else if (key == "x") s.x = F(value);
                else if (key == "p") s.pitch = F(value);
                else if (key == "o") s.outer = value == "1";
                else if (key == "hide") s.hide = value.Split('|');
            }
            list.Add(s);
        }
    }

    static float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

    // ---------------------------------------------------------------- plate mesh and materials

    static void Ensure()
    {
        if (frame != null) return;
        frame = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "NEONDISTRICT Kennzeichenhalter" };
        frame.SetColor("_BaseColor", new Color(.022f, .022f, .024f, 1f));
        frame.SetFloat("_Metallic", 0f); frame.SetFloat("_Smoothness", .32f);
    }

    // One face material per plate width: the texture keeps 75 mm letters and the EU height at any length;
    // shorter plates (420 mm on the supercars, allowed for short text) just have less white around NDU.
    static Material Face(float w)
    {
        if (faces.TryGetValue(w, out var cached) && cached != null) return cached;
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "NEONDISTRICT Kennzeichen " + w.ToString("F2", CultureInfo.InvariantCulture) };
        m.SetTexture("_BaseMap", PlateTexture(w)); m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", .45f);
        faces[w] = m;
        return m;
    }

    // Two submeshes: 0 the black holder box (plate size plus a 6 mm rim), 1 the face just in front of it.
    // The face's +z normal points away from the car; u runs towards local -x so the text reads correctly.
    static Mesh PlateMesh(float w, float height)
    {
        var key = new Vector2(w, height);
        if (meshes.TryGetValue(key, out var cached) && cached != null) return cached;
        float hw = w * .5f + Rim, hh = height * .5f + Rim, hd = Depth * .5f;
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>();
        var box = new List<int>(); var front = new List<int>();
        void Quad(List<int> into, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nrm, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            int i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            for (int k = 0; k < 4; k++) norms.Add(nrm);
            uvs.Add(ua); uvs.Add(ub); uvs.Add(uc); uvs.Add(ud);
            into.Add(i); into.Add(i + 1); into.Add(i + 2); into.Add(i); into.Add(i + 2); into.Add(i + 3);
        }
        Vector2 o = Vector2.zero;
        // holder box: every quad wound clockwise seen from outside (Unity front faces)
        Quad(box, new Vector3(hw, -hh, hd), new Vector3(hw, hh, hd), new Vector3(-hw, hh, hd), new Vector3(-hw, -hh, hd), Vector3.forward, o, o, o, o);
        Quad(box, new Vector3(-hw, -hh, -hd), new Vector3(-hw, hh, -hd), new Vector3(hw, hh, -hd), new Vector3(hw, -hh, -hd), Vector3.back, o, o, o, o);
        Quad(box, new Vector3(-hw, hh, -hd), new Vector3(-hw, hh, hd), new Vector3(hw, hh, hd), new Vector3(hw, hh, -hd), Vector3.up, o, o, o, o);
        Quad(box, new Vector3(-hw, -hh, hd), new Vector3(-hw, -hh, -hd), new Vector3(hw, -hh, -hd), new Vector3(hw, -hh, hd), Vector3.down, o, o, o, o);
        Quad(box, new Vector3(hw, -hh, -hd), new Vector3(hw, hh, -hd), new Vector3(hw, hh, hd), new Vector3(hw, -hh, hd), Vector3.right, o, o, o, o);
        Quad(box, new Vector3(-hw, -hh, hd), new Vector3(-hw, hh, hd), new Vector3(-hw, hh, -hd), new Vector3(-hw, -hh, -hd), Vector3.left, o, o, o, o);
        float fw = w * .5f, fh = height * .5f, fz = hd + .0008f;
        Quad(front, new Vector3(fw, -fh, fz), new Vector3(fw, fh, fz), new Vector3(-fw, fh, fz), new Vector3(-fw, -fh, fz), Vector3.forward,
            new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f));
        var mesh = new Mesh { name = "NEONDISTRICT Kennzeichen " + w.ToString("F2", CultureInfo.InvariantCulture) };
        mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs);
        mesh.subMeshCount = 2; mesh.SetTriangles(box, 0); mesh.SetTriangles(front, 1);
        mesh.RecalculateBounds(); mesh.UploadMeshData(true);
        meshes[key] = mesh;
        return mesh;
    }

    // ---------------------------------------------------------------- texture (same maths as Tools/Fahrzeuge20261203/schild_vorschau.py)

    const int TexH = 216;   // 110 mm high; width follows the plate length at the same scale
    const string Text = "NDU";

    static float Wid(char c)
    {
        switch (c)
        {
            case 'N': return .56f; case 'D': return .58f; case 'U': return .56f; case 'E': return .50f; case 'O': return .60f;
            case 'I': return 0f; case 'S': return .56f; case 'T': return .58f; case 'R': return .58f; case 'C': return .56f;
        }
        return .5f;
    }

    static List<Vector2> Arc(float cx, float cy, float rx, float ry, float a0, float a1, int n = 20)
    {
        var l = new List<Vector2>();
        for (int i = 0; i <= n; i++)
        {
            float a = (a0 + (a1 - a0) * i / n) * Mathf.Deg2Rad;
            l.Add(new Vector2(cx + rx * Mathf.Cos(a), cy + ry * Mathf.Sin(a)));
        }
        return l;
    }

    static List<Vector2> Join(params object[] parts)
    {
        var l = new List<Vector2>();
        foreach (var p in parts)
        {
            if (p is Vector2 v) l.Add(v);
            else if (p is List<Vector2> list) l.AddRange(list);
        }
        return l;
    }

    // centre lines in a box x 0..w, y 0..1 (y up)
    static List<List<Vector2>> Glyph(char c, float w)
    {
        float r = Mathf.Min(w * .5f, .5f);
        var g = new List<List<Vector2>>();
        switch (c)
        {
            case 'N': g.Add(Join(new Vector2(0, 0), new Vector2(0, 1), new Vector2(w, 0), new Vector2(w, 1))); break;
            case 'E': g.Add(Join(new Vector2(w, 1), new Vector2(0, 1), new Vector2(0, 0), new Vector2(w, 0))); g.Add(Join(new Vector2(0, .52f), new Vector2(w * .86f, .52f))); break;
            case 'I': g.Add(Join(new Vector2(0, 0), new Vector2(0, 1))); break;
            case 'U': g.Add(Join(new Vector2(0, 1), new Vector2(0, r), Arc(w * .5f, r, w * .5f, r, 180, 360), new Vector2(w, 1))); break;
            case 'T': g.Add(Join(new Vector2(0, 1), new Vector2(w, 1))); g.Add(Join(new Vector2(w * .5f, 1), new Vector2(w * .5f, 0))); break;
            case 'O': g.Add(Join(Arc(w * .5f, 1 - r, w * .5f, r, 0, 180), Arc(w * .5f, r, w * .5f, r, 180, 360), new Vector2(w, 1 - r))); break;
            case 'C': g.Add(Join(Arc(w * .5f, 1 - r, w * .5f, r, 28, 180), Arc(w * .5f, r, w * .5f, r, 180, 332))); break;
            case 'D':
            {
                float k = w * .48f;
                g.Add(Join(new Vector2(0, 0), new Vector2(0, 1), new Vector2(w - k, 1), Arc(w - k, 1 - k * 1.05f, k, k * 1.05f, 90, 0),
                    Arc(w - k, k * 1.05f, k, k * 1.05f, 0, -90), new Vector2(0, 0)));
                break;
            }
            case 'R':
            {
                const float k = .26f;
                g.Add(Join(new Vector2(0, 0), new Vector2(0, 1), new Vector2(w * .55f, 1), Arc(w * .55f, 1 - k, w * .45f, k, 90, -90), new Vector2(0, 1 - 2 * k)));
                g.Add(Join(new Vector2(w * .42f, 1 - 2 * k), new Vector2(w, 0)));
                break;
            }
            case 'S':
            {
                const float ry = .25f;
                var bottom = Arc(w * .5f, ry, w * .5f, ry, 90, -158, 28); bottom.RemoveAt(0);
                g.Add(Join(Arc(w * .5f, 1 - ry, w * .5f, ry, 22, 270, 28), bottom));
                break;
            }
        }
        return g;
    }

    static float SegDist(float px, float py, Vector2 a, Vector2 b)
    {
        float dx = b.x - a.x, dy = b.y - a.y, ll = dx * dx + dy * dy;
        float t = ll > 1e-9f ? Mathf.Clamp01(((px - a.x) * dx + (py - a.y) * dy) / ll) : 0f;
        float ex = px - a.x - t * dx, ey = py - a.y - t * dy;
        return Mathf.Sqrt(ex * ex + ey * ey);
    }

    static float RoundRect(int texW, float x, float y, float inset, float rad)
    {
        float hx = texW * .5f - inset, hy = TexH * .5f - inset;
        float qx = Mathf.Abs(x - texW * .5f) - (hx - rad), qy = Mathf.Abs(y - TexH * .5f) - (hy - rad);
        float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
        return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - rad;
    }

    static Texture2D PlateTexture(float plateWidth)
    {
        // 75 mm letters like a real EU plate, centred
        const float mm = TexH / 110f;
        int TexW = Mathf.RoundToInt(plateWidth * 1000f * mm);
        // Ruckler 13.12.2026: drawing one plate width took 110-130 ms on the frame a car got its plate; the pixels are
        // kept on disk (v1: raise whenever the drawing changes).
        string file = Path.Combine(Application.persistentDataPath, "Cache", "Kennzeichen-Bild-v1-" + Text + "-" + TexW + "x" + TexH + ".raw");
        try
        {
            if (File.Exists(file))
            {
                var raw = File.ReadAllBytes(file);
                if (raw.Length == TexW * TexH * 4)
                {
                    var known = NewPlateTexture(TexW);
                    known.SetPixelData(raw, 0);
                    known.Apply(true, true);
                    return known;
                }
            }
        }
        catch (Exception e) { Debug.LogWarning("NEONPLATE Bild-Cache nicht lesbar: " + e.Message); }
        float cap = 75f * mm, t = .13f * cap, gap = .22f * cap;
        var ink = new float[TexW * TexH];
        float total = gap * (Text.Length - 1);
        foreach (char c in Text) total += Wid(c) * cap + t;
        float x = (TexW - total) * .5f + t * .5f, y0 = (TexH - cap) * .5f + t * .5f, hh = cap - t;
        var segs = new List<Vector2>();
        foreach (char c in Text)
        {
            segs.Clear();
            foreach (var line in Glyph(c, Wid(c)))
                for (int i = 0; i + 1 < line.Count; i++)
                {
                    segs.Add(new Vector2(x + line[i].x * cap, y0 + line[i].y * hh));
                    segs.Add(new Vector2(x + line[i + 1].x * cap, y0 + line[i + 1].y * hh));
                }
            int x0 = Mathf.Max(0, Mathf.FloorToInt(x - t - 2)), x1 = Mathf.Min(TexW - 1, Mathf.CeilToInt(x + Wid(c) * cap + t + 2));
            int ya = Mathf.Max(0, Mathf.FloorToInt(y0 - t - 2)), yb = Mathf.Min(TexH - 1, Mathf.CeilToInt(y0 + hh + t + 2));
            for (int py = ya; py <= yb; py++)
                for (int px = x0; px <= x1; px++)
                {
                    float d = float.MaxValue, fx = px + .5f, fy = py + .5f;
                    for (int s = 0; s + 1 < segs.Count; s += 2) d = Mathf.Min(d, SegDist(fx, fy, segs[s], segs[s + 1]));
                    int k = py * TexW + px;
                    ink[k] = Mathf.Max(ink[k], Mathf.Clamp01(t * .5f - d + .5f));
                }
            x += Wid(c) * cap + t + gap;
        }
        var px32 = new Color32[TexW * TexH];
        for (int py = 0; py < TexH; py++)
            for (int px = 0; px < TexW; px++)
            {
                float fx = px + .5f, fy = py + .5f;
                float plate = Mathf.Clamp01(.5f - RoundRect(TexW, fx, fy, 0f, 9f * mm));
                float rim = Mathf.Clamp01(1.7f * mm - Mathf.Abs(RoundRect(TexW, fx, fy, 4.2f * mm, 6f * mm)) + .5f);
                float a = Mathf.Max(ink[py * TexW + px], rim);
                float v = Mathf.Lerp(.90f, .04f, a);
                // outside the rounded plate: holder black, so the corners read rounded without alpha clipping
                float r = Mathf.Lerp(.025f, v, plate), g = Mathf.Lerp(.025f, v * .995f, plate), b = Mathf.Lerp(.027f, v * .985f, plate);
                px32[py * TexW + px] = new Color32((byte)(r * 255f + .5f), (byte)(g * 255f + .5f), (byte)(b * 255f + .5f), 255);
            }
        var tex = NewPlateTexture(TexW);
        tex.SetPixels32(px32);
        tex.Apply(true, true);
        try
        {
            var bytes = new byte[px32.Length * 4];
            for (int i = 0; i < px32.Length; i++) { bytes[i * 4] = px32[i].r; bytes[i * 4 + 1] = px32[i].g; bytes[i * 4 + 2] = px32[i].b; bytes[i * 4 + 3] = px32[i].a; }
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllBytes(file, bytes);
        }
        catch (Exception e) { Debug.LogWarning("NEONPLATE Bild-Cache nicht schreibbar: " + e.Message); }
        return tex;
    }

    static Texture2D NewPlateTexture(int width) =>
        new Texture2D(width, TexH, TextureFormat.RGBA32, true) { name = "NEONDISTRICT Kennzeichen", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
}
