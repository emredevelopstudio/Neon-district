#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class NeonChironImport
{
    const string Folder = "Assets/Art/Chiron";
    public static void PrepareAndValidate() { Prepare(); NeonChironValidation.Run(); }
    public static void Prepare()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Directory.CreateDirectory(Folder + "/Materials");
        var imported = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "/Chiron.fbx");
        var root = new GameObject("Bugatti Chiron 2017");
        var model = UnityEngine.Object.Instantiate(imported, root.transform);
        model.name = "Chiron detailed model";
        var transforms = model.GetComponentsInChildren<Transform>(true);
        Transform wheel = Array.Find(transforms, t => t.name == "wheel");
        if (wheel == null) throw new InvalidOperationException("Source wheel mesh missing");
        foreach (string name in new[] { "wheel_lf", "wheel_lb", "wheel_rb" })
        {
            Transform target = Array.Find(transforms, t => t.name == name);
            if (target == null) throw new InvalidOperationException("Missing " + name);
            var copy = UnityEngine.Object.Instantiate(wheel.gameObject, target, false);
            copy.name = "wheel mesh " + name;
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            if (name.Contains("_l")) copy.transform.localRotation = Quaternion.Euler(0, 0, 180);
        }
        var materials = new System.Collections.Generic.Dictionary<Material, Material>();
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            var slots = r.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                Material source = slots[i];
                if (!materials.TryGetValue(source, out Material mat))
                {
                    mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Chiron " + source.name };
                    string n = source.name.ToLowerInvariant();
                    Texture texture = source.mainTexture;
                    Color color = texture == null ? source.color : Color.white;
                    float metal = .15f, smooth = .45f;
                    if (n == "primary") { color = new Color(.015f, .20f, .50f); metal = .72f; smooth = .90f; }
                    if (n == "secondary") { color = new Color(.012f, .022f, .04f); metal = .65f; smooth = .86f; }
                    if (n == "secondary.001") { color = new Color(.06f, .075f, .09f); metal = .8f; smooth = .65f; }
                    if (texture != null && texture.name == "leather") { color = new Color(.34f, .18f, .075f); metal = 0; smooth = .26f; }
                    if (texture != null && (texture.name == "thread" || texture.name == "tyres")) { metal = 0; smooth = .12f; }
                    if (texture != null && texture.name == "carbon") { color = new Color(.23f,.25f,.28f); metal = .3f; smooth = .56f; }
                    if (texture != null && texture.name.StartsWith("grill")) { color = new Color(.09f,.095f,.10f); metal = .55f; smooth = .45f; }
                    if (n == "speedook.0" || n == "chassis_ok.1" || n == "chassis_ok.4") { color = new Color(.025f,.028f,.035f); metal = .03f; smooth = .28f; }
                    if (n == "speedook.1" || n == "chassis_ok.5") { color = new Color(.58f,.62f,.67f); metal = .85f; smooth = .75f; }
                    if (texture != null && texture.name == "vehiclelights") { color = new Color(.15f,.15f,.15f); texture = null; }
                    mat.SetColor("_BaseColor", color); mat.SetTexture("_BaseMap", texture);
                    mat.SetFloat("_Metallic", metal); mat.SetFloat("_Smoothness", smooth);
                    mat.SetFloat("_Cull", 0);
                    if (n == "glass")
                    {
                        mat.SetColor("_BaseColor", new Color(.12f,.18f,.23f,.13f));
                        mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", 0); mat.SetFloat("_ZWrite", 0);
                        mat.SetFloat("_SrcBlend", 5); mat.SetFloat("_DstBlend", 10);
                        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = 3000;
                        mat.SetFloat("_Smoothness", .96f); mat.SetFloat("_Cull", 2);
                    }
                    if (texture != null && (texture.name.StartsWith("grill") || texture.name == "badge"))
                    { mat.SetFloat("_AlphaClip", 1); mat.SetFloat("_Cutoff", .35f); mat.EnableKeyword("_ALPHATEST_ON"); }
                    if (n == "interior.002")
                    { mat.EnableKeyword("_EMISSION"); mat.SetTexture("_EmissionMap", texture); mat.SetColor("_EmissionColor", Color.white * .35f); }
                    string matPath = Folder + "/Materials/" + source.name.Replace("/", "_") + ".mat";
                    Material existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (existing == null) AssetDatabase.CreateAsset(mat, matPath);
                    else { EditorUtility.CopySerialized(mat, existing); UnityEngine.Object.DestroyImmediate(mat); mat = existing; EditorUtility.SetDirty(mat); }
                    materials.Add(source, mat);
                }
                slots[i] = mat;
            }
            r.sharedMaterials = slots;
        }
        var renderers = root.GetComponentsInChildren<Renderer>();
        Bounds b = renderers[0].bounds;
        foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
        model.transform.localScale *= 4.544f / b.size.z;
        b = renderers[0].bounds; foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
        model.transform.position += new Vector3(-b.center.x, -b.min.y, -b.center.z);
        Directory.CreateDirectory("Assets/Resources/GarageVehicles");
        PrefabUtility.SaveAsPrefabAsset(root, "Assets/Resources/GarageVehicles/bugatti_chiron.prefab");
        UnityEngine.Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log("CHIRON_PREPARE_OK materials=" + materials.Count);
    }
    public static void Inspect()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var path = Folder + "/Chiron.fbx";
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        importer.isReadable = true;
        importer.importAnimation = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        importer.SaveAndReimport();
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var instance = UnityEngine.Object.Instantiate(model);
        var report = new StringBuilder();
        foreach (Transform t in instance.GetComponentsInChildren<Transform>(true))
        {
            report.AppendLine("NODE " + t.name + " pos=" + t.position.ToString("F4") + " rotation=" + t.eulerAngles);
            var renderer = t.GetComponent<Renderer>();
            if (renderer == null) continue;
            report.AppendLine(" BOUNDS " + renderer.bounds.center.ToString("F4") + " size=" + renderer.bounds.size.ToString("F4"));
            foreach (var mat in renderer.sharedMaterials)
                if (mat != null) report.AppendLine(" MAT " + mat.name + " color=" + mat.color + " texture=" + (mat.mainTexture == null ? "null" : mat.mainTexture.name));
        }
        Directory.CreateDirectory("Projektmaterial/Chiron");
        File.WriteAllText("Projektmaterial/Chiron/Modell-Inspektion.txt", report.ToString());
        UnityEngine.Object.DestroyImmediate(instance);
        Debug.Log("CHIRON_INSPECT_OK");
    }
}
#endif
