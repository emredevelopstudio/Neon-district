using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Streams the circuit as one continuous collider island, independently of the kilometre ground chunks.</summary>
public sealed class NeonRingRuntime : MonoBehaviour
{
    public static NeonRingRuntime Instance { get; private set; }
    public NeonRingCircuit Circuit { get; private set; }
    public bool EnvironmentReady => environment != null && environment.Built;
    public bool EnvironmentLoading { get; private set; }
    private NeonRingEnvironment environment;
    private Coroutine environmentRoutine;
    private NeonWorldStreamer streamer;
    private GameObject track;
    private float retryAfter;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState() { Instance = null; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= Install; SceneManager.sceneLoaded += Install;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallInitial() { Install(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
    private static void Install(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponentInChildren<NeonRingRuntime>(true) != null) return;
        var go = new GameObject("Neon Ring streaming service"); SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<NeonRingRuntime>();
        foreach (var car in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if (car.gameObject.scene == scene && car.GetComponent<NeonRingSession>() == null) car.gameObject.AddComponent<NeonRingSession>();
    }
    private void Awake() { Instance = this; }
    private void Update()
    {
        if (streamer == null) streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer == null || streamer.player == null) return;
        if (track != null && NeonWorldLoading.IsLoading) return;
        Vector3 p = streamer.ObservationTarget.position;
        if (DefersAutomaticStreamingForSuzuka(p, NeonSuzukaRuntime.Instance != null && NeonSuzukaRuntime.Instance.Circuit != null)) return;
        if (NeonRingSite.Contains(p, 1300f)) EnsureAvailable();
        else if (track != null && !NeonRingSite.Contains(p, 1700f))
        { UnloadTrack(); }
    }
    public static bool EnsureAvailable()
    {
        if (Instance == null) return false;
        return Instance.LoadTrack();
    }
    public static bool DefersAutomaticStreamingForSuzuka(Vector3 position, bool suzukaLoaded)
    {
        if (!suzukaLoaded) return false;
        NeonSuzukaCircuit.Nearest(position, out float station, out float lateral);
        return Mathf.Abs(lateral) <= 35f && Mathf.Abs(position.y - NeonSuzukaCircuit.Point(station).y) <= 150f;
    }
    private bool LoadTrack()
    {
        if (Circuit != null) return true;
        if (Time.unscaledTime < retryAfter) return false;
        if (streamer == null) streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer == null) return false;
        try
        {
            track = new GameObject("Neon Ring Circuit 1.0"); track.transform.SetParent(transform, false);
            var loadWatch=System.Diagnostics.Stopwatch.StartNew();
            Circuit = track.AddComponent<NeonRingCircuit>(); Circuit.Build(streamer.roadMaterial);
            // Course, pits and approach share the street asphalt. The circuit
            // keeps its own curb submeshes, collision and timing geometry.
            double coreMilliseconds=loadWatch.Elapsed.TotalMilliseconds;loadWatch.Stop();
            Physics.SyncTransforms();
            environment=track.AddComponent<NeonRingEnvironment>();EnvironmentLoading=true;
            environmentRoutine=StartCoroutine(BuildEnvironment(environment));
            Debug.Log($"NEON RING LOAD coreMs={coreMilliseconds:F2} environment=staged terrainCacheClones={NeonRingTerrainCache.CloneCount}");
            return true;
        }
        catch (System.Exception e)
        {
            Debug.LogError("Neon Ring construction failed: " + e);
            UnloadTrack();retryAfter = Time.unscaledTime + 5f;
            return false;
        }
    }
    private IEnumerator BuildEnvironment(NeonRingEnvironment target)
    {
        // Keep the immediate continuous road collider and the first scenery stage in separate frames.
        yield return null;
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        var stageWatch=new System.Diagnostics.Stopwatch();
        double totalMilliseconds=0d,maxMilliseconds=0d;int stages=0;
        IEnumerator steps=target.BuildStaged(Circuit);
        try
        {
            while(target!=null && track!=null)
            {
                bool more=false;object next=null;System.Exception failure=null;
                stageWatch.Restart();
                try{more=steps.MoveNext();if(more)next=steps.Current;}
                catch(System.Exception e){failure=e;}
                stageWatch.Stop();double milliseconds=stageWatch.Elapsed.TotalMilliseconds;
                totalMilliseconds+=milliseconds;maxMilliseconds=System.Math.Max(maxMilliseconds,milliseconds);stages++;
                if(failure!=null){Debug.LogError("Neon Ring scenery construction failed; continuous road remains available: "+failure);yield break;}
                if(!more)break;
                yield return next;
            }
            if(target!=null && target.Built)
            {
                Physics.SyncTransforms();
                Debug.Log($"NEON RING ENVIRONMENT LOAD elapsedMs={elapsed.Elapsed.TotalMilliseconds:F2} cpuMs={totalMilliseconds:F2} maxStageMs={maxMilliseconds:F2} stages={stages} terrainCacheClones={NeonRingTerrainCache.CloneCount}");
            }
        }
        finally
        {
            if(steps is System.IDisposable disposable)disposable.Dispose();
            EnvironmentLoading=false;environmentRoutine=null;
        }
    }
    private void UnloadTrack()
    {
        if(environmentRoutine!=null)StopCoroutine(environmentRoutine);
        environmentRoutine=null;EnvironmentLoading=false;environment=null;
        if(track!=null)Destroy(track);track=null;Circuit=null;
    }
    private void OnDestroy()
    {
        if(environmentRoutine!=null)StopCoroutine(environmentRoutine);
        if (Instance == this) Instance = null;
    }
}
