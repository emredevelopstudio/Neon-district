#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonTireSurfaceValidation
{
    const string Key = "NeonTireSurfaceValidation.Running";
    static NeonTireSurfaceValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Key, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
            new GameObject("Tire surface validation").AddComponent<NeonTireSurfaceValidationRunner>();
    }
    public static void Finish(bool ok, string message)
    {
        SessionState.SetBool(Key, false);
        Debug.Log("TIRE SURFACE " + (ok ? "PASS " : "FAIL ") + message);
        EditorApplication.Exit(ok ? 0 : 1);
    }
}

public sealed class NeonTireSurfaceValidationRunner : MonoBehaviour
{
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    IEnumerator Start()
    {
        var checks = Checks();
        while (true)
        {
            bool more; object current = null;
            try { more = checks.MoveNext(); if (more) current = checks.Current; }
            catch (Exception e) { NeonTireSurfaceValidation.Finish(false, e.ToString()); yield break; }
            if (!more) yield break;
            yield return current;
        }
    }
    IEnumerator Checks()
    {
        yield return new WaitForSecondsRealtime(12f);
        Require(NeonSaveSystem.IsDiagnosticRun && NeonAudioOutput.TestMuted, "save/audio isolation absent");
        var car = FindAnyObjectByType<PrototypeCarController>();
        var selection = car.GetComponent<VillaVehicleSelection>();
        var collection = FindAnyObjectByType<GarageVehicleCollection>();
        var profile = car.GetComponent<NeonTuningProfile>();
        Physics.simulationMode = SimulationMode.Script;
        car.enabled = false;
        foreach (var grass in FindObjectsByType<NeonInstancedGrass>(FindObjectsSortMode.None)) Destroy(grass);
        Require(selection.BeginRaceSelection() && selection.TrySelectRaceVehicle("bmw", collection), "isolated BMW selection failed");
        car.transform.SetPositionAndRotation(new Vector3(0f, .8f, 80f), Quaternion.identity);
        Physics.SyncTransforms();
        yield return null; yield return null;
        var model = car.transform.Find("Selected car - bmw");
        var source = Resources.Load<GameObject>("GarageVehicles/bmw_e92_gts");
        Material original = null;
        foreach (var r in source.GetComponentsInChildren<Renderer>(true))
            if (r.name.IndexOf("m_tire_high_", StringComparison.OrdinalIgnoreCase) >= 0) original = r.sharedMaterial;
        Require(original != null && original.GetFloat("metallicFactor") > .57f, "original tire baseline missing");
        string folder = Path.GetFullPath("Projektmaterial/Vorschauen/Reifen-Umgebung-20261104");
        Directory.CreateDirectory(folder);
        // Controlled baseline: temporarily replace just the four visible tire
        // slots with the original source material, then restore the real fix.
        var repaired = new Dictionary<Renderer, Material[]>();
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            if (!r.enabled || r.name.IndexOf("m_tire_high_", StringComparison.OrdinalIgnoreCase) < 0) continue;
            repaired[r] = r.sharedMaterials;
            r.sharedMaterial = original;
        }
        Capture(car.transform, folder + "/01-reifen-vorher.png", false);
        foreach (var pair in repaired) pair.Key.sharedMaterials = pair.Value;
        Check(model.gameObject, original, 4);
        Capture(car.transform, folder + "/02-reifen-nachher.png", false);
        Capture(car.transform, folder + "/03-rad-nahaufnahme.png", true);
        profile.BeginPreview(); profile.SetPreviewLevel(7, 1); profile.SetPreviewLevel(10, 3);
        Check(model.gameObject, original, 4);
        profile.Cancel();
        Check(model.gameObject, original, 4);
        for (int i = 0; i < 3; i++)
        {
            Require(selection.TrySelectRaceVehicle("bmw_m4_f82", collection), "F82 switch failed");
            yield return null; yield return null;
            Require(FindObjectsByType<E92GtsTireMaterial>(FindObjectsSortMode.None).Length == 0, "old rubber owner survived switch");
            Require(selection.TrySelectRaceVehicle("bmw", collection), "BMW return failed");
            yield return null; yield return null;
            Check(car.transform.Find("Selected car - bmw").gameObject, original, 4);
        }
        Require(selection.TrySelectRaceVehicle("bmw_m4_f82", collection), "parked test switch failed");
        yield return null; yield return null;
        var spaces = new Vector3[8];
        for (int i = 0; i < spaces.Length; i++) spaces[i] = new Vector3(i * 8f, .8f, 35f);
        selection.EnterInterior(collection, spaces);
        yield return null;
        var parked = GameObject.Find("Villa parked - bmw");
        Require(parked != null, "parked BMW missing");
        Check(parked, original, 1);
        selection.LeaveInterior();
        yield return null; yield return null;
        Require(original.GetFloat("metallicFactor") > .57f && original.GetFloat("roughnessFactor") < .35f, "source asset was modified");
        NeonTireSurfaceValidation.Finish(true, "four driven tires, parked tire mesh, source/rims/normals preserved, preview/cancel and three vehicle switches; automated, no manual driving");
    }
    static void Check(GameObject model, Material original, int expected)
    {
        var owner = model.GetComponent<E92GtsTireMaterial>();
        Require(owner != null && owner.IsConfigured, "rubber owner missing");
        int tires = 0, rims = 0;
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            if (!r.enabled) continue;
            foreach (var m in r.sharedMaterials)
            {
                if (r.name.IndexOf("m_tire_high_", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Require(m != original && m.GetFloat("metallicFactor") == 0f && m.GetFloat("roughnessFactor") >= .8f, "tire still metallic/smooth");
                    Require(m.GetTexture("normalTexture") == original.GetTexture("normalTexture") && m.GetColor("baseColorFactor") == original.GetColor("baseColorFactor"), "original rubber color/normal altered");
                    tires++;
                }
                if (r.name.IndexOf("m_rim_high_", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Require(m.GetFloat("metallicFactor") > .8f, "alloy rim lost its metal material"); rims++;
                }
            }
        }
        Require(tires == expected && rims > 0, "wheel material counts: " + tires + "/" + rims);
        Debug.Log("TIRE SURFACE CHECK " + model.name + " tires=" + tires + " metallic=0 roughness=.85 rims=" + rims);
    }
    static void Capture(Transform car, string path, bool close)
    {
        var go = new GameObject("Tire surface test camera");
        var camera = go.AddComponent<Camera>(); camera.CopyFrom(Camera.main);
        camera.transform.position = car.TransformPoint(close ? new Vector3(-2.6f, .45f, 1.25f) : new Vector3(-6f, 1.0f, 0f));
        camera.transform.LookAt(car.TransformPoint(close ? new Vector3(-.8f, -.3f, 1.3f) : new Vector3(0f, .1f, 0f)));
        camera.fieldOfView = close ? 35f : 55f;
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
