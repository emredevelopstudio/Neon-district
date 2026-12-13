#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class NeonFittedOpticsBuild
{
    const string Folder="Projektmaterial/Optik-Neu-20261109";
    [Serializable] public sealed class Manifest { public Vehicle[] vehicles; }
    [Serializable] public sealed class Vehicle { public string id; public Part[] parts; public Point[] points; }
    [Serializable] public sealed class Part
    { public int slot,saveId; public string label,description,source,author,license,geometry,anchor; public string[] hidden; }
    [Serializable] public sealed class Point { public int slot; public string anchor,label,oppositeAnchor;public Vector3 position,normal,oppositePosition,oppositeNormal; }
    public static void Import()
    {
        try
        {
            var manifest=JsonUtility.FromJson<Manifest>(File.ReadAllText(Folder+"/Fit-Manifest.json"));
            foreach(var vehicle in manifest.vehicles) Bake(vehicle);
            AssetDatabase.SaveAssets();Debug.Log("FITTED OPTICS IMPORT COMPLETE");
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-optics-build-after-import")>=0)NeonOpticsBuild.BuildQa();else EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    static void Bake(Vehicle vehicle)
    {
        string dir="Assets/Resources/FittedOptics/"+vehicle.id;
        Directory.CreateDirectory(dir);AssetDatabase.Refresh();
        var create=typeof(VillaVehicleSelection).GetMethod("CreateModel",BindingFlags.Static|BindingFlags.NonPublic);
        var root=(GameObject)create.Invoke(null,new object[]{Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(vehicle.id)),-.7f,"Fit bake "+vehicle.id,vehicle.id});
        try
        {
            var renderers=root.GetComponentsInChildren<MeshRenderer>(true);
            MeshRenderer Find(string name)
            {
                var matches=renderers.Where(r=>r.name==name).ToArray();
                if(matches.Length!=1)throw new Exception(vehicle.id+": renderer must be unique: "+name+" ("+matches.Length+")");
                return matches[0];
            }
            var variants=new List<NeonFittedVisualCatalog.Variant>();
            foreach(var group in vehicle.parts.GroupBy(p=>(p.slot,p.saveId)))
            {
                var first=group.First();if(first.saveId<3||first.saveId>31)throw new Exception("Reserved or invalid saved ID");
                if(vehicle.id=="bmw_m4_f82"&&(first.slot==3||first.slot==4)&&group.Select(p=>p.anchor).Distinct().Count()!=2)
                    throw new Exception("F82 rim upgrade must contain both wheels of its axle");
                var attachments=new List<NeonFittedVisualCatalog.Attachment>();int number=0;
                foreach(var part in group)
                {
                    var anchor=Find(part.anchor);foreach(string name in part.hidden)Find(name);
                    string assetPath="Assets/Art/FittedOptics/"+vehicle.id+"/"+Path.GetFileName(part.geometry);
                    Directory.CreateDirectory(Path.GetDirectoryName(assetPath));File.Copy(Folder+"/"+part.geometry,assetPath,true);
                    AssetDatabase.ImportAsset(assetPath,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
                    var imported=AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                    if(imported==null)throw new Exception("glTF model import missing: "+assetPath);
                    var instance=UnityEngine.Object.Instantiate(imported);
                    var combine=new List<CombineInstance>();var materials=new List<Material>();
                    foreach(var filter in instance.GetComponentsInChildren<MeshFilter>(true))
                    {
                        var renderer=filter.GetComponent<MeshRenderer>();var mesh=filter.sharedMesh;if(mesh==null||renderer==null)continue;
                        for(int sub=0;sub<mesh.subMeshCount;sub++)
                        {
                            combine.Add(new CombineInstance{mesh=mesh,subMeshIndex=sub,transform=anchor.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix});
                            materials.Add(renderer.sharedMaterials[sub]);
                        }
                    }
                    if(combine.Count==0)throw new Exception("No fitted geometry: "+assetPath);
                    // A modelling assembly can contain dozens of small leaves
                    // and bolts. Merge equal materials before baking so those
                    // objects do not become dozens of draw calls per vehicle.
                    var merged=new List<CombineInstance>();var mergedMaterials=new List<Material>();var temporary=new List<Mesh>();
                    foreach(var material in materials.Distinct())
                    {
                        var same=new List<CombineInstance>();for(int i=0;i<combine.Count;i++)if(materials[i]==material)same.Add(combine[i]);
                        var groupMesh=new Mesh{indexFormat=IndexFormat.UInt32};groupMesh.CombineMeshes(same.ToArray(),true,true);temporary.Add(groupMesh);
                        merged.Add(new CombineInstance{mesh=groupMesh,transform=Matrix4x4.identity});mergedMaterials.Add(material);
                    }
                    var fitted=new Mesh{name=first.label+" / "+part.anchor,indexFormat=IndexFormat.UInt32};
                    fitted.CombineMeshes(merged.ToArray(),false,true);fitted.RecalculateBounds();
                    foreach(var mesh in temporary)UnityEngine.Object.DestroyImmediate(mesh);
                    materials=mergedMaterials;
                    if(fitted.vertexCount==0)throw new Exception("Empty fitted mesh: "+assetPath);
                    string stem=first.slot+"-"+first.saveId+"-"+number++;
                    string meshPath=dir+"/"+stem+".asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                    if(old!=null){EditorUtility.CopySerialized(fitted,old);UnityEngine.Object.DestroyImmediate(fitted);fitted=old;}else AssetDatabase.CreateAsset(fitted,meshPath);
                    var partObject=new GameObject(first.label);partObject.AddComponent<MeshFilter>().sharedMesh=fitted;partObject.AddComponent<MeshRenderer>().sharedMaterials=materials.ToArray();
                    var prefab=PrefabUtility.SaveAsPrefabAsset(partObject,dir+"/"+stem+".prefab");
                    attachments.Add(new NeonFittedVisualCatalog.Attachment{anchor=part.anchor,hiddenRenderers=part.hidden,prefab=prefab});
                    UnityEngine.Object.DestroyImmediate(partObject);UnityEngine.Object.DestroyImmediate(instance);
                }
                variants.Add(new NeonFittedVisualCatalog.Variant{slot=first.slot,saveId=first.saveId,label=first.label,description=first.description,source=first.source,author=first.author,license=first.license,attachments=attachments.ToArray()});
            }
            var markers=new List<NeonFittedVisualCatalog.Marker>();
            foreach(var point in vehicle.points)
            {
                var anchor=Find(point.anchor);
                var marker=new NeonFittedVisualCatalog.Marker{slot=point.slot,anchor=point.anchor,label=point.label,localPosition=anchor.transform.InverseTransformPoint(point.position),normal=point.normal};
                if(!string.IsNullOrEmpty(point.oppositeAnchor))
                {
                    marker.oppositeAnchor=point.oppositeAnchor;
                    marker.oppositeLocalPosition=Find(point.oppositeAnchor).transform.InverseTransformPoint(point.oppositePosition);
                    marker.oppositeNormal=point.oppositeNormal;
                }
                markers.Add(marker);
            }
            Bounds bounds=default;bool initial=true;
            foreach(var renderer in renderers)if(renderer.enabled&&renderer.gameObject.activeInHierarchy)
            {if(initial){bounds=renderer.bounds;initial=false;}else bounds.Encapsulate(renderer.bounds);}
            string catalogPath=dir+"/Catalog.asset";var catalog=AssetDatabase.LoadAssetAtPath<NeonFittedVisualCatalog>(catalogPath);
            if(catalog==null){catalog=ScriptableObject.CreateInstance<NeonFittedVisualCatalog>();AssetDatabase.CreateAsset(catalog,catalogPath);}
            catalog.vehicleId=vehicle.id;catalog.approved=false;catalog.bodyBounds=bounds;catalog.markers=markers.ToArray();catalog.variants=variants.ToArray();EditorUtility.SetDirty(catalog);
        }
        finally {UnityEngine.Object.DestroyImmediate(root);}
    }
}
#endif
