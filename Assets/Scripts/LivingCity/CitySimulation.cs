using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NeonDistrict.LivingCity
{
    // Scene-owned downtown traffic. Other batch validations stay opt-in.
    [DefaultExecutionOrder(-100)]
    public sealed class CitySimulation : MonoBehaviour
    {
        public CityRoadNetwork Roads { get; private set; }
        public CityIntersection Intersection { get; private set; }
        public readonly List<CityVehicleAgent> Vehicles=new List<CityVehicleAgent>();
        public readonly List<CityPedestrian> Pedestrians=new List<CityPedestrian>();
        public bool Ready { get; private set; }
        public string Status { get; private set; }="Waiting for loaded roads";
        public bool DebugOverlay=false;
        public bool AutomaticPopulation=true;
        private CitySignalPresentation presentation;
        private Transform player;
        private Camera view;
        private float nextValidate, nextSpawn, nextHornPoll;
        private int trip=2;
        private readonly Queue<CityVehicleAgent> pool=new Queue<CityVehicleAgent>();
        private readonly HashSet<CityVehicleAgent> suspended=new HashSet<CityVehicleAgent>();
        private readonly CityPedestrian[] pedestrianSlots=new CityPedestrian[2];
        private readonly Dictionary<Vector2Int,List<CityVehicleAgent>> spatial=new Dictionary<Vector2Int,List<CityVehicleAgent>>();
        private readonly Stack<List<CityVehicleAgent>> buckets=new Stack<List<CityVehicleAgent>>();
        private readonly HashSet<CityVehicleAgent> dormant=new HashSet<CityVehicleAgent>();
        private Plane[] planes=new Plane[6];
        public int NearbyVehicleCount(Vector3 p,float radius)
        {
            int total=0; int n=Mathf.CeilToInt(radius/16f); Vector2Int center=Cell(p);
            for(int x=-n;x<=n;x++) for(int z=-n;z<=n;z++) if(spatial.TryGetValue(center+new Vector2Int(x,z),out var list))
                foreach(var agent in list) if((agent.transform.position-p).sqrMagnitude<radius*radius) total++;
            return total;
        }
        public void SetObserver(Transform observer, Camera camera) { player=observer; view=camera; }
        private static Vector2Int Cell(Vector3 p)=>new Vector2Int(Mathf.FloorToInt(p.x/16f),Mathf.FloorToInt(p.z/16f));
        public static bool ShouldInstall(bool batchMode, string[] arguments)
        {
            return Array.IndexOf(arguments,"-noLivingCity")<0 &&
                (!batchMode || Array.IndexOf(arguments,"-livingCityPilot")>=0);
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void SubscribeSceneLoads()
        {
            SceneManager.sceneLoaded-=InstallLoaded;
            SceneManager.sceneLoaded+=InstallLoaded;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install() { InstallForScene(SceneManager.GetActiveScene()); }
        private static void InstallLoaded(Scene scene, LoadSceneMode mode) { InstallForScene(scene); }
        public static void InstallForScene(Scene scene)
        {
            if(NeonMapRebuildMode.Enabled)return;
            if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity" ||
               !ShouldInstall(Application.isBatchMode,Environment.GetCommandLineArgs())) return;
            foreach(var root in scene.GetRootGameObjects())
                if(root.GetComponentInChildren<CitySimulation>(true)!=null) return;
            var owner=new GameObject("Living City downtown traffic");
            SceneManager.MoveGameObjectToScene(owner,scene);
            owner.AddComponent<CitySimulation>();
        }
        private void Awake()
        {
            if(NeonMapRebuildMode.Enabled){enabled=false;return;}
            Roads=CityRoadNetwork.BuildPilot();
            Intersection=gameObject.AddComponent<CityIntersection>();
            Intersection.enabled=false;
        }
        private void Update()
        {
            if(player==null) { var car=FindAnyObjectByType<PrototypeCarController>(); if(car!=null) player=car.transform; }
            if(view==null || !view.isActiveAndEnabled) view=Camera.main;
            if(view!=null) GeometryUtility.CalculateFrustumPlanes(view,planes);
            if(!Ready && Time.time>=nextValidate)
            {
                nextValidate=Time.time+2f;
                Physics.SyncTransforms();
                if(Roads.Validate(out string reason))
                {
                    if(presentation==null) { presentation=gameObject.AddComponent<CitySignalPresentation>(); presentation.Initialize(Intersection); }
                    if(presentation.ReadyForTraffic)
                    {
                        Ready=true; Status="Downtown traffic active"; Intersection.enabled=true;
                        if(AutomaticPopulation) Populate();
                        Debug.Log("LIVING CITY READY: twelve validated workshop movements; shared signals="+presentation.UsesEnvironmentPhysics);
                    }
                    else Status="Waiting for shared signal colliders";
                }
                else Status=reason;
            }
            if(!Ready) return;
            int crossing=0; foreach(var p in Pedestrians) if(p!=null && p.isActiveAndEnabled && p.InCrossing) crossing++;
            Intersection.SetPedestrianOccupancy(crossing);
            // Listen to the existing horn actuator without modifying the player's input or audio.
            if(Time.time>=nextHornPoll)
            {
                nextHornPoll=Time.time+.1f;
                if(player!=null) { var horn=player.GetComponent<NeonVehicleHorn>(); if(horn!=null && horn.HornSource!=null && horn.HornSource.isPlaying) CityPedestrian.ReactToHorn(player.position,20f); }
            }
            if(AutomaticPopulation && Time.time>=nextSpawn) { nextSpawn=Time.time+2f; MaintainPopulation(); }
        }
        private void FixedUpdate()
        {
            if(!Ready) return;
            foreach(var item in spatial.Values) { item.Clear(); buckets.Push(item); } spatial.Clear();
            foreach(var agent in Vehicles)
            {
                if(agent==null || !agent.gameObject.activeSelf) continue;
                var key=Cell(agent.transform.position);
                if(!spatial.TryGetValue(key,out var list)) { list=buckets.Count>0?buckets.Pop():new List<CityVehicleAgent>(8); spatial.Add(key,list); }
                list.Add(agent);
                // Check the body's actual horizontal position, not its nearest
                // projected route point, which can lie on a different surface.
                Vector3 contact=agent.transform.position;
                contact.y=agent.Route.Sample(agent.Progress).y;
                bool road=Roads.GroundReady(contact);
                if(!road)
                {
                    if(suspended.Add(agent))
                    {
                        // Last resort when a chunk disappears under the car.
                        // Never restore an old velocity into a changed scene.
                        agent.Motor.Submit(new CityDriveCommand {Brake=1f});
                        agent.Motor.Step(Time.fixedDeltaTime);
                        agent.Motor.Body.linearVelocity=Vector3.zero;
                        agent.Motor.Body.angularVelocity=Vector3.zero;
                        agent.Motor.Body.isKinematic=true;
                    }
                    Status="Streaming hold: NPC stopped";
                    continue;
                }
                if(suspended.Contains(agent))
                {
                    Physics.SyncTransforms();
                    if(!VolumeClear(agent.transform.position,agent.transform.rotation,agent.transform,agent.Configuration)) continue;
                    agent.Motor.Body.isKinematic=false;
                    agent.Motor.Body.linearVelocity=Vector3.zero;
                    agent.Motor.Body.angularVelocity=Vector3.zero;
                    suspended.Remove(agent); Status="Pilot active";
                }
                float distance=player==null?0f:Vector3.Distance(player.position,agent.transform.position);
                bool visible=Visible(agent.transform.position);
                var tier=distance>400f && !visible && !agent.HasReservation?CitySimulationTier.Dormant:
                    distance>170f && !visible?CitySimulationTier.Reduced:CitySimulationTier.Full;
                agent.SetTier(tier);
                if(tier==CitySimulationTier.Dormant)
                {
                    if(dormant.Add(agent)) { agent.Motor.Body.linearVelocity=Vector3.zero; agent.Motor.Body.angularVelocity=Vector3.zero; agent.Motor.Body.isKinematic=true; }
                    continue;
                }
                if(dormant.Contains(agent))
                {
                    if(!VolumeClear(agent.transform.position,agent.transform.rotation,agent.transform,agent.Configuration)) continue;
                    dormant.Remove(agent); agent.Motor.Body.isKinematic=false;
                }
                agent.Step(Time.fixedDeltaTime);
            }
        }
        public void Populate(bool respectVisibility=true)
        {
            if(!Ready) return;
            int[] initialVariants={6,7,4,5};
            int initialCount=Mathf.Min(initialVariants.Length,TrafficTarget);
            for(int i=0;i<initialCount;i++) Spawn(Roads.Routes[i*3+(i%3)],initialVariants[i],respectVisibility);
            EnsurePedestrians(respectVisibility);
        }
        private void EnsurePedestrians(bool respectVisibility)
        {
            for(int i=0;i<pedestrianSlots.Length;i++)
            {
                int target=NeonGameSettings.TrafficDensity==3?0:NeonGameSettings.TrafficDensity==0||NeonCityLighting.NightActive?1:2;
                var existing=pedestrianSlots[i];
                if(i>=target)
                {
                    if(existing!=null && existing.gameObject.activeSelf && (target==0 || SafeToRecycle(existing.transform.position))) existing.gameObject.SetActive(false);
                    continue;
                }
                if(existing!=null)
                {
                    if(!existing.gameObject.activeSelf && (!respectVisibility || SafeToRecycle(existing.transform.position)))
                    {
                        Vector3 spot=existing.transform.position;
                        if(Physics.OverlapBox(spot+Vector3.up*.9f,new Vector3(.4f,.8f,.4f),Quaternion.identity,Physics.AllLayers,QueryTriggerInteraction.Ignore).Length==0) existing.gameObject.SetActive(true);
                    }
                    continue;
                }
                Vector3[] path=CityPedestrianNavigation.BuildPilotPath(i==1);
                if(respectVisibility && !SafeToRecycle(path[0])) continue;
                Physics.SyncTransforms();
                // The box begins above the sidewalk and contains the new person.
                if(Physics.OverlapBox(path[0]+Vector3.up*.9f,new Vector3(.4f,.8f,.4f),Quaternion.identity,Physics.AllLayers,QueryTriggerInteraction.Ignore).Length!=0) continue;
                var p=CityPedestrian.Create(transform,Intersection,path,i);
                if(p!=null) { p.SetCrossingSegments(CityPedestrianNavigation.PilotCrossingSegment); pedestrianSlots[i]=p; Pedestrians.Add(p); }
            }
        }
        public CityVehicleAgent Spawn(CityRoute route,int variant,bool requireHidden=true)
        {
            if(!Ready || route==null) return null;
            var configuration=pool.Count>0?pool.Peek().Configuration:CityVehicleConfiguration.For(variant);
            if(configuration==null) { Status="Civilian traffic assets unavailable"; return null; }
            Vector3 p=route.Sample(0f)+Vector3.up*.75f;
            if(requireHidden && !SafeToRecycle(p)) return null;
            Physics.SyncTransforms();
            Quaternion rotation=Quaternion.LookRotation(route.Tangent(0f));
            if(!Roads.GroundReady(route.Sample(0f)) || !VolumeClear(p,rotation,null,configuration)) return null;
            CityVehicleAgent agent;
            if(pool.Count>0) { agent=pool.Dequeue(); agent.gameObject.SetActive(true); agent.ResetTrip(route,p,Quaternion.LookRotation(route.Tangent(0f))); }
            else
            {
                var root=new GameObject("NPC traffic " + variant); root.transform.SetParent(transform,false); root.transform.SetPositionAndRotation(p,Quaternion.LookRotation(route.Tangent(0f)));
                agent=root.AddComponent<CityVehicleAgent>(); agent.Initialize(route,Roads,Intersection,variant); Vehicles.Add(agent);
            }
            return agent;
        }
        private static int TrafficTarget
        {
            get
            {
                int density=NeonGameSettings.TrafficDensity;
                int day=density==3?0:density==0?3:density==2?10:6;
                return NeonCityLighting.NightActive && day>0?Mathf.Max(1,Mathf.RoundToInt(day*.7f)):day;
            }
        }
        private void MaintainPopulation()
        {
            foreach(var agent in Vehicles)
                if(agent!=null && agent.gameObject.activeSelf && agent.Completed && SafeToRecycle(agent.transform.position))
                { suspended.Remove(agent); dormant.Remove(agent); agent.gameObject.SetActive(false); pool.Enqueue(agent); }
            int active=0; foreach(var agent in Vehicles) if(agent!=null && agent.gameObject.activeSelf) active++;
            if(active>TrafficTarget)
            {
                foreach(var agent in Vehicles)
                    if(active>TrafficTarget && agent!=null && agent.gameObject.activeSelf && (TrafficTarget==0 || SafeToRecycle(agent.transform.position)))
                    { suspended.Remove(agent); dormant.Remove(agent); agent.gameObject.SetActive(false); pool.Enqueue(agent); active--; }
            }
            if(active<TrafficTarget) { var route=Roads.Routes[(trip*5)%Roads.Routes.Count]; Spawn(route,trip++,true); }
            EnsurePedestrians(true);
        }
        // Checks fresh physics, including player, pedestrians and newly spawned
        // objects. An optional owner is ignored when resuming a held vehicle.
        private static bool VolumeClear(Vector3 position,Quaternion rotation,Transform owner,CityVehicleConfiguration configuration)
        {
            var center=position+Vector3.up*((configuration.Height-1.05f)*.5f);
            var half=new Vector3(configuration.Width*.5f+.12f,(configuration.Height-.05f)*.5f,configuration.Length*.5f+.25f);
            var hits=Physics.OverlapBox(center,half,rotation,Physics.AllLayers,QueryTriggerInteraction.Ignore);
            foreach(var hit in hits)
                if(hit!=null && (owner==null || (hit.transform!=owner && !hit.transform.IsChildOf(owner)))) return false;
            return true;
        }
        private bool SafeToRecycle(Vector3 p) => player!=null && player.gameObject.activeInHierarchy && view!=null && view.isActiveAndEnabled && Vector3.Distance(player.position,p)>45f && !Visible(p);
        private bool Visible(Vector3 p) => view!=null && GeometryUtility.TestPlanesAABB(planes,new Bounds(p+Vector3.up,new Vector3(6f,4f,6f)));
        private void OnGUI()
        {
        if (NeonDroneMode.IsActive) return;
            if(!DebugOverlay) return;
            GUILayout.BeginArea(new Rect(12,12,560,150),GUI.skin.box);
            GUILayout.Label("LIVING CITY AI 1.0 — pilot / F8 debug");
            GUILayout.Label(Status); GUILayout.Label(Intersection!=null?Intersection.PhaseName:"");
            int active=0; foreach(var v in Vehicles) if(v!=null && v.gameObject.activeSelf) active++;
            GUILayout.Label($"Vehicles {active} | pooled {pool.Count} | pedestrians {Pedestrians.Count} | stream holds {suspended.Count}");
            if(Roads!=null) GUILayout.Label($"Inventory: legacy {Roads.LegacyLaneSegmentCount}, 5A.2 {Roads.Phase5A2LaneCount}, 5A.3 {Roads.Phase5A3LaneCount}; candidates BLOCKED");
            GUILayout.EndArea();
        }
        private void LateUpdate() { if(Input.GetKeyDown(KeyCode.F8)) DebugOverlay=!DebugOverlay; }
        private void OnDrawGizmos()
        {
            if(!DebugOverlay || Roads==null) return;
            foreach(var route in Roads.Routes) { Gizmos.color=route.Turn==0?Color.cyan:route.Turn<0?Color.magenta:Color.yellow; for(int i=1;i<route.Points.Length;i++) Gizmos.DrawLine(route.Points[i-1]+Vector3.up*.15f,route.Points[i]+Vector3.up*.15f); Gizmos.DrawWireSphere(route.Sample(route.StopDistance),.6f); }
            Gizmos.color=new Color(1,0,0,.2f); Gizmos.DrawWireCube(CityRoadNetwork.Center+Vector3.up,new Vector3(24,2,24));
#if UNITY_EDITOR
            foreach(var v in Vehicles) if(v!=null && v.gameObject.activeSelf) UnityEditor.Handles.Label(v.transform.position+Vector3.up*2f,$"{v.State} {v.Motor.Speed*3.6f:F0} km/h {v.Progress:F1}m");
#endif
        }
    }
}
