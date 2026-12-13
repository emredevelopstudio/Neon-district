#if UNITY_EDITOR
using System;
using System.IO;
using System.Text.RegularExpressions;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Batch WITH graphics, omit -quit. Actual pilot controllers keep simulating;
// the player camera is moved for framing only. This is not a GPU/FPS or drive test.
[InitializeOnLoad]
public static class CityVisualValidation
{
    private const string Running="LivingCity.VisualValidation.Running",Started="LivingCity.VisualValidation.Started";
    static CityVisualValidation(){EditorApplication.playModeStateChanged+=State;EditorApplication.update+=Watch;}
    public static void Run()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Batch mode required for isolated visual validation.");
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)throw new InvalidOperationException("Graphics device required; omit -nographics.");
        for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Refusing to discard a dirty scene.");
        if(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false))throw new InvalidOperationException("Another isolated validation is active.");
        foreach(string path in Directory.GetFiles("Assets","*.cs",SearchOption.AllDirectories))
        {
            string name=path.Replace('\\','/');if(name.Contains("/Editor/")||name.EndsWith("/NeonEditorTestPlayerPrefs.cs"))continue;
            string source=File.ReadAllText(path);if(!Regex.IsMatch(source,@"\bPlayerPrefs\s*\."))continue;
            if(source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;")&&!source.Contains("UnityEngine.PlayerPrefs"))continue;
            throw new InvalidOperationException("Unisolated PlayerPrefs access in "+path);
        }
        NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
        try
        {
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);
            SessionState.SetBool(Running,true);SessionState.SetFloat(Started,(float)EditorApplication.timeSinceStartup);
            EditorApplication.isPlaying=true;
        }
        catch{Cleanup();throw;}
    }
    private static void Watch()
    {
        if(SessionState.GetBool(Running,false)&&EditorApplication.timeSinceStartup-SessionState.GetFloat(Started,0)>200f)
            Finish(false,"200s wall watchdog expired.");
    }
    private static void State(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Running,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("Living City actual render QA").AddComponent<CityVisualProbe>();
        else if(state==PlayModeStateChange.EnteredEditMode)Finish(false,"Play mode ended before both previews were completed.");
    }
    public static void Finish(bool pass,string detail)
    {
        string result="LIVING CITY VISUAL "+(pass?"PASS: ":"FAIL: ")+detail+"; actual OpenWorld streamed Play mode; framing preview, not a drive/FPS benchmark";
        if(pass)Debug.Log(result);else Debug.LogError(result);
        Cleanup();EditorApplication.Exit(pass?0:1);
    }
    private static void Cleanup()
    {
        SessionState.SetBool(Running,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);
        NeonEditorTestPlayerPrefs.ClearMemory();Time.timeScale=1f;
    }
}

public sealed class CityVisualProbe:MonoBehaviour
{
    private CitySimulation simulation;private Camera view;private bool initialized,populated,first,second,finished;
    private float started;private string output,intersectionPath,pedestrianPath;
    private void Update()
    {
        if(finished)return;
        try
        {
            if(!initialized){Initialize();if(finished)return;}
            if(!simulation.Ready)return;
            if(!populated)
            {
                simulation.Populate(false);populated=true;started=Time.time;
                if(simulation.Vehicles.Count<4||simulation.Pedestrians.Count<2){End(false,"Pilot population incomplete.");return;}
                ValidatePresentation();
                Debug.Log("LIVING CITY VISUAL START: actual pilot populated with "+simulation.Vehicles.Count+" vehicles and "+simulation.Pedestrians.Count+" pedestrians; timeScale=2.");
            }
            float elapsed=Time.time-started;
            if(elapsed>=15f&&!first)
            {
                Frame(new Vector3(27f,11f,72f),new Vector3(0f,1.3f,100f),58f);
                ValidatePresentation();Capture(intersectionPath);first=true;
                Debug.Log("LIVING CITY VISUAL FRAME: "+intersectionPath+"; t="+elapsed.ToString("F1")+" phase="+simulation.Intersection.PhaseName);
            }
            if(elapsed>=52f&&!second)
            {
                var person=simulation.Pedestrians[0];Vector3 subject=person.transform.position+Vector3.up*.85f;
                Frame(subject+new Vector3(5.5f,3.5f,-7.5f),subject+Vector3.up*.05f,47f);
                ValidatePresentation();Capture(pedestrianPath);second=true;
                Debug.Log("LIVING CITY VISUAL FRAME: "+pedestrianPath+"; t="+elapsed.ToString("F1")+" pedestrian="+person.State+" phase="+simulation.Intersection.PhaseName);
            }
            if(first&&second)
            {
                if(!File.Exists(intersectionPath)||!File.Exists(pedestrianPath))throw new IOException("Preview files disappeared after capture.");
                End(true,"two 1280x720 PNGs written: "+intersectionPath+" and "+pedestrianPath+"; all four supplied models have four animated wheel groups; eight signal heads bound to shared controller");
            }
        }
        catch(Exception error){End(false,error.ToString());}
    }
    private void Initialize()
    {
        initialized=true;view=Camera.main;var car=FindAnyObjectByType<PrototypeCarController>();var streamer=FindAnyObjectByType<NeonWorldStreamer>();
        if(view==null||car==null||streamer==null||!streamer.enabled)throw new InvalidOperationException("Original camera, player or procedural streamer missing.");
        // Hold only the player used as streaming anchor, leaving NPC controllers untouched.
        car.enabled=false;var body=car.GetComponent<Rigidbody>();if(body==null)throw new InvalidOperationException("Player rigidbody missing.");
        body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;body.isKinematic=true;
        foreach(var follow in FindObjectsByType<PrototypeFollowCamera>(FindObjectsSortMode.None))follow.enabled=false;
        var lighting=FindAnyObjectByType<NeonCityLighting>();if(lighting!=null)lighting.SetNight(false);
        simulation=FindAnyObjectByType<CitySimulation>();if(simulation==null)simulation=new GameObject("Living City visual pilot").AddComponent<CitySimulation>();simulation.AutomaticPopulation=false;simulation.DebugOverlay=false;
        output=Path.GetFullPath("Projektmaterial/Vorschauen");Directory.CreateDirectory(output);
        string stamp=DateTime.Now.ToString("yyyyMMdd-HHmmss");
        intersectionPath=Path.Combine(output,"LivingCity-"+stamp+"-01-Kreuzung.png");pedestrianPath=Path.Combine(output,"LivingCity-"+stamp+"-02-Fussgaenger.png");
        if(File.Exists(intersectionPath)||File.Exists(pedestrianPath))throw new IOException("Refusing to overwrite an existing preview.");
        Time.timeScale=2f;Frame(new Vector3(27,11,72),new Vector3(0,1.3f,100),58f);
    }
    private void ValidatePresentation()
    {
        var signals=simulation.GetComponent<CitySignalPresentation>();if(signals==null||signals.HeadCount!=8)throw new InvalidOperationException("Expected eight shared-controller signal heads.");
        foreach(var vehicle in simulation.Vehicles)
        {
            var model=vehicle.GetComponentInChildren<CityVehiclePresentation>();
            if(model==null||!model.ModelAvailable||model.AnimatedWheelCount!=4)
                throw new InvalidOperationException("Supplied NPC model/four-wheel presentation missing: "+vehicle.name+" wheels="+(model==null?-1:model.AnimatedWheelCount));
        }
    }
    private void Frame(Vector3 position,Vector3 target,float fieldOfView)
    {
        view.orthographic=false;view.fieldOfView=fieldOfView;view.farClipPlane=1500f;view.nearClipPlane=.1f;
        view.transform.SetPositionAndRotation(position,Quaternion.LookRotation(target-position,Vector3.up));
    }
    private void Capture(string path)
    {
        RenderTexture oldTarget=view.targetTexture,oldActive=RenderTexture.active;
        var texture=new RenderTexture(1280,720,24,RenderTextureFormat.ARGB32);var picture=new Texture2D(1280,720,TextureFormat.RGB24,false);
        try
        {
            view.targetTexture=texture;view.Render();RenderTexture.active=texture;picture.ReadPixels(new Rect(0,0,1280,720),0,0);picture.Apply();
            int low=255,high=0;for(int y=24;y<720;y+=48)for(int x=24;x<1280;x+=48){Color32 color=picture.GetPixel(x,y);int brightness=(color.r+color.g+color.b)/3;low=Math.Min(low,brightness);high=Math.Max(high,brightness);}
            if(high-low<8)throw new InvalidOperationException("Rendered preview has insufficient brightness variation.");
            File.WriteAllBytes(path,picture.EncodeToPNG());if(!File.Exists(path)||new FileInfo(path).Length<2048)throw new IOException("PNG missing or too small: "+path);
        }
        finally{view.targetTexture=oldTarget;RenderTexture.active=oldActive;texture.Release();Destroy(texture);Destroy(picture);}
    }
    private void End(bool pass,string detail){if(finished)return;finished=true;CityVisualValidation.Finish(pass,detail);}
}
#endif
