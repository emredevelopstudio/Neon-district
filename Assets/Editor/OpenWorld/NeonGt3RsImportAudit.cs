using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Read-only geometry report for the user's original GT3 RS GLB.
public static class NeonGt3RsImportAudit
{
    public static void Run()
    {
        const string path = "Assets/Resources/GarageVehicles/porsche_911_gt3_rs_992.glb";
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null) throw new InvalidOperationException("GT3 RS GLB could not be imported");
        var holder = VillaVehicleSelection.CreateModel(asset, -.7f, "GT3 RS audit", "porsche_911_gt3_rs_992");
        if (holder == null) throw new InvalidOperationException("GT3 RS normalized model could not be created");
        try
        {
            var report = new StringBuilder();
            foreach (var t in holder.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (!(n.Contains("20x9") || n.StartsWith("object_4.") || n.Contains("brakedisc") || n.Contains("_steer_3") || n.Contains("carbon_wing") || n.Contains("headlight_") || n.Contains("taillight") || n.Contains("brakelight") || n.Contains("signal_l_bumper"))) continue;
                var renderers = t.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) continue;
                var b = renderers[0].bounds;
                foreach (var renderer in renderers) b.Encapsulate(renderer.bounds);
                report.AppendLine($"{t.name} | center={holder.transform.InverseTransformPoint(b.center)} | size={b.size} | children={t.childCount}");
            }
            string output = Path.GetFullPath("Projektmaterial/Porsche992GT3RS/Import-Audit.txt");
            File.WriteAllText(output, report.ToString());
            Debug.Log("GT3 RS import audit completed: " + output);
        }
        finally { UnityEngine.Object.DestroyImmediate(holder); }
    }
}
