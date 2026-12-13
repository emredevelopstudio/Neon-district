using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// City50 is an extension switch for the existing City40 modules, not another world.
public sealed class NeonCity50 : MonoBehaviour
{
    public const string DiagnosticProduct = "NeonDistrict-GraphicsPilot-20261102";
    public static bool Enabled {
        get {
#if NEON_CITY50_BASELINE
            return false;
#else
            // Diagnostic A/B only; the regular game cannot be switched by this flag.
            return !(Application.productName == DiagnosticProduct && HasFlag("-neon-city50-baseline"));
#endif
        }
    }
    public static bool HasFlag(string flag) => Array.IndexOf(Environment.GetCommandLineArgs(),flag)>=0;
    public static bool ProbeReady { get; private set; }
    public static double ProbeCaptureMs { get; private set; }
    private Transform owner;
    private readonly ReflectionProbe[] probes = new ReflectionProbe[2];
    private bool capturedNight;
    private int capturedRevision = -1;
    private RenderPipelineAsset capturedPipeline;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(NeonMapRebuildMode.Enabled)return;
        if(!Enabled || !NeonCity40.Enabled || SceneManager.GetActiveScene().path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        new GameObject("City50 local reflection controller").AddComponent<NeonCity50>();
    }
    private IEnumerator Start()
    {
        ProbeReady=HasFlag("-neon-city50-no-probe");
        if(ProbeReady)yield break;
        while(true)
        {
            var realm=GameObject.Find("City 4.0 public realm");
            if(realm==null) ProbeReady=false;
            if(realm!=null && owner!=realm.transform)
            {
                owner=realm.transform; ProbeReady=false;
                yield return new WaitForSecondsRealtime(2f);
                if(owner==null)continue;
                probes[0]=CreateProbe("Innenstadt local reflection",new Vector3(12f,3.2f,180f),
                    new Vector3(120f,36f,270f),65f);
                probes[1]=CreateProbe("Workshop local reflection",new Vector3(-28f,3f,-90f),
                    new Vector3(95f,25f,140f),75f);
                yield return CaptureUrbanReflection();
            }
            // Reuse the existing probe and resolution. A cached daytime city
            // must not stay in glass and paint after the player switches night.
            var lighting=FindFirstObjectByType<NeonCityLighting>();
            int revision=lighting!=null?lighting.EnvironmentRevision:0;
            if(probes[0]!=null&&(revision!=capturedRevision||capturedPipeline!=GraphicsSettings.currentRenderPipeline))yield return CaptureUrbanReflection();
            yield return new WaitForSecondsRealtime(.5f);
        }
    }

    ReflectionProbe CreateProbe(string name,Vector3 position,Vector3 size,float farClip)
    {
        var go=new GameObject(name);
        go.transform.SetParent(owner,false);
        go.transform.position=position;
        var probe=go.AddComponent<ReflectionProbe>();
        probe.mode=ReflectionProbeMode.Realtime;
        probe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;
        probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;
        probe.resolution=128;
        probe.hdr=true;
        probe.boxProjection=true;
        probe.size=size;
        probe.nearClipPlane=.3f;
        probe.farClipPlane=farClip;
        probe.shadowDistance=35f;
        probe.clearFlags=ReflectionProbeClearFlags.Skybox;
        probe.intensity=.55f;
        probe.blendDistance=12f;
        probe.importance=5;
        probe.cullingMask=~((1<<2)|(1<<5)|(1<<28));
        return probe;
    }

    private IEnumerator CaptureUrbanReflection()
    {
        var lighting=FindFirstObjectByType<NeonCityLighting>();
        capturedNight=lighting!=null&&lighting.IsNight;
        capturedRevision=lighting!=null?lighting.EnvironmentRevision:0;
        capturedPipeline=GraphicsSettings.currentRenderPipeline;
        ProbeReady=false;
        double start=Time.realtimeSinceStartupAsDouble;
        bool complete=true;
        foreach(var probe in probes)
        {
            if(probe==null){complete=false;break;}
            int renderId=NeonReflectionCaptureTelemetry.Request(probe,NeonReflectionCaptureTelemetry.Owner.City);
            while(probe!=null&&capturedPipeline==GraphicsSettings.currentRenderPipeline&&
                (lighting==null||capturedRevision==lighting.EnvironmentRevision)&&
                !probe.IsFinishedRendering(renderId)&&Time.realtimeSinceStartupAsDouble-start<25d)yield return null;
            complete&=probe!=null&&probe.IsFinishedRendering(renderId);
        }
        ProbeCaptureMs=(Time.realtimeSinceStartupAsDouble-start)*1000d;
        ProbeReady=complete&&capturedPipeline==GraphicsSettings.currentRenderPipeline&&
            (lighting==null||capturedRevision==lighting.EnvironmentRevision);
        if(!ProbeReady)capturedRevision=-1;
        Debug.Log($"CITY50 PROBE: ready={ProbeReady}; night={capturedNight}; resolution=128; captureMs={ProbeCaptureMs:F2}; two bounded local geometry captures; on chunk creation or day/night change only; time-sliced");
    }
}
