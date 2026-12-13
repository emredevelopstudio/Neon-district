#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonRidgePlayPreview
{
    private const string Flag="NeonRidgePlayPreview.Active";
    static NeonRidgePlayPreview(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run()
    {
        if(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false))throw new InvalidOperationException("isolated test already active");
        NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);SessionState.SetBool(Flag,true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Flag,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("Ridge preview runner").AddComponent<NeonRidgePlayPreviewRunner>();
        if(state==PlayModeStateChange.EnteredEditMode)Cleanup();
    }
    public static void Cleanup(){Time.timeScale=1;SessionState.SetBool(Flag,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);NeonEditorTestPlayerPrefs.ClearMemory();}
}
public sealed class NeonRidgePlayPreviewRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;Time.timeScale=1;
        var car=FindFirstObjectByType<PrototypeCarController>();var session=car!=null?car.GetComponent<NeonRidgeSession>():null;
        if(car!=null) { var body=car.GetComponent<Rigidbody>(); body.position=NeonRidgeEntrance.Center+Vector3.up*.8f;body.linearVelocity=Vector3.zero;Physics.SyncTransforms(); }
        if(session==null||!session.OpenEntrance()||!session.StartRace()) { Finish(false,"session start");yield break; }
        for(int i=0;i<30;i++)yield return null;
        var circuit=FindFirstObjectByType<NeonRidgeCircuit>();
        GameObject cameraObject=null;RenderTexture target=null;Texture2D texture=null;
        try
        {
            string directory=Path.GetFullPath(Path.Combine(Application.dataPath,"..","Projektmaterial","Vorschauen"));Directory.CreateDirectory(directory);
            string path=Path.Combine(directory,"NeonRidge-Playmode-Endstand.png");if(File.Exists(path))throw new IOException("Preview exists: "+path);
            cameraObject=new GameObject("Ridge play preview camera");var camera=cameraObject.AddComponent<Camera>();
            Vector3 p=circuit.Point(0), f=Vector3.ProjectOnPlane(circuit.Forward(0),Vector3.up).normalized, side=new Vector3(-f.z,0,f.x);
            camera.transform.position=p-f*75f-side*55f+Vector3.up*35f;camera.transform.LookAt(p+f*20f);camera.farClipPlane=1800;camera.fieldOfView=55;
            target=new RenderTexture(1280,720,24,RenderTextureFormat.ARGB32);camera.targetTexture=target;camera.Render();RenderTexture.active=target;
            texture=new Texture2D(1280,720,TextureFormat.RGB24,false);texture.ReadPixels(new Rect(0,0,1280,720),0,0);texture.Apply();File.WriteAllBytes(path,texture.EncodeToPNG());
            camera.targetTexture=null;Debug.Log("NEON RIDGE PLAY PREVIEW CREATED "+path);
        }
        catch(Exception e){Debug.LogError("NEON RIDGE PLAY PREVIEW FAIL "+e);if(cameraObject!=null)Destroy(cameraObject);RenderTexture.active=null;if(target!=null)Destroy(target);if(texture!=null)Destroy(texture);Finish(false,"render");yield break;}
        if(cameraObject!=null)Destroy(cameraObject);RenderTexture.active=null;if(target!=null)Destroy(target);if(texture!=null)Destroy(texture);Finish(true,"rendered");
    }
    private static void Finish(bool pass,string reason){NeonRidgePlayPreview.Cleanup();Debug.Log("NEON RIDGE PLAY PREVIEW "+(pass?"PASS ":"FAIL ")+reason);EditorApplication.Exit(pass?0:1);}
}
#endif
