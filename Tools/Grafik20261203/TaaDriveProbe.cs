using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;

// Read-only observer for a hard-link copy of the Windows player (Tools/Grafik20261203/run_probe_pc.py --observer).
// Grafik 2026-12-04, from Tools/Fahrzeuge20261203/ShadowDriveProbe.cs: TAA ghost behind the player car while driving.
// Drives one fleet car (NEON_SHADOW_CAR) by day with the game's own chase camera at 0, 30, 60 and 120 km/h, once with
// the old fixed history share (TaaHistoryMoving = TaaHistory, "Alt") and once with the speed-coupled share ("Neu"),
// and logs the blend factor URP received at each photo.
public sealed class TaaDriveProbe : MonoBehaviour
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
    YieldInstruction end;
    string output;
    PrototypeCarController car;
    Rigidbody body;
    float driveKmh = -1f;

    public static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-passanten") < 0) return;
        var owner = new GameObject("TAA drive probe");
        DontDestroyOnLoad(owner);
        owner.AddComponent<TaaDriveProbe>();
    }

    void FixedUpdate()
    {
        if (driveKmh < 0f || body == null) return;
        var v = car.transform.forward * (driveKmh / 3.6f); v.y = body.linearVelocity.y;
        body.linearVelocity = v;
        body.angularVelocity = new Vector3(body.angularVelocity.x, 0f, body.angularVelocity.z);
    }

    IEnumerator Settle(int frames) { for (int i = 0; i < frames; i++) yield return end; }

    void Shot(string label)
    {
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(output, label + ".png"), image.EncodeToPNG());
        Destroy(image);
    }

    IEnumerator Photo(string label) { yield return Settle(6); Shot(label); }

    void Status(string label)
    {
        var proxy = Type.GetType("NeonCarShadowProxy, Assembly-CSharp");
        object casting = proxy?.GetProperty("Casting", Any)?.GetValue(null), tris = proxy?.GetProperty("HullTriangles", Any)?.GetValue(null);
        var sun = RenderSettings.sun;
        int footprints = 0, footprintsOn = 0;
        foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true))
            if (r.name == "Contact shadow footprint") { footprints++; if (r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy) footprintsOn++; }
        var cam = Camera.main;
        Debug.Log("SHADOWDRIVE " + label + " kmh=" + car.SpeedKmh.ToString("F0", Inv) + " proxyCasting=" + casting + " hullTris=" + tris +
            " footprints=" + footprints + "/" + footprintsOn + " sunFwd=" + (sun ? sun.transform.forward.ToString("F2") : "-") +
            " sunShadows=" + (sun ? sun.shadows.ToString() : "-") + " camDist=" + (cam ? (cam.transform.position - car.transform.position).magnitude.ToString("F2", Inv) : "-") +
            " quality=" + QualitySettings.GetQualityLevel());
    }

    IEnumerator Drive(float kmh, Vector3 start, Quaternion heading, string label, int extraShots)
    {
        driveKmh = -1f;
        body.position = start; body.rotation = heading; car.transform.SetPositionAndRotation(start, heading);
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; Physics.SyncTransforms();
        yield return Settle(20);
        driveKmh = kmh;
        float until = Time.time + 1.6f;
        while (Time.time < until) yield return end;
        Status(label);
        Shot(label);
        for (int i = 0; i < extraShots; i++) { yield return end; Shot(label + "-" + (char)('b' + i)); }
        driveKmh = -1f;
        body.linearVelocity = Vector3.zero;
    }

    IEnumerator Start()
    {
        end = new WaitForEndOfFrame();
        Application.runInBackground = true;
        output = Environment.GetEnvironmentVariable("NEON_CAPTURE_OUTPUT");
        for (int i = 0; i < 55; i++) yield return null;
        car = FindFirstObjectByType<PrototypeCarController>();
        if (!car || !NeonSaveSystem.IsDiagnosticRun) throw new Exception("Protected production scene required");
        int quality = int.TryParse(Environment.GetEnvironmentVariable("NEON_SHADOW_QUALITY"), out int q) ? q : 5;
        QualitySettings.SetQualityLevel(quality, true); NeonGraphicsQuality.Apply(quality);
        NeonWeatherSettings.SetRain(false);
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", Any).Invoke(walker, null);
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) villa.LeaveVilla();
        Time.timeScale = 1;
        body = car.GetComponent<Rigidbody>();
        body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true;
        var traffic = FindAnyObjectByType<NeonDistrict.LivingCity.CityWorldTraffic>(); if (traffic != null) traffic.AutomaticPopulation = false;
        var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(-929.147f, 664.172f));
        var dir = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized;
        Vector3 origin = road.Position3D + Vector3.up * .75f;
        Quaternion heading = Quaternion.LookRotation(dir);
        body.position = origin; body.rotation = heading; car.transform.SetPositionAndRotation(origin, heading); Physics.SyncTransforms();
        FindFirstObjectByType<NeonWorldStreamer>().player = car.transform;
        yield return NeonWorldLoading.Prepare(origin);
        if (!NeonWorldLoading.Succeeded) throw new Exception(NeonWorldLoading.Error);
        NeonWorldLoading.DismissCover(); NeonWorldLoading.ClearGarageLaunchCover(); NeonLaunchCover.Hide();
        var city = FindAnyObjectByType<NeonCityLighting>();
        city.SetNight(false);
        double until = Time.realtimeSinceStartupAsDouble + 35;
        do { yield return null; } while (!city.SkyReflectionReady && Time.realtimeSinceStartupAsDouble < until);

        string id = Environment.GetEnvironmentVariable("NEON_SHADOW_CAR"); if (string.IsNullOrEmpty(id)) id = "porsche_911_gt2_rs";
        var selection = car.GetComponent<VillaVehicleSelection>();
        bool ok = (bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Any).Invoke(selection, new object[] { id, false });
        body.position = origin; body.rotation = heading; car.transform.SetPositionAndRotation(origin, heading); Physics.SyncTransforms();
        body.isKinematic = false;
        car.enabled = true; car.EngineRunning = true; car.ClearDriverInput();
        var follow = Camera.main.GetComponent<PrototypeFollowCamera>(); if (follow) follow.enabled = true;
        Debug.Log("SHADOWDRIVE car " + id + " ok=" + ok + " road=" + origin.ToString("F1") + " dir=" + dir.ToString("F2"));
        yield return Settle(30); yield return new WaitForSecondsRealtime(4f);   // donor parts, shadow hull (2 s stable)

        yield return Settle(90);
        var presentation = FindAnyObjectByType<NeonGraphicsPresentation>();
        var moving = typeof(NeonGraphicsPresentation).GetField("TaaHistoryMoving", Any);
        var history = typeof(NeonGraphicsPresentation).GetField("TaaHistory", Any);
        var data = Camera.main.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        float neu = (float)moving.GetValue(null), alt = (float)history.GetValue(null);
        foreach (var set in new[] { ("Alt", alt), ("Neu", neu) })
        {
            moving.SetValue(null, set.Item2);
            foreach (float kmh in new[] { 0f, 30f, 60f, 120f })
            {
                string label = set.Item1 + "-" + kmh.ToString("F0", Inv) + "kmh";
                yield return Drive(kmh, origin, heading, label, 0);
                Debug.Log("TAADRIVE " + label + " blend=" + data.taaSettings.baseBlendFactor.ToString("F2", Inv) + " mode=" + data.antialiasing);
            }
        }
        moving.SetValue(null, neu);
        Debug.Log("TaaDriveProbe COMPLETE");
        Application.Quit();
    }
}
