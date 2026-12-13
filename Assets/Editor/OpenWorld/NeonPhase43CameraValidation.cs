#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Empty-scene component check with synthetic Rigidbody velocities. This never
// opens the main scene, edits PlayerPrefs, or claims a driven/visual test.
[InitializeOnLoad]
public static class NeonPhase43CameraValidation
{
    private const string Flag = "NeonPhase43CameraValidation.Running";
    static NeonPhase43CameraValidation() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        SessionState.SetBool(Flag, true);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Flag, false))
            new GameObject("TEMP camera validation").AddComponent<NeonPhase43CameraRunner>();
    }
    public static void Finish(bool pass, string detail)
    {
        Debug.Log("PHASE43 CAMERA " + (pass ? "PASS: " : "FAIL: ") + detail +
            "; empty scene, synthetic Rigidbody velocities and view APIs; no PlayerPrefs writes, no real driving or visual verification");
        SessionState.SetBool(Flag, false);
        EditorApplication.Exit(pass ? 0 : 1);
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonPhase43CameraRunner : MonoBehaviour
{
    private Transform sampledVehicle, sampledCamera;
    private Vector3 sampledCameraOffset;

    private void LateUpdate()
    {
        // Coroutines resume before the follow camera's LateUpdate. Sample both
        // transforms afterwards so one physics step of travel cannot look like
        // an incorrect camera offset at high speed.
        if (sampledVehicle != null && sampledCamera != null)
            sampledCameraOffset = sampledVehicle.InverseTransformPoint(sampledCamera.position);
    }

    private bool Check(bool condition, string message)
    {
        if (condition) return true;
        NeonPhase43CameraValidation.Finish(false, message);
        return false;
    }
    private IEnumerator Start()
    {
        if (!Check(Time.timeScale > .9f, "time scale prevents the FOV smoothing test")) yield break;
        var carObject = new GameObject("TEMP camera test vehicle");
        var body = carObject.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.linearDamping = 0f;
        body.angularDamping = 0f;
        body.interpolation = RigidbodyInterpolation.None;
        var car = carObject.AddComponent<PrototypeCarController>();
        car.enabled = false;
        var tuning = carObject.GetComponent<VehicleTuning>(); if (tuning != null) tuning.enabled = false;
        var nitro = carObject.GetComponent<VehicleNitro>(); if (nitro != null) nitro.enabled = false;
        var assist = carObject.GetComponent<VehicleAssistSystem>(); if (assist != null) assist.enabled = false;

        var cameraObject = new GameObject("TEMP camera");
        cameraObject.SetActive(false);
        var camera = cameraObject.AddComponent<Camera>();
        camera.fieldOfView = 60f;
        var follow = cameraObject.AddComponent<PrototypeFollowCamera>();
        follow.target = carObject.transform;
        cameraObject.SetActive(true);
        sampledVehicle = carObject.transform;
        sampledCamera = cameraObject.transform;
        var toggle = typeof(PrototypeFollowCamera).GetMethod("ToggleView", BindingFlags.Instance | BindingFlags.NonPublic);
        if (!Check(toggle != null, "existing view-cycle method unavailable")) yield break;

        yield return new WaitForSecondsRealtime(.1f);
        if (!Check(Mathf.Abs(camera.fieldOfView - 60f) < .1f && car.SpeedKmh < .01f,
            "stationary vehicle did not keep its base FOV and zero road speed")) yield break;

        // Let the unpowered body travel a measured number of physics seconds.
        // This checks the actual metre/kmh relationship independently of FOV.
        body.linearVelocity = new Vector3(0f, 0f, 100f / 3.6f);
        yield return new WaitForFixedUpdate();
        Vector3 distanceStart = body.position;
        float fixedStart = Time.fixedTime;
        for (int i = 0; i < 25; i++) yield return new WaitForFixedUpdate();
        float elapsedPhysics = Time.fixedTime - fixedStart;
        float distance = Vector3.Distance(distanceStart, body.position);
        float expectedDistance = elapsedPhysics * 100f / 3.6f;
        if (!Check(elapsedPhysics > 0f && Mathf.Abs(distance - expectedDistance) < .1f &&
            Mathf.Abs(car.SpeedKmh - 100f) < .01f,
            $"distance and speed disagree: {distance:F3}m / {elapsedPhysics:F3}s, expected {expectedDistance:F3}m at 100kmh")) yield break;

        body.linearVelocity = Vector3.zero;
        yield return new WaitForSecondsRealtime(2f);
        float previousFov = camera.fieldOfView;
        Vector3 nearAt100 = Vector3.zero, nearAt300 = Vector3.zero;
        foreach (float speed in new[] { 50f, 100f, 200f, 300f, follow.speedFieldOfViewFullKmh })
        {
            body.linearVelocity = new Vector3(0f, 0f, speed / 3.6f);
            yield return new WaitForSecondsRealtime(2f);
            if (!Check(!follow.IsFirstPerson && camera.fieldOfView > previousFov + .2f,
                $"road-speed FOV did not rise at {speed:F0}kmh: previous={previousFov:F2}, current={camera.fieldOfView:F2}")) yield break;
            previousFov = camera.fieldOfView;
            if (speed == 100f) nearAt100 = sampledCameraOffset;
            if (speed == 300f) nearAt300 = sampledCameraOffset;
        }
        float fullSpeedFov = 60f + follow.speedFieldOfViewIncrease;
        if (!Check(Mathf.Abs(camera.fieldOfView - fullSpeedFov) < 1f,
            "near chase FOV did not reach the configured high-speed expansion")) yield break;
        Vector3 nearFast = sampledCameraOffset;
        if (!Check(nearAt300.y < nearAt100.y - follow.highSpeedCameraLowering * .4f &&
            nearAt300.z > nearAt100.z + follow.highSpeedCameraApproach * .4f,
            "300kmh road proximity is not clearly stronger than at 100kmh")) yield break;

        follow.speedEffectStrength = 0f;
        yield return new WaitForSecondsRealtime(2f);
        Vector3 nearWithoutFx = sampledCameraOffset;
        if (!Check(Mathf.Abs(camera.fieldOfView - 60f) < 1f &&
            Vector3.Distance(nearWithoutFx, follow.offset * .65f) < .05f &&
            nearFast.y < nearWithoutFx.y - follow.highSpeedCameraLowering * .4f &&
            nearFast.z > nearWithoutFx.z + follow.highSpeedCameraApproach * .4f,
            "near chase did not move closer/lower at speed or did not reset with speed effects off")) yield break;

        toggle.Invoke(follow, null); // near -> far
        yield return new WaitForSecondsRealtime(.2f);
        Vector3 farWithoutFx = sampledCameraOffset;
        follow.speedEffectStrength = 1f;
        yield return new WaitForSecondsRealtime(2f);
        Vector3 farFast = sampledCameraOffset;
        if (!Check(!follow.IsFirstPerson && Mathf.Abs(camera.fieldOfView - fullSpeedFov) < 1f &&
            Vector3.Distance(farWithoutFx, follow.offset) < .05f &&
            farFast.y < farWithoutFx.y - follow.highSpeedCameraLowering * .7f &&
            farFast.z > farWithoutFx.z + follow.highSpeedCameraApproach * .7f,
            "far chase FOV and closer/lower high-speed position did not match their configuration")) yield break;

        // Pause must freeze both physics travel and camera feedback, even when
        // the body still holds its full road velocity.
        Time.timeScale = 0f;
        yield return null; // Let the first zero-delta frame start before sampling.
        Vector3 pausedBody = body.position, pausedCamera = cameraObject.transform.position;
        Quaternion pausedRotation = cameraObject.transform.rotation;
        float pausedFov = camera.fieldOfView;
        yield return new WaitForSecondsRealtime(.25f);
        bool pauseStable = Vector3.Distance(body.position, pausedBody) < .0001f &&
            Vector3.Distance(cameraObject.transform.position, pausedCamera) < .0001f &&
            Quaternion.Angle(cameraObject.transform.rotation, pausedRotation) < .001f &&
            Mathf.Abs(camera.fieldOfView - pausedFov) < .0001f;
        Time.timeScale = 1f;
        if (!Check(pauseStable, "paused physics or camera still produced road flow")) yield break;

        body.linearVelocity = Vector3.zero;
        yield return new WaitForSecondsRealtime(2f);
        if (!Check(Mathf.Abs(camera.fieldOfView - 60f) < 1f &&
            Vector3.Distance(sampledCameraOffset, follow.offset) < .05f,
            "far chase FOV or road offset did not return after synthetic braking")) yield break;

        body.linearVelocity = Vector3.up * 60f;
        yield return new WaitForSecondsRealtime(2f);
        if (!Check(car.SpeedKmh < .01f && Mathf.Abs(camera.fieldOfView - 60f) < 1f,
            "vertical-only motion incorrectly generated road speed or speed FOV")) yield break;

        follow.SetVehicleCockpit("bmw_m4_f82");
        toggle.Invoke(follow, null); // far -> cockpit
        body.linearVelocity = new Vector3(0f, 0f, follow.speedFieldOfViewFullKmh / 3.6f);
        yield return new WaitForSecondsRealtime(2f);
        if (!Check(follow.IsFirstPerson && Mathf.Abs(camera.fieldOfView - (65f + follow.speedFieldOfViewIncrease * .7f)) < 1f &&
            Mathf.Abs(camera.nearClipPlane - .05f) < .001f,
            "F82 cockpit FOV or clipping did not match the available view")) yield break;

        toggle.Invoke(follow, null); // cockpit -> hood
        yield return new WaitForSecondsRealtime(2f);
        if (!Check(!follow.IsFirstPerson && Mathf.Abs(camera.fieldOfView - fullSpeedFov) < 1f &&
            Mathf.Abs(camera.nearClipPlane - .05f) < .001f,
            "hood view FOV or clipping did not match the available view")) yield break;
        follow.enabled = false;
        if (!Check(Mathf.Abs(camera.fieldOfView - 60f) < .01f,
            "disabled camera did not restore its original FOV")) yield break;

        body.linearVelocity = Vector3.zero;
        body.position = new Vector3(30f, 1f, -12f);
        body.rotation = Quaternion.identity;
        carObject.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms();
        follow.enabled = true;
        toggle.Invoke(follow, null); // hood -> near: snaps to current target
        yield return null;
        Vector3 expected = carObject.transform.position + follow.offset * .65f;
        Vector3 look = carObject.transform.position + Vector3.up * follow.lookHeight +
            carObject.transform.forward * follow.lookAhead - cameraObject.transform.position;
        if (!Check(Vector3.Distance(cameraObject.transform.position, expected) < .1f &&
            look.sqrMagnitude > .01f && Vector3.Angle(cameraObject.transform.forward, look) < 1f,
            "near chase position or look-ahead did not follow the teleported target")) yield break;
        NeonPhase43CameraValidation.Finish(true, "measured metres/kmh, progressive 50/100/200/300/full-speed FOV, stronger road proximity at 300 versus 100kmh, near/far road proximity, speed-effects reset, pause, vertical-motion exclusion, hood/F82 cockpit, FOV restore and teleport look-ahead");
    }
}
#endif
