using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Cabins whose model names its materials by what they are ("Leather Blue", "Alcantara Black", ...)
// but paints them as flat colours: each named material gets the matching real surface from
// NeonCabinOverhaul (grain/weave via normal + roughness maps, box-projected at real scale). Coloured
// upholstery keeps the model's colour on the surface's grain. Then baked vertex occlusion and a cabin
// reflection probe. Only cabin parts (classified by NeonCabinLighting) are touched.
// First car: BMW M4 G82 (24.11.2026). -neon-named-off disables it.
public sealed class NeonCabinNamed : MonoBehaviour
{
    // Kind "Tune": material-only change (no new UVs needed): Tint/Metal/Rough on a copy of the model's material.
    // Not: renderer names the rule leaves alone.
    sealed class Rule { public string Prefix, Kind; public bool KeepColour; public float Gain = 1f; public Color Tint; public float Metal, Rough; public string[] Not; public bool Plain; public string Part; public float Scale = 1f; }   // Scale: pattern density x   // Part: only renderers whose name contains it   // Plain: drop the colour texture (Tune)
    static readonly Dictionary<string, Rule[]> Cars = new Dictionary<string, Rule[]>
    {
        { "bmw_m4_g82", new[] {
            new Rule { Prefix = "Leather Blue", Kind = "Glattleder", KeepColour = true },
            new Rule { Prefix = "Leather Perforated Black", Kind = "Glattleder" },
            new Rule { Prefix = "Leather Black", Kind = "Glattleder" },
            new Rule { Prefix = "Alcantara Yellow", Kind = "Alcantara", KeepColour = true, Gain = .9f },
            new Rule { Prefix = "Alcantara Black", Kind = "Alcantara" },
            new Rule { Prefix = "Matte Plastic Interior", Kind = "Softtouch" },
            new Rule { Prefix = "Carbon Fiber Interior", Kind = "Carbon" },
            new Rule { Prefix = "Carbon Fiber Glossy", Kind = "Carbon" },
            new Rule { Prefix = "Satin Interior", Kind = "Alu gebuerstet" },
            new Rule { Prefix = "Black gloss", Kind = "Klavierlack" },
        } },
        // BMW M4 F82 (24.11.2026): the trim the real car has in "Pearl Chrome" (wheel spokes, shifter surround,
        // dash and door accent strips, iDrive ring) was flat light-grey plastic -> satin dark chrome. The carbon
        // trim had weave relief but no weave colour -> real carbon. The dashboard top ("Black gloss", rough .78)
        // is stitched leatherette on the real car -> soft-touch grain. Leather/Alcantara already have Phase2 maps.
        { "bmw_m4_f82", new[] {
            new Rule { Prefix = "Satin Interior", Kind = "Tune", Tint = new Color(.62f, .63f, .66f, 1f), Metal = .75f, Rough = .34f },   // fully metallic read black (dark cabin reflections)
            new Rule { Prefix = "Carbon Fiber Interior", Kind = "Carbon", Not = new[] { "Mesh.256" } },   // Mesh.256: wheel hub/button housings
            new Rule { Prefix = "Black gloss", Kind = "Softtouch" },
        } },
        // BMW M3 E46 (25.11.2026): the model's cabin atlas is very dark (everything read as one black mass) and its trim
        // is pure white. Real car: black leather with a visible sheen, grey "Titan Shadow"/aluminium trim on dash,
        // doors, console and the lower wheel spoke. Material-only (the atlas carries the button symbols).
        { "bmw_m3_e46", new[] {
            // Satin silver paint, not mirror metal: a metallic surface mirrored the dark cabin and read black (wheel spoke).
            // Part photo (25.11.): door pulls, dash strip and shifter surround are "metal" and stand in the sun (read white
            // at .6); the lower wheel spoke is the same material but sits in the shade of the rim (read black).
            new Rule { Part = "steering_wheel", Prefix = "metal", Kind = "Tune", Tint = new Color(.82f, .83f, .86f, 1f), Metal = .1f, Rough = .42f },
            new Rule { Prefix = "metal", Kind = "Tune", Tint = new Color(.30f, .31f, .33f, 1f), Metal = .15f, Rough = .42f },
            new Rule { Prefix = "reflector_cp", Kind = "Tune", Tint = new Color(.56f, .57f, .60f, 1f), Metal = .15f, Rough = .42f },   // door pulls, trim pieces: were pure white
            new Rule { Prefix = "bump_leather", Kind = "Tune", Tint = new Color(1.9f, 1.9f, 1.95f, 1f), Metal = 0f, Rough = .46f },
            // Real box-projected surfaces (Nappa, Glattleder, Alcantara, Teppich) were tried on 25.11.: the low-poly seats and
            // pillars became faceted and blotchy -> material-only; the grain comes from NeonE46 (tiled normal map).
            new Rule { Prefix = "leather", Kind = "Tune", Tint = new Color(1.55f, 1.55f, 1.6f, 1f), Metal = 0f, Rough = .42f },
            new Rule { Prefix = "plastic", Kind = "Tune", Tint = new Color(1.7f, 1.7f, 1.75f, 1f), Metal = 0f, Rough = .58f },
            new Rule { Prefix = "mottled", Kind = "Tune", Tint = new Color(1.7f, 1.7f, 1.75f, 1f), Metal = 0f, Rough = .7f },
            new Rule { Prefix = "cloth", Kind = "Tune", Tint = new Color(1.8f, 1.8f, 1.8f, 1f), Metal = 0f, Rough = .95f },
            new Rule { Prefix = "headliner", Kind = "Tune", Tint = new Color(1.8f, 1.8f, 1.8f, 1f), Metal = 0f, Rough = .9f },
        } },
        // BMW M5 F90 (24.11.2026): the donor cabin paints its trim as plain colours (1x1 textures). Real surfaces:
        // aluminium trim, piano black console, carbon, soft-touch plastics; chrome parts were matte (rough .9-1).
        { "bmw_m5_f90", new[] {
            new Rule { Prefix = "INT_metal", Kind = "AluAnthrazit" },   // bright brushed alu read white on spokes and paddles
            new Rule { Prefix = "int_ao2_pianoblack", Kind = "Klavierlack" },
            new Rule { Prefix = "shinblack", Kind = "Klavierlack" },
            new Rule { Prefix = "INT_CARBON_3", Kind = "Carbon" },
            new Rule { Prefix = "interplastic_001", Kind = "Softtouch" },
            new Rule { Prefix = "BASEBLACK", Kind = "Softtouch" },
            new Rule { Prefix = "INT_Decals_PLASTIC_Std_001", Kind = "Softtouch" },
            new Rule { Prefix = "CHROMEY", Kind = "Tune", Tint = new Color(.30f, .31f, .33f, 1f), Metal = .35f, Rough = .42f },   // satin grey: as metal it mirrored the sky and read white (lower wheel spoke)
            new Rule { Prefix = "darkchrome", Kind = "Tune", Tint = Color.white, Metal = .85f, Rough = .30f },
            new Rule { Prefix = "int_chrome", Kind = "Tune", Tint = Color.white, Metal = .85f, Rough = .25f },
            new Rule { Prefix = "INT_DOOR_CHROME", Kind = "Tune", Tint = Color.white, Metal = .85f, Rough = .25f },
            // Steering wheel: pad was a flat black blob (lighter, some sheen), the lower spoke trim pure white
            // (satin silver as on the real M wheel), the stitched ring round the hub is not on the real car (dark).
            new Rule { Prefix = "Rim_Blurred", Kind = "Tune", Tint = new Color(.16f, .16f, .17f, 1f), Metal = 0f, Rough = .48f, Plain = true },
            // The pure white shapes seen through the wheel are the pedals ("originalskin") -> dark metal.
            // White frame left of the pedals: the foot rest (ID photo, 24.11.2026; its 1x1 texture is white).
            new Rule { Prefix = "matte__ff666666", Kind = "Tune", Tint = new Color(.13f, .13f, .14f, 1f), Metal = .4f, Rough = .45f, Plain = true },
            new Rule { Prefix = "originalskin", Kind = "Tune", Tint = new Color(.30f, .30f, .32f, 1f), Metal = .6f, Rough = .4f, Plain = true },   // owner: wheel brighter (24.11.2026)
            // Identified with the ID close-up (24.11.2026): the thick patterned ring round the hub is "2___Default_001"
            // (real car: a thin dark ring), the paddles are "int_ao2_plstic" (pale grey -> dark).
            new Rule { Prefix = "2___Default_001", Kind = "Tune", Tint = new Color(.10f, .10f, .11f, 1f), Metal = .3f, Rough = .45f },
            new Rule { Prefix = "int_ao2_plstic", Kind = "Tune", Tint = new Color(.34f, .34f, .36f, 1f), Metal = .5f, Rough = .4f },
            new Rule { Prefix = "steer_stiches_unused", Kind = "Tune", Tint = new Color(.10f, .10f, .11f, 1f), Metal = 0f, Rough = .8f },
        } },
        // Mercedes S65 W222 (24.11.2026): well modelled cabin in plain colours. Box-projected grain made its large
        // smooth, low-poly curves (wheel rim, seats) look faceted and patchy, so the surfaces stay the model's own:
        // only sheen (leather less chalky), satin silver wheel buttons, and the baked occlusion.
        { "mercedes_s65_w222", new[] {
            // Owner (24.11.2026): cockpit and wheel did not look like an S65 AMG (everything flat beige-pink).
            // Real two-tone trim: black wheel and black dashboard, seats and doors stay in the model's brown/beige.
            new Rule { Part = "steer", Prefix = "sw222_amg_texture28", Kind = "Tune", Tint = new Color(.115f, .115f, .12f, 1f), Metal = 0f, Rough = .44f },
            new Rule { Part = "steer", Prefix = "sw222_ammg_alcantara", Kind = "Tune", Tint = new Color(.115f, .115f, .12f, 1f), Metal = 0f, Rough = .44f },
            new Rule { Part = "steer", Prefix = "sw222_amg_texture30", Kind = "Tune", Tint = new Color(.115f, .115f, .12f, 1f), Metal = 0f, Rough = .44f },
            new Rule { Part = "dash", Prefix = "sw222_amg_texture28", Kind = "Tune", Tint = new Color(.085f, .085f, .09f, 1f), Metal = 0f, Rough = .52f },
            new Rule { Part = "dash", Prefix = "sw222_interior", Kind = "Tune", Tint = new Color(.085f, .085f, .09f, 1f), Metal = 0f, Rough = .52f },
            new Rule { Part = "dash", Prefix = "sw222_amg_texture30", Kind = "Tune", Tint = new Color(.085f, .085f, .09f, 1f), Metal = 0f, Rough = .52f },
            new Rule { Prefix = "sw222_amg_texture28", Kind = "Tune", KeepColour = true, Metal = 0f, Rough = .52f },
            new Rule { Prefix = "sw222_amg_texture30", Kind = "Tune", KeepColour = true, Metal = 0f, Rough = .50f },
            new Rule { Prefix = "sw222_interior", Kind = "Tune", KeepColour = true, Metal = 0f, Rough = .55f },
            new Rule { Prefix = "sw222_amg_texture26_alt", Kind = "Tune", Tint = new Color(.45f, .46f, .48f, 1f), Metal = .7f, Rough = .35f },
            new Rule { Prefix = "sw222_amg_texture46", Kind = "Tune", Tint = new Color(.50f, .51f, .53f, 1f), Metal = .7f, Rough = .35f },   // wheel button panels: white -> satin silver
        } },
        // Lamborghini Aventador SVJ (27.11.2026, owner: cabin "nicht schoen"). Real car: black Alcantara dash, doors,
        // wheel rim and seat centres, matte carbon console/door trims, dark carpet, satin dark metal accents.
        // The model: white carpet, 90 % white console surround, grey plastics, the dash top in body paint
        // (NeonCabinSvj moves those paint triangles into Alcantara parts first).
        { "lamborghini_svj", new[] {
            new Rule { Prefix = "clotch_int", Kind = "Alcantara" },
            new Rule { Prefix = "leather", Kind = "Alcantara" },
            // first photo test: the weave read ~2 cm on the large door panels; real twill shows ~5-8 mm diamonds
            new Rule { Prefix = "carbon_inside_door_panels", Kind = "Carbon", Scale = 2.2f },
            new Rule { Prefix = "carbon_front", Kind = "Carbon", Scale = 2.2f },
            new Rule { Prefix = "carbon_int", Kind = "Carbon", Scale = 2.2f },
            new Rule { Prefix = "grey_env_int", Kind = "Carbon", Scale = 2.2f },
            new Rule { Prefix = "carpet", Kind = "Tune", Tint = new Color(.10f, .10f, .105f, 1f), Metal = 0f, Rough = 1f },
            new Rule { Prefix = "plastic_int", Kind = "Softtouch" },
            new Rule { Prefix = "plastic_flat", Kind = "Tune", Tint = new Color(.07f, .07f, .075f, 1f), Metal = 0f, Rough = .55f },
            new Rule { Prefix = "trim_int", Kind = "Tune", Tint = new Color(.20f, .205f, .215f, 1f), Metal = .55f, Rough = .38f },
            new Rule { Prefix = "metal_shifters", Kind = "AluAnthrazit" },
        } },
    };
    // Geometry owned by other systems (animated needles, split steering controls, LOD-protected optics):
    // materials may change, meshes stay theirs (no rebuild, no AO copy).
    static readonly Dictionary<string, HashSet<string>> Owned = new Dictionary<string, HashSet<string>>
    {
        { "bmw_m4_f82", new HashSet<string> { "Mesh.295", "Mesh.043", "Mesh.261", "Mesh.327", "Mesh.205", "Mesh.222", "Mesh.303", "Mesh.113", "Mesh.120", "Mesh.087", "Mesh.088", "Mesh.097" } },
    };
    static bool IsOwned(string id, Renderer r) =>
        r.name.IndexOf("steering controls", StringComparison.Ordinal) >= 0 || r.name.IndexOf("steering donor", StringComparison.Ordinal) >= 0 || r.name.IndexOf("pointer", StringComparison.Ordinal) >= 0 || r.name.IndexOf("needle", StringComparison.OrdinalIgnoreCase) >= 0 ||
        r.name.StartsWith("F82 Phase2 fixed parts", StringComparison.Ordinal) || (Owned.TryGetValue(id, out var set) && set.Contains(r.name));
    public static string Status = "";
    static bool off;
    PrototypeCarController car; float nextCheck; bool busy;
    readonly Dictionary<string, Material> tinted = new Dictionary<string, Material>();

    void Awake() { off = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-named-off") >= 0; }

    public static bool Handles(string id) => !off && id != null && Cars.ContainsKey(id);

    void LateUpdate()
    {
        if (off || busy || Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .5f;
        if (!NeonCabinOverhaul.SurfacesReady) return;
        if (car == null) car = FindAnyObjectByType<PrototypeCarController>();
        if (car == null) return;
        var sel = car.GetComponent<VillaVehicleSelection>();
        string id = sel != null ? sel.ActiveVehicleId : null;
        if (id == null || !Cars.TryGetValue(id, out var rules)) return;
        var holder = car.transform.Find("Selected car - " + id);
        if (holder == null || holder.Find(id + " cabin upgrade") != null) return;
        if (id == NeonCabinSvj.Id && !NeonCabinSvj.Ready(holder)) return;
        int lit = 0; foreach (var r in holder.GetComponentsInChildren<Renderer>(false)) if (r.lightProbeUsage == LightProbeUsage.CustomProvided) lit++;
        if (lit < 10) return;
        Upgrade(holder, id, rules);
    }

    static Rule Find(Rule[] rules, Material m, string renderer)
    {
        if (m == null) return null;
        foreach (var r in rules)
        {
            if (!m.name.StartsWith(r.Prefix, StringComparison.Ordinal)) continue;
            if (r.Part != null && renderer.IndexOf(r.Part, StringComparison.OrdinalIgnoreCase) < 0) continue;   // next rule may fit
            return r.Not != null && Array.IndexOf(r.Not, renderer) >= 0 ? null : r;
        }
        return null;
    }

    // Material-only rules: swap in a tuned copy of the model's material (same UVs, same mesh).
    bool Tune(Renderer r, Rule[] rules, Dictionary<string, int> counts)
    {
        var mats = r.sharedMaterials; bool any = false;
        for (int s = 0; s < mats.Length; s++)
        {
            var rule = Find(rules, mats[s], r.name);
            if (rule == null || rule.Kind != "Tune") continue;
            string key = "tune|" + rule.Part + "|" + rule.Prefix + "|" + mats[s].name;
            if (!tinted.TryGetValue(key, out var t) || t == null)
            {
                t = new Material(mats[s]) { name = "Tuned " + mats[s].name };
                if (!rule.KeepColour && t.HasProperty("baseColorFactor")) t.SetColor("baseColorFactor", rule.Tint);
                if (rule.Plain && t.HasProperty("baseColorTexture")) t.SetTexture("baseColorTexture", Texture2D.whiteTexture);
                if (rule.Plain && t.HasProperty("emissiveFactor")) t.SetColor("emissiveFactor", Color.black);
                if (t.HasProperty("metallicFactor")) t.SetFloat("metallicFactor", rule.Metal);
                if (t.HasProperty("roughnessFactor")) t.SetFloat("roughnessFactor", rule.Rough);
                tinted[key] = t;
            }
            mats[s] = t; any = true; counts["Tune " + rule.Prefix] = counts.TryGetValue("Tune " + rule.Prefix, out int c0) ? c0 + 1 : 1;
        }
        if (any) r.sharedMaterials = mats;
        return any;
    }

    Material Surface(Rule rule, Material src)
    {
        var baseMat = NeonCabinOverhaul.SurfaceMaterial(rule.Kind, src);
        if (baseMat == null || !rule.KeepColour) return baseMat;
        string key = rule.Prefix + "|" + src.name;
        if (tinted.TryGetValue(key, out var t) && t != null) return t;
        // Model colour on the surface's grain: plain white colour map, the model's base colour as tint.
        t = new Material(baseMat) { name = "Overhaul satin " + rule.Kind + " " + rule.Prefix };
        Color c = src.HasProperty("baseColorFactor") ? src.GetColor("baseColorFactor") : Color.white;
        if (t.HasProperty("baseColorTexture")) t.SetTexture("baseColorTexture", Texture2D.whiteTexture);
        if (t.HasProperty("baseColorFactor")) t.SetColor("baseColorFactor", new Color(c.r * rule.Gain, c.g * rule.Gain, c.b * rule.Gain, 1f));
        if (t.HasProperty("_BaseMap")) t.SetTexture("_BaseMap", Texture2D.whiteTexture);
        if (t.HasProperty("_BaseColor")) t.SetColor("_BaseColor", new Color(c.r * rule.Gain, c.g * rule.Gain, c.b * rule.Gain, 1f));
        tinted[key] = t;
        return t;
    }

    async void Upgrade(Transform holder, string id, Rule[] rules)
    {
        busy = true;
        try
        {
            new GameObject(id + " cabin upgrade").transform.SetParent(holder, false);
            var targets = new List<Renderer>(); var occluders = new List<Renderer>(); var counts = new Dictionary<string, int>();
            int changed = 0;
            // F82: its LOD system may have a lower level installed; cabin copies are made from level 0
            // (the LOD system then leaves those filters alone - it relinquishes filters others replaced).
            var lod = holder.GetComponent<NeonF82GraphicsLod>();
            foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer) || !r.enabled) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var mats = r.sharedMaterials;
                bool opaque = true; foreach (var m in mats) if (m == null || m.renderQueue >= 2500) opaque = false;
                if (opaque) occluders.Add(r);
                if (!opaque || r.lightProbeUsage != LightProbeUsage.CustomProvided) continue;
                // door shells with body paint (M5, G82 27.11.2026): no cabin surfaces, no cabin AO/probe on the paint
                bool paintShell = false; foreach (var m in mats) if (NeonDoorShells.Paint(m)) paintShell = true;
                if (paintShell) continue;
                bool gltf = true; foreach (var m in mats) if (m.shader == null || !m.shader.name.StartsWith("Shader Graphs/glTF", StringComparison.Ordinal)) gltf = false;
                if (!gltf) continue;
                bool tuned = Tune(r, rules, counts);
                if (IsOwned(id, r))
                {
                    // Owned geometry (e.g. the split steering wheel): no new UVs, but plain metal/lacquer surfaces
                    // do not need them - swap the material only.
                    var om = r.sharedMaterials; bool swapped = false;
                    for (int s2 = 0; s2 < om.Length; s2++)
                    {
                        var rule = Find(rules, om[s2], r.name);
                        if (rule == null || (rule.Kind != "Alu gebuerstet" && rule.Kind != "AluAnthrazit" && rule.Kind != "Klavierlack" && rule.Kind != "Chrom satiniert")) continue;
                        var sm = NeonCabinOverhaul.SurfaceMaterial(rule.Kind, om[s2]); if (sm == null) continue;
                        om[s2] = sm; swapped = true;
                    }
                    if (swapped) r.sharedMaterials = om;
                    if (tuned || swapped) changed++;
                    continue;
                }
                var src = lod != null ? lod.MeshForLevel(mf, 0) : mf.sharedMesh;
                if (src == null || !src.isReadable) src = mf.sharedMesh;
                bool rebuilt = Rebuild(r, mf, src, holder, rules, counts);
                if (rebuilt || tuned) changed++;
                // Own copy of level 0 even if a lower LOD level is installed right now (else the LOD system keeps
                // swapping that filter, also during the AO bake).
                if (!rebuilt) { var copy = Instantiate(src); copy.name = src.name + " Kabine"; mf.sharedMesh = copy; }
                targets.Add(r);
            }
            AddProbe(holder, targets);
            string list = ""; foreach (var kv in counts) list += kv.Key + " " + kv.Value + ", ";
            Status = changed + " Teile neu bezogen (" + list.TrimEnd(',', ' ') + "), " + targets.Count + " Kabinenteile";
            Debug.Log(id + " cabin upgrade " + Status);
            await NeonCabinAoBake.Bake(holder, occluders, targets);
            Status += "; AO " + NeonCabinAoBake.Status;
            Debug.Log(id + " cabin upgrade AO " + NeonCabinAoBake.Status);
        }
        catch (Exception e) { Status = "Fehler: " + e.Message; Debug.LogException(e); }
        finally { busy = false; }
    }

    // Unwelded copy: sub-meshes whose material has a rule get box-projected UVs and the surface material.
    bool Rebuild(Renderer r, MeshFilter mf, Mesh src, Transform holder, Rule[] rules, Dictionary<string, int> counts)
    {
        var mats = r.sharedMaterials;
        var hit = new Rule[mats.Length]; bool any = false;
        for (int s = 0; s < mats.Length && s < src.subMeshCount; s++)
        {
            hit[s] = Find(rules, mats[s], r.name);
            if (hit[s] != null && hit[s].Kind == "Tune") hit[s] = null;
            if (hit[s] != null) any = true;
        }
        if (!any) return false;
        var v = src.vertices; var nrm = src.normals; var uv = src.uv;
        bool hasN = nrm != null && nrm.Length == v.Length, hasUv = uv != null && uv.Length == v.Length;
        Transform t = r.transform;
        var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nu = new List<Vector2>(); var subs = new List<int[]>(); var newMats = new List<Material>();
        for (int s = 0; s < src.subMeshCount && s < mats.Length; s++)
        {
            var tri = src.GetTriangles(s); var idx = new int[tri.Length];
            Material use = hit[s] != null ? Surface(hit[s], mats[s]) : null;
            float tiles = use != null ? NeonCabinOverhaul.Tiles(hit[s].Kind) * hit[s].Scale : 0f;
            for (int k = 0; k < tri.Length; k++)
            {
                int i = tri[k]; idx[k] = nv.Count; nv.Add(v[i]); nn.Add(hasN ? nrm[i] : Vector3.up);
                if (use != null)
                {
                    Vector3 p = holder.InverseTransformPoint(t.TransformPoint(v[i]));
                    Vector3 d = hasN ? holder.InverseTransformDirection(t.TransformDirection(nrm[i])) : Vector3.up;
                    nu.Add(NeonCabinOverhaul.BoxProject(p, d, tiles));
                }
                else nu.Add(hasUv ? uv[i] : Vector2.zero);
            }
            subs.Add(idx); newMats.Add(use ?? mats[s]);
            if (use != null) counts[hit[s].Kind] = counts.TryGetValue(hit[s].Kind, out int c0) ? c0 + 1 : 1;
        }
        var mesh = new Mesh { name = src.name + " Kabine" };
        if (nv.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(nv); mesh.SetNormals(nn); mesh.SetUVs(0, nu);
        mesh.subMeshCount = subs.Count;
        for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s, false);
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        mf.sharedMesh = mesh; r.sharedMaterials = newMats.ToArray();
        return true;
    }

    static void AddProbe(Transform holder, List<Renderer> parts)
    {
        if (holder.Find("Cabin reflection probe") != null) return;
        var go = new GameObject("Cabin reflection probe"); go.transform.SetParent(holder, false);
        go.transform.localPosition = new Vector3(0f, .2f, -.2f);
        var probe = go.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
        probe.resolution = 64; probe.hdr = true; probe.boxProjection = true; probe.importance = 10;
        probe.size = new Vector3(1.6f, 1.1f, 2.6f); probe.center = Vector3.zero;
        probe.nearClipPlane = .02f; probe.farClipPlane = 60f; probe.shadowDistance = 0f;
        probe.RenderProbe();
        foreach (var r in parts) r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
    }
}
