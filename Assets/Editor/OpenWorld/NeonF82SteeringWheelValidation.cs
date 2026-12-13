#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch: -executeMethod NeonF82SteeringWheelValidation.Run (without -quit).
// Uses the selected car and its actual controller telemetry, rather than
// rotating the pivot directly. No screenshot or project copy is created.
[InitializeOnLoad]
public static class NeonF82SteeringWheelValidation
{
    private const string Flag = "NeonF82SteeringWheelValidation.Running";
    private static readonly string[] Keys = { "NeonDistrict.Garage.OwnedVehicles.v1", "NeonDistrict.Garage.ActiveVehicle.v1" };
    static NeonF82SteeringWheelValidation() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        for (int i = 0; i < Keys.Length; ++i)
        {
            SessionState.SetBool(Flag + ".Had" + i, PlayerPrefs.HasKey(Keys[i]));
            SessionState.SetString(Flag + ".Value" + i, PlayerPrefs.GetString(Keys[i], ""));
        }
        SessionState.SetBool(Flag, true);
        PlayerPrefs.SetString(Keys[0], "{\"vehicleIds\":[\"bmw\",\"bmw_m4_f82\"]}");
        PlayerPrefs.SetString(Keys[1], "bmw");
        PlayerPrefs.Save();
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP F82 steering validation").AddComponent<NeonF82SteeringWheelValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }

    public static void Restore()
    {
        if (!SessionState.GetBool(Flag, false)) return;
        for (int i = 0; i < Keys.Length; ++i)
        {
            if (SessionState.GetBool(Flag + ".Had" + i, false)) PlayerPrefs.SetString(Keys[i], SessionState.GetString(Flag + ".Value" + i, ""));
            else PlayerPrefs.DeleteKey(Keys[i]);
            SessionState.EraseString(Flag + ".Value" + i);
        }
        PlayerPrefs.Save();
        SessionState.SetBool(Flag, false);
    }
}

public sealed class NeonF82SteeringWheelValidationRunner : MonoBehaviour
{
    private bool finished;
    private bool simulationChanged;
    private SimulationMode previousSimulation;
    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var select = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        if (car == null || transition == null || walker == null || select == null || !transition.EnterVilla())
        { Finish(false, "car or villa setup unavailable"); yield break; }
        yield return null;
        if (!walker.IsOnFoot || !select.TrySelect("bmw_m4_f82"))
        { Finish(false, "F82 selection failed"); yield break; }
        yield return null;
        Transform selected = car.transform.Find("Selected car - bmw_m4_f82");
        var replacement = selected != null ? selected.GetComponent<F82SteeringWheelReplacement>() : null;
        Transform pivot = selected != null ? FindUnique(selected, "F82 steering wheel pivot") : null;
        Transform badge = pivot != null ? FindUnique(pivot, "ARm4_steer_carbon_ARm4_common_bmw_logo_0") : null;
        var steer = typeof(PrototypeCarController).GetField("currentSteeringAngle", BindingFlags.Instance | BindingFlags.NonPublic);
        if (replacement == null || pivot == null || badge == null || steer == null)
        { Finish(false, "installed F82 steering wheel, badge or steering telemetry missing"); yield break; }

        // Hold telemetry fixed while rendered frames update the visual wheel.
        previousSimulation = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        simulationChanged = true;
        car.enabled = false;
        steer.SetValue(car, 0f);
        yield return new WaitForSecondsRealtime(.6f);
        yield return null;
        Quaternion neutral = pivot.localRotation;
        Vector3 neutralPosition = pivot.localPosition;
        Vector3 topInPivot = pivot.InverseTransformDirection(car.transform.up);
        Vector3 neutralTop = pivot.TransformDirection(topInPivot);
        Vector3 badgeInPivot = pivot.InverseTransformPoint(badge.position);

        steer.SetValue(car, 4f);
        yield return new WaitForSecondsRealtime(.6f);
        yield return null;
        float rightAngle = Quaternion.Angle(neutral, pivot.localRotation);
        float rightMotion = Vector3.Dot(pivot.TransformDirection(topInPivot) - neutralTop, car.transform.right);
        if (rightAngle < 40f || rightAngle > 70f || rightMotion < .1f ||
            Vector3.Distance(pivot.localPosition, neutralPosition) > .001f ||
            Vector3.Distance(pivot.InverseTransformPoint(badge.position), badgeInPivot) > .001f)
        { Finish(false, "right turn, stationary pivot or attached badge incorrect: " + rightAngle + "/" + rightMotion); yield break; }

        steer.SetValue(car, -4f);
        yield return new WaitForSecondsRealtime(.6f);
        yield return null;
        float leftAngle = Quaternion.Angle(neutral, pivot.localRotation);
        float leftMotion = Vector3.Dot(pivot.TransformDirection(topInPivot) - neutralTop, car.transform.right);
        if (leftAngle < 40f || leftAngle > 70f || leftMotion > -.1f ||
            Vector3.Distance(pivot.localPosition, neutralPosition) > .001f ||
            Vector3.Distance(pivot.InverseTransformPoint(badge.position), badgeInPivot) > .001f)
        { Finish(false, "left turn, stationary pivot or attached badge incorrect: " + leftAngle + "/" + leftMotion); yield break; }

        steer.SetValue(car, 0f);
        yield return new WaitForSecondsRealtime(.6f);
        yield return null;
        if (Quaternion.Angle(neutral, pivot.localRotation) > 2f)
        { Finish(false, "wheel did not return to neutral"); yield break; }
        Finish(true, "both steering directions, attached logo, stationary center and return to neutral");
    }

    private static Transform FindUnique(Transform root, string name)
    {
        Transform match = null;
        foreach (Transform part in root.GetComponentsInChildren<Transform>(true))
        {
            if (part.name != name) continue;
            if (match != null) return null;
            match = part;
        }
        return match;
    }

    private void Finish(bool success, string detail)
    {
        if (finished) return;
        finished = true;
        if (simulationChanged) Physics.simulationMode = previousSimulation;
        NeonF82SteeringWheelValidation.Restore();
        Debug.Log("NEON F82 STEERING VALIDATION " + (success ? "PASS: " : "FAIL: ") + detail);
        EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
