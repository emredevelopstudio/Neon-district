using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// The saved overlay is authoritative: runtime installation never writes or
// rebuilds its furniture, surface assignments or terminal positions.
public sealed class NeonVillaLuxuryFinish : MonoBehaviour
{
    public bool meditation;
    public Material oak, marble, basalt, redPlaster;
    private readonly List<Material> instances=new List<Material>();
    private readonly Dictionary<string,Material> tiled=new Dictionary<string,Material>();
    private Light[] lights;
    private ReflectionProbe[] probes;
    private GarageFirstPerson walker;
    private VillaVehicleSelection selection;
    private float nextCheck, nextCapture;
    private string capturedVehicle;
    private bool wasNear;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Subscribe(){SceneManager.sceneLoaded-=Install;SceneManager.sceneLoaded+=Install;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initial(){Install(SceneManager.GetActiveScene(),LoadSceneMode.Single);}
    private static void Install(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity")return;
        foreach(var root in scene.GetRootGameObjects())if(root.GetComponentInChildren<NeonVillaLuxuryBootstrap>(true)!=null)return;
        var go=new GameObject("Villa luxury installation");SceneManager.MoveGameObjectToScene(go,scene);go.AddComponent<NeonVillaLuxuryBootstrap>();
    }
    private IEnumerator Start()
    {
        // Existing room decorators finish first; preserve their architecture
        // and collisions while replacing only explicitly named visual parts.
        yield return null;yield return null;
        Transform building=transform.parent;
        if(building==null)yield break;
        foreach(var item in building.GetComponentsInChildren<Transform>(true))
            if(!item.IsChildOf(transform) && (item.name=="Sa Cala detailed sofa section" || item.name=="Meditation detailed sofa"))
                foreach(var renderer in item.GetComponentsInChildren<Renderer>(true))renderer.enabled=false;
        foreach(var r in building.GetComponentsInChildren<Renderer>(true))
        {
            if(r.transform.IsChildOf(transform))continue;
            string name=r.gameObject.name;
            Material material=null;bool floor=false;
            if(name.StartsWith("Villa living floor") || name=="Bedroom wood floor finish" || name.StartsWith("Meditation house floor") || name=="Meditation private floor") {material=oak;floor=true;}
            if(name=="Bathroom tiled floor" || name=="Bathroom tiled rear wall" || name=="Meditation bathroom vanity top" || name=="Meditation kitchen island stone" || name=="Dining table top")material=marble;
            if(name=="Meditation garage floor" || name=="Villa Interior Garage Floor") {material=basalt;floor=true;}
            if(name=="Sa Cala continuous red side wall" || name=="Sa Cala house-end red panel" || name=="Sa Cala entry-end red panel")material=redPlaster;
            if(material==null)continue;
            Vector3 size=r.transform.localScale;
            var repeat=floor?new Vector2(Mathf.Abs(size.x)/2f,Mathf.Abs(size.z)/2f):new Vector2(Mathf.Max(Mathf.Abs(size.x),Mathf.Abs(size.z))/2f,Mathf.Abs(size.y)/2f);
            repeat.x=Mathf.Max(.25f,repeat.x);repeat.y=Mathf.Max(.25f,repeat.y);
            string key=material.name+repeat.ToString("F2");
            if(!tiled.TryGetValue(key,out var finish))
            {
                finish=new Material(material);finish.SetTextureScale("_BaseMap",repeat);finish.SetTextureScale("_BumpMap",repeat);instances.Add(finish);tiled.Add(key,finish);
            }
            r.sharedMaterial=finish;
        }
        lights=GetComponentsInChildren<Light>(true);probes=GetComponentsInChildren<ReflectionProbe>(true);
        foreach(var probe in probes){probe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;probe.mode=ReflectionProbeMode.Realtime;probe.importance=14;}
    }
    private void Update()
    {
        if(Time.unscaledTime<nextCheck || probes==null)return;nextCheck=Time.unscaledTime+1f;
        if(walker==null){var car=FindFirstObjectByType<PrototypeCarController>();if(car!=null){walker=car.GetComponent<GarageFirstPerson>();selection=car.GetComponent<VillaVehicleSelection>();}}
        Vector3 observer=walker!=null && walker.IsOnFoot && walker.PlayerTransform!=null?walker.PlayerTransform.position:Camera.main!=null?Camera.main.transform.position:Vector3.zero;
        bool near=(observer-transform.position).sqrMagnitude<85f*85f;
        int quality=QualitySettings.GetQualityLevel();for(int i=0;i<lights.Length;i++)
        {lights[i].enabled=near;lights[i].shadows=near && quality>=4 && i==0?LightShadows.Soft:LightShadows.None;}
        if(near && Time.unscaledTime>=nextCapture && (!wasNear || capturedVehicle!=(selection!=null?selection.ActiveVehicleId:"")))
        {
            foreach(var probe in probes)
            {
                probe.resolution=NeonGraphicsPresentation.ResolveAuthoredProbeResolution(probe,quality>=4?256:128);probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;
                if(SystemInfo.supportsRenderTextures)NeonReflectionCaptureTelemetry.Request(probe,NeonReflectionCaptureTelemetry.Owner.VillaLuxury);
            }
            capturedVehicle=selection!=null?selection.ActiveVehicleId:"";nextCapture=Time.unscaledTime+12f;
        }
        wasNear=near;
    }
    private void OnDestroy(){foreach(var material in instances)if(material!=null)Destroy(material);}
}
public sealed class NeonVillaLuxuryBootstrap : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;yield return null;
        var first=FindFirstObjectByType<VillaInteriorEnvironment>();var second=FindFirstObjectByType<NeonMeditationVilla>();
        Attach(first!=null?first.transform:null,"FirstVillaLuxury");Attach(second!=null?second.transform:null,"MeditationLuxury");
        Attach(first!=null?first.transform:null,"FirstPrivateSuite","VillaPrivateSuite");
        Attach(second!=null?second.transform:null,"SecondPrivateSuite","VillaPrivateSuite");
        Attach(first!=null?first.transform:null,"FirstVillaCompletion","VillaCompletion");
        Attach(second!=null?second.transform:null,"SecondVillaCompletion","VillaCompletion");
    }
    private static void Attach(Transform parent,string name,string folder="VillaLuxury")
    {
        if(parent==null || parent.Find(name)!=null)return;
        var source=Resources.Load<GameObject>(folder+"/"+name);if(source==null){Debug.LogWarning("Villa luxury prefab unavailable: "+name);return;}
        var go=Instantiate(source,parent,false);go.name=name;
    }
}
