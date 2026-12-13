using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;

// Optional player-only photo survey. Explicit teleports are used solely to
// frame stills; this is not a driving test and does not run in normal play.
public sealed class NeonPhase2VisualCheck : MonoBehaviour
{
    private string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        var args=Environment.GetCommandLineArgs(); int i=Array.IndexOf(args,"-neon-phase2-visual");
        if(i<0 || i+1>=args.Length) return;
        new GameObject("Phase 2 photo survey").AddComponent<NeonPhase2VisualCheck>().output=args[i+1];
    }
    private IEnumerator Start()
    {
        var car=FindFirstObjectByType<PrototypeCarController>(); var camera=Camera.main;
        var follow=FindFirstObjectByType<PrototypeFollowCamera>();
        if(car==null || camera==null || follow==null || string.IsNullOrWhiteSpace(output)) { Debug.LogError("PHASE2 VISUAL: missing player, camera or output"); Application.Quit(1); yield break; }
        var body=car.GetComponent<Rigidbody>();
        if(body==null) { Debug.LogError("PHASE2 VISUAL: missing vehicle rigidbody"); Application.Quit(1); yield break; }
        // The photo process is disposable. Freeze only this process's car and
        // suppress both normal controls and optional benchmark input scripts;
        // otherwise held keys or test inputs can move it between teleports.
        foreach(var driver in FindObjectsByType<NeonCityPlayerDrive>(FindObjectsSortMode.None)) driver.enabled=false;
        foreach(var driver in FindObjectsByType<NeonChunkProfileDrive>(FindObjectsSortMode.None)) driver.enabled=false;
        car.enabled=false;
        body.linearVelocity=Vector3.zero;
        body.angularVelocity=Vector3.zero;
        body.isKinematic=true;
        Debug.Log("PHASE2 VISUAL: vehicle frozen and inputs disabled for reproducible stills");
        Directory.CreateDirectory(output);
        typeof(PrototypeFollowCamera).GetField("firstPerson",BindingFlags.Instance|BindingFlags.NonPublic)?.SetValue(follow,false);
        yield return new WaitForSecondsRealtime(4f);
        Vector3 garageCarPosition = car.transform.position;
        Quaternion garageCarRotation = car.transform.rotation;
        // An independent camera position frames the actual workshop frontage;
        // the follow camera is restored before the street photographs.
        follow.enabled = false;
        Vector3 garageCamera = new Vector3(9f, 6.3f, -16f);
        camera.transform.SetPositionAndRotation(garageCamera,
            Quaternion.LookRotation(new Vector3(-17f, 2.5f, 2f) - garageCamera));
        yield return new WaitForSecondsRealtime(.5f);
        ScreenCapture.CaptureScreenshot(Path.Combine(output,"01-garage-tag.png"));
        yield return new WaitForSecondsRealtime(1f);
        follow.enabled = true;
        Place(car,camera,new Vector3(250,.8f,250),Quaternion.identity); yield return new WaitForSecondsRealtime(4f); ScreenCapture.CaptureScreenshot(Path.Combine(output,"02-kreuzung-tag.png")); yield return new WaitForSecondsRealtime(1f);
        Place(car,camera,new Vector3(250,.8f,100),Quaternion.identity); yield return new WaitForSecondsRealtime(4f); ScreenCapture.CaptureScreenshot(Path.Combine(output,"03-gebaeude-gehweg-tag.png")); yield return new WaitForSecondsRealtime(1f);
        Place(car,camera,new Vector3(500,.8f,250),Quaternion.Euler(0,-90,0)); yield return new WaitForSecondsRealtime(4f); ScreenCapture.CaptureScreenshot(Path.Combine(output,"04-innenstadt-tag.png")); yield return new WaitForSecondsRealtime(1f);
        var lighting=FindFirstObjectByType<NeonCityLighting>(); if(lighting==null) { Debug.LogError("PHASE2 VISUAL: lighting controller missing"); Application.Quit(1); yield break; }
        lighting.SetNight(true); Place(car,camera,new Vector3(250,.8f,200),Quaternion.identity); yield return new WaitForSecondsRealtime(4f);
        ScreenCapture.CaptureScreenshot(Path.Combine(output,"05-stadtstrasse-nacht.png")); yield return new WaitForSecondsRealtime(2f);
        // Restore the day image's car and camera positions. The workshop's
        // proximity-controlled night light then operates just as it does in play.
        follow.enabled = false;
        Place(car,camera,garageCarPosition,garageCarRotation);
        camera.transform.SetPositionAndRotation(garageCamera,
            Quaternion.LookRotation(new Vector3(-17f, 2.5f, 2f) - garageCamera));
        yield return new WaitForSecondsRealtime(4f);
        ScreenCapture.CaptureScreenshot(Path.Combine(output,"06-garage-nacht.png")); yield return new WaitForSecondsRealtime(2f);
        Debug.Log("PHASE2 VISUAL: six player screenshots complete; teleports used for framing: "+output); Application.Quit(0);
    }
    private static void Place(PrototypeCarController car,Camera camera,Vector3 position,Quaternion rotation)
    {
        var body=car.GetComponent<Rigidbody>(); body.position=position; body.rotation=rotation;
        camera.transform.SetPositionAndRotation(position+rotation*new Vector3(0,3,-7),rotation); Physics.SyncTransforms();
    }
}
