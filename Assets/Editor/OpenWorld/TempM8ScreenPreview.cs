#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class TempM8ScreenPreview
{
    public static void Run()
    {
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/GarageVehicles/bmw_m8_f92.glb");
            var make=typeof(VillaVehicleSelection).GetMethod("CreateModel",BindingFlags.Static|BindingFlags.NonPublic);
            var model=(GameObject)make.Invoke(null,new object[]{prefab,-.7f,"Selected car - bmw_m8_f92","bmw_m8_f92"});
            var visual=model.AddComponent<M8Gt2VehicleVisuals>();visual.SetupGlassAndPaint(true);
            var owner=new GameObject("test car");owner.SetActive(false);owner.AddComponent<Rigidbody>();var car=owner.AddComponent<PrototypeCarController>();car.EngineRunning=true;
            model.AddComponent<M8Gt2Dashboard>().Configure(car,true);
            var screen=model.AddComponent<M8CockpitDisplay>();screen.Configure(car);if(!screen.Ready)throw new Exception("display missing");
            var sun=new GameObject("sun").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.2f;sun.transform.rotation=Quaternion.Euler(50,-35,0);
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.26f,.26f,.26f);
            var camera=new GameObject("camera").AddComponent<Camera>();camera.enabled=false;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.06f,.5f,.35f);camera.allowHDR=false;camera.fieldOfView=65;
            Vector3 eye=new Vector3(-.36f,.35f,-.27f);camera.transform.position=eye;camera.transform.LookAt(eye+new Vector3(0,-.08f,1));
            var rt=new RenderTexture(1280,720,24);camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;var tex=new Texture2D(1280,720,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();
            var path=Path.GetFullPath("Projektmaterial/NeueFahrzeuge/M8-iDrive-Vorschau.png");File.WriteAllBytes(path,tex.EncodeToPNG());
            var texture=typeof(M8CockpitDisplay).GetField("texture",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(screen) as Texture2D;
            var before=texture.GetPixels32();screen.SetPage(1);if(screen.Page!=1)throw new Exception("page setter failed");var after=texture.GetPixels32();bool different=false;for(int i=0;i<before.Length;i++)if(!before[i].Equals(after[i])){different=true;break;}if(!different)throw new Exception("page not redrawn");
            camera.Render();RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();File.WriteAllBytes(Path.GetFullPath("Projektmaterial/NeueFahrzeuge/M8-iDrive-Status.png"),tex.EncodeToPNG());
            screen.SetPage(0);if(screen.Page!=0)throw new Exception("cannot return to car page");
            Debug.Log("M8 SCREEN PREVIEW PASS (pages change the displayed pixels) "+path);EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
#endif
