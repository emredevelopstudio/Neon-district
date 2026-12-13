using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

// Read-only observer (Tools/Tagesbild20261130/run_probe.py --observer), logo review 13.12.2026 round 3
// (owner: "Felgen und alles andere beim Auto anschauen, damit man nicht denkt, dass die Fahrzeuge Markenlogos klauen").
// Every fleet car by day: wheels close (front + rear left, right front), tyre sidewall, steering wheel, dashboard,
// seats seen from the dash, side, front and rear close, top views of bonnet and engine cover.
// Writes <id>-texturen.txt: every renderer with each material, its shader, its textures and whether it is drawn.
// NEON_PLATE_CARS="id,id" limits the cars, NEON_SHOTS="rad-vl,lenkrad" limits the shots.
public sealed class RundumProbe : MonoBehaviour
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly string[] Fleet = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82", "lamborghini_svj", "bugatti_chiron", "porsche_911_turbo_s",
        "bmw_m8_f92", "porsche_911_gt2_rs", "bmw_m5_f90", "nissan_skyline_rb26", "audi_r8_v10_gt", "ferrari_laferrari", "porsche_911_gt3_rs_992",
        "nissan_gtr_r35_nismo", "toyota_supra_a80", "mercedes_amg_gt63s", "bmw_m3_e46" };
    YieldInstruction end;
    Camera view;
    Vector3 eye, aim;
    float fov = 30;
    string output, shots;

    public static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-passanten") < 0) return;
        var owner = new GameObject("Rundum probe");
        DontDestroyOnLoad(owner);
        owner.AddComponent<RundumProbe>();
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
        if (!string.IsNullOrEmpty(shots) && !Array.Exists(shots.Split(','), s => label.EndsWith("-" + s, StringComparison.Ordinal))) yield break;
        yield return Settle(6);
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(output, label + ".png"), image.EncodeToPNG());
        Destroy(image);
        // F82 rim check: which mesh each rim renderer draws now and how many lettering points still stand above the lip cone
        foreach (var mf in FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
        {
            if (mf.name != "Mesh.329" && mf.name != "Mesh.016" || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            var v = mf.sharedMesh.vertices; int high = 0;
            foreach (var p in v)
            {
                float r = Mathf.Sqrt(p.y * p.y + p.z * p.z), deg = Mathf.Atan2(p.y, p.z) * Mathf.Rad2Deg; if (deg < 0f) deg += 360f;
                if (deg >= 112f && deg <= 175f && r >= .2165f && r <= .2345f) { float dev = Mathf.Abs(p.x) - (.03309f + .02723f * r); if (dev > .0002f && dev < .003f) high++; }
            }
            var mr = mf.GetComponent<Renderer>();
            Debug.Log("NEONRIM " + label + " " + mf.name + " in " + mf.transform.parent.name + " mesh=" + mf.sharedMesh.name + " " + v.Length + " #" + mf.sharedMesh.GetHashCode() + " high=" + high + " on=" + (mr && mr.enabled));
        }
    }

    IEnumerator Start()
    {
        end = new WaitForEndOfFrame();
        Application.runInBackground = true;
        output = Environment.GetEnvironmentVariable("NEON_CAPTURE_OUTPUT");
        shots = Environment.GetEnvironmentVariable("NEON_SHOTS");
        for (int i = 0; i < 55; i++) yield return null;
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (!car || !NeonSaveSystem.IsDiagnosticRun) throw new Exception("Protected production scene required");
        QualitySettings.SetQualityLevel(5, true); NeonGraphicsQuality.Apply(5);
        NeonWeatherSettings.SetRain(false);
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", Any).Invoke(walker, null);
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) villa.LeaveVilla();
        Time.timeScale = 1;
        var hud = car.GetComponent<PrototypeDrivingHUD>(); if (hud) hud.enabled = false;
        var body = car.GetComponent<Rigidbody>();
        body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true;
        var traffic = FindAnyObjectByType<NeonDistrict.LivingCity.CityWorldTraffic>(); if (traffic != null) traffic.AutomaticPopulation = false;
        Vector3 origin = new Vector3(3.5f, NeonOpenWorldRoads.RoadHeight + .82f, 100f);
        body.position = origin; body.rotation = Quaternion.identity; car.transform.SetPositionAndRotation(origin, Quaternion.identity); Physics.SyncTransforms();
        FindFirstObjectByType<NeonWorldStreamer>().player = car.transform;
        yield return NeonWorldLoading.Prepare(origin);
        if (!NeonWorldLoading.Succeeded) throw new Exception(NeonWorldLoading.Error);
        NeonWorldLoading.DismissCover(); NeonWorldLoading.ClearGarageLaunchCover(); NeonLaunchCover.Hide();
        body.position = origin; car.transform.SetPositionAndRotation(origin, Quaternion.identity); Physics.SyncTransforms();
        view = Camera.main;
        view.nearClipPlane = .02f;
        var follow = view.GetComponent<PrototypeFollowCamera>(); if (follow) follow.enabled = false;
        foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (canvas.renderMode != RenderMode.WorldSpace) canvas.enabled = false;
        var city = FindAnyObjectByType<NeonCityLighting>();
        city.SetNight(false);
        double until = Time.realtimeSinceStartupAsDouble + 35;
        do { yield return null; } while (!city.SkyReflectionReady && Time.realtimeSinceStartupAsDouble < until);

        var selection = car.GetComponent<VillaVehicleSelection>();
        var lamps = car.GetComponent<NeonVehicleLightingSystem>();
        var apply = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Any);
        string only = Environment.GetEnvironmentVariable("NEON_PLATE_CARS");
        int n = 0;
        foreach (string id in Fleet)
        {
            n++;
            if (!string.IsNullOrEmpty(only) && Array.IndexOf(only.Split(','), id) < 0) continue;
            bool ok = (bool)apply.Invoke(selection, new object[] { id, false });
            car.enabled = true; car.EngineRunning = false; car.ClearDriverInput();
            body.position = origin; car.transform.SetPositionAndRotation(origin, Quaternion.identity); Physics.SyncTransforms();
            yield return Settle(30); yield return new WaitForSecondsRealtime(3f);
            lamps.ResetForVehicleSelection(); lamps.RefreshLights();
            yield return Settle(10);
            Bounds all = new Bounds(car.transform.position, Vector3.zero);
            foreach (var r in car.GetComponentsInChildren<Renderer>())
                if (r.enabled && r.gameObject.activeInHierarchy && !(r is ParticleSystemRenderer) && r.bounds.size.magnitude < 8f) all.Encapsulate(r.bounds);
            Vector3 lo = car.transform.InverseTransformPoint(all.min), hi = car.transform.InverseTransformPoint(all.max);
            Dump(car.transform, id);
            // wheel centres in car space from the colliders (front = larger z)
            var wheels = new List<Vector3>();
            foreach (var w in car.GetComponentsInChildren<WheelCollider>(true))
            {
                w.GetWorldPose(out var p, out _);
                wheels.Add(car.transform.InverseTransformPoint(p));
            }
            Vector3 Wheel(bool front, bool left)
            {
                Vector3 best = new Vector3(left ? lo.x + .25f : hi.x - .25f, lo.y + .35f, front ? hi.z - .9f : lo.z + .9f); float score = float.MaxValue;
                foreach (var w in wheels)
                {
                    if ((w.z > 0) != front || (w.x < 0) != left) continue;
                    float s = Mathf.Abs(w.z); if (s < score) { score = s; best = w; }
                }
                return best;
            }
            Vector3 eyeLocal = follow != null ? follow.DriverEyeLocal : new Vector3(-.37f, .35f, -.2f);
            Debug.Log("RUNDUM car " + id + " ok=" + ok + " lo=" + lo.ToString("F2") + " hi=" + hi.ToString("F2") + " auge=" + eyeLocal.ToString("F2") + " raeder=" + wheels.Count);
            string tag = n.ToString("00") + "-" + id;
            Transform t = car.transform;
            IEnumerator Shot(string name, Vector3 e, Vector3 a, float f) { eye = t.TransformPoint(e); aim = t.TransformPoint(a); fov = f; return Photo(tag + "-" + name); }

            Vector3 fl = Wheel(true, true), rl = Wheel(false, true), fr = Wheel(true, false);
            yield return Shot("rad-vl", fl + new Vector3(-1.55f, .12f, .05f), fl, 30);
            yield return Shot("rad-hl", rl + new Vector3(-1.55f, .12f, -.05f), rl, 30);
            yield return Shot("rad-vr", fr + new Vector3(1.55f, .12f, .05f), fr, 30);
            // lower sidewall, where most tyre lettering sits
            yield return Shot("reifen", fl + new Vector3(-.85f, -.05f, .25f), fl + new Vector3(0f, -.1f, 0f), 28);
            // caliper seen between the spokes, low and from the front quarter
            yield return Shot("bremse", fl + new Vector3(-.75f, .05f, .55f), fl, 26);
            yield return Shot("lenkrad", eyeLocal, eyeLocal + new Vector3(0f, -.22f, .62f), 42);
            float centreX = eyeLocal.x * .1f;
            yield return Shot("cockpit", new Vector3(centreX, eyeLocal.y + .02f, eyeLocal.z - .15f), new Vector3(centreX, eyeLocal.y - .25f, eyeLocal.z + .9f), 72);
            yield return Shot("sitze", new Vector3(centreX, eyeLocal.y - .02f, eyeLocal.z + .55f), new Vector3(centreX, eyeLocal.y - .15f, eyeLocal.z - .6f), 78);
            yield return Shot("seite", new Vector3(-5.6f, .45f, (lo.z + hi.z) * .5f), new Vector3(0f, .1f, (lo.z + hi.z) * .5f), 30);
            yield return Shot("vorne-nah", new Vector3(.25f, .25f, hi.z + 1.7f), new Vector3(0f, -.05f, hi.z), 42);
            yield return Shot("hinten-nah", new Vector3(-.25f, .35f, lo.z - 1.9f), new Vector3(0f, 0f, lo.z), 42);
            yield return Shot("haube", new Vector3(-1.6f, hi.y + .9f, hi.z + 1.6f), new Vector3(0f, hi.y - .35f, hi.z - .7f), 40);
            yield return Shot("heck-oben", new Vector3(1.6f, hi.y + .9f, lo.z - 1.6f), new Vector3(0f, hi.y - .35f, lo.z + .9f), 40);
        }
        Debug.Log("RundumProbe COMPLETE");
        Application.Quit(0);
    }

    static readonly string[] TexProps = { "_BaseMap", "baseColorTexture", "_MainTex", "_BumpMap", "normalTexture", "_EmissionMap", "emissiveTexture", "_DetailAlbedoMap", "occlusionTexture", "metallicRoughnessTexture" };

    void Dump(Transform car, string id)
    {
        var text = new StringBuilder();
        foreach (var r in car.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) continue;
            var mats = r.sharedMaterials;
            Vector3 c = car.InverseTransformPoint(r.bounds.center), e = r.bounds.size;
            bool on = r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                text.Append(on ? "+ " : "- ").Append(c.x.ToString("F2")).Append(' ').Append(c.y.ToString("F2")).Append(' ').Append(c.z.ToString("F2"))
                    .Append(" size ").Append(Mathf.Max(e.x, Mathf.Max(e.y, e.z)).ToString("F2")).Append(" | ").Append(r.name).Append(" | ").Append(i).Append(" | ")
                    .Append(m ? m.name : "null").Append(" | ").Append(m && m.shader ? m.shader.name : "-");
                if (m)
                {
                    text.Append(" | pass=").Append(m.GetShaderPassEnabled("UniversalForward") || m.GetShaderPassEnabled("UniversalGBuffer") ? 1 : 0);
                    foreach (var p in TexProps)
                        if (m.HasProperty(p) && m.GetTexture(p) is Texture tx) text.Append(" | ").Append(p).Append('=').Append(tx.name).Append(' ').Append(tx.width).Append('x').Append(tx.height);
                }
                var mf = r.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh) text.Append(" | mesh=").Append(mf.sharedMesh.name).Append(' ').Append(mf.sharedMesh.vertexCount).Append(" #").Append(mf.sharedMesh.GetHashCode())
                    .Append(" in ").Append(r.transform.parent ? r.transform.parent.name : "-");
                text.Append('\n');
            }
        }
        File.WriteAllText(Path.Combine(output, id + "-texturen.txt"), text.ToString());
    }
}
