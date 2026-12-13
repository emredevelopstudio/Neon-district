#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class NeonGarageSourceAudit
{
    [Serializable] sealed class Model
    {
        public string id,resource;public int meshFilters,readable,opaque,propertyBlocks;
        public long triangles,vertices,readableTriangles,opaqueTriangles;
        public List<string> shaders=new List<string>();
    }
    [Serializable] sealed class Audit {public string method="Read-only source-prefab mesh/shader inventory; no model instantiated and no asset/import setting changed.";public List<Model> models=new List<Model>();}
    public static void Run()
    {
        int exit=0;
        try
        {
            var audit=new Audit();
            foreach(string id in new[]{"bmw","c63_coupe","bmw_m4_g82","lamborghini_svj","bugatti_chiron","porsche_911_turbo_s","bmw_m8_f92"})
            {
                string path=VillaVehicleSelection.ResourcePath(id);var prefab=Resources.Load<GameObject>(path);
                if(prefab==null)throw new InvalidOperationException("Missing source "+id);
                var row=new Model{id=id,resource=path};
                foreach(var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh=filter.sharedMesh;var renderer=filter.GetComponent<MeshRenderer>();if(mesh==null||renderer==null)continue;
                    row.meshFilters++;row.vertices+=mesh.vertexCount;
                    long triangles=0;for(int sub=0;sub<mesh.subMeshCount;sub++)if(mesh.GetTopology(sub)==MeshTopology.Triangles)triangles+=(long)mesh.GetIndexCount(sub)/3;
                    row.triangles+=triangles;
                    if(mesh.isReadable){row.readable++;row.readableTriangles+=triangles;}
                    if(renderer.HasPropertyBlock())row.propertyBlocks++;
                    bool opaque=true;
                    foreach(var material in renderer.sharedMaterials)
                    {
                        if(material==null)continue;
                        if(material.renderQueue>=2450)opaque=false;
                        string shader=material.shader!=null?material.shader.name:"MISSING";
                        if(!row.shaders.Contains(shader))row.shaders.Add(shader);
                    }
                    if(opaque){row.opaque++;row.opaqueTriangles+=triangles;}
                }
                audit.models.Add(row);
            }
            string output=Path.GetFullPath("Projektmaterial/FPS-Optimierung-20261109/Garage-source-audit.json");
            Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,JsonUtility.ToJson(audit,true));
            Debug.Log("GARAGE SOURCE AUDIT PASS "+output);
        }
        catch(Exception error){Debug.LogException(error);exit=1;}
        finally{EditorApplication.Exit(exit);}
    }
}
#endif
