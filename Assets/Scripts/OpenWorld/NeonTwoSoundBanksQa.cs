using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in, save-isolated playback and vehicle-switch check for the supplied banks.
public sealed class NeonTwoSoundBanksQa : MonoBehaviour
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (!Application.isEditor && SceneManager.GetActiveScene().path == "Assets/OpenWorld/NeonDistrictOpenWorld.unity" && Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-two-sounds-qa") >= 0)
            new GameObject("Two sound banks QA").AddComponent<NeonTwoSoundBanksQa>();
    }
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    IEnumerator Start()
    {
        var routine = Run();
        while (true)
        {
            bool next = false; Exception error = null;
            try { next = routine.MoveNext(); } catch (Exception e) { error = e; }
            if (error != null) { Debug.LogError("TWO SOUND BANKS QA FAIL " + error); if (output != null) File.WriteAllText(Path.Combine(output, "FAILED.txt"), error.ToString()); Application.Quit(1); yield break; }
            if (!next) yield break;
            yield return routine.Current;
        }
    }
    IEnumerator Run()
    {
        var args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "-neon-two-sounds-output");
        output = Path.GetFullPath(index >= 0 && index + 1 < args.Length ? args[index + 1] : "TwoSoundBanksQA");
        Directory.CreateDirectory(output); Application.runInBackground = true;
        for (int i = 0; i < 60; i++) yield return null;
        Check(NeonSaveSystem.IsDiagnosticRun, "Save protection unavailable");
        var menu = FindFirstObjectByType<NeonPauseMenu>();
        if (NeonPauseMenu.IsPaused && menu != null) typeof(NeonPauseMenu).GetMethod("Resume", Hidden)?.Invoke(menu, null);
        if (menu != null) menu.enabled = false; // Diagnostic run only: prevent delayed main-menu pause.
        Time.timeScale = 1f; AudioListener.pause = false;
        Debug.Log("TWO SOUND BANKS QA state paused=" + NeonPauseMenu.IsPaused + " scale=" + Time.timeScale);
        var car = FindFirstObjectByType<PrototypeCarController>();
        Check(car != null, "Car unavailable");
        var selection = car.GetComponent<VillaVehicleSelection>();
        var apply = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden);
        Check(selection != null && apply != null, "Vehicle selection unavailable");
        var body = car.GetComponent<Rigidbody>(); body.isKinematic = true;
        var rpm = typeof(PrototypeCarController).GetField("engineRpm", Hidden);
        var throttle = typeof(PrototypeCarController).GetField("throttle", Hidden);
        Check(rpm != null && throttle != null, "Motor telemetry unavailable");
        foreach (var id in new[] { "nissan_gtr_r35_nismo", "porsche_911_gt3_rs_992" })
        {
            car.enabled = true;
            Check((bool)apply.Invoke(selection, new object[] { id, false }), "Cannot select " + id);
            car.EngineRunning = true; car.enabled = false;
            rpm.SetValue(car, 3500f); throttle.SetValue(car, .6f);
            var type = id.StartsWith("nissan") ? typeof(NissanR35FmodEngine) : typeof(PorscheGabeFmodEngine);
            var adapter = car.GetComponent(type); Check(adapter != null, "Adapter missing " + id);
            var ready = type.GetProperty("PlaybackReady"); float deadline = Time.realtimeSinceStartup + 30f;
            while (!(bool)ready.GetValue(adapter) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!(bool)ready.GetValue(adapter))
            {
                foreach (var field in new[] { "initialized", "failed", "ready", "playing", "gamePaused", "loadedVehicleId" })
                {
                    var f = type.GetField(field, Hidden);
                    if (f != null) Debug.Log("TWO SOUND BANKS STATE " + id + " " + field + "=" + f.GetValue(adapter));
                }
                Debug.Log("TWO SOUND BANKS STATE " + id + " selected=" + selection.ActiveVehicleId + " running=" + car.EngineRunning + " pause=" + NeonPauseMenu.IsPaused + " time=" + Time.timeScale + " enabled=" + ((Behaviour)adapter).enabled);
            }
            Check((bool)ready.GetValue(adapter), "Bank did not start " + id);
            var outside = (FMOD.Studio.EventInstance)type.GetField("outside", Hidden).GetValue(adapter);
            var rpmParam = (FMOD.Studio.PARAMETER_DESCRIPTION)type.GetField("outsideRpm", Hidden).GetValue(adapter);
            var throttleParam = (FMOD.Studio.PARAMETER_DESCRIPTION)type.GetField("outsideThrottle", Hidden).GetValue(adapter);
            yield return new WaitForSecondsRealtime(.5f);
            Check(outside.getParameterByID(rpmParam.id, out float actualRpm, out _) == FMOD.RESULT.OK && Mathf.Abs(actualRpm - 3500f) < 10f, "RPM not passed to " + id);
            Check(outside.getParameterByID(throttleParam.id, out float actualThrottle, out _) == FMOD.RESULT.OK && Mathf.Abs(actualThrottle - .6f) < .02f, "Throttle not passed to " + id);
            Debug.Log("TWO SOUND BANKS QA " + id + " rpm=" + actualRpm + " throttle=" + actualThrottle);
            if (id == "nissan_gtr_r35_nismo")
            {
                var model = car.transform.Find("Selected car - " + id);
                var visual = model != null ? model.GetComponent<NissanGtrCiasnyVisuals>() : null;
                var list = visual != null ? typeof(NissanGtrCiasnyVisuals).GetField("poses", Hidden).GetValue(visual) as System.Collections.IList : null;
                Check(list != null && list.Count == 4, "R35 four wheel poses unavailable");
                foreach (NeonWheelVisualPose pose in list)
                {
                    pose.Update();
                    pose.Collider.GetWorldPose(out var physical, out _);
                    Vector3 diff = car.transform.InverseTransformVector(pose.Steering.position - physical);
                    Debug.Log("R35 WHEEL QA measured=" + pose.GeometryMeasured + " axle=" + pose.SpinAxis + " horizontalError=" + new Vector2(diff.x,diff.z).magnitude);
                    Check(pose.GeometryMeasured, "R35 wheel axis not measured from original geometry");
                    Check(new Vector2(diff.x,diff.z).magnitude < .01f, "R35 visual hub misaligned with physical wheel");
                    var rollField = typeof(NeonWheelVisualPose).GetField("rollDegrees", Hidden);
                    Check(rollField != null, "R35 rotation test unavailable");
                    float originalSteer = pose.Collider.steerAngle;
                    foreach (float rotation in new[] { 0f, 90f, 180f, 270f })
                    {
                        rollField.SetValue(pose, rotation);
                        pose.Collider.steerAngle = 20f;
                        pose.Update();
                        Check(NeonWheelSpinGeometry.TryMeasure(pose.Rolling, pose.Steering, out var spinAxis, out var hubCentre, out _), "R35 wheel geometry missing during rotation");
                        Debug.Log("R35 ROTATION QA degrees=" + rotation + " centre=" + hubCentre + " axle=" + spinAxis);
                        Check(hubCentre.magnitude < .04f && Vector3.Angle(spinAxis, pose.SpinAxis) < 3f, "R35 wheel wobbles while turning");
                    }
                    pose.Collider.steerAngle = originalSteer;
                    rollField.SetValue(pose, 0f);
                    pose.Update();
                }
            }
            else
            {
                var interior = (FMOD.Studio.EventInstance)type.GetField("inside", Hidden).GetValue(adapter);
                float innerGain = 0f;
                Check(outside.getVolume(out float outerGain) == FMOD.RESULT.OK && interior.getVolume(out innerGain) == FMOD.RESULT.OK, "GT3 event volume unavailable");
                Debug.Log("GT3 VIEW QA outer=" + outerGain + " interior=" + innerGain);
                Check(outerGain < .0001f && innerGain > 0f, "GT3 cabin event not active from outside");
                var cameraFollow = FindFirstObjectByType<PrototypeFollowCamera>();
                Check(cameraFollow != null, "Follow camera missing");
                typeof(PrototypeFollowCamera).GetField("firstPerson", Hidden).SetValue(cameraFollow, true);
                yield return new WaitForSecondsRealtime(.6f);
                float cabinGain = 0f;
                Check(outside.getVolume(out outerGain) == FMOD.RESULT.OK && interior.getVolume(out cabinGain) == FMOD.RESULT.OK, "GT3 cabin event volume unavailable");
                Debug.Log("GT3 VIEW QA outer=" + outerGain + " interior=" + cabinGain);
                Check(outerGain < .0001f && Mathf.Abs(innerGain-cabinGain) < .0001f, "GT3 engine gain changes across views");
            }

            car.EngineRunning = false;
            if (NeonPauseMenu.IsPaused && menu != null) typeof(NeonPauseMenu).GetMethod("Resume", Hidden)?.Invoke(menu, null);
            Time.timeScale = 1f;
            type.GetMethod("LateUpdate", Hidden)?.Invoke(adapter, null);
            var tune = car.GetComponent<VehicleTuning>();
            Debug.Log("TWO SOUND BANKS STOP " + id + " carRunning=" + car.EngineRunning + " workshop=" + (tune != null && tune.ShopOpen) + " audioRunning=" + (tune != null && tune.AudioRunning) + " active=" + selection.ActiveVehicleId + " ready=" + ready.GetValue(adapter));
            Check(!(bool)ready.GetValue(adapter), "Engine failed to stop " + id);
            yield return null; yield return null;
        }
        var nissan = car.GetComponent<NissanR35FmodEngine>();
        Check(nissan != null && !nissan.PlaybackReady, "Nissan remained active after switch");
        File.WriteAllText(Path.Combine(output, "PASS.txt"), "Both FMOD banks started, received RPM and throttle and stopped; Nissan inactive after switch. Save isolation enabled. Listening quality not assessed.");
        Debug.Log("TWO SOUND BANKS QA PASS"); Application.Quit(0);
    }
}
