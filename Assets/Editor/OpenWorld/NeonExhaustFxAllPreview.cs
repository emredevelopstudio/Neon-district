#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Run with -executeMethod NeonExhaustFxAllPreview.Run (without -quit).
// Close-up captures of nitro and overrun flame for the whole fleet, with the
// AMG GT 63 S as reference look. Uses injected nitro input; no save data changes.
[InitializeOnLoad]
public static class NeonExhaustFxAllPreview
{
    private const string Running = "NeonExhaustFxAllPreview.Running";
    static NeonExhaustFxAllPreview() { EditorApplication.playModeStateChanged += OnState; }
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void OnState(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Exhaust FX preview temporary").AddComponent<NeonExhaustFxAllPreviewRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }
    public static void Restore()
    {
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

// Runs after VehicleNitro (0) and before MercedesAmgGt63Exhaust (110), so a
// held boost can be injected for the AMG, whose jets need an enabled nitro.
[DefaultExecutionOrder(50)]
public sealed class NeonExhaustFxAllPreviewRunner : MonoBehaviour
{
    private VehicleNitro heldNitro;
    private MethodInfo heldBoost;
    private void Update()
    {
        if (heldNitro != null && heldBoost != null) heldBoost.Invoke(heldNitro, new object[] { true, Time.deltaTime });
    }

    // Per outlet: mesh vertices within 9 cm (x/y) that are nearer to this
    // outlet than to any other one (pipe pairs stay apart). The rear-most of
    // them is the lip; the x/y bounding box of everything within 12 mm of
    // that lip gives the opening's centre and outer diameter.
    private static string MeasureLips(Transform chassis, Transform visual, Vector3[] outlets)
    {
        var sb = new System.Text.StringBuilder();
        var near = new System.Collections.Generic.List<Vector3>[outlets.Length];
        for (int o = 0; o < outlets.Length; o++) near[o] = new System.Collections.Generic.List<Vector3>();
        int unreadable = 0;
        foreach (var filter in visual.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = filter.sharedMesh;
            if (mesh == null) continue;
            if (!mesh.isReadable) { unreadable++; continue; }
            Matrix4x4 toCar = chassis.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            foreach (var v in mesh.vertices)
            {
                Vector3 p = toCar.MultiplyPoint3x4(v);
                int best = -1; float bestD = .09f;
                for (int o = 0; o < outlets.Length; o++)
                {
                    if (Mathf.Abs(p.z - outlets[o].z) > .35f) continue;
                    float d = Mathf.Max(Mathf.Abs(p.x - outlets[o].x), Mathf.Abs(p.y - outlets[o].y));
                    if (d < bestD) { bestD = d; best = o; }
                }
                if (best >= 0) near[best].Add(p);
            }
        }
        for (int o = 0; o < outlets.Length; o++)
        {
            float rear = float.PositiveInfinity;
            foreach (var p in near[o]) rear = Mathf.Min(rear, p.z);
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity), max = -min; int n = 0;
            foreach (var p in near[o]) if (p.z <= rear + .012f) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); n++; }
            Vector2 c = (min + max) * .5f, size = max - min;
            sb.Append("  outlet" + (o + 1) + " pos=" + outlets[o].ToString("F3") +
                (n > 0 ? " lipZ=" + rear.ToString("F3") + " gap=" + (rear - outlets[o].z).ToString("F3") +
                         " centre=(" + c.x.ToString("F3") + "," + c.y.ToString("F3") + ") size=(" + size.x.ToString("F3") + "," + size.y.ToString("F3") + ")" : " no mesh") +
                " pts=" + near[o].Count + "/" + n + " unreadable=" + unreadable + "\n");
        }
        return sb.ToString();
    }
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private static readonly string[] Ids = {
        MercedesAmgGt63Visuals.Id, "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82", "lamborghini_svj", "bugatti_chiron",
        "porsche_911_turbo_s", "bmw_m8_f92", "porsche_911_gt2_rs", "bmw_m5_f90", "nissan_skyline_rb26",
        "audi_r8_v10_gt", "ferrari_laferrari", "porsche_911_gt3_rs_992", "nissan_gtr_r35_nismo", "toyota_supra_a80" };
    private SimulationMode oldPhysics;
    private bool physicsChanged, finished;
    private Camera cam;
    private Transform carT;

    private IEnumerator Start()
    {
        Time.timeScale = 1f;
        yield return null;
        yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var nitro = car != null ? car.GetComponent<VehicleNitro>() : null;
        var pops = car != null ? car.GetComponent<M4ExhaustBubbles>() : null;
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        var switchModel = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private);
        var boost = typeof(VehicleNitro).GetMethod("UpdateBoost", Private);
        var update = typeof(VehicleNitro).GetMethod("UpdateExhaustSparks", Private);
        var sparks = typeof(VehicleNitro).GetField("exhaustSparks", Private);
        var charge = typeof(VehicleNitro).GetField("charge", Private);
        var release = typeof(VehicleNitro).GetField("mustRelease", Private);
        var throttle = typeof(PrototypeCarController).GetField("throttle", Private);
        var braking = typeof(PrototypeCarController).GetField("braking", Private);
        var handbraking = typeof(PrototypeCarController).GetField("handbraking", Private);
        var gear = typeof(PrototypeCarController).GetField("displayGear", Private);
        var reverse = typeof(PrototypeCarController).GetField("displayReverse", Private);
        var rpmField = typeof(PrototypeCarController).GetField("engineRpm", Private);
        if (car == null || nitro == null || pops == null || selection == null || body == null || switchModel == null ||
            boost == null || update == null || sparks == null || charge == null || release == null || throttle == null ||
            braking == null || handbraking == null || gear == null || reverse == null || rpmField == null)
        { Finish(false, "required vehicle components or injection hooks missing"); yield break; }
        oldPhysics = Physics.simulationMode; Physics.simulationMode = SimulationMode.Script; physicsChanged = true;
        car.enabled = false; nitro.enabled = false; pops.enabled = false;
        body.isKinematic = true;
        body.position = new Vector3(0f, .8f, 25f); body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
        carT = car.transform;
        cam = new GameObject("Exhaust FX preview camera").AddComponent<Camera>(); cam.fieldOfView = 30f;
        var popType = typeof(M4ExhaustBubbles);
        var city = FindFirstObjectByType<NeonCityLighting>();
        string report = "";
        foreach (string id in Ids)
        {
            if (!(bool)switchModel.Invoke(selection, new object[] { id, false })) { Finish(false, id + " selection failed"); yield break; }
            yield return null; yield return null;
            car.EngineRunning = true; throttle.SetValue(car, 1f); braking.SetValue(car, false); handbraking.SetValue(car, false);
            reverse.SetValue(car, false); gear.SetValue(car, 1); rpmField.SetValue(car, car.MaxEngineRpm * .8f);
            charge.SetValue(nitro, 1f); release.SetValue(nitro, false);
            bool amg = id == MercedesAmgGt63Visuals.Id;
            var amgFx = amg ? car.GetComponent<MercedesAmgGt63Exhaust>() : null;
            if (amg && amgFx == null) { Finish(false, "AMG exhaust component missing"); yield break; }

            var visual = carT.Find("Selected car - " + id);
            if (visual != null) report += id + " lips:\n" + MeasureLips(carT, visual, VehicleNitro.ExhaustOutletPositions(id));

            // --- Nitro
            if (amg) { nitro.enabled = true; heldNitro = nitro; heldBoost = boost; }
            boost.Invoke(nitro, new object[] { true, .02f }); update.Invoke(nitro, null);
            if (!nitro.IsBoosting) { Finish(false, id + " boost did not activate"); yield break; }
            var jets = sparks.GetValue(nitro) as ParticleSystem[];
            int outlets = amg ? amgFx.OutletCount : VehicleNitro.ExhaustOutletPositions(id).Length;
            if (!amg && (jets == null || jets.Length != outlets)) { Finish(false, id + " nitro outlet count"); yield break; }
            yield return new WaitForSecondsRealtime(.4f);
            if (!amg) foreach (var jet in jets) if (jet.particleCount <= 0) { Finish(false, id + " nitro has no particles"); yield break; }
            Shot(id, "nitro-heck", new Vector3(0f, .05f, -5.6f));
            Shot(id, "nitro-seite", new Vector3(2.4f, .05f, -4.9f));
            heldNitro = null;
            if (amg) { yield return null; nitro.enabled = false; }
            boost.Invoke(nitro, new object[] { false, .02f }); update.Invoke(nitro, null);
            if (!amg) foreach (var jet in jets) { if (jet.isEmitting) { Finish(false, id + " nitro emits after release"); yield break; } jet.Clear(); }
            yield return new WaitForSecondsRealtime(.4f);

            // --- Overrun flame
            ParticleSystem[] flames;
            if (amg)
            {
                typeof(MercedesAmgGt63Exhaust).GetMethod("QaFlame", Private).Invoke(amgFx, new object[] { 1f });
                var layers = car.GetComponent<NeonExhaustFxAmgLayers>();
                if (layers == null) { Finish(false, "AMG exhaust layers missing"); yield break; }
                typeof(NeonExhaustFxAmgLayers).GetMethod("QaPop", Private).Invoke(layers, new object[] { 1f });
                flames = ((System.Collections.Generic.List<ParticleSystem>)typeof(MercedesAmgGt63Exhaust).GetField("flames", Private).GetValue(amgFx)).ToArray();
            }
            else
            {
                popType.GetMethod("DestroyFlames", Private).Invoke(pops, null);
                yield return null;
                popType.GetField("flameVehicleId", Private).SetValue(pops, id);
                popType.GetField("lastRelease", Private).SetValue(pops, -10f);
                popType.GetField("flameStrength", Private).SetValue(pops, 1f);
                popType.GetField("flameSizeScale", Private).SetValue(pops, 1f);
                popType.GetMethod("CreateFlames", Private).Invoke(pops, new object[] { id });
                popType.GetMethod("EmitFlame", Private).Invoke(pops, null);
                flames = (ParticleSystem[])popType.GetField("flames", Private).GetValue(pops);
                if (flames == null || flames.Length != outlets) { Finish(false, id + " flame outlet count"); yield break; }
                for (int i = 0; i < flames.Length; i++)
                    if (Vector3.Distance(flames[i].transform.localPosition, jets[i].transform.localPosition) > .001f)
                    { Finish(false, id + " flame and nitro outlets differ"); yield break; }
            }
            SimulateLive(.045f);
            Shot(id, "flamme-heck", new Vector3(0f, .05f, -5.6f));
            Shot(id, "flamme-seite", new Vector3(2.4f, .05f, -4.9f));

            // --- Night: flame and nitro side views
            if (city != null) city.SetNight(true);
            yield return null;
            foreach (var ps in carT.GetComponentsInChildren<ParticleSystem>(true)) ps.Clear(false);
            if (amg)
            {
                typeof(MercedesAmgGt63Exhaust).GetMethod("QaFlame", Private).Invoke(amgFx, new object[] { 1f });
                typeof(NeonExhaustFxAmgLayers).GetMethod("QaPop", Private).Invoke(car.GetComponent<NeonExhaustFxAmgLayers>(), new object[] { 1f });
            }
            else popType.GetMethod("EmitFlame", Private).Invoke(pops, null);
            SimulateLive(.045f);
            Shot(id, "flamme-nacht", new Vector3(2.4f, .05f, -4.9f));
            foreach (var ps in carT.GetComponentsInChildren<ParticleSystem>(true)) ps.Clear(false);
            if (amg) { nitro.enabled = true; heldNitro = nitro; heldBoost = boost; }
            charge.SetValue(nitro, 1f); release.SetValue(nitro, false);
            boost.Invoke(nitro, new object[] { true, .02f }); update.Invoke(nitro, null);
            if (!amg) foreach (var jet in jets) if (!jet.isPlaying) jet.Play(true);
            for (int f = 0; f < 8; f++) { yield return null; if (!amg) update.Invoke(nitro, null); }
            yield return new WaitForSecondsRealtime(.3f);
            if (!amg) update.Invoke(nitro, null);
            Shot(id, "nitro-nacht", new Vector3(2.4f, .05f, -4.9f));
            heldNitro = null;
            if (amg) { yield return null; nitro.enabled = false; }
            boost.Invoke(nitro, new object[] { false, .02f }); update.Invoke(nitro, null);
            if (city != null) city.SetNight(false);
            foreach (var ps in carT.GetComponentsInChildren<ParticleSystem>(true)) ps.Clear(false);
            yield return null;
            var pipeScale = Type.GetType("NeonExhaustFx, Assembly-CSharp")?.GetMethod("PipeScale", BindingFlags.NonPublic | BindingFlags.Static);
            report += id + " outlets=" + outlets + " pipeScale=" + (pipeScale != null ? pipeScale.Invoke(null, new object[] { id }) : "?") + "\n";
            Debug.Log("EXHAUST FX PREVIEW " + id + " outlets=" + outlets);
        }
        File.WriteAllText(Path.Combine(Folder(), "bericht.txt"), report);
        Finish(true, Ids.Length + " vehicles captured (nitro + flame, rear + side); screenshots require inspection");
    }

    // Freeze every live exhaust layer (bodies, children, AMG extras) a few
    // milliseconds after the pop, so a capture shows a mid-burst frame.
    private void SimulateLive(float seconds)
    {
        foreach (var ps in carT.GetComponentsInChildren<ParticleSystem>(true))
            if (ps.particleCount > 0) ps.Simulate(seconds, false, false, false);
    }

    private static string Folder()
    {
        string folder = Path.GetFullPath("Projektmaterial/Vorschauen/AuspuffFxAlle");
        Directory.CreateDirectory(folder);
        return folder;
    }

    private void Shot(string id, string view, Vector3 local)
    {
        cam.transform.position = carT.TransformPoint(local);
        cam.transform.rotation = Quaternion.LookRotation(carT.TransformPoint(new Vector3(0f, -.36f, -2.2f)) - cam.transform.position, Vector3.up);
        var oldTarget = cam.targetTexture; var oldActive = RenderTexture.active;
        var target = new RenderTexture(960, 540, 24); var image = new Texture2D(960, 540, TextureFormat.RGB24, false);
        try
        {
            cam.targetTexture = target; cam.Render(); RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); image.Apply();
            File.WriteAllBytes(Path.Combine(Folder(), id + "-" + view + ".png"), image.EncodeToPNG());
        }
        finally { cam.targetTexture = oldTarget; RenderTexture.active = oldActive; Destroy(image); Destroy(target); }
    }

    private void Finish(bool ok, string detail)
    {
        if (finished) return; finished = true;
        if (physicsChanged) Physics.simulationMode = oldPhysics;
        NeonExhaustFxAllPreview.Restore();
        Debug.Log("EXHAUST FX PREVIEW " + (ok ? "PASS: " : "FAIL: ") + detail);
        EditorApplication.Exit(ok ? 0 : 1);
    }
}
#endif
