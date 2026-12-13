using System.Collections.Generic;
using UnityEngine;

// The source export combines the two genuine instrument pointers in one mesh.
// Separate them using the centres of the original circular gauge bezels.
public sealed class M5F90Instruments : MonoBehaviour
{
    readonly List<Mesh> meshes = new List<Mesh>();
    readonly List<Material> materials = new List<Material>();
    readonly Transform[] pointers = new Transform[2];
    PrototypeCarController car;
    Material originalClusterMaterial;
    Renderer originalUnlitOverlay;
    bool clusterIlluminated, clusterInitialized;
    public bool Ready => pointers[0] != null && pointers[1] != null;
    public bool OriginalDialTextureReady => originalClusterMaterial != null;
    public void Configure(PrototypeCarController controller)
    {
        if (controller == null) return;
        car = controller;
        IlluminateOriginalCluster();
        MeshFilter needles = null, bezels = null;
        foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.name.Contains("_078_rev_")) needles = filter;
            else if (filter.name.Contains("_079_bright_2_")) bezels = filter;
        }
        var renderer = needles != null ? needles.GetComponent<MeshRenderer>() : null;
        if (renderer == null || bezels == null || needles.sharedMesh == null || bezels.sharedMesh == null ||
            !needles.sharedMesh.isReadable || !bezels.sharedMesh.isReadable || needles.sharedMesh.subMeshCount != 1) return;
        var bezelVertices = bezels.sharedMesh.vertices;
        var bezelMatrix = transform.worldToLocalMatrix * bezels.transform.localToWorldMatrix;
        float mid = transform.InverseTransformPoint(bezels.GetComponent<Renderer>().bounds.center).x;
        var bounds = new Bounds[2]; var has = new bool[2];
        foreach (var vertex in bezelVertices)
        {
            Vector3 p = bezelMatrix.MultiplyPoint3x4(vertex); int k = p.x < mid ? 0 : 1;
            if (!has[k]) { has[k] = true; bounds[k] = new Bounds(p, Vector3.zero); } else bounds[k].Encapsulate(p);
        }
        if (!has[0] || !has[1]) return;
        var mesh = needles.sharedMesh; var vertices = mesh.vertices; var triangles = mesh.GetTriangles(0);
        var matrix = transform.worldToLocalMatrix * needles.transform.localToWorldMatrix;
        var groups = new[] { new List<int>(), new List<int>() };
        for (int i = 0; i + 2 < triangles.Length; i += 3)
        {
            Vector3 p = matrix.MultiplyPoint3x4((vertices[triangles[i]] + vertices[triangles[i + 1]] + vertices[triangles[i + 2]]) / 3f);
            var group = groups[p.x < mid ? 0 : 1]; group.Add(triangles[i]); group.Add(triangles[i + 1]); group.Add(triangles[i + 2]);
        }
        if (groups[0].Count == 0 || groups[1].Count == 0) return;
        var needleMaterials = LitMaterials(renderer, new Color(.5f, .055f, .025f));
        var bezelRenderer = bezels.GetComponent<MeshRenderer>();
        if (bezelRenderer != null) bezelRenderer.sharedMaterials = LitMaterials(bezelRenderer, new Color(.07f, .075f, .08f));
        foreach (var f in GetComponentsInChildren<MeshFilter>(true))
        {
            if (!f.name.Contains("_059_insterumentled_")) continue;
            var symbols = f.GetComponent<MeshRenderer>();
            if (symbols != null) symbols.sharedMaterials = LitMaterials(symbols, new Color(.18f, .18f, .18f));
            break;
        }
        for (int i = 0; i < 2; i++)
        {
            var pivot = new GameObject("M5 F90 instrument pointer " + i).transform; pivot.SetParent(transform, false); pivot.localPosition = bounds[i].center;
            var copy = Instantiate(mesh); copy.name = "M5 original gauge pointer " + i; copy.SetTriangles(groups[i], 0); copy.RecalculateBounds(); meshes.Add(copy);
            var part = new GameObject(copy.name).transform; part.SetParent(needles.transform.parent, false);
            part.localPosition = needles.transform.localPosition; part.localRotation = needles.transform.localRotation; part.localScale = needles.transform.localScale;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = copy;
            var output = part.gameObject.AddComponent<MeshRenderer>(); output.sharedMaterials = needleMaterials;
            part.SetParent(pivot, true);
            // The original exporter places the right-hand needle fractions of
            // a millimetre behind the display plane. Lift both original needle
            // meshes towards the driver without changing shape or texture.
            pivot.localPosition += new Vector3(-.00483f, .36535f, -.93086f).normalized * .006f;
            pointers[i] = pivot;
        }
        renderer.enabled = false;
    }
    // The F90 model already includes its real-style dials as texture 46 on
    // this original screen mesh. The import leaves that image unlit and its
    // markings almost black in the cabin. Illuminate the SAME texture on the
    // SAME mesh; keep every original UV and the original physical needles.
    void IlluminateOriginalCluster()
    {
        foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
        {
            if (!filter.name.Contains("_066_20rewrewrwe_")) continue;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || renderer.sharedMaterial == null) return;
            var source = renderer.sharedMaterial;
            Texture texture = source.HasProperty("baseColorTexture") ? source.GetTexture("baseColorTexture") : source.mainTexture;
            if (texture == null) { Debug.LogWarning("M5 F90 original dial texture missing"); return; }
            var copy = new Material(source) { name = source.name + " illuminated original F90 cluster" };
            copy.EnableKeyword("_EMISSION"); copy.EnableKeyword("_EMISSIVE");
            if (copy.HasProperty("emissiveTexture")) copy.SetTexture("emissiveTexture", texture);
            if (copy.HasProperty("_EmissionMap")) copy.SetTexture("_EmissionMap", texture);
            if (copy.HasProperty("_Metallic")) copy.SetFloat("_Metallic", 0f);
            if (copy.HasProperty("_Smoothness")) copy.SetFloat("_Smoothness", .25f);
            renderer.sharedMaterial = copy; originalClusterMaterial = copy; materials.Add(copy);
            // The export includes a second opaque, unlit display image directly
            // over the original illuminated dials. Its geometry is confined to
            // the display itself; leave the dashboard, bezel and glass untouched.
            foreach (var candidate in GetComponentsInChildren<MeshRenderer>(true))
                if (candidate.name.Contains("_067_22__Default_")) { originalUnlitOverlay = candidate; break; }
            UpdateOriginalCluster();
            return;
        }
        Debug.LogWarning("M5 F90 original instrument mesh missing");
    }
    void UpdateOriginalCluster()
    {
        if (originalClusterMaterial == null || car == null) return;
        bool lit = car.EngineRunning;
        if (clusterInitialized && clusterIlluminated == lit) return;
        clusterInitialized = true;
        clusterIlluminated = lit;
        if (originalUnlitOverlay != null) originalUnlitOverlay.enabled = !lit;
        Color emission = lit ? Color.white : Color.black;
        if (originalClusterMaterial.HasProperty("emissiveFactor")) originalClusterMaterial.SetColor("emissiveFactor", emission);
        if (originalClusterMaterial.HasProperty("_EmissionColor")) originalClusterMaterial.SetColor("_EmissionColor", emission);
    }
    Material[] LitMaterials(MeshRenderer renderer, Color emission)
    {
        var source = renderer.sharedMaterials;
        var result = new Material[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            if (source[i] == null) continue;
            var copy = new Material(source[i]) { name = source[i].name + " M5 instrument illumination" };
            copy.EnableKeyword("_EMISSION"); copy.EnableKeyword("_EMISSIVE");
            if (copy.HasProperty("emissiveFactor")) copy.SetColor("emissiveFactor", emission);
            if (copy.HasProperty("_EmissionColor")) copy.SetColor("_EmissionColor", emission);
            result[i] = copy; materials.Add(copy);
        }
        return result;
    }
    void LateUpdate()
    {
        UpdateOriginalCluster();
        if (!Ready || car == null) return;
        // Both imported needles rotate clockwise as viewed by the driver.
        // Calibrate to the printed original dial, whose tachometer spans 8,000
        // RPM regardless of the engine's programmable rev limiter.
        float speed = Mathf.Clamp01(car.SpeedKmh / 330f), rpm = Mathf.Clamp01(car.EngineRpm / 8000f);
        // Perpendicular to the imported original instrument face (its measured
        // normal is inclined ~21 degrees), so the needles do not pass behind it.
        var axis = new Vector3(-.00483f, .36535f, -.93086f).normalized;
        pointers[0].localRotation = Quaternion.AngleAxis(225f * speed, axis);
        pointers[1].localRotation = Quaternion.AngleAxis(44f + 240f * rpm, axis);
    }
    void OnDestroy() { foreach (var mesh in meshes) if (mesh != null) Destroy(mesh); foreach (var material in materials) if (material != null) Destroy(material); }
}
