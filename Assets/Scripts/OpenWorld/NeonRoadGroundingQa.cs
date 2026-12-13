using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Explicit opt-in Windows geometry/visual regression; never installed in ordinary play.</summary>
public sealed class NeonRoadGroundingQa : MonoBehaviour
{
    [Serializable] public sealed class Report
    {
        public bool passed, muted, saveProtected;
        public int chunks, roadBeds, faces, terrainSamples, horizontalHits, screenshots;
        public float maxGroundSeparation;
        public string reason, graphics;
    }
    public static void Check(Transform root,Report report)
    {
        foreach (MeshFilter bed in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (bed.name != NeonRoadGrounding.ChildName) continue;
            var source = bed.transform.parent.GetComponent<MeshFilter>();
            Require(source != null && NeonRoadGrounding.IsGroundRoad(source.name),"Road bed attached to a non-ground surface");
            Require(bed.GetComponent<Collider>() == null,"Visual road bed changed production collision");
            Require(source.GetComponent<MeshCollider>().sharedMesh == source.sharedMesh,"Road collider no longer matches original surface");
            Vector3[] v = bed.sharedMesh.vertices;
            Require(v.Length > 0 && v.Length%4 == 0,"Invalid road bed topology");
            // Use a temporary collider only for the independent horizontal gap probe.
            var probe = bed.gameObject.AddComponent<MeshCollider>(); probe.sharedMesh=bed.sharedMesh;
            try
            {
                for (int i=0;i<v.Length;i+=4)
                {
                    Vector3 a=bed.transform.TransformPoint(v[i]), ba=bed.transform.TransformPoint(v[i+1]);
                    Vector3 b=bed.transform.TransformPoint(v[i+2]), bb=bed.transform.TransformPoint(v[i+3]);
                    Require(Finite(a)&&Finite(ba)&&Finite(b)&&Finite(bb),"Nonfinite road bed vertex");
                    Require(Vector2.Distance(new Vector2(a.x,a.z),new Vector2(ba.x,ba.z))<.002f &&
                        Vector2.Distance(new Vector2(b.x,b.z),new Vector2(bb.x,bb.z))<.002f,"Road edge moved horizontally");
                    for(int s=0;s<=4;s++)
                    {
                        Vector3 foot=Vector3.Lerp(ba,bb,s*.25f);
                        float ground=OpenWorldLandscape.GroundSurfaceHeight(foot.x,foot.z);
                        float separation=foot.y-ground;
                        report.maxGroundSeparation=Mathf.Max(report.maxGroundSeparation,separation);
                        Require(separation<=-.015f,"Air gap remains beneath road bed: "+foot+" / "+separation);
                        report.terrainSamples++;
                    }
                    // A ray at half the former air gap must now hit the outer wall.
                    if (i%64==0)
                    {
                        Vector3 top=(a+b)*.5f, bottom=(ba+bb)*.5f;
                        float terrain=OpenWorldLandscape.GroundSurfaceHeight(top.x,top.z);
                        if(top.y-terrain>.04f)
                        {
                            Vector3 outward=Vector3.Cross(b-a,Vector3.up).normalized;
                            Vector3 middle=top; middle.y=(top.y+Mathf.Max(bottom.y,terrain))*.5f;
                            Require(probe.Raycast(new Ray(middle+outward*.15f,-outward),out _,.3f),"Open road side at "+middle);
                            report.horizontalHits++;
                        }
                    }
                    report.faces++;
                }
                report.roadBeds++;
            }
            finally { UnityEngine.Object.DestroyImmediate(probe); }
        }
    }
    static bool Finite(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);
    static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Application.isEditor || Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-road-grounding-qa")<0)return;
        new GameObject("Opt-in road ground contact QA").AddComponent<NeonRoadGroundingQa>();
    }
    Report report=new Report(); string output,previews; bool done;
    IEnumerator Start()
    {
        Application.runInBackground=true;
        string project=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.."));
        output=Path.Combine(project,"Projektmaterial","Strassen-Bodenanschluss");
        previews=Path.Combine(project,"Projektmaterial","Vorschauen","Strassen-Bodenanschluss");
        Directory.CreateDirectory(output);Directory.CreateDirectory(previews);
        IEnumerator work=Run();
        while(!done)
        {
            Exception error=null;bool more=false;object next=null;
            try{more=work.MoveNext();if(more)next=work.Current;}catch(Exception e){error=e;}
            if(error!=null){Finish(false,error.ToString());yield break;}
            if(!more)yield break;
            yield return next;
        }
    }
    IEnumerator Run()
    {
        for(int i=0;i<30;i++)yield return null;
        report.muted=NeonAudioOutput.TestMuted;report.saveProtected=NeonSaveSystem.IsDiagnosticRun;
        report.graphics=SystemInfo.graphicsDeviceName+" / "+SystemInfo.graphicsDeviceType;
        Require(report.muted&&report.saveProtected,"Mute or diagnostic save protection missing");
        Require(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"Rendered Windows player required");
        var streamer=FindAnyObjectByType<NeonWorldStreamer>();Require(streamer!=null,"World streamer missing");
        var car=FindAnyObjectByType<PrototypeCarController>();Require(car!=null,"Production car missing");
        car.GetComponent<Rigidbody>().constraints=RigidbodyConstraints.FreezeAll;
        Time.timeScale=1f;
        var target=new GameObject("Transient road QA streaming target");streamer.player=target.transform;
        Vector3[] sites={new Vector3(1007,0,1500),new Vector3(255,0,600),new Vector3(1146,0,1146),
            new Vector3(-4146,0,-2146),new Vector3(-1610,0,1410),new Vector3(1510,0,500),new Vector3(3500,0,3107),new Vector3(4993,0,-2500)};
        string[] names={"01-Gerade","02-Stadt","03-Kurvenverbinder","04-Region","05-Wohnstrasse","06-Pilot","07-Bergstrasse","08-Ring-Umgebung"};
        var checkedRoots=new HashSet<Transform>();
        for(int site=0;site<sites.Length;site++)
        {
            target.transform.position=sites[site]+Vector3.up*2f;
            Vector2Int cell=NeonWorldStreamer.Cell(sites[site]);
            string name=$"Chunk {cell.x:D2}-{cell.y:D2}";
            Transform root=null;
            for(int frame=0;frame<120;frame++)
            {
                yield return null;root=streamer.transform.Find(name);
                if(root!=null&&frame>=8)break;
            }
            Require(root!=null,"Streamed chunk missing: "+name);
            foreach(Transform loaded in streamer.transform)
                if(loaded.name.StartsWith("Chunk ")&&checkedRoots.Add(loaded))
                {Check(loaded,report);report.chunks++;}
            MeshFilter selected=null;int selectedFace=0;float best=float.PositiveInfinity;
            foreach(var bed in root.GetComponentsInChildren<MeshFilter>())
            {
                if(bed.name!=NeonRoadGrounding.ChildName)continue;
                Vector3[] v=bed.sharedMesh.vertices;
                for(int i=0;i<v.Length;i+=4)
                {
                    Vector3 a=bed.transform.TransformPoint(v[i]),b=bed.transform.TransformPoint(v[i+2]);
                    float distance=new Vector2((a.x+b.x)*.5f-sites[site].x,(a.z+b.z)*.5f-sites[site].z).sqrMagnitude;
                    if(distance<best){best=distance;selected=bed;selectedFace=i;}
                }
            }
            Require(selected!=null,"No supported road edge in "+name);
            Capture(selected,selectedFace,names[site],true);
            Capture(selected,selectedFace,names[site],false);
            File.WriteAllText(Path.Combine(output,"Windows-Zwischenstand.json"),JsonUtility.ToJson(report,true));
        }
        Require(report.roadBeds>=8&&report.horizontalHits>100&&report.screenshots==16,"Insufficient Windows coverage");
        Finish(true,"Production streaming, actual terrain contact, horizontal side-ray probes and paired before/after renders at eight map sites. Driving surfaces/colliders unchanged; no manual drive claimed.");
    }
    void Capture(MeshFilter bed,int index,string name,bool before)
    {
        Vector3[] v=bed.sharedMesh.vertices;
        Vector3 a=bed.transform.TransformPoint(v[index]),b=bed.transform.TransformPoint(v[index+2]);
        Vector3 tangent=(b-a).normalized,outward=Vector3.Cross(b-a,Vector3.up).normalized;
        Vector3 focus=(a+b)*.5f;
        var owner=new GameObject("Road edge comparison camera");var camera=owner.AddComponent<Camera>();
        if(Camera.main!=null)camera.CopyFrom(Camera.main);
        camera.enabled=false;camera.nearClipPlane=.02f;camera.farClipPlane=250f;camera.fieldOfView=60f;
        Vector3 eye=focus+outward*3.2f-tangent*2.3f+Vector3.up*.5f;
        camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(focus-Vector3.up*.08f-eye));
        var beds=FindObjectsByType<MeshFilter>();var hidden=new List<MeshRenderer>();
        if(before)foreach(var filter in beds)if(filter.name==NeonRoadGrounding.ChildName)
        {var renderer=filter.GetComponent<MeshRenderer>();if(renderer.enabled){renderer.enabled=false;hidden.Add(renderer);}}
        var target=new RenderTexture(1440,810,24);var texture=new Texture2D(1440,810,TextureFormat.RGB24,false);
        RenderTexture previous=RenderTexture.active;
        try
        {
            camera.targetTexture=target;camera.Render();RenderTexture.active=target;
            texture.ReadPixels(new Rect(0,0,1440,810),0,0);texture.Apply();
            File.WriteAllBytes(Path.Combine(previews,name+(before?"-Vorher":"-Nachher")+".png"),texture.EncodeToPNG());report.screenshots++;
        }
        finally
        {
            foreach(var renderer in hidden)if(renderer!=null)renderer.enabled=true;
            camera.targetTexture=null;RenderTexture.active=previous;Destroy(target);Destroy(texture);Destroy(owner);
        }
    }
    void Finish(bool passed,string reason)
    {
        done=true;report.passed=passed;report.reason=reason;
        File.WriteAllText(Path.Combine(output,"Windows-QA.json"),JsonUtility.ToJson(report,true));
        Debug.Log((passed?"ROAD GROUNDING WINDOWS PASS ":"ROAD GROUNDING WINDOWS FAIL ")+JsonUtility.ToJson(report));
        Application.Quit(passed?0:1);
    }
}
