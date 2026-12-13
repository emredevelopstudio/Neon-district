using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Static until impact. Attach to one whole prop with primitive compound colliders.
/// Never attach to a combined street or chunk mesh.</summary>
[DisallowMultipleComponent]
public sealed class NeonEnvironmentProp : MonoBehaviour
{
    public enum Kind { Solid, Sign, Signal, Lamp, Bollard, LightFence, Barrier, Bin, SmallObject }
    public enum Surface { Metal, Plastic, Wood, Concrete }
    public Kind kind = Kind.Sign;
    public Surface surface = Surface.Metal;
    [Min(1)] public float mass = 24f;
    [Min(0)] public float breakEnergy = 1100f;
    [Min(0)] public float minimumNormalSpeed = 2.5f;
    [Tooltip("Stable across chunk regeneration; leave empty for transient authored props.")]
    public string persistentId;
    public event Action<NeonEnvironmentProp> Broken;
    public bool IsBroken { get; private set; }
    public bool IsOperational => !IsBroken;
    public Rigidbody Body { get; private set; }
    public float LastImpactSpeed { get; private set; }
    public float LastImpactEnergy { get; private set; }
    public readonly List<NeonEnvironmentMeshBatch.Fragment> fragments = new List<NeonEnvironmentMeshBatch.Fragment>();
    private Collider[] shapes;
    private readonly List<Mesh> ownedMeshes = new List<Mesh>();
    private float stillTime, brokenAt;
    private bool configured;
    public bool Suspended { get; private set; }
    public Vector3 SavedVelocity { get; private set; }
    public Vector3 SavedAngularVelocity { get; private set; }
    private float retryWakeAt;
    private Renderer[] releasedRenderers;
    public bool Movable => kind == Kind.Bin || kind == Kind.SmallObject || kind == Kind.Barrier;
    public bool Simulating => Body != null && !Body.isKinematic;
    public void Configure(Kind type, string id)
    {
        kind = type; persistentId = id;
        switch (kind)
        {
            case Kind.Signal: mass=105f; breakEnergy=14000f; minimumNormalSpeed=5f; break;
            case Kind.Lamp: mass=75f; breakEnergy=8500f; minimumNormalSpeed=4f; break;
            case Kind.Bollard: mass=22f; breakEnergy=1800f; minimumNormalSpeed=3f; break;
            case Kind.LightFence: mass=18f; breakEnergy=900f; minimumNormalSpeed=2.5f; break;
            case Kind.Barrier: mass=14f; breakEnergy=45f; minimumNormalSpeed=.35f; surface=Surface.Plastic; break;
            case Kind.Bin: mass=12f; breakEnergy=12f; minimumNormalSpeed=.2f; surface=Surface.Plastic; break;
            case Kind.SmallObject: mass=4f; breakEnergy=2f; minimumNormalSpeed=.15f; surface=Surface.Plastic; break;
            case Kind.Solid: mass=10000f; breakEnergy=float.PositiveInfinity; surface=Surface.Concrete; break;
            default: mass=24f; breakEnergy=1100f; minimumNormalSpeed=2.5f; break;
        }
        Register();
    }
    [ContextMenu("Apply collision class defaults")]
    private void ApplyDefaults() { Configure(kind,persistentId); }
    private void Start()
    {
        if (!configured) Register();
        NeonEnvironmentSystem.Restore(this);
    }
    private void Register()
    {
        if (configured) NeonEnvironmentSystem.Unregister(this, shapes);
        configured=true;
        if(Body==null)Body=GetComponent<Rigidbody>();
        if(Body!=null&&!IsBroken){Body.collisionDetectionMode=CollisionDetectionMode.Discrete;Body.isKinematic=true;}
        shapes=GetComponentsInChildren<Collider>(true);
        foreach(var c in shapes) if (!(c is WheelCollider))
        {
            c.sharedMaterial=NeonEnvironmentSystem.PropMaterial;
            if(c.transform!=transform&&!c.isTrigger)
            {var relay=c.GetComponent<NeonEnvironmentContactRelay>();if(relay==null)relay=c.gameObject.AddComponent<NeonEnvironmentContactRelay>();relay.owner=this;}
        }
        NeonEnvironmentSystem.Register(this, shapes);
    }
    public bool TryImpact(Rigidbody striker, Vector3 velocity, Vector3 point, Vector3 normal)
    {
        if (kind==Kind.Solid || striker==null || striker==Body || striker.isKinematic) return false;
        Vector3 relative=velocity-(Simulating?Body.GetPointVelocity(point):Vector3.zero);
        Vector3 flat=Vector3.ProjectOnPlane(relative,Vector3.up);
        // Normal points out of the obstacle; glancing speed does not break a post.
        float normalSpeed=Mathf.Max(0f, -Vector3.Dot(relative,normal.normalized));
        float energy=.5f*striker.mass*normalSpeed*normalSpeed;
        if (IsBroken)
        {
            if(!Simulating && normalSpeed>.15f) Wake();
            return true;
        }
        if(normalSpeed<minimumNormalSpeed || energy<breakEnergy || flat.sqrMagnitude<.01f) return false;
        LastImpactSpeed=normalSpeed; LastImpactEnergy=energy;
        Materialize();
        IsBroken=true; brokenAt=Time.time; stillTime=0;
        Wake();
        // The inelastic normal impulse transfers momentum before the yielding base contacts the car.
        // The subsequent contact and fall are entirely PhysX; no car speed override.
        Vector3 direction=Vector3.ProjectOnPlane(-normal,Vector3.up).normalized;
        float reducedMass=mass*striker.mass/(mass+striker.mass);
        float impulse=reducedMass*normalSpeed;
        Body.AddForce(direction*impulse,ForceMode.Impulse);
        striker.AddForce(-direction*impulse,ForceMode.Impulse);
        if(!Movable)
        {
            float height=Mathf.Max(1f,GetBounds().size.y);
            // Stored base bending energy biases a released mast towards the hit.
            float angular=Mathf.Min(2.4f,normalSpeed/height*.45f);
            Body.AddTorque(Vector3.Cross(Vector3.up,direction)*mass*height*height/12f*angular,ForceMode.Impulse);
        }
        foreach(var l in GetComponentsInChildren<Light>()) l.enabled=false;
        Broken?.Invoke(this);
        if(kind==Kind.Signal) NeonEnvironmentSystem.PublishSignal(this);
        NeonEnvironmentEffects.Emit(surface,point,direction,Mathf.Clamp01(normalSpeed/28f),kind==Kind.Signal||kind==Kind.Lamp);
        NeonEnvironmentSystem.Remember(this);
        return true;
    }
    public Bounds GetBounds()
    {
        var b=new Bounds(transform.position,Vector3.zero);
        bool first=true;
        if(shapes==null) shapes=GetComponentsInChildren<Collider>(true);
        foreach(var c in shapes) if(c!=null && c.enabled && !c.isTrigger)
        { if(first) { b=c.bounds;first=false; } else b.Encapsulate(c.bounds); }
        return b;
    }
    private void Materialize()
    {
        // Loose debris is still a solid chassis contact, but never a suspension road surface.
        if(shapes!=null)foreach(var shape in shapes)if(shape!=null)shape.gameObject.layer=2;
        foreach(var part in fragments)
        {
            if(part.batch==null) continue;
            Mesh m=part.batch.Extract(part.first,part.count,transform);
            if(m==null) continue;
            var go=new GameObject("Released "+part.batch.name);
            go.transform.SetParent(transform,false);
            go.AddComponent<MeshFilter>().sharedMesh=m;
            var r=go.AddComponent<MeshRenderer>();
            r.sharedMaterials=part.batch.Materials;
            r.shadowCastingMode=part.batch.Shadows;
            r.SetPropertyBlock(part.batch.Properties);
            ownedMeshes.Add(m);
        }
        fragments.Clear();
        releasedRenderers=GetComponentsInChildren<Renderer>(true);
        if(kind==Kind.Lamp||kind==Kind.Signal)
        { var block=new MaterialPropertyBlock();foreach(var r in releasedRenderers){r.GetPropertyBlock(block);block.SetColor("_EmissionColor",Color.black);r.SetPropertyBlock(block);} }
    }
    private void Wake()
    {
        NeonEnvironmentSystem.MakeRoom(this);
        if(Body==null) Body=gameObject.AddComponent<Rigidbody>();
        if(Body!=null)
        {
            Body.mass=mass; Body.linearDamping=.12f; Body.angularDamping=.55f;
            Body.maxAngularVelocity=7f; Body.maxDepenetrationVelocity=3f;
            Body.solverIterations=8; Body.solverVelocityIterations=4;
            Body.interpolation=RigidbodyInterpolation.Interpolate;
        }
        Body.isKinematic=false;
        Body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
        Body.WakeUp(); stillTime=0; Suspended=false;
    }
    public void Freeze(bool suspend=false)
    {
        if(!Simulating) return;
        Suspended=suspend;
        SavedVelocity=Body.linearVelocity;SavedAngularVelocity=Body.angularVelocity;retryWakeAt=Time.time+1f;
        Body.linearVelocity=Vector3.zero; Body.angularVelocity=Vector3.zero;
        Body.collisionDetectionMode=CollisionDetectionMode.Discrete;
        Body.isKinematic=true;
        NeonEnvironmentSystem.Remember(this);
    }
    public void Tick(float dt, Vector3 observer)
    {
        if(!IsBroken || Body==null) return;
        float distance=(transform.position-observer).sqrMagnitude;
        if(releasedRenderers!=null)foreach(var r in releasedRenderers)if(r!=null)r.enabled=distance<220f*220f;
        if(!Simulating)
        {
            if(Suspended && distance<110f*110f && Time.time>=retryWakeAt && NeonEnvironmentSystem.SimulatedCount<NeonEnvironmentSystem.MaximumSimulatedBodies)
            { Vector3 v=SavedVelocity,w=SavedAngularVelocity;Wake();Body.linearVelocity=v;Body.angularVelocity=w; }
            return;
        }
        if(Body.IsSleeping() || (Body.linearVelocity.sqrMagnitude<.025f && Body.angularVelocity.sqrMagnitude<.025f)) stillTime+=dt;
        else stillTime=0;
        if(stillTime>1.5f) Freeze();
        else if(distance>180f*180f && Time.time-brokenAt>3f) Freeze(true);
    }
    internal void RestorePose(Vector3 position, Quaternion rotation, bool suspended, Vector3 velocity, Vector3 angular)
    {
        if(IsBroken) return;
        Materialize(); IsBroken=true;
        transform.SetPositionAndRotation(position,rotation);
        Wake(); Body.linearVelocity=velocity;Body.angularVelocity=angular;Freeze(suspended);
        Broken?.Invoke(this);
        foreach(var l in GetComponentsInChildren<Light>()) l.enabled=false;
        if(kind==Kind.Signal) NeonEnvironmentSystem.PublishSignal(this);
    }
    private void OnCollisionEnter(Collision collision) { HandleCollision(collision); }
    internal void HandleCollision(Collision collision)
    {
        if(collision.rigidbody==null || collision.contactCount==0) return;
        var contact=collision.GetContact(0);
        Vector3 outward=-contact.normal;
        Vector3 incoming=collision.rigidbody.GetPointVelocity(contact.point);
        var predictor=collision.rigidbody.GetComponent<NeonEnvironmentVehicle>();
        if(predictor!=null)
            incoming=predictor.TryPreStepVelocity(contact.point,out var beforeSolver)?beforeSolver:collision.rigidbody.GetPointVelocity(contact.point);
        TryImpact(collision.rigidbody,incoming,contact.point,outward);
        if(IsBroken && Time.time-brokenAt>.25f && collision.relativeVelocity.sqrMagnitude>4f)
            NeonEnvironmentEffects.Emit(surface,contact.point,Vector3.up,Mathf.Clamp01(collision.relativeVelocity.magnitude/25f),false);
    }
    private void OnDisable() { if(IsBroken) NeonEnvironmentSystem.Remember(this); }
    private void OnDestroy()
    {
        NeonEnvironmentSystem.Unregister(this,shapes);
        foreach(var m in ownedMeshes) if(m!=null) Destroy(m);
    }
}






public sealed class NeonEnvironmentContactRelay : MonoBehaviour
{
    public NeonEnvironmentProp owner;
    private void OnCollisionEnter(Collision collision)
    { if(owner!=null&&owner.Body==null)owner.HandleCollision(collision); }
}


