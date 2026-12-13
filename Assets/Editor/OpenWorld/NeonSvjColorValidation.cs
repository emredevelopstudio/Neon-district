#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Unity batch run: -executeMethod NeonSvjColorValidation.Run -muteaudio
// -neon-mute-audio (omit -quit; the Play Mode test exits itself).
[InitializeOnLoad]
public static class NeonSvjColorValidation
{
    private const string Running = "NeonSvjColorValidation.Running";
    static NeonSvjColorValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (SessionState.GetBool(Running, false) && state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("SVJ color validation").AddComponent<NeonSvjColorValidationRunner>();
    }
    public static void Finish(bool ok, string detail)
    {
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
        Debug.Log("SVJ COLOR VALIDATION " + (ok ? "PASS: " : "FAIL: ") + detail);
        EditorApplication.Exit(ok ? 0 : 1);
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonSvjColorValidationRunner : MonoBehaviour
{
    private SimulationMode oldPhysics;
    private bool physicsChanged;

    private IEnumerator Start()
    {
        IEnumerator test = Checks();
        while (true)
        {
            bool more; object current = null;
            try { more = test.MoveNext(); if (more) current = test.Current; }
            catch (Exception e) { Finish(false, e.ToString()); yield break; }
            if (!more) yield break;
            yield return current;
        }
    }

    private IEnumerator Checks()
    {
        yield return null; yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        Require(car != null && selection != null && collection != null, "scene vehicle or collection missing");
        Require(selection.ActiveVehicleId != "lamborghini_svj", "isolated initial car unexpectedly SVJ");
        var source = Resources.Load<GameObject>("GarageVehicles/lamborghini_svj");
        Require(source != null, "SVJ resource missing");

        // The normal villa parking API creates the real parked visual.
        Vector3[] spots = new Vector3[16];
        for (int i = 0; i < spots.Length; i++) spots[i] = new Vector3(i * 8f, 1f, 25f);
        selection.EnterInterior(collection, spots);
        var parked = GameObject.Find("Villa parked - lamborghini_svj");
        Require(parked != null, "SVJ parked visual not created by garage");
        CheckMaterials(parked, source, "parked");
        selection.LeaveInterior();

        Require(selection.BeginRaceSelection(), "could not start nonpersistent race selection");
        Require(selection.TrySelectRaceVehicle("lamborghini_svj", collection), "could not select SVJ through game API");
        var selected = car.transform.Find("Selected car - lamborghini_svj");
        Require(selected != null && selection.ActiveVehicleId == "lamborghini_svj", "selected visual missing");
        yield return null; yield return null;
        CheckMaterials(selected.gameObject, source, "selected");

        oldPhysics = Physics.simulationMode; Physics.simulationMode = SimulationMode.Script; physicsChanged = true;
        car.enabled = false;
        var rigidbody = car.GetComponent<Rigidbody>();
        rigidbody.useGravity = false; rigidbody.linearVelocity = Vector3.zero; rigidbody.angularVelocity = Vector3.zero;
        rigidbody.position = new Vector3(0f, .8f, 25f); rigidbody.rotation = Quaternion.identity;
        car.transform.SetPositionAndRotation(rigidbody.position, rigidbody.rotation); Physics.SyncTransforms();
        yield return null; yield return null;
        string folder = Path.GetFullPath("Projektmaterial/Vorschauen/SVJ-Schwarz-Silber");
        Directory.CreateDirectory(folder);
        Capture(car.transform, Path.Combine(folder, "SVJ-Aussenansicht.png"));
        Finish(true, "actual parked and selected SVJ: black body, silver rims, four untouched tires; outside screenshot for visual review");
    }

    private static void CheckMaterials(GameObject model, GameObject source, string label)
    {
        Material originalSkin = FindSource(source, "SKIN_00");
        Material originalSecondarySkin = FindSource(source, "SKIN_01");
        Material originalRim = FindSource(source, "All_Disk_d1");
        Material originalTire = FindSource(source, "4k_tire");
        Material originalAero = FindSource(source, "extcarbonao");
        Require(originalSkin != null && originalSecondarySkin != null && originalRim != null && originalTire != null && originalAero != null, "original source materials missing");
        int bodies = 0, secondaryBodies = 0, rims = 0, tires = 0, aero = 0, intake = 0;
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true)) foreach (var m in renderer.sharedMaterials)
        {
            if (m == null) continue;
            if (m.name.StartsWith("SKIN_00", StringComparison.Ordinal))
            {
                bodies++;
                Require(m != originalSkin && m.HasProperty("baseColorFactor"), label + " body has no independent color material");
                var color = m.GetColor("baseColorFactor");
                Require(color.r < .2f && color.g < .2f && color.b < .2f, label + " body is not black: " + color);
                Require(m.GetTexture("baseColorTexture") == originalSkin.GetTexture("baseColorTexture"), label + " body AO texture changed");
            }
            else if (m.name.StartsWith("SKIN_01", StringComparison.Ordinal))
            {
                secondaryBodies++;
                Require(m != originalSecondarySkin && m.HasProperty("baseColorFactor"), label + " secondary body has no independent color material");
                var color = m.GetColor("baseColorFactor");
                Require(color.r < .2f && color.g < .2f && color.b < .2f, label + " secondary body is not black: " + color);
                Require(m.GetTexture("baseColorTexture") == originalSecondarySkin.GetTexture("baseColorTexture"), label + " secondary body AO texture changed");
            }
            else if (m.name.StartsWith("All_Disk_d1", StringComparison.Ordinal))
            {
                rims++;
                Require(m != originalRim && m.HasProperty("baseColorFactor"), label + " rim has no independent color material");
                var color = m.GetColor("baseColorFactor");
                Require(color.r > .35f && color.g > .35f && color.b > .35f &&
                        Mathf.Abs(color.r - color.g) < .1f && Mathf.Abs(color.g - color.b) < .1f,
                        label + " rim is not silver: " + color);
                Require(!m.HasProperty("metallicFactor") || m.GetFloat("metallicFactor") >= .5f,
                        label + " rim has lost its metallic finish");
                Require(m.GetTexture("baseColorTexture") == originalRim.GetTexture("baseColorTexture"), label + " rim AO texture changed");
            }
            else if (m.name.StartsWith("extcarbonao", StringComparison.Ordinal))
            {
                aero++;
                Require(m != originalAero && m.HasProperty("baseColorFactor"), label + " aero is not instance-local");
                var color = m.GetColor("baseColorFactor");
                Require(color.r < .2f && color.g < .2f && color.b < .2f, label + " aero is not dark");
                Require(m.GetTexture("baseColorTexture") == originalAero.GetTexture("baseColorTexture"), label + " aero texture changed");
            }
            else if ((renderer.name == "chassis_a_SUB1" && m.name.StartsWith("grill2", StringComparison.Ordinal)) ||
                     (renderer.name == "chassis_ok_SUB5" && m.name.StartsWith("radiator", StringComparison.Ordinal)))
            {
                intake++;
                var color = m.GetColor("baseColorFactor");
                Require(color.r < .2f && color.g < .2f && color.b < .2f, label + " intake is not dark");
            }
            else if (m.name.StartsWith("4k_tire", StringComparison.Ordinal))
            {
                tires++;
                Require(m == originalTire, label + " tire material was unexpectedly modified");
            }
        }
        Require(bodies >= 7 && secondaryBodies >= 1 && rims == 4 && tires == 4 && aero >= 16 && intake == 2, label + " material count: body=" + bodies + " secondary=" + secondaryBodies + " rim=" + rims + " tire=" + tires + " aero=" + aero + " intake=" + intake);
        Debug.Log("SVJ COLOR " + label + " body=" + bodies + " rim=" + rims + " tire=" + tires + " aero=" + aero + " intake=" + intake);
    }
    private static Material FindSource(GameObject asset, string name)
    {
        foreach (var renderer in asset.GetComponentsInChildren<Renderer>(true))
            foreach (var m in renderer.sharedMaterials)
                if (m != null && m.name == name) return m;
        return null;
    }
    private static void Capture(Transform car, string path)
    {
        var go = new GameObject("SVJ color preview camera");
        var cam = go.AddComponent<Camera>();
        var old = RenderTexture.active;
        var rt = new RenderTexture(1280, 720, 24);
        var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        try
        {
            cam.transform.position = car.TransformPoint(new Vector3(4.4f, 2.4f, 5.4f));
            cam.transform.LookAt(car.TransformPoint(new Vector3(0f, 0f, 0f)));
            cam.fieldOfView = 34f; cam.nearClipPlane = .05f; cam.farClipPlane = 1000f;
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
        }
        finally { RenderTexture.active = old; cam.targetTexture = null; Destroy(image); Destroy(rt); Destroy(go); }
    }
    private static void Require(bool ok, string detail) { if (!ok) throw new InvalidOperationException(detail); }
    private void Finish(bool ok, string detail)
    {
        if (physicsChanged) Physics.simulationMode = oldPhysics;
        NeonSvjColorValidation.Finish(ok, detail);
    }
}
#endif
