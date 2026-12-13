#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Isolated runtime validation: no actual keyboard or mouse input.
[InitializeOnLoad]
public static class NeonVillaTerraceValidation
{
    private const string Flag = "NeonVillaTerraceValidation.Running";
    static NeonVillaTerraceValidation() { EditorApplication.playModeStateChanged += Changed; }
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
            Debug.LogError("TERRACE TEST NOT STARTED: " + error);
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
            new GameObject("TEMP terrace validation").AddComponent<NeonVillaTerraceValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool passed) { NeonPhase5AIsolatedPrefs.Complete(Flag, passed); }
}

public sealed class NeonVillaTerraceValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        try
        {
            if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
                throw new InvalidOperationException("Preference isolation missing.");
            var transition = FindFirstObjectByType<VillaGarageTransition>();
            if (transition == null || !transition.EnterVilla())
                throw new InvalidOperationException("Could not enter villa with existing transition.");
        }
        catch (Exception error)
        { Debug.LogError("TERRACE FAIL: " + error); NeonVillaTerraceValidation.Finish(false); yield break; }
        // Wait for procedural decorative colliders to be destroyed.
        yield return null;
        yield return new WaitForFixedUpdate();
        GameObject waterObject = GameObject.Find("Terrace animated pool surface");
        MeshFilter waterFilter = waterObject != null ? waterObject.GetComponent<MeshFilter>() : null;
        Vector3[] waterBefore = waterFilter != null && waterFilter.sharedMesh != null ? waterFilter.sharedMesh.vertices : null;
        yield return new WaitForSeconds(.2f);
        try
        {
            if (waterBefore == null || waterObject.GetComponent<Collider>() != null)
                throw new InvalidOperationException("Animated pool surface missing or has a collider.");
            Vector3[] waterAfter = waterFilter.sharedMesh.vertices;
            bool moving = false;
            for (int i = 0; i < waterAfter.Length; i++)
                if (Mathf.Abs(waterAfter[i].y - waterBefore[i].y) > .00001f) { moving = true; break; }
            if (!moving) throw new InvalidOperationException("Pool surface did not animate.");
            Debug.Log("TERRACE WATER PASS: visual surface animates without a collider.");
            var walker = FindFirstObjectByType<GarageFirstPerson>();
            if (walker == null || !walker.IsOnFoot || walker.PlayerTransform == null)
                throw new InvalidOperationException("Player was not placed on foot in the home.");
            var controller = walker.PlayerTransform.GetComponent<CharacterController>();
            if (controller == null || !controller.enabled)
                throw new InvalidOperationException("Walking controller unavailable.");
            Physics.SyncTransforms();
            CheckTerraceWindow();
            Walk(controller, new Vector2(0f, 28f), "living room to terrace approach");
            Walk(controller, new Vector2(14f, 28f), "through terrace doorway");
            Walk(controller, new Vector2(16.4f, 28f), "pool approach");
            ExpectBlocked(controller, Vector3.right, true, 16.8f, 17.5f, "pool edge");
            Walk(controller, new Vector2(16f, 30.6f), "pool bypass");
            ExpectBlocked(controller, Vector3.forward, false, 31.3f, 32.1f, "north terrace boundary");
            Walk(controller, new Vector2(16f, 30.6f), "return from north boundary");
            Walk(controller, new Vector2(23f, 30.6f), "terrace perimeter approach");
            ExpectBlocked(controller, Vector3.right, true, 23.2f, 24.1f, "east terrace boundary");
            Walk(controller, new Vector2(16f, 30.6f), "terrace return");
            Walk(controller, new Vector2(16f, 21f), "south terrace approach");
            ExpectBlocked(controller, Vector3.back, false, 19.9f, 20.7f, "south terrace boundary");
            Walk(controller, new Vector2(16f, 28f), "return past pool");
            Walk(controller, new Vector2(14f, 28f), "return to doorway");
            Walk(controller, new Vector2(0f, 28f), "return into house");
            Walk(controller, new Vector2(0f, 20f), "return to starting area");
            Debug.Log("TERRACE PASS: CharacterController moved from living room through doorway to terrace and back, checked window barrier, pool edge and outside boundary; simulated movement, not keyboard or visual test.");
            NeonVillaTerraceValidation.Finish(true);
        }
        catch (Exception error)
        { Debug.LogError("TERRACE FAIL: " + error); NeonVillaTerraceValidation.Finish(false); }
    }

    private static void CheckTerraceWindow()
    {
        // Check multiple points across the window, rather than allowing an
        // unrelated wall or furnishing to count as a protected opening.
        foreach (float z in new[] { 24.5f, 25.25f, 26f })
        {
            var origin = new Vector3(10.5f, VillaInteriorEnvironment.Level + 2.3f, z);
            if (!Physics.Raycast(origin, Vector3.right, out RaycastHit hit, 2.5f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                throw new InvalidOperationException("Terrace window has no physical barrier at z=" + z);
            if (hit.collider == null || !hit.collider.enabled || hit.collider.isTrigger ||
                hit.collider.gameObject.name != "Terrace window safety" ||
                hit.point.x < 11.7f || hit.point.x > 12.3f)
                throw new InvalidOperationException("Terrace window blocked by unexpected collider at z=" + z + ": " +
                    (hit.collider != null ? hit.collider.name : "none"));
        }
    }
    private static void Walk(CharacterController controller, Vector2 target, string leg)
    {
        for (int i = 0; i < 500; i++)
        {
            Vector3 before = controller.transform.position;
            Vector2 delta = target - new Vector2(before.x, before.z);
            if (delta.magnitude <= .12f) return;
            Vector2 step = Vector2.ClampMagnitude(delta, .1f);
            CollisionFlags flags = controller.Move(new Vector3(step.x, -.03f, step.y));
            Vector3 after = controller.transform.position;
            CheckHeight(after, leg);
            if ((new Vector2(after.x - before.x, after.z - before.z)).magnitude < .005f)
                throw new InvalidOperationException(leg + " blocked at " + after + ", collision=" + flags);
        }
        throw new InvalidOperationException(leg + " did not reach " + target + "; actual=" + controller.transform.position);
    }

    private static void ExpectBlocked(CharacterController controller, Vector3 direction, bool useX, float minCoordinate, float maxCoordinate, string leg)
    {
        bool sideCollision = false;
        for (int i = 0; i < 40; i++)
        {
            CollisionFlags flags = controller.Move(direction * .1f + Vector3.down * .03f);
            Vector3 after = controller.transform.position;
            CheckHeight(after, leg);
            float coordinate = useX ? after.x : after.z;
            if ((Vector3.Dot(direction, Vector3.right + Vector3.forward) > 0f && coordinate > maxCoordinate) ||
                (Vector3.Dot(direction, Vector3.right + Vector3.forward) < 0f && coordinate < minCoordinate))
                throw new InvalidOperationException(leg + " crossed a safety boundary at " + after);
            if ((flags & CollisionFlags.Sides) != 0) { if (coordinate < minCoordinate || coordinate > maxCoordinate) throw new InvalidOperationException(leg + " blocked at unexpected position " + after); sideCollision = true; break; }
        }
        if (!sideCollision) throw new InvalidOperationException(leg + " did not produce a side collision.");
    }

    private static void CheckHeight(Vector3 position, string leg)
    {
        if (position.y < VillaInteriorEnvironment.Level - .4f || position.y > VillaInteriorEnvironment.Level + .6f)
            throw new InvalidOperationException(leg + " left the walking surface at " + position);
    }
}
#endif
