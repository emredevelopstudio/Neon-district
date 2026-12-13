#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Real streamed scene and camera, batch WITH graphics and WITHOUT -quit.
// Player placement is for framing only; screenshots are not vehicle tests.
[InitializeOnLoad]
public static class NeonPhase5A3PhotoValidation
{
    private const string Running="NeonPhase5A3Photo.Running",Started="NeonPhase5A3Photo.Started",Refined="NeonPhase5A3Photo.Refined",FinalMountain="NeonPhase5A3Photo.FinalMountain",FinalHighway="NeonPhase5A3Photo.FinalHighway";
    static NeonPhase5A3PhotoValidation(){EditorApplication.playModeStateChanged+=State;EditorApplication.update+=Watch;}
    public static bool RefinedMode=>SessionState.GetBool(Refined,false);
    public static bool FinalMountainMode=>SessionState.GetBool(FinalMountain,false);
    public static bool FinalHighwayMode=>SessionState.GetBool(FinalHighway,false);
    public static void RunFinalHighway(){SessionState.SetBool(FinalHighway,true);try{Run();}catch{Cleanup();throw;}}
    public static void RunFinalMountain(){SessionState.SetBool(FinalMountain,true);try{Run();}catch{Cleanup();throw;}}
    public static void RunRefined(){SessionState.SetBool(Refined,true);try{Run();}catch{Cleanup();throw;}}
    public static void Run()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Batch mode required");
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)throw new InvalidOperationException("Graphics device required; do not use -nographics");
        for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Dirty scene would be discarded");
        if(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false))throw new InvalidOperationException("Other isolated validation active");
        foreach(string path in Directory.GetFiles("Assets","*.cs",SearchOption.AllDirectories))
        {
            string n=path.Replace('\\','/');if(n.Contains("/Editor/")||n.EndsWith("/NeonEditorTestPlayerPrefs.cs"))continue;
            string source=File.ReadAllText(path);if(!Regex.IsMatch(source,@"\bPlayerPrefs\s*\."))continue;
            if(source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;")&&!source.Contains("UnityEngine.PlayerPrefs"))continue;
            throw new InvalidOperationException("Unisolated PlayerPrefs in "+path);
        }
        NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
        try{EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);SessionState.SetBool(Running,true);SessionState.SetFloat(Started,(float)EditorApplication.timeSinceStartup);EditorApplication.isPlaying=true;}
        catch{Cleanup();throw;}
    }
    private static void Watch(){if(SessionState.GetBool(Running,false)&&!EditorApplication.isPlaying&&EditorApplication.timeSinceStartup-SessionState.GetFloat(Started,0f)>120f)Finish(false,"playmode entry timeout");}
    private static void State(PlayModeStateChange s){if(!SessionState.GetBool(Running,false))return;if(s==PlayModeStateChange.EnteredPlayMode)new GameObject("TEMP Phase5A3 photos").AddComponent<NeonPhase5A3PhotoRunner>();else if(s==PlayModeStateChange.EnteredEditMode)Cleanup();}
    public static void Finish(bool pass,string detail){Debug.Log("PHASE5A3 PHOTO "+(pass?"PASS: ":"FAIL: ")+detail+"; actual streamed Playmode camera; frozen/teleported car for framing, not a Windows player or drive test");Cleanup();EditorApplication.Exit(pass?0:1);}
    private static void Cleanup(){SessionState.SetBool(Running,false);SessionState.SetBool(Refined,false);SessionState.SetBool(FinalMountain,false);SessionState.SetBool(FinalHighway,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);NeonEditorTestPlayerPrefs.ClearMemory();}
}
public sealed class NeonPhase5A3PhotoRunner:MonoBehaviour
{
    private struct Shot{public string Name,Collider;public Vector3 Subject,Camera,LookAt;public bool Overview;}
    private Camera view;private PrototypeFollowCamera follow;private PrototypeCarController car;private NeonWorldStreamer streamer;private Rigidbody body;private string output;private bool failed;
    private static float Smooth(float t){t=Mathf.Clamp01(t);return t*t*(3f-2f*t);}
    private static Vector3 RampPoint(float x)
    {
        float t=(x+1993f)/393f,away=1f-Smooth(t/.6f),width=7f*Smooth((1f-t)*4f);
        return new Vector3(x,NeonOpenWorldRoads.RoadHeight,NeonPhase5A3Highway.CenterZ(x)-NeonPhase5A3Highway.Edge-160f*away-width*.5f);
    }
    private static Vector3 ResidentialNode(string id)
    {foreach(var n in NeonPhase5A3ResidentialRoads.Network.Nodes)if(n.Id==id)return n.Position;throw new InvalidOperationException("Residential node missing: "+id);}
    private static bool RoadAt(Vector3 p,string prefix)
    {foreach(var h in Physics.RaycastAll(p+Vector3.up*10f,Vector3.down,20f))if(h.collider!=null&&h.collider.name.StartsWith(prefix,StringComparison.Ordinal)&&Mathf.Abs(h.point.y-p.y)<.25f)return true;return false;}
    private IEnumerator Start()
    {
        yield return null;car=FindFirstObjectByType<PrototypeCarController>();streamer=FindFirstObjectByType<NeonWorldStreamer>();body=car==null?null:car.GetComponent<Rigidbody>();follow=FindFirstObjectByType<PrototypeFollowCamera>();view=Camera.main;
        if(car==null||body==null||streamer==null||!streamer.enabled||streamer.player!=car.transform||follow==null||view==null){End(false,"original car, streamer or game camera missing");yield break;}
        output=Path.GetFullPath("Projektmaterial/Vorschauen");Directory.CreateDirectory(output);
        foreach(string n in NeonPhase5A3PhotoValidation.FinalHighwayMode ? new[]{"Phase5A3-01c-Autobahn.png","Phase5A3-02b-Auffahrt.png"} : NeonPhase5A3PhotoValidation.FinalMountainMode ? new[]{"Phase5A3-03c-Bergstrasse.png","Phase5A3-04c-Serpentinen.png"} : NeonPhase5A3PhotoValidation.RefinedMode ? new[]{"Phase5A3-01b-Autobahn.png","Phase5A3-03b-Bergstrasse.png","Phase5A3-04b-Serpentinen.png"} : new[]{"Phase5A3-01-Autobahn.png","Phase5A3-02-Auffahrt.png","Phase5A3-03-Bergstrasse.png","Phase5A3-04-Serpentinen.png","Phase5A3-05-Wohngebiet-Kreuzung.png","Phase5A3-06-Weltuebersicht-geladene-Chunks.png"})
            if(File.Exists(Path.Combine(output,n))){End(false,"refusing overwrite: "+n);yield break;}
        var lighting=FindFirstObjectByType<NeonCityLighting>();if(lighting!=null)lighting.SetNight(false);
        car.enabled=false;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;body.isKinematic=true;follow.enabled=false;
        Vector3 highway=NeonPhase5A3Highway.LanePoint(-500f,-1,1),ramp=RampPoint(-1820f);
        var mountains=NeonPhase5A3MountainRoad.GetLane(true);Vector3 mountain=mountains[mountains.Length/3],serp=mountains[mountains.Length/2];
        Vector3 junction=ResidentialNode("p5a3:res:a");
        var shots=new[]{
            new Shot{Name="Phase5A3-01-Autobahn.png",Subject=highway,Camera=highway+new Vector3(-85,35,-55),LookAt=highway+new Vector3(30,0,0),Collider="Motorway carriageways"},
            new Shot{Name="Phase5A3-02-Auffahrt.png",Subject=ramp,Camera=ramp+new Vector3(-85,52,-80),LookAt=ramp+new Vector3(60,0,40),Collider="Motorway carriageways"},
            new Shot{Name="Phase5A3-03-Bergstrasse.png",Subject=mountain,Camera=mountain+new Vector3(-60,35,-60),LookAt=mountain+new Vector3(40,0,25),Collider="Mountain roadway"},
            new Shot{Name="Phase5A3-04-Serpentinen.png",Subject=serp,Camera=new Vector3(3500,550,3000),LookAt=new Vector3(3500,50,3440),Collider="Mountain roadway"},
            new Shot{Name="Phase5A3-05-Wohngebiet-Kreuzung.png",Subject=junction,Camera=junction+new Vector3(-55,45,-55),LookAt=junction,Collider="Phase 5A road surface"},
            new Shot{Name="Phase5A3-06-Weltuebersicht-geladene-Chunks.png",Subject=highway,Camera=new Vector3(-500,3200,-700),LookAt=new Vector3(-500,0,2200),Collider="Motorway carriageways",Overview=true}
        };
        if(NeonPhase5A3PhotoValidation.RefinedMode)
        {
            shots=new[]{
                new Shot{Name="Phase5A3-01b-Autobahn.png",Subject=highway,Camera=new Vector3(-540f,28f,NeonPhase5A3Highway.CenterZ(-540f)-25f),LookAt=new Vector3(-300f,NeonPhase5A3Highway.HighwayY(-300f),NeonPhase5A3Highway.CenterZ(-300f)),Collider="Motorway carriageways"},
                new Shot{Name="Phase5A3-03b-Bergstrasse.png",Subject=mountain,Camera=mountain+new Vector3(-60,35,-60),LookAt=mountain+new Vector3(40,0,25),Collider="Mountain roadway"},
                new Shot{Name="Phase5A3-04b-Serpentinen.png",Subject=serp,Camera=new Vector3(3500,550,3000),LookAt=new Vector3(3500,50,3440),Collider="Mountain roadway"}
            };
        }
        if(NeonPhase5A3PhotoValidation.FinalMountainMode)
        {
            shots=new[]{
                new Shot{Name="Phase5A3-03c-Bergstrasse.png",Subject=mountain,Camera=mountain+new Vector3(-60,35,-60),LookAt=mountain+new Vector3(40,0,25),Collider="Mountain roadway"},
                new Shot{Name="Phase5A3-04c-Serpentinen.png",Subject=serp,Camera=new Vector3(3500,550,3000),LookAt=new Vector3(3500,50,3440),Collider="Mountain roadway"}
            };
        }
        if(NeonPhase5A3PhotoValidation.FinalHighwayMode)
        {
            shots=new[]{
                new Shot{Name="Phase5A3-01c-Autobahn.png",Subject=highway,Camera=new Vector3(-540f,28f,NeonPhase5A3Highway.CenterZ(-540f)-25f),LookAt=new Vector3(-300f,NeonPhase5A3Highway.HighwayY(-300f),NeonPhase5A3Highway.CenterZ(-300f)),Collider="Motorway carriageways"},
                new Shot{Name="Phase5A3-02b-Auffahrt.png",Subject=ramp,Camera=ramp+new Vector3(-85,52,-80),LookAt=ramp+new Vector3(60,0,40),Collider="Motorway carriageways"}
            };
        }
        foreach(var shot in shots){yield return Frame(shot);if(failed)yield break;}
        End(true,NeonPhase5A3PhotoValidation.FinalHighwayMode?"two final highway rendered PNGs in "+output:NeonPhase5A3PhotoValidation.FinalMountainMode?"two final mountain rendered PNGs in "+output:NeonPhase5A3PhotoValidation.RefinedMode?"three refined rendered PNGs in "+output:"six rendered PNGs in "+output+"; overview shows loaded chunks only, load radius temporarily three and fog disabled");
    }
    private bool LoadedRadius(Vector2Int c,int radius)
    {
        for(int z=Mathf.Max(0,c.y-radius);z<=Mathf.Min(9,c.y+radius);z++)
        for(int x=Mathf.Max(0,c.x-radius);x<=Mathf.Min(9,c.x+radius);x++)
            if(streamer.transform.Find($"Chunk {x:D2}-{z:D2}")==null)return false;
        return true;
    }
    private IEnumerator Frame(Shot shot)
    {
        streamer.loadRadius=shot.Overview?3:1;body.position=shot.Subject+Vector3.up*.8f;body.transform.position=body.position;Physics.SyncTransforms();
        Vector2Int cell=NeonWorldStreamer.Cell(shot.Subject);double deadline=Time.realtimeSinceStartupAsDouble+120;
        while(Time.realtimeSinceStartupAsDouble<deadline)
        {
            bool chunk=streamer.transform.Find($"Chunk {cell.x:D2}-{cell.y:D2}")!=null;
            if(chunk&&RoadAt(shot.Subject,shot.Collider)&&(!shot.Overview||LoadedRadius(cell,3)))break;
            yield return null;
        }
        if(!RoadAt(shot.Subject,shot.Collider)||shot.Overview&&!LoadedRadius(cell,3)){End(false,"streamed road or overview chunks missing: "+shot.Name);yield break;}
        view.orthographic=false;view.fieldOfView=60f;view.farClipPlane=10000f;view.transform.SetPositionAndRotation(shot.Camera,Quaternion.LookRotation(shot.LookAt-shot.Camera,Vector3.up));
        bool fog=RenderSettings.fog;if(shot.Overview)RenderSettings.fog=false;yield return new WaitForSecondsRealtime(2f);
        string error;bool ok=Capture(Path.Combine(output,shot.Name),out error);RenderSettings.fog=fog;
        if(!ok){End(false,shot.Name+": "+error);yield break;}
        Debug.Log($"PHASE5A3 PHOTO FRAME: {shot.Name}; actual subject={shot.Subject.ToString("F1")}; loadedChunks={streamer.LoadedCount}; overview={shot.Overview}; framing teleport only");
    }
    private bool Capture(string path,out string error)
    {
        error=null;RenderTexture oldTarget=view.targetTexture,oldActive=RenderTexture.active;
        var rt=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32);var image=new Texture2D(1600,900,TextureFormat.RGB24,false);
        try
        {
            view.targetTexture=rt;view.Render();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,1600,900),0,0);image.Apply();
            int lo=255,hi=0;for(int y=30;y<900;y+=60)for(int x=30;x<1600;x+=60){Color32 c=image.GetPixel(x,y);int b=(c.r+c.g+c.b)/3;lo=Math.Min(lo,b);hi=Math.Max(hi,b);}
            if(hi-lo<8){error="image has insufficient brightness variation";return false;}
            File.WriteAllBytes(path,image.EncodeToPNG());if(!File.Exists(path)||new FileInfo(path).Length<2048){error="PNG missing or too small";return false;}return true;
        }
        catch(Exception e){error=e.Message;return false;}
        finally{view.targetTexture=oldTarget;RenderTexture.active=oldActive;rt.Release();Destroy(rt);Destroy(image);}
    }
    private void End(bool ok,string why){if(failed)return;failed=!ok;NeonPhase5A3PhotoValidation.Finish(ok,why);}
}
#endif
