#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Read-only authoring reference. Uses the actual game model normalizer and
// exports coordinates/material identity, never edits a car or its importer.
public static class NeonOpticsFitAudit
{
    [Serializable] public sealed class Vehicle
    {
        public string id,resource;public Vector3 centre,size;public List<Piece> pieces=new List<Piece>();
    }
    [Serializable] public sealed class Piece
    {
        public string name,path,mesh;public string[] materials;public Vector3 centre,size;
        public bool visible,readable;public int vertices,triangles;
    }
    public static void Export()
    {
        try
        {
            const string folder="Projektmaterial/Optik-Neu-20261109/Fahrzeugreferenzen";Directory.CreateDirectory(folder);
            var fleet=(IReadOnlyList<string>)typeof(GarageVehicleCollection).GetField("StandardFleetIds",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
            var create=typeof(VillaVehicleSelection).GetMethod("CreateModel",BindingFlags.Static|BindingFlags.NonPublic);
            foreach(string id in fleet)
            {
                string resource=VillaVehicleSelection.ResourcePath(id);var asset=Resources.Load<GameObject>(resource);
                if(asset==null)throw new Exception("Missing real car "+id);
                var root=(GameObject)create.Invoke(null,new object[]{asset,-.7f,"Fit reference "+id,id});
                var data=new Vehicle{id=id,resource=resource};Bounds body=default;bool first=true;
                foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mesh=renderer.GetComponent<MeshFilter>()?.sharedMesh;if(mesh==null)continue;
                    var b=renderer.bounds;var materials=renderer.sharedMaterials;var names=new string[materials.Length];
                    for(int i=0;i<names.Length;i++)names[i]=materials[i]?.name??"";
                    var path=renderer.transform.name;for(var p=renderer.transform.parent;p!=null&&p!=root.transform;p=p.parent)path=p.name+"/"+path;
                    int triangles=0;for(int s=0;s<mesh.subMeshCount;s++)if(mesh.GetTopology(s)==MeshTopology.Triangles)triangles+=(int)mesh.GetIndexCount(s)/3;
                    data.pieces.Add(new Piece{name=renderer.name,path=path,mesh=mesh.name,materials=names,centre=b.center,size=b.size,
                        visible=renderer.enabled&&renderer.gameObject.activeInHierarchy,readable=mesh.isReadable,vertices=mesh.vertexCount,triangles=triangles});
                    if(renderer.enabled&&renderer.gameObject.activeInHierarchy){if(first){body=b;first=false;}else body.Encapsulate(b);}
                }
                data.centre=body.center;data.size=body.size;
                File.WriteAllText(folder+"/"+id+".json",JsonUtility.ToJson(data,true));
                UnityEngine.Object.DestroyImmediate(root);
            }
            Debug.Log("OPTICS FIT REFERENCES exported for "+fleet.Count+" real vehicles");EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
#endif
