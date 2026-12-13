using System;
using UnityEngine;

// Visible model faults found in the fleet check (23.11.2026), fixed per selected car with
// per-car material copies (shared assets stay untouched). -neon-fixes-off disables them.
//  - Porsche 911 GT3 RS (992): chassis parts (subframes, coilovers, arms, hubs, underbody) use the
//    light grey "TwiXeR_992.001" and glowed through the open wheel arches -> dark chassis finish.
//  - Toyota Supra A80: the suspension springs had no material ("null", rendered white) and showed
//    as white coils in every wheel arch -> dark chassis finish (suspension nodes only).
//  - Nissan Skyline R34: the light blue-white glazing stacks up in the side windows and looked
//    milky from inside -> neutral dark tint with lower opacity.
//  - Ferrari LaFerrari: the interior mirror was a white matte surface -> real mirror.
public sealed class NeonVehicleFixes : MonoBehaviour
{
    public static string Status = "";
    static bool off;
    PrototypeCarController car; float nextCheck;

    void Awake() { off = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-fixes-off") >= 0; }

    void LateUpdate()
    {
        if (off || Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .5f;
        if (car == null) car = FindAnyObjectByType<PrototypeCarController>();
        if (car == null) return;
        NoFlameSmoke();
        var sel = car.GetComponent<VillaVehicleSelection>();
        string id = sel != null ? sel.ActiveVehicleId : null;
        if (id != "porsche_911_gt3_rs_992" && id != "toyota_supra_a80" && id != "nissan_skyline_rb26" && id != "ferrari_laferrari" && id != "bmw_m4_f82" && id != "bmw_m5_f90" && id != "mercedes_s65_w222") return;
        var holder = car.transform.Find("Selected car - " + id);
        if (holder != null && id == "bmw_m5_f90") DonorClimate(holder);
        if (holder == null || holder.Find(id + " fahrzeugfixes") != null) return;
        int n = 0;
        foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials; bool changed = false;
            for (int k = 0; k < mats.Length; k++)
            {
                var m = mats[k]; if (m == null) continue;
                Material fixd = null;
                if (id == "porsche_911_gt3_rs_992" && m.name.StartsWith("TwiXeR_992.001", StringComparison.Ordinal)) fixd = Chassis(m);
                // Rear light bar cover: was chrome-like (grey/black when off) -> dark red lens as on the real car.
                else if (id == "porsche_911_gt3_rs_992" && m.name.StartsWith("TwiXeR_992_taillight_running", StringComparison.Ordinal)) fixd = RedLens(m);
                else if (id == "toyota_supra_a80" && m.name == "null" && Path(r.transform).IndexOf("Suspension", StringComparison.OrdinalIgnoreCase) >= 0) fixd = Chassis(m);
                else if (id == "nissan_skyline_rb26" && m.name.IndexOf("clear glazing", StringComparison.Ordinal) >= 0) fixd = Glass(m);
                else if (id == "ferrari_laferrari" && m.name == "int_mirror") fixd = Mirror(m);
                else if (id == "bmw_m4_f82" && m.name == "Dash" && r.name == "Mesh.321") fixd = KmhDials(m);
                // Mercedes S65: the real car's radiator grille is chrome; the model's is dark metal that S65FrontAppearance
                // lifts to a matte grey. Its per-car copies become chrome (slats bright, frame a little darker).
                if (id == "mercedes_s65_w222" && r.name.StartsWith("sw222_grille_", StringComparison.Ordinal) && m.name.EndsWith(" S65 front finish", StringComparison.Ordinal)
                    && Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-s65-darkgrille") < 0)
                {
                    float v = m.name.StartsWith("sw222_main_alt_2", StringComparison.Ordinal) ? .86f : .70f;
                    if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", new Color(v, v, v * 1.01f, 1f));
                    if (m.HasProperty("metallicFactor")) m.SetFloat("metallicFactor", .95f);
                    if (m.HasProperty("roughnessFactor")) m.SetFloat("roughnessFactor", .16f);
                    n++;
                }
                if (fixd != null) { mats[k] = fixd; changed = true; n++; }
            }
            if (changed) r.sharedMaterials = mats;
        }
        if (id == "bmw_m5_f90" && Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-m5-noliner") < 0) n += BodyLiner(holder);
        new GameObject(id + " fahrzeugfixes").transform.SetParent(holder, false);
        Status = id + ": " + n + " Materialplaetze korrigiert";
        Debug.Log("Vehicle fixes " + Status);
    }

    // BMW M5 F90: the donor cabin has no door cards/pillar trim low down, so the painted body shows its white
    // inside there. Every painted body part gets a dark liner: the same surface 4 mm further in, facing inwards
    // (cabin trim, and dark wheel wells and panel backs as a side effect). From outside it stays hidden.
    static Material liner;
    static bool MakeLiner()
    {
        if (liner != null) return true;
        var sh = Shader.Find("Universal Render Pipeline/Lit"); if (sh == null) return false;
        liner = new Material(sh) { name = "Body inside liner" };
        liner.SetColor("_BaseColor", new Color(.028f, .028f, .032f, 1f)); liner.SetFloat("_Smoothness", .18f); liner.SetFloat("_Metallic", 0f);
        return true;
    }

    // BMW M5 F90: the donor's air vents have no inside, so the back of the beige dash leather showed through them as a
    // light stripe and a light rectangle. Dark layer 3 mm behind the leather, facing backwards; dash area only
    // (elsewhere the back faces are meant to be seen: seat openings, rear head rest).
    void DashLiner(MeshRenderer r)
    {
        var mf = r.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable || !MakeLiner()) return;
        var src = mf.sharedMesh; var v = src.vertices; var nr = src.normals;
        if (nr == null || nr.Length != v.Length) return;
        var toCar = car.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
        float inset = .003f / Mathf.Max(1e-5f, Mathf.Abs(r.transform.lossyScale.x));
        var map = new System.Collections.Generic.Dictionary<int, int>(); var nv = new System.Collections.Generic.List<Vector3>();
        var nn = new System.Collections.Generic.List<Vector3>(); var tris = new System.Collections.Generic.List<int>();
        int Copy(int i) { if (!map.TryGetValue(i, out int k)) { k = nv.Count; map[i] = k; nv.Add(v[i] - nr[i] * inset); nn.Add(-nr[i]); } return k; }
        for (int sub = 0; sub < src.subMeshCount; sub++)
        {
            var t = src.GetTriangles(sub);
            for (int k = 0; k + 2 < t.Length; k += 3)
            {
                Vector3 c = toCar.MultiplyPoint3x4((v[t[k]] + v[t[k + 1]] + v[t[k + 2]]) / 3f);
                if (c.z < .38f || Mathf.Abs(c.x) > .62f) continue;
                tris.Add(Copy(t[k])); tris.Add(Copy(t[k + 2])); tris.Add(Copy(t[k + 1]));
            }
        }
        if (tris.Count == 0) return;
        var mesh = new Mesh { name = src.name + " Innenseite" };
        mesh.SetVertices(nv); mesh.SetNormals(nn); mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
        var go = new GameObject(r.name + " Innenseite"); go.transform.SetParent(r.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var lr = go.AddComponent<MeshRenderer>(); lr.sharedMaterial = liner; lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Debug.Log("M5 dash liner: " + tris.Count / 3 + " Dreiecke");
    }

    static int BodyLiner(Transform holder)
    {
        if (!MakeLiner()) return 0;
        int made = 0;
        foreach (var r in holder.GetComponentsInChildren<MeshRenderer>(true))
        {
            var m = r.sharedMaterial; var mf = r.GetComponent<MeshFilter>();
            if (m == null || mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable || !r.enabled) continue;
            if (!m.name.StartsWith("Vehicle_Exterior_mm_ext", StringComparison.Ordinal)) continue;
            var src = mf.sharedMesh; var v = src.vertices; var nr = src.normals;
            if (nr == null || nr.Length != v.Length) continue;
            Vector3 sc = r.transform.lossyScale; float inset = .004f / Mathf.Max(1e-5f, Mathf.Abs(sc.x));
            var nv = new Vector3[v.Length]; var nn = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) { nv[i] = v[i] - nr[i] * inset; nn[i] = -nr[i]; }
            var mesh = new Mesh { name = src.name + " Innenseite", indexFormat = v.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.vertices = nv; mesh.normals = nn;
            var tris = new System.Collections.Generic.List<int>();
            for (int sub = 0; sub < src.subMeshCount; sub++) { var t = src.GetTriangles(sub); for (int k = 0; k + 2 < t.Length; k += 3) { tris.Add(t[k]); tris.Add(t[k + 2]); tris.Add(t[k + 1]); } }
            mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
            var go = new GameObject(r.name + " Innenseite"); go.transform.SetParent(r.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var lr = go.AddComponent<MeshRenderer>(); lr.sharedMaterial = liner; lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            made++;
        }
        Debug.Log("M5 body liner: " + made + " parts");
        return made;
    }

    // BMW M4 F82: the model's dial atlas is the US cluster (mph, deg F). The EU lettering (0-330 km/h, deg C;
    // Bildschirme/bmw_m4_f82-kombi-kmh.png from f82_kombi_kmh.py) has the same layout, so the needles
    // (F82DashboardVisuals, 240 deg for 200 mph = 322 km/h) read 2.5 % high on it, like a real speedometer.
    // -neon-f82-mph keeps the US dials.
    static Texture2D f82Dials; static bool f82DialsTried;
    static Material KmhDials(Material src)
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-f82-mph") >= 0 || !src.HasProperty("baseColorTexture")) return null;
        if (!f82DialsTried)
        {
            f82DialsTried = true;
            string file = System.IO.Path.Combine(Application.streamingAssetsPath, "Fahrzeuginnenraum", "Bildschirme", "bmw_m4_f82-kombi-kmh.png");
            if (System.IO.File.Exists(file))
            {
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, false) { name = "F82 km/h dials", anisoLevel = 8 };
                if (t.LoadImage(System.IO.File.ReadAllBytes(file), true)) f82Dials = t; else Destroy(t);
            }
        }
        if (f82Dials == null) return null;
        var m = new Material(src) { name = "Dash km/h" };
        m.SetTexture("baseColorTexture", f82Dials);
        if (m.HasProperty("emissiveTexture")) m.SetTexture("emissiveTexture", f82Dials);
        return m;
    }

    // BMW M5 F90: the donor cabin's climate display reads 68/72 F -> 20.0/22.0 C (bildschirme/…-klima-celsius.png).
    // The donor cabin arrives later than the car: looked for until its display is found.
    static Texture2D m5Climate; static bool m5ClimateTried; Transform m5ClimateDone;
    void DonorClimate(Transform holder)
    {
        var donor = holder.Find("bmw_m5_f90 donor interior");
        if (donor == null || donor == m5ClimateDone) return;
        foreach (var r in donor.GetComponentsInChildren<MeshRenderer>(true))
        {
            // Two red dial discs behind the centre screen; their lower rims stuck out below it as red arcs.
            if (r.name == "f_bmw_f90_m5_122_2323_0") r.forceRenderingOff = true;
            if (r.name == "f_bmw_f90_m5_115_INT_LEATHER2_0" && r.transform.Find(r.name + " Innenseite") == null) DashLiner(r);
            var mats = r.sharedMaterials; bool changed = false;
            for (int k = 0; k < mats.Length; k++)
            {
                if (mats[k] == null || !mats[k].name.StartsWith("1___Default_001", StringComparison.Ordinal)) continue;
                var f = M5Climate(mats[k]); if (f == null) continue;
                mats[k] = f; changed = true;
            }
            if (changed) { r.sharedMaterials = mats; m5ClimateDone = donor; Debug.Log("Vehicle fixes bmw_m5_f90: Klimaanzeige Celsius (" + r.name + ")"); }
        }
    }
    static Material M5Climate(Material src)
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-m5-fahrenheit") >= 0 || !src.HasProperty("baseColorTexture")) return null;
        var old = src.GetTexture("baseColorTexture");
        if (old == null || old.width != 1024 || old.height != 256 || old == m5Climate) return null;
        if (!m5ClimateTried)
        {
            m5ClimateTried = true;
            string file = System.IO.Path.Combine(Application.streamingAssetsPath, "Fahrzeuginnenraum", "Bildschirme", "bmw_m5_f90-klima-celsius.png");
            if (System.IO.File.Exists(file))
            {
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, false) { name = "M5 climate Celsius", anisoLevel = 8, wrapMode = old.wrapMode };
                if (t.LoadImage(System.IO.File.ReadAllBytes(file), true)) m5Climate = t; else Destroy(t);
            }
        }
        if (m5Climate == null) return null;
        var m = new Material(src) { name = src.name + " Celsius" };
        m.SetTexture("baseColorTexture", m5Climate);
        if (m.HasProperty("emissiveTexture") && m.GetTexture("emissiveTexture") == old) m.SetTexture("emissiveTexture", m5Climate);
        return m;
    }

    // The grey puff after each exhaust flame read as a strange cloud behind the car (all cars).
    // New flame rigs appear when a car pops for the first time, so this is re-checked.
    float nextSmoke;
    void NoFlameSmoke()
    {
        if (Time.unscaledTime < nextSmoke) return;
        nextSmoke = Time.unscaledTime + 1.5f;
        foreach (var p in car.GetComponentsInChildren<ParticleSystem>(false))
            if (p.name == "Flame smoke") p.gameObject.SetActive(false);
    }

    static string Path(Transform t) { string s = t.name; for (var p = t.parent; p != null; p = p.parent) s = p.name + "/" + s; return s; }

    // Dark cast/painted chassis metal, like real suspension seen through a wheel arch.
    static Material Chassis(Material src)
    {
        var m = new Material(src) { name = src.name + " Fahrwerk dunkel" };
        var c = new Color(.045f, .045f, .05f, 1f);
        if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", c);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("metallicFactor")) m.SetFloat("metallicFactor", .35f);
        if (m.HasProperty("roughnessFactor")) m.SetFloat("roughnessFactor", .62f);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", .35f);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", .38f);
        return m;
    }

    static Material RedLens(Material src)
    {
        var m = new Material(src) { name = src.name + " Rotglas" };
        var c = new Color(.42f, .018f, .015f, 1f);
        if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", c);
        if (m.HasProperty("metallicFactor")) m.SetFloat("metallicFactor", .15f);
        if (m.HasProperty("roughnessFactor")) m.SetFloat("roughnessFactor", .12f);
        return m;
    }

    static Material Glass(Material src)
    {
        var m = new Material(src) { name = src.name + " klar" };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(.2f, .24f, .27f, .08f));
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", .9f);
        return m;
    }

    static Material Mirror(Material src)
    {
        var m = new Material(src) { name = src.name + " Spiegel" };
        var c = new Color(.82f, .83f, .85f, 1f);
        if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", c);
        if (m.HasProperty("metallicFactor")) m.SetFloat("metallicFactor", 1f);
        if (m.HasProperty("roughnessFactor")) m.SetFloat("roughnessFactor", .04f);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 1f);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", .96f);
        return m;
    }
}
