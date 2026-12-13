using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// Opt-in real Windows-player captures. No asset creation or substitution in the review.
public sealed class NeonNatureReview : MonoBehaviour
{
    static string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Install()
    {
        var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-neon-nature-qa");
        if(i<0||i+1>=args.Length)return;output=Path.GetFullPath(args[i+1]);
        new GameObject("Nature comparison recorder").AddComponent<NeonNatureReview>();
    }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);Application.runInBackground=true;AudioListener.volume=0;
        for(int f=0;f<60;f++)yield return null;
        if(!NeonSaveSystem.IsDiagnosticRun||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null){Application.Quit(2);yield break;}
        var car=FindAnyObjectByType<PrototypeCarController>();var body=car.GetComponent<Rigidbody>();
        var streamer=FindAnyObjectByType<NeonWorldStreamer>();var focus=new GameObject("Review focus");streamer.player=focus.transform;
        foreach(var camera in FindObjectsByType<Camera>())camera.enabled=false;
        var cam=new GameObject("Nature review camera").AddComponent<Camera>();cam.enabled=false;cam.fieldOfView=60;cam.nearClipPlane=.05f;cam.farClipPlane=1600;
        var rt=new RenderTexture(1920,1080,24);rt.antiAliasing=(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)?.msaaSampleCount??1;cam.targetTexture=rt;var tex=new Texture2D(1920,1080,TextureFormat.RGB24,false);
        var views=new[]{new Vector3(-3.5f,1.5f,82),new Vector3(3010,2,3240),new Vector3(253.5f,1.4f,600),new Vector3(-2988,.8f,3115),new Vector3(-2988,1.5f,3095),new Vector3(-2988,1.5f,3015)};
        var aims=new[]{new Vector3(20,3,130),new Vector3(3100,20,3410),new Vector3(255,.1f,610),new Vector3(-2986,.2f,3119),new Vector3(-2988,1f,3115),new Vector3(-2988,1f,3115)};
        var names=new[]{"Innenstadt","Wiesenhang","Asphaltdetail","Wiesendetail","Wiese20m","Wiese100m"};
        File.WriteAllText(output+"/conditions.txt",$"Unity {Application.unityVersion}\nColor space {QualitySettings.activeColorSpace}\nGPU {SystemInfo.graphicsDeviceName}\nBuild {Application.buildGUID}\nSave protected {NeonSaveSystem.IsDiagnosticRun}\nActual streamed scene, native NeonCityLighting daylight, camera.Render 1920x1080 FOV60; setup teleports.\n");
        car.enabled=false;body.isKinematic=true;body.position=new Vector3(0,-500,0);
        foreach(var b in FindObjectsByType<NeonPauseMenu>())b.enabled=false;
        Time.timeScale=1;QualitySettings.vSyncCount=0;Application.targetFrameRate=60;
        for(int v=0;v<views.Length;v++)
        {
            focus.transform.position=views[v];cam.transform.SetPositionAndRotation(views[v],Quaternion.LookRotation(aims[v]-views[v]));
            for(int f=0;f<480;f++)yield return null;
            var meadow=FindAnyObjectByType<NeonInstancedGrass>();double until=Time.realtimeSinceStartupAsDouble+35;while(meadow!=null&&!meadow.Settled&&Time.realtimeSinceStartupAsDouble<until)yield return null;
            File.AppendAllText(output+"/conditions.txt",$"Grass settled={meadow!=null&&meadow.Settled} patches={meadow?.PatchCount}\n");
            FindAnyObjectByType<NeonCityLighting>()?.SetNight(false); // Actual gameplay daylight, no screenshot-only sun direction.
            double start=Time.realtimeSinceStartupAsDouble;
            for(int f=0;f<30;f++){cam.Render();yield return null;}
            double ms=(Time.realtimeSinceStartupAsDouble-start)*1000/30;
            cam.Render();var prior=RenderTexture.active;RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,1920,1080),0,0);tex.Apply();RenderTexture.active=prior;
            File.WriteAllBytes(output+"/"+names[v]+".png",tex.EncodeToPNG());
            File.AppendAllText(output+"/conditions.txt",$"{names[v]} eye={views[v]:F5} aim={aims[v]:F5} render-loop-ms={ms:F2} allocated={UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()}\n");
            var rows=new System.Collections.Generic.List<string>();foreach(var r in FindObjectsByType<MeshRenderer>())if(r.enabled&&Vector3.Distance(r.bounds.ClosestPoint(views[v]),views[v])<40)foreach(var m in r.sharedMaterials)if(m!=null)rows.Add(r.name+" | "+m.name+" | "+m.shader.name);
            File.WriteAllLines(output+"/"+names[v]+"-materials.txt",rows);
        }
        File.WriteAllText(output+"/complete.txt","All six actual scene captures complete. Visual quality requires image inspection.\n");Application.Quit(0);
    }
}
