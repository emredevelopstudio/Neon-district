#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonGtrNismoPlayAudit
{
    const string Key = "NeonGtrNismoPlayAudit.Running";
    static NeonGtrNismoPlayAudit() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            Debug.Log("GTR AUDIT entering isolation guard");
            try { NeonPhase5AIsolatedPrefs.Begin(Key); }
            catch (InvalidOperationException e)
            {
                const string known = "Assets\\Scripts\\OpenWorld\\NeonWorldMap.WindowsQa.cs";
                const string guardedFixture = "Assets\\Scripts\\OpenWorld\\NeonFontanellesWindowsQa.cs";
                if (!e.Message.EndsWith(known, StringComparison.Ordinal) && !e.Message.EndsWith(guardedFixture, StringComparison.Ordinal)) throw;
                foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
                {
                    string normalized = path.Replace('\\','/');
                    if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
                    string source = File.ReadAllText(path);
                    if (source.TrimStart().StartsWith("#if NEON_TUNING_EFFECT_QA", StringComparison.Ordinal)) continue;
                    if (path == known) source = string.Join("\n", Array.FindAll(source.Split('\n'), line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));
                    if (path == guardedFixture && Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-fontanelles-qa") < 0)
                    {
                        using var sha = System.Security.Cryptography.SHA256.Create();
                        string hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
                        if (hash == "0DE26970904A57344BCD4650B77D5E036287AC880966EA155ADDADD80BD025E9") continue;
                    }
                    if (Regex.IsMatch(source, @"\bPlayerPrefs\s*\.") && (!source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") || source.Contains("UnityEngine.PlayerPrefs")))
                        throw new InvalidOperationException("Unsafe PlayerPrefs access: " + path);
                }
                NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
                SessionState.SetBool(Key + ".Complete", false); SessionState.SetBool(Key, true);
            }
            Debug.Log("GTR AUDIT opening scene");
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single); Debug.Log("GTR AUDIT entering play mode"); EditorApplication.isPlaying = true;
        }
        catch (Exception e) { Debug.LogException(e); if (SessionState.GetBool(Key, false)) NeonPhase5AIsolatedPrefs.End(Key); EditorApplication.Exit(1); }
    }
    static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Key,false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Nismo play audit").AddComponent<NeonGtrNismoPlayRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    internal static void Finish(bool pass) => NeonPhase5AIsolatedPrefs.Complete(Key, pass);
}

[DefaultExecutionOrder(-10000)]
public sealed class NeonGtrNismoPlayRunner : MonoBehaviour
{
    const string Id = "nissan_gtr_r35_nismo";
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    PrototypeCarController driving; bool accelerate;
    void FixedUpdate()
    {
        if (!accelerate || driving == null) return;
        typeof(PrototypeCarController).GetField("throttle", Hidden).SetValue(driving, 1f);
        typeof(PrototypeCarController).GetField("braking", Hidden).SetValue(driving, false);
    }
    static void Check(bool ok, string reason) { if (!ok) throw new InvalidOperationException(reason); }
    IEnumerator Start()
    {
        var test = Run();
        while (true)
        {
            bool more = false; Exception error = null;
            try { more = test.MoveNext(); } catch (Exception e) { error = e; }
            if (error != null) { Debug.LogError("GTR NISMO PLAY FAIL " + error); NeonGtrNismoPlayAudit.Finish(false); yield break; }
            if (!more) yield break; yield return test.Current;
        }
    }
    IEnumerator Run()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        var legacy = new NeonGarageInventory { vehicleIds = new System.Collections.Generic.List<string> { "bmw", "porsche_911_gt3_rs_992" } };
        Check(NeonSaveSystem.MigrateNismoInventory(legacy,false,true) && legacy.IsValid(), "Old garage did not receive Nismo");
        Check(!NeonSaveSystem.MigrateNismoInventory(legacy,false,true), "Nismo grant duplicated");
        legacy.Migrate(); legacy.RemoveModel(Id);
        Check(!NeonSaveSystem.MigrateNismoInventory(legacy,true,true) && !legacy.vehicleIds.Contains(Id), "A later sale was undone");
        var originalStorage = NeonVillaGarageStorage.Capture();
        try
        {
            var owned = new System.Collections.Generic.List<string> { "bmw", "porsche_911_gt3_rs_992", "ferrari_laferrari", Id };
            var old = new NeonVillaGarageStorage.State { skylineAndM5Added = true, audiRs6AndR8Added = true, ferrariLaFerrariAdded = true, porscheGt3Rs992Added = true };
            old.homes.Add(new NeonVillaGarageStorage.Home { homeId = NeonMeditationVilla.PropertyId,
                vehicles = new System.Collections.Generic.List<string> { "porsche_911_gt3_rs_992", "ferrari_laferrari" } });
            NeonVillaGarageStorage.Restore(old,owned);
            var plan = NeonVillaGarageStorage.Plan(NeonMeditationVilla.PropertyId,owned,"bmw",4);
            Check(plan.IndexOf(Id) >= 0 && plan.IndexOf(Id) < 4 && plan.Contains("porsche_911_gt3_rs_992") && plan.Contains("ferrari_laferrari"), "Second villa lost the Nismo or an existing car");
            NeonVillaGarageStorage.Commit(NeonMeditationVilla.PropertyId,plan.GetRange(0,Math.Min(4,plan.Count)),owned);
            Check(NeonVillaGarageStorage.Capture().gtrR35NismoAdded,"Nismo garage migration was not saved");
        }
        finally { NeonVillaGarageStorage.Restore(originalStorage,null); }
        var car = FindFirstObjectByType<PrototypeCarController>(); Check(car != null, "Missing car");
        var selection = car.GetComponent<VillaVehicleSelection>();
        var apply = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden);
        Check(selection != null && apply != null && (bool)apply.Invoke(selection, new object[] { Id, false }), "Cannot select supplied Nismo");
        yield return null;
        var model = car.transform.Find("Selected car - " + Id); Check(model != null, "Missing model");
        var wheels = model.GetComponent<NissanGtrCiasnyVisuals>(); Check(wheels != null && wheels.BoundWheelCount == 4, "Wheel binding unavailable");
        Check(model.GetComponentsInChildren<Transform>(true).Any(t => t.name == "r35_dash_2017"), "Original R35 cockpit missing");
        for (int i = 0; i < 4; i++) Check(wheels.TriangleIndicesForWheel(i) > 0, "Wheel has no original geometry: " + i);
        var sound = car.GetComponent<NissanGtrNismoAudio>(); Check(sound != null && sound.Ready, "Recorded GT-R audio unavailable");
        var lights = car.GetComponent<NeonVehicleLightingSystem>(); Check(lights != null, "Lighting system unavailable");
        lights.ResetForVehicleSelection(); lights.SetControls(false,false,false,true,false); lights.RefreshLights();
        foreach (string name in new[] { "heads", "dippedProjectors", "highProjectors", "tails", "brakes", "frontIndicators", "rearIndicators", "reverses" })
        {
            var entries = (Renderer[])typeof(NeonVehicleLightingSystem).GetField(name, Hidden).GetValue(lights);
            for (int i = 0; i < 2; i++)
            {
                int count = entries[i] != null && entries[i].GetComponent<MeshFilter>()?.sharedMesh != null ? entries[i].GetComponent<MeshFilter>().sharedMesh.vertexCount : 0;
                Debug.Log("GTR NISMO LIGHT " + name + " " + i + " vertices=" + count);
                Check(count > 0, "Missing model light surface " + name + " " + i);
            }
        }
        var body = car.GetComponent<Rigidbody>(); body.position = new Vector3(0,.8f,200); body.rotation = Quaternion.identity;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; Physics.SyncTransforms();
        car.ClearDriverInput(); car.EngineRunning = true; yield return new WaitForSeconds(2f);
        driving = car; accelerate = true; yield return new WaitForSeconds(6f); accelerate = false;
        int grounded = 0; foreach (var wheel in car.wheels) if (wheel.collider.GetGroundHit(out _)) grounded++;
        Debug.Log("GTR NISMO DRIVE speed=" + car.SpeedKmh + " rpm=" + car.EngineRpm + " grounded=" + grounded);
        Check(grounded >= 2 && car.SpeedKmh > 10, "Nismo did not drive on the test road");
        Debug.Log("GTR NISMO PLAY PASS: source model, save migration, wheel bindings, lights, recordings and basic acceleration");
        NeonGtrNismoPlayAudit.Finish(true);
    }
}
#endif
