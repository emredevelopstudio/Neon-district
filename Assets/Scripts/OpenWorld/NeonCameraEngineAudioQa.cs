using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in Windows test: compare the actual engine output from all camera angles.
[DefaultExecutionOrder(32090)]
public sealed class NeonCameraEngineAudioQa : MonoBehaviour
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    string output;
    PrototypeCarController car;
    PrototypeFollowCamera follow;
    int view = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor || SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity" ||
            Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-camera-engine-qa") < 0) return;
        new GameObject("Camera engine audio QA").AddComponent<NeonCameraEngineAudioQa>();
    }

    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    static FieldInfo Field(Type type, string name) => type.GetField(name, Hidden) ?? throw new InvalidOperationException("Missing " + type.Name + "." + name);

    IEnumerator Start()
    {
        var test = Run();
        while (true)
        {
            bool more = false; Exception error = null;
            try { more = test.MoveNext(); } catch (Exception e) { error = e; }
            if (error != null)
            {
                Debug.LogError("CAMERA ENGINE AUDIO FAIL " + error);
                if (!string.IsNullOrEmpty(output)) File.WriteAllText(Path.Combine(output, "FAILED.txt"), error.ToString());
                Application.Quit(1); yield break;
            }
            if (!more) yield break;
            yield return test.Current;
        }
    }

    void LateUpdate()
    {
        if (view < 0 || car == null || follow == null || Camera.main == null) return;
        var cameraTransform = Camera.main.transform;
        if (view == 0)
        {
            cameraTransform.position = car.transform.TransformPoint(0f, 1f, 5.5f);
            cameraTransform.rotation = car.transform.rotation * Quaternion.Euler(0f, 180f, 0f);
        }
        else if (view == 1)
        {
            cameraTransform.position = car.transform.TransformPoint(0f, 1f, -5.5f);
            cameraTransform.rotation = car.transform.rotation;
        }
        else
        {
            cameraTransform.position = car.transform.TransformPoint(-.36f, .38f, -.05f);
            cameraTransform.rotation = car.transform.rotation;
        }
        Field(typeof(PrototypeFollowCamera), "firstPerson").SetValue(follow, view == 2);
    }

    IEnumerator Run()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-neon-camera-engine-output");
        output = Path.GetFullPath(index >= 0 && index + 1 < args.Length ? args[index + 1] : "CameraEngineAudioQA");
        Directory.CreateDirectory(output);
        Application.runInBackground = true;
        for (int i = 0; i < 60; i++) yield return null;
        Require(NeonSaveSystem.IsDiagnosticRun, "Save isolation absent");
        car = FindFirstObjectByType<PrototypeCarController>();
        follow = FindFirstObjectByType<PrototypeFollowCamera>();
        Require(car != null && follow != null && Camera.main != null, "Car or camera missing");
        var selection = car.GetComponent<VillaVehicleSelection>();
        var apply = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden);
        Require(selection != null && apply != null, "Vehicle selection missing");
        typeof(NeonGameSettings).GetProperty("MasterVolume").GetSetMethod(true).Invoke(null, new object[] { 1f });
        typeof(NeonGameSettings).GetProperty("EngineVolume").GetSetMethod(true).Invoke(null, new object[] { 1f });
        NeonAudioOutput.Configure(1f, false);
        var driving = car.GetComponent<NeonDrivingSound>(); if (driving != null) driving.enabled = false;
        var body = car.GetComponent<Rigidbody>(); body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.isKinematic = true;
        string[] ids = { "audi_r8_v10_gt", "bmw_m8_f92", "bmw_m5_f90", "nissan_skyline_rb26" };
        string[] shortNames = { "r8", "m8", "m5", "skyline" };
        string[] views = { "front", "rear", "inside" };
        for (int n = 0; n < ids.Length; n++)
        {
            car.enabled = true;
            Require((bool)apply.Invoke(selection, new object[] { ids[n], false }), "Vehicle selection failed " + ids[n]);
            car.EngineRunning = true; car.enabled = false;
            Field(typeof(PrototypeCarController), "engineRpm").SetValue(car, 3500f);
            Field(typeof(PrototypeCarController), "throttle").SetValue(car, .6f);
            Type adapterType = n == 0 ? typeof(AudiR8V10FmodEngine) : n == 3 ? typeof(SkylineRB26FmodEngine) : typeof(M8S63FmodEngine);
            var adapter = car.GetComponent(adapterType);
            Require(adapter != null, "Engine adapter missing " + ids[n]);
            var ready = adapterType.GetProperty("PlaybackReady");
            float deadline = Time.realtimeSinceStartup + 30f;
            while (!(bool)ready.GetValue(adapter) && Time.realtimeSinceStartup < deadline) yield return null;
            Require((bool)ready.GetValue(adapter), "Engine did not start " + ids[n]);
            // Isolate the engine when measuring; the original turbo and other
            // effects retain their normal spatial behaviour in regular play.
            object effects = Field(adapterType, "effects").GetValue(adapter);
            if (effects != null) effects.GetType().GetMethod("SetPaused", Hidden | BindingFlags.Public).Invoke(effects, new object[] { true });
            float expectedVolume = -1f;
            for (view = 0; view < views.Length; view++)
            {
                yield return new WaitForSecondsRealtime(1.3f);
                var outside = (FMOD.Studio.EventInstance)Field(adapterType, "outside").GetValue(adapter);
                var inside = (FMOD.Studio.EventInstance)Field(adapterType, "inside").GetValue(adapter);
                Require(outside.getVolume(out float volume) == FMOD.RESULT.OK, "Cannot read exterior engine volume");
                Require(inside.getVolume(out float insideVolume) == FMOD.RESULT.OK, "Cannot read interior engine volume");
                if (expectedVolume < 0f) expectedVolume = volume;
                Require(volume > 0f && Mathf.Abs(volume - expectedVolume) < .0001f && insideVolume == 0f, "View changed engine gain " + ids[n] + " " + views[view]);
                Require(outside.get3DAttributes(out FMOD.ATTRIBUTES_3D attributes) == FMOD.RESULT.OK, "Cannot read engine position");
                Vector3 expected = Camera.main.transform.TransformPoint(0f, -.55f, -1.05f);
                Require(Vector3.Distance(expected, new Vector3(attributes.position.x, attributes.position.y, attributes.position.z)) < .02f, "View changed engine position " + ids[n]);
                string key = shortNames[n] + "-" + views[view];
                Debug.Log("CAMERA ENGINE AUDIO " + key + " volume=" + volume);
                File.WriteAllText(Path.Combine(output, key + ".ready"), DateTime.UtcNow.ToString("O"));
                yield return new WaitForSecondsRealtime(4.5f);
            }
            view = -1; car.EngineRunning = false; yield return null; yield return null;
            Require(!(bool)ready.GetValue(adapter), "Engine did not stop " + ids[n]);
        }
        File.WriteAllText(Path.Combine(output, "PASS.txt"), "All five vehicles passed engine gain, camera-relative position and start/stop checks. Loopback audio requires separate analysis.");
        Debug.Log("CAMERA ENGINE AUDIO PASS: five vehicles, three views, start/stop");
        Application.Quit(0);
    }
}
