using System;
using System.Collections;
using System.IO;
using UnityEngine;

// Optional visual smoke test; no effect in normal play. Its two explicit
// teleports are only for inspecting materials in the built player.
public sealed class NeonVisualCheck : MonoBehaviour
{
    private string outputDirectory;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-neon-visual-check");
        if (index < 0 || index + 1 >= args.Length) return;
        var obj = new GameObject("Temporary visual check");
        var test = obj.AddComponent<NeonVisualCheck>();
        test.outputDirectory = args[index + 1];
    }
    private IEnumerator Start()
    {
        var car = FindFirstObjectByType<PrototypeCarController>();
        var camera = Camera.main;
        if (car == null || camera == null || string.IsNullOrWhiteSpace(outputDirectory))
        {
            Debug.LogError("Visual check could not find the car, camera, or output directory.");
            Application.Quit(1);
            yield break;
        }
        Directory.CreateDirectory(outputDirectory);
        yield return new WaitForSecondsRealtime(3f);
        ScreenCapture.CaptureScreenshot(Path.Combine(outputDirectory, "01-werkstatt.png"));
        yield return new WaitForSecondsRealtime(1f);
        Move(car, camera, new Vector3(0f, 0.8f, 500f));
        yield return new WaitForSecondsRealtime(4f);
        ScreenCapture.CaptureScreenshot(Path.Combine(outputDirectory, "02-openworld-strasse.png"));
        yield return new WaitForSecondsRealtime(1f);
        Move(car, camera, new Vector3(-3000f, 0.8f, 3500f));
        yield return new WaitForSecondsRealtime(4f);
        ScreenCapture.CaptureScreenshot(Path.Combine(outputDirectory, "03-wald.png"));
        yield return new WaitForSecondsRealtime(2f);
        Debug.Log("Visual check screenshots saved to " + outputDirectory);
        Application.Quit(0);
    }
    private static void Move(PrototypeCarController car, Camera camera, Vector3 position)
    {
        var body = car.GetComponent<Rigidbody>();
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = position;
        body.rotation = Quaternion.identity;
        camera.transform.SetPositionAndRotation(position + new Vector3(0f, 3f, -7f), Quaternion.identity);
        Physics.SyncTransforms();
    }
}
