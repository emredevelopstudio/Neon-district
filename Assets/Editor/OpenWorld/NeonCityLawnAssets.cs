#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

/// <summary>Real tapered lawn blades and an unlit projection of those same blades for the far LOD.</summary>
public static class NeonCityLawnAssets
{
    const string Folder="Assets/Resources/NeonCityGreen/";
    public static void Prepare(NeonCityGreenBank bank)
    {
        var vertices=new List<Vector3>();var colors=new List<Color>();var uv=new List<Vector2>();var triangles=new List<int>();
        var random=new System.Random(781920);
        float Unit()=>(float)random.NextDouble();
        for(int z=0;z<12;z++)for(int x=0;x<16;x++)
        {
            Vector3 root=new Vector3((x+.18f+.64f*Unit())*.7f/16-.35f,0,(z+.18f+.64f*Unit())*.7f/12-.35f);
            float angle=Unit()*Mathf.PI*2,height=Mathf.Lerp(.135f,.205f,Unit()),width=Mathf.Lerp(.004f,.007f,Unit());
            Vector3 side=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
            Vector3 bend=new Vector3(-side.z,0,side.x)*Mathf.Lerp(.025f,.075f,Unit());
            Vector3 middle=root+Vector3.up*(height*.58f)+bend*.30f,tip=root+Vector3.up*height+bend;
            int first=vertices.Count;
            vertices.AddRange(new[]{root-side*width*.5f,root+side*width*.5f,middle-side*width*.32f,middle+side*width*.32f,tip});
            float tint=Mathf.Lerp(.88f,1.10f,Unit());
            colors.AddRange(new[]{new Color(.16f,.25f,.055f)*tint,new Color(.16f,.25f,.055f)*tint,new Color(.29f,.43f,.11f)*tint,new Color(.29f,.43f,.11f)*tint,new Color(.40f,.53f,.16f)*tint});
            uv.AddRange(new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(0,.58f),new Vector2(1,.58f),new Vector2(.5f,1)});
            triangles.AddRange(new[]{first,first+2,first+1,first+1,first+2,first+3,first+2,first+4,first+3});
        }
        var source=new Mesh{name="Fine cut lawn blades"};source.SetVertices(vertices);source.SetColors(colors);source.SetUVs(0,uv);source.SetTriangles(triangles,0);source.RecalculateBounds();
        // Both LODs retain the same measured footprint used by the placement masks.
        var points=source.vertices;var bounds=source.bounds;
        for(int i=0;i<points.Length;i++){points[i].x=(points[i].x-bounds.center.x)*.70f/bounds.size.x;points[i].z=(points[i].z-bounds.center.z)*.70f/bounds.size.z;}
        source.vertices=points;source.RecalculateNormals();source.RecalculateTangents();source.RecalculateBounds();
        Bake(source);
        bank.lawnNear=SaveMesh("LawnBlades",source);
        var canopy=Object.Instantiate(Resources.Load<Mesh>("NeonNature/SwardCanopy"));canopy.name="Matched fine lawn canopy";
        var white=new Color[canopy.vertexCount];for(int i=0;i<white.Length;i++)white[i]=Color.white;canopy.colors=white;
        bank.lawnFar=SaveMesh("LawnCanopy",canopy);
        bank.lawnNearMaterial=Material("LawnNear",false);bank.lawnFarMaterial=Material("LawnFar",true);
        if(bank.lawnNear.GetIndexCount(0)/3!=576||bank.lawnFar.GetIndexCount(0)/3!=8)throw new InvalidOperationException("Fine lawn LOD triangle budget changed");
    }
    static Material Material(string name,bool far)
    {
        var mat=new Material(Shader.Find("NeonDistrict/Instanced Meadow Wind")){name=name,enableInstancing=true};
        mat.SetColor("_BaseColor",Color.white);mat.SetTexture("_BaseMap",far?AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+"LawnCanopy.png"):Texture2D.whiteTexture);
        mat.SetFloat("_Lawn",1);mat.SetFloat("_VolumeNormals",far?1:0);mat.SetFloat("_NormalStrength",0);mat.SetFloat("_FoliageWrap",.58f);
        mat.SetFloat("_Cutoff",far?.22f:0);mat.SetFloat("_Wind",.012f);mat.SetFloat("_SwardBend",0);mat.SetFloat("_Transmission",.045f);
        string path=Folder+name+".mat";var old=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(old==null){AssetDatabase.CreateAsset(mat,path);return mat;}EditorUtility.CopySerialized(mat,old);Object.DestroyImmediate(mat);EditorUtility.SetDirty(old);return old;
    }
    static Mesh SaveMesh(string name,Mesh mesh)
    {
        string path=Folder+name+".asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);mesh.name=name;
        if(old==null){AssetDatabase.CreateAsset(mesh,path);return mesh;}EditorUtility.CopySerialized(mesh,old);Object.DestroyImmediate(mesh);EditorUtility.SetDirty(old);return old;
    }
    static void Bake(Mesh source)
    {
        var scene=EditorSceneManager.NewPreviewScene();Texture2D atlas=null,tile=null;RenderTexture target=null;Material unlit=null;
        try
        {
            var subject=new GameObject("Fine lawn albedo source");SceneManager.MoveGameObjectToScene(subject,scene);subject.layer=30;
            subject.AddComponent<MeshFilter>().sharedMesh=source;unlit=new Material(Shader.Find("Hidden/NeonDistrict/LawnAlbedoBake"));subject.AddComponent<MeshRenderer>().sharedMaterial=unlit;
            var owner=new GameObject("Lawn projection camera");SceneManager.MoveGameObjectToScene(owner,scene);
            var camera=owner.AddComponent<Camera>();camera.enabled=false;camera.scene=scene;camera.overrideSceneCullingMask=EditorSceneManager.GetSceneCullingMask(scene);
            camera.cullingMask=1<<30;camera.orthographic=true;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;camera.nearClipPlane=.01f;camera.farClipPlane=5;camera.allowHDR=false;
            owner.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing=false;
            atlas=new Texture2D(1024,1024,TextureFormat.RGBA32,false,false);atlas.SetPixels32(new Color32[1024*1024]);
            for(int view=0;view<4;view++)
            {
                bool top=view==3;int height=top?512:256;
                target=new RenderTexture(512,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};camera.targetTexture=target;camera.aspect=512f/height;camera.orthographicSize=top?.36f:.18f;
                subject.transform.rotation=Quaternion.Euler(0,top?0:view*90,0);camera.transform.SetPositionAndRotation(top?new Vector3(0,2,0):new Vector3(0,.14f,-2),top?Quaternion.Euler(90,0,0):Quaternion.identity);
                camera.Render();tile=new Texture2D(512,height,TextureFormat.RGBA32,false,false);var previous=RenderTexture.active;
                try{RenderTexture.active=target;tile.ReadPixels(new Rect(0,0,512,height),0,0);tile.Apply();}finally{RenderTexture.active=previous;}
                int covered=0;foreach(var pixel in tile.GetPixels32())if(pixel.a>64)covered++;
                if(covered<512)throw new InvalidOperationException("Empty fine-lawn projection: "+view);
                atlas.SetPixels(top?512:0,top?0:view*256,512,height,tile.GetPixels());
                camera.targetTexture=null;target.Release();Object.DestroyImmediate(target);target=null;Object.DestroyImmediate(tile);tile=null;
            }
            atlas.Apply();string path=Folder+"LawnCanopy.png";File.WriteAllBytes(path,atlas.EncodeToPNG());AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.sRGBTexture=true;importer.alphaIsTransparency=true;importer.mipmapEnabled=true;importer.mipMapsPreserveCoverage=true;importer.alphaTestReferenceValue=.22f;
            importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.filterMode=FilterMode.Trilinear;importer.wrapMode=TextureWrapMode.Clamp;importer.maxTextureSize=1024;importer.SaveAndReimport();
            Debug.Log("CITY LAWN BAKE PASS: 192 individually rooted tapered blades, 576 near triangles; three side views and a top projection; no baked lighting");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);if(target!=null){target.Release();Object.DestroyImmediate(target);}if(atlas!=null)Object.DestroyImmediate(atlas);if(tile!=null)Object.DestroyImmediate(tile);if(unlit!=null)Object.DestroyImmediate(unlit);
        }
    }
}
#endif
