#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Run with graphics, -executeMethod NeonCity50IntegrationValidation.Run,
// -neon-skip-menu -neon-city50-integration-validation and WITHOUT -quit.
// Normal scene startup only. No scene save, asset writes, build or world rebuild.
[InitializeOnLoad]
public static class NeonCity50IntegrationValidation
{
    const string Prefix="NeonCity50Integration.", Running=Prefix+"Running", Ending=Prefix+"Ending";
    const string Started=Prefix+"Started", EndStarted=Prefix+"EndStarted", Saved=Prefix+"EditorState";
    const string Result=Prefix+"Result", Error=Prefix+"Error", Output=Prefix+"Output";
    public const string OutputRelative="Projektmaterial/Vorschauen/City50-Integration-20261102";
    [Serializable] public class SceneRecord { public string path; public bool loaded,active; }
    [Serializable] public class EditorState
    {
        public SceneRecord[] scenes; public bool emptyScene,runInBackground,audioPause,cursorVisible;
        public int quality,vsync,targetFps,cursorLock; public float timeScale;
        public string pipeline;
    }
    [Serializable] public class Report
    {
        public bool pass,editorPlaymodeOnly=true,isolatedPrefs,sceneRestored,probeReady,rendererUnchanged;
        public string detail,startedUtc,finishedUtc,pipeline,graphicsApi,shader;
        public int architectureSites,architectureRenderers,realmRenderers,realmColliders,loadedChunks,city50Materials;
        public int width=1920,height=1080;
        public string[] screenshots=new string[0];
        public double elapsedSeconds,probeCaptureMs;
        public string limitation="Editor camera smoke test; no Windows-player, driving, streaming round-trip or FPS claim.";
    }
    static NeonCity50IntegrationValidation()
    {
        EditorApplication.playModeStateChanged+=State;
        EditorApplication.update+=Watch;
        Application.logMessageReceived+=ObserveLog;
    }
    public static void Run()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Batch mode required for this isolated validation");
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Playmode already active or changing");
        if(SessionState.GetBool(Running,false)||SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false))
            throw new InvalidOperationException("Another isolated validation is active");
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)throw new InvalidOperationException("Graphics required; omit -nographics");
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-quit")>=0)throw new InvalidOperationException("Omit -quit; callbacks exit after cleanup");
        if(!Application.dataPath.Replace('\\','/').EndsWith("/Unity-Umstieg/NeonDistrictUnity/Assets",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Original NeonDistrictUnity project required");
        for(int i=0;i<SceneManager.sceneCount;i++)
            if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Dirty scene would be discarded");
        VerifyPrefsAliases();
        var setup=EditorSceneManager.GetSceneManagerSetup();
        var state=new EditorState {scenes=new SceneRecord[setup.Length],quality=QualitySettings.GetQualityLevel(),
            vsync=QualitySettings.vSyncCount,targetFps=Application.targetFrameRate,runInBackground=Application.runInBackground,
            timeScale=Time.timeScale,audioPause=AudioListener.pause,cursorVisible=Cursor.visible,cursorLock=(int)Cursor.lockState,
            pipeline=PipelinePath()};
        for(int i=0;i<setup.Length;i++)
        {
            if(string.IsNullOrEmpty(setup[i].path))
            {
                if(setup.Length!=1)throw new InvalidOperationException("Cannot safely restore mixed untitled scenes");
                state.emptyScene=true;
            }
            state.scenes[i]=new SceneRecord {path=setup[i].path,loaded=setup[i].isLoaded,active=setup[i].isActive};
        }
        if(setup.Length==0)state.emptyScene=true;
        string output=Path.GetFullPath(OutputRelative);
        if(Directory.Exists(output)||File.Exists(output))throw new InvalidOperationException("Refusing existing output: "+output);
        Directory.CreateDirectory(output);
        SessionState.SetString(Output,output);SessionState.SetString(Saved,JsonUtility.ToJson(state));
        SessionState.SetString(Started,EditorApplication.timeSinceStartup.ToString("R",CultureInfo.InvariantCulture));
        SessionState.SetString(Error,"");SessionState.SetBool(Ending,false);
        SaveReport(new Report {startedUtc=DateTime.UtcNow.ToString("O"),pipeline=state.pipeline,
            graphicsApi=SystemInfo.graphicsDeviceType.ToString(),isolatedPrefs=true});
        // Arm BEFORE OpenScene/Awake, and keep armed through all Playmode OnDestroy callbacks.
        NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
        SessionState.SetBool(Running,true);
        try
        {
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);
            EditorApplication.isPlaying=true;
        }
        catch(Exception e){Finish(false,"Scene/playmode entry failed: "+e);}
    }
    static void VerifyPrefsAliases()
    {
        foreach(string path in Directory.GetFiles("Assets","*.cs",SearchOption.AllDirectories))
        {
            string normalized=path.Replace('\\','/');
            if(normalized.Contains("/Editor/")||normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs",StringComparison.Ordinal))continue;
            string source=File.ReadAllText(path);
            if(!Regex.IsMatch(source,@"\bPlayerPrefs\s*\."))continue;
            if(source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;")&&!source.Contains("UnityEngine.PlayerPrefs"))continue;
            throw new InvalidOperationException("Unisolated PlayerPrefs: "+normalized);
        }
    }
    public static string PipelinePath()=>GraphicsSettings.currentRenderPipeline==null?"none":AssetDatabase.GetAssetPath(GraphicsSettings.currentRenderPipeline);
    public static string ExpectedPipeline=>JsonUtility.FromJson<EditorState>(SessionState.GetString(Saved,"{} ")).pipeline;
    public static string OutputPath=>SessionState.GetString(Output,"");
    public static Report LoadReport()=>JsonUtility.FromJson<Report>(SessionState.GetString(Result,"{}"));
    public static void SaveReport(Report report)=>SessionState.SetString(Result,JsonUtility.ToJson(report));
    static double Stamp(string key)=>double.TryParse(SessionState.GetString(key,"0"),NumberStyles.Float,CultureInfo.InvariantCulture,out var value)?value:0;
    static void ObserveLog(string condition,string stack,LogType type)
    {
        if(!SessionState.GetBool(Running,false))return;
        if((type==LogType.Error||type==LogType.Exception||type==LogType.Assert)&&string.IsNullOrEmpty(SessionState.GetString(Error,"")))
            SessionState.SetString(Error,condition);
    }
    static void Watch()
    {
        if(!SessionState.GetBool(Running,false))return;
        if(SessionState.GetBool(Ending,false))
        {
            if(!EditorApplication.isPlayingOrWillChangePlaymode){CompleteExit();return;}
            if(EditorApplication.timeSinceStartup-Stamp(EndStarted)>12)
            {
                // Never release isolation while runtime destruction may still be pending.
                var r=LoadReport();r.pass=false;r.detail+="; playmode exit timeout; isolation retained until editor termination";SaveReport(r);
                WriteReport(false);Debug.LogError("CITY50 INTEGRATION FAIL: "+r.detail);
                SessionState.SetBool(Running,false);
                if(Application.isBatchMode)EditorApplication.Exit(1);
            }
            return;
        }
        string error=SessionState.GetString(Error,"");
        if(!string.IsNullOrEmpty(error)){Finish(false,"Runtime/editor error: "+error);return;}
        if(EditorApplication.timeSinceStartup-Stamp(Started)>90)Finish(false,"90 second startup/probe/capture timeout");
    }
    static void State(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Running,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode&&!SessionState.GetBool(Ending,false))
        {
            try{new GameObject("TEMP City50 integration camera validation").AddComponent<NeonCity50IntegrationRunner>();}
            catch(Exception e){Finish(false,"Runner creation: "+e);}
        }
        else if(state==PlayModeStateChange.ExitingPlayMode&&!SessionState.GetBool(Ending,false))
            Finish(false,"Playmode stopped before validation completed");
        else if(state==PlayModeStateChange.EnteredEditMode)CompleteExit();
    }
    public static void Finish(bool pass,string detail)
    {
        if(!SessionState.GetBool(Running,false)||SessionState.GetBool(Ending,false))return;
        var report=LoadReport();string runtimeError=SessionState.GetString(Error,"");
        report.pass=pass&&string.IsNullOrEmpty(runtimeError);report.detail=detail;
        if(!string.IsNullOrEmpty(runtimeError))report.detail+="; "+runtimeError;
        report.elapsedSeconds=EditorApplication.timeSinceStartup-Stamp(Started);SaveReport(report);
        SessionState.SetBool(Ending,true);SessionState.SetString(EndStarted,EditorApplication.timeSinceStartup.ToString("R",CultureInfo.InvariantCulture));
        if(EditorApplication.isPlayingOrWillChangePlaymode)EditorApplication.isPlaying=false;
        else CompleteExit();
    }
    static void CompleteExit()
    {
        if(!SessionState.GetBool(Running,false)||EditorApplication.isPlayingOrWillChangePlaymode)return;
        var report=LoadReport();
        string exitError=SessionState.GetString(Error,"");
        if(!string.IsNullOrEmpty(exitError))
        {
            report.pass=false;
            if(report.detail==null||!report.detail.Contains(exitError))report.detail+="; runtime/exit error: "+exitError;
        }
        try
        {
            var saved=JsonUtility.FromJson<EditorState>(SessionState.GetString(Saved,"{}"));
            if(saved.emptyScene)EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            else
            {
                var setup=new SceneSetup[saved.scenes.Length];
                for(int i=0;i<setup.Length;i++)setup[i]=new SceneSetup {path=saved.scenes[i].path,isLoaded=saved.scenes[i].loaded,isActive=saved.scenes[i].active};
                EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
            QualitySettings.SetQualityLevel(saved.quality,true);QualitySettings.vSyncCount=saved.vsync;
            Application.targetFrameRate=saved.targetFps;Application.runInBackground=saved.runInBackground;
            Time.timeScale=saved.timeScale;AudioListener.pause=saved.audioPause;
            Cursor.lockState=(CursorLockMode)saved.cursorLock;Cursor.visible=saved.cursorVisible;
            report.sceneRestored=true;
            if(PipelinePath()!=saved.pipeline)throw new InvalidOperationException("Original render pipeline changed");
        }
        catch(Exception e){report.pass=false;report.detail+="; editor restore failed: "+e.Message;}
        finally
        {
            // This is after EnteredEditMode and scene restoration, never before OnDestroy.
            NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);
            SessionState.SetBool(Running,false);SessionState.SetBool(Ending,false);
            report.finishedUtc=DateTime.UtcNow.ToString("O");SaveReport(report);
        }
        bool written=WriteReport(true);if(!written)report.pass=false;
        Debug.Log("CITY50 INTEGRATION "+(report.pass?"PASS: ":"FAIL: ")+report.detail+"; editor-only camera smoke; isolated preferences; "+OutputPath);
        if(Application.isBatchMode)EditorApplication.Exit(report.pass?0:1);
    }
    static bool WriteReport(bool normalExit)
    {
        try
        {
            var report=LoadReport();if(!normalExit)report.finishedUtc=DateTime.UtcNow.ToString("O");
            using(var file=new FileStream(Path.Combine(OutputPath,"validation.json"),FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=new StreamWriter(file))writer.Write(JsonUtility.ToJson(report,true));
            using(var file=new FileStream(Path.Combine(OutputPath,"validation.log"),FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=new StreamWriter(file))writer.WriteLine("CITY50 INTEGRATION "+(report.pass?"PASS":"FAIL")+": "+report.detail+"\n"+report.limitation);
            return true;
        }
        catch(Exception e){Debug.LogError("CITY50 INTEGRATION report write failed: "+e.Message);return false;}
    }
}

public sealed class NeonCity50IntegrationRunner:MonoBehaviour
{
    Camera view;PrototypeCarController car;Rigidbody body;NeonWorldStreamer streamer;
    NeonCityLighting lighting;Transform realm,city;NeonCity50IntegrationValidation.Report report;
    static readonly Vector3[] Positions={new Vector3(0,5.5f,78),new Vector3(39,1.65f,113),new Vector3(153,1.7f,109)};
    static readonly Vector3[] Targets={new Vector3(34,3,125),new Vector3(39,1.65f,119.1f),new Vector3(216,35,160)};
    static readonly string[] Names={"01-kreuzung.png","02-geschaeft.png","03-hochhaus.png"};
    static readonly string[] ArchitectureKeys={"BrickRed","BrickPale","StoneWarm","StoneCool","PlasterCream","PlasterSage","MetalDark","Bronze","GlassBlue","GlassSlate","GlassWarm","ShopGlass","Roof","Wood","SignDark"};
    IEnumerator Start()
    {
        // Catch coroutine exceptions without losing the editor cleanup state machine.
        IEnumerator routine=Execute();
        while(true)
        {
            bool more=false;object current=null;Exception error=null;
            try{more=routine.MoveNext();if(more)current=routine.Current;}catch(Exception e){error=e;}
            if(error!=null){NeonCity50IntegrationValidation.Finish(false,error.ToString());yield break;}
            if(!more)yield break;
            yield return current;
        }
    }
    IEnumerator Execute()
    {
        yield return null;yield return null;
        Require(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false),"Prefs isolation was lost");
        Require(NeonCity40.Enabled&&NeonCity50.Enabled,"City40/City50 runtime disabled");
        car=FindFirstObjectByType<PrototypeCarController>();view=Camera.main;streamer=FindFirstObjectByType<NeonWorldStreamer>();
        var follow=FindFirstObjectByType<PrototypeFollowCamera>();lighting=FindFirstObjectByType<NeonCityLighting>();
        body=car==null?null:car.GetComponent<Rigidbody>();
        Require(car!=null&&body!=null&&view!=null&&follow!=null&&lighting!=null&&streamer!=null&&streamer.enabled,"Original game components missing");
        Require(streamer.player==car.transform,"Streamer is not following the original car");
        // Disable menus before freezing: PauseMenu.OnDisable may resume its suspended car/camera.
        foreach(var item in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            string type=item.GetType().Name;
            if(type=="NeonPauseMenu"||type=="NeonGameSettings"||type=="PrototypeDrivingHUD"||type=="PrototypeTimeTrial"||
               type=="GarageVehicleUI"||type=="NeonWorldMap"||type=="GarageFirstPerson")item.enabled=false;
        }
        car.enabled=false;follow.enabled=false;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;body.isKinematic=true;
        body.position=new Vector3(0,.8f,76);body.rotation=Quaternion.identity;
        car.transform.SetPositionAndRotation(body.position,Quaternion.identity);Physics.SyncTransforms();
        Time.timeScale=1f;Application.runInBackground=true;AudioListener.pause=true;
        lighting.SetNight(false);lighting.enabled=false;
        Require(RenderSettings.sun!=null,"Daylight sun missing");RenderSettings.sun.transform.rotation=Quaternion.Euler(30,-35,0);
        view.orthographic=false;view.fieldOfView=60f;view.farClipPlane=1000f;
        Require(NeonCity50IntegrationValidation.PipelinePath()==NeonCity50IntegrationValidation.ExpectedPipeline,"Main render pipeline changed on startup");
        report=NeonCity50IntegrationValidation.LoadReport();
        while(true)
        {
            var chunk=streamer.transform.Find("Chunk 05-05");var west=streamer.transform.Find("Chunk 04-05");
            city=chunk==null?null:chunk.Find("City blocks 5,5");
            var found=GameObject.Find("City 4.0 public realm");realm=found==null?null:found.transform;
            if(chunk!=null&&west!=null&&city!=null&&realm!=null&&realm.IsChildOf(chunk)&&streamer.LoadedCount>=9&&CountSites()>=17&&NeonCity50.ProbeReady)break;
            yield return null;
        }
        yield return new WaitForSecondsRealtime(2f);
        Inspect();
        var shots=new List<string>();
        for(int i=0;i<Names.Length;i++)
        {
            view.transform.SetPositionAndRotation(Positions[i],Quaternion.LookRotation(Targets[i]-Positions[i],Vector3.up));
            yield return new WaitForSecondsRealtime(1f);
            Require(Vector3.Distance(view.transform.position,Positions[i])<.005f,"Game camera moved during framing");
            Require(Quaternion.Angle(view.transform.rotation,Quaternion.LookRotation(Targets[i]-Positions[i]))<.05f,"Camera rotation drift");
            Require(!lighting.IsNight&&Quaternion.Angle(RenderSettings.sun.transform.rotation,Quaternion.Euler(30,-35,0))<.05f,"Daylight drift");
            Capture(Path.Combine(NeonCity50IntegrationValidation.OutputPath,Names[i]));
            shots.Add(Names[i]);report.screenshots=shots.ToArray();NeonCity50IntegrationValidation.SaveReport(report);
        }
        Inspect();
        NeonCity50IntegrationValidation.Finish(true,"17 architecture sites, shared supported City50 materials, zero realm colliders, ready reflection probe and 3 real 1920x1080 main-camera PNGs; main render pipeline retained");
    }
    int CountSites()
    {
        if(city==null)return 0;int count=0;
        foreach(var t in city.GetComponentsInChildren<Transform>(true))
            if(IsSite(t.name))count++;
        return count;
    }
    static bool IsSite(string name)=>name.StartsWith("City 4.0 BrickArcade ",StringComparison.Ordinal)||name.StartsWith("City 4.0 BrickLoft ",StringComparison.Ordinal)||
        name.StartsWith("City 4.0 Townhouse ",StringComparison.Ordinal)||name.StartsWith("City 4.0 CurtainWall ",StringComparison.Ordinal);
    void Inspect()
    {
        Require(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false),"Prefs isolation lost");
        Require(body.isKinematic&&!car.enabled&&streamer.player==car.transform,"Original car freeze/streaming target changed");
        report.architectureSites=CountSites();Require(report.architectureSites==17,"Expected exactly 17 architecture sites");
        report.architectureRenderers=0;
        foreach(var r in city.GetComponentsInChildren<MeshRenderer>(true))
            if(r.name.StartsWith("City40 ",StringComparison.Ordinal))report.architectureRenderers++;
        Require(report.architectureRenderers>=17,"Architecture batches missing");
        report.realmRenderers=realm.GetComponentsInChildren<Renderer>(true).Length;
        report.realmColliders=realm.GetComponentsInChildren<Collider>(true).Length;
        Require(report.realmRenderers>0&&report.realmColliders==0,"Realm missing visuals or contains a new collider");
        foreach(var t in city.GetComponentsInChildren<Transform>(true))
            if(IsSite(t.name))Require(t.GetComponentsInChildren<Collider>(true).Length==0,"New architecture contains colliders");
        var shared=new HashSet<Material>();
        foreach(var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            bool owned=false;for(var t=r.transform;t!=null;t=t.parent)
                if(t.name.StartsWith("City40",StringComparison.Ordinal)||t.name.StartsWith("City 4.0",StringComparison.Ordinal)||t.name.StartsWith("City50",StringComparison.Ordinal)){owned=true;break;}
            if(!owned)continue;
            foreach(var material in r.sharedMaterials)
            {
                Require(material!=null&&material.shader!=null,"Missing City50 renderer material/shader on "+r.name);
                Require(material.shader.isSupported&&material.shader.name!="Hidden/InternalErrorShader","Unsupported/error shader on "+r.name);
                if(AssetDatabase.GetAssetPath(material).StartsWith("Assets/Resources/NeonCity50/",StringComparison.Ordinal))shared.Add(material);
            }
        }
        foreach(string key in ArchitectureKeys)
        {
            var asset=Resources.Load<Material>("NeonCity50/"+key);
            Require(asset!=null&&NeonCity40.Material(key)==asset,"City50 material route/shared reference failed: "+key);
            Require(asset.shader!=null&&asset.shader.isSupported&&asset.shader.name!="Hidden/InternalErrorShader","Unsupported City50 asset shader: "+key);
            if(key.StartsWith("Glass",StringComparison.Ordinal)||key=="ShopGlass")
            {
                Require(asset.shader.name=="NeonDistrict/City50Interior","Interior shader fallback active: "+key);
                Require(shared.Contains(asset),"Expected shared window material is not used: "+key);
            }
        }
        Require(shared.Count>=15,"Too few shared City50 materials on generated renderers");
        report.city50Materials=shared.Count;report.shader="NeonDistrict/City50Interior";
        report.loadedChunks=streamer.LoadedCount;report.probeReady=NeonCity50.ProbeReady;report.probeCaptureMs=NeonCity50.ProbeCaptureMs;
        Require(report.probeReady,"Reflection probe no longer ready");
        report.rendererUnchanged=NeonCity50IntegrationValidation.PipelinePath()==NeonCity50IntegrationValidation.ExpectedPipeline;
        Require(report.rendererUnchanged,"Main render pipeline changed during capture");
        NeonCity50IntegrationValidation.SaveReport(report);
    }
    void Capture(string path)
    {
        Require(!File.Exists(path),"Refusing to overwrite PNG: "+path);
        RenderTexture oldTarget=view.targetTexture,oldActive=RenderTexture.active;
        float oldAspect=view.aspect;RenderTexture rt=null;Texture2D image=null;
        try
        {
            rt=new RenderTexture(1920,1080,24,RenderTextureFormat.ARGB32);Require(rt.Create(),"RenderTexture creation failed");
            image=new Texture2D(1920,1080,TextureFormat.RGB24,false);
            view.aspect=1920f/1080f;view.targetTexture=rt;view.Render();RenderTexture.active=rt;
            image.ReadPixels(new Rect(0,0,1920,1080),0,0);image.Apply();
            int lo=255,hi=0;for(int y=30;y<1080;y+=60)for(int x=30;x<1920;x+=60)
            {Color32 c=image.GetPixel(x,y);int value=(c.r+c.g+c.b)/3;lo=Math.Min(lo,value);hi=Math.Max(hi,value);}
            Require(hi-lo>=12,"Rendered image is empty or nearly uniform");
            byte[] png=image.EncodeToPNG();Require(png!=null&&png.Length>4096,"Rendered PNG missing or too small");
            using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(png,0,png.Length);
            Debug.Log("CITY50 INTEGRATION IMAGE: "+Path.GetFileName(path)+"; actual main camera; 1920x1080; bytes="+png.Length);
        }
        finally
        {
            if(view!=null){view.targetTexture=oldTarget;view.aspect=oldAspect;}
            RenderTexture.active=oldActive;
            if(rt!=null){rt.Release();Destroy(rt);}if(image!=null)Destroy(image);
        }
    }
    static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
}
#endif
