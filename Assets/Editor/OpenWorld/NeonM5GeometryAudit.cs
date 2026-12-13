#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
public static class NeonM5GeometryAudit
{
    public static void Run()
    {
        var asset = Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath("bmw_m5_f90"));
        Debug.Log("M5AUDIT asset=" + asset + " root rotation="+asset.transform.localRotation+" scale="+asset.transform.localScale);
        var raw = UnityEngine.Object.Instantiate(asset);
        foreach (var f in raw.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!f.name.Contains("_130_") && !f.name.Contains("_384_") && !f.name.Contains("_110_")) continue;
            var r=f.GetComponent<Renderer>(); if(r!=null)Debug.Log("M5AUDIT RAW " + f.name + " " + r.bounds + " min="+r.bounds.min.ToString("F4")+" max="+r.bounds.max.ToString("F4"));
        }
        UnityEngine.Object.DestroyImmediate(raw);
        var create = typeof(VillaVehicleSelection).GetMethod("CreateModel", BindingFlags.NonPublic | BindingFlags.Static);
        var model = (GameObject)create.Invoke(null, new object[] { asset, -.7f, "M5 audit", "bmw_m5_f90" });
        Debug.Log("M5AUDIT root position=" + model.transform.position + " scale=" + model.transform.localScale);
        foreach (var f in model.GetComponentsInChildren<MeshFilter>(true))
        {
            string n = f.name;
            if (!n.Contains("_130_") && !n.Contains("_110_") && !n.Contains("_112_") && !n.Contains("_007_") && !n.Contains("_078_") && !n.Contains("_079_") && !n.Contains("_073_") && !n.Contains("_099_") && !n.Contains("_119_") && !n.Contains("_384_")) continue;
            var r=f.GetComponent<Renderer>(); var mesh=f.sharedMesh;
            if(r==null||mesh==null||!mesh.isReadable)continue;
            var verts=mesh.vertices;var ix=mesh.triangles;var m=model.transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
            var b=new Bounds(m.MultiplyPoint3x4(verts[ix[0]]),Vector3.zero);
            foreach(var i in ix)b.Encapsulate(m.MultiplyPoint3x4(verts[i]));
            Debug.Log("M5AUDIT "+n+" localMin="+b.min.ToString("F4")+" localMax="+b.max.ToString("F4")+" worldBounds="+r.bounds+" mesh="+mesh.vertexCount+" filterScale="+f.transform.lossyScale);
        }
        UnityEngine.Object.DestroyImmediate(model); EditorApplication.Exit(0);
    }
}
#endif
