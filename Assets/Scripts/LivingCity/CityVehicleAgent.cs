using System;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    [Serializable]
    public sealed class CityVehicleConfiguration
    {
        public string ResourceId="traffic_fox";
        public float Length=4.5f,Width=1.9f,Height=1.5f,Wheelbase=2.65f,Mass=1450f,WheelRadius=.34f;
        public Vector3[] WheelPositions;
        public float MaxSteer=32f,CruiseSpeed=8f,ComfortBrake=2.5f,EmergencyBrake=7f;
        public float TimeGap=1.8f,StandstillGap=3f,Acceleration=1.8f;
        public static CityVehicleConfiguration For(int variant)
        {
            var spec=CityTrafficVehicleCatalog.ForVariant(variant);if(spec==null)return null;
            int profile=Mathf.Abs(variant)%3;
            return new CityVehicleConfiguration {
                ResourceId=spec.Id,Length=spec.Size.z,Width=spec.Size.x,Height=spec.Size.y,
                Wheelbase=spec.Wheelbase,Mass=spec.Mass,WheelRadius=spec.WheelRadius,WheelPositions=spec.WheelPositions,
                CruiseSpeed=profile==0?13f:profile==1?15f:17f,
                TimeGap=profile==0?2.1f:profile==1?1.8f:1.5f,
                Acceleration=profile==0?3f:profile==1?3.5f:4f
            };
        }
    }
    public enum CitySimulationTier { Full, Reduced, Dormant }
    public struct CityDriveCommand
    {
        public float Throttle, Brake, Steering;
    }

    // This actuator owns only NPC WheelColliders. It never references player input or drivetrain.
    public sealed class CityNpcMotor : MonoBehaviour
    {
        public Rigidbody Body { get; private set; }
        public CityVehicleConfiguration Configuration { get; private set; }
        public float SteeringAngle { get; private set; }
        public float Speed => Body == null ? 0f : Vector3.ProjectOnPlane(Body.linearVelocity, Vector3.up).magnitude;
        public bool Grounded { get { foreach (var w in wheels) if (w != null && w.isGrounded) return true; return false; } }
        public int GroundedWheels { get { int n=0; foreach (var w in wheels) if(w != null && w.isGrounded) n++; return n; } }
        private readonly WheelCollider[] wheels = new WheelCollider[4];
        private readonly WheelFrictionCurve[] dryForward = new WheelFrictionCurve[4], drySide = new WheelFrictionCurve[4];
        private CityDriveCommand command;
        public void Initialize(CityVehicleConfiguration configuration)
        {
            Configuration = configuration;
            Body = gameObject.AddComponent<Rigidbody>();
            Body.mass = configuration.Mass; Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.centerOfMass = new Vector3(0f, -.28f, 0f);
            var box = gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(configuration.Width*.92f,configuration.Height-.25f,configuration.Length);
            box.center = new Vector3(0f,(configuration.Height-1.05f)*.5f,0f);
            for (int i=0;i<4;i++)
            {
                var wheel = new GameObject("NPC physics wheel " + i); wheel.transform.SetParent(transform, false);
                wheel.transform.localPosition = configuration.WheelPositions[i]+Vector3.up*.06f;
                var w=wheel.AddComponent<WheelCollider>(); wheels[i]=w; w.radius=configuration.WheelRadius; w.suspensionDistance=.2f; w.mass=24f;
                w.suspensionSpring=new JointSpring {spring=35000f,damper=4500f,targetPosition=.5f};
                var side=w.sidewaysFriction; side.stiffness=1.5f; w.sidewaysFriction=side;
                dryForward[i] = w.forwardFriction; drySide[i] = w.sidewaysFriction;
                w.ConfigureVehicleSubsteps(8f, 5, 8);
            }
            NeonVehicleContactStability.Attach(Body);
        }
        public bool TryGetWheelPose(int index,out Vector3 position,out Quaternion rotation)
        {
            position=Vector3.zero;rotation=Quaternion.identity;
            if(index<0||index>=4||wheels[index]==null)return false;
            wheels[index].GetWorldPose(out position,out rotation);return true;
        }
        public WheelCollider GetVisualWheelCollider(int index) => index >= 0 && index < wheels.Length ? wheels[index] : null;
        public void Submit(CityDriveCommand next) { command=next; }
        public void ResetForSpawn(CityVehicleConfiguration configuration,Vector3 position,Quaternion rotation)
        {
            if(configuration==null || Configuration.ResourceId!=configuration.ResourceId)
                throw new InvalidOperationException("Traffic pool chassis/model mismatch");
            // The same visual model has three driving profiles. Recycling must
            // retain the requested cruise speed, headway and acceleration too.
            Configuration=configuration;Body.mass=configuration.Mass;
            Body.isKinematic=true;
            Body.position=position;Body.rotation=rotation;
            transform.SetPositionAndRotation(position,rotation);
            Body.isKinematic=false;Body.linearVelocity=Body.angularVelocity=Vector3.zero;
            command=default;SteeringAngle=0;
            foreach(var wheel in wheels)if(wheel!=null)
            {wheel.motorTorque=0;wheel.brakeTorque=0;wheel.steerAngle=0;}
            Body.WakeUp();
        }
        public void Step(float dt)
        {
            if(Body.isKinematic) return;
            SteeringAngle=Mathf.MoveTowards(SteeringAngle,Mathf.Clamp(command.Steering,-1,1)*Configuration.MaxSteer,70f*dt);
            float torque=Configuration.Mass*Configuration.Acceleration*Configuration.WheelRadius/4f;
            for(int i=0;i<4;i++)
            {
                float grip = NeonWeatherSystem.GripMultiplier(NeonWeatherSystem.Wetness);
                var forward = dryForward[i]; forward.stiffness *= grip; wheels[i].forwardFriction = forward;
                var side = drySide[i]; side.stiffness *= grip; wheels[i].sidewaysFriction = side;
                wheels[i].steerAngle=i<2?SteeringAngle:0f;
                wheels[i].motorTorque=Mathf.Clamp01(command.Throttle)*torque;
                wheels[i].brakeTorque=Mathf.Clamp01(command.Brake)*Configuration.Mass*Configuration.EmergencyBrake*Configuration.WheelRadius/4f;
            }
            // Aerodynamic drag without overriding momentum or contact impulses.
            Body.AddForce(-Body.linearVelocity*Speed*.45f,ForceMode.Force);
        }
    }

    public sealed class CityVehicleAgent : MonoBehaviour
    {
        public CityRoute Route { get; private set; }
        public CityNpcMotor Motor { get; private set; }
        public string State { get; private set; } = "Waiting";
        public float Progress { get; private set; }
        public bool HasReservation { get; private set; }
        public bool Completed { get; private set; }
        public CitySimulationTier Tier { get; private set; }
        public int CollisionCount { get; private set; }
        public float Travelled { get; private set; }
        public float NearestObstacle { get; private set; } = 100f;
        public float MaxLateralError { get; private set; }
        public CityVehicleConfiguration Configuration => Motor.Configuration;
        private static int nextIdentity;
        private readonly int identity=++nextIdentity;
        private CityIntersection intersection;
        private CityRoadNetwork network;
        private CityVehiclePresentation presentation;
        private readonly RaycastHit[] hits = new RaycastHit[32];
        private float nextDecision, blockedFor, nextHorn, targetSpeed, stopTime, lastObstacleDecision;
        private Collider closestObstacle;
        private Vector3 previous;
        private bool stopping;
        public void Initialize(CityRoute route, CityRoadNetwork roads, CityIntersection signals, int variant)
        {
            Route=route; network=roads; intersection=signals;
            Motor=gameObject.AddComponent<CityNpcMotor>(); Motor.Initialize(CityVehicleConfiguration.For(variant));
            CityEnvironmentBridge.AddVehicle(gameObject);
            presentation=CityVehiclePresentation.Create(transform, Configuration.ResourceId, Configuration.Length, Configuration.Width,variant);
            previous=transform.position; nextDecision=Time.time+(variant%5)*.02f; nextHorn=Time.time+5f+variant;
        }
        public void ResetTrip(CityRoute route, Vector3 position, Quaternion rotation)
        {
            Release(); Route=route; Motor.Body.isKinematic=true; transform.SetPositionAndRotation(position,rotation);
            Motor.Body.isKinematic=false; Motor.Body.linearVelocity=Vector3.zero; Motor.Body.angularVelocity=Vector3.zero;
            Progress=0f; Completed=false; previous=position; blockedFor=stopTime=lastObstacleDecision=0f;closestObstacle=null; State="Driving";
        }
        public void Step(float dt)
        {
            if(Route==null || Motor==null) return;
            if(Completed) { Motor.Submit(new CityDriveCommand {Brake=1f}); Motor.Step(dt); presentation?.Apply(Motor.Speed,0f,true,0,false); return; }
            Progress=Route.Project(transform.position); Travelled+=Vector3.Distance(previous,transform.position); previous=transform.position;
            Vector3 onRoute=Route.Sample(Progress); onRoute.y=transform.position.y;
            MaxLateralError=Mathf.Max(MaxLateralError,Vector3.Distance(onRoute,transform.position));
            if(HasReservation && Progress>Route.ExitDistance) Release();
            float remaining=Route.Length-Progress;
            if(remaining<Configuration.Length*.5f+.8f && Motor.Speed<.5f) { Completed=true; State="Trip complete"; Release(); Motor.Submit(new CityDriveCommand {Brake=1f}); Motor.Step(dt); return; }
            if(Time.time>=nextDecision) { nextDecision=Time.time+(Tier==CitySimulationTier.Reduced?.3f:.08f); Decide(); }
            Vector3 look=Route.Sample(Mathf.Min(Route.Length,Progress+Mathf.Clamp(3.5f+Motor.Speed*.6f,4f,8f)));
            Vector3 local=transform.InverseTransformPoint(look);
            float curvature=2f*local.x/Mathf.Max(1f,local.x*local.x+local.z*local.z);
            float steer=Mathf.Atan(Configuration.Wheelbase*curvature)*Mathf.Rad2Deg;
            float speedError=targetSpeed-Motor.Speed;
            var command=new CityDriveCommand {
                Steering=Mathf.Clamp(steer/Configuration.MaxSteer,-1f,1f),
                Throttle=speedError>.1f?Mathf.Clamp01(speedError*.65f):0f,
                Brake=speedError<-.15f?Mathf.Clamp01(-speedError*.4f):0f
            };
            if(targetSpeed<.05f && Motor.Speed<.4f) command.Brake=1f;
            if(NearestObstacle<Configuration.StandstillGap+Motor.Speed*.2f) { command.Brake=1f; command.Throttle=0f; }
            Motor.Submit(command); Motor.Step(dt);
            int indicator=Progress<Route.ExitDistance && Progress>Route.StopDistance-28f?Route.Turn:0;
            presentation?.Apply(Motor.Speed,Motor.SteeringAngle,command.Brake>.05f,indicator,false,command.Throttle);
            if(Motor.Speed<.3f && targetSpeed<.1f) stopTime+=dt; else stopTime=0f;
        }
        public void SetTier(CitySimulationTier tier) { Tier=tier; }
        private void Decide()
        {
            float distanceToStop=Route.StopDistance-Progress-Configuration.Length*.5f-.6f;
            float remaining=Route.Length-Progress-Configuration.Length*.5f;
            targetSpeed=Mathf.Min(Configuration.CruiseSpeed*NeonGameSettings.TrafficSpeedFactor,Mathf.Sqrt(Mathf.Max(0f,2f*Configuration.ComfortBrake*remaining)));
            // Limit lateral acceleration by the actual route curvature.
            Vector3 a=Route.Tangent(Progress), b=Route.Tangent(Mathf.Min(Route.Length,Progress+5f));
            float curvature=Vector3.Angle(a,b)*Mathf.Deg2Rad/5f;
            if(curvature>.005f) targetSpeed=Mathf.Min(targetSpeed,Mathf.Sqrt(1.6f/curvature));
            bool ready=network.GroundReady(Route.Sample(Mathf.Min(Route.Length,Progress+Mathf.Max(10f,Motor.Speed*2f))));
            bool beforeJunction=Progress<Route.ExitDistance;
            bool entryFree=ExitClear();
            if(!HasReservation && beforeJunction && distanceToStop<4f && ready && entryFree && (!intersection.Failed || (distanceToStop < 1f && Motor.Speed < .2f)))
                HasReservation=intersection.TryEnter(identity,Route.Approach);
            stopping=!HasReservation && beforeJunction;
            if(stopping) targetSpeed=Mathf.Min(targetSpeed,Mathf.Sqrt(Mathf.Max(0f,2f*Configuration.ComfortBrake*distanceToStop)));
            if(!ready) targetSpeed=0f;
            NearestObstacle=ObstacleDistance(Mathf.Max(12f,Motor.Speed*Configuration.TimeGap+Motor.Speed*Motor.Speed/(2f*Configuration.ComfortBrake)));
            if(NearestObstacle<90f)
            {
                float free=NearestObstacle-Configuration.StandstillGap;
                targetSpeed=Mathf.Min(targetSpeed,Mathf.Max(0f,free/Configuration.TimeGap));
            }
            State=!ready?"Streaming hold":NearestObstacle<Configuration.StandstillGap+.5f?"Obstacle stop":stopping?"Signal approach":Progress<Route.ExitDistance?"Crossing":"Driving";
            float decisionDelta=lastObstacleDecision>0?Mathf.Clamp(Time.time-lastObstacleDecision,0f,.5f):0f;lastObstacleDecision=Time.time;
            bool playerAhead=CityTrafficAudio.PlayerAhead(closestObstacle,out var player);
            bool obstructed=playerAhead&&!stopping&&NearestObstacle<Configuration.StandstillGap+2f&&Motor.Speed<1f;
            blockedFor=obstructed?blockedFor+decisionDelta:0f;
            float response=3.5f+(identity%7)*.35f;
            bool shouldHonk=CityTrafficAudio.ShouldHonk(playerAhead,stopping,NearestObstacle,Motor.Speed,playerAhead&&player.BrakeInput,blockedFor,response,Configuration.StandstillGap);
            if(shouldHonk&&Time.time>nextHorn) { presentation?.Honk(); CityPedestrian.ReactToHorn(transform.position,18f); nextHorn=Time.time+11f+(identity%5); }
        }
        private float ObstacleDistance(float range)
        {
            Vector3 origin=transform.position+transform.forward*(Configuration.Length*.5f+.05f);
            int count=Physics.BoxCastNonAlloc(origin,new Vector3(Configuration.Width*.43f,.32f,.05f),transform.forward,hits,transform.rotation,range,Physics.AllLayers,QueryTriggerInteraction.Ignore);
            float nearest=100f;closestObstacle=null;
            for(int i=0;i<count;i++)
            {
                var c=hits[i].collider;
                if(c==null || c.transform.IsChildOf(transform)) continue;
                if(hits[i].distance<nearest){nearest=hits[i].distance;closestObstacle=c;}
            }
            return nearest;
        }
        private bool ExitClear()
        {
            Vector3 p=Route.Sample(Mathf.Min(Route.Length,Route.ExitDistance));
            int count=Physics.OverlapBoxNonAlloc(p+Vector3.up*.7f,new Vector3(Configuration.Width*.5f,.5f,Configuration.Length*.6f),overlap,Quaternion.LookRotation(Route.Tangent(Route.ExitDistance)),Physics.AllLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++) if(overlap[i]!=null && !overlap[i].transform.IsChildOf(transform)) return false;
            return true;
        }
        private readonly Collider[] overlap=new Collider[24];
        private void OnCollisionEnter(Collision collision) { if(collision.impulse.magnitude>100f) CollisionCount++; }
        private void Release() { if(intersection!=null) intersection.Leave(identity); HasReservation=false; }
        private void OnDisable() { Release(); }
        private void OnDestroy() { Release(); }
    }
}
