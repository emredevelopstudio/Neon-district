#if UNITY_EDITOR
using System;
using System.IO;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class CityTrafficVehicleVisualValidation
{
    public static void Run()
    {
        if(!Application.isBatchMode||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)throw new InvalidOperationException("Batch with graphics is required");
        AudioListener.pause=true;
        TrafficNewBrandsValidation.Run();
        EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects,NewSceneMode.Single);
        var camera=Camera.main;camera.fieldOfView=38;camera.nearClipPlane=.05f;camera.farClipPlane=80;
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.24f,.28f,.32f);
        var light=UnityEngine.Object.FindAnyObjectByType<Light>();light.transform.rotation=Quaternion.Euler(48,-36,0);light.intensity=2.1f;
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.55f,.58f,.64f);
        var floor=GameObject.CreatePrimitive(PrimitiveType.Plane);floor.transform.localScale=Vector3.one*5;
        var floorMaterial=new Material(Shader.Find("Universal Render Pipeline/Lit"));floorMaterial.color=new Color(.16f,.18f,.20f);floorMaterial.SetFloat("_Smoothness",.18f);floor.GetComponent<Renderer>().sharedMaterial=floorMaterial;
        string output=Path.GetFullPath("Projektmaterial/Vorschauen/TrafficVehicles-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(output);
        for(int i=0;i<CityTrafficVehicleCatalog.Ids.Length;i++)
        {
            string id=CityTrafficVehicleCatalog.Ids[i];var spec=CityTrafficVehicleCatalog.Get(id);
            if(spec==null)throw new InvalidOperationException("Missing spec "+id);
            var holder=new GameObject("Civilian studio preview "+id);holder.transform.position=Vector3.up*.65f;
            var view=CityVehiclePresentation.Create(holder.transform,id,spec.Size.z,spec.Size.x,i);
            if(!view.ModelAvailable||view.AnimatedWheelCount!=4)throw new InvalidOperationException("Missing prepared rig "+id);
            view.Apply(0,-8,false,0,false);
            camera.transform.SetPositionAndRotation(new Vector3(6.4f,2.7f,7.5f),Quaternion.LookRotation(new Vector3(0,.7f,0)-new Vector3(6.4f,2.7f,7.5f)));
            Capture(camera,Path.Combine(output,id+"-front.png"));
            view.Apply(0,0,true,-1,true);
            camera.transform.SetPositionAndRotation(new Vector3(-6.2f,2.6f,-7.2f),Quaternion.LookRotation(new Vector3(0,.7f,0)-new Vector3(-6.2f,2.6f,-7.2f)));
            Capture(camera,Path.Combine(output,id+"-rear.png"));
            UnityEngine.Object.DestroyImmediate(holder);
        }
        UnityEngine.Object.DestroyImmediate(floorMaterial);
        Debug.Log("TRAFFIC VEHICLE VISUAL PASS: "+CityTrafficVehicleCatalog.Ids.Length+" models, front/rear 1280x720 material/geometry/lighting previews in "+output+"; studio framing, not a gameplay/FPS test");
    }
    private static void Capture(Camera camera,string path)
    {
        var target=new RenderTexture(1280,720,24,RenderTextureFormat.ARGB32);var picture=new Texture2D(1280,720,TextureFormat.RGB24,false);
        var oldTarget=camera.targetTexture;var oldActive=RenderTexture.active;
        try{camera.targetTexture=target;camera.Render();camera.Render();RenderTexture.active=target;picture.ReadPixels(new Rect(0,0,1280,720),0,0);picture.Apply();File.WriteAllBytes(path,picture.EncodeToPNG());}
        finally{camera.targetTexture=oldTarget;RenderTexture.active=oldActive;target.Release();UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(picture);}
    }
}
#endif
