using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using NeonDistrict.LivingCity;

// Test-copy only: night photos of every car, glare on/off, front and rear.
[DefaultExecutionOrder(31000)]
public sealed class NeonLampGlareQa : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    PrototypeCarController car; NeonVehicleLightingSystem lamps; Camera view; NeonCityLighting city;
    Vector3 origin; string output; bool brake, reverse;
    readonly StringBuilder log = new StringBuilder();
    bool statesMode;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor) return;
        var args = Environment.GetCommandLineArgs(); int i = Array.IndexOf(args, "-neon-glare-qa");
        if (i < 0 || i + 1 >= args.Length) return;
        var qa = new GameObject("Glare placement QA").AddComponent<NeonLampGlareQa>();
        qa.output = Path.GetFullPath(args[i + 1]);
    }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output); Application.runInBackground = true;
        var run = Run();
        while (true)
        {
            bool more; object next = null;
            try { more = run.MoveNext(); if (more) next = run.Current; }
            catch (Exception e) { File.WriteAllText(Path.Combine(output, "FAILED.txt"), e.ToString()); Application.Quit(1); yield break; }
            if (!more) break;
            yield return next;
        }
        File.WriteAllText(Path.Combine(output, "DONE.txt"), log.ToString());
        Application.Quit(0);
    }
    void LateUpdate()
    {
        foreach (var m in FindObjectsByType<CityNpcMotor>(FindObjectsSortMode.None)) m.gameObject.SetActive(false);
        if (car == null || lamps == null) return;
        typeof(PrototypeCarController).GetField("braking", Private).SetValue(car, brake);
        typeof(PrototypeCarController).GetField("displayReverse", Private).SetValue(car, reverse);
        lamps.RefreshLights();
    }
    IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
    IEnumerator Photo(string name)
    {
        yield return new WaitForEndOfFrame(); var image = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG()); Destroy(image);
    }
    IEnumerator Pair(string name)
    {
        NeonLampGlare.Hidden = false; yield return Frames(3); yield return Photo(name + "-glare");
        NeonLampGlare.Hidden = true; yield return Frames(3); yield return Photo(name + "-plain");
        NeonLampGlare.Hidden = false;
    }
    void Look(Vector3 eye, Vector3 target, float fov) { view.fieldOfView = fov; view.transform.SetPositionAndRotation(origin + eye, Quaternion.LookRotation(target - eye)); }
    // Close-ups of the left headlamp and left rear lamp at night.
    IEnumerator Close(string id, Transform root)
    {
        brake = false; yield return Frames(4);
        foreach (bool front in new[] { true, false })
        {
            if (!NeonLampGlare.TryLampCentre(root, front, true, out Vector3 c)) { log.AppendLine(id + ";no " + (front ? "front" : "rear") + " lamp centre"); continue; }
            Vector3 eye = c + new Vector3(-.5f, .18f, front ? 1.45f : -1.45f);
            view.fieldOfView = 28; view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(c - eye));
            yield return Pair(id + (front ? "-closefront" : "-closerear"));
        }
    }
    // Complete lamp-state acceptance of one player car (day and night).
    IEnumerator States(string id, float length)
    {
        float f = length * .5f;
        Vector3 frontEye = new Vector3(-1.6f, .95f, f + 3.6f), frontAim = new Vector3(0, .62f, f - .3f);
        Vector3 rearEye = new Vector3(1.6f, 1.0f, -f - 3.6f), rearAim = new Vector3(0, .72f, -f + .3f);
        Vector3 sideEye = new Vector3(-5.2f, 1.0f, .4f), sideAim = new Vector3(0, .55f, 0);
        brake = reverse = false;
        // Day: lights off (engine off), then daytime running lights.
        city.SetNight(false); yield return Reflections();
        lamps.ResetForVehicleSelection(); car.EngineRunning = false; yield return Frames(6);
        Look(frontEye, frontAim, 42); yield return Photo(id + "-s01-tag-aus");
        car.EngineRunning = true; yield return Frames(6);
        yield return Photo(id + "-s02-tag-tagfahrlicht");
        // Night: parking light, low beam front/side/close, high beam.
        city.SetNight(true); yield return Reflections();
        lamps.ResetForVehicleSelection(); lamps.SetParkingLights(true); yield return Frames(8);
        Look(frontEye, frontAim, 42); yield return Photo(id + "-s03-nacht-standlicht");
        lamps.SetParkingLights(false); lamps.SetControls(false, false, false, true, false); yield return Frames(8);
        yield return Photo(id + "-s04-nacht-abblendlicht");
        Look(sideEye, sideAim, 46); yield return Photo(id + "-s05-nacht-seite");
        if (NeonLampGlare.TryLampCentre(car.transform, true, true, out Vector3 c))
        {
            Vector3 eye = c + new Vector3(-.5f, .18f, 1.45f);
            view.fieldOfView = 28; view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(c - eye));
            yield return Photo(id + "-s06-nacht-scheinwerfer-nah");
        }
        lamps.SetControls(false, false, false, false, true); yield return Frames(8);
        Look(frontEye, frontAim, 42); yield return Photo(id + "-s07-nacht-fernlicht");
        lamps.SetControls(false, false, false, false, true); yield return Frames(4);
        // Rear: tail close-up, brake, indicator front and rear, reverse.
        if (NeonLampGlare.TryLampCentre(car.transform, false, true, out Vector3 r))
        {
            Vector3 eye = r + new Vector3(-.5f, .18f, -1.45f);
            view.fieldOfView = 28; view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(r - eye));
            yield return Photo(id + "-s08-nacht-ruecklicht-nah");
            brake = true; yield return Frames(8);
            yield return Photo(id + "-s08b-nacht-bremse-nah");
        }
        brake = true; yield return Frames(8);
        Look(rearEye, rearAim, 42); yield return Photo(id + "-s09-nacht-bremse");
        // Straight from behind: both lamps and the third brake light.
        Look(new Vector3(0f, 1.15f, -f - 4.6f), new Vector3(0f, .75f, -f + .3f), 38); yield return Photo(id + "-s09b-nacht-bremse-hinten");
        brake = false; yield return Frames(4);
        lamps.SetControls(true, false, false, false, false);
        yield return new WaitForSeconds(1.5f);
        Look(frontEye, frontAim, 42); yield return BlinkLit(); yield return Photo(id + "-s10-nacht-blinker-vorne");
        Look(rearEye, rearAim, 42); yield return BlinkLit(); yield return Photo(id + "-s11-nacht-blinker-hinten");
        lamps.SetControls(true, false, false, false, false); yield return Frames(4);
        reverse = true; yield return Frames(10);
        yield return Photo(id + "-s12-nacht-rueckfahrlicht");
        reverse = false; yield return Frames(4);
        // Wet road at night with low beam.
        NeonWeatherSettings.SetRainPercent(60); NeonWeatherSettings.SetRain(true);
        var weather = NeonWeatherSystem.Instance;
        if (weather != null) typeof(NeonWeatherSystem).GetField("<SurfaceWetness>k__BackingField", Private)?.SetValue(weather, .8f);
        yield return new WaitForSeconds(1.2f);
        Look(frontEye, frontAim, 42); yield return Photo(id + "-s13-nacht-regen");
        NeonWeatherSettings.SetRain(false);
        if (weather != null) typeof(NeonWeatherSystem).GetField("<SurfaceWetness>k__BackingField", Private)?.SetValue(weather, 0f);
        lamps.ResetForVehicleSelection(); lamps.SetControls(false, false, false, true, false); yield return Frames(3);
    }
    // Wait for the middle of an indicator on-phase (a sweep is complete).
    IEnumerator BlinkLit()
    {
        for (int i = 0; i < 240; i++)
        {
            float phase = NeonVehicleLightProfile.BlinkPhase;
            if (phase > .32f && phase < .45f) break;
            yield return null;
        }
    }
    IEnumerator Reflections()
    {
        double until = Time.realtimeSinceStartupAsDouble + 35; do { yield return null; } while (!city.SkyReflectionReady && Time.realtimeSinceStartupAsDouble < until);
        yield return Frames(3);
    }
    // Parking/position lights (light switch first step): close-up and 3/4.
    IEnumerator Parking(string id, float length)
    {
        brake = false; lamps.SetParkingLights(true); yield return Frames(8);
        if (NeonLampGlare.TryLampCentre(car.transform, true, true, out Vector3 c))
        {
            Vector3 eye = c + new Vector3(-.5f, .18f, 1.45f);
            view.fieldOfView = 28; view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(c - eye));
            yield return Pair(id + "-parkclose");
        }
        float f = length * .5f;
        Look(new Vector3(-1.5f, .95f, f + 3.4f), new Vector3(0, .62f, f - .3f), 42); yield return Pair(id + "-park");
        lamps.SetParkingLights(false); lamps.SetControls(false, false, false, true, false); yield return Frames(3);
    }
    IEnumerator Shots(string id, float length)
    {
        float f = length * .5f;
        brake = false; yield return Frames(4);
        Look(new Vector3(-1.5f, .95f, f + 3.4f), new Vector3(0, .62f, f - .3f), 42); yield return Pair(id + "-front");
        Look(new Vector3(0f, 1.0f, f + 9f), new Vector3(0, .6f, f), 32); yield return Pair(id + "-frontfar");
        brake = true; yield return Frames(4);
        Look(new Vector3(1.5f, 1.0f, -f - 3.4f), new Vector3(0, .72f, -f + .3f), 42); yield return Pair(id + "-rear");
        brake = false;
    }
    IEnumerator Run()
    {
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        for (int i = 0; i < 65; i++) yield return null;
        QualitySettings.SetQualityLevel(5, true); NeonGraphicsQuality.Apply(5);
        NeonWeatherSettings.SetRain(false);
        car = FindAnyObjectByType<PrototypeCarController>();
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", Private).Invoke(walker, null);
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) villa.LeaveVilla();
        Time.timeScale = 1;
        var traffic = FindAnyObjectByType<CityWorldTraffic>(); if (traffic != null) traffic.AutomaticPopulation = false;
        var workshop = FindAnyObjectByType<CitySimulation>(); if (workshop != null) workshop.AutomaticPopulation = false;
        var body = car.GetComponent<Rigidbody>(); body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true;
        car.enabled = true; car.EngineRunning = true;
        origin = new Vector3(3.5f, NeonOpenWorldRoads.RoadHeight + .82f, 100f);
        body.position = origin; body.rotation = Quaternion.identity; car.transform.SetPositionAndRotation(origin, Quaternion.identity); Physics.SyncTransforms();
        yield return NeonWorldLoading.Prepare(origin);
        foreach (var ambient in FindObjectsByType<CityVehiclePresentation>(FindObjectsSortMode.None)) ambient.gameObject.SetActive(false);
        var follow = FindAnyObjectByType<PrototypeFollowCamera>(); follow.enabled = false; view = follow.GetComponent<Camera>(); view.enabled = true; view.targetTexture = null;
        city = FindAnyObjectByType<NeonCityLighting>();
        var selection = car.GetComponent<VillaVehicleSelection>(); lamps = car.GetComponent<NeonVehicleLightingSystem>();
        city.SetNight(true);
        double until = Time.realtimeSinceStartupAsDouble + 35; do { yield return null; } while (!city.SkyReflectionReady && Time.realtimeSinceStartupAsDouble < until);
        var args = Environment.GetCommandLineArgs(); int only = Array.IndexOf(args, "-neon-glare-only");
        string[] filter = only >= 0 && only + 1 < args.Length ? args[only + 1].Split(',') : null;
        bool skipPlayer = Array.IndexOf(args, "-neon-glare-traffic-only") >= 0;
        statesMode = Array.IndexOf(args, "-neon-glare-states") >= 0;
        if (!skipPlayer)
        foreach (string id in GarageVehicleCollection.StandardFleetIds)
        {
            if (filter != null && Array.IndexOf(filter, id) < 0) continue;
            File.WriteAllText(Path.Combine(output, "progress.txt"), id);
            if (!(bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private).Invoke(selection, new object[] { id, false })) { log.AppendLine(id + ";selection failed"); continue; }
            car.enabled = true; car.EngineRunning = true; car.ClearDriverInput();
            yield return Frames(4); lamps.ResetForVehicleSelection(); lamps.SetControls(false, false, false, true, false);
            yield return Frames(3);
            Bounds b = new Bounds(car.transform.position, Vector3.zero);
            foreach (var r in car.GetComponentsInChildren<Renderer>()) if (r.enabled && r.gameObject.activeInHierarchy && !(r is ParticleSystemRenderer)) b.Encapsulate(r.bounds);
            float length = Mathf.Clamp(b.size.z, 3.8f, 5.6f);
            log.AppendLine(id + ";length=" + length.ToString("F2") + ";" + NeonLampGlare.DescribeSources(car.transform));
            if (statesMode) { yield return States(id, length); continue; }
            yield return Shots(id, length);
            yield return Close(id, car.transform);
            yield return Parking(id, length);
        }
        foreach (var r in car.GetComponentsInChildren<Renderer>()) r.enabled = false;
        lamps.ResetForVehicleSelection();
        body.position = origin + Vector3.right * 30; car.transform.position = body.position; Physics.SyncTransforms();
        foreach (string id in CityTrafficVehicleCatalog.Ids)
        {
            if (filter != null && Array.IndexOf(filter, id) < 0) continue;
            File.WriteAllText(Path.Combine(output, "progress.txt"), id);
            var root = new GameObject("Glare QA " + id); root.transform.position = origin;
            var trafficView = CityVehiclePresentation.Create(root.transform, id, 4, 1.8f);
            trafficView.Apply(0, 0, false, 0, false); yield return Frames(4);
            log.AppendLine(id + ";" + NeonLampGlare.DescribeSources(root.transform));
            Look(new Vector3(-1.5f, .95f, 2f + 3.4f), new Vector3(0, .62f, 1.7f), 42); yield return Pair(id + "-front");
            Look(new Vector3(0f, 1.0f, 2f + 9f), new Vector3(0, .6f, 2f), 32); yield return Pair(id + "-frontfar");
            trafficView.Apply(0, 0, true, 0, false); yield return Frames(4);
            Look(new Vector3(1.5f, 1.0f, -2f - 3.4f), new Vector3(0, .72f, -1.7f), 42); yield return Pair(id + "-rear");
            if (statesMode)
            {
                trafficView.Apply(0, 0, false, -1, false); yield return BlinkLit(); yield return Photo(id + "-s11-nacht-blinker-hinten");
                Look(new Vector3(-1.5f, .95f, 2f + 3.4f), new Vector3(0, .62f, 1.7f), 42); yield return BlinkLit(); yield return Photo(id + "-s10-nacht-blinker-vorne");
                trafficView.Apply(0, 0, false, 0, true); yield return Frames(4);
                Look(new Vector3(1.5f, 1.0f, -2f - 3.4f), new Vector3(0, .72f, -1.7f), 42); yield return Photo(id + "-s12-nacht-rueckfahrlicht");
            }
            yield return Close(id, root.transform);
            Destroy(root); yield return Frames(2);
        }
    }
}
