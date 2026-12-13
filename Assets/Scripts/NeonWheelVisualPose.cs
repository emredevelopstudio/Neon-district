using System.Collections.Generic;
using UnityEngine;

// One visual-only wheel pose for all imported rigs. The model's camber is part
// of its axle: spinning around chassis X would make that tilted wheel precess.
// Never changes a WheelCollider, Rigidbody, tyre force or steering command.
public sealed class NeonWheelVisualPose
{
    readonly WheelCollider collider;
    readonly Transform steering, rolling;
    readonly Vector3 restPosition;
    readonly Vector3 authoredCentre;
    float rollDegrees;
    public Vector3 SpinAxis { get; private set; }
    public bool GeometryMeasured { get; private set; }
    public Vector3 MeasuredCentre {get;private set;}
    public WheelCollider Collider => collider;
    public Transform Steering => steering;
    public Transform Rolling => rolling;
    public Vector3 RestPosition => restPosition;

    public NeonWheelVisualPose(WheelCollider collider, Transform steering, Transform rolling, Vector3 fallbackAxis = default, bool alignToCollider = false,
        Vector3? preparedAxis=null,Vector3? preparedCentre=null)
    {
        this.collider=collider; this.steering=steering; this.rolling=rolling;
        SpinAxis=fallbackAxis.sqrMagnitude>.5f ? fallbackAxis.normalized : Vector3.right;
        Vector3 axle=preparedAxis??Vector3.right,center=preparedCentre??Vector3.zero;
        if((preparedAxis.HasValue && preparedCentre.HasValue) || NeonWheelSpinGeometry.TryMeasure(rolling,steering,out axle,out center,out _))
        {
            SpinAxis=axle; GeometryMeasured=true;MeasuredCentre=center;
            Vector3 hub=steering.TransformPoint(center);
            MovePivot(steering,hub);
            MovePivot(rolling,hub);
        }
        var profile = collider.attachedRigidbody != null ? collider.attachedRigidbody.GetComponent<NeonTuningProfile>() : null;
        authoredCentre = profile != null ? profile.AuthoredWheelCentre(collider) : collider.center;
        restPosition=alignToCollider ? steering.parent.InverseTransformPoint(collider.transform.TransformPoint(authoredCentre)) : steering.localPosition;
    }

    // Move only the pivot, preserving the authored mesh pose and brake placement.
    static void MovePivot(Transform pivot,Vector3 worldPosition)
    {
        var children=new List<Transform>();var positions=new List<Vector3>();
        foreach(Transform child in pivot){children.Add(child);positions.Add(child.position);}
        pivot.position=worldPosition;
        for(int i=0;i<children.Count;i++)children[i].position=positions[i];
    }

    public void Update()
    {
        if(collider==null || steering==null || rolling==null) return;
        collider.GetWorldPose(out var position,out _);
        Transform frame=steering.parent;
        Vector3 mount=collider.transform.TransformPoint(authoredCentre);
        // Keep pose and mount in the same frame. The measured suspension travel
        // is the only positional degree of freedom; do not carry numerical
        // lateral/longitudinal residuals into the imported mesh. No smoothing or
        // Rigidbody pose conversion: preserve the actual vertical wheel motion.
        float travel=Vector3.Dot(position-mount,collider.transform.up);
        steering.localPosition=restPosition+frame.InverseTransformVector(collider.transform.up*travel);
        steering.localRotation=Quaternion.AngleAxis(collider.steerAngle,Vector3.up);
        rollDegrees=Mathf.Repeat(rollDegrees+collider.rpm*6f*Time.deltaTime,360f);
        rolling.localRotation=Quaternion.AngleAxis(rollDegrees,SpinAxis);
    }
}
