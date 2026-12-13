using System;
using System.IO;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    // Explicit command-line probe only; absent from every normal play session.
    [DefaultExecutionOrder(32000)]
    public sealed class CityPlayerCheck : MonoBehaviour
    {
        private double started;
        private bool done;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-livingCityCheck")>=0)
                new GameObject("Living City player check").AddComponent<CityPlayerCheck>();
        }
        private void Start() { started=Time.realtimeSinceStartupAsDouble; }
        private void LateUpdate()
        {
            if(done)return;
            var simulation=FindAnyObjectByType<CitySimulation>();
            var camera=Camera.main;
            // Framing-only probe: allow the ordinary visibility gate to populate
            // the junction outside the view, without force-spawning actors.
            if(camera!=null) camera.transform.rotation=Quaternion.LookRotation(Vector3.back);
            if(simulation!=null && simulation.Ready)
            {
                var signals=simulation.GetComponent<CitySignalPresentation>();
                int vehicles=0;foreach(var v in simulation.Vehicles)if(v!=null&&v.gameObject.activeSelf)vehicles++;
                int pedestrians=0;foreach(var p in simulation.Pedestrians)if(p!=null&&p.isActiveAndEnabled)pedestrians++;
                if(vehicles>=1 && pedestrians>=1 && signals!=null && signals.ReadyForTraffic && signals.HeadCount==8 &&
                   signals.UsesEnvironmentPhysics==CityEnvironmentBridge.Available)
                {
                    Finish(true,$"editor={Application.isEditor},vehicles={vehicles},pedestrians={pedestrians},heads={signals.HeadCount},shared_environment={signals.UsesEnvironmentPhysics},unity={Application.unityVersion}");
                    return;
                }
            }
            if(Time.realtimeSinceStartupAsDouble-started>90)
                Finish(false,simulation==null?"automatic traffic installer missing":simulation.Status+",vehicles="+simulation.Vehicles.Count+",pedestrians="+simulation.Pedestrians.Count);
        }
        private void Finish(bool pass,string detail)
        {
            if(done)return;done=true;
            string result="LIVING CITY PLAYER "+(pass?"PASS: ":"FAIL: ")+detail;
            string root=Application.isEditor?Path.GetFullPath("Projektmaterial/LivingCity"):
                Path.GetFullPath(Path.Combine(Application.dataPath,"../../../Projektmaterial/LivingCity"));
            Directory.CreateDirectory(root);File.WriteAllText(Path.Combine(root,"PlayerResult.txt"),result+Environment.NewLine);
            if(pass)Debug.Log(result);else Debug.LogError(result);
            Application.Quit(pass?0:1);
        }
    }
}
