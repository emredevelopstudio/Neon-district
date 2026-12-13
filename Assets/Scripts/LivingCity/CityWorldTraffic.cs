using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NeonDistrict.LivingCity
{
    // Public-road traffic follows directed lane geometry. The separate circuits and
    // their pit/access meshes are never included in this inventory.
    public sealed partial class CityWorldTraffic : MonoBehaviour
    {
        public sealed class Lane
        {
            public readonly string Id;
            public readonly Vector3[] Points;
            public readonly float[] Distances;
            public readonly float Length;
            public readonly bool Motorway;
            public Lane(string id, IReadOnlyList<Vector3> points, bool motorway)
            {
                Id=id; Motorway=motorway; Points=new Vector3[points.Count]; Distances=new float[points.Count];
                for(int i=0;i<points.Count;i++){Points[i]=points[i];if(i>0)Distances[i]=Distances[i-1]+Vector3.Distance(Points[i-1],Points[i]);}
                Length=Distances[Distances.Length-1];
            }
            public Vector3 Sample(float s)
            {
            using var cpu=CpuTrace(CpuArea.Sample);
                s=Mathf.Clamp(s,0,Length);
                for(int i=1;i<Distances.Length;i++)if(s<=Distances[i]){CpuRouteVisits(CpuArea.Sample,i,Points.Length);return Vector3.Lerp(Points[i-1],Points[i],Mathf.InverseLerp(Distances[i-1],Distances[i],s));}
                CpuRouteVisits(CpuArea.Sample,Math.Max(0,Distances.Length-1),Points.Length);
                return Points[Points.Length-1];
            }
            public Vector3 Tangent(float s)
            {
            using var cpu=CpuTrace(CpuArea.Tangent);
                s=Mathf.Clamp(s,0,Length);
                for(int i=1;i<Distances.Length;i++)if(s<=Distances[i]){CpuRouteVisits(CpuArea.Tangent,i,Points.Length);return (Points[i]-Points[i-1]).normalized;}
                CpuRouteVisits(CpuArea.Tangent,Math.Max(0,Distances.Length-1),Points.Length);
                return (Points[Points.Length-1]-Points[Points.Length-2]).normalized;
            }
            public float Project(Vector3 p,out float distance)
            {
            using var cpu=CpuTrace(CpuArea.Project);
                float best=float.PositiveInfinity,station=0;
                for(int i=1;i<Points.Length;i++) {Vector3 a=Points[i-1],v=Points[i]-a;float t=v.sqrMagnitude>.0001f?Mathf.Clamp01(Vector3.Dot(p-a,v)/v.sqrMagnitude):0f;float d=(p-(a+v*t)).sqrMagnitude;if(d<best){best=d;station=Mathf.Lerp(Distances[i-1],Distances[i],t);}}
                CpuRouteVisits(CpuArea.Project,Math.Max(0,Points.Length-1),Points.Length);
                distance=Mathf.Sqrt(best);return station;
            }
        }
        public readonly List<Lane> Lanes=new List<Lane>();
        private readonly List<CityWorldTrafficDriver> vehicles=new List<CityWorldTrafficDriver>();
        private readonly Dictionary<Vector2Int,CityWorldTrafficDriver> junctionOwners=new Dictionary<Vector2Int,CityWorldTrafficDriver>();
        private readonly RaycastHit[] groundHits=new RaycastHit[64];
        private readonly Collider[] overlaps=new Collider[64];
        private Transform player;
        private Camera observer;
        private Plane[] planes=new Plane[6];
        private float nextSpawn;
        private int sequence;
        public bool AutomaticPopulation=true;
        public IReadOnlyList<CityWorldTrafficDriver> Vehicles=>vehicles;
        public static int TargetCount
        {
            get
            {
                int density=NeonGameSettings.TrafficDensity;
                int day=density==3?0:density==0?4:density==2?14:8;
                return NeonCityLighting.NightActive && day>0?Mathf.Max(1,Mathf.RoundToInt(day*.7f)):day;
            }
        }

        // Reuses the existing nearby population and its pool. The configured
        // day/night target remains an upper bound on NPC physics and meshes.
        public static int DistrictTargetAt(Vector3 position)
        {
            int cap = TargetCount;
            if (cap == 0 || !NeonDowntownPlan.Enabled ||
                Mathf.Abs(position.x) >= 1000f || Mathf.Abs(position.z) >= 1000f) return cap;
            bool night = NeonCityLighting.NightActive;
            float fraction;
            switch (NeonCity40Architecture.DowntownDistrictAt(new Vector2(position.x, position.z)))
            {
                case NeonCity40Architecture.DowntownDistrict.Residential: fraction = .70f; break;
                case NeonCity40Architecture.DowntownDistrict.OldTown: fraction = .60f; break;
                case NeonCity40Architecture.DowntownDistrict.Business: fraction = night ? .65f : 1f; break;
                case NeonCity40Architecture.DowntownDistrict.Entertainment: fraction = night ? 1f : .75f; break;
                default: fraction = 1f; break;
            }
            return Mathf.Clamp(Mathf.RoundToInt(cap * fraction), 1, cap);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Subscribe(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
        private static void Loaded(Scene scene,LoadSceneMode mode){InstallForScene(scene);}
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install(){InstallForScene(SceneManager.GetActiveScene());}
        private static void InstallForScene(Scene scene)
        {
            if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity" || !CitySimulation.ShouldInstall(Application.isBatchMode,Environment.GetCommandLineArgs()))return;
            if(FindAnyObjectByType<CityWorldTraffic>()!=null)return;
            var go=new GameObject("Public road traffic");SceneManager.MoveGameObjectToScene(go,scene);go.AddComponent<CityWorldTraffic>();
        }
        private void Awake(){BuildInventory();}
        public void SetObserver(Transform target,Camera camera){player=target;observer=camera;}
        public void BuildInventory()
        {
            if(NeonWorldExpansionPlan.MasterPlanRoadsEnabled)
            {
                BuildSharedPublicInventory();
                expansionSuccessors.Clear();
                Debug.Log("WORLD TRAFFIC INVENTORY: "+Lanes.Count+" shared directed public-road lanes; GPS junction movements; racetracks excluded");
                return;
            }
            Lanes.Clear();var graph=NeonPhase5A3RoadGraph.Build();
            var sources=new Dictionary<string,NeonPhase5A2WorldRoadGraph.Source>();
            foreach(var road in graph.Legacy.Roads)sources[road.Id]=road.Origin;
            foreach(var lane in graph.Legacy.Lanes)
            {
                // Central grid is rebuilt below at each actual city intersection.
                if(sources.TryGetValue(lane.RoadId,out var source) && source==NeonPhase5A2WorldRoadGraph.Source.LegacyAxis && InCentralGrid(lane.Centerline))continue;
                AddLane(lane.Id,lane.Centerline,false);
            }
            foreach(var lane in graph.Lanes)AddLane(lane.Id,lane.Centerline,lane.RoadId.StartsWith("p5a3:motorway:",StringComparison.Ordinal));
            AddCityGrid();
            AddExpansionTraffic();
            AddTurningHeadTraffic();
            Debug.Log("WORLD TRAFFIC INVENTORY: "+Lanes.Count+" directed public-road lanes; racetrack lanes excluded");
        }
        static bool InCentralGrid(IReadOnlyList<Vector3> p)
        {
            if(p.Count<2)return false;Vector3 a=p[0],b=p[p.Count-1];
            return Mathf.Abs(a.x)<=1008&&Mathf.Abs(a.z)<=1008&&Mathf.Abs(b.x)<=1008&&Mathf.Abs(b.z)<=1008;
        }
        void AddLane(string id,IReadOnlyList<Vector3> points,bool motorway)
        {
            if(points==null||points.Count<2)return;var lane=new Lane(id,points,motorway);if(lane.Length>=18f)Lanes.Add(lane);
        }
        void AddCityGrid()
        {
            // This inventory derives its offsets and intersections from the
            // actual city roads, including both lanes on four-lane avenues.
            foreach(var lane in NeonCityRoadInventory.Build().Lanes)
                AddLane(lane.Id,new[]{lane.Start,lane.End},false);
        }
        private float nextDronePopulation;
        private void Update()
        {
            using var cpu=CpuTrace(CpuArea.Update);
            CpuPopulation(vehicles.Count);
            if(player==null){var car=FindAnyObjectByType<PrototypeCarController>();if(car!=null)player=car.transform;}
            ObserveRealPlayer();
            if(observer==null||!observer.isActiveAndEnabled)observer=Camera.main;
            if(observer!=null)GeometryUtility.CalculateFrustumPlanes(observer,planes);
            float populationTime=NeonDroneMode.IsActive ? Time.unscaledTime : Time.time;
            Vector3 focus=NeonDroneMode.IsActive ? NeonDroneMode.Active.StreamingAnchor.position : player!=null ? player.position : Vector3.zero;
            if(!AutomaticPopulation||player==null||populationTime<(NeonDroneMode.IsActive ? nextDronePopulation : nextSpawn)||(NeonWorldQualityPackage.Enabled&&NeonWorldLoading.IsLoading))return;
            if(NeonDroneMode.IsActive)nextDronePopulation=populationTime+1.2f;else nextSpawn=populationTime+1.2f;
            int target=DistrictTargetAt(focus);
            for(int i=vehicles.Count-1;i>=0;i--)
            {
                var v=vehicles[i];if(v==null){vehicles.RemoveAt(i);continue;}
                float dist=Vector3.Distance(focus,v.transform.position);
                if(target==0 || ((dist>420f||v.Finished||(vehicles.Count>target&&dist>85f)) && !Visible(v.transform.position)))
                {Release(v);vehicles.RemoveAt(i);Recycle(v);}
            }
            if(vehicles.Count<target)
            {
                if(NeonFontanellesLookout.OnAccess(focus) && populationTime>=nextTerracePass)
                {
                    nextTerracePass=populationTime+28;
                    if(TryTerracePass()) return;
                }
                TrySpawnNear(focus,true);
            }
        }
        float nextTerracePass;
        bool TryTerracePass()
        {
            // Southbound public lane north of the junction, behind the first skyline view.
            Vector3 entry=new Vector3(-827,.04f,730);
            foreach(var lane in Lanes)
            {
                if((lane.Points[0]-entry).sqrMagnitude>150*150) continue;
                float s=lane.Project(entry,out float separation);
                if(separation>4 || lane.Tangent(s).z>-.8f || Visible(lane.Sample(s))) continue;
                if(TrySpawnOnLane(lane,s,++sequence)) return true;
            }
            return false;
        }
        bool Visible(Vector3 p)=>observer!=null&&GeometryUtility.TestPlanesAABB(planes,new Bounds(p+Vector3.up,new Vector3(6,4,6)));
        public bool TrySpawnNear(Vector3 position,bool avoidVisible)
        {
            using var cpu=CpuTrace(CpuArea.Spawn);
            if(Lanes.Count==0)return false;
            int start=(sequence++*73)%Lanes.Count;
            for(int attempt=0;attempt<Lanes.Count;attempt++)
            {
                Lane lane=Lanes[(start+attempt)%Lanes.Count];float near=lane.Project(position,out float distance);if(distance>210f)continue;
                float[] shifts={-150,150,-90,90,-210,210};
                foreach(float shift in shifts)
                {
                    float s=near+shift;if(s<15||s>lane.Length-30)continue;Vector3 p=lane.Sample(s);float fromPlayer=Vector3.Distance(position,p);
                    if(fromPlayer<65||fromPlayer>270 || (p-CityRoadNetwork.Center).sqrMagnitude<85f*85f)continue;
                    if(avoidVisible&&fromPlayer<150&&Visible(p))continue;
                    if(TrySpawnOnLane(lane,s,sequence))return true;
                }
            }
            return false;
        }
        public bool TrySpawnOnLane(Lane lane,float s,int variant)
        {
            if(lane==null||s<0||s>lane.Length-12f)return false;
            Vector3 p=lane.Sample(s);if(!RoadAt(p)||!RoadAt(lane.Sample(s+12)))return false;
            var config=CityVehicleConfiguration.For(variant);if(config==null)return false;
            Quaternion heading=Quaternion.LookRotation(lane.Tangent(s));Vector3 spawn=p+Vector3.up*.75f;
            if(!ClearVehicle(spawn,heading,config,null))return false;
            if(NeonWorldQualityPackage.Enabled && TryRent(config.ResourceId,out var cached))
            {
                cached.transform.SetParent(transform,false);
                cached.ResetTrip(this,lane,s,config,spawn,heading,variant);
                vehicles.Add(cached);return true;
            }
            var go=new GameObject("Public road NPC "+lane.Id);go.transform.SetParent(transform,false);go.transform.SetPositionAndRotation(spawn,heading);
            var driver=go.AddComponent<CityWorldTrafficDriver>();driver.Initialize(this,lane,s,config,variant);vehicles.Add(driver);return true;
        }
        public bool RoadAt(Vector3 p)
        {
            using var cpu=CpuTrace(CpuArea.ActorQueries); using var roadAtCpu=CpuTrace(CpuArea.RoadAt);
            // The workshop intersection already has its own signal-controlled
            // traffic. Keep this independent controller outside that junction.
            if(!NeonMapRebuildMode.Enabled&&(p-CityRoadNetwork.Center).sqrMagnitude<75f*75f)return false;
            if(NeonRingSite.Contains(p,35f)&&NeonRingCircuit.NearestDistance(p)<28f)return false;
            int count=Physics.RaycastNonAlloc(p+Vector3.up*4f,Vector3.down,groundHits,8f,Physics.AllLayers,QueryTriggerInteraction.Ignore);if(count>=groundHits.Length)return false;
            RaycastHit best=new RaycastHit();float top=float.NegativeInfinity;
            for(int i=0;i<count;i++) {var h=groundHits[i];if(h.collider==null||h.collider.attachedRigidbody!=null||h.collider.GetComponentInParent<CharacterController>()!=null||h.normal.y<.8f)continue;if(Mathf.Abs(h.point.y-p.y)>.5f||h.point.y<=top)continue;top=h.point.y;best=h;}
            if (best.collider == null) return false;
            if (!NeonMapRebuildMode.Enabled) return TrafficRoad(best.collider);
            var club = NeonDestinations.Meeting;
            bool entry = club.Contains(p.x, p.z, club.Yard.yMin) && NeonDestinations.DrivewayMouth(p.x, p.z);
            var ridge = NeonRidgeEntrance.Center;
            bool atRidge = Mathf.Abs(p.x - ridge.x) <= 7.01f && Mathf.Abs(p.z - ridge.z) <= 17.01f;
            if (!atRidge && !entry && !club.Contains(p.x, p.z)) return TrafficRoad(best.collider);

            // Confirm the public carriageway below the club's entrance and forecourt
            // (both flush with the road) and its 23 mm photo plaza.
            // PhysX does not order coplanar surfaces. An unrelated deck is never a tie-breaker.
            const float samePlane = .002f;
            const float photoPlazaDepth = .026f;
            bool apronAtTop = false, plazaAtTop = false;
            float publicY = float.NegativeInfinity, otherY = float.NegativeInfinity;
            for (int i = 0; i < count; ++i)
            {
                var hit = groundHits[i];
                var collider = hit.collider;
                if (collider == null || collider.attachedRigidbody != null || hit.normal.y < .8f ||
                    top - hit.point.y > photoPlazaDepth || Mathf.Abs(hit.point.y - p.y) > .5f ||
                    collider.GetComponentInParent<CharacterController>() != null) continue;
                string surface = collider.name;
                bool ownedPaving = (surface == "Motor club forecourt asphalt" || surface == "Motor club photo plaza" ||
                    (entry && surface == "Destination access asphalt")) &&
                    collider is MeshCollider && collider.transform.parent != null &&
                    collider.transform.parent.GetComponent<NeonDestinationPresentation>() != null;
                // The ridge entrance box shares the exact road's measured 25 mm elevation.
                // Its off-road portion has no public surface underneath it.
                bool ridgePaving = atRidge && surface == "Raceway entrance apron" &&
                    collider is BoxCollider && collider.transform.parent != null &&
                    collider.transform.parent.TryGetComponent<NeonRidgeEntrance>(out _);
                if (ownedPaving || ridgePaving)
                {
                    if (top - hit.point.y <= samePlane)
                    {
                        if (surface == "Motor club photo plaza") plazaAtTop = true;
                        else apronAtTop = true;
                    }
                }
                else if (surface == NeonExactRoadWorld.AsphaltName &&
                    collider.TryGetComponent<NeonExpansionSurface>(out var road) && road.PublicRoad)
                    publicY = Mathf.Max(publicY, hit.point.y);
                else if (!TrafficRoad(collider))
                    otherY = Mathf.Max(otherY, hit.point.y);
            }
            if (!apronAtTop && !plazaAtTop) return top - otherY > samePlane && TrafficRoad(best.collider);
            float allowedHeight = plazaAtTop ? photoPlazaDepth : samePlane;
            return top - publicY <= allowedHeight && otherY < publicY - samePlane;
        }

        static bool TrafficRoad(Collider collider)
        {
            var expansion = collider.GetComponent<NeonExpansionSurface>();
            if (expansion != null) return expansion.PublicRoad || expansion.AccessibleDriveway;
            string name = collider.name;
            return name == "Road" || name == "Original workshop road" || name.StartsWith("Roads ", StringComparison.Ordinal) ||
                name == "Phase 5A road surface" || name.StartsWith("Regional road ", StringComparison.Ordinal) ||
                name == "Mountain roadway" || name == "Motorway carriageways and ramps";
        }
        public bool ClearVehicle(Vector3 p,Quaternion q,CityVehicleConfiguration c,Transform own)
        {
            using var cpu=CpuTrace(CpuArea.ActorQueries);
            int n=Physics.OverlapBoxNonAlloc(p+Vector3.up*((c.Height-1.05f)*.5f),new Vector3(c.Width*.5f+.15f,(c.Height-.05f)*.5f,c.Length*.5f+.35f),overlaps,q,Physics.AllLayers,QueryTriggerInteraction.Ignore);
            if(n>=overlaps.Length)return false;
            for(int i=0;i<n;i++)if(overlaps[i]!=null&&(own==null||!overlaps[i].transform.IsChildOf(own)))return false;
            return true;
        }
        public Lane NextStraight(Lane current)
        {
            if(TrySharedContinuation(current,out var shared))return shared;
            if(turningSuccessors.TryGetValue(current.Id,out var turnSuccessor))return turnSuccessor;
            if(current.Id.StartsWith("infill-loop:",StringComparison.Ordinal))return expansionSuccessors.TryGetValue(current.Id,out var successor)?successor:null;
            Vector3 end=current.Sample(current.Length),heading=current.Tangent(current.Length);Lane best=null;float score=12f;
            foreach(var next in Lanes) {if(next==current||next.Motorway!=current.Motorway)continue;float distance=Vector3.Distance(end,next.Points[0]);if(distance>8f||Vector3.Dot(heading,next.Tangent(0))<.96f)continue;if(distance<score){best=next;score=distance;}}
            return best;
        }
        public bool TryReserve(CityWorldTrafficDriver driver,Vector3 point)
        {
            using var cpu=CpuTrace(CpuArea.Reservation);
            var key=new Vector2Int(Mathf.RoundToInt(point.x/50f),Mathf.RoundToInt(point.z/50f));
            if(junctionOwners.TryGetValue(key,out var owner)&&owner!=null&&owner!=driver)return false;
            int n=Physics.OverlapBoxNonAlloc(point+Vector3.up, new Vector3(7f,1.25f,7f),overlaps,Quaternion.identity,Physics.AllLayers,QueryTriggerInteraction.Ignore);
            if(n>=overlaps.Length)return false;
            for(int i=0;i<n;i++)
            {
                var c=overlaps[i];if(c==null||c.transform.IsChildOf(driver.transform))continue;
                if(c.attachedRigidbody!=null||c.GetComponentInParent<CharacterController>()!=null)
                {
                    // A follower waiting behind an infill stop line must not
                    // prevent its leader from clearing that very junction.
                    // Cross traffic, oncoming cars and pedestrians still hold it.
                    if(IsExpansionFollower(driver,c))continue;
                    return false;
                }
            }
            junctionOwners[key]=driver;return true;
        }
        public void Release(CityWorldTrafficDriver driver)
        {
            using var cpu=CpuTrace(CpuArea.Reservation);
            ReleaseNative(driver);
            var remove=new List<Vector2Int>();foreach(var entry in junctionOwners)if(entry.Value==driver||entry.Value==null)remove.Add(entry.Key);foreach(var key in remove)junctionOwners.Remove(key);
        }
    }

    public sealed class CityWorldTrafficDriver:MonoBehaviour
    {
        public CityNpcMotor Motor{get;private set;}
        public CityWorldTraffic.Lane Route{get;private set;}
        public float Progress{get;private set;}
        public float Travelled{get;private set;}
        public float MaxLateralError{get;private set;}
        public int CollisionCount{get;private set;}
        public bool Finished{get;private set;}
        private CityWorldTraffic owner;
        private CityVehiclePresentation visual;
        private CityWorldTraffic.Lane next;
        private readonly RaycastHit[] hits=new RaycastHit[32];
        private float nextDecision,targetSpeed,heldSince,releaseAt=-1;
        private float playerBlockedSince=-1f,trafficBlockedSince=-1f,nextPlayerHorn;
        private int hornVariant;
        private Vector3 previous;
        private bool reserved,holding;
        public void Initialize(CityWorldTraffic world,CityWorldTraffic.Lane lane,float progress,CityVehicleConfiguration config,int variant)
        {
            owner=world;Route=lane;Progress=progress;hornVariant=variant & 3;Motor=gameObject.AddComponent<CityNpcMotor>();Motor.Initialize(config);
            CityEnvironmentBridge.AddVehicle(gameObject);visual=CityVehiclePresentation.Create(transform,config.ResourceId,config.Length,config.Width,variant);previous=transform.position;
        }
        public void ResetTrip(CityWorldTraffic world,CityWorldTraffic.Lane lane,float progress,CityVehicleConfiguration config,Vector3 position,Quaternion rotation,int variant)
        {
            if(owner!=null)owner.Release(this);
            owner=world;Route=lane;Progress=progress;hornVariant=variant & 3;
            next=null;reserved=holding=Finished=false;releaseAt=-1;playerBlockedSince=trafficBlockedSince=-1f;nextPlayerHorn=Time.time+3f;
            Travelled=MaxLateralError=targetSpeed=heldSince=0;CollisionCount=0;
            nextDecision=Time.time;previous=position;
            Motor.ResetForSpawn(config,position,rotation);
            gameObject.SetActive(true);
            visual?.ResumePresentation(variant);
        }
        private void FixedUpdate()
        {
            using var cpu=CityWorldTraffic.CpuTrace(CityWorldTraffic.CpuArea.DriverFixed);
            if(owner==null||Motor==null)return;
            if(Finished){owner.Release(this);return;}
            Progress=Route.Project(transform.position,out float error);MaxLateralError=Mathf.Max(MaxLateralError,error);Travelled+=Vector3.Distance(previous,transform.position);previous=transform.position;
            Vector3 contact=transform.position;contact.y=Route.Sample(Progress).y;
            if(!owner.RoadAt(contact))
            {
                if(!holding){holding=true;heldSince=Time.time;Motor.Body.linearVelocity=Vector3.zero;Motor.Body.angularVelocity=Vector3.zero;Motor.Body.isKinematic=true;}
                if(Time.time-heldSince>15)Finished=true;return;
            }
            if(holding){if(!owner.ClearVehicle(transform.position,transform.rotation,Motor.Configuration,transform))return;holding=false;Motor.Body.isKinematic=false;}
            if(error>12f){Finished=true;return;}
            bool nativeJunction=owner.UsesNativeJunctions(Route);
            owner.UpdateNativeLease(this);
            if(nativeJunction){reserved=next!=null&&owner.NativePermission(this,Route,next);}
            else if(reserved&&releaseAt>=0&&Progress>releaseAt){owner.Release(this);reserved=false;releaseAt=-1;}
            float remaining=Route.Length-Progress;
            if(remaining<.8f&&next!=null&&reserved)
            {
                if(nativeJunction)owner.NativeTransition(this,Route,next);
                Route=next;Progress=0;next=null;releaseAt=nativeJunction?-1f:18f;remaining=Route.Length;
                if(nativeJunction){reserved=false;nextDecision=Time.time;}
            }
            if(Time.time>=nextDecision){nextDecision=Time.time+.1f;Decide(remaining);}
            float lookDistance=Mathf.Clamp(5f+Motor.Speed*.9f,5f,55f);
            // A long cross-junction target cuts the inside grass/kerb of a
            // six-metre alley. Keep the existing pursuit controller, with a
            // short low-speed lookahead only for sharp infill continuations.
            if(HasSharpExpansionExit()&&remaining<20f)lookDistance=Mathf.Min(lookDistance,5f);
            if(owner.UsesNativeJunctions(Route)&&
                (Route.Id.StartsWith("shared-turn:",StringComparison.Ordinal)||next!=null&&
                Vector3.Angle(Route.Tangent(Route.Length),next.Tangent(Mathf.Min(4,next.Length)))>20f&&remaining<20f))
                lookDistance=Mathf.Min(lookDistance,Mathf.Clamp(2.5f+Motor.Speed*.45f,3.5f,7f));
            float lookStation=Progress+lookDistance;
            Vector3 look=Route.Sample(Mathf.Min(Route.Length,lookStation));
            if(owner.UsesPlannedContinuation(Route)&&next!=null&&reserved&&lookStation>Route.Length)
                look=next.Sample(lookStation-Route.Length);
            Vector3 local=transform.InverseTransformPoint(look);float curvature=2*local.x/Mathf.Max(1f,local.x*local.x+local.z*local.z);
            float steer=Mathf.Atan(Motor.Configuration.Wheelbase*curvature)*Mathf.Rad2Deg;
            float delta=targetSpeed-Motor.Speed;var cmd=new CityDriveCommand{Steering=Mathf.Clamp(steer/Motor.Configuration.MaxSteer,-1,1),Throttle=delta>.1f?Mathf.Clamp01(delta*.65f):0f,Brake=delta<-.15f?Mathf.Clamp01(-delta*.4f):0f};
            if(targetSpeed<.05f&&Motor.Speed<.4f)cmd.Brake=1;
            Motor.Submit(cmd);using(var motorCpu=CityWorldTraffic.CpuTrace(CityWorldTraffic.CpuArea.Motor)){Motor.Step(Time.fixedDeltaTime);}
            visual?.Apply(Motor.Speed,Motor.SteeringAngle,cmd.Brake>.05f,0,false,cmd.Throttle);
        }
        private void Decide(float remaining)
        {
            using var cpu=CityWorldTraffic.CpuTrace(CityWorldTraffic.CpuArea.Decide);
            var c=Motor.Configuration;float speed=(Route.Motorway?42f:c.CruiseSpeed)*NeonGameSettings.TrafficSpeedFactor;
            float curveLook=Mathf.Clamp(Motor.Speed*1.2f,8f,60f);
            Vector3 a=Route.Tangent(Progress),b=Route.Tangent(Mathf.Min(Route.Length,Progress+curveLook));
            if(owner.UsesPlannedContinuation(Route)&&next!=null&&Progress+curveLook>Route.Length)
                b=next.Tangent(Progress+curveLook-Route.Length);
            float curvature=Vector3.Angle(a,b)*Mathf.Deg2Rad/curveLook;
            if(curvature>.005f)speed=Mathf.Min(speed,Mathf.Sqrt(1.8f/curvature));
            float brakingDistance=Motor.Speed*Motor.Speed/(2*c.ComfortBrake)+Motor.Speed*.5f+c.Length;
            if(remaining<Mathf.Max(30f,brakingDistance+15f)&&next==null)next=owner.NextStraight(Route);
            if(owner.UsesNativeJunctions(Route))speed=Mathf.Min(speed,owner.NativeJunctionSpeed(Route,next,remaining,c.ComfortBrake));
            if(HasSharpExpansionExit())
            {
                // Brake for the known turn before the ordinary curvature
                // lookahead reaches it; about 10 km/h at the narrow mouth.
                float radius=Mathf.Max(4.5f,c.Wheelbase/Mathf.Tan(c.MaxSteer*Mathf.Deg2Rad));
                float cornerSpeed=Mathf.Sqrt(1.8f*radius);
                speed=Mathf.Min(speed,Mathf.Sqrt(cornerSpeed*cornerSpeed+2*c.ComfortBrake*Mathf.Max(0,remaining-6f)));
            }
            if(remaining<Mathf.Max(12f,brakingDistance+5f)&&next!=null&&!reserved && owner.RoadAt(next.Sample(Mathf.Min(12f,next.Length))))
                reserved=owner.UsesNativeJunctions(Route)?owner.TryReserveNative(this,next):owner.TryReserve(this,Route.Sample(Route.Length));
            if(!reserved||next==null) speed=Mathf.Min(speed,Mathf.Sqrt(Mathf.Max(0,2*c.ComfortBrake*(remaining-c.Length*.5f-1f))));
            if(next==null&&remaining<c.Length*.5f+1.5f&&Motor.Speed<.5f)Finished=true;
            if(!owner.RoadAt(Route.Sample(Mathf.Min(Route.Length,Progress+Mathf.Max(9f,Motor.Speed*2f)))))speed=0;
            Vector3 origin=transform.position+transform.forward*(c.Length*.5f+.05f);
            float range=Mathf.Max(15f,Motor.Speed*c.TimeGap+Motor.Speed*Motor.Speed/(2*c.ComfortBrake));
            int n;using(var queryCpu=CityWorldTraffic.CpuTrace(CityWorldTraffic.CpuArea.ActorQueries))
                n=Physics.BoxCastNonAlloc(origin,new Vector3(c.Width*.43f,.32f,.05f),transform.forward,hits,transform.rotation,range,Physics.AllLayers,QueryTriggerInteraction.Ignore);
            float nearest=float.PositiveInfinity;Collider nearestCollider=null;for(int i=0;i<n;i++)if(hits[i].collider!=null&&!hits[i].collider.transform.IsChildOf(transform)&&hits[i].distance<nearest){nearest=hits[i].distance;nearestCollider=hits[i].collider;}
            bool playerAhead=CityTrafficAudio.PlayerAhead(nearestCollider,out var player);
            bool junctionStop=(!reserved||next==null)&&remaining<Mathf.Max(12f,brakingDistance+5f);
            bool blocked=playerAhead&&!junctionStop&&nearest<c.StandstillGap+2f&&Motor.Speed<1f;
            if(!blocked)playerBlockedSince=-1f;else if(playerBlockedSince<0)playerBlockedSince=Time.time;
            float blockedSeconds=blocked?Time.time-playerBlockedSince:0f;
            bool shouldHonk=CityTrafficAudio.ShouldHonk(playerAhead,junctionStop,nearest,Motor.Speed,playerAhead&&player.BrakeInput,blockedSeconds,3.5f+hornVariant*.4f,c.StandstillGap);
            bool trafficAhead=CityTrafficAudio.TrafficAhead(nearestCollider);
            bool queueBlocked=trafficAhead&&!junctionStop&&nearest<c.StandstillGap+2f&&Motor.Speed<1f;
            if(!queueBlocked)trafficBlockedSince=-1f;else if(trafficBlockedSince<0)trafficBlockedSince=Time.time;
            float queueSeconds=queueBlocked?Time.time-trafficBlockedSince:0f;
            bool trafficHonk=CityTrafficAudio.ShouldHonkTraffic(trafficAhead,junctionStop,nearest,Motor.Speed,queueSeconds,18f+hornVariant*2f,c.StandstillGap);
            if(Time.time>nextPlayerHorn&&(shouldHonk||trafficHonk)){visual?.Honk();nextPlayerHorn=Time.time+20f+hornVariant*2f;}
            if(n>=hits.Length)speed=0;
            else if(!float.IsPositiveInfinity(nearest))
            {
                float free=Mathf.Max(0,nearest-c.StandstillGap-Motor.Speed*.3f);
                speed=Mathf.Min(speed,Mathf.Min(free/c.TimeGap,Mathf.Sqrt(2*c.ComfortBrake*free)));
            }
            targetSpeed=speed;
        }
        bool HasSharpExpansionExit()=>next!=null&&Route!=null&&
            Route.Id.StartsWith("infill-loop:",StringComparison.Ordinal)&&
            Vector3.Angle(Route.Tangent(Route.Length),next.Tangent(0))>25f;
        private void OnCollisionEnter(Collision collision){if(collision.impulse.magnitude>100f)CollisionCount++;}
        private void OnDestroy(){if(owner!=null)owner.Release(this);}
    }
}

