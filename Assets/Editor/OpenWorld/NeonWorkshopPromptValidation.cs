#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch: -executeMethod NeonWorkshopPromptValidation.Run; omit -quit.
[InitializeOnLoad]
public static class NeonWorkshopPromptValidation
{
    private const string Flag = "NeonWorkshopPromptValidation.Running";
    static NeonWorkshopPromptValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Flag, true);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
        SessionState.SetBool(Flag, false);
        new GameObject("TEMP workshop prompt test").AddComponent<NeonWorkshopPromptValidationRunner>();
    }
}

public sealed class NeonWorkshopPromptValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        var tuning = FindFirstObjectByType<VehicleTuning>();
        var garage = GameObject.Find("Garage floor");
        var collider = garage == null ? null : garage.GetComponent<Collider>();
        var body = tuning == null ? null : tuning.GetComponent<Rigidbody>();
        var prompt = typeof(VehicleTuning).GetMethod("ShouldShowWorkshopPrompt", BindingFlags.Instance | BindingFlags.NonPublic);
        if (tuning == null || collider == null || body == null || prompt == null)
        { Finish(false, "vehicle, workshop collider or proximity predicate missing"); yield break; }

        Bounds bounds = collider.bounds;
        body.isKinematic = true;
        // These setup teleports exercise the proximity predicate, not driving or GUI rendering.
        Teleport(body, new Vector3(bounds.max.x + 100f, bounds.center.y + 1f, bounds.center.z));
        yield return null;
        if ((bool)prompt.Invoke(tuning, null) || tuning.TryOpenShop())
        { Finish(false, "far from workshop should not meet prompt proximity or open shop"); yield break; }

        Teleport(body, new Vector3(bounds.max.x + 2.5f, bounds.center.y + 1f, bounds.center.z));
        yield return null;
        bool approachPrompt = (bool)prompt.Invoke(tuning, null);
        bool approachOpen = tuning.TryOpenShop();
        if (!approachPrompt || approachOpen)
        { Finish(false, "approach visibility=" + approachPrompt + " shopOpen=" + approachOpen + " position=" + tuning.transform.position + " garageBounds=" + bounds); yield break; }

        Teleport(body, new Vector3(bounds.center.x, bounds.center.y + 1f, bounds.center.z));
        yield return new WaitForFixedUpdate();
        yield return new WaitForFixedUpdate();
        yield return null;
        if (!(bool)prompt.Invoke(tuning, null) || !tuning.TryOpenShop() || !tuning.ShopOpen || (bool)prompt.Invoke(tuning, null))
        { Finish(false, "stationary vehicle in workshop should open shop; position=" + tuning.transform.position + " velocity=" + body.linearVelocity + " garageBounds=" + bounds); yield break; }
        Teleport(body, new Vector3(bounds.max.x + 100f, bounds.center.y + 1f, bounds.center.z));
        yield return null;
        if (tuning.ShopOpen) { Finish(false, "shop did not close after leaving workshop"); yield break; }
        Finish(true, "far and near prompt predicate, shop opening and automatic closing");
    }

    private static void Teleport(Rigidbody body, Vector3 position)
    {
        // InGarage reads the Transform rather than Rigidbody.position. Update
        // both explicitly before waiting for the next frame and synchronizing.
        body.position = position;
        body.transform.position = position;
        Physics.SyncTransforms();
    }

    private static void Finish(bool pass, string detail)
    {
        Debug.Log("NEON WORKSHOP PROMPT " + (pass ? "PASS: " : "FAIL: ") + detail +
                  "; setup teleports, no driving or GUI rendering verification");
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
