#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch: -executeMethod NeonC63GarageValidation.Run (do not pass -quit).
[InitializeOnLoad]
public static class NeonC63GarageValidation
{
    private const string Running = "NeonC63GarageValidation.Running";
    private const string HadSave = "NeonC63GarageValidation.HadSave";
    private const string OriginalSave = "NeonC63GarageValidation.OriginalSave";
    private const string SaveKey = "NeonDistrict.Garage.OwnedVehicles.v1";

    static NeonC63GarageValidation() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        SessionState.SetBool(HadSave, PlayerPrefs.HasKey(SaveKey));
        SessionState.SetString(OriginalSave, PlayerPrefs.GetString(SaveKey, ""));
        SessionState.SetBool(Running, true);
        // Exercise the migration using a collection saved by an older version.
        PlayerPrefs.SetString(SaveKey, "{\"vehicleIds\":[\"bmw\",\"gtr\"]}");
        PlayerPrefs.Save();
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP C63 validation").AddComponent<NeonC63GarageValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }

    public static void Restore()
    {
        if (SessionState.GetBool(HadSave, false)) PlayerPrefs.SetString(SaveKey, SessionState.GetString(OriginalSave, ""));
        else PlayerPrefs.DeleteKey(SaveKey);
        PlayerPrefs.Save();
        SessionState.SetBool(Running, false);
        SessionState.EraseString(OriginalSave);
    }
}

public sealed class NeonC63GarageValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        var asset = Resources.Load<GameObject>("GarageVehicles/c63_coupe");
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        var parked = GameObject.Find("Parked vehicle - c63_coupe");
        if (asset == null || collection == null || parked == null)
        { Finish(false, "C63 resource, collection or parked display missing"); yield break; }
        if (!collection.OwnedVehicleIds.Contains("bmw") || collection.OwnedVehicleIds.Contains("gtr") ||
            !collection.OwnedVehicleIds.Contains("c63_coupe"))
        { Finish(false, "existing collection was not migrated correctly"); yield break; }
        var renderers = parked.GetComponentsInChildren<Renderer>(true);
        var collider = parked.GetComponent<BoxCollider>();
        if (renderers.Length == 0 || collider == null)
        { Finish(false, "C63 renderer or parking collider missing"); yield break; }
        Bounds bounds = renderers[0].bounds;
        foreach (var renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
            foreach (var material in renderer.sharedMaterials)
                if (material == null || material.shader == null || !material.shader.isSupported || material.shader.name == "Hidden/InternalErrorShader")
                { Finish(false, "C63 material or supported shader missing"); yield break; }
        }
        float length = Mathf.Max(bounds.size.x, bounds.size.z);
        if (float.IsNaN(length) || Mathf.Abs(length - 4.58f) > 0.05f || Mathf.Abs(bounds.min.y - parked.transform.position.y) > 0.05f ||
            collider.size.x <= 0 || collider.size.y <= 0 || collider.size.z <= 0)
        { Finish(false, "C63 bounds, scale, floor alignment or collider invalid: " + bounds); yield break; }
        Finish(true, "C63 resource, renderer, materials, bounds, floor alignment, collider and saved collection migration");
    }

    private static void Finish(bool passed, string detail)
    {
        NeonC63GarageValidation.Restore();
        Debug.Log("NEON C63 GARAGE VALIDATION " + (passed ? "PASS: " : "FAIL: ") + detail + "; not a visual quality test");
        EditorApplication.Exit(passed ? 0 : 1);
    }
}
#endif
