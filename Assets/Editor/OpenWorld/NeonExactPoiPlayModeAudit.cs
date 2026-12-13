#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Explicit batch entry, without -quit. Editor update/SessionState survives the
// play-mode domain reload. No loop waits or persistent preference writes.
[InitializeOnLoad]
public static class NeonExactPoiPlayModeAudit
{
    const string Flag="NeonExactPoiPlayModeAudit.Running";
    const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Konflikte/POI";
    const string ScenePath="Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    const float CarClearance=3.2f,PedestrianClearance=2.2f;
    [Serializable] sealed class Check {public string name,detail;public bool passed;}
    [Serializable] sealed class Failure {public string poi,road,detail;public Vector3 at;}
    [Serializable] sealed class CapsuleRead {public string path;public Vector3 a,b,lossyScale;public float radius,maximumClosestPointError;public int direction,physicalFormProbes,prismPairs;}
    [Serializable] sealed class PrefabRead
    {
        public string property,prefabPath;public int originalTransforms,runtimeTransforms,originalComponents,assetReferences,internalReferences;
        public bool preserved;public List<string> differences=new List<string>(),runtimeAdditions=new List<string>(),localPoseChanges=new List<string>();
    }
    [Serializable] sealed class Report
    {
        public string utc,sceneShaBefore,sceneShaAfter,mapShaBefore,mapShaAfter,waitingFor,fontanellesPrefabShaBefore,fontanellesPrefabShaAfter,meditationPrefabShaBefore,meditationPrefabShaAfter;
        public int layoutRevision=NeonExactPoiLayout.Revision,propertyGroups=4;
        public bool editorPlayMode=true,isolatedPrefs,actualRuntimeGeometry,completePoiAuditPass,physicalDrivePassed=false,windowsBuildTested=false;
        public int roadMeshColliders,roadTriangles,poiColliders,poiMeshTriangles,projectionPairs,verticallySeparatedPairs,supportSurfacePairs,obstructionPairs;
        public int supportSamples,supportFailures,parkingSupportChecks;
        public List<Check> checks=new List<Check>();public List<Failure> failures=new List<Failure>();
        public List<CapsuleRead> capsuleGeometry=new List<CapsuleRead>();public List<PrefabRead> prefabPreservation=new List<PrefabRead>();
        public List<VisualConversion> visualConversions=new List<VisualConversion>();public List<VisualPin> visualSourcePins=new List<VisualPin>();
        public string method="Actual loaded public asphalt/sidewalk collider triangles; 2D projections and 3D SAT for transformed Box/Mesh colliders; binary64 segment-to-closed-prism distance for actual scaled CapsuleColliders, independently checked with live ClosestPoint probes. Clearance prism starts 0.10m above asphalt (3.2m high) / sidewalk (2.2m high). Complete original prefab paths/components/asset and internal bindings are checked; runtime additions are listed separately. This does not certify vehicle driving.";
    }
    sealed class RoadFace {public string name;public Vector3[] p;public Rect bounds;public float height;}
    static Report report;
    static readonly Dictionary<Vector2Int,List<RoadFace>> index=new Dictionary<Vector2Int,List<RoadFace>>();
    static readonly List<RoadFace> roads=new List<RoadFace>();
    static PrototypeCarController car;static Rigidbody body;static NeonTuningWorkshop workshop;static NeonExteriorGarageDoor homeDoor;
    static NeonFontanellesHouse fontanelles;static NeonMeditationVilla meditation;
    static Vector3 savedPosition,savedVelocity,savedAngular;static Quaternion savedRotation;
    static bool savedKinematic,savedCarEnabled,savedDoorOpen,savedFontanellesGate,savedMeditationGate,fixtureActive;
    static float phaseStarted;
    static NeonExactPoiPlayModeAudit(){EditorApplication.playModeStateChanged+=Changed;EditorApplication.update+=Tick;}
    public static void Run()
    {
        try
        {
            NeonMapEditorProjectGuard.Require();
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-exact-world-audit")<0)throw new InvalidOperationException("Root's before-Awake exact-world audit initializer requires -neon-exact-world-audit");
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            SessionState.SetString(Flag+".SceneHash",Hash(ScenePath));SessionState.SetString(Flag+".MapHash",Hash("Assets/Resources/NeonMap/MasterPlan.txt"));
            SessionState.SetString(Flag+".FontanellesHash",Hash("Assets/Resources/FontanellesHouse/House.prefab"));SessionState.SetString(Flag+".MeditationHash",Hash("Assets/Resources/MeditationVillaV2/MeditationVilla.prefab"));
            SessionState.SetInt(Flag+".Stage",0);SessionState.SetFloat(Flag+".Started",(float)EditorApplication.timeSinceStartup);
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;
        }
        catch(Exception e){Debug.LogException(e);if(SessionState.GetBool(Flag,false))NeonPhase5AIsolatedPrefs.End(Flag);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Flag,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)
        {
            SessionState.SetFloat(Flag+".Started",(float)EditorApplication.timeSinceStartup);SessionState.SetInt(Flag+".Stage",0);
            report=new Report{utc=DateTime.UtcNow.ToString("o"),sceneShaBefore=SessionState.GetString(Flag+".SceneHash",""),mapShaBefore=SessionState.GetString(Flag+".MapHash",""),fontanellesPrefabShaBefore=SessionState.GetString(Flag+".FontanellesHash",""),meditationPrefabShaBefore=SessionState.GetString(Flag+".MeditationHash","")};
        }
        else if(state==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    static void Tick()
    {
        if(!SessionState.GetBool(Flag,false)||SessionState.GetBool(Flag+".Complete",false))return;
        try
        {
            float elapsed=(float)EditorApplication.timeSinceStartup-SessionState.GetFloat(Flag+".Started",(float)EditorApplication.timeSinceStartup);
            if(!Application.isPlaying){if(elapsed>60)throw new TimeoutException("Play Mode did not enter within 60s");return;}
            if(report==null)throw new InvalidOperationException("Audit report state lost during active Play Mode");
            int stage=SessionState.GetInt(Flag+".Stage",0);
            if(stage==0)
            {
                report.isolatedPrefs=SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);
                var menu=UnityEngine.Object.FindFirstObjectByType<NeonPauseMenu>();
                if(menu!=null&&menu.MainMenuOpen)typeof(NeonPauseMenu).GetMethod("Resume",Private).Invoke(menu,null);
                Time.timeScale=1;
                if(!Ready(out string reason)){report.waitingFor=reason;if(elapsed>60)throw new TimeoutException("Actual POI/road construction timeout after 60s: "+reason);return;}
                report.waitingFor=null;report.isolatedPrefs=SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);
                CheckResult("isolated in-memory preferences",report.isolatedPrefs,"No persistent preference store used");
                InspectBindings();InspectRoadGeometry();InspectAccess();InspectNavigation();InspectMigration();
                NeonExactPoiRelocation.CaptureRuntimeGeometry();report.actualRuntimeGeometry=true;Save();
                BeginFixtures();Stage(1);return;
            }
            if(stage==1&&Time.realtimeSinceStartup-phaseStarted>1.6f)
            {
                CheckResult("workshop gate closes away",workshop.GateOpenFraction<.01f,"actual gate fraction="+workshop.GateOpenFraction);
                Place(NeonExactPoiLayout.Workshop(new Vector3(-30,.85f,-90)));
                CheckResult("home door opens",homeDoor.PrepareOpenForLoad()&&homeDoor.IsFullyOpen,"actual panel and barrier operated");
                var barrier=(BoxCollider)typeof(NeonExteriorGarageDoor).GetField("barrier",Private).GetValue(homeDoor);
                CheckResult("open home barrier",barrier!=null&&!barrier.enabled,"actual retained controller barrier");
                homeDoor.RestoreRequestedState(false);Stage(2);return;
            }
            if(stage==2&&Time.realtimeSinceStartup-phaseStarted>2.5f)
            {
                CheckResult("workshop gate opens on relocated approach",workshop.GateOpenFraction>.99f,"actual gate fraction="+workshop.GateOpenFraction);
                bool gateHit=false;foreach(var hit in Physics.RaycastAll(NeonExactPoiLayout.Workshop(new Vector3(-34,1.2f,-90)),Vector3.left,8,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    if(hit.collider.name.StartsWith("Workshop gate",StringComparison.Ordinal))gateHit=true;
                CheckResult("open workshop passage",!gateHit,"real ray through relocated 12m entrance");
                var barrier=(BoxCollider)typeof(NeonExteriorGarageDoor).GetField("barrier",Private).GetValue(homeDoor);
                CheckResult("home door closes safely",!homeDoor.RequestedOpen&&barrier!=null&&barrier.enabled,"closed barrier after normal animation");
                CheckPropertyGates(false);
                fontanelles.RequestGateOpen();meditation.RequestGateOpen();
                Place(NeonExactPoiLayout.HomeRoadAnchor+Vector3.up*.85f);Stage(3);return;
            }
            if(stage==3&&Time.realtimeSinceStartup-phaseStarted>2.6f)
            {
                CheckResult("workshop gate recloses",workshop.GateOpenFraction<.01f,"actual fraction="+workshop.GateOpenFraction);
                CheckPropertyGates(true);
                CheckResult("Fontanelles gate accepts normal safe close",fontanelles.RestoreGateRequest(false),"actual controller safety query");
                typeof(NeonMeditationVilla).GetField("gateRequested",Private).SetValue(meditation,false);Stage(4);return;
            }
            if(stage==4&&Time.realtimeSinceStartup-phaseStarted>2.6f)
            {
                CheckPropertyGates(false);
                RestoreFixtures();Finish();
            }
        }
        catch(Exception e)
        {
            Debug.LogException(e);if(report==null)report=new Report{utc=DateTime.UtcNow.ToString("o")};
            report.checks.Add(new Check{name="audit execution",passed=false,detail=e.ToString()});RestoreFixtures();Finish();
        }
    }
    static void Stage(int stage){SessionState.SetInt(Flag+".Stage",stage);phaseStarted=Time.realtimeSinceStartup;Save();}
    static bool Ready(out string reason)
    {
        reason=null;if(Time.frameCount<10){reason="initial runtime frames";return false;}
        if(!NeonExactRoadWorld.Enabled||!NeonExactPoiLayout.Enabled||
           (NeonMapRebuildMode.Enabled?!NeonMapUrbanLayout.Ready:!NeonExactBuildingLayout.Enabled))throw new InvalidOperationException("Before-Awake exact map world and architecture were not prepared");
        car=UnityEngine.Object.FindFirstObjectByType<PrototypeCarController>();body=car!=null?car.GetComponent<Rigidbody>():null;
        workshop=UnityEngine.Object.FindFirstObjectByType<NeonTuningWorkshop>();homeDoor=UnityEngine.Object.FindFirstObjectByType<NeonExteriorGarageDoor>();
        // The production door is created lazily by normal entry/load flows.
        // Exercise that public initializer instead of requiring an eager door.
        if(homeDoor==null&&car!=null)homeDoor=NeonExteriorGarageDoor.EnsureCreated();
        fontanelles=UnityEngine.Object.FindFirstObjectByType<NeonFontanellesHouse>();meditation=UnityEngine.Object.FindFirstObjectByType<NeonMeditationVilla>();
        var interior=UnityEngine.Object.FindFirstObjectByType<VillaInteriorEnvironment>();var exterior=UnityEngine.Object.FindFirstObjectByType<NeonVillaExterior>();
        var stations=workshop!=null?workshop.GetComponent<NeonWorkshopStations>():null;
        if(car==null||body==null||workshop==null||homeDoor==null||interior==null||interior.GarageFloor==null||exterior==null||stations==null||!stations.StationsReady)
        {reason="actual connected dependencies: car="+(car!=null)+", body="+(body!=null)+", workshop="+(workshop!=null)+", homeDoor="+(homeDoor!=null)+", interior="+(interior!=null)+", garageFloor="+(interior!=null&&interior.GarageFloor!=null)+", exterior="+(exterior!=null)+", stations="+(stations!=null)+", stationsReady="+(stations!=null&&stations.StationsReady);return false;}
        if(fontanelles==null||fontanelles.GarageFloor==null||meditation==null||meditation.GarageFloor==null){reason="actual Fontanelles and Meditation prefab roots/floors";return false;}
        if(exterior.transform.Find("Villa roof walkable surface")==null||exterior.transform.Find("Roof pool - water and tiled basin")==null){reason="roof bridge/pool construction";return false;}
        foreach(string name in new[]{"Exact map roads 4,4","Exact map roads 4,5","Exact map roads 5,4","Exact map roads 5,5"})
        {var root=GameObject.Find(name);if(root==null||root.GetComponentInChildren<MeshCollider>()==null){reason=name;return false;}}
        foreach(string name in new[]{"Home private access","Workshop private access","Fontanelles private access","Meditation private access"}){var go=GameObject.Find(name);if(go==null||go.GetComponent<MeshCollider>()==null){reason=name;return false;}}
        return true;
    }
    static void CheckResult(string name,bool passed,string detail){report.checks.Add(new Check{name=name,passed=passed,detail=detail});}
    static void InspectBindings()
    {
        var interior=UnityEngine.Object.FindFirstObjectByType<VillaInteriorEnvironment>();var floor=GameObject.Find("Garage floor");
        CheckResult("connected interior origin",Vector3.Distance(interior.transform.position,new Vector3(-104,0,2))<.002f,interior.transform.position.ToString("F5"));
        CheckResult("retained scene floor translated",floor!=null&&Vector3.Distance(floor.GetComponent<Collider>().bounds.center,new Vector3(-95.75f,-.015f,2))<.025f,"existing object, no replacement");
        var walker=car.GetComponent<GarageFirstPerson>();var transition=car.GetComponent<VillaGarageTransition>();
        CheckResult("retained gameplay controllers",walker!=null&&walker.Car==car&&transition!=null&&car.GetComponent<GarageWorkshopInteractions>()!=null&&car.GetComponent<VehicleTuning>()!=null,"existing car/component references retained");
        CheckResult("workshop bay interaction",NeonTuningWorkshop.IsAtEntrance(new Vector3(122,.85f,-130))&&!NeonTuningWorkshop.IsAtEntrance(new Vector3(-43,.85f,-90)),"relocated bay recognizes new, rejects old world location");
        CheckResult("workbench interaction",NeonTuningWorkshop.IsAtWorkBench(new Vector3(121,1,-122)),"actual source workbench area translated once");
        CheckResult("swept workshop trigger",NeonTuningWorkshop.CrossedEntrance(new Vector3(115,.8f,-130),new Vector3(129,.8f,-130)),"same actual entrance Bounds");
        var stations=workshop.GetComponent<NeonWorkshopStations>();
        Vector3 mean=Vector3.zero;for(int wheel=0;wheel<4;wheel++)for(int pair=0;pair<2;pair++)mean+=stations.RollerCenter(wheel,pair);mean/=8;
        CheckResult("physical dyno supports",Vector3.Distance(mean,new Vector3(83,.15f,-150))<.01f,"actual roller mean="+mean.ToString("F5"));
        var paint=(Transform)typeof(NeonWorkshopStations).GetField("paintDoor",Private).GetValue(stations);
        CheckResult("physical paint mechanism",paint!=null&&Mathf.Abs(paint.position.x-121.65f)<.01f&&Mathf.Abs(paint.position.z+151)<.01f,"actual transform="+(paint!=null?paint.position.ToString("F5"):"missing"));
        foreach(var p in VillaInteriorEnvironment.ParkingPlaces)
        {
            bool supported=interior.GarageFloor.Raycast(new Ray(p+Vector3.up*2,Vector3.down),out var hit,5)&&Mathf.Abs(hit.point.y-.04f)<.03f;
            report.parkingSupportChecks++;CheckResult("physical parking floor "+report.parkingSupportChecks,supported,"pose="+p.ToString("F5"));
        }
        CheckResult("primary assigned parking poses",report.parkingSupportChecks==8,"unchanged local eight-slot layout");
        InspectProperty("Fontanelles",fontanelles.transform,NeonFontanellesHouse.Origin,NeonFontanellesHouse.Rotation,fontanelles.GarageFloor,fontanelles.ParkingPlaces,NeonFontanellesHouse.Capacity,"Assets/Resources/FontanellesHouse/House.prefab");
        InspectProperty("Meditation",meditation.transform,NeonMeditationVilla.Origin,NeonMeditationVilla.Rotation,meditation.GarageFloor,meditation.ParkingPlaces,NeonMeditationVilla.GarageBayCount,"Assets/Resources/MeditationVillaV2/MeditationVilla.prefab");
        CheckResult("all retained functional parking poses",report.parkingSupportChecks==18,"Sa Cala 8 + Fontanelles 2 + Meditation 8");
        var fontCatalog=NeonPlayerPropertyCatalog.Find(NeonFontanellesHouse.PropertyId);var medCatalog=NeonPlayerPropertyCatalog.Find(NeonMeditationVilla.PropertyId);
        CheckResult("retained property and ownership IDs",fontCatalog!=null&&fontCatalog.Capacity==2&&medCatalog!=null&&medCatalog.Capacity==8&&NeonPlayerPropertyCatalog.StarterHomeId==NeonFontanellesHouse.PropertyId,"stable fontanelles / meditation IDs; source ownership unchanged");
        var fast=Array.Find(NeonFastTravelPoints.All,p=>p.Id==NeonFontanellesHouse.PropertyId);
        CheckResult("Fontanelles native-road fast travel",fast!=null&&Vector3.Distance(fast.Position,NeonExactPoiLayout.FontanellesRoadAnchor+Vector3.up*.8f)<.002f,"actual shared source footpoint, no rounded road coordinate");
    }
    static void InspectProperty(string name,Transform root,Vector3 origin,Quaternion rotation,Collider floor,Vector3[] parking,int capacity,string prefabPath)
    {
        CheckResult(name+" actual root pose",Vector3.Distance(root.position,origin)<.002f&&Quaternion.Angle(root.rotation,rotation)<.002f,root.position.ToString("F6"));
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        InspectOriginalPrefab(name,prefab,root,prefabPath);
        var anchors=root.Find("Parking anchors");
        CheckResult(name+" actual parking anchors",anchors!=null&&anchors.childCount==capacity&&parking.Length==capacity,"assigned local anchors and capacity retained");
        for(int i=0;i<parking.Length;i++)
        {
            bool supported=floor!=null&&floor.Raycast(new Ray(parking[i]+Vector3.up*2,Vector3.down),out var hit,5)&&Mathf.Abs(hit.point.y-parking[i].y)<.08f;
            bool bound=anchors!=null&&i<anchors.childCount&&Vector3.Distance(anchors.GetChild(i).position,parking[i])<.002f;
            report.parkingSupportChecks++;CheckResult(name+" parking "+i,supported&&bound,"pose="+parking[i].ToString("F6")+" actual floor support and retained anchor");
        }
        CheckResult(name+" actual floor reference",floor!=null&&floor.transform.IsChildOf(root),"existing collider reference remains within complete property group");
    }
    static string RelativePath(Transform root,Transform node)
    {
        if(node==root)return "/";var parts=new List<string>();
        while(node!=null&&node!=root)
        {int occurrence=0;for(int i=0;i<node.GetSiblingIndex();i++)if(node.parent.GetChild(i).name==node.name)occurrence++;parts.Add(Uri.EscapeDataString(node.name)+"["+occurrence+"]");node=node.parent;}
        parts.Reverse();return string.Join("/",parts);
    }
    static string AssetIdentity(UnityEngine.Object value)
    {
        if(value==null)return "null";
        return AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)?guid+":"+id+":"+value.GetType().Name:value.GetType().Name+":"+value.name+" (runtime/nonpersistent)";
    }
    static void InspectOriginalPrefab(string name,GameObject prefab,Transform root,string path)
    {
        var item=new PrefabRead{property=name,prefabPath=path};report.prefabPreservation.Add(item);
        if(prefab==null){item.differences.Add("Original prefab missing");CheckResult(name+" preserved prefab hierarchy",false,path);return;}
        var map=new Dictionary<UnityEngine.Object,UnityEngine.Object>();var matched=new HashSet<Transform>();
        var originals=prefab.GetComponentsInChildren<Transform>(true);item.originalTransforms=originals.Length;item.runtimeTransforms=root.GetComponentsInChildren<Transform>(true).Length;
        foreach(var source in originals)
        {
            Transform actual=null;
            if(source==prefab.transform)actual=root;
            else if(map.TryGetValue(source.parent,out var parentObject))
            {
                var parent=(Transform)parentObject;int occurrence=0;for(int i=0;i<source.GetSiblingIndex();i++)if(source.parent.GetChild(i).name==source.name)occurrence++;
                for(int i=0;i<parent.childCount;i++)if(parent.GetChild(i).name==source.name&&occurrence--==0){actual=parent.GetChild(i);break;}
            }
            string at=RelativePath(prefab.transform,source);
            if(actual==null){item.differences.Add("Missing original path "+at);continue;}
            map[source]=actual;map[source.gameObject]=actual.gameObject;matched.Add(actual);
            if(source.localScale!=actual.localScale)item.differences.Add(at+": original local scale changed "+source.localScale.ToString("R")+" -> "+actual.localScale.ToString("R"));
            // Gates/fish/controllers legitimately move existing transforms.
            // Diagnose their current local state without pretending that an
            // animated pose must equal the prefab's saved initial pose.
            if(source!=prefab.transform&&(source.localPosition!=actual.localPosition||Quaternion.Angle(source.localRotation,actual.localRotation)>.0001f))
                item.localPoseChanges.Add(at+": local position "+source.localPosition.ToString("R")+" -> "+actual.localPosition.ToString("R")+"; local rotation "+source.localRotation.ToString("R")+" -> "+actual.localRotation.ToString("R"));
            var types=new Dictionary<Type,int>();
            foreach(var component in source.GetComponents<Component>())
            {
                if(component==null){item.differences.Add(at+": missing original script");continue;}
                item.originalComponents++;Type type=component.GetType();types.TryGetValue(type,out int ordinal);types[type]=ordinal+1;
                var candidates=actual.GetComponents(type);
                if(ordinal>=candidates.Length){item.differences.Add(at+": missing original component "+type.FullName+"["+ordinal+"]");continue;}
                map[component]=candidates[ordinal];
            }
        }
        foreach(var source in originals)
        {
            if(!map.TryGetValue(source,out var target))continue;var actual=(Transform)target;int previous=-1;
            foreach(Transform child in source)
                if(map.TryGetValue(child,out var mapped))
                {var retained=(Transform)mapped;if(retained.parent!=actual||retained.GetSiblingIndex()<=previous)item.differences.Add(RelativePath(prefab.transform,child)+": original parent/order changed");previous=retained.GetSiblingIndex();}
            foreach(var component in source.GetComponents<Component>())
            {
                if(component==null||!map.TryGetValue(component,out var runtimeComponent))continue;
                using(var saved=new SerializedObject(component))using(var live=new SerializedObject(runtimeComponent))
                {
                    var property=saved.GetIterator();while(property.Next(true))
                    {
                        if(property.propertyType!=SerializedPropertyType.ObjectReference)continue;
                        string key=property.propertyPath;
                        // Prefab bookkeeping changes on Instantiate. Original
                        // child relations/order are proved above, allowing new
                        // runtime children without comparing array positions.
                        if(key=="m_CorrespondingSourceObject"||key=="m_PrefabInstance"||key=="m_PrefabAsset"||key.StartsWith("m_Children.",StringComparison.Ordinal)||source==prefab.transform&&key=="m_Father")continue;
                        var current=live.FindProperty(key);if(current==null){item.differences.Add(RelativePath(prefab.transform,source)+": missing property "+key);continue;}
                        var original=property.objectReferenceValue;UnityEngine.Object expected=original;
                        if(original!=null&&map.TryGetValue(original,out var binding)){expected=binding;item.internalReferences++;}
                        else if(original!=null)item.assetReferences++;
                        if(current.objectReferenceValue!=expected&&!ProveExistingVisual(root,prefab.transform,source,actual,component,key,original,current.objectReferenceValue))item.differences.Add(RelativePath(prefab.transform,source)+" "+component.GetType().Name+"."+key+": expected "+AssetIdentity(original)+", actual "+AssetIdentity(current.objectReferenceValue));
                    }
                }
            }
        }
        foreach(var actual in root.GetComponentsInChildren<Transform>(true))if(!matched.Contains(actual))
        {
            var description=new StringBuilder(RelativePath(root,actual)).Append(" components=");foreach(var c in actual.GetComponents<Component>())description.Append(c!=null?c.GetType().Name:"missing-script").Append(';');
            var filter=actual.GetComponent<MeshFilter>();if(filter!=null)description.Append(" mesh=").Append(AssetIdentity(filter.sharedMesh));
            var renderer=actual.GetComponent<Renderer>();if(renderer!=null)foreach(var material in renderer.sharedMaterials)description.Append(" material=").Append(AssetIdentity(material));
            item.runtimeAdditions.Add(description.ToString());
        }
        item.preserved=item.differences.Count==0;
        CheckResult(name+" preserved prefab hierarchy",item.preserved,"original transforms="+item.originalTransforms+", retained components="+item.originalComponents+", asset bindings="+item.assetReferences+", internal bindings="+item.internalReferences+", diagnosed runtime additions="+item.runtimeAdditions.Count+", differences="+item.differences.Count);
    }
    static IEnumerable<Transform> PoiRoots()
    {
        yield return UnityEngine.Object.FindFirstObjectByType<VillaInteriorEnvironment>().transform;
        yield return UnityEngine.Object.FindFirstObjectByType<NeonVillaExterior>().transform;yield return workshop.transform;yield return homeDoor.transform;
        yield return fontanelles.transform;yield return meditation.transform;
        foreach(string name in new[]{"Garage floor","Garage driveway","Villa serviced garden court","Workshop side court - visual only"}){var go=GameObject.Find(name);if(go!=null)yield return go.transform;}
    }
    static void InspectRoadGeometry()
    {
        ValidateCapsuleAnalyticFixtures();ValidateVisualReferenceFixtures();ValidateNativeVisualFixtures();
        index.Clear();roads.Clear();Physics.SyncTransforms();
        foreach(var c in UnityEngine.Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None))
        {
            bool asphalt=c.name==NeonExactRoadWorld.AsphaltName,paving=c.name==NeonExactRoadWorld.PavementName;
            if((!asphalt&&!paving)||!c.enabled||!c.gameObject.activeInHierarchy||c.isTrigger||c.sharedMesh==null)continue;
            if(!NearPoi(Rect.MinMaxRect(c.bounds.min.x,c.bounds.min.z,c.bounds.max.x,c.bounds.max.z)))continue;
            ReadWorldMesh(c.sharedMesh,c.transform,out var v,out var t);report.roadMeshColliders++;
            for(int i=0;i+2<t.Length;i+=3)
            {
                var p=new[]{v[t[i]],v[t[i+1]],v[t[i+2]]};Rect b=BoundsXZ(p);if(!NearPoi(b))continue;
                var face=new RoadFace{name=c.name+" / "+c.transform.parent.name,p=p,bounds=b,height=asphalt?CarClearance:PedestrianClearance};roads.Add(face);
                foreach(var cell in Cells(b)){if(!index.TryGetValue(cell,out var list))index.Add(cell,list=new List<RoadFace>());list.Add(face);}report.roadTriangles++;
            }
        }
        if(roads.Count==0)throw new InvalidOperationException("No actual native asphalt/pavement collider triangles near POIs");
        var seen=new HashSet<Collider>();
        foreach(var root in PoiRoots())foreach(var c in root.GetComponentsInChildren<Collider>(true))
        {
            if(!seen.Add(c)||!c.enabled||!c.gameObject.activeInHierarchy||c.isTrigger||c.attachedRigidbody!=null)continue;report.poiColliders++;
            if(c is BoxCollider box)
            {
                var p=BoxCorners(box);var axes=new[]{p[1]-p[0],p[2]-p[0],p[4]-p[0]};
                foreach(var road in Query(BoundsXZ(p)))TestPair(c,road,p,axes,true);
            }
            else if(c is MeshCollider mesh&&mesh.sharedMesh!=null)
            {
                ReadWorldMesh(mesh.sharedMesh,c.transform,out var v,out var t);
                for(int i=0;i+2<t.Length;i+=3)
                {
                    report.poiMeshTriangles++;var p=new[]{v[t[i]],v[t[i+1]],v[t[i+2]]};var edges=new[]{p[1]-p[0],p[2]-p[1],p[0]-p[2]};
                    foreach(var road in Query(BoundsXZ(p)))TestPair(c,road,p,edges,false);
                }
            }
            else if(c is CapsuleCollider capsule)InspectCapsule(capsule);
            else CheckResult("supported actual collider geometry "+c.name,false,c.GetType().Name+" requires an explicit geometry reader");
        }
        CheckResult("actual public-road clearance",report.obstructionPairs==0,"obstruction pairs="+report.obstructionPairs+", separate-height projections="+report.verticallySeparatedPairs);
    }
    readonly struct D3
    {
        public readonly double x,y,z;public D3(double x,double y,double z){this.x=x;this.y=y;this.z=z;}public D3(Vector3 v){x=v.x;y=v.y;z=v.z;}
        public double Square=>x*x+y*y+z*z;
        public static D3 operator +(D3 a,D3 b)=>new D3(a.x+b.x,a.y+b.y,a.z+b.z);
        public static D3 operator -(D3 a,D3 b)=>new D3(a.x-b.x,a.y-b.y,a.z-b.z);
        public static D3 operator *(D3 a,double t)=>new D3(a.x*t,a.y*t,a.z*t);
        public static D3 operator /(D3 a,double t)=>a*(1/t);
        public static double Dot(D3 a,D3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
        public static D3 Cross(D3 a,D3 b)=>new D3(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
    }
    static double Clamp01(double t)=>Math.Max(0,Math.Min(1,t));
    static D3 ClosestSegment(D3 p,D3 a,D3 b){var d=b-a;return d.Square==0?a:a+d*Clamp01(D3.Dot(p-a,d)/d.Square);}
    static D3 ClosestTriangle(D3 p,D3 a,D3 b,D3 c)
    {
        var ab=b-a;var ac=c-a;
        if(D3.Cross(ab,ac).Square==0)
        {var u=ClosestSegment(p,a,b);var v=ClosestSegment(p,b,c);var w=ClosestSegment(p,c,a);return(p-u).Square<=(p-v).Square?((p-u).Square<=(p-w).Square?u:w):((p-v).Square<=(p-w).Square?v:w);}
        var ap=p-a;double d1=D3.Dot(ab,ap),d2=D3.Dot(ac,ap);if(d1<=0&&d2<=0)return a;
        var bp=p-b;double d3=D3.Dot(ab,bp),d4=D3.Dot(ac,bp);if(d3>=0&&d4<=d3)return b;
        double vc=d1*d4-d3*d2;if(vc<=0&&d1>=0&&d3<=0)return a+ab*(d1/(d1-d3));
        var cp=p-c;double d5=D3.Dot(ab,cp),d6=D3.Dot(ac,cp);if(d6>=0&&d5<=d6)return c;
        double vb=d5*d2-d1*d6;if(vb<=0&&d2>=0&&d6<=0)return a+ac*(d2/(d2-d6));
        double va=d3*d6-d5*d4;if(va<=0&&d4-d3>=0&&d5-d6>=0)return b+(c-b)*((d4-d3)/((d4-d3)+(d5-d6)));
        return a+ab*(vb/(va+vb+vc))+ac*(vc/(va+vb+vc));
    }
    static double SegmentSegmentDistance(D3 p,D3 q,D3 a,D3 b)
    {
        var d=q-p;var e=b-a;var r=p-a;double aa=d.Square,ee=e.Square,f=D3.Dot(e,r),s,t;
        if(aa==0&&ee==0)return r.Square;
        if(aa==0){s=0;t=Clamp01(f/ee);}else
        {double c=D3.Dot(d,r);if(ee==0){t=0;s=Clamp01(-c/aa);}else{double de=D3.Dot(d,e),den=aa*ee-de*de;s=den>0?Clamp01((de*f-c*ee)/den):0;t=(de*s+f)/ee;if(t<0){t=0;s=Clamp01(-c/aa);}else if(t>1){t=1;s=Clamp01((de-c)/aa);}}}
        return(p+d*s-a-e*t).Square;
    }
    static double SegmentTriangleDistance(D3 a,D3 b,D3 p,D3 q,D3 r)
    {
        var n=D3.Cross(q-p,r-p);var d=b-a;double den=D3.Dot(n,d);
        if(den!=0)
        {double t=D3.Dot(n,p-a)/den;if(t>=0&&t<=1){var hit=a+d*t;if(D3.Dot(D3.Cross(q-p,hit-p),n)>=0&&D3.Dot(D3.Cross(r-q,hit-q),n)>=0&&D3.Dot(D3.Cross(p-r,hit-r),n)>=0)return 0;}}
        return Math.Min(Math.Min((a-ClosestTriangle(a,p,q,r)).Square,(b-ClosestTriangle(b,p,q,r)).Square),Math.Min(SegmentSegmentDistance(a,b,p,q),Math.Min(SegmentSegmentDistance(a,b,q,r),SegmentSegmentDistance(a,b,r,p))));
    }
    static readonly int[] CapsulePrismFaces={0,2,1,3,4,5,0,1,4,0,4,3,1,2,5,1,5,4,2,0,3,2,3,5};
    static D3[] ClearancePrism(Vector3[] road,float height)
    {var v=new D3[6];for(int i=0;i<3;i++){v[i]=new D3(road[i]+Vector3.up*.10f);v[i+3]=new D3(road[i]+Vector3.up*height);}return v;}
    static bool InsidePrism(D3 point,D3[] prism)
    {
        var centre=new D3(0,0,0);foreach(var p in prism)centre+=p;centre/=6;
        for(int i=0;i<CapsulePrismFaces.Length;i+=3)
        {var a=prism[CapsulePrismFaces[i]];var n=D3.Cross(prism[CapsulePrismFaces[i+1]]-a,prism[CapsulePrismFaces[i+2]]-a);double reference=D3.Dot(n,centre-a),side=D3.Dot(n,point-a);if(reference>0&&side<0||reference<0&&side>0)return false;}return true;
    }
    static double CapsulePrismDistance(Vector3 a,Vector3 b,Vector3[] road,float height)
    {
        var prism=ClearancePrism(road,height);var da=new D3(a);var db=new D3(b);if(InsidePrism(da,prism)||InsidePrism(db,prism))return 0;
        double distance=double.PositiveInfinity;for(int i=0;i<CapsulePrismFaces.Length;i+=3)distance=Math.Min(distance,SegmentTriangleDistance(da,db,prism[CapsulePrismFaces[i]],prism[CapsulePrismFaces[i+1]],prism[CapsulePrismFaces[i+2]]));return distance;
    }
    static void InspectCapsule(CapsuleCollider c)
    {
        var scale=c.transform.lossyScale;var axis=c.direction==0?Vector3.right:c.direction==1?Vector3.up:Vector3.forward;
        float axial=Mathf.Abs(c.direction==0?scale.x:c.direction==1?scale.y:scale.z);
        float perpendicular=c.direction==0?Mathf.Max(Mathf.Abs(scale.y),Mathf.Abs(scale.z)):c.direction==1?Mathf.Max(Mathf.Abs(scale.x),Mathf.Abs(scale.z)):Mathf.Max(Mathf.Abs(scale.x),Mathf.Abs(scale.y));
        float radius=c.radius*perpendicular,half=Mathf.Max(0,c.height*axial*.5f-radius);var center=c.transform.TransformPoint(c.center);var delta=c.transform.TransformDirection(axis).normalized*half;
        var item=new CapsuleRead{path=c.transform.root.name+"/"+RelativePath(c.transform.root,c.transform),a=center-delta,b=center+delta,radius=radius,direction=c.direction,lossyScale=scale};report.capsuleGeometry.Add(item);
        // Independently compare the analytic round shape with the actual live
        // PhysX collider. This catches unexpected scaled/sheared hierarchies;
        // no bounds or collider-name exemption can certify a capsule.
        float magnitude=Mathf.Max(1,Mathf.Abs(center.x)+half+radius+2,Mathf.Abs(center.y)+half+radius+2,Mathf.Abs(center.z)+half+radius+2);
        int magnitudeBits=BitConverter.SingleToInt32Bits(magnitude);float ulp=BitConverter.Int32BitsToSingle(magnitudeBits+1)-magnitude,bound=16*ulp;
        for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)for(int z=-1;z<=1;z++)
        {
            if(x==0&&y==0&&z==0)continue;var query=center+new Vector3(x,y,z).normalized*(half+radius+2);var nearest=ClosestSegment(new D3(query),new D3(item.a),new D3(item.b));var direction=new D3(query)-nearest;
            var expected=nearest+direction*(radius/Math.Sqrt(direction.Square));var actual=new D3(c.ClosestPoint(query));float error=(float)Math.Sqrt((actual-expected).Square);item.maximumClosestPointError=Mathf.Max(item.maximumClosestPointError,error);item.physicalFormProbes++;
        }
        CheckResult("actual capsule shape "+c.name,item.maximumClosestPointError<=bound,"world segment/radius validated by "+item.physicalFormProbes+" live ClosestPoint probes; max error="+item.maximumClosestPointError.ToString("R")+", binary32 bound="+bound.ToString("R"));
        var bounds=Rect.MinMaxRect(Mathf.Min(item.a.x,item.b.x)-radius,Mathf.Min(item.a.z,item.b.z)-radius,Mathf.Max(item.a.x,item.b.x)+radius,Mathf.Max(item.a.z,item.b.z)+radius);
        foreach(var road in Query(bounds))
        {
            var a=new D3(item.a.x,0,item.a.z);var b=new D3(item.b.x,0,item.b.z);
            if(SegmentTriangleDistance(a,b,new D3(road.p[0].x,0,road.p[0].z),new D3(road.p[1].x,0,road.p[1].z),new D3(road.p[2].x,0,road.p[2].z))>(double)radius*radius)continue;
            item.prismPairs++;report.projectionPairs++;float roadMin=Mathf.Min(road.p[0].y,road.p[1].y,road.p[2].y);
            if(Mathf.Max(item.a.y,item.b.y)+radius<=roadMin+.10f){report.supportSurfacePairs++;continue;}
            if(CapsulePrismDistance(item.a,item.b,road.p,road.height)>(double)radius*radius){report.verticallySeparatedPairs++;continue;}
            report.obstructionPairs++;if(report.failures.Count<1000)report.failures.Add(new Failure{poi=c.name,road=road.name,detail="Actual transformed CapsuleCollider segment/radius intersects closed road-clearance prism",at=(road.p[0]+road.p[1]+road.p[2])/3});
        }
    }
    public static void ValidateCapsuleAnalyticFixtures()
    {
        var road=new[]{new Vector3(0,0,0),new Vector3(10,0,0),new Vector3(0,0,10)};
        var tests=new[]{Tuple.Create(new Vector3(2,1,2),new Vector3(2,2,2),.3,true),Tuple.Create(new Vector3(2,4,2),new Vector3(2,5,2),.5,false),Tuple.Create(new Vector3(2,-2,2),new Vector3(2,-1,2),.5,false),Tuple.Create(new Vector3(-1,1,2),new Vector3(-1,2,2),.5,false),Tuple.Create(new Vector3(-.5f,1,2),new Vector3(-.5f,2,2),.5,true),Tuple.Create(new Vector3(-2,1,2),new Vector3(12,1,2),.1,true),Tuple.Create(new Vector3(8,1,8),new Vector3(8,2,8),.5,false),Tuple.Create(new Vector3(2,1,2),new Vector3(2,1,2),.2,true),Tuple.Create(new Vector3(-2,1,2),new Vector3(2,2,2),.1,true)};
        int checks=0;
        for(int translated=0;translated<2;translated++)foreach(var test in tests)
        {
            Vector3 Move(Vector3 p)=>translated==0?p:new Vector3(-p.z+2000,p.y+7,p.x-3000);
            var shape=new[]{Move(road[0]),Move(road[1]),Move(road[2])};bool actual=CapsulePrismDistance(Move(test.Item1),Move(test.Item2),shape,CarClearance)<=test.Item3*test.Item3;
            if(actual!=test.Item4)throw new InvalidOperationException("Analytic capsule/prism fixture failed "+checks);checks++;
        }
        if(report!=null)CheckResult("analytic capsule/prism regression fixtures",true,checks+" exact segment/sphere/side/corner/interior/tangent/grade-separated and translated/rotated tests; contact is obstruction, no BBox acceptance");
    }
    static void TestPair(Collider owner,RoadFace road,Vector3[] shape,Vector3[] edges,bool box)
    {
        if(!OverlapXZ(road.p,box?HullXZ(shape):shape))return;report.projectionPairs++;
        float min=float.PositiveInfinity,max=float.NegativeInfinity,roadMin=float.PositiveInfinity;
        foreach(var p in shape){min=Mathf.Min(min,p.y);max=Mathf.Max(max,p.y);}foreach(var p in road.p)roadMin=Mathf.Min(roadMin,p.y);
        if(max<=roadMin+.10f){report.supportSurfacePairs++;return;}
        var prism=new Vector3[6];for(int i=0;i<3;i++){prism[i]=road.p[i]+Vector3.up*.10f;prism[i+3]=road.p[i]+Vector3.up*road.height;}
        var re=new[]{road.p[1]-road.p[0],road.p[2]-road.p[1],road.p[0]-road.p[2],Vector3.up};
        var axes=new List<Vector3>{Vector3.Cross(re[0],re[1]),Vector3.Cross(re[0],Vector3.up),Vector3.Cross(re[1],Vector3.up),Vector3.Cross(re[2],Vector3.up)};
        if(box){axes.Add(edges[0]);axes.Add(edges[1]);axes.Add(edges[2]);}else axes.Add(Vector3.Cross(edges[0],edges[1]));
        foreach(var a in re)foreach(var b in edges)axes.Add(Vector3.Cross(a,b));
        foreach(var axis in axes)if(Separated(prism,shape,axis)){report.verticallySeparatedPairs++;return;}
        report.obstructionPairs++;if(report.failures.Count<1000)report.failures.Add(new Failure{poi=owner.name,road=road.name,detail="Actual 3D collider intersects road user-clearance prism",at=(road.p[0]+road.p[1]+road.p[2])/3});
    }
    static bool OverlapXZ(Vector3[] a,Vector3[] b)
    {
        foreach(var poly in new[]{a,b})for(int i=0;i<poly.Length;i++)
        {var edge=poly[(i+1)%poly.Length]-poly[i];if(Separated(a,b,new Vector3(-edge.z,0,edge.x)))return false;}return true;
    }
    static Vector3[] HullXZ(Vector3[] source)
    {
        var sorted=new List<Vector3>();foreach(var p in source)sorted.Add(new Vector3(p.x,0,p.z));
        sorted.Sort((a,b)=>a.x!=b.x?a.x.CompareTo(b.x):a.z.CompareTo(b.z));
        var unique=new List<Vector3>();foreach(var p in sorted)if(unique.Count==0||p.x!=unique[unique.Count-1].x||p.z!=unique[unique.Count-1].z)unique.Add(p);
        if(unique.Count<=2)return unique.ToArray();
        var h=new List<Vector3>();
        float Cross(Vector3 a,Vector3 b,Vector3 c)=>(b.x-a.x)*(c.z-a.z)-(b.z-a.z)*(c.x-a.x);
        foreach(var p in unique){while(h.Count>=2&&Cross(h[h.Count-2],h[h.Count-1],p)<=0)h.RemoveAt(h.Count-1);h.Add(p);}
        int lower=h.Count;for(int i=unique.Count-2;i>=0;i--){var p=unique[i];while(h.Count>lower&&Cross(h[h.Count-2],h[h.Count-1],p)<=0)h.RemoveAt(h.Count-1);h.Add(p);}h.RemoveAt(h.Count-1);return h.ToArray();
    }
    static bool Separated(Vector3[] a,Vector3[] b,Vector3 axis)
    {
        if(axis.sqrMagnitude<1e-14f)return false;axis.Normalize();float amin=float.PositiveInfinity,amax=float.NegativeInfinity,bmin=float.PositiveInfinity,bmax=float.NegativeInfinity;
        foreach(var p in a){float d=Vector3.Dot(p,axis);amin=Mathf.Min(amin,d);amax=Mathf.Max(amax,d);}foreach(var p in b){float d=Vector3.Dot(p,axis);bmin=Mathf.Min(bmin,d);bmax=Mathf.Max(bmax,d);}return amax<bmin-.00001f||bmax<amin-.00001f;
    }
    static void InspectAccess()
    {
        Access("home",NeonExactPoiLayout.HomeAccessPoints,8);Access("workshop",NeonExactPoiLayout.WorkshopAccessPoints,9);
        Access("fontanelles",NeonExactPoiLayout.FontanellesAccessPoints,8);Access("meditation",NeonExactPoiLayout.MeditationAccessPoints,7.8f);
        CheckResult("actual private access support",report.supportFailures==0,"supported sample rows="+report.supportSamples+", failures="+report.supportFailures);
    }
    static void Access(string name,Vector3[] points,float width)
    {
        for(int i=1;i<points.Length;i++)
        {
            var d=points[i]-points[i-1];var right=new Vector3(d.z,0,-d.x).normalized;
            int count=Mathf.Max(1,Mathf.CeilToInt(d.magnitude));for(int k=0;k<=count;k++)foreach(float side in new[]{-.45f,0,.45f})
                Support(name,Vector3.Lerp(points[i-1],points[i],k/(float)count)+right*width*side);
        }
        var tangent=(points[points.Length-1]-points[points.Length-2]).normalized;var n=new Vector3(tangent.z,0,-tangent.x);
        foreach(float station in new[]{-2f,-1f,-.5f,0,.5f,1,2})foreach(float side in new[]{-.4f,0,.4f})Support(name+" public seam",points[points.Length-1]+tangent*station+n*width*side);
    }
    static void Support(string name,Vector3 p)
    {
        report.supportSamples++;bool found=false;
        foreach(var hit in Physics.RaycastAll(p+Vector3.up,Vector3.down,2.5f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            if(hit.collider.attachedRigidbody==null&&hit.normal.y>.9f&&Mathf.Abs(hit.point.y-p.y)<.15f){found=true;break;}
        if(found)return;report.supportFailures++;if(report.failures.Count<1000)report.failures.Add(new Failure{poi=name,detail="Actual driveway/seam support missing or step >0.15m",at=p});
    }
    static void InspectNavigation()
    {
        var network=NeonEuropeanRoadNetwork.Shared;var found=new HashSet<string>();bool retired=true;
        foreach(var r in network.Roads){found.Add(r.SourceId);if(r.SourceId=="legacycity:bypass:west"||r.SourceId=="city:bypass:west")retired=false;}
        foreach(string id in new[]{"access:home","access:workshop","access:fontanelles","access:meditation"})CheckResult("shared private navigation "+id,found.Contains(id),"same measured points as actual private-access meshes");
        CheckResult("old west public bypass retired",retired,"same shared network as GPS/AI");
        var names=new[]{"home","workshop","fontanelles","meditation"};var points=new[]{NeonExactPoiLayout.HomeAccessPoints[0],NeonExactPoiLayout.WorkshopAccessPoints[0],NeonExactPoiLayout.FontanellesAccessPoints[0],NeonExactPoiLayout.MeditationAccessPoints[0]};
        for(int i=0;i<points.Length;i++)for(int j=0;j<points.Length;j++)if(i!=j)
        {
            var gps=new NeonGpsRoute();bool pass=gps.Calculate(points[i]+Vector3.up*.8f,new Vector2(points[j].x,points[j].z),NeonGpsRoute.TargetLevel.Ground);
            CheckResult("GPS "+names[i]+" to "+names[j],pass,"actual directed shared network, metres="+gps.Distance);
        }
    }
    static void InspectMigration()
    {
        var old=new VillaGarageTransition.SavedInteriorState{carPosition=new Vector3(-26,.8f,2),carYaw=-90,onFoot=true,playerPosition=new Vector3(-46,7.34f,2),playerYaw=-90};
        var migrated=NeonExactPoiLayout.MigrateInterior(old);var again=NeonExactPoiLayout.MigrateInterior(migrated);
        CheckResult("one-time home save migration",migrated.poiLayoutRevision==NeonExactPoiLayout.Revision&&migrated.carPosition==new Vector3(-104,.8f,2)&&again.carPosition==migrated.carPosition&&old.carPosition==new Vector3(-26,.8f,2),"source untouched, ID unchanged, translated once");
        CheckResult("new interior checkpoint validates",VillaGarageTransition.IsValidInteriorState(migrated),"actual new world bounds");
        var prior=new VillaGarageTransition.SavedInteriorState{poiLayoutRevision=1,carPosition=migrated.carPosition};
        CheckResult("revision-one primary save stays in place",NeonExactPoiLayout.MigrateInterior(prior).carPosition==prior.carPosition,"no second primary-home translation");
        foreach(int revision in new[]{0,1})
        {
            MigrationProperty(NeonFontanellesHouse.PropertyId,revision,NeonFontanellesHouse.OriginalOrigin+new Vector3(5.5f,.04f,3.5f),NeonFontanellesHouse.OriginalOrigin+new Vector3(-2,NeonFontanellesHouse.ApartmentLevel+.06f,.7f),NeonExactPoiLayout.ProposedFontanellesOffset);
            MigrationProperty(NeonMeditationVilla.PropertyId,revision,NeonMeditationVilla.OriginalOrigin+NeonMeditationVilla.Rotation*new Vector3(-7.7f,.04f,4),NeonMeditationVilla.OriginalOrigin+NeonMeditationVilla.Rotation*new Vector3(-9.8f,NeonMeditationVilla.HouseFloor+.07f,25.1f),NeonExactPoiLayout.ProposedMeditationOffset);
        }
        CheckResult("outside Fontanelles arrival migration",Vector3.Distance(NeonExactPoiLayout.MigrateLegacyOutsidePosition(new Vector3(-895,.8f,750),1),NeonExactPoiLayout.FontanellesRoadAnchor+Vector3.up*.8f)<.002f,"public arrival follows actual native road, not merely the building delta");
        CheckResult("revision-one workshop stays in place",NeonExactPoiLayout.MigrateLegacyOutsidePosition(NeonTuningWorkshop.BayCenter,1)==NeonTuningWorkshop.BayCenter,"already translated exterior checkpoint unchanged");
    }
    static void MigrationProperty(string id,int revision,Vector3 carPosition,Vector3 footPosition,Vector3 delta)
    {
        var source=new VillaGarageTransition.SavedInteriorState{poiLayoutRevision=revision,homeId=id,carPosition=carPosition,onFoot=true,playerPosition=footPosition,carYaw=90,playerYaw=0,hasPropertyGateState=true,propertyGateOpen=true};
        var moved=NeonExactPoiLayout.MigrateInterior(source);var twice=NeonExactPoiLayout.MigrateInterior(moved);
        CheckResult(id+" revision-"+revision+" one-time save migration",moved.homeId==id&&moved.poiLayoutRevision==NeonExactPoiLayout.Revision&&Vector3.Distance(moved.carPosition,carPosition+delta)<.002f&&Vector3.Distance(moved.playerPosition,footPosition+delta)<.002f&&twice.carPosition==moved.carPosition&&source.carPosition==carPosition&&moved.hasPropertyGateState&&moved.propertyGateOpen,"IDs, gate state and input snapshot retained");
        CheckResult(id+" migrated checkpoint validates",VillaGarageTransition.IsValidInteriorState(moved),"actual translated local garage and interior bounds");
    }
    static void CheckPropertyGates(bool open)
    {
        bool fontHit=false,medHit=false;
        foreach(var h in Physics.RaycastAll(NeonFontanellesHouse.Point(new Vector3(-15,1.3f,-2)),NeonFontanellesHouse.Rotation*Vector3.right,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))if(fontanelles.IsGateCollider(h.collider))fontHit=true;
        foreach(var h in Physics.RaycastAll(NeonMeditationVilla.Point(new Vector3(0,1.3f,-17)),NeonMeditationVilla.Rotation*Vector3.forward,6,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))if(meditation.IsGateCollider(h.collider))medHit=true;
        CheckResult("Fontanelles gate "+(open?"opens":"closes"),fontanelles.GateOpen==open&&fontHit!=open,"actual controller and translated shutter collision, hit="+fontHit);
        CheckResult("Meditation gate "+(open?"opens":"closes"),meditation.GateOpen==open&&medHit!=open,"actual controller and translated shutter collision, hit="+medHit);
    }
    static void BeginFixtures()
    {
        savedPosition=body.position;savedRotation=body.rotation;savedVelocity=body.linearVelocity;savedAngular=body.angularVelocity;savedKinematic=body.isKinematic;savedCarEnabled=car.enabled;savedDoorOpen=homeDoor.RequestedOpen;
        savedFontanellesGate=fontanelles.GateRequestedOpen;savedMeditationGate=(bool)typeof(NeonMeditationVilla).GetField("gateRequested",Private).GetValue(meditation);
        var walker=car.GetComponent<GarageFirstPerson>();if(walker.IsOnFoot)typeof(GarageFirstPerson).GetMethod("EnterCar",Private).Invoke(walker,null);
        car.ClearDriverInput();car.enabled=false;body.isKinematic=true;fixtureActive=true;Place(NeonExactPoiLayout.HomeRoadAnchor+Vector3.up*.85f);
        CheckResult("Fontanelles controller accepts close fixture",fontanelles.RestoreGateRequest(false),"car is outside doorway safety volume");typeof(NeonMeditationVilla).GetField("gateRequested",Private).SetValue(meditation,false);
    }
    static void Place(Vector3 p){body.position=p;body.transform.SetPositionAndRotation(p,Quaternion.Euler(0,-90,0));Physics.SyncTransforms();}
    static void RestoreFixtures()
    {
        if(!fixtureActive)return;fixtureActive=false;
        if(body!=null){body.position=savedPosition;body.rotation=savedRotation;body.transform.SetPositionAndRotation(savedPosition,savedRotation);body.isKinematic=savedKinematic;if(!savedKinematic){body.linearVelocity=savedVelocity;body.angularVelocity=savedAngular;}}
        if(car!=null)car.enabled=savedCarEnabled;if(homeDoor!=null)homeDoor.RestoreRequestedState(savedDoorOpen);Physics.SyncTransforms();
        if(fontanelles!=null)fontanelles.RestoreGateRequest(savedFontanellesGate);if(meditation!=null)typeof(NeonMeditationVilla).GetField("gateRequested",Private).SetValue(meditation,savedMeditationGate);
    }
    static void Finish()
    {
        report.sceneShaAfter=Hash(ScenePath);report.mapShaAfter=Hash("Assets/Resources/NeonMap/MasterPlan.txt");
        CheckResult("scene and map files unchanged",report.sceneShaBefore==report.sceneShaAfter&&report.mapShaBefore==report.mapShaAfter,"runtime fixture only, no scene save");
        report.fontanellesPrefabShaAfter=Hash("Assets/Resources/FontanellesHouse/House.prefab");report.meditationPrefabShaAfter=Hash("Assets/Resources/MeditationVillaV2/MeditationVilla.prefab");
        CheckResult("both original property assets unchanged",report.fontanellesPrefabShaBefore==report.fontanellesPrefabShaAfter&&report.meditationPrefabShaBefore==report.meditationPrefabShaAfter,"full prefab assets retained; only runtime root translated");
        foreach(var pin in report.visualSourcePins)CheckResult("unchanged existing visual source "+pin.path,Hash(pin.path)==pin.sha256,"source/config SHA before and after actual geometry proof");
        bool pass=report.actualRuntimeGeometry&&report.isolatedPrefs;foreach(var c in report.checks)pass&=c.passed;report.completePoiAuditPass=pass;Save();
        Debug.Log("EXACT POI PLAYMODE "+(pass?"PASS":"FAIL")+" checks="+report.checks.Count+" obstructionPairs="+report.obstructionPairs+" supportFailures="+report.supportFailures+"; no Windows vehicle-driving acceptance");
        if(!EditorApplication.isPlayingOrWillChangePlaymode)
        {NeonPhase5AIsolatedPrefs.End(Flag);if(Application.isBatchMode)EditorApplication.Exit(pass?0:1);return;}
        NeonPhase5AIsolatedPrefs.Complete(Flag,pass);
    }
    [Serializable] sealed class VisualConversion
    {
        public string path,kind,sourceAsset,actualAsset,rule,sourceMesh,actualMesh,shader,mappedMaterial;
        public int originalTriangles,actualTriangles,subMeshStart,subMeshCount;
        public float maximumWorldVertexError,maximumWorldVertexBound;
        public List<string> pbrProperties=new List<string>();
    }
    [Serializable] sealed class VisualPin {public string path,sha256,expectedSha256;}
    sealed class ExpectedFinish {public Material material;public bool tiled;public Vector2 repeat;public string rule;}
    static readonly string[,] VisualPolicyPins={
        {"Assets/Scripts/OpenWorld/NeonVillaLuxuryFinish.cs","cb4af8ae34ba959639ca6f5c500d04d20c547ee354794c1c39250ffe68a9136d"},
        {"Assets/Scripts/OpenWorld/NeonVillaCompletionFinish.cs","3c07adff5c4e6f7176edf78bada2161bac74f4a09e3ad8a9defa2b1555609308"},
        {"Assets/Scripts/OpenWorld/NeonVillaSurfaceRefresh.cs","0ece1da323b12abd7b7fd97e9c9b9cb148b66d103deb3d9007802b075dd50484"},
        {"Assets/Resources/VillaLuxury/MeditationLuxury.prefab","42edd0313b56810ae2c492bb3338fb2168fb92fff7d200c1621c7049c030d58d"},
        {"Assets/Resources/VillaCompletion/SecondVillaCompletion.prefab","c624fe165afd538b23055e4a4563da222bb5be0e26c5b9ecf59297242e9cc30e"},
        {"Assets/Resources/VillaSurfaceRefresh/SecondSurfaceRefresh.prefab","2fe8db4327de67eaf8b666371f836842d8e0c149712e72a501e554c8a0d89982"}};
    static bool VisualSourcesMatch()
    {
        if(report.visualSourcePins.Count==0)for(int i=0;i<VisualPolicyPins.GetLength(0);i++)report.visualSourcePins.Add(new VisualPin{path=VisualPolicyPins[i,0],sha256=Hash(VisualPolicyPins[i,0]),expectedSha256=VisualPolicyPins[i,1]});
        for(int i=0;i<VisualPolicyPins.GetLength(0);i++)if(report.visualSourcePins[i].sha256!=VisualPolicyPins[i,1])return false;return true;
    }
    static T ExistingOverlay<T>(Transform root,string resource,string child) where T:Component
    {
        var template=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/"+resource+".prefab");var live=root.Find(child);
        return template!=null&&template.GetComponent<T>()!=null&&live!=null&&live.gameObject.activeInHierarchy?live.GetComponent<T>():null;
    }
    static ExpectedFinish ReconstructFinish(Transform root,Renderer renderer,Material original,int slot)
    {
        if(root.GetComponent<NeonMeditationVilla>()==null||!VisualSourcesMatch())return null;
        var result=new ExpectedFinish{material=original,rule="original prefab material"};string name=renderer.name;
        var luxury=ExistingOverlay<NeonVillaLuxuryFinish>(root,"VillaLuxury/MeditationLuxury","MeditationLuxury");
        var ls=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/VillaLuxury/MeditationLuxury.prefab").GetComponent<NeonVillaLuxuryFinish>();
        if(luxury!=null)
        {
            if(!luxury.meditation||luxury.meditation!=ls.meditation||luxury.oak!=ls.oak||luxury.marble!=ls.marble||luxury.basalt!=ls.basalt||luxury.redPlaster!=ls.redPlaster)return null;
            Material next=null;bool floor=false;
            // Exact predicates in pinned NeonVillaLuxuryFinish.Start, lines47-50.
            if(slot==0)
            {
                if(name.StartsWith("Villa living floor")||name=="Bedroom wood floor finish"||name.StartsWith("Meditation house floor")||name=="Meditation private floor"){next=ls.oak;floor=true;}
                if(name=="Bathroom tiled floor"||name=="Bathroom tiled rear wall"||name=="Meditation bathroom vanity top"||name=="Meditation kitchen island stone"||name=="Dining table top")next=ls.marble;
                if(name=="Meditation garage floor"||name=="Villa Interior Garage Floor"){next=ls.basalt;floor=true;}
                if(name=="Sa Cala continuous red side wall"||name=="Sa Cala house-end red panel"||name=="Sa Cala entry-end red panel")next=ls.redPlaster;
            }
            if(next!=null){var size=renderer.transform.localScale;var repeat=floor?new Vector2(Mathf.Abs(size.x)/2,Mathf.Abs(size.z)/2):new Vector2(Mathf.Max(Mathf.Abs(size.x),Mathf.Abs(size.z))/2,Mathf.Abs(size.y)/2);repeat.x=Mathf.Max(.25f,repeat.x);repeat.y=Mathf.Max(.25f,repeat.y);result=new ExpectedFinish{material=next,tiled=true,repeat=repeat,rule="NeonVillaLuxuryFinish.Start exact saved material + per-renderer metre tiling"};}
        }
        var completion=ExistingOverlay<NeonVillaCompletionFinish>(root,"VillaCompletion/SecondVillaCompletion","SecondVillaCompletion");
        var cs=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/VillaCompletion/SecondVillaCompletion.prefab").GetComponent<NeonVillaCompletionFinish>();
        if(completion!=null)
        {
            if(completion.meditation!=cs.meditation||completion.replaceLegacyVisuals!=cs.replaceLegacyVisuals||completion.surfaces.Length!=cs.surfaces.Length)return null;
            for(int i=0;i<cs.surfaces.Length;i++)
            {
                var a=cs.surfaces[i];var b=completion.surfaces[i];if(a.name!=b.name||a.prefix!=b.prefix||a.hide!=b.hide||a.disableCollision!=b.disableCollision||a.material!=b.material)return null;
                if(slot==0&&cs.replaceLegacyVisuals&&!a.hide&&a.material!=null&&(a.prefix?name.StartsWith(a.name,StringComparison.Ordinal):name==a.name))result=new ExpectedFinish{material=a.material,rule="NeonVillaCompletionFinish.Start / saved surfaces["+i+"] "+a.name};
            }
        }
        // Installation waits16 frames; this is the last source material pass.
        var refresh=ExistingOverlay<NeonVillaSurfaceRefresh>(root,"VillaSurfaceRefresh/SecondSurfaceRefresh","SecondSurfaceRefresh");
        var rs=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/VillaSurfaceRefresh/SecondSurfaceRefresh.prefab").GetComponent<NeonVillaSurfaceRefresh>();
        if(refresh!=null)
        {
            if(refresh.includeFirstExterior!=rs.includeFirstExterior||refresh.rules.Length!=rs.rules.Length)return null;
            for(int i=0;i<rs.rules.Length;i++){var a=rs.rules[i];var b=refresh.rules[i];if(a.objectName!=b.objectName||a.sourceMaterial!=b.sourceMaterial||a.prefix!=b.prefix||a.meterUV!=b.meterUV||a.material!=b.material)return null;}
            if(renderer.enabled)for(int i=0;i<rs.rules.Length;i++){var rule=rs.rules[i];if(rule.material!=null&&rule.Matches(renderer,result.material)){result=new ExpectedFinish{material=rule.material,rule="NeonVillaSurfaceRefresh.Apply / saved rules["+i+"] "+rule.objectName};break;}}
        }
        return result.rule=="original prefab material"?null:result;
    }
    static bool MatchMaterial(ExpectedFinish expected,Material actual,VisualConversion evidence)
    {
        var source=expected.material;if(source==null||actual==null||source.shader!=actual.shader||source.renderQueue!=actual.renderQueue||source.enableInstancing!=actual.enableInstancing||source.doubleSidedGI!=actual.doubleSidedGI||source.globalIlluminationFlags!=actual.globalIlluminationFlags)return false;
        if(!expected.tiled&&source!=actual)return false;
        var ka=source.shaderKeywords;var kb=actual.shaderKeywords;Array.Sort(ka,StringComparer.Ordinal);Array.Sort(kb,StringComparer.Ordinal);if(string.Join("|",ka)!=string.Join("|",kb))return false;
        evidence.shader=AssetIdentity(actual.shader);
        for(int i=0;i<source.shader.GetPropertyCount();i++)
        {
            string n=source.shader.GetPropertyName(i);var type=source.shader.GetPropertyType(i);bool same;
            if(type==ShaderPropertyType.Texture)
            {
                var repeat=expected.tiled&&(n=="_BaseMap"||n=="_BumpMap")?expected.repeat:source.GetTextureScale(n);
                same=source.GetTexture(n)==actual.GetTexture(n)&&repeat.Equals(actual.GetTextureScale(n))&&source.GetTextureOffset(n).Equals(actual.GetTextureOffset(n));
                evidence.pbrProperties.Add(n+"="+AssetIdentity(actual.GetTexture(n))+" scale="+actual.GetTextureScale(n).ToString("R")+" offset="+actual.GetTextureOffset(n).ToString("R"));
            }
            else if(type==ShaderPropertyType.Color){same=source.GetColor(n).Equals(actual.GetColor(n));evidence.pbrProperties.Add(n+"="+actual.GetColor(n).ToString("R"));}
            else if(type==ShaderPropertyType.Vector){same=source.GetVector(n).Equals(actual.GetVector(n));evidence.pbrProperties.Add(n+"="+actual.GetVector(n).ToString("R"));}
            else if(type==ShaderPropertyType.Int){same=source.GetInteger(n)==actual.GetInteger(n);evidence.pbrProperties.Add(n+"="+actual.GetInteger(n));}
            else{same=source.GetFloat(n).Equals(actual.GetFloat(n));evidence.pbrProperties.Add(n+"="+actual.GetFloat(n).ToString("R"));}
            if(!same)return false;
        }
        return true;
    }
    sealed class DrawMesh {public Vector3[] p,n;public Vector2[] uv;public int[][] triangles;}
    static DrawMesh ReadDrawMesh(Mesh mesh,int first,int count,Matrix4x4 matrix)
    {
        if(mesh==null||first<0||count<1||first+count>mesh.subMeshCount)return null;
        var method=typeof(MeshUtility).GetMethod("AcquireReadOnlyMeshData",BindingFlags.Public|BindingFlags.Static,null,new[]{typeof(Mesh)},null);
        using(var snapshot=method!=null?(Mesh.MeshDataArray)method.Invoke(null,new object[]{mesh}):Mesh.AcquireReadOnlyMeshData(mesh))
        {
            var data=snapshot[0];if(!data.HasVertexAttribute(VertexAttribute.Normal)||!data.HasVertexAttribute(VertexAttribute.TexCoord0))return null;
            var result=new DrawMesh{triangles=new int[count][]};
            using(var a=new NativeArray<Vector3>(data.vertexCount,Allocator.Temp)){data.GetVertices(a);result.p=a.ToArray();data.GetNormals(a);result.n=a.ToArray();}
            using(var a=new NativeArray<Vector2>(data.vertexCount,Allocator.Temp)){data.GetUVs(0,a);result.uv=a.ToArray();}
            var normalMatrix=matrix.inverse.transpose;
            for(int i=0;i<result.p.Length;i++){result.p[i]=matrix.MultiplyPoint3x4(result.p[i]);result.n[i]=normalMatrix.MultiplyVector(result.n[i]).normalized;}
            for(int sub=0;sub<count;sub++)
            {
                var descriptor=data.GetSubMesh(first+sub);if(descriptor.topology!=MeshTopology.Triangles)return null;var t=new int[descriptor.indexCount];
                if(data.indexFormat==IndexFormat.UInt32){var indices=data.GetIndexData<uint>();for(int i=0;i<t.Length;i++)t[i]=checked((int)indices[descriptor.indexStart+i]+descriptor.baseVertex);}
                else{var indices=data.GetIndexData<ushort>();for(int i=0;i<t.Length;i++)t[i]=indices[descriptor.indexStart+i]+descriptor.baseVertex;}result.triangles[sub]=t;
            }
            return result;
        }
    }
    static float WorldUlp(Vector3 p)
    {float magnitude=Mathf.Max(1,Mathf.Abs(p.x),Mathf.Abs(p.y),Mathf.Abs(p.z));return BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(magnitude)+1)-magnitude;}
    static bool MatchDrawGeometry(DrawMesh original,DrawMesh actual,VisualConversion evidence)
    {
        if(original==null||actual==null||original.triangles.Length!=actual.triangles.Length)return false;
        for(int sub=0;sub<original.triangles.Length;sub++)
        {
            var a=original.triangles[sub];var b=actual.triangles[sub];if(a.Length!=b.Length||a.Length%3!=0)return false;var used=new bool[b.Length/3];
            evidence.originalTriangles+=a.Length/3;evidence.actualTriangles+=b.Length/3;
            for(int i=0;i<a.Length;i+=3)
            {
                bool matched=false;
                for(int j=0;j<b.Length&&!matched;j+=3)if(!used[j/3])for(int cyclic=0;cyclic<3&&!matched;cyclic++)
                {
                    bool same=true;float error=0,bound=0;
                    for(int k=0;k<3;k++){int ai=a[i+k],bi=b[j+(k+cyclic)%3];float delta=Vector3.Distance(original.p[ai],actual.p[bi]),limit=16*Mathf.Max(WorldUlp(original.p[ai]),WorldUlp(actual.p[bi]));if(delta>limit||!original.uv[ai].Equals(actual.uv[bi])||Vector3.Distance(original.n[ai],actual.n[bi])>0.00001f){same=false;break;}error=Mathf.Max(error,delta);bound=Mathf.Max(bound,limit);}
                    if(same){used[j/3]=matched=true;evidence.maximumWorldVertexError=Mathf.Max(evidence.maximumWorldVertexError,error);evidence.maximumWorldVertexBound=Mathf.Max(evidence.maximumWorldVertexBound,bound);}
                }
                if(!matched)return false;
            }
        }
        return true;
    }
    static bool ProveOriginalDraw(Transform root,Transform prefabRoot,Transform source,Transform actual,VisualConversion evidence)
    {
        var sf=source.GetComponent<MeshFilter>();var af=actual.GetComponent<MeshFilter>();var sr=source.GetComponent<MeshRenderer>();var ar=actual.GetComponent<MeshRenderer>();
        if(sf==null||af==null||sr==null||ar==null||sf.sharedMesh==null||af.sharedMesh==null||sr.sharedMaterials.Length!=ar.sharedMaterials.Length)return false;
        int first=ar.isPartOfStaticBatch?ar.subMeshStartIndex:0,count=sf.sharedMesh.subMeshCount;if(count!=sr.sharedMaterials.Length)return false;
        evidence.sourceMesh=AssetIdentity(sf.sharedMesh);evidence.actualMesh=AssetIdentity(af.sharedMesh);evidence.subMeshStart=first;evidence.subMeshCount=count;
        var relative=Matrix4x4.identity;for(var node=source;node!=prefabRoot;node=node.parent){if(node==null)return false;relative=Matrix4x4.TRS(node.localPosition,node.localRotation,node.localScale)*relative;}
        var sourceMatrix=root.localToWorldMatrix*relative;
        return MatchDrawGeometry(ReadDrawMesh(sf.sharedMesh,0,count,sourceMatrix),ReadDrawMesh(af.sharedMesh,first,count,ar.localToWorldMatrix),evidence);
    }
    static bool ProveExistingVisual(Transform root,Transform prefabRoot,Transform source,Transform actual,Component component,string key,UnityEngine.Object before,UnityEngine.Object after)
    {
        var evidence=new VisualConversion{path=RelativePath(prefabRoot,source),sourceAsset=AssetIdentity(before),actualAsset=AssetIdentity(after)};
        if(component is MeshFilter&&key=="m_Mesh"&&before is Mesh&&after is Mesh)
        {
            var renderer=actual.GetComponent<MeshRenderer>();if(renderer==null||!renderer.isPartOfStaticBatch)return false;
            evidence.kind="Static batch: complete original world triangle/normal/UV0 multiset in actual renderer draw range";
            if(!ProveOriginalDraw(root,prefabRoot,source,actual,evidence))return false;
        }
        else if(component is Renderer&&key.StartsWith("m_Materials.Array.data[",StringComparison.Ordinal)&&before is Material original&&after is Material changed)
        {
            int open=key.LastIndexOf('[');if(!int.TryParse(key.Substring(open+1,key.Length-open-2),out int slot))return false;
            var renderer=actual.GetComponent<Renderer>();if(renderer==null)return false;var expected=ReconstructFinish(root,renderer,original,slot);if(expected==null)return false;
            evidence.kind="Existing pinned visual finish with full live mesh/PBR reference proof";evidence.rule=expected.rule;evidence.mappedMaterial=AssetIdentity(expected.material);
            if(!MatchMaterial(expected,changed,evidence)||!ProveOriginalDraw(root,prefabRoot,source,actual,evidence))return false;
        }
        else return false;
        report.visualConversions.Add(evidence);return true;
    }
    public static void ValidateVisualReferenceFixtures()
    {
        var original=new DrawMesh{p=new[]{new Vector3(2000,3,-3000),new Vector3(2001,3,-3000),new Vector3(2000,3,-2999)},n=new[]{Vector3.up,Vector3.up,Vector3.up},uv=new[]{Vector2.zero,Vector2.right,Vector2.up},triangles=new[]{new[]{0,1,2}}};
        DrawMesh Copy()=>new DrawMesh{p=(Vector3[])original.p.Clone(),n=(Vector3[])original.n.Clone(),uv=(Vector2[])original.uv.Clone(),triangles=new[]{new[]{0,1,2}}};
        void Expect(DrawMesh actual,bool pass,string name){if(MatchDrawGeometry(original,actual,new VisualConversion())!=pass)throw new InvalidOperationException("Visual original-geometry fixture failed: "+name);}
        Expect(Copy(),true,"identical world geometry");var shape=Copy();shape.triangles[0]=new[]{1,2,0};Expect(shape,true,"cyclic source order");
        shape=Copy();shape.triangles[0]=new[]{2,1,0};Expect(shape,false,"changed winding rejected");shape=Copy();shape.triangles[0]=Array.Empty<int>();Expect(shape,false,"missing source face rejected");
        shape=Copy();shape.p[0].x=BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(shape.p[0].x)+1);Expect(shape,true,"one world binary32 ULP rebasing");
        shape=Copy();shape.p[0].x+=.02f;Expect(shape,false,"actual centimetre displacement rejected");shape=Copy();shape.uv[0]=new Vector2(.1f,0);Expect(shape,false,"changed source UV0 rejected");
        shape=Copy();shape.n[0]=Vector3.right;Expect(shape,false,"changed source normal rejected");shape=Copy();shape.triangles=new[]{new[]{0,1,2},new[]{0,1,2}};Expect(shape,false,"unrelated draw range rejected");
        if(report!=null)CheckResult("visual original-world-geometry regression fixtures",true,"9 exact-subrange/complete-multiset/winding/UV0/normal and derived-world-ULP tests; real geometry loss still rejected");
    }
    static void ValidateNativeVisualFixtures()
    {
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/VillaLuxury/MeditationLuxury.prefab");var source=asset.GetComponent<NeonVillaLuxuryFinish>().oak;
        Material material=null;GameObject root=null;var generated=new HashSet<Mesh>();
        try
        {
            material=new Material(source);var expected=new ExpectedFinish{material=source,tiled=true,repeat=new Vector2(2,3)};
            void Reset(){material.CopyPropertiesFromMaterial(source);material.SetTextureScale("_BaseMap",expected.repeat);material.SetTextureScale("_BumpMap",expected.repeat);}
            Reset();if(!MatchMaterial(expected,material,new VisualConversion()))throw new InvalidOperationException("Actual legal finish material clone fixture failed");
            material.SetTextureScale("_BaseMap",new Vector2(5,7));if(MatchMaterial(expected,material,new VisualConversion()))throw new InvalidOperationException("Illegal material tiling was accepted");Reset();
            if(source.HasProperty("_BaseColor")){var color=material.GetColor("_BaseColor");color.r+=.125f;material.SetColor("_BaseColor",color);if(MatchMaterial(expected,material,new VisualConversion()))throw new InvalidOperationException("Illegal PBR colour was accepted");Reset();}
            if(source.HasProperty("_Smoothness")){material.SetFloat("_Smoothness",source.GetFloat("_Smoothness")+.125f);if(MatchMaterial(expected,material,new VisualConversion()))throw new InvalidOperationException("Illegal PBR smoothness was accepted");Reset();}
            if(source.GetTexture("_BaseMap")!=null){material.SetTexture("_BaseMap",null);if(MatchMaterial(expected,material,new VisualConversion()))throw new InvalidOperationException("Missing original PBR texture was accepted");Reset();}
            CheckResult("native legal-material and mutation fixtures",true,"real source material clone accepted; changed tiling/colour/smoothness/missing texture rejected without modifying any production material");
            root=new GameObject("POI audit-only static-batch fixture");root.transform.position=new Vector3(2000,100,-3000);
            var cubes=new GameObject[2];var before=new DrawMesh[2];Mesh builtin=null;
            for(int i=0;i<2;i++)
            {
                cubes[i]=GameObject.CreatePrimitive(PrimitiveType.Cube);cubes[i].transform.SetParent(root.transform,false);cubes[i].transform.localPosition=new Vector3(i*4,0,0);cubes[i].transform.localScale=new Vector3(1+i,2,.3f);
                UnityEngine.Object.DestroyImmediate(cubes[i].GetComponent<Collider>());var renderer=cubes[i].GetComponent<MeshRenderer>();renderer.sharedMaterial=material;builtin=cubes[i].GetComponent<MeshFilter>().sharedMesh;before[i]=ReadDrawMesh(builtin,0,1,renderer.localToWorldMatrix);
            }
            StaticBatchingUtility.Combine(cubes,root);
            for(int i=0;i<2;i++)
            {
                var renderer=cubes[i].GetComponent<MeshRenderer>();var mesh=cubes[i].GetComponent<MeshFilter>().sharedMesh;if(mesh!=builtin&&!AssetDatabase.Contains(mesh))generated.Add(mesh);
                if(!renderer.isPartOfStaticBatch||!MatchDrawGeometry(before[i],ReadDrawMesh(mesh,renderer.subMeshStartIndex,1,renderer.localToWorldMatrix),new VisualConversion()))throw new InvalidOperationException("Actual static-batch renderer submesh/world geometry fixture failed for "+i);
            }
            CheckResult("native actual static-batch draw-range fixture",true,"two independently transformed real cubes combined; each renderer's exact original triangle/UV0/normal multiset recovered only from its actual submesh range");
        }
        finally{if(root!=null)UnityEngine.Object.DestroyImmediate(root);foreach(var mesh in generated)if(mesh!=null)UnityEngine.Object.DestroyImmediate(mesh);if(material!=null)UnityEngine.Object.DestroyImmediate(material);}
    }

    static bool NearPoi(Rect b){foreach(var r in NeonExactPoiLayout.ProposedReservations)if(Rect.MinMaxRect(r.xMin-30,r.yMin-30,r.xMax+30,r.yMax+30).Overlaps(b))return true;return false;}
    static IEnumerable<Vector2Int> Cells(Rect b){for(int z=Mathf.FloorToInt(b.yMin/32);z<=Mathf.FloorToInt(b.yMax/32);z++)for(int x=Mathf.FloorToInt(b.xMin/32);x<=Mathf.FloorToInt(b.xMax/32);x++)yield return new Vector2Int(x,z);}
    static IEnumerable<RoadFace> Query(Rect b){var found=new HashSet<RoadFace>();foreach(var key in Cells(b))if(index.TryGetValue(key,out var list))foreach(var f in list)if(f.bounds.xMin<=b.xMax&&f.bounds.xMax>=b.xMin&&f.bounds.yMin<=b.yMax&&f.bounds.yMax>=b.yMin)found.Add(f);return found;}
    static Rect BoundsXZ(Vector3[] p){float x0=float.PositiveInfinity,z0=x0,x1=float.NegativeInfinity,z1=x1;foreach(var v in p){x0=Mathf.Min(x0,v.x);z0=Mathf.Min(z0,v.z);x1=Mathf.Max(x1,v.x);z1=Mathf.Max(z1,v.z);}return Rect.MinMaxRect(x0,z0,x1,z1);}
    static Vector3[] BoxCorners(BoxCollider b){var p=new Vector3[8];for(int i=0;i<8;i++)p[i]=b.transform.TransformPoint(b.center+Vector3.Scale(b.size*.5f,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));return p;}
    // Editor mesh snapshots can read imported meshes without changing their
    // Read/Write import flags or mutating the mesh asset.
    public static void ReadWorldMesh(Mesh mesh,Transform transform,out Vector3[] vertices,out int[] triangles)
    {
        var method=typeof(MeshUtility).GetMethod("AcquireReadOnlyMeshData",BindingFlags.Public|BindingFlags.Static,null,new[]{typeof(Mesh)},null);
        using(var snapshot=method!=null?(Mesh.MeshDataArray)method.Invoke(null,new object[]{mesh}):Mesh.AcquireReadOnlyMeshData(mesh))
        {
            var data=snapshot[0];using(var v=new NativeArray<Vector3>(data.vertexCount,Allocator.Temp)){data.GetVertices(v);vertices=v.ToArray();}
            var t=new List<int>();
            for(int sub=0;sub<data.subMeshCount;sub++)
            {
                var descriptor=data.GetSubMesh(sub);if(descriptor.topology!=MeshTopology.Triangles)continue;
                if(data.indexFormat==IndexFormat.UInt32){var indices=data.GetIndexData<uint>();for(int i=0;i<descriptor.indexCount;i++)t.Add(checked((int)indices[descriptor.indexStart+i]+descriptor.baseVertex));}
                else{var indices=data.GetIndexData<ushort>();for(int i=0;i<descriptor.indexCount;i++)t.Add(indices[descriptor.indexStart+i]+descriptor.baseVertex);}
            }
            triangles=t.ToArray();
        }
        for(int i=0;i<vertices.Length;i++)vertices[i]=transform.TransformPoint(vertices[i]);
    }
    static void Save(){Directory.CreateDirectory(Folder);File.WriteAllText(Path.Combine(Folder,"PlayMode-POI-Pruefung.json"),JsonUtility.ToJson(report,true),new UTF8Encoding(false));}
    static string Hash(string path){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
}
#endif
