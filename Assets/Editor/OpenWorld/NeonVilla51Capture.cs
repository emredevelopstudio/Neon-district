#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonVilla51Capture
{
    private const string Flag="NeonVilla51Capture.Running";
    static NeonVilla51Capture(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run()
    {
        try { NeonPhase5AIsolatedPrefs.Begin(Flag);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true; }
        catch(Exception e){Debug.LogError("VILLA51 SETUP FAIL "+e);if(SessionState.GetBool(Flag,false))NeonPhase5AIsolatedPrefs.End(Flag);if(Application.isBatchMode)EditorApplication.Exit(1);}
    }
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Flag,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("TEMP villa 5.1 capture").AddComponent<NeonVilla51CaptureRunner>();
        else if(state==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool ok){NeonPhase5AIsolatedPrefs.Complete(Flag,ok);}
}
public sealed class NeonVilla51CaptureRunner : MonoBehaviour
{
    private Camera view;private GarageFirstPerson walker;private string folder;
    private static readonly string[] Ids={"bmw","c63_coupe","bmw_m4_f82","bmw_m4_g82","bugatti_chiron","lamborghini_svj"};
    private IEnumerator Start()
    {
        IEnumerator test=Run();
        while(true){bool next=false;Exception error=null;try{next=test.MoveNext();}catch(Exception e){error=e;}
            if(error!=null){Debug.LogError("VILLA51 CAPTURE FAIL: "+error);NeonVilla51Capture.Finish(false);yield break;}
            if(!next)yield break;yield return test.Current;}
    }
    private IEnumerator Run()
    {
        yield return null;yield return null;yield return new WaitForFixedUpdate();
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false)&&NeonSaveSystem.IsDiagnosticRun,"save isolation missing");
        var collection=FindFirstObjectByType<GarageVehicleCollection>();var transition=FindFirstObjectByType<VillaGarageTransition>();
        walker=FindFirstObjectByType<GarageFirstPerson>();var selection=FindFirstObjectByType<VillaVehicleSelection>();
        Check(collection!=null&&transition!=null&&walker!=null&&selection!=null,"garage controls missing");
        foreach(string id in Ids)Check(collection.TryAddOwnedVehicle(id),"resource missing "+id);
        Check(transition.EnterVilla()&&walker.IsOnFoot,"normal villa start failed");yield return null;yield return new WaitForFixedUpdate();yield return new WaitForSeconds(1f);
        Check(selection.ParkedCount==5,"six real owned test models not present, displays="+selection.ParkedCount);
        view=walker.PlayerTransform.GetComponentInChildren<Camera>(true);Check(view!=null&&view==Camera.main,"walking camera missing");
        var stop=typeof(GarageFirstPerson).GetMethod("SetLooking",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);if(stop!=null)stop.Invoke(walker,new object[]{false});
        var light=FindFirstObjectByType<NeonCityLighting>();if(light!=null)light.SetNight(false);
        bool before=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-villa51-before")>=0;
        folder=Path.Combine("Projektmaterial","Vorschauen","Villa51-"+(before?"Vorher":"Nachher")+"-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        Vector3 overview=VillaInteriorEnvironment.LocalToWorld(new Vector3(0f,.12f,12f));
        Check(walker.TryTransferFoot(overview,VillaInteriorEnvironment.WorldRotation*Quaternion.Euler(0,180,0)),"walking-camera overview blocked");
        Aim(VillaInteriorEnvironment.LocalToWorld(new Vector3(0f,1.15f,0f)));yield return null;Render(view,"01-garage-spielerblick.png");
        TopDown();
        for(int i=0;i<VillaInteriorEnvironment.ParkingPlaces.Length;i++)Debug.Log("VILLA51 POSE "+(i+1)+" "+VillaInteriorEnvironment.ParkingPlaces[i].ToString("F3")+" yaw="+VillaInteriorEnvironment.ParkingRotation(i).eulerAngles.y.ToString("F1"));
        Debug.Log("VILLA51 CAPTURE PASS: "+Path.GetFullPath(folder)+"; six temporary isolated ownership IDs, actual OpenWorld, walking camera plus separate roof-hidden diagnostic top view; no native keys or HUD.");
        NeonVilla51Capture.Finish(true);
    }
    private void Aim(Vector3 point)
    {
        Vector3 d=point-view.transform.position;walker.PlayerTransform.rotation=Quaternion.Euler(0,Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg,0);
        view.transform.localRotation=Quaternion.Euler(-Mathf.Atan2(d.y,new Vector2(d.x,d.z).magnitude)*Mathf.Rad2Deg,0,0);
    }
    private void TopDown()
    {
        var villa=FindFirstObjectByType<VillaInteriorEnvironment>();var hidden=new List<Renderer>();
        foreach(var r in villa.GetComponentsInChildren<Renderer>())if(r.enabled&&!r.forceRenderingOff&&(r.bounds.center.y>4.8f||r.name.Contains("arch branch"))){r.forceRenderingOff=true;hidden.Add(r);}
        var exterior=FindFirstObjectByType<NeonVillaExterior>();
        if(exterior!=null)foreach(var r in exterior.GetComponentsInChildren<Renderer>())
            if(r.enabled&&!r.forceRenderingOff&&r.bounds.center.y>4.8f){r.forceRenderingOff=true;hidden.Add(r);}
        var obj=new GameObject("TEMP top view camera");var cam=obj.AddComponent<Camera>();cam.CopyFrom(view);cam.enabled=false;cam.orthographic=true;cam.orthographicSize=17f;
        cam.transform.SetPositionAndRotation(VillaInteriorEnvironment.LocalToWorld(new Vector3(0,40,0)),Quaternion.LookRotation(Vector3.down,VillaInteriorEnvironment.WorldRotation*Vector3.forward));
        try{Render(cam,"02-draufsicht-diagnose.png");}finally{foreach(var r in hidden)if(r!=null)r.forceRenderingOff=false;Destroy(obj);}
    }
    private void Render(Camera cam,string file)
    {
        var target=new RenderTexture(1600,900,24);var old=cam.targetTexture;var active=RenderTexture.active;float aspect=cam.aspect;Texture2D image=null;
        try{cam.targetTexture=target;cam.aspect=16f/9f;cam.Render();RenderTexture.active=target;image=new Texture2D(1600,900,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1600,900),0,0);image.Apply();File.WriteAllBytes(Path.Combine(folder,file),image.EncodeToPNG());}
        finally{cam.targetTexture=old;cam.aspect=aspect;RenderTexture.active=active;if(image!=null)Destroy(image);target.Release();Destroy(target);}
    }
    private static void Check(bool ok,string detail){if(!ok)throw new InvalidOperationException(detail);}
}
#endif
