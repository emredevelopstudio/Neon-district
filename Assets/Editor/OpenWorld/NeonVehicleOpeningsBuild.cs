#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

public static class NeonVehicleOpeningsBuild
{
    const string Evidence="Projektmaterial/Fahrzeug-Oeffnungen-20261109";
    [Serializable] sealed class Manifest { public string vehicleId,resource,sourceSha256,courtesyAnchor;public float[] courtesyPosition;public Panel[] panels; }
    [Serializable] sealed class Panel { public int kind;public string label,anchor,focusAnchor;public float[] hinge,axis,focus;public float angle;public string[] parts; }
    static Vector3 V(float[] value)=>new Vector3(value[0],value[1],value[2]);
    public static void Import()
    {
        GameObject model=null;
        try
        {
            var data=JsonUtility.FromJson<Manifest>(File.ReadAllText(Evidence+"/M4-Panel-Manifest.json"));
            using(var sha=SHA256.Create())
            {
                string hash=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes("Assets/Resources/"+data.resource+".glb"))).Replace("-","").ToLowerInvariant();
                if(hash!=data.sourceSha256)throw new Exception("Opening source model changed; inspect its assemblies before rebaking");
            }
            model=VillaVehicleSelection.CreateModel(Resources.Load<GameObject>(data.resource),-.7f,"Opening bake",data.vehicleId);
            var renderers=model.GetComponentsInChildren<MeshRenderer>(true);
            MeshRenderer Find(string name)
            {var found=renderers.Where(r=>r.name==name).ToArray();if(found.Length!=1)throw new Exception("Opening renderer must be unique: "+name);return found[0];}
            string path="Assets/Resources/VehicleOpenings/"+data.vehicleId+".asset";
            Directory.CreateDirectory(Path.GetDirectoryName(path));AssetDatabase.Refresh();
            var catalog=AssetDatabase.LoadAssetAtPath<NeonVehicleOpeningCatalog>(path);
            if(catalog==null){catalog=ScriptableObject.CreateInstance<NeonVehicleOpeningCatalog>();AssetDatabase.CreateAsset(catalog,path);}
            catalog.vehicleId=data.vehicleId;catalog.resourcePath=data.resource;catalog.sourceSha256=data.sourceSha256;catalog.approved=false;
            catalog.panels=data.panels.Select(p=>new NeonVehicleOpeningCatalog.Panel{
                kind=(NeonVehicleOpeningCatalog.Kind)p.kind,label=p.label,hingeAnchor=p.anchor,
                hingeLocalPosition=Find(p.anchor).transform.InverseTransformPoint(V(p.hinge)),axis=V(p.axis),angle=p.angle,
                focusAnchor=p.focusAnchor,focusLocalPosition=string.IsNullOrEmpty(p.focusAnchor)?Vector3.zero:Find(p.focusAnchor).transform.InverseTransformPoint(V(p.focus)),
                parts=p.parts.Select(name=>new NeonVehicleOpeningCatalog.Part{renderer=name,vertices=Find(name).GetComponent<MeshFilter>().sharedMesh.vertexCount}).ToArray()
            }).ToArray();
            catalog.courtesyAnchor=data.courtesyAnchor;catalog.courtesyLocalPosition=Find(data.courtesyAnchor).transform.InverseTransformPoint(V(data.courtesyPosition));
            float worst=0;int checkedParts=0;
            foreach(var p in catalog.panels)
            {
                var anchor=Find(p.hingeAnchor).transform;
                var hinge=new GameObject("Opening closed-pose validation").transform;hinge.SetParent(anchor.parent,false);
                hinge.SetPositionAndRotation(anchor.TransformPoint(p.hingeLocalPosition),Quaternion.identity);
                foreach(var part in p.parts)
                {
                    var renderer=Find(part.renderer);var t=renderer.transform;var parent=t.parent;
                    Vector3 localPosition=t.localPosition,localScale=t.localScale;Quaternion localRotation=t.localRotation;Matrix4x4 before=t.localToWorldMatrix;
                    var b=renderer.GetComponent<MeshFilter>().sharedMesh.bounds;t.SetParent(hinge,true);
                    for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)for(int z=-1;z<=1;z+=2)
                    {Vector3 corner=b.center+Vector3.Scale(b.extents,new Vector3(x,y,z));worst=Mathf.Max(worst,Vector3.Distance(before.MultiplyPoint3x4(corner),t.TransformPoint(corner)));}
                    t.SetParent(parent,false);t.localPosition=localPosition;t.localRotation=localRotation;t.localScale=localScale;checkedParts++;
                }
                UnityEngine.Object.DestroyImmediate(hinge.gameObject);
            }
            if(worst>.0001f)throw new Exception("Closed opening pose differs from original model by "+worst+" m");
            File.WriteAllText(Evidence+"/Geometriepruefung.txt","Original closed pose compared before/after hinge binding; parts="+checkedParts+"; maximum corner error metres="+worst.ToString("G9",System.Globalization.CultureInfo.InvariantCulture));
            EditorUtility.SetDirty(catalog);AssetDatabase.SaveAssets();
            Debug.Log("OPENINGS CATALOG IMPORT PASS: explicit F82 doors, hood and boot; source hash verified");
            UnityEngine.Object.DestroyImmediate(model);model=null;
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-openings-build-qa")>=0)NeonOpticsBuild.BuildQa();else EditorApplication.Exit(0);
        }
        catch(Exception error){if(model!=null)UnityEngine.Object.DestroyImmediate(model);Debug.LogException(error);EditorApplication.Exit(1);}
    }
    public static void Approve()=>ApproveAndFinish(false);
    public static void Release()=>ApproveAndFinish(true);
    static void ApproveAndFinish(bool buildMain)
    {
        try
        {
            foreach(string run in new[]{"QA","Reload"})
                if(!File.ReadAllText(Evidence+"/"+run+"/Checks.txt").Contains("RESULT PASS"))throw new Exception("Opening QA not passed: "+run);
            if(!File.Exists(Evidence+"/Sichtabnahme.txt"))throw new Exception("Opening screenshot review missing");
            var catalog=AssetDatabase.LoadAssetAtPath<NeonVehicleOpeningCatalog>("Assets/Resources/VehicleOpenings/bmw_m4_f82.asset");
            if(catalog==null||catalog.panels.Length!=4)throw new Exception("Incomplete opening catalogue");
            catalog.approved=true;EditorUtility.SetDirty(catalog);AssetDatabase.SaveAssets();
            if(buildMain)NeonOpticsBuild.BuildMain();else EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
#endif
