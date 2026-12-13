#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Actual Playmode scene, runtime streamer and game camera. Fixed viewpoints use
// test placements for framing and are not a driving or Windows-player test.
[InitializeOnLoad]
public static class NeonPhase5A1PhotoValidation
{
    private const string Running="NeonPhase5A1PhotoValidation.Running"; private const string OverviewOnly="NeonPhase5A1PhotoValidation.OverviewOnly";
    public static bool IsOverviewOnly => SessionState.GetBool(OverviewOnly,false);
    public static void RunOverview() { SessionState.SetBool(OverviewOnly,true); try { Run(); } catch { Cleanup(); throw; } }
    static NeonPhase5A1PhotoValidation() { EditorApplication.playModeStateChanged += State; }
    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode required.");
        if (SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) throw new InvalidOperationException("A real graphics device is required; omit -nographics.");
        for(int i=0;i<SceneManager.sceneCount;i++) if(SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene.");
        if(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false)) throw new InvalidOperationException("Another isolated validation is active.");
        foreach(string path in Directory.GetFiles("Assets","*.cs",SearchOption.AllDirectories))
        {
            string normalized=path.Replace('\\','/');
            if(normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
            string text=File.ReadAllText(path);
            if(!Regex.IsMatch(text,@"\bPlayerPrefs\s*\.")) continue;
            if(text.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") && !text.Contains("UnityEngine.PlayerPrefs")) continue;
            throw new InvalidOperationException("Unisolated PlayerPrefs in "+path);
        }
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
        try { EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single); SessionState.SetBool(Running,true); EditorApplication.isPlaying=true; }
        catch { Cleanup(); throw; }
    }
    private static void State(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Running,false)) return;
        if(state==PlayModeStateChange.EnteredPlayMode) new GameObject("TEMP Phase5A1 actual photos").AddComponent<NeonPhase5A1PhotoRunner>();
        else if(state==PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Finish(bool pass,string detail)
    {
        Debug.Log("PHASE5A1 PHOTO "+(pass ? "PASS: " : "FAIL: ")+detail+"; actual Playmode camera, frozen/teleported car for framing; not a Windows-player or drive test");
        Cleanup(); EditorApplication.Exit(pass ? 0 : 1);
    }
    private static void Cleanup() { SessionState.SetBool(Running,false); SessionState.SetBool(OverviewOnly,false); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false); NeonEditorTestPlayerPrefs.ClearMemory(); }
}

public sealed class NeonPhase5A1PhotoRunner : MonoBehaviour
{
    private Camera cameraView;
    private PrototypeCarController car;
    private PrototypeFollowCamera follow;
    private Rigidbody body;
    private NeonWorldStreamer streamer;
    private bool failed;
    private string output;
    private static NeonPhase5ARoadNetwork.Node Node(string id)
    { foreach(var n in NeonPhase5AIntegration.PilotNetwork.Nodes) if(n.Id==id) return n; throw new InvalidOperationException("Missing node "+id); }
    private static NeonPhase5ARoadNetwork.Road Road(string id)
    { foreach(var r in NeonPhase5AIntegration.PilotNetwork.Roads) if(r.Id==id) return r; throw new InvalidOperationException("Missing road "+id); }
    private static bool RoadAt(Vector3 p)
    {
        foreach(var h in Physics.RaycastAll(new Vector3(p.x,100f,p.z),Vector3.down,200f))
            if(h.collider!=null && (h.collider.name=="Phase 5A road surface" || h.collider.name.StartsWith("Roads ",StringComparison.Ordinal)) && Mathf.Abs(h.point.y-NeonOpenWorldRoads.RoadHeight)<.04f) return true;
        return false;
    }
    private IEnumerator Start()
    {
        yield return null;
        car=FindFirstObjectByType<PrototypeCarController>(); streamer=FindFirstObjectByType<NeonWorldStreamer>();
        body=car==null ? null : car.GetComponent<Rigidbody>(); follow=FindFirstObjectByType<PrototypeFollowCamera>(); cameraView=Camera.main;
        if(car==null || body==null || streamer==null || !streamer.enabled || follow==null || cameraView==null)
        { End(false,"vehicle, active streamer or game camera missing"); yield break; }
        output=Path.GetFullPath("Projektmaterial/Vorschauen");
        Directory.CreateDirectory(output);
        if(NeonPhase5A1PhotoValidation.IsOverviewOnly)
        {
            const string name="Phase5A1-01b-Uebersicht-Perspektive.png";
            if(File.Exists(Path.Combine(output,name))) { End(false,"refusing to overwrite existing image "+name); yield break; }
            var daylight=FindFirstObjectByType<NeonCityLighting>(); if(daylight!=null) daylight.SetNight(false);
            car.enabled=false; body.linearVelocity=Vector3.zero; body.angularVelocity=Vector3.zero; body.isKinematic=true;
            yield return Frame(new Vector3(1500f,0f,500f),new Vector3(1500f,600f,100f),Quaternion.LookRotation(new Vector3(0f,-600f,400f)),name,true,false,Quaternion.identity);
            if(!failed) End(true,"single perspective overview in "+output+"; overview fog disabled");
            yield break;
        }
        foreach(string name in new[]{"Phase5A1-01-Uebersicht.png","Phase5A1-02-Kreuzung.png","Phase5A1-03-Kreisverkehr.png","Phase5A1-04-Kurve.png","Phase5A1-05-Anschluss.png","Phase5A1-06-Fahrzeug.png"})
            if(File.Exists(Path.Combine(output,name))) { End(false,"refusing to overwrite existing image "+name); yield break; }
        var lighting=FindFirstObjectByType<NeonCityLighting>(); if(lighting!=null) lighting.SetNight(false);
        car.enabled=false; body.linearVelocity=Vector3.zero; body.angularVelocity=Vector3.zero; body.isKinematic=true;
        Vector3 center=new Vector3(1500f,0f,500f), outer=Node("p5a:outer:4").Position, port=Node("p5a:port:w").Position;
        var bend=Road("p5a:outer-road:5"); Vector3 bendPoint=bend.Centerline[bend.Centerline.Count/2];
        var vehicleRoad=Road("p5a:outer-road:6"); int vi=vehicleRoad.Centerline.Count/2;
        Vector3 vehiclePoint=vehicleRoad.Centerline[vi], direction=(vehicleRoad.Centerline[vi+1]-vehicleRoad.Centerline[vi-1]).normalized;
        yield return Frame(center,new Vector3(1500f,900f,500f),Quaternion.Euler(90f,0f,0f),"Phase5A1-01-Uebersicht.png",true,false,Quaternion.identity);
        if(failed) yield break;
        yield return Frame(outer,outer+new Vector3(-45f,38f,-52f),Quaternion.LookRotation(new Vector3(45f,-38f,52f)),"Phase5A1-02-Kreuzung.png",false,false,Quaternion.identity);
        if(failed) yield break;
        yield return Frame(Node("p5a:round:e").Position,new Vector3(1450f,42f,450f),Quaternion.LookRotation(new Vector3(50f,-42f,50f)),"Phase5A1-03-Kreisverkehr.png",false,false,Quaternion.identity);
        if(failed) yield break;
        yield return Frame(bendPoint,bendPoint+new Vector3(-45f,34f,-45f),Quaternion.LookRotation(new Vector3(45f,-34f,45f)),"Phase5A1-04-Kurve.png",false,false,Quaternion.identity);
        if(failed) yield break;
        yield return Frame(port,port+new Vector3(-50f,38f,-48f),Quaternion.LookRotation(new Vector3(50f,-38f,48f)),"Phase5A1-05-Anschluss.png",false,false,Quaternion.identity);
        if(failed) yield break;
        yield return Frame(vehiclePoint,Vector3.zero,Quaternion.identity,"Phase5A1-06-Fahrzeug.png",false,true,Quaternion.LookRotation(direction,Vector3.up));
        if(failed) yield break;
        End(true,"six PNGs in "+output+"; overview fog disabled for top-down clarity");
    }
    private IEnumerator Frame(Vector3 target,Vector3 cameraPosition,Quaternion cameraRotation,string name,bool overview,bool chase,Quaternion vehicleRotation)
    {
        follow.enabled=false;
        Vector3 carPosition=target; carPosition.y=.8f;
        body.position=carPosition; body.rotation=vehicleRotation; body.transform.SetPositionAndRotation(carPosition,vehicleRotation); Physics.SyncTransforms();
        double until=Time.realtimeSinceStartupAsDouble+90;
        while(Time.realtimeSinceStartupAsDouble<until)
        {
            var chunk=streamer.transform.Find("Chunk 06-05");
            if(chunk!=null && chunk.Find("Phase 5A streamed road network/Phase 5A road surface")!=null && (overview || RoadAt(target))) break;
            yield return null;
        }
        if(streamer.transform.Find("Chunk 06-05/Phase 5A streamed road network/Phase 5A road surface")==null || (!overview && !RoadAt(target)))
        { End(false,"streamed road/collider missing for "+name); yield break; }
        cameraView.orthographic=overview && !NeonPhase5A1PhotoValidation.IsOverviewOnly; cameraView.orthographicSize=610f; cameraView.farClipPlane=2500f;
        bool oldFog=RenderSettings.fog; if(overview) RenderSettings.fog=false;
        if(chase)
        {
            follow.target=car.transform; follow.enabled=true;
            yield return new WaitForSecondsRealtime(4f);
        }
        else { cameraView.transform.SetPositionAndRotation(cameraPosition,cameraRotation); yield return new WaitForSecondsRealtime(2f); }
        string error;
        bool success=Capture(Path.Combine(output,name),out error);
        RenderSettings.fog=oldFog;
        if(!success) { End(false,name+": "+error); yield break; }
        Debug.Log("PHASE5A1 PHOTO FRAME: "+name+"; position="+target.ToString("F1")+"; actual runtime chunks/camera; frame teleport only");
    }
    private bool Capture(string path,out string error)
    {
        error=null; RenderTexture previousTarget=cameraView.targetTexture, previousActive=RenderTexture.active;
        var rt=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32); var image=new Texture2D(1600,900,TextureFormat.RGB24,false);
        try
        {
            cameraView.targetTexture=rt; cameraView.Render(); RenderTexture.active=rt;
            image.ReadPixels(new Rect(0,0,1600,900),0,0); image.Apply();
            int lo=255,hi=0;
            for(int y=30;y<900;y+=60) for(int x=30;x<1600;x+=60)
            { Color32 c=image.GetPixel(x,y); int brightness=(c.r+c.g+c.b)/3; lo=Math.Min(lo,brightness); hi=Math.Max(hi,brightness); }
            if(hi-lo<8) { error="rendered image has insufficient brightness variation (possibly blank)"; return false; }
            File.WriteAllBytes(path,image.EncodeToPNG());
            if(!File.Exists(path) || new FileInfo(path).Length<2048) { error="PNG missing or too small"; return false; }
            return true;
        }
        catch(Exception e) { error=e.Message; return false; }
        finally
        {
            cameraView.targetTexture=previousTarget; RenderTexture.active=previousActive; rt.Release(); Destroy(rt); Destroy(image);
        }
    }
    private void End(bool pass,string message)
    { if(failed) return; failed=!pass; NeonPhase5A1PhotoValidation.Finish(pass,message); }
}
#endif


