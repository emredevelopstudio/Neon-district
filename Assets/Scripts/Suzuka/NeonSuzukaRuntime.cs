using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Owns the connected eastern circuit extension independently of the original kilometre grid.</summary>
public sealed class NeonSuzukaRuntime : MonoBehaviour
{
    public static NeonSuzukaRuntime Instance { get; private set; }
    public NeonSuzukaCircuit Circuit { get; private set; }
    public NeonInstancedGrass Grass { get; private set; }
    public NeonSuzukaMeadowTrees Trees { get; private set; }
    public bool TreesReady => Trees!=null&&Trees.Ready;
    public bool Ready => Circuit!=null&&Circuit.Built&&Grass!=null;
    NeonWorldStreamer streamer;GameObject track;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]static void ResetState(){Instance=null;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]static void Register(){SceneManager.sceneLoaded-=Install;SceneManager.sceneLoaded+=Install;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]static void Initial()=>Install(SceneManager.GetActiveScene(),LoadSceneMode.Single);
    static void Install(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity"||Instance!=null)return;
        var go=new GameObject("Suzuka eastern circuit streaming");SceneManager.MoveGameObjectToScene(go,scene);go.AddComponent<NeonSuzukaRuntime>();
    }
    void Awake(){Instance=this;}
    void Update()
    {
        if(streamer==null)streamer=FindFirstObjectByType<NeonWorldStreamer>();
        if(streamer==null||streamer.player==null)return;
        // Preparation holds controllers/cameras and can temporarily use a travel
        // anchor. Retain the circuit and its local meadow until that transaction
        // releases them; explicit preparation still calls EnsureAvailable.
        if(NeonWorldLoading.IsLoading)return;
        Vector3 position=streamer.ObservationTarget.position;
        if(DefersAutomaticStreamingForRing(position,NeonRingRuntime.Instance!=null&&NeonRingRuntime.Instance.Circuit!=null))return;
        if(NeonSuzukaSite.Contains(position,1100))EnsureAvailable();
        else if(track!=null&&!NeonSuzukaSite.Contains(position,1700))Unload();
    }
    // The broad eastern preload box overlaps the neighbouring Ring. Avoid a
    // synchronous second-course build or teardown during a Ring lap. Explicit
    // GPS/menu preparation still calls EnsureAvailable directly.
    public static bool DefersAutomaticStreamingForRing(Vector3 position,bool ringLoaded)
    {
        if(!ringLoaded)return false;
        NeonRingCircuit.Nearest(position,out float station,out float lateral);
        return Mathf.Abs(lateral)<=35f&&Mathf.Abs(position.y-NeonRingCircuit.Point(station).y)<=150f;
    }
    public static bool EnsureAvailable()
    {
        if(Instance==null)return false;return Instance.Load();
    }
    bool Load()
    {
        if(Ready)return true;
        if(streamer==null)streamer=FindFirstObjectByType<NeonWorldStreamer>();
        if(streamer==null||streamer.player==null)return false;
        try
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            track=new GameObject("Suzuka GP 5807m connected extension");track.transform.SetParent(transform,false);
            Circuit=track.AddComponent<NeonSuzukaCircuit>();Circuit.Build();
            track.AddComponent<NeonSuzukaScenery>().Build(Circuit);
            // Fast travel temporarily replaces streamer.player with an anchor.
            // Follow the persistent vehicle so meadow streaming survives arrival.
            var car=FindFirstObjectByType<PrototypeCarController>();
            Physics.SyncTransforms();
            Trees=track.AddComponent<NeonSuzukaMeadowTrees>();Trees.Build(Circuit);
            Grass=NeonInstancedGrass.InstallLocalSurface(track.transform,car!=null?car.transform:streamer.player);
            Debug.Log($"SUZUKA LOAD PASS length={NeonSuzukaCircuit.Length:F1}m bridge={NeonSuzukaCircuit.BridgeStation:F2} lower={NeonSuzukaCircuit.UnderpassStation:F2} ms={watch.Elapsed.TotalMilliseconds:F1} asphalt={NeonRoadSurface.Shared.name} grass={NeonLandscapeSurface.Ground.name}");
            return true;
        }
        catch(System.Exception e){Debug.LogError("Suzuka construction failed: "+e);Unload();return false;}
    }
    void Unload(){if(track!=null){Debug.Log("SUZUKA UNLOAD observer="+(streamer!=null&&streamer.ObservationTarget!=null?streamer.ObservationTarget.position.ToString():"none"));Destroy(track);}track=null;Circuit=null;Grass=null;Trees=null;}
    void OnDestroy(){if(Instance==this)Instance=null;}
}
