#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tests all available physical bay positions using existing normalized vehicle visuals.
// Test duplicates are not ownership records or six different vehicle IDs.
[InitializeOnLoad]
public static class NeonVillaSixBayValidation
{
    private const string Flag = "NeonVillaSixBayValidation.Running";
    static NeonVillaSixBayValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception ex)
        {
            Debug.LogError("SIX BAY TEST NOT STARTED: " + ex);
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
            new GameObject("TEMP six-bay validation").AddComponent<NeonVillaSixBayValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool ok) { NeonPhase5AIsolatedPrefs.Complete(Flag, ok); }
}

public sealed class NeonVillaSixBayValidationRunner : MonoBehaviour
{
    private static readonly string[] Ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82", "bugatti_chiron", "lamborghini_svj", "porsche_911_turbo_s" };
    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        Exception failure = null;
        try
        {
            if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
                throw new InvalidOperationException("PlayerPrefs isolation missing");
            var transition = FindFirstObjectByType<VillaGarageTransition>();
            if (transition == null || !transition.EnterVilla())
                throw new InvalidOperationException("Villa setup could not be entered");
        }
        catch (Exception ex) { failure = ex; }
        if (failure != null) { Fail(failure); yield break; }
        // Decorative primitives and vehicle colliders marked for destruction settle.
        yield return null;
        yield return new WaitForFixedUpdate();
        try
        {
            Validate();
            Debug.Log("SIX BAY PASS: all " + VillaInteriorEnvironment.ParkingPlaces.Length + " rotated positions checked for each of seven existing normalized vehicle models including Chiron, SVJ and Porsche against villa colliders, neighbouring oriented envelopes and standing capsules at both ends. Models were measured one at a time and duplicated only mathematically; no keyboard, door or driving test.");
            NeonVillaSixBayValidation.Finish(true);
        }
        catch (Exception ex) { Fail(ex); }
    }
    private static void Fail(Exception ex)
    { Debug.LogError("SIX BAY FAIL: " + ex); NeonVillaSixBayValidation.Finish(false); }

    private static bool Separated(Vector3 a, Quaternion ar, Vector3 b, Quaternion br, Vector3 e, float gap)
    {
        Vector3[] axes = { ar * Vector3.right, ar * Vector3.forward, br * Vector3.right, br * Vector3.forward };
        foreach (Vector3 axis in axes)
        {
            float ra = e.x * Mathf.Abs(Vector3.Dot(axis, ar * Vector3.right)) + e.z * Mathf.Abs(Vector3.Dot(axis, ar * Vector3.forward));
            float rb = e.x * Mathf.Abs(Vector3.Dot(axis, br * Vector3.right)) + e.z * Mathf.Abs(Vector3.Dot(axis, br * Vector3.forward));
            if (Mathf.Abs(Vector3.Dot(b - a, axis)) >= ra + rb + gap) return true;
        }
        return false;
    }

    private static void Validate()
    {
        var interior = FindFirstObjectByType<VillaInteriorEnvironment>();
        if (interior == null || interior.GarageFloor == null || VillaInteriorEnvironment.ParkingPlaces.Length < 6)
            throw new InvalidOperationException("At least six interior bays and a garage floor are required");
        var create = typeof(VillaVehicleSelection).GetMethod("CreateModel", BindingFlags.Static | BindingFlags.NonPublic);
        if (create == null) throw new InvalidOperationException("Production vehicle normalization unavailable");
        Physics.SyncTransforms();
        foreach (string id in Ids)
        {
            string path = "GarageVehicles/" + (id == "bmw_m4_f82" ? "bmw_m4_f82_vorsteiner" : id);
            GameObject source = Resources.Load<GameObject>(path);
            if (source == null) throw new InvalidOperationException("Missing vehicle resource " + path);
            var holder = (GameObject)create.Invoke(null, new object[] { source, 0f, "TEMP bay dimensions " + id, id });
            if (holder == null) throw new InvalidOperationException("Could not normalize " + id);
            var renderers = holder.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) throw new InvalidOperationException("No renderers for " + id);
            Bounds model = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) model.Encapsulate(renderers[i].bounds);
            if (model.size.x <= .1f || model.size.z <= .1f || model.size.y <= .1f)
                throw new InvalidOperationException("Invalid dimensions for " + id);
            var places = VillaInteriorEnvironment.ParkingPlaces;
            for (int i = 0; i < places.Length; i++)
            {
                Quaternion rotation = VillaInteriorEnvironment.ParkingRotation(i);
                Vector3 center = places[i] + rotation * model.center;
                Vector3 staging = VillaInteriorEnvironment.GarageEntry;
                staging.y = VillaInteriorEnvironment.Level + .04f;
                if (!Separated(center, rotation, staging + VillaInteriorEnvironment.WorldRotation * model.center, VillaInteriorEnvironment.WorldRotation, model.extents, .1f))
                    throw new InvalidOperationException(id + " position " + (i + 1) + " overlaps the temporary house-entry vehicle");
                Vector3 half = model.extents - Vector3.one * .02f;
                foreach (Collider c in Physics.OverlapBox(center, half, rotation,
                             Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    if (c != null && c.enabled && c != interior.GarageFloor && c.transform.IsChildOf(interior.transform))
                        throw new InvalidOperationException(id + " position " + (i + 1) + " intersects villa collider " + c.name);
                for (int j = 0; j < i; j++)
                    if (!Separated(places[i] + rotation * model.center, rotation, places[j] + VillaInteriorEnvironment.ParkingRotation(j) * model.center,
                                   VillaInteriorEnvironment.ParkingRotation(j), model.extents, .56f))
                        throw new InvalidOperationException(id + " positions " + (i + 1) + " and " + (j + 1) + " lack a walking-width separation");
                // Both ends must accommodate a standing person. Test the
                // rotated hull and all other positions, not world AABBs.
                foreach (float end in new[] { -1f, 1f })
                {
                    Vector3 point = places[i] + rotation * new Vector3(model.center.x, .04f, model.center.z + end * (model.extents.z + .38f));
                    Bounds floor = interior.GarageFloor.bounds;
                    if (point.x < floor.min.x + .28f || point.x > floor.max.x - .28f || point.z < floor.min.z + .28f || point.z > floor.max.z - .28f)
                        throw new InvalidOperationException(id + " position " + (i + 1) + " front/rear stands outside garage");
                    foreach (Collider c in Physics.OverlapCapsule(point + Vector3.up * .31f, point + Vector3.up * 1.49f, .28f,
                                 Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        if (c != null && c.enabled && c != interior.GarageFloor && c.transform.IsChildOf(interior.transform))
                            throw new InvalidOperationException(id + " position " + (i + 1) + " standing point blocked by " + c.name);
                    for (int j = 0; j < places.Length; j++)
                    {
                        Vector3 local = Quaternion.Inverse(VillaInteriorEnvironment.ParkingRotation(j)) * (point - places[j]) - model.center;
                        if (Mathf.Abs(local.x) < model.extents.x + .28f && Mathf.Abs(local.z) < model.extents.z + .28f)
                            throw new InvalidOperationException(id + " position " + (i + 1) + " standing point obstructed by position " + (j + 1));
                    }
                }
            }
            Debug.Log("SIX BAY MODEL: " + id + " size=" + model.size + " on all " + places.Length + " available bays");
            Destroy(holder);
        }
    }
}
#endif
