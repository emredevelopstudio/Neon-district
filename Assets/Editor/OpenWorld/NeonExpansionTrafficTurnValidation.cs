#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Text;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonExpansionTrafficTurnValidation
{
    const string Key="NeonDistrict.Expansion.TurnAcceptance";
    static NeonExpansionTrafficTurnValidation(){EditorApplication.playModeStateChanged+=State;}
    public static void Run()
    {
        try
        {
            NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            Physics.simulationMode=SimulationMode.FixedUpdate;
            var root=new GameObject("Actual alley and original four-cell junction support");
            foreach(var c in new[]{new Vector2Int(3,3),new Vector2Int(4,3),new Vector2Int(3,4),new Vector2Int(4,4)})
                NeonOpenWorldRoads.BuildChunk(root.transform,c.x,c.y,NeonRoadSurface.Shared,NeonRoadSurface.WhitePaint);
            var work=OpenWorldLandscape.BuildExpansion(root.transform,4,4);
            try{while(work.MoveNext()){}}finally{(work as IDisposable)?.Dispose();}
            var world=new GameObject("Turn acceptance traffic").AddComponent<CityWorldTraffic>();world.AutomaticPopulation=false;
            SessionState.SetBool(Key,true);EditorApplication.isPlaying=true;
        }
        catch(Exception error){Finish(false,error.ToString());}
    }
    static void State(PlayModeStateChange state)
    {
        if(state==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool(Key,false))
            new GameObject("Actual NPC corner-driving acceptance").AddComponent<NeonExpansionTrafficTurnProbe>();
    }
    public static void Finish(bool passed,string detail)
    {
        Directory.CreateDirectory(NeonDistrictExpansionBuild.Output);
        File.WriteAllText(NeonDistrictExpansionBuild.Output+"/KI-Abbiegen-Ergebnis.txt",$"Passed={passed}\n{detail}\n");
        Debug.Log("EXPANSION NPC CORNER "+(passed?"PASS ":"FAIL ")+detail);
        SessionState.SetBool(Key,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);
        NeonEditorTestPlayerPrefs.ClearMemory();Time.timeScale=1;
        EditorApplication.Exit(passed?0:1);
    }
}
public sealed class NeonExpansionTrafficTurnProbe:MonoBehaviour
{
    IEnumerator Start()
    {
        for(int frame=0;frame<8;frame++)yield return null;
        var world=FindAnyObjectByType<CityWorldTraffic>();world.AutomaticPopulation=false;Physics.SyncTransforms();
        string[] ids={"infill-loop:expansion:4:4:0:0:1","infill-loop:expansion:4:4:0:1:4"};
        var cars=new CityWorldTrafficDriver[2];var missing=new int[2];var grounded=new int[2];int samples=0;
        int variant=0;
        for(int v=0;v<64;v++)if(CityVehicleConfiguration.For(v)?.ResourceId=="traffic_toyota_yaris"){variant=v;break;}
        for(int i=0;i<2;i++)
        {
            var lane=world.Lanes.Find(value=>value.Id==ids[i]);
            if(lane==null||!world.TrySpawnOnLane(lane,lane.Length-55,variant))
            {NeonExpansionTrafficTurnValidation.Finish(false,"Could not spawn actual NPC lane "+ids[i]);yield break;}
            cars[i]=world.Vehicles[world.Vehicles.Count-1];
        }
        // Fixed 20-ms vehicle steps remain unchanged. Accelerated simulation
        // shortens this editor regression; the Windows car drives run at 1x.
        Time.timeScale=4;float start=Time.time,deadline=start+25;
        while(Time.time<deadline)
        {
            yield return new WaitForFixedUpdate();if(Time.time-start<1)continue;samples++;
            for(int i=0;i<2;i++)
            {
                if(cars[i].Motor.GroundedWheels>=3)grounded[i]++;
                var p=cars[i].transform.position;p.y=cars[i].Route.Sample(cars[i].Progress).y;
                if(!world.RoadAt(p))missing[i]++;
            }
        }
        bool passed=true;var csv=new StringBuilder("lane;metres;roadMissing;grounded;samples;maxLateral;collisions;changedLeg;finished\n");
        for(int i=0;i<2;i++)
        {
            var car=cars[i];bool changed=car.Route.Id!=ids[i];
            passed&=car.Travelled>60&&missing[i]==0&&grounded[i]>=samples*.90f&&car.CollisionCount==0&&changed&&!car.Finished;
            csv.AppendLine(FormattableString.Invariant($"{ids[i]};{car.Travelled:F2};{missing[i]};{grounded[i]};{samples};{car.MaxLateralError:F3};{car.CollisionCount};{changed};{car.Finished}"));
        }
        File.WriteAllText(NeonDistrictExpansionBuild.Output+"/KI-Abbiegen-Fahrten.csv",csv.ToString());
        NeonExpansionTrafficTurnValidation.Finish(passed,"Actual Yaris motor, WheelColliders, generated six-metre alley and original grid; both directions; 25 simulated seconds at 4x, fixedDeltaTime unchanged. See KI-Abbiegen-Fahrten.csv.");
    }
}
#endif
