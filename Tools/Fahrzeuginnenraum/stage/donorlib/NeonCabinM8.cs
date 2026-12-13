using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// BMW M8 (F92): two-tone cabin as on the real car (ivory white / black Merino leather), but the
// white and black areas were flat single colours without any grain. They get real leather surfaces
// (white = the black leather surface brightened), all cabin parts get baked vertex occlusion and a
// reflection probe. Textured parts (switches, quilting, carbon) keep their artwork.
// -neon-m8-off disables it.
public sealed class NeonCabinM8 : MonoBehaviour
{
    public const string Id = "bmw_m8_f92";
    public static string Status = "";
    public static float White = 1f;     // brightness of the ivory leather
    // Fleet check 27.11.2026: the black leather (dash top, console sides, door tops) read taupe-brown in the sun - the shared
    // smooth-leather surface (sRGB 48) is a dark grey, too light for black Merino, and the warm sun tints it. Real M8
    // Competition (BMW press photos, Silverstone/black): black dash, black console, carbon trim. Own darker, neutral copy.
    public static float Black = .5f;
    public static float SplitZ = .28f;
    // Diagnosis photo 27.11.: the centre stack band (m8f92_dash.002) showed the leather wrinkles (4 tiles/m) as wood grain.
    public static float BlackGrain = 2.5f;
    // ... and the dash top / stack frame (m8f92_dash.005, the dark grey atlas) read taupe in the warm sun: own darker copy.
    public static float DashTop = .45f;   // car-space z (forward) from which the ivory dash part is black
    static bool off;
    PrototypeCarController car; float nextCheck; bool busy;

    void Awake()
    {
        var a = Environment.GetCommandLineArgs(); off = Array.IndexOf(a, "-neon-m8-off") >= 0;
        int k = Array.IndexOf(a, "-neon-m8-white"); if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out White);
        k = Array.IndexOf(a, "-neon-m8-split"); if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out SplitZ);
        k = Array.IndexOf(a, "-neon-m8-black"); if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out Black);
    }

    void LateUpdate()
    {
        if (off || busy || Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .5f;
        if (!NeonCabinOverhaul.SurfacesReady) return;
        if (car == null) car = FindAnyObjectByType<PrototypeCarController>();
        if (car == null) return;
        var sel = car.GetComponent<VillaVehicleSelection>();
        if (sel == null || sel.ActiveVehicleId != Id) return;
        var holder = car.transform.Find("Selected car - " + Id);
        if (holder == null || holder.Find(Id + " cabin upgrade") != null) return;
        int lit = 0; foreach (var r in holder.GetComponentsInChildren<Renderer>(false)) if (r.lightProbeUsage == LightProbeUsage.CustomProvided) lit++;
        if (lit < 10) return;
        Upgrade(holder);
    }

    async void Upgrade(Transform holder)
    {
        busy = true;
        try
        {
            new GameObject(Id + " cabin upgrade").transform.SetParent(holder, false);
            var targets = new List<Renderer>(); var occluders = new List<Renderer>();
            Material white = null, black = null; int nWhite = 0, nBlack = 0, nCarbon = 0, nSplit = 0;
            foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer) || !r.enabled) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var mats = r.sharedMaterials;
                bool opaque = true; foreach (var m in mats) if (m == null || m.renderQueue >= 2500) opaque = false;
                if (opaque) occluders.Add(r);
                // Exterior carbon (side gills, boot spoiler lip, front splitter): the weave was mapped far too
                // large and read as a jagged zigzag band -> carbon surface with real weave size.
                if (opaque && mats.Length == 1 && mats[0].name.StartsWith("Carbon Fiber PBR", StringComparison.Ordinal))
                {
                    var carbon = NeonCabinOverhaul.SurfaceMaterial("Carbon", mats[0]);
                    if (carbon != null) { Reskin(r, mf, holder, carbon, NeonCabinOverhaul.Tiles("Carbon")); nCarbon++; }
                    continue;
                }
                if (!opaque || mats.Length != 1 || !r.name.StartsWith("m8f92_", StringComparison.Ordinal)) continue;
                var src = mats[0]; string mn = src.name;
                if (src.shader == null || !src.shader.name.StartsWith("Shader Graphs/glTF-pbrMetallicRoughness", StringComparison.Ordinal)) continue;
                if (!mn.StartsWith("m8f92_Interior", StringComparison.Ordinal) && !mn.StartsWith("m8f92_Coloured", StringComparison.Ordinal) && !mn.StartsWith("m8f92_Grille", StringComparison.Ordinal)) continue;
                bool isWhite = mn.StartsWith("m8f92_InteriorColor2", StringComparison.Ordinal), isBlack = mn.StartsWith("m8f92_Coloured", StringComparison.Ordinal);
                if (isWhite || isBlack)
                {
                    var leather = NeonCabinOverhaul.SurfaceMaterial("Glattleder", src);
                    if (leather != null)
                    {
                        Material use = leather;
                        if (isWhite)
                        {
                            if (white == null)
                            {
                                white = new Material(leather) { name = "M8 Merino elfenbeinweiss" };
                                // Plain ivory with the leather's grain (normal + roughness maps): brightening the
                                // dark leather colour map amplified its clouding into a marbled, dirty look.
                                white.SetTexture("baseColorTexture", Texture2D.whiteTexture);
                                white.SetColor("baseColorFactor", new Color(.80f * White, .79f * White, .75f * White, 1f));
                            }
                            use = white; nWhite++;
                        }
                        else
                        {
                            if (black == null)
                            {
                                black = new Material(leather) { name = "M8 Merino schwarz" };
                                black.SetColor("baseColorFactor", new Color(Black, Black * 1.02f, Black * 1.08f, 1f));
                            }
                            use = black; nBlack++;
                        }
                        // ID photo 27.11.: the ivory part m8f92_dash.001 also covers the dash front and the centre stack round
                        // the climate panel - in shadow it read brown-grey with a wood-like grain. Real M8 Silverstone/black:
                        // dash and stack black, ivory only on the console sides and armrest -> front part black.
                        if (isWhite && r.name.StartsWith("m8f92_dash.001", StringComparison.Ordinal) && SplitZ > -5f)
                        {
                            if (black == null) { black = new Material(leather) { name = "M8 Merino schwarz" }; black.SetColor("baseColorFactor", new Color(Black, Black * 1.02f, Black * 1.08f, 1f)); }
                            nSplit = ReskinSplit(r, mf, holder, use, black, NeonCabinOverhaul.Tiles("Glattleder"), SplitZ);   // ivory keeps its grain size
                        }
                        else Reskin(r, mf, holder, use, NeonCabinOverhaul.Tiles("Glattleder") * (isBlack ? BlackGrain : 1f));
                    }
                }
                if (r.name.StartsWith("m8f92_dash.005", StringComparison.Ordinal) && mn.StartsWith("m8f92_Interior", StringComparison.Ordinal) && DashTop < .999f)
                {
                    var top = new Material(src) { name = src.name + " Armaturenbrett schwarz" };
                    // test 27.11.: a cooler tint turned the stack frame edges navy, a sheen (rough .64) caught the warm sun -
                    // so just darker, neutral, matt as the model has it
                    if (top.HasProperty("baseColorFactor")) top.SetColor("baseColorFactor", new Color(DashTop, DashTop, DashTop * 1.04f, 1f));
                    r.sharedMaterial = top;
                }
                if (!mf.sharedMesh.name.EndsWith(" Kabine", StringComparison.Ordinal)) { var copy = Instantiate(mf.sharedMesh); copy.name = mf.sharedMesh.name + " Kabine"; mf.sharedMesh = copy; }
                targets.Add(r);
            }
            AddProbe(holder, targets);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-m8-debug") >= 0) DebugColours(holder);
            Status = nWhite + " Teile weisses Leder (" + nSplit + " Dreiecke vorn schwarz), " + nBlack + " schwarzes Leder, " + nCarbon + " Carbonteile aussen, " + targets.Count + " Kabinenteile";
            Debug.Log("M8 cabin upgrade " + Status);
            await NeonCabinAoBake.Bake(holder, occluders, targets);
            Status += "; AO " + NeonCabinAoBake.Status;
            Debug.Log("M8 cabin upgrade AO " + NeonCabinAoBake.Status);
        }
        catch (Exception e) { Status = "Fehler: " + e.Message; Debug.LogException(e); }
        finally { busy = false; }
    }

    // Like Reskin, two sub-meshes: triangles whose centre lies in front of splitZ (car space) get the second material.
    int ReskinSplit(Renderer r, MeshFilter mf, Transform holder, Material back, Material front, float tiles, float splitZ)
    {
        var src = mf.sharedMesh; var v = src.vertices; var nrm = src.normals; var tri = src.triangles;
        bool hasN = nrm != null && nrm.Length == v.Length; Transform t = r.transform;
        var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nu = new List<Vector2>(); var a = new List<int>(); var b = new List<int>();
        Transform carT = car != null ? car.transform : holder;
        for (int k = 0; k + 2 < tri.Length; k += 3)
        {
            Vector3 g = Vector3.zero; for (int j = 0; j < 3; j++) g += carT.InverseTransformPoint(t.TransformPoint(v[tri[k + j]])); g /= 3f;
            var list = g.z > splitZ ? b : a;
            for (int j = 0; j < 3; j++)
            {
                int i = tri[k + j]; list.Add(nv.Count); nv.Add(v[i]); nn.Add(hasN ? nrm[i] : Vector3.up);
                Vector3 p = holder.InverseTransformPoint(t.TransformPoint(v[i]));
                Vector3 d = hasN ? holder.InverseTransformDirection(t.TransformDirection(nrm[i])) : Vector3.up;
                nu.Add(NeonCabinOverhaul.BoxProject(p, d, tiles));
            }
        }
        var mesh = new Mesh { name = src.name + " Kabine" };
        if (nv.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(nv); mesh.SetNormals(nn); mesh.SetUVs(0, nu); mesh.subMeshCount = 2; mesh.SetTriangles(a, 0); mesh.SetTriangles(b, 1);
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        mf.sharedMesh = mesh; r.sharedMaterials = new[] { back, front };
        return b.Count / 3;
    }

    static void Reskin(Renderer r, MeshFilter mf, Transform holder, Material use, float tiles)
    {
        var src = mf.sharedMesh; var v = src.vertices; var nrm = src.normals; var tri = src.triangles;
        bool hasN = nrm != null && nrm.Length == v.Length; Transform t = r.transform;
        var nv = new Vector3[tri.Length]; var nn = new Vector3[tri.Length]; var nu = new Vector2[tri.Length]; var idx = new int[tri.Length];
        for (int k = 0; k < tri.Length; k++)
        {
            int i = tri[k]; nv[k] = v[i]; nn[k] = hasN ? nrm[i] : Vector3.up; idx[k] = k;
            Vector3 p = holder.InverseTransformPoint(t.TransformPoint(v[i]));
            Vector3 d = hasN ? holder.InverseTransformDirection(t.TransformDirection(nrm[i])) : Vector3.up;
            nu[k] = NeonCabinOverhaul.BoxProject(p, d, tiles);
        }
        var mesh = new Mesh { name = src.name + " Kabine" };
        if (nv.Length > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.vertices = nv; mesh.normals = nn; mesh.uv = nu; mesh.triangles = idx;
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        mf.sharedMesh = mesh; r.sharedMaterial = use;
    }

    // Diagnosis only (-neon-m8-debug): candidate parts in signal colours, legend in the log.
    static void DebugColours(Transform holder)
    {
        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        var cols = new[] { Color.red, Color.green, Color.blue, Color.yellow, Color.cyan, Color.magenta, new Color(1f, .5f, 0f), Color.white, new Color(.5f, 0f, 1f), new Color(0f, .5f, .25f) };
        int i = 0; var sb = new System.Text.StringBuilder();
        foreach (var r in holder.GetComponentsInChildren<MeshRenderer>(false))
        {
            var c = r.transform.position; var lc = holder.InverseTransformPoint(r.bounds.center);
            if (Mathf.Abs(lc.x) > .6f || lc.z < .1f || lc.z > 1.0f || lc.y < -.4f || lc.y > .45f) continue;
            var mats = r.sharedMaterials;
            for (int k = 0; k < mats.Length; k++)
            {
                if (mats[k] == null || mats[k].renderQueue >= 2500) continue;
                var col = cols[i % cols.Length]; var m = new Material(unlit); m.SetColor("_BaseColor", col); mats[k] = m;
                sb.Append(" [" + (i % cols.Length) + " " + r.name + "/" + k + (i >= cols.Length ? " (2. Runde)" : "") + "]"); i++;
            }
            r.sharedMaterials = mats;
        }
        Debug.Log("M8 Diagnosefarben:" + sb);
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
