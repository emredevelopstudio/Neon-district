#if NEON_CAREER_QA && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NeonDistrict.LivingCity;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

internal sealed class NeonCareerWindowsQa : MonoBehaviour
{
    NeonPerformanceHitchTrace trace;
    NeonWorldStreamer streamer;
    NeonInstancedGrass grass;
    PrototypeCarController car;
    CityWorldTraffic traffic;
    CityWorldTrafficDriver witness;
    Vector3 lastNpcPosition;
    float drivenByNpc;
    bool measuring;
    bool beganTrace;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        if (!NeonCareerTestFiles.Isolated) return;
        var go = new GameObject("Windows career verification");
        DontDestroyOnLoad(go);
        go.AddComponent<NeonCareerWindowsQa>();
    }

    IEnumerator Start()
    {
        Application.runInBackground = true;
        string output = NeonCareerTestFiles.DirectoryPath;
        Directory.CreateDirectory(output);
        if (!NeonCareerTestFiles.Story && !NeonCareerTestFiles.ChapterThree) trace = new NeonPerformanceHitchTrace();
        var stack = new Stack<IEnumerator>();
        stack.Push(Exercise());
        Exception failure = null;
        while (stack.Count > 0)
        {
            var current = stack.Peek();
            bool next;
            try { next = current.MoveNext(); }
            catch (Exception ex) { failure = ex; break; }
            if (!next) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
            if (current.Current is IEnumerator nested) stack.Push(nested);
            else yield return current.Current;
        }
        measuring = false;
        while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
        if (beganTrace)
        {
            var summary = trace.End("Ausfahrt");
            trace.WriteAll(output);
            File.WriteAllText(Path.Combine(output,"Frames.json"),JsonUtility.ToJson(summary,true));
        }
        trace?.Dispose();
        string result = failure == null ? "PASS" : failure.ToString();
        string trafficSummary = NeonCareerTestFiles.ChapterThree ? "Konvoifahrt.csv" : $"NPC {drivenByNpc:F1} m";
        File.WriteAllText(Path.Combine(output,"Ergebnis.txt"), result + "\n" +
            $"{Screen.width}x{Screen.height} · {SystemInfo.graphicsDeviceName} · {QualitySettings.names[QualitySettings.GetQualityLevel()]} · {trafficSummary}\n" +
            $"URP renderScale {(GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset)?.renderScale:F2} · {SystemInfo.graphicsDeviceType}");
        if (failure != null) Debug.LogException(failure);
        Debug.Log("CAREER WINDOWS " + result);
        Application.Quit(failure == null ? 0 : 1);
    }

    IEnumerator Exercise()
    {
        double deadline = Time.realtimeSinceStartupAsDouble + 400;
        NeonPauseMenu menu;
        while ((menu=FindFirstObjectByType<NeonPauseMenu>())==null || !menu.MainMenuOpen || !NeonStartupFlow.MenuCanStart)
        {
            if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException("Hauptmenü");
            yield return null;
        }
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-night-story-fixture") >= 0)
        {
            yield return NeonSceneAwakens.CheckNightCareer(menu);
            yield break;
        }
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-side-c-fixture") >= 0)
        {
            yield return NeonEastGateProbe.RunSideC(menu);
            yield break;
        }
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-east-gate-fixture") >= 0)
        {
            yield return NeonEastGateProbe.Run(menu);
            yield break;
        }
        if (NeonCareerTestFiles.ChapterThree)
        {
            yield return NeonChapterThreeDriveProbe.Play(menu);
            yield break;
        }
        if (NeonSaveSystem.IsDiagnosticRun || NeonSaveSystem.Instance.HasValidSave)
            throw new InvalidOperationException("Neuer isolierter Spielstand erforderlich");
        menu.SendMessage("LoadGarageSave");
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-starter-home-check") >= 0)
        {
            yield return NeonStarterHomeWalkProbe.Run();
            yield break;
        }
        while (NeonFirstDrive.Active == null)
        {
            if (NeonWorldLoading.Error != null || Time.realtimeSinceStartupAsDouble > deadline)
                throw new InvalidOperationException(NeonWorldLoading.Error ?? "Startzeit überschritten");
            yield return null;
        }
        car=FindFirstObjectByType<PrototypeCarController>();
        var map=FindFirstObjectByType<NeonWorldMap>();
        var garage=NeonSaveSystem.LocalGarage;
        if (garage==null || garage.Credits!=6000 || !garage.OwnedVehicleIds.SequenceEqual(new[]{"bmw"}) ||
            !map.FirstDriveWaypoint || !NeonWorldShaderWarmup.Ready || NeonWorldShaderWarmup.LastNativeMissingBanks!=0 ||
            NeonWorldLoading.LastReleaseMissing!=0)
            throw new InvalidOperationException("Startbesitz, GPS oder Weltvorbereitung unvollständig");
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-chapter3-places") >= 0)
        {
            yield return NeonChapterThreePlaceProbe.Run(car, map);
            yield break;
        }
        if (NeonCareerTestFiles.Story)
        {
            if (!car.GetComponent<GarageFirstPerson>().TryEnterNearbyVehicle(false)) throw new InvalidOperationException("Einstieg");
            yield return NeonNightRunProbe.Exercise(car);
            yield break;
        }
        streamer=FindFirstObjectByType<NeonWorldStreamer>();
        grass=FindObjectsByType<NeonInstancedGrass>(FindObjectsSortMode.None).First(g=>!g.IsLocalSurface);
        traffic=FindFirstObjectByType<CityWorldTraffic>();
        trace.Begin();
        beganTrace=measuring=true;
        yield return NeonTerraceDriveProbe.Drive(car,map);
        measuring=false;
        if (drivenByNpc < 6) throw new InvalidOperationException("Straßenverkehr ohne bestätigte Bewegung");
    }

    void LateUpdate()
    {
        if (!measuring) return;
        trace.Capture(streamer,grass,car.transform.position,-1,-1);
        if (traffic==null || traffic.Vehicles.Count==0) return;
        var vehicle=traffic.Vehicles[0];
        if (vehicle==null) return;
        var p=vehicle.transform.position;
        if (vehicle==witness)
        {
            float step=Vector3.Distance(p,lastNpcPosition);
            if(step<3) drivenByNpc+=step;
        }
        witness=vehicle;
        lastNpcPosition=p;
    }
}
#endif
