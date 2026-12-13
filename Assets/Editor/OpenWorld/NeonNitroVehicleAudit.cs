#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Run with -executeMethod NeonNitroVehicleAudit.Run (without -quit).
// Uses the actual selected model and injectable nitro input; no save data is changed.
[InitializeOnLoad]
public static class NeonNitroVehicleAudit
{
    private const string Running = "NeonNitroVehicleAudit.Running";
    static NeonNitroVehicleAudit() { EditorApplication.playModeStateChanged += OnState; }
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
            new GameObject("Nitro exhaust validation temporary").AddComponent<NeonNitroVehicleAuditRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }
    public static void Restore()
    {
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

public sealed class NeonNitroVehicleAuditRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private SimulationMode oldPhysics;
    private bool physicsChanged, finished;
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
        if (car == null || nitro == null || pops == null || selection == null || body == null || switchModel == null ||
            boost == null || update == null || sparks == null || charge == null || release == null || throttle == null ||
            braking == null || handbraking == null || gear == null || reverse == null)
        { Finish(false, "required vehicle components or injection hooks missing"); yield break; }
        oldPhysics = Physics.simulationMode; Physics.simulationMode = SimulationMode.Script; physicsChanged = true;
        car.enabled = false; nitro.enabled = false; pops.enabled = false;
        body.isKinematic = false; body.constraints = RigidbodyConstraints.None; body.useGravity = false;
        body.position = new Vector3(0f, .8f, 25f); body.rotation = Quaternion.identity;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
        car.EngineRunning = true; throttle.SetValue(car, 1f); braking.SetValue(car, false); handbraking.SetValue(car, false);
        reverse.SetValue(car, false); gear.SetValue(car, 1);
        var cameraObject = new GameObject("Nitro exhaust validation camera");
        var camera = cameraObject.AddComponent<Camera>(); camera.fieldOfView = 35f;
        camera.transform.position = body.transform.TransformPoint(new Vector3(0f, .12f, -7.5f));
        camera.transform.rotation = Quaternion.LookRotation(body.transform.TransformPoint(new Vector3(0f, -.35f, -2.0f)) - camera.transform.position, Vector3.up);
        string[] ids = { "bmw_m4_f82", "ferrari_laferrari", "bmw", "c63_coupe", "bmw_m4_g82", "lamborghini_svj", "bugatti_chiron", "porsche_911_turbo_s", "bmw_m8_f92", "porsche_911_gt2_rs", "bmw_m5_f90", "nissan_skyline_rb26", "audi_r8_v10_gt" };
        foreach (string id in ids)
        {
            if (!(bool)switchModel.Invoke(selection, new object[] { id, false })) { Finish(false, id + " selection failed"); yield break; }
            yield return null; yield return null;
            // Keep the requested telemetry fixed after selecting the model.
            car.EngineRunning = true; throttle.SetValue(car, 1f); braking.SetValue(car, false); handbraking.SetValue(car, false);
            reverse.SetValue(car, false); gear.SetValue(car, 1); charge.SetValue(nitro, 1f); release.SetValue(nitro, false);
            boost.Invoke(nitro, new object[] { false, .02f }); update.Invoke(nitro, null);
            var jets = sparks.GetValue(nitro) as ParticleSystem[];
            int expectedOutlets = id == "nissan_skyline_rb26" ? 1 :
                id == "lamborghini_svj" || id == "audi_r8_v10_gt" || id == "porsche_911_gt2_rs" ? 2 : 4;
            if (nitro.IsBoosting || jets == null || jets.Length != expectedOutlets) { Finish(false, id + " has incorrect inactive outlet count"); yield break; }
            foreach (var jet in jets) if (jet == null || jet.isEmitting) { Finish(false, id + " emitted while boost off"); yield break; }
            Save(camera, id + "-off.png");
            boost.Invoke(nitro, new object[] { true, .02f }); update.Invoke(nitro, null);
            if (!nitro.IsBoosting) { Finish(false, id + " boost did not activate"); yield break; }
            for (int i = 0; i < jets.Length; i++)
            {
                if (jets[i] == null || !jets[i].isEmitting || jets[i].transform.parent != car.transform ||
                    Vector3.Dot(jets[i].transform.forward, -car.transform.forward) < .99f)
                { Finish(false, id + " outlet " + (i + 1) + " not emitting from rearward chassis mount"); yield break; }
            }
            yield return new WaitForSecondsRealtime(.35f); yield return null;
            for (int i = 0; i < jets.Length; i++)
                if (jets[i].particleCount <= 0) { Finish(false, id + " outlet " + (i + 1) + " has no visible particles"); yield break; }
            Save(camera, id + "-boost.png");
            camera.transform.position = body.transform.TransformPoint(new Vector3(3f, .15f, -5.2f));
            camera.transform.rotation = Quaternion.LookRotation(body.transform.TransformPoint(new Vector3(0f, -.30f, -2f)) - camera.transform.position, Vector3.up);
            Save(camera, id + "-side.png");
            camera.transform.position = body.transform.TransformPoint(new Vector3(0f, .12f, -7.5f));
            camera.transform.rotation = Quaternion.LookRotation(body.transform.TransformPoint(new Vector3(0f, -.35f, -2f)) - camera.transform.position, Vector3.up);
            boost.Invoke(nitro, new object[] { false, .02f }); update.Invoke(nitro, null);
            if (nitro.IsBoosting) { Finish(false, id + " boost stayed on after release"); yield break; }
            foreach (var jet in jets) if (jet != null && jet.isEmitting) { Finish(false, id + " particles emit after release"); yield break; }
            foreach (var jet in jets) if (jet != null) jet.Clear();
            var popType = typeof(M4ExhaustBubbles);
            popType.GetMethod("DestroyFlames", Private).Invoke(pops, null);
            // Destroy is deferred to the end of the frame; let the previous
            // vehicle's particles disappear before capturing this model.
            yield return null;
            popType.GetField("flameVehicleId", Private).SetValue(pops, id);
            popType.GetField("lastRelease", Private).SetValue(pops, -10f);
            var popUpdate = popType.GetMethod("Update", Private);
            var rpmField = typeof(PrototypeCarController).GetField("engineRpm", Private);
            if (rpmField == null) { Finish(false, "engine RPM hook unavailable"); yield break; }
            for (int attempt = 0; attempt < 12 && popType.GetField("flames", Private).GetValue(pops) == null; attempt++)
            {
                rpmField.SetValue(car, car.MaxEngineRpm * .8f);
                throttle.SetValue(car, 1f); popUpdate.Invoke(pops, null);
                throttle.SetValue(car, 0f); popUpdate.Invoke(pops, null);
                popType.GetField("lastRelease", Private).SetValue(pops, -10f);
            }
            var orange = (ParticleSystem[])popType.GetField("flames", Private).GetValue(pops);
            if (orange == null || orange.Length != expectedOutlets) { Finish(false, id + " no orange flame after throttle release or incorrect outlet count"); yield break; }
            for (int i = 0; i < orange.Length; i++)
                if (Vector3.Distance(orange[i].transform.localPosition, jets[i].transform.localPosition) > .001f)
                { Finish(false, id + " orange and nitro outlets differ"); yield break; }
            foreach (var flame in orange) flame.Simulate(.07f, false, false, false);
            Save(camera, id + "-orange.png");
            camera.transform.position = body.transform.TransformPoint(new Vector3(3f, .15f, -5.2f));
            camera.transform.rotation = Quaternion.LookRotation(body.transform.TransformPoint(new Vector3(0f, -.30f, -2f)) - camera.transform.position, Vector3.up);
            Save(camera, id + "-orange-side.png");
            camera.transform.position = body.transform.TransformPoint(new Vector3(0f, .12f, -7.5f));
            camera.transform.rotation = Quaternion.LookRotation(body.transform.TransformPoint(new Vector3(0f, -.35f, -2f)) - camera.transform.position, Vector3.up);
            Debug.Log("NITRO EXHAUST VEHICLE PASS " + id + " " + expectedOutlets + " backward emitters; off / on / release; inspect visual alignment");
        }
        Finish(true, "all 15 selected models, real boost gates and per-model outlet counts; screenshots require inspection");
    }
    private static void Save(Camera camera, string name)
    {
        string folder = Path.GetFullPath("Projektmaterial/Vorschauen/NitroFahrzeugAudit");
        Directory.CreateDirectory(folder);
        var oldTarget = camera.targetTexture; var oldActive = RenderTexture.active;
        var target = new RenderTexture(1280, 720, 24); var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        try { camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply(); File.WriteAllBytes(Path.Combine(folder, name), image.EncodeToPNG()); }
        finally { camera.targetTexture = oldTarget; RenderTexture.active = oldActive; Destroy(image); Destroy(target); }
    }
    private void Finish(bool ok, string detail)
    {
        if (finished) return; finished = true;
        if (physicsChanged) Physics.simulationMode = oldPhysics;
        NeonNitroVehicleAudit.Restore();
        Debug.Log("NITRO VEHICLE AUDIT " + (ok ? "PASS: " : "FAIL: ") + detail);
        EditorApplication.Exit(ok ? 0 : 1);
    }
}
#endif
