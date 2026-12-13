#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonMeditationPreview
{
    private const string Flag="NeonMeditationPreview.Running";
    static NeonMeditationPreview(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run()
    {
        try{NeonPhase5AIsolatedPrefs.Begin(Flag);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}
        catch(Exception e){Debug.LogError("MEDITATION PREVIEW NOT STARTED: "+e);if(SessionState.GetBool(Flag,false))NeonPhase5AIsolatedPrefs.End(Flag);if(Application.isBatchMode)EditorApplication.Exit(1);}
    }
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Flag,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("TEMP meditation capture").AddComponent<NeonMeditationPreviewRunner>();
        else if(state==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool success){NeonPhase5AIsolatedPrefs.Complete(Flag,success);}
}
public sealed class NeonMeditationPreviewRunner:MonoBehaviour
{
    private IEnumerator Start()
    {
        for(int i=0;i<8;i++)yield return null;
        var car=FindFirstObjectByType<PrototypeCarController>();
        var transition=car!=null?car.GetComponent<VillaGarageTransition>():null;
        if(transition==null || !transition.EnterMeditation()){Debug.LogError("MEDITATION PREVIEW FAIL: entry unavailable");NeonMeditationPreview.Finish(false);yield break;}
        for(int i=0;i<12;i++)yield return null;
        try
        {
            string folder=Path.GetFullPath("Projektmaterial/Meditation-Vorschau");Directory.CreateDirectory(folder);
            Capture(folder,"01-garage.png",new Vector3(0,3.0f,11.5f),new Vector3(0,1.1f,-3f),75f);
            Capture(folder,"02-aquarium.png",new Vector3(0,2f,4f),new Vector3(0,5.2f,14f),70f);
            Capture(folder,"03-wohnraum.png",new Vector3(1f,7.3f,31f),new Vector3(8f,7.8f,22f),75f);
            Capture(folder,"06-wohngruppe.png",new Vector3(7.8f,7.3f,26f),new Vector3(-5f,6.5f,29f),75f);
            CaptureWorld(folder,"07-sa-cala-wohnraum.png",VillaInteriorEnvironment.LocalToWorld(new Vector3(7f,VillaInteriorEnvironment.HouseElevation+1.6f,30f)),VillaInteriorEnvironment.LocalToWorld(new Vector3(-6f,VillaInteriorEnvironment.HouseElevation+1.4f,24f)),75f);
            Capture(folder,"04-aussen.png",new Vector3(0,8f,-35f),new Vector3(0,5f,3f),70f);
            Capture(folder,"05-plaetze.png",new Vector3(0,5.12f,0),new Vector3(0,0,0),100f);
            Debug.Log("MEDITATION PREVIEW PASS: real Play Mode scene, isolated owned vehicles; editor diagnostic cameras saved to "+folder);
            NeonMeditationPreview.Finish(true);
        }
        catch(Exception e){Debug.LogError("MEDITATION PREVIEW FAIL: "+e);NeonMeditationPreview.Finish(false);}
    }
    private static void Capture(string folder,string name,Vector3 local,Vector3 target,float fov)
    {
        CaptureWorld(folder,name,NeonMeditationVilla.Point(local),NeonMeditationVilla.Point(target),fov);
    }
    private static void CaptureWorld(string folder,string name,Vector3 position,Vector3 target,float fov)
    {
        var owner=new GameObject("TEMP villa diagnostic camera");var camera=owner.AddComponent<Camera>();
        camera.enabled=false;camera.fieldOfView=fov;camera.nearClipPlane=.05f;camera.farClipPlane=1000f;
        Vector3 look=target-position;
        Vector3 up = Mathf.Abs(Vector3.Dot(look.normalized, Vector3.up)) > .99f ? NeonMeditationVilla.Rotation*Vector3.forward : Vector3.up;
        camera.transform.SetPositionAndRotation(position,Quaternion.LookRotation(look,up));
        var rt=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32);camera.targetTexture=rt;
        var before=RenderTexture.active;camera.Render();RenderTexture.active=rt;
        var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();
        File.WriteAllBytes(Path.Combine(folder,name),image.EncodeToPNG());RenderTexture.active=before;camera.targetTexture=null;
        Destroy(image);rt.Release();Destroy(rt);Destroy(owner);
    }
}
#endif
