#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Isolated Playmode API test. The two synthetic door rigs and test floor exist
// only in the diagnostic scene; no physical keys, saves or vehicle duplication.
[InitializeOnLoad]
public static class NeonVillaDoorPoseValidation
{
    private const string Flag = "NeonVillaDoorPoseValidation.Running";
    static NeonVillaDoorPoseValidation() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception error)
        {
            Debug.LogError("VILLA DOOR POSE TEST NOT STARTED: " + error);
            if (SessionState.GetBool(Flag, false))
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                { NeonPhase5AIsolatedPrefs.Complete(Flag, false); return; }
                NeonPhase5AIsolatedPrefs.End(Flag);
            }
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP villa door pose validation").AddComponent<NeonVillaDoorPoseValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }

    public static void Finish(bool success) { NeonPhase5AIsolatedPrefs.Complete(Flag, success); }
}

public sealed class NeonVillaDoorPoseValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        var routines = new Stack<IEnumerator>();
        routines.Push(Test());
        while (routines.Count != 0)
        {
            IEnumerator routine = routines.Peek();
            bool more = false;
            Exception failure = null;
            try { more = routine.MoveNext(); } catch (Exception error) { failure = error; }
            if (failure != null)
            {
                Debug.LogError("VILLA DOOR POSE FAIL: " + failure);
                NeonVillaDoorPoseValidation.Finish(false);
                yield break;
            }
            if (!more) { routines.Pop(); continue; }
            if (routine.Current is IEnumerator child) { routines.Push(child); continue; }
            yield return routine.Current;
        }
    }

    private IEnumerator Test()
    {
        yield return null;
        yield return null;
        yield return new WaitForFixedUpdate();
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "PlayerPrefs isolation unavailable.");
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        Check(transition != null && walker != null && transition.EnterVilla() && walker.IsOnFoot,
              "Could not initialize the existing on-foot villa state.");
        yield return null;
        yield return new WaitForFixedUpdate();

        // Test one ordinary opening and one translated + 90°-rotated opening.
        // The fixture has the original 6 m hinge spacing and real door colliders.
        foreach (float yaw in new[] { 0f, 90f })
        {
            GameObject rig = new GameObject("TEMP isolated door pose " + yaw);
            rig.transform.SetPositionAndRotation(new Vector3(200f, VillaInteriorEnvironment.Level, 200f),
                                                  Quaternion.Euler(0f, yaw, 0f));
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "TEMP isolated door floor";
            floor.transform.SetParent(rig.transform, false);
            floor.transform.localPosition = new Vector3(0f, -.12f, 0f);
            floor.transform.localScale = new Vector3(20f, .24f, 20f);
            Transform left = MakeHinge(rig.transform, -3f, 1.5f, "left");
            Transform right = MakeHinge(rig.transform, 3f, -1.5f, "right");
            var door = rig.AddComponent<NeonVillaDoor>();
            door.Initialize(left, right);
            Physics.SyncTransforms();

            yield return VerifyPose(door, walker, rig.transform, left, right, yaw);
            rig.SetActive(false);
            Destroy(rig);
            yield return null;
        }
        Debug.Log("VILLA DOOR POSE PASS: simulated interaction distances, threshold guard and both real hinge swings for translated 0° and 90° rigs; no physical input, driving, save, or production layout was changed.");
        NeonVillaDoorPoseValidation.Finish(true);
    }

    private static Transform MakeHinge(Transform root, float x, float leafOffset, string label)
    {
        var hinge = new GameObject("TEMP " + label + " hinge").transform;
        hinge.SetParent(root, false);
        hinge.localPosition = new Vector3(x, 0f, 0f);
        var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
        leaf.name = "TEMP " + label + " leaf";
        leaf.transform.SetParent(hinge, false);
        leaf.transform.localPosition = new Vector3(leafOffset, 1.5f, 0f);
        leaf.transform.localScale = new Vector3(2.95f, 3f, .14f);
        return hinge;
    }

    private static IEnumerator VerifyPose(NeonVillaDoor door, GarageFirstPerson walker, Transform rig,
                                          Transform left, Transform right, float yaw)
    {
        Move(walker, rig, new Vector3(3.72f, .06f, 1.5f));
        Check(!door.TryToggle() && !door.IsOpen, yaw + "°: interaction outside the hinge width was accepted.");
        Move(walker, rig, new Vector3(0f, .06f, 3.52f));
        Check(!door.TryToggle() && !door.IsOpen, yaw + "°: interaction outside the depth was accepted.");
        Move(walker, rig, new Vector3(0f, 3.1f, 1.5f));
        Check(!door.TryToggle() && !door.IsOpen, yaw + "°: interaction outside the height was accepted.");
        Move(walker, rig, new Vector3(0f, .06f, .80f));
        Check(!door.TryToggle() && !door.IsOpen, yaw + "°: occupied doorway was accepted.");

        foreach (float side in new[] { 1f, -1f })
        {
            Move(walker, rig, new Vector3(0f, .06f, side * 1.5f));
            Check(door.TryToggle() && door.IsOpen, yaw + "°: failed to open from side " + side);
            yield return WaitForHinges(left, right, side * 90f, -side * 90f, yaw + "° opening");
            Check(door.TryToggle() && !door.IsOpen, yaw + "°: failed to close from side " + side);
            yield return WaitForHinges(left, right, 0f, 0f, yaw + "° closing");
        }
        Debug.Log("VILLA DOOR POSE MODEL PASS: translated fixture yaw=" + yaw + "°; positive and negative sides, threshold and bounds.");
    }

    private static void Move(GarageFirstPerson walker, Transform rig, Vector3 local)
    {
        Vector3 point = rig.TransformPoint(local);
        Physics.SyncTransforms();
        Check(walker.TryTransferFoot(point, rig.rotation), "Could not place test walker safely at " + point);
    }

    private static IEnumerator WaitForHinges(Transform left, Transform right, float leftAngle, float rightAngle, string label)
    {
        float deadline = Time.realtimeSinceStartup + 15f;
        Quaternion expectedLeft = Quaternion.Euler(0f, leftAngle, 0f);
        Quaternion expectedRight = Quaternion.Euler(0f, rightAngle, 0f);
        while ((Quaternion.Angle(left.localRotation, expectedLeft) > 1f || Quaternion.Angle(right.localRotation, expectedRight) > 1f) &&
               Time.realtimeSinceStartup < deadline) yield return null;
        Check(Quaternion.Angle(left.localRotation, expectedLeft) <= 1f && Quaternion.Angle(right.localRotation, expectedRight) <= 1f,
              label + ": hinges did not reach the expected orientation.");
    }

    private static void Check(bool ok, string error)
    { if (!ok) throw new InvalidOperationException(error); }
}
#endif
