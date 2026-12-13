#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch: -executeMethod NeonM4GarageValidation.Run (do not pass -quit).
[InitializeOnLoad]
public static class NeonM4GarageValidation
{
    private const string Running = "NeonM4GarageValidation.Running";
    private const string HadSave = "NeonM4GarageValidation.HadSave";
    private const string OriginalSave = "NeonM4GarageValidation.OriginalSave";
    private const string HadActive = "NeonM4GarageValidation.HadActive";
    private const string OriginalActive = "NeonM4GarageValidation.OriginalActive";
    private const string G82Only = "NeonM4GarageValidation.G82Only";
    private const string SaveKey = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string ActiveKey = "NeonDistrict.Garage.ActiveVehicle.v1";

    static NeonM4GarageValidation() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        StartValidation(false);
    }

    // Run independently when the F82 resource is not available.
    public static void RunG82()
    {
        StartValidation(true);
    }

    private static void StartValidation(bool g82Only)
    {
        SessionState.SetBool(HadSave, PlayerPrefs.HasKey(SaveKey));
        SessionState.SetString(OriginalSave, PlayerPrefs.GetString(SaveKey, ""));
        SessionState.SetBool(HadActive, PlayerPrefs.HasKey(ActiveKey));
        SessionState.SetString(OriginalActive, PlayerPrefs.GetString(ActiveKey, ""));
        SessionState.SetBool(Running, true);
        SessionState.SetBool(G82Only, g82Only);
        PlayerPrefs.SetString(SaveKey, "{\"vehicleIds\":[\"bmw\",\"c63_coupe\"]}");
        PlayerPrefs.SetString(ActiveKey, "bmw");
        PlayerPrefs.Save();
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP M4 validation").AddComponent<NeonM4GarageValidationRunner>().g82Only = SessionState.GetBool(G82Only, false);
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }

    public static void Restore()
    {
        if (SessionState.GetBool(HadSave, false)) PlayerPrefs.SetString(SaveKey, SessionState.GetString(OriginalSave, ""));
        else PlayerPrefs.DeleteKey(SaveKey);
        if (SessionState.GetBool(HadActive, false)) PlayerPrefs.SetString(ActiveKey, SessionState.GetString(OriginalActive, ""));
        else PlayerPrefs.DeleteKey(ActiveKey);
        PlayerPrefs.Save();
        SessionState.SetBool(Running, false);
        SessionState.EraseString(OriginalSave);
        SessionState.EraseString(OriginalActive);
    }
}

public sealed class NeonM4GarageValidationRunner : MonoBehaviour
{
    public bool g82Only;

    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        if (collection == null || !collection.OwnedVehicleIds.Contains("bmw") ||
            !collection.OwnedVehicleIds.Contains("c63_coupe"))
        { Finish(false, "existing collection was not retained"); yield break; }

        collection.EnterInterior();
        yield return null;
        var selection = FindFirstObjectByType<VillaVehicleSelection>();
        if (selection == null || !selection.IsInside || selection.ActiveVehicleId != "bmw")
        { Finish(false, "villa interior or active BMW selection missing"); yield break; }

        if (g82Only && Resources.Load<GameObject>("GarageVehicles/bmw_m4_f82") == null &&
            collection.OwnedVehicleIds.Contains("bmw_m4_f82"))
        { Finish(false, "missing F82 resource was incorrectly granted"); yield break; }

        string[] ids = g82Only ? new[] { "bmw_m4_g82" } : new[] { "bmw_m4_f82", "bmw_m4_g82" };
        foreach (string id in ids)
        {
            var asset = Resources.Load<GameObject>("GarageVehicles/" + id);
            var parked = GameObject.Find("Villa parked - " + id);
            if (asset == null || parked == null || collection.OwnedVehicleIds.Count(x => x == id) != 1)
            { Finish(false, id + " resource, parked display or ownership migration missing"); yield break; }
            var renderers = parked.GetComponentsInChildren<Renderer>(true);
            var collider = parked.GetComponent<BoxCollider>();
            if (renderers.Length == 0 || collider == null)
            { Finish(false, id + " renderer or parking collider missing"); yield break; }
            Bounds bounds = renderers[0].bounds;
            foreach (var renderer in renderers)
            {
                bounds.Encapsulate(renderer.bounds);
                foreach (var material in renderer.sharedMaterials)
                    if (material == null || material.shader == null || !material.shader.isSupported || material.shader.name == "Hidden/InternalErrorShader")
                    { Finish(false, id + " material or supported shader missing"); yield break; }
            }
            float length = Mathf.Max(bounds.size.x, bounds.size.z);
            if (float.IsNaN(length) || Mathf.Abs(length - 4.58f) > 0.05f ||
                Mathf.Abs(bounds.min.y - parked.transform.position.y) > 0.05f ||
                collider.size.x <= 0 || collider.size.y <= 0 || collider.size.z <= 0)
            { Finish(false, id + " bounds, scale, floor alignment or collider invalid: " + bounds); yield break; }
        }
        Finish(true, (g82Only ? "G82" : "both M4") + " resources, renderers, materials, bounds, floor alignment, colliders and saved collection migration");
    }

    private static void Finish(bool passed, string detail)
    {
        NeonM4GarageValidation.Restore();
        Debug.Log("NEON M4 GARAGE VALIDATION " + (passed ? "PASS: " : "FAIL: ") + detail + "; not a visual quality test");
        EditorApplication.Exit(passed ? 0 : 1);
    }
}
#endif
