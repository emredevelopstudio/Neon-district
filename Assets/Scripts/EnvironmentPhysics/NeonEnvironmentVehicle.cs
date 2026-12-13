using UnityEngine;

/// <summary>Releases lightweight scenery before the contact solver treats it as a wall.
/// Existing drivetrain, wheels, vehicle mass, and solid collision response are untouched.</summary>
[DefaultExecutionOrder(600)]
[RequireComponent(typeof(Rigidbody))]
public sealed class NeonEnvironmentVehicle : MonoBehaviour
{
    private Rigidbody body;
    private BoxCollider chassis;
    private float nextFeedback;
    private WheelCollider[] wheels;
    private int[] originalWheelExclusions;
    private Vector3 stepVelocity,stepAngular,stepCenter;
    private float cachedFixedTime=float.NegativeInfinity;
    public bool TryPreStepVelocity(Vector3 point,out Vector3 velocity)
    {
        velocity=stepVelocity+Vector3.Cross(stepAngular,point-stepCenter);
        return isActiveAndEnabled&&cachedFixedTime==Time.fixedTime;
    }
    private readonly RaycastHit[] hits=new RaycastHit[128];
    private void Awake()
    {
        body=GetComponent<Rigidbody>();chassis=GetComponent<BoxCollider>();
        // The existing chassis already uses ContinuousDynamic. Preserve its authored settings.
        wheels=GetComponentsInChildren<WheelCollider>();originalWheelExclusions=new int[wheels.Length];
        for(int i=0;i<wheels.Length;i++)
        {originalWheelExclusions[i]=wheels[i].excludeLayers;wheels[i].excludeLayers=originalWheelExclusions[i]|(1<<2);}
    }
    private void FixedUpdate()
    {
        if(!cpuProfiling){FixedUpdateCore();return;}
        EnsureCpuFrame();cpuFrame.fixedCalls++;
        long started=System.Diagnostics.Stopwatch.GetTimestamp();
        try{FixedUpdateCore();}
        finally{double elapsed=CpuElapsed(started);cpuFrame.fixedTotalMs+=elapsed;cpuFrame.maximumFixedMs=System.Math.Max(cpuFrame.maximumFixedMs,elapsed);}
    }
    private void FixedUpdateCore()
    {
        cachedFixedTime=float.NegativeInfinity;
        if(body==null||body.isKinematic||chassis==null||!chassis.enabled)return;
        cachedFixedTime=Time.fixedTime;
        stepVelocity=body.linearVelocity;stepAngular=body.angularVelocity;stepCenter=body.worldCenterOfMass;
        Vector3 v=stepVelocity;float speed=v.magnitude;
        if(speed<.15f)return;
        Vector3 scale=chassis.transform.lossyScale;
        Vector3 ext=Vector3.Scale(chassis.size*.5f,new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z)));
        Vector3 center=chassis.transform.TransformPoint(chassis.center);
        int count=ProfileBoxCastNonAlloc(center,ext,v/speed,hits,chassis.transform.rotation,speed*Time.fixedDeltaTime+.035f,~0,QueryTriggerInteraction.Ignore);
        // Saturation is rare; correctness beats truncating a dense barrier impact.
        RaycastHit[] buffer=hits;
        if(count==hits.Length)
        {buffer=ProfileBoxCastAll(center,ext,v/speed,chassis.transform.rotation,speed*Time.fixedDeltaTime+.035f,~0,QueryTriggerInteraction.Ignore);count=buffer.Length;}
        if(cpuProfiling)cpuFrame.castHitCount+=count;
        float solidDistance=float.PositiveInfinity;
        for(int i=0;i<count;i++)
        {
            var h=buffer[i];
            var obstacle=h.collider;
            if(obstacle==null||h.rigidbody==body)continue;
            if(h.distance<=1e-5f)
            {
                if(cpuProfiling)cpuFrame.initialOverlapHits++;
                // Initial overlap supplies a synthetic point/normal; recover local contact geometry.
                bool overlap=ProfileComputePenetration(chassis,chassis.transform.position,chassis.transform.rotation,
                    obstacle,obstacle.transform.position,obstacle.transform.rotation,out var separation,out float depth);
                // Roads and terrain can block the sweep, but cannot supply a ClosestPoint.
                // Let PhysX supply the real contact for any prop with this shape.
                if(!(obstacle is BoxCollider || obstacle is SphereCollider || obstacle is CapsuleCollider ||
                    obstacle is MeshCollider mesh && mesh.convex))
                {
                    if(overlap&&separation.y<.65f&&IsSolid(obstacle))solidDistance=Mathf.Min(solidDistance,h.distance);
                    buffer[i]=default;
                    continue;
                }
                h.point=ProfileClosestPoint(obstacle,center);
                if(overlap)
                {
                    h.normal=separation;
                    if((center-h.point).sqrMagnitude<=1e-6f)
                        h.point=ProfileClosestPoint(obstacle,center+separation*(depth+.01f));
                }
                else
                {
                    Vector3 delta=center-h.point;
                    if(delta.sqrMagnitude>1e-6f)h.normal=delta.normalized;
                    else {buffer[i]=default;continue;} // Let the real contact callback resolve ambiguous overlap.
                }
                buffer[i]=h;
            }
            if(h.normal.y<.65f && IsSolid(obstacle))
                solidDistance=Mathf.Min(solidDistance,h.distance);
        }
        for(int i=0;i<count;i++)
        {
            var h=buffer[i];
            if(h.collider==null||h.rigidbody==body||h.distance>solidDistance+.01f)continue;
            if(NeonEnvironmentSystem.TryGet(h.collider,out var p))
            {
                ProfileTryImpact(p,body,body.GetPointVelocity(h.point),h.point,h.normal);
            }
        }
    }
    private static bool IsSolid(Collider obstacle)=>
        !NeonEnvironmentSystem.TryGet(obstacle,out var prop)||prop.kind==NeonEnvironmentProp.Kind.Solid;
    private void OnCollisionEnter(Collision collision)
    {
        if(Time.time<nextFeedback||collision.contactCount==0||collision.relativeVelocity.sqrMagnitude<4f)return;
        var point=collision.GetContact(0);
        if(Mathf.Abs(point.normal.y)>.65f||NeonEnvironmentSystem.TryGet(collision.collider,out _))return;
        var solid=collision.collider.GetComponent<NeonEnvironmentSolid>();
        var surface=solid!=null?solid.surface:collision.rigidbody!=null?NeonEnvironmentProp.Surface.Metal:NeonEnvironmentProp.Surface.Concrete;
        nextFeedback=Time.time+.15f;
        NeonEnvironmentEffects.Emit(surface,point.point,point.normal,Mathf.Clamp01(collision.relativeVelocity.magnitude/30f),false);
    }
    private void OnDestroy()
    {
        if(wheels==null)return;
        for(int i=0;i<wheels.Length;i++)if(wheels[i]!=null)
            wheels[i].excludeLayers=(wheels[i].excludeLayers.value&~(1<<2))|(originalWheelExclusions[i]&(1<<2));
    }
    // Opt-in diagnostic aggregation across all component instances in one
    // rendered frame. FixedTotal includes all subordinate timers; do not add
    // these overlapping durations. This does not time the PhysX solver.
    [System.Serializable] public struct CpuFrame
    {
        public int frame,fixedCalls,boxCastCalls,boxCastFallbackCalls,penetrationCalls,closestPointCalls,tryImpactCalls;
        public int castHitCount,initialOverlapHits;
        public double fixedTotalMs,maximumFixedMs,boxCastMs,boxCastFallbackMs,penetrationMs,closestPointMs,tryImpactMs;
    }
    private static bool cpuProfiling;
    private static CpuFrame cpuFrame;
    public static bool CpuDiagnosticsEnabled=>cpuProfiling;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCpuDiagnostics()
    {
        cpuProfiling=System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-neon-map-world-profile-cpu")>=0;
        cpuFrame=default;cpuFrame.frame=-1;
    }
    private static void EnsureCpuFrame()
    {
        int frame=Time.frameCount;if(cpuFrame.frame==frame)return;
        cpuFrame=default;cpuFrame.frame=frame;
    }
    public static CpuFrame CaptureCpuFrame()
    {
        if(!cpuProfiling)return default;EnsureCpuFrame();return cpuFrame;
    }
    private static double CpuElapsed(long started)=>
        (System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;
    private static int ProfileBoxCastNonAlloc(Vector3 center,Vector3 halfExtents,Vector3 direction,RaycastHit[] results,Quaternion orientation,float maxDistance,int layerMask,QueryTriggerInteraction trigger)
    {
        if(!cpuProfiling)return Physics.BoxCastNonAlloc(center,halfExtents,direction,results,orientation,maxDistance,layerMask,trigger);
        cpuFrame.boxCastCalls++;long started=System.Diagnostics.Stopwatch.GetTimestamp();
        try{return Physics.BoxCastNonAlloc(center,halfExtents,direction,results,orientation,maxDistance,layerMask,trigger);}
        finally{cpuFrame.boxCastMs+=CpuElapsed(started);}
    }
    private static RaycastHit[] ProfileBoxCastAll(Vector3 center,Vector3 halfExtents,Vector3 direction,Quaternion orientation,float maxDistance,int layerMask,QueryTriggerInteraction trigger)
    {
        if(!cpuProfiling)return Physics.BoxCastAll(center,halfExtents,direction,orientation,maxDistance,layerMask,trigger);
        cpuFrame.boxCastFallbackCalls++;long started=System.Diagnostics.Stopwatch.GetTimestamp();
        try{return Physics.BoxCastAll(center,halfExtents,direction,orientation,maxDistance,layerMask,trigger);}
        finally{cpuFrame.boxCastFallbackMs+=CpuElapsed(started);}
    }
    private static bool ProfileComputePenetration(Collider colliderA,Vector3 positionA,Quaternion rotationA,Collider colliderB,Vector3 positionB,Quaternion rotationB,out Vector3 direction,out float distance)
    {
        if(!cpuProfiling)return Physics.ComputePenetration(colliderA,positionA,rotationA,colliderB,positionB,rotationB,out direction,out distance);
        cpuFrame.penetrationCalls++;long started=System.Diagnostics.Stopwatch.GetTimestamp();
        try{return Physics.ComputePenetration(colliderA,positionA,rotationA,colliderB,positionB,rotationB,out direction,out distance);}
        finally{cpuFrame.penetrationMs+=CpuElapsed(started);}
    }
    private static Vector3 ProfileClosestPoint(Collider obstacle,Vector3 position)
    {
        if(!cpuProfiling)return obstacle.ClosestPoint(position);
        cpuFrame.closestPointCalls++;long started=System.Diagnostics.Stopwatch.GetTimestamp();
        try{return obstacle.ClosestPoint(position);}
        finally{cpuFrame.closestPointMs+=CpuElapsed(started);}
    }
    private static bool ProfileTryImpact(NeonEnvironmentProp prop,Rigidbody striker,Vector3 velocity,Vector3 point,Vector3 normal)
    {
        if(!cpuProfiling)return prop.TryImpact(striker,velocity,point,normal);
        cpuFrame.tryImpactCalls++;long started=System.Diagnostics.Stopwatch.GetTimestamp();
        try{return prop.TryImpact(striker,velocity,point,normal);}
        finally{cpuFrame.tryImpactMs+=CpuElapsed(started);}
    }
}





