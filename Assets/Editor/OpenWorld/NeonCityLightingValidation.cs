#if UNITY_EDITOR
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Batch: -executeMethod NeonCityLightingValidation.Run, omit -quit.
[InitializeOnLoad]
public static class NeonCityLightingValidation
{
    private const string Flag = "NeonCityLightingValidation.Running";
    static NeonCityLightingValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Flag, true);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
        SessionState.SetBool(Flag, false);
        new GameObject("TEMP city lighting test").AddComponent<NeonCityLightingValidationRunner>();
    }
}
public sealed class NeonCityLightingValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        // The current main scene replaces the old workshop with the villa
        // after its first frame. Wait for that asynchronous setup to finish.
        yield return null;
        yield return null;
        var lighting = FindFirstObjectByType<NeonCityLighting>();
        if (lighting == null || lighting.IsNight) { Finish(false, "controller missing or not in daylight"); yield break; }
        var car = FindFirstObjectByType<PrototypeCarController>();
        var body = car == null ? null : car.GetComponent<Rigidbody>();
        var villa = FindFirstObjectByType<NeonVillaExterior>();
        var villaLightObject = GameObject.Find("Villa entrance illumination");
        var villaLight = villaLightObject == null ? null : villaLightObject.GetComponent<Light>();
        // The current villa intentionally disables the old workshop-light
        // GameObject and creates its own point light, which remains on by day.
        if (body == null || villa == null || villaLight == null || !villaLight.isActiveAndEnabled ||
            villaLight.type != LightType.Point || villaLight.shadows != LightShadows.None || villaLight.range <= 0f)
        { Finish(false, "active villa entrance light or car missing in daylight"); yield break; }
        var streetLighting = FindFirstObjectByType<NeonPhase4StreetLighting>();
        var poolObject = GameObject.Find("Workshop street light pool illusion");
        var pool = poolObject == null ? null : poolObject.GetComponent<MeshRenderer>();
        var poolFilter = poolObject == null ? null : poolObject.GetComponent<MeshFilter>();
        var streetLights = streetLighting == null ? null : streetLighting.GetComponentsInChildren<Light>(true);
        if (streetLighting == null || pool == null || poolFilter == null || poolFilter.sharedMesh == null ||
            poolFilter.sharedMesh.vertexCount == 0 || pool.sharedMaterial == null || pool.sharedMaterial.shader == null ||
            pool.sharedMaterial.shader.name != "Neon/Phase4 Light Pool" || pool.enabled || streetLights == null || streetLights.Length != 2)
        { Finish(false, "phase 4 light pools, shared shader, two lights or daylight defaults missing"); yield break; }
        foreach (var light in streetLights)
            if (light.enabled || light.shadows != LightShadows.None)
            { Finish(false, "phase 4 street light enabled in daylight or casts shadows"); yield break; }
        foreach (var collider in streetLighting.GetComponentsInChildren<Collider>(true))
            if (collider.enabled) { Finish(false, "phase 4 street-light decoration has an active collider"); yield break; }
        // Setup teleport only: place the car near the workshop street lights.
        body.isKinematic = true;
        Vector3 position = new Vector3(0f, .8f, 70f);
        body.position = position;
        body.transform.position = position;
        Physics.SyncTransforms();
        var a = new GameObject("light material test A").AddComponent<MeshRenderer>();
        var b = new GameObject("light material test B").AddComponent<MeshRenderer>();
        var day = new Color(.12f, .15f, .18f); var emission = new Color(.7f, .4f, .2f);
        NeonCityLighting.RegisterEmissive(a, day, emission);
        NeonCityLighting.RegisterEmissive(b, day, emission);
        if (a.sharedMaterial == null || a.sharedMaterial != b.sharedMaterial) { Finish(false, "emissive material not shared"); yield break; }
        lighting.SetNight(true);
        Color lit = a.sharedMaterial.GetColor("_EmissionColor");
        if (!lighting.IsNight || RenderSettings.ambientMode != AmbientMode.Trilight || lit.maxColorComponent < .5f)
        { Finish(false, "night did not activate atmosphere and emission"); yield break; }
        // Chunk content registered after toggling must immediately inherit night.
        var c = new GameObject("light material test C").AddComponent<MeshRenderer>();
        NeonCityLighting.RegisterEmissive(c, day, emission);
        if (c.sharedMaterial != a.sharedMaterial || c.sharedMaterial.GetColor("_EmissionColor").maxColorComponent < .5f)
        { Finish(false, "late-loaded renderer did not inherit night"); yield break; }
        // The light components update in LateUpdate after the state transition.
        yield return null;
        if (!villaLight.isActiveAndEnabled) { Finish(false, "villa entrance light missing at night"); yield break; }
        // Test the actual street-light pool near the workshop street. This is a
        // setup teleport, not a road-driving or visual-performance test.
        body.position = new Vector3(0f, .8f, 70f);
        body.transform.position = body.position;
        Physics.SyncTransforms();
        yield return null;
        int activeLights = 0;
        foreach (var light in streetLights) if (light.enabled) activeLights++;
        if (!pool.enabled || activeLights != 2)
        { Finish(false, "night street lights or their visible pool did not activate near the car"); yield break; }
        body.position = new Vector3(0f, .8f, 500f);
        body.transform.position = body.position;
        Physics.SyncTransforms();
        yield return null;
        foreach (var light in streetLights)
            if (light.enabled) { Finish(false, "street light remained active away from workshop street"); yield break; }
        if (pool.enabled) { Finish(false, "street light pool remained visible away from workshop street"); yield break; }
        // Return to the workshop street for the daylight transition check.
        body.position = position;
        body.transform.position = position;
        Physics.SyncTransforms();
        lighting.SetNight(false);
        if (lighting.IsNight || a.sharedMaterial.GetColor("_EmissionColor").maxColorComponent > .01f)
        { Finish(false, "day did not disable emission"); yield break; }
        yield return null;
        if (!villaLight.isActiveAndEnabled) { Finish(false, "villa entrance light missing after return to daylight"); yield break; }
        foreach (var light in streetLights)
            if (light.enabled) { Finish(false, "street light did not disable in daylight"); yield break; }
        if (pool.enabled) { Finish(false, "street light pool did not disable in daylight"); yield break; }
        Finish(true, "day/night, current villa entrance light, nearby street lights, distance culling, shared emissive material, collider-free light pools and late chunk registration");
    }
    private static void Finish(bool pass, string detail)
    {
        Debug.Log("NEON LIGHTING " + (pass ? "PASS: " : "FAIL: ") + detail + "; no visual or performance claim");
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
