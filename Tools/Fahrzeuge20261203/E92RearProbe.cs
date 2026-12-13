using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

// Read-only observer for a hard-link copy of the Windows player (Tools/Tagesbild20261130/run_probe.py --observer).
// Photographs the rear lamps of the BMW M3 E92 ("bmw") by day and night: lights off, tail lights, brake.
// Also lists every rear-lamp renderer with its material values in Player.log (E92REAR lines).
public sealed class E92RearProbe : MonoBehaviour
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    YieldInstruction end;
    Camera view;
    Vector3 eye, aim;
    float fov = 40;
    string output;
    PrototypeCarController car;
    NeonVehicleLightingSystem lamps;
    bool brake;
    Material tint;
    readonly System.Collections.Generic.HashSet<Material> interiorLogged = new System.Collections.Generic.HashSet<Material>();

    public static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-passanten") < 0) return;
        var owner = new GameObject("E92 rear probe");
        DontDestroyOnLoad(owner);
        owner.AddComponent<E92RearProbe>();
    }

    void LateUpdate()
    {
        if (car != null && lamps != null)
        {
            typeof(PrototypeCarController).GetField("braking", Any)?.SetValue(car, brake);
            lamps.RefreshLights();
        }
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
        car = FindFirstObjectByType<PrototypeCarController>();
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

        var selection = car.GetComponent<VillaVehicleSelection>();
        lamps = car.GetComponent<NeonVehicleLightingSystem>();
        bool selected = (bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Any).Invoke(selection, new object[] { "bmw", false });
        Debug.Log("E92REAR selected=" + selected);
        car.enabled = true; car.EngineRunning = true; car.ClearDriverInput();
        yield return Settle(6);
        var city = FindAnyObjectByType<NeonCityLighting>();

        // Rear lamp centre: bounds of the separated GTS tail covers (left lamp is x < 0).
        Bounds all = new Bounds(car.transform.position, Vector3.zero);
        foreach (var r in car.GetComponentsInChildren<Renderer>()) if (r.enabled && !(r is ParticleSystemRenderer)) all.Encapsulate(r.bounds);
        // Left outer rear lamp in car space (log "Leuchtgruppen ... (-0.67,0.09,-2.05) hinten").
        Vector3 lamp = car.transform.TransformPoint(new Vector3(-.60f, .07f, -2.02f));
        Debug.Log("E92REAR length=" + all.size.z.ToString("F2") + " lamp=" + lamp.ToString("F3"));
        Describe(car.transform);

        Vector3 p = car.transform.position;
        foreach (bool night in new[] { false, true })
        {
            city.SetNight(night);
            double until = Time.realtimeSinceStartupAsDouble + 35;
            do { yield return null; } while (!city.SkyReflectionReady && Time.realtimeSinceStartupAsDouble < until);
            yield return new WaitForSecondsRealtime(1.5f);
            string t = night ? "nacht" : "tag";
            // 1: lights off; 2: tail lights on; 3: brake.
            for (int state = 0; state < 3; state++)
            {
                lamps.ResetForVehicleSelection();
                car.EngineRunning = state > 0;
                if (state > 0) lamps.SetControls(false, false, false, true, false);
                brake = state == 2;
                yield return Settle(10);
                string s = state == 0 ? "1-licht-aus" : state == 1 ? "2-ruecklicht" : "3-bremse";
                eye = p + new Vector3(2.2f, 1.05f, all.min.z - p.z - 3.9f); aim = new Vector3(p.x, p.y + .25f, all.min.z + .6f); fov = 40;
                yield return Photo(t + "-" + s + "-schraeg");
                eye = lamp + car.transform.TransformVector(new Vector3(-.42f, .14f, -.95f)); aim = lamp + car.transform.TransformVector(new Vector3(.08f, 0, 0)); fov = 30;
                yield return Photo(t + "-" + s + "-nah");
                eye = car.transform.TransformPoint(new Vector3(0f, .55f, -5.4f)); aim = car.transform.TransformPoint(new Vector3(0f, .15f, -2f)); fov = 30;
                yield return Photo(t + "-" + s + "-hinten");
            }
            brake = false;
        }
        // Diagnosis: by day with lights off and the red lens covers hidden - what is behind the glass?
        city.SetNight(false); yield return new WaitForSecondsRealtime(1.5f);
        lamps.ResetForVehicleSelection(); car.EngineRunning = false; yield return Settle(10);
        foreach (var r in car.GetComponentsInChildren<Renderer>(true))
            if (r.name == "GTS original left tail" || r.name == "GTS original right tail") r.forceRenderingOff = true;
        eye = lamp + car.transform.TransformVector(new Vector3(-.42f, .14f, -.95f)); aim = lamp + car.transform.TransformVector(new Vector3(.08f, 0, 0)); fov = 30;
        yield return Photo("tag-9-ohne-glas-nah");
        foreach (var r in car.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = false;

        // Lens variants (NEON_E92_LENS = "name:r,g,b,a,smooth;..."): set on the live lens materials, photo day off/on, night on.
        var covers = new System.Collections.Generic.List<Material>();
        foreach (var r in car.GetComponentsInChildren<Renderer>(true))
            if (r.name == "GTS original left tail" || r.name == "GTS original right tail") covers.Add(r.sharedMaterial);
        foreach (string spec in (Environment.GetEnvironmentVariable("NEON_E92_LENS") ?? "").Split(';'))
        {
            int colon = spec.IndexOf(':'); if (colon < 0) continue;
            string name = spec.Substring(0, colon); var v = spec.Substring(colon + 1).Split(',');
            float F(int i) => float.Parse(v[i], System.Globalization.CultureInfo.InvariantCulture);
            foreach (var m in covers)
            {
                m.SetColor("_BaseColor", new Color(F(0), F(1), F(2), F(3)));
                if (v.Length > 4 && m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", F(4));
                if (v.Length > 5 && m.HasProperty("_SpecColor")) m.SetColor("_SpecColor", new Color(F(5), F(5), F(5), 1));
            }
            // optional red filter (multiply) drawn on the same lens faces before the glossy layer
            if (v.Length > 8)
            {
                if (tint == null)
                {
                    tint = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "E92 probe red filter" };
                    tint.SetFloat("_Surface", 1); tint.SetFloat("_Blend", 3); tint.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.DstColor);
                    tint.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero); tint.SetFloat("_ZWrite", 0); tint.SetFloat("_Cull", 2);
                    if (tint.HasProperty("_SrcBlendAlpha")) { tint.SetFloat("_SrcBlendAlpha", 0); tint.SetFloat("_DstBlendAlpha", 1); }
                    tint.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); tint.SetOverrideTag("RenderType", "Transparent"); tint.renderQueue = 2995;
                    foreach (var r in car.GetComponentsInChildren<Renderer>(true))
                        if (r.name == "GTS original left tail" || r.name == "GTS original right tail")
                            r.sharedMaterials = new[] { r.sharedMaterial, tint };
                }
                tint.SetColor("_BaseColor", new Color(F(6), F(7), F(8), 1));
            }
            // optional interior (housing + refractor) base colour, metallic, roughness: silver reflectors behind the filter
            if (v.Length > 13)
                foreach (var r in car.GetComponentsInChildren<Renderer>(true))
                    if (r.name.Contains("GTS cluster 0") || r.name.Contains("GTS cluster 1") || r.name.Contains("GTS refracted 0") || r.name.Contains("GTS refracted 1"))
                        foreach (var m in r.sharedMaterials)
                        {
                            if (m == null || !m.HasProperty("baseColorFactor")) continue;
                            if (!interiorLogged.Contains(m)) { interiorLogged.Add(m); Debug.Log("E92REAR interior '" + r.name + "' mat '" + m.name + "' base=" + m.GetColor("baseColorFactor").ToString("F3") +
                                (m.HasProperty("metallicFactor") ? " metal=" + m.GetFloat("metallicFactor") : "") + (m.HasProperty("roughnessFactor") ? " rough=" + m.GetFloat("roughnessFactor") : "")); }
                            m.SetColor("baseColorFactor", new Color(F(9), F(10), F(11), 1));
                            if (m.HasProperty("metallicFactor")) m.SetFloat("metallicFactor", F(12));
                            if (m.HasProperty("roughnessFactor")) m.SetFloat("roughnessFactor", F(13));
                        }
            Debug.Log("E92REAR variant " + name + " = " + spec);
            foreach (bool night in new[] { false, true })
            {
                city.SetNight(night); yield return new WaitForSecondsRealtime(1.5f);
                for (int state = night ? 1 : 0; state < 2; state++)
                {
                    lamps.ResetForVehicleSelection(); car.EngineRunning = state > 0;
                    if (state > 0) lamps.SetControls(false, false, false, true, false);
                    yield return Settle(10);
                    eye = lamp + car.transform.TransformVector(new Vector3(-.42f, .14f, -.95f)); aim = lamp + car.transform.TransformVector(new Vector3(.08f, 0, 0)); fov = 30;
                    yield return Photo("v-" + name + "-" + (night ? "nacht" : "tag") + "-" + (state == 0 ? "aus" : "an") + "-nah");
                    if (!night && state == 0)
                    {
                        eye = car.transform.TransformPoint(new Vector3(0f, .55f, -5.4f)); aim = car.transform.TransformPoint(new Vector3(0f, .15f, -2f)); fov = 30;
                        yield return Photo("v-" + name + "-tag-aus-hinten");
                    }
                }
            }
        }
        Debug.Log("E92RearProbe COMPLETE");
        Application.Quit(0);
    }

    static string Col(Material m, string prop) => m.HasProperty(prop) ? prop + "=" + m.GetColor(prop).ToString("F3") + " " : "";

    static void Describe(Transform root)
    {
        var text = new StringBuilder();
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            string n = r.name.ToLowerInvariant();
            if (!(n.Contains("tail") || n.Contains("red") || n.Contains("cluster") || n.Contains("refracted") || n.Contains("glass") || n.Contains("lamp") || n.Contains("light") || n.Contains("lens")))
                continue;
            Vector3 c = root.InverseTransformPoint(r.bounds.center);
            if (c.z > -1.2f) continue;
            text.Append("E92REAR renderer '").Append(r.name).Append("' on=").Append(r.enabled && r.gameObject.activeInHierarchy)
                .Append(" local=").Append(c.ToString("F2")).Append(" size=").Append(r.bounds.size.ToString("F2")).Append('\n');
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                text.Append("    mat '").Append(m.name).Append("' shader=").Append(m.shader.name).Append(" queue=").Append(m.renderQueue).Append(' ')
                    .Append(Col(m, "baseColorFactor")).Append(Col(m, "emissiveFactor")).Append(Col(m, "_BaseColor")).Append(Col(m, "_SpecColor")).Append(Col(m, "_EmissionColor"))
                    .Append(m.HasProperty("baseColorTexture") && m.GetTexture("baseColorTexture") ? "tex=" + m.GetTexture("baseColorTexture").name + " " : "")
                    .Append(m.HasProperty("_Surface") ? "surface=" + m.GetFloat("_Surface") + " " : "")
                    .Append(m.HasProperty("alphaCutoff") ? "cutoff=" + m.GetFloat("alphaCutoff") + " " : "")
                    .Append("keywords=").Append(string.Join(",", m.shaderKeywords)).Append('\n');
            }
        }
        Debug.Log(text.ToString());
    }
}
