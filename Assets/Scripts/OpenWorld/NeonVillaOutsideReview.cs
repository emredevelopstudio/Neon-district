using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicit Windows diagnostic: real production scene and ordinary renderer.
// No save access; camera poses are controlled for repeatable evidence.
public sealed class NeonVillaOutsideReview:MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {if(!Application.isEditor && SceneManager.GetActiveScene().path=="Assets/OpenWorld/NeonDistrictOpenWorld.unity" && Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-villa-outside-review")>=0)new GameObject("Villa outside review").AddComponent<NeonVillaOutsideReview>();}
    IEnumerator Start()
    {
        Application.runInBackground=true;var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"-neon-villa-outside-output");
        if(index<0||index+1>=args.Length||!NeonSaveSystem.IsDiagnosticRun){Debug.LogError("OUTSIDE REVIEW FAIL: diagnostic output/isolation");Application.Quit(1);yield break;}
        var path=Path.GetFullPath(args[index+1]);Directory.CreateDirectory(path);
        for(int i=0;i<40;i++)yield return null;Screen.SetResolution(1280,720,false);yield return null;
        var first=FindFirstObjectByType<VillaInteriorEnvironment>();var second=FindFirstObjectByType<NeonMeditationVilla>();
        if(first==null||second==null){Debug.LogError("OUTSIDE REVIEW FAIL: villas missing");Application.Quit(1);yield break;}
        foreach(var root in new[]{first.transform,second.transform})
        {
            var details=root.Find("FirstVillaCompletion/Exterior architectural details")??root.Find("SecondVillaCompletion/Exterior architectural details");
            if(details==null || details.GetComponentsInChildren<Collider>(true).Length!=0){Debug.LogError("OUTSIDE REVIEW FAIL: missing details or unexpected collider");Application.Quit(1);yield break;}
        }
        var source=Camera.main;var review=new GameObject("Outside review camera").AddComponent<Camera>();review.CopyFrom(source);source.enabled=false;source.tag="Untagged";review.tag="MainCamera";review.enabled=true;review.fieldOfView=65;
        // Walk-height positions and one overview each. No claim of physical
        // navigation: the camera is positioned directly at measured locations.
        Vector3[] from={new Vector3(0,2,-27),new Vector3(-24,2,0),new Vector3(-21,8,30),new Vector3(0,8,51),new Vector3(21,8,30),new Vector3(24,2,0),new Vector3(25,16,-28)};
        Vector3[] to={new Vector3(0,3,-14),new Vector3(-16,3,0),new Vector3(-12,10,27),new Vector3(0,10,42),new Vector3(12,10,27),new Vector3(16,3,0),new Vector3(0,5,8)};
        string[] names={"01-Strasse","02-Garage-links","03-Wohnhaus-links","04-Rueckseite","05-Wohnhaus-rechts","06-Garage-rechts","07-Uebersicht"};
        for(int house=0;house<2;house++)for(int i=0;i<from.Length;i++)
        {
            Vector3 a=house==0?VillaInteriorEnvironment.LocalToWorld(from[i]):NeonMeditationVilla.Point(from[i]);
            Vector3 b=house==0?VillaInteriorEnvironment.LocalToWorld(to[i]):NeonMeditationVilla.Point(to[i]);
            review.transform.SetPositionAndRotation(a,Quaternion.LookRotation(b-a));
            yield return new WaitForSecondsRealtime(1.5f);yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(path,(house==0?"Villa1-":"Villa2-")+names[i]+".png"));yield return new WaitForSecondsRealtime(.2f);
        }
        Debug.Log("VILLA OUTSIDE REVIEW PASS: both houses, seven actual rendered viewpoints each; new exterior has no colliders. Camera positions set directly; no manual walking, hearing or save modification.");Application.Quit(0);
    }
}
