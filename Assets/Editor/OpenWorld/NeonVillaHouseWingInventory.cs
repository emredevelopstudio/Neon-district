#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Isolated runtime inventory for the existing procedural villa. Capture once
// before regrouping; Compare reuses that immutable baseline in a fresh run.
[InitializeOnLoad]
public static class NeonVillaHouseWingInventory
{
    private const string Flag = "NeonVillaHouseWingInventory.Running";
    private const string Mode = "NeonVillaHouseWingInventory.Mode";
    static NeonVillaHouseWingInventory() { EditorApplication.playModeStateChanged += Changed; }
    public static void CaptureBaseline() { Run("baseline"); }
    public static void CompareBaseline() { Run("compare"); }

    private static void Run(string mode)
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            SessionState.SetString(Mode, mode);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception error)
        {
            Debug.LogError("VILLA WING INVENTORY NOT STARTED: " + error);
            if (SessionState.GetBool(Flag, false))
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                { NeonPhase5AIsolatedPrefs.Complete(Flag, false); return; }
                NeonPhase5AIsolatedPrefs.End(Flag);
            }
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP villa wing inventory").AddComponent<NeonVillaHouseWingInventoryRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static string CurrentMode { get { return SessionState.GetString(Mode, ""); } }
    public static void Finish(bool ok) { NeonPhase5AIsolatedPrefs.Complete(Flag, ok); }
}

public sealed class NeonVillaHouseWingInventoryRunner : MonoBehaviour
{
    private static string Number(float value) { return value.ToString("F4", CultureInfo.InvariantCulture); }
    private static string V3(Vector3 v) { return Number(v.x) + "," + Number(v.y) + "," + Number(v.z); }
    private static string V4(Vector4 v) { return Number(v.x) + "," + Number(v.y) + "," + Number(v.z) + "," + Number(v.w); }
    private static string Q(Quaternion q) { return V4(new Vector4(q.x, q.y, q.z, q.w)); }
    private static string Name(UnityEngine.Object obj) { return obj == null ? "<null>" : obj.name.Replace("|", "\\|").Replace("\n", " ").Replace("\r", " "); }
    private static string DirectoryPath { get { return Path.Combine(Application.dataPath, "../Projektmaterial"); } }
    private static string BaselinePath { get { return Path.Combine(DirectoryPath, "Villa-Garage-3.0-HouseWing-Baseline.txt"); } }

    private IEnumerator Start()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        VillaInteriorEnvironment interior = null;
        try
        {
            if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) || !NeonSaveSystem.IsDiagnosticRun)
                throw new InvalidOperationException("Diagnostic PlayerPrefs/save isolation unavailable.");
            interior = VillaInteriorEnvironment.EnsureCreated();
            if (interior == null || interior.GarageFloor == null) throw new InvalidOperationException("Villa interior missing.");
        }
        catch (Exception error)
        { Debug.LogError("VILLA WING INVENTORY ERROR: " + error); NeonVillaHouseWingInventory.Finish(false); yield break; }

        // Start() runs for the runtime furniture scripts; deferred Destroy()s
        // and physics transforms settle before the inventory is collected.
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        try
        {
            Physics.SyncTransforms();
            Capture(interior.transform, NeonVillaHouseWingInventory.CurrentMode);
            NeonVillaHouseWingInventory.Finish(true);
        }
        catch (Exception error)
        { Debug.LogError("VILLA WING INVENTORY ERROR: " + error); NeonVillaHouseWingInventory.Finish(false); }
    }

    private static void Capture(Transform root, string mode)
    {
        if (!Directory.Exists(DirectoryPath)) throw new DirectoryNotFoundException(DirectoryPath);
        var semantic = new List<string>();
        var hierarchy = new List<string>();
        Visit(root, "", "", semantic, hierarchy);
        semantic.Sort(StringComparer.Ordinal);
        hierarchy.Sort(StringComparer.Ordinal);
        if (mode == "baseline")
        {
            // Never silently replace the reference after code has changed.
            using (var writer = new StreamWriter(new FileStream(BaselinePath, FileMode.CreateNew, FileAccess.Write), new UTF8Encoding(false)))
                foreach (string line in semantic) writer.WriteLine(line);
            string treePath = Path.Combine(DirectoryPath, "Villa-Garage-3.0-HouseWing-Baseline-Hierarchy.txt");
            using (var writer = new StreamWriter(new FileStream(treePath, FileMode.CreateNew, FileAccess.Write), new UTF8Encoding(false)))
                foreach (string line in hierarchy) writer.WriteLine(line);
            Debug.Log("VILLA WING BASELINE: " + semantic.Count + " semantic records, " + hierarchy.Count + " hierarchy records: " + BaselinePath);
            return;
        }
        if (mode != "compare") throw new InvalidOperationException("Unknown inventory mode: " + mode);
        if (!File.Exists(BaselinePath)) throw new FileNotFoundException("Baseline must be captured before regrouping.", BaselinePath);
        var before = File.ReadAllLines(BaselinePath);
        var delta = new List<string>();
        int a = 0, b = 0;
        while (a < before.Length || b < semantic.Count)
        {
            if (a == before.Length) { delta.Add("+ " + semantic[b++]); continue; }
            if (b == semantic.Count) { delta.Add("- " + before[a++]); continue; }
            int order = string.CompareOrdinal(before[a], semantic[b]);
            if (order == 0) { a++; b++; }
            else if (order < 0) delta.Add("- " + before[a++]);
            else delta.Add("+ " + semantic[b++]);
        }
        string suffix = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        string report = Path.Combine(DirectoryPath, "Villa-Garage-3.0-HouseWing-Compare-" + suffix + ".txt");
        using (var writer = new StreamWriter(new FileStream(report, FileMode.CreateNew, FileAccess.Write), new UTF8Encoding(false)))
        {
            writer.WriteLine("Baseline records: " + before.Length + "; current records: " + semantic.Count + "; differences: " + delta.Count);
            foreach (string line in delta) writer.WriteLine(line);
            writer.WriteLine("--- Current actual hierarchy ---");
            foreach (string line in hierarchy) writer.WriteLine(line);
        }
        Debug.Log("VILLA WING COMPARISON: " + delta.Count + " differences; " + report);
        if (delta.Count != 0) throw new InvalidOperationException("Villa inventory changed; review comparison report.");
    }

    private static void Visit(Transform item, string actualParent, string canonicalParent, List<string> semantic, List<string> hierarchy)
    {
        string actual = actualParent + "/" + Name(item);
        bool wing = item.name == "HouseWingRoot" && item.parent != null && item.parent.GetComponent<VillaInteriorEnvironment>() != null;
        string canonical = wing ? canonicalParent : canonicalParent + "/" + Name(item);
        string scripts = string.Join(",", item.GetComponents<MonoBehaviour>().Select(x => x == null ? "<missing>" : x.GetType().FullName).OrderBy(x => x, StringComparer.Ordinal).ToArray());
        hierarchy.Add(actual + "|scripts=" + scripts);
        foreach (MonoBehaviour component in item.GetComponents<MonoBehaviour>())
            semantic.Add(component == null ? "behaviour|<missing>" : "behaviour|type=" + component.GetType().FullName + "|enabled=" + component.enabled + "|active=" + component.isActiveAndEnabled);
        if (!wing)
        {
            string prefix = canonical + "|";
            semantic.Add(prefix + "object|active=" + item.gameObject.activeSelf + "|activeHierarchy=" + item.gameObject.activeInHierarchy + "|layer=" + item.gameObject.layer + "|tag=" + item.gameObject.tag +
                "|world=" + V3(item.position) + "|rotation=" + Q(item.rotation) + "|scale=" + V3(item.lossyScale) +
                "|local=" + V3(item.localPosition) + "|localRotation=" + Q(item.localRotation) + "|localScale=" + V3(item.localScale));
            foreach (Collider c in item.GetComponents<Collider>()) semantic.Add(prefix + DescribeCollider(c));
            foreach (Renderer renderer in item.GetComponents<Renderer>()) semantic.Add(prefix + DescribeRenderer(renderer));
            foreach (Light light in item.GetComponents<Light>()) semantic.Add(prefix + DescribeLight(light));
        }
        foreach (Transform child in item) Visit(child, actual, canonical, semantic, hierarchy);
    }

    private static string DescribeCollider(Collider c)
    {
        string result = "collider|type=" + c.GetType().Name + "|enabled=" + c.enabled + "|trigger=" + c.isTrigger + "|material=" + Name(c.sharedMaterial) +
            "|center=" + V3(c.bounds.center) + "|size=" + V3(c.bounds.size);
        if (c is BoxCollider box) result += "|box=" + V3(box.center) + ";" + V3(box.size);
        else if (c is SphereCollider sphere) result += "|sphere=" + V3(sphere.center) + ";" + Number(sphere.radius);
        else if (c is CapsuleCollider capsule) result += "|capsule=" + V3(capsule.center) + ";" + Number(capsule.radius) + ";" + Number(capsule.height) + ";" + capsule.direction;
        else if (c is MeshCollider mesh) result += "|mesh=" + Name(mesh.sharedMesh) + ";convex=" + mesh.convex;
        return result;
    }
    private static string DescribeRenderer(Renderer r)
    {
        var parts = new List<string>();
        foreach (Material material in r.sharedMaterials)
        {
            if (material == null) { parts.Add("<null>"); continue; }
            string value = Name(material) + ";shader=" + Name(material.shader) + ";queue=" + material.renderQueue;
            if (material.HasProperty("_BaseColor")) value += ";base=" + V4(material.GetColor("_BaseColor"));
            if (material.HasProperty("_Color")) value += ";color=" + V4(material.GetColor("_Color"));
            if (material.HasProperty("_Smoothness")) value += ";smooth=" + Number(material.GetFloat("_Smoothness"));
            if (material.HasProperty("_Metallic")) value += ";metal=" + Number(material.GetFloat("_Metallic"));
            if (material.HasProperty("_BaseMap")) value += ";baseMap=" + Name(material.GetTexture("_BaseMap"));
            if (material.HasProperty("_MainTex")) value += ";mainTex=" + Name(material.GetTexture("_MainTex"));
            parts.Add(value);
        }
        return "renderer|type=" + r.GetType().Name + "|enabled=" + r.enabled + "|shadows=" + r.shadowCastingMode + "|receive=" + r.receiveShadows +
            "|probes=" + r.reflectionProbeUsage + "|materials=" + string.Join("~", parts.ToArray());
    }
    private static string DescribeLight(Light l)
    {
        return "light|enabled=" + l.enabled + "|type=" + l.type + "|color=" + V4(l.color) + "|intensity=" + Number(l.intensity) +
            "|range=" + Number(l.range) + "|spot=" + Number(l.spotAngle) + "|shadows=" + l.shadows + "|strength=" + Number(l.shadowStrength) +
            "|mask=" + l.cullingMask;
    }
}
#endif

