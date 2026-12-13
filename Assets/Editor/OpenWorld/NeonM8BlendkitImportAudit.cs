#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Import and fit inspection only. Never saves changes to an existing scene.
public static class NeonM8BlendkitImportAudit
{
    const string Exterior = "Assets/Resources/GarageVehicles/bmw_m8_blendkit_exterior.glb";
    const string Interior = "Assets/Resources/GarageVehicles/bmw_m8_f92_sketchfab_interior_source.glb";
    const string Output = "Projektmaterial/M8BlendkitUmbau/UnityAudit";
    public static bool IsInterior(string source)
    {
        var n = source.ToLowerInvariant();
        return n.Contains("gauges") || n.Contains("sunvisor") || n.Contains("pedal") ||
               n.Contains("seat_") || n.Contains("_interior_") || n.Contains("interiorem") ||
               n.Contains("intmirror") || n.Contains("_dash") || n.Contains("_steer_") ||
               n.Contains("_steer.") || n.Contains("doorpanel") ||
               (n.Contains("_body") && n.Contains("interior")) ||
               (n.Contains("_door_") && n.Contains("interior"));
    }
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(Output);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var exterior = Load(Exterior, out var outerBounds);
            var interior = Load(Interior, out var donorBounds);
            File.WriteAllLines(Path.Combine(Output, "exterior-parts.txt"), exterior.GetComponentsInChildren<Renderer>(true).Select(r => $"{r.name} | {r.bounds.center} | {r.bounds.size} | {string.Join(", ", r.sharedMaterials.Select(m => m != null ? m.name : "NULL"))}"));
            var renderers = interior.GetComponentsInChildren<Renderer>(true);
            int kept = 0;
            foreach (var renderer in renderers) { renderer.enabled = IsInterior(renderer.name); if (renderer.enabled) kept++; }
            File.WriteAllLines(Path.Combine(Output, "interior-parts.txt"), renderers.Select(r => $"{r.enabled} | {r.name} | {r.bounds.center} | {r.bounds.size} | {string.Join(", ", r.sharedMaterials.Select(m => m != null ? m.name : "NULL"))}"));
            if (kept < 20) throw new InvalidOperationException("Interior component filter produced only " + kept + " parts");
            var glass = Resources.Load<Material>("NeonVillaOutlookGlass");
            foreach (var renderer in exterior.GetComponentsInChildren<Renderer>(true))
            {
                var mats = renderer.sharedMaterials; bool changed = false;
                for (int i = 0; i < mats.Length; i++) if (mats[i] != null && mats[i].name == "wind" && glass != null) { mats[i] = glass; changed = true; }
                if (changed) renderer.sharedMaterials = mats;
            }
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.55f, .55f, .55f);
            var light = new GameObject("M8 audit directional").AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.5f; light.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            var camera = new GameObject("M8 audit camera").AddComponent<Camera>(); camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.24f, .25f, .27f); camera.nearClipPlane = .015f; camera.farClipPlane = 100f;
            camera.fieldOfView = 32f; Capture(camera, "exterior-front.png", new Vector3(5f, 3f, 7f), new Vector3(0,.65f,0));
            Capture(camera, "exterior-rear.png", new Vector3(-5f, 3f, -7f), new Vector3(0,.65f,0));
            camera.fieldOfView = 65f; Capture(camera, "cockpit-combined.png", new Vector3(-.36f,.93f,-.25f), new Vector3(-.36f,.82f,1.5f));
            exterior.SetActive(false); Capture(camera, "cockpit-donor.png", new Vector3(-.36f,.93f,-.25f), new Vector3(-.36f,.82f,1.5f));
            File.WriteAllText(Path.Combine(Output, "PASS.txt"), "Exterior and donor imported; selected interior renderers=" + kept + "; exterior bounds=" + outerBounds + "; donor bounds=" + donorBounds);
            Debug.Log("M8 BLENDKIT AUDIT PASS selected=" + kept + " exterior=" + outerBounds + " donor=" + donorBounds);
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogError("M8 BLENDKIT AUDIT FAIL " + e); EditorApplication.Exit(1); }
    }
    static GameObject Load(string path, out Vector3 fittedSize)
    {
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path); if (prefab == null) throw new InvalidOperationException("Cannot import " + path);
        var model=UnityEngine.Object.Instantiate(prefab); var rs=model.GetComponentsInChildren<Renderer>(true); if (rs.Length==0) throw new InvalidOperationException("Empty " + path);
        var bounds=rs[0].bounds; foreach (var r in rs) bounds.Encapsulate(r.bounds);
        if (bounds.size.x > bounds.size.z) model.transform.rotation=Quaternion.Euler(0,90,0);
        bounds=rs[0].bounds; foreach (var r in rs) bounds.Encapsulate(r.bounds);
        if (bounds.size.z < .01f) throw new InvalidOperationException("Invalid dimensions " + path);
        model.transform.localScale*=4.87f/bounds.size.z;
        bounds=rs[0].bounds; foreach (var r in rs) bounds.Encapsulate(r.bounds);
        model.transform.position-=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
        fittedSize=bounds.size; return model;
    }
    static void Capture(Camera c,string name,Vector3 eye,Vector3 target)
    {
        c.transform.position=eye;c.transform.LookAt(target);var rt=new RenderTexture(1280,720,24);c.targetTexture=rt;c.Render();RenderTexture.active=rt;
        var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();
        File.WriteAllBytes(Path.Combine(Output,name),image.EncodeToPNG());RenderTexture.active=null;c.targetTexture=null;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(rt);
    }
}
#endif
