#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>Reusable project-authored URP assets, referencing existing CC0 maps instead of duplicating packages.</summary>
public static class NeonAutobahn20Assets
{
    const string Folder="Assets/Resources/NeonAutobahn20";
    public static void Create()
    {
        if(!AssetDatabase.IsValidFolder(Folder))AssetDatabase.CreateFolder("Assets/Resources","NeonAutobahn20");
        var vertices=new List<Vector3>();var indices=new List<int>();var uv=new List<Vector2>();
        float[] ys={.32f,.39f,.50f,.61f,.68f},zs={.08f,-.045f,.08f,-.045f,.08f};
        for(int i=0;i<4;i++)
        {
            int n=vertices.Count;vertices.AddRange(new[]{new Vector3(-2,ys[i],zs[i]),new Vector3(2,ys[i],zs[i]),new Vector3(-2,ys[i+1],zs[i+1]),new Vector3(2,ys[i+1],zs[i+1])});
            uv.AddRange(new[]{new Vector2(0,ys[i]),new Vector2(1,ys[i]),new Vector2(0,ys[i+1]),new Vector2(1,ys[i+1])});indices.AddRange(new[]{n,n+2,n+1,n+1,n+2,n+3});
            // Separate reverse vertices keep lighting normals intact.
            n=vertices.Count;vertices.AddRange(new[]{new Vector3(-2,ys[i],zs[i]-.006f),new Vector3(2,ys[i],zs[i]-.006f),new Vector3(-2,ys[i+1],zs[i+1]-.006f),new Vector3(2,ys[i+1],zs[i+1]-.006f)});
            uv.AddRange(new[]{new Vector2(0,ys[i]),new Vector2(1,ys[i]),new Vector2(0,ys[i+1]),new Vector2(1,ys[i+1])});indices.AddRange(new[]{n,n+1,n+2,n+1,n+3,n+2});
        }
        var mesh=new Mesh{name="A7 W-profile guardrail 4 m"};mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(indices,0);mesh.RecalculateNormals();mesh.RecalculateBounds();Save(mesh,"WBeam.asset");
        Material steel=NewMaterial("Steel",new Color(.54f,.58f,.61f));steel.SetFloat("_Metallic",.78f);steel.SetFloat("_Smoothness",.52f);Save(steel,"Steel.mat");
        Material concrete=Clone("Assets/NeonDistrictPrototype/MaterialsV4/concrete_wall_001.mat","Concrete",new Color(.65f,.67f,.66f));Save(concrete,"Concrete.mat");
        // The existing Autobahn asset is the public-road source of truth.
        NeonRoadSurfaceAssets.ConfigureMaterial();
        Material grass=Clone("Assets/NeonDistrictPrototype/MaterialsV4/grass005.mat","Embankment",new Color(.58f,.63f,.48f));Save(grass,"Embankment.mat");
        Material blue=NewMaterial("German motorway blue",new Color(.012f,.095f,.32f));Save(blue,"SignBlue.mat");
        Material noise=NewMaterial("Noise barrier panels",new Color(.16f,.26f,.24f));Save(noise,"NoiseBarrier.mat");
        var shrub=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/EnvironmentModels/shrub_02/shrub_02.glb");
        if(shrub!=null)
        {
            var go=new GameObject("A7 roadside shrub CC0");var plant=(GameObject)PrefabUtility.InstantiatePrefab(shrub);plant.transform.SetParent(go.transform,false);
            foreach(var c in go.GetComponentsInChildren<Collider>())Object.DestroyImmediate(c);
            var lod=go.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.035f,go.GetComponentsInChildren<Renderer>())});lod.RecalculateBounds();
            PrefabUtility.SaveAsPrefabAsset(go,Folder+"/Shrub.prefab");Object.DestroyImmediate(go);
        }
        else Debug.LogWarning("AUTOBAHN20 shrub source has no GameObject importer; existing world vegetation retained");
        AssetDatabase.SaveAssets();Debug.Log("AUTOBAHN20 authored assets imported and configured in "+Folder);
    }
    static Material NewMaterial(string name,Color c)=>new Material(Shader.Find("Universal Render Pipeline/Lit")){name="A7 "+name,color=c,enableInstancing=true};
    static Material Clone(string path,string name,Color c)
    {var source=AssetDatabase.LoadAssetAtPath<Material>(path);var m=source!=null?new Material(source):NewMaterial(name,c);m.name="A7 "+name;m.color=c;m.enableInstancing=true;m.DisableKeyword("_EMISSION");m.SetColor("_EmissionColor",Color.black);return m;}
    static void Save(Object value,string name)
    {string path=Folder+"/"+name;var old=AssetDatabase.LoadAssetAtPath<Object>(path);if(old==null)AssetDatabase.CreateAsset(value,path);else {EditorUtility.CopySerialized(value,old);Object.DestroyImmediate(value);EditorUtility.SetDirty(old);}}
}
#endif
