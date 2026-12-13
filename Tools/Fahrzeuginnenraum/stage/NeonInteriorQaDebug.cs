using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using NeonDistrict.LivingCity;

// Test-copy only: cockpit photos of every player car plus a material dump.
// -neon-interior-qa <dir> -neon-skip-menu [-neon-interior-only id,id] [-neon-interior-night]
[DefaultExecutionOrder(31000)]
public sealed class NeonInteriorQaDebug : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    PrototypeCarController car; PrototypeFollowCamera follow; Camera view; NeonCityLighting city;
    Vector3 origin; string output;
    readonly StringBuilder log = new StringBuilder();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor) return;
        var args = Environment.GetCommandLineArgs(); int i = Array.IndexOf(args, "-neon-interior-qa");
        if (i < 0 || i + 1 >= args.Length) return;
        var qa = new GameObject("Interior QA").AddComponent<NeonInteriorQaDebug>();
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
        if (chase && car != null && view != null)
        {
            Vector3 e = car.transform.TransformPoint(chaseEye), a = car.transform.TransformPoint(chaseAim);
            view.transform.SetPositionAndRotation(e, Quaternion.LookRotation(a - e));
        }
    }
    IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
    IEnumerator Photo(string name)
    {
        // Render the camera alone (no HUD/minimap overlays).
        yield return new WaitForEndOfFrame();
        var rt = RenderTexture.GetTemporary(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var data = idMode ? view.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() : null;
        bool post = data != null && data.renderPostProcessing; if (data != null) data.renderPostProcessing = false;
        // Steering test: turn the animated steering transform for this render only.
        Transform steer = null; Quaternion steerRest = Quaternion.identity;
        bool steerDonorMissing = true;
        if (steerTest != 0f) foreach (var t in car.GetComponentsInChildren<Transform>(false)) if (t.name.EndsWith(" donor steering wheel", StringComparison.Ordinal)) steerDonorMissing = false;
        if (steerTest != 0f)
            foreach (var t in car.GetComponentsInChildren<Transform>(true))
                if (t.gameObject.activeInHierarchy && (t.name.EndsWith(" donor steering wheel", StringComparison.Ordinal) || (steerDonorMissing && (t.name.StartsWith("LOD_A_STEERING_WHEEL_mm_cab_", StringComparison.Ordinal) || t.name == "BMW steering wheel pivot")))) { steer = t; steerRest = t.localRotation; t.localRotation = steerRest * Quaternion.AngleAxis(-steerTest, Vector3.forward); Debug.Log("LENKTEST " + t.name + " Kinder " + t.childCount + " Renderer " + t.GetComponentsInChildren<Renderer>(true).Length + " aktiv " + t.gameObject.activeInHierarchy + " vorher " + steerRest.eulerAngles + " nachher " + t.localRotation.eulerAngles + " Achse " + t.TransformDirection(Vector3.forward)); break; }
        var old = view.targetTexture; view.targetTexture = rt; view.Render(); view.targetTexture = old;
        if (steer != null) steer.localRotation = steerRest;
        if (data != null) data.renderPostProcessing = post;
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); image.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG()); Destroy(image);
    }
    void SetLook(float yaw, float pitch)
    {
        typeof(PrototypeFollowCamera).GetField("lookYaw", Private).SetValue(follow, yaw);
        typeof(PrototypeFollowCamera).GetField("lookPitch", Private).SetValue(follow, pitch);
    }
    IEnumerator Cockpit(bool on)
    {
        for (int i = 0; i < 5 && follow.IsFirstPerson != on; i++) typeof(PrototypeFollowCamera).GetMethod("ToggleView", Private).Invoke(follow, null);
        yield return Frames(4);
    }
    IEnumerator Reflections()
    {
        double until = Time.realtimeSinceStartupAsDouble + 35; do { yield return null; } while (!city.SkyReflectionReady && Time.realtimeSinceStartupAsDouble < until);
        yield return Frames(3);
    }
    IEnumerator Shots(string id, string tag)
    {
        follow.enabled = true; yield return Cockpit(true);
        SetLook(0, 0); yield return Frames(4); yield return Photo(id + "-" + tag + "1-fahrer");
        SetLook(38, 22); yield return Frames(4); yield return Photo(id + "-" + tag + "2-konsole");
        SetLook(75, 4); yield return Frames(4); yield return Photo(id + "-" + tag + "3-beifahrer");
        SetLook(-80, 10); yield return Frames(4); yield return Photo(id + "-" + tag + "4-tuer");
        if (tag == "t") { SetLook(0, -4); steerTest = 90f; yield return Frames(4); yield return Photo(id + "-" + tag + "7-lenkeinschlag"); steerTest = 0f; }
        SetLook(0, 0); yield return Frames(2);
        // Passenger-seat eye looking back at the driver's side.
        Vector3 eye = (Vector3)typeof(PrototypeFollowCamera).GetField("driverEye", Private).GetValue(follow);
        Vector3 p = car.transform.TransformPoint(new Vector3(-eye.x, eye.y + .02f, eye.z - .05f));
        Vector3 aim = car.transform.TransformPoint(new Vector3(eye.x, eye.y - .12f, eye.z + .55f));
        follow.enabled = false; view.fieldOfView = 70; view.nearClipPlane = .03f;
        view.transform.SetPositionAndRotation(p, Quaternion.LookRotation(aim - p)); yield return Frames(3);
        yield return Photo(id + "-" + tag + "5-cockpit");
        // From above the centre between the seats, looking forward/down at the dash.
        p = car.transform.TransformPoint(new Vector3(0, eye.y + .05f, eye.z - .25f));
        aim = car.transform.TransformPoint(new Vector3(0, eye.y - .35f, eye.z + .75f));
        view.transform.SetPositionAndRotation(p, Quaternion.LookRotation(aim - p)); yield return Frames(3);
        yield return Photo(id + "-" + tag + "6-mitte");
        // Looking back over the seats (cage, buckets, rear shelf).
        p = car.transform.TransformPoint(new Vector3(0, eye.y + .04f, eye.z + .35f));
        aim = car.transform.TransformPoint(new Vector3(0, eye.y - .25f, eye.z - .9f));
        view.transform.SetPositionAndRotation(p, Quaternion.LookRotation(aim - p)); yield return Frames(3);
        yield return Photo(id + "-" + tag + "8-hinten");
        {
            // Close-ups: wheel and instruments, centre console and shifter (also as ID render).
            view.fieldOfView = 50;
            p = car.transform.TransformPoint(new Vector3(eye.x + .02f, eye.y - .04f, eye.z + .12f));
            aim = car.transform.TransformPoint(new Vector3(eye.x, eye.y - .2f, eye.z + .6f));
            view.transform.SetPositionAndRotation(p, Quaternion.LookRotation(aim - p)); yield return Frames(3);
            yield return Photo(id + "-" + tag + "9-nah-lenkrad");
            p = car.transform.TransformPoint(new Vector3(eye.x * .35f, eye.y - .05f, eye.z + .05f));
            aim = car.transform.TransformPoint(new Vector3(0f, eye.y - .45f, eye.z + .55f));
            view.transform.SetPositionAndRotation(p, Quaternion.LookRotation(aim - p)); yield return Frames(3);
            yield return Photo(id + "-" + tag + "10-nah-konsole");
            if (tag != "i") yield return ScreenShots(id, tag);
        }
        follow.enabled = true;
    }
    // Centre screen close-ups: standing, driving test values (NeonScreenDriver.TestDrive) and the
    // second page. Without the brand screens (-neon-screens-off) the original surfaces are used.
    IEnumerator ScreenShots(string id, string tag)
    {
        Renderer scr = null; Type drvType = null; MonoBehaviour pager = null;
        foreach (var mb in car.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb == null) continue;
            string n = mb.GetType().Name;
            if (n == "NeonScreenDriver" && (scr == null || scr.name.IndexOf("hpdisplay", StringComparison.Ordinal) < 0)) { scr = mb.GetComponent<Renderer>(); drvType = mb.GetType(); }
            if (n == "M8CockpitDisplay" || n == "PorscheGt2CockpitDisplay" || n == "PorscheGt3RsCockpit") pager = mb;
        }
        if (scr == null)
            foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true))
            {
                var m = r.sharedMaterial;
                if (r.name == "M8 iDrive screen" || (m != null && (m.name == "GT2 RS PCM touchscreen" || m.name == "GT3 RS live PCM surface" || m.name == "S65 live display 1"))) { scr = r; break; }
            }
        if (scr == null) yield break;
        Vector3 eye = (Vector3)typeof(PrototypeFollowCamera).GetField("driverEye", Private).GetValue(follow);
        Vector3 c = scr.bounds.center, e = car.transform.TransformPoint(eye);
        Vector3 p = c + (e - c).normalized * .42f;
        view.fieldOfView = 40; view.transform.SetPositionAndRotation(p, Quaternion.LookRotation(c - p));
        yield return Wait(.4f); yield return Photo(id + "-" + tag + "11-bildschirm");
        var testDrive = drvType != null ? drvType.GetField("TestDrive", BindingFlags.Public | BindingFlags.Static) : null;
        if (testDrive != null) { testDrive.SetValue(null, true); yield return Wait(.4f); yield return Photo(id + "-" + tag + "12-bildschirm-fahrt"); }
        var set = pager != null ? pager.GetType().GetMethod("SetPage") : null;
        if (set != null)
        {
            set.Invoke(pager, new object[] { 1 }); yield return Wait(.4f); yield return Photo(id + "-" + tag + "13-bildschirm-seite2");
            set.Invoke(pager, new object[] { 0 });
        }
        if (testDrive != null) testDrive.SetValue(null, false);
        yield return Wait(.3f);
    }
    IEnumerator Wait(float s) { double until = Time.realtimeSinceStartupAsDouble + s; while (Time.realtimeSinceStartupAsDouble < until) yield return null; }
    void Dump(string id)
    {
        var sb = new StringBuilder();
        Vector3 eye = (Vector3)typeof(PrototypeFollowCamera).GetField("driverEye", Private).GetValue(follow);
        sb.AppendLine("eye=" + eye.ToString("F3"));
        foreach (var r in car.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) continue;
            Bounds b = r.bounds; Vector3 c = car.transform.InverseTransformPoint(b.center);
            int tris = 0; var mf = r.GetComponent<MeshFilter>(); Mesh mesh = mf != null ? mf.sharedMesh : (r as SkinnedMeshRenderer)?.sharedMesh;
            if (mesh != null && mesh.isReadable) for (int s = 0; s < mesh.subMeshCount; s++) tris += (int)mesh.GetIndexCount(s) / 3;
            sb.Append("R|").Append(PathOf(r.transform)).Append("|on=").Append(r.enabled && r.gameObject.activeInHierarchy)
              .Append("|c=").Append(c.ToString("F2")).Append("|s=").Append(b.size.ToString("F2")).Append("|tris=").Append(tris)
              .Append("|mesh=").Append(mesh != null ? mesh.name : "-").AppendLine();
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i]; if (m == null) { sb.AppendLine("  M" + i + "|null"); continue; }
                sb.Append("  M").Append(i).Append('|').Append(m.name).Append('|').Append(m.shader.name);
                foreach (string t in new[] { "_BaseMap", "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap", "_DetailAlbedoMap", "_DetailNormalMap" })
                    if (m.HasProperty(t) && m.GetTexture(t) != null) { var tx = m.GetTexture(t); sb.Append('|').Append(t).Append('=').Append(tx.name).Append('@').Append(tx.width).Append('x').Append(tx.height); }
                if (m.HasProperty("_BaseColor")) sb.Append("|col=").Append(((Color)m.GetColor("_BaseColor")).ToString("F2"));
                foreach (string f in new[] { "metallicFactor", "roughnessFactor", "normalTexture_scale", "occlusionTexture_strength" }) if (m.HasProperty(f)) sb.Append('|').Append(f).Append('=').Append(m.GetFloat(f).ToString("F2"));
                foreach (string t in new[] { "baseColorTexture", "metallicRoughnessTexture", "normalTexture", "occlusionTexture", "emissiveTexture" })
                    if (m.HasProperty(t) && m.GetTexture(t) != null) { var tx = m.GetTexture(t); sb.Append('|').Append(t).Append('=').Append(tx.name).Append('@').Append(tx.width).Append('x').Append(tx.height).Append(tx.isReadable ? "R" : ""); }
                if (m.HasProperty("baseColorFactor")) sb.Append("|bcf=").Append(((Color)m.GetColor("baseColorFactor")).ToString("F2"));
                if (m.HasProperty("_Metallic")) sb.Append("|met=").Append(m.GetFloat("_Metallic").ToString("F2"));
                if (m.HasProperty("_Smoothness")) sb.Append("|sm=").Append(m.GetFloat("_Smoothness").ToString("F2"));
                if (m.HasProperty("_BumpScale")) sb.Append("|bump=").Append(m.GetFloat("_BumpScale").ToString("F2"));
                if (m.IsKeywordEnabled("_EMISSION")) sb.Append("|emis");
                if (m.HasProperty("_Surface") && m.GetFloat("_Surface") > .5f) sb.Append("|transparent");
                sb.AppendLine();
            }
        }
        File.WriteAllText(Path.Combine(output, id + "-materialien.txt"), sb.ToString());
    }
    bool ids, idMode; float steerTest;
    // Cockpit view, normal frames only (no photo renders): mean and 95th percentile frame time.
    IEnumerator MeasureFps(string id)
    {
        follow.enabled = true; yield return Cockpit(true); SetLook(0, 0); yield return Frames(60);
        var times = new System.Collections.Generic.List<float>();
        for (int i = 0; i < 360; i++) { yield return null; times.Add(Time.unscaledDeltaTime); }
        times.Sort(); float sum = 0; foreach (var t in times) sum += t;
        float mean = sum / times.Count, p95 = times[(int)(times.Count * .95f)];
        string line = id + ";fps=" + (1f / mean).ToString("F1") + ";mittel_ms=" + (mean * 1000f).ToString("F1") + ";p95_ms=" + (p95 * 1000f).ToString("F1");
        File.WriteAllText(Path.Combine(output, id + "-fps.txt"), line); log.AppendLine(line);
    }
    // ID render: every opaque material slot gets an unlit colour that encodes
    // renderer index (R) and slot (G); B marks cabin-lit renderers (200) or not (60).
    // Glass is hidden, post-processing off. Legend in <id>-ids.txt.
    IEnumerator IdShots(string id)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        var rs = car.GetComponentsInChildren<Renderer>(false);
        var saved = new Material[rs.Length][]; var hidden = new bool[rs.Length]; var made = new System.Collections.Generic.List<Material>();
        var legend = new StringBuilder(); int k = 0;
        var cabinNames = new System.Collections.Generic.HashSet<string>(NeonCabinLighting.ScannedNames);
        for (int i = 0; i < rs.Length; i++)
        {
            var r = rs[i]; if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
            saved[i] = r.sharedMaterials; var mats = r.sharedMaterials; bool cab = r.lightProbeUsage == UnityEngine.Rendering.LightProbeUsage.CustomProvided;
            bool anyOpaque = false;
            for (int s = 0; s < mats.Length; s++)
            {
                if (mats[s] == null || mats[s].renderQueue >= 2500) { continue; }
                anyOpaque = true; k++;
                var m = new Material(shader); m.SetColor("_BaseColor", new Color32((byte)(k & 255), (byte)(20 + 40 * (k >> 8)), (byte)(cab ? 200 : 60), 255)); made.Add(m); mats[s] = m;
                legend.Append(k).Append('|').Append(cab ? "KABINE" : "-").Append('|').Append(PathOf(r.transform)).Append('|').Append(s).Append('|').Append(saved[i][s].name).AppendLine();
            }
            for (int s = 0; s < mats.Length; s++) if (mats[s] != null && mats[s].renderQueue >= 2500) mats[s] = null;
            if (!anyOpaque) { hidden[i] = r.enabled; r.enabled = false; }
            r.sharedMaterials = mats;
        }
        File.WriteAllText(Path.Combine(output, id + "-ids.txt"), legend.ToString());
        idMode = true; yield return Shots(id, "i");
        // Outside views with IDs too (body parts, wheel arches, glass).
        follow.enabled = false; view.fieldOfView = 40;
        foreach (var o2 in new (Vector3 eye, Vector3 aim, string name)[] {
            (new Vector3(.9f, .75f, -4.2f), new Vector3(0f, .35f, -2f), "-ia7-heck"), (new Vector3(-5.2f, .9f, 0f), new Vector3(0f, .5f, 0f), "-ia2-seite"),
            (new Vector3(-1.9f, .05f, 1.75f), new Vector3(-.55f, -.1f, 1.25f), "-ia5-radhaus-vorn"),
            (new Vector3(-1.9f, .05f, -0.7f), new Vector3(-.55f, -.1f, -1.2f), "-ia6-radhaus-hinten") })
        {
            Vector3 e2 = car.transform.TransformPoint(o2.eye), t2 = car.transform.TransformPoint(o2.aim);
            view.transform.SetPositionAndRotation(e2, Quaternion.LookRotation(t2 - e2)); yield return Frames(3);
            yield return Photo(id + o2.name);
        }
        follow.enabled = true; idMode = false;
        for (int i = 0; i < rs.Length; i++) { if (saved[i] == null || rs[i] == null) continue; rs[i].sharedMaterials = saved[i]; if (hidden[i]) rs[i].enabled = true; }
        foreach (var m in made) Destroy(m);
    }
    // -neon-stand: real physics instead of the frozen, hovering photo pose (wheels fully extended there, 24.11.2026):
    // drop the car on the road, let it settle, measure and photograph it standing.
    GameObject plate;
    IEnumerator Stand(string id)
    {
        var body = car.GetComponent<Rigidbody>();
        // Own flat test plate (the photo spot has no ground collider), 20 m above the street.
        Vector3 pad = origin + Vector3.up * 20f;
        if (plate == null)
        {
            plate = GameObject.CreatePrimitive(PrimitiveType.Cube); plate.name = "QA plate"; plate.transform.localScale = new Vector3(60f, 1f, 60f);
            plate.transform.position = pad - Vector3.up * .5f;
            var pm = new Material(Shader.Find("Universal Render Pipeline/Lit")); pm.SetColor("_BaseColor", new Color(.32f, .32f, .33f, 1f)); plate.GetComponent<Renderer>().sharedMaterial = pm;
            plate.layer = 0; Physics.SyncTransforms(); yield return Frames(3);
        }
        Vector3 start = pad + Vector3.up * 1.1f; car.transform.SetPositionAndRotation(start, Quaternion.identity);
        body.isKinematic = false; body.position = start; body.rotation = Quaternion.identity; body.linearVelocity = body.angularVelocity = Vector3.zero;
        double until = Time.realtimeSinceStartupAsDouble + 25; float t0 = Time.time;
        while (Time.time - t0 < 5f && Time.realtimeSinceStartupAsDouble < until) { car.ClearDriverInput(); yield return null; }
        log.AppendLine(Clearance(id) + " | hoehe=" + (car.transform.position.y - pad.y).ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + " kin=" + body.isKinematic + " v=" + body.linearVelocity.magnitude.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " up=" + car.transform.up.y.ToString("F3", System.Globalization.CultureInfo.InvariantCulture));
        follow.enabled = false; view.fieldOfView = 40;
        foreach (var o in new (Vector3 eye, Vector3 aim, string name)[] { (new Vector3(-1.5f, -.05f, -2.9f), new Vector3(-.78f, -.4f, -1.4f), "-s4-reifen"), (new Vector3(-2.3f, -.2f, 2.3f), new Vector3(-.8f, -.38f, 1.45f), "-s5-reifen-flanke"), (new Vector3(-5.2f, .25f, 0f), new Vector3(0f, -.1f, 0f), "-s1-stand-seite"), (new Vector3(-3.4f, .55f, 4.6f), new Vector3(0f, -.1f, .6f), "-s2-stand-vorn"), (new Vector3(-2.3f, -.45f, 2.4f), new Vector3(-.8f, -.55f, 1.2f), "-s3-stand-rad") })
        {
            Vector3 e = car.transform.TransformPoint(o.eye), a = car.transform.TransformPoint(o.aim);
            view.transform.SetPositionAndRotation(e, Quaternion.LookRotation(a - e)); yield return Frames(3);
            yield return Photo(id + o.name);
        }
        // straight from behind / in front with a long lens (owner 27.11.: E46 wheels "zu weit draussen" - judge the
        // track against the body without the perspective of the close shots)
        view.fieldOfView = 19f;
        foreach (var o in new (Vector3 eye, Vector3 aim, string name)[] { (new Vector3(0f, .2f, -15f), new Vector3(0f, -.25f, 0f), "-s6-hinten-gerade"), (new Vector3(0f, .2f, 15f), new Vector3(0f, -.25f, 0f), "-s7-vorn-gerade"), (new Vector3(-16f, -.1f, 0f), new Vector3(0f, -.1f, 0f), "-s8-seite-gerade") })
        {
            Vector3 e = car.transform.TransformPoint(o.eye), a = car.transform.TransformPoint(o.aim);
            view.transform.SetPositionAndRotation(e, Quaternion.LookRotation(a - e)); yield return Frames(3);
            yield return Photo(id + o.name);
        }
        follow.enabled = true;
        body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true;
        body.position = origin; body.rotation = Quaternion.identity; car.transform.SetPositionAndRotation(origin, Quaternion.identity); Physics.SyncTransforms();
    }
    // -neon-drive: real driving on a long plate through the game's own key path (the validation key backend of
    // NeonInputBindings, switched on by reflection - test copy only): throttle, nitro, lift-off, brake, reverse, steering.
    // Photos d1..d7 and one state line per step in DONE.txt.
    bool chase; Vector3 chaseEye, chaseAim; GameObject road;
    static readonly FieldInfo vOn = typeof(NeonInputBindings).GetField("validationInput", BindingFlags.Static | BindingFlags.NonPublic), vKeys = typeof(NeonInputBindings).GetField("validationPending", BindingFlags.Static | BindingFlags.NonPublic);
    void Keys(params NeonInputBindings.Action[] actions)
    {
        vOn.SetValue(null, true); var set = (System.Collections.Generic.HashSet<KeyCode>)vKeys.GetValue(null); set.Clear();
        foreach (var a in actions) set.Add(NeonInputBindings.Key(a));
    }
    string DriveState(string id, string step)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture; var lamps = car.GetComponent<NeonVehicleLightingSystem>(); var nitro = car.GetComponent<VehicleNitro>();
        var sb = new StringBuilder(id + ";fahrt " + step + ": ");
        sb.AppendFormat(inv, "v={0:F1} km/h rpm={1:F0} gang={2} gas={3:F2} bremse={4} lenk={5:F1} bremslicht={6} rueckfahrlicht={7} nitro={8} ladung={9:F2} eingebaut={10}", car.SpeedKmh, car.EngineRpm, car.GearLabel, car.ThrottleInput, car.BrakeInput, car.SteeringAngle, lamps != null && lamps.BrakeLightsOn, lamps != null && lamps.ReverseLightsOn, nitro != null && nitro.IsBoosting, nitro != null ? nitro.Charge01 : -1f, nitro != null && nitro.IsInstalled);
        var eng = Type.GetType("NeonE46Engine, NeonCabinDonors"); var st = eng != null ? eng.GetField("Status") : null; if (st != null && id == "bmw_m3_e46") sb.Append(" motorklang=" + st.GetValue(null));
        foreach (var t in car.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            if (n == "E46 steering wheel") sb.AppendFormat(inv, " lenkrad={0:F0}", Quaternion.Angle(Quaternion.identity, t.localRotation));
            if (!(n.StartsWith("Pop exhaust flame", StringComparison.Ordinal) || n.StartsWith("Nitro exhaust", StringComparison.Ordinal) || n == "Exhaust flame glow")) continue;
            int parts = 0; foreach (var p in t.GetComponentsInChildren<ParticleSystem>(false)) parts += p.particleCount;
            int vis = 0; foreach (var r in t.GetComponentsInChildren<Renderer>(false)) if (r.enabled && !(r is ParticleSystemRenderer)) vis++;
            var li = t.GetComponentInChildren<Light>(false);
            sb.AppendFormat(inv, " [{0} aktiv={1} pos={2} teilchen={3} flaechen={4} licht={5:F1}]", n, t.gameObject.activeInHierarchy, car.transform.InverseTransformPoint(t.position).ToString("F2"), parts, vis, li != null && li.enabled ? li.intensity : 0f);
        }
        return sb.ToString();
    }
    IEnumerator Shot(Vector3 eye, Vector3 aim, string name) { chase = true; chaseEye = eye; chaseAim = aim; follow.enabled = false; view.fieldOfView = 50; yield return Frames(2); yield return Photo(name); }
    IEnumerator Drive(string id)
    {
        var body = car.GetComponent<Rigidbody>(); Vector3 pad = origin + Vector3.up * 20f;
        if (road == null)
        {
            road = GameObject.CreatePrimitive(PrimitiveType.Cube); road.name = "QA road"; road.transform.localScale = new Vector3(60f, 1f, 2400f);
            road.transform.position = pad + Vector3.forward * 1000f - Vector3.up * .5f;
            var pm = new Material(Shader.Find("Universal Render Pipeline/Lit")); pm.SetColor("_BaseColor", new Color(.3f, .3f, .31f, 1f)); road.GetComponent<Renderer>().sharedMaterial = pm;
            road.layer = 0; Physics.SyncTransforms(); yield return Frames(3);
        }
        yield return Wait(8);                                   // runtime car: wheels, lamps, exhaust rigs connect
        Vector3 start = pad + Vector3.up * 1.1f; car.transform.SetPositionAndRotation(start, Quaternion.identity);
        body.isKinematic = false; body.position = start; body.rotation = Quaternion.identity; body.linearVelocity = body.angularVelocity = Vector3.zero;
        car.enabled = true; car.EngineRunning = true; Keys();
        yield return Wait(3); log.AppendLine(DriveState(id, "stand"));
        Vector3 rearEye = new Vector3(-1.6f, .55f, -5.2f), rearAim = new Vector3(0f, -.05f, -1.6f), pipeEye = new Vector3(-.9f, -.1f, -3.7f), pipeAim = new Vector3(.1f, -.42f, -2.2f);
        Keys(NeonInputBindings.Action.DriveForward); yield return Wait(5); log.AppendLine(DriveState(id, "gas 5 s")); yield return Shot(rearEye, rearAim, id + "-d1-fahrt");
        Keys(NeonInputBindings.Action.DriveForward, NeonInputBindings.Action.Nitro); yield return Wait(1.5f); log.AppendLine(DriveState(id, "nitro")); yield return Shot(pipeEye, pipeAim, id + "-d2-nitro");
        yield return Wait(1f); Keys();
        for (int k = 0; k < 3; k++) { yield return Wait(.18f); log.AppendLine(DriveState(id, "gas weg " + k)); yield return Shot(pipeEye, pipeAim, id + "-d3-gasweg" + k); }
        Keys(NeonInputBindings.Action.DriveReverse); yield return Wait(.6f); log.AppendLine(DriveState(id, "bremse")); yield return Shot(rearEye, rearAim, id + "-d4-bremse");
        double until = Time.realtimeSinceStartupAsDouble + 15; while (car.SpeedKmh > 1f && Time.realtimeSinceStartupAsDouble < until) yield return null;
        log.AppendLine(DriveState(id, "angehalten")); Keys(); yield return Wait(.6f);
        Keys(NeonInputBindings.Action.DriveReverse); yield return Wait(2.5f); log.AppendLine(DriveState(id, "rueckwaerts")); yield return Shot(rearEye, rearAim, id + "-d5-rueckwaerts");
        Keys(); yield return Wait(.3f); Keys(NeonInputBindings.Action.DriveForward);
        until = Time.realtimeSinceStartupAsDouble + 8; yield return Wait(.5f); while (car.SpeedKmh > 1f && Time.realtimeSinceStartupAsDouble < until && car.GearLabel == "R") yield return null;
        Keys(); yield return Wait(.5f);
        Keys(NeonInputBindings.Action.DriveForward, NeonInputBindings.Action.SteerLeft); yield return Wait(1.6f); log.AppendLine(DriveState(id, "lenken links"));
        yield return Shot(new Vector3(-2.6f, .1f, 3.6f), new Vector3(-.7f, -.35f, 1.3f), id + "-d6-lenken-rad");
        chase = false; follow.enabled = true; yield return Cockpit(true); SetLook(0, -6); yield return Frames(3); yield return Photo(id + "-d7-lenken-cockpit");
        yield return Cockpit(false);
        Keys(); vOn.SetValue(null, false); ((System.Collections.Generic.HashSet<KeyCode>)vKeys.GetValue(null)).Clear();
        chase = false; follow.enabled = true; car.ClearDriverInput();
        body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true;
        body.position = origin; body.rotation = Quaternion.identity; car.transform.SetPositionAndRotation(origin, Quaternion.identity); Physics.SyncTransforms();
    }
    // -neon-lamps: the lamps as the game really shows them at night - REAL light states of the lighting system (light
    // switch, high beam, hazard, brake pedal through the controller's own field), no test flags of the car code, so the
    // game's own glare and signal effects are in the picture. Straight views from behind and from the front at eye
    // height (like the player sees the car), close-ups, and the chase camera.
    // Photo of a NORMALLY rendered frame. Photo() renders the camera by hand after the frame; everything the game draws
    // with Graphics.RenderMesh for that frame (NeonLampGlare: lamp glow and dazzle) is missing there - found 26.11.2026,
    // the lamp photos of all earlier E46 rounds did not show the game's own glare.
    IEnumerator PhotoLive(string name)
    {
        var rt = RenderTexture.GetTemporary(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        view.targetTexture = rt; yield return null; yield return null; yield return new WaitForEndOfFrame();
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); image.Apply();
        RenderTexture.active = prev; view.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG()); Destroy(image);
    }
    IEnumerator LampShots(string id)
    {
        var lamps = car.GetComponent<NeonVehicleLightingSystem>(); if (lamps == null) yield break;
        yield return Wait(id == "bmw_m3_e46" ? 10 : 30);        // runtime car connects, donor parts and lamp scans finish
        // Free stage 20 m above the street: the normally rendered frame also shows the buildings around the photo spot.
        var body = car.GetComponent<Rigidbody>(); Vector3 stage = origin + Vector3.up * 20f;
        if (plate == null)
        {
            plate = GameObject.CreatePrimitive(PrimitiveType.Cube); plate.name = "QA plate"; plate.transform.localScale = new Vector3(60f, 1f, 60f);
            var pm = new Material(Shader.Find("Universal Render Pipeline/Lit")); pm.SetColor("_BaseColor", new Color(.2f, .2f, .21f, 1f)); plate.GetComponent<Renderer>().sharedMaterial = pm;
        }
        plate.transform.position = stage - Vector3.up * 1.32f;
        body.position = stage; car.transform.SetPositionAndRotation(stage, Quaternion.identity); Physics.SyncTransforms();
        city.SetNight(Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-lamps-tag") < 0); yield return Reflections();   // -neon-lamps-tag: same shots by day
        lamps.ResetForVehicleSelection(); yield return Frames(4);
        if (!lamps.HeadlightsOn) lamps.SetControls(false, false, false, true, false);
        var brake = gameObject.GetComponent<NeonQaBrake>() ?? gameObject.AddComponent<NeonQaBrake>(); brake.car = car; brake.on = false;
        follow.enabled = false; view.fieldOfView = 40;
        IEnumerator At(Vector3 eye, Vector3 aim, string name, float wait = .6f)
        {
            Vector3 e = car.transform.TransformPoint(eye), a = car.transform.TransformPoint(aim);
            view.transform.SetPositionAndRotation(e, Quaternion.LookRotation(a - e)); yield return Wait(wait); yield return PhotoLive(id + "-" + name);
        }
        Vector3 rear = new Vector3(0f, .55f, -6.5f), rearAim = new Vector3(0f, .1f, -2f), rearNear = new Vector3(.75f, .35f, -3.6f), rearNearAim = new Vector3(.58f, .1f, -2.1f);
        Vector3 front = new Vector3(0f, .45f, 6.5f), frontAim = new Vector3(0f, .05f, 2f), frontNear = new Vector3(-.75f, .3f, 3.7f), frontNearAim = new Vector3(-.5f, .0f, 2f);
        yield return At(rear, rearAim, "L1-heck-ruecklicht"); yield return At(rearNear, rearNearAim, "L2-heck-nah-ruecklicht");
        brake.on = true;
        yield return At(rear, rearAim, "L3-heck-bremse"); yield return At(rearNear, rearNearAim, "L4-heck-nah-bremse");
        log.AppendLine(id + ";lampen bremse=" + lamps.BrakeLightsOn + " licht=" + lamps.HeadlightsOn + " quellen=" + NeonLampGlare.DescribeSources(car.transform));
        brake.on = false; lamps.SetControls(false, false, true, false, false);
        for (int k = 0; k < 3; k++) yield return At(rearNear, rearNearAim, "L5-heck-nah-warnblinker" + k, .23f);
        for (int k = 0; k < 3; k++) yield return At(rear, rearAim, "L6-heck-warnblinker" + k, .23f);
        for (int k = 0; k < 3; k++) yield return At(frontNear, frontNearAim, "L7-front-nah-warnblinker" + k, .23f);
        yield return At(new Vector3(-3.0f, .45f, 1.0f), new Vector3(-.9f, .15f, 1.0f), "L7s-seite-warnblinker", .23f);   // gill repeater
        yield return At(new Vector3(-1.6f, .45f, 5.2f), new Vector3(-.6f, .05f, 2.0f), "L7f-front-schraeg-warnblinker", .23f);
        lamps.SetControls(false, false, true, false, false);
        yield return At(front, frontAim, "L8-front-abblend"); yield return At(frontNear, frontNearAim, "L9-front-nah-abblend");
        yield return At(new Vector3(-3.2f, .6f, 5.5f), frontAim, "L10-front-schraeg-abblend");
        lamps.SetControls(false, false, false, false, true);
        yield return At(front, frontAim, "L11-front-fern"); yield return At(frontNear, frontNearAim, "L12-front-nah-fern");
        log.AppendLine(id + ";lampen fern=" + lamps.HighBeamOn);
        lamps.SetControls(false, false, false, false, true);
        follow.enabled = true; yield return Cockpit(false); SetLook(0, 0); brake.on = true; yield return Wait(1.2f); yield return PhotoLive(id + "-L13-verfolger-bremse");
        brake.on = false; lamps.ResetForVehicleSelection(); city.SetNight(false);
        body.position = origin; car.transform.SetPositionAndRotation(origin, Quaternion.identity); Physics.SyncTransforms();
    }
    // Standing car: height of the lowest solid body collider and of the lowest visible body part above the ground
    // under the wheels, wheels touching the ground, suspension compression (0 = fully extended, 1 = bump stop).
    string Clearance(string id)
    {
        float ground = 0f; int contact = 0; string comp = "";
        foreach (var w in car.wheels)
        {
            if (w == null || w.collider == null) continue;
            if (w.collider.GetGroundHit(out var hit)) { ground += car.transform.InverseTransformPoint(hit.point).y; contact++;
                w.collider.GetWorldPose(out var pos, out _);
                float ext = Vector3.Dot(w.collider.transform.TransformPoint(w.collider.center) - pos, w.collider.transform.up);
                comp += " " + (1f - ext / Mathf.Max(.001f, w.collider.suspensionDistance)).ToString("F2", System.Globalization.CultureInfo.InvariantCulture); }
        }
        if (contact == 0) return id + ";bodenfreiheit: kein Rad am Boden";
        ground /= contact; float low = float.MaxValue; string part = "-";
        foreach (var c in car.GetComponentsInChildren<Collider>())
        {
            if (c is WheelCollider || c.isTrigger || !c.enabled) continue;
            float y = car.transform.InverseTransformPoint(new Vector3(c.bounds.center.x, c.bounds.min.y, c.bounds.center.z)).y;
            if (y < low) { low = y; part = c.name; }
        }
        return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0};bodenfreiheit Kollisionskoerper {1:F3} m ({2}), Raeder am Boden {3}, Federweg{4}", id, low - ground, part, contact, comp);
    }
    static string PathOf(Transform t) { string s = t.name; while (t.parent != null && t.parent.GetComponent<PrototypeCarController>() == null) { t = t.parent; s = t.name + "/" + s; } return s; }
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
        body.position = origin; body.rotation = Quaternion.identity; car.transform.SetPositionAndRotation(origin, body.rotation); Physics.SyncTransforms();
        yield return NeonWorldLoading.Prepare(origin);
        foreach (var ambient in FindObjectsByType<CityVehiclePresentation>(FindObjectsSortMode.None)) ambient.gameObject.SetActive(false);
        follow = FindAnyObjectByType<PrototypeFollowCamera>(); view = follow.GetComponent<Camera>(); view.enabled = true; view.targetTexture = null;
        city = FindAnyObjectByType<NeonCityLighting>();
        var selection = car.GetComponent<VillaVehicleSelection>(); var lamps = car.GetComponent<NeonVehicleLightingSystem>();
        var args = Environment.GetCommandLineArgs(); int only = Array.IndexOf(args, "-neon-interior-only");
        string[] filter = only >= 0 && only + 1 < args.Length ? args[only + 1].Split(',') : null;
        bool night = Array.IndexOf(args, "-neon-interior-night") >= 0;
        ids = Array.IndexOf(args, "-neon-interior-ids") >= 0;
        NeonCabinLighting.Disabled = Array.IndexOf(args, "-neon-cabin-off") >= 0;
        city.SetNight(false); yield return Reflections();
        {   // runtime-loaded cars (NeonE46) join the fleet list once their model is ready
            var e46 = Type.GetType("NeonE46, NeonCabinDonors"); var ready = e46 != null ? e46.GetField("Ready") : null;
            double until = Time.realtimeSinceStartupAsDouble + 60;
            while (ready != null && filter != null && Array.IndexOf(filter, "bmw_m3_e46") >= 0 && !(bool)ready.GetValue(null) && Time.realtimeSinceStartupAsDouble < until) yield return null;
        }
        foreach (string id in (System.Collections.Generic.IReadOnlyList<string>)typeof(GarageVehicleCollection).GetField("StandardFleetIds", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).GetValue(null))
        {
            if (filter != null && Array.IndexOf(filter, id) < 0) continue;
            File.WriteAllText(Path.Combine(output, "progress.txt"), id);
            if (!(bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private).Invoke(selection, new object[] { id, false })) { log.AppendLine(id + ";selection failed"); continue; }
            car.enabled = true; car.EngineRunning = true; car.ClearDriverInput();
            yield return Frames(6);
            if (Array.IndexOf(args, "-neon-stand") >= 0) { yield return Stand(id); continue; }
            if (Array.IndexOf(args, "-neon-lamps") >= 0) { yield return LampShots(id); continue; }
            if (Array.IndexOf(args, "-neon-drive") >= 0) { yield return Drive(id); continue; }
            // Donor cabins load and bake in the background: wait for them (max 120 s).
            if ((id == "bmw" || id == "c63_coupe" || (id == "bmw_m8_f92" && Array.IndexOf(args, "-neon-m8-off") < 0) || (id == "audi_r8_v10_gt" && Array.IndexOf(args, "-neon-r8-off") < 0) || (id == "porsche_911_gt2_rs" && Array.IndexOf(args, "-neon-gt2-off") < 0) || ((id == "bmw_m4_g82" || id == "bmw_m4_f82" || id == "bmw_m5_f90" || id == "mercedes_s65_w222") && Array.IndexOf(args, "-neon-named-off") < 0) || (id == "porsche_911_gt3_rs_992" && Array.IndexOf(args, "-neon-gt3-off") < 0) || (id == "toyota_supra_a80" && Array.IndexOf(args, "-neon-supra-off") < 0)) && !(id == "c63_coupe" && Array.IndexOf(args, "-neon-c63-off") >= 0))
            {
                double until = Time.realtimeSinceStartupAsDouble + 120;
                Transform holderT = car.transform.Find("Selected car - " + id);
                string mark = id == "bmw" ? id + " donor interior" : id + " cabin upgrade";
                while (Time.realtimeSinceStartupAsDouble < until && (holderT == null || holderT.Find(mark) == null || holderT.Find("Cabin reflection probe") == null))
                { yield return null; holderT = car.transform.Find("Selected car - " + id); }
                log.AppendLine(id + ";" + mark + " " + (holderT != null && holderT.Find(mark) != null ? "da" : "FEHLT") + " nach " + Time.realtimeSinceStartup.ToString("F0") + " s");
                // the C63 occlusion bake runs after the upgrade (a few seconds)
                double settle = Time.realtimeSinceStartupAsDouble + (id != "bmw" ? 12 : 1);
                while (Time.realtimeSinceStartupAsDouble < settle) yield return null;
                yield return Frames(30);
            }
            if (lamps != null) lamps.ResetForVehicleSelection();
            yield return Cockpit(true); yield return Frames(4);
            Dump(id);
            File.WriteAllText(Path.Combine(output, id + "-kabine.txt"), NeonCabinLighting.LastScan + System.Environment.NewLine + string.Join(System.Environment.NewLine, NeonCabinLighting.ScannedNames));
            // Outside 3/4 view: paint and body must look exactly as before.
            follow.enabled = false; view.fieldOfView = 40;
            { Vector3 o = car.transform.TransformPoint(new Vector3(-3.2f, 1.25f, 4.2f)), aim = car.transform.TransformPoint(new Vector3(0f, .45f, .2f));
              view.transform.SetPositionAndRotation(o, Quaternion.LookRotation(aim - o)); }
            yield return Frames(3); yield return Photo(id + "-a0-aussen");
            // More outside views: rear 3/4, side, rear low (chase camera height), roof.
            var outside = new (Vector3 eye, Vector3 aim, string name)[] {
                (new Vector3(3.4f, 1.3f, -4.4f), new Vector3(0f, .45f, -.2f), "-a1-hinten"),
                (new Vector3(-5.2f, .9f, 0f), new Vector3(0f, .5f, 0f), "-a2-seite"),
                (new Vector3(0f, 1.6f, -6.5f), new Vector3(0f, .6f, 0f), "-a3-verfolger"),
                (new Vector3(-2.2f, 3.6f, -.6f), new Vector3(0f, .6f, 0f), "-a4-dach"),
                (new Vector3(-1.9f, .05f, 1.75f), new Vector3(-.55f, -.1f, 1.25f), "-a5-radhaus-vorn"),
                (new Vector3(-1.9f, .05f, -0.7f), new Vector3(-.55f, -.1f, -1.2f), "-a6-radhaus-hinten") };
            foreach (var o2 in outside)
            {
                Vector3 e2 = car.transform.TransformPoint(o2.eye), t2 = car.transform.TransformPoint(o2.aim);
                view.transform.SetPositionAndRotation(e2, Quaternion.LookRotation(t2 - e2)); yield return Frames(3);
                yield return Photo(id + o2.name);
            }
            // Rear close-up: lamps off, then position/tail lamps on.
            { Vector3 e3 = car.transform.TransformPoint(new Vector3(.9f, .75f, -4.2f)), t3 = car.transform.TransformPoint(new Vector3(0f, .35f, -2f));
              view.transform.SetPositionAndRotation(e3, Quaternion.LookRotation(t3 - e3)); }
            yield return Frames(3); yield return Photo(id + "-a7-heck-aus");
            if (lamps != null) { lamps.SetControls(false, false, false, true, false); yield return Wait(1.2f); yield return Photo(id + "-a8-heck-licht"); lamps.ResetForVehicleSelection(); yield return Frames(4); }
            // Front close-up: lamps off, then low beam on.
            { Vector3 e4 = car.transform.TransformPoint(new Vector3(-.9f, .7f, 4.3f)), t4 = car.transform.TransformPoint(new Vector3(0f, .3f, 2f));
              view.transform.SetPositionAndRotation(e4, Quaternion.LookRotation(t4 - e4)); }
            yield return Frames(3); yield return Photo(id + "-a9-front-aus");
            if (lamps != null) { lamps.SetControls(false, false, false, true, false); yield return Wait(1.2f); yield return Photo(id + "-a10-front-licht"); lamps.ResetForVehicleSelection(); yield return Frames(4); }
            follow.enabled = true;
            yield return Shots(id, "t");
            if (Array.IndexOf(args, "-neon-interior-fps") >= 0) yield return MeasureFps(id);
            if (night)
            {
                city.SetNight(true); yield return Reflections();
                if (lamps != null) lamps.SetControls(false, false, false, true, false);
                yield return Frames(6);
                follow.enabled = false; view.fieldOfView = 40;
                { Vector3 e3 = car.transform.TransformPoint(new Vector3(.9f, .75f, -4.2f)), t3 = car.transform.TransformPoint(new Vector3(0f, .35f, -2f));
                  view.transform.SetPositionAndRotation(e3, Quaternion.LookRotation(t3 - e3)); }
                yield return Wait(1.2f); yield return Photo(id + "-na8-heck-licht");
                { Vector3 e4 = car.transform.TransformPoint(new Vector3(-.9f, .7f, 4.3f)), t4 = car.transform.TransformPoint(new Vector3(0f, .3f, 2f));
                  view.transform.SetPositionAndRotation(e4, Quaternion.LookRotation(t4 - e4)); }
                yield return Frames(3); yield return Photo(id + "-na10-front-licht");
                { Vector3 e5 = car.transform.TransformPoint(new Vector3(0f, 1.6f, -7.5f)), t5 = car.transform.TransformPoint(new Vector3(0f, 0f, 12f));
                  view.transform.SetPositionAndRotation(e5, Quaternion.LookRotation(t5 - e5)); }
                yield return Frames(3); yield return Photo(id + "-na11-lichtkegel"); follow.enabled = true;
                yield return Shots(id, "n");
                city.SetNight(false); yield return Reflections();
            }
            if (ids) yield return IdShots(id);
            log.AppendLine(Clearance(id));
            log.AppendLine(id + ";ok");
        }
    }
}

// Holds the brake pedal for photos: after the controller has read the (empty) input, before the lighting system looks.
[DefaultExecutionOrder(5)]
public sealed class NeonQaBrake : MonoBehaviour
{
    public PrototypeCarController car; public bool on;
    static readonly FieldInfo braking = typeof(PrototypeCarController).GetField("braking", BindingFlags.Instance | BindingFlags.NonPublic);
    void Update() { if (on && car != null && braking != null) braking.SetValue(car, true); }
    void LateUpdate() { if (on && car != null && braking != null) braking.SetValue(car, true); }
}
