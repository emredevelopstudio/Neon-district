#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
public static class TrafficBrandRawPreview {
 public static void Run(){
  EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects,NewSceneMode.Single);var camera=Camera.main;camera.fieldOfView=38;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.24f,.28f,.32f);var light=UnityEngine.Object.FindAnyObjectByType<Light>();light.transform.rotation=Quaternion.Euler(48,-36,0);light.intensity=2.1f;RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.55f,.58f,.64f);
  var floor=GameObject.CreatePrimitive(PrimitiveType.Plane);floor.transform.localScale=Vector3.one*5;
  string directory=Path.GetFullPath("Projektmaterial/Vorschauen/BrandPrepared");Directory.CreateDirectory(directory);
  foreach(var id in new[]{"golf_2025","e34"}){
   var model=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/TrafficVehicles/Sketchfab/Prepared/"+id+"/traffic_"+id+".prefab");if(!model)throw new Exception(id+" missing");
   var go=new GameObject("preview wrapper");var source=UnityEngine.Object.Instantiate(model,go.transform,false);go.transform.rotation=Quaternion.identity;go.transform.localScale=Vector3.one;
   var rs=go.GetComponentsInChildren<Renderer>();var bounds=rs[0].bounds;foreach(var r in rs)bounds.Encapsulate(r.bounds);go.transform.position-=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
   foreach(var rear in new[]{false,true}){
    Vector3 eye=rear?new Vector3(-6.2f,2.6f,-7.2f):new Vector3(6.4f,2.7f,7.5f);camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(new Vector3(0,.7f,0)-eye));
    var rt=new RenderTexture(1280,720,24);var pic=new Texture2D(1280,720,TextureFormat.RGB24,false);camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;pic.ReadPixels(new Rect(0,0,1280,720),0,0);pic.Apply();File.WriteAllBytes(Path.Combine(directory,id+(rear?"-rear":"-front")+".png"),pic.EncodeToPNG());camera.targetTexture=null;RenderTexture.active=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(pic);
   }
   Debug.Log("RAW BRAND PREVIEW "+id+" initial bounds="+bounds);UnityEngine.Object.DestroyImmediate(go);
  }
 }
}
#endif
