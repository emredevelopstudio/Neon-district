using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Porsche 911 GT3 RS (992): the body rode about 20 cm above the tyres (real car: 2-3 cm). The
// chassis is lowered the same way the workshop ride-height option does it, only further: the
// suspension's wheel mounts move up in the chassis (NeonTuningProfile baseline centre), so body,
// lights, effects and camera all come down together and stay aligned. The wheel models follow
// the physical wheels. Other cars get their original baseline back the frame they are selected.
// -neon-gt3-drop <m> sets the amount (0 = off).
[DefaultExecutionOrder(32000)]
public sealed class NeonGt3Stance : MonoBehaviour
{
    public const string Id = "porsche_911_gt3_rs_992";
    public static float Drop = .14f;
    // Further cars with the same fault (body riding far above the tyres), measured from side photos.
    // BMW M8: 24 cm gap above the tyres -> 20 cm lower (24.11.2026).
    // Porsche 911 GT2 RS: ~16 cm gap -> 14 cm lower, like the GT3 RS (24.11.2026).
    // 24.11.2026, evening: all drops except the GT3 RS are 0 again. The gaps noted below were measured on photos of a
    // frozen, hovering car with fully extended suspension; standing on the ground (QA -neon-stand) the suspension
    // is compressed ~18 cm, every car sits right at stock height and the lowered ones had tyres through the fenders.
    static float DropFor(string id) => id == Id ? Drop : id == "bmw_m8_f92" ? M8Drop : id == "porsche_911_gt2_rs" ? Gt2Drop : id == "bmw_m4_g82" ? G82Drop : id == "bmw_m4_f82" ? F82Drop : id == "bmw_m5_f90" ? M5Drop : id == "mercedes_s65_w222" ? S65Drop : id == "audi_r8_v10_gt" ? R8Drop : 0f;
    // Audi R8 V10 GT: 21/20 cm gap front/rear (scaled by the tyre height) -> 17 cm lower (24.11.2026).
    public static float R8Drop = 0f;
    // Mercedes S65 W222: ~29 cm gap above the tyres (suspension visible) -> 24 cm lower (24.11.2026).
    public static float S65Drop = 0f;
    // BMW M5 F90: ~16 cm gap (on top of the model's own 9 cm body drop) -> 13 cm lower (24.11.2026).
    public static float M5Drop = 0f;
    // BMW M4 F82: ~12 cm gap -> 9 cm lower (24.11.2026).
    public static float F82Drop = 0f;
    // BMW M4 G82: ~16 cm gap -> 15 cm lower (24.11.2026).
    public static float G82Drop = 0f;
    public static float Gt2Drop = 0f;
    public static float M8Drop = 0f;
    string loweredId;
    public static string Status = "";
    static readonly FieldInfo BaseField = typeof(NeonTuningProfile).GetField("baseSuspension", BindingFlags.Instance | BindingFlags.NonPublic);
    PrototypeCarController car; VillaVehicleSelection selection; NeonTuningProfile tuning;
    bool lowered; Transform holder; readonly Transform[] pivots = new Transform[4];

    void Awake()
    {
        var a = Environment.GetCommandLineArgs(); int k = Array.IndexOf(a, "-neon-gt3-drop");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out Drop);
        k = Array.IndexOf(a, "-neon-g82-drop");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out G82Drop);
        k = Array.IndexOf(a, "-neon-g82-tail");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out G82TailOff);
        k = Array.IndexOf(a, "-neon-f82-drop");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out F82Drop);
        F82Lci = Array.IndexOf(a, "-neon-f82-lci") >= 0;   // experiment only: no LCI lamp model available, owner chose the standard lamps
        k = Array.IndexOf(a, "-neon-f82-glass");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out F82RedGlass);
        k = Array.IndexOf(a, "-neon-f82-lcibar");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out F82LciBar);
        k = Array.IndexOf(a, "-neon-f82-tail");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out F82TailGlow);
        k = Array.IndexOf(a, "-neon-r8-drop");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out R8Drop);
        k = Array.IndexOf(a, "-neon-s65-drop");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out S65Drop);
        k = Array.IndexOf(a, "-neon-m5-drop");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out M5Drop);
        k = Array.IndexOf(a, "-neon-m5-tail");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out M5TailOff);
        k = Array.IndexOf(a, "-neon-gt2-drop");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out Gt2Drop);
        k = Array.IndexOf(a, "-neon-m8-tail");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out M8TailOff);
        k = Array.IndexOf(a, "-neon-m8-drop");
        if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out M8Drop);
    }

    void LateUpdate()
    {
        if (car == null) { car = FindAnyObjectByType<PrototypeCarController>(); if (car == null) return; selection = car.GetComponent<VillaVehicleSelection>(); tuning = car.GetComponent<NeonTuningProfile>(); }
        if (selection == null) return;
        if (selection.ActiveVehicleId == Id || selection.ActiveVehicleId == "bmw_m5_f90" || selection.ActiveVehicleId == "mercedes_s65_w222") TailLamps();
        if (selection.ActiveVehicleId == "bmw_m5_f90") M5TailLamps();
        if (selection.ActiveVehicleId == "mercedes_s65_w222") S65TailLamps();
        if (selection.ActiveVehicleId == "bmw_m8_f92") M8TailLamps();
        if (selection.ActiveVehicleId == "bmw_m4_g82") G82TailLamps();
        if (selection.ActiveVehicleId == "bmw_m4_f82") F82TailLamps();
        NeonRearLamps.Tick(car, selection.ActiveVehicleId);
        if (BaseField == null || tuning == null) return;
        string id = selection.ActiveVehicleId;
        string want = tuning.VehicleId == id && DropFor(id) > 0f ? id : null;
        if (want != loweredId)
        {
            if (lowered) Set(false, 0f);
            if (want != null) Set(true, DropFor(want));
            loweredId = lowered ? want : null;
        }
        if (lowered) { Hold(DropFor(loweredId)); AlignWheels(loweredId); }
    }

    // Lights on: the two red road-reflection spots started inside the light bar and painted two red
    // blobs on the bumper below -> moved out behind the bumper (as the lighting system does for the Supra).
    Transform rig;
    void TailLamps()
    {
        var r = car.transform.Find("Vehicle lights");
        if (r == null || r == rig) return;
        rig = r;
        foreach (Transform c in r)
            if (c.name.EndsWith(" tail road reflection", StringComparison.Ordinal)) c.localPosition += new Vector3(0f, -.10f, -.24f);
    }

    // BMW M8 rear lamps with the lights off read as saturated red blocks; on the real car the lenses
    // are smoked dark red and the L-shaped light guides behind them are only just visible.
    // M8RearGuideAppearance recolours the guide every frame by light state and the lens is a fixed
    // translucent red, so this runs after it (execution order 32000) and only while all rear lamps
    // are off: lit states keep their original look.
    // Off look between the darkest version (0) and the model's original red (1); 24.11.: 0 was "zu dunkel".
    public static float M8TailOff = .7f;   // 24.11.: Variante B gewaehlt
    static readonly Color M8LensDark = new Color(.06f, .006f, .006f, .55f), M8GuideDark = new Color(.10f, .006f, .006f, 1f), M8GuideRed = new Color(.20f, .003f, .003f, 1f);
    Transform m8Holder; readonly List<Material> m8Lens = new List<Material>(), m8Guide = new List<Material>(); Color m8LensOn; bool m8Dark;
    void M8TailLamps()
    {
        var h = car.transform.Find("Selected car - bmw_m8_f92");
        if (h == null) return;
        if (h != m8Holder)
        {
            m8Holder = h; m8Lens.Clear(); m8Guide.Clear(); m8Dark = false;
            foreach (var r in h.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !m.HasProperty("_BaseColor")) continue;
                    if ((m.name == "M8 Blendkit rear lens" || m.name == "M8 original red lens") && !m8Lens.Contains(m)) { m8Lens.Add(m); m8LensOn = m.GetColor("_BaseColor"); }
                    else if (m.name == "Tailight Led Tube" && !m8Guide.Contains(m)) m8Guide.Add(m);
                }
        }
        var lights = car.GetComponent<NeonVehicleLightingSystem>();
        bool off = lights == null || (!lights.PositionLightsOn && !lights.BrakeLightsOn);
        if (off) foreach (var g in m8Guide) if (g != null) g.SetColor("_BaseColor", Color.Lerp(M8GuideDark, M8GuideRed, M8TailOff));
        if (off != m8Dark)
        {
            foreach (var l in m8Lens) if (l != null) l.SetColor("_BaseColor", off ? Color.Lerp(M8LensDark, m8LensOn, M8TailOff) : m8LensOn);
            m8Dark = off;
        }
    }

    // BMW M4 G82 rear lamps with the lights off: opaque bright-red blocks; the real car's are smoked dark
    // red. G82ReplacementLightVisuals lights them by emission only, so the base colour of its per-car lamp
    // copies (and per-car copies of the red inner reflectors) is darkened while all rear lamps are off.
    public static float G82TailOff = .35f;   // 0 = darkest, 1 = model original
    static readonly Color G82TailDark = new Color(.12f, .015f, .012f, 1f), G82ReflectorDark = new Color(.16f, .004f, .004f, 1f);
    Transform g82Holder; readonly List<Material> g82Tail = new List<Material>(), g82Refl = new List<Material>();
    readonly Dictionary<Material, Color> g82On = new Dictionary<Material, Color>(); bool g82Dark;
    void G82TailLamps()
    {
        var h = car.transform.Find("Selected car - bmw_m4_g82");
        if (h == null) return;
        if (h != g82Holder)
        {
            g82Holder = h; g82Tail.Clear(); g82Refl.Clear(); g82On.Clear(); g82Dark = false;
            foreach (var r in h.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || !m.HasProperty("baseColorFactor")) continue;
                    if (m.name == "Tail light (G82 lights)") { if (!g82Tail.Contains(m)) { g82Tail.Add(m); g82On[m] = m.GetColor("baseColorFactor"); } }
                    else if (m.name.StartsWith("Satin Metallic Red", StringComparison.Ordinal) && Mathf.Abs(r.bounds.center.z - car.transform.position.z) > 0f
                             && car.transform.InverseTransformPoint(r.bounds.center).z < -1.6f)
                    {
                        var copy = new Material(m) { name = "Satin Metallic Red Heckleuchte" };
                        mats[i] = copy; changed = true; g82Refl.Add(copy); g82On[copy] = copy.GetColor("baseColorFactor");
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }
        var lights = car.GetComponent<NeonVehicleLightingSystem>();
        bool off = lights == null || (!lights.PositionLightsOn && !lights.BrakeLightsOn);
        if (off == g82Dark) return;
        foreach (var m in g82Tail) if (m != null) m.SetColor("baseColorFactor", off ? Color.Lerp(G82TailDark, g82On[m], G82TailOff) : g82On[m]);
        foreach (var m in g82Refl) if (m != null) m.SetColor("baseColorFactor", off ? Color.Lerp(G82ReflectorDark, g82On[m], G82TailOff) : g82On[m]);
        g82Dark = off;
    }

    // BMW M4 F82 rear lamps. The lighting system's controlled copies (NeonVehicleLightingSystem
    // F82TailMaterials) light the L-shaped light guides with only .35 for the tail light: invisible by
    // day, while on the real car the two L guides glow clearly in daylight. Its lens red also reads light
    // orange when off (real: deeper crimson). Runs after it (execution order 32000): deeper lens red,
    // brighter guides when lit. Only colours of its own copies change; it keeps ownership.
    public static float F82TailGlow = 1.1f, F82ReflectorRough = .95f;
    static readonly Color F82LensRed = new Color(.30f, .006f, .004f, 1f), F82GuideRed = new Color(.24f, .006f, .004f, 1f);
    // The lamp housings behind the lenses ("Red Satin Metallic", pure red 1/0/0, metallic) and the guide sidewalls
    // read bright orange-red in sunlight; the real F82's are deep crimson -> darker (not emissive, both states).
    static readonly Color F82HousingRed = new Color(.80f, .006f, .005f, 1f), F82SidewallRed = new Color(.44f, .03f, .02f, 1f);
    readonly List<Material> f82Housing = new List<Material>(), f82Sidewall = new List<Material>();
    // LCI rear lamps (wish of the project owner, 24.11.2026). -neon-f82-prelci keeps the pre-facelift look,
    // -neon-f82-lcibar <strength> sets the glow of the bars with the tail light on.
    public static float F82RedGlass = .36f;   // -neon-f82-glass <alpha>, 0 = colourless as in the model
    public static bool F82Lci = false; public static float F82LciBar = .10f;
    static readonly Color F82LciRed = new Color(.50f, .006f, .005f, 1f), F82LciGap = new Color(.035f, .004f, .004f, 1f);
    Transform f82Holder; float f82Scan; readonly List<Material> f82Lens = new List<Material>(), f82Guide = new List<Material>();
    void F82TailLamps()
    {
        var h = car.transform.Find("Selected car - bmw_m4_f82");
        if (h == null) return;
        if (h != f82Holder || (f82Lens.Count + f82Guide.Count < 4 && Time.unscaledTime > f82Scan))
        {
            f82Holder = h; f82Scan = Time.unscaledTime + 1f; f82Lens.Clear(); f82Guide.Clear(); f82Housing.Clear(); f82Sidewall.Clear();
            foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !m.HasProperty("baseColorFactor")) continue;
                    if (m.name == "Red Satin Metallic" && !f82Housing.Contains(m)) f82Housing.Add(m);
                    else if (m.name == "ND_P2_RedPolymer" && !f82Sidewall.Contains(m)) f82Sidewall.Add(m);
                }
                if (F82Lci && r.name == "Mesh.301")
                {
                    var ms = r.sharedMaterials;
                    for (int i = 0; i < ms.Length; i++)
                        if (ms[i] != null && ms[i].name == "REFLECTOR - Orange")
                        {
                            ms[i] = new Material(ms[i]) { name = "F82 LCI dark gap" };
                            ms[i].SetColor("baseColorFactor", F82LciGap); ms[i].SetFloat("metallicFactor", 0f); ms[i].SetFloat("roughnessFactor", .35f);
                        }
                    r.sharedMaterials = ms;
                }
                // Real F82 (photo of an Austin Yellow car, Wikimedia Commons "Golden BMW M4 Coupe (F82) rear"): the whole
                // lamp cover is red glass - gaps read deep red, the indicator chamber orange-red. The model's cover
                // was colourless (grey chambers, a white reflector square). -> red tinted cover glass.
                if (F82RedGlass > 0f && (r.name == "Mesh.227" || r.name == "Mesh.229"))
                {
                    var ms = r.sharedMaterials;
                    for (int i = 0; i < ms.Length; i++)
                        if (ms[i] != null && ms[i].name == "Tail glass" && ms[i].HasProperty("baseColorFactor"))
                        {
                            ms[i] = new Material(ms[i]) { name = "Tail glass red" };
                            ms[i].SetColor("baseColorFactor", new Color(.42f, .008f, .008f, F82RedGlass));
                        }
                    r.sharedMaterials = ms;
                }
                // Mesh.300 (boot-lid reflector panel): its lowest field mirrored the sun as a flat white rectangle
                // (smooth dielectric, roughness .35). Dull like the real, dark red field (both reflector panels).
                bool guide = r.name == "Mesh.300" || r.name == "Mesh.302", lens = r.name == "Mesh.083" || r.name == "Mesh.086";
                if (!guide && !lens) continue;
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.name.EndsWith(" F82 rear controlled", StringComparison.Ordinal) && m.HasProperty("emissiveFactor"))
                    {
                        (guide ? f82Guide : f82Lens).Add(m);
                        if (guide && m.HasProperty("roughnessFactor")) m.SetFloat("roughnessFactor", F82ReflectorRough);
                    }
            }
        }
        var lights = car.GetComponent<NeonVehicleLightingSystem>();
        if (lights == null) return;
        bool tail = lights.PositionLightsOn, brake = lights.BrakeLightsOn;
        float g = brake ? 2.4f : tail ? F82TailGlow : 0f, l = brake ? 1.6f : tail ? .45f : 0f;
        if (F82RedGlass > 0f) { g *= 1.5f; l *= 1.5f; }   // the tinted cover takes some of the glow
        Tint(f82Guide, F82GuideRed, g); Tint(f82Lens, F82LensRed, l);
        if (F82Lci)
        {
            // LCI look (2017 facelift, full LED): the red bars between the gaps are glossy solid red and light up
            // over their whole face (tail light dim, brake bright); the amber bulb reflector behind the lens is gone.
            float bar = brake ? F82LciBar * 2.6f : tail ? F82LciBar : 0f;
            var glow = new Color(bar, .012f * bar, .004f * bar, 1f);
            foreach (var m in f82Housing)
            {
                if (m == null) continue;
                if (m.GetColor("baseColorFactor") != F82LciRed)
                {
                    m.SetColor("baseColorFactor", F82LciRed); m.SetFloat("metallicFactor", .1f); m.SetFloat("roughnessFactor", .16f);
                    m.EnableKeyword("_EMISSIVE");
                }
                if (m.HasProperty("emissiveFactor") && m.GetColor("emissiveFactor") != glow) m.SetColor("emissiveFactor", glow);
            }
        }
        else foreach (var m in f82Housing) if (m != null && m.GetColor("baseColorFactor") != F82HousingRed) m.SetColor("baseColorFactor", F82HousingRed);
        foreach (var m in f82Sidewall) if (m != null && m.GetColor("baseColorFactor") != F82SidewallRed) m.SetColor("baseColorFactor", F82SidewallRed);
    }
    static void Tint(List<Material> list, Color baseColour, float glow)
    {
        var e = new Color(glow, .012f * glow, .004f * glow, 1f);
        foreach (var m in list)
        {
            if (m == null) continue;
            if (m.GetColor("baseColorFactor") != baseColour) m.SetColor("baseColorFactor", baseColour);
            if (m.GetColor("emissiveFactor") != e) m.SetColor("emissiveFactor", e);
        }
    }

    // BMW M5 F90 rear lamps (colour of the lamp texture).
    public static float M5TailOff = .82f;   // red channel with the lamps off, 1 = model original
    // Compared with a real Alpine White M5 Competition (Wikimedia Commons "2018 BMW M5 Competition in Alpinweiss,
    // rear left"): the lens is a clean saturated red. The model's lamp texture is orange-pink, so green/blue are
    // cut in both states (off: M5TailOff x (1, .46, .46); lit: (.97, .55, .55)).
    Transform m5Holder; Material m5Boot, m5Outer; Color m5BootOn; int m5State = -1;
    static Color M5Red(Color c, bool off) => off ? new Color(c.r * M5TailOff, c.g * M5TailOff * .46f, c.b * M5TailOff * .46f, c.a) : new Color(c.r * .97f, c.g * .55f, c.b * .55f, c.a);
    void M5TailLamps()
    {
        var h = car.transform.Find("Selected car - bmw_m5_f90");
        if (h == null) return;
        if (h != m5Holder || m5Boot == null)
        {
            m5Holder = h; m5Boot = null; m5Outer = null; m5State = -1;
            foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
            {
                var m = r.sharedMaterial; if (m == null || !m.HasProperty("baseColorFactor")) continue;
                string parent = r.transform.parent != null ? r.transform.parent.name : "";
                if (r.name == "Object_35" && parent.StartsWith("LOD_A_BOOT_mm_lights", StringComparison.Ordinal) && m.name.EndsWith(" M5 controlled", StringComparison.Ordinal))
                { m5Boot = m; m5BootOn = m.GetColor("baseColorFactor"); }
                else if (r.name == "M5 original outer tail surfaces") m5Outer = m;
                else if (r.name == "Object_68" && parent.StartsWith("LOD_A_CHASSIS_mm_lights", StringComparison.Ordinal) && m.name == "Vehicle_Exterior_mm_lights")
                {
                    r.sharedMaterial = new Material(m) { name = "Vehicle_Exterior_mm_lights M5 Heck" };
                    r.sharedMaterial.SetColor("baseColorFactor", M5Red(m.GetColor("baseColorFactor"), true));
                }
            }
        }
        if (m5Boot == null) return;
        var lights = car.GetComponent<NeonVehicleLightingSystem>();
        bool off = lights == null || (!lights.PositionLightsOn && !lights.BrakeLightsOn);
        if ((off ? 1 : 0) == m5State) return;
        m5State = off ? 1 : 0;
        m5Boot.SetColor("baseColorFactor", M5Red(m5BootOn, off));
        if (m5Outer != null) m5Outer.SetColor("baseColorFactor", M5Red(m5BootOn, false));
    }

    // Mercedes S65 rear lamps lit: MercedesS65Lighting turns both tail materials bright red, so the broad inner
    // panel ("sw222_taillight") glows as one red slab. On the real car only the three curved light strands glow
    // ("sw222_vehiclelights"): with the tail light on the panel stays deep red, the strands get the glow.
    // Runs after it (order 32000). -neon-s65-slab keeps the old look.
    Transform s65Holder; Material s65Panel, s65Strands; bool s65Off;
    void S65TailLamps()
    {
        if (s65Off) return;
        var h = car.transform.Find("Selected car - mercedes_s65_w222");
        if (h == null) return;
        if (h != s65Holder || s65Panel == null)
        {
            s65Holder = h; s65Panel = s65Strands = null;
            s65Off = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-s65-slab") >= 0;
            foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name.IndexOf("taillightframe", StringComparison.OrdinalIgnoreCase) < 0) continue;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !m.HasProperty("emissiveFactor")) continue;
                    // (photo test 24.11.: the broad bands are "sw222_vehiclelights", the fine strands "sw222_taillight")
                    if (m.name == "sw222_vehiclelights S65 controlled") s65Panel = m;
                    else if (m.name == "sw222_taillight S65 controlled") s65Strands = m;
                }
            }
        }
        var lights = car.GetComponent<NeonVehicleLightingSystem>();
        if (lights == null || s65Panel == null || s65Strands == null || !lights.PositionLightsOn) return;
        // The two broad red bands are the lighting rig's generic tail lenses in front of the lamp: hidden here, so
        // the model's own strands show (the rig re-enables them every frame, this runs after it).
        var rigT = car.transform.Find("Vehicle lights");
        if (rigT != null)
            foreach (Transform c in rigT)
                if (c.name.EndsWith("tail", StringComparison.Ordinal)) { var lr = c.GetComponent<Renderer>(); if (lr != null && lr.enabled) lr.enabled = false; }
        var panel = new Color(.30f, .012f, .010f, s65Panel.GetColor("baseColorFactor").a); var dim = new Color(.10f, .002f, .001f, 1f);
        var glow = new Color(1.5f, .02f, .012f, 1f);
        if (s65Panel.GetColor("baseColorFactor") != panel) s65Panel.SetColor("baseColorFactor", panel);
        if (s65Panel.GetColor("emissiveFactor") != dim) s65Panel.SetColor("emissiveFactor", dim);
        if (s65Strands.GetColor("emissiveFactor") != glow) s65Strands.SetColor("emissiveFactor", glow);
    }

    // 24.11.2026: the tuning profile's suspension baseline is no longer changed (it was, until the wheel models of a
    // car chosen after a lowered one read the raised baseline while they were built and then hung that much too low,
    // e.g. R8 after GT2 RS: 14 cm). Only the live wheel mounts are raised; whenever the tuning profile applies its
    // own value again (workshop, vehicle change) they are raised again before the next physics step.
    void Set(bool on, float drop)
    {
        lowered = on;
        Hold(on ? drop : 0f);
        var rb = car.GetComponent<Rigidbody>(); if (rb != null) rb.WakeUp();
        Status = on ? selection.ActiveVehicleId + " " + (drop * 100f).ToString("F0") + " cm tiefer" : "Serienhoehe";
        Debug.Log("GT3 RS stance " + Status);
    }

    void Hold(float drop)
    {
        var dict = BaseField.GetValue(tuning) as IDictionary;
        if (dict == null) return;
        foreach (DictionaryEntry e in dict)
        {
            var w = e.Key as WheelCollider; if (w == null) continue;
            var t = (ValueTuple<JointSpring, Vector3, float>)e.Value;
            if (t.Item3 <= .001f) continue;
            // As NeonTuningProfile.Apply: mount = baseline + extra bump travel; plus the drop.
            Vector3 goal = t.Item2 + Vector3.up * (w.suspensionDistance - t.Item3 + drop);
            if ((w.center - goal).sqrMagnitude > 1e-8f) w.center = goal;
        }
    }

    // Called right before a vehicle model is loaded and built (NeonHiddenVehicles): wheel mounts at stock height while
    // the model sets up its wheels. LateUpdate/FixedUpdate raise them again before the next physics step if the
    // lowered car is still the selected one.
    static NeonGt3Stance instance;
    void OnEnable() { instance = this; }
    internal static void BeforeModelBuild()
    {
        var s = instance;
        if (s != null && s.lowered && s.tuning != null && BaseField != null) s.Hold(0f);
    }

    void FixedUpdate() { if (lowered && tuning != null && selection != null && selection.ActiveVehicleId == loweredId) Hold(DropFor(loweredId)); }

    // Wheel models sit exactly on the physical wheels (vertical only; their own pose keeps x/z).
    void AlignWheels(string id)
    {
        var h = car.transform.Find("Selected car - " + id);
        if (h == null || car.wheels == null || car.wheels.Length != 4) return;
        if (h != holder)
        {
            holder = h; var found = new List<Transform>();
            foreach (Transform c in h) if ((c.name.IndexOf(" steering pivot ", StringComparison.Ordinal) >= 0 || c.name.IndexOf(" wheel steer ", StringComparison.Ordinal) >= 0) && char.IsDigit(c.name[c.name.Length - 1])) found.Add(c);
            for (int i = 0; i < 4; i++)
            {
                pivots[i] = null; var col = car.wheels[i] != null ? car.wheels[i].collider : null; if (col == null) continue;
                Vector3 p = car.transform.InverseTransformPoint(col.transform.position); float best = .4f;
                foreach (var f in found) { Vector3 q = car.transform.InverseTransformPoint(f.position); float d = new Vector2(q.x - p.x, q.z - p.z).magnitude; if (d < best) { best = d; pivots[i] = f; } }
            }
        }
        for (int i = 0; i < 4; i++)
        {
            if (pivots[i] == null) continue;
            var col = car.wheels[i].collider; col.GetWorldPose(out var pos, out _);
            Vector3 up = col.transform.up;
            pivots[i].position += up * Vector3.Dot(pos - pivots[i].position, up);
        }
    }
}
