#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonSvjGarageFarbdiagnose
{
    private const string Running = "NeonSvjGarageFarbdiagnose.Running";
    static NeonSvjGarageFarbdiagnose() => EditorApplication.playModeStateChanged += Changed;
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (SessionState.GetBool(Running, false) && state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("SVJ garage color diagnostic").AddComponent<NeonSvjGarageFarbdiagnoseRunner>();
    }
    public static void Finish(bool ok, string message)
    {
        SessionState.SetBool(Running, false);
        Debug.Log("SVJ GARAGE DIAGNOSTIC " + (ok ? "PASS: " : "FAIL: ") + message);
        EditorApplication.Exit(ok ? 0 : 1);
    }
}

public sealed class NeonSvjGarageFarbdiagnoseRunner : MonoBehaviour
{
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private IEnumerator Start()
    {
        yield return null; yield return null;
        VillaVehicleSelection selection = null;
        try
        {
            Require(NeonAudioOutput.TestMuted && NeonSaveSystem.IsDiagnosticRun, "diagnostic isolation missing");
            var owned = FindFirstObjectByType<GarageVehicleCollection>();
            var pause = FindFirstObjectByType<NeonPauseMenu>();
            selection = FindFirstObjectByType<VillaVehicleSelection>();
            Require(owned != null && owned.TryAddOwnedVehicle("lamborghini_svj"), "isolated SVJ ownership missing");
            Require(pause != null && selection != null && pause.StartInHouse(), "villa entry failed");
            foreach (var grass in FindObjectsByType<NeonInstancedGrass>(FindObjectsSortMode.None)) Destroy(grass);
        }
        catch (Exception e) { NeonSvjGarageFarbdiagnose.Finish(false, e.ToString()); yield break; }
        yield return new WaitForSecondsRealtime(2f);
        try
        {
            var parked = GameObject.Find("Villa parked - lamborghini_svj");
            Require(parked != null, "parked SVJ missing");
            string folder = Path.GetFullPath("Projektmaterial/Vorschauen/SVJ-Farbdiagnose-20261104");
            Directory.CreateDirectory(folder);
            Inspect(parked, "parked");
            Capture(parked.transform, Path.Combine(folder, "parked.png"));
        }
        catch (Exception e) { NeonSvjGarageFarbdiagnose.Finish(false, e.ToString()); yield break; }
        yield return new WaitForSecondsRealtime(12f);
        try
        {
            var parked = GameObject.Find("Villa parked - lamborghini_svj");
            Require(parked != null, "parked SVJ missing after reflection capture");
            Inspect(parked, "parked-settled");
            Capture(parked.transform, Path.Combine(Path.GetFullPath("Projektmaterial/Vorschauen/SVJ-Farbdiagnose-20261104"), "parked-settled.png"));
            var garageProbe = GameObject.Find("Garage showroom reflection")?.GetComponent<ReflectionProbe>();
            Require(garageProbe != null, "garage probe missing");
            var cityProbe = GameObject.Find("City50 single urban reflection probe")?.GetComponent<ReflectionProbe>();
            Require(cityProbe != null && cityProbe.importance == 10 && garageProbe.importance > cityProbe.importance,
                "garage reflection must take precedence over the unmodified city probe");
            foreach (var place in VillaInteriorEnvironment.ParkingPlaces)
                Require(garageProbe.bounds.Contains(place + Vector3.up * .5f), "garage probe misses a parking place");
            Require(!garageProbe.bounds.Contains(new Vector3(200f, 1f, 200f)), "garage probe unexpectedly affects the distant city");
            RequireGarageProbe(parked);
            Debug.Log("SVJ GARAGE PROBE priority=" + garageProbe.importance + " bounds=" + garageProbe.bounds);
        }
        catch (Exception e) { NeonSvjGarageFarbdiagnose.Finish(false, e.ToString()); yield break; }
        yield return null; yield return null;
        try
        {
            var parked = GameObject.Find("Villa parked - lamborghini_svj");
            Require(parked != null, "parked SVJ missing after probe-priority experiment");
            Inspect(parked, "parked-priority");
            Capture(parked.transform, Path.Combine(Path.GetFullPath("Projektmaterial/Vorschauen/SVJ-Farbdiagnose-20261104"), "parked-priority.png"));
            Require(selection.TrySelectFromTablet("lamborghini_svj"), "SVJ selection failed");
        }
        catch (Exception e) { NeonSvjGarageFarbdiagnose.Finish(false, e.ToString()); yield break; }
        yield return null; yield return null;
        try
        {
            var selected = selection.transform.Find("Selected car - lamborghini_svj");
            Require(selected != null, "active SVJ missing");
            Inspect(selected.gameObject, "active");
            RequireGarageProbe(selected.gameObject);
            string folder = Path.GetFullPath("Projektmaterial/Vorschauen/SVJ-Farbdiagnose-20261104");
            Capture(selected, Path.Combine(folder, "active.png"));
            NeonSvjGarageFarbdiagnose.Finish(true, "parked and active garage visual inspected; isolated test, no manual driving");
        }
        catch (Exception e) { NeonSvjGarageFarbdiagnose.Finish(false, e.ToString()); }
    }
    private static void RequireGarageProbe(GameObject model)
    {
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.name != "hood_skin") continue;
            var probes = new System.Collections.Generic.List<UnityEngine.Rendering.ReflectionProbeBlendInfo>();
            renderer.GetClosestReflectionProbes(probes);
            float garage = 0f;
            foreach (var probe in probes)
                if (probe.probe != null && probe.probe.name == "Garage showroom reflection") garage += probe.weight;
            Require(garage > .95f, "garage reflection not selected for SVJ: " + garage);
            return;
        }
        throw new Exception("SVJ hood renderer missing");
    }
    private static void Inspect(GameObject model, string label)
    {
        int count = 0;
        var block = new MaterialPropertyBlock();
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.name == "hood_skin")
            {
                var probes = new System.Collections.Generic.List<UnityEngine.Rendering.ReflectionProbeBlendInfo>();
                renderer.GetClosestReflectionProbes(probes);
                foreach (var probe in probes) Debug.Log("SVJ GARAGE PROBE " + label + " name=" +
                    (probe.probe != null ? probe.probe.name : "default") + " weight=" + probe.weight);
            }
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                var material = materials[i];
                if (material == null || !(material.name.StartsWith("SKIN_00") || material.name.StartsWith("extcarbonao"))) continue;
                renderer.GetPropertyBlock(block, i);
                Color baseColor = material.HasProperty("baseColorFactor") ? material.GetColor("baseColorFactor") : Color.clear;
                Debug.Log("SVJ GARAGE MATERIAL " + label + " renderer=" + renderer.name + " material=" + material.name +
                    " color=" + baseColor + " block=" + !block.isEmpty + " enabled=" + renderer.enabled);
                block.Clear(); count++;
            }
        }
        Require(count > 0, label + " paint materials missing");
    }
    private static void Capture(Transform model, string path)
    {
        var go = new GameObject("SVJ garage diagnostic camera");
        var camera = go.AddComponent<Camera>();
        var old = RenderTexture.active;
        var target = new RenderTexture(1600, 900, 24);
        var image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
        try
        {
            camera.transform.position = model.TransformPoint(new Vector3(0f, 1.15f, 6.5f));
            camera.transform.LookAt(model.TransformPoint(new Vector3(0f, .5f, 0f)));
            camera.fieldOfView = 42f; camera.nearClipPlane = .05f; camera.farClipPlane = 250f;
            camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); image.Apply();
            var pixels = image.GetPixels32(); bool valid = false;
            for (int i = 0; i < pixels.Length; i += 997) if (pixels[i].r > 5 || pixels[i].g > 5 || pixels[i].b > 5) { valid = true; break; }
            Require(valid, "garage capture is black");
            File.WriteAllBytes(path, image.EncodeToPNG());
        }
        finally { RenderTexture.active = old; camera.targetTexture = null; Destroy(image); Destroy(target); Destroy(go); }
    }
}
#endif
