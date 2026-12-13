#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch: -executeMethod NeonG82CockpitInstrumentsValidation.Run (without -quit).
[InitializeOnLoad]
public static class NeonG82CockpitInstrumentsValidation
{
    private const string Running = "NeonG82CockpitInstrumentsValidation.Running";
    static NeonG82CockpitInstrumentsValidation() { EditorApplication.playModeStateChanged += Changed; }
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
            new GameObject("TEMP G82 instruments validation").AddComponent<NeonG82CockpitInstrumentsValidationRunner>();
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

public sealed class NeonG82CockpitInstrumentsValidationRunner : MonoBehaviour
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

        // Map must refresh at constant speed/RPM/gear when position or heading
        // changes. Use a known point on an actual generated road, rather than
        // merely accepting arbitrary changed pixels.
        if (!NeonWorldMapGeometry.TryCreate(out var mapGeometry, out string mapReason))
        { Finish(false, "world map geometry missing: " + mapReason); yield break; }
        Vector2 roadPoint = new Vector2(0f, 650f);
        if (!mapGeometry.Rectangles.Exists(r => r.Contains(roadPoint)))
        { Finish(false, "known road surface not found in map geometry"); yield break; }
        Vector3 beforeMapPosition = body.position;
        Quaternion beforeMapRotation = body.rotation;
        body.position = new Vector3(24f, .8f, 620f);
        body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms();
        yield return new WaitForSecondsRealtime(.4f); yield return null;
        if (!instruments.MapAvailable || Vector2.Distance(instruments.MapWorldPosition, new Vector2(24f, 620f)) > 1f ||
            Vector2.Distance(instruments.MapHeading, Vector2.up) > .03f ||
            !instruments.WorldToInstrumentMap(roadPoint, out Vector2 roadNorth) ||
            Vector2.Distance(roadNorth, new Vector2(489.4f, 260.5f)) > 1.5f)
        { Finish(false, "map position, heading or north-facing projection incorrect"); yield break; }
        Color32[] mapNorth = atlas.GetPixels32();
        if (!MapRoadNear(mapNorth, roadNorth))
        { Finish(false, "actual north-facing road surface not shown on map"); yield break; }
        int mapRevision = instruments.MapRevision;
        body.position = new Vector3(44f, .8f, 620f);
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms();
        yield return new WaitForSecondsRealtime(.4f); yield return null;
        if (instruments.MapRevision <= mapRevision || Mathf.Abs(car.SpeedKmh - 108f) > .2f || Mathf.Abs(car.EngineRpm - 6000f) > 1f ||
            !instruments.WorldToInstrumentMap(roadPoint, out Vector2 roadMoved) ||
            Vector2.Distance(roadMoved, new Vector2(476.4f, 260.5f)) > 1.5f)
        { Finish(false, "map failed to track translation at constant telemetry"); yield break; }
        Color32[] mapMoved = atlas.GetPixels32();
        if (MapChanges(mapNorth, mapMoved) < 12 || !MapRoadNear(mapMoved, roadMoved))
        { Finish(false, "map road did not move with vehicle translation"); yield break; }
        mapRevision = instruments.MapRevision;
        body.rotation = Quaternion.Euler(0f, 90f, 0f);
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms();
        yield return new WaitForSecondsRealtime(.4f); yield return null;
        if (instruments.MapRevision <= mapRevision || Vector2.Distance(instruments.MapHeading, Vector2.right) > .03f ||
            !instruments.WorldToInstrumentMap(roadPoint, out Vector2 roadEast) ||
            Vector2.Distance(roadEast, new Vector2(485.5f, 308.6f)) > 1.5f)
        { Finish(false, "map failed to follow vehicle rotation"); yield break; }
        Color32[] mapEast = atlas.GetPixels32();
        if (MapChanges(mapMoved, mapEast) < 12 || !MapRoadNear(mapEast, roadEast))
        { Finish(false, "real road did not rotate on the map"); yield break; }
        body.position = beforeMapPosition; body.rotation = beforeMapRotation;
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms();
        yield return new WaitForSecondsRealtime(.4f); yield return null;
        rpmAtlas = atlas.GetPixels32();
        Debug.Log("G82 MAP PASS: actual road surface follows position and heading with unchanged telemetry");

        var gearField = typeof(PrototypeCarController).GetField("displayGear", Private);
        var reverseField = typeof(PrototypeCarController).GetField("displayReverse", Private);
        if (gearField == null || reverseField == null) { Finish(false, "gear telemetry missing"); yield break; }
        reverseField.SetValue(car, false); gearField.SetValue(car, 0);
        yield return new WaitForSecondsRealtime(.2f); yield return null;
        Color32[] neutralAtlas = atlas.GetPixels32();
        Color32[] neutralImage = SavePreview(view, "108kmh-neutral.png");
        yield return new WaitForSecondsRealtime(.1f); yield return null;
        Color32[] neutralAgain = SavePreview(view, "108kmh-neutral-baseline.png");
        if (car.GearLabel != "N" || AtlasChanges(rpmAtlas, neutralAtlas) < 12)
        { Finish(false, "neutral gear was not rendered"); yield break; }
        reverseField.SetValue(car, true); gearField.SetValue(car, 1);
        yield return new WaitForSecondsRealtime(.2f); yield return null;
        Color32[] reverseAtlas = atlas.GetPixels32();
        Color32[] reverseImage = SavePreview(view, "108kmh-reverse.png");
        if (car.GearLabel != "R" || AtlasChanges(neutralAtlas, reverseAtlas) < 12)
        { Finish(false, "reverse gear was not rendered"); yield break; }
        var screenMesh = screen.GetComponent<MeshFilter>().sharedMesh;
        if (screenMesh == null || screenMesh.vertices.Length != 4)
        { Finish(false, "instrument screen projection unavailable"); yield break; }
        Rect gearRect = ProjectGearRect(view, screen, screenMesh.vertices);
        int noise = RegionChanges(neutralImage, neutralAgain, gearRect);
        int visibleGearChanges = RegionChanges(neutralAgain, reverseImage, gearRect);
        Debug.Log("G82 GEAR VIEW bounds=" + gearRect + " baseline=" + noise + " N/R changes=" + visibleGearChanges);
        if (gearRect.width < 2f || gearRect.height < 2f || visibleGearChanges < Mathf.Max(3, noise * 2))
        { Finish(false, "gear text was updated but is not visibly distinguishable in the real cockpit"); yield break; }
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

    private static int AtlasChanges(Color32[] a, Color32[] b)
    {
        if (a.Length != b.Length) return 0;
        int count = 0;
        for (int i = 0; i < a.Length; i++) if (Different(a[i], b[i])) count++;
        return count;
    }

    private static int MapChanges(Color32[] a, Color32[] b)
    {
        if (a.Length != 1024 * 512 || b.Length != a.Length) return 0;
        int count = 0;
        for (int y = 150; y < 380; ++y)
            for (int x = 390; x < 620; ++x)
            {
                int i = (511 - y) * 1024 + x;
                if (Different(a[i], b[i])) ++count;
            }
        return count;
    }

    private static Rect ProjectGearRect(Camera view, Transform screen, Vector3[] vertices)
    {
        // The four screen corners use UV (0,0), (0,1), (1,1), (1,0).
        // Barycentric interpolation reproduces the actual two-triangle mesh.
        Vector2[] corners = { new Vector2(735f,432f), new Vector2(757f,432f),
                              new Vector2(735f,465f), new Vector2(757f,465f) };
        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        // SavePreview renders into a 1280x720 target. Batch mode's current
        // screen aspect may be 1:1, so use the render target's aspect while
        // projecting and then restore automatic camera aspect.
        view.aspect = 1280f / 720f;
        try
        {
            foreach (Vector2 point in corners)
            {
                float u = point.x / 1024f, v = 1f - point.y / 512f;
                Vector3 local = u <= v ? vertices[0] * (1f-v) + vertices[1] * (v-u) + vertices[2] * u :
                    vertices[0] * (1f-u) + vertices[2] * v + vertices[3] * (u-v);
                Vector3 projected = view.WorldToViewportPoint(screen.TransformPoint(local));
                if (projected.z <= 0f) return new Rect();
                minX = Mathf.Min(minX, projected.x * 1280f); maxX = Mathf.Max(maxX, projected.x * 1280f);
                minY = Mathf.Min(minY, projected.y * 720f); maxY = Mathf.Max(maxY, projected.y * 720f);
            }
        }
        finally { view.ResetAspect(); }
        return Rect.MinMaxRect(Mathf.Clamp(minX - 3f, 0f, 1279f), Mathf.Clamp(minY - 3f, 0f, 719f),
            Mathf.Clamp(maxX + 3f, 0f, 1280f), Mathf.Clamp(maxY + 3f, 0f, 720f));
    }

    private static int RegionChanges(Color32[] a, Color32[] b, Rect rect)
    {
        if (a.Length != 1280 * 720 || b.Length != a.Length) return 0;
        int count = 0;
        for (int y = Mathf.Max(0, Mathf.FloorToInt(rect.yMin)); y < Mathf.Min(720, Mathf.CeilToInt(rect.yMax)); y++)
            for (int x = Mathf.Max(0, Mathf.FloorToInt(rect.xMin)); x < Mathf.Min(1280, Mathf.CeilToInt(rect.xMax)); x++)
                if (Different(a[y * 1280 + x], b[y * 1280 + x])) count++;
        return count;
    }

    private static bool MapRoadNear(Color32[] pixels, Vector2 point)
    {
        if (pixels.Length != 1024 * 512) return false;
        int cx = Mathf.RoundToInt(point.x), cy = Mathf.RoundToInt(point.y);
        for (int y = cy - 2; y <= cy + 2; y++) for (int x = cx - 2; x <= cx + 2; x++)
        {
            if (x < 390 || x >= 620 || y < 150 || y >= 380) continue;
            Color32 color = pixels[(511 - y) * 1024 + x];
            if (Mathf.Abs(color.r - 19) < 5 && Mathf.Abs(color.g - 27) < 5 && Mathf.Abs(color.b - 33) < 5) return true;
        }
        return false;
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
        string folder = Path.GetFullPath("Projektmaterial/Vorschauen/G82KartenCockpitTest");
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
        NeonG82CockpitInstrumentsValidation.Restore();
        Debug.Log("NEON G82 COCKPIT INSTRUMENTS VALIDATION " + (success ? "PASS: " : "FAIL: ") + detail);
        EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
