#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch: -executeMethod NeonG82GearVisibilityProbe.Run (without -quit).
[InitializeOnLoad]
public static class NeonG82GearVisibilityProbe
{
    private const string Running = "NeonG82GearVisibilityProbe.Running";
    static NeonG82GearVisibilityProbe() { EditorApplication.playModeStateChanged += Changed; }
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
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP G82 instruments validation").AddComponent<NeonG82GearVisibilityProbeRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }
    public static void Restore()
    {
        if (!SessionState.GetBool(Running, false)) return;
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(Running, false);
    }
}

public sealed class NeonG82GearVisibilityProbeRunner : MonoBehaviour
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
        var swap = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private);
        if (walker == null || !walker.IsOnFoot || selection == null || swap == null || !(bool)swap.Invoke(selection, new object[] { "bmw_m4_g82", false }))
        { Finish(false, "G82 selection failed"); yield break; }
        yield return null;
        if (!Invoke(walker, "EnterCar") || walker.IsOnFoot || !cameraRig.enabled)
        { Finish(false, "G82 entry failed"); yield break; }
        for (int i = 0; i < 4 && !cameraRig.IsFirstPerson; i++) Invoke(cameraRig, "ToggleView");
        if (!cameraRig.IsFirstPerson) { Finish(false, "cockpit unavailable"); yield break; }
        Transform selected = car.transform.Find("Selected car - bmw_m4_g82");
        var wheel = selected != null ? selected.GetComponent<G82SteeringWheelVisuals>() : null;
        var instruments = selected != null ? selected.GetComponent<G82DashboardVisuals>() : null;
        var wheelPivot = selected != null ? selected.Find("G82 cockpit steering wheel pivot") : null;
        var body = car.GetComponent<Rigidbody>();
        var view = cameraRig.GetComponent<Camera>();
        var steerField = typeof(PrototypeCarController).GetField("currentSteeringAngle", Private);
        var rpmField = typeof(PrototypeCarController).GetField("engineRpm", Private);
        var screen = selected != null ? selected.Find("G82 digital instrument screen") : null;
        var renderer = screen != null ? screen.GetComponent<MeshRenderer>() : null;
        var atlas = renderer != null ? renderer.sharedMaterial.mainTexture as Texture2D : null;
        if (selected == null || wheel == null || !wheel.Connected || wheelPivot == null || instruments == null || !instruments.Ready || atlas == null ||
            body == null || view == null || steerField == null || rpmField == null)
        { Finish(false, "model, steering wheel, instruments, controller or camera missing"); yield break; }

        previousSimulation = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        simulationChanged = true;
        Vector3 garagePosition = body.position;
        Quaternion garageRotation = body.rotation;
        RigidbodyConstraints garageConstraints = body.constraints;
        car.enabled = false; // Preserve injected telemetry between rendered frames.
        body.isKinematic = false;
        body.constraints = RigidbodyConstraints.None;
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
        Vector3 shaft = new Vector3(0f, .382f, -.924f).normalized;
        if (shaft.sqrMagnitude < .99f || wheelPivot.childCount == 0)
        { Finish(false, "wheel shaft or center invalid"); yield break; }
        Vector3 top = Vector3.ProjectOnPlane(Vector3.up, shaft).normalized;
        Color32[] idleAtlas = atlas.GetPixels32();
        cameraRig.enabled = false; // Freeze the real cockpit camera for meaningful pixel comparisons.
        Color32[] idleImage = SavePreview(view, "idle.png");
        if (Mathf.Abs(instruments.DisplaySpeed) > .2f || Mathf.Abs(instruments.DisplayRpm - 850f) > 1f)
        { Finish(false, "idle readings incorrect"); yield break; }

        body.linearVelocity = Vector3.forward * 30f; // 108 km/h
        Debug.Log("G82 SPEED INJECT velocity=" + body.linearVelocity + " carSpeed=" + car.SpeedKmh + " constraints=" + body.constraints + " kinematic=" + body.isKinematic);
        yield return new WaitForSecondsRealtime(.2f);
        yield return null;
        Color32[] speedAtlas = atlas.GetPixels32();
        Color32[] speedImage = SavePreview(view, "108kmh-idle-rpm.png");
        Debug.Log("G82 SPEED CHECK velocity=" + body.linearVelocity + " carSpeed=" + car.SpeedKmh + " speed=" + instruments.DisplaySpeed + " rpm=" + instruments.DisplayRpm +
            " atlasChanges=" + AtlasChanges(idleAtlas, speedAtlas) + " imageChanges=" + ImageChanges(idleImage, speedImage));
        if (Mathf.Abs(instruments.DisplaySpeed - 108f) > .2f || Mathf.Abs(instruments.DisplayRpm - 850f) > 1f ||
            AtlasChanges(idleAtlas, speedAtlas) < 12 || ImageChanges(idleImage, speedImage) < 5)
        { Finish(false, "speed change did not update the visible speedometer"); yield break; }

        rpmField.SetValue(car, 6000f);
        yield return new WaitForSecondsRealtime(.2f);
        yield return null;
        Color32[] rpmAtlas = atlas.GetPixels32();
        Color32[] rpmImage = SavePreview(view, "108kmh-6000rpm.png");
        if (Mathf.Abs(instruments.DisplayRpm - 6000f) > 1f || Mathf.Abs(instruments.DisplaySpeed - 108f) > .2f ||
            AtlasChanges(speedAtlas, rpmAtlas) < 12 || ImageChanges(speedImage, rpmImage) < 5)
        { Finish(false, "RPM change did not update the visible tachometer"); yield break; }

        if (Application.isBatchMode)
        {
            yield return StartCoroutine(ProbeOriginalGearPosition(car, instruments, screen, view, atlas));
            yield break;
        }

        var gearField = typeof(PrototypeCarController).GetField("displayGear", Private);
        var reverseField = typeof(PrototypeCarController).GetField("displayReverse", Private);
        if (gearField == null || reverseField == null) { Finish(false, "gear telemetry missing"); yield break; }
        reverseField.SetValue(car, false); gearField.SetValue(car, 0);
        yield return new WaitForSecondsRealtime(.2f); yield return null;
        Color32[] neutralAtlas = atlas.GetPixels32();
        SavePreview(view, "108kmh-neutral.png");
        if (car.GearLabel != "N" || AtlasChanges(rpmAtlas, neutralAtlas) < 12)
        { Finish(false, "neutral gear was not rendered"); yield break; }
        reverseField.SetValue(car, true); gearField.SetValue(car, 1);
        yield return new WaitForSecondsRealtime(.2f); yield return null;
        Color32[] reverseAtlas = atlas.GetPixels32();
        SavePreview(view, "108kmh-reverse.png");
        if (car.GearLabel != "R" || AtlasChanges(neutralAtlas, reverseAtlas) < 12)
        { Finish(false, "reverse gear was not rendered"); yield break; }
        reverseField.SetValue(car, false); gearField.SetValue(car, 1);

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
        body.constraints = garageConstraints;
        body.transform.SetPositionAndRotation(garagePosition, garageRotation);
        Physics.SyncTransforms();
        car.enabled = true;
        cameraRig.enabled = true;
        if (!Invoke(walker, "ExitCar") || !walker.IsOnFoot || !(bool)swap.Invoke(selection, new object[] { "bmw", false }))
        { Finish(false, "return to BMW failed"); yield break; }
        yield return null;
        if (car.transform.Find("Imported BMW (visual)") == null ||
            !car.transform.Find("Imported BMW (visual)").gameObject.activeInHierarchy ||
            car.transform.Find("Selected car - bmw_m4_g82") != null)
        { Finish(false, "BMW visuals not restored"); yield break; }
        Finish(true, "telemetry scenarios, both wheel directions, stationary pivot, BMW return and screenshots; inspect gauges visually");
    }

    private IEnumerator ProbeOriginalGearPosition(PrototypeCarController car, G82DashboardVisuals instruments,
        Transform screen, Camera camera, Texture2D atlas)
    {
        var gearField = typeof(PrototypeCarController).GetField("displayGear", Private);
        var reverseField = typeof(PrototypeCarController).GetField("displayReverse", Private);
        var pixelField = typeof(G82DashboardVisuals).GetField("pixels", Private);
        var backgroundField = typeof(G82DashboardVisuals).GetField("background", Private);
        var draw = typeof(G82DashboardVisuals).GetMethod("DrawText", Private);
        var filter = screen != null ? screen.GetComponent<MeshFilter>() : null;
        var mesh = filter != null ? filter.sharedMesh : null;
        if (gearField == null || reverseField == null || pixelField == null || backgroundField == null || draw == null || mesh == null || atlas.width != 1024 || atlas.height != 512)
        { Finish(false, "gear probe prerequisites missing"); yield break; }

        instruments.enabled = false; // Both captures use controlled, identical vehicle data.
        Vector3[] originalVertices = mesh.vertices;
        Vector3 originalPosition = camera.transform.position;
        Quaternion originalRotation = camera.transform.rotation;
        // The original upper edge stays fixed inside the binnacle; only the
        // lower edge is raised, avoiding intrusion into the windscreen.
        float[] heights = { 0f };
        float[] displayRaises = { 0f, .03f, .06f, .09f };
        int passing = 0, best = 0;
        for (int h = 0; h < heights.Length; h++) for (int d = 0; d < displayRaises.Length; d++)
        {
            Vector3[] vertices = (Vector3[])originalVertices.Clone();
            vertices[0] += Vector3.up * displayRaises[d];
            vertices[3] += Vector3.up * displayRaises[d];
            mesh.vertices = vertices; mesh.RecalculateBounds(); mesh.RecalculateNormals();
            camera.transform.SetPositionAndRotation(originalPosition + car.transform.up * heights[h], originalRotation);
            Physics.SyncTransforms();
            yield return null;

            PaintOriginalGear("N", car, instruments, atlas, gearField, reverseField, pixelField, backgroundField, draw);
            Color32[] neutral = CapturePixels(camera);
            PaintOriginalGear("R", car, instruments, atlas, gearField, reverseField, pixelField, backgroundField, draw);
            Color32[] reverse = CapturePixels(camera);
            RectInt roi = GearViewport(camera, screen, vertices);
            int changed = CountRegionChanges(neutral, reverse, roi);
            Debug.Log("G82 ORIGINAL GEAR VISIBILITY cameraRaise=" + heights[h].ToString("F2") +
                " bottomRaise=" + displayRaises[d].ToString("F2") + " roi=" + roi + " changedPixels=" + changed);
            if (changed > best) best = changed;
            if (changed >= 12 && roi.width >= 4 && roi.height >= 4)
            {
                passing++;
                string prefix = "probe-bottom" + d;
                PaintOriginalGear("N", car, instruments, atlas, gearField, reverseField, pixelField, backgroundField, draw);
                SavePreview(camera, prefix + "-neutral.png");
                PaintOriginalGear("R", car, instruments, atlas, gearField, reverseField, pixelField, backgroundField, draw);
                SavePreview(camera, prefix + "-reverse.png");
            }
        }
        mesh.vertices = originalVertices; mesh.RecalculateBounds(); mesh.RecalculateNormals();
        camera.transform.SetPositionAndRotation(originalPosition, originalRotation);
        instruments.enabled = true;
        Finish(passing > 0, "original gear candidate configurations=" + passing + ", maximum changed pixels=" + best + "; screenshots need visual inspection");
    }

    private static void PaintOriginalGear(string gear, PrototypeCarController car, G82DashboardVisuals instruments,
        Texture2D atlas, FieldInfo gearField, FieldInfo reverseField, FieldInfo pixelField, FieldInfo backgroundField, MethodInfo draw)
    {
        reverseField.SetValue(car, gear == "R");
        gearField.SetValue(car, gear == "N" ? 0 : 1);
        instruments.UpdateReadings(car.SpeedKmh, car.EngineRpm);
        var pixels = (Color32[])pixelField.GetValue(instruments);
        var background = (Color32[])backgroundField.GetValue(instruments);
        // Remove current raised gear while preserving the surrounding background.
        for (int y = 315; y < 351; y++) for (int x = 710; x < 734; x++)
        { int i = (511 - y) * 1024 + x; pixels[i] = background[i]; }
        draw.Invoke(instruments, new object[] { gear, 735, 432, 22, 33 });
        atlas.SetPixels32(pixels); atlas.Apply(false, false);
    }

    private static RectInt GearViewport(Camera camera, Transform screen, Vector3[] vertices)
    {
        float minX = 1280f, minY = 720f, maxX = 0f, maxY = 0f;
        // The screenshots are rendered into a 1280x720 target; use that
        // aspect when projecting the original gear rectangle as well.
        camera.aspect = 1280f / 720f;
        try
        {
            foreach (int x in new[] { 735, 757 }) foreach (int y in new[] { 432, 465 })
            {
                float u = x / 1024f, v = 1f - y / 512f;
                Vector3 local = v >= u ? vertices[0] * (1f - v) + vertices[1] * (v - u) + vertices[2] * u :
                    vertices[0] * (1f - u) + vertices[2] * v + vertices[3] * (u - v);
                Vector3 p = camera.WorldToViewportPoint(screen.TransformPoint(local));
                minX = Mathf.Min(minX, p.x * 1280f); maxX = Mathf.Max(maxX, p.x * 1280f);
                minY = Mathf.Min(minY, p.y * 720f); maxY = Mathf.Max(maxY, p.y * 720f);
            }
        }
        finally { camera.ResetAspect(); }
        int x0 = Mathf.Clamp(Mathf.FloorToInt(minX) - 2, 0, 1280), y0 = Mathf.Clamp(Mathf.FloorToInt(minY) - 2, 0, 720);
        int x1 = Mathf.Clamp(Mathf.CeilToInt(maxX) + 2, 0, 1280), y1 = Mathf.Clamp(Mathf.CeilToInt(maxY) + 2, 0, 720);
        return new RectInt(x0, y0, Mathf.Max(0, x1 - x0), Mathf.Max(0, y1 - y0));
    }

    private static int CountRegionChanges(Color32[] a, Color32[] b, RectInt roi)
    {
        int count = 0;
        for (int y = roi.yMin; y < roi.yMax; y++) for (int x = roi.xMin; x < roi.xMax; x++)
            if (Different(a[y * 1280 + x], b[y * 1280 + x])) count++;
        return count;
    }

    private static Color32[] CapturePixels(Camera camera)
    {
        var oldTarget = camera.targetTexture; var oldActive = RenderTexture.active;
        var target = new RenderTexture(1280, 720, 24); var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        try { camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply(); return image.GetPixels32(); }
        finally { camera.targetTexture = oldTarget; RenderTexture.active = oldActive; Destroy(image); Destroy(target); }
    }

    private static int AtlasChanges(Color32[] a, Color32[] b)
    {
        if (a.Length != b.Length) return 0;
        int count = 0;
        for (int i = 0; i < a.Length; i++) if (Different(a[i], b[i])) count++;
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
        string folder = Path.GetFullPath("Projektmaterial/Vorschauen/G82GearProbe");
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
        NeonG82GearVisibilityProbe.Restore();
        Debug.Log("NEON G82 COCKPIT INSTRUMENTS VALIDATION " + (success ? "PASS: " : "FAIL: ") + detail);
        EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
