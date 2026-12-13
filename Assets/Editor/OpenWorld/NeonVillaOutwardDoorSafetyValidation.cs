#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Isolated Playmode simulation of the real door, colliders and controller.
// Temporary obstacles are not real vehicles; no physical input is injected.
[InitializeOnLoad]
public static class NeonVillaOutwardDoorSafetyValidation
{
    private const string Flag = "NeonVillaOutwardDoorSafetyValidation.Running";
    static NeonVillaOutwardDoorSafetyValidation() { EditorApplication.playModeStateChanged += Changed; }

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
            Debug.LogError("OUTWARD DOOR TEST NOT STARTED: " + error);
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
            new GameObject("TEMP outward front-door validation").AddComponent<NeonVillaOutwardDoorSafetyValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }

    public static void Finish(bool success) { NeonPhase5AIsolatedPrefs.Complete(Flag, success); }
}

public sealed class NeonVillaOutwardDoorSafetyValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        var stack = new System.Collections.Generic.Stack<IEnumerator>();
        stack.Push(Test());
        while (stack.Count > 0)
        {
            IEnumerator current = stack.Peek();
            bool next = false;
            Exception failure = null;
            try { next = current.MoveNext(); } catch (Exception error) { failure = error; }
            if (failure != null)
            {
                Debug.LogError("OUTWARD DOOR FAIL: " + failure);
                NeonVillaOutwardDoorSafetyValidation.Finish(false);
                yield break;
            }
            if (!next) { stack.Pop(); continue; }
            if (current.Current is IEnumerator nested) { stack.Push(nested); continue; }
            yield return current.Current;
        }
    }

    private IEnumerator Test()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) || !NeonSaveSystem.IsDiagnosticRun)
            throw new InvalidOperationException("Diagnostic PlayerPrefs/save isolation unavailable.");
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var access = FindFirstObjectByType<NeonVillaPedestrianAccess>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        if (transition == null || walker == null || access == null || body == null || selection == null ||
            !transition.EnterVilla() || !walker.IsOnFoot)
            throw new InvalidOperationException("Could not enter villa with the existing vehicle and walker.");
        yield return null; yield return new WaitForFixedUpdate();
        if (!walker.TryTransferFoot(new Vector3(-10.4f, VillaInteriorEnvironment.Level + .06f, 18.8f), Quaternion.identity))
            throw new InvalidOperationException("Could not prepare the real walker at the interior door.");
        var outside = GameObject.Find("Villa front exterior door hinge");
        if (outside == null) throw new InvalidOperationException("Exterior hinge missing.");
        Vector3 carPosition = body.position;
        Quaternion carRotation = body.rotation;
        string carId = selection.ActiveVehicleId;

        GameObject obstacle = MakeBox("TEMP static opening blocker", Arc(outside.transform, 45f, 1.2f), false);
        Physics.SyncTransforms();
        if (access.TryToggleDoor()) throw new InvalidOperationException("Opening accepted a static obstacle in the exterior sweep.");
        Destroy(obstacle); yield return null; Physics.SyncTransforms();

        var avatar = new GameObject("TEMP avatar in opening sweep");
        avatar.transform.position = Arc(outside.transform, 45f, 1.2f) - Vector3.up * 1.4f;
        var character = avatar.AddComponent<CharacterController>();
        character.height = 1.8f; character.radius = .30f; character.center = new Vector3(0f, .9f, 0f);
        Physics.SyncTransforms();
        if (access.TryToggleDoor()) throw new InvalidOperationException("Opening accepted a CharacterController in the exterior sweep.");
        Destroy(avatar); yield return null; Physics.SyncTransforms();

        obstacle = MakeBox("TEMP kinematic opening blocker", Arc(outside.transform, 45f, 1.2f), true);
        Vector3 obstaclePosition = obstacle.transform.position;
        Physics.SyncTransforms();
        if (access.TryToggleDoor()) throw new InvalidOperationException("Opening accepted a dynamic body in the exterior sweep.");
        if (Vector3.Distance(obstacle.transform.position, obstaclePosition) > .001f)
            throw new InvalidOperationException("Rejected opening displaced the obstacle.");
        Destroy(obstacle); yield return null; Physics.SyncTransforms();

        if (!access.TryToggleDoor()) throw new InvalidOperationException("Clear door did not start opening.");
        yield return WaitForAngle(outside.transform, 20f, true, 8f);
        obstacle = MakeBox("TEMP arriving opening blocker", Arc(outside.transform, 62f, 1.2f), true);
        Physics.SyncTransforms();
        yield return WaitUntilStoppedBefore(outside.transform, 82f, 6f);
        var leaf = GameObject.Find("Villa front door");
        if (leaf == null || Penetrates(leaf.GetComponent<Collider>(), obstacle.GetComponent<Collider>()))
            throw new InvalidOperationException("Opening leaf penetrated an obstacle that arrived while moving.");
        Destroy(obstacle); yield return null; Physics.SyncTransforms();
        yield return WaitUntilOpen(access, 8f);
        if (Mathf.Abs(Mathf.DeltaAngle(90f, outside.transform.localEulerAngles.y)) > 1f)
            throw new InvalidOperationException("Exterior leaf did not open outward to +90 degrees.");
        var inside = GameObject.Find("Villa front interior door hinge");
        if (inside == null || Mathf.Abs(Mathf.DeltaAngle(-90f, inside.transform.localEulerAngles.y)) > 1f)
            throw new InvalidOperationException("Interior leaf no longer opens inward to -90 degrees.");

        // Closing request must refuse a currently occupied future sweep.
        obstacle = MakeBox("TEMP static closing blocker", Arc(outside.transform, 35f, 1.2f), false);
        Physics.SyncTransforms();
        if (access.TryToggleDoor()) throw new InvalidOperationException("Closing accepted a static blocker in the future sweep.");
        Destroy(obstacle); yield return null; Physics.SyncTransforms();
        if (!access.TryToggleDoor()) throw new InvalidOperationException("Clear door did not start closing.");
        yield return WaitForAngle(outside.transform, 70f, false, 8f);
        obstacle = MakeBox("TEMP arriving closing blocker", Arc(outside.transform, 30f, 1.2f), true);
        Physics.SyncTransforms();
        yield return WaitUntilOpen(access, 8f);
        if (Penetrates(leaf.GetComponent<Collider>(), obstacle.GetComponent<Collider>()))
            throw new InvalidOperationException("Closing leaf penetrated the arriving obstacle.");
        if (access.TryToggleDoor()) throw new InvalidOperationException("Reopened door allowed closing through an occupied sweep.");
        Destroy(obstacle); yield return null; Physics.SyncTransforms();
        if (!access.TryToggleDoor()) throw new InvalidOperationException("Unblocked door could not close.");
        yield return WaitForAngle(outside.transform, .2f, false, 8f);

        // Ask the production transition for the actual new outdoor target and
        // prove its safety capsule stays clear of the full outward leaf sweep.
        MethodInfo targetMethod = typeof(NeonVillaPedestrianAccess).GetMethod("TryGetCrossingTarget", BindingFlags.NonPublic | BindingFlags.Instance);
        if (targetMethod == null) throw new InvalidOperationException("Existing target check unavailable.");
        object[] args = { true, Vector3.zero, Quaternion.identity };
        if (!(bool)targetMethod.Invoke(access, args)) throw new InvalidOperationException("New outdoor target has no safe floor/capsule.");
        Vector3 target = (Vector3)args[1];
        if (!access.IsDoorInteractionAvailable) throw new InvalidOperationException("Existing interior door interaction lost.");
        var targetProbe = new GameObject("TEMP outdoor target capsule");
        targetProbe.transform.position = target;
        var targetCollider = targetProbe.AddComponent<CapsuleCollider>();
        targetCollider.radius = .30f; targetCollider.height = 1.8f; targetCollider.center = new Vector3(0f, .9f, 0f);
        Physics.SyncTransforms();
        Transform leafTransform = leaf.transform;
        Collider leafCollider = leaf.GetComponent<Collider>();
        Vector3 offset = leafTransform.position - outside.transform.position;
        Quaternion originalRotation = leafTransform.rotation;
        Quaternion hingeInverse = Quaternion.Inverse(outside.transform.rotation);
        Quaternion parentRotation = outside.transform.parent != null ? outside.transform.parent.rotation : Quaternion.identity;
        for (int degrees = 0; degrees <= 90; degrees++)
        {
            Quaternion next = parentRotation * Quaternion.Euler(0f, degrees, 0f);
            Quaternion delta = next * hingeInverse;
            Vector3 candidate = outside.transform.position + delta * offset;
            if (Physics.ComputePenetration(leafCollider, candidate, delta * originalRotation,
                targetCollider, targetProbe.transform.position, targetProbe.transform.rotation, out _, out float depth) && depth > .0001f)
                throw new InvalidOperationException("New outside target intersects outward sweep at " + degrees + " degrees.");
        }
        Destroy(targetProbe);
        if (Vector3.Distance(body.position, carPosition) > .01f || Quaternion.Angle(body.rotation, carRotation) > .1f || selection.ActiveVehicleId != carId)
            throw new InvalidOperationException("Door safety tests moved or replaced the existing vehicle.");
        Debug.Log("OUTWARD DOOR PASS: real door rejects static, CharacterController and dynamic sweep blockers; pauses for arriving opening obstacle and reverses on arriving closing obstacle; exterior opens +90, interior -90; actual new exit target has floor and lies outside sampled full sweep; parked vehicle position and ID preserved. API and synthetic obstacles only; no keyboard, live driving, save, or continuous-world test.");
        NeonVillaOutwardDoorSafetyValidation.Finish(true);
    }

    private static bool Penetrates(Collider a, Collider b)
    {
        return a != null && b != null && Physics.ComputePenetration(a, a.transform.position, a.transform.rotation,
            b, b.transform.position, b.transform.rotation, out _, out float depth) && depth > .0001f;
    }

    private static GameObject MakeBox(string name, Vector3 position, bool isDynamic)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.position = position;
        box.transform.localScale = new Vector3(.24f, 1.5f, .24f);
        if (isDynamic) { var body = box.AddComponent<Rigidbody>(); body.isKinematic = true; }
        return box;
    }

    private static Vector3 Arc(Transform hinge, float degrees, float distance)
    {
        float r = degrees * Mathf.Deg2Rad;
        return hinge.position + new Vector3(Mathf.Sin(r) * distance, 1.4f, Mathf.Cos(r) * distance);
    }

    private static IEnumerator WaitForAngle(Transform hinge, float threshold, bool atLeast, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < deadline)
        {
            float angle = Mathf.DeltaAngle(0f, hinge.localEulerAngles.y);
            if (atLeast ? angle >= threshold : angle <= threshold) yield break;
            yield return null;
        }
        throw new InvalidOperationException("Door did not reach " + threshold + " degrees; actual=" + hinge.localEulerAngles.y);
    }

    private static IEnumerator WaitUntilOpen(NeonVillaPedestrianAccess access, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        while (!access.DoorFullyOpen && Time.realtimeSinceStartup < deadline) yield return null;
        if (!access.DoorFullyOpen) throw new InvalidOperationException("Door did not safely open/reopen.");
    }

    private static IEnumerator WaitUntilStoppedBefore(Transform hinge, float threshold, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        float unchanged = 0f, previous = hinge.localEulerAngles.y;
        while (Time.realtimeSinceStartup < deadline)
        {
            yield return null;
            float current = hinge.localEulerAngles.y;
            if (current >= threshold) throw new InvalidOperationException("Door crossed the arriving blocker: " + current);
            if (Mathf.Abs(Mathf.DeltaAngle(previous, current)) < .001f) unchanged += Time.unscaledDeltaTime;
            else unchanged = 0f;
            if (unchanged > .25f) yield break;
            previous = current;
        }
        throw new InvalidOperationException("Door did not stop for the arriving blocker.");
    }
}
#endif
