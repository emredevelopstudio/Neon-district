using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    /// <summary>
    /// A small route-following pilot. Routes are supplied by the caller and must
    /// lie on approved pavement/crosswalks. This is not a free-roaming NavMesh.
    /// Crossing occupancy is reported through InCrossing and aggregated by the
    /// simulation, never written directly to the intersection by an individual.
    /// </summary>
    public sealed partial class CityPedestrian : MonoBehaviour
    {
        private static readonly List<CityPedestrian> Instances = new List<CityPedestrian>();
        private const string VisualResourcePath = "GarageCharacter/sam-locomotion";
        public static GameObject PreparedVisual => visualSource;
        private static GameObject visualSource;
        private static bool preparingVisualSource, spawnProfile;
        private readonly HashSet<int> crossingSegments = new HashSet<int>();
        private Vector3[] path, routeBuffer;
        private CityIntersection signals;
        private Collider privateWalkway;
        private bool nativeSidewalkOnly;
        private CharacterController controller;
        private Animation bodyAnimation;
        private AnimationState idle, walk, jog, playing;
        private readonly List<int> flippedSegments = new List<int>();
        private Transform leftArm, rightArm, leftLeg, rightLeg;
        private int segment;
        private float pauseUntil, conversationCooldown, blockedSince = -1f;
        private bool crossing;
        private Vector3 lastPosition;
        private float gaitPhase;
        private static int nextIdentity;
        private readonly int identity=++nextIdentity;
        private int priority;
        private float animationPhase;
        private bool enteredCrossing;
        private bool repositioning;
        private Vector3 repositionTarget;
        private float laneOffset;
        private float nextVehicleCheck;
        private readonly Collider[] nearbyVehicles = new Collider[32];
        private readonly Collider[] overlaps = new Collider[32];
        private readonly RaycastHit[] obstacleHits = new RaycastHit[32];
        private readonly RaycastHit[] groundHits = new RaycastHit[32];

        public string State { get; private set; } = "Idle";
        public float Speed { get; private set; }
        public bool InCrossing => crossing;
        public int CompletedCrossings { get; private set; }
        public float Travelled { get; private set; }
        // Diagnostic timings aggregate both pilot slots when created together.
        public static int LastCreateFrame { get; private set; } = -1;
        public static int CreateCount { get; private set; }
        public static double LastCreateMs { get; private set; }
        public static double LastResourceLoadMs { get; private set; }
        public static double LastInstantiateMs { get; private set; }
        public static Vector3 LastCreatePosition { get; private set; }
        public static bool VisualResourcesReady => visualSource != null;
        public static double LastVisualPreparationMs { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCreateTimings()
        {
            LastCreateFrame = -1; CreateCount = 0;
            LastCreateMs = LastResourceLoadMs = LastInstantiateMs = 0;
            LastCreatePosition = Vector3.zero;
            LastVisualPreparationMs = 0; visualSource = null; preparingVisualSource = false;
            spawnProfile = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-spawn-profile") >= 0;
        }
        private static double ElapsedMs(long start) =>
            (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000d / System.Diagnostics.Stopwatch.Frequency;

        // The loading gate awaits this with world rendering suppressed. Keep
        // the same prefab resident; actor creation still obeys visibility,
        // distance, sidewalk clearance and the existing two-person limit.
        public static IEnumerator PrepareVisualResources()
        {
            if (visualSource != null) yield break;
            if (preparingVisualSource)
            {
                while (preparingVisualSource) yield return null;
                yield break;
            }
            preparingVisualSource = true;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                ResourceRequest request = Resources.LoadAsync<GameObject>(VisualResourcePath);
                while (!request.isDone) yield return null;
                visualSource = request.asset as GameObject;
                streetController=Resources.Load<RuntimeAnimatorController>("CityPedestrianMotion/StreetWalk");
                if(visualSource)
                    foreach(var skin in visualSource.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        foreach(var material in skin.sharedMaterials)
                        {
                            if(!WardrobeSurface(material,out _))continue;
                            if(material.HasProperty("baseColorTexture"))CitySurfaceSampler.For(material.GetTexture("baseColorTexture"));
                            if(material.HasProperty("normalTexture"))CitySurfaceSampler.For(material.GetTexture("normalTexture"));
                        }
                LastVisualPreparationMs = ElapsedMs(started);
                if (spawnProfile) Debug.Log($"LIVING CITY PEDESTRIAN PREPARE: ready={VisualResourcesReady}; resource={VisualResourcePath}; elapsedMs={LastVisualPreparationMs:F3}; frame={Time.frameCount}");
            }
            finally { preparingVisualSource = false; }
        }

        public static CityPedestrian Create(Transform parent, CityIntersection signals, Vector3[] walkPath, int variant,
            Collider privateWalkway = null)
        {
            if (walkPath == null || walkPath.Length < 2) return null;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            bool sourceWasPrepared = VisualResourcesReady;
            if (LastCreateFrame != Time.frameCount)
                LastCreateMs = LastResourceLoadMs = LastInstantiateMs = 0;
            LastCreateFrame = Time.frameCount; LastCreatePosition = walkPath[0]; CreateCount++;
            var obj = new GameObject("City pedestrian " + variant);
            obj.transform.SetParent(parent, false);
            obj.transform.position = walkPath[0];
            var pedestrian = obj.AddComponent<CityPedestrian>();
            pedestrian.path = (Vector3[])walkPath.Clone();
            // Only the explicitly checked workshop route has a 2 m pavement.
            // Other caller-supplied paths keep their original centre line.
            bool pilot = walkPath.Length == 10 && Mathf.Abs(Mathf.Abs(walkPath[0].x) - 8f) < .01f &&
                Mathf.Abs(walkPath[0].z - 130f) < .01f && Mathf.Abs(walkPath[4].z - 110f) < .01f &&
                Mathf.Abs(walkPath[5].z - 110f) < .01f;
            pedestrian.laneOffset = pilot ? .38f : 0f;
            obj.transform.position = pedestrian.Waypoint(0);
            pedestrian.signals = signals;
            pedestrian.privateWalkway = privateWalkway;
            pedestrian.priority = variant;
            pedestrian.animationPhase = Mathf.Repeat(variant * .618034f, 1f);
            pedestrian.controller = obj.AddComponent<CharacterController>();
            pedestrian.controller.height = 1.75f;
            pedestrian.controller.radius = .3f;
            pedestrian.controller.center = new Vector3(0f, .88f, 0f);
            pedestrian.controller.stepOffset = .2f;
            pedestrian.controller.skinWidth = .025f;
            pedestrian.CreateVisual(variant);
            pedestrian.lastPosition = obj.transform.position;
            Instances.Add(pedestrian);
            double elapsed = ElapsedMs(started); LastCreateMs += elapsed;
            if (spawnProfile && elapsed > 20)
                Debug.Log($"LIVING CITY PEDESTRIAN CREATE: frame={Time.frameCount}; position={walkPath[0]}; elapsedMs={elapsed:F3}; frameTotalMs={LastCreateMs:F3}; resourceLoadMs={LastResourceLoadMs:F3}; instantiateMs={LastInstantiateMs:F3}; sourcePrepared={sourceWasPrepared}");
            return pedestrian;
        }

        // Native population owns a bounded pool of the original animated
        // actors. New routes never inherit a crossing, path offset or collider.
        public bool NativeRouteBound=>nativeSidewalkOnly&&privateWalkway!=null&&privateWalkway.enabled&&privateWalkway.gameObject.activeInHierarchy;
        public static CityPedestrian CreatePooledNative(Transform inactiveParent,int variant)
        {
            if(!VisualResourcesReady||inactiveParent==null||inactiveParent.gameObject.activeInHierarchy)return null;
            var actor=Create(inactiveParent,null,new[]{Vector3.zero,Vector3.right},variant);
            if(actor!=null)actor.SuspendForNativePool();return actor;
        }
        public bool ReuseVerifiedSidewalk(Transform parent,Vector3[] verifiedPath,Collider actualSidewalk,int variant,bool reverse=false)
        {
            if(verifiedPath==null||verifiedPath.Length<2||actualSidewalk==null||!actualSidewalk.enabled||!actualSidewalk.gameObject.activeInHierarchy||actualSidewalk.name!=NeonExactRoadWorld.PavementName||controller==null)return false;
            gameObject.SetActive(false);controller.enabled=false;
            if (routeBuffer == null || routeBuffer.Length != verifiedPath.Length) routeBuffer = new Vector3[verifiedPath.Length];
            System.Array.Copy(verifiedPath, routeBuffer, verifiedPath.Length); path=routeBuffer;
            if(reverse)System.Array.Reverse(path);
            signals=null;privateWalkway=actualSidewalk;nativeSidewalkOnly=true;crossingSegments.Clear();segment=0;crossing=enteredCrossing=repositioning=false;laneOffset=0;
            blockedSince=-1;pauseUntil=Time.time+.2f;conversationCooldown=0;nextVehicleCheck=Time.time+.25f;priority=variant;Speed=0;Travelled=0;CompletedCrossings=0;State="Idle";
            transform.SetParent(parent,false);transform.SetPositionAndRotation(path[0],Quaternion.LookRotation(new Vector3(path[1].x-path[0].x,0,path[1].z-path[0].z).normalized));lastPosition=transform.position;
            Dress(variant);
            animationPhase=Mathf.Repeat((variant+1)*.618034f,1);
            if(streetAnimator) { ResetGait(); FindFrontage(); }
            glance=0; hasFloor=false; playing=null;
            if(!GroundReady(path[0],false)){SuspendForNativePool();return false;}
            gameObject.SetActive(true);controller.enabled=true;return true;
        }
        public void SuspendForNativePool()
        {
            Speed=0;crossing=enteredCrossing=repositioning=false;crossingSegments.Clear();nativeSidewalkOnly=true;privateWalkway=null;path=null;signals=null;State="Pooled";
            if(controller!=null)controller.enabled=false;gameObject.SetActive(false);
        }

        // Each index denotes path[i] -> path[i+1]. Never change this while crossing.
        public void SetCrossingSegments(params int[] segmentStarts)
        {
            if (crossing) return;
            crossingSegments.Clear();
            if (path == null || segmentStarts == null) return;
            foreach (int index in segmentStarts)
                if (index >= 0 && index < path.Length - 1) crossingSegments.Add(index);
        }

        public static void ReactToHorn(Vector3 source, float radius)
        {
            if (radius <= 0f) return;
            float radiusSquared = radius * radius;
            foreach (CityPedestrian p in Instances)
            {
                if (p == null || !p.isActiveAndEnabled || p.crossing || (p.transform.position - source).sqrMagnitude > radiusSquared) continue;
                p.pauseUntil = Mathf.Max(p.pauseUntil, Time.time + 2f);
                p.State = "Horn reaction";
            }
        }

        public static void WatchPassingCar(Vector3 car)
        {
            foreach (CityPedestrian p in Instances)
            {
                if (p == null || !p.isActiveAndEnabled || p.crossing || p.repositioning || p.State != "Walking") continue;
                Vector3 delta = car - p.transform.position;
                if (Mathf.Abs(delta.y) > 2.8f || delta.sqrMagnitude > 15f * 15f) continue;
                delta.y = 0;
                if (delta.sqrMagnitude < 1f || Vector3.Dot(p.transform.forward, delta.normalized) < -.25f) continue;
                p.pauseUntil = Time.time + 1.35f;
                if (p.streetAnimator) p.Notice(car); else p.transform.rotation = Quaternion.LookRotation(delta);
                p.State = "Watching car";
            }
        }

        private void Update()
        {
            if (path == null || controller == null) return;
            if(nativeSidewalkOnly&&!NativeRouteBound){State="Waiting for bound loaded sidewalk";Speed=0;if(Contact)Contact.forceRenderingOff=true;return;}
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (!crossing && Time.time >= nextVehicleCheck)
            {
                nextVehicleCheck = Time.time + .25f;
                if (ApproachingVehicle())
                {
                    pauseUntil = Mathf.Max(pauseUntil, Time.time + .6f);
                    State = "Vehicle approaching";
                }
            }
            Vector3 before = transform.position;
            if (repositioning)
            {
                // Repositioning is still walking: a horn or approaching car
                // must be able to pause it just like the regular route.
                if (!crossing && Time.time < pauseUntil)
                {
                    Speed = 0f;
                    Animate(dt);
                    lastPosition = transform.position;
                    return;
                }
                RepositionOnWalk(dt, before);
                return;
            }
            bool marked = crossingSegments.Contains(segment);
            bool approachingCrossing = crossingSegments.Contains(segment + 1);
            Vector3 delta = Waypoint(segment + 1) - transform.position;
            delta.y = 0f;
            if (delta.sqrMagnitude < .0144f)
            {
                if (crossing && marked)
                {
                    if (enteredCrossing) CompletedCrossings++;
                    enteredCrossing = false;
                    crossing = false;
                }
                if (segment == path.Length - 2)
                {
                    ReversePath();
                    pauseUntil = Time.time + 1.5f;
                    State = "Idle";
                }
                else segment++;
                delta = Waypoint(segment + 1) - transform.position;
                delta.y = 0f;
                marked = crossingSegments.Contains(segment);
                approachingCrossing = crossingSegments.Contains(segment + 1);
            }

            int crossIndex = marked ? segment : segment + 1;
            bool guarded = marked || approachingCrossing;
            Vector3 crossDirection = guarded ? path[crossIndex + 1] - path[crossIndex] : Vector3.zero;
            bool opposing = guarded && !crossing && OpposingCrossing(crossDirection);
            bool waitingSignal = guarded && !crossing && (signals == null || signals.Failed || !signals.PedestrianGreen || opposing);
            if (waitingSignal)
            {
                if (opposing && approachingCrossing)
                {
                    // Clear the far end of the crossing along the same safe
                    // route, allowing the oncoming person to leave it.
                    ReversePath();
                    pauseUntil = 0f;
                    State = "Yielding";
                }
                else State = "Waiting for signal";
            }
            else if (!crossing && Time.time < pauseUntil) { if (State != "Conversation" && State != "Horn reaction" && State != "Vehicle approaching" && State != "Watching car") State = "Idle"; }
            else if (delta.sqrMagnitude > .0001f)
            {
                Vector3 direction = delta.normalized;
                float pace = nativeSidewalkOnly ? preferredPace : 1.25f;
                var facing = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), 300f * dt);
                // Plant the turning foot before advancing along the outgoing segment.
                float alignment = nativeSidewalkOnly ? Mathf.Clamp01(Vector3.Dot(facing * Vector3.forward, direction)) : 1;
                float targetPace=pace*alignment;
                if(streetAnimator && nativeSidewalkOnly)
                {
                    if(segment==path.Length-2) targetPace=Mathf.Min(targetPace,Mathf.Sqrt(3.6f*delta.magnitude));
                    approachSpeed=Mathf.MoveTowards(approachSpeed,targetPace,dt*1.8f);
                    targetPace=approachSpeed;
                }
                float step = Mathf.Min(delta.magnitude, targetPace * dt);
                if (!GroundReady(transform.position + direction * step, marked))
                {
                    State = "Waiting for loaded ground";
                    blockedSince = -1f;
                }
                else if (Blocked(direction, step + .3f))
                {
                    HandleBlocked(marked);
                }
                else
                {
                    if (guarded) crossing = true;
                    if (marked) enteredCrossing = true;
                    State = crossing ? "Crossing" : "Walking";
                    transform.rotation = facing;
                    controller.Move(direction * step + Vector3.down * .5f * dt);
                    Vector3 moved = transform.position - before;
                    moved.y = 0f;
                    // A new overlap or a contact resolved by CharacterController
                    // can prevent movement even if the sweep found no obstacle.
                    if (moved.sqrMagnitude < .000001f && step > .001f) HandleBlocked(marked);
                    else blockedSince = -1f;
                }
            }
            Speed = new Vector2(transform.position.x - before.x, transform.position.z - before.z).magnitude / dt;
            Travelled += Speed * dt;
            Animate(dt);
            lastPosition = transform.position;
        }

        private bool ApproachingVehicle()
        {
            int count=Physics.OverlapSphereNonAlloc(transform.position,15f,nearbyVehicles,~0,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var hit=nearbyVehicles[i]; if(hit==null)continue;
                var body=hit.attachedRigidbody;
                if(body==null || body.isKinematic || (body.GetComponent<CityNpcMotor>()==null && body.GetComponent<PrototypeCarController>()==null))continue;
                Vector3 velocity=body.linearVelocity;velocity.y=0;
                float speedSquared=velocity.sqrMagnitude;if(speedSquared<2.25f)continue;
                Vector3 relative=transform.position-body.worldCenterOfMass;relative.y=0;
                if(streetAnimator && Time.time>=nextGlance && relative.sqrMagnitude<100f)
                {
                    Notice(body.worldCenterOfMass);
                    nextGlance=Time.time+5f+animationPhase;
                }
                float time=Vector3.Dot(relative,velocity)/speedSquared;
                if(time<0f || time>2.5f)continue;
                Vector3 closest=relative-velocity*time;
                float width=body.GetComponent<BoxCollider>() is BoxCollider box?box.size.x*.5f:1.3f;
                if(closest.sqrMagnitude<Mathf.Pow(Mathf.Min(width,2.5f)+.65f,2f))return true;
            }
            return false;
        }

        // A one-person-wide crossing cannot accept opposing pedestrians at once.
        // Update runs sequentially on the main thread: the first entrant marks
        // occupancy before a pedestrian travelling the other way can enter.
        private bool OpposingCrossing(Vector3 direction)
        {
            foreach (CityPedestrian other in Instances)
            {
                if (other == null || other == this || !other.isActiveAndEnabled || other.path == null) continue;
                bool otherApproaching = other.crossingSegments.Contains(other.segment + 1);
                bool otherHasPriority = other.priority < priority || (other.priority == priority && other.identity < identity);
                // An established crossing always wins. When both arrive at a
                // waiting area together, the lower variant id goes first.
                if (!other.crossing && !(otherApproaching && otherHasPriority)) continue;
                int otherCrossIndex = other.crossingSegments.Contains(other.segment) ? other.segment : other.segment + 1;
                if (otherCrossIndex >= other.path.Length - 1) continue;
                Vector3 otherDirection = other.path[otherCrossIndex + 1] - other.path[otherCrossIndex];
                otherDirection.y = 0f;
                if (Vector3.Dot(direction, otherDirection) < 0f) return true;
            }
            return false;
        }

        private bool GroundReady(Vector3 position, bool crossingBand)
        {
            if(nativeSidewalkOnly&&!NativeRouteBound)return false;
            int count = Physics.RaycastNonAlloc(position + Vector3.up * 2f, Vector3.down, groundHits, 4f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = groundHits[i];
                if (hit.collider == null || hit.collider.transform.IsChildOf(transform) || hit.collider.attachedRigidbody != null || hit.normal.y < .8f) continue;
                if (Mathf.Abs(hit.point.y - position.y) > .35f) continue;
                if (privateWalkway != null) { if (hit.collider == privateWalkway) { floor=hit; hasFloor=true; return true; } continue; }
                string name = hit.collider.gameObject.name;
                // Only known workshop pavement/road surfaces, never a terrain
                // underneath an unloaded chunk. The route itself bounds the walk.
                if (name == "Workshop crossing sidewalks" || name == "Right sidewalk" ||
                    crossingBand && (name == "Road" || name.StartsWith("Roads ", System.StringComparison.Ordinal)))
                { floor=hit; hasFloor=true; return true; }
            }
            return false;
        }

        private bool Own(Collider collider) => collider == null || collider.transform.IsChildOf(transform);

        private bool Blocked(Vector3 direction, float distance)
        {
            Vector3 bottom = transform.position + Vector3.up * .42f;
            Vector3 top = transform.position + Vector3.up * 1.35f;
            int overlapCount = Physics.OverlapCapsuleNonAlloc(bottom, top, .25f, overlaps, ~0, QueryTriggerInteraction.Ignore);
            if (overlapCount == overlaps.Length) return true;
            for (int i = 0; i < overlapCount; i++) if (!Own(overlaps[i])) return true;
            int count = Physics.CapsuleCastNonAlloc(bottom, top, .25f, direction, obstacleHits, distance, ~0, QueryTriggerInteraction.Ignore);
            if (count == obstacleHits.Length) return true;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = obstacleHits[i];
                if (Own(hit.collider) || hit.normal.y > .65f) continue;
                return true;
            }
            return false;
        }

        private void HandleBlocked(bool marked)
        {
            State = "Avoiding obstacle";
            if (blockedSince < 0f) blockedSince = Time.time;
            TryConversation();
            // A deterministic priority prevents a head-on pair both turning
            // around at the same instant. The yielding person retreats along
            // the exact approved segment; the other remains in place.
            if (!crossing && !marked && Time.time - blockedSince > 4f && Time.time >= pauseUntil && ShouldYield())
            {
                ReversePath();
                blockedSince = -1f;
            }
        }

        private bool ShouldYield()
        {
            foreach (CityPedestrian other in Instances)
            {
                if (other == null || other == this || !other.isActiveAndEnabled) continue;
                Vector3 gap = other.transform.position - transform.position;
                gap.y = 0f;
                if (gap.sqrMagnitude > 2.56f) continue;
                if (priority < other.priority || (priority == other.priority && identity < other.identity)) return false;
            }
            return true;
        }

        private void TryConversation()
        {
            if (crossing || Time.time < conversationCooldown) return;
            foreach (CityPedestrian other in Instances)
            {
                if (other == null || other == this || !other.isActiveAndEnabled || other.crossing || Time.time < other.conversationCooldown) continue;
                Vector3 separation = other.transform.position - transform.position;
                separation.y = 0f;
                if (separation.sqrMagnitude > 2.25f || separation.sqrMagnitude < .36f) continue;
                // Converse in place; never move the pair onto an unapproved surface.
                pauseUntil = other.pauseUntil = Time.time + 2.5f;
                conversationCooldown = other.conversationCooldown = Time.time + 15f;
                State = other.State = "Conversation";
                return;
            }
        }

        private Vector3 Waypoint(int index)
        {
            Vector3 point = path[index];
            if (laneOffset <= 0f) return point;
            Vector3 normal;
            if (index == 0) normal = Right(path[1] - path[0]);
            else if (index == path.Length - 1) normal = Right(path[index] - path[index - 1]);
            else
            {
                normal = Right(path[index] - path[index - 1]) + Right(path[index + 1] - path[index]);
                if (normal.sqrMagnitude > .0001f) normal.Normalize();
                else normal = Right(path[index + 1] - path[index]);
            }
            return point + normal * laneOffset;
        }

        private static Vector3 Right(Vector3 direction)
        {
            direction.y = 0f;
            return Vector3.Cross(Vector3.up, direction.normalized);
        }

        private void RepositionOnWalk(float dt, Vector3 before)
        {
            Vector3 delta = repositionTarget - transform.position;
            delta.y = 0f;
            if (delta.sqrMagnitude < .0064f)
            {
                repositioning = false;
                Speed = 0f;
                Animate(dt);
                return;
            }
            Vector3 direction = delta.normalized;
            float step = Mathf.Min(delta.magnitude, 1.0f * dt);
            if (!GroundReady(transform.position + direction * step, false)) State = "Waiting for loaded ground";
            else if (Blocked(direction, step + .08f)) State = "Yielding";
            else
            {
                State = "Yielding";
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), 300f * dt);
                controller.Move(direction * step + Vector3.down * .5f * dt);
            }
            Vector3 moved = transform.position - before;
            moved.y = 0f;
            Speed = moved.magnitude / dt;
            Travelled += moved.magnitude;
            Animate(dt);
        }

        private void ReversePath()
        {
            int oldSegment = segment;
            System.Array.Reverse(path);
            segment = path.Length - 2 - oldSegment;
            if (laneOffset > 0f)
            {
                // Switch to the right-hand side without teleporting. Project
                // onto the same approved segment, then move across the walk.
                Vector3 a = path[segment], b = path[segment + 1];
                Vector3 along = b - a;
                along.y = 0f;
                float t = along.sqrMagnitude > .0001f ? Mathf.Clamp01(Vector3.Dot(transform.position - a, along) / along.sqrMagnitude) : 0f;
                repositionTarget = Vector3.Lerp(a, b, t) + Right(along) * laneOffset;
                repositionTarget.y = transform.position.y;
                repositioning = true;
            }
            flippedSegments.Clear();
            foreach (int index in crossingSegments) flippedSegments.Add(path.Length - 2 - index);
            crossingSegments.Clear();
            foreach (int index in flippedSegments) crossingSegments.Add(index);
        }

        private void CreateVisual(int variant)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            GameObject source = visualSource != null ? visualSource : Resources.Load<GameObject>(VisualResourcePath);
            visualSource = source;
            LastResourceLoadMs += ElapsedMs(started);
            if (source != null)
            {
                started = System.Diagnostics.Stopwatch.GetTimestamp();
                GameObject model = Instantiate(source, transform);
                LastInstantiateMs += ElapsedMs(started);
                model.name = "Pedestrian character";
                // The source's standing bounds are approximately 1.89 m high
                // after its embedded root scale; match the 1.75 m controller.
                // The source shoe soles are already at local y=0.
                model.transform.localPosition = Vector3.zero;
                model.transform.localScale = Vector3.one * (1.75f / 1.89f);
                foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) Destroy(c);
                bodyAnimation = model.GetComponentInChildren<Animation>(true);
                if (bodyAnimation != null && bodyAnimation["Idle_Standing"] != null && bodyAnimation["Walk_Relaxed"] != null)
                {
                    bodyAnimation.playAutomatically = false;
                    bodyAnimation.wrapMode = WrapMode.Loop;
                    figure=model.transform; wardrobe=variant; IndexFinishes(); CreateContact();
                    idle=bodyAnimation["Idle_Standing"];walk=bodyAnimation["Walk_Relaxed"];jog=bodyAnimation["Jog"];
                    idle.wrapMode=walk.wrapMode=WrapMode.Loop;
                    if(jog!=null)jog.wrapMode=WrapMode.Loop;
                    BindLocomotion();
                    return;
                }
                Destroy(model);
                bodyAnimation = null;
            }
            // Explicit fallback when the imported rig or clips are unavailable.
            Material shirt = NewMaterial(variant % 2 == 0 ? new Color(.12f, .36f, .55f) : new Color(.55f, .20f, .27f));
            Material pants = NewMaterial(new Color(.12f, .14f, .18f));
            Material skin = NewMaterial(new Color(.68f, .47f, .36f));
            Part("Torso", transform, new Vector3(0, 1.15f, 0), new Vector3(.45f, .6f, .23f), shirt);
            Part("Head", transform, new Vector3(0, 1.63f, 0), new Vector3(.24f, .28f, .24f), skin);
            leftArm = Limb("Left arm", new Vector3(-.3f, 1.38f, 0), shirt, .5f);
            rightArm = Limb("Right arm", new Vector3(.3f, 1.38f, 0), shirt, .5f);
            leftLeg = Limb("Left leg", new Vector3(-.13f, .87f, 0), pants, .75f);
            rightLeg = Limb("Right leg", new Vector3(.13f, .87f, 0), pants, .75f);
        }

        private static Material NewMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            return shader == null ? null : new Material(shader) { color = color };
        }

        private static void Part(string name, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            Destroy(part.GetComponent<Collider>());
            if (material != null) part.GetComponent<Renderer>().sharedMaterial = material;
        }

        private Transform Limb(string name, Vector3 position, Material material, float length)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(transform, false);
            pivot.localPosition = position;
            Part(name + " mesh", pivot, new Vector3(0, -length * .5f, 0), new Vector3(.16f, length, .18f), material);
            return pivot;
        }

        private void Animate(float dt)
        {
            if(streetAnimator) { if(State!="Walking" && State!="Crossing") approachSpeed=0; AdvanceGait(dt); return; }
            if (bodyAnimation != null)
            {
                AlignFigure(dt);
                var next = Speed < .045f ? idle : Speed >= 2f && jog != null ? jog : walk;
                if (next != playing)
                {
                    float phase = playing == null ? animationPhase : Mathf.Repeat(playing.normalizedTime,1);
                    bodyAnimation.CrossFade(next == idle ? "Idle_Standing" : next == jog ? "Jog" : "Walk_Relaxed",.18f);
                    next.normalizedTime=phase; playing=next;
                }
                // Planted ankle travel in Sam at 1.75 m: 1.204 m/s walking, 2.593 m/s jogging.
                next.speed=next==idle ? 1f : Speed / ((next==jog ? 2.593f : 1.204f) * figureScale);
            }
            else if (leftArm != null)
            {
                gaitPhase += Speed * dt * 5f;
                float swing = Mathf.Sin(gaitPhase) * Mathf.Clamp01(Speed) * 32f;
                leftArm.localRotation = Quaternion.Euler(swing, 0, 0);
                rightArm.localRotation = Quaternion.Euler(-swing, 0, 0);
                leftLeg.localRotation = Quaternion.Euler(-swing, 0, 0);
                rightLeg.localRotation = Quaternion.Euler(swing, 0, 0);
            }
        }

        private void OnDestroy()
        {
            Instances.Remove(this);
            if (leftArm == null) return;
            var materials = new HashSet<Material>();
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>())
                if (renderer.sharedMaterial != null) materials.Add(renderer.sharedMaterial);
            foreach (Material material in materials) Destroy(material);
        }
    }
}

