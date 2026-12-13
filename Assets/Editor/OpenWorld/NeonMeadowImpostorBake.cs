#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;

// Re-bake original CC0 plant silhouettes as albedo, without baked sunlight.
// Runtime lighting must be applied once, including the time-of-day cycle.
public static class NeonMeadowImpostorBake
{
 public static void Run()
 {
  var scene=EditorSceneManager.NewPreviewScene();RenderTexture rt=null;Texture2D atlas=null,tile=null;Material material=null;
  try{
   if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)throw new InvalidOperationException("D3D11 needed to bake original plant atlas");
   var cameraObject=new GameObject("Original grass albedo bake camera");SceneManager.MoveGameObjectToScene(cameraObject,scene);var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.scene=scene;camera.overrideSceneCullingMask=EditorSceneManager.GetSceneCullingMask(scene);camera.orthographic=true;camera.orthographicSize=.32f;camera.aspect=2;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;camera.nearClipPlane=.01f;camera.farClipPlane=10;camera.cullingMask=1<<30;camera.allowHDR=false;cameraObject.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing=false;
   camera.transform.SetPositionAndRotation(new Vector3(0,.25f,-2),Quaternion.identity);
   rt=new RenderTexture(512,256,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};camera.targetTexture=rt;
   atlas=new Texture2D(1024,256,TextureFormat.RGBA32,false,false);tile=new Texture2D(512,256,TextureFormat.RGBA32,false,false);
   material=new Material(Shader.Find("Universal Render Pipeline/Unlit"));material.SetTexture("_BaseMap",Resources.Load<Texture2D>("NeonNature/Grass01RGBA"));material.SetColor("_BaseColor",Color.white);material.SetFloat("_AlphaClip",1);material.SetFloat("_Cutoff",.32f);material.SetFloat("_Cull",0);material.EnableKeyword("_ALPHATEST_ON");material.renderQueue=2450;
   var subject=new GameObject("Original CC0 plant");SceneManager.MoveGameObjectToScene(subject,scene);subject.layer=30;var filter=subject.AddComponent<MeshFilter>();subject.AddComponent<MeshRenderer>().sharedMaterial=material;
   subject.transform.localPosition=new Vector3(-.17f,0,0);subject.transform.localScale=Vector3.one*.92f;
   var companion=UnityEngine.Object.Instantiate(subject);SceneManager.MoveGameObjectToScene(companion,scene);companion.transform.localPosition=new Vector3(.17f,0,.08f);companion.transform.localRotation=Quaternion.Euler(0,35,0);var companionFilter=companion.GetComponent<MeshFilter>();
   for(int i=0;i<2;i++){companionFilter.sharedMesh=Resources.Load<Mesh>("NeonNature/Plant"+(1-i));filter.sharedMesh=Resources.Load<Mesh>("NeonNature/Plant"+i);camera.Render();var previous=RenderTexture.active;RenderTexture.active=rt;tile.ReadPixels(new Rect(0,0,512,256),0,0);tile.Apply();RenderTexture.active=previous;atlas.SetPixels(i*512,0,512,256,tile.GetPixels());}
   atlas.Apply();if(!atlas.GetPixels32().Any(c=>c.a>128))throw new InvalidOperationException("Empty albedo bake - refusing to replace atlas");const string path="Assets/Resources/NeonNature/DistantGrass.png";File.WriteAllBytes(path,atlas.EncodeToPNG());AssetDatabase.ImportAsset(path);
   var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.sRGBTexture=true;importer.alphaIsTransparency=true;importer.mipmapEnabled=true;importer.mipMapsPreserveCoverage=true;importer.alphaTestReferenceValue=.32f;importer.wrapMode=TextureWrapMode.Clamp;importer.filterMode=FilterMode.Trilinear;importer.anisoLevel=8;importer.SaveAndReimport();
   var mesh=Resources.Load<Mesh>("NeonNature/DistantGrass");mesh.normals=Enumerable.Repeat(Vector3.up,mesh.vertexCount).ToArray();mesh.RecalculateTangents();EditorUtility.SetDirty(mesh);
   var mat=Resources.Load<Material>("NeonNature/DistantGrass");mat.SetColor("_BaseColor",new Color(.72f,.78f,.60f));mat.SetFloat("_NormalStrength",0);mat.SetFloat("_VolumeNormals",1);mat.SetTexture("_BumpMap",null);mat.SetTexture("_RoughnessMap",null);EditorUtility.SetDirty(mat);AssetDatabase.SaveAssets();
   File.WriteAllText("Projektmaterial/Grafik12/ImpostorBake.txt","Original Plant0/Plant1 meshes and Grass01RGBA photographed albedo, URP Unlit render to 1024x256 RGBA. No baked sunlight. Upward volume normals on distant foliage cards; day/night lighting remains live.\n");
   EditorApplication.Exit(0);
  }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
  finally{EditorSceneManager.ClosePreviewScene(scene);if(rt!=null){rt.Release();UnityEngine.Object.DestroyImmediate(rt);}if(atlas!=null)UnityEngine.Object.DestroyImmediate(atlas);if(tile!=null)UnityEngine.Object.DestroyImmediate(tile);if(material!=null)UnityEngine.Object.DestroyImmediate(material);}
 }
}
#endif
