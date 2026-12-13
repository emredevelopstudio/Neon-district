using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in player screenshot comparison only; no effect in normal gameplay.
// Use -neon-phase4-lod-candidate -neon-phase4-lod-capture <output directory>.
// This freezes and teleports the car; it is not a driving or FPS test.
public sealed class NeonPhase4LodCapture : MonoBehaviour
{
    private string output;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-neon-phase4-lod-capture");
        if (index < 0) return;
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity" ||
            index + 1 >= args.Length || Array.IndexOf(args, "-neon-phase4-lod-candidate") < 0 ||
            Array.IndexOf(args, "-neon-phase4-photo") >= 0 || Array.IndexOf(args, "-neon-player-test") >= 0)
        {
            Debug.LogError("PHASE4 LOD CAPTURE: use an output path and -neon-phase4-lod-candidate in the open world; no other photo or driving test flags.");
            Application.Quit(1);
            return;
        }
        new GameObject("Phase 4 candidate LOD comparison").AddComponent<NeonPhase4LodCapture>().output = args[index + 1];
    }

    private IEnumerator Start()
    {
        var car = FindFirstObjectByType<PrototypeCarController>();
        var body = car == null ? null : car.GetComponent<Rigidbody>();
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        var camera = Camera.main;
        var lighting = FindFirstObjectByType<NeonCityLighting>();
        if (body == null || follow == null || camera == null || lighting == null || string.IsNullOrWhiteSpace(output) ||
            Resources.Load<GameObject>("Phase4BakedLod/ShowcaseBuildingsLOD") == null)
        {
            Debug.LogError("PHASE4 LOD CAPTURE: missing car, camera, lighting or candidate prefab.");
            Application.Quit(1);
            yield break;
        }
        Directory.CreateDirectory(output);
        Application.runInBackground = true;
        car.enabled = false;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.isKinematic = true;
        body.position = new Vector3(0f, .8f, 75f);
        body.rotation = Quaternion.identity;
        car.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms();
        follow.enabled = false;
        lighting.SetNight(false);
        Vector3 position = new Vector3(3f, 4f, 58f);
        camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(new Vector3(17f, 3.5f, 61f) - position));
        yield return new WaitForSecondsRealtime(4f);
        var block = GameObject.Find("Phase 4 modular workshop street");
        var groups = block == null ? null : block.GetComponentsInChildren<LODGroup>(true);
        if (groups == null || groups.Length != 5)
        {
            Debug.LogError("PHASE4 LOD CAPTURE: expected five loaded showcase LOD groups.");
            Application.Quit(1);
            yield break;
        }
        foreach (var group in groups)
            if (group.GetLODs().Length != 3)
            {
                Debug.LogError("PHASE4 LOD CAPTURE: loaded prefab is not the three-level candidate; capture aborted.");
                Application.Quit(1);
                yield break;
            }
        for (int level = 0; level < 3; level++)
        {
            foreach (var group in groups) group.ForceLOD(level);
            yield return new WaitForSecondsRealtime(1f);
            ScreenCapture.CaptureScreenshot(Path.Combine(output, "phase4-lod" + level + ".png"));
            yield return new WaitForSecondsRealtime(1f);
            Debug.Log("PHASE4 LOD CAPTURE: forced level " + level + "; fixed camera, car frozen and test-teleported; not a performance measurement.");
        }
        foreach (var group in groups) if (group != null) group.ForceLOD(-1);
        Debug.Log("PHASE4 LOD CAPTURE PASS: five groups, three forced LOD images; " + output);
        Application.Quit(0);
    }
}
