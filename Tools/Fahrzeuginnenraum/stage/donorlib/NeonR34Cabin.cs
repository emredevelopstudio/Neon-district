using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Nissan Skyline GT-R R34 cabin like the real car (owner 30.11.2026: "den Innenraum, weil das ist noch zu hoch, das
// Lenkrad, die Beleuchtung muss auch noch richtig optimal sein, so wie der echte GTR R34").
// Reference photos (stock R34 GT-R cockpit, driver's view and cluster at night):
//  - the driver sits low: the windscreen fills the upper half of the view, the roof header is a thin band, the cluster is
//    seen through the upper half of the wheel (our eye sat almost at the headliner: half the view was roof);
//  - wheel: black leather, the round GT-R airbag emblem is a small silver/dark badge, not a white disc;
//  - lights on: the gauges glow warm orange (numerals/faces) with red needles, the switch labels are backlit.
// The cabin itself is the game's SkylineZTuneCabin (donor Z-Tune cabin, live needles by SkylineZTuneDashboard);
// here: eye position, wheel material/badge, instrument and switch illumination.
// Off switch -neon-r34-cabin-off; -neon-r34-cabin-dump logs cabin heights round the eye; -neon-r34-eye x,y,z sets the eye.
[DefaultExecutionOrder(32080)]
public sealed class NeonR34Cabin : MonoBehaviour
{
    public const string Id = NeonR34Lamps.Id;
    static readonly string[] Args = Environment.GetCommandLineArgs();
    static bool Has(string a) => Array.IndexOf(Args, a) >= 0;
    public static readonly bool Off = Has("-neon-r34-cabin-off");
    static readonly bool DumpCabin = Has("-neon-r34-cabin-dump"), TestLights = Has("-neon-r34-lights");
    public static Vector3 Eye = new Vector3(.35f, .29f, -.25f);   // game: (.35, .35, -.22)
    public static Color DialGlow = new Color(1.0f, .66f, .2f), LabelGlow = new Color(1.0f, .5f, .12f);
    public static float DialLevel = .42f, LabelLevel = .9f, DayLevel = .3f, BadgeTone = .58f, BadgeScale = .7f, BadgeNight = .16f;
    public static string Status = "";

    PrototypeCarController car; VillaVehicleSelection selection; NeonVehicleLightingSystem lights; PrototypeFollowCamera follow; NeonCityLighting city;
    static FieldInfo fEye;
    Transform built; float nextTry; int tries, state = -1; bool dumped;
    readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
    readonly List<Renderer> glow = new List<Renderer>();
    Material mDial, mLabel, mBadge;

    void LateUpdate()
    {
        if (Off) return;
        if (car == null) { car = FindAnyObjectByType<PrototypeCarController>(); if (car == null) return; selection = car.GetComponent<VillaVehicleSelection>(); lights = car.GetComponent<NeonVehicleLightingSystem>(); }
        if (selection == null || lights == null) return;
        if (selection.ActiveVehicleId != Id) { if (built != null || owned.Count > 0) Clear(); return; }
        if (NeonR34Body.Active) return;   // new body: own cockpit and driver eye
        SetEye();
        var cabin = car.GetComponentInChildren<SkylineZTuneCabin>();
        if (cabin == null || !cabin.Ready) return;
        if (built != cabin.transform)
        {
            if (owned.Count > 0) Clear();
            if (Time.unscaledTime < nextTry || tries > 20) return;
            nextTry = Time.unscaledTime + 1.5f; tries++;
            try { if (Build(cabin.transform)) built = cabin.transform; } catch (Exception e) { Status = "Fehler: " + e.Message; Debug.LogException(e); built = cabin.transform; }
            return;
        }
        if (DumpCabin && !dumped) { dumped = true; Dump(cabin.transform); }
        Apply();
    }

    void SetEye()
    {
        if (follow == null) follow = FindAnyObjectByType<PrototypeFollowCamera>(); if (follow == null) return;
        fEye ??= typeof(PrototypeFollowCamera).GetField("driverEye", BindingFlags.NonPublic | BindingFlags.Instance); if (fEye == null) return;
        var want = Eye;
        int i = Array.IndexOf(Args, "-neon-r34-eye");
        if (i >= 0 && i + 1 < Args.Length)
        {
            var p = Args[i + 1].Split(','); var ci = System.Globalization.CultureInfo.InvariantCulture;
            if (p.Length == 3 && float.TryParse(p[0], System.Globalization.NumberStyles.Float, ci, out float x) && float.TryParse(p[1], System.Globalization.NumberStyles.Float, ci, out float y) && float.TryParse(p[2], System.Globalization.NumberStyles.Float, ci, out float z)) want = new Vector3(x, y, z);
        }
        if ((Vector3)fEye.GetValue(follow) != want) fEye.SetValue(follow, want);
    }

    void Clear()
    {
        foreach (var o in owned) if (o != null) Destroy(o);
        owned.Clear(); glow.Clear(); built = null; tries = 0; state = -1; mDial = mLabel = null;
    }

    bool Build(Transform root)
    {
        var sb = new System.Text.StringBuilder("R34 Innenraum:");
        // ---- wheel: leather sheen, badge silver and smaller (photo: white disc much too bright)
        var pivot = FindDeep(root, "Original GT-R steering pivot");
        if (pivot != null)
        {
            foreach (var r in pivot.GetComponentsInChildren<Renderer>(true))
            {
                var m = r.sharedMaterial; if (m == null) continue;
                if (r.name == "Original GT-R wheel badge")
                {
                    mBadge = m; r.transform.localScale = Vector3.one * (.085f * BadgeScale);
                    // real wheel: a big padded airbag cover round a small emblem (ours: the emblem filled the whole hub)
                    var pad = Pad(r.transform.parent, r.transform.localPosition, r.transform.localRotation); if (pad != null) sb.Append(" [Pralltopf]");
                }
                else if (m.name == "R34 GT-R black leather")
                {
                    m.SetColor("_BaseColor", new Color(.062f, .058f, .055f, 1f)); if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", .46f);
                }
            }
            var wb = new Bounds(); bool any = false;
            foreach (var r in pivot.GetComponentsInChildren<Renderer>(true)) { if (r.name == "Original GT-R wheel badge") continue; if (!any) { wb = r.bounds; any = true; } else wb.Encapsulate(r.bounds); }
            if (any) sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [Lenkrad Mitte {0} Groesse {1}]", car.transform.InverseTransformPoint(wb.center).ToString("F3"), wb.size.ToString("F3"));
        }
        // ---- instruments and switch labels: glow copies of the cabin faces that map onto the dials / bright labels
        Renderer cab = null;
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) if (r.enabled && r.sharedMaterial != null && r.sharedMaterial.name == "R34 original cabin and live instruments") { cab = r; break; }
        if (cab == null) { Status = "R34 Innenraum: Kabine nicht gefunden"; Debug.Log(Status); return false; }
        var live = cab.sharedMaterial.GetTexture("baseColorTexture");
        var src = Resources.Load<TextAsset>("SkylineZTuneCockpit/donor_interior_atlas");
        var mesh = cab.GetComponent<MeshFilter>().sharedMesh;
        if (live == null || src == null || mesh == null || !mesh.isReadable) { Status = "R34 Innenraum: Atlas fehlt"; Debug.Log(Status); return false; }
        var tmp = new Texture2D(2, 2, TextureFormat.RGBA32, false, false); ImageConversion.LoadImage(tmp, src.bytes, false);
        int W = tmp.width, H = tmp.height; var px = tmp.GetPixels32(); Destroy(tmp);
        // dial faces (pixel centres, Unity bottom origin): tachometer, speedometer, fuel, water temperature
        var dials = new[] { new Vector3(208, 772, 204), new Vector3(212, 354, 204), new Vector3(637, 688, 108), new Vector3(887, 688, 108) };
        bool InDial(Vector2 uv) { float x = uv.x * W, y = uv.y * H; foreach (var d in dials) if ((x - d.x) * (x - d.x) + (y - d.y) * (y - d.y) < d.z * d.z) return true; return false; }
        // label mask: bright, unsaturated print on the dark switch area (outside the dials)
        var mask = new Texture2D(W, H, TextureFormat.RGBA32, true, true) { name = "R34 Schalterbeleuchtung", wrapMode = TextureWrapMode.Repeat }; owned.Add(mask);
        var mp = new Color32[W * H]; var sat = new int[(W + 1) * (H + 1)];
        for (int y = 0; y < H; y++)
        {
            int row = 0;
            for (int x = 0; x < W; x++)
            {
                var c = px[y * W + x]; int lo = Math.Min(c.r, Math.Min(c.g, c.b)), hi = Math.Max(c.r, Math.Max(c.g, c.b));
                bool dial = false; foreach (var d in dials) if ((x - d.x) * (x - d.x) + (y - d.y) * (y - d.y) < d.z * d.z) { dial = true; break; }
                byte v = (byte)(!dial && lo > 150 && hi - lo < 40 ? Mathf.Clamp((lo - 150) * 3, 0, 255) : 0);
                mp[y * W + x] = new Color32(v, v, v, 255); row += v > 0 ? 1 : 0;
                sat[(y + 1) * (W + 1) + x + 1] = sat[y * (W + 1) + x + 1] + row;
            }
        }
        mask.SetPixels32(mp); mask.Apply(true, false);
        int Bright(Vector2 a, Vector2 b, Vector2 c)
        {
            float fx = Mathf.Floor(Mathf.Min(a.x, Mathf.Min(b.x, c.x))); // tiles: shift into 0..1
            float fy = Mathf.Floor(Mathf.Min(a.y, Mathf.Min(b.y, c.y)));
            int x0 = Mathf.Clamp((int)((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - fx) * W), 0, W), x1 = Mathf.Clamp((int)((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - fx) * W) + 1, 0, W);
            int y0 = Mathf.Clamp((int)((Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - fy) * H), 0, H), y1 = Mathf.Clamp((int)((Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - fy) * H) + 1, 0, H);
            return sat[y1 * (W + 1) + x1] - sat[y0 * (W + 1) + x1] - sat[y1 * (W + 1) + x0] + sat[y0 * (W + 1) + x0];
        }
        var v3 = mesh.vertices; var nm = mesh.normals; var uv = mesh.uv;
        if (uv == null || uv.Length != v3.Length) { Status = "R34 Innenraum: keine UVs"; Debug.Log(Status); return false; }
        var dialTris = new List<int>(); var labelTris = new List<int>();
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
            var t = mesh.GetTriangles(s);
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector2 a = uv[t[i]], b = uv[t[i + 1]], c = uv[t[i + 2]];
                Vector2 g = (a + b + c) / 3f; g.x -= Mathf.Floor(g.x); g.y -= Mathf.Floor(g.y);
                if (InDial(g)) { dialTris.Add(t[i]); dialTris.Add(t[i + 1]); dialTris.Add(t[i + 2]); }
                else if ((b - a).sqrMagnitude < .04f && (c - a).sqrMagnitude < .04f && Bright(a, b, c) > 6) { labelTris.Add(t[i]); labelTris.Add(t[i + 1]); labelTris.Add(t[i + 2]); }
            }
        }
        float lift = .0008f / Mathf.Max(cab.transform.lossyScale.x, 1e-4f);
        mDial = Mat("R34 Instrumentenbeleuchtung", live); mLabel = Mat("R34 Schalterbeleuchtung", mask);
        var r1 = Copy(cab.transform, "R34 Instrumente leuchtend", v3, nm, uv, dialTris, lift, mDial); if (r1 != null) glow.Add(r1);
        var r2 = Copy(cab.transform, "R34 Schalter leuchtend", v3, nm, uv, labelTris, lift, mLabel); if (r2 != null) glow.Add(r2);
        sb.Append(" [Instrumente " + dialTris.Count / 3 + " Dr, Schalter " + labelTris.Count / 3 + " Dr]");
        Status = sb.ToString(); Debug.Log(Status);
        return true;
    }

    // domed black leather airbag cover behind the emblem (ellipsoid cap, apex just behind the badge)
    Renderer Pad(Transform parent, Vector3 badgePos, Quaternion badgeRot)
    {
        const int R = 10, S = 40; const float rx = .068f, ry = .056f, hgt = .02f;
        var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
        for (int i = 0; i <= R; i++)
        {
            float q = i / (float)R, z = hgt * (1f - q * q);
            for (int j = 0; j < S; j++)
            {
                float a = j / (float)S * Mathf.PI * 2f; float x = Mathf.Cos(a) * rx * q, y = Mathf.Sin(a) * ry * q;
                v.Add(new Vector3(x, y, z - hgt - .0015f));
                n.Add(new Vector3(2f * hgt * x / (rx * rx), 2f * hgt * y / (ry * ry), 1f).normalized);
                if (i > 0) { int a0 = (i - 1) * S + j, a1 = (i - 1) * S + (j + 1) % S, b0 = i * S + j, b1 = i * S + (j + 1) % S; t.Add(a0); t.Add(b0); t.Add(a1); t.Add(a1); t.Add(b0); t.Add(b1); }
            }
        }
        var mesh = new Mesh { name = "R34 Pralltopf" }; mesh.SetVertices(v); mesh.SetNormals(n); mesh.triangles = t.ToArray(); mesh.RecalculateBounds(); owned.Add(mesh);
        var lit = Shader.Find("Universal Render Pipeline/Lit"); if (lit == null) return null;
        var m = new Material(lit) { name = "R34 Pralltopf Leder" }; m.SetColor("_BaseColor", new Color(.05f, .048f, .046f, 1f)); m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", .38f); if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f); owned.Add(m);
        var go = new GameObject("R34 Pralltopf"); go.transform.SetParent(parent, false); go.transform.localPosition = badgePos; go.transform.localRotation = badgeRot; owned.Add(go);
        go.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return mr;
    }
    static Transform FindDeep(Transform t, string name) { if (t.name == name) return t; foreach (Transform c in t) { var f = FindDeep(c, name); if (f != null) return f; } return null; }
    Renderer Copy(Transform parent, string name, Vector3[] v, Vector3[] n, Vector2[] uv, List<int> tris, float lift, Material mat)
    {
        if (tris.Count == 0) return null;
        var map = new Dictionary<int, int>(); var vv = new List<Vector3>(); var uu = new List<Vector2>(); var tt = new int[tris.Count];
        for (int i = 0; i < tris.Count; i++)
        {
            int k = tris[i];
            if (!map.TryGetValue(k, out int j)) { j = vv.Count; map[k] = j; vv.Add(v[k] + (n != null && n.Length == v.Length ? n[k] * lift : Vector3.zero)); uu.Add(uv[k]); }
            tt[i] = j;
        }
        var mesh = new Mesh { name = name, indexFormat = vv.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
        mesh.SetVertices(vv); mesh.SetUVs(0, uu); mesh.triangles = tt; mesh.RecalculateBounds(); owned.Add(mesh);
        var go = new GameObject(name); go.transform.SetParent(parent, false); owned.Add(go);
        go.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; mr.enabled = false;
        return mr;
    }
    Material Mat(string name, Texture tex)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
        m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 2); m.SetFloat("_SrcBlend", 1); m.SetFloat("_DstBlend", 1); m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", 0);
        if (m.HasProperty("_SrcBlendAlpha")) { m.SetFloat("_SrcBlendAlpha", 1); m.SetFloat("_DstBlendAlpha", 1); }
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 3100;
        m.SetTexture("_BaseMap", tex); m.mainTexture = tex; m.SetColor("_BaseColor", Color.black); owned.Add(m); return m;
    }

    void Apply()
    {
        if (city == null) city = FindAnyObjectByType<NeonCityLighting>();
        bool night = city == null || city.IsNight, on = lights.PositionLightsOn || lights.FrontLightsOn || TestLights;
        int st = (on ? 1 : 0) | (night ? 2 : 0);
        if (st != state)
        {
            state = st; float g = night ? 1f : DayLevel;
            if (mDial != null) mDial.SetColor("_BaseColor", DialGlow * (DialLevel * g));
            if (mLabel != null) mLabel.SetColor("_BaseColor", LabelGlow * (LabelLevel * g));
            // the emblem is unlit (always full bright): dim it at night, a white disc glared in the dark cabin
            float b = BadgeTone * (night ? BadgeNight : 1f); if (mBadge != null && mBadge.HasProperty("_BaseColor")) mBadge.SetColor("_BaseColor", new Color(b, b, b * 1.02f, 1f));
        }
        foreach (var r in glow) if (r != null && r.enabled != on) r.enabled = on;
    }

    // heights of everything round the driver's eye column (roof liner above, seat below), wheel and dash in front
    void Dump(Transform root)
    {
        var sb = new System.Text.StringBuilder("R34 Innenraum Hoehen um das Auge " + Eye.ToString("F3") + ":");
        var hits = new List<(float y, string n)>(); var front = new List<(float z, float y, string n)>();
        foreach (var r in car.GetComponentsInChildren<MeshRenderer>(false))
        {
            if (!r.enabled || owned.Contains(r.gameObject)) continue;
            var mf = r.GetComponent<MeshFilter>(); var m = mf != null ? mf.sharedMesh : null; if (m == null || !m.isReadable) continue;
            var M = car.transform.worldToLocalMatrix * r.transform.localToWorldMatrix; var vs = m.vertices;
            for (int i = 0; i < vs.Length; i++)
            {
                var p = M.MultiplyPoint3x4(vs[i]);
                if (Mathf.Abs(p.x - Eye.x) < .05f && Mathf.Abs(p.z - Eye.z) < .05f) hits.Add((p.y, r.name));
                if (Mathf.Abs(p.x - Eye.x) < .03f && p.z > Eye.z + .2f && p.z < Eye.z + 1.2f) front.Add((p.z, p.y, r.name));
            }
        }
        hits.Sort((a, b) => b.y.CompareTo(a.y)); float last = 99f;
        foreach (var h in hits) if (last - h.y > .02f) { sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [{0:F3} {1}]", h.y, h.n); last = h.y; }
        // highest point in front per 10 cm (dash top / cowl line seen from the eye)
        sb.Append(" | vorn hoechster Punkt je 10 cm:");
        for (float z = Eye.z + .2f; z < Eye.z + 1.2f; z += .1f)
        {
            float top = float.MinValue; string who = "";
            foreach (var f in front) if (f.z >= z && f.z < z + .1f && f.y > top && f.y < Eye.y + .25f) { top = f.y; who = f.n; }
            if (top > float.MinValue) sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [z {0:F2}: {1:F3} {2}]", z, top, who);
        }
        Debug.Log(sb.ToString());
    }
}
