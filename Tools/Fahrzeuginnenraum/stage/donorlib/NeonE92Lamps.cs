using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// BMW M3 GTS (E92, id "bmw") tail lamps, built like the E46 (owner 28.11.2026: "beim BMW M3 GTS die Rückleuchten komplett
// so wie beim E46"). Reference photos of the real LCI lamp (E92 M3, Euro):
//  - tail light: two bright L-shaped light bars per side, running from the inner end of the trunk lamp across the outer
//    lamp, the upper one curving up at the outer end; orange-yellow core, red glow round it; the rest of the lamp dark red;
//  - turn signal: the UPPER field of the outer lamp is a grid of amber LED points (two rows);
//  - brake light: the LED rows between and below the bars light bright red.
// The model ("light_R" refractor) has exactly these three fields per outer lamp; the bars are the ridges between them.
// The game (E92GtsLightVisuals) only tints housing and refractor faintly red and lights the third brake lamp; its own
// rear indicator lens/glow is switched off here, its tail tint kept low. Off switch -neon-e92-lamps-off,
// test flags -neon-e92-lights / -neon-e92-brake / -neon-e92-blink.
[DefaultExecutionOrder(32060)]
public sealed class NeonE92Lamps : MonoBehaviour
{
    public const string Id = "bmw";
    static readonly string[] Args = Environment.GetCommandLineArgs();
    public static readonly bool Off = Array.IndexOf(Args, "-neon-e92-lamps-off") >= 0;
    static readonly bool TestLights = Array.IndexOf(Args, "-neon-e92-lights") >= 0, TestBrake = Array.IndexOf(Args, "-neon-e92-brake") >= 0, TestBlink = Array.IndexOf(Args, "-neon-e92-blink") >= 0;
    // Round 2 (owner 29.11.: "noch schoener und realistischer, E92 M3 als Referenz"; photos of BMW Black Line LCI and OEM LCI
    // lamps on an M3): the bars are THICK light guides - a wide red-orange glowing body with a brighter orange-yellow core,
    // not thin lines; the L corner is a round bend (the ribbon folded into a bright star there); the lens around reads dark
    // red at night, not black. Three bar layers (core / body / halo), rounded curl, faint red glow of the lens itself.
    public static float BarBody = 3.0f, BarBodyW = .0095f, LensTail = .24f, LensBrake = .48f, CurlR = .014f;
    // Owner 29.11.: "nutz die Rueckleuchten von einem HELLEN M3 E92, nicht dunkel" - the reference is the normal red LCI lamp
    // (not BMW Black Line): a clear bright-red lens over light housings; by day it reads solid red, at night the whole lamp
    // glows red round the bars. The game's lens copy (E92GtsLightVisuals, URP/Lit transparent .4/.008/.006 alpha .16) let the
    // dark housing through -> lens tint LensColor, glow LensTail/LensBrake.
    // Owner 03.12.2026: "die Rueckleuchten sind nicht durchsichtig sondern komplett rot". The lens at alpha .46 was a lit,
    // milky red layer that covered the whole optic. Real LCI lamp: clear red glass over silver reflectors - it reads bright
    // red BECAUSE the chrome behind it shines through the red glass. Now three parts (photos e92-innen, variant i1):
    //  - lens: mostly clear and glossy (alpha .14, smoothness .93), only a little red of its own;
    //  - red filter: the same lens faces again with a multiply material (URP/Unlit, Blend DstColor Zero) that tints
    //    everything behind the glass red - it also turns the see-through gaps of the model (grass behind) dark red;
    //  - interior: housing and refractor copies of this car get a light, half-metallic base so they read as silver
    //    reflectors through the filter (emission and the lit look are unchanged).
    public static Color LensColor = new Color(.45f, .02f, .015f, .14f);
    public static float LensSmoothness = .93f;
    public static Color FilterColor = new Color(1f, .30f, .27f, 1f), InteriorColor = new Color(1f, .85f, .80f, 1f);
    public static float InteriorMetallic = .5f, InteriorRoughness = .35f;
    Material mFilter;
    readonly Dictionary<Renderer, Material[]> coverOrig = new Dictionary<Renderer, Material[]>();
    readonly Dictionary<Material, float> lensSmoothOrig = new Dictionary<Material, float>();
    readonly Dictionary<Material, Vector3> interiorOrig = new Dictionary<Material, Vector3>();   // metallic, roughness, -
    readonly Dictionary<Material, Color> interiorBase = new Dictionary<Material, Color>();
    readonly List<Material> lensMats = new List<Material>(); readonly Dictionary<Material, Color> lensOrig = new Dictionary<Material, Color>();
    Material Filter()
    {
        if (mFilter != null) return mFilter;
        var shader = Shader.Find("Universal Render Pipeline/Unlit"); if (shader == null) return null;
        mFilter = new Material(shader) { name = "E92 Rueckleuchte Rotfilter" };
        mFilter.SetFloat("_Surface", 1); mFilter.SetFloat("_Blend", 3);
        mFilter.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.DstColor); mFilter.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
        if (mFilter.HasProperty("_SrcBlendAlpha")) { mFilter.SetFloat("_SrcBlendAlpha", 0); mFilter.SetFloat("_DstBlendAlpha", 1); }
        mFilter.SetFloat("_ZWrite", 0); mFilter.SetFloat("_Cull", 2);
        mFilter.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mFilter.SetOverrideTag("RenderType", "Transparent");
        mFilter.renderQueue = 2995;   // after the LED cups (2990), before the glossy lens (3000) and the additive glows (3100)
        mFilter.SetColor("_BaseColor", FilterColor); owned.Add(mFilter); return mFilter;
    }
    void Interior(Renderer r)
    {
        if (r == null) return;
        foreach (var m in r.sharedMaterials)
        {
            if (m == null || !m.HasProperty("baseColorFactor") || interiorBase.ContainsKey(m)) continue;
            interiorBase[m] = m.GetColor("baseColorFactor");
            interiorOrig[m] = new Vector3(m.HasProperty("metallicFactor") ? m.GetFloat("metallicFactor") : -1f, m.HasProperty("roughnessFactor") ? m.GetFloat("roughnessFactor") : -1f, 0f);
            m.SetColor("baseColorFactor", InteriorColor);
            if (m.HasProperty("metallicFactor")) m.SetFloat("metallicFactor", InteriorMetallic);
            if (m.HasProperty("roughnessFactor")) m.SetFloat("roughnessFactor", InteriorRoughness);
        }
    }
    public static float BarCore = 3.0f, BarHalo = 1.35f, BarW = .0045f, BarHaloW = .024f, DotBrake = 3.4f, DotAmber = 2.7f, DotR = .0068f, DotHaloR = .016f, BarInset = .006f, FieldTail = .14f, FieldBrake = .32f;
    public static string Status = "";

    PrototypeCarController car; VillaVehicleSelection selection; NeonVehicleLightingSystem lights;
    Transform built; float nextTry; int tries;
    readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
    readonly List<Renderer> bars = new List<Renderer>(), brakeDots = new List<Renderer>(), blinkL = new List<Renderer>(), blinkR = new List<Renderer>();
    // photo e92-neu: the game lights the refractor fields (= the LED rows between/below the bars) and the housing red at
    // .28 with the tail light - they read as thick red bars and hid the real bars. Real lamp: only the bars burn, the
    // LED rows stay dark red until braking. Their tail emission is held low here (every frame, after the game).
    readonly List<Material> fieldMats = new List<Material>(); readonly List<Renderer> fieldParts = new List<Renderer>();
    // diagnosis e92-dump: the bright red "bars" are NeonLampLensDetail's "... LCI light bars" overlays (red light-guide
    // profile over the refractor fields C2/C3 and two trunk strips). The real bars continue from the trunk lamp into the
    // outer lamp at the height of the RIDGES (model render straight from behind) and the upper one sits right under the
    // LED field - so the fields are the LED rows. The overlays are hidden while these lamps run (reverse light stays).
    readonly List<Renderer> gameBars = new List<Renderer>(); float nextBarScan;
    // Ruckler 13.12.2026: the bar scan read every renderer name each 2 s and the rig loop every rig child name each
    // frame (garbage for the GC: a 35-95 ms collection every ~12 s). Names are read once per renderer now.
    readonly List<MeshRenderer> barScan = new List<MeshRenderer>(1024); readonly HashSet<MeshRenderer> barSeen = new HashSet<MeshRenderer>();
    // photos e92-fin-tag: by day the LED points vanished against the sunlit lens (additive 2.7). LED lamps are as
    // bright by day as at night, the eye adapts: by day the points get DayGain, at night the night level stays
    // (higher levels bloom yellow). Also: the game's rear "brake" lens (rig) outlined the upper field in red while
    // braking - the real LCI brakes with the LED rows only -> hidden.
    public static float DayGain = 2.6f, DayGainAmber = 1.7f;
    // Owner 30.11.: "die LED noch nicht umgesetzt". Real LCI lamp (bright series lamp photos): the LEDs sit in round chrome
    // reflector cups that are visible behind the red lens at all times (two rows in the indicator field, one row between
    // and one below the bars); a lit LED shows a bright chip in the middle and its glowing cup ring, not a soft blob.
    public static float CupR = .0058f;
    readonly List<Renderer> cupParts = new List<Renderer>(); static Texture2D cupTex, ledTex;
    static Texture2D CupTex()
    {
        if (cupTex != null) return cupTex;
        const int N = 64; cupTex = new Texture2D(N, N, TextureFormat.RGBA32, true, false) { name = "E92 LED-Toepfchen", wrapMode = TextureWrapMode.Clamp };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float r = new Vector2((x + .5f) / N * 2f - 1f, (y + .5f) / N * 2f - 1f).magnitude;
            Color c;
            if (r > .97f) c = new Color(0f, 0f, 0f, 0f);
            else if (r > .60f) { float t = (r - .60f) / .37f; float sh = .55f + .45f * Mathf.Sin(t * Mathf.PI); c = new Color(.62f * sh, .20f * sh, .19f * sh, .72f * Mathf.Clamp01((.97f - r) / .05f)); }   // chrome rim seen through red glass
            else if (r > .16f) { float t = (r - .16f) / .44f; c = new Color(.10f + .20f * t, .025f + .05f * t, .025f + .05f * t, .80f); }          // reflector floor, darker to the middle
            else c = new Color(.48f, .30f, .27f, .95f);                                                                                          // LED chip
            px[y * N + x] = c;
        }
        cupTex.SetPixels(px); cupTex.Apply(true, false); return cupTex;
    }
    static Texture2D LedTex()
    {
        if (ledTex != null) return ledTex;
        const int N = 64; ledTex = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "E92 LED leuchtend", wrapMode = TextureWrapMode.Clamp };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float r = new Vector2((x + .5f) / N * 2f - 1f, (y + .5f) / N * 2f - 1f).magnitude;
            float a = (Mathf.Exp(-r * r / .012f) + .55f * Mathf.Exp(-(r - .62f) * (r - .62f) / .010f) + .18f * Mathf.Exp(-r * r / .25f)) * Mathf.Clamp01((1f - r) / .12f);
            px[y * N + x] = new Color(a, a, a, 1f);
        }
        ledTex.SetPixels(px); ledTex.Apply(true, true); return ledTex;
    }
    Material mBrake, mBrakeHalo, mAmber, mAmberHalo, mLens, mLensTrunk; int dayState = -1; NeonCityLighting city; readonly List<Renderer> lensGlow = new List<Renderer>(); int lensState = -1; static Texture2D whiteTex;
    static Texture2D WhiteTex()
    {
        if (whiteTex != null) return whiteTex;
        whiteTex = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = "E92 weiss" }; var px = new Color[16]; for (int i = 0; i < 16; i++) px[i] = Color.white;
        whiteTex.SetPixels(px); whiteTex.Apply(false, true); return whiteTex;
    }
    void LedLevels()
    {
        if (city == null) city = FindAnyObjectByType<NeonCityLighting>();
        int night = city == null || city.IsNight ? 1 : 0; if (night == dayState || mAmber == null) return; dayState = night;
        float g = night == 1 ? 1f : DayGain;
        mBrake.SetColor("_BaseColor", new Color(DotBrake * g, DotBrake * .10f * g, DotBrake * .05f * g, 1f)); mBrakeHalo.SetColor("_BaseColor", new Color(.9f * g, .02f * g, .01f * g, 1f));
        float ga = night == 1 ? 1f : DayGainAmber, gr = night == 1 ? .42f : .36f;
        mAmber.SetColor("_BaseColor", new Color(DotAmber * ga, DotAmber * gr * ga, DotAmber * .03f * ga, 1f)); mAmberHalo.SetColor("_BaseColor", new Color(.75f * ga, .26f * ga, 0f, 1f));
    }
    // photo e92-neu2: still bright red - NeonLampLensDetail (order 31500) sets one tail/brake level per red material
    // through property blocks PER MATERIAL INDEX (as on the E46); cleared here every frame.
    static Texture2D barTex, dotTex;

    void LateUpdate()
    {
        if (Off) return;
        if (car == null) { car = FindAnyObjectByType<PrototypeCarController>(); if (car == null) return; selection = car.GetComponent<VillaVehicleSelection>(); lights = car.GetComponent<NeonVehicleLightingSystem>(); }
        if (selection == null || lights == null) return;
        if (selection.ActiveVehicleId != Id) { if (built != null || owned.Count > 0) Clear(); return; }
        var holder = Holder();
        if (holder == null) return;
        if (built != holder)
        {
            if (owned.Count > 0) Clear();
            if (Time.unscaledTime < nextTry || tries > 20) return;
            nextTry = Time.unscaledTime + 1.5f; tries++;
            try { if (Build(holder)) built = holder; } catch (Exception e) { Status = "Fehler: " + e.Message; Debug.LogException(e); built = holder; }
            return;
        }
        Apply();
    }

    // the GTS visual root: the object that carries E92GtsLightVisuals (the game's own split of the lamp meshes)
    Transform Holder()
    {
        var v = car.GetComponentInChildren<E92GtsLightVisuals>();
        return v != null && v.Ready && v.RearDetailReady ? v.transform : null;
    }

    void HideRigBrake(Transform t)
    {
        var rr = t != null ? t.GetComponent<Renderer>() : null;
        if (rr != null && !rr.forceRenderingOff) { rr.forceRenderingOff = true; gameBars.Add(rr); }
    }

    void Clear()
    {
        barSeen.Clear();
        foreach (var kv in emOrig) if (kv.Key != null && kv.Value >= 0f) kv.Key.EmitterScale = kv.Value;
        emOrig.Clear(); emLogged = false;
        foreach (var o in owned) if (o != null) Destroy(o);
        foreach (var r in gameBars) if (r != null) r.forceRenderingOff = false;
        gameBars.Clear();
        lensGlow.Clear(); lensState = -1;
        foreach (var kv in lensOrig) if (kv.Key != null) kv.Key.SetColor("_BaseColor", kv.Value);
        lensOrig.Clear(); lensMats.Clear();
        foreach (var kv in lensSmoothOrig) if (kv.Key != null) kv.Key.SetFloat("_Smoothness", kv.Value);
        lensSmoothOrig.Clear();
        foreach (var kv in coverOrig) if (kv.Key != null) kv.Key.sharedMaterials = kv.Value;
        coverOrig.Clear(); mFilter = null;   // destroyed with owned
        foreach (var kv in interiorBase)
        {
            if (kv.Key == null) continue;
            kv.Key.SetColor("baseColorFactor", kv.Value);
            var o = interiorOrig[kv.Key];
            if (o.x >= 0f) kv.Key.SetFloat("metallicFactor", o.x);
            if (o.y >= 0f) kv.Key.SetFloat("roughnessFactor", o.y);
        }
        interiorBase.Clear(); interiorOrig.Clear();
        mLensTrunk = null;
        cupParts.Clear();
        owned.Clear(); fieldMats.Clear(); fieldParts.Clear(); signalsKilled = false; bars.Clear(); brakeDots.Clear(); blinkL.Clear(); blinkR.Clear(); built = null; tries = 0;
    }

    sealed class Tri { public Vector3 a, b, c; public Vector3 G => (a + b + c) / 3f; }
    List<Tri> Tris(Renderer r)
    {
        var res = new List<Tri>(); var mf = r.GetComponent<MeshFilter>(); var m = mf != null ? mf.sharedMesh : null;
        if (m == null || !m.isReadable) return res;
        var M = car.transform.worldToLocalMatrix * r.transform.localToWorldMatrix; var v = m.vertices; var t = m.triangles;
        for (int i = 0; i + 2 < t.Length; i += 3) res.Add(new Tri { a = M.MultiplyPoint3x4(v[t[i]]), b = M.MultiplyPoint3x4(v[t[i + 1]]), c = M.MultiplyPoint3x4(v[t[i + 2]]) });
        return res;
    }
    // ray along +z (from behind into the lamp) at (x, y): nearest hit z, or NaN
    static float RayZ(List<Tri> tris, float x, float y)
    {
        float best = float.NaN; Vector3 o = new Vector3(x, y, -10f), d = Vector3.forward;
        foreach (var q in tris)
        {
            Vector3 e1 = q.b - q.a, e2 = q.c - q.a, p = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-12f) continue;
            float inv = 1f / det; Vector3 tv = o - q.a; float u = Vector3.Dot(tv, p) * inv; if (u < 0f || u > 1f) continue;
            Vector3 qv = Vector3.Cross(tv, e1); float w = Vector3.Dot(d, qv) * inv; if (w < 0f || u + w > 1f) continue;
            float t = Vector3.Dot(e2, qv) * inv; float z = o.z + t;
            if (t > 0f && (float.IsNaN(best) || z < best)) best = z;
        }
        return best;
    }

    bool Build(Transform h)
    {
        Renderer[] refr = new Renderer[2], clus = new Renderer[2], cover = new Renderer[2];
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
        {
            string n = r.name;
            int k = n.EndsWith(" GTS refracted 0", StringComparison.Ordinal) ? 0 : n.EndsWith(" GTS refracted 1", StringComparison.Ordinal) ? 1 : -1;
            if (k >= 0) { refr[k] = r; continue; }
            k = n.EndsWith(" GTS cluster 0", StringComparison.Ordinal) ? 0 : n.EndsWith(" GTS cluster 1", StringComparison.Ordinal) ? 1 : -1;
            if (k >= 0) { clus[k] = r; continue; }
            if (n == "GTS original left tail") cover[0] = r; else if (n == "GTS original right tail") cover[1] = r;
        }
        for (int k = 0; k < 2; k++) if (refr[k] == null || clus[k] == null || cover[k] == null) { Status = "Leuchtenteile fehlen"; return false; }
        for (int k = 0; k < 2; k++)
        {
            var lm = cover[k].sharedMaterial;
            if (lm != null && lm.HasProperty("_BaseColor") && !lensOrig.ContainsKey(lm)) { lensOrig[lm] = lm.GetColor("_BaseColor"); lm.SetColor("_BaseColor", LensColor); lensMats.Add(lm); }
            if (lm != null && lm.HasProperty("_Smoothness") && !lensSmoothOrig.ContainsKey(lm)) { lensSmoothOrig[lm] = lm.GetFloat("_Smoothness"); lm.SetFloat("_Smoothness", LensSmoothness); }
            // red filter: second material on the lens renderer (one submesh -> drawn again with the filter)
            var filter = Filter();
            if (lm != null && filter != null && !coverOrig.ContainsKey(cover[k])) { coverOrig[cover[k]] = cover[k].sharedMaterials; cover[k].sharedMaterials = new[] { lm, filter }; }
            Interior(refr[k]); Interior(clus[k]);
        }
        for (int k = 0; k < 2; k++) foreach (var r in new[] { refr[k], clus[k] }) { fieldParts.Add(r); if (r.sharedMaterial != null && r.sharedMaterial.HasProperty("emissiveFactor") && !fieldMats.Contains(r.sharedMaterial)) fieldMats.Add(r.sharedMaterial); }
        var sb = new System.Text.StringBuilder("E92 Rueckleuchten:");
        Material mBar = Mat("E92 Leuchtbalken", BarTex(), new Color(BarCore, BarCore * .55f, BarCore * .18f, 1f));
        Material mBody = Mat("E92 Leuchtbalken Koerper", BarTex(), new Color(BarBody, BarBody * .26f, BarBody * .06f, 1f));
        Material mLens = this.mLens = Mat("E92 Rueckleuchte Glas", WhiteTex(), Color.black);
        Material mBarHalo = Mat("E92 Leuchtbalken Schein", BarTex(), new Color(BarHalo, BarHalo * .05f, BarHalo * .02f, 1f));
        Material mBrake = this.mBrake = Mat("E92 Brems-LED", LedTex(), Color.black), mBrakeHalo = this.mBrakeHalo = Mat("E92 Brems-LED Schein", DotTex(), Color.black);
        Material mAmber = this.mAmber = Mat("E92 Blinker-LED", LedTex(), Color.black), mAmberHalo = this.mAmberHalo = Mat("E92 Blinker-LED Schein", DotTex(), Color.black);
        // LED cups (always visible, lit by the scene, behind the red lens): clone of the game's serialized transparent lens
        // material (its URP/Lit transparent variant is in the build), queue just below the lens so the lens tints them
        Material mCup = null; var lensTemplate = Resources.Load<Material>("E92GtsLampLens");
        if (lensTemplate != null)
        {
            mCup = new Material(lensTemplate) { name = "E92 LED-Toepfchen" }; owned.Add(mCup);
            mCup.SetTexture("_BaseMap", CupTex()); mCup.mainTexture = CupTex(); mCup.SetColor("_BaseColor", Color.white);
            if (mCup.HasProperty("_Smoothness")) mCup.SetFloat("_Smoothness", .84f); if (mCup.HasProperty("_Metallic")) mCup.SetFloat("_Metallic", .35f);
            if (mCup.HasProperty("_Cull")) mCup.SetFloat("_Cull", 0f); mCup.renderQueue = 2990;
        }
        dayState = -1;
        for (int k = 0; k < 2; k++)
        {
            var rt = Tris(refr[k]); var ct = Tris(clus[k]); var vt = Tris(cover[k]);
            if (rt.Count < 6) { sb.Append(" [Seite " + k + ": Reflektor " + rt.Count + "]"); continue; }
            float sg = Mathf.Sign(rt[0].G.x); bool left = sg < 0f;   // Unity car space: x < 0 = car's left
            // chambers: cluster the refractor faces by height (gaps of > 6 mm between fields)
            rt.Sort((p, q) => q.G.y.CompareTo(p.G.y));
            var ch = new List<List<Tri>>();
            foreach (var q in rt)
            {
                float lo = Mathf.Min(q.a.y, Mathf.Min(q.b.y, q.c.y)), hi = Mathf.Max(q.a.y, Mathf.Max(q.b.y, q.c.y));
                List<Tri> into = null;
                foreach (var g in ch) { float glo = float.MaxValue, ghi = float.MinValue; foreach (var p in g) { glo = Mathf.Min(glo, Mathf.Min(p.a.y, Mathf.Min(p.b.y, p.c.y))); ghi = Mathf.Max(ghi, Mathf.Max(p.a.y, Mathf.Max(p.b.y, p.c.y))); } if (lo <= ghi + .004f && hi >= glo - .004f) { into = g; break; } }
                if (into == null) ch.Add(into = new List<Tri>()); into.Add(q);
            }
            if (ch.Count < 3) { sb.Append(" [Seite " + k + ": " + ch.Count + " Felder]"); continue; }
            ch.Sort((p, q) => Top(q).CompareTo(Top(p)));
            var C1 = ch[0]; var C2 = ch[1]; var C3 = ch[2];
            // bars between the fields: centre line from the field edges, straight fit over the outer lamp, extended into
            // the trunk lamp; depth from the lens (ray), a little inside it; gap where the ray finds no lens (seam)
            float outerX = Mathf.Max(MaxAbsX(C1), Mathf.Max(MaxAbsX(C2), MaxAbsX(C3)));
            float innerX = float.MaxValue; foreach (var q in ct) { var g = q.G; if (g.y > Bottom(C3) - .01f && g.y < Top(C1) + .01f) innerX = Mathf.Min(innerX, Mathf.Abs(g.x)); }
            innerX += .012f;
            var bar1 = BarLine(C1, C2, sg, innerX, outerX - .006f, vt); var bar2 = BarLine(C2, C3, sg, innerX, outerX - .008f, vt);
            // L: the upper bar runs up the outer edge of the indicator field, the lower one a little up the brake field
            Curl(bar1, C1, sg, .66f, vt); Curl(bar2, C2, sg, .8f, vt);
            int nb = 0;
            foreach (var line in new[] { bar1, bar2 })
                foreach (var seg in Split(line))
                {
                    if (DumpParts)
                    {
                        var dl = new System.Text.StringBuilder("E92 Balkenstueck " + (left ? "links" : "rechts") + " " + seg.Count + " Punkte:");
                        foreach (var p in seg) dl.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " ({0:F3},{1:F3},{2:F3})", p.x, p.y, p.z);
                        Debug.Log(dl.ToString());
                    }
                    var r1 = Ribbon(h, "E92 Leuchtbalken", seg, BarW, mBar); var r2 = Ribbon(h, "E92 Leuchtbalken Schein", seg, BarHaloW, mBarHalo);
                    var r3 = Ribbon(h, "E92 Leuchtbalken Koerper", seg, BarBodyW, mBody);
                    if (r1 != null) bars.Add(r1); if (r2 != null) bars.Add(r2); if (r3 != null) bars.Add(r3); nb++;
                }
            // LED points: indicator grid (2 rows) in the upper field, one brake row in each lower field
            var amber = Grid(C1, 2, .0125f, .12f); var brake = Grid(C2, 1, .013f, .08f); brake.AddRange(Grid(C3, 1, .013f, .08f));
            var a1 = Dots(h, "E92 Blinker-LED", amber, DotR, mAmber); var a2 = Dots(h, "E92 Blinker-LED Schein", amber, DotHaloR, mAmberHalo);
            foreach (var r in new[] { a1, a2 }) if (r != null) (left ? blinkL : blinkR).Add(r);
            // the red lens itself glows faintly (light scattered in the lamp): copy of the cover faces, 1 mm outside
            float seam = Mathf.Min(MinAbsX(C1), Mathf.Min(MinAbsX(C2), MinAbsX(C3))) - .012f;
            for (int part = 0; part < 2; part++)
            {
                var sel = new List<Tri>(); foreach (var q in vt) if ((Mathf.Abs(q.G.x) > seam) == (part == 0)) sel.Add(q);
                if (sel.Count == 0) continue;
                var lv = new Vector3[sel.Count * 3]; var luv = new Vector2[lv.Length]; var lt = new int[lv.Length];
                for (int i = 0; i < sel.Count; i++) { lv[3 * i] = sel[i].a; lv[3 * i + 1] = sel[i].b; lv[3 * i + 2] = sel[i].c; }
                for (int i = 0; i < lv.Length; i++) { lv[i].z -= .001f; luv[i] = new Vector2(.5f, .5f); lt[i] = i; }
                var lr = Make(h, part == 0 ? "E92 Rueckleuchte Glas aussen" : "E92 Rueckleuchte Glas Klappe", lv, luv, lt, part == 0 ? mLens : (mLensTrunk ?? (mLensTrunk = Mat("E92 Rueckleuchte Glas Klappe", WhiteTex(), Color.black))));
                if (lr != null) lensGlow.Add(lr);
            }
            if (mCup != null)
            {
                var cups = new List<Vector4>(amber); cups.AddRange(brake);
                for (int i = 0; i < cups.Count; i++) { var q = cups[i]; q.z += .0035f; cups[i] = q; }   // on the field, behind the lit chip
                var cr = Dots(h, "E92 LED-Toepfchen", cups, CupR, mCup) as MeshRenderer;
                if (cr != null)
                {
                    var cm = cr.GetComponent<MeshFilter>().sharedMesh; var nrm = new Vector3[cm.vertexCount];
                    for (int i = 0; i < nrm.Length; i++) nrm[i] = Vector3.back; cm.normals = nrm; cm.RecalculateTangents();
                    cr.enabled = true; cupParts.Add(cr);
                }
            }
            var b1 = Dots(h, "E92 Brems-LED", brake, DotR, mBrake); var b2 = Dots(h, "E92 Brems-LED Schein", brake, DotHaloR * 1.3f, mBrakeHalo);
            if (b1 != null) brakeDots.Add(b1); if (b2 != null) brakeDots.Add(b2);
            sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [{0}: Felder {1:F3}/{2:F3}/{3:F3}, Balken {4} Stuecke x {5:F3}..{6:F3}, Blinker {7} LED, Bremse {8} LED]",
                left ? "links" : "rechts", Top(C1), Top(C2), Top(C3), nb, innerX, outerX, amber.Count, brake.Count);
        }
        Status = sb.ToString(); Debug.Log(Status);
        return bars.Count > 0;
    }

    static float Top(List<Tri> g) { float m = float.MinValue; foreach (var q in g) m = Mathf.Max(m, Mathf.Max(q.a.y, Mathf.Max(q.b.y, q.c.y))); return m; }
    static float Bottom(List<Tri> g) { float m = float.MaxValue; foreach (var q in g) m = Mathf.Min(m, Mathf.Min(q.a.y, Mathf.Min(q.b.y, q.c.y))); return m; }
    static float MaxAbsX(List<Tri> g) { float m = 0f; foreach (var q in g) m = Mathf.Max(m, Mathf.Max(Mathf.Abs(q.a.x), Mathf.Max(Mathf.Abs(q.b.x), Mathf.Abs(q.c.x)))); return m; }
    static float MinAbsX(List<Tri> g) { float m = float.MaxValue; foreach (var q in g) m = Mathf.Min(m, Mathf.Min(Mathf.Abs(q.a.x), Mathf.Min(Mathf.Abs(q.b.x), Mathf.Abs(q.c.x)))); return m; }
    // y of a field's lower (or upper) edge near |x| = ax: extreme vertex y among the field's points within 1.5 cm in x
    static float EdgeY(List<Tri> g, float ax, bool lower)
    {
        float best = float.NaN, span = .015f;
        for (int pass = 0; pass < 3 && float.IsNaN(best); pass++, span *= 2.5f)
            foreach (var q in g) foreach (var p in new[] { q.a, q.b, q.c })
            {
                if (Mathf.Abs(Mathf.Abs(p.x) - ax) > span) continue;
                if (float.IsNaN(best) || (lower ? p.y < best : p.y > best)) best = p.y;
            }
        return best;
    }
    List<Vector3> BarLine(List<Tri> above, List<Tri> below, float sg, float innerX, float outerX, List<Tri> lens)
    {
        // centre between the fields over the outer lamp (1 cm steps), straight fit, then sampled from innerX to outerX
        float x0 = Mathf.Max(MinAbsX(above), MinAbsX(below)) + .005f;
        double n = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
        for (float ax = x0; ax <= outerX; ax += .01f)
        {
            float yA = EdgeY(above, ax, true), yB = EdgeY(below, ax, false); if (float.IsNaN(yA) || float.IsNaN(yB)) continue;
            float y = (yA + yB) * .5f; n++; sx += ax; sy += y; sxx += ax * ax; sxy += ax * y;
        }
        float b = n > 1 ? (float)((n * sxy - sx * sy) / Math.Max(1e-9, n * sxx - sx * sx)) : 0f, a = n > 0 ? (float)((sy - b * sx) / n) : (Bottom(above) + Top(below)) * .5f;
        b = Mathf.Clamp(b, -.15f, .15f);
        var line = new List<Vector3>();
        for (float ax = innerX; ax <= outerX + 1e-4f; ax += .005f)
        {
            float y = a + b * ax, z = RayZ(lens, sg * ax, y);
            line.Add(new Vector3(sg * ax, y, float.IsNaN(z) ? float.NaN : z + BarInset));
        }
        return line;
    }
    void Curl(List<Vector3> line, List<Tri> field, float sg, float frac, List<Tri> lens)
    {
        if (line.Count == 0) return; var end = line[line.Count - 1]; if (float.IsNaN(end.z)) return;
        float top = Bottom(field) + (Top(field) - Bottom(field)) * frac;
        // round bend (quarter circle, radius CurlR) from the bar end upwards, then up along the field's outer edge
        float ex = Mathf.Abs(end.x) - CurlR;   // the bend ends where the bar ended
        // drop every bar point beyond the start of the bend (they doubled back over it - polyline log 29.11.)
        while (line.Count > 1 && Mathf.Abs(line[line.Count - 1].x) > ex - .001f) line.RemoveAt(line.Count - 1);
        for (int i = 0; i <= 6; i++)
        {
            float th = i / 6f * Mathf.PI * .5f; float ax = ex + Mathf.Sin(th) * CurlR, y = end.y + CurlR - Mathf.Cos(th) * CurlR;
            float z = RayZ(lens, sg * ax, y); if (float.IsNaN(z)) return;
            line.Add(new Vector3(sg * ax, y, z + BarInset));
        }
        float lastX = ex + CurlR;
        for (float y = end.y + CurlR + .004f; y <= top; y += .004f)
        {
            // outer edge of the field at this height (exact: horizontal line cut with the field's triangle edges),
            // 6 mm inside; never further out than the bend. The real hook follows the lamp's rounded outer-top corner.
            float ax = OuterX(field, y);
            // polyline log 29.11.: at the top of a narrow field only its INNER corners were in the window -> the line
            // jumped 9 cm inwards and drew a second bar. Stop at a jump; otherwise follow the edge inwards smoothly.
            if (ax <= 0f || ax - .006f < lastX - .02f) break;
            ax = Mathf.Max(Mathf.Min(ax - .006f, lastX), lastX - .006f); lastX = ax;
            float z = RayZ(lens, sg * ax, y); if (float.IsNaN(z)) break;
            line.Add(new Vector3(sg * ax, y, z + BarInset));
        }
    }
    static float OuterX(List<Tri> field, float y)
    {
        float m = 0f;
        foreach (var q in field)
            foreach (var (a, b) in new[] { (q.a, q.b), (q.b, q.c), (q.c, q.a) })
            {
                if ((a.y - y) * (b.y - y) > 0f || Mathf.Abs(a.y - b.y) < 1e-6f) continue;
                float t = (y - a.y) / (b.y - a.y); m = Mathf.Max(m, Mathf.Abs(a.x + (b.x - a.x) * t));
            }
        return m;
    }
    static List<List<Vector3>> Split(List<Vector3> line)
    {
        var res = new List<List<Vector3>>(); var cur = new List<Vector3>();
        foreach (var p in line) { if (float.IsNaN(p.z)) { if (cur.Count > 1) res.Add(cur); cur = new List<Vector3>(); } else cur.Add(p); }
        if (cur.Count > 1) res.Add(cur); return res;
    }
    // LED grid inside a field (xy point-in-triangle), depth on the field, 3 mm towards the lens
    List<Vector4> Grid(List<Tri> field, int rows, float pitch, float inset)
    {
        var res = new List<Vector4>(); float lo = Bottom(field), hi = Top(field), x0 = MinAbsX(field), x1 = MaxAbsX(field); float sg = Mathf.Sign(field[0].G.x);
        float h = hi - lo, w = x1 - x0; int cols = Mathf.Max(2, Mathf.RoundToInt(w * (1f - 2f * inset) / pitch));
        for (int rr = 0; rr < rows; rr++)
        {
            float y = rows == 1 ? (lo + hi) * .5f : lo + h * (.30f + .40f * rr / (rows - 1));
            for (int c = 0; c < cols; c++)
            {
                float ax = x0 + w * inset + (w * (1f - 2f * inset)) * (c + .5f) / cols + (rows > 1 && rr % 2 == 1 ? pitch * .25f : 0f);
                float z = RayZ(field, sg * ax, y); if (float.IsNaN(z)) continue;
                res.Add(new Vector4(sg * ax, y, z - .003f, 0f));
            }
        }
        return res;
    }
    Renderer Dots(Transform h, string name, List<Vector4> pts, float r, Material mat)
    {
        if (pts.Count == 0) return null;
        var v = new Vector3[pts.Count * 4]; var uv = new Vector2[pts.Count * 4]; var t = new int[pts.Count * 6];
        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 c = pts[i]; c.z -= .004f;
            v[i * 4] = c + new Vector3(-r, -r, 0f); v[i * 4 + 1] = c + new Vector3(r, -r, 0f); v[i * 4 + 2] = c + new Vector3(r, r, 0f); v[i * 4 + 3] = c + new Vector3(-r, r, 0f);
            uv[i * 4] = new Vector2(0, 0); uv[i * 4 + 1] = new Vector2(1, 0); uv[i * 4 + 2] = new Vector2(1, 1); uv[i * 4 + 3] = new Vector2(0, 1);
            t[i * 6] = i * 4; t[i * 6 + 1] = i * 4 + 2; t[i * 6 + 2] = i * 4 + 1; t[i * 6 + 3] = i * 4; t[i * 6 + 4] = i * 4 + 3; t[i * 6 + 5] = i * 4 + 2;
        }
        return Make(h, name, v, uv, t, mat);
    }
    Renderer Ribbon(Transform h, string name, List<Vector3> line, float halfW, Material mat)
    {
        if (line.Count < 2) return null;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>(); Vector3 prevAcross = Vector3.up;
        for (int i = 0; i < line.Count; i++)
        {
            Vector3 d = line[Mathf.Min(i + 1, line.Count - 1)] - line[Mathf.Max(i - 1, 0)]; d.z = 0f; d.Normalize();
            // width at most the local bend radius - a wider halo folded over itself at the L bend (spiky star)
            float w = halfW;
            if (i > 0 && i + 1 < line.Count)
            {
                Vector3 d0 = line[i] - line[i - 1], d1 = line[i + 1] - line[i]; d0.z = d1.z = 0f;
                float ang = Vector3.Angle(d0, d1) * Mathf.Deg2Rad, len = (d0.magnitude + d1.magnitude) * .5f;
                if (ang > 1e-3f) w = Mathf.Min(w, Mathf.Max(.002f, .9f * len / ang));
            }
            Vector3 across = new Vector3(-d.y, d.x, 0f);
            // keep the side continuous: a flip at the bend folded the ribbon into a bright star (photo 28.11.)
            if (i == 0) { if (across.y < 0f) across = -across; } else if (Vector3.Dot(across, prevAcross) < 0f) across = -across;
            prevAcross = across;
            float u = line.Count > 1 ? i / (float)(line.Count - 1) : 0f;
            v.Add(line[i] + across * w); uv.Add(new Vector2(u, 1f)); v.Add(line[i] - across * w); uv.Add(new Vector2(u, 0f));
            if (i > 0) { int a = 2 * i - 2; t.Add(a); t.Add(a + 1); t.Add(a + 2); t.Add(a + 1); t.Add(a + 3); t.Add(a + 2); }
        }
        return Make(h, name, v.ToArray(), uv.ToArray(), t.ToArray(), mat);
    }
    Renderer Make(Transform h, string name, Vector3[] v, Vector2[] uv, int[] t, Material mat)
    {
        var mesh = new Mesh { name = name }; mesh.vertices = v; mesh.uv = uv; mesh.triangles = t; mesh.RecalculateBounds(); owned.Add(mesh);
        var go = new GameObject(name); go.transform.SetParent(car.transform, false); go.transform.SetParent(h, true); owned.Add(go);
        go.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; mr.enabled = false;
        return mr;
    }
    Material Mat(string name, Texture2D tex, Color c)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
        m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 2); m.SetFloat("_SrcBlend", 1); m.SetFloat("_DstBlend", 1); m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", 0);
        if (m.HasProperty("_SrcBlendAlpha")) { m.SetFloat("_SrcBlendAlpha", 1); m.SetFloat("_DstBlendAlpha", 1); }
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 3100;
        m.SetTexture("_BaseMap", tex); m.mainTexture = tex; m.SetColor("_BaseColor", c); owned.Add(m); return m;
    }
    // bar profile across (v): bright narrow core, soft edge; along (u): fades in the last 4 % at both ends
    static Texture2D BarTex()
    {
        if (barTex != null) return barTex;
        const int W = 32, H = 32; barTex = new Texture2D(W, H, TextureFormat.RGBA32, true, true) { name = "E92 Leuchtbalken", wrapMode = TextureWrapMode.Clamp };
        var px = new Color[W * H];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            float v = (y + .5f) / H * 2f - 1f, u = (x + .5f) / W;
            float a = (Mathf.Exp(-v * v / .08f) * .8f + Mathf.Exp(-v * v / .4f) * .2f) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / .04f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - u) / .04f));
            px[y * W + x] = new Color(a, a, a, 1f);
        }
        barTex.SetPixels(px); barTex.Apply(true, true); return barTex;
    }
    static Texture2D DotTex()
    {
        if (dotTex != null) return dotTex;
        const int N = 32; dotTex = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "E92 LED", wrapMode = TextureWrapMode.Clamp };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float r = new Vector2((x + .5f) / N * 2f - 1f, (y + .5f) / N * 2f - 1f).magnitude;
            float a = (Mathf.Exp(-r * r / .05f) + .25f * Mathf.Exp(-r * r / .35f)) * Mathf.Clamp01((1f - r) / .2f);
            px[y * N + x] = new Color(a, a, a, 1f);
        }
        dotTex.SetPixels(px); dotTex.Apply(true, true); return dotTex;
    }

    // photo e92-neu3: the refractor fields still burned as two extra red bars - NeonLampGlare draws the lit tail lens
    // faces again as an HDR emitter (as on the E46). Rear outer-lamp emitter groups are held at TailEmitter of their
    // own strength while only the tail light is on; with the brake they keep full strength (the LED rows burn).
    public static float TailEmitter = .12f, BrakeEmitter = 0f;
    // diagnosis (photo e92-neu4: fields still bright red): every visible renderer at the rear lamps with its materials,
    // emission and property block, once, 3 s after the tail light came on
    bool dumped; float dumpAt = float.MaxValue; static readonly bool DumpParts = Array.IndexOf(Args, "-neon-e92-dump") >= 0;
    void Dump()
    {
        if (dumpAt == float.MaxValue) { dumpAt = Time.unscaledTime + 3f; return; }
        if (Time.unscaledTime < dumpAt) return;
        dumped = true; var sb = new System.Text.StringBuilder("E92 Rueckleuchten Teile:"); var blk = new MaterialPropertyBlock();
        foreach (var r in car.GetComponentsInChildren<Renderer>(false))
        {
            if (!r.enabled || r.forceRenderingOff || owned.Contains(r.gameObject)) continue;
            var c = car.transform.InverseTransformPoint(r.bounds.center); var e = r.bounds.extents;
            if (c.z > -1.6f || e.magnitude > 1.2f) continue;
            sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "\n  {0} ({1:F2},{2:F2},{3:F2}) {4}", r.name, c.x, c.y, c.z, r.HasPropertyBlock() ? "Block" : "");
            var ms = r.sharedMaterials;
            for (int i = 0; i < ms.Length; i++)
            {
                var m = ms[i]; if (m == null) continue;
                string em = m.HasProperty("emissiveFactor") ? m.GetColor("emissiveFactor").ToString("F2") : m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor").ToString("F2") : "-";
                string bc = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString("F2") : m.HasProperty("baseColorFactor") ? m.GetColor("baseColorFactor").ToString("F2") : "-";
                string pb = "";
                if (r.HasPropertyBlock()) { r.GetPropertyBlock(blk, i); if (!blk.isEmpty) pb = " blk" + (blk.HasColor("emissiveFactor") ? blk.GetColor("emissiveFactor").ToString("F2") : blk.HasColor("_EmissionColor") ? blk.GetColor("_EmissionColor").ToString("F2") : blk.HasColor("_BaseColor") ? blk.GetColor("_BaseColor").ToString("F2") : "?"); }
                sb.AppendFormat(" | {0} [{1}] q{2} em {3} bc {4}{5}", m.name, m.shader != null ? m.shader.name : "-", m.renderQueue, em, bc, pb);
            }
        }
        Debug.Log(sb.ToString());
    }
    static FieldInfo fEmGroups, fEmSource, fEmAnchor;
    readonly Dictionary<NeonLampGlare.Group, float> emOrig = new Dictionary<NeonLampGlare.Group, float>();
    bool emLogged;
    void RearEmitters(bool brake)
    {
        const BindingFlags NPI = BindingFlags.NonPublic | BindingFlags.Instance;
        fEmGroups ??= typeof(NeonLampGlare).GetField("emitterGroups", BindingFlags.NonPublic | BindingFlags.Static);
        if (fEmSource == null) { fEmSource = typeof(NeonLampGlare.Group).GetField("emitterSource", NPI); fEmAnchor = typeof(NeonLampGlare.Group).GetField("emitterAnchor", NPI); }
        if (!(fEmGroups?.GetValue(null) is List<NeonLampGlare.Group> groups) || fEmSource == null || fEmAnchor == null) return;
        var sb = emLogged ? null : new System.Text.StringBuilder("E92 Rueckleuchten Leuchtgruppen:");
        foreach (var g in groups)
        {
            if (g == null) continue;
            if (!emOrig.TryGetValue(g, out float orig))
            {
                var anchor = fEmAnchor.GetValue(g) as Transform; var src = fEmSource.GetValue(g) as List<Vector3>;
                orig = -1f;
                if (anchor != null && src != null && src.Count > 0 && anchor.IsChildOf(car.transform))
                {
                    Vector3 sum = Vector3.zero; foreach (var p in src) sum += p;
                    var c = car.transform.InverseTransformPoint(anchor.TransformPoint(sum / src.Count));
                    if (c.z < -1.4f && Mathf.Abs(c.x) > .25f) orig = g.EmitterScale;   // rear lamps, not the third brake lamp
                    sb?.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [{0} ({1:F2},{2:F2},{3:F2}) {4:F2}{5}]", anchor.name, c.x, c.y, c.z, g.EmitterScale, orig >= 0f ? " hinten" : "");
                }
                emOrig[g] = orig;
            }
            if (orig < 0f) continue;
            float want = orig * (brake ? BrakeEmitter : TailEmitter);   // photo e92-fin2: at full strength it drew the hidden brake lens (upper field outline)
            if (!Mathf.Approximately(g.EmitterScale, want)) g.EmitterScale = want;
        }
        if (sb != null && groups.Count > 0) { emLogged = true; Debug.Log(sb.ToString()); }
    }

    // the game's rear indicator (lens in the rig + signal glow) and the fleet glow point stay off for this car
    static FieldInfo fSlots, fKind, fGroups, fPending; bool signalsKilled;
    // Ruckler 13.12.2026: the retry ran every frame (reflection with boxing) while a slot stayed pending, and the rig
    // loop read every rig child's name twice per frame - both garbage for the GC. Retry four times a second; the rig
    // indicator lenses are looked up again only when the rig changes.
    float nextSignalTry; Transform indicatorRig; int indicatorChildren = -1; readonly List<Renderer> rigIndicators = new List<Renderer>();
    void KillGameRearSignals()
    {
        // NeonLampSignalGlow: indicator slots (kind 0/1), groups 2/3 = rear lamps; their HDR emitter drew the rear
        // indicator lens (lower field) as a flat yellow block although the rig lens is hidden
        if (!signalsKilled && Time.unscaledTime >= nextSignalTry)
        {
            nextSignalTry = Time.unscaledTime + .25f;
            var sg = car.GetComponent<NeonLampSignalGlow>();
            const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;
            if (sg != null && (fSlots ??= typeof(NeonLampSignalGlow).GetField("slots", NP))?.GetValue(sg) is Array slots)
            {
                int n = 0;
                foreach (var slot in slots)
                {
                    if (slot == null) continue;
                    fKind ??= slot.GetType().GetField("kind"); fGroups ??= slot.GetType().GetField("groups");
                    if (fKind == null || fGroups == null || Convert.ToInt32(fKind.GetValue(slot)) > 1) continue;
                    if (!(fGroups.GetValue(slot) is NeonLampGlare.Group[] groups)) continue;
                    for (int i = 2; i < groups.Length; i++) if (groups[i] != null) { NeonLampGlare.Unregister(groups[i]); groups[i] = null; n++; }
                    fPending ??= slot.GetType().GetField("pending"); if (fPending != null && (bool)fPending.GetValue(slot)) n = -1;
                }
                if (n >= 0) { signalsKilled = true; Debug.Log("E92 Rueckleuchten: Blinkerschein des Spiels hinten aus (" + n + " Gruppen)"); }
            }
        }
        var rig = car.transform.Find("Vehicle lights");
        if (rig != indicatorRig || rig != null && rig.childCount != indicatorChildren)
        {
            indicatorRig = rig; indicatorChildren = rig != null ? rig.childCount : -1; rigIndicators.Clear();
            if (rig != null)
                for (int i = 0; i < rig.childCount; i++)
                {
                    var t = rig.GetChild(i); string tn = t.name;
                    if (tn.EndsWith("indicator", StringComparison.Ordinal) && !tn.Contains("front")) { var rr = t.GetComponent<Renderer>(); if (rr != null) rigIndicators.Add(rr); }
                }
        }
        foreach (var rr in rigIndicators) if (rr != null && !rr.forceRenderingOff) rr.forceRenderingOff = true;
    }

    void Apply()
    {
        KillGameRearSignals();
        if (Time.unscaledTime > nextBarScan)
        {
            nextBarScan = Time.unscaledTime + 2f;
            car.GetComponentsInChildren(true, barScan);
            foreach (var r in barScan)
            {
                if (!barSeen.Add(r)) continue;
                string rn = r.name;
                if (rn.EndsWith(" LCI light bars", StringComparison.Ordinal) && !gameBars.Contains(r)) { gameBars.Add(r); Debug.Log("E92 Rueckleuchten: Spiel-Leuchtbalken aus " + rn); }
                // NeonLampLensDetail's unlit-chamber copies of the refractor: same silver interior as the refractor itself
                if (rn.EndsWith(" unlit chamber", StringComparison.Ordinal) && rn.Contains(" GTS refracted ")) Interior(r);
            }
            barScan.Clear();
        }
        foreach (var r in gameBars) if (r != null && !r.forceRenderingOff) r.forceRenderingOff = true;
        LedLevels();
        var rigT = car.transform.Find("Vehicle lights");
        if (rigT != null) { HideRigBrake(rigT.Find("Left brake")); HideRigBrake(rigT.Find("Right brake")); }
        bool tail = lights.PositionLightsOn || TestLights, brake = lights.BrakeLightsOn || TestBrake, blink = NeonVehicleLightProfile.BlinkOn;
        foreach (var r in bars) if (r != null && r.enabled != tail) r.enabled = tail;
        foreach (var r in fieldParts) if (r != null && r.HasPropertyBlock()) { r.SetPropertyBlock(null); for (int i = 0; i < r.sharedMaterials.Length; i++) r.SetPropertyBlock(null, i); }
        float fl = brake ? FieldBrake : tail ? FieldTail : 0f;
        var field = new Color(fl, fl * .02f, fl * .01f, 1f);
        foreach (var m in fieldMats) if (m != null) m.SetColor("emissiveFactor", field);
        RearEmitters(brake);
        if (tail && !dumped && DumpParts) Dump();
        foreach (var r in brakeDots) if (r != null && r.enabled != brake) r.enabled = brake;
        int ls = brake ? 2 : tail ? 1 : 0;
        if (ls != lensState && mLens != null)
        {
            lensState = ls; float lg = ls == 2 ? LensBrake : LensTail; mLens.SetColor("_BaseColor", new Color(lg, lg * .03f, lg * .02f, 1f));
            if (mLensTrunk != null) mLensTrunk.SetColor("_BaseColor", new Color(LensTail, LensTail * .03f, LensTail * .02f, 1f));
        }
        foreach (var r in lensGlow) if (r != null && r.enabled != (ls > 0)) r.enabled = ls > 0;
        bool L = TestBlink || (lights.LeftIndicatorOn && blink), R = TestBlink || (lights.RightIndicatorOn && blink);
        foreach (var r in blinkL) if (r != null && r.enabled != L) r.enabled = L;
        foreach (var r in blinkR) if (r != null && r.enabled != R) r.enabled = R;
    }
}
