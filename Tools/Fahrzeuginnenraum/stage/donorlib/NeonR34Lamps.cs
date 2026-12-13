using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Nissan Skyline GT-R R34 (id "nissan_skyline_rb26") lamps like the real car (owner 30.11.2026: "die Leuchten vorne und
// hinten passen sowas von gar nicht"). Reference photos:
//  - OEM tail unit: outer round lamp = red lens with a red centre bubble, inner lamp = red ring with an AMBER centre
//    (the rear indicator); by day both read bright glossy red (red lens over a chrome reflector, fine stipple);
//  - stock lamps lit at night (white V-spec): every round lamp shows a wide bright ring band (orange-yellow core),
//    a deeper red centre disc and a thin red outer rim; braking makes the outer lamps much brighter;
//  - genuine xenon headlamp + lit photos: outer corner = position lamp (round bowl), middle chrome reflector = HID low
//    beam (bulb in the middle of the reflector, the whole chamber burns white), inner chamber = high beam;
//  - bumper lamps = front indicators behind a clear ribbed lens; small amber side repeater on the front fender.
// The model's round lamps are deep empty bowls (black by day); the game lit them as faint red rings, its indicator
// lenses as flat yellow blocks and its projector discs as white C shapes. Here: a lit red lens face over every round lamp
// at its rim plus additive light layers on it (ring band core/body, centre, halo); reflector glows in the headlamp
// chambers; ribbed indicator lenses with a bulb glow. The game's overlapping effects are hidden while these run.
// Off switch -neon-r34-lamps-off; test flags -neon-r34-lights / -neon-r34-brake / -neon-r34-blink / -neon-r34-high;
// -neon-r34-dump logs the found lamp parts.
[DefaultExecutionOrder(32070)]
public sealed class NeonR34Lamps : MonoBehaviour
{
    public const string Id = "nissan_skyline_rb26";
    static readonly string[] Args = Environment.GetCommandLineArgs();
    static bool Has(string a) => Array.IndexOf(Args, a) >= 0;
    public static readonly bool Off = Has("-neon-r34-lamps-off");
    static readonly bool TestLights = Has("-neon-r34-lights"), TestBrake = Has("-neon-r34-brake"), TestBlink = Has("-neon-r34-blink"), TestHigh = Has("-neon-r34-high"), DumpParts = Has("-neon-r34-dump");
    public static string Status = "";

    // additive HDR levels (tail = ring band core/body, centre disc, halo round the lamp)
    public static Color TailCore = new Color(2.0f, .78f, .22f), TailBody = new Color(.9f, .05f, .02f), TailCentre = new Color(.9f, .04f, .02f), TailHalo = new Color(.16f, .006f, .003f);
    public static Color BrakeCore = new Color(4.6f, 1.9f, .6f), BrakeBody = new Color(2.6f, .14f, .05f), BrakeCentre = new Color(2.6f, .14f, .05f), BrakeHalo = new Color(.5f, .02f, .008f);
    public static Color InnerCentreTail = new Color(.9f, .11f, .02f), Amber = new Color(2.2f, .72f, .03f), AmberHalo = new Color(.5f, .18f, 0f), SignalAmber = new Color(2.2f, .8f, .03f);
    public static Color LowFill = new Color(.5f, .55f, .68f), LowBulb = new Color(5f, 5.4f, 6.5f), HighFill = new Color(.4f, .43f, .48f), HighBulb = new Color(3.2f, 3.4f, 3.8f);
    public static Color PosFill = new Color(.2f, .18f, .14f), PosBulb = new Color(.6f, .52f, .4f), PosCorner = new Color(.06f, .055f, .045f);
    public static float HaloK = 1.35f, HaloLift = .015f;
    public static float DayGain = 1.6f, Lift = .004f, FrontEmitter = 0f, RearEmitter = 0f;

    PrototypeCarController car; VillaVehicleSelection selection; NeonVehicleLightingSystem lights; NeonCityLighting city;
    Transform built; float nextTry, nextScan; int tries, state = -1;
    readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
    readonly List<Renderer> outerLit = new List<Renderer>(), innerLit = new List<Renderer>(), lowBeam = new List<Renderer>(), highBeam = new List<Renderer>(), position = new List<Renderer>(), blinkL = new List<Renderer>(), blinkR = new List<Renderer>();
    readonly List<Renderer> hidden = new List<Renderer>();
    Material mCoreO, mBodyO, mCentreO, mHaloO, mCoreI, mBodyI, mCentreI, mHaloI, mAmber, mAmberHalo, mLow, mLowBulb, mHigh, mHighBulb, mPos, mPosBulb, mPosCorner, mSignal, mSignalHalo;

    void LateUpdate()
    {
        if (Off) return;
        if (car == null) { car = FindAnyObjectByType<PrototypeCarController>(); if (car == null) return; selection = car.GetComponent<VillaVehicleSelection>(); lights = car.GetComponent<NeonVehicleLightingSystem>(); }
        if (selection == null || lights == null) return;
        if (selection.ActiveVehicleId != Id) { if (built != null || owned.Count > 0) Clear(); return; }
        var holder = car.transform.Find("Selected car - " + Id);
        if (holder == null || car.transform.Find("Vehicle lights") == null) return;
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

    void Clear()
    {
        foreach (var kv in emOrig) if (kv.Key != null && kv.Value >= 0f) kv.Key.EmitterScale = kv.Value;
        emOrig.Clear(); emLogged = false;
        foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
        hidden.Clear();
        foreach (var o in owned) if (o != null) Destroy(o);
        owned.Clear(); outerLit.Clear(); innerLit.Clear(); lowBeam.Clear(); highBeam.Clear(); position.Clear(); blinkL.Clear(); blinkR.Clear();
        signalsKilled = false; built = null; tries = 0; state = -1;
    }

    // ---------------------------------------------------------------- model parts (car space)
    sealed class Tri { public Vector3 a, b, c; public Vector3 G => (a + b + c) / 3f; public Vector3 N => Vector3.Cross(b - a, c - a); }
    static readonly string[] Keys = { "BrakeTaillight1Mtl", "Taillight1Mtl", "BrakeTaillight2Mtl", "TaillightReflector1Mtl", "Headlights1Mtl", "FogHeadlight1Mtl", "FenderReflector1Mtl" };
    static string Key(string n)
    {
        int q = n.IndexOf("Mtl", StringComparison.Ordinal); if (q < 0) return null; n = n.Substring(0, q + 3);
        if (n.StartsWith("Left", StringComparison.Ordinal)) n = n.Substring(4); else if (n.StartsWith("Right", StringComparison.Ordinal)) n = n.Substring(5); else return null;
        return Array.IndexOf(Keys, n) >= 0 ? n : null;
    }
    readonly Dictionary<string, MeshRenderer> keyRenderer = new Dictionary<string, MeshRenderer>();
    Dictionary<string, List<Tri>> Collect(Transform h, System.Text.StringBuilder log)
    {
        var res = new Dictionary<string, List<Tri>>(); keyRenderer.Clear();
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mf = r.GetComponent<MeshFilter>(); var m = mf != null ? mf.sharedMesh : null; if (m == null || !m.isReadable) continue;
            var mats = r.sharedMaterials; Matrix4x4 M = car.transform.worldToLocalMatrix * r.transform.localToWorldMatrix; Vector3[] v = null;
            for (int s = 0; s < m.subMeshCount && s < mats.Length; s++)
            {
                if (mats[s] == null || m.GetTopology(s) != MeshTopology.Triangles) continue;
                string key = Key(mats[s].name); if (key == null) continue;
                if (mats.Length == 1) keyRenderer[key] = r;
                if (v == null) v = m.vertices;
                var t = m.GetTriangles(s);
                if (!res.TryGetValue(key, out var list)) res[key] = list = new List<Tri>();
                for (int i = 0; i + 2 < t.Length; i += 3) list.Add(new Tri { a = M.MultiplyPoint3x4(v[t[i]]), b = M.MultiplyPoint3x4(v[t[i + 1]]), c = M.MultiplyPoint3x4(v[t[i + 2]]) });
                log?.Append(" [" + r.name + " " + mats[s].name + " " + t.Length / 3 + "]");
            }
        }
        return res;
    }
    static List<List<Tri>> Islands(List<Tri> tris)
    {
        var parent = new int[tris.Count]; for (int i = 0; i < parent.Length; i++) parent[i] = i;
        int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        var map = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < tris.Count; i++)
            foreach (var p in new[] { tris[i].a, tris[i].b, tris[i].c })
            {
                var k = new Vector3Int(Mathf.RoundToInt(p.x * 4000f), Mathf.RoundToInt(p.y * 4000f), Mathf.RoundToInt(p.z * 4000f));
                if (map.TryGetValue(k, out int j)) { int a = Find(i), b = Find(j); if (a != b) parent[a] = b; } else map[k] = i;
            }
        var groups = new Dictionary<int, List<Tri>>();
        for (int i = 0; i < tris.Count; i++) { int r = Find(i); if (!groups.TryGetValue(r, out var g)) groups[r] = g = new List<Tri>(); g.Add(tris[i]); }
        return new List<List<Tri>>(groups.Values);
    }
    static Bounds Box(List<Tri> g) { var b = new Bounds(g[0].a, Vector3.zero); foreach (var q in g) { b.Encapsulate(q.a); b.Encapsulate(q.b); b.Encapsulate(q.c); } return b; }

    // ---------------------------------------------------------------- rear round lamps
    sealed class Lamp { public Vector3 c, n, u, v; public float R, rc; public bool outer, left; }
    static Lamp RoundLamp(List<Tri> isl, List<List<Tri>> centres, bool outer)
    {
        var b = Box(isl);
        if (b.center.z > -.5f || b.size.x < .05f || b.size.y < .05f) return null;
        float ar = b.size.x / b.size.y; if (ar < .7f || ar > 1.4f) return null;
        var pts = new List<Vector3>(); foreach (var q in isl) { pts.Add(q.a); pts.Add(q.b); pts.Add(q.c); }
        Vector3 c0 = b.center; float maxD = 0f;
        foreach (var p in pts) maxD = Mathf.Max(maxD, new Vector2(p.x - c0.x, p.y - c0.y).magnitude);
        // rim = per angular sector the most rearward point of the outer ring (the bowl walls may be steep)
        const int S = 24; var rim = new Vector3?[S];
        foreach (var p in pts)
        {
            var d = new Vector2(p.x - c0.x, p.y - c0.y); if (d.magnitude < maxD * .8f) continue;
            int k = Mathf.Clamp((int)((Mathf.Atan2(d.y, d.x) + Mathf.PI) / (2f * Mathf.PI) * S), 0, S - 1);
            if (rim[k] == null || p.z < rim[k].Value.z) rim[k] = p;
        }
        var ring = new List<Vector3>(); foreach (var p in rim) if (p != null) ring.Add(p.Value);
        if (ring.Count < 8) return null;
        Vector3 c = Vector3.zero; foreach (var p in ring) c += p; c /= ring.Count;
        Vector3 n = Vector3.zero; for (int i = 0; i < ring.Count; i++) n += Vector3.Cross(ring[i] - c, ring[(i + 1) % ring.Count] - c);
        n = n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.back; if (n.z > 0f) n = -n;
        Vector3 u = Vector3.Cross(Vector3.up, n).normalized, v = Vector3.Cross(n, u).normalized; if (v.y < 0f) { u = -u; v = -v; }
        float R = 0f; foreach (var p in ring) { var d = p - c; R += new Vector2(Vector3.Dot(d, u), Vector3.Dot(d, v)).magnitude; } R /= ring.Count;
        float rc = 0f;
        foreach (var g in centres)
        {
            var cb = Box(g); var off = cb.center - c; if (new Vector2(Vector3.Dot(off, u), Vector3.Dot(off, v)).magnitude > R * .5f) continue;
            float a0 = float.MaxValue, a1 = float.MinValue, b0 = float.MaxValue, b1 = float.MinValue;
            foreach (var q in g) foreach (var p in new[] { q.a, q.b, q.c }) { var d = p - c; float x = Vector3.Dot(d, u), y = Vector3.Dot(d, v); a0 = Mathf.Min(a0, x); a1 = Mathf.Max(a1, x); b0 = Mathf.Min(b0, y); b1 = Mathf.Max(b1, y); }
            rc = Mathf.Max(rc, (a1 - a0 + b1 - b0) * .25f);
        }
        rc = rc > R * .2f && rc < R * .9f ? rc / R : outer ? .5f : .6f;
        return new Lamp { c = c, n = n, u = u, v = v, R = R, rc = rc, outer = outer, left = c.x < 0f };
    }

    bool Build(Transform h)
    {
        var sb = new System.Text.StringBuilder("R34 Leuchten:");
        var parts = Collect(h, DumpParts ? sb : null);
        if (!parts.ContainsKey("BrakeTaillight1Mtl") || !parts.ContainsKey("Headlights1Mtl")) { Status = "Leuchtenteile fehlen"; return false; }
        city = FindAnyObjectByType<NeonCityLighting>(); state = -1;
        // ---- rear
        var lamps = new List<Lamp>();
        foreach (var (ringKey, centreKey, outer) in new[] { ("BrakeTaillight1Mtl", "Taillight1Mtl", true), ("BrakeTaillight2Mtl", "TaillightReflector1Mtl", false) })
        {
            if (!parts.TryGetValue(ringKey, out var ring)) continue;
            var centres = parts.TryGetValue(centreKey, out var cl) ? Islands(cl) : new List<List<Tri>>();
            foreach (var isl in Islands(ring)) { var L = RoundLamp(isl, centres, outer); if (L != null) lamps.Add(L); }
        }
        float rcO = 0f, rcI = 0f; int nO = 0, nI = 0;
        foreach (var L in lamps) if (L.outer) { rcO += L.rc; nO++; } else { rcI += L.rc; nI++; }
        rcO = nO > 0 ? rcO / nO : .5f; rcI = nI > 0 ? rcI / nI : .6f;
        Material lensO = LensMat("R34 Rueckleuchte Glas aussen", LensTex(rcO, false)), lensI = LensMat("R34 Rueckleuchte Glas innen", LensTex(rcI, true));
        mCoreO = Mat("R34 Ring Kern aussen", CoreTex(rcO)); mBodyO = Mat("R34 Ring aussen", BodyTex(rcO)); mCentreO = Mat("R34 Mitte aussen", CentreTex(rcO)); mHaloO = Mat("R34 Schein aussen", HaloTex());
        mCoreI = Mat("R34 Ring Kern innen", CoreTex(rcI)); mBodyI = Mat("R34 Ring innen", BodyTex(rcI)); mCentreI = Mat("R34 Mitte innen", CentreTex(rcI)); mHaloI = Mat("R34 Schein innen", HaloTex());
        mAmber = Mat("R34 Blinker hinten", AmberTex(rcI)); mAmberHalo = Mat("R34 Blinker hinten Schein", HaloTex());
        foreach (var L in lamps)
        {
            string nm = "R34 " + (L.outer ? "aussen " : "innen ") + (L.left ? "links" : "rechts");
            var lens = Disc(h, nm + " Glas", L, 1f, Lift, L.outer ? lensO : lensI); if (lens != null) lens.enabled = true;
            var list = L.outer ? outerLit : innerLit;
            list.Add(Disc(h, nm + " Ring", L, .985f, Lift * 1.3f, L.outer ? mBodyO : mBodyI));
            list.Add(Disc(h, nm + " Ring Kern", L, .985f, Lift * 1.45f, L.outer ? mCoreO : mCoreI));
            list.Add(Disc(h, nm + " Mitte", L, .985f, Lift * 1.6f, L.outer ? mCentreO : mCentreI));
            list.Add(Disc(h, nm + " Schein", L, HaloK, HaloLift, L.outer ? mHaloO : mHaloI));   // lifted: the body round the recessed lamp cut a flat halo
            if (!L.outer)
            {
                var bl = L.left ? blinkL : blinkR;
                bl.Add(Disc(h, nm + " Blinker", L, .985f, Lift * 1.8f, mAmber)); bl.Add(Disc(h, nm + " Blinker Schein", L, HaloK, HaloLift * 1.1f, mAmberHalo));
            }
            sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [{0}: ({1:F3},{2:F3},{3:F3}) n({4:F2},{5:F2},{6:F2}) R {7:F3} Mitte {8:F2}]", nm, L.c.x, L.c.y, L.c.z, L.n.x, L.n.y, L.n.z, L.R, L.rc);
        }
        // ---- headlamps
        if (!OldHeads && BuildHeads(h, parts, sb)) { }
        else BuildOldHeads(h, parts, sb);
        // ---- indicators: bumper lamps (front) and fender repeaters
        mSignal = Mat("R34 Blinker vorne", OldHeads ? SignalTex() : SignalTex2()); mSignalHalo = Mat("R34 Blinker vorne Schein", HaloTex());
        Material lensSig = LensMat("R34 Blinker vorne Glas", OldHeads ? SignalLensTex() : SignalLensTex2()), lensRep = LensMat("R34 Seitenblinker Glas", RepeaterLensTex());
        foreach (var (key, fwd) in new[] { ("FogHeadlight1Mtl", true), ("FenderReflector1Mtl", false) })
        {
            if (!parts.TryGetValue(key, out var all)) { sb.Append(" [" + key + " fehlt]"); continue; }
            foreach (var g in Islands(all))
            {
                var b = Box(g); if (b.center.z < 0f) continue; bool left = b.center.x < 0f;
                Vector3 want = fwd ? Vector3.forward : (left ? Vector3.left : Vector3.right);
                var face = g.FindAll(q => { var nn = q.N; return nn.sqrMagnitude > 1e-14f && Vector3.Dot(nn.normalized, want) > .35f; });
                if (face.Count == 0) { face = g.FindAll(q => { var nn = q.N; return nn.sqrMagnitude > 1e-14f && Vector3.Dot(nn.normalized, -want) > .35f; }); }
                if (face.Count == 0) continue;
                Vector3 n = Vector3.zero; foreach (var q in face) n += q.N; n = n.normalized; if (Vector3.Dot(n, want) < 0f) n = -n;
                string nm = (fwd ? "R34 Blinker vorne " : "R34 Seitenblinker ") + (left ? "links" : "rechts");
                var lens = Panel(h, nm + " Glas", face, n, 1f, .0015f, fwd ? lensSig : lensRep, out Vector3 pc, out Vector2 size); if (lens != null) lens.enabled = true;
                var bl = left ? blinkL : blinkR;
                bl.Add(Panel(h, nm, face, n, 1f, .003f, mSignal, out _, out _));
                bl.Add(Sprite(h, nm + " Schein", pc + n * .004f, Mathf.Max(size.x, size.y) * (fwd ? 1.8f : 2.2f), mSignalHalo, n));
                sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [{0}: ({1:F3},{2:F3},{3:F3}) {4:F3}x{5:F3}]", nm, pc.x, pc.y, pc.z, size.x, size.y);
            }
        }
        Hide(true);
        Status = sb.ToString(); Debug.Log(Status);
        if (DumpParts) DumpCorner(h, parts);
        return outerLit.Count > 0;
    }

    // -neon-r34-dump: everything round the outer top corner of both headlamps (QA 01.12.: a black jagged shape at the
    // right lamp corner that the model itself does not have)
    void DumpCorner(Transform h, Dictionary<string, List<Tri>> parts)
    {
        var dmg = car.GetComponent<VehicleDamageController>();
        var sb = new System.Text.StringBuilder("R34 Ecke: Schaden " + (dmg == null ? "-" : dmg.NeedsRepair.ToString()));
        if (!parts.TryGetValue("Headlights1Mtl", out var all)) return;
        foreach (float sx in new[] { -1f, 1f })
        {
            var b = new Bounds(); bool any = false;
            foreach (var q in all) foreach (var p in new[] { q.a, q.b, q.c }) if (Mathf.Sign(p.x) == sx) { if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p); }
            if (!any) continue;
            var corner = new Vector3(sx > 0 ? b.max.x : b.min.x, b.max.y, b.min.z);
            sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " | Seite {0} Ecke ({1:F2},{2:F2},{3:F2}):", sx > 0 ? "rechts" : "links", corner.x, corner.y, corner.z);
            var w = car.transform.TransformPoint(corner); var probe = new Bounds(w, Vector3.one * .3f);
            foreach (var r in car.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r.forceRenderingOff || !r.bounds.Intersects(probe)) continue;
                var mf = r.GetComponent<MeshFilter>(); string mesh = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name + " v" + mf.sharedMesh.vertexCount : r.GetType().Name;
                string mats = ""; foreach (var m in r.sharedMaterials) mats += (m != null ? m.name : "-") + ",";
                sb.Append(" [" + PathOf(r.transform) + " | " + mesh + " | " + mats + " | " + (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly ? "nur Schatten" : "sichtbar") + "]");
            }
        }
        Debug.Log(sb.ToString());
        if (Has("-neon-r34-repair") && dmg != null) { dmg.RepairAll(); Debug.Log("R34 Ecke: RepairAll ausgefuehrt"); }
        if (Has("-neon-r34-falsecolour"))
        {
            var cols = new[] { Color.red, Color.green, Color.blue, Color.yellow, Color.magenta, Color.cyan, new Color(1f, .5f, 0f), Color.white, new Color(.5f, 0f, 1f), new Color(0f, .5f, .25f) };
            var log = new System.Text.StringBuilder("R34 Falschfarben:"); int k = 0; var mpb = new MaterialPropertyBlock();
            foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy || r.name.StartsWith("R34 ", StringComparison.Ordinal)) continue;
                if (car.transform.InverseTransformPoint(r.bounds.center).z < -3f) continue;
                var c = cols[k % cols.Length]; int band = k / cols.Length; if (band > 0) c *= band == 1 ? .5f : .25f; c.a = 1f;
                mpb.Clear(); mpb.SetColor("baseColorFactor", c); mpb.SetColor("_BaseColor", c); mpb.SetColor("_Color", c);
                for (int s = 0; s < r.sharedMaterials.Length; s++) r.SetPropertyBlock(mpb, s);
                log.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [{0} ({1:F1},{2:F1},{3:F1}) {4}]", k, c.r, c.g, c.b, PathOf(r.transform).Length > 90 ? "…" + PathOf(r.transform).Substring(PathOf(r.transform).Length - 90) : PathOf(r.transform));
                k++;
            }
            Debug.Log(log.ToString());
        }
    }
    string PathOf(Transform t) { string s = t.name; while (t.parent != null && t.parent != car.transform) { t = t.parent; s = t.name + "/" + s; } return s; }

    // ---------------------------------------------------------------- headlamps, rebuilt (owner 01.12.2026: "die Front ist
    // vollkomisch aufgebaut und die Leuchten vorne passen auch nicht"). The model's lamp interior is a handful of flat grey
    // shells and an octagonal stub; by day the chambers read as black holes, lit as one white ball. Real R34 GT-R xenon
    // headlamp (reference photos, Bayside Blue V-spec and white V-spec): inner chamber = high beam, chrome multi-facet
    // reflector with a bulb cap; middle chamber = HID low beam, chrome facets round the burner shield ("XENON" strip
    // below); outer end = round grey bowl with the round dotted position-lamp lens. Lit: the whole middle chamber burns
    // white (cool), the position lens glows warm, high beam lights the inner chamber. Here the model's lamp parts
    // (Headlights1Mtl) are hidden and rebuilt from their own outlines: faceted chrome dishes (flat facets catch the
    // reflections like a multi-reflector), burner shield and bulb cap, the dotted lens; additive glow copies of the dishes.
    // -neon-r34-oldheads restores the previous look.
    static readonly bool OldHeads = Has("-neon-r34-oldheads");
    public static Color XenonGlow = new Color(.75f, .82f, 1f), XenonBurner = new Color(3.2f, 3.4f, 3.9f), HighGlow = new Color(.8f, .84f, .92f), HighBulb2 = new Color(2.6f, 2.7f, 2.9f), PosGlow = new Color(.75f, .66f, .5f);
    public static float FacetSparkle = .18f;
    sealed class Chamber { public Vector3 c, u, v, n; public float a, b, d; }
    static Chamber Frame(List<Tri> g)
    {
        Vector3 n = Vector3.zero; foreach (var q in g) { var nn = q.N; n += Vector3.Dot(nn, Vector3.forward) >= 0f ? nn : -nn; }
        n = n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.forward; if (n.z < 0f) n = -n;
        Vector3 u = Vector3.Cross(Vector3.up, n).normalized, v = Vector3.Cross(n, u).normalized;
        var o = Box(g).center; float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
        foreach (var q in g) foreach (var p in new[] { q.a, q.b, q.c }) { var d = p - o; float x = Vector3.Dot(d, u), y = Vector3.Dot(d, v), z = Vector3.Dot(d, n); x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y); z0 = Mathf.Min(z0, z); z1 = Mathf.Max(z1, z); }
        float a = (x1 - x0) * .5f, b = (y1 - y0) * .5f;
        return new Chamber { c = o + u * ((x0 + x1) * .5f) + v * ((y0 + y1) * .5f) + n * z1, u = u, v = v, n = n, a = a, b = b, d = Mathf.Max(z1 - z0, .35f * Mathf.Min(a, b)) };
    }
    static Vector2 Rim(float th, float a, float b, float p)
    { float c = Mathf.Cos(th), s = Mathf.Sin(th); return new Vector2(a * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 2f / p), b * Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 2f / p)); }
    // dish behind the chamber opening: rim = superellipse (p 2 round, 4 rounded rectangle), depth d*(1-r^2); flat facets
    Renderer Dish(Transform h, string name, Chamber C, float k, float p, float lift, Material mat, bool facets, int rings = 6, int sectors = 20)
    {
        var vs = new List<Vector3>(); var ns = new List<Vector3>(); var uv = new List<Vector2>(); var tr = new List<int>();
        Vector3 P(float r, int j, out Vector2 t)
        {
            float th = j / (float)sectors * Mathf.PI * 2f; var e = Rim(th, C.a * k, C.b * k, p) * r;
            t = new Vector2(.5f + .5f * r * Mathf.Cos(th), .5f + .5f * r * Mathf.Sin(th));
            return C.c + C.u * e.x + C.v * e.y - C.n * (C.d * (1f - r * r) - lift);
        }
        var rnd = new System.Random(name.Length * 7919 + sectors);
        for (int i = 0; i < rings; i++)
            for (int j = 0; j < sectors; j++)
            {
                float r0 = i / (float)rings, r1 = (i + 1) / (float)rings;
                var q = new[] { P(r0, j, out var t0), P(r1, j, out var t1), P(r1, j + 1, out var t2), P(r0, j + 1, out var t3) };
                var tq = new[] { t0, t1, t2, t3 };
                Vector3 fn = Vector3.Cross(q[1] - q[0], q[2] - q[0]); if (fn.sqrMagnitude < 1e-14f) fn = Vector3.Cross(q[2] - q[0], q[3] - q[0]);
                fn = fn.normalized; if (Vector3.Dot(fn, C.n) < 0f) fn = -fn;
                if (facets) fn = (fn + (C.u * (float)(rnd.NextDouble() - .5) + C.v * (float)(rnd.NextDouble() - .5)) * FacetSparkle).normalized;
                int b0 = vs.Count;
                for (int m = 0; m < 4; m++) { vs.Add(q[m]); uv.Add(tq[m]); ns.Add(facets ? fn : Vector3.zero); }
                tr.AddRange(new[] { b0, b0 + 1, b0 + 2, b0, b0 + 2, b0 + 3 });
            }
        if (!facets) { for (int i = 0; i < ns.Count; i++) ns[i] = C.n; }
        return MakeN(h, name, vs.ToArray(), uv.ToArray(), tr.ToArray(), ns.ToArray(), mat);
    }
    // short cylinder along n with a domed front (burner shield / bulb cap)
    Renderer Cap(Transform h, string name, Vector3 tip, Vector3 n, float r, float len, Material mat)
    {
        Vector3 u = Vector3.Cross(Vector3.up, n).normalized, v = Vector3.Cross(n, u).normalized; const int S = 16, D = 3;
        var vs = new List<Vector3>(); var ns = new List<Vector3>(); var tr = new List<int>();
        Vector3 back = tip - n * len;
        for (int j = 0; j <= S; j++)
        {
            float a = j / (float)S * Mathf.PI * 2f; var dir = u * Mathf.Cos(a) + v * Mathf.Sin(a);
            vs.Add(back + dir * r); ns.Add(dir); vs.Add(tip - n * r * .5f + dir * r); ns.Add(dir);
        }
        for (int j = 0; j < S; j++) { int b = 2 * j; tr.AddRange(new[] { b, b + 1, b + 3, b, b + 3, b + 2 }); }
        int start = vs.Count;
        for (int i = 0; i <= D; i++)
            for (int j = 0; j <= S; j++)
            {
                float ph = i / (float)D * Mathf.PI * .5f, a = j / (float)S * Mathf.PI * 2f; var dir = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                var nn = (dir * Mathf.Cos(ph) + n * Mathf.Sin(ph)).normalized; vs.Add(tip - n * r * .5f + (dir * Mathf.Cos(ph) * r) + n * Mathf.Sin(ph) * r * .5f); ns.Add(nn);
            }
        for (int i = 0; i < D; i++) for (int j = 0; j < S; j++) { int a0 = start + i * (S + 1) + j, a1 = a0 + S + 1; tr.AddRange(new[] { a0, a1, a1 + 1, a0, a1 + 1, a0 + 1 }); }
        var uv = new Vector2[vs.Count];
        return MakeN(h, name, vs.ToArray(), uv, tr.ToArray(), ns.ToArray(), mat);
    }
    Renderer MakeN(Transform h, string name, Vector3[] v, Vector2[] uv, int[] t, Vector3[] n, Material mat)
    {
        var r = Make(h, name, v, uv, t, mat, Vector3.forward);
        var mesh = r.GetComponent<MeshFilter>().sharedMesh; mesh.normals = n; mesh.RecalculateTangents();
        return r;
    }
    // opaque lit parts: clone of the model's own lamp material (its shader variant is in the build)
    Material Solid(Material src, string name, Color c, float metal, float rough)
    {
        var m = new Material(src) { name = name }; owned.Add(m);
        if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", c); if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("metallicFactor")) m.SetFloat("metallicFactor", metal); if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        if (m.HasProperty("roughnessFactor")) m.SetFloat("roughnessFactor", rough); if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 1f - rough);
        return m;
    }
    bool BuildHeads(Transform h, Dictionary<string, List<Tri>> parts, System.Text.StringBuilder sb)
    {
        if (!parts.TryGetValue("Headlights1Mtl", out var all) || !keyRenderer.TryGetValue("Headlights1Mtl", out var src) || src == null) return false;
        var srcMat = src.sharedMaterial; if (srcMat == null) return false;
        Material chrome = Solid(srcMat, "R34 Scheinwerfer Chrom", new Color(.93f, .93f, .95f), 1f, .1f), bowl = Solid(srcMat, "R34 Standlicht Schale", new Color(.62f, .62f, .64f), .75f, .3f);
        Material shield = Solid(srcMat, "R34 Brenner Kappe", new Color(.9f, .9f, .92f), 1f, .06f);
        Material dots = LensMat("R34 Standlicht Glas", DotLensTex());
        mLow = Mat("R34 Xenon Kammer", ChamberTex()); mLowBulb = Mat("R34 Xenon Brenner", DotTex());
        mHigh = Mat("R34 Fernlicht Kammer", ChamberTex()); mHighBulb = Mat("R34 Fernlicht Birne", DotTex());
        mPos = Mat("R34 Standlicht", DotGlowTex()); mPosBulb = Mat("R34 Standlicht Schale Licht", FillTex()); mPosCorner = null;
        var heads = new List<List<Tri>>(); foreach (var g in Islands(all)) if (Box(g).center.z > .5f && g.Count >= 2) heads.Add(g);
        int done = 0;
        for (int side = 0; side < 2; side++)
        {
            var mine = heads.FindAll(g => (Box(g).center.x < 0f) == (side == 0)); string sn = side == 0 ? "links" : "rechts";
            if (mine.Count < 4) { sb.Append(" [Scheinwerfer " + sn + ": " + mine.Count + " Teile]"); continue; }
            List<Tri> bulb = null; foreach (var g in mine) if (bulb == null || Box(g).size.magnitude < Box(bulb).size.magnitude) bulb = g;
            var bb = Box(bulb); List<Tri> mid = null;
            foreach (var g in mine) { if (g == bulb) continue; var b = Box(g); if (Mathf.Abs(bb.center.x - b.center.x) < b.extents.x && Mathf.Abs(bb.center.y - b.center.y) < b.extents.y && (mid == null || b.size.x * b.size.y > Box(mid).size.x * Box(mid).size.y)) mid = g; }
            if (mid == null) { sb.Append(" [Scheinwerfer " + sn + ": keine Xenonkammer]"); continue; }
            var mb = Box(mid); List<Tri> inner = null, pos = null; var rest = new List<List<Tri>>();
            foreach (var g in mine)
            {
                if (g == bulb || g == mid) continue; var b = Box(g);
                if (Mathf.Abs(b.center.x) < Mathf.Abs(mb.center.x)) { if (b.size.x > mb.size.x * .5f && (inner == null || Mathf.Abs(b.center.x) < Mathf.Abs(Box(inner).center.x))) inner = g; }
                else rest.Add(g);
            }
            foreach (var g in rest) { var b = Box(g); float r = b.size.x / Mathf.Max(b.size.y, 1e-4f); if (pos == null || Mathf.Abs(Mathf.Log(r)) < Mathf.Abs(Mathf.Log(Box(pos).size.x / Mathf.Max(Box(pos).size.y, 1e-4f)))) pos = g; }
            // xenon chamber: faceted chrome, burner shield in front of the model's burner position
            var M = Frame(mid); string nm = "R34 Scheinwerfer " + sn;
            Dish(h, nm + " Xenon Reflektor", M, .99f, 4f, 0f, chrome, true).enabled = true;
            var bc = bb.center; bc.z = bb.max.z; float br = Mathf.Max(bb.extents.x, bb.extents.y);
            Cap(h, nm + " Xenon Brenner", bc, M.n, br * .72f, Mathf.Max(br * 1.6f, Vector3.Dot(bc - M.c, M.n) + M.d), shield).enabled = true;
            lowBeam.Add(Dish(h, nm + " Xenon Licht", M, .99f, 4f, .0015f, mLow, false));
            lowBeam.Add(Sprite(h, nm + " Xenon Brennerlicht", bc + M.n * .003f, br * 1.1f, mLowBulb, M.n));
            string info = string.Format(System.Globalization.CultureInfo.InvariantCulture, "Xenon {0:F3}x{1:F3} t {2:F3}", M.a * 2f, M.b * 2f, M.d);
            if (inner != null)
            {
                var I = Frame(inner);
                Dish(h, nm + " Fernlicht Reflektor", I, .99f, 4f, 0f, chrome, true).enabled = true;
                var tip = I.c - I.n * I.d * .35f;
                Cap(h, nm + " Fernlicht Kappe", tip, I.n, br * .8f, I.d * .7f, shield).enabled = true;
                highBeam.Add(Dish(h, nm + " Fernlicht Licht", I, .99f, 4f, .0015f, mHigh, false));
                highBeam.Add(Sprite(h, nm + " Fernlicht Birnenlicht", tip + I.n * .004f, br * 1.2f, mHighBulb, I.n));
                info += string.Format(System.Globalization.CultureInfo.InvariantCulture, ", Fern {0:F3}x{1:F3}", I.a * 2f, I.b * 2f);
            }
            if (pos != null)
            {
                var Pp = Frame(pos); float R = Mathf.Max(Pp.a, Pp.b); Pp.a = Pp.b = R;
                Dish(h, nm + " Standlicht Schale", Pp, .99f, 2f, 0f, bowl, true, 4, 16).enabled = true;
                var lens = new Lamp { c = Pp.c, n = Pp.n, u = Pp.u, v = Pp.v, R = R * .8f };
                Disc(h, nm + " Standlicht Glas", lens, 1f, .002f, dots).enabled = true;
                position.Add(Disc(h, nm + " Standlicht Licht", lens, 1f, .003f, mPos));
                position.Add(Dish(h, nm + " Standlicht Schale Licht", Pp, .99f, 2f, .0015f, mPosBulb, false, 4, 16));
                info += string.Format(System.Globalization.CultureInfo.InvariantCulture, ", Standlicht r {0:F3}", R);
            }
            sb.Append(" [Scheinwerfer " + sn + ": " + info + "]"); done++;
        }
        if (done == 0) return false;
        if (!hidden.Contains(src)) hidden.Add(src);
        return true;
    }

    void BuildOldHeads(Transform h, Dictionary<string, List<Tri>> parts, System.Text.StringBuilder sb)
    {
        mLow = Mat("R34 Abblendlicht Reflektor", FillTex()); mLowBulb = Mat("R34 Xenon Brenner", DotTex());
        mHigh = Mat("R34 Fernlicht Reflektor", FillTex()); mHighBulb = Mat("R34 Fernlicht Birne", DotTex());
        mPos = Mat("R34 Standlicht", FillTex()); mPosBulb = Mat("R34 Standlicht Birne", DotTex()); mPosCorner = Mat("R34 Standlicht Ecke", FillTex());
        var heads = new List<List<Tri>>(); foreach (var g in Islands(parts["Headlights1Mtl"])) if (Box(g).center.z > .5f && g.Count >= 2) heads.Add(g);
        for (int side = 0; side < 2; side++)
        {
            var mine = heads.FindAll(g => (Box(g).center.x < 0f) == (side == 0));
            if (mine.Count < 4) { sb.Append(" [Scheinwerfer Seite " + side + ": " + mine.Count + " Teile]"); continue; }
            List<Tri> bulb = null; foreach (var g in mine) if (bulb == null || Box(g).size.magnitude < Box(bulb).size.magnitude) bulb = g;
            var bc = Box(bulb).center; List<Tri> mid = null;
            foreach (var g in mine) { if (g == bulb) continue; var b = Box(g); if (Mathf.Abs(bc.x - b.center.x) < b.extents.x && Mathf.Abs(bc.y - b.center.y) < b.extents.y && (mid == null || b.size.x * b.size.y > Box(mid).size.x * Box(mid).size.y)) mid = g; }
            if (mid == null) { sb.Append(" [Scheinwerfer Seite " + side + ": kein Abblendreflektor]"); continue; }
            var mb = Box(mid); List<Tri> inner = null; var outerParts = new List<List<Tri>>();
            foreach (var g in mine)
            {
                if (g == bulb || g == mid) continue; var b = Box(g);
                if (Mathf.Abs(b.center.x) < Mathf.Abs(mb.center.x)) { if (b.size.x > mb.size.x * .5f && (inner == null || Mathf.Abs(b.center.x) < Mathf.Abs(Box(inner).center.x))) inner = g; }
                else outerParts.Add(g);
            }
            float bulbR = Mathf.Max(Box(bulb).extents.x, Box(bulb).extents.y); bc.z = Box(bulb).max.z;
            lowBeam.Add(Fill(h, "R34 Abblendlicht " + side, mid, bc, mLow));
            lowBeam.Add(Sprite(h, "R34 Xenon Brenner " + side, bc + Vector3.forward * .004f, bulbR * 3f, mLowBulb));
            if (inner != null)
            {
                var ic = Box(inner).center;
                highBeam.Add(Fill(h, "R34 Fernlicht " + side, inner, ic, mHigh));
                highBeam.Add(Sprite(h, "R34 Fernlicht Birne " + side, ic + Vector3.forward * .01f, bulbR * 2.6f, mHighBulb));
            }
            List<Tri> pos = null; foreach (var g in outerParts) { var b = Box(g); float r = b.size.x / Mathf.Max(b.size.y, 1e-4f); if (pos == null || Mathf.Abs(Mathf.Log(r)) < Mathf.Abs(Mathf.Log(Box(pos).size.x / Mathf.Max(Box(pos).size.y, 1e-4f)))) pos = g; }
            foreach (var g in outerParts)
            {
                var pc = Box(g).center;
                if (g == pos) { position.Add(Fill(h, "R34 Standlicht " + side, g, pc, mPos)); position.Add(Sprite(h, "R34 Standlicht Birne " + side, pc + Vector3.forward * .008f, Mathf.Max(Box(g).extents.x, Box(g).extents.y) * .9f, mPosBulb)); }
                else position.Add(Fill(h, "R34 Standlicht Ecke " + side, g, pos != null ? Box(pos).center : pc, mPosCorner));
            }
            sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [Scheinwerfer {0}: Brenner ({1:F3},{2:F3},{3:F3}) r {4:F3}, Abblend {5} Dr, Fern {6}, aussen {7} Teile]", side == 0 ? "links" : "rechts", bc.x, bc.y, bc.z, bulbR, mid.Count, inner != null ? inner.Count + " Dr" : "-", outerParts.Count);
        }
    }

    // ---------------------------------------------------------------- meshes
    Renderer Disc(Transform h, string name, Lamp L, float k, float lift, Material mat)
    {
        const int S = 64; var v = new Vector3[S + 1]; var uv = new Vector2[S + 1]; var t = new int[S * 3];
        Vector3 c = L.c + L.n * lift; v[0] = c; uv[0] = new Vector2(.5f, .5f);
        for (int i = 0; i < S; i++)
        {
            float a = i / (float)S * Mathf.PI * 2f, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
            v[i + 1] = c + (L.u * ca + L.v * sa) * L.R * k; uv[i + 1] = new Vector2(.5f + .5f * ca, .5f + .5f * sa);
            t[i * 3] = 0; t[i * 3 + 1] = i + 1; t[i * 3 + 2] = (i + 1) % S + 1;
        }
        return Make(h, name, v, uv, t, mat, L.n);
    }
    Renderer Sprite(Transform h, string name, Vector3 c, float r, Material mat, Vector3? normal = null)
    {
        Vector3 n = normal ?? Vector3.forward, u = Vector3.Cross(Vector3.up, n).normalized, v = Vector3.Cross(n, u).normalized;
        if (u.sqrMagnitude < .5f) { u = Vector3.right; v = Vector3.Cross(n, u).normalized; }
        var vs = new[] { c + (-u - v) * r, c + (u - v) * r, c + (u + v) * r, c + (-u + v) * r };
        var uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        return Make(h, name, vs, uv, new[] { 0, 2, 1, 0, 3, 2 }, mat, n);
    }
    // copy of model faces lifted toward the viewer, uv planar (xy) round a light centre
    Renderer Fill(Transform h, string name, List<Tri> g, Vector3 centre, Material mat)
    {
        Vector3 n = Vector3.zero; foreach (var q in g) n += q.N; n = n.sqrMagnitude > 1e-14f ? n.normalized : Vector3.forward; if (n.z < 0f) n = -n;
        var b = Box(g); float S = Mathf.Max(b.size.x, b.size.y) * .6f;
        var v = new Vector3[g.Count * 3]; var uv = new Vector2[v.Length]; var t = new int[v.Length];
        for (int i = 0; i < g.Count; i++) { v[3 * i] = g[i].a; v[3 * i + 1] = g[i].b; v[3 * i + 2] = g[i].c; }
        for (int i = 0; i < v.Length; i++) { v[i] += n * .002f; uv[i] = new Vector2(.5f + (v[i].x - centre.x) / (2f * S), .5f + (v[i].y - centre.y) / (2f * S)); t[i] = i; }
        return Make(h, name, v, uv, t, mat, n);
    }
    // flat lens faces with uv spread over their own extent (u horizontal, v up)
    Renderer Panel(Transform h, string name, List<Tri> face, Vector3 n, float k, float lift, Material mat, out Vector3 centre, out Vector2 size)
    {
        Vector3 u = Vector3.Cross(Vector3.up, n).normalized, w = Vector3.Cross(n, u).normalized; if (w.y < 0f) { u = -u; w = -w; }
        var v = new Vector3[face.Count * 3]; for (int i = 0; i < face.Count; i++) { v[3 * i] = face[i].a; v[3 * i + 1] = face[i].b; v[3 * i + 2] = face[i].c; }
        float u0 = float.MaxValue, u1 = float.MinValue, w0 = float.MaxValue, w1 = float.MinValue; Vector3 o = v[0];
        foreach (var p in v) { float a = Vector3.Dot(p - o, u), b = Vector3.Dot(p - o, w); u0 = Mathf.Min(u0, a); u1 = Mathf.Max(u1, a); w0 = Mathf.Min(w0, b); w1 = Mathf.Max(w1, b); }
        var uv = new Vector2[v.Length]; var t = new int[v.Length];
        Vector3 sum = Vector3.zero;
        for (int i = 0; i < v.Length; i++)
        {
            float a = Vector3.Dot(v[i] - o, u), b = Vector3.Dot(v[i] - o, w);
            uv[i] = new Vector2((a - u0) / Mathf.Max(u1 - u0, 1e-5f), (b - w0) / Mathf.Max(w1 - w0, 1e-5f)); v[i] += n * lift; t[i] = i; sum += v[i];
        }
        centre = o + u * ((u0 + u1) * .5f) + w * ((w0 + w1) * .5f) + n * lift; size = new Vector2(u1 - u0, w1 - w0) * .5f;
        return Make(h, name, v, uv, t, mat, n);
    }
    Renderer Make(Transform h, string name, Vector3[] v, Vector2[] uv, int[] t, Material mat, Vector3 normal)
    {
        var mesh = new Mesh { name = name }; mesh.vertices = v; mesh.uv = uv; mesh.triangles = t;
        var nrm = new Vector3[v.Length]; for (int i = 0; i < nrm.Length; i++) nrm[i] = normal; mesh.normals = nrm; mesh.RecalculateTangents(); mesh.RecalculateBounds(); owned.Add(mesh);
        var go = new GameObject(name); go.transform.SetParent(car.transform, false); go.transform.SetParent(h, true); owned.Add(go);
        go.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; mr.enabled = false;
        return mr;
    }

    // ---------------------------------------------------------------- materials and textures
    Material Mat(string name, Texture2D tex)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
        m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 2); m.SetFloat("_SrcBlend", 1); m.SetFloat("_DstBlend", 1); m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", 0);
        if (m.HasProperty("_SrcBlendAlpha")) { m.SetFloat("_SrcBlendAlpha", 1); m.SetFloat("_DstBlendAlpha", 1); }
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 3100;
        m.SetTexture("_BaseMap", tex); m.mainTexture = tex; m.SetColor("_BaseColor", Color.black); owned.Add(m); return m;
    }
    // lit glossy lens: clone of the game's serialized URP/Lit transparent lens material (its variant is in the build)
    Material LensMat(string name, Texture2D tex)
    {
        var tpl = Resources.Load<Material>("E92GtsLampLens"); if (tpl == null) { Debug.LogWarning("R34 Leuchten: Glasvorlage fehlt"); return null; }
        var m = new Material(tpl) { name = name }; owned.Add(m);
        m.SetTexture("_BaseMap", tex); m.mainTexture = tex; m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", .9f); if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f); m.renderQueue = 3000; return m;
    }
    static readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();
    static Texture2D Tex(string name, int N, bool linear, Func<float, float, Color> f)
    {
        if (texCache.TryGetValue(name, out var t) && t != null) return t;
        t = new Texture2D(N, N, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = TextureWrapMode.Clamp };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) px[y * N + x] = f((x + .5f) / N * 2f - 1f, (y + .5f) / N * 2f - 1f);
        t.SetPixels(px); t.Apply(true, false); texCache[name] = t; return t;
    }
    static float SS(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
    static float Ripple(float r, float rc) => .5f + .5f * Mathf.Cos(2f * Mathf.PI * (r - rc) / .055f);
    static float Stipple(float x, float y, float pitch, float dot)
    {
        float row = Mathf.Round(y / (pitch * .866f)); float yy = y - row * pitch * .866f; float xs = x + (Mathf.Abs(row) % 2f == 1f ? pitch * .5f : 0f);
        float xx = xs - Mathf.Round(xs / pitch) * pitch; return SS(dot, dot * .45f, Mathf.Sqrt(xx * xx + yy * yy));
    }
    static Texture2D LensTex(float rc, bool inner) => Tex("R34 Glas " + (inner ? "innen " : "aussen ") + rc.ToString("F2"), 256, false, (x, y) =>
    {
        float r = Mathf.Sqrt(x * x + y * y); if (r > 1f) return new Color(0f, 0f, 0f, 0f);
        float edge = Mathf.Clamp01((1f - r) / .015f); Color c; float a;
        if (r > .90f) { float hl = Mathf.Exp(-(r - .935f) * (r - .935f) / .0002f); c = new Color(.30f + .25f * hl, .018f + .03f * hl, .014f + .03f * hl); a = .95f; }
        else if (r > rc + .03f) { float f = .84f + .16f * Ripple(r, rc), s = Stipple(x, y, .045f, .013f); c = new Color(.70f, .048f, .036f) * (f * (1f + .22f * s)); a = .84f; }
        else if (r > rc - .02f) { float hl = Mathf.Exp(-(r - (rc + .012f)) * (r - (rc + .012f)) / .00006f); c = new Color(.24f + .35f * hl, .014f + .05f * hl, .012f + .04f * hl); a = .95f; }
        else
        {
            float g = .82f + .3f * (r / Mathf.Max(rc, .01f)), s = Stipple(x, y, .03f, .009f);
            c = (inner ? new Color(.98f, .46f, .06f) : new Color(.62f, .035f, .03f)) * (g * (1f + .15f * s)); a = inner ? .9f : .87f;
        }
        c.a = a * edge; return c;
    });
    static Texture2D CoreTex(float rc) => Tex("R34 Ring Kern " + rc.ToString("F2"), 128, true, (x, y) =>
    {
        float r = Mathf.Sqrt(x * x + y * y); float a = SS(rc + .02f, rc + .10f, r) * (1f - SS(.82f, .92f, r)) * (.8f + .2f * Ripple(r, rc));
        return new Color(a, a, a, 1f);
    });
    static Texture2D BodyTex(float rc) => Tex("R34 Ring " + rc.ToString("F2"), 128, true, (x, y) =>
    {
        float r = Mathf.Sqrt(x * x + y * y); float a = SS(rc - .06f, rc + .05f, r) * (1f - SS(.89f, .995f, r));
        return new Color(a, a, a, 1f);
    });
    static Texture2D CentreTex(float rc) => Tex("R34 Mitte " + rc.ToString("F2"), 128, true, (x, y) =>
    {
        float r = Mathf.Sqrt(x * x + y * y); float a = (.55f + .45f * SS(rc * .3f, rc, r)) * (1f - SS(rc - .05f, rc, r));
        return new Color(a, a, a, 1f);
    });
    static Texture2D AmberTex(float rc) => Tex("R34 Blinker Mitte " + rc.ToString("F2"), 128, true, (x, y) =>
    {
        float r = Mathf.Sqrt(x * x + y * y), q = r / Mathf.Max(rc, .01f);
        float a = (.6f + .25f * (1f - q * q)) * (1f - SS(rc - .04f, rc, r)) * (.8f + .2f * Stipple(x, y, .03f, .009f)) + .45f * Mathf.Exp(-r * r / .012f);
        return new Color(a, a, a, 1f);
    });
    static Texture2D HaloTex() => Tex("R34 Schein", 128, true, (x, y) =>
    {
        float r = Mathf.Sqrt(x * x + y * y); float a = (r < .5f ? .55f + .45f * r / .5f : Mathf.Exp(-(r - .5f) * (r - .5f) / .045f)) * (1f - SS(.9f, 1f, r));
        return new Color(a, a, a, 1f);
    });
    static Texture2D FillTex() => Tex("R34 Reflektor", 128, true, (x, y) =>
    {
        float r2 = x * x + y * y; float a = .05f + .95f * Mathf.Exp(-r2 / .15f);
        return new Color(a, a, a, 1f);
    });
    static Texture2D DotTex() => Tex("R34 Punkt", 64, true, (x, y) =>
    {
        float r2 = x * x + y * y; float a = (Mathf.Exp(-r2 / .02f) + .3f * Mathf.Exp(-r2 / .2f)) * (1f - SS(.85f, 1f, Mathf.Sqrt(r2)));
        return new Color(a, a, a, 1f);
    });
    // bumper indicator: bulb behind a clear lens with horizontal ribs (uv 0..1 over the lens face, here -1..1)
    static float Ribs(float y) => .55f + .45f * Mathf.Pow(Mathf.Abs(Mathf.Sin((y * .5f + .5f) * Mathf.PI * 7f)), .6f);
    static Texture2D SignalTex() => Tex("R34 Blinker vorne", 128, true, (x, y) =>
    {
        float a = (.25f + .75f * Mathf.Exp(-(x * x / .35f + y * y / .5f))) * Ribs(y) * (1f - SS(.86f, 1f, Mathf.Abs(x))) * (1f - SS(.82f, 1f, Mathf.Abs(y))) + .7f * Mathf.Exp(-(x * x + y * y) / .03f);
        return new Color(a, a, a, 1f);
    });
    static Texture2D SignalLensTex() => Tex("R34 Blinker vorne Glas", 128, false, (x, y) =>
    {
        float frame = Mathf.Max(SS(.86f, .93f, Mathf.Abs(x)), SS(.80f, .90f, Mathf.Abs(y)));
        float rib = Ribs(y), bulb = Mathf.Exp(-(x * x + y * y) / .06f);
        Color c = Color.Lerp(new Color(.78f, .80f, .82f) * rib, new Color(.95f, .55f, .14f), .38f * bulb); float a = .42f + .22f * rib;
        c = Color.Lerp(c, new Color(.10f, .10f, .11f), frame); a = Mathf.Lerp(a, .92f, frame); c.a = a; return c;
    });
    // rebuilt headlamp: chamber glow (uv = dish polar coords), dotted position lens and its glow
    static Texture2D ChamberTex() => Tex("R34 Kammer", 128, true, (x, y) =>
    {
        float r = Mathf.Sqrt(x * x + y * y); float a = (.42f + .58f * Mathf.Exp(-r * r / .2f)) * (1f - SS(.84f, 1f, r));
        return new Color(a, a, a, 1f);
    });
    static Texture2D DotLensTex() => Tex("R34 Standlicht Glas", 128, false, (x, y) =>
    {
        float r = Mathf.Sqrt(x * x + y * y); if (r > 1f) return new Color(0f, 0f, 0f, 0f);
        float s = Stipple(x, y, .11f, .04f), edge = Mathf.Clamp01((1f - r) / .03f);
        Color c = r > .9f ? new Color(.42f, .43f, .45f, .9f) : new Color(.86f, .87f, .89f) * (.82f + .28f * s);
        if (r <= .9f) c.a = .42f + .25f * s;
        c.a *= edge; return c;
    });
    static Texture2D DotGlowTex() => Tex("R34 Standlicht Licht", 128, true, (x, y) =>
    {
        float r = Mathf.Sqrt(x * x + y * y); float a = (.3f + .7f * Stipple(x, y, .11f, .04f)) * (1f - SS(.82f, .95f, r)) * (.6f + .4f * (1f - r * r));
        return new Color(a, a, a, 1f);
    });
    // stock bumper indicator: clear lens with fine prisms (Bayside Blue V-spec photo), amber bulb faintly behind
    // fine prisms: thin vertical flutes over a few soft horizontal bands (no visible square grid)
    static float Prism(float x, float y) => .55f * Mathf.Abs(Mathf.Sin((x * .5f + .5f) * Mathf.PI * 26f)) + .45f * (.5f + .5f * Mathf.Cos((y * .5f + .5f) * Mathf.PI * 8f));
    static Texture2D SignalLensTex2() => Tex("R34 Blinker vorne Glas 3", 256, false, (x, y) =>
    {
        float frame = Mathf.Max(SS(.88f, .95f, Mathf.Abs(x)), SS(.82f, .92f, Mathf.Abs(y)));
        float pr = Prism(x, y), bulb = Mathf.Exp(-((x - .25f) * (x - .25f) + y * y) / .12f);
        Color c = Color.Lerp(new Color(.64f, .66f, .68f) * (.9f + .12f * pr), new Color(.9f, .58f, .22f), .2f * bulb); float a = .48f + .08f * pr;
        c = Color.Lerp(c, new Color(.16f, .16f, .17f), frame); a = Mathf.Lerp(a, .9f, frame); c.a = a; return c;
    });
    static Texture2D SignalTex2() => Tex("R34 Blinker vorne 2", 128, true, (x, y) =>
    {
        float a = (.35f + .65f * Mathf.Exp(-(x * x / .45f + y * y / .6f))) * (.72f + .28f * Prism(x, y)) * (1f - SS(.86f, 1f, Mathf.Abs(x))) * (1f - SS(.8f, 1f, Mathf.Abs(y))) + .45f * Mathf.Exp(-(x * x + y * y) / .04f);
        return new Color(a, a, a, 1f);
    });
    static Texture2D RepeaterLensTex() => Tex("R34 Seitenblinker Glas", 64, false, (x, y) =>
    {
        float e = x * x + y * y * 1.1f; if (e > 1f) return new Color(0f, 0f, 0f, 0f);
        float facet = .8f + .2f * Mathf.Abs(Mathf.Sin(x * 9f)); Color c = new Color(.95f, .48f, .07f) * facet; c.a = .8f * Mathf.Clamp01((1f - e) / .08f); return c;
    });

    // ---------------------------------------------------------------- game effects that would fight these lamps
    static readonly HashSet<string> RigHide = new HashSet<string> { "Left headlamp", "Right headlamp", "Left low beam projector", "Right low beam projector", "Left high beam projector", "Right high beam projector",
        "Left front indicator", "Right front indicator", "Left rear indicator", "Right rear indicator", "Left tail", "Right tail", "Left brake", "Right brake" };
    void Hide(bool force)
    {
        if (!force && Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + 2f;
        var rig = car.transform.Find("Vehicle lights");
        if (rig != null) foreach (Transform t in rig) if (RigHide.Contains(t.name)) { var r = t.GetComponent<Renderer>(); if (r != null && !hidden.Contains(r)) hidden.Add(r); }
        foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true))
            if (r.name.EndsWith(" exact light guide", StringComparison.Ordinal) && !hidden.Contains(r) && car.transform.InverseTransformPoint(r.bounds.center).z < -1f) hidden.Add(r);
    }
    static FieldInfo fSlots, fKind, fGroups; bool signalsKilled;
    void KillGameSignals()
    {
        if (signalsKilled) return;
        var sg = car.GetComponent<NeonLampSignalGlow>();
        const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;
        if (sg == null || !((fSlots ??= typeof(NeonLampSignalGlow).GetField("slots", NP))?.GetValue(sg) is Array slots)) return;
        int n = 0;
        foreach (var slot in slots)
        {
            if (slot == null) continue;
            fKind ??= slot.GetType().GetField("kind"); fGroups ??= slot.GetType().GetField("groups");
            if (fKind == null || fGroups == null || Convert.ToInt32(fKind.GetValue(slot)) > 1) continue;
            if (!(fGroups.GetValue(slot) is NeonLampGlare.Group[] groups)) continue;
            for (int i = 0; i < groups.Length; i++) if (groups[i] != null) { NeonLampGlare.Unregister(groups[i]); groups[i] = null; n++; }
            var pend = slot.GetType().GetField("pending"); if (pend != null && (bool)pend.GetValue(slot)) n = -1000;
        }
        if (n >= 0) { signalsKilled = true; Debug.Log("R34 Leuchten: Blinkerschein des Spiels aus (" + n + " Gruppen)"); }
    }
    static FieldInfo fEmGroups, fEmSource, fEmAnchor;
    readonly Dictionary<NeonLampGlare.Group, float> emOrig = new Dictionary<NeonLampGlare.Group, float>(); readonly Dictionary<NeonLampGlare.Group, bool> emFront = new Dictionary<NeonLampGlare.Group, bool>();
    bool emLogged;
    void Emitters()
    {
        const BindingFlags NPI = BindingFlags.NonPublic | BindingFlags.Instance;
        fEmGroups ??= typeof(NeonLampGlare).GetField("emitterGroups", BindingFlags.NonPublic | BindingFlags.Static);
        if (fEmSource == null) { fEmSource = typeof(NeonLampGlare.Group).GetField("emitterSource", NPI); fEmAnchor = typeof(NeonLampGlare.Group).GetField("emitterAnchor", NPI); }
        if (!(fEmGroups?.GetValue(null) is List<NeonLampGlare.Group> groups) || fEmSource == null || fEmAnchor == null) return;
        var sb = emLogged ? null : new System.Text.StringBuilder("R34 Leuchten Leuchtgruppen:");
        foreach (var g in groups)
        {
            if (g == null) continue;
            if (!emOrig.TryGetValue(g, out float orig))
            {
                var anchor = fEmAnchor.GetValue(g) as Transform; var src = fEmSource.GetValue(g) as List<Vector3>;
                orig = -1f; bool front = false;
                if (anchor != null && src != null && src.Count > 0 && anchor.IsChildOf(car.transform))
                {
                    Vector3 sum = Vector3.zero; foreach (var p in src) sum += p;
                    var c = car.transform.InverseTransformPoint(anchor.TransformPoint(sum / src.Count));
                    if (Mathf.Abs(c.x) > .25f && Mathf.Abs(c.z) > 1.4f) { orig = g.EmitterScale; front = c.z > 0f; }
                    sb?.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [{0} ({1:F2},{2:F2},{3:F2}) {4:F2}{5}]", anchor.name, c.x, c.y, c.z, g.EmitterScale, orig >= 0f ? (front ? " vorn" : " hinten") : "");
                }
                emOrig[g] = orig; emFront[g] = front;
            }
            if (orig < 0f) continue;
            float want = orig * (emFront[g] ? FrontEmitter : RearEmitter);
            if (!Mathf.Approximately(g.EmitterScale, want)) g.EmitterScale = want;
        }
        if (sb != null && groups.Count > 0) { emLogged = true; Debug.Log(sb.ToString()); }
    }

    // ---------------------------------------------------------------- per frame
    static void Show(List<Renderer> list, bool on) { foreach (var r in list) if (r != null && r.enabled != on) r.enabled = on; }
    static void Set(Material m, Color c, float g) { if (m != null) m.SetColor("_BaseColor", new Color(c.r * g, c.g * g, c.b * g, 1f)); }
    void Apply()
    {
        Hide(false);
        foreach (var r in hidden) if (r != null && !r.forceRenderingOff) r.forceRenderingOff = true;
        KillGameSignals(); Emitters();
        if (city == null) city = FindAnyObjectByType<NeonCityLighting>();
        bool night = city == null || city.IsNight;
        bool tail = lights.PositionLightsOn || TestLights, brake = lights.BrakeLightsOn || TestBrake, low = lights.FrontLightsOn || TestLights, high = lights.HighBeamOn || TestHigh;
        bool blink = NeonVehicleLightProfile.BlinkOn, L = TestBlink || (lights.LeftIndicatorOn && blink), R = TestBlink || (lights.RightIndicatorOn && blink);
        int st = (tail ? 1 : 0) | (brake ? 2 : 0) | (night ? 4 : 0);
        if (st != state)
        {
            state = st; float g = night ? 1f : DayGain;
            if (brake) { Set(mCoreO, BrakeCore, g); Set(mBodyO, BrakeBody, g); Set(mCentreO, BrakeCentre, g); Set(mHaloO, BrakeHalo, night ? 1f : .5f); }
            else { Set(mCoreO, TailCore, 1f); Set(mBodyO, TailBody, 1f); Set(mCentreO, TailCentre, 1f); Set(mHaloO, TailHalo, night ? 1f : 0f); }
            Set(mCoreI, TailCore, 1f); Set(mBodyI, TailBody, 1f); Set(mCentreI, InnerCentreTail, 1f); Set(mHaloI, TailHalo, night ? 1f : 0f);
            Set(mAmber, Amber, g); Set(mAmberHalo, AmberHalo, night ? 1f : .6f); Set(mSignal, SignalAmber, g); Set(mSignalHalo, AmberHalo, night ? 1f : .6f);
            if (OldHeads)
            {
                Set(mLow, LowFill, 1f); Set(mLowBulb, LowBulb, 1f); Set(mHigh, HighFill, 1f); Set(mHighBulb, HighBulb, 1f);
                Set(mPos, PosFill, 1f); Set(mPosBulb, PosBulb, 1f); Set(mPosCorner, PosCorner, 1f);
            }
            else
            {
                Set(mLow, XenonGlow, 1f); Set(mLowBulb, XenonBurner, 1f); Set(mHigh, HighGlow, 1f); Set(mHighBulb, HighBulb2, 1f);
                Set(mPos, PosGlow, 1f); Set(mPosBulb, PosFill, 1f);
            }
        }
        if (NeonR34Body.Active) { foreach (var l in new[] { outerLit, innerLit, lowBeam, highBeam, position, blinkL, blinkR }) Show(l, false); return; }
        Show(outerLit, tail || brake); Show(innerLit, tail);
        Show(lowBeam, low); Show(highBeam, high); Show(position, tail || low);
        Show(blinkL, L); Show(blinkR, R);
    }
}
