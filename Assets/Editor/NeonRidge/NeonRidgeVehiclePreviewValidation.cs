#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonRidgeVehiclePreviewValidation
{
    private const string Flag = "NeonRidgeVehiclePreviewValidation.Active";
    static NeonRidgeVehiclePreviewValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new InvalidOperationException("isolated test already active");
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true); SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single); EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Ridge vehicle preview validation").AddComponent<NeonRidgeVehiclePreviewValidationRunner>();
        if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup() { SessionState.SetBool(Flag, false); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false); NeonEditorTestPlayerPrefs.ClearMemory(); }
}

public sealed class NeonRidgeVehiclePreviewValidationRunner : MonoBehaviour
{
    private static readonly string[] Vehicles = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private NeonRidgeSession session;
    private VillaVehicleSelection selection;
    private string original, persisted;
    private readonly uint[] signatures = new uint[Vehicles.Length];

    private IEnumerator Start()
    {
        yield return null;
        if (!TryBegin()) yield break;
        for (int i = 0; i < Vehicles.Length; i++)
        {
            if (!TrySelect(Vehicles[i])) yield break;
            yield return new WaitForSecondsRealtime(.6f);
            if (!TryCapture(Vehicles[i], i)) yield break;
        }
        try
        {
            for (int i = 0; i < signatures.Length; i++) for (int j = 0; j < i; j++)
                if (signatures[i] == signatures[j]) throw new Exception("identical sampled images for " + Vehicles[i] + " and " + Vehicles[j]);
            if (!session.Leave()) throw new Exception("leave failed");
            if (selection.ActiveVehicleId != original || selection.RaceSelectionActive) throw new Exception("original vehicle not restored");
            if (PlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw") != persisted) throw new Exception("persistent garage selection changed");
            if (typeof(NeonRidgeSession).GetField("preview", Private).GetValue(session) != null) throw new Exception("preview was not disposed");
        }
        catch (Exception e) { Finish(false, e.ToString()); yield break; }
        Finish(true, "four rendered models, temporary selection and restoration; scripted menu actions, not mouse input");
    }

    private bool TryBegin()
    {
        try
        {
            var car = FindFirstObjectByType<PrototypeCarController>();
            if (car == null) throw new Exception("car missing");
            session = car.GetComponent<NeonRidgeSession>(); selection = car.GetComponent<VillaVehicleSelection>();
            var body = car.GetComponent<Rigidbody>();
            if (session == null || selection == null || body == null) throw new Exception("session components missing");
            original = selection.ActiveVehicleId; persisted = PlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw");
            body.position = NeonRidgeEntrance.Center + Vector3.up * .8f; body.linearVelocity = Vector3.zero; Physics.SyncTransforms();
            if (!session.OpenEntrance()) throw new Exception("could not open at entrance");
            return true;
        }
        catch (Exception e) { Finish(false, e.ToString()); return false; }
    }

    private bool TrySelect(string id)
    {
        try
        {
            var method = typeof(NeonRidgeSession).GetMethod("SelectMenuVehicle", Private);
            if (method == null) throw new Exception("selection method missing");
            method.Invoke(session, new object[] { id });
            if (selection.ActiveVehicleId != id) throw new Exception("menu did not select owned vehicle " + id);
            if (PlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw") != persisted) throw new Exception("selection persisted " + id);
            return true;
        }
        catch (Exception e) { Finish(false, e.ToString()); return false; }
    }

    private bool TryCapture(string id, int index)
    {
        Texture2D pixels = null; RenderTexture prior = RenderTexture.active;
        try
        {
            var preview = (NeonRidgeVehiclePreview)typeof(NeonRidgeSession).GetField("preview", Private).GetValue(session);
            var image = preview != null ? preview.Texture as RenderTexture : null;
            if (image == null || !image.IsCreated()) throw new Exception("no render texture for " + id);
            RenderTexture.active = image; pixels = new Texture2D(image.width, image.height, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0); pixels.Apply();
            Color32[] colors = pixels.GetPixels32(); Color32 background = colors[0]; int different = 0; uint hash = 2166136261u;
            for (int i = 0; i < colors.Length; i++)
            {
                Color32 c = colors[i];
                if (Math.Abs(c.r - background.r) + Math.Abs(c.g - background.g) + Math.Abs(c.b - background.b) > 35) different++;
                if (i % 37 == 0) { hash = (hash ^ c.r) * 16777619u; hash = (hash ^ c.g) * 16777619u; hash = (hash ^ c.b) * 16777619u; }
            }
            if (different < colors.Length / 100) throw new Exception("image mostly background for " + id + ": " + different + "/" + colors.Length);
            signatures[index] = hash;
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Projektmaterial", "Vorschauen"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "NeonRidge2-Fahrzeugvorschau-V2-" + id + ".png");
            if (File.Exists(path)) throw new IOException("preview already exists: " + path);
            File.WriteAllBytes(path, pixels.EncodeToPNG());
            Debug.Log("NEON RIDGE VEHICLE PREVIEW PASS id=" + id + " nonBackground=" + different + "/" + colors.Length + " image=" + path);
            return true;
        }
        catch (Exception e) { Finish(false, e.ToString()); return false; }
        finally { RenderTexture.active = prior; if (pixels != null) Destroy(pixels); }
    }

    private void Finish(bool pass, string reason)
    {
        if (!pass && session != null && session.SessionActive) session.Leave();
        Debug.Log("NEON RIDGE VEHICLE PREVIEW SUITE " + (pass ? "PASS " : "FAIL ") + reason);
        NeonRidgeVehiclePreviewValidation.Cleanup(); EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
