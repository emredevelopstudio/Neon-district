using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in still-image survey. Every frame uses a test teleport, a frozen car
// and a fixed camera; the chase/cockpit positions are approximations, not a
// test of the actual driving camera or of vehicle handling.
public sealed class NeonPhase44PhotoCheck : MonoBehaviour
{
    private string output;
    private bool forceLodOne;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-neon-phase44-photo");
        if (index < 0) return;
        bool forceLodOne = Array.IndexOf(args, "-neon-phase44-force-lod1") >= 0;
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity" ||
            index + 1 >= args.Length || Array.IndexOf(args, "-neon-phase4-photo") >= 0 ||
            Array.IndexOf(args, "-neon-phase4-lod-capture") >= 0 || Array.IndexOf(args, "-neon-player-test") >= 0 ||
            (forceLodOne && (Array.IndexOf(args, "-neon-phase44-row-lod") < 0 ||
                Array.IndexOf(args, "-neon-phase43-skip-row") >= 0)))
        {
            Debug.LogError("PHASE44 PHOTO: specify an output path, no other photo/driving test; forced LOD1 requires the experimental row and cannot skip it.");
            Application.Quit(1);
            return;
        }
        var survey = new GameObject("Phase 4.4 fixed camera survey").AddComponent<NeonPhase44PhotoCheck>();
        survey.output = args[index + 1];
        survey.forceLodOne = forceLodOne;
    }

    private IEnumerator Start()
    {
        var car = FindFirstObjectByType<PrototypeCarController>();
        var body = car == null ? null : car.GetComponent<Rigidbody>();
        var camera = Camera.main;
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        var lighting = FindFirstObjectByType<NeonCityLighting>();
        if (car == null || body == null || camera == null || follow == null || lighting == null || string.IsNullOrWhiteSpace(output))
        {
            Debug.LogError("PHASE44 PHOTO: car, camera, lighting or output unavailable.");
            Application.Quit(1);
            yield break;
        }

        Directory.CreateDirectory(output);
        Application.runInBackground = true;
        car.enabled = false;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.isKinematic = true;
        follow.enabled = false;
        lighting.SetNight(false);
        LODGroup forcedGroup = null;
        if (forceLodOne)
        {
            // The row belongs to an incrementally streamed chunk. A bounded
            // wait avoids accidentally capturing the original row before the
            // requested candidate has been installed.
            double deadline = Time.realtimeSinceStartupAsDouble + 15.0;
            GameObject row = null;
            while (Time.realtimeSinceStartupAsDouble < deadline)
            {
                row = GameObject.Find("Phase 4.3 northern street frontage");
                if (row != null && row.GetComponent<LODGroup>() != null &&
                    row.transform.Find("Phase44 experimental row LOD1") != null) break;
                yield return null;
            }
            forcedGroup = row == null ? null : row.GetComponent<LODGroup>();
            Transform candidate = row == null ? null : row.transform.Find("Phase44 experimental row LOD1");
            LOD[] levels = forcedGroup == null ? null : forcedGroup.GetLODs();
            if (forcedGroup == null || candidate == null || levels == null || levels.Length < 2 ||
                levels[1].renderers == null || levels[1].renderers.Length == 0)
            {
                Debug.LogError("PHASE44 PHOTO: requested experimental row LOD1 group unavailable; no images accepted.");
                Application.Quit(1);
                yield break;
            }
            foreach (Renderer renderer in levels[1].renderers)
                if (renderer == null || !renderer.transform.IsChildOf(candidate))
                {
                    Debug.LogError("PHASE44 PHOTO: LOD1 renderer does not belong to the requested experimental row; no images accepted.");
                    Application.Quit(1);
                    yield break;
                }
            forcedGroup.ForceLOD(1);
            Debug.Log("PHASE44 PHOTO: experimental row LOD1 forcibly selected for every image; this is not natural LOD switching or a performance measurement.");
        }

        // Cameras and targets are invariant across original/experimental runs.
        // The nearest frontal view exposes facade relief; later frames help
        // compare the same facade at different projected screen sizes.
        yield return Frame(car, body, camera, new Vector3(46f,.8f,105f), new Vector3(46f,5f,108f), new Vector3(46f,5f,125f), "01-zeile-nah.png");
        yield return Frame(car, body, camera, new Vector3(46f,.8f,100f), new Vector3(46f,6f,72f), new Vector3(46f,5f,125f), "02-zeile-mittel.png");
        yield return Frame(car, body, camera, new Vector3(46f,.8f,100f), new Vector3(46f,8f,15f), new Vector3(46f,5f,125f), "03-zeile-fern.png");
        yield return Frame(car, body, camera, new Vector3(0f,.8f,85f), new Vector3(0f,3.8f,77f), new Vector3(38f,3f,125f), "04-verfolgernah.png");
        yield return Frame(car, body, camera, new Vector3(0f,.8f,85f), new Vector3(-.36f,1.25f,84.95f), new Vector3(38f,3f,125f), "05-cockpitnah.png");
        yield return Frame(car, body, camera, new Vector3(0f,.8f,88f), new Vector3(0f,6f,78f), new Vector3(0f,0f,105f), "06-kreuzung.png");
        yield return Frame(car, body, camera, new Vector3(0f,.8f,88f), new Vector3(45f,32f,60f), new Vector3(46f,4f,125f), "07-zeile-erhoeht.png");
        yield return Frame(car, body, camera, new Vector3(0f,.8f,75f), new Vector3(65f,65f,25f), new Vector3(0f,0f,105f), "08-stadtuebersicht.png");
        if (forcedGroup != null) forcedGroup.ForceLOD(-1);
        Debug.Log("PHASE44 PHOTO PASS: eight fixed-camera frames; car frozen and test-teleported; approximate chase/cockpit viewpoints, not driving or FPS verification: " + output);
        Application.Quit(0);
    }

    private IEnumerator Frame(PrototypeCarController car, Rigidbody body, Camera camera,
        Vector3 carPosition, Vector3 cameraPosition, Vector3 lookAt, string filename)
    {
        body.position = carPosition;
        body.rotation = Quaternion.identity;
        car.transform.SetPositionAndRotation(carPosition, Quaternion.identity);
        Physics.SyncTransforms();
        camera.transform.SetPositionAndRotation(cameraPosition, Quaternion.LookRotation(lookAt - cameraPosition, Vector3.up));
        yield return new WaitForSecondsRealtime(4f);
        ScreenCapture.CaptureScreenshot(Path.Combine(output, filename));
        yield return new WaitForSecondsRealtime(1f);
        Debug.Log("PHASE44 PHOTO FRAME: " + filename + "; fixed camera and test teleport");
    }
}
