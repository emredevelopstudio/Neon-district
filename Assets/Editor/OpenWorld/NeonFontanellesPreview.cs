#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Edit-mode architecture preview of the baked Fontanelles prefab. It opens an
// unsaved empty scene only; the open-world scene and the prefab are untouched.
// Usage: -executeMethod NeonFontanellesPreview.Capture -fontanelles-preview-out <folder>
public static class NeonFontanellesPreview
{
    static readonly (string name, Vector3 position, Vector3 target, float fov)[] Views =
    {
        ("01-front", new Vector3(0, 7.8f, -46), new Vector3(0, 6.3f, 0), 35),
        ("02-reference-angle", new Vector3(-28.147f, 20.631f, -47.3f), new Vector3(-9.828f, 9.020f, -13.691f), 29.6f),
        ("03-garage-entrance", new Vector3(-34, 6, -18), new Vector3(-7, 2.8f, -3), 60),
        ("04-driveway-approach", new Vector3(-21, 1.6f, -30), new Vector3(-14, 1.5f, -2), 60),
        ("05-living", new Vector3(-1.8f, 11.4f, 1.3f), new Vector3(-9.3f, 10.7f, -4.2f), 65),
        ("06-bedroom", new Vector3(-4.1f, 11.3f, 3.1f), new Vector3(-6, 10.4f, 5), 65),
        ("07-kitchen", new Vector3(-8.3f, 11.35f, 3.3f), new Vector3(-11, 10.8f, 7), 65),
        ("08-bathroom", new Vector3(-2.15f, 11.9f, 5.5f), new Vector3(-2.25f, 10.65f, 6.9f), 83),
        ("09-garage", new Vector3(7.5f, 1.65f, -4.7f), new Vector3(7.5f, 1.05f, 3.5f), 60),
        ("10-garage-wide", new Vector3(-10.5f, 1.7f, -5.6f), new Vector3(8, 1.1f, 3.5f), 70),
        ("11-rear", new Vector3(14, 9, 40), new Vector3(0, 6, 0), 40),
        ("12-side-east", new Vector3(46, 6, -6), new Vector3(0, 6, 0), 40),
    };

    public static void Capture()
    {
        int code = 0;
        try
        {
            string folder = Argument("-fontanelles-preview-out") ?? "Temp/FontanellesPreview";
            Render(folder, false);
            Render(folder, true);
        }
        catch (Exception e) { Debug.LogError("FONTANELLES PREVIEW FAIL " + e); code = 1; }
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }
    // Rebuild the prefab from the current procedural source, then capture.
    public static void PrepareAndCapture()
    {
        try { NeonFontanellesBuild.Prepare(); }
        catch (Exception e) { Debug.LogError("FONTANELLES PREPARE FAIL " + e); if (Application.isBatchMode) EditorApplication.Exit(1); return; }
        Capture();
    }

    static string Argument(string name)
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, name);
        return i >= 0 ? (i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : "") : null;
    }

    static void Render(string folder, bool night)
    {
        Directory.CreateDirectory(folder);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/FontanellesHouse/House.prefab");
        if (prefab == null) throw new InvalidOperationException("House prefab missing");
        var house = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        house.transform.SetPositionAndRotation(NeonFontanellesHouse.Origin, NeonFontanellesHouse.Rotation);
        foreach (var lod in house.GetComponentsInChildren<LODGroup>()) lod.ForceLOD(0);

        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.transform.position = NeonFontanellesHouse.Origin + Vector3.down * .3f; ground.transform.localScale = new Vector3(30, 1, 30);
        var groundMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(.36f, .38f, .33f) };
        ground.GetComponent<Renderer>().sharedMaterial = groundMaterial;

        var sun = new GameObject("Preview sun").AddComponent<Light>();
        sun.type = LightType.Directional; sun.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.Euler(night ? 35 : 48, -35, 0);
        sun.intensity = night ? .05f : 2.1f; sun.color = night ? new Color(.55f, .62f, .85f) : new Color(1, .95f, .86f);
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = night ? new Color(.03f, .04f, .07f) : new Color(.55f, .63f, .75f);
        RenderSettings.ambientEquatorColor = night ? new Color(.02f, .025f, .04f) : new Color(.45f, .45f, .42f);
        RenderSettings.ambientGroundColor = night ? new Color(.01f, .01f, .015f) : new Color(.22f, .2f, .17f);
        RenderSettings.fog = false;

        var cameraObject = new GameObject("Preview camera");
        var cam = cameraObject.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = night ? new Color(.02f, .03f, .06f) : new Color(.58f, .72f, .88f);
        cam.nearClipPlane = .05f; cam.farClipPlane = 600; cam.allowHDR = true;
        var data = cameraObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        data.renderPostProcessing = false; data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;

        // Warm-up frame: the first editor render can sample textures before
        // they are uploaded; it is rendered and discarded.
        cam.transform.SetPositionAndRotation(NeonFontanellesHouse.Point(new Vector3(0, 7.8f, -46)), Quaternion.identity);
        Save(cam, Path.Combine(folder, "warmup.tmp.png")); File.Delete(Path.Combine(folder, "warmup.tmp.png"));
        foreach (var view in Views)
        {
            if (night && !(view.name.StartsWith("01") || view.name.StartsWith("02") || view.name.StartsWith("03") || view.name.StartsWith("05") || view.name.StartsWith("10"))) continue;
            Vector3 position = NeonFontanellesHouse.Point(view.position), target = NeonFontanellesHouse.Point(view.target);
            cam.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
            cam.fieldOfView = view.fov;
            Save(cam, Path.Combine(folder, view.name + (night ? "-night" : "") + ".png"));
        }
        // Diagnostic plans: ground floor and apartment with everything above cut away.
        if (!night) foreach (var plan in new[] { ("20-plan-garage", 3.0f, 1.0f), ("21-plan-apartment", 12.9f, 10.5f) })
        {
            var hidden = new System.Collections.Generic.List<Renderer>();
            foreach (var r in house.GetComponentsInChildren<Renderer>())
                if (r.enabled && r.bounds.min.y > NeonFontanellesHouse.Origin.y + plan.Item2 - .05f) { r.enabled = false; hidden.Add(r); }
            foreach (var r in house.GetComponentsInChildren<Renderer>())
                if (r.enabled && r.bounds.max.y > NeonFontanellesHouse.Origin.y + plan.Item2 + 1 && r.bounds.size.y < 20) { r.enabled = false; hidden.Add(r); }
            cam.orthographic = true; cam.orthographicSize = 15;
            cam.transform.SetPositionAndRotation(NeonFontanellesHouse.Point(new Vector3(0, 60, 0)), Quaternion.LookRotation(Vector3.down, NeonFontanellesHouse.Rotation * Vector3.forward));
            Save(cam, Path.Combine(folder, plan.Item1 + ".png"));
            foreach (var r in hidden) r.enabled = true;
            cam.orthographic = false;
        }
        Debug.Log("FONTANELLES PREVIEW PASS " + Path.GetFullPath(folder));
    }

    static void Save(Camera cam, string file)
    {
        const int w = 1600, h = 900;
        var target = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        var previous = RenderTexture.active; Texture2D image = null;
        try
        {
            cam.targetTexture = target; cam.aspect = (float)w / h; cam.Render();
            RenderTexture.active = target;
            image = new Texture2D(w, h, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, w, h), 0, 0); image.Apply();
            File.WriteAllBytes(file, image.EncodeToPNG());
        }
        finally
        {
            cam.targetTexture = null; RenderTexture.active = previous;
            if (image != null) UnityEngine.Object.DestroyImmediate(image);
            target.Release(); UnityEngine.Object.DestroyImmediate(target);
        }
    }
}
#endif
