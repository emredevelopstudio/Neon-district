#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Isolated runtime validation for actual, resource-backed garage finishes.
// This verifies the inputs to rendering, not the result of a human visual review.
[InitializeOnLoad]
public static class NeonVillaGarageMaterialsValidation
{
    private const string Flag = "NeonVillaGarageMaterialsValidation.Running";
    static NeonVillaGarageMaterialsValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception error)
        {
            Debug.LogError("GARAGE FINISH TEST NOT STARTED: " + error);
            if (SessionState.GetBool(Flag, false))
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                { NeonPhase5AIsolatedPrefs.Complete(Flag, false); return; }
                NeonPhase5AIsolatedPrefs.End(Flag);
            }
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP isolated garage finish validation").AddComponent<NeonVillaGarageMaterialsValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool pass) { NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

public sealed class NeonVillaGarageMaterialsValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) ||
            SceneManager.GetActiveScene().path != "" || FindFirstObjectByType<NeonSaveSystem>() != null)
        { Debug.LogError("GARAGE FINISH FAIL: isolated scene and preferences required"); NeonVillaGarageMaterialsValidation.Finish(false); yield break; }
        var villa = VillaInteriorEnvironment.EnsureCreated();
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        try
        {
            if (villa == null || villa.GarageFloor == null) throw new InvalidOperationException("garage or floor absent");
            Renderer floor = villa.GarageFloor.GetComponent<Renderer>();
            Material material = floor != null ? floor.sharedMaterial : null;
            if (material == null || material.name != "Villa garage finished stone" ||
                material.mainTexture == null || material.GetTexture("_BumpMap") == null ||
                material.GetTexture("_MetallicGlossMap") == null || !material.IsKeywordEnabled("_NORMALMAP"))
                throw new InvalidOperationException("resource-backed floor PBR textures unavailable");
            if (material.mainTextureScale != new Vector2(16f,14f)) throw new InvalidOperationException("floor texture tiling changed");
            Transform panel = villa.transform.Find("Sa Cala entry-end red panel");
            if (panel == null || panel.GetComponent<Renderer>() == null || panel.GetComponent<Renderer>().sharedMaterial.mainTexture == null)
                throw new InvalidOperationException("textured entrance feature missing");
            // Actual geometry must contain six bay surfaces plus the visiting
            // route, all rendered with the existing marble resource and no collider.
            var inlays = villa.transform.Find("Villa gallery flush stone inlays");
            var edges = villa.transform.Find("Villa gallery walkway edge inlays");
            var returns = villa.transform.Find("Villa gallery stone entrance returns");
            if (inlays == null || edges == null || returns == null)
                throw new InvalidOperationException("gallery stone architectural surfaces missing");
            foreach (Transform detail in new[] { inlays, edges, returns })
                if (detail.GetComponent<Collider>() != null)
                    throw new InvalidOperationException("gallery stone surface has a collider: " + detail.name);
            var inlayMesh = inlays.GetComponent<MeshFilter>();
            var inlayRenderer = inlays.GetComponent<Renderer>();
            if (inlayMesh == null || inlayMesh.sharedMesh == null || inlayMesh.sharedMesh.vertexCount != 28 ||
                inlayRenderer == null || inlayRenderer.sharedMaterial == null || inlayRenderer.sharedMaterial.mainTexture == null)
                throw new InvalidOperationException("six textured bay surfaces and route were not built");
            var probe = villa.GetComponentInChildren<ReflectionProbe>();
            if (probe == null || probe.mode != ReflectionProbeMode.Realtime || probe.size.x < 32f || probe.size.z < 28f)
                throw new InvalidOperationException("reflection probe does not cover all six bays");
            foreach (Transform child in villa.transform)
            {
                if (!child.name.StartsWith("Sa Cala entrance timber fin") && child.name != "Sa Cala entrance vertical light") continue;
                if (child.GetComponent<Collider>() != null) throw new InvalidOperationException("decorative wall detail has a collider");
            }
            Debug.Log("GARAGE FINISH PASS: actual runtime PBR floor maps, textured feature walls, full-width reflection probe, six stone bay surfaces, central path and non-colliding architectural details; no visual or physical-input approval.");
            NeonVillaGarageMaterialsValidation.Finish(true);
        }
        catch (Exception error)
        { Debug.LogError("GARAGE FINISH FAIL: " + error); NeonVillaGarageMaterialsValidation.Finish(false); }
    }
}
#endif
