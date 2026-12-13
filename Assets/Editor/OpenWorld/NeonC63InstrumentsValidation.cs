#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch: -executeMethod NeonC63InstrumentsValidation.Run (without -quit).
[InitializeOnLoad]
public static class NeonC63InstrumentsValidation
{
    private const string Running = "NeonC63InstrumentsValidation.Running";
    private static readonly string[] Keys = { "NeonDistrict.Garage.OwnedVehicles.v1", "NeonDistrict.Garage.ActiveVehicle.v1" };
    static NeonC63InstrumentsValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        for (int i = 0; i < Keys.Length; ++i)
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
            new GameObject("TEMP C63 instruments validation").AddComponent<NeonC63InstrumentsValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }
    public static void Restore()
    {
        if (!SessionState.GetBool(Running, false)) return;
        for (int i = 0; i < Keys.Length; ++i)
        {
            if (SessionState.GetBool(Running + ".had" + i, false)) PlayerPrefs.SetString(Keys[i], SessionState.GetString(Running + ".old" + i, ""));
            else PlayerPrefs.DeleteKey(Keys[i]);
            SessionState.EraseString(Running + ".old" + i);
        }
        PlayerPrefs.Save();
        SessionState.SetBool(Running, false);
    }
}

public sealed class NeonC63InstrumentsValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private SimulationMode previousSimulation;
    private bool simulationChanged;
    private bool finished;
    private static bool Invoke(object target, string name)
    {
        var method = target.GetType().GetMethod(name, Private);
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
        var cameraRig = FindFirstObjectByType<PrototypeFollowCamera>();
        if (car == null || transition == null || cameraRig == null) { Finish(false, "car, villa or camera missing"); yield break; }
        if (!transition.EnterVilla()) { Finish(false, "villa entry failed"); yield break; }
        var walker = car.GetComponent<GarageFirstPerson>();
        var selection = car.GetComponent<VillaVehicleSelection>();
        if (walker == null || !walker.IsOnFoot || selection == null || !selection.TrySelect("c63_coupe"))
        { Finish(false, "C63 selection failed"); yield break; }
        yield return null;
        if (!Invoke(walker, "EnterCar") || walker.IsOnFoot || !cameraRig.enabled)
        { Finish(false, "C63 entry failed"); yield break; }
        for (int i = 0; i < 4 && !cameraRig.IsFirstPerson; i++) Invoke(cameraRig, "ToggleView");
        if (!cameraRig.IsFirstPerson) { Finish(false, "cockpit unavailable"); yield break; }
        Transform selected = car.transform.Find("Selected car - c63_coupe");
        var wheel = selected != null ? selected.GetComponent<C63SteeringWheelVisuals>() : null;
        var instruments = selected != null ? selected.GetComponent<C63DashboardVisuals>() : null;
        var wheelPivot = selected != null ? selected.Find("C63 steering wheel pivot") : null;
        var body = car.GetComponent<Rigidbody>();
        var view = cameraRig.GetComponent<Camera>();
        var steerField = typeof(PrototypeCarController).GetField("currentSteeringAngle", Private);
        var rpmField = typeof(PrototypeCarController).GetField("engineRpm", Private);
        var atlasField = typeof(C63DashboardVisuals).GetField("atlas", Private);
        var atlas = atlasField != null && instruments != null ? atlasField.GetValue(instruments) as Texture2D : null;
        if (selected == null || wheel == null || wheelPivot == null || instruments == null || !instruments.Ready || atlas == null ||
            body == null || view == null || steerField == null || rpmField == null)
        { Finish(false, "model, steering wheel, instruments, controller or camera missing"); yield break; }

        previousSimulation = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        simulationChanged = true;
        Vector3 garagePosition = body.position;
        Quaternion garageRotation = body.rotation;
        car.enabled = false; // Preserve injected telemetry between rendered frames.
        body.isKinematic = false;
        body.useGravity = false;
        body.position = new Vector3(0f, .8f, 25f);
        body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        car.EngineRunning = true;
        rpmField.SetValue(car, 850f);
        steerField.SetValue(car, 0f);
        yield return new WaitForSecondsRealtime(.4f);
        yield return null;
        Quaternion neutral = wheelPivot.localRotation;
        Vector3 pivotPosition = wheelPivot.localPosition;
        Vector3 shaft = wheel.ShaftAxisLocal.normalized;
        if (shaft.sqrMagnitude < .99f || Vector3.Distance(wheel.WheelCenterLocal, pivotPosition) > .01f ||
            WheelCenterError(selected, wheelPivot, shaft) > .025f)
        { Finish(false, "wheel shaft or center invalid"); yield break; }
        Vector3 top = Vector3.ProjectOnPlane(Vector3.up, shaft).normalized;
        Color32[] idleAtlas = atlas.GetPixels32();
        Color32[] idleImage = SavePreview(view, "idle.png");
        if (Mathf.Abs(instruments.DisplaySpeed) > .2f || Mathf.Abs(instruments.DisplayRpm - 850f) > 1f)
        { Finish(false, "idle readings incorrect"); yield break; }

        body.linearVelocity = Vector3.forward * 30f; // 108 km/h
        yield return new WaitForSecondsRealtime(.2f);
        yield return null;
        Color32[] speedAtlas = atlas.GetPixels32();
        Color32[] speedImage = SavePreview(view, "108kmh-idle-rpm.png");
        if (Mathf.Abs(instruments.DisplaySpeed - 108f) > .2f || Mathf.Abs(instruments.DisplayRpm - 850f) > 1f ||
            AtlasChanges(idleAtlas, speedAtlas, 20, 115, 380, 480) < 12 || ImageChanges(idleImage, speedImage) < 5)
        { Finish(false, "speed change did not update the visible speedometer"); yield break; }

        rpmField.SetValue(car, 6000f);
        yield return new WaitForSecondsRealtime(.2f);
        yield return null;
        Color32[] rpmAtlas = atlas.GetPixels32();
        Color32[] rpmImage = SavePreview(view, "108kmh-6000rpm.png");
        if (Mathf.Abs(instruments.DisplayRpm - 6000f) > 1f || Mathf.Abs(instruments.DisplaySpeed - 108f) > .2f ||
            AtlasChanges(speedAtlas, rpmAtlas, 240, 340, 380, 480) < 12 || ImageChanges(speedImage, rpmImage) < 5)
        { Finish(false, "RPM change did not update the visible tachometer"); yield break; }

        steerField.SetValue(car, 4f);
        yield return new WaitForSecondsRealtime(.6f);
        yield return null;
        Quaternion right = wheelPivot.localRotation * Quaternion.Inverse(neutral);
        float rightMotion = Vector3.Dot(right * top - top, Vector3.right);
        if (Mathf.Abs(car.SpeedKmh - 108f) > .2f || Mathf.Abs(car.EngineRpm - 6000f) > 1f ||
            Quaternion.Angle(neutral, wheelPivot.localRotation) < 15f || rightMotion <= .02f ||
            Vector3.Distance(pivotPosition, wheelPivot.localPosition) > .001f)
        { Finish(false, "positive steering, stationary center or telemetry incorrect"); yield break; }
        SavePreview(view, "108kmh-6000rpm-right.png");

        steerField.SetValue(car, -4f);
        yield return new WaitForSecondsRealtime(.6f);
        yield return null;
        Quaternion left = wheelPivot.localRotation * Quaternion.Inverse(neutral);
        float leftMotion = Vector3.Dot(left * top - top, Vector3.right);
        if (leftMotion >= -.02f || Vector3.Distance(pivotPosition, wheelPivot.localPosition) > .001f)
        { Finish(false, "negative steering or stationary center incorrect"); yield break; }
        SavePreview(view, "108kmh-6000rpm-left.png");

        Physics.simulationMode = previousSimulation;
        simulationChanged = false;
        body.linearVelocity = Vector3.zero;
        body.useGravity = true;
        body.position = garagePosition;
        body.rotation = garageRotation;
        body.transform.SetPositionAndRotation(garagePosition, garageRotation);
        Physics.SyncTransforms();
        car.enabled = true;
        if (!Invoke(walker, "ExitCar") || !walker.IsOnFoot || !selection.TrySelect("bmw"))
        { Finish(false, "return to BMW failed"); yield break; }
        yield return null;
        if (car.transform.Find("Imported BMW (visual)") == null ||
            !car.transform.Find("Imported BMW (visual)").gameObject.activeInHierarchy ||
            car.transform.Find("Selected car - c63_coupe") != null)
        { Finish(false, "BMW visuals not restored"); yield break; }
        Finish(true, "telemetry scenarios, both wheel directions, stationary pivot, BMW return and screenshots; inspect gauges visually");
    }

    private static int AtlasChanges(Color32[] a, Color32[] b, int x0, int x1, int topY0, int topY1)
    {
        int count = 0;
        for (int topY = topY0; topY < topY1; ++topY)
            for (int x = x0; x < x1; ++x)
                if (Different(a[(511 - topY) * 512 + x], b[(511 - topY) * 512 + x])) ++count;
        return count;
    }

    private static int ImageChanges(Color32[] a, Color32[] b)
    {
        // Dashboard region in a 1280x720 active cockpit render, bottom-up.
        int count = 0;
        for (int y = 120; y < 300; ++y)
            for (int x = 450; x < 820; ++x)
                if (Different(a[y * 1280 + x], b[y * 1280 + x])) ++count;
        return count;
    }

    private static bool Different(Color32 a, Color32 b) =>
        Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > 18;

    private static float WheelCenterError(Transform model, Transform pivot, Vector3 shaft)
    {
        Vector3 right = Vector3.ProjectOnPlane(Vector3.right, shaft).normalized;
        Vector3 up = Vector3.Cross(shaft, right).normalized;
        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        foreach (Renderer renderer in pivot.GetComponentsInChildren<Renderer>(true))
        {
            Bounds bounds = renderer.localBounds;
            for (int corner = 0; corner < 8; ++corner)
            {
                Vector3 point = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                    (corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f));
                point = model.InverseTransformPoint(renderer.transform.TransformPoint(point));
                float x = Vector3.Dot(point, right), y = Vector3.Dot(point, up);
                minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
            }
        }
        if (float.IsInfinity(minX) || float.IsInfinity(minY)) return float.PositiveInfinity;
        Vector3 center = pivot.localPosition;
        return Vector2.Distance(new Vector2(Vector3.Dot(center, right), Vector3.Dot(center, up)),
            new Vector2((minX + maxX) * .5f, (minY + maxY) * .5f));
    }

    private static Color32[] SavePreview(Camera camera, string file)
    {
        string folder = Path.GetFullPath("Projektmaterial/Vorschauen/C63InstrumentsPreview");
        Directory.CreateDirectory(folder);
        var oldTarget = camera.targetTexture;
        var oldActive = RenderTexture.active;
        var target = new RenderTexture(1280, 720, 24);
        var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(folder, file), image.EncodeToPNG());
            return image.GetPixels32();
        }
        finally { camera.targetTexture = oldTarget; RenderTexture.active = oldActive; Destroy(image); Destroy(target); }
    }

    private void Finish(bool success, string detail)
    {
        if (finished) return;
        finished = true;
        if (simulationChanged) Physics.simulationMode = previousSimulation;
        NeonC63InstrumentsValidation.Restore();
        Debug.Log("NEON C63 INSTRUMENTS VALIDATION " + (success ? "PASS: " : "FAIL: ") + detail);
        EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
