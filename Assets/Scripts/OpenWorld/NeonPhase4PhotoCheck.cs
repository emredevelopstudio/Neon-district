using System;
using System.Collections;
using System.IO;
using UnityEngine;

// Explicitly requested, player-only comparison survey. The camera and car are
// repositioned for stills; this is not a driving or performance test.
public sealed class NeonPhase4PhotoCheck : MonoBehaviour
{
    private string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-neon-phase4-photo");
        if (index < 0 || index + 1 >= args.Length) return;
        new GameObject("Phase 4 comparison photographs").AddComponent<NeonPhase4PhotoCheck>().output = args[index + 1];
    }
    private IEnumerator Start()
    {
        var car = FindFirstObjectByType<PrototypeCarController>();
        var camera = Camera.main;
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        var body = car == null ? null : car.GetComponent<Rigidbody>();
        var lighting = FindFirstObjectByType<NeonCityLighting>();
        if (car == null || camera == null || follow == null || body == null || lighting == null || string.IsNullOrWhiteSpace(output))
        { Debug.LogError("PHASE4 PHOTO: required component missing"); Application.Quit(1); yield break; }
        Directory.CreateDirectory(output);
        car.enabled = false;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.isKinematic = true;
        follow.enabled = false;
        lighting.SetNight(false);
        yield return Frame(car, body, camera, new Vector3(0,.8f,62), new Vector3(0,3.8f,54), new Vector3(0,1.6f,105), "01-strasse-haeuser.png");
        yield return Frame(car, body, camera, new Vector3(0,.8f,88), new Vector3(0,6f,78), new Vector3(0,0,105), "02-kreuzung.png");
        yield return Frame(car, body, camera, new Vector3(0,.8f,75), new Vector3(3,4.0f,58), new Vector3(17,3.5f,61), "03-gebaeude-nah.png");
        yield return Frame(car, body, camera, new Vector3(0,.8f,0), new Vector3(9,6.3f,-16), new Vector3(-17,2.5f,2), "04-werkstatt.png");
        // Separate views for the current villa exterior and the surrounding city.
        // Like the other survey frames, these positions only affect photo mode.
        yield return Frame(car, body, camera, new Vector3(0,.8f,0), new Vector3(18,10,-14), new Vector3(-18,3.2f,5), "06-villa-umgebung.png");
        yield return Frame(car, body, camera, new Vector3(0,.8f,75), new Vector3(65,65,25), new Vector3(0,0,105), "07-stadtuebersicht.png");
        // Fixed oblique view of the row on the north side of the crossing.
        yield return Frame(car, body, camera, new Vector3(0,.8f,88), new Vector3(35,7,90), new Vector3(48,5,120), "08-haeuserzeile.png");
        lighting.SetNight(true);
        yield return Frame(car, body, camera, new Vector3(0,.8f,70), new Vector3(0,3.8f,62), new Vector3(0,1.6f,105), "05-nachtstrasse.png");
        // Fixed view along the original road, where the Phase 4.3 visual mesh
        // is refined. Light diagnostic flags never alter this camera or car.
        yield return Frame(car, body, camera, new Vector3(0,.8f,0), new Vector3(0,3.8f,-10), new Vector3(0,1.5f,35), "09-nacht-werkstattstrasse.png");
        Debug.Log("PHASE4 PHOTO: nine player images complete; test teleports and fixed cameras: " + output);
        Application.Quit(0);
    }
    private IEnumerator Frame(PrototypeCarController car, Rigidbody body, Camera camera, Vector3 carPosition, Vector3 cameraPosition, Vector3 lookAt, string filename)
    {
        body.position = carPosition; body.rotation = Quaternion.identity;
        car.transform.SetPositionAndRotation(carPosition, Quaternion.identity);
        Physics.SyncTransforms();
        camera.transform.SetPositionAndRotation(cameraPosition, Quaternion.LookRotation(lookAt - cameraPosition, Vector3.up));
        yield return new WaitForSecondsRealtime(4f);
        ScreenCapture.CaptureScreenshot(Path.Combine(output, filename));
        yield return new WaitForSecondsRealtime(1f);
    }
}
