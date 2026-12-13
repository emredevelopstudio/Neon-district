using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

// Opt-in shipping-player check; existing -neon-* diagnostic protection owns saves.
public sealed class NeonF82GraphicsWindowsQa : MonoBehaviour
{
    const string Flag = "-neon-f82-graphics-qa";
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    string output;
    float deadline;
    bool done;
    readonly StringBuilder result = new StringBuilder();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor) return;
        string[] args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, Flag);
        if (at < 0 || at + 1 >= args.Length) return;
        var check = new GameObject("Opt-in F82 Windows graphics check").AddComponent<NeonF82GraphicsWindowsQa>();
        check.output = Path.GetFullPath(args[at + 1]);
    }
    void Update()
    {
        if (!done && deadline > 0 && Time.realtimeSinceStartup > deadline)
            Finish(false, "Native F82 validation exceeded its deadline");
    }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output); deadline = Time.realtimeSinceStartup + 180;
        Application.runInBackground = true;
        var work = new Stack<IEnumerator>(); work.Push(Check());
        while (work.Count > 0 && !done)
        {
            object current;
            try
            {
                if (!work.Peek().MoveNext()) { work.Pop(); continue; }
                current = work.Peek().Current;
                if (current is IEnumerator child) { work.Push(child); continue; }
            }
            catch (Exception error) { Finish(false, error.ToString()); yield break; }
            yield return current;
        }
        if (!done) Finish(true, "Native F82 graphics resources, shader and visual rig verified");
    }
    IEnumerator Check()
    {
        Require(NeonSaveSystem.IsDiagnosticRun && NeonAudioOutput.TestMuted, "Save/audio protection missing");
        for (int i = 0; i < 6; i++) yield return null;
        var car = FindAnyObjectByType<PrototypeCarController>(); Require(car != null, "Chassis missing");
        var selection = car.GetComponent<VillaVehicleSelection>();
        var select = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden);
        Require(selection != null && select != null && (bool)select.Invoke(selection, new object[] { "bmw_m4_f82", false }), "F82 selection failed");
        var model = car.transform.Find("Selected car - bmw_m4_f82"); Require(model != null, "Selected F82 missing");
        var lod = model.GetComponent<NeonF82GraphicsLod>(); Require(lod != null && lod.Ready, "Upgraded F82 LOD binding failed");
        long[] counts = { 1052982, 549296, 346901 };
        for (int i = 0; i < counts.Length; i++)
        {
            Require(lod.TriangleCount(i) == counts[i] && lod.ForceForValidation(i) && lod.ActiveLevel == i, "Incorrect packed LOD " + i);
            result.AppendLine("LOD" + i + "=" + lod.TriangleCount(i));
        }
        lod.ForceForValidation(0);
        Require(model.GetComponent<F82VorsteinerVisuals>() != null && Find(model, "F82 steering wheel pivot") != null, "Steering visuals missing");
        for (int i = 1; i <= 4; i++) Require(model.Find("F82 steering pivot " + i) != null, "Wheel binding missing " + i);
        var raw = Resources.Load<GameObject>(NeonF82GraphicsLod.Resource); Require(raw != null, "Packed source prefab missing");
        bool paint = false;
        foreach (var renderer in raw.GetComponentsInChildren<MeshRenderer>(true)) foreach (var material in renderer.sharedMaterials)
        {
            Require(material != null && material.shader != null && material.shader.isSupported && material.shader.name != "Hidden/InternalErrorShader", "Unsupported packed F82 shader");
            if (material.name == "Carpaint")
            {
                paint = material.HasProperty("clearcoatFactor") && material.GetFloat("clearcoatFactor") > .8f;
                result.AppendLine("PaintShader=" + material.shader.name);
            }
        }
        Require(paint, "Packed clearcoat material missing");
        yield return null; yield return null;
        Require(model.GetComponent<F82DashboardVisuals>()?.Ready == true, "Dashboard not connected");
        result.AppendLine("BuildGUID=" + Application.buildGUID);
        result.AppendLine("API=" + SystemInfo.graphicsDeviceType + "; GPU=" + SystemInfo.graphicsDeviceName);
        result.AppendLine("Bindings=" + lod.SwappableMeshCount + "; FourWheels=True; Steering=True; Dashboard=True; SaveProtected=True");
        var body = car.GetComponent<Rigidbody>(); Require(body != null, "Body missing");
        body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true;
        Vector3 position = new Vector3(3.5f, NeonOpenWorldRoads.RoadHeight + .82f, 1220);
        body.position = position; body.rotation = Quaternion.identity;
        car.transform.SetPositionAndRotation(position, Quaternion.identity); Physics.SyncTransforms();
        var follow = FindAnyObjectByType<PrototypeFollowCamera>(); Require(follow != null, "Camera missing");
        follow.enabled = false; var camera = follow.GetComponent<Camera>(); Require(camera != null, "Camera missing"); camera.enabled = true;
        var streamer = FindAnyObjectByType<NeonWorldStreamer>(); Require(streamer != null, "Streamer missing"); streamer.player = car.transform;
        float roadDeadline = Time.realtimeSinceStartup + 90;
        while (!NeonWorldMap.NeighborhoodReady(streamer, position, 80) && Time.realtimeSinceStartup < roadDeadline) yield return null;
        Require(NeonWorldMap.NeighborhoodReady(streamer, position, 80), "Capture road not ready");
        var city = FindAnyObjectByType<NeonCityLighting>(); Require(city != null, "Day lighting missing"); city.SetNight(false);
        Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
        Vector3 eye = car.transform.TransformPoint(new Vector3(-3, 1.35f, 4.7f));
        camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(car.transform.TransformPoint(new Vector3(0, .05f, 0)) - eye)); camera.fieldOfView = 45;
        for (int i = 0; i < 3; i++) yield return null;
        yield return new WaitForEndOfFrame();
        var screenshot = ScreenCapture.CaptureScreenshotAsTexture(); Require(screenshot != null, "Native screenshot missing");
        File.WriteAllBytes(Path.Combine(output, "f82-windows.png"), screenshot.EncodeToPNG()); Destroy(screenshot);
    }
    static Transform Find(Transform model, string name)
    { foreach (Transform part in model.GetComponentsInChildren<Transform>(true)) if (part.name == name) return part; return null; }
    static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    void Finish(bool success, string detail)
    {
        if (done) return; done = true;
        File.WriteAllText(Path.Combine(output, "result.txt"), result + "\n" + (success ? "PASS " : "FAIL ") + detail + "\n");
        if (success) Debug.Log("F82 GRAPHICS NATIVE PASS " + detail); else Debug.LogError("F82 GRAPHICS NATIVE FAIL " + detail);
        Application.Quit(success ? 0 : 1);
    }
}
