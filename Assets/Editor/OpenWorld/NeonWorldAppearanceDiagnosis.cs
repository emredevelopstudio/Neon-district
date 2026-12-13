#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

[InitializeOnLoad]
public static class NeonWorldAppearanceDiagnosis
{
    const string Key = "NeonWorldAppearanceDiagnosis.Running";
    static NeonWorldAppearanceDiagnosis() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        int checkedMaps = 0;
        foreach (string path in Directory.GetFiles("Assets/Resources/Phase4Facade/textures", "*.jpg"))
        {
            if (!path.Contains("_arm_") && !path.Contains("_nor_gl_")) continue;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            // glTFast's NormalInTangentSpace samples raw XYZ, not DXT5nm.
            if (importer == null || importer.sRGBTexture || importer.textureType != TextureImporterType.Default)
                throw new Exception("glTF data map must be raw linear: " + path);
            checkedMaps++;
        }
        if (checkedMaps != 8) throw new Exception("facade data map count: " + checkedMaps);
        Debug.Log("WORLD APPEARANCE IMPORT PASS: eight raw linear glTF data maps, original source images");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Key, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
            new GameObject("World appearance diagnosis").AddComponent<NeonWorldAppearanceDiagnosisRunner>();
    }
    public static void Finish(bool ok, string text)
    {
        SessionState.SetBool(Key, false);
        Debug.Log("WORLD APPEARANCE " + (ok ? "PASS " : "FAIL ") + text);
        EditorApplication.Exit(ok ? 0 : 1);
    }
}

public sealed class NeonWorldAppearanceDiagnosisRunner : MonoBehaviour
{
    IEnumerator Start()
    {
        var routine = Checks();
        while (true)
        {
            bool more; object current = null;
            try { more = routine.MoveNext(); if (more) current = routine.Current; }
            catch (Exception e) { NeonWorldAppearanceDiagnosis.Finish(false, e.ToString()); yield break; }
            if (!more) yield break;
            yield return current;
        }
    }
    IEnumerator Checks()
    {
        yield return new WaitForSecondsRealtime(15f);
        if (!NeonSaveSystem.IsDiagnosticRun || !NeonAudioOutput.TestMuted) throw new Exception("isolation missing");
        var car = FindAnyObjectByType<PrototypeCarController>();
        var selection = car.GetComponent<VillaVehicleSelection>();
        var collection = FindAnyObjectByType<GarageVehicleCollection>();
        var light = FindAnyObjectByType<NeonCityLighting>();
        Physics.simulationMode = SimulationMode.Script;
        car.enabled = false;
        foreach (var grass in FindObjectsByType<NeonInstancedGrass>(FindObjectsSortMode.None)) Destroy(grass);
        car.transform.SetPositionAndRotation(new Vector3(0f, .8f, 35f), Quaternion.identity);
        Physics.SyncTransforms();
        if (!selection.BeginRaceSelection()) throw new Exception("race isolation selection failed");
        string folder = Path.GetFullPath("Projektmaterial/Vorschauen/Welt-Farbreparatur-20261104");
        Directory.CreateDirectory(folder);
        yield return null;
        var urban = GameObject.Find("City50 single urban reflection probe")?.GetComponent<ReflectionProbe>();
        Debug.Log("WORLD APPEARANCE baseline color=" + QualitySettings.activeColorSpace + " urbanReady=" + NeonCity50.ProbeReady + " skyReady=" + light.SkyReflectionReady);
        if (urban == null || urban.cullingMask != 0 || urban.boxProjection || !NeonCity50.ProbeReady || !light.SkyReflectionReady)
            throw new Exception("outdoor reflection repair is absent or not ready");
        var profile = car.GetComponent<NeonTuningProfile>();
        profile.BeginPreview(); profile.SetPreviewLevel(10, 3);
        yield return null;
        // Reproduce only the old reflection configuration in the test session.
        urban.cullingMask = Camera.main.cullingMask & ~(1 << 5); urban.boxProjection = true;
        int capture = urban.RenderProbe();
        float deadline = Time.realtimeSinceStartup + 15f;
        while (!urban.IsFinishedRendering(capture) && Time.realtimeSinceStartup < deadline) yield return null;
        if (!urban.IsFinishedRendering(capture)) throw new Exception("baseline probe capture incomplete");
        Capture(folder + "/01-vorher-schwarz.png", car.transform);
        urban.cullingMask = 0; urban.boxProjection = false;
        capture = urban.RenderProbe(); deadline = Time.realtimeSinceStartup + 15f;
        while (!urban.IsFinishedRendering(capture) && Time.realtimeSinceStartup < deadline) yield return null;
        if (!urban.IsFinishedRendering(capture)) throw new Exception("repaired probe capture incomplete");
        Capture(folder + "/02-nachher-schwarz.png", car.transform);
        profile.Cancel();
        foreach (string id in new[]{"bmw", "bmw_m4_f82", "bmw_m4_g82", "c63_coupe", "lamborghini_svj", "porsche_911_turbo_s", "bugatti_chiron"})
        {
            if (!selection.TrySelectRaceVehicle(id, collection)) throw new Exception("vehicle selection failed: " + id);
            yield return null; yield return null;
            profile.BeginPreview(); profile.SetPreviewLevel(10, 3);
            Capture(folder + "/03-tag-" + id + ".png", car.transform);
            profile.Cancel();
            Debug.Log("WORLD APPEARANCE vehicle day " + id + " sky-only=" + (urban.cullingMask == 0));
        }
        int revision = light.EnvironmentRevision;
        light.SetNight(true);
        deadline = Time.realtimeSinceStartup + 25f;
        while ((!NeonCity50.ProbeReady || !light.SkyReflectionReady) && Time.realtimeSinceStartup < deadline) yield return null;
        // Give the city controller its regular revision polling interval.
        yield return new WaitForSecondsRealtime(2f);
        if (!light.IsNight || light.EnvironmentRevision <= revision || !NeonCity50.ProbeReady || !light.SkyReflectionReady)
            throw new Exception("night reflections not refreshed");
        foreach (string id in new[]{"bmw", "bmw_m4_f82", "bmw_m4_g82", "c63_coupe", "lamborghini_svj", "porsche_911_turbo_s", "bugatti_chiron"})
        {
            if (!selection.TrySelectRaceVehicle(id, collection)) throw new Exception("night selection failed: " + id);
            yield return null; yield return null;
            Capture(folder + "/04-nacht-" + id + ".png", car.transform);
            Debug.Log("WORLD APPEARANCE vehicle night " + id);
        }
        light.SetNight(false);
        yield return new WaitForSecondsRealtime(3f);
        if (!NeonCity50.ProbeReady || !light.SkyReflectionReady) throw new Exception("day return reflection incomplete");
        NeonWorldAppearanceDiagnosis.Finish(true, "seven vehicles, black paint preview/cancel, day/night/day, complete reflection captures; automated, no manual playtest");
    }
    static void Capture(string path, Transform car)
    {
        var go = new GameObject("Appearance comparison camera");
        var camera = go.AddComponent<Camera>();
        camera.CopyFrom(Camera.main);
        camera.transform.position = car.TransformPoint(new Vector3(-1f, 2.0f, -6f));
        camera.transform.LookAt(car.TransformPoint(new Vector3(0f, 1.0f, 5f)));
        camera.fieldOfView = 60f;
        var target = new RenderTexture(1920, 1080, 24);
        var texture = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        try
        {
            camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
        }
        finally { RenderTexture.active = previous; camera.targetTexture = null; Destroy(texture); Destroy(target); Destroy(go); }
    }
}
#endif
