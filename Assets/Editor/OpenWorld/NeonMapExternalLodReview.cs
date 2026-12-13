#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Read-only native LOD inspection. Never changes importer/model/bank assets.
public static class NeonMapExternalLodReview
{
    [Serializable] public sealed class Part
    {public string name;public Vector3[] vertices,normals;public Vector2[] uv;public List<Submesh> submeshes=new List<Submesh>();}
    [Serializable] public sealed class Submesh {public string material;public int[] indices;}
    [Serializable] public sealed class Level
    {public int nativeLevel,triangles,degenerate,negativeFaceNormals,weakFaceNormals;public float surfaceArea;public List<Part> parts=new List<Part>();}
    [Serializable] public sealed class Model
    {public string name;public Vector3 min,max;public List<Level> levels=new List<Level>();}
    [Serializable] public sealed class Report
    {public string utc;public bool assetsChanged=false,bankPublished=false;public List<Model> models=new List<Model>();}
    const string Source="Assets/Art/NeonMapExternal20261111/Quaternius/Models/",Folder="Tools/Strassenausbau20261111/Staging/ExternalLodRepair/NativeOne";
    public static void Run()
    {try{Export();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static void Export()
    {
        var report=new Report{utc=DateTime.UtcNow.ToString("o")};Directory.CreateDirectory(Folder);
        foreach(string name in new[]{"Building_Small_1","Building_Medium_2_001","Building_Large_2"})
        {
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(Source+name+".fbx")??throw new InvalidOperationException("Original imported FBX missing");
            var model=new Model{name=name,min=Vector3.one*float.PositiveInfinity,max=Vector3.one*float.NegativeInfinity};report.models.Add(model);
            foreach(int requested in new[]{0,1,2,4})
            {
                var level=new Level{nativeLevel=requested};model.levels.Add(level);
                foreach(var filter in asset.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh=filter.sharedMesh;var renderer=filter.GetComponent<MeshRenderer>();if(mesh==null||renderer==null)continue;
                    var matrix=asset.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;var normalMatrix=matrix.inverse.transpose;
                    var positions=mesh.vertices;var normals=mesh.normals;var part=new Part{name=filter.name,vertices=new Vector3[positions.Length],normals=new Vector3[positions.Length],uv=mesh.uv};level.parts.Add(part);
                    for(int i=0;i<positions.Length;i++){part.vertices[i]=matrix.MultiplyPoint3x4(positions[i]);part.normals[i]=normals.Length==positions.Length?normalMatrix.MultiplyVector(normals[i]).normalized:Vector3.zero;if(requested==0){model.min=Vector3.Min(model.min,part.vertices[i]);model.max=Vector3.Max(model.max,part.vertices[i]);}}
                    for(int sub=0;sub<mesh.subMeshCount;sub++)
                    {
                        var ranges=new List<MeshLodRange>();mesh.GetLods(ranges,sub);int chosen=Math.Min(requested,Math.Max(0,ranges.Count-1));var indices=mesh.GetIndices(sub,chosen,true);
                        if(matrix.determinant<0)for(int i=0;i+2<indices.Length;i+=3){int swap=indices[i+1];indices[i+1]=indices[i+2];indices[i+2]=swap;}
                        part.submeshes.Add(new Submesh{material=sub<renderer.sharedMaterials.Length?renderer.sharedMaterials[sub].name:"MISSING",indices=indices});
                        for(int i=0;i+2<indices.Length;i+=3)
                        {
                            int a=indices[i],b=indices[i+1],c=indices[i+2];var face=Vector3.Cross(part.vertices[b]-part.vertices[a],part.vertices[c]-part.vertices[a]);float twice=face.magnitude;level.triangles++;level.surfaceArea+=twice*.5f;
                            if(twice<.000001f){level.degenerate++;continue;}float alignment=Vector3.Dot(face/twice,(part.normals[a]+part.normals[b]+part.normals[c]).normalized);
                            if(alignment<0)level.negativeFaceNormals++;if(alignment<.5f)level.weakFaceNormals++;
                        }
                    }
                }
                Debug.Log("NATIVE MODEL LOD REVIEW "+name+" level="+requested+" tris="+level.triangles+" negative/weak/degenerate="+level.negativeFaceNormals+"/"+level.weakFaceNormals+"/"+level.degenerate);
            }
            File.WriteAllText(Folder+"/"+name+".json",JsonUtility.ToJson(model,false));
        }
        // Aggregate summary omits the large repeated vertex dumps.
        foreach(var model in report.models)foreach(var level in model.levels)level.parts.Clear();File.WriteAllText(Folder+"/Summary.json",JsonUtility.ToJson(report,true));
    }
}
#endif
