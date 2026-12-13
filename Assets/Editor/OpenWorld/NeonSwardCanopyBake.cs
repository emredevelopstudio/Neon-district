#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;

// Unlit colour/silhouette projection of the actual original-asset sward.
// No sunlight or shadows are baked: day/night remains production PBR lighting.
public static class NeonSwardCanopyBake
{
    const string Bank="Assets/Resources/NeonNature/";
    public static void Prepare()
    {
        var scene=EditorSceneManager.NewPreviewScene();
        RenderTexture target=null;Texture2D atlas=null,tile=null;Material unlit=null;Mesh projection=null;
        try
        {
            var subject=new GameObject("Original Bermuda sward source");SceneManager.MoveGameObjectToScene(subject,scene);subject.layer=30;
            // CopySerialized can leave an already uploaded mesh's GPU buffers
            // stale in this editor process. Reimport and explicitly create new
            // buffers from the saved vertex/index data before photographing it.
            AssetDatabase.ImportAsset(Bank+"Plant5.asset",ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            var source=AssetDatabase.LoadAssetAtPath<Mesh>(Bank+"Plant5.asset");
            if(source==null||source.triangles.Length!=3840)throw new InvalidOperationException("Expected 64-plant,1280-triangle sward source");
            projection=new Mesh{name="Fresh original sward projection"};
            projection.vertices=source.vertices;projection.normals=source.normals;projection.uv=source.uv;projection.tangents=source.tangents;
            projection.triangles=source.triangles;projection.RecalculateBounds();projection.UploadMeshData(false);
            subject.AddComponent<MeshFilter>().sharedMesh=projection;
            unlit=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            unlit.SetTexture("_BaseMap",Resources.Load<Material>("NeonNature/Plant5").GetTexture("_BaseMap"));
            unlit.SetColor("_BaseColor",Color.white);unlit.SetFloat("_AlphaClip",1);unlit.SetFloat("_Cutoff",.25f);
            unlit.SetFloat("_Cull",0);unlit.EnableKeyword("_ALPHATEST_ON");unlit.renderQueue=2450;
            subject.AddComponent<MeshRenderer>().sharedMaterial=unlit;
            var cameraOwner=new GameObject("Sward albedo projection");SceneManager.MoveGameObjectToScene(cameraOwner,scene);
            var camera=cameraOwner.AddComponent<Camera>();camera.enabled=false;camera.scene=scene;
            camera.overrideSceneCullingMask=EditorSceneManager.GetSceneCullingMask(scene);
            camera.cullingMask=1<<30;camera.orthographic=true;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;
            camera.nearClipPlane=.01f;camera.farClipPlane=5;camera.allowHDR=false;
            cameraOwner.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing=false;
            atlas=new Texture2D(1024,1024,TextureFormat.RGBA32,false,false);
            atlas.SetPixels32(new Color32[1024*1024]);
            for(int view=0;view<4;view++)
            {
                bool top=view==3;int height=top?512:256;
                target=new RenderTexture(512,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};
                camera.targetTexture=target;camera.aspect=512f/height;camera.orthographicSize=top?.36f:.18f;
                subject.transform.rotation=Quaternion.Euler(0,top?0:view*90f,0);
                camera.transform.SetPositionAndRotation(top?new Vector3(0,2,0):new Vector3(0,.14f,-2),
                    top?Quaternion.Euler(90,0,0):Quaternion.identity);
                camera.Render();tile=new Texture2D(512,height,TextureFormat.RGBA32,false,false);
                var previous=RenderTexture.active;
                try{RenderTexture.active=target;tile.ReadPixels(new Rect(0,0,512,height),0,0);tile.Apply();}
                finally{RenderTexture.active=previous;}
                if(!tile.GetPixels32().Any(p=>p.a>128))throw new InvalidOperationException("Empty original sward projection");
                atlas.SetPixels(top?512:0,top?0:view*256,512,height,tile.GetPixels());
                camera.targetTexture=null;target.Release();UnityEngine.Object.DestroyImmediate(target);target=null;
                UnityEngine.Object.DestroyImmediate(tile);tile=null;
            }
            atlas.Apply();string path=Bank+"SwardCanopy.png";File.WriteAllBytes(path,atlas.EncodeToPNG());
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.sRGBTexture=true;
            importer.alphaIsTransparency=true;importer.mipmapEnabled=true;importer.mipMapsPreserveCoverage=true;
            importer.alphaTestReferenceValue=.25f;importer.filterMode=FilterMode.Trilinear;importer.anisoLevel=8;
            importer.wrapMode=TextureWrapMode.Clamp;importer.maxTextureSize=1024;importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.SaveAndReimport();
            var vertices=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();
            for(int i=0;i<3;i++)
            {
                // Each slightly offset/leaning plane has its own real source
                // projection. No identical radial three-way comb silhouette.
                float angle=(11+i*61)*Mathf.Deg2Rad;var axis=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*.36f;
                var centre=new Vector3(.018f*Mathf.Sin(i*2.4f),0,.018f*Mathf.Cos(i*2.4f));
                var lean=new Vector3(.022f*Mathf.Sin(i*1.7f),0,.022f*Mathf.Cos(i*1.7f));
                float low=i*.25f,high=low+.25f;
                Quad(centre-axis+Vector3.down*.04f,centre-axis+Vector3.up*.32f+lean,centre+axis+Vector3.up*.32f+lean,centre+axis+Vector3.down*.04f,
                    new Vector2(0,low),new Vector2(0,high),new Vector2(.5f,high),new Vector2(.5f,low));
            }
            Quaternion topRotation=Quaternion.Euler(0,19,0);
            Quad(topRotation*new Vector3(-.36f,.055f,-.36f),topRotation*new Vector3(-.36f,.095f,.36f),topRotation*new Vector3(.36f,.085f,.36f),topRotation*new Vector3(.36f,.065f,-.36f),
                new Vector2(.5f,0),new Vector2(.5f,.5f),new Vector2(1,.5f),new Vector2(1,0));
            void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector2 ta,Vector2 tb,Vector2 tc,Vector2 td)
            {int n=vertices.Count;vertices.AddRange(new[]{a,b,c,d});uv.AddRange(new[]{ta,tb,tc,td});triangles.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});}
            var mesh=new Mesh{name="SwardCanopy"};mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);
            mesh.normals=Enumerable.Repeat(Vector3.up,vertices.Count).ToArray();mesh.RecalculateTangents();mesh.RecalculateBounds();
            var old=AssetDatabase.LoadAssetAtPath<Mesh>(Bank+"SwardCanopy.asset");
            if(old==null)AssetDatabase.CreateAsset(mesh,Bank+"SwardCanopy.asset");else{EditorUtility.CopySerialized(mesh,old);UnityEngine.Object.DestroyImmediate(mesh);EditorUtility.SetDirty(old);}
            var material=new Material(Resources.Load<Material>("NeonNature/Plant5")){name="SwardCanopy",enableInstancing=true};
            material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(path));material.SetTexture("_BumpMap",null);material.SetTexture("_RoughnessMap",null);
            material.SetFloat("_VolumeNormals",1);material.SetFloat("_NormalStrength",0);material.SetFloat("_Cutoff",.25f);material.SetFloat("_Wind",.018f);
            var oldMaterial=AssetDatabase.LoadAssetAtPath<Material>(Bank+"SwardCanopy.mat");
            if(oldMaterial==null)AssetDatabase.CreateAsset(material,Bank+"SwardCanopy.mat");else{EditorUtility.CopySerialized(material,oldMaterial);UnityEngine.Object.DestroyImmediate(material);EditorUtility.SetDirty(oldMaterial);}
            AssetDatabase.SaveAssets();Debug.Log("SWARD CANOPY PASS: actual64-plant original source cluster, three original front views plus top atlas,8 triangles, live day/night lighting.");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            if(target!=null){target.Release();UnityEngine.Object.DestroyImmediate(target);}
            if(atlas!=null)UnityEngine.Object.DestroyImmediate(atlas);if(tile!=null)UnityEngine.Object.DestroyImmediate(tile);if(unlit!=null)UnityEngine.Object.DestroyImmediate(unlit);
            if(projection!=null)UnityEngine.Object.DestroyImmediate(projection);
        }
    }
}
#endif
