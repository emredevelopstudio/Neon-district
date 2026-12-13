#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Run with -executeMethod NeonSvjNitroValidation.Run (without -quit).
// Uses the actual selected model and injectable nitro input; no save data is changed.
[InitializeOnLoad]
public static class NeonSvjNitroValidation
{
    private const string Running = "NeonSvjNitroValidation.Running";
    static NeonSvjNitroValidation() { EditorApplication.playModeStateChanged += OnState; }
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
            new GameObject("Nitro exhaust validation temporary").AddComponent<NeonSvjNitroRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }
    public static void Restore()
    {
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

public sealed class NeonSvjNitroRunner : MonoBehaviour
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
        if (car == null || nitro == null || selection == null || body == null || switchModel == null ||
            boost == null || update == null || sparks == null || charge == null || release == null || throttle == null ||
            braking == null || handbraking == null || gear == null || reverse == null)
        { Finish(false, "required vehicle components or injection hooks missing"); yield break; }
        oldPhysics = Physics.simulationMode; Physics.simulationMode = SimulationMode.Script; physicsChanged = true;
        car.enabled = false; nitro.enabled = false;
        body.isKinematic = false; body.constraints = RigidbodyConstraints.None; body.useGravity = false;
        body.position = new Vector3(0f, .8f, 25f); body.rotation = Quaternion.identity;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
        car.EngineRunning = true; throttle.SetValue(car, 1f); braking.SetValue(car, false); handbraking.SetValue(car, false);
        reverse.SetValue(car, false); gear.SetValue(car, 1);
        var cameraObject = new GameObject("Nitro exhaust validation camera");
        var camera = cameraObject.AddComponent<Camera>(); camera.fieldOfView = 35f;
        camera.transform.position = body.transform.TransformPoint(new Vector3(0f, .25f, -6.5f));
        camera.transform.rotation = Quaternion.LookRotation(body.transform.TransformPoint(new Vector3(0f, -.08f, -2.35f)) - camera.transform.position, Vector3.up);
        string[] ids = { "lamborghini_svj" };
        foreach (string id in ids)
        {
            if (!(bool)switchModel.Invoke(selection, new object[] { id, false })) { Finish(false, id + " selection failed"); yield break; }
            yield return null; yield return null;
            // Keep the requested telemetry fixed after selecting the model.
            car.EngineRunning = true; throttle.SetValue(car, 1f); braking.SetValue(car, false); handbraking.SetValue(car, false);
            reverse.SetValue(car, false); gear.SetValue(car, 1); charge.SetValue(nitro, 1f); release.SetValue(nitro, false);
            boost.Invoke(nitro, new object[] { false, .02f }); update.Invoke(nitro, null);
            var jets = sparks.GetValue(nitro) as ParticleSystem[];
            if (nitro.IsBoosting || jets == null || jets.Length != 2) { Finish(false, id + " should have two inactive outlets"); yield break; }
            foreach (var jet in jets) if (jet == null || jet.isEmitting) { Finish(false, id + " emitted while boost off"); yield break; }
            // Compare against the imported mesh, not only against fixed values.
            // The rear-most 15 mm of each source pipe approximates its visible
            // lip; the screenshot remains necessary for shape/occlusion checks.
            var visual = body.transform.Find("Selected car - " + id);
            if (visual == null || !TryPipeLip(visual, body.transform, "left_pipe", out Vector3 lipA) ||
                !TryPipeLip(visual, body.transform, "right_pipe", out Vector3 lipB))
            { Finish(false, "SVJ pipe meshes unavailable or unreadable"); yield break; }
            Vector3 a = body.transform.InverseTransformPoint(jets[0].transform.position);
            Vector3 b = body.transform.InverseTransformPoint(jets[1].transform.position);
            // Pair by minimum total distance: glTF coordinate conversion may
            // exchange imported left/right names when rotated to face +Z.
            float direct = Vector3.Distance(a, lipA) + Vector3.Distance(b, lipB);
            float swapped = Vector3.Distance(a, lipB) + Vector3.Distance(b, lipA);
            Vector3 targetA = direct <= swapped ? lipA : lipB;
            Vector3 targetB = direct <= swapped ? lipB : lipA;
            if (!NearPipe(a, targetA) || !NearPipe(b, targetB))
            { Finish(false, "nitro emitters misaligned: " + a + "/" + b + " vs " + lipA + "/" + lipB); yield break; }
            Debug.Log("SVJ NITRO PIPE COORDINATES jets=" + a + "/" + b + " lips=" + lipA + "/" + lipB);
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
            boost.Invoke(nitro, new object[] { false, .02f }); update.Invoke(nitro, null);
            if (nitro.IsBoosting) { Finish(false, id + " boost stayed on after release"); yield break; }
            foreach (var jet in jets) if (jet != null && jet.isEmitting) { Finish(false, id + " particles emit after release"); yield break; }
            Debug.Log("SVJ NITRO EXHAUST VEHICLE PASS " + id + " two attached backward emitters; off / on / release; inspect visual alignment");
        }
        Finish(true, "SVJ real boost gates and two particle systems; screenshot inspection required, no manual driving test");
    }
    private static bool NearPipe(Vector3 jet, Vector3 lip)
    {
        return Mathf.Abs(jet.x - lip.x) < .065f && Mathf.Abs(jet.y - lip.y) < .08f && Mathf.Abs(jet.z - lip.z) < .06f;
    }
    private static bool TryPipeLip(Transform model, Transform chassis, string name, out Vector3 lip)
    {
        lip = Vector3.zero;
        MeshFilter found = null;
        foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            if (filter.name == name && filter.sharedMesh != null)
            { if (found != null) return false; found = filter; }
        if (found == null || !found.sharedMesh.isReadable) return false;
        var vertices = found.sharedMesh.vertices;
        if (vertices.Length == 0) return false;
        Matrix4x4 toCar = chassis.worldToLocalMatrix * found.transform.localToWorldMatrix;
        float rearZ = float.PositiveInfinity;
        foreach (Vector3 vertex in vertices) rearZ = Mathf.Min(rearZ, toCar.MultiplyPoint3x4(vertex).z);
        int count = 0;
        foreach (Vector3 vertex in vertices)
        {
            Vector3 p = toCar.MultiplyPoint3x4(vertex);
            if (p.z <= rearZ + .015f) { lip += p; count++; }
        }
        if (count == 0) return false;
        lip /= count;
        return true;
    }
    private static void Save(Camera camera, string name)
    {
        string folder = Path.GetFullPath("Projektmaterial/Vorschauen/SVJ-Nitro");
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
        NeonSvjNitroValidation.Restore();
        Debug.Log("SVJ NITRO EXHAUST " + (ok ? "PASS: " : "FAIL: ") + detail);
        EditorApplication.Exit(ok ? 0 : 1);
    }
}
#endif
