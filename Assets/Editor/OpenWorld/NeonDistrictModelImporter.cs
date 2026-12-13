using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

// All coordinates are local metres. Each level is baked into one multi-material mesh.
[ScriptedImporter(1, "districtmodel")]
public sealed class NeonDistrictModelImporter : ScriptedImporter
{
    [Serializable] sealed class Document { public Level[] levels; public Bound[] solids; public Fixture[] lights; public string[] walkMaterials; public bool walkSurface; }
    [Serializable] sealed class Fixture { public string name; public float[] position,aim,color; public float range,angle,intensity; }
    [Serializable] sealed class Level { public Surface[] surfaces; public float screen; }
    [Serializable] sealed class Surface { public string material; public float[] vertices,uv; public int[] indices; }
    [Serializable] sealed class Bound { public float[] center,size; }
    static Vector3 Vec(float[] a) => new Vector3(a[0],a[1],a[2]);
    public override void OnImportAsset(AssetImportContext ctx)
    {
        var doc=JsonUtility.FromJson<Document>(File.ReadAllText(ctx.assetPath));
        var root=new GameObject(Path.GetFileNameWithoutExtension(ctx.assetPath));
        ctx.AddObjectToAsset("building",root);ctx.SetMainObject(root);
        var levels=new List<LOD>();
        foreach(var level in doc.levels){
            string id="LOD"+levels.Count;var go=new GameObject(id);go.transform.SetParent(root.transform,false);
            var vertices=new List<Vector3>(); var uv=new List<Vector2>(); var indices=new List<int[]>();
            var materials=new List<Material>();
            foreach(var s in level.surfaces){
                string path="Assets/Resources/"+s.material+".mat";ctx.DependsOnSourceAsset(path);
                var material=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(material==null)throw new InvalidDataException("Material missing: "+path);
                int offset=vertices.Count;
                for(int i=0;i<s.vertices.Length;i+=3)vertices.Add(new Vector3(s.vertices[i],s.vertices[i+1],s.vertices[i+2]));
                for(int i=0;i<s.uv.Length;i+=2)uv.Add(new Vector2(s.uv[i],s.uv[i+1]));
                int[] triangles=new int[s.indices.Length];for(int i=0;i<triangles.Length;i++)triangles[i]=offset+s.indices[i];
                indices.Add(triangles);materials.Add(material);
            }
            var mesh=new Mesh{name=root.name+" "+id,indexFormat=vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.subMeshCount=indices.Count;
            for(int i=0;i<indices.Count;i++)mesh.SetTriangles(indices[i],i);
            mesh.RecalculateNormals();mesh.RecalculateBounds();mesh.RecalculateTangents();
            if(doc.walkSurface && levels.Count==0){
                Mesh floor=mesh;
                if(doc.walkMaterials!=null && doc.walkMaterials.Length>0){
                    floor=BuildWalkMesh(level,doc.walkMaterials);
                    ctx.AddObjectToAsset("WalkingSurface",floor);
                }
                root.AddComponent<MeshCollider>().sharedMesh=floor;
            }
            ctx.AddObjectToAsset(id,mesh);go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterials=materials.ToArray();renderer.allowOcclusionWhenDynamic=true;
            levels.Add(new LOD(level.screen,new Renderer[]{renderer}));
        }
        var lod=root.AddComponent<LODGroup>();lod.SetLODs(levels.ToArray());lod.RecalculateBounds();
        foreach(var s in doc.solids){var collider=root.AddComponent<BoxCollider>();collider.center=Vec(s.center);collider.size=Vec(s.size);}
        if(doc.lights!=null) foreach(var spec in doc.lights){
            var fixture=new GameObject(spec.name);fixture.transform.SetParent(root.transform,false);
            fixture.transform.localPosition=Vec(spec.position);
            fixture.transform.localRotation=Quaternion.LookRotation(Vec(spec.aim)-fixture.transform.localPosition,Vector3.up);
            var light=fixture.AddComponent<Light>();
            light.type=LightType.Spot;light.range=spec.range;light.spotAngle=spec.angle;
            light.innerSpotAngle=spec.angle*.62f;light.intensity=spec.intensity;
            light.color=new Color(spec.color[0],spec.color[1],spec.color[2]);light.shadows=LightShadows.None;
        }
    }
    static Mesh BuildWalkMesh(Level level,string[] materials)
    {
        var vertices=new List<Vector3>();var faces=new List<int>();
        foreach(string material in materials){
            var source=Array.Find(level.surfaces,s=>s.material==material);
            if(source==null)throw new InvalidDataException("Missing walking surface "+material);
            int offset=vertices.Count;
            for(int i=0;i<source.vertices.Length;i+=3)
                vertices.Add(new Vector3(source.vertices[i],source.vertices[i+1],source.vertices[i+2]));
            foreach(int index in source.indices)faces.Add(offset+index);
        }
        var mesh=new Mesh{name="Public paving collider",indexFormat=vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
        mesh.SetVertices(vertices);mesh.SetTriangles(faces,0);mesh.RecalculateBounds();
        return mesh;
    }
}
