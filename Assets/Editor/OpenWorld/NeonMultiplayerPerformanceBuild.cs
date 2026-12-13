#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonMultiplayerPerformanceBuild
{
    public static void Run()
    {
        try
        {
            ValidateReader();NeonMultiplayerMotionValidation.Run();ValidateProxy();
            NeonOpenWorldEditor.BuildWindowsLz4();EditorApplication.Exit(0);
        }
        catch(Exception error){UnityEngine.Debug.LogException(error);EditorApplication.Exit(1);}
    }
    public static void RunScripts()
    {
        try
        {
            ValidateReader();NeonMultiplayerMotionValidation.Run();ValidateProxy();
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{NeonOpenWorldEditor.ScenePath},locationPathName="Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe",target=BuildTarget.StandaloneWindows64,options=BuildOptions.BuildScriptsOnly});
            if(result.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("Multiplayer scripts build failed");
            UnityEngine.Debug.Log("MP PERFORMANCE BUILD PASS");EditorApplication.Exit(0);
        }
        catch(Exception error){UnityEngine.Debug.LogException(error);EditorApplication.Exit(1);}
    }
    static void ValidateProxy()
    {
        var parent=new GameObject("Remote idle proxy validation");GameObject source=null;
        try
        {
            var asset=Resources.Load<GameObject>("GarageCharacter/sam-locomotion");Check(asset!=null,"Character source missing");
            source=UnityEngine.Object.Instantiate(asset,parent.transform,false);
            var animation=source.GetComponentInChildren<Animation>();
            if(animation!=null&&animation["Idle_Standing"]!=null){animation.Play("Idle_Standing");animation["Idle_Standing"].time=0;animation.Sample();animation.Stop();}
            NeonRemotePedestrianProxy.Capture(source);Check(NeonRemotePedestrianProxy.Ready,"Shared character could not be captured");
            var a=NeonRemotePedestrianProxy.Create(parent.transform);var b=NeonRemotePedestrianProxy.Create(parent.transform);
            Check(a.GetComponent<MeshFilter>().sharedMesh==b.GetComponent<MeshFilter>().sharedMesh,"Character geometry is not shared");
            Check(a.GetComponentsInChildren<SkinnedMeshRenderer>().Length==0&&a.GetComponentsInChildren<Collider>().Length==0,"Far character still skins or collides");
            var bounds=a.GetComponent<Renderer>().bounds;Check(bounds.size.y>.8f&&bounds.size.y<3,"Shared character scale is wrong: "+bounds.size);
            UnityEngine.Debug.Log("MP PROXY PASS: shared original character geometry, plausible height, no repeated skeleton or collider");
        }
        finally{UnityEngine.Object.DestroyImmediate(parent);}
    }
    static void Check(bool value,string reason){if(!value)throw new InvalidOperationException(reason);}
    static string Fixture(int count)
    {
        var json=new StringBuilder("{");
        for(int i=0;i<count;i++)
        {
            if(i>0)json.Append(',');json.Append('"').Append((i+1).ToString("x32")).Append("\":");
            json.Append(JsonUtility.ToJson(new NeonVillaPresence.Peer{uid="u"+i,name=i==0?"Fahrer \"Ä\" {test}":"Fahrer_"+i,vehicle="bmw_m4_f82",x=i*.5f,y=.8f,z=-17,updatedAt=1794217000000+i,appearance=i%5,ghost=i%4==0,drive=i%2==0?new NeonVillaPresence.DrivePose{vx=1.25f,vz=-7,pitch=2,roll=-1}:null}));
        }
        return json.Append('}').ToString();
    }
    static Dictionary<string,NeonVillaPresence.Peer> Old(string json,DataContractJsonSerializer serializer)
    {using var s=new MemoryStream(Encoding.UTF8.GetBytes(json));return serializer.ReadObject(s) as Dictionary<string,NeonVillaPresence.Peer>;}
    static void ValidateReader()
    {
        var reader=new NeonPresenceRoomReader();
        var serializer=new DataContractJsonSerializer(typeof(Dictionary<string,NeonVillaPresence.Peer>),new DataContractJsonSerializerSettings{UseSimpleDictionaryFormat=true});
        foreach(int count in new[]{0,1,7,32})
        {
            string fixture=Fixture(count);Check(reader.TryRead(fixture,out var parsed)&&parsed.Count==count,"Room size mismatch");
            var old=Old(fixture,serializer);foreach(var entry in old)
            {
                Check(JsonUtility.ToJson(entry.Value)==JsonUtility.ToJson(parsed[entry.Key]),"Pose changed while parsing");
                Check((entry.Value.drive==null)==(parsed[entry.Key].drive==null),"Walking/driving mode changed");
            }
        }
        const string peerKey="00000000000000000000000000000001";
        const string walking="\"uid\":\"walker\",\"name\":\"Fahrer \\\"drive\\\"\",\"vehicle\":\"\",\"x\":1,\"y\":0.8,\"z\":2,\"yaw\":0,\"updatedAt\":1794217000000";
        foreach(string drive in new[]{"",",\"drive\":null",",\"drive\":{}",",\"drive\":{\"vx\":1.25,\"vz\":-7}",",\"\\u0064rive\":{\"vx\":1.25}"})
        {
            string wire="{\""+peerKey+"\":{"+walking+drive+"}}";
            Check(reader.TryRead(wire,out var parsed)&&parsed.Count==1,"Firebase walking packet rejected");
            var old=Old(wire,serializer)[peerKey];var current=parsed[peerKey];
            Check((old.drive==null)==(current.drive==null),"Omitted/null drive became a car");
            Check(JsonUtility.ToJson(old)==JsonUtility.ToJson(current),"Optional Firebase fields changed");
        }
        Check(reader.TryRead("{\""+peerKey+"\":null}",out var removed)&&removed.Count==0,"Deleted peer materialized");
        Check(reader.TryRead(" null ",out var empty)&&empty.Count==0,"Empty room rejected");
        foreach(string invalid in new[]{"", "[]", "{", "{\"bad\":{}}",Fixture(33),Fixture(1)+"garbage",Fixture(1).Substring(0,80),"{\"00000000000000000000000000000001\":{},\"00000000000000000000000000000001\":{}}"})Check(!reader.TryRead(invalid,out _),"Malformed room accepted");
        string sample=Fixture(32);reader.TryRead(sample,out _);Old(sample,serializer);
        var timer=Stopwatch.StartNew();for(int i=0;i<200;i++)Old(sample,serializer);double oldMs=timer.Elapsed.TotalMilliseconds;
        timer.Restart();for(int i=0;i<200;i++)reader.TryRead(sample,out _);double nextMs=timer.Elapsed.TotalMilliseconds;
        Directory.CreateDirectory("Projektmaterial/Multiplayer-FPS-20261109");
        File.WriteAllText("Projektmaterial/Multiplayer-FPS-20261109/Parser-Tests.txt",$"PASS: 0/1/7/32 peers, escaped Unicode names, nested drive, appearance, ghost and timestamps unchanged; Firebase omitted/null/empty/populated/escaped drive fields preserve walking/driving mode; null peers skipped; malformed/oversized/duplicate envelopes rejected.\n200 x 32 peers: old={oldMs:F2} ms, native={nextMs:F2} ms. Editor microbenchmark, not game FPS.\n");
        UnityEngine.Debug.Log($"MP PARSER PASS old={oldMs:F2}ms native={nextMs:F2}ms");
    }
}
#endif
