using System;
using System.Collections;
using System.IO;
using UnityEngine;

// Read-only observer (Tools/Tagesbild20261130/run_probe.py --observer): puts the player's car on a few roads of the
// map and photographs it from the chase position by day and by night, HUD left on. For the release review 13.12.2026.
public sealed class TourProbe : MonoBehaviour
{
    YieldInstruction end;
    Camera view;
    Vector3 eye, aim;
    float fov = 58;
    string output;

    public static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-passanten") < 0) return;
        var owner = new GameObject("Tour probe");
        DontDestroyOnLoad(owner);
        owner.AddComponent<TourProbe>();
    }

    void LateUpdate()
    {
        if (!view) return;
        view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim - eye));
        view.fieldOfView = fov;
    }

    IEnumerator Settle(int frames) { for (int i = 0; i < frames; i++) yield return end; }

    IEnumerator Photo(string label)
    {
        yield return Settle(8);
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(output, label + ".png"), image.EncodeToPNG());
        Destroy(image);
    }

    IEnumerator Start()
    {
        end = new WaitForEndOfFrame();
        Application.runInBackground = true;
        output = Environment.GetEnvironmentVariable("NEON_CAPTURE_OUTPUT");
        for (int i = 0; i < 55; i++) yield return null;
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (!car || !NeonSaveSystem.IsDiagnosticRun) throw new Exception("Protected production scene required");
        QualitySettings.SetQualityLevel(5, true); NeonGraphicsQuality.Apply(5);
        NeonWeatherSettings.SetRain(false);
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).Invoke(walker, null);
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) villa.LeaveVilla();
        Time.timeScale = 1;
        var body = car.GetComponent<Rigidbody>();
        var city = FindAnyObjectByType<NeonCityLighting>();
        var spots = new[] { new Vector2(3.5f, 100f), new Vector2(480f, -662f), new Vector2(-929.147f, 664.172f), new Vector2(-300f, -300f), new Vector2(900f, 400f) };
        int n = 0;
        foreach (var spot in spots)
        {
            n++;
            var road = NeonExactRoadLayout.Shared.Nearest(spot);
            var dir = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized;
            var pos = road.Position3D + Vector3.up * .95f;
            view = null;
            car.enabled = false; body.isKinematic = true;
            body.position = pos; car.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir)); Physics.SyncTransforms();
            FindFirstObjectByType<NeonWorldStreamer>().player = car.transform;
            yield return NeonWorldLoading.Prepare(pos);
            if (!NeonWorldLoading.Succeeded) throw new Exception(NeonWorldLoading.Error);
            NeonWorldLoading.DismissCover(); NeonWorldLoading.ClearGarageLaunchCover(); NeonLaunchCover.Hide();
            body.position = pos; car.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir)); Physics.SyncTransforms();
            body.isKinematic = false; body.linearVelocity = body.angularVelocity = Vector3.zero; car.enabled = true;
            yield return Settle(120);
            view = Camera.main;
            var follow = view.GetComponent<PrototypeFollowCamera>(); if (follow) follow.enabled = false;
            Vector3 p = car.transform.position, f = car.transform.forward;
            eye = p - f * 6.8f + Vector3.up * 2.1f; aim = p + f * 5f + Vector3.up * .7f; fov = 58;
            city.SetNight(false); yield return new WaitForSecondsRealtime(2f);
            yield return Photo(n.ToString("00") + "-tag");
            city.SetNight(true); yield return new WaitForSecondsRealtime(2.5f);
            yield return Photo(n.ToString("00") + "-nacht");
            city.SetNight(false);
            if (follow) follow.enabled = true;
            Debug.Log("TOUR spot " + n + " at " + p);
        }
        Debug.Log("TourProbe COMPLETE");
        Application.Quit(0);
    }
}
