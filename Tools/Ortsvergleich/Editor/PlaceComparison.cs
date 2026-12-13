using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[InitializeOnLoad]
public static class PlaceComparison
{
    const string Key="Neon.PlacesCapture";
    static PlaceComparison()
    {
        EditorApplication.playModeStateChanged += state => {
            if(state==PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key,false))
                new GameObject("Four fixed gameplay cameras").AddComponent<PlaceComparisonRunner>();
        };
    }
    public static void Run()
    {
        SessionState.SetBool(Key,true);
        SessionState.SetBool("NeonDistrict.MapUi.Isolated",true);
        SessionState.SetBool("NeonNitroAccelerationValidation.IsolatedPrefs",true);
        SessionState.SetString("NeonDistrict.MapUi.SavePath",Path.GetFullPath("Temp/Places/"+Guid.NewGuid()+".json"));
        PlayModeWindow.SetViewType(PlayModeWindow.PlayModeViewTypes.GameView);
        PlayModeWindow.SetCustomRenderingResolution(1920,1080,"Neon places");
        EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
        EditorApplication.isPlaying=true;
    }
}
[DefaultExecutionOrder(32000)]
public class PlaceComparisonRunner:MonoBehaviour
{
    Camera view; Vector3 eye,aim; bool pinned;
    static Type T(string name)=>Type.GetType(name+", Assembly-CSharp",true);
    static Component Find(string name)=>(Component)UnityEngine.Object.FindFirstObjectByType(T(name));
    static readonly BindingFlags flags=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static object Call(string type,string method,Type[] types,params object[] args)=>T(type).GetMethod(method,flags,null,types,null).Invoke(null,args);
    void LateUpdate(){if(pinned) Pin();}
    void Pin(){view.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye));view.fieldOfView=60;}
    IEnumerator Start()
    {
        Application.runInBackground=true; AssetDatabase.DisallowAutoRefresh();
        var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count!=0){
            object value=null;bool more=false;
            try{more=stack.Peek().MoveNext();if(more)value=stack.Peek().Current;}
            catch(Exception ex){Debug.LogException(ex);EditorApplication.Exit(1);yield break;}
            if(!more)stack.Pop();else if(value is IEnumerator nested)stack.Push(nested);else yield return value;
        }
        Debug.Log("FOUR PLACE CAPTURES PASS");EditorApplication.Exit(0);
    }
    IEnumerator Run()
    {
        var args=Environment.GetCommandLineArgs();string output=args[Array.IndexOf(args,"-places-output")+1];Directory.CreateDirectory(output);
        yield return null;yield return null;
        var car=Find("PrototypeCarController");var body=car.GetComponent<Rigidbody>();
        var follow=(Behaviour)Find("PrototypeFollowCamera");follow.enabled=false;view=follow.GetComponent<Camera>();
        ((Behaviour)car).enabled=false;body.isKinematic=true;
        var streamer=Find("NeonWorldStreamer");var anchor=new GameObject("Location test streaming anchor").transform;streamer.GetType().GetField("player").SetValue(streamer,anchor);streamer.GetType().GetProperty("CoveredBurst").SetValue(streamer,true);
        var garage=(Vector3)T("NeonFontanellesHouse").GetProperty("Origin",flags).GetValue(null);
        var poses=new[]{
            ("Terrasse",new Vector3(-1035,11.6f,647.4f),new Vector3(-1011,8.1f,634.2f),new Vector3(-1027,8,643)),
            ("Innenstadt",new Vector3(-971,6,602),new Vector3(-855,12,488),new Vector3(-969,1,605)),
            ("Garage",garage+new Vector3(-8.2f,1.58f,-4.6f),garage+new Vector3(3.9f,1.23f,6.4f),garage+new Vector3(2.6f,.8f,3.5f)),
            ("Gleis7",new Vector3(1666,2.8f,-1958),new Vector3(1703,2.9f,-1944),new Vector3(1670,.8f,-1955))
        };
        var rows=new List<string>{"Ort;KameraX;KameraY;KameraZ;ZielX;ZielY;ZielZ;FOV;Breite;Hoehe;Qualitaet;RenderScale;Frames;FPS;Low1;MedianMs;P95Ms;P99Ms;MaxMs"};
        foreach(var pose in poses){
            eye=pose.Item2;aim=pose.Item3;anchor.position=pose.Item4;body.position=pose.Item4;car.transform.position=pose.Item4;Physics.SyncTransforms();pinned=false;
            yield return Call("NeonWorldLoading","Prepare",new[]{typeof(Vector3),typeof(float)},pose.Item4,260f);
            if(!(bool)T("NeonWorldLoading").GetProperty("Succeeded",flags).GetValue(null))throw new Exception("Weltladen: "+pose.Item1);
            Call("NeonWorldLoading","DismissCover",Type.EmptyTypes);Call("NeonLaunchCover","Hide",Type.EmptyTypes);follow.enabled=false;pinned=true;Pin();view.enabled=true;
            yield return new WaitForSecondsRealtime(5);
            var frames=new List<double>();double from=Time.realtimeSinceStartupAsDouble,last=from;
            while(last-from<10){yield return null;double now=Time.realtimeSinceStartupAsDouble;frames.Add((now-last)*1000);last=now;}
            frames.Sort();int n=frames.Count;
            double P(float p)=>frames[Math.Min(n-1,(int)Math.Ceiling(n*p)-1)];
            rows.Add(FormattableString.Invariant($"{pose.Item1};{eye.x};{eye.y};{eye.z};{aim.x};{aim.y};{aim.z};60;{Screen.width};{Screen.height};{QualitySettings.names[QualitySettings.GetQualityLevel()]};{((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline).renderScale};{n};{1000/frames.Average():F2};{1000/frames.Skip(n-(int)Math.Ceiling(n*.01)).Average():F2};{P(.5f):F3};{P(.95f):F3};{P(.99f):F3};{frames[n-1]:F3}"));
            if(Screen.width!=1920||Screen.height!=1080)throw new Exception("Framebuffer "+Screen.width+"x"+Screen.height);
            yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,pose.Item1+".png"));
            yield return null;yield return new WaitForEndOfFrame();
            File.WriteAllLines(Path.Combine(output,"Messung.csv"),rows); Debug.Log("PLACE CAPTURE "+rows.Last());
            if(Array.IndexOf(args,"-places-require-art")>=0) CheckArt(pose.Item1,output);
        }
        if(Array.IndexOf(args,"-places-require-art")>=0){
            var sky=Find("NeonCityLighting");
            sky.GetType().GetMethod("SetNight",new[]{typeof(bool)}).Invoke(sky,new object[]{true});
            yield return new WaitForSecondsRealtime(5);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"Gleis7-Nacht.png"));
            yield return null;yield return new WaitForEndOfFrame();
            var hall=UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None)
                .First(g=>g.name.StartsWith("Halle7",StringComparison.Ordinal));
            var lot=hall.transform.parent;
            var signs=lot.GetComponentsInChildren<TextMesh>().Where(t=>t.text=="GLEIS 7   /   MOTOR CLUB").ToArray();
            if(signs.Length!=2 || Vector3.Dot(signs[0].transform.forward,signs[1].transform.forward)>-.99f)
                throw new Exception("Einfahrtsschilder sind nicht beidseitig lesbar");
            foreach(var sign in signs){
                var bounds=sign.GetComponent<Renderer>().localBounds;
                float width=bounds.size.x*sign.transform.lossyScale.x;
                if(width<.1f || width>4.03f)throw new Exception("Schildbreite "+width);
            }
            var meet=lot.GetComponent(T("NeonDestinationPresentation"));
            var exhibits=meet.GetType().GetProperty("DisplayCount",BindingFlags.Instance|BindingFlags.NonPublic);
            double deadline=Time.realtimeSinceStartupAsDouble+45;
            while((int)exhibits.GetValue(meet)<6 && Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            int cars=(int)exhibits.GetValue(meet);
            var guests=(Transform[])meet.GetType().GetField("meetingGuests",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(meet);
            int animations=guests.Count(guest=>guest!=null && guest.GetComponentInChildren<Animation>()?.isPlaying==true);
            int lamps=lot.GetComponentsInChildren<Light>().Count(f=>f.enabled);
            File.AppendAllText(Path.Combine(output,"Geladene-Modelle.txt"),$"Gleis 7 nachts: {cars} Ausstellungsautos, {animations} animierte Besucher, {lamps} aktive Leuchten, zwei passend skalierte gegensinnige Schilder.\n");
            if(cars!=6 || animations!=2 || lamps==0)throw new Exception("Autotreff-Prüfung fehlgeschlagen");
        }
    }
    static void CheckArt(string pose,string output)
    {
        var groups=UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None);
        var expected=pose switch {
            "Terrasse"=>new[]{"Belvedere"}, "Innenstadt"=>new[]{"Maison","Couronne","Parvis"},
            "Garage"=>new[]{"AtelierGarage"}, _=>new[]{"Halle7","CafeDuRail"}
        };
        foreach(string label in expected){
            var items=groups.Where(g=>g.name.StartsWith(label,StringComparison.Ordinal)).ToArray();
            if(items.Length==0)throw new InvalidOperationException(pose+" missing "+label);
            int meshes=0,triangles=0;
            foreach(var group in items){
                var first=group.GetLODs()[0];
                if(label=="Parvis"){
                    var pavement=group.GetComponent<MeshCollider>();
                    var surface=pavement.sharedMesh;
                    var vertices=surface.vertices;
                    var indices=surface.GetTriangles(surface.subMeshCount-1);
                    var floorTriangles=Enumerable.Range(0,indices.Length/3).Where(i=>{
                        var a=vertices[indices[3*i]];var b=vertices[indices[3*i+1]];var c=vertices[indices[3*i+2]];
                        return Vector3.Cross(b-a,c-a).y>.10f;
                    }).ToArray();
                    if(floorTriangles.Length==0)throw new Exception("Kein horizontaler Boden "+group.name);
                    int samples=Math.Min(8,floorTriangles.Length);
                    for(int probe=0;probe<samples;probe++){
                        int i=3*floorTriangles[probe*floorTriangles.Length/samples];
                        var center=(vertices[indices[i]]+vertices[indices[i+1]]+vertices[indices[i+2]])/3f;
                        var point=group.transform.TransformPoint(center);
                        if(!pavement.Raycast(new Ray(point+.035f*Vector3.up,Vector3.down),out var hit,.065f)
                            || Mathf.Abs(hit.point.y-point.y)>.01f)
                            throw new Exception("Fehlende Pflasterkollision auf "+group.name+" bei "+point);
                    }
                }
                foreach(var renderer in first.renderers){
                    if(renderer.sharedMaterials.Any(m=>m==null || m.shader==null || !m.shader.isSupported))
                        throw new InvalidOperationException(pose+" unsupported material on "+group.name);
                    var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
                    for(int sub=0;sub<mesh.subMeshCount;sub++)triangles+=checked((int)mesh.GetIndexCount(sub))/3;
                    meshes++;
                }
            }
            File.AppendAllText(Path.Combine(output,"Geladene-Modelle.txt"),pose+" "+label+" Instanzen="+items.Length+" LOD0-Meshes="+meshes+" LOD0-Dreiecke="+triangles+Environment.NewLine);
        }
    }
}
