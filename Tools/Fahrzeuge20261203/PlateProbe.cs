using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

// Read-only observer for a hard-link copy of the Windows player (Tools/Tagesbild20261130/run_probe.py --observer).
// Selects every fleet car in turn, photographs it straight from the front and the rear by day and writes
// <id>-teile.txt: every renderer near the front/rear centre (plate candidates) with car-space bounds, mesh and materials.
// NEON_PLATE_CARS="id,id" limits the cars; NEON_PLATE_NIGHT=1 adds night shots with tail lights on.
public sealed class PlateProbe : MonoBehaviour
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly string[] Fleet = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82", "lamborghini_svj", "bugatti_chiron", "porsche_911_turbo_s",
        "bmw_m8_f92", "porsche_911_gt2_rs", "bmw_m5_f90", "nissan_skyline_rb26", "audi_r8_v10_gt", "ferrari_laferrari", "porsche_911_gt3_rs_992",
        "nissan_gtr_r35_nismo", "toyota_supra_a80", "mercedes_amg_gt63s", "bmw_m3_e46" };
    YieldInstruction end;
    Camera view;
    Vector3 eye, aim;
    float fov = 30;
    string output;

    public static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-passanten") < 0) return;
        var owner = new GameObject("Plate probe");
        DontDestroyOnLoad(owner);
        owner.AddComponent<PlateProbe>();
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
        yield return Settle(6);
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
        bool night = Environment.GetEnvironmentVariable("NEON_PLATE_NIGHT") == "1";
        bool close = Environment.GetEnvironmentVariable("NEON_PLATE_CLOSE") == "1";
        int n = 0;
        foreach (string id in Fleet)
        {
            n++;
            if (!string.IsNullOrEmpty(only) && Array.IndexOf(only.Split(','), id) < 0) continue;
            bool ok = (bool)apply.Invoke(selection, new object[] { id, false });
            car.enabled = true; car.EngineRunning = false; car.ClearDriverInput();
            body.position = origin; car.transform.SetPositionAndRotation(origin, Quaternion.identity); Physics.SyncTransforms();
            // donor parts (GLB cabins, E46/R34 bodies) come a little later
            yield return Settle(30); yield return new WaitForSecondsRealtime(2.5f);
            lamps.ResetForVehicleSelection(); lamps.RefreshLights();
            yield return Settle(10);
            var holder = car.transform.Find("Selected car - " + id);
            Bounds all = new Bounds(car.transform.position, Vector3.zero);
            foreach (var r in car.GetComponentsInChildren<Renderer>())
                if (r.enabled && r.gameObject.activeInHierarchy && !(r is ParticleSystemRenderer) && r.bounds.size.magnitude < 8f) all.Encapsulate(r.bounds);
            Vector3 lo = car.transform.InverseTransformPoint(all.min), hi = car.transform.InverseTransformPoint(all.max);
            Debug.Log("PLATE car " + id + " ok=" + ok + " holder=" + (holder != null) + " lo=" + lo.ToString("F2") + " hi=" + hi.ToString("F2"));
            Dump(car.transform, id, lo, hi);
            string tag = n.ToString("00") + "-" + id;
            eye = car.transform.TransformPoint(new Vector3(0f, .55f, hi.z + 3.3f)); aim = car.transform.TransformPoint(new Vector3(0f, .1f, hi.z)); fov = 30;
            yield return Photo(tag + "-vorne");
            eye = car.transform.TransformPoint(new Vector3(0f, .55f, lo.z - 3.3f)); aim = car.transform.TransformPoint(new Vector3(0f, .1f, lo.z)); fov = 30;
            yield return Photo(tag + "-hinten");
            if (close) foreach (var plate in Plates(holder)) { Close(plate); yield return Photo(tag + "-nah-" + plate.name.Substring(plate.name.LastIndexOf(' ') + 1)); }
            if (night)
            {
                city.SetNight(true); yield return new WaitForSecondsRealtime(1.5f);
                car.EngineRunning = true; lamps.SetControls(false, false, false, true, false); yield return Settle(10);
                eye = car.transform.TransformPoint(new Vector3(0f, .55f, lo.z - 3.3f)); aim = car.transform.TransformPoint(new Vector3(0f, .1f, lo.z)); fov = 30;
                yield return Photo(tag + "-hinten-nacht");
                foreach (var plate in Plates(holder)) if (plate.name.EndsWith("hinten")) { Close(plate); yield return Photo(tag + "-nah-hinten-nacht"); }
                lamps.ResetForVehicleSelection(); car.EngineRunning = false;
                city.SetNight(false); yield return new WaitForSecondsRealtime(1.5f);
            }
        }
        // Parked display copies (model bottom at 0 instead of -0.7), as the villa garage builds them.
        if (Environment.GetEnvironmentVariable("NEON_PLATE_DISPLAY") == "1")
        {
            body.position = origin + new Vector3(0f, 0f, 40f); car.transform.position = body.position; Physics.SyncTransforms();
            float ground = origin.y - .82f;
            if (Physics.Raycast(origin + Vector3.up * 5f, Vector3.down, out var hit, 20f)) ground = hit.point.y;
            var loadAsset = typeof(VillaVehicleSelection).GetMethod("LoadVisualAsset", Any);
            var create = typeof(VillaVehicleSelection).GetMethod("CreateStaticDisplay", Any);
            n = 0;
            foreach (string id in Fleet)
            {
                n++;
                if (!string.IsNullOrEmpty(only) && Array.IndexOf(only.Split(','), id) < 0) continue;
                var asset = loadAsset.Invoke(null, new object[] { id }) as GameObject;
                var display = asset == null ? null : create.Invoke(null, new object[] { asset, "Villa parked - " + id, id, false }) as GameObject;
                if (display == null) { Debug.Log("PLATE display " + id + " fehlt"); continue; }
                display.transform.position = new Vector3(origin.x, ground, origin.z);
                display.AddComponent<NeonParkedVehicleDetail>().Configure(id);
                yield return Settle(20); yield return new WaitForSecondsRealtime(3f);
                string tag = n.ToString("00") + "-" + id + "-geparkt";
                foreach (var plate in Plates(display.transform)) { Close(plate); yield return Photo(tag + "-nah-" + plate.name.Substring(plate.name.LastIndexOf(' ') + 1)); }
                if (Environment.GetEnvironmentVariable("NEON_PLATE_OVERVIEW") == "1")
                {
                    var dt = display.transform; fov = 34;
                    eye = dt.TransformPoint(new Vector3(2.6f, 1.3f, -4.6f)); aim = dt.TransformPoint(new Vector3(0f, .55f, 0f)); yield return Photo(tag + "-ueberblick-hinten");
                    eye = dt.TransformPoint(new Vector3(-2.8f, 1.2f, 4.4f)); aim = dt.TransformPoint(new Vector3(0f, .55f, 0f)); yield return Photo(tag + "-ueberblick-vorne");
                    eye = dt.TransformPoint(new Vector3(-5.2f, .7f, 0f)); aim = dt.TransformPoint(new Vector3(0f, .45f, 0f)); yield return Photo(tag + "-ueberblick-seite");
                }
                Destroy(display);
                yield return Settle(5);
            }
        }
        Debug.Log("PlateProbe COMPLETE");
        Application.Quit(0);
    }

    static System.Collections.Generic.List<Transform> Plates(Transform holder)
    {
        var list = new System.Collections.Generic.List<Transform>();
        if (holder != null)
            foreach (var t in holder.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("NEONDISTRICT Kennzeichen", StringComparison.Ordinal) && t.GetComponent<Renderer>() != null) list.Add(t);
        return list;
    }

    // 1.6 m in front of the plate, slightly from above and from the side
    void Close(Transform plate)
    {
        aim = plate.position;
        eye = plate.position + plate.forward * 1.6f + Vector3.up * .25f + plate.right * .35f;
        fov = 24;
    }

    static readonly string[] Words ={ "plate", "licen", "kennz", "number", "regist", "schild", "nummer", "matric", "targa" };

    static bool Named(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        s = s.ToLowerInvariant();
        foreach (var w in Words) if (s.Contains(w)) return true;
        return false;
    }

    // Every renderer whose bounds touch the front or rear 0.45 m within 0.6 m of the centre line, plus every
    // renderer, mesh or material with a plate-like name anywhere.
    void Dump(Transform car, string id, Vector3 lo, Vector3 hi)
    {
        var text = new StringBuilder();
        text.Append(id).Append(" lo=").Append(lo.ToString("F3")).Append(" hi=").Append(hi.ToString("F3")).Append('\n');
        foreach (var r in car.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) continue;
            var mf = r.GetComponent<MeshFilter>();
            Mesh mesh = mf ? mf.sharedMesh : r is SkinnedMeshRenderer s ? s.sharedMesh : null;
            bool named = Named(r.name) || (mesh && Named(mesh.name));
            foreach (var m in r.sharedMaterials) if (m && Named(m.name)) named = true;
            Vector3 a = car.InverseTransformPoint(r.bounds.min), b = car.InverseTransformPoint(r.bounds.max), c = (a + b) * .5f;
            bool atEnd = (b.z > hi.z - .45f || a.z < lo.z + .45f) && Mathf.Abs(c.x) < .6f && r.bounds.size.magnitude < 5f;
            if (!named && !atEnd) continue;
            text.Append(named ? "N " : "  ").Append('\'').Append(r.name).Append("' on=").Append(r.enabled && r.gameObject.activeInHierarchy)
                .Append(" min=").Append(a.ToString("F3")).Append(" max=").Append(b.ToString("F3"))
                .Append(" mesh='").Append(mesh ? mesh.name : "-").Append("' v=").Append(mesh && mesh.isReadable ? mesh.vertexCount : -1)
                .Append(" path=").Append(PathOf(r.transform, car)).Append('\n');
            foreach (var m in r.sharedMaterials)
                if (m) text.Append("      mat '").Append(m.name).Append("' shader=").Append(m.shader.name)
                    .Append(m.HasProperty("baseColorTexture") && m.GetTexture("baseColorTexture") ? " tex=" + m.GetTexture("baseColorTexture").name : "")
                    .Append(m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") ? " tex=" + m.GetTexture("_BaseMap").name : "")
                    .Append(m.HasProperty("baseColorFactor") ? " base=" + m.GetColor("baseColorFactor").ToString("F2") : "")
                    .Append(m.HasProperty("_BaseColor") ? " base=" + m.GetColor("_BaseColor").ToString("F2") : "").Append('\n');
        }
        File.WriteAllText(System.IO.Path.Combine(output, id + "-teile.txt"), text.ToString());
    }

    static string PathOf(Transform t, Transform root)
    {
        string s = t.name;
        for (var p = t.parent; p != null && p != root; p = p.parent) s = p.name + "/" + s;
        return s;
    }
}
