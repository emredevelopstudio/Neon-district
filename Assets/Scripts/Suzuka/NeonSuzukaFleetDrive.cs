using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>Opt-in identical-input inspection of every included player vehicle.</summary>
public sealed class NeonSuzukaFleetDrive : MonoBehaviour
{
    static readonly string[] AllVehicles={"bmw","c63_coupe","bmw_m4_f82","bmw_m4_g82","bmw_m8_f92","porsche_911_turbo_s","porsche_911_gt2_rs","bugatti_chiron","lamborghini_svj"};
    [Serializable] sealed class Entry {public string vehicle,stage,report,error;public bool completed;}
    [Serializable] sealed class FleetReport
    {
        public bool finished,passed;public string currentVehicle,currentStage,startedUtc,finishedUtc;
        public int expectedVehicles,finishedVehicles;public float elapsedSeconds;
        public string method="Each stock vehicle: identical 100 km/h steering impulses and full service-brake stop, then one continuous 5807m Suzuka lap. Sport/automatic/ESP/TCS/ABS on; no nitro. Same path-following driver, 6 m/s2 corner target and 220 km/h straight ceiling for every car. No pose or velocity corrections during measured driving.";
        public List<Entry> entries=new List<Entry>();
    }
    readonly FleetReport report=new FleetReport();string output;double started;float nextSave;bool done;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Application.isEditor||Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-suzuka-fleet")<0)return;
        new GameObject("Suzuka all-vehicle opt-in inspection").AddComponent<NeonSuzukaFleetDrive>();
    }
    IEnumerator Start()
    {
        started=Time.realtimeSinceStartupAsDouble;report.startedUtc=DateTime.UtcNow.ToString("o");
        string[] vehicles=AllVehicles,args=Environment.GetCommandLineArgs();
        for(int i=0;i+1<args.Length;i++)
        {
            if(args[i]=="-neon-suzuka-fleet-output")output=args[i+1];
            if(args[i]=="-neon-suzuka-fleet-vehicles")vehicles=args[i+1].Split(',');
        }
        output=Path.GetFullPath(output??Path.Combine(Application.persistentDataPath,"Suzuka-Fleet"));Directory.CreateDirectory(output);
        report.expectedVehicles=vehicles.Length;Save();bool skipStartup=false;
        for(int i=0;i<vehicles.Length;i++)
        {
            string id=vehicles[i];report.currentVehicle=id;
            foreach(string stage in new[]{"Lenken-Bremsen","Runde"})
            {
                report.currentStage=stage;
                var entry=new Entry{vehicle=id,stage=stage};report.entries.Add(entry);
                string directory=Path.Combine(output,id,stage);entry.report=Path.Combine(directory,"Suzuka-GT2-Lap.json");Save();
                bool returned=false;
                var child=gameObject.AddComponent<NeonSuzukaLapDrive>();
                child.ConfigureFleet(id,directory,skipStartup,stage=="Lenken-Bremsen",$"{i+1}/{vehicles.Length} · ",
                    (success,error)=>{entry.completed=success;entry.error=error;returned=true;});
                while(!returned)yield return null;
                skipStartup=true;Save();yield return null;yield return null;
            }
            report.finishedVehicles++;Save();
        }
        report.finished=true;report.passed=report.entries.TrueForAll(e=>e.completed);report.finishedUtc=DateTime.UtcNow.ToString("o");
        done=true;Save();Debug.Log("SUZUKA FLEET FINISHED "+JsonUtility.ToJson(report));Application.Quit(report.passed?0:1);
    }
    void Update()
    {
        if(done||string.IsNullOrEmpty(output)||Time.unscaledTime<nextSave)return;
        nextSave=Time.unscaledTime+5;Save();
    }
    void Save()
    {
        report.elapsedSeconds=(float)(Time.realtimeSinceStartupAsDouble-started);
        File.WriteAllText(Path.Combine(output,"Fleet-Status.json"),JsonUtility.ToJson(report,true));
    }
}
