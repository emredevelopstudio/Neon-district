#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Project a filled bed of the original photographed plants. This replaces the
// old two-isolated-tuft atlas, without adding triangles or runtime instances.
public static class NeonMeadowDistantCanopyBake
{
    const string Bank="Assets/Resources/NeonNature/";
    public static void Prepare()
    {
        var scene=EditorSceneManager.NewPreviewScene();
        var meshes=new List<Mesh>();var materials=new List<Material>();
        RenderTexture target=null;Texture2D atlas=null,tile=null;
        try
        {
            var sources=new Mesh[3];var unlit=new Material[3];
            for(int i=0;i<3;i++){
                int species=i==2?5:i;
                var source=AssetDatabase.LoadAssetAtPath<Mesh>(Bank+"Plant"+species+".asset");
                var sourceMaterial=AssetDatabase.LoadAssetAtPath<Material>(Bank+"Plant"+species+".mat");
                if(source==null||sourceMaterial==null)throw new InvalidOperationException("Original canopy source missing: "+species);
                // Explicit new buffers avoid an old GPU upload after same-run
                // asset rebuilding, which previously baked the sparse old bed.
                var mesh=new Mesh{name="Fresh original canopy source "+species};
                mesh.vertices=source.vertices;mesh.normals=source.normals;mesh.uv=source.uv;mesh.tangents=source.tangents;mesh.triangles=source.triangles;mesh.RecalculateBounds();mesh.UploadMeshData(false);
                meshes.Add(mesh);sources[i]=mesh;
                var material=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                material.SetTexture("_BaseMap",sourceMaterial.GetTexture("_BaseMap"));material.SetColor("_BaseColor",Color.white);
                material.SetFloat("_AlphaClip",1);material.SetFloat("_Cutoff",.25f);material.SetFloat("_Cull",0);material.EnableKeyword("_ALPHATEST_ON");material.renderQueue=2450;
                materials.Add(material);unlit[i]=material;
            }
            var plants=new List<Transform>();
            for(int i=0;i<8;i++){
                bool low=i>=6;int source=low?2:i%3==1?1:0;
                var plant=new GameObject("Original meadow canopy plant "+i);SceneManager.MoveGameObjectToScene(plant,scene);plant.layer=30;
                plant.AddComponent<MeshFilter>().sharedMesh=sources[source];plant.AddComponent<MeshRenderer>().sharedMaterial=unlit[source];
                plant.transform.position=low?new Vector3(i==6?-.21f:.21f,0,.02f):new Vector3((i%3-1)*.27f+.035f*Mathf.Sin(i*2.4f),.005f,(i/3-.5f)*.20f+.035f*Mathf.Cos(i*1.7f));
                plant.transform.rotation=Quaternion.Euler(0,i*137.508f,0);
                float height=low?.82f:.65f+.13f*(.5f+.5f*Mathf.Sin(i*1.8f));
                plant.transform.localScale=new Vector3(low?.82f:.66f,height,low?.82f:.66f);
                plants.Add(plant.transform);
            }
            var cameraOwner=new GameObject("Filled original meadow albedo bake");SceneManager.MoveGameObjectToScene(cameraOwner,scene);
            var camera=cameraOwner.AddComponent<Camera>();camera.enabled=false;camera.scene=scene;
            camera.overrideSceneCullingMask=EditorSceneManager.GetSceneCullingMask(scene);camera.cullingMask=1<<30;
            camera.orthographic=true;camera.orthographicSize=.32f;camera.aspect=2;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;
            camera.nearClipPlane=.01f;camera.farClipPlane=5;camera.allowHDR=false;
            cameraOwner.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing=false;
            camera.transform.SetPositionAndRotation(new Vector3(0,.25f,-2),Quaternion.identity);
            target=new RenderTexture(1024,512,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};camera.targetTexture=target;
            atlas=new Texture2D(2048,512,TextureFormat.RGBA32,false,false);tile=new Texture2D(1024,512,TextureFormat.RGBA32,false,false);
            for(int view=0;view<2;view++){
                if(view==1)foreach(var plant in plants)plant.Rotate(0,67,0,Space.Self);
                camera.Render();var previous=RenderTexture.active;
                try {RenderTexture.active=target;tile.ReadPixels(new Rect(0,0,1024,512),0,0);tile.Apply();}
                finally {RenderTexture.active=previous;}
                if(!tile.GetPixels32().Any(p=>p.a>128))throw new InvalidOperationException("Empty filled meadow canopy projection");
                atlas.SetPixels(view*1024,0,1024,512,tile.GetPixels());
            }
            atlas.Apply();string path=Bank+"DistantGrass.png";File.WriteAllBytes(path,atlas.EncodeToPNG());
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.sRGBTexture=true;importer.alphaIsTransparency=true;
            importer.mipmapEnabled=true;importer.mipMapsPreserveCoverage=true;importer.alphaTestReferenceValue=.25f;
            importer.wrapMode=TextureWrapMode.Clamp;importer.filterMode=FilterMode.Trilinear;importer.anisoLevel=8;importer.maxTextureSize=2048;importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.SaveAndReimport();
            var canopy=AssetDatabase.LoadAssetAtPath<Material>(Bank+"DistantGrass.mat");
            canopy.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(path));canopy.SetFloat("_Cutoff",.25f);canopy.SetFloat("_VolumeNormals",1);canopy.SetFloat("_NormalStrength",0);EditorUtility.SetDirty(canopy);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Projektmaterial/MeadowReference");
            File.WriteAllText("Projektmaterial/MeadowReference/DistantCanopyBake.txt","Original shaped Plant0/Plant1 fine grasses (four seed-bearing and two leafy complete meshes) over two complete original Bermuda beds. Two unlit 1024x512 albedo/alpha projections; existing six-triangle runtime canopy unchanged. No baked sunlight, tint or shadow. Fresh CPU/GPU projection buffers.\n");
            Debug.Log("MEADOW DISTANT CANOPY PASS: filled original plant bed,2048x512 albedo,unchanged six-triangle LOD.");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            if(target!=null){target.Release();UnityEngine.Object.DestroyImmediate(target);}
            if(atlas!=null)UnityEngine.Object.DestroyImmediate(atlas);if(tile!=null)UnityEngine.Object.DestroyImmediate(tile);
            foreach(var mesh in meshes)UnityEngine.Object.DestroyImmediate(mesh);foreach(var material in materials)UnityEngine.Object.DestroyImmediate(material);
        }
    }
}
#endif
