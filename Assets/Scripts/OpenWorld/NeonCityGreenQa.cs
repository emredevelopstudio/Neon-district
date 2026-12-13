using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(25000)]
public sealed class NeonCityGreenQa:MonoBehaviour
{
    static string output;
    [Serializable] public class View {public string name;public int visibleTrees,visibleStreetTrees,lawnInstances,drawCalls,lawnRootsExamined,lawnTilesSkipped;public float fps,p95Ms;}
    [Serializable] public class Report
    {
        public bool passed,reference,saveProtected;public string error,gpu,unity;
        public int trees,streetTrees,streetGroundChecks,rejectedStreetSites,lawnClumps,flowers,solidTrunks,pathChecks,lawnTiles;public List<View> views=new List<View>();
        public string method="Real 1920x1080 Windows framebuffer; native daylight; six downtown views, five seconds each. Real trunk raycasts, new verge tree ground spherecasts, planted-root/path exclusion and complete tiled-lawn coverage. Local shared-machine FPS; not a hardware performance guarantee.";
    }
    Report report=new Report();Camera camera;Vector3 eye;Quaternion rotation;bool pinned;Transform anchor;NeonWorldStreamer streamer;
    static readonly WaitForEndOfFrame EndFrame=new WaitForEndOfFrame();double deadline;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-city-green-qa");output=at>=0&&at+1<args.Length?Path.GetFullPath(args[at+1]):null;
        SceneManager.sceneLoaded-=Loaded;if(output!=null)SceneManager.sceneLoaded+=Loaded;
    }
    static void Loaded(Scene scene,LoadSceneMode mode)
    {if(scene.path=="Assets/OpenWorld/NeonDistrictOpenWorld.unity")new GameObject("Downtown vegetation acceptance").AddComponent<NeonCityGreenQa>();}
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);deadline=Time.realtimeSinceStartupAsDouble+900;var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0)
        {
            bool next;object current=null;
            try{next=stack.Peek().MoveNext();if(next)current=stack.Peek().Current;}
            catch(Exception error){report.error=error.ToString();Debug.LogException(error);Finish(false);yield break;}
            if(!next){stack.Pop();continue;}if(current is IEnumerator nested){stack.Push(nested);continue;}yield return current;
        }
        Finish(true);
    }
    void Update(){if(Time.realtimeSinceStartupAsDouble>deadline){report.error="City greenery QA timeout";Finish(false);}}
    void LateUpdate(){if(pinned&&camera!=null)camera.transform.SetPositionAndRotation(eye,rotation);}
    void SetView(Vector3 p,Vector3 aim){eye=p;rotation=Quaternion.LookRotation(aim-p);pinned=true;camera.transform.SetPositionAndRotation(p,rotation);}
    static void Require(bool okay,string message){if(!okay)throw new InvalidOperationException(message);}
    IEnumerator Run()
    {
        Application.runInBackground=true;AudioListener.volume=0;for(int i=0;i<60;i++)yield return null;
        report.saveProtected=NeonSaveSystem.IsDiagnosticRun;Require(report.saveProtected,"Diagnostic save protection absent");
        report.reference=!NeonCityGreenPlan.Enabled;report.gpu=SystemInfo.graphicsDeviceName;report.unity=Application.unityVersion;
        var car=FindFirstObjectByType<PrototypeCarController>();streamer=FindFirstObjectByType<NeonWorldStreamer>();camera=Camera.main;Require(car!=null&&streamer!=null&&camera!=null,"World/player camera absent");
        foreach(var follow in FindObjectsByType<PrototypeFollowCamera>(FindObjectsSortMode.None))follow.enabled=false;
        var pause=FindFirstObjectByType<NeonPauseMenu>();if(pause!=null)pause.enabled=false;
        car.ClearDriverInput();car.EngineRunning=false;car.enabled=false;var body=car.GetComponent<Rigidbody>();body.isKinematic=true;body.position=new Vector3(0,-300,0);
        foreach(var hud in FindObjectsByType<PrototypeDrivingHUD>(FindObjectsSortMode.None))hud.enabled=false;
        foreach(var trial in FindObjectsByType<PrototypeTimeTrial>(FindObjectsSortMode.None))trial.enabled=false;
        var villa=car.GetComponent<VillaGarageTransition>();if(villa!=null)villa.enabled=false;
        anchor=new GameObject("Downtown greenery streaming anchor").transform;anchor.position=new Vector3(58,0,81);streamer.player=anchor;
        Time.timeScale=1;QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;FindFirstObjectByType<NeonCityLighting>()?.SetNight(false);
        camera.enabled=true;camera.fieldOfView=62;camera.nearClipPlane=.07f;camera.farClipPlane=1200;
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);for(int i=0;i<5;i++)yield return null;
        var eyes=new[]{new Vector3(38,1.55f,68),new Vector3(59,.55f,77),new Vector3(44,1.7f,144),new Vector3(18,1.7f,204),new Vector3(-242.2f,1.7f,-320),new Vector3(513.5f,1.7f,348)};
        var aims=new[]{new Vector3(62,3.4f,83),new Vector3(61,.03f,80),new Vector3(38,3.1f,139),new Vector3(14.25f,3.1f,265),new Vector3(-237,3.3f,-370),new Vector3(516.8f,3.3f,410)};
        var names=new[]{"01-Park-Baeume","02-Kurzer-dichter-Rasen","03-Baumscheiben-Innenhof","04-Strassenbaeume","05-Gruene-Nebenstrassen","06-Allee-Ost"};
        for(int site=0;site<eyes.Length;site++)
        {
            if(site>=4&&!report.reference)
            {
                float best=float.PositiveInfinity;Vector3 focus=default;
                foreach(var group in NeonCityVegetation.Groups)if(group.streetRows&&group.groundChecked)foreach(var m in group.instances)
                {
                    var p=(Vector3)m.GetColumn(3);float distance=(p-eyes[site]).sqrMagnitude;
                    if(distance<best){best=distance;focus=p;}
                }
                Require(float.IsFinite(best),"No validated neighbourhood tree for the street review");
                float ax=Mathf.Round(focus.x/250)*250,az=Mathf.Round(focus.z/250)*250;
                bool vertical=Mathf.Abs(focus.x-ax)<Mathf.Abs(focus.z-az);
                Vector3 inward=vertical?Vector3.right*Mathf.Sign(ax-focus.x):Vector3.forward*Mathf.Sign(az-focus.z);
                Vector3 along=vertical?Vector3.forward:Vector3.right;
                eyes[site]=focus+inward*4.8f-along*12+Vector3.up*1.7f;aims[site]=focus+along*5+Vector3.up*3.1f;
            }
            SetView(eyes[site],aims[site]);anchor.SetPositionAndRotation(new Vector3(eye.x,0,eye.z),Quaternion.Euler(0,rotation.eulerAngles.y,0));
            yield return NeonWorldLoading.Prepare(anchor.position);Require(NeonWorldLoading.Succeeded,"City vegetation preload: "+NeonWorldLoading.Error);
            car.enabled=false;foreach(var h in car.GetComponents<PrototypeDrivingHUD>())h.enabled=false;
            double until=Time.realtimeSinceStartupAsDouble+2;while(Time.realtimeSinceStartupAsDouble<until)yield return null;
            var view=new View{name=names[site]};var frames=new List<float>();double started=Time.realtimeSinceStartupAsDouble,previous=started,total=0;
            while(Time.realtimeSinceStartupAsDouble-started<5)
            {
                yield return EndFrame;double now=Time.realtimeSinceStartupAsDouble;float ms=(float)((now-previous)*1000);previous=now;frames.Add(ms);total+=ms;
                Require(Vector3.Distance(camera.transform.position,eye)<.05f,"Diagnostic camera overridden");view.visibleTrees=Mathf.Max(view.visibleTrees,NeonCityVegetation.VisibleTrees);view.lawnInstances=Mathf.Max(view.lawnInstances,NeonCityVegetation.LawnInstances);view.drawCalls=Mathf.Max(view.drawCalls,NeonCityVegetation.DrawCalls);
                view.visibleStreetTrees=Mathf.Max(view.visibleStreetTrees,NeonCityVegetation.VisibleStreetTrees);view.lawnRootsExamined=Mathf.Max(view.lawnRootsExamined,NeonCityVegetation.LawnRootsExamined);view.lawnTilesSkipped=Mathf.Max(view.lawnTilesSkipped,NeonCityVegetation.LawnTilesSkipped);
            }
            frames.Sort();view.fps=(float)(frames.Count*1000/total);view.p95Ms=frames[(int)(frames.Count*.95)];report.views.Add(view);
            yield return EndFrame;var image=ScreenCapture.CaptureScreenshotAsTexture();Require(image!=null&&image.width==1920,"Missing production framebuffer");File.WriteAllBytes(Path.Combine(output,names[site]+".png"),image.EncodeToPNG());Destroy(image);
            File.WriteAllText(Path.Combine(output,"report.json"),JsonUtility.ToJson(report,true));
        }
        if(!report.reference)
        {
            Physics.SyncTransforms();var hits=new RaycastHit[32];
            foreach(var group in NeonCityVegetation.Groups)
            {
                report.trees+=group.instances.Length;report.lawnClumps+=group.lawn.Length;report.flowers+=group.flowers.Length;
                if(group.streetRows){Require(group.groundChecked,"Unvalidated street planting reached gameplay");report.streetTrees+=group.instances.Length;report.rejectedStreetSites+=group.streetRejected;}
                foreach(var collider in group.colliders)
                {
                    Require(collider.enabled&&!collider.isTrigger,"Tree has no solid trunk");Vector3 p=collider.bounds.center;
                    bool found=false;int count=Physics.RaycastNonAlloc(p-Vector3.right*1.5f,Vector3.right,hits,3,~0,QueryTriggerInteraction.Ignore);
                    for(int i=0;i<count;i++)if(hits[i].collider==collider)found=true;Require(found,"City trunk collision ray missed");
                    Require(!NeonCityGreenPlan.IsPaving(collider.transform.position.x,collider.transform.position.z)||NeonCityGreenPlan.OwnsGrass(collider.transform.position.x,collider.transform.position.z),"Trunk blocks an authored walking path");report.solidTrunks++;
                    if(group.streetRows)
                    {
                        Vector3 foot=collider.transform.position;float nearest=float.PositiveInfinity;Collider surface=null;
                        count=Physics.SphereCastNonAlloc(foot+Vector3.up*2,.75f,Vector3.down,hits,4,~0,QueryTriggerInteraction.Ignore);
                        Require(count<hits.Length,"Verge ground probe overflow");
                        for(int i=0;i<count;i++)
                        {
                            var c=hits[i].collider;if(c.attachedRigidbody!=null||NeonCityVegetation.IsTreeStem(c))continue;
                            if(hits[i].distance<nearest){nearest=hits[i].distance;surface=c;}
                        }
                        var renderer=surface!=null?surface.GetComponent<Renderer>():null;
                        Require(renderer!=null&&renderer.sharedMaterial==NeonLandscapeSurface.Ground,$"New street tree at {foot} stands on {surface?.name} / {renderer?.sharedMaterial?.name} instead of the grass verge");
                        foreach(var property in NeonPlayerPropertyCatalog.All)
                            if(property.DrivewayMouth.HasValue)Require(NeonWorldExpansionPlan.Distance(property.DrivewayMouth.Value,foot.x,foot.z)>6,"Street tree blocks a property driveway");
                        report.streetGroundChecks++;
                    }
                }
                foreach(var m in group.lawn)
                {
                    float radius=new Vector2(m.m00,m.m20).magnitude*.53f;
                    bool inBed=false;foreach(var bed in NeonCityGreenPlan.Beds)if(bed.EdgeDistance(m.m03,m.m23)+.0001f>=radius){inBed=true;break;}
                    Require(inBed&&!NeonCityGreenPlan.IsPaving(m.m03,m.m23,radius-.0001f),"Turf footprint grows across a garden path");report.pathChecks++;
                }
                var remaining=new HashSet<Matrix4x4>(group.lawn);
                foreach(var tile in group.lawnTiles)
                {
                    report.lawnTiles++;
                    foreach(var m in tile.instances)Require(remaining.Remove(m)&&tile.bounds.Contains((Vector3)m.GetColumn(3)),"Tiled lawn lost, duplicated or incorrectly culled a grass root");
                }
                Require(remaining.Count==0,"Grass disappeared during spatial partitioning");
            }
            Require(report.trees>=20&&report.lawnClumps>1000&&report.solidTrunks==report.trees,"Missing city greenery or solid stems");
            Require(report.views[0].visibleTrees>0&&report.views[1].lawnInstances>0,"City tree/lawn renderer never reached the framebuffer");
            Require(report.streetTrees>=100&&report.streetGroundChecks==report.streetTrees,"Missing neighbourhood tree rows or ground checks");
            Require(report.views[4].visibleStreetTrees>0&&report.views[5].visibleStreetTrees>0,"Secondary avenue trees did not reach the framebuffer");
        }
    }
    void Finish(bool pass){enabled=false;report.passed=pass;File.WriteAllText(Path.Combine(output,"report.json"),JsonUtility.ToJson(report,true));Debug.Log("CITY GREEN QA "+(pass?"PASS":"FAIL"));Application.Quit(pass?0:1);}
}
