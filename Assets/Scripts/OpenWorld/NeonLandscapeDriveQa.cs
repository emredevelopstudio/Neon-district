using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

/// <summary>Opt-in production-wheel drive; placements only between independently reported test routes.</summary>
[DefaultExecutionOrder(12500)]
public sealed class NeonLandscapeDriveQa:MonoBehaviour
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    [Serializable] public class Leg {public string name;public float metres,maxKmh,maxDeviation,seconds;public int physicsSteps,groundedSteps;public bool completed;}
    [Serializable] public class Report {public bool passed,saveProtected;public string reason,vehicle;public List<Leg> legs=new List<Leg>();public float maxKmh;public int placements;}
    readonly List<Vector3> route=new List<Vector3>();readonly List<float> stations=new List<float>();
    PrototypeCarController car;Rigidbody body;FieldInfo gas,turn,brake,hand;
    Report report=new Report();Leg leg;string output;bool driving,done;int segment;float station,startTime,progressTime;Vector3 previous;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]static void Install()
    {if(!Application.isEditor&&Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-landscape-drive")>=0)new GameObject("Landscape actual BMW drive").AddComponent<NeonLandscapeDriveQa>();}
    IEnumerator Start()
    {
        Application.runInBackground=true;output=Path.GetFullPath(Path.Combine(Application.dataPath,"../../..",NeonLandscapeQa.Folder));Directory.CreateDirectory(output);
        var run=Run();while(!done){bool more=false;object next=null;Exception error=null;try{more=run.MoveNext();if(more)next=run.Current;}catch(Exception e){error=e;}
            if(error!=null){Finish(false,error.ToString());yield break;}if(!more){Finish(true,"All independently placed routes driven by production engine, suspension and wheel colliders; no velocity injection or route teleports.");yield break;}yield return next;}
    }
    IEnumerator Run()
    {
        for(int i=0;i<60;i++)yield return null;
        report.saveProtected=NeonSaveSystem.IsDiagnosticRun;Require(report.saveProtected,"Save guard missing");
        car=FindAnyObjectByType<PrototypeCarController>();Require(car!=null,"Car missing");body=car.GetComponent<Rigidbody>();
        var pause=FindAnyObjectByType<NeonPauseMenu>();if(pause!=null&&NeonPauseMenu.IsPaused)typeof(NeonPauseMenu).GetMethod("Resume",Flags).Invoke(pause,null);
        var villa=car.GetComponent<VillaGarageTransition>();if(villa!=null&&villa.InVilla)villa.LeaveVilla();
        var selector=car.GetComponent<VillaVehicleSelection>();Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Flags).Invoke(selector,new object[]{"bmw_m4_f82",false}),"BMW missing");report.vehicle=selector.ActiveVehicleId;
        typeof(PrototypeCarController).GetField("manualTransmission",Flags).SetValue(car,false);
        gas=typeof(PrototypeCarController).GetField("throttle",Flags);turn=typeof(PrototypeCarController).GetField("steering",Flags);brake=typeof(PrototypeCarController).GetField("braking",Flags);hand=typeof(PrototypeCarController).GetField("handbraking",Flags);
        var streamer=FindAnyObjectByType<NeonWorldStreamer>();streamer.player=car.transform;Time.timeScale=1;
        string[] names={"Innenstadt-Kreuzung","Stadt-Uebergang-Chunk","Autobahn-Auffahrt","Autobahn-Tunnel-Hochgeschwindigkeit","Autobahn-Abfahrt","Landstrasse","Villa-Werkstatt"};
        for(int n=0;n<names.Length;n++)
        {
            route.Clear();stations.Clear();
            if(n==0)Line(new Vector3(252.5f,.025f,590),new Vector3(252.5f,.025f,890));
            if(n==1)Line(new Vector3(3.5f,.025f,880),new Vector3(3.5f,.025f,1250));
            if(n==2)for(int i=0;i<=240;i++)Add(NeonAutobahnConnections.Driving(-2000,-1,false,1-i/240f));
            if(n==3)for(float x=-1330;x<=300;x+=3)Add(NeonPhase5A3Highway.LanePoint(x,-1,1));
            if(n==4)for(int i=0;i<=240;i++)Add(NeonAutobahnConnections.Driving(1000,-1,true,i/240f));
            if(n==5)Line(new Vector3(1003.5f,.025f,1300),new Vector3(1003.5f,.025f,1770));
            if(n==6)Line(new Vector3(3.5f,.025f,-30),new Vector3(3.5f,.025f,155));
            stations.Add(0);for(int i=1;i<route.Count;i++)stations.Add(stations[i-1]+Vector3.Distance(route[i-1],route[i]));
            leg=new Leg{name=names[n]};report.legs.Add(leg);station=0;segment=0;
            body.constraints=RigidbodyConstraints.FreezeAll;body.linearVelocity=body.angularVelocity=Vector3.zero;
            body.position=route[0]+Vector3.up*.85f;body.rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(route[1]-route[0],Vector3.up));Physics.SyncTransforms();report.placements++;
            car.ClearDriverInput();car.ResetDrivetrainForVehicleSelection();car.EngineRunning=true;Inputs(0,0,true);
            for(int f=0;f<60;f++)yield return null;
            body.constraints=RigidbodyConstraints.None;
            for(int f=0;f<45;f++){Inputs(0,0,true);yield return new WaitForFixedUpdate();}
            Require(Contacts()>=3,"Initial wheel contact "+leg.name);
            previous=body.position;startTime=progressTime=Time.realtimeSinceStartup;driving=true;
            while(driving&&!done)yield return null;
            if(done)yield break;
            leg.seconds=Time.realtimeSinceStartup-startTime;leg.completed=true;
            Require(leg.groundedSteps>leg.physicsSteps*.92f,"Wheel contact lost on "+leg.name);
            Save();
        }
        Require(report.maxKmh>=120,"High-speed acceptance did not reach 120 km/h");
    }
    void Line(Vector3 a,Vector3 b){for(int i=0;i<=Mathf.CeilToInt(Vector3.Distance(a,b)/3);i++)Add(Vector3.Lerp(a,b,i/(float)Mathf.CeilToInt(Vector3.Distance(a,b)/3)));}
    void Add(Vector3 p){if(route.Count==0||Vector3.Distance(route[route.Count-1],p)>.02f)route.Add(p);}
    Vector3 At(float s){s=Mathf.Clamp(s,0,stations[stations.Count-1]);int i=stations.BinarySearch(s);if(i>=0)return route[i];i=~i;if(i<=0)return route[0];if(i>=route.Count)return route[route.Count-1];return Vector3.Lerp(route[i-1],route[i],Mathf.InverseLerp(stations[i-1],stations[i],s));}
    void LateUpdate()
    {
        if(!driving||done)return;
        try
        {
            float best=float.PositiveInfinity,bestT=0;int selected=segment;
            for(int i=Mathf.Max(0,segment-2);i<Mathf.Min(route.Count-1,segment+40);i++)
            {Vector3 a=route[i]+Vector3.up*.8f,d=route[i+1]-route[i];float t=Mathf.Clamp01(Vector3.Dot(body.position-a,d)/d.sqrMagnitude);float dist=(body.position-a-d*t).sqrMagnitude;if(dist<best){best=dist;bestT=t;selected=i;}}
            segment=Mathf.Max(segment,selected);float next=Mathf.Lerp(stations[selected],stations[selected+1],bestT);
            if(next>station+.2f){station=next;progressTime=Time.realtimeSinceStartup;}
            float deviation=Vector2.Distance(new Vector2(body.position.x,body.position.z),new Vector2(At(station).x,At(station).z));
            leg.maxDeviation=Mathf.Max(leg.maxDeviation,deviation);leg.maxKmh=Mathf.Max(leg.maxKmh,car.SpeedKmh);report.maxKmh=Mathf.Max(report.maxKmh,car.SpeedKmh);
            leg.metres+=Vector3.Distance(previous,body.position);previous=body.position;
            Require(deviation<5,"Off route "+leg.name+" at "+station+" deviation "+deviation);
            Require(Time.realtimeSinceStartup-progressTime<30,"Stalled on "+leg.name+" at "+station);
            Require(Time.realtimeSinceStartup-startTime<160,"Route timeout "+leg.name);
            float limit=leg.name.Contains("Hochgeschwindigkeit")?155:leg.name.Contains("Villa")?32:65;
            for(float ahead=4;ahead<=75;ahead+=8)
            {Vector3 a=At(station+ahead-4),b=At(station+ahead),c=At(station+ahead+4),ab=b-a,bc=c-b,ac=c-a;float curvature=2*Vector3.Cross(ab,bc).magnitude/Mathf.Max(.001f,ab.magnitude*bc.magnitude*ac.magnitude);float corner=Mathf.Clamp(Mathf.Sqrt(2.2f/Mathf.Max(curvature,.0001f))*3.6f,12,155);limit=Mathf.Min(limit,Mathf.Sqrt(corner*corner/12.96f+4.8f*Mathf.Max(0,ahead-5))*3.6f);}
            float look=Mathf.Clamp(3.5f+car.SpeedKmh*.12f,4.5f,22);Vector3 local=body.transform.InverseTransformPoint(At(station+look)+Vector3.up*.8f);
            float angle=Mathf.Atan2(2*car.Wheelbase*local.x,Mathf.Max(1,local.x*local.x+local.z*local.z))*Mathf.Rad2Deg;
            Inputs(car.SpeedKmh<limit-1?Mathf.Clamp(.15f+(limit-car.SpeedKmh)*.045f,.15f,.85f):0,car.SteeringInputForAngle(angle),car.SpeedKmh>limit+1.5f);
            if(station>=stations[stations.Count-1]-5){driving=false;Inputs(0,0,true);}
            if(Time.frameCount%120==0)Save();
        }
        catch(Exception e){Finish(false,e.ToString());}
    }
    void FixedUpdate(){if(driving){leg.physicsSteps++;if(Contacts()>=3)leg.groundedSteps++;}}
    int Contacts(){int n=0;foreach(var w in car.wheels)if(w?.collider!=null&&w.collider.GetGroundHit(out _))n++;return n;}
    void Inputs(float g,float t,bool b){gas.SetValue(car,g);turn.SetValue(car,t);brake.SetValue(car,b);hand.SetValue(car,false);}
    static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
    void Save(){File.WriteAllText(Path.Combine(output,"BMW-Fahrpruefung.json"),JsonUtility.ToJson(report,true));}
    void Finish(bool passed,string reason){done=true;report.passed=passed;report.reason=reason;Save();Debug.Log("LANDSCAPE BMW DRIVE "+JsonUtility.ToJson(report));Application.Quit(passed?0:1);}
}
