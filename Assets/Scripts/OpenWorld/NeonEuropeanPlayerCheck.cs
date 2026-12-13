using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in Windows integration smoke check; normal play is unchanged.
public sealed class NeonEuropeanPlayerCheck : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Application.isEditor||Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-european-smoke")<0)return;
        Application.runInBackground=true;new GameObject("European roads player check").AddComponent<NeonEuropeanPlayerCheck>();
    }
    private IEnumerator Start()
    {
        for(int i=0;i<20;i++)yield return null;
        yield return new WaitForSecondsRealtime(1f);
        bool pass=false;string error=null;
        try
        {
            Check(SceneManager.GetActiveScene().path=="Assets/OpenWorld/NeonDistrictOpenWorld.unity","regular scene missing");
            Type save=Type.GetType("NeonSaveSystem, Assembly-CSharp"),audio=Type.GetType("NeonAudioOutput, Assembly-CSharp");
            Check(save!=null&&(bool)save.GetProperty("IsDiagnosticRun").GetValue(null),"save protection missing");
            Check(audio!=null&&(bool)audio.GetProperty("TestMuted").GetValue(null),"test audio mute missing");
            Check(FindAnyObjectByType<PrototypeCarController>()!=null&&FindAnyObjectByType<NeonWorldStreamer>()!=null,"existing vehicle/world missing");
            var gps=new NeonGpsRoute();
            Check(gps.Calculate(new Vector3(3.5f,.825f,80),new Vector2(3.5f,200),NeonGpsRoute.TargetLevel.Ground),"live shared GPS route unavailable");
            int arrows=0;foreach(var filter in FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
                if(filter.name=="European traffic direction arrows"&&filter.sharedMesh!=null&&filter.sharedMesh.vertexCount>0)arrows++;
            Check(arrows>0,"corrected road markings not instantiated");
            foreach(string name in new[]{"NeonWorldMap","NeonRingCircuit","NeonVillaCityWindow","NeonVillaRoofAccess","NeonWorkshopDyno"})
                Check(Type.GetType(name+", Assembly-CSharp")!=null,"existing feature missing: "+name);
            int ringRoads=0;foreach(var road in NeonEuropeanRoadNetwork.Shared.Roads)if(road.SourceId.StartsWith("neon-ring:",StringComparison.Ordinal))ringRoads++;
            Check(ringRoads>=5,"existing Ring road sources missing");
            Debug.Log("EUROPEAN WINDOWS PLAYER PASS: regular scene, live corrected markings/GPS, Ring, villa/map/workshop types, audio mute and save protection; no manual driving claim");pass=true;
        }
        catch(Exception e){error=e.ToString();Debug.LogError("EUROPEAN WINDOWS PLAYER FAIL: "+error);}
        string project=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.."));
        string folder=Path.Combine(project,"Projektmaterial","StrassenIntegration-20261103");Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder,"Windows-Spielstart.txt"),pass?"PASS: live scene, road markings/GPS and retained features; muted, diagnostic save protection.\n":error);
        if(pass)
        {
            string previews=Path.Combine(project,"Projektmaterial","Vorschauen");Directory.CreateDirectory(previews);
            ScreenCapture.CaptureScreenshot(Path.Combine(previews,"StrassenIntegration-Spielstart.png"));
            yield return new WaitForEndOfFrame();yield return null;
        }
        Application.Quit(pass?0:1);
    }
    private static void Check(bool value,string message){if(!value)throw new InvalidOperationException(message);}
}
