#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch: -executeMethod NeonC63CockpitValidation.Run (without -quit).
[InitializeOnLoad]
public static class NeonC63CockpitValidation
{
    private const string Running = "NeonC63CockpitValidation.Running";
    private static readonly string[] Keys = { "NeonDistrict.Garage.OwnedVehicles.v1", "NeonDistrict.Garage.ActiveVehicle.v1" };
    static NeonC63CockpitValidation() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        for (int i = 0; i < Keys.Length; i++)
        {
            SessionState.SetBool(Running + ".had" + i, PlayerPrefs.HasKey(Keys[i]));
            SessionState.SetString(Running + ".old" + i, PlayerPrefs.GetString(Keys[i], ""));
        }
        SessionState.SetBool(Running, true);
        PlayerPrefs.SetString(Keys[0], "{\"vehicleIds\":[\"bmw\",\"c63_coupe\"]}");
        PlayerPrefs.SetString(Keys[1], "bmw");
        PlayerPrefs.Save();
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP C63 cockpit validation").AddComponent<NeonC63CockpitValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }

    public static void Restore()
    {
        for (int i = 0; i < Keys.Length; i++)
        {
            if (SessionState.GetBool(Running + ".had" + i, false)) PlayerPrefs.SetString(Keys[i], SessionState.GetString(Running + ".old" + i, ""));
            else PlayerPrefs.DeleteKey(Keys[i]);
            SessionState.EraseString(Running + ".old" + i);
        }
        PlayerPrefs.Save();
        SessionState.SetBool(Running, false);
    }
}

public sealed class NeonC63CockpitValidationRunner : MonoBehaviour
{
    private static bool Invoke(object target, string name)
    {
        var method = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (method == null) return false;
        method.Invoke(target, null);
        return true;
    }

    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var camera = FindFirstObjectByType<PrototypeFollowCamera>();
        if (car == null || transition == null || camera == null) { Finish(false, "car, villa or camera missing"); yield break; }
        if (!transition.EnterVilla()) { Finish(false, "could not enter villa"); yield break; }
        var walker = car.GetComponent<GarageFirstPerson>();
        var selection = car.GetComponent<VillaVehicleSelection>();
        if (walker == null || !walker.IsOnFoot || selection == null || !selection.TrySelect("c63_coupe"))
        { Finish(false, "could not select C63 on foot"); yield break; }
        yield return null;
        if (!Invoke(walker, "EnterCar") || walker.IsOnFoot || !camera.enabled)
        { Finish(false, "entering C63 did not restore camera"); yield break; }
        if (camera.ForceChaseView) { Finish(false, "C63 cockpit disabled"); yield break; }
        for (int i = 0; i < 4 && !camera.IsFirstPerson; i++) Invoke(camera, "ToggleView");
        yield return null;
        if (!camera.IsFirstPerson || Vector3.Distance(camera.transform.position, car.transform.TransformPoint(camera.DriverEyeLocal)) > .05f)
        { Finish(false, "cockpit camera position incorrect"); yield break; }
        Camera view = camera.GetComponent<Camera>();
        if (view == null || view.nearClipPlane > .06f) { Finish(false, "cockpit near clipping incorrect"); yield break; }
        SavePreview(view, Path.GetFullPath("Projektmaterial/Vorschauen/C63CockpitPreview/C63CockpitPreview.png"));
        // Check forward visibility outdoors as well as in the dim villa.
        // A bright test panel distinguishes opaque vehicle glass from a dark
        // scene; restore the original pose before exercising the garage flow.
        Rigidbody body = car.GetComponent<Rigidbody>();
        Vector3 savedPosition = body.position;
        Quaternion savedRotation = body.rotation;
        bool wasKinematic = body.isKinematic;
        body.isKinematic = true;
        body.position = new Vector3(25f, 1f, 25f);
        body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        marker.name = "TEMP cockpit outdoor visibility marker";
        marker.transform.position = body.position + Vector3.forward * 8f + Vector3.up;
        marker.transform.localScale = new Vector3(4f, 3f, 0.1f);
        var markerMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        markerMaterial.color = Color.red;
        marker.GetComponent<Renderer>().sharedMaterial = markerMaterial;
        yield return null;
        yield return null;
        SavePreview(view, Path.GetFullPath("Projektmaterial/Vorschauen/C63CockpitPreview/C63CockpitOutsidePreview.png"));
        Destroy(marker);
        Destroy(markerMaterial);
        body.position = savedPosition;
        body.rotation = savedRotation;
        body.transform.SetPositionAndRotation(savedPosition, savedRotation);
        body.isKinematic = wasKinematic;
        Physics.SyncTransforms();
        yield return null;
        var yaw = typeof(PrototypeFollowCamera).GetField("lookYaw", BindingFlags.Instance | BindingFlags.NonPublic);
        var pitch = typeof(PrototypeFollowCamera).GetField("lookPitch", BindingFlags.Instance | BindingFlags.NonPublic);
        if (yaw == null || pitch == null) { Finish(false, "cockpit look fields missing"); yield break; }
        yaw.SetValue(camera, 35f); pitch.SetValue(camera, -10f);
        yield return null;
        if (Quaternion.Angle(camera.transform.rotation, car.transform.rotation * Quaternion.Euler(-10f, 35f, 0f)) > 1f)
        { Finish(false, "cockpit look rotation did not follow input angles"); yield break; }
        if (!Invoke(camera, "ToggleView") || camera.IsFirstPerson) { Finish(false, "could not switch to hood"); yield break; }
        yield return null;
        Vector3 hood = car.transform.InverseTransformPoint(camera.transform.position);
        if (Mathf.Abs(hood.x) > .1f || hood.z < .8f || hood.y < .4f || view.nearClipPlane > .06f)
        { Finish(false, "hood camera position or near clip incorrect: " + hood); yield break; }
        SavePreview(view, Path.GetFullPath("Projektmaterial/Vorschauen/C63CockpitPreview/C63HoodPreview.png"));
        if (!Invoke(camera, "ToggleView")) { Finish(false, "could not switch to near chase"); yield break; }
        yield return null;
        float nearDistance = Vector3.Distance(camera.transform.position, car.transform.position);
        SavePreview(view, Path.GetFullPath("Projektmaterial/Vorschauen/C63CockpitPreview/C63NearPreview.png"));
        if (!Invoke(camera, "ToggleView")) { Finish(false, "could not switch to far chase"); yield break; }
        yield return null;
        float farDistance = Vector3.Distance(camera.transform.position, car.transform.position);
        if (nearDistance < 2f || farDistance < nearDistance + 1f) { Finish(false, "chase distances incorrect: " + nearDistance + ", " + farDistance); yield break; }
        SavePreview(view, Path.GetFullPath("Projektmaterial/Vorschauen/C63CockpitPreview/C63FarPreview.png"));
        if (!Invoke(camera, "ToggleView") || !camera.IsFirstPerson) { Finish(false, "could not return to cockpit"); yield break; }
        yield return null;
        if (Quaternion.Angle(camera.transform.rotation, car.transform.rotation) > 1f)
        { Finish(false, "cockpit look did not reset after view change"); yield break; }
        if (!Invoke(walker, "ExitCar") || !walker.IsOnFoot || !selection.TrySelect("bmw"))
        { Finish(false, "could not switch back to BMW"); yield break; }
        if (!Invoke(walker, "EnterCar") || walker.IsOnFoot || camera.ForceChaseView)
        { Finish(false, "BMW cockpit unavailable after switching back"); yield break; }
        yield return null;
        if (!camera.IsFirstPerson || Vector3.Distance(camera.transform.position, car.transform.TransformPoint(camera.DriverEyeLocal)) > .05f)
        { Finish(false, "BMW cockpit position incorrect"); yield break; }
        Finish(true, "C63 cockpit look and four views, walking transition, BMW return and previews saved");
    }

    private static void SavePreview(Camera camera, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var oldTarget = camera.targetTexture;
        var oldActive = RenderTexture.active;
        var target = new RenderTexture(1280, 720, 24);
        camera.targetTexture = target;
        camera.Render();
        RenderTexture.active = target;
        var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        pixels.Apply();
        File.WriteAllBytes(path, pixels.EncodeToPNG());
        camera.targetTexture = oldTarget;
        RenderTexture.active = oldActive;
        Destroy(pixels);
        Destroy(target);
    }

    private static void Finish(bool success, string detail)
    {
        NeonC63CockpitValidation.Restore();
        Debug.Log("NEON C63 COCKPIT VALIDATION " + (success ? "PASS: " : "FAIL: ") + detail + "; inspect preview visually");
        EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
