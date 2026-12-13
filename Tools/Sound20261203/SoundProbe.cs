using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

// Read-only observer for a hard-link copy of the Windows player (Tools/Tagesbild20261130/run_probe.py --observer).
// Sound 03.12.2026: drives the player car through launch/wheelspin, hard braking, a handbrake drift,
// then moves one traffic car past the camera at speed. Logs every audio layer (SOUNDPROBE lines),
// writes Sound-Verlauf.csv and a few photos.
public sealed class SoundProbe : MonoBehaviour
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    PrototypeCarController car;
    NeonDrivingSound sound;
    FieldInfo fThrottle, fSteer, fBrake, fHand;
    float gas, steer; bool brake, hand, drive;
    string output, phase = "start";
    readonly StringBuilder csv = new StringBuilder("t;phase;kmh;side;spin;lock;tyreVol;spinVol;burnVol;lockVol;chirps;whooshes;roarPlaying;roarVol;whooshVol;rms\n");
    float t0;
    readonly float[] buf = new float[512];

    public static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-passanten") < 0) return;
        var owner = new GameObject("Sound probe");
        DontDestroyOnLoad(owner);
        owner.AddComponent<SoundProbe>();
    }

    void LateUpdate()
    {
        if (!drive || car == null) return;
        fThrottle.SetValue(car, gas); fSteer.SetValue(car, steer); fBrake.SetValue(car, brake); fHand.SetValue(car, hand);
    }

    static string F(float v) => v.ToString("0.000", CultureInfo.InvariantCulture);

    float Rms(AudioSource s)
    {
        if (s == null || !s.isPlaying) return 0f;
        s.GetOutputData(buf, 0); double sum = 0; foreach (var x in buf) sum += x * x; return (float)Math.Sqrt(sum / buf.Length);
    }

    IEnumerator Sample(float seconds)
    {
        float end = Time.time + seconds;
        var passRoot = GameObject.Find("Neon traffic pass-by audio");
        while (Time.time < end)
        {
            int roarPlaying = 0; float roarVol = 0, whooshVol = 0, rms = 0;
            if (passRoot != null)
                foreach (var s in passRoot.GetComponentsInChildren<AudioSource>())
                {
                    rms += Rms(s);
                    if (!s.isPlaying) continue;
                    if (s.name.StartsWith("Traffic roar")) { roarPlaying++; roarVol = Mathf.Max(roarVol, s.volume); }
                    else whooshVol = Mathf.Max(whooshVol, s.volume);
                }
            foreach (var s in car.GetComponentsInChildren<AudioSource>()) rms += Rms(s);
            string Vol(string n) { var tr = car.transform.Find(n); var s = tr ? tr.GetComponent<AudioSource>() : null; return F(s && s.isPlaying ? s.volume : 0f); }
            string line = string.Join(";", F(Time.time - t0), phase, F(car.SpeedKmh), F(Get("sideLevel")), F(Get("spinLevel")), F(Get("lockLevel")),
                Vol("Tyre slip"), Vol("Tyre wheelspin"), Vol("Tyre burnout"), Vol("Tyre brake lock"),
                Chirps().ToString(), NeonTrafficPassBy.WhooshCount.ToString(), roarPlaying.ToString(), F(roarVol), F(whooshVol), F(rms));
            csv.Append(line).Append('\n');
            Debug.Log("SOUNDPROBE " + DateTime.Now.ToString("HH:mm:ss.fff") + " " + line);
            yield return new WaitForSeconds(.1f);
        }
    }

    IEnumerator Photo(string label)
    {
        yield return new WaitForEndOfFrame();
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(output, label + ".png"), image.EncodeToPNG());
        Destroy(image);
    }

    IEnumerator Start()
    {
        Application.runInBackground = true;
        output = Environment.GetEnvironmentVariable("NEON_CAPTURE_OUTPUT");
        for (int i = 0; i < 55; i++) yield return null;
        car = FindFirstObjectByType<PrototypeCarController>();
        if (!car || !NeonSaveSystem.IsDiagnosticRun) throw new Exception("Protected production scene required");
        NeonWeatherSettings.SetRain(false);
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", Any).Invoke(walker, null);
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) villa.LeaveVilla();
        Time.timeScale = 1;
        var body = car.GetComponent<Rigidbody>();
        body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true;
        // Longest straight stretch of a GPS route (real lanes), start 15 m into it.
        Vector3 origin = Vector3.zero, heading = Vector3.forward; float bestRun = 0;
        Vector3 from = new Vector3(0f, NeonOpenWorldRoads.RoadHeight + .8f, 100f);
        foreach (var to in new[] { new Vector2(0, 900), new Vector2(900, 100), new Vector2(-900, 100), new Vector2(0, -700), new Vector2(700, 700) })
        {
            var gps = new NeonGpsRoute();
            if (!gps.CalculateFastest(from, to, NeonGpsRoute.TargetLevel.Ground)) continue;
            var pts = gps.WorldPoints;
            for (int a = 0; a + 1 < pts.Count; a++)
            {
                Vector3 dir = pts[a + 1] - pts[a]; dir.y = 0; if (dir.sqrMagnitude < .01f) continue; dir.Normalize();
                int b = a + 1;
                while (b + 1 < pts.Count) { Vector3 d2 = pts[b + 1] - pts[b]; d2.y = 0; if (d2.sqrMagnitude > .01f && Vector3.Angle(dir, d2) > 3f) break; b++; }
                Vector3 span = pts[b] - pts[a]; span.y = 0;
                if (span.magnitude > bestRun) { bestRun = span.magnitude; origin = pts[a] + dir * 15f; heading = dir; }
            }
        }
        Debug.Log("SOUNDPROBE straight " + bestRun.ToString("F0") + " m at " + origin.ToString("F1") + " dir " + heading.ToString("F2"));
        if (bestRun < 250f) throw new Exception("no straight road found");
        origin.y = NeonOpenWorldRoads.RoadHeight + .82f;
        Quaternion rot = Quaternion.LookRotation(heading, Vector3.up);
        body.position = origin; body.rotation = rot; car.transform.SetPositionAndRotation(origin, rot); Physics.SyncTransforms();
        FindFirstObjectByType<NeonWorldStreamer>().player = car.transform;
        yield return NeonWorldLoading.Prepare(origin);
        if (!NeonWorldLoading.Succeeded) throw new Exception(NeonWorldLoading.Error);
        NeonWorldLoading.DismissCover(); NeonWorldLoading.ClearGarageLaunchCover(); NeonLaunchCover.Hide();
        if (Physics.Raycast(origin + Vector3.up * 5f, Vector3.down, out var ground, 20f)) origin.y = ground.point.y + .6f;
        body.position = origin; car.transform.SetPositionAndRotation(origin, rot); Physics.SyncTransforms();
        var selection = car.GetComponent<VillaVehicleSelection>();
        bool selected = (bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Any).Invoke(selection, new object[] { "bmw_m4_f82", false });
        car.ResetDrivetrainForVehicleSelection(); car.enabled = true; car.EngineRunning = true; car.ClearDriverInput();
        body.isKinematic = false;
        var assist = car.GetComponent<VehicleAssistSystem>(); if (assist != null) assist.SetAssists(false, false); // runtime only, not saved
        sound = car.GetComponent<NeonDrivingSound>();
        fThrottle = typeof(PrototypeCarController).GetField("throttle", Any); fSteer = typeof(PrototypeCarController).GetField("steering", Any);
        fBrake = typeof(PrototypeCarController).GetField("braking", Any); fHand = typeof(PrototypeCarController).GetField("handbraking", Any);
        Debug.Log("SOUNDPROBE selected=" + selected + " sound=" + (sound != null) +
                  " tyreClip=" + Clip("Tyre slip") + " spin=" + Clip("Tyre wheelspin") + " burnout=" + Clip("Tyre burnout") +
                  " lock=" + Clip("Tyre brake lock") + " chirp=" + Clip("Tyre chirp") +
                  " nitro=" + (sound.NitroSource && sound.NitroSource.clip ? sound.NitroSource.clip.name : "-") +
                  " nitroStart=" + (sound.NitroHissSource && sound.NitroHissSource.clip ? sound.NitroHissSource.clip.name : "-") +
                  " passby=" + (GameObject.Find("Neon traffic pass-by audio") != null));
        yield return new WaitForSeconds(2f);
        t0 = Time.time; drive = true;

        phase = "ruhe"; gas = 0; brake = true; yield return Sample(1f);
        // Launch with full throttle: wheelspin / burnout.
        phase = "anfahren"; brake = false; gas = 1f; StartCoroutine(PhotoAt(1.0f, "1-anfahren"));
        yield return Sample(3.5f);
        phase = "beschleunigen"; yield return SampleUntil(() => car.SpeedKmh > 95f, 6f);
        phase = "vollbremsung"; gas = 0; brake = true; StartCoroutine(PhotoAt(.6f, "2-vollbremsung"));
        yield return SampleUntil(() => car.SpeedKmh < 3f, 5f);
        phase = "beschleunigen2"; brake = false; gas = 1f; yield return SampleUntil(() => car.SpeedKmh > 60f, 6f);
        phase = "drift"; hand = true; steer = .7f; gas = .7f; StartCoroutine(PhotoAt(.8f, "3-drift"));
        yield return Sample(.9f);
        hand = false; gas = 1f; steer = -.5f; yield return Sample(1.6f);
        phase = "stopp"; gas = 0; steer = 0; brake = true; yield return SampleUntil(() => car.SpeedKmh < 2f, 5f);
        yield return Sample(1f);

        // Pass-by: move a traffic car past the camera at 100 km/h (camera at rest).
        phase = "vorbeifahrt";
        Vector3 fwd = car.transform.forward, side = car.transform.right; fwd.y = 0; fwd.Normalize(); side.y = 0; side.Normalize();
        Transform root = Grab();
        if (root != null)
        {
            Vector3 start = car.transform.position + side * -3.4f - fwd * 70f; start.y = car.transform.position.y - .3f;
            StartCoroutine(MoveCar(root, start, fwd, 100f / 3.6f, 5.2f));
            StartCoroutine(PhotoAt(2.35f, "4-vorbeifahrt"));
            yield return Sample(6f);
        }
        phase = "gegenverkehr";
        root = Grab();
        if (root != null)
        {
            Vector3 start = car.transform.position + side * 2.6f + fwd * 55f; start.y = car.transform.position.y - .3f;
            StartCoroutine(MoveCar(root, start, -fwd, 70f / 3.6f, 5.5f));
            yield return Sample(6.5f);
        }
        drive = false; car.ClearDriverInput();
        File.WriteAllText(Path.Combine(output, "Sound-Verlauf.csv"), csv.ToString());
        Debug.Log("SOUNDPROBE result chirps=" + Chirps() + " whooshes=" + NeonTrafficPassBy.WhooshCount + " lastWhooshVol=" + F(NeonTrafficPassBy.LastWhooshVolume));
        Debug.Log("SoundProbe COMPLETE");
    }

    float Get(string field) => (float)typeof(NeonDrivingSound).GetField(field, Any).GetValue(sound);
    int Chirps() => (int)typeof(NeonDrivingSound).GetMethod("get_ChirpCount", Any).Invoke(null, null);
    string Clip(string n) { var tr = car.transform.Find(n); var s = tr ? tr.GetComponent<AudioSource>() : null; return s && s.clip ? s.clip.name : "-"; }

    IEnumerator SampleUntil(Func<bool> done, float max)
    {
        float end = Time.time + max;
        while (!done() && Time.time < end) yield return Sample(.1f);
    }

    IEnumerator PhotoAt(float delay, string label) { yield return new WaitForSeconds(delay); yield return Photo(label); }

    readonly System.Collections.Generic.HashSet<Transform> used = new System.Collections.Generic.HashSet<Transform>();
    Transform Grab()
    {
        var cam = Camera.main.transform;
        NeonDistrict.LivingCity.CityVehiclePresentation best = null; float bestD = float.MaxValue;
        foreach (var p in FindObjectsByType<NeonDistrict.LivingCity.CityVehiclePresentation>(FindObjectsSortMode.None))
        {
            if (!p.isActiveAndEnabled) continue;
            var m = p.GetComponentInParent<NeonDistrict.LivingCity.CityNpcMotor>();
            Transform r = m != null ? m.transform : p.transform;
            float d = (p.transform.position - cam.position).sqrMagnitude;
            if (!used.Contains(r) && d < bestD) { bestD = d; best = p; }
        }
        Debug.Log("SOUNDPROBE traffic car " + (best ? best.ModelId : "none") + " at " + Mathf.Sqrt(bestD).ToString("F0") + " m");
        if (best == null) return null;
        var motor = best.GetComponentInParent<NeonDistrict.LivingCity.CityNpcMotor>();
        Transform root = motor != null ? motor.transform : best.transform;
        if (motor != null) motor.enabled = false;
        foreach (var rb in root.GetComponentsInChildren<Rigidbody>()) rb.isKinematic = true;
        foreach (var c in root.GetComponentsInChildren<Collider>()) c.enabled = false;
        used.Add(root);
        return root;
    }

    IEnumerator MoveCar(Transform root, Vector3 start, Vector3 dir, float speed, float seconds)
    {
        Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
        float t = 0;
        while (t < seconds) { root.SetPositionAndRotation(start + dir * speed * t, rot); t += Time.deltaTime; yield return null; }
    }
}
