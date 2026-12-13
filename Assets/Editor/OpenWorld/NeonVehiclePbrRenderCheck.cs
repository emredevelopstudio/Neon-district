#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

[InitializeOnLoad]
public static class NeonVehiclePbrRenderCheck
{
    const string Key = "NeonVehiclePbrRenderCheck.Run";
    static NeonVehiclePbrRenderCheck() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Key, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
            new GameObject("Vehicle PBR comparison").AddComponent<NeonVehiclePbrRenderCheckRunner>();
    }
    public static void Finish(bool ok, string text)
    {
        SessionState.SetBool(Key, false); Debug.Log("VEHICLE PBR " + (ok ? "PASS " : "FAIL ") + text);
        EditorApplication.Exit(ok ? 0 : 1);
    }
}

public sealed class NeonVehiclePbrRenderCheckRunner : MonoBehaviour
{
    IEnumerator Start()
    {
        var checks = Checks();
        while (true)
        {
            bool more; object next = null;
            try { more = checks.MoveNext(); if (more) next = checks.Current; }
            catch (Exception e) { NeonVehiclePbrRenderCheck.Finish(false, e.ToString()); yield break; }
            if (!more) yield break;
            yield return next;
        }
    }
    IEnumerator Checks()
    {
        yield return new WaitForSecondsRealtime(12f);
        Require(NeonSaveSystem.IsDiagnosticRun && NeonAudioOutput.TestMuted, "test isolation absent");
        string[] args = Environment.GetCommandLineArgs(); bool before = Array.IndexOf(args, "-neon-pbr-before") >= 0;
        int outputIndex = Array.IndexOf(args, "-neon-pbr-output");
        Require(outputIndex >= 0 && outputIndex + 1 < args.Length, "output argument missing");
        string folder = args[outputIndex + 1]; Directory.CreateDirectory(folder);
        int bad = 0, count = 0;
        foreach (string id in new[] { "bmw_e92_gts", "bmw_m4_f82_vorsteiner", "bmw_m4_g82_neues_modell", "c63_coupe", "lamborghini_svj", "porsche_911_turbo_s", "bugatti_chiron", "bmw_m8_f92", "porsche_911_gt2_rs" })
        {
            var prefab = Resources.Load<GameObject>("GarageVehicles/" + id); Require(prefab != null, "missing source " + id);
            var seen = new HashSet<Material>();
            foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true)) foreach (var m in renderer.sharedMaterials)
            {
                if (m == null || !seen.Add(m)) continue;
                foreach (string property in new[] { "normalTexture", "metallicRoughnessTexture", "occlusionTexture", "clearcoatNormalTexture", "clearcoatRoughnessTexture" })
                {
                    if (!m.HasProperty(property) || m.GetTexture(property) == null) continue;
                    count++; if (GraphicsFormatUtility.IsSRGBFormat(m.GetTexture(property).graphicsFormat)) bad++;
                }
                if (id == "lamborghini_svj" && m.name == "SKIN_00")
                {
                    Sample(m.GetTexture("normalTexture"), "SVJ flat normal");
                    Sample(m.GetTexture("metallicRoughnessTexture"), "SVJ metallic roughness");
                }
            }
        }
        Debug.Log("VEHICLE PBR SOURCE space=" + QualitySettings.activeColorSpace + " dataSlots=" + count + " srgbDataSlots=" + bad);
        Require(before ? bad > 0 : bad == 0, "unexpected data-map color space: " + bad);
        var car = FindAnyObjectByType<PrototypeCarController>();
        var selection = car.GetComponent<VillaVehicleSelection>(); var collection = FindAnyObjectByType<GarageVehicleCollection>();
        var profile = car.GetComponent<NeonTuningProfile>();
        Physics.simulationMode = SimulationMode.Script; car.enabled = false;
        foreach (var grass in FindObjectsByType<NeonInstancedGrass>(FindObjectsSortMode.None)) Destroy(grass);
        car.transform.SetPositionAndRotation(new Vector3(0f, .8f, 35f), Quaternion.identity); Physics.SyncTransforms();
        Require(selection.BeginRaceSelection(), "isolated selection failed");
        foreach (string id in new[] { "lamborghini_svj", "bmw", "bmw_m4_f82", "bmw_m4_g82", "c63_coupe", "porsche_911_turbo_s", "bugatti_chiron", "bmw_m8_f92", "porsche_911_gt2_rs" })
        {
            Require(selection.TrySelectRaceVehicle(id, collection), "selection failed " + id);
            yield return null; yield return null;
            profile.BeginPreview(); profile.SetPreviewLevel(10, 3);
            Capture(car.transform, folder + "/" + id + "-front.png", true);
            Capture(car.transform, folder + "/" + id + "-rear.png", false);
            profile.Cancel();
            Debug.Log("VEHICLE PBR RENDER " + id);
        }
        var lighting = FindAnyObjectByType<NeonCityLighting>();
        lighting.SetNight(true);
        yield return new WaitForSecondsRealtime(4f);
        Require(lighting.SkyReflectionReady && NeonCity50.ProbeReady, "night reflection capture incomplete");
        foreach (string id in new[] { "lamborghini_svj", "bmw", "bmw_m4_f82", "bmw_m4_g82", "c63_coupe", "porsche_911_turbo_s", "bugatti_chiron", "bmw_m8_f92", "porsche_911_gt2_rs" })
        {
            Require(selection.TrySelectRaceVehicle(id, collection), "night selection failed " + id);
            yield return null; yield return null;
            Capture(car.transform, folder + "/" + id + "-night.png", true);
            Debug.Log("VEHICLE PBR NIGHT " + id);
        }
        lighting.SetNight(false);
        yield return new WaitForSecondsRealtime(4f);
        Require(lighting.SkyReflectionReady && NeonCity50.ProbeReady, "day return reflection incomplete");
        NeonVehiclePbrRenderCheck.Finish(true, "nine current vehicles, linear source data, preview/cancel, day/night/day and front/rear cameras; automated, no manual drive");
    }
    static void Require(bool condition, string text) { if (!condition) throw new Exception(text); }
    static void Sample(Texture source, string label)
    {
        var target = RenderTexture.GetTemporary(1, 1, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
        var pixel = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true); var old = RenderTexture.active;
        try
        {
            Graphics.Blit(source, target); RenderTexture.active = target;
            pixel.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); pixel.Apply();
            Debug.Log("VEHICLE PBR GPU " + label + " shaderSample=" + pixel.GetPixel(0, 0));
        }
        finally { RenderTexture.active = old; Destroy(pixel); RenderTexture.ReleaseTemporary(target); }
    }
    static void Capture(Transform car, string path, bool front)
    {
        var go = new GameObject("Vehicle PBR comparison camera"); var camera = go.AddComponent<Camera>(); camera.CopyFrom(Camera.main);
        camera.transform.position = car.TransformPoint(front ? new Vector3(-5.7f, 1.8f, 6.8f) : new Vector3(-4.7f, 1.8f, -6.5f));
        camera.transform.LookAt(car.TransformPoint(new Vector3(0f, .05f, 0f))); camera.fieldOfView = 45f;
        var target = new RenderTexture(1920, 1080, 24); var texture = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        try
        {
            camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); texture.Apply(); File.WriteAllBytes(path, texture.EncodeToPNG());
        }
        finally { RenderTexture.active = previous; camera.targetTexture = null; Destroy(texture); Destroy(target); Destroy(go); }
    }
}
#endif
