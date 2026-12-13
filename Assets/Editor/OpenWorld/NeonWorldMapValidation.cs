#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Batch mode, no -quit: -executeMethod NeonWorldMapValidation.Run
// Headless integration checks; no simulated keyboard, mouse or rendering.
[InitializeOnLoad]
public static class NeonWorldMapValidation
{
    private const string Running = "NeonWorldMapValidation.Running";
    static NeonWorldMapValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            foreach (Type type in typeof(NeonWorldMapValidation).Assembly.GetTypes())
            {
                if (type == typeof(NeonWorldMapValidation) || !Attribute.IsDefined(type, typeof(InitializeOnLoadAttribute))) continue;
                foreach (string name in new[] { "Flag", "Running", "RunningKey" })
                {
                    FieldInfo field = type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (field != null && field.IsLiteral && field.FieldType == typeof(string) &&
                        SessionState.GetBool((string)field.GetRawConstantValue(), false))
                        throw new InvalidOperationException("Another validation is pending: " + type.Name);
                }
            }
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("An open scene has unsaved changes");
            foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
            {
                string normalized = path.Replace('\\', '/');
                if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
                string source = File.ReadAllText(path);
                if (!Regex.IsMatch(source, @"\bPlayerPrefs\s*\.")) continue;
                if (source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") && !source.Contains("UnityEngine.PlayerPrefs")) continue;
                throw new InvalidOperationException("Unisolated runtime PlayerPrefs use: " + path);
            }
            NeonEditorTestPlayerPrefs.ClearMemory();
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            SessionState.SetBool(Running, true);
            EditorApplication.isPlaying = true;
        }
        catch (Exception e)
        {
            SessionState.SetBool(Running, false);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
            NeonEditorTestPlayerPrefs.ClearMemory();
            Debug.LogError("MAP VALIDATION NOT RUN: " + e.Message);
            EditorApplication.Exit(1);
        }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Running, false))
        {
            SessionState.SetBool(Running, false);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
            NeonEditorTestPlayerPrefs.ClearMemory();
        }
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
            new GameObject("Map validation (temporary)").AddComponent<NeonWorldMapValidationRunner>();
    }
}

public sealed class NeonWorldMapValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        try
        {
            var map = FindFirstObjectByType<NeonWorldMap>();
            var car = FindFirstObjectByType<PrototypeCarController>();
            Check(map != null, "map component not installed; active scene=" + SceneManager.GetActiveScene().path);
            Check(map.isActiveAndEnabled, "map component disabled; check the preceding initialization warning");
            Check(car != null, "driving controller not found");
            Check(car.isActiveAndEnabled, "driving controller disabled; inspect villa/on-foot state");
            Check(NeonWorldMapGeometry.TryCreate(out var geometry, out string reason), "map geometry unavailable: " + reason);
            // Compare map geometry with existing physical road colliders in the
            // initially loaded chunks, including the original reserved road,
            // city grid, side street, residential connector, bypass and arc.
            var points = new[] {
                new Vector2(0f, 0f), new Vector2(0f, 80f), new Vector2(100f, 50f),
                new Vector2(50f, 100f), new Vector2(250f, 350f), new Vector2(375f, 350f),
                new Vector2(50f, 155f), new Vector2(1146.45f, 1146.45f),
                new Vector2(50f, 0f), new Vector2(400f, 350f)
            };
            foreach (Vector2 point in points)
            {
                bool predicted = Contains(geometry, point), actual = HasRoadCollider(point);
                Check(predicted == actual, "road geometry disagrees with scene collider at " + point + " predicted=" + predicted + " actual=" + actual);
            }
            Rect viewport = new Rect(90f, 80f, 900f, 450f);
            Vector2 center = new Vector2(1234f, -567f), world = new Vector2(-200f, 400f);
            var type = typeof(NeonWorldMap);
            var toScreen = type.GetMethod("WorldToScreen", Private);
            var toWorld = type.GetMethod("ScreenToWorld", Private);
            var open = type.GetMethod("OpenMap", Private); var close = type.GetMethod("CloseMap", Private);
            Check(toScreen != null && toWorld != null && open != null && close != null, "map methods unavailable");
            Vector2 screen = (Vector2)toScreen.Invoke(null, new object[] { world, viewport, center, 3000f });
            Vector2 back = (Vector2)toWorld.Invoke(null, new object[] { screen, viewport, center, 3000f });
            Check(Vector2.Distance(world, back) < .01f, "world/screen coordinate round trip failed");
            Check(((Vector2)toScreen.Invoke(null, new object[] { center + Vector2.up * 100f, viewport, center, 3000f })).y < viewport.center.y,
                "north should point up");
            map.SetWaypoint(new Vector2(150f, -75f));
            Check(map.HasWaypoint && Vector2.Distance(map.Waypoint, new Vector2(150f, -75f)) < .001f, "waypoint not set");
            float oldScale = Time.timeScale; bool oldCar = car.enabled;
            var throttle = typeof(PrototypeCarController).GetField("throttle", Private);
            var steering = typeof(PrototypeCarController).GetField("steering", Private);
            var driveInput = typeof(PrototypeCarController).GetField("driveInput", Private);
            Check(throttle != null && steering != null && driveInput != null, "cached controls unavailable");
            throttle.SetValue(car, 1f); steering.SetValue(car, .7f); driveInput.SetValue(car, 1f);
            foreach (var w in car.wheels) if (w?.collider != null) w.collider.motorTorque = 500f;
            var follow = FindFirstObjectByType<PrototypeFollowCamera>();
            Check(follow != null && follow.enabled, "follow camera unavailable");
            // Simulate a camera mouse-look capture; OnDisable must release it
            // before the map snapshots the cursor state it later restores.
            typeof(PrototypeFollowCamera).GetField("mouseLookCaptured", Private).SetValue(follow, true);
            typeof(PrototypeFollowCamera).GetField("previousCursorLock", Private).SetValue(follow, CursorLockMode.None);
            typeof(PrototypeFollowCamera).GetField("previousCursorVisible", Private).SetValue(follow, true);
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            open.Invoke(map, null);
            Check(map.IsOpen && Time.timeScale == 0f && !car.enabled, "opening did not pause simulation and controller");
            Check((float)throttle.GetValue(car) == 0f && (float)steering.GetValue(car) == 0f && (float)driveInput.GetValue(car) == 0f,
                "opening did not neutralize cached input");
            foreach (var w in car.wheels) if (w?.collider != null) Check(w.collider.motorTorque == 0f, "opening left wheel motor torque");
            Check(map.HasWaypoint, "opening erased waypoint");
            var focusRaceway = type.GetMethod("FocusRaceway", Private);
            var mapCenter = type.GetField("center", Private);
            Check(focusRaceway != null && mapCenter != null, "raceway map focus unavailable");
            Vector2 savedTarget = map.Waypoint;
            focusRaceway.Invoke(map, null);
            Vector2 raceway = new Vector2(NeonRidgeEntrance.Center.x, NeonRidgeEntrance.Center.z);
            Check(Vector2.Distance((Vector2)mapCenter.GetValue(map), raceway) < .001f, "raceway focus does not match entrance");
            Check(map.HasWaypoint && Vector2.Distance(map.Waypoint, savedTarget) < .001f, "raceway focus changed waypoint");
            close.Invoke(map, null);
            Check(!map.IsOpen && Mathf.Approximately(Time.timeScale, oldScale) && car.enabled == oldCar, "closing failed to restore simulation/controller");
            Check(Cursor.lockState == CursorLockMode.None && Cursor.visible, "camera mouse-look cursor state not released");
            Check(map.ClosedFrame == Time.frameCount, "same-frame escape priority marker missing");
            Check((float)driveInput.GetValue(car) == 0f, "closing retained cached drive input");
            Check(map.HasWaypoint, "closing erased waypoint");
            map.ClearWaypoint(); Check(!map.HasWaypoint, "waypoint was not removed");
            Debug.Log("MAP VALIDATION PASS: installation, 10 road/collider samples, coordinate roundtrip, raceway focus and preserved waypoint, open/close pause, cleared vehicle input and simulated captured cursor restoration. Headless; keyboard, real mouse/drag ownership, rendering, zoom UX and performance are not verified.");
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogError("MAP VALIDATION FAIL: " + e); EditorApplication.Exit(1); }
    }

    private static bool Contains(NeonWorldMapGeometry geometry, Vector2 p)
    {
        foreach (Rect r in geometry.Rectangles) if (r.Contains(p)) return true;
        for (int i = 0; i + 2 < geometry.Triangles.Count; i += 3)
            if (InTriangle(p, geometry.Triangles[i], geometry.Triangles[i + 1], geometry.Triangles[i + 2])) return true;
        return false;
    }
    private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float x = Cross(b - a, p - a), y = Cross(c - b, p - b), z = Cross(a - c, p - c);
        return (x >= 0f && y >= 0f && z >= 0f) || (x <= 0f && y <= 0f && z <= 0f);
    }
    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    private static bool HasRoadCollider(Vector2 p)
    {
        foreach (RaycastHit hit in Physics.RaycastAll(new Vector3(p.x, 20f, p.y), Vector3.down, 40f))
        {
            string n = hit.collider.name;
            if ((n.StartsWith("Roads ", StringComparison.Ordinal) || n == "Original workshop road" || n == "Garage driveway") &&
                Mathf.Abs(hit.point.y - NeonOpenWorldRoads.RoadHeight) < .15f) return true;
        }
        return false;
    }
}
#endif
