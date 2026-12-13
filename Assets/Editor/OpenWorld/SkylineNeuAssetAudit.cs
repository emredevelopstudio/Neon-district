#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
public static class SkylineNeuAssetAudit
{
    public static void Run(){try{EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);string dir="Projektmaterial/Skyline-ZTune-Neu";Directory.CreateDirectory(dir);var asset=Resources.Load<GameObject>("GarageVehicles/nissan_skyline_ztune_neu");if(asset==null)throw new Exception("Model unavailable");
        var create=typeof(VillaVehicleSelection).GetMethod("CreateModel",BindingFlags.Static|BindingFlags.NonPublic);var holder=(GameObject)create.Invoke(null,new object[]{asset,-.70f,"Skyline audit","nissan_skyline_rb26"});
        var sun=new GameObject("sun").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.3f;sun.transform.rotation=Quaternion.Euler(45,-35,0);RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.3f,.3f,.3f);
        var cam=new GameObject("camera").AddComponent<Camera>();cam.enabled=false;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.06f,.28f,.22f);cam.allowHDR=false;
        Capture(cam,dir,"front",new Vector3(3,1.3f,7),Vector3.zero,36);Capture(cam,dir,"rear",new Vector3(-3,1.2f,-7),Vector3.zero,36);Capture(cam,dir,"front-direct",new Vector3(0,.5f,5.2f),Vector3.zero,35);Capture(cam,dir,"side",new Vector3(-7,.5f,0),Vector3.zero,36);Capture(cam,dir,"cockpit",new Vector3(.35f,.35f,-.22f),new Vector3(.35f,.27f,.8f),65);
        foreach(var f in holder.GetComponentsInChildren<MeshFilter>()){var rr=f.GetComponent<Renderer>();Debug.Log("SKYLINE MESH "+f.name+" "+(rr!=null?rr.bounds.ToString():"n/a")+" material="+(rr!=null&&rr.sharedMaterial!=null?rr.sharedMaterial.name:"none")+" vertices="+(f.sharedMesh!=null?f.sharedMesh.vertexCount:0));}
        Debug.Log("SKYLINE NEU AUDIT PASS "+Path.GetFullPath(dir));EditorApplication.Exit(0);
    }catch(Exception e){Debug.LogError("SKYLINE NEU AUDIT FAIL "+e);EditorApplication.Exit(1);}}
    static void Capture(Camera c,string dir,string name,Vector3 eye,Vector3 target,float fov){c.transform.position=eye;c.transform.LookAt(target);c.fieldOfView=fov;var rt=new RenderTexture(1280,720,24);var tex=new Texture2D(1280,720,TextureFormat.RGB24,false);c.targetTexture=rt;c.Render();RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(dir,name+".png"),tex.EncodeToPNG());RenderTexture.active=null;c.targetTexture=null;UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(rt);}
}
#endif

