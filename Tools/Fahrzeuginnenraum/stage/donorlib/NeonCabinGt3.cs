using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Porsche 911 GT3 RS (992): the cabin model is fine in shape, but its surfaces came through as flat
// mid-grey (reads grey-blue under the sky), with a bright silver dash strip, chrome-like "rubber"
// console and red seat centres. Reference (real car): black Race-Tex on lower dash, doors, seat
// centres and wheel, black leather on dash top and bolsters, matt carbon trim strip, black console,
// dark screens beside the analogue rev counter, red only as contrast stitching.
// Surfaces come from NeonCabinOverhaul (box-projected), then baked vertex occlusion, back-lit rev
// counter face and a cabin reflection probe. -neon-gt3-off disables it (comparison shots).
public sealed class NeonCabinGt3 : MonoBehaviour
{
    public const string Id = "porsche_911_gt3_rs_992";
    public static string Status = "";
    static bool off;
    internal static bool Off => off;
    PrototypeCarController car; float nextCheck; bool busy;

    void Awake() { off = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-gt3-off") >= 0; }

    void LateUpdate()
    {
        if (off || busy || Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .5f;
        if (!NeonCabinOverhaul.SurfacesReady) return;
        if (car == null) car = FindAnyObjectByType<PrototypeCarController>();
        if (car == null) return;
        var sel = car.GetComponent<VillaVehicleSelection>();
        if (sel == null || sel.ActiveVehicleId != Id) return;
        RaiseEye();
        var holder = car.transform.Find("Selected car - " + Id);
        if (holder == null || holder.Find(Id + " cabin upgrade") != null) return;
        int lit = 0; foreach (var r in holder.GetComponentsInChildren<Renderer>(false)) if (r.lightProbeUsage == LightProbeUsage.CustomProvided) lit++;
        if (lit < 10) return;   // cabin light has not classified the cabin yet
        Upgrade(holder);
    }

    // Cockpit camera: the stock eye point sat only 12 cm above the wheel hub (view through the rim).
    // Now 21 cm above and 50 cm behind the hub, the same relation as in the BMW M4 F82.
    public static Vector3 Eye = new Vector3(-.34f, .36f, -.26f);
    static readonly Vector3 StockEye = new Vector3(-.34f, .27f, -.34f);   // value in the deployed Assembly-CSharp; the source already carries the new one
    static readonly System.Reflection.FieldInfo EyeField = typeof(PrototypeFollowCamera).GetField("driverEye", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    PrototypeFollowCamera follow;
    void RaiseEye()
    {
        if (EyeField == null) return;
        if (follow == null) follow = FindAnyObjectByType<PrototypeFollowCamera>();
        if (follow == null) return;
        var now = (Vector3)EyeField.GetValue(follow);
        if ((now - StockEye).sqrMagnitude < 1e-6f) EyeField.SetValue(follow, Eye);
    }

    static readonly string[] Groups = { "TwiXeR_992_dash_9000", "TwiXeR_992_dash_clock", "TwiXeR_992_dash_noclock", "TwiXeR_992_black_dash_accessories",
        "TwiXeR_992_doorpanel_L_antichrome", "TwiXeR_992_doorpanel_R_antichrome", "TwiXeR_992_seat_FL", "TwiXeR_992_seat_FR", "TwiXeR_992_seats_R",
        "TwiXeR_992_steer_3", "TwiXeR_992_shifter_A", "TwiXeR_992_signalstalk", "TwiXeR_992_body_gt3rs" };

    // Surface for one cabin part. n = renderer (node) name, mn = material name, group = parent node.
    static string Kind(string group, string n, Material m)
    {
        string mn = m.name;
        bool textured = m.HasProperty("baseColorTexture") && m.GetTexture("baseColorTexture") != null;
        if (group == "TwiXeR_992_body_gt3rs")
            return n.IndexOf("_carpet", StringComparison.Ordinal) >= 0 || n.IndexOf("ID12_paint", StringComparison.Ordinal) >= 0 ? "Teppich" : null;
        if (textured || mn.IndexOf("Markenbildschirm", StringComparison.Ordinal) >= 0) return null;
        if (n.IndexOf("stitch", StringComparison.Ordinal) >= 0 || n.IndexOf("symbols", StringComparison.Ordinal) >= 0 || n.IndexOf("glass", StringComparison.Ordinal) >= 0) return null;
        if (n.IndexOf("ID05_leather_coarse_mgl", StringComparison.Ordinal) >= 0)
            return mn.IndexOf("shifterassy_a_2", StringComparison.Ordinal) >= 0 ? "Carbon" : mn.IndexOf("_FFFFFFFF", StringComparison.Ordinal) >= 0 ? "Glattleder" : "Kunststoff matt";
        if (n.IndexOf("seat_leather", StringComparison.Ordinal) >= 0 || n.IndexOf("Interior_D", StringComparison.Ordinal) >= 0) return "Alcantara";
        if (n.IndexOf("upper_leather", StringComparison.Ordinal) >= 0 || n.IndexOf("ID02_leather", StringComparison.Ordinal) >= 0) return "Glattleder";
        if (n.IndexOf("rubbertrim.011", StringComparison.Ordinal) >= 0) return group == "TwiXeR_992_shifter_A" ? "Klavierlack" : "Softtouch";
        if (n.IndexOf("ID09_rubbertrim", StringComparison.Ordinal) >= 0) return "AluAnthrazit";
        if (n.IndexOf("rubbertrim", StringComparison.Ordinal) >= 0) return "Kunststoff matt";
        if (n.IndexOf("ID08_fabric_002_FFFFFFFF", StringComparison.Ordinal) >= 0) return group.IndexOf("doorpanel", StringComparison.Ordinal) >= 0 ? "Alu gebuerstet" : null;
        if (n.IndexOf("ID08_fabric", StringComparison.Ordinal) >= 0) return null;   // red accent lines
        if (n.IndexOf("gauges_chrome_2", StringComparison.Ordinal) >= 0 || n.IndexOf("int_chrome", StringComparison.Ordinal) >= 0) return "AluAnthrazit";
        if (n.IndexOf("gauges_1", StringComparison.Ordinal) >= 0) return "#Glas dunkel";
        if (n.IndexOf("plastic", StringComparison.Ordinal) >= 0 || n.IndexOf("speakers", StringComparison.Ordinal) >= 0) return "Kunststoff matt";
        return null;
    }

    async void Upgrade(Transform holder)
    {
        busy = true;
        try
        {
            new GameObject(Id + " cabin upgrade").transform.SetParent(holder, false);
            var targets = new List<Renderer>(); var occluders = new List<Renderer>(); var counts = new Dictionary<string, int>();
            Material dark = null; int changed = 0, gauges = 0;
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer) || !r.enabled) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var mats = r.sharedMaterials;
                bool opaque = true; foreach (var m in mats) if (m == null || m.renderQueue >= 2500) opaque = false;
                if (opaque) occluders.Add(r);
                string group = r.transform.parent != null ? r.transform.parent.name : "";
                if (!opaque || mats.Length != 1 || Array.IndexOf(Groups, group) < 0) continue;
                var src = mats[0];
                if (src.shader == null || !src.shader.name.StartsWith("Shader Graphs/glTF-pbrMetallicRoughness", StringComparison.Ordinal)) continue;
                // Rev counter face: back-lit like the real instrument.
                if (group == "TwiXeR_992_dash_9000" && r.name.IndexOf("gauges_9000", StringComparison.Ordinal) >= 0 && unlit != null && src.GetTexture("baseColorTexture") != null)
                {
                    var u = new Material(unlit) { name = src.name + " beleuchtet" }; var tex = src.GetTexture("baseColorTexture");
                    u.SetTexture("_BaseMap", tex); u.mainTexture = tex; u.SetColor("_BaseColor", new Color(.74f, .74f, .74f, 1f));
                    r.sharedMaterial = u; r.shadowCastingMode = ShadowCastingMode.Off; gauges++; continue;
                }
                // Wheel rim: the grey leather texture stays, tinted to black Race-Tex.
                if (group == "TwiXeR_992_steer_3" && r.name.IndexOf("carpet", StringComparison.Ordinal) >= 0)
                {
                    var rim = new Material(src) { name = src.name + " schwarz" };
                    rim.SetColor("baseColorFactor", new Color(.3f, .3f, .3f, 1f)); rim.SetFloat("roughnessFactor", .95f);
                    r.sharedMaterial = rim; targets.Add(r); continue;
                }
                string kind = Kind(group, r.name, src);
                if (kind == null) { if (group != "TwiXeR_992_body_gt3rs") targets.Add(r); continue; }
                Material use;
                if (kind == "#Glas dunkel")
                {
                    if (dark == null)
                    {
                        dark = new Material(src) { name = "GT3 RS Anzeigeglas dunkel" };
                        dark.SetColor("baseColorFactor", new Color(.012f, .012f, .015f, 1f)); dark.SetFloat("metallicFactor", 0f); dark.SetFloat("roughnessFactor", .22f);
                    }
                    use = dark;
                }
                else use = NeonCabinOverhaul.SurfaceMaterial(kind, src);
                if (use == null) continue;
                Reskin(r, mf, holder, use, kind.StartsWith("#", StringComparison.Ordinal) ? 0f : NeonCabinOverhaul.Tiles(kind));
                counts[kind] = counts.TryGetValue(kind, out int c0) ? c0 + 1 : 1; changed++;
                targets.Add(r);
            }
            // Per-car mesh copies for the parts that keep their material (shared Resources meshes).
            foreach (var r in targets)
            {
                var mf = r.GetComponent<MeshFilter>();
                if (!mf.sharedMesh.name.EndsWith(" Kabine", StringComparison.Ordinal)) { var copy = Instantiate(mf.sharedMesh); copy.name = mf.sharedMesh.name + " Kabine"; mf.sharedMesh = copy; }
            }
            AddProbe(holder, targets);
            string list = ""; foreach (var kv in counts) list += kv.Key + " " + kv.Value + ", ";
            Status = changed + " Teile neu bezogen (" + list.TrimEnd(',', ' ') + "), " + targets.Count + " Kabinenteile, Drehzahlmesser " + gauges;
            Debug.Log("GT3 RS cabin upgrade " + Status);
            await NeonCabinAoBake.Bake(holder, occluders, targets);
            Status += "; AO " + NeonCabinAoBake.Status;
            Debug.Log("GT3 RS cabin upgrade AO " + NeonCabinAoBake.Status);
        }
        catch (Exception e) { Status = "Fehler: " + e.Message; Debug.LogException(e); }
        finally { busy = false; }
    }

    // Unwelded copy with box-projected UVs (1 unit = 1 m / tiles) so the surface grain has real scale.
    static void Reskin(Renderer r, MeshFilter mf, Transform holder, Material use, float tiles)
    {
        var src = mf.sharedMesh; var v = src.vertices; var nrm = src.normals; var tri = src.triangles;
        bool hasN = nrm != null && nrm.Length == v.Length; Transform t = r.transform;
        var nv = new Vector3[tri.Length]; var nn = new Vector3[tri.Length]; var nu = new Vector2[tri.Length]; var idx = new int[tri.Length];
        for (int k = 0; k < tri.Length; k++)
        {
            int i = tri[k]; nv[k] = v[i]; nn[k] = hasN ? nrm[i] : Vector3.up; idx[k] = k;
            if (tiles > 0f)
            {
                Vector3 p = holder.InverseTransformPoint(t.TransformPoint(v[i]));
                Vector3 d = hasN ? holder.InverseTransformDirection(t.TransformDirection(nrm[i])) : Vector3.up;
                nu[k] = NeonCabinOverhaul.BoxProject(p, d, tiles);
            }
        }
        var mesh = new Mesh { name = src.name + " Kabine" };
        if (nv.Length > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.vertices = nv; mesh.normals = nn; mesh.uv = nu; mesh.triangles = idx;
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        mf.sharedMesh = mesh; r.sharedMaterial = use;
    }

    static void AddProbe(Transform holder, List<Renderer> parts)
    {
        if (holder.Find("Cabin reflection probe") != null) return;
        var go = new GameObject("Cabin reflection probe"); go.transform.SetParent(holder, false);
        go.transform.localPosition = new Vector3(0f, .15f, -.2f);
        var probe = go.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
        probe.resolution = 64; probe.hdr = true; probe.boxProjection = true; probe.importance = 10;
        probe.size = new Vector3(1.5f, 1.1f, 2.4f); probe.center = Vector3.zero;
        probe.nearClipPlane = .02f; probe.farClipPlane = 60f; probe.shadowDistance = 0f;
        probe.RenderProbe();
        foreach (var r in parts) r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
    }
}
