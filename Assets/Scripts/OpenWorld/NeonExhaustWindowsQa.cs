using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

// Opt-in, save-protected captures from the real Windows player. This is a
// controlled static presentation test, not a manual driving or audio test.
public sealed class NeonExhaustWindowsQa : MonoBehaviour
{
    const string Flag = "-neon-exhaust-vfx-qa";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    string output;
    Camera qaCamera;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor) return;
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, Flag);
        if (i < 0 || i + 1 >= args.Length) return;
        new GameObject("Exhaust Windows QA").AddComponent<NeonExhaustWindowsQa>().output = args[i + 1];
    }
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    static void Set(object obj, string field, object value) { var f = obj.GetType().GetField(field, Private); Require(f != null, "missing field " + field); f.SetValue(obj, value); }
    static object Invoke(object obj, string method, params object[] args) { var m = obj.GetType().GetMethod(method, Private); Require(m != null, "missing method " + method); return m.Invoke(obj, args); }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);
        Application.runInBackground = true;
        var run = Capture();
        while (true)
        {
            bool more; object next = null; Exception error = null;
            try { more = run.MoveNext(); if (more) next = run.Current; }
            catch (Exception e) { more = false; error = e; }
            if (error != null) { File.WriteAllText(Path.Combine(output, "result.txt"), "FAIL " + error); Debug.LogException(error); Application.Quit(1); yield break; }
            if (!more) { File.WriteAllText(Path.Combine(output, "result.txt"), "PASS: controlled player presentation; no manual driving, hearing or measured exhaust geometry test."); Application.Quit(0); yield break; }
            yield return next;
        }
    }
    IEnumerator Capture()
    {
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        for (int i = 0; i < 40; i++) yield return null;
        Require(NeonSaveSystem.IsDiagnosticRun, "save isolation unavailable");
        var car = FindFirstObjectByType<PrototypeCarController>(); Require(car != null, "vehicle missing");
        var body = car.GetComponent<Rigidbody>(); var nitro = car.GetComponent<VehicleNitro>();
        var pops = car.GetComponent<M4ExhaustBubbles>(); var selection = car.GetComponent<VillaVehicleSelection>();
        var follow = FindFirstObjectByType<PrototypeFollowCamera>(); var city = FindFirstObjectByType<NeonCityLighting>();
        Require(body != null && nitro != null && pops != null && selection != null && follow != null && city != null, "required systems missing");
        var camera = follow.GetComponent<Camera>(); Require(camera != null, "camera missing"); qaCamera = camera;
        var pause = FindFirstObjectByType<NeonPauseMenu>(); if (pause != null && NeonPauseMenu.IsPaused) Invoke(pause, "Resume");
        Vector3 location = new Vector3(0f, .8f, 25f);
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = location; body.rotation = Quaternion.identity; Physics.SyncTransforms();
        // Let streaming run without requiring the hidden window to present frames.
        for (int i = 0; i < 90; i++) yield return null;
        body.isKinematic = true; car.enabled = false; nitro.enabled = false; pops.enabled = false;
        follow.enabled = false; camera.enabled = true; camera.targetTexture = null; camera.fieldOfView = 35f;
        var hud = car.GetComponent<PrototypeDrivingHUD>(); if (hud != null) hud.enabled = false;
        var ids = new List<string>(GarageVehicleCollection.StandardFleetIds); ids.Remove("bmw_m4_f82"); ids.Insert(0, "bmw_m4_f82");
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-exhaust-new-cars") >= 0)
            ids = new List<string> { "porsche_911_gt3_rs_992", "nissan_gtr_r35_nismo", "toyota_supra_a80", "nissan_skyline_rb26" };
        var apply = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private); Require(apply != null, "selector missing");
        foreach (string id in ids)
        {
            Require((bool)apply.Invoke(selection, new object[] { id, false }), "selection failed: " + id);
            yield return null; yield return null;
            car.EngineRunning = true; Set(car, "manualTransmission", true); Set(car, "displayGear", 1); Set(car, "displayReverse", false);
            Set(car, "braking", false); Set(car, "handbraking", false); Set(car, "engineRpm", car.MaxEngineRpm * .8f); Set(car, "throttle", 1f);
            Set(nitro, "charge", 1f); Set(nitro, "mustRelease", false);
            city.SetNight(false); Position(camera, car.transform, true);
            Invoke(nitro, "UpdateBoost", true, .01f); Invoke(nitro, "UpdateExhaustSparks");
            yield return new WaitForSecondsRealtime(.25f); yield return null; Save(id + "-tag-nitro.png");
            Invoke(nitro, "UpdateBoost", false, .01f); Invoke(nitro, "UpdateExhaustSparks");
            var jets = (ParticleSystem[])typeof(VehicleNitro).GetField("exhaustSparks", Private).GetValue(nitro);
            foreach (var jet in jets) jet.Clear();
            Invoke(pops, "DestroyFlames"); yield return null;
            Set(pops, "flameVehicleId", id); Set(pops, "lastRelease", -10f);
            ParticleSystem[] flames = null;
            for (int attempt = 0; attempt < 15 && flames == null; attempt++)
            {
                Set(car, "engineRpm", car.MaxEngineRpm * .8f); Set(car, "throttle", 1f); Invoke(pops, "Update");
                Set(car, "throttle", 0f); Invoke(pops, "Update"); Set(pops, "lastRelease", -10f);
                flames = (ParticleSystem[])typeof(M4ExhaustBubbles).GetField("flames", Private).GetValue(pops);
            }
            Require(flames != null && flames.Length == jets.Length, "flame trigger/outlet count " + id);
            foreach (var flame in flames) flame.Simulate(.07f, false, false, false);
            yield return null; Save(id + "-tag-flamme.png");
            if (ids.Count == 4)
            {
                Position(camera, car.transform, false); yield return null; Save(id + "-tag-heck.png");
                Position(camera, car.transform, true);
            }
            if (id == "bmw_m4_f82")
            {
                Position(camera, car.transform, false); yield return null; Save(id + "-tag-heck.png");
                follow.SetVehicleCockpit(id); camera.fieldOfView = 65f;
                camera.transform.SetPositionAndRotation(car.transform.TransformPoint(follow.DriverEyeLocal), car.transform.rotation * Quaternion.Euler(3f, 0f, 0f));
                yield return null; Save(id + "-cockpit.png"); camera.fieldOfView = 35f;
            }
            city.SetNight(true); Position(camera, car.transform, true);
            foreach (var flame in flames) flame.Clear(); Invoke(pops, "EmitFlame");
            foreach (var flame in flames) flame.Simulate(.07f, false, false, false);
            yield return null; Save(id + "-nacht-flamme.png");
            foreach (var flame in flames) flame.Clear(); Set(car, "throttle", 1f);
            Invoke(nitro, "UpdateBoost", true, .01f); Invoke(nitro, "UpdateExhaustSparks");
            yield return new WaitForSecondsRealtime(.2f); yield return null; Save(id + "-nacht-nitro.png");
            Invoke(nitro, "UpdateBoost", false, .01f); Invoke(nitro, "UpdateExhaustSparks");
        }
        // Three additional visible copies exercise twelve extra nitro emitters.
        // This is a presentation benchmark, not a traffic or driving benchmark.
        Require((bool)apply.Invoke(selection, new object[] { "bmw_m4_f82", false }), "FPS vehicle selection failed");
        yield return null; yield return null;
        Set(car, "throttle", 1f); Set(nitro, "charge", 1f); Set(nitro, "mustRelease", false);
        Invoke(nitro, "UpdateBoost", true, .01f); Invoke(nitro, "UpdateExhaustSparks");
        var original = car.transform.Find("Selected car - bmw_m4_f82"); Require(original != null, "FPS visual missing");
        var activeJets = (ParticleSystem[])typeof(VehicleNitro).GetField("exhaustSparks", Private).GetValue(nitro);
        var copies = new List<GameObject>();
        for (int i = 0; i < 3; i++)
        {
            var copy = Instantiate(original.gameObject); copies.Add(copy);
            foreach (var script in copy.GetComponentsInChildren<MonoBehaviour>(true)) script.enabled = false;
            copy.transform.position = original.position + new Vector3((i - 1) * 4.6f + 2.3f, 0f, 2f);
            foreach (var jet in activeJets)
            {
                var cloned = Instantiate(jet.gameObject, copy.transform, false);
                cloned.transform.localPosition = jet.transform.localPosition;
                cloned.transform.localRotation = jet.transform.localRotation;
                cloned.GetComponent<ParticleSystem>().Play();
            }
        }
        Position(camera, car.transform, false); camera.fieldOfView = 60f;
        camera.transform.position = car.transform.TransformPoint(new Vector3(0f, 4f, -17f));
        camera.transform.rotation = Quaternion.LookRotation(car.transform.position - camera.transform.position, Vector3.up);
        city.SetNight(false);
        for (int i = 0; i < 30; i++) yield return null;
        var times = new List<float>();
        for (int i = 0; i < 180; i++) { yield return null; times.Add(Time.unscaledDeltaTime); }
        Save("fps-vier-fahrzeuge.png");
        times.Sort(); float total = 0f; foreach (float t in times) total += t;
        float average = total > 0f ? times.Count / total : 0f;
        File.WriteAllText(Path.Combine(output, "fps.txt"), "Hidden-window frame-loop diagnostic, not representative GPU FPS; four stationary vehicle models, 16 active nitro outlets; " +
            "180 frames; average FPS=" + average.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) +
            "; slowest frame ms=" + (1000f * times[times.Count - 1]).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) +
            "; no driving or traffic load; hardware and graphics settings affect results.");
        foreach (var copy in copies) Destroy(copy);
        Debug.Log("EXHAUST WINDOWS QA: controlled captures complete for " + ids.Count + " vehicles");
    }
    static void Position(Camera camera, Transform car, bool side)
    {
        Vector3 position = car.TransformPoint(side ? new Vector3(3f, .30f, -5.6f) : new Vector3(0f, .16f, -7f));
        camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(car.TransformPoint(new Vector3(0f, -.28f, -2f)) - position, Vector3.up));
    }
    void Save(string name)
    {
        var target = new RenderTexture(1920, 1080, 24);
        var oldTarget = qaCamera.targetTexture; var oldActive = RenderTexture.active;
        var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        try
        {
            qaCamera.targetTexture = target; qaCamera.Render(); RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); image.Apply();
            File.WriteAllBytes(Path.Combine(output, name), image.EncodeToPNG());
        }
        finally { qaCamera.targetTexture = oldTarget; RenderTexture.active = oldActive; Destroy(image); Destroy(target); }
    }
}
