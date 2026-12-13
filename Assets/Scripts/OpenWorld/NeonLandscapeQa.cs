using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Opt-in, save-protected captures of the actual streamed scene, not a mock-up.</summary>
public sealed class NeonLandscapeQa : MonoBehaviour
{
    public static bool Baseline;
    public static Action<int> Completed;
    public const string Folder = "Projektmaterial/Strassen-Landschaft";
    [Serializable] public class Result
    {
        public bool passed, baseline, saveProtected;
        public string reason, graphics, vehicle;
        public int images, colliderChecks, wheelContacts;
        public List<string> sites = new List<string>();
    }
    Result report = new Result();
    string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor || Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-landscape-qa") < 0) return;
        Baseline = false;
        new GameObject("Landscape acceptance").AddComponent<NeonLandscapeQa>();
    }
    IEnumerator Start()
    {
        output = Application.isEditor ? Path.GetFullPath(Folder) : Path.GetFullPath(Path.Combine(Application.dataPath,"../../..",Folder));
        Directory.CreateDirectory(Path.Combine(output, Baseline ? "Vorher" : "Nachher"));
        var work = Run();
        while (true)
        {
            bool more = false; object next = null; Exception error = null;
            try { more = work.MoveNext(); if (more) next = work.Current; } catch (Exception e) { error = e; }
            if (error != null) { Finish(false,error.ToString()); yield break; }
            if (!more) { Finish(true,"Real scene, fixed daylight cameras at 1920x1080; independent site placements, not a continuous drive."); yield break; }
            yield return next;
        }
    }
    IEnumerator Run()
    {
        Application.runInBackground = true;
        for (int i=0;i<40;i++) yield return null;
        report.baseline=Baseline; report.saveProtected=NeonSaveSystem.IsDiagnosticRun;
        report.graphics=SystemInfo.graphicsDeviceName+" / "+SystemInfo.graphicsDeviceType;
        Require(report.saveProtected,"Diagnostic save guard absent");
        Require(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"Real graphics device required");
        var car=FindAnyObjectByType<PrototypeCarController>(); Require(car!=null,"Car missing");
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var pause=FindAnyObjectByType<NeonPauseMenu>();
        if(pause!=null&&NeonPauseMenu.IsPaused)typeof(NeonPauseMenu).GetMethod("Resume",flags).Invoke(pause,null);
        var villa=car.GetComponent<VillaGarageTransition>(); if(villa!=null&&villa.InVilla)villa.LeaveVilla();
        var selection=car.GetComponent<VillaVehicleSelection>();
        Require(selection!=null && (bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",flags).Invoke(selection,new object[]{"bmw_m4_f82",false}),"BMW unavailable");
        report.vehicle=selection.ActiveVehicleId;
        var body=car.GetComponent<Rigidbody>();
        var streamer=FindAnyObjectByType<NeonWorldStreamer>(); Require(streamer!=null,"Streamer missing");
        var target=new GameObject("QA streaming focus"); streamer.player=target.transform;
        Time.timeScale=1f;
        var sun=RenderSettings.sun;
        if(sun!=null) { sun.transform.rotation=Quaternion.Euler(48,135,0);sun.color=new Color(1,.96f,.89f);sun.intensity=1.6f; }
        var positions=new[]{new Vector3(252.5f,.025f,620),new Vector3(3.5f,.025f,920),
            NeonAutobahnConnections.Driving(-2000,-1,false,.5f),NeonAutobahnConnections.Driving(1000,-1,true,.5f),
            new Vector3(1003.5f,.025f,1500),new Vector3(3.5f,.025f,12),
            NeonPhase5A3Highway.LanePoint(-930,-1,1),NeonPhase5A3Highway.LanePoint(-500,-1,1),
            new Vector3(996.5f,.025f,999),new Vector3(253.5f,.025f,600)};
        string[] names={"01-Innenstadt","02-Stadtverbindung","03-Auffahrt","04-Abfahrt","05-Landstrasse","06-Villa-Werkstatt","07-Tunnelportal","08-Tunnel","09-Chunkgrenze","10-Asphaltdetail"};
        for(int s=0;s<positions.Length;s++)
        {
            Vector3 p=positions[s]; target.transform.position=p;
            body.constraints=RigidbodyConstraints.FreezeAll;body.position=p+Vector3.up*.8f;
            body.rotation=Quaternion.identity;body.linearVelocity=body.angularVelocity=Vector3.zero;
            car.ClearDriverInput();car.EngineRunning=false;Physics.SyncTransforms();
            for(int f=0;f<35;f++)yield return null;
            if(!Baseline)for(int f=0;f<160;f++)yield return null;
            body.constraints=RigidbodyConstraints.FreezePositionX|RigidbodyConstraints.FreezePositionZ|RigidbodyConstraints.FreezeRotation;
            for(int f=0;f<35;f++)yield return new WaitForFixedUpdate();
            int contacts=0;foreach(var w in car.wheels)if(w?.collider!=null&&w.collider.GetGroundHit(out _))contacts++;
            report.wheelContacts+=contacts;
            bool road=false;
            foreach(var hit in Physics.RaycastAll(p+Vector3.up*1.5f,Vector3.down,3f))
                if(hit.collider.attachedRigidbody==null&&hit.normal.y>.7f)road=true;
            Require(road,"No supporting collider at "+names[s]);report.colliderChecks++;
            // Broad view and a separate low camera looking across the verge.
            Capture(names[s],p+new Vector3(8,3,-9),p+new Vector3(0,.4f,9));
            Capture(names[s]+"-Bodenkamera",p+new Vector3(8,.42f,-3),p+new Vector3(3,0,8));
            report.sites.Add(names[s]+": wheel contacts="+contacts+" position="+p);
            File.WriteAllText(Path.Combine(output,(Baseline?"Vorher":"Nachher")+"-Fortschritt.json"),JsonUtility.ToJson(report,true));
        }
    }
    public void Capture(string name, Vector3 eye, Vector3 aim)
    {
        var owner=new GameObject("Fixed acceptance camera");var cam=owner.AddComponent<Camera>();
        if(Camera.main!=null)cam.CopyFrom(Camera.main);
        cam.enabled=false;cam.nearClipPlane=.03f;cam.farClipPlane=1400;cam.fieldOfView=60;
        cam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye));
        var rt=new RenderTexture(1920,1080,24);var tex=new Texture2D(1920,1080,TextureFormat.RGB24,false);
        var previous=RenderTexture.active;
        try
        {
            cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,1920,1080),0,0);tex.Apply();
            File.WriteAllBytes(Path.Combine(output,Baseline?"Vorher":"Nachher",name+".png"),tex.EncodeToPNG());report.images++;
        }
        finally { cam.targetTexture=null;RenderTexture.active=previous;Destroy(rt);Destroy(tex);Destroy(owner); }
    }
    static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    void Finish(bool passed,string reason)
    {
        report.passed=passed;report.reason=reason;
        File.WriteAllText(Path.Combine(output,(Baseline?"Vorher":"Nachher")+"-QA.json"),JsonUtility.ToJson(report,true));
        Debug.Log("LANDSCAPE QA "+JsonUtility.ToJson(report));
        if(Completed!=null)Completed(passed?0:1);else Application.Quit(passed?0:1);
    }
}
