using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

// Fleet check 27.11.2026: on the BMW M5 F90 and the M4 G82 the front doors were much lighter than the rest of the body
// from outside (M5 almost white). The cabin light scan (NeonCabinLighting) takes the door shells as cabin parts - they are
// narrow enough for its box test - so the outer paint got the bright cabin light and a matte cabin copy of the paint.
// Here every cabin part that carries body paint becomes a "shell" part of the scan: scene light on the paint, cabin light
// only on its cabin materials, and the original (glossy) paint back. Runs after every scan. -neon-doorshell-off.
public sealed class NeonDoorShells : MonoBehaviour
{
    public static string Status = "";
    static readonly bool Off = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-doorshell-off") >= 0;
    static readonly Type Lighting = Type.GetType("NeonCabinLighting, Assembly-CSharp");
    static readonly Type Materials = Type.GetType("NeonCabinMaterials, Assembly-CSharp");
    static readonly BindingFlags I = BindingFlags.Instance | BindingFlags.NonPublic, St = BindingFlags.Static | BindingFlags.NonPublic;
    static readonly FieldInfo CabinF = Lighting?.GetField("cabin", I), SplitF = Lighting?.GetField("split", I), MaskF = Lighting?.GetField("splitCabin", I), SigF = Lighting?.GetField("signature", I);
    static readonly FieldInfo CopiesF = Materials?.GetField("copies", St);
    UnityEngine.Object light; int lastSig = int.MinValue; int lastCount = -1, lastSplit = -1; float next; PrototypeCarController car;
    // Paint the scan corrected in place (no copy to go back to): material prefix -> original metallic / roughness.
    // C63 (log 27.11.): "direkt c63MAT_AMG_C63_Base_004 0,85/0,30 -> 0,00/0,55" on the door shells.
    static readonly Dictionary<string, (string prefix, float metal, float rough)> InPlace = new Dictionary<string, (string, float, float)>
    {
        { "c63_coupe", ("c63MAT_AMG_C63_Base", .85f, .30f) },
    };
    // E92: interior trims carry "e92_plastic_exterior_glossy" - parts named as cabin parts stay in the cabin light
    static bool CabinName(string n) { n = n.ToLowerInvariant(); return IntWord(n) || n.Contains("interior") || n.Contains("inside") || n.Contains("cabin") || n.Contains("innen"); }
    // "int" as its own name part (int_trim, e92_windshield_int_trim) - not inside a word: G82 "csr2_carpaint_new" has "int_"
    static bool IntWord(string n) => n.StartsWith("int_", StringComparison.Ordinal) || n.Contains("_int_") || n.Contains(" int_") || n.Contains(".int_") || n.Contains(":int_");

    public static bool Paint(Material m)
    {
        if (m == null) return false;
        string n = m.name.ToLowerInvariant();
        if (n.Contains("interior") || IntWord(n) || n.Contains("liner")) return false;
        return n.Contains("paint") || n.Contains("exterior") || n.StartsWith("skin_0", StringComparison.Ordinal);
    }

    void LateUpdate()
    {
        if (Off || CabinF == null || SplitF == null || MaskF == null || Time.unscaledTime < next) return;
        next = Time.unscaledTime + .2f;
        if (light == null) { light = FindAnyObjectByType(Lighting); if (light == null) return; }
        var cabin = CabinF.GetValue(light) as List<Renderer>; var split = SplitF.GetValue(light) as List<Renderer>; var masks = MaskF.GetValue(light) as List<bool[]>;
        if (cabin == null || split == null || masks == null) return;
        int sig = SigF != null ? (int)SigF.GetValue(light) : 0;
        // every check, not only on a new signature: a rescan clears the scan's shell list (and can end with the same
        // signature and count as before)
        // Ruckler 13.12.2026: unchanged scan (same signature, cabin and shell counts as after the last pass) -> nothing
        // to do; the pass built names, masks and a log text five times a second. A rescan empties the shell list, so
        // its count differs from the one this pass left behind.
        if (sig == lastSig && cabin.Count == lastCount && split.Count == lastSplit) return;
        lastSig = sig; lastCount = cabin.Count;
        var copies = CopiesF != null ? CopiesF.GetValue(null) as Dictionary<Material, Material> : null;
        var sb = new System.Text.StringBuilder(); int n = 0;
        if (car == null) car = FindAnyObjectByType<PrototypeCarController>();
        var sel = car != null ? car.GetComponent<VillaVehicleSelection>() : null; string id = sel != null ? sel.ActiveVehicleId : null;
        bool hasIp = id != null && InPlace.TryGetValue(id, out var ip0); var ip = hasIp ? InPlace[id] : default;
        foreach (var r in cabin)
        {
            if (r == null || split.Contains(r) || CabinName(r.name)) continue;
            var mats = r.sharedMaterials; bool any = false;
            var mask = new bool[mats.Length];
            for (int k = 0; k < mats.Length; k++)
            {
                var m = mats[k]; Material orig = null;
                if (copies != null && m != null) foreach (var kv in copies) if (kv.Value == m) { orig = kv.Key; break; }
                bool inPlace = hasIp && m != null && m.name.StartsWith(ip.prefix, StringComparison.Ordinal);
                bool paint = Paint(m) || Paint(orig) || inPlace;
                if (inPlace)
                {
                    if (m.HasProperty("metallicFactor")) m.SetFloat("metallicFactor", ip.metal);
                    if (m.HasProperty("roughnessFactor")) m.SetFloat("roughnessFactor", ip.rough);
                }
                mask[k] = !paint;
                if (paint) { any = true; if (orig != null) mats[k] = orig; }
            }
            if (!any) continue;
            r.sharedMaterials = mats;
            split.Add(r); masks.Add(mask); n++;
            sb.Append(" " + r.name);
        }
        lastSplit = split.Count;
        if (n > 0) { Status = n + " Lackteile aus dem Innenlicht:" + sb; Debug.Log("Tueraussenhaut: " + Status); }
    }
}
