using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

// Owner 13.12.2026: "bei allen Fahrzeugen das Markenlogo entfernen, so wie bei anderen Spielen".
// 1. Materials: the fleet models keep most brand emblems, badges and logo decals in their own materials ("bmw_logo_001",
//    "Porsche Logo", "BadgeB", "CalliperBadge", "AMG Decal" ...). Every render pass of such a material is switched off, so
//    no renderer draws it, whichever copy of the car uses it (driven, villa, dealer, tablet picture, cabin donor).
//    Called for each GarageVehicles prefab when it is loaded, for each cabin donor and for each car NeonPlates fits.
// 2. Parts: emblems built from ordinary materials (G82 roundel = aluminium + white + blue plastic) are hidden by part name
//    (Parts table, found by position 13.12.2026) or by a logo-like part name; NeonPlates keeps them hidden on its cars.
// 3. Islands: emblems that are loose pieces inside a big part (C63 grille star in the FrontKit mesh, boot letters) are cut
//    out of the shared mesh: same island (connected triangles), same triangle count and box as found offline with
//    Tools/Logos20261213/glb_inseln.py (rows of CutRows made by schnitte.py, glTF mesh space).
// 4. Textures: a logo printed into a texture of an otherwise one-coloured part (GT2 RS paint, G82 caps): the texture becomes
//    that colour (BlankRows). Badge-only materials with plain names (Chiron EB) are switched off like logo materials.
// Off with -neon-logos-show.
public static class NeonNoBadges
{
    static readonly bool Show = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-logos-show") >= 0;
    static readonly Regex Logo = new Regex("logo|badge|emblem|amg decal", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // every URP LightMode a material can be drawn with (forward, deferred, depth, shadows, motion, lightmap meta)
    static readonly string[] Passes = { "UniversalForward", "UniversalForwardOnly", "UniversalGBuffer", "SRPDefaultUnlit", "ShadowCaster",
        "DepthOnly", "DepthNormals", "DepthNormalsOnly", "MotionVectors", "XRMotionVectors", "Meta", "Universal2D" };
    // parts that wear a logo material but are no logo: R34 front turn lamps use "EXT_Emblem"
    static readonly HashSet<string> Keep = new HashSet<string> { "Turn_LF", "Turn_RF" };
    // materials that draw only badges but have a plain name: Chiron EB on the rear spoiler and the centre caps (badge.png atlas)
    static readonly HashSet<string> LogoMaterials = new HashSet<string> { "Chiron dvorleft.1", "Chiron wheel.3",
        // round 3: SVJ "Lamborghini" on the calipers and crests on the head rests, R34 Sabelt/Recaro banners and ADVAN rim
        // stickers, AMG crest (Affalterbach) on the head rests, R8 "R8 GT 001/333" plaque
        "decal_brakes", "decal_seat", "INT_BANNER", "TCIIINM1", "TCIIINM2", "Affalterbach",
        "untitledAudi_R8V10GTRewardRecycled_2023Carbon1DetailsA_Material1" };
    // logos printed into a texture: renderer|material|texture|colour|areas[|n] ('*' = any, 'name*' = names starting so; n = the
    // normal map instead of the base colour). Colours and areas as described at Paint. Rows of one material and map are painted
    // together. 13.12.2026 round 3 (owner: "die Felgen und alles andere anschauen"): tyre lettering (Need for Speed, Michelin,
    // Toyo, Yokohama Neova), wheel caps and calipers, steering wheels, seats, speakers and screens, checked on photos of all 18 cars;
    // positions measured on the textures extracted from the GLBs (Tools/Logos20261213/LIESMICH-Runde3.txt).
    static readonly string[] BlankRows =
    {
        "Porsche_911_GT2_RS_3D_from_CSR2:Paint_Geo_lodA_phong4_0|phong4|*|165,165,165",   // GT2 RS crest and GT2 RS letters in the paint texture
        "*|Cap|Symbols|0,0,0",                                                           // G82 centre caps: BMW roundel of the symbol atlas
        "car_bmw_m3e92gts_2012_Mesh:M_Tire_High*|phong11*|*||o:0.5,0.5,0.36,0.495,0.809,0.201|n",
        "*|wheeMercedesAMG_S63CoupeRewardRecycled_2020_Wheel1A_3D_3DWh_c96cb19|*||o:0.5,0.5,0.30,0.388,0.783,0.294",
        "*|wheeMercedesAMG_S63CoupeRewardRecycled_2020_Wheel1A_3D_3DWh_c96cb19|*||o:0.5,0.5,0.30,0.388,0.232,0.275|n",
        // BMW cabin donor (E92 and others): M badge on the gear knob, DVD logo
        "*|e92_symbols_shifter_M3|*|@0.05,0.5|0.12,0.33,0.84,0.67",
        "*|e92_symbols_c|*|@0.45,0.08|0.495,0.16,0.655,0.255",
        // GT2 RS interior atlas: Mobil 1 / Porsche sticker, BOSE, Weissach RS plaque (colour and relief)
        "*|interior|image_10|176,173,164|0.53,0,0.755,0.23",
        "*|interior|image_10|36,36,36|0.16,0.38,0.375,0.42",
        "*|interior|image_10|128,128,128|0.005,0.17,0.155,0.605",
        "*|interior|image_11|128,128,255|0.005,0.17,0.155,0.605|n",
        "*|4k_tire|*||o:0.5,0.5,0.36,0.50,0.077,0.575",
        "*|4k_tire|*||o:0.5,0.5,0.36,0.50,0.077,0.575|n",
        "*|wheel|image_0||o:0.5,0.5,0.30,0.375,0.67,0.794",
        "*|wheel|image_0|@0.45,0.93|0,0.86,0.40,1",
        "*|wheel|image_2||o:0.5,0.5,0.30,0.375,0.67,0.794|n",
        "*|wheel|image_2|128,128,255|0,0.86,0.40,1|n",
        "*|untitledAudi_R8V10GTRewardRecycled_2023_Wheel1A_3D_3DWheel2A_Material1|*|30,30,30|0,0,0.371,0.186",
        "*|untitledAudi_R8V10GTRewardRecycled_2023_Wheel1A_3D_3DWheel2A_Material1|*|@0.13,0.5|0,0.189,0.111,0.851",
        "*|untitledAudi_R8V10GTRewardRecycled_2023_Wheel1A_3D_3DWheel2A_Material1|*||o:0.5,0.5,0.32,0.376,0.82,0.358",
        "*|untitledAudi_R8V10GTRewardRecycled_2023_Wheel1A_3D_3DWheel2A_Material1|*|128,128,255|0,0,0.371,0.186|n",
        "*|untitledAudi_R8V10GTRewardRecycled_2023_Wheel1A_3D_3DWheel2A_Material1|*||o:0.5,0.5,0.32,0.376,0.82,0.358|n",
        "*|tyre side wall|*|254,254,254||n",
        "*|EXT_TYRE|EXT_NEOVA_DIFFUSE|@0.40,0.87|0.155,0.84,0.24,0.92;0.66,0.84,0.85,0.92",
        "*|EXT_THREAD|EXT_NEOVA_DIFFUSE|@0.40,0.87|0.155,0.84,0.24,0.92;0.66,0.84,0.85,0.92",
        "*|EXT_TYRE|EXT_NEOVA_NM|@0.40,0.87|0.155,0.84,0.24,0.92;0.66,0.84,0.85,0.92|n",
        "*|EXT_THREAD|EXT_NEOVA_NM|@0.40,0.87|0.155,0.84,0.24,0.92;0.66,0.84,0.85,0.92|n",
        "*|Vehicle_Exterior_mm_wheel|*|@0.60,0.49|0.435,0.425,0.555,0.55",
        "*|Vehicle_Exterior_mm_wheel|*|@0.30,0.90|0,0.77,0.215,0.995;0.735,0.875,0.875,0.965",
        "*|Vehicle_Exterior_mm_misc|*|@0.09,0.955|0.104,0.94,0.152,0.968",
        "*|material|image_6|22,22,24|0.55,0.355,0.965,0.77",
        "*|material|image_6|0,0,0|0.885,0.185,0.98,0.35",
        "*|inner_rim|image_6|22,22,24|0.55,0.355,0.965,0.77",
        "*|inner_rim|image_6|0,0,0|0.885,0.185,0.98,0.35",
        "*|tciiicentercap|*||m:0.54,0.43,0.90,0.585",
        "*|Symbols|Symbols|@0.45,0.25|0.40,0,0.64,0.045;0.02,0.05,0.33,0.36;0.49,0.065,1,0.115;0,0.365,0.41,0.51;0.495,0.65,0.69,0.72;0.505,0.885,0.58,0.96;0.515,0.825,0.67,0.88",
        "*|Symbols 2|Symbols|@0.45,0.25|0.40,0,0.64,0.045;0.02,0.05,0.33,0.36;0.49,0.065,1,0.115;0,0.365,0.41,0.51;0.495,0.65,0.69,0.72;0.505,0.885,0.58,0.96;0.515,0.825,0.67,0.88",
        "*|Symbols Emissive|Symbols|@0.45,0.25|0.40,0,0.64,0.045;0.02,0.05,0.33,0.36;0.49,0.065,1,0.115;0,0.365,0.41,0.51;0.495,0.65,0.69,0.72;0.505,0.885,0.58,0.96;0.515,0.825,0.67,0.88",
        "int_consoledisplay|screen|*|6,6,8",
        "*|r35_screen|*|6,6,8",
        "*|r35_steeringwheel|*|@0.60,0.55|0.645,0.40,0.835,0.68",
        "*|r35_gauges|*|@0.45,0.60|0.48,0.60,0.64,0.675",
        "*|TwiXeR_992_ID06_stitch_001|*|10,10,10",
        "*|TwiXeR_992_symbols_6|*|@0.12,0.665|0.41,0.112,0.565,0.142;0.135,0.535,0.245,0.575;0.135,0.585,0.445,0.64;0.475,0.415,0.57,0.442",
        "*|TwiXeR_992_gauges_9000.001_0*|*|@0.12,0.665|0.41,0.112,0.565,0.142;0.135,0.535,0.245,0.575;0.135,0.585,0.445,0.64;0.475,0.415,0.57,0.442",
        "*|Inside_stickers|*|@0.70,0.995|0.755,0.755,0.99,0.985",
        "*|Inside_stickers|*|@0.70,0.60|0.72,0.525,0.835,0.65",
        "*|Inside_stickers|*|@0.62,0.25|0.56,0.17,0.70,0.24",
        "*|Inside_stickers|*|@0.15,0.05|0,0,0.115,0.115;0.415,0,0.54,0.07",
        "*|untitledAudi_R8V10GTRewardRecycled_2023InteriorC_Material1|*|@0.25,0.57|0.305,0.535,0.475,0.615;0.285,0.71,0.40,0.76",
        "*|untitledAudi_R8V10GTRewardRecycled_2023InteriorC_Material1|*|@0.76,0.215|0.78,0.16,0.995,0.205",
        "*|Steering wheel|Interior details|@0.30,0.20|0.16,0.165,0.30,0.20",
        "*|Steering wheel|Interior details|@0.55,0.33|0.55,0.265,0.78,0.315",
        "*|Dynamic|Interior details|@0.30,0.20|0.16,0.165,0.30,0.20",
        "*|Dynamic|Interior details|@0.55,0.33|0.55,0.265,0.78,0.315",
        "*|Central console|Interior details|@0.30,0.20|0.16,0.165,0.30,0.20",
        "*|Central console|Interior details|@0.55,0.33|0.55,0.265,0.78,0.315",
        "*|INT_DEcals|INT_Decals|@0.5,0.80|0.81,0.82,1,0.985;0,0.495,0.165,0.57;0.81,0.535,1,0.665",
        "*|dash_text|*|@0.5,0.6|0,0.19,0.398,0.285",
        "*|HELLA_HORN|*|41,42,41|0.54,0.17,0.80,0.38",
        "*|HELLA_HORN_GLOSS|*|41,42,41|0.54,0.17,0.80,0.38",
        "*|INT_Details_Extra|INT_Details_EXTRA|@0.95,0.80|0.52,0.65,0.92,0.96",
        "*|INT_Plastic|INT_Details_EXTRA|@0.95,0.80|0.52,0.65,0.92,0.96",
        "*|INT_Metal|INT_Details_EXTRA|@0.95,0.80|0.52,0.65,0.92,0.96",
        "*|interior_logo|INT_Details_EXTRA|@0.95,0.80|0.52,0.65,0.92,0.96",
        "bmw_e46m3_05_cockpit*|*|image_9|48,55,59|0.155,0.08,0.255,0.14",
        "bmw_e46m3_05_cockpit*|*|image_9|@0.07,0.05|0.025,0.43,0.305,0.48;0.64,0.48,0.765,0.55;0.585,0.84,0.745,1;0.40,0.365,0.485,0.41",
        "*|m8f92_Interior*|*|@0.37,0.385|0.14,0.365,0.355,0.40",
        "*|Steering wheel|Interior details|201,203,204|0.31,0.605,0.36,0.65;0.212,0.808,0.268,0.858",
        "*|Dynamic|Interior details|201,203,204|0.31,0.605,0.36,0.65;0.212,0.808,0.268,0.858",
        "*|Central console|Interior details|201,203,204|0.31,0.605,0.36,0.65;0.212,0.808,0.268,0.858",
        "*|Speakers|*|@0.5,0.02|0.465,0.45,0.53,0.555",
        "*|Speakers doors|*|@0.95,0.95|o:0.255,0.10,0,0.022;o:0.64,0.22,0,0.022;o:0.36,0.53,0,0.022;0.455,0.355,0.585,0.41;0.415,0.665,0.55,0.72",
    };
    static readonly Dictionary<Material, bool> blanked = new Dictionary<Material, bool>();
    static readonly Dictionary<string, HashSet<string>> Parts = new Dictionary<string, HashSet<string>>
    {
        // roundel front + rear (4 layers each), M4 badge rear, roundel layers of the four centre caps (cap and ring stay)
        { "bmw_m4_g82", new HashSet<string> { "Mesh.246", "Mesh.256", "Mesh.280", "Mesh.258", "Mesh.079", "Mesh.080", "Mesh.081", "Mesh.082",
            "Mesh.097", "Mesh.098", "Mesh.099", "Mesh.100", "Mesh.252", "Mesh.253", "Mesh.254", "Mesh.255", "Mesh.264", "Mesh.265", "Mesh.266",
            "Mesh.267", "Mesh.276", "Mesh.277", "Mesh.278", "Mesh.279" } },
        // M tricolour on grille, wings and boot, M4 letters, roundel ring on the boot
        { "bmw_m4_f82", new HashSet<string> { "Mesh.307", "Mesh.309", "Mesh.311", "Mesh.312", "Mesh.313", "Mesh.357", "Mesh.360", "Mesh.107", "Mesh.108",
            "Mesh", "Mesh.145", "Mesh.146", "Mesh.356", "Mesh.358", "Mesh.359",   // M tricolour badges on the gills
            "Mesh.091", "Mesh.305", "Mesh.306" } },                              // and the M badge in the grille
        { "porsche_911_turbo_s", new HashSet<string> { "Mesh.243", "Mesh.428", "Mesh.124", "Mesh.125" } },   // bonnet crest (gold, red, black backing)
        { "bmw_m8_f92", new HashSet<string> { "Cube.030" } },                       // M8 letters on the boot
        { "nissan_skyline_rb26", new HashSet<string> { "Front_Bumper1_SUB1" } },     // chrome GT-R in the grille
        { "lamborghini_svj", new HashSet<string> { "g_Rim_LR_SUB014", "g_Rim_LR_SUB016", "g_Rim_LR_SUB018", "g_Rim_LR_SUB020" } },   // bull centre caps
        { "ferrari_laferrari", new HashSet<string> { "Object_139", "Object_154", "Object_169", "Object_184" } },                      // horse centre caps
    };
    static readonly HashSet<Material> seen = new HashSet<Material>();     // each material's name is read once (names allocate)
    static readonly HashSet<GameObject> assets = new HashSet<GameObject>();   // prefabs already stripped
    static readonly Dictionary<Material, Material> kept = new Dictionary<Material, Material>();
    static readonly List<Material> materials = new List<Material>();
    public static int Hidden;

    public static void StripAsset(UnityEngine.Object asset)
    {
        if (asset is GameObject go && assets.Add(go)) Strip(go);
    }

    public static void Strip(GameObject root)
    {
        if (Show || root == null) return;
        // own array: Flatten loads the F82 rim models, whose load strips them in turn (nested Strip call)
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) continue;
            r.GetSharedMaterials(materials);
            foreach (var m in materials)
                if (m != null && seen.Add(m) && (Logo.IsMatch(m.name) || LogoMaterials.Contains(m.name)))
                {
                    foreach (var p in Passes) m.SetShaderPassEnabled(p, false);
                    Hidden++;
                    Debug.Log("NEONLOGO aus: " + m.name + " (" + root.name + " / " + r.name + ")");
                }
            if (Keep.Contains(r.name)) Restore(r);
            CutOut(r);
            Flatten(r);
            Blank(r);
        }
        materials.Clear();
    }

    // renderer|triangles|lo.x,lo.y,lo.z,hi.x,hi.y,hi.z
    static readonly string[] CutRows =
    {
        // C63: grille star with ring, its four clips and the glass cover; boot star; AMG (with speed lines) and C63 letters
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|762|-0.09953,0.29524,2.26925,0.09953,0.50174,2.33946",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|104|-0.06835,0.28615,2.28996,-0.05472,0.34182,2.33054",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|99|-0.06942,0.46556,2.25048,-0.05400,0.52254,2.31602",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|104|0.05472,0.28615,2.28996,0.06836,0.34182,2.33054",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|99|0.05400,0.46556,2.25048,0.06943,0.52254,2.31602",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_007_light_glass_0|140|-0.08459,0.32064,2.32545,0.08459,0.48924,2.34255",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|66|-0.07232,0.36205,2.31936,0.07232,0.48702,2.33992",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_005_c63:MAT_Details_EXT1_0|18|0.25563,0.37335,2.29103,0.32734,0.38538,2.30702",
        "c63:SM_RearKit_0000_001_SM_RearKit_0000_MAT_Details_MAT_004_c63:MAT_Details_MAT1_0|168|-0.05087,0.60080,-2.29230,0.05087,0.69660,-2.25651",
        "c63:SM_RearKit_0000_001_SM_RearKit_0000_MAT_Details_MAT_004_c63:MAT_Details_MAT1_0|66|-0.04109,0.62576,-2.28197,0.04109,0.69299,-2.25762",
        "c63:SM_RearKit_0000_001_SM_RearKit_0000_MAT_Details_MAT_004_c63:MAT_Details_MAT1_0|123|-0.35010,0.55789,-2.26701,-0.32176,0.57986,-2.25477",
        "c63:SM_RearKit_0000_001_SM_RearKit_0000_MAT_Details_MAT_004_c63:MAT_Details_MAT1_0|130|-0.31602,0.55744,-2.27407,-0.28713,0.57951,-2.26223",
        "c63:SM_RearKit_0000_001_SM_RearKit_0000_MAT_Details_MAT_004_c63:MAT_Details_MAT1_0|78|-0.26919,0.55686,-2.28228,-0.24066,0.57905,-2.27115",
        "c63:SM_RearKit_0000_001_SM_RearKit_0000_MAT_Details_MAT_009_c63:MAT_Details_EXT1_0|73|-0.39236,0.54882,-2.27831,-0.27832,0.57140,-2.24591",
        "c63:SM_RearKit_0000_001_SM_RearKit_0000_MAT_Details_MAT_004_c63:MAT_Details_MAT1_0|78|0.21850,0.55336,-2.28835,0.25482,0.57179,-2.27486",
        "c63:SM_RearKit_0000_001_SM_RearKit_0000_MAT_Details_MAT_004_c63:MAT_Details_MAT1_0|98|0.25666,0.55395,-2.28201,0.29480,0.57222,-2.26755",
        "c63:SM_RearKit_0000_001_SM_RearKit_0000_MAT_Details_MAT_004_c63:MAT_Details_MAT1_0|85|0.29623,0.55433,-2.27460,0.33646,0.57237,-2.26153",
        "c63:SM_RearKit_0000_001_SM_RearKit_0000_MAT_Details_MAT_004_c63:MAT_Details_MAT1_0|94|0.32677,0.55434,-2.26616,0.38629,0.57241,-2.25037",
        // C63: V8 BITURBO letters on both front wings
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|18|-0.86450,0.51184,1.00447,-0.85979,0.52499,1.01204",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|65|-0.86742,0.51322,0.90613,-0.86033,0.53411,0.94737",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|140|-0.86661,0.51243,0.94343,-0.85961,0.53278,0.98050",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|84|-0.86231,0.51024,1.09110,-0.85751,0.52343,1.11019",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|110|-0.86497,0.51198,0.98514,-0.86000,0.52533,1.00410",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|68|-0.86371,0.51124,1.03303,-0.85883,0.52452,1.05189",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|48|-0.86415,0.51160,1.01372,-0.85935,0.52482,1.03283",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|104|-0.86335,0.51080,1.05154,-0.85841,0.52420,1.07021",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|110|-0.86287,0.51050,1.07163,-0.85789,0.52385,1.09060",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|65|0.85541,0.51033,1.07210,0.86229,0.53162,1.11333",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|140|0.85670,0.51107,1.03895,0.86356,0.53178,1.07547",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|110|0.85870,0.51198,1.01514,0.86361,0.52552,1.03372",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|18|0.85923,0.51242,1.00723,0.86383,0.52570,1.01439",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|68|0.86000,0.51317,0.96739,0.86480,0.52660,0.98593",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|104|0.86053,0.51348,0.94865,0.86548,0.52699,0.96732",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|110|0.86108,0.51394,0.92866,0.86599,0.52748,0.94724",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|48|0.85951,0.51274,0.98636,0.86421,0.52611,1.00548",
        "c63:SM_FrontKit_0000_001_SM_FrontKit_0000_MAT_Details_MAT_001_c63:MAT_Details_MAT1_0|84|0.86172,0.51448,0.90904,0.86644,0.52782,0.92784",
        // AMG GT 63 S: grille star (star, ring, glass, four clips), bonnet star (pieces + black disc), boot star, AMG and GT 63 S letters
        "AMG_Body_Exterior_Aluminum|448|-0.10332,0.45595,2.49649,0.10332,0.66181,2.51991",
        "AMG_Body_Exterior_Aluminum|192|-0.08600,0.51645,2.49997,0.08603,0.65251,2.51653",
        "AMG_Body_Exterior_Glass|222|-0.09417,0.46489,2.50331,0.09417,0.65267,2.52191",
        "AMG_Body_Exterior_Aluminum|144|-0.06740,0.64086,2.50529,-0.05517,0.67519,2.51308",
        "AMG_Body_Exterior_Aluminum|144|0.05517,0.64086,2.50529,0.06739,0.67519,2.51308",
        "AMG_Body_Exterior_Aluminum|144|-0.06740,0.44680,2.47056,-0.05517,0.47871,2.48834",
        "AMG_Body_Exterior_Aluminum|144|0.05517,0.44680,2.47056,0.06739,0.47871,2.48834",
        "AMG_Body_Exterior_Aluminum|192|-0.02624,0.74479,2.41149,0.02631,0.77631,2.45543",
        "AMG_Body_Exterior_Aluminum|192|-0.01801,0.75182,2.41966,0.01821,0.77301,2.44977",
        "AMG_Body_Exterior_Aluminum|114|-0.01487,0.75757,2.42052,0.01507,0.77264,2.44228",
        "AMG_Body_Exterior_Aluminum|376|-0.02369,0.75176,2.42545,-0.01241,0.76882,2.44909",
        "AMG_Body_Exterior_Aluminum|376|0.01269,0.75161,2.42530,0.02396,0.76863,2.44898",
        "AMG_Body_Exterior_Aluminum|37|-0.01864,0.76887,2.41976,-0.01250,0.77187,2.42563",
        "AMG_Body_Exterior_Aluminum|37|-0.01342,0.77108,2.41689,-0.00828,0.77371,2.42222",
        "AMG_Body_Exterior_Aluminum|111|-0.01253,0.74882,2.44822,-0.00767,0.75308,2.45218",
        "AMG_Body_Exterior_Aluminum|93|-0.00880,0.77224,2.41548,-0.00384,0.77460,2.42032",
        "AMG_Body_Exterior_Aluminum|37|-0.00550,0.74749,2.45017,-0.00164,0.75157,2.45376",
        "AMG_Body_Exterior_Aluminum|88|-0.00307,0.77298,2.41456,0.00086,0.77506,2.41917",
        "AMG_Body_Exterior_Aluminum|28|0.00129,0.74746,2.45016,0.00529,0.75151,2.45377",
        "AMG_Body_Exterior_Aluminum|37|0.00181,0.77262,2.41474,0.00572,0.77495,2.41963",
        "AMG_Body_Exterior_Aluminum|60|0.00634,0.77188,2.41577,0.01084,0.77426,2.42068",
        "AMG_Body_Exterior_Aluminum|28|0.00774,0.74843,2.44821,0.01262,0.75290,2.45236",
        "AMG_Body_Exterior_Aluminum|37|0.01093,0.76994,2.41829,0.01615,0.77264,2.42367",
        "AMG_Body_Exterior_Aluminum|118|0.01459,0.76831,2.42165,0.01911,0.77058,2.42597",
        "AMG_Body_Exterior_Blackgloss|120|-0.02599,0.74643,2.41225,0.02592,0.77591,2.45496",
        "AMG_Trunk_Exterior_Aluminum|312|-0.04173,0.90166,-2.45144,0.04173,0.95512,-2.40842",
        "AMG_Trunk_Exterior_Aluminum|384|-0.05019,0.87795,-2.46586,0.05019,0.95671,-2.39934",
        "AMG_Trunk_Exterior_Aluminum|217|-0.54611,0.91022,-2.40184,-0.43046,0.92932,-2.35964",
        "AMG_Trunk_Exterior_Aluminum|381|-0.53708,0.91554,-2.38361,-0.50483,0.92666,-2.36674",
        "AMG_Trunk_Exterior_Aluminum|245|-0.49670,0.91715,-2.38912,-0.46660,0.93606,-2.36773",
        "AMG_Trunk_Exterior_Aluminum|301|-0.46247,0.91861,-2.39634,-0.43250,0.93781,-2.37498",
        "AMG_Trunk_Exterior_Aluminum|138|-0.41982,0.92016,-2.40289,-0.38476,0.93935,-2.38335",
        "AMG_Trunk_Exterior_Aluminum|245|-0.37982,0.92095,-2.41005,-0.34951,0.94066,-2.39021",
        "AMG_Trunk_Exterior_Blackgloss|260|-0.54521,0.91286,-2.40109,-0.43186,0.92859,-2.36247",
        "AMG_Trunk_Exterior_Aluminum|138|0.35681,0.91686,-2.41396,0.39310,0.93119,-2.39688",
        "AMG_Trunk_Exterior_Aluminum|75|0.39699,0.91559,-2.40835,0.43927,0.93028,-2.38799",
        "AMG_Trunk_Exterior_Aluminum|117|0.44348,0.91434,-2.40045,0.48563,0.92879,-2.37992",
        "AMG_Trunk_Exterior_Aluminum|38|0.47898,0.91410,-2.38998,0.49454,0.92792,-2.37779",
        "AMG_Trunk_Exterior_Aluminum|38|0.48541,0.91390,-2.38844,0.50159,0.92775,-2.37606",
        "AMG_Trunk_Exterior_Aluminum|38|0.49198,0.91368,-2.38683,0.50955,0.92756,-2.37408",
        "AMG_Trunk_Exterior_Aluminum|38|0.49931,0.91340,-2.38502,0.51946,0.92736,-2.37158",
        "AMG_Trunk_Exterior_Aluminum|38|0.50904,0.91280,-2.38255,0.54103,0.92709,-2.36609",
        // AMG GT 63 S: the same emblems in the distant LOD1 body
        "AMG_LOD1_Body|148|-0.10402,0.45527,2.49675,0.10402,0.66241,2.52002",
        "AMG_LOD1_Body|30|-0.08600,0.51635,2.49996,0.08604,0.65251,2.51659",
        "AMG_LOD1_Body|53|-0.09408,0.46480,2.50335,0.09400,0.65191,2.52165",
        "AMG_LOD1_Body|27|-0.06740,0.64086,2.50529,-0.05517,0.67519,2.51257",
        "AMG_LOD1_Body|27|0.05517,0.64086,2.50529,0.06739,0.67519,2.51257",
        "AMG_LOD1_Body|30|-0.06740,0.44680,2.47056,-0.05517,0.47871,2.48834",
        "AMG_LOD1_Body|32|0.05517,0.44680,2.47056,0.06739,0.47871,2.48834",
        "AMG_LOD1_Body|96|-0.02633,0.74486,2.41143,0.02642,0.77631,2.45551",
        "AMG_LOD1_Body|52|-0.01830,0.75245,2.42005,0.01837,0.77299,2.44997",
        "AMG_LOD1_Body|11|-0.01864,0.76927,2.42005,-0.01250,0.77187,2.42563",
        "AMG_LOD1_Body|10|-0.01342,0.77151,2.41717,-0.00828,0.77371,2.42224",
        "AMG_LOD1_Body|20|-0.01252,0.74916,2.44851,-0.00772,0.75308,2.45221",
        "AMG_LOD1_Body|15|-0.00880,0.77265,2.41571,-0.00384,0.77461,2.42032",
        "AMG_LOD1_Body|10|-0.00550,0.74789,2.45048,-0.00164,0.75160,2.45376",
        "AMG_LOD1_Body|11|-0.00297,0.77342,2.41482,0.00056,0.77516,2.41904",
        "AMG_LOD1_Body|8|0.00130,0.74786,2.45044,0.00529,0.75151,2.45377",
        "AMG_LOD1_Body|10|0.00182,0.77303,2.41503,0.00572,0.77495,2.41963",
        "AMG_LOD1_Body|11|0.00635,0.77227,2.41605,0.01071,0.77426,2.42072",
        "AMG_LOD1_Body|6|0.00775,0.74877,2.44838,0.01262,0.75264,2.45211",
        "AMG_LOD1_Body|10|0.01095,0.77035,2.41857,0.01615,0.77264,2.42367",
        "AMG_LOD1_Body|18|0.01461,0.76872,2.42188,0.01909,0.77055,2.42597",
        "AMG_LOD1_Body|38|-0.02608,0.74643,2.41225,0.02592,0.77591,2.45496",
        "AMG_LOD1_Body|29|-0.04172,0.90166,-2.45184,0.04173,0.95525,-2.40842",
        "AMG_LOD1_Body|163|-0.05019,0.87805,-2.46586,0.05019,0.95671,-2.39886",
        "AMG_LOD1_Body|38|-0.54617,0.91017,-2.40196,-0.43047,0.92936,-2.35960",
        "AMG_LOD1_Body|35|-0.53686,0.91551,-2.38360,-0.50519,0.92662,-2.36679",
        "AMG_LOD1_Body|69|-0.49664,0.91887,-2.38908,-0.46697,0.93599,-2.36929",
        "AMG_LOD1_Body|76|-0.46240,0.92051,-2.39626,-0.43289,0.93754,-2.37666",
        "AMG_LOD1_Body|20|-0.41959,0.92195,-2.40253,-0.38529,0.93916,-2.38505",
        "AMG_LOD1_Body|61|-0.37950,0.92263,-2.40986,-0.34982,0.94056,-2.39184",
        "AMG_LOD1_Body|41|-0.54528,0.91281,-2.40106,-0.43185,0.92861,-2.36239",
        "AMG_LOD1_Body|29|0.35681,0.91808,-2.41396,0.39270,0.93195,-2.39689",
        "AMG_LOD1_Body|42|0.39678,0.91576,-2.40835,0.43927,0.93056,-2.38799",
        "AMG_LOD1_Body|20|0.44354,0.91449,-2.40035,0.48563,0.92874,-2.37994",
        "AMG_LOD1_Body|8|0.47907,0.91425,-2.38990,0.49454,0.92792,-2.37781",
        "AMG_LOD1_Body|8|0.48541,0.91390,-2.38842,0.50150,0.92760,-2.37707",
        "AMG_LOD1_Body|8|0.49207,0.91383,-2.38676,0.50955,0.92756,-2.37410",
        "AMG_LOD1_Body|8|0.49940,0.91355,-2.38494,0.51946,0.92736,-2.37160",
        "AMG_LOD1_Body|2|0.50986,0.91403,-2.38247,0.54041,0.92706,-2.36825",
        // AMG GT 63 S: star and ring of the four centre caps (LOD0 and LOD1)
        "AMG_Wheel_FL_LOD1|56|0.09179,-0.03311,-0.03388,0.09597,0.03431,0.03353",
        "AMG_Wheel_FL_LOD1|18|0.09335,-0.01543,-0.02782,0.09679,0.03253,0.02744",
        "AMG_Wheel_FL|640|0.09179,-0.03261,-0.03339,0.09593,0.03382,0.03303",
        "AMG_Wheel_FL|1248|0.09335,-0.01583,-0.02792,0.09668,0.03228,0.02756",
        "AMG_Wheel_FR_LOD1|18|-0.09676,-0.01543,-0.02744,-0.09335,0.03253,0.02779",
        "AMG_Wheel_FR_LOD1|58|-0.09598,-0.03311,-0.03352,-0.09179,0.03431,0.03388",
        "AMG_Wheel_FR|1248|-0.09668,-0.01583,-0.02756,-0.09335,0.03228,0.02792",
        "AMG_Wheel_FR|640|-0.09593,-0.03261,-0.03303,-0.09179,0.03382,0.03339",
        "AMG_Wheel_RL_LOD1|57|0.09179,-0.03311,-0.03388,0.09598,0.03431,0.03352",
        "AMG_Wheel_RL_LOD1|18|0.09335,-0.01543,-0.02780,0.09679,0.03253,0.02744",
        "AMG_Wheel_RL|640|0.09179,-0.03261,-0.03339,0.09593,0.03382,0.03303",
        "AMG_Wheel_RL|1248|0.09335,-0.01583,-0.02792,0.09668,0.03228,0.02756",
        "AMG_Wheel_RR_LOD1|18|-0.09675,-0.01543,-0.02744,-0.09335,0.03253,0.02779",
        "AMG_Wheel_RR_LOD1|56|-0.09598,-0.03311,-0.03352,-0.09179,0.03431,0.03388",
        "AMG_Wheel_RR|1248|-0.09668,-0.01583,-0.02756,-0.09335,0.03228,0.02792",
        "AMG_Wheel_RR|640|-0.09593,-0.03261,-0.03303,-0.09179,0.03382,0.03339",
        // 911 Turbo S: PORSCHE letters on the light bar (letters and their dark backs), "911 Turbo S" script
        "Mesh.160|192|-26.36620,-218.31734,-76.40852,-22.07099,-214.56999,-74.29015",
        "Mesh.160|192|-18.35126,-218.88951,-76.43298,-13.88404,-215.27611,-74.33701",
        "Mesh.160|192|-10.47616,-219.17555,-76.44456,-6.14398,-215.72350,-74.36584",
        "Mesh.160|288|-2.00308,-219.26392,-76.44785,2.34196,-215.93086,-74.37705",
        "Mesh.160|208|5.86076,-219.19685,-76.44289,10.34083,-215.72816,-74.36224",
        "Mesh.160|80|6.41534,-218.47794,-75.87122,9.78946,-216.06778,-75.60363",
        "Mesh.160|128|14.65695,-218.51120,-75.85062,17.84460,-215.64304,-74.88815",
        "Mesh.160|128|14.09111,-218.84148,-76.42654,18.41043,-215.31235,-74.33295",
        "Mesh.160|112|21.87297,-217.96671,-76.39944,26.36590,-214.56609,-74.28030",
        "Mesh.160|80|22.42916,-217.56174,-75.82204,25.82739,-214.94235,-75.53874",
        "Mesh.217|238|-26.33569,-218.58528,-76.42245,-22.10156,-216.75800,-74.36195",
        "Mesh.217|238|-18.32236,-219.15872,-76.44672,-13.91301,-217.46504,-74.40759",
        "Mesh.217|238|-10.44565,-219.44664,-76.45831,-6.17295,-217.91278,-74.43566",
        "Mesh.217|358|-1.97257,-219.53500,-76.46153,2.31139,-218.12056,-74.44660",
        "Mesh.217|360|5.89127,-219.46744,-76.45664,10.31186,-217.91762,-74.43218",
        "Mesh.217|320|14.12001,-219.11247,-76.44041,18.37986,-217.50128,-74.40367",
        "Mesh.217|240|21.90347,-218.23370,-76.41357,26.33693,-216.75375,-74.35230",
        "Mesh.134|1296|-11.67400,-225.51083,-70.66314,-6.64041,-224.08655,-68.73340",
        "Mesh.134|6790|-6.85864,-225.53300,-70.84954,6.04198,-224.10623,-68.75996",
        "Mesh.134|3204|5.39513,-225.11913,-71.02956,11.69460,-223.82465,-69.33696",
        // 911 GT3 RS: PORSCHE letters on the light bar (their CSR2_Badge twins are hidden by name)
        "TwiXeR_992_gt3rs_bumper_R_TwiXeR_992_antichrome.001_0|52|-0.26624,0.11842,0.28440,-0.22244,0.16092,0.31480",
        "TwiXeR_992_gt3rs_bumper_R_TwiXeR_992_antichrome.001_0|50|-0.18314,0.12792,0.28530,-0.14184,0.16842,0.31520",
        "TwiXeR_992_gt3rs_bumper_R_TwiXeR_992_antichrome.001_0|84|-0.10384,0.13412,0.28520,-0.06154,0.17272,0.31480",
        "TwiXeR_992_gt3rs_bumper_R_TwiXeR_992_antichrome.001_0|184|-0.02214,0.13682,0.28560,0.02196,0.17372,0.31480",
        "TwiXeR_992_gt3rs_bumper_R_TwiXeR_992_antichrome.001_0|6|-0.01924,0.13652,0.28870,0.01966,0.17232,0.31010",
        "TwiXeR_992_gt3rs_bumper_R_TwiXeR_992_antichrome.001_0|104|0.05916,0.13412,0.28550,0.10336,0.17302,0.31500",
        "TwiXeR_992_gt3rs_bumper_R_TwiXeR_992_antichrome.001_0|2|0.06536,0.16562,0.30410,0.09626,0.16932,0.31050",
        "TwiXeR_992_gt3rs_bumper_R_TwiXeR_992_antichrome.001_0|2|0.14766,0.15952,0.29770,0.17746,0.16602,0.30900",
        "TwiXeR_992_gt3rs_bumper_R_TwiXeR_992_antichrome.001_0|112|0.14146,0.12812,0.28480,0.18376,0.16762,0.31380",
        "TwiXeR_992_gt3rs_bumper_R_TwiXeR_992_antichrome.001_0|68|0.22346,0.11782,0.28360,0.26496,0.15752,0.31280",
        // Lamborghini SVJ: Lamborghini script on the rear panel
        "bump_rear_ok_SUB3|3178|0.88658,-0.37027,0.26015,1.10471,-0.35124,0.29711",
        "bump_rear_ok_SUB3|14|1.06655,-0.36257,0.28028,1.07271,-0.35883,0.28534",
        "bump_rear_ok_SUB3|131|1.06808,-0.36411,0.28435,1.07523,-0.36037,0.28985",
        "bump_rear_ok_SUB3|138|1.09713,-0.36103,0.28028,1.10571,-0.35575,0.28996",
        // AMG GT 63 S: V8 BITURBO 4MATIC+ letters on both front wings (LOD0 and LOD1)
        "AMG_Body_Exterior_Aluminum|66|-0.91349,0.73412,1.10647,-0.91243,0.73882,1.10849",
        "AMG_Body_Exterior_Aluminum|158|-0.91372,0.73366,1.10999,-0.91253,0.73862,1.11638",
        "AMG_Body_Exterior_Aluminum|216|-0.91323,0.74209,1.11780,-0.91056,0.75322,1.13454",
        "AMG_Body_Exterior_Aluminum|292|-0.91318,0.73474,1.09010,-0.91201,0.73965,1.09701",
        "AMG_Body_Exterior_Aluminum|150|-0.91332,0.73447,1.09860,-0.91217,0.73933,1.10530",
        "AMG_Body_Exterior_Aluminum|220|-0.91291,0.73528,1.08142,-0.91170,0.74028,1.08876",
        "AMG_Body_Exterior_Aluminum|264|-0.91262,0.73587,1.07219,-0.91154,0.74059,1.07927",
        "AMG_Body_Exterior_Aluminum|398|-0.91219,0.74413,1.08234,-0.90953,0.75529,1.09956",
        "AMG_Body_Exterior_Aluminum|444|-0.91273,0.74308,1.10029,-0.91005,0.75424,1.11709",
        "AMG_Body_Exterior_Aluminum|180|-0.91168,0.74518,1.06489,-0.90902,0.75631,1.08163",
        "AMG_Body_Exterior_Aluminum|224|-0.91097,0.74661,1.04532,-0.90839,0.75756,1.06416",
        "AMG_Body_Exterior_Aluminum|320|-0.91414,0.73056,1.01626,-0.90871,0.74704,1.13398",
        "AMG_Body_Exterior_Aluminum|90|-0.91052,0.74744,1.03646,-0.90815,0.75797,1.04311",
        "AMG_Body_Exterior_Aluminum|444|-0.91015,0.74794,1.01843,-0.90747,0.75910,1.03523",
        "AMG_Body_Exterior_Aluminum|204|-0.90959,0.74547,0.96955,-0.90565,0.76216,0.99353",
        "AMG_Body_Exterior_Aluminum|362|-0.91025,0.74381,0.99045,-0.90627,0.76061,1.01254",
        "AMG_Body_Exterior_Aluminum|444|0.90682,0.74990,0.98709,0.90968,0.76124,1.00261",
        "AMG_Body_Exterior_Aluminum|216|0.90635,0.75095,0.96964,0.90921,0.76229,0.98510",
        "AMG_Body_Exterior_Aluminum|398|0.90729,0.74882,1.00462,0.91016,0.76019,1.02055",
        "AMG_Body_Exterior_Aluminum|90|0.90879,0.74608,1.06107,0.91136,0.75681,1.06644",
        "AMG_Body_Exterior_Aluminum|320|0.90766,0.73630,0.96870,0.91226,0.75016,1.08624",
        "AMG_Body_Exterior_Aluminum|180|0.90777,0.74777,1.02255,0.91063,0.75911,1.03801",
        "AMG_Body_Exterior_Aluminum|158|0.90924,0.74117,0.98589,0.91052,0.74620,0.99172",
        "AMG_Body_Exterior_Aluminum|362|0.90899,0.73795,1.09167,0.91324,0.75509,1.11180",
        "AMG_Body_Exterior_Aluminum|150|0.90954,0.74061,0.99698,0.91077,0.74554,1.00358",
        "AMG_Body_Exterior_Aluminum|224|0.90824,0.74691,1.04002,0.91102,0.75806,1.05866",
        "AMG_Body_Exterior_Aluminum|444|0.90882,0.74507,1.06896,0.91169,0.75641,1.08449",
        "AMG_Body_Exterior_Aluminum|66|0.90945,0.74096,0.99379,0.91061,0.74573,0.99523",
        "AMG_Body_Exterior_Aluminum|220|0.90998,0.73946,1.01351,0.91128,0.74455,1.02028",
        "AMG_Body_Exterior_Aluminum|292|0.90979,0.73998,1.00470,0.91105,0.74497,1.01160",
        "AMG_Body_Exterior_Aluminum|264|0.91026,0.73917,1.02262,0.91142,0.74393,1.02962",
        "AMG_Body_Exterior_Aluminum|204|0.90969,0.73673,1.11069,0.91398,0.75397,1.13464",
        "AMG_Body_Exterior_Blackgloss|56|-0.91399,0.73213,1.06669,-0.91156,0.74253,1.13060",
        "AMG_Body_Exterior_Blackgloss|56|0.90916,0.73789,0.97184,0.91155,0.74838,1.03574",
        "AMG_LOD1_Body|25|-0.91414,0.73056,1.01627,-0.90871,0.74704,1.13398",
        "AMG_LOD1_Body|6|-0.91331,0.73399,1.11000,-0.91254,0.73856,1.11632",
        "AMG_LOD1_Body|4|-0.91305,0.73475,1.09492,-0.91213,0.73944,1.09701",
        "AMG_LOD1_Body|1|-0.91304,0.73590,1.09515,-0.91297,0.73650,1.09577",
        "AMG_LOD1_Body|3|-0.91305,0.73413,1.10649,-0.91244,0.73876,1.10848",
        "AMG_LOD1_Body|1|-0.91299,0.73613,1.09176,-0.91288,0.73667,1.09513",
        "AMG_LOD1_Body|6|-0.91292,0.74309,1.11809,-0.91189,0.75301,1.12379",
        "AMG_LOD1_Body|7|-0.91285,0.74358,1.12175,-0.91087,0.75167,1.12839",
        "AMG_LOD1_Body|2|-0.91272,0.73888,1.09328,-0.91261,0.73954,1.09572",
        "AMG_LOD1_Body|36|-0.91323,0.74201,1.11797,-0.91056,0.75314,1.13454",
        "AMG_LOD1_Body|1|-0.91301,0.73574,1.09186,-0.91236,0.73609,1.09563",
        "AMG_LOD1_Body|9|-0.91330,0.73450,1.09862,-0.91225,0.73933,1.10523",
        "AMG_LOD1_Body|54|-0.91273,0.74302,1.10030,-0.91005,0.75417,1.11713",
        "AMG_LOD1_Body|7|-0.91293,0.73515,1.09012,-0.91201,0.73959,1.09585",
        "AMG_LOD1_Body|2|-0.91210,0.74913,1.11125,-0.91076,0.74934,1.11282",
        "AMG_LOD1_Body|22|-0.91253,0.73608,1.07219,-0.91157,0.74060,1.07920",
        "AMG_LOD1_Body|8|-0.91245,0.74786,1.11575,-0.91047,0.75339,1.11709",
        "AMG_LOD1_Body|17|-0.91288,0.73529,1.08142,-0.91172,0.74023,1.08872",
        "AMG_LOD1_Body|3|-0.91226,0.75095,1.12394,-0.91084,0.75179,1.13056",
        "AMG_LOD1_Body|2|-0.91141,0.74943,1.10654,-0.91059,0.74977,1.11128",
        "AMG_LOD1_Body|40|-0.91219,0.74392,1.08236,-0.90953,0.75523,1.09960",
        "AMG_LOD1_Body|1|-0.91131,0.74667,1.06883,-0.91076,0.74745,1.07547",
        "AMG_LOD1_Body|2|-0.91126,0.74798,1.09816,-0.90996,0.75441,1.09956",
        "AMG_LOD1_Body|16|-0.91059,0.74744,1.03644,-0.90820,0.75750,1.04300",
        "AMG_LOD1_Body|6|-0.91097,0.74700,1.04561,-0.90971,0.75735,1.06383",
        "AMG_LOD1_Body|3|-0.91021,0.75538,1.07720,-0.90932,0.75572,1.08163",
        "AMG_LOD1_Body|3|-0.90992,0.75597,1.06711,-0.90902,0.75631,1.07153",
        "AMG_LOD1_Body|54|-0.91015,0.74788,1.01845,-0.90747,0.75904,1.03528",
        "AMG_LOD1_Body|2|-0.90951,0.75399,1.02939,-0.90818,0.75421,1.03097",
        "AMG_LOD1_Body|2|-0.90954,0.75726,1.03851,-0.90819,0.75750,1.04290",
        "AMG_LOD1_Body|8|-0.90928,0.75309,0.99816,-0.90709,0.75384,1.00600",
        "AMG_LOD1_Body|8|-0.90986,0.75272,1.03390,-0.90789,0.75825,1.03523",
        "AMG_LOD1_Body|22|-0.91176,0.74518,1.06490,-0.90904,0.75626,1.08150",
        "AMG_LOD1_Body|2|-0.90883,0.75429,1.02469,-0.90801,0.75463,1.02942",
        "AMG_LOD1_Body|14|-0.91104,0.74661,1.04544,-0.90845,0.75735,1.06410",
        "AMG_LOD1_Body|3|-0.90832,0.76022,0.98591,-0.90622,0.76105,0.99265",
        "AMG_LOD1_Body|135|-0.91025,0.74374,0.99040,-0.90627,0.76061,1.01256",
        "AMG_LOD1_Body|2|-0.90777,0.76103,0.96967,-0.90573,0.76150,0.97653",
        "AMG_LOD1_Body|50|-0.90959,0.74537,0.96956,-0.90573,0.76184,0.99298",
        "AMG_LOD1_Body|2|-0.90792,0.75745,1.00204,-0.90673,0.75773,1.00497",
        "AMG_LOD1_Body|10|0.90666,0.75273,0.97346,0.90897,0.76115,0.98086",
        "AMG_LOD1_Body|7|0.90670,0.75230,0.97391,0.90903,0.76071,0.98124",
        "AMG_LOD1_Body|2|0.90729,0.75364,1.00463,0.90873,0.76018,1.00522",
        "AMG_LOD1_Body|22|0.90780,0.74777,1.02270,0.91071,0.75909,1.03801",
        "AMG_LOD1_Body|8|0.90682,0.75566,0.98709,0.90888,0.76124,0.98785",
        "AMG_LOD1_Body|2|0.90745,0.75633,0.99238,0.90825,0.75669,0.99712",
        "AMG_LOD1_Body|2|0.90748,0.75647,0.99077,0.90876,0.75661,0.99242",
        "AMG_LOD1_Body|3|0.90777,0.75877,1.02255,0.90866,0.75911,1.02696",
        "AMG_LOD1_Body|54|0.90686,0.74990,0.98705,0.90975,0.76104,1.00261",
        "AMG_LOD1_Body|13|0.90827,0.74691,1.04006,0.91110,0.75801,1.05860",
        "AMG_LOD1_Body|3|0.90804,0.75817,1.03265,0.90893,0.75851,1.03706",
        "AMG_LOD1_Body|35|0.90635,0.75095,0.96965,0.90921,0.76224,0.98510",
        "AMG_LOD1_Body|6|0.90932,0.74117,0.98592,0.90994,0.74581,0.99172",
        "AMG_LOD1_Body|2|0.90947,0.75186,1.09894,0.91059,0.75215,1.10186",
        "AMG_LOD1_Body|9|0.90959,0.74065,0.99701,0.91075,0.74514,1.00358",
        "AMG_LOD1_Body|40|0.90733,0.74882,1.00458,0.91025,0.75998,1.02055",
        "AMG_LOD1_Body|1|0.90965,0.74912,1.02756,0.91045,0.74977,1.03415",
        "AMG_LOD1_Body|6|0.90956,0.74732,1.04028,0.91102,0.75786,1.05836",
        "AMG_LOD1_Body|3|0.90948,0.74096,0.99379,0.91004,0.74573,0.99523",
        "AMG_LOD1_Body|6|0.90989,0.73998,1.00838,0.91104,0.74466,1.01160",
        "AMG_LOD1_Body|2|0.90884,0.75597,1.06125,0.91016,0.75638,1.06563",
        "AMG_LOD1_Body|8|0.90882,0.75083,1.06896,0.91089,0.75641,1.06972",
        "AMG_LOD1_Body|1|0.91021,0.74107,1.00620,0.91077,0.74156,1.00997",
        "AMG_LOD1_Body|2|0.90945,0.75150,1.07425,0.91026,0.75186,1.07899",
        "AMG_LOD1_Body|1|0.90991,0.74403,1.00727,0.91050,0.74422,1.00837",
        "AMG_LOD1_Body|2|0.91039,0.74419,1.00653,0.91051,0.74486,1.00897",
        "AMG_LOD1_Body|2|0.90948,0.75164,1.07264,0.91077,0.75178,1.07429",
        "AMG_LOD1_Body|19|0.91030,0.73934,1.02264,0.91142,0.74394,1.02961",
        "AMG_LOD1_Body|1|0.91073,0.74136,1.00605,0.91080,0.74195,1.00666",
        "AMG_LOD1_Body|16|0.90884,0.74602,1.06111,0.91136,0.75633,1.06648",
        "AMG_LOD1_Body|54|0.90887,0.74507,1.06892,0.91177,0.75621,1.08449",
        "AMG_LOD1_Body|135|0.90899,0.73788,1.09156,0.91324,0.75509,1.11187",
        "AMG_LOD1_Body|5|0.90988,0.74039,1.00471,0.91090,0.74491,1.00727",
        "AMG_LOD1_Body|1|0.91077,0.74116,1.00673,0.91089,0.74174,1.01006",
        "AMG_LOD1_Body|26|0.90766,0.73630,0.96872,0.91232,0.75007,1.08624",
        "AMG_LOD1_Body|18|0.91001,0.73951,1.01352,0.91128,0.74448,1.02027",
        "AMG_LOD1_Body|52|0.90979,0.73673,1.11114,0.91398,0.75365,1.13454",
        "AMG_LOD1_Body|3|0.90977,0.75284,1.11152,0.91193,0.75349,1.11825",
        "AMG_LOD1_Body|8|0.90996,0.74737,1.09730,0.91211,0.74814,1.10514",
        "AMG_LOD1_Body|2|-0.91399,0.73212,1.06669,-0.91156,0.74253,1.13060",
        "AMG_LOD1_Body|2|0.90916,0.73789,0.97184,0.91155,0.74838,1.03574",
        "AMG_LOD1_Body|14|-0.91381,0.73328,1.11936,-0.91287,0.73789,1.12494",
        "AMG_LOD1_Body|14|0.90909,0.74190,0.97710,0.90994,0.74649,0.98260",
        // Bugatti Chiron: chrome EB above the rear plate (found in game with BadgeProbe NEON_ISLAND_BOX, mesh space of the FBX)
        "chassis_Mesh|1483|-0.05761,-2.46847,0.15020,0.06229,-2.39720,0.19311",
        // M4 G82: M badges on both gills and the M4 badge in the grille (the three parts hold nothing else)
        "Mesh.157|22|-0.91208,0.68746,1.06097,-0.91175,0.69029,1.06670",
        "Mesh.157|24|-0.91170,0.68795,1.05603,-0.91138,0.69054,1.06156",
        "Mesh.157|10|-0.91135,0.68778,1.05392,-0.91123,0.69026,1.05648",
        "Mesh.157|11|-0.91132,0.69049,1.05545,-0.91072,0.69141,1.05714",
        "Mesh.157|40|-0.91122,0.68783,1.05039,-0.91094,0.69114,1.05479",
        "Mesh.157|10|-0.91094,0.68798,1.04815,-0.91082,0.69046,1.05071",
        "Mesh.157|10|-0.91090,0.69069,1.04967,-0.91079,0.69160,1.05136",
        "Mesh.157|42|-0.91080,0.68802,1.04462,-0.91011,0.69133,1.04901",
        "Mesh.157|33|-0.91054,0.68820,1.03947,-0.91020,0.69100,1.04511",
        "Mesh.157|31|-0.91014,0.68812,1.03420,-0.90985,0.69122,1.04014",
        "Mesh.157|35|-0.90981,0.68880,1.02794,-0.90936,0.69152,1.03524",
        "Mesh.157|24|-0.90933,0.68906,1.02295,-0.90901,0.69164,1.02849",
        "Mesh.157|22|-0.90896,0.68913,1.01771,-0.90864,0.69190,1.02339",
        "Mesh.157|10|-0.90859,0.68932,1.00908,-0.90801,0.69215,1.01811",
        "Mesh.157|10|0.19677,0.63872,2.38082,0.20537,0.64128,2.38207",
        "Mesh.157|22|0.20508,0.63871,2.38009,0.21046,0.64133,2.38087",
        "Mesh.157|35|0.21493,0.63877,2.37843,0.22186,0.64128,2.37944",
        "Mesh.157|24|0.21013,0.63880,2.37937,0.21537,0.64123,2.38013",
        "Mesh.157|31|0.22097,0.63815,2.37775,0.22658,0.64121,2.37856",
        "Mesh.157|33|0.22603,0.63851,2.37705,0.23137,0.64115,2.37783",
        "Mesh.157|41|0.23099,0.63845,2.37611,0.23512,0.64164,2.37711",
        "Mesh.157|10|0.23439,0.63847,2.37627,0.23676,0.64089,2.37661",
        "Mesh.157|10|0.23576,0.64116,2.37618,0.23735,0.64202,2.37642",
        "Mesh.157|40|0.23654,0.63845,2.37570,0.24068,0.64164,2.37630",
        "Mesh.157|11|0.23986,0.63847,2.37523,0.24232,0.64089,2.37581",
        "Mesh.157|10|0.24131,0.64116,2.37538,0.24291,0.64202,2.37561",
        "Mesh.157|24|0.24196,0.63861,2.37476,0.24720,0.64104,2.37552",
        "Mesh.157|24|0.24664,0.63849,2.37382,0.25214,0.64116,2.37482",
        "Mesh.157|22|0.90879,0.68967,1.01242,0.90916,0.69270,1.01784",
        "Mesh.157|24|0.90901,0.68971,1.01752,0.90936,0.69249,1.02278",
        "Mesh.157|10|0.90925,0.68925,1.02253,0.90947,0.69185,1.02483",
        "Mesh.157|10|0.90917,0.69208,1.02199,0.90928,0.69304,1.02359",
        "Mesh.157|10|0.90942,0.69175,1.02772,0.90953,0.69271,1.02931",
        "Mesh.157|40|0.90931,0.68903,1.02423,0.90962,0.69245,1.02834",
        "Mesh.157|10|0.90950,0.68892,1.02826,0.90972,0.69152,1.03056",
        "Mesh.157|40|0.90956,0.68870,1.02996,0.90987,0.69212,1.03406",
        "Mesh.157|33|0.90973,0.68846,1.03383,0.91009,0.69146,1.03918",
        "Mesh.157|31|0.90994,0.68780,1.03877,0.91034,0.69124,1.04437",
        "Mesh.157|24|0.91044,0.68782,1.05032,0.91079,0.69060,1.05558",
        "Mesh.157|35|0.91015,0.68808,1.04364,0.91058,0.69103,1.05063",
        "Mesh.157|22|0.91066,0.68742,1.05539,0.91103,0.69040,1.06077",
        "Mesh.157|10|0.91089,0.68695,1.06063,0.91140,0.69005,1.06934",
        "Mesh.158|24|-0.91160,0.68867,1.05769,-0.91087,0.68965,1.05994",
        "Mesh.158|24|-0.91170,0.68792,1.05603,-0.91078,0.69054,1.06160",
        "Mesh.158|48|-0.91208,0.68743,1.06097,-0.91115,0.69029,1.06674",
        "Mesh.158|24|-0.91135,0.68775,1.05392,-0.91064,0.69026,1.05652",
        "Mesh.158|23|-0.91132,0.69047,1.05545,-0.91061,0.69141,1.05718",
        "Mesh.158|84|-0.91122,0.68780,1.05039,-0.91034,0.69114,1.05483",
        "Mesh.158|24|-0.91094,0.68794,1.04815,-0.91022,0.69046,1.05075",
        "Mesh.158|24|-0.91090,0.69066,1.04967,-0.91020,0.69160,1.05140",
        "Mesh.158|82|-0.91080,0.68799,1.04462,-0.90993,0.69133,1.04905",
        "Mesh.158|38|-0.91014,0.68809,1.03420,-0.90925,0.69122,1.04018",
        "Mesh.158|24|-0.91006,0.68950,1.03636,-0.90934,0.69048,1.03860",
        "Mesh.158|46|-0.91054,0.68817,1.03947,-0.90960,0.69100,1.04515",
        "Mesh.158|20|-0.91041,0.68992,1.04191,-0.90971,0.69025,1.04338",
        "Mesh.158|24|-0.90923,0.68977,1.02462,-0.90850,0.69075,1.02686",
        "Mesh.158|74|-0.90981,0.68877,1.02794,-0.90876,0.69152,1.03528",
        "Mesh.158|24|-0.90933,0.68902,1.02295,-0.90841,0.69164,1.02853",
        "Mesh.158|34|-0.91170,0.68661,1.00702,-0.90428,0.69348,1.07034",
        "Mesh.158|48|-0.90896,0.68910,1.01771,-0.90804,0.69190,1.02344",
        "Mesh.158|24|-0.90859,0.68929,1.00908,-0.90741,0.69215,1.01815",
        "Mesh.158|355|-0.91009,0.69285,1.00989,-0.90466,0.70693,1.04739",
        "Mesh.158|124|-0.91089,0.69211,1.05160,-0.90609,0.70555,1.07029",
        "Mesh.158|24|0.19669,0.63872,2.38025,0.20537,0.64128,2.38207",
        "Mesh.158|48|0.20500,0.63871,2.37951,0.21046,0.64133,2.38087",
        "Mesh.158|24|0.21004,0.63880,2.37880,0.21537,0.64123,2.38013",
        "Mesh.158|24|0.21162,0.63950,2.37903,0.21379,0.64040,2.37991",
        "Mesh.158|355|0.19776,0.64322,2.37310,0.23353,0.65567,2.38166",
        "Mesh.158|74|0.21484,0.63877,2.37786,0.22186,0.64128,2.37944",
        "Mesh.158|24|0.22292,0.63962,2.37739,0.22509,0.64051,2.37827",
        "Mesh.158|38|0.22089,0.63815,2.37717,0.22658,0.64121,2.37856",
        "Mesh.158|20|0.22824,0.64019,2.37672,0.22969,0.64045,2.37749",
        "Mesh.158|46|0.22595,0.63851,2.37648,0.23137,0.64115,2.37783",
        "Mesh.158|83|0.23090,0.63845,2.37593,0.23512,0.64164,2.37711",
        "Mesh.158|24|0.23430,0.63847,2.37569,0.23676,0.64089,2.37661",
        "Mesh.158|24|0.23567,0.64116,2.37561,0.23735,0.64202,2.37642",
        "Mesh.158|84|0.23646,0.63845,2.37513,0.24068,0.64164,2.37630",
        "Mesh.158|23|0.23986,0.63847,2.37489,0.24232,0.64089,2.37581",
        "Mesh.158|24|0.24187,0.63861,2.37418,0.24720,0.64104,2.37552",
        "Mesh.158|24|0.24123,0.64116,2.37480,0.24291,0.64202,2.37561",
        "Mesh.158|124|0.23707,0.64335,2.36993,0.25489,0.65580,2.37586",
        "Mesh.158|24|0.24345,0.63931,2.37441,0.24562,0.64020,2.37529",
        "Mesh.158|46|0.24664,0.63849,2.37346,0.25214,0.64116,2.37482",
        "Mesh.158|34|0.19428,0.63793,2.37012,0.25527,0.64258,2.38181",
        "Mesh.158|124|0.90393,0.69445,1.00949,0.90871,0.70750,1.02827",
        "Mesh.158|34|0.90502,0.68585,1.00922,0.91095,0.69431,1.07149",
        "Mesh.158|355|0.90481,0.69159,1.03207,0.91076,0.70633,1.06954",
        "Mesh.158|48|0.90820,0.68964,1.01242,0.90916,0.69270,1.01787",
        "Mesh.158|24|0.90857,0.69205,1.02199,0.90928,0.69304,1.02361",
        "Mesh.158|24|0.90865,0.68922,1.02253,0.90947,0.69185,1.02486",
        "Mesh.158|84|0.90871,0.68900,1.02423,0.90962,0.69245,1.02836",
        "Mesh.158|24|0.90882,0.69172,1.02772,0.90953,0.69271,1.02934",
        "Mesh.158|24|0.90890,0.68889,1.02826,0.90972,0.69152,1.03058",
        "Mesh.158|24|0.90853,0.69049,1.01909,0.90926,0.69154,1.02122",
        "Mesh.158|20|0.90924,0.69029,1.03552,0.90991,0.69065,1.03694",
        "Mesh.158|46|0.90913,0.68843,1.03383,0.91009,0.69146,1.03920",
        "Mesh.158|24|0.90842,0.68968,1.01752,0.90936,0.69249,1.02280",
        "Mesh.158|74|0.90956,0.68805,1.04364,0.91058,0.69103,1.05066",
        "Mesh.158|84|0.90896,0.68867,1.02996,0.90987,0.69212,1.03409",
        "Mesh.158|38|0.90935,0.68777,1.03877,0.91034,0.69124,1.04439",
        "Mesh.158|24|0.90945,0.68938,1.04026,0.91017,0.69044,1.04239",
        "Mesh.158|48|0.91007,0.68739,1.05539,0.91103,0.69040,1.06080",
        "Mesh.158|24|0.91030,0.68692,1.06063,0.91140,0.69005,1.06936",
        "Mesh.158|24|0.90996,0.68860,1.05190,0.91069,0.68965,1.05403",
        "Mesh.158|24|0.90985,0.68779,1.05032,0.91079,0.69060,1.05561",
        "Mesh.159|16|-0.90929,0.69409,1.01071,-0.90819,0.70648,1.03257",
        "Mesh.159|16|0.19900,0.64364,2.37856,0.21922,0.65525,2.38155",
        "Mesh.159|16|0.90899,0.69207,1.04783,0.91070,0.70525,1.06861",
        // round 3: Bugatti Chiron BUGATTI letters on the four calipers (seven pieces each)
        "hub_lf|63|0.07672,-0.20468,-0.00794,0.07863,-0.18166,0.00809",
        "hub_lf|54|0.07703,-0.20564,-0.02016,0.07900,-0.18281,-0.00684",
        "hub_lf|52|0.07741,-0.20652,-0.03551,0.07946,-0.18371,-0.02220",
        "hub_lf|113|0.07668,-0.20366,0.01057,0.07847,-0.18105,0.02426",
        "hub_lf|30|0.07741,-0.20676,-0.04270,0.07922,-0.18436,-0.03759",
        "hub_lf|84|0.07673,-0.20278,0.02702,0.07860,-0.18018,0.04162",
        "hub_lf|107|0.07692,-0.20220,0.04277,0.07889,-0.17907,0.05693",
        "hub_rf|64|-0.07863,-0.20394,0.00520,-0.07672,-0.18094,0.02125",
        "hub_rf|106|-0.07890,-0.20746,-0.04244,-0.07692,-0.18424,-0.02879",
        "hub_rf|52|-0.07946,-0.20231,0.03781,-0.07741,-0.17951,0.05112",
        "hub_rf|52|-0.07900,-0.20322,0.02246,-0.07703,-0.18042,0.03577",
        "hub_rf|111|-0.07847,-0.20491,-0.00979,-0.07669,-0.18226,0.00362",
        "hub_rf|30|-0.07922,-0.20126,0.05212,-0.07741,-0.17887,0.05722",
        "hub_rf|88|-0.07860,-0.20615,-0.02689,-0.07673,-0.18348,-0.01221",
        "hub_lb|26|0.10029,0.16762,0.08091,0.10212,0.19239,0.08775",
        "hub_lb|99|0.10010,0.17834,-0.00816,0.10215,0.20343,0.00893",
        "hub_lb|59|0.10051,0.17280,0.02720,0.10241,0.19848,0.04471",
        "hub_lb|48|0.10029,0.16947,0.06559,0.10227,0.19479,0.08028",
        "hub_lb|48|0.10047,0.17148,0.04885,0.10240,0.19678,0.06354",
        "hub_lb|111|0.10040,0.17566,0.01108,0.10233,0.20064,0.02646",
        "hub_lb|115|0.09963,0.18008,-0.02623,0.10177,0.20596,-0.01058",
        "hub_rb|96|-0.10214,0.17036,0.05232,-0.10008,0.19544,0.06931",
        "hub_rb|52|-0.10226,0.18007,-0.01693,-0.10026,0.20540,-0.00217",
        "hub_rb|108|-0.10175,0.16738,0.07034,-0.09961,0.19306,0.08690",
        "hub_rb|30|-0.10211,0.18155,-0.02700,-0.10026,0.20632,-0.01996",
        "hub_rb|59|-0.10240,0.17459,0.01333,-0.10048,0.20036,0.03080",
        "hub_rb|52|-0.10238,0.17773,-0.00023,-0.10045,0.20307,0.01453",
        "hub_rb|109|-0.10231,0.17279,0.03377,-0.10038,0.19771,0.04954",
        // M8: M logo (M and three stripes) on the four calipers, M8 badges with stripes on both head rests
        "mycar-wheelbrake.Bk.L|11|0.07499,-0.02118,-0.01425,0.07499,0.00898,0.00651",
        "mycar-wheelbrake.Bk.L|2|0.07499,-0.00237,-0.01543,0.07499,0.01787,0.00255",
        "mycar-wheelbrake.Bk.L|2|0.07499,0.00562,-0.01650,0.07499,0.02586,0.00149",
        "mycar-wheelbrake.Bk.L|2|0.07499,0.01361,-0.01757,0.07499,0.03385,0.00042",
        "mycar-wheelbrake.Bk.R|11|-0.07498,-0.02118,-0.00651,-0.07498,0.00898,0.01425",
        "mycar-wheelbrake.Bk.R|2|-0.07498,-0.00237,-0.00255,-0.07498,0.01787,0.01543",
        "mycar-wheelbrake.Bk.R|2|-0.07498,0.00562,-0.00149,-0.07498,0.02586,0.01650",
        "mycar-wheelbrake.Bk.R|2|-0.07498,0.01361,-0.00042,-0.07498,0.03385,0.01757",
        "mycar-wheelbrake.Ft.L|11|0.07499,-0.02118,-0.01425,0.07499,0.00898,0.00651",
        "mycar-wheelbrake.Ft.L|2|0.07499,-0.00237,-0.01543,0.07499,0.01787,0.00255",
        "mycar-wheelbrake.Ft.L|2|0.07499,0.00562,-0.01650,0.07499,0.02586,0.00149",
        "mycar-wheelbrake.Ft.L|2|0.07499,0.01361,-0.01757,0.07499,0.03385,0.00042",
        "mycar-wheelbrake.Ft.R|11|-0.07499,-0.02118,-0.00651,-0.07499,0.00898,0.01425",
        "mycar-wheelbrake.Ft.R|2|-0.07499,-0.00237,-0.00255,-0.07499,0.01787,0.01543",
        "mycar-wheelbrake.Ft.R|2|-0.07499,0.00562,-0.00149,-0.07499,0.02586,0.01650",
        "mycar-wheelbrake.Ft.R|2|-0.07499,0.01361,-0.00042,-0.07499,0.03385,0.01757",
        "m8f92_seat_FR.004_m8f92_Interior_0|268|-0.44612,0.59522,1.06300,-0.34733,0.59898,1.09143",
        "m8f92_seat_FR.004_m8f92_Interior_0|2|-0.42724,0.59573,1.07133,-0.41547,0.59626,1.08261",
        "m8f92_seat_FR.004_m8f92_Interior_0|2|-0.42160,0.59573,1.07133,-0.41032,0.59626,1.08261",
        "m8f92_seat_FR.004_m8f92_Interior_0|2|-0.41621,0.59573,1.07133,-0.40493,0.59626,1.08261",
        "m8f92_seat_FR.004_m8f92_Interior_0|11|-0.41082,0.59573,1.07133,-0.39145,0.59626,1.08261",
        "m8f92_seat_FR.004_m8f92_Interior_0|26|-0.38801,0.59573,1.07133,-0.37160,0.59626,1.08261",
        "m8f92_seat_FL.004_m8f92_Interior_0|2|0.36645,0.65309,1.07099,0.37796,0.65361,1.08276",
        "m8f92_seat_FL.004_m8f92_Interior_0|2|0.37209,0.65309,1.07149,0.38337,0.65361,1.08276",
        "m8f92_seat_FL.004_m8f92_Interior_0|2|0.37723,0.65309,1.07149,0.38876,0.65361,1.08276",
        "m8f92_seat_FL.004_m8f92_Interior_0|11|0.38287,0.65309,1.07149,0.40223,0.65361,1.08276",
        "m8f92_seat_FL.004_m8f92_Interior_0|26|0.40566,0.65309,1.07099,0.42209,0.65361,1.08276",
        "m8f92_seat_FL.004_m8f92_Interior_0|268|0.34733,0.65258,1.06315,0.44612,0.65608,1.09159",
        // GT2 RS: PORSCHE letters on the engine lid and on the rear wing
        "Porsche_911_GT2_RS_3D_from_CSR2:Coloured_Geo_lodA_coloured_0|73|0.09560,0.99660,-1.71820,0.13130,1.00340,-1.69820",
        "Porsche_911_GT2_RS_3D_from_CSR2:Coloured_Geo_lodA_coloured_0|111|-0.13170,0.99670,-1.71810,-0.09520,1.00350,-1.69760",
        "Porsche_911_GT2_RS_3D_from_CSR2:Coloured_Geo_lodA_coloured_0|128|-0.09310,0.99810,-1.71770,-0.05730,1.00430,-1.69790",
        "Porsche_911_GT2_RS_3D_from_CSR2:Coloured_Geo_lodA_coloured_0|111|-0.05540,0.99890,-1.71750,-0.01930,1.00510,-1.69830",
        "Porsche_911_GT2_RS_3D_from_CSR2:Coloured_Geo_lodA_coloured_0|146|-0.01710,0.99940,-1.71790,0.01890,1.00530,-1.69860",
        "Porsche_911_GT2_RS_3D_from_CSR2:Coloured_Geo_lodA_coloured_0|80|0.02140,0.99880,-1.71770,0.05600,1.00500,-1.69840",
        "Porsche_911_GT2_RS_3D_from_CSR2:Coloured_Geo_lodA_coloured_0|56|0.05840,0.99800,-1.71790,0.09230,1.00430,-1.69830",
        "Porsche_911_GT2_RS_3D_from_CSR2:Coloured_Geo_lodA_coloured_0|30|-0.71580,1.15890,-2.07340,-0.53290,1.17520,-1.95940|carbon:Porsche_911_GT2_RS_3D_from_CSR2:Carbon1_Geo_lodA_carbon_0",
        "Porsche_911_GT2_RS_3D_from_CSR2:Coloured_Geo_lodA_coloured_0|54|-0.10090,1.17130,-2.09800,0.08770,1.18590,-1.99930|carbon:Porsche_911_GT2_RS_3D_from_CSR2:Carbon1_Geo_lodA_carbon_0",
        "Porsche_911_GT2_RS_3D_from_CSR2:Coloured_Geo_lodA_coloured_0|30|-0.30420,1.16960,-2.09750,-0.12580,1.18510,-1.99410|carbon:Porsche_911_GT2_RS_3D_from_CSR2:Carbon1_Geo_lodA_carbon_0",
        "Porsche_911_GT2_RS_3D_from_CSR2:Coloured_Geo_lodA_coloured_0|20|-0.50320,1.16600,-2.09080,-0.32870,1.18240,-1.98090|carbon:Porsche_911_GT2_RS_3D_from_CSR2:Carbon1_Geo_lodA_carbon_0",
        "Porsche_911_GT2_RS_3D_from_CSR2:Coloured_Geo_lodA_coloured_0|49|0.52950,1.15900,-2.07500,0.71410,1.17040,-1.96060|carbon:Porsche_911_GT2_RS_3D_from_CSR2:Carbon1_Geo_lodA_carbon_0",
        "Porsche_911_GT2_RS_3D_from_CSR2:Coloured_Geo_lodA_coloured_0|41|0.11060,1.16950,-2.09850,0.29680,1.18520,-1.99540|carbon:Porsche_911_GT2_RS_3D_from_CSR2:Carbon1_Geo_lodA_carbon_0",
        "Porsche_911_GT2_RS_3D_from_CSR2:Coloured_Geo_lodA_coloured_0|52|0.32150,1.16630,-2.09040,0.50450,1.18200,-1.98330|carbon:Porsche_911_GT2_RS_3D_from_CSR2:Carbon1_Geo_lodA_carbon_0",
        // R8: four rings on the steering wheel hub (relief part of the interior mesh, whole and split off as steering wheel)
        "untitled:Kit2_Interior_Geo_lodA_Kit2_Interior_Geo_lodA_Audi_R8V10GTRewardRecycled_2023InteriorC_Material_untitled:Audi_R8V10GTRewardRecycled_2023InteriorC_Material1_0 steering wheel|120|-0.39078,0.57264,0.34040,-0.32758,0.59583,0.34804",
        "untitled:Kit2_Interior_Geo_lodA_Kit2_Interior_Geo_lodA_Audi_R8V10GTRewardRecycled_2023InteriorC_Material_untitled:Audi_R8V10GTRewardRecycled_2023InteriorC_Material1_0|120|-0.39078,0.57264,0.34040,-0.32758,0.59583,0.34804",
        // GT2 RS: crest-shaped shield on the steering wheel hub (paint material, blank since round 1)
        "Porsche_911_GT2_RS_3D_from_CSR2:Paint_Geo_lodA_phong4_0|24|-0.34990,0.74950,0.21320,-0.32000,0.78780,0.22490",
        // R35: GT-R relief letters on the steering wheel hub
        "r35_steer_2017_r35_steeringwheel_0|152|-0.39278,-0.12200,0.86998,-0.34482,-0.11556,0.88204",
        "r35_steer_2017_r35_steeringwheel_0|310|-0.39088,-0.11770,0.84833,-0.34444,-0.10814,0.86981",
        // AMG GT 63 S: star (and its ring) on the steering wheel, AMG badge on the rim lip of the four wheels (LOD0 and LOD1)
        "AMG_SteeringWheel|312|-0.02942,-0.02413,-0.04724,0.02942,0.01751,-0.02388",
        "AMG_SteeringWheel|512|-0.03472,-0.04086,-0.05453,0.03472,0.01826,-0.01741",
        "AMG_Wheel_FL|220|-0.12345,0.25825,-0.04829,-0.11090,0.27501,0.04483",
        "AMG_Wheel_FL|18|-0.12372,0.26189,0.02392,-0.12371,0.27115,0.03600",
        "AMG_Wheel_FL|18|-0.12372,0.26298,0.01979,-0.12371,0.27150,0.02719",
        "AMG_Wheel_FL|18|-0.12372,0.26337,0.01678,-0.12371,0.27173,0.02324",
        "AMG_Wheel_FL|18|-0.12372,0.26366,0.01396,-0.12371,0.27191,0.01992",
        "AMG_Wheel_FL|18|-0.12372,0.26387,0.01137,-0.12371,0.27205,0.01708",
        "AMG_Wheel_FL|88|-0.12372,0.26393,-0.02232,-0.12370,0.27241,-0.00526",
        "AMG_Wheel_FL|70|-0.12372,0.26242,-0.03875,-0.12370,0.27159,-0.02383",
        "AMG_Wheel_FL|94|-0.12372,0.26408,-0.00444,-0.12371,0.27241,0.01389",
        "AMG_Wheel_FL_LOD1|37|-0.12347,0.25878,-0.04770,-0.12291,0.27520,0.04424",
        "AMG_Wheel_FL_LOD1|36|-0.12294,0.25867,-0.04829,-0.11191,0.27501,0.04483",
        "AMG_Wheel_FL_LOD1|2|-0.12372,0.26220,0.02425,-0.12372,0.27084,0.03567",
        "AMG_Wheel_FL_LOD1|2|-0.12372,0.26328,0.02013,-0.12372,0.27120,0.02686",
        "AMG_Wheel_FL_LOD1|2|-0.12372,0.26367,0.01712,-0.12372,0.27143,0.02291",
        "AMG_Wheel_FL_LOD1|2|-0.12372,0.26396,0.01430,-0.12372,0.27161,0.01959",
        "AMG_Wheel_FL_LOD1|10|-0.12372,0.26425,-0.02201,-0.12372,0.27210,-0.00556",
        "AMG_Wheel_FL_LOD1|10|-0.12374,0.26274,-0.03843,-0.12371,0.27128,-0.02414",
        "AMG_Wheel_FL_LOD1|13|-0.12372,0.26438,-0.00414,-0.12372,0.27212,0.01356",
        "AMG_Wheel_FL_LOD1|1|-0.12374,0.26419,0.01065,-0.12372,0.27017,0.01390",
        "AMG_Wheel_FR|220|0.11090,0.25825,-0.04483,0.12345,0.27501,0.04829",
        "AMG_Wheel_FR|18|0.12371,0.26189,-0.03600,0.12372,0.27115,-0.02392",
        "AMG_Wheel_FR|18|0.12371,0.26298,-0.02719,0.12372,0.27150,-0.01979",
        "AMG_Wheel_FR|18|0.12371,0.26337,-0.02324,0.12372,0.27173,-0.01678",
        "AMG_Wheel_FR|18|0.12371,0.26366,-0.01992,0.12372,0.27191,-0.01396",
        "AMG_Wheel_FR|18|0.12371,0.26387,-0.01708,0.12372,0.27205,-0.01137",
        "AMG_Wheel_FR|88|0.12370,0.26393,0.00526,0.12372,0.27241,0.02232",
        "AMG_Wheel_FR|70|0.12370,0.26242,0.02383,0.12372,0.27159,0.03875",
        "AMG_Wheel_FR|94|0.12371,0.26408,-0.01389,0.12372,0.27241,0.00444",
        "AMG_Wheel_FR_LOD1|35|0.12301,0.25877,-0.04424,0.12347,0.27435,0.04770",
        "AMG_Wheel_FR_LOD1|36|0.11191,0.25867,-0.04483,0.12294,0.27501,0.04829",
        "AMG_Wheel_FR_LOD1|2|0.12372,0.26220,-0.03567,0.12372,0.27084,-0.02425",
        "AMG_Wheel_FR_LOD1|2|0.12372,0.26328,-0.02686,0.12372,0.27120,-0.02013",
        "AMG_Wheel_FR_LOD1|2|0.12372,0.26367,-0.02291,0.12372,0.27143,-0.01712",
        "AMG_Wheel_FR_LOD1|2|0.12372,0.26396,-0.01959,0.12372,0.27161,-0.01430",
        "AMG_Wheel_FR_LOD1|10|0.12372,0.26425,0.00556,0.12372,0.27210,0.02201",
        "AMG_Wheel_FR_LOD1|10|0.12371,0.26274,0.02414,0.12374,0.27128,0.03843",
        "AMG_Wheel_FR_LOD1|13|0.12372,0.26438,-0.01356,0.12372,0.27212,0.00414",
        "AMG_Wheel_FR_LOD1|1|0.12372,0.26419,-0.01390,0.12374,0.27017,-0.01065",
        "AMG_Wheel_RL|220|-0.12345,0.25825,-0.04829,-0.11090,0.27501,0.04483",
        "AMG_Wheel_RL|18|-0.12372,0.26189,0.02392,-0.12371,0.27115,0.03600",
        "AMG_Wheel_RL|18|-0.12372,0.26298,0.01979,-0.12371,0.27150,0.02719",
        "AMG_Wheel_RL|18|-0.12372,0.26337,0.01678,-0.12371,0.27173,0.02324",
        "AMG_Wheel_RL|18|-0.12372,0.26366,0.01396,-0.12371,0.27191,0.01992",
        "AMG_Wheel_RL|18|-0.12372,0.26387,0.01137,-0.12371,0.27205,0.01708",
        "AMG_Wheel_RL|88|-0.12372,0.26393,-0.02232,-0.12370,0.27241,-0.00526",
        "AMG_Wheel_RL|70|-0.12372,0.26242,-0.03875,-0.12370,0.27159,-0.02383",
        "AMG_Wheel_RL|94|-0.12372,0.26408,-0.00444,-0.12371,0.27241,0.01389",
        "AMG_Wheel_RL_LOD1|38|-0.12347,0.25877,-0.04770,-0.12291,0.27520,0.04424",
        "AMG_Wheel_RL_LOD1|36|-0.12294,0.25867,-0.04829,-0.11191,0.27501,0.04483",
        "AMG_Wheel_RL_LOD1|2|-0.12372,0.26220,0.02425,-0.12372,0.27084,0.03566",
        "AMG_Wheel_RL_LOD1|2|-0.12372,0.26328,0.02013,-0.12372,0.27120,0.02686",
        "AMG_Wheel_RL_LOD1|2|-0.12372,0.26367,0.01712,-0.12372,0.27143,0.02291",
        "AMG_Wheel_RL_LOD1|2|-0.12372,0.26396,0.01430,-0.12372,0.27161,0.01959",
        "AMG_Wheel_RL_LOD1|10|-0.12372,0.26425,-0.02201,-0.12372,0.27210,-0.00556",
        "AMG_Wheel_RL_LOD1|10|-0.12374,0.26274,-0.03843,-0.12371,0.27128,-0.02414",
        "AMG_Wheel_RL_LOD1|13|-0.12372,0.26438,-0.00414,-0.12372,0.27212,0.01356",
        "AMG_Wheel_RL_LOD1|1|-0.12374,0.26419,0.01065,-0.12372,0.27017,0.01390",
        "AMG_Wheel_RR|220|0.11090,0.25825,-0.04483,0.12345,0.27501,0.04829",
        "AMG_Wheel_RR|18|0.12371,0.26189,-0.03600,0.12372,0.27115,-0.02392",
        "AMG_Wheel_RR|18|0.12371,0.26298,-0.02719,0.12372,0.27150,-0.01979",
        "AMG_Wheel_RR|18|0.12371,0.26337,-0.02324,0.12372,0.27173,-0.01678",
        "AMG_Wheel_RR|18|0.12371,0.26366,-0.01992,0.12372,0.27191,-0.01396",
        "AMG_Wheel_RR|18|0.12371,0.26387,-0.01708,0.12372,0.27205,-0.01137",
        "AMG_Wheel_RR|88|0.12370,0.26393,0.00526,0.12372,0.27241,0.02232",
        "AMG_Wheel_RR|70|0.12370,0.26242,0.02383,0.12372,0.27159,0.03875",
        "AMG_Wheel_RR|94|0.12371,0.26408,-0.01389,0.12372,0.27241,0.00444",
        "AMG_Wheel_RR_LOD1|38|0.12291,0.25878,-0.04424,0.12347,0.27520,0.04770",
        "AMG_Wheel_RR_LOD1|36|0.11191,0.25867,-0.04483,0.12294,0.27501,0.04829",
        "AMG_Wheel_RR_LOD1|2|0.12372,0.26220,-0.03567,0.12372,0.27084,-0.02425",
        "AMG_Wheel_RR_LOD1|2|0.12372,0.26328,-0.02686,0.12372,0.27120,-0.02013",
        "AMG_Wheel_RR_LOD1|2|0.12372,0.26367,-0.02291,0.12372,0.27143,-0.01712",
        "AMG_Wheel_RR_LOD1|2|0.12372,0.26396,-0.01959,0.12372,0.27161,-0.01430",
        "AMG_Wheel_RR_LOD1|10|0.12372,0.26425,0.00556,0.12372,0.27210,0.02201",
        "AMG_Wheel_RR_LOD1|10|0.12371,0.26274,0.02414,0.12374,0.27128,0.03843",
        "AMG_Wheel_RR_LOD1|13|0.12372,0.26438,-0.01356,0.12372,0.27212,0.00414",
        "AMG_Wheel_RR_LOD1|1|0.12372,0.26419,-0.01390,0.12374,0.27017,-0.01065",
    };
    static readonly Dictionary<Texture, string> originalName = new Dictionary<Texture, string>();
    static readonly Dictionary<(Texture, string), Texture2D> painted = new Dictionary<(Texture, string), Texture2D>();
    static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

    // '*' alone matches anything, 'name*' every name that starts with it (renamed copies such as "phong11 (E92 tire rubber)")
    static bool Match(string pattern, string name) =>
        pattern == "*" || pattern == name || (pattern.EndsWith("*", StringComparison.Ordinal) && name.StartsWith(pattern.Substring(0, pattern.Length - 1), StringComparison.Ordinal));

    static void Blank(Renderer r)
    {
        r.GetSharedMaterials(materials);
        foreach (var m in materials)
        {
            if (m == null || blanked.ContainsKey(m)) continue;
            blanked[m] = true;   // each material is judged once, on the first renderer that shows it
            for (int pass = 0; pass < 2; pass++)   // 0 base colour, 1 normal map
            {
                bool normal = pass == 1;
                string prop = normal ? (m.HasProperty("normalTexture") ? "normalTexture" : "_BumpMap")
                                     : m.HasProperty("baseColorTexture") ? "baseColorTexture" : m.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
                if (!m.HasProperty(prop)) continue;
                var old = m.GetTexture(prop);
                string oldName = old == null ? null : originalName.TryGetValue(old, out var on) ? on : old.name;
                var ops = new List<string>();
                foreach (var row in BlankRows)
                {
                    var p = row.Split('|');
                    if ((p.Length > 5 && p[5] == "n") != normal || !Match(p[0], r.name) || !Match(p[1], m.name)) continue;
                    if (p[2] != "*" && oldName != p[2]) continue;
                    ops.Add(p[3] + "|" + (p.Length > 4 ? p[4] : ""));
                }
                if (ops.Count == 0) continue;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                // the same picture with the same rows (G82 Symbols in three materials, AMG interior atlas) is painted once
                var key = (old, normal + "|" + string.Join("#", ops));
                if (!painted.TryGetValue(key, out var tex) || tex == null)
                {
                    tex = Paint(old, ops, normal);
                    tex.name = "NeonNoBadges " + m.name;
                    painted[key] = tex;
                    if (old != null) originalName[tex] = oldName;
                }
                m.SetTexture(prop, tex);
                Hidden++;
                Debug.Log("NEONLOGO Textur " + (normal ? "Relief " : "") + "uebermalt: " + m.name + " (" + r.name + ", " + (oldName ?? "-") + ", " + ops.Count + " Zeilen, " + clock.Elapsed.TotalMilliseconds.ToString("F0") + " ms)");
            }
        }
        materials.Clear();
    }

    // Copy of a texture that is not CPU readable (glTFast keeps none) through the GPU, then painted:
    // ops "colour|areas": colour "r,g,b", "@u,v" (the original's pixel there) or empty (areas that bring their own pixels);
    // areas "u0,v0,u1,v1" (fill), "o:cu,cv,r0,r1" (ring fill), "o:cu,cv,r0,r1,u,v" (ring: every pixel takes the pixel at the same
    // radius in the direction of the point u,v - tyre lettering goes, the sidewall's radial shading stays; normal maps turned along),
    // "m:u0,v0,u1,v1" (pixels mirrored about the vertical centre line). u,v and radii are fractions of the width/height of the
    // image as it is stored (top left = 0,0); no areas: the whole picture becomes the colour.
    // Normal maps are read and written linear; painted copies are at most 2048 pixels wide (4K tyres of the SVJ).
    static Texture2D Paint(Texture old, List<string> ops, bool normal)
    {
        if (old == null || ops.TrueForAll(o => o.EndsWith("|", StringComparison.Ordinal) && !o.StartsWith("@", StringComparison.Ordinal)))
        {
            var c = Colour(ops[0].Split('|')[0], null, 0, 0);
            var flat = new Texture2D(4, 4, TextureFormat.RGBA32, false, normal);
            var fp = new Color32[16];
            for (int i = 0; i < 16; i++) fp[i] = c;
            flat.SetPixels32(fp); flat.Apply(false, true);
            return flat;
        }
        int w = old.width, h = old.height;
        while (w > 2048) { w /= 2; h /= 2; }
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, normal ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
        Graphics.Blit(old, rt);
        var was = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, normal) { wrapMode = old.wrapMode, filterMode = old.filterMode, anisoLevel = old.anisoLevel };
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
        RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
        var px = tex.GetPixels32();
        var src = (Color32[])px.Clone();
        // DXT5nm-style normals keep x in alpha (red 1), the others in red; UnpackNormal reads x as red * alpha either way
        bool ag = false;
        if (normal)
        {
            long rs = 0, al = 0; for (int i = 0; i < src.Length; i += 97) { rs += src[i].r; al += src[i].a; }
            int n = (src.Length + 96) / 97; ag = rs > n * 242L && al < n * 242L;
        }
        foreach (var op in ops)
        {
            var parts = op.Split('|');
            Color32 col = parts[0].Length > 0 ? Colour(parts[0], src, w, h) : new Color32(0, 0, 0, 255);
            if (parts[1].Length == 0) { for (int i = 0; i < px.Length; i++) px[i] = col; continue; }
            foreach (var a in parts[1].Split(';'))
            {
                bool ring = a.StartsWith("o:", StringComparison.Ordinal), mirror = a.StartsWith("m:", StringComparison.Ordinal);
                var f = Array.ConvertAll((ring || mirror ? a.Substring(2) : a).Split(','), s => float.Parse(s, Inv));
                if (!ring)
                {
                    // image rows count from the top, Unity texture rows from the bottom
                    int x0 = (int)(f[0] * w), x1 = Mathf.CeilToInt(f[2] * w), y0 = h - Mathf.CeilToInt(f[3] * h), y1 = h - (int)(f[1] * h);
                    for (int y = Mathf.Max(0, y0); y < Mathf.Min(h, y1); y++)
                        for (int x = Mathf.Max(0, x0); x < Mathf.Min(w, x1); x++)
                            px[y * w + x] = mirror ? src[y * w + (w - 1 - x)] : col;
                    continue;
                }
                // ring around (cu, cv): pixel coordinates with y up, radii in widths
                float cx = f[0] * w, cy = h - f[1] * h, r0 = f[2] * w, r1 = f[3] * w;
                bool copy = f.Length > 5;
                float rcos = 1f, rsin = 0f;
                if (copy) { float dx = (f[4] - f[0]) * w, dy = (f[1] - f[5]) * h, l = Mathf.Sqrt(dx * dx + dy * dy); rcos = dx / l; rsin = dy / l; }
                int ya = Mathf.Max(0, (int)(cy - r1) - 1), yb = Mathf.Min(h, (int)(cy + r1) + 2), xa = Mathf.Max(0, (int)(cx - r1) - 1), xb = Mathf.Min(w, (int)(cx + r1) + 2);
                for (int y = ya; y < yb; y++)
                    for (int x = xa; x < xb; x++)
                    {
                        float dx = x + .5f - cx, dy = y + .5f - cy, rr = Mathf.Sqrt(dx * dx + dy * dy);
                        if (rr < r0 || rr >= r1) continue;
                        if (!copy) { px[y * w + x] = col; continue; }
                        int sx = Mathf.Clamp((int)(cx + rr * rcos), 0, w - 1), sy = Mathf.Clamp((int)(cy + rr * rsin), 0, h - 1);
                        var s = src[sy * w + sx];
                        if (normal && rr > 0f)
                        {
                            // turn the normal by the angle between this pixel and the reference direction
                            float c = (dx * rcos + dy * rsin) / rr, sn = (dy * rcos - dx * rsin) / rr;
                            float nx = (s.r / 255f) * (s.a / 255f) * 2f - 1f, ny = s.g / 127.5f - 1f;
                            float tx = nx * c - ny * sn, ty = nx * sn + ny * c;
                            byte bx = (byte)Mathf.Clamp(Mathf.RoundToInt((tx + 1f) * 127.5f), 0, 255);
                            s.g = (byte)Mathf.Clamp(Mathf.RoundToInt((ty + 1f) * 127.5f), 0, 255);
                            if (ag) { s.a = bx; s.r = 255; } else { s.r = bx; s.a = 255; }
                        }
                        px[y * w + x] = s;
                    }
            }
        }
        tex.SetPixels32(px); tex.Apply(true, true);
        return tex;
    }

    static Color32 Colour(string spec, Color32[] src, int w, int h)
    {
        if (spec.StartsWith("@", StringComparison.Ordinal))
        {
            var uv = Array.ConvertAll(spec.Substring(1).Split(','), s => float.Parse(s, Inv));
            if (src == null) return new Color32(0, 0, 0, 255);
            int x = Mathf.Clamp((int)(uv[0] * w), 0, w - 1), y = Mathf.Clamp(h - 1 - (int)(uv[1] * h), 0, h - 1);
            return src[y * w + x];
        }
        var c = spec.Split(',');
        return new Color32(byte.Parse(c[0]), byte.Parse(c[1]), byte.Parse(c[2]), 255);
    }

    // Lettering pressed into a part that is one connected mesh (F82 Vorsteiner rims: VORSTEINER on the rim lip): the letter
    // vertices are put back onto the lip surface, a flat cone |x| = a + b * r around the wheel axis, and get its normal, so the
    // letters vanish without a hole. renderer|r0,r1|deg0,deg1|a,b|tolerance in mesh space (glTF, wheel axis x; radius r and
    // angle atan2(y, z) in the y-z plane; vertices within the tolerance of the cone move onto it). Cone fitted on the letter-free
    // part of the lip of f82_lod0.glb, 13.12.2026 (Tools/Logos20261213/LIESMICH-Runde3.txt).
    static readonly string[] FlatRows =
    {
        "Mesh.329|0.2165,0.2345|112,175|0.03309,0.02723|0.0013",
        "Mesh.016|0.2165,0.2345|112,175|0.03309,0.02723|0.0013",
        "Mesh.033|0.2165,0.2345|112,175|0.03309,0.02723|0.0013",
        "Mesh.004|0.2165,0.2345|112,175|0.03309,0.02723|0.0013",
    };
    static readonly HashSet<Mesh> flatMeshes = new HashSet<Mesh>();

    static void Flatten(Renderer r)
    {
        foreach (var row in FlatRows)
        {
            var p = row.Split('|');
            if (p[0] != r.name) continue;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || !RimSized(mf.sharedMesh)) return;
            // NeonF82Phase2Batch merges the wheels of the driven F82 into one mesh and switches the parts off: a part that is on
            // again makes it hand the batch back, so the flattened rim is drawn (as HideParts does for hidden badges)
            if (!r.enabled && r.GetComponentInParent<NeonF82Phase2Batch>(true) != null) r.enabled = true;
            // NeonF82GraphicsLod swaps the rim between its own three meshes with distance (the filter may hold any of them now):
            // all three are flattened
            if (!rimWatch.Contains(r)) rimWatch.Add(r);
            var lod = r.GetComponentInParent<NeonF82GraphicsLod>(true);
            for (int level = 0; level < 3; level++)
            {
                var mesh = lod != null ? lod.MeshForLevel(mf, level) : level == 0 ? mf.sharedMesh : null;
                if (mesh != null && RimSized(mesh)) FlattenMesh(mesh, p);
            }
            return;
        }
    }

    // NeonWheelMeshLod gives the driven car's wheels coarse meshes from a bundle beyond 4 m and the authored ones back when
    // closer: a rim that draws a mesh not yet flattened is flattened in the same frame (called every frame by NeonPlates)
    static readonly List<Renderer> rimWatch = new List<Renderer>();
    public static void WatchRims()
    {
        for (int i = rimWatch.Count - 1; i >= 0; i--)
        {
            var r = rimWatch[i];
            if (r == null) { rimWatch.RemoveAt(i); continue; }
            var mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && !flatMeshes.Contains(mf.sharedMesh)) { Flatten(r); flatMeshes.Add(mf.sharedMesh); }   // tried once, even if unfit
        }
    }

    // generic part names (Mesh.004) also occur in other models: only meshes with the F82 rim's own extent count
    static bool RimSized(Mesh m)
    {
        var s = m.bounds.size;
        return Mathf.Abs(s.x - .2163f) < .01f && Mathf.Abs(s.y - .4966f) < .01f && Mathf.Abs(s.z - .4966f) < .01f;
    }

    static void FlattenMesh(Mesh mesh, string[] p)
    {
        if (!mesh.isReadable || !flatMeshes.Add(mesh)) return;
        float F(string s) => float.Parse(s, Inv);
        var rad = p[1].Split(','); var ang = p[2].Split(','); var cone = p[3].Split(',');
        float r0 = F(rad[0]), r1 = F(rad[1]), a0 = F(ang[0]), a1 = F(ang[1]), ca = F(cone[0]), cb = F(cone[1]), tol = F(p[4]);
        var v = mesh.vertices; var n = mesh.normals;
        int moved = 0;
        for (int i = 0; i < v.Length; i++)
        {
            float rr = Mathf.Sqrt(v[i].y * v[i].y + v[i].z * v[i].z);
            if (rr < r0 || rr > r1) continue;
            float deg = Mathf.Atan2(v[i].y, v[i].z) * Mathf.Rad2Deg; if (deg < 0f) deg += 360f;
            if (deg < a0 || deg > a1) continue;
            float surface = ca + cb * rr;
            if (Mathf.Abs(Mathf.Abs(v[i].x) - surface) >= tol) continue;
            float sign = Mathf.Sign(v[i].x);   // glTFast mirrors x: the lip faces +x or -x
            v[i].x = sign * surface;
            if (n.Length == v.Length) n[i] = new Vector3(sign, -cb * v[i].y / rr, -cb * v[i].z / rr).normalized;
            moved++;
        }
        mesh.vertices = v;
        if (n.Length == v.Length) mesh.normals = n;
        Debug.Log("NEONLOGO Schrift flach: " + mesh.name + " (" + v.Length + " Punkte im Mesh) - " + moved + " Punkte");
    }

    // a fourth field u,v keeps the island and points all its UVs at that spot of the texture instead; carbon:<renderer> keeps it
    // and draws it with that renderer's material, its UVs fitted to that surface around it (GT2 RS wing letters: cut out they
    // left letter-shaped holes, in one flat colour they still read as letters on the carbon weave)
    struct Cut { public int Tris; public Vector3 Lo, Hi; public bool Tint; public Vector2 Uv; public string Donor; }
    static readonly Dictionary<Mesh, Material> extraSlot = new Dictionary<Mesh, Material>();

    static void AddSlot(Renderer r, Mesh mesh, Material m)
    {
        var mats = r.sharedMaterials;
        if (mats.Length >= mesh.subMeshCount) return;
        Array.Resize(ref mats, mesh.subMeshCount); mats[mats.Length - 1] = m; r.sharedMaterials = mats;
    }

    static Renderer FindNear(Transform from, string name)
    {
        for (var p = from.parent; p != null; p = p.parent)
            foreach (var r in p.GetComponentsInChildren<Renderer>(true)) if (r.name == name) return r;
        return null;
    }

    // UVs of the donor surface around an island as an affine map of position (least squares): u,v = A * (x,y,z,1)
    static bool FitUv(Renderer r, Renderer donor, Vector3 lo, Vector3 hi, Vector3 up, out Vector4 au, out Vector4 av)
    {
        au = av = default;
        var dm = donor.GetComponent<MeshFilter>()?.sharedMesh;
        if (dm == null || !dm.isReadable) return false;
        var dv = dm.vertices; var dn = dm.normals; var du = dm.uv;
        if (dn.Length != dv.Length || du.Length != dv.Length) return false;
        var m = new double[4, 6]; int n = 0;
        var blo = lo - Vector3.one * .03f; var bhi = hi + Vector3.one * .03f;
        for (int i = 0; i < dv.Length; i++)
        {
            var q = r.transform.InverseTransformPoint(donor.transform.TransformPoint(dv[i]));
            if (q.x < blo.x || q.y < blo.y || q.z < blo.z || q.x > bhi.x || q.y > bhi.y || q.z > bhi.z) continue;
            if (Vector3.Dot(r.transform.InverseTransformDirection(donor.transform.TransformDirection(dn[i])), up) < .5f) continue;
            double[] row = { q.x, q.y, q.z, 1 };
            for (int a = 0; a < 4; a++) { for (int b = 0; b < 4; b++) m[a, b] += row[a] * row[b]; m[a, 4] += row[a] * du[i].x; m[a, 5] += row[a] * du[i].y; }
            n++;
        }
        if (n < 8) return false;
        for (int c = 0; c < 4; c++)
        {
            int piv = c; for (int k = c + 1; k < 4; k++) if (Math.Abs(m[k, c]) > Math.Abs(m[piv, c])) piv = k;
            if (Math.Abs(m[piv, c]) < 1e-12) return false;
            for (int k = 0; k < 6; k++) { var s = m[c, k]; m[c, k] = m[piv, k]; m[piv, k] = s; }
            for (int k = 0; k < 4; k++)
            {
                if (k == c) continue;
                double f = m[k, c] / m[c, c];
                for (int j = 0; j < 6; j++) m[k, j] -= f * m[c, j];
            }
        }
        au = new Vector4((float)(m[0, 4] / m[0, 0]), (float)(m[1, 4] / m[1, 1]), (float)(m[2, 4] / m[2, 2]), (float)(m[3, 4] / m[3, 3]));
        av = new Vector4((float)(m[0, 5] / m[0, 0]), (float)(m[1, 5] / m[1, 1]), (float)(m[2, 5] / m[2, 2]), (float)(m[3, 5] / m[3, 3]));
        return true;
    }
    static Dictionary<string, List<Cut>> cuts;
    static readonly HashSet<Mesh> cutMeshes = new HashSet<Mesh>();
    public static int CutIslands;

    static void CutOut(Renderer r)
    {
        if (cuts == null)
        {
            cuts = new Dictionary<string, List<Cut>>();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var row in CutRows)
            {
                var p = row.Split('|'); var f = p[2].Split(',');
                float F(int i) => float.Parse(f[i], inv);
                if (!cuts.TryGetValue(p[0], out var list)) cuts[p[0]] = list = new List<Cut>();
                var cut = new Cut { Tris = int.Parse(p[1], inv), Lo = new Vector3(F(0), F(1), F(2)), Hi = new Vector3(F(3), F(4), F(5)) };
                if (p.Length > 3 && p[3].StartsWith("carbon:", StringComparison.Ordinal)) cut.Donor = p[3].Substring(7);
                else if (p.Length > 3) { var uv = p[3].Split(','); cut.Tint = true; cut.Uv = new Vector2(float.Parse(uv[0], inv), float.Parse(uv[1], inv)); }
                list.Add(cut);
            }
        }
        if (!cuts.TryGetValue(r.name, out var want)) return;
        var mf = r.GetComponent<MeshFilter>();
        var mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : mf != null ? mf.sharedMesh : null;
        if (mesh == null) return;
        if (extraSlot.TryGetValue(mesh, out var slot)) AddSlot(r, mesh, slot);
        if (!cutMeshes.Add(mesh)) return;
        if (!mesh.isReadable) { Debug.Log("NEONLOGO Schnitt nicht lesbar: " + r.name); return; }
        var v = mesh.vertices;
        // weld by position on a 0.1 mm grid (mesh units), like glb_inseln.py
        var weldIds = new Dictionary<(long, long, long), int>();
        var weld = new int[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            var key = ((long)Math.Round(v[i].x / 1e-4), (long)Math.Round(v[i].y / 1e-4), (long)Math.Round(v[i].z / 1e-4));
            if (!weldIds.TryGetValue(key, out weld[i])) weldIds[key] = weld[i] = weldIds.Count;
        }
        int removedIslands = 0, removedTris = 0, tinted = 0;
        Vector2[] uvs = null; Vector3[] normals = null;
        var moved = new List<int>(); Renderer donor = null;
        for (int sm = 0; sm < mesh.subMeshCount; sm++)
        {
            var t = mesh.GetTriangles(sm);
            var parent = new int[weldIds.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            for (int i = 0; i < t.Length; i += 3)
            {
                int a = Find(weld[t[i]]);
                parent[Find(weld[t[i + 1]])] = a; parent[Find(weld[t[i + 2]])] = a;
            }
            var count = new Dictionary<int, int>(); var lo = new Dictionary<int, Vector3>(); var hi = new Dictionary<int, Vector3>();
            for (int i = 0; i < t.Length; i += 3)
            {
                int root = Find(weld[t[i]]);
                count.TryGetValue(root, out int c); count[root] = c + 1;
                for (int k = 0; k < 3; k++)
                {
                    var p = v[t[i + k]];
                    lo[root] = lo.TryGetValue(root, out var l) ? Vector3.Min(l, p) : p;
                    hi[root] = hi.TryGetValue(root, out var h) ? Vector3.Max(h, p) : p;
                }
            }
            var drop = new HashSet<int>(); var tint = new Dictionary<int, Vector2>(); var carbon = new Dictionary<int, string>();
            foreach (var kv in count)
                foreach (var c in want)
                {
                    if (kv.Value != c.Tris) continue;
                    float tol = .002f * (c.Hi - c.Lo).magnitude + 1e-5f;
                    // glTFast mirrors x when it imports glTF; both forms are accepted
                    var mlo = new Vector3(-c.Hi.x, c.Lo.y, c.Lo.z); var mhi = new Vector3(-c.Lo.x, c.Hi.y, c.Hi.z);
                    bool Near(Vector3 a, Vector3 b) => Mathf.Abs(a.x - b.x) <= tol && Mathf.Abs(a.y - b.y) <= tol && Mathf.Abs(a.z - b.z) <= tol;
                    if ((Near(lo[kv.Key], c.Lo) && Near(hi[kv.Key], c.Hi)) || (Near(lo[kv.Key], mlo) && Near(hi[kv.Key], mhi)))
                    {
                        if (c.Donor != null) { carbon[kv.Key] = c.Donor; drop.Add(kv.Key); }
                        else if (c.Tint) tint[kv.Key] = c.Uv; else drop.Add(kv.Key);
                        break;
                    }
                }
            if (tint.Count > 0)
            {
                if (uvs == null) uvs = mesh.uv;
                for (int i = 0; i < t.Length; i++)
                    if (uvs.Length == v.Length && tint.TryGetValue(Find(weld[t[i]]), out var to)) uvs[t[i]] = to;
                tinted += tint.Count;
            }
            if (carbon.Count > 0)
            {
                if (uvs == null) uvs = mesh.uv;
                if (normals == null) normals = mesh.normals;
                foreach (var kv in carbon)
                {
                    donor = donor != null && donor.name == kv.Value ? donor : FindNear(r.transform, kv.Value);
                    var up = Vector3.zero;
                    for (int i = 0; i < t.Length; i++) if (Find(weld[t[i]]) == kv.Key && normals.Length == v.Length) up += normals[t[i]];
                    if (donor == null || uvs.Length != v.Length || !FitUv(r, donor, lo[kv.Key], hi[kv.Key], up.normalized, out var au, out var av))
                    { drop.Remove(kv.Key); Debug.Log("NEONLOGO Carbon-Fit fehlt: " + r.name); continue; }
                    for (int i = 0; i < t.Length; i++)
                        if (Find(weld[t[i]]) == kv.Key)
                        {
                            var q = v[t[i]];
                            uvs[t[i]] = new Vector2(au.x * q.x + au.y * q.y + au.z * q.z + au.w, av.x * q.x + av.y * q.y + av.z * q.z + av.w);
                        }
                }
            }
            if (drop.Count == 0) continue;
            var keep = new List<int>(t.Length);
            for (int i = 0; i < t.Length; i += 3)
                if (!drop.Contains(Find(weld[t[i]]))) { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
                else if (carbon.ContainsKey(Find(weld[t[i]]))) { moved.Add(t[i]); moved.Add(t[i + 1]); moved.Add(t[i + 2]); }
                else removedTris++;
            mesh.SetTriangles(keep, sm, false);
            removedIslands += drop.Count - carbon.Count;
            tinted += carbon.Count;
        }
        if (uvs != null && uvs.Length == v.Length) mesh.uv = uvs;
        if (moved.Count > 0 && donor != null)
        {
            // the islands become an extra submesh drawn with the donor's material (it has a normal map: tangents needed)
            mesh.subMeshCount += 1;
            mesh.SetTriangles(moved, mesh.subMeshCount - 1, false);
            mesh.RecalculateTangents();
            extraSlot[mesh] = donor.sharedMaterial;
            AddSlot(r, mesh, donor.sharedMaterial);
        }
        CutIslands += removedIslands + tinted;
        Debug.Log("NEONLOGO Schnitt: " + r.name + " - " + removedIslands + " von " + want.Count + " Teilen, " + removedTris + " Dreiecke" + (tinted > 0 ? ", " + tinted + " umgefaerbt" : ""));
    }

    // a kept part draws a visible copy of the switched-off logo material
    static void Restore(Renderer r)
    {
        var slots = r.sharedMaterials;
        bool changed = false;
        for (int i = 0; i < slots.Length; i++)
        {
            var m = slots[i];
            if (m == null || !seen.Contains(m) || !Logo.IsMatch(m.name)) continue;
            if (!kept.TryGetValue(m, out var copy))
            {
                copy = new Material(m) { name = m.name.Replace("Emblem", "Lampe").Replace("emblem", "Lampe") };
                foreach (var p in Passes) copy.SetShaderPassEnabled(p, true);
                kept[m] = copy; seen.Add(copy);
            }
            slots[i] = copy; changed = true;
        }
        if (changed) r.sharedMaterials = slots;
    }

    // The AMG GT 63 S live cluster (MercedesAmgGt63Cluster, Assembly-CSharp) draws an authored background picture with the
    // AMG logo under the dial: once per component the logo rows are refilled from the glow left and right of it (picture rows
    // count from the top, 832 x 416); NeonPlates calls this with its scan.
    static Type clusterType; static bool clusterLooked;
    static readonly HashSet<Color32[]> patchedScreens = new HashSet<Color32[]>();
    public static void FixScreens()
    {
        if (Show) return;
        if (!clusterLooked) { clusterLooked = true; clusterType = Type.GetType("MercedesAmgGt63Cluster, Assembly-CSharp"); }
        if (clusterType == null) return;
        const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        foreach (var o in UnityEngine.Object.FindObjectsByType(clusterType, FindObjectsSortMode.None))
        {
            var bg = clusterType.GetField("background", F)?.GetValue(o) as Color32[];
            if (bg == null || bg.Length != 832 * 416 || !patchedScreens.Add(bg)) continue;
            for (int y = 316; y <= 338; y++)
            {
                int row = (416 - 1 - y) * 832; var l = bg[row + 332]; var r = bg[row + 479];
                for (int x = 333; x < 479; x++) bg[row + x] = Color32.Lerp(l, r, (x - 332) / 147f);
            }
            clusterType.GetField("lastMinute", F)?.SetValue(o, -1);   // draw again with the new background
            Debug.Log("NEONLOGO Tacho-Logo uebermalt: AMG GT 63 S");
        }
    }

    // NeonPlates.Fit: emblem parts of a fitted car, hidden there and kept hidden like foreign plates
    public static void HideParts(string id, Renderer[] all, List<Renderer> hidden)
    {
        if (Show) return;
        Parts.TryGetValue(id, out var names);
        foreach (var r in all)
        {
            if (r == null || r.forceRenderingOff || r is ParticleSystemRenderer || Keep.Contains(r.name)) continue;
            if (r.name.StartsWith(NeonPlates.Marker, StringComparison.Ordinal) || r.name.IndexOf("Markenbildschirm", StringComparison.Ordinal) >= 0) continue;
            // generic part names (Mesh.246) also occur in donor cabins: only small parts count
            bool listed = names != null && names.Contains(r.name) && r.bounds.size.magnitude < .4f;
            if (!listed && !Logo.IsMatch(r.name)) continue;
            r.forceRenderingOff = true; hidden.Add(r);
            // NeonF82Phase2Batch merges parts a few frames after loading and switches them off; a source that is on again
            // makes it hand that batch back to its parts, so the badge leaves the merged mesh (it stays hidden here)
            if (!r.enabled && r.GetComponentInParent<NeonF82Phase2Batch>(true) != null) r.enabled = true;
        }
    }
}
