#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NeonRankedBuild
{
    [Serializable] private sealed class Gate { public Vector3 position,forward,right; public double station; }
    [Serializable] private sealed class Track
    {
        public string course,geometryHash,physicsHash;
        public float width; public double length;
        public int laps=1;
        public bool sprint;
        public Vector3[] points;
        public double[] stations;
        public Gate[] gates;
    }
    [Serializable] private sealed class Vehicle { public string id; public float maxSpeed=155; }
    [Serializable] private sealed class Manifest { public int version=3,tickRate=100; public List<Track> tracks=new List<Track>(); public List<Vehicle> vehicles=new List<Vehicle>(); }
    private static double Distance(Vector3 a,Vector3 b){double x=(double)b.x-a.x,y=(double)b.y-a.y,z=(double)b.z-a.z;return Math.Sqrt(x*x+y*y+z*z);}
    private static string SourceHash(params string[] paths)
    {
        using(var bytes=new MemoryStream())
        {foreach(string path in paths){byte[] data=System.Text.Encoding.UTF8.GetBytes(path+"\n"+File.ReadAllText(path).Replace("\r\n","\n"));bytes.Write(data,0,data.Length);bytes.WriteByte(0);}
         using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes.ToArray())).Replace("-","").ToLowerInvariant();}
    }
    private static string PhysicsHash()=>SourceHash("Assets/Scripts/PrototypeCarController.cs","Assets/Scripts/NeonVehicleCalibration.cs",
        "Assets/Scripts/VehicleTuning.cs","Assets/Scripts/NeonVehicleContactStability.cs","ProjectSettings/DynamicsManager.asset","ProjectSettings/TimeManager.asset");
    private static Track Survey(string course,float width,int count,Func<float,Vector3> point,float length,int gates,IReadOnlyList<Vector3> actualVertices=null)
    {
        if(actualVertices!=null)count=actualVertices.Count-1;
        var t=new Track{course=course,width=width,length=length,points=new Vector3[count+1],stations=new double[count+1],gates=new Gate[gates]};
        t.physicsHash=PhysicsHash();
        t.geometryHash=course.StartsWith("ridge.")?SourceHash("Assets/Scripts/NeonRidge/NeonRidgeCircuit.cs","Assets/Scripts/NeonRidge/NeonRidgeEnvironment.cs"):
            course.StartsWith("ring.")?SourceHash("Assets/Scripts/NeonRing/NeonRingCircuit.cs","Assets/Scripts/NeonRing/NeonRingEnvironment.cs"):
            SourceHash("Assets/Scripts/Suzuka/NeonSuzukaCircuit.cs","Assets/Scripts/Suzuka/NeonSuzukaScenery.cs","Assets/Scripts/Suzuka/NeonSuzukaEarthworks.cs");
        for(int i=0;i<=count;i++){t.points[i]=actualVertices!=null?actualVertices[i]:point(length*i/count);if(i>0)t.stations[i]=t.stations[i-1]+Distance(t.points[i-1],t.points[i]);}
        t.length=t.stations[count];
        for(int i=0;i<gates;i++)
        {
            float s=length*i/gates;Vector3 f=Vector3.ProjectOnPlane(point(s+1)-point(s-1),Vector3.up).normalized;
            Vector3 position=point(s);double nearest=double.MaxValue,station=0;
            for(int n=0;n<count;n++)
            {Vector3 d=t.points[n+1]-t.points[n];double u=Math.Max(0,Math.Min(1,Vector3.Dot(position-t.points[n],d)/d.sqrMagnitude));
             double error=Distance(position,Vector3.Lerp(t.points[n],t.points[n+1],(float)u));
             if(error<nearest){nearest=error;station=t.stations[n]+u*(t.stations[n+1]-t.stations[n]);}}
            t.gates[i]=new Gate{position=position,forward=f,right=Vector3.Cross(Vector3.up,f),station=i==0?0:station};
        }
        return t;
    }
    public static void ExportAndValidate()
    {
        var manifest=new Manifest();
        manifest.tracks.Add(Survey("ring.lap",7.3f,2400,NeonRingCircuit.Point,NeonRingCircuit.Length,168,NeonRingCircuit.Centerline));
        manifest.tracks.Add(Survey("suzuka.lap",8.1f,3000,NeonSuzukaCircuit.Point,NeonSuzukaCircuit.Length,168,NeonSuzukaCircuit.Centerline));
        var root=new GameObject("Ranked geometry export");
        try
        {
            var ridge=root.AddComponent<NeonRidgeCircuit>();ridge.Build(null,new Vector3(0,2500,0));
            Func<float,Vector3> point=s=>{float u=Mathf.Repeat(s,NeonRidgeCircuit.Samples);int i=(int)u;return Vector3.Lerp(ridge.Point(i),ridge.Point(i+1),u-i);};
            foreach(string course in new[]{"ridge.lap","ridge.race.1","ridge.race.3","ridge.race.5","ridge.race.10"})
            {
                var track=Survey(course,6.1f,720,point,720,120);track.laps=course=="ridge.lap"?1:int.Parse(course.Substring(11));manifest.tracks.Add(track);
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
        EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
        var car=UnityEngine.Object.FindAnyObjectByType<PrototypeCarController>();
        if(car!=null)
        {
            Vector3 origin=car.transform.position,f=Vector3.ProjectOnPlane(car.transform.forward,Vector3.up).normalized;
            var trial=new Track{course="trial",width=6.5f,length=54,sprint=true,points=new[]{origin+f,origin+f*55},stations=new[]{0d,54d},gates=new Gate[4]};
            trial.physicsHash=PhysicsHash();trial.geometryHash=SourceHash("Assets/Scripts/PrototypeTimeTrial.cs");
            float[] distances={1,15,35,55};for(int i=0;i<4;i++)trial.gates[i]=new Gate{position=origin+f*distances[i],forward=f,right=Vector3.Cross(Vector3.up,f),station=distances[i]-1};
            manifest.tracks.Add(trial);
        }
        foreach(string id in GarageVehicleCollection.StandardFleetIds)
        {NeonVehicleCalibration.TryForVehicle(id,out var calibration);manifest.vehicles.Add(new Vehicle{id=id,maxSpeed=calibration!=null?(calibration.eliteTopSpeedKmh+20)/3.6f:155});}
        Directory.CreateDirectory("Firebase/functions");
        File.WriteAllText("Firebase/functions/tracks.json",JsonUtility.ToJson(manifest));
        ValidateRules();
        Debug.Log("NEON RANKED GEOMETRY AND RULES PASS");
    }
    private static void Require(bool value,string message){if(!value)throw new Exception(message);}
    private static void ValidateRules()
    {
        var rules=new NeonLapRules();
        rules.Sample(Vector3.zero,0,1000,0,100,true);
        rules.Sample(Vector3.right,1,1000,1,100.1,true);
        Require(rules.Penalty==0,"Single wheel tolerance failed");
        for(int i=1;i<=20;i++)rules.Sample(Vector3.right*(i+1),i+1,1000,4,100.1+i*.1,true);
        Require(rules.Penalty==3,"One ordinary excursion must total three seconds");
        rules.Reset();Require(rules.Penalty==0&&!rules.Invalid,"Restart failed");
        rules.Sample(Vector3.zero,0,1000,0,200,true);rules.Sample(Vector3.right*500,500,1000,0,200.1,true);
        Require(rules.Invalid,"Teleport accepted");
        var old=new NeonRaceLeaderboard.State();
        Require(NeonRaceLeaderboard.AddScored(old,"suzuka.lap","bmw_m4_f82",100.125,2,"bmw_m4_f82-A-Arcade"),"Scored time refused");
        Require(old.results[0].milliseconds==102125&&old.results[0].rawMilliseconds==100125&&NeonRaceLeaderboard.Validate(old),"Penalty addition / save validation failed");
        Require(!NeonRaceLeaderboard.AddScored(old,"suzuka.lap","bmw_m4_f82",101,2,"bmw_m4_f82-A-Arcade"),"Slower best replaced record");
        Require(NeonRaceLeaderboard.Time(62125)=="01:02.125","Clock format failed");
        var gates=new NeonRingTiming.Gate[6];for(int i=0;i<6;i++)gates[i]=new NeonRingTiming.Gate(new Vector3(0,0,i*20),Vector3.forward);
        var timer=new NeonRingTiming(gates);timer.BeginFromGrid(1);timer.AddPenalty(2);timer.Reset();Require(timer.Penalty==0&&!timer.Started,"Restart retained timing");
        var legacy=new NeonRaceLeaderboard.State();legacy.results.Add(new NeonRaceLeaderboard.Result{driver=legacy.driver,course="suzuka.lap",vehicle="bmw_m4_f82",milliseconds=90000});
        Require(NeonRaceLeaderboard.Validate(legacy),"Legacy save rejected");
        Directory.CreateDirectory("Projektmaterial/Rundenwertung");
        File.WriteAllText("Projektmaterial/Rundenwertung/Editor-Tests.txt","PASS: wheel tolerance; excursion aggregation; reset; teleport rejection; raw+penalty; best-only; legacy save; millisecond format.\n");
    }
    public static void Build()
    {
        try
        {
            ExportAndValidate();
            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},locationPathName="Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe",target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
            File.WriteAllText("Projektmaterial/Rundenwertung/Windows-Build.txt",$"{result.summary.result}; errors={result.summary.totalErrors}; warnings={result.summary.totalWarnings}; seconds={result.summary.totalTime.TotalSeconds:F1}");
            EditorApplication.Exit(result.summary.result==BuildResult.Succeeded?0:1);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
#endif
