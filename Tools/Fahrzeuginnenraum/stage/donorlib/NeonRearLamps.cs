using System;
using System.Collections.Generic;
using UnityEngine;

// Rear lamps of the Audi R8 V10 GT and Porsche 911 GT2 RS like the real cars (25.11.2026).
// Both models have one grey lamp mesh behind a thin red cover: switched off the R8 lamp read pale pink, and
// the lighting system's clipped strips (tail/brake) ran across the chambers (R8) or fought with the fine
// source lines (GT2 RS), so the lit state hardly showed.
// References (Wikimedia Commons): "2019 Audi R8 V10 performance quattro rear NYIAS 2019" (tail light: one band
// along the lower edge of the light plate plus the strut and the outer end going up; rest deep red),
// "2023 Audi R8 Coupe V10 Performance RWD at Audi Manchester 02" (off: deep red), "Porsche GT2 RS, IAA 2017,
// Frankfurt (1Y7A2774)" (deep red frame, clear middle channel, four fine light lines below it).
// The lamp mesh gets a per-car copy whose rear faces are sorted into submeshes by their texture islands; the
// original shape, UVs and material names stay (the lighting system still finds its surfaces for indicator and
// reversing light). Tail and brake strips of the lighting system are hidden for these two cars.
// -neon-rearlamps-off disables it, -neon-r8-tail / -neon-gt2-tail <glow> set the tail brightness.
public static class NeonRearLamps
{
    const string R8 = "audi_r8_v10_gt", Gt2 = "porsche_911_gt2_rs";
    enum Part { Keep, Frame, Band, Plate, Chamber, Panel, Line, Reflector, Count }

    public static float R8Tail = 1.9f, Gt2Tail = 5f;
    static bool argsRead, off, testBrake;   // -neon-rearlamps-brake: brake state for photos
    static Transform holder; static MeshFilter filter; static MeshRenderer renderer; static Mesh original, mesh;
    static readonly Material[] mats = new Material[(int)Part.Count]; static readonly int[] slot = new int[(int)Part.Count];
    static readonly List<Renderer> hidden = new List<Renderer>();
    static float nextTry, nextHide; static int tries; static string shownId;

    static void ReadArgs()
    {
        argsRead = true; var a = Environment.GetCommandLineArgs();
        off = Array.IndexOf(a, "-neon-rearlamps-off") >= 0;
        testBrake = Array.IndexOf(a, "-neon-rearlamps-brake") >= 0;
        R8Tail = Arg(a, "-neon-r8-tail", R8Tail); Gt2Tail = Arg(a, "-neon-gt2-tail", Gt2Tail);
    }
    static float Arg(string[] a, string name, float fallback)
    {
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length && float.TryParse(a[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : fallback;
    }

    public static void Tick(PrototypeCarController car, string id)
    {
        if (!argsRead) ReadArgs();
        if (off) return;
        if (id != shownId) { shownId = id; ShowRig(); }
        if (id != R8 && id != Gt2) return;
        var h = car.transform.Find("Selected car - " + id);
        if (h == null) return;
        if (h != holder) { holder = h; Release(); nextTry = 0f; tries = 0; }
        if (renderer != null && filter.sharedMesh != mesh) { Release(); nextTry = Time.unscaledTime + 1f; }
        if (renderer == null)
        {
            if (Time.unscaledTime < nextTry || tries > 8) return;
            nextTry = Time.unscaledTime + 1f; tries++;
            try { Build(car.transform, h, id); }
            catch (Exception e) { Debug.LogException(e); tries = 99; }
            if (renderer == null) return;
        }
        if (Time.unscaledTime > nextHide) { nextHide = Time.unscaledTime + 1f; HideRig(car.transform); }
        var lights = car.GetComponent<NeonVehicleLightingSystem>();
        bool tail = lights != null && lights.PositionLightsOn, brake = testBrake || lights != null && lights.BrakeLightsOn;
        if (id == R8)
        {
            Glow(Part.Band, brake ? R8Tail * 1.6f : tail ? R8Tail : 0f);
            Glow(Part.Plate, brake ? .22f : tail ? .10f : 0f);
            Glow(Part.Chamber, brake ? 2.6f : tail ? .22f : 0f);
        }
        else
        {
            Glow(Part.Line, tail ? Gt2Tail : 0f);
            Glow(Part.Panel, tail ? Gt2Tail * .07f : 0f);
            Glow(Part.Chamber, brake ? 3.4f : 0f);
            Glow(Part.Frame, brake ? .10f : tail ? .05f : 0f);
        }
    }

    static void Glow(Part part, float g)
    {
        var m = mats[(int)part]; if (m == null) return;
        var e = new Color(g, .014f * g, .006f * g, 1f);
        if (m.GetColor("emissiveFactor") != e) m.SetColor("emissiveFactor", e);
        // NeonLampLensDetail (order 31500) forces one common level on every red segment; these sit behind a red cover.
        if (slot[(int)part] >= 0 && renderer.HasPropertyBlock()) renderer.SetPropertyBlock(null, slot[(int)part]);
    }

    static void Release()
    {
        if (filter != null && mesh != null && filter.sharedMesh == mesh && original != null) filter.sharedMesh = original;
        if (mesh != null) UnityEngine.Object.Destroy(mesh);
        for (int i = 0; i < mats.Length; i++) { if (mats[i] != null) UnityEngine.Object.Destroy(mats[i]); mats[i] = null; slot[i] = -1; }
        filter = null; renderer = null; mesh = null; original = null;
    }

    static readonly string[] RigParts = { "Left tail", "Right tail", "Left brake", "Right brake" };
    static void HideRig(Transform car)
    {
        var rig = car.Find("Vehicle lights"); if (rig == null) return;
        foreach (string n in RigParts)
        {
            var t = rig.Find(n); if (t == null) continue;
            foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true))
                if (!r.forceRenderingOff) { r.forceRenderingOff = true; hidden.Add(r); }
        }
    }
    static void ShowRig()
    {
        foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
        hidden.Clear();
    }

    // One vertex of the copy while it is cut.
    struct V { public Vector3 p, n; public Vector4 t; public Vector2 uv; public Color32 c; public Vector3 car; }
    static V Mix(V a, V b, float k) => new V
    {
        p = Vector3.LerpUnclamped(a.p, b.p, k), n = Vector3.LerpUnclamped(a.n, b.n, k).normalized,
        t = new Vector4(Mathf.Lerp(a.t.x, b.t.x, k), Mathf.Lerp(a.t.y, b.t.y, k), Mathf.Lerp(a.t.z, b.t.z, k), a.t.w),
        uv = Vector2.LerpUnclamped(a.uv, b.uv, k), c = Color32.Lerp(a.c, b.c, k), car = Vector3.LerpUnclamped(a.car, b.car, k)
    };

    sealed class Island
    {
        public readonly List<int> tris = new List<int>();   // triangle numbers
        public Vector2 uvMin = Vector2.one * 9f, uvMax = -Vector2.one * 9f; public Vector3 min = Vector3.one * 99f, max = -Vector3.one * 99f;
    }

    static void Build(Transform car, Transform h, string id)
    {
        MeshRenderer found = null; MeshFilter mf = null; Material src = null;
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
        {
            var m = r.sharedMaterial; if (m == null || r.sharedMaterials.Length != 1 || !m.HasProperty("emissiveFactor") || !m.HasProperty("baseColorFactor")) continue;
            bool match = id == R8 ? m.name.IndexOf("2023LightA_Material", StringComparison.Ordinal) >= 0 && r.name.IndexOf("Light_Geo_lodA", StringComparison.Ordinal) >= 0
                                  : m.name == "lights" && r.name.IndexOf("Light_Geo_lodA", StringComparison.Ordinal) >= 0;
            if (!match) continue;
            var f = r.GetComponent<MeshFilter>(); if (f == null || f.sharedMesh == null || !f.sharedMesh.isReadable) continue;
            found = r; mf = f; src = m; break;
        }
        if (found == null) return;
        var o = mf.sharedMesh; var pos = o.vertices; var nor = o.normals; var tan = o.tangents; var uv = o.uv; var col = o.colors32; var idx = o.triangles;
        if (uv.Length != pos.Length || nor.Length != pos.Length) return;
        bool hasTan = tan.Length == pos.Length, hasCol = col.Length == pos.Length;
        var toCar = car.worldToLocalMatrix * found.transform.localToWorldMatrix;
        var all = new List<V>(pos.Length + 2000);
        for (int i = 0; i < pos.Length; i++)
            all.Add(new V { p = pos[i], n = nor[i], t = hasTan ? tan[i] : default, uv = uv[i], c = hasCol ? col[i] : default, car = toCar.MultiplyPoint3x4(pos[i]) });
        int triCount = idx.Length / 3;
        bool Rear(int t) { Vector3 c = (all[idx[t * 3]].car + all[idx[t * 3 + 1]].car + all[idx[t * 3 + 2]].car) / 3f; return c.z < -1.2f && Mathf.Abs(c.x) > .3f; }

        // Texture islands of the rear faces: welded by position and UV.
        var ids = new Dictionary<(int, int, int, int, int), int>(); var weld = new int[pos.Length];
        for (int i = 0; i < pos.Length; i++)
        {
            var v = all[i]; var key = (Mathf.RoundToInt(v.car.x * 1e4f), Mathf.RoundToInt(v.car.y * 1e4f), Mathf.RoundToInt(v.car.z * 1e4f), Mathf.RoundToInt(v.uv.x * 1e4f), Mathf.RoundToInt(v.uv.y * 1e4f));
            if (!ids.TryGetValue(key, out int k)) { k = ids.Count; ids[key] = k; }
            weld[i] = k;
        }
        var parent = new int[ids.Count]; for (int i = 0; i < parent.Length; i++) parent[i] = i;
        int Root(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
        for (int t = 0; t < triCount; t++)
        {
            if (!Rear(t)) continue;
            int a = Root(weld[idx[t * 3]]);
            for (int j = 1; j < 3; j++) { int b = Root(weld[idx[t * 3 + j]]); if (a != b) parent[b] = a; }
        }
        var islands = new Dictionary<int, Island>();
        var part = new Part[triCount];
        for (int t = 0; t < triCount; t++)
        {
            if (!Rear(t)) continue;
            int k = Root(weld[idx[t * 3]]);
            if (!islands.TryGetValue(k, out var isl)) islands[k] = isl = new Island();
            isl.tris.Add(t);
            for (int j = 0; j < 3; j++)
            {
                var v = all[idx[t * 3 + j]]; var w = new Vector2(v.uv.x, 1f - v.uv.y);   // texture row from the top
                isl.uvMin = Vector2.Min(isl.uvMin, w); isl.uvMax = Vector2.Max(isl.uvMax, w);
                isl.min = Vector3.Min(isl.min, v.car); isl.max = Vector3.Max(isl.max, v.car);
            }
        }
        var lines = new List<Island>(); var plate = new List<Island>();
        foreach (var isl in islands.Values)
        {
            Part p = Part.Keep; Vector2 lo = isl.uvMin, hi = isl.uvMax; Vector3 size = isl.max - isl.min;
            if (id == R8)
            {
                if (lo.x > .9f && lo.y > .83f && hi.y < .87f) { p = Part.Plate; plate.Add(isl); }
                else if (lo.y > .22f && hi.y < .66f) p = Part.Chamber;
                else if (lo.x > .42f && hi.x < .48f && lo.y > .76f && hi.y < .79f) p = Part.Frame;
            }
            else
            {
                if (lo.y > .6005f && hi.y < .6035f && size.x > .25f && isl.tris.Count < 80) { p = Part.Line; lines.Add(isl); }
                else if (lo.y > .85f && hi.y < .905f && hi.x - lo.x < .75f) p = Part.Chamber;
                else if (lo.y > .51f && lo.y < .52f && hi.y < .552f && isl.tris.Count > 60) p = Part.Panel;
                else if (lo.y > .588f && hi.y < .604f) p = Part.Frame;
                else if (lo.y > .66f && hi.y < .75f) p = Part.Reflector;
            }
            foreach (int t in isl.tris) part[t] = p;
        }

        var sub = new List<int>[(int)Part.Count]; for (int i = 0; i < sub.Length; i++) sub[i] = new List<int>();
        var cutFrom = new Vector3[2]; var cutSize = new Vector3[2]; var haveSide = new bool[2];
        var lightPlate = new HashSet<int>();
        if (id == R8)
            for (int s = 0; s < 2; s++)
            {
                Island best = null;
                foreach (var isl in plate) if ((isl.min.x + isl.max.x > 0f) == (s == 1) && (best == null || isl.tris.Count > best.tris.Count)) best = isl;
                if (best == null) continue;
                haveSide[s] = true; cutFrom[s] = best.min; cutSize[s] = best.max - best.min;
                foreach (int t in best.tris) lightPlate.Add(t);   // its thin side walls (other islands) stay unlit
            }
        for (int t = 0; t < triCount; t++)
        {
            int a = idx[t * 3], b = idx[t * 3 + 1], c = idx[t * 3 + 2];
            if (part[t] != Part.Plate) { var l = sub[(int)part[t]]; l.Add(a); l.Add(b); l.Add(c); continue; }
            int side = all[a].car.x + all[b].car.x + all[c].car.x > 0f ? 1 : 0;
            if (!haveSide[side] || !lightPlate.Contains(t)) { var l = sub[(int)Part.Plate]; l.Add(a); l.Add(b); l.Add(c); continue; }
            CutPlate(all, a, b, c, cutFrom[side], cutSize[side], side == 1, sub[(int)Part.Band], sub[(int)Part.Plate]);
        }
        // The four light lines of the GT2 RS are 0.7 mm wide in the model: widened to 1.7 mm and lifted off the panel.
        if (lines.Count > 0)
        {
            float perMetre = 1f / Mathf.Max(1e-6f, toCar.MultiplyVector(Vector3.right).magnitude);
            foreach (var isl in lines)
            {
                var vs = new HashSet<int>(); foreach (int t in isl.tris) for (int j = 0; j < 3; j++) vs.Add(idx[t * 3 + j]);
                var list = new List<int>(vs); var moved = new Dictionary<int, V>();
                foreach (int i in list)
                {
                    int near = -1; float d = 9f;
                    foreach (int q in list) { float e = (all[q].car - all[i].car).sqrMagnitude; if (e > 1e-9f && e < d) { d = e; near = q; } }
                    if (near < 0) continue;
                    var v = all[i]; Vector3 across = all[i].p - all[near].p; float width = Mathf.Sqrt(d);
                    if (width < .004f) v.p += across.normalized * (Mathf.Max(0f, .0017f - width) * .5f * perMetre);
                    Vector3 lift = v.n; if (toCar.MultiplyVector(lift).z > 0f) lift = -lift;
                    v.p += lift * (.0009f * perMetre); moved[i] = v;
                }
                foreach (var kv in moved) all[kv.Key] = kv.Value;
            }
        }

        var mesh2 = new Mesh { name = o.name + " Heckleuchten", indexFormat = all.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
        mesh2.SetVertices(all.ConvertAll(v => v.p)); mesh2.SetNormals(all.ConvertAll(v => v.n)); mesh2.SetUVs(0, all.ConvertAll(v => v.uv));
        if (hasTan) mesh2.SetTangents(all.ConvertAll(v => v.t));
        if (hasCol) mesh2.SetColors(all.ConvertAll(v => v.c));
        var used = new List<Part>(); for (int i = 0; i < sub.Length; i++) if (i == 0 || sub[i].Count > 0) used.Add((Part)i);
        mesh2.subMeshCount = used.Count;
        var list2 = new Material[used.Count];
        for (int k = 0; k < used.Count; k++)
        {
            mesh2.SetTriangles(sub[(int)used[k]], k, false);
            slot[(int)used[k]] = k;
            list2[k] = used[k] == Part.Keep ? src : mats[(int)used[k]] = Make(src, used[k], id);
        }
        mesh2.RecalculateBounds();
        original = o; mesh = mesh2; filter = mf; renderer = found;
        mf.sharedMesh = mesh2; found.sharedMaterials = list2; nextHide = 0f;
        string info = ""; foreach (var p in used) info += " " + p + "=" + sub[(int)p].Count / 3;
        Debug.Log("Rear lamps " + id + ":" + info + " Inseln=" + islands.Count + " Linien=" + lines.Count);
    }

    static Material Make(Material src, Part p, string id)
    {
        var m = new Material(src) { name = src.name };   // same name: the lighting system selects its lamp meshes by it
        Color c = p == Part.Frame ? (id == R8 ? new Color(.60f, .02f, .02f) : new Color(1f, .03f, .03f))
                : p == Part.Band || p == Part.Plate ? new Color(.62f, .014f, .012f)
                : p == Part.Chamber ? (id == R8 ? new Color(.80f, .025f, .02f) : new Color(.75f, .025f, .02f))
                : p == Part.Line ? new Color(.9f, .05f, .04f) : p == Part.Panel ? new Color(1f, .10f, .09f) : new Color(.95f, .03f, .03f);
        c.a = 1f; m.SetColor("baseColorFactor", c);
        if (m.HasProperty("roughnessFactor")) m.SetFloat("roughnessFactor", .9f);   // behind the cover: no sun sparkles, no pale sheen
        if (m.HasProperty("metallicFactor")) m.SetFloat("metallicFactor", 0f);
        if (p == Part.Reflector) return m;
        m.EnableKeyword("_EMISSIVE"); m.SetColor("emissiveFactor", Color.black);
        if (p == Part.Chamber && m.HasProperty("emissiveTexture") && m.HasProperty("baseColorTexture")) m.SetTexture("emissiveTexture", m.GetTexture("baseColorTexture"));
        return m;
    }

    // R8 light plate: which part of it lights up with the tail light. Coordinates normalised to the plate
    // (u: centre of the car -> outside, w: bottom -> top), measured on the model and the reference photo.
    static readonly float[] ColumnEdge = { .6952f, .7406f, .7914f };                 // car-model x of the column borders
    static readonly Vector2[] BandFrom = { new Vector2(.369f, .7354f), new Vector2(.695f, .7672f), new Vector2(.7406f, .7246f), new Vector2(.7914f, .7623f) };
    static readonly Vector2[] BandTo = { new Vector2(.695f, .7263f), new Vector2(.7406f, .7672f), new Vector2(.7914f, .7246f), new Vector2(.829f, .7600f) };
    static void CutPlate(List<V> all, int a, int b, int c, Vector3 from, Vector3 size, bool right, List<int> band, List<int> rest)
    {
        // Model coordinates (x outward, y up) of a vertex from its place inside the plate.
        Vector2 Model(V v)
        {
            float u = (v.car.x - from.x) / Mathf.Max(1e-5f, size.x); if (!right) u = 1f - u;
            return new Vector2(Mathf.Lerp(.367f, .829f, u), Mathf.LerpUnclamped(.703f, .783f, (v.car.y - from.y) / Mathf.Max(1e-5f, size.y)));
        }
        var poly = new List<V> { all[a], all[b], all[c] };
        for (int col = 0; col < 4 && poly.Count >= 3; col++)
        {
            List<V> here = poly;
            if (col < 3) { float e = ColumnEdge[col]; Split(poly, v => e - Model(v).x, out here, out poly); } else poly = new List<V>();
            if (here.Count < 3) continue;
            Vector2 f = BandFrom[col], g = BandTo[col]; float slope = (g.y - f.y) / (g.x - f.x);
            Split(here, v => { var m = Model(v); return f.y + (m.x - f.x) * slope - m.y; }, out var lit, out var dark);
            Emit(all, lit, band); Emit(all, dark, rest);
        }
    }
    static void Emit(List<V> all, List<V> poly, List<int> to)
    {
        if (poly.Count < 3) return;
        int first = all.Count; all.AddRange(poly);
        for (int i = 1; i + 1 < poly.Count; i++) { to.Add(first); to.Add(first + i); to.Add(first + i + 1); }
    }
    static void Split(List<V> poly, Func<V, float> inside, out List<V> plus, out List<V> minus)
    {
        plus = new List<V>(); minus = new List<V>();
        for (int i = 0; i < poly.Count; i++)
        {
            V p = poly[i], q = poly[(i + 1) % poly.Count]; float dp = inside(p), dq = inside(q);
            if (dp >= 0f) plus.Add(p); else minus.Add(p);
            if (dp >= 0f != dq >= 0f) { var m = Mix(p, q, dp / (dp - dq)); plus.Add(m); minus.Add(m); }
        }
    }
}
