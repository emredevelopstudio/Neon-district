using System;
using System.Reflection;
using UnityEngine;

// Optional Windows benchmark input. Normal gameplay is unchanged.
[DefaultExecutionOrder(10000)]
public sealed class NeonCityPlayerDrive : MonoBehaviour
{
    private readonly Vector2[] path = { new Vector2(0,0), new Vector2(0,250), new Vector2(500,250), new Vector2(500,750), new Vector2(-500,750) };
    private PrototypeCarController car;
    private Rigidbody body;
    private FieldInfo throttle, steering, brake, handbrake;
    private int segment;
    private float distance, nextLog;
    private Vector3 previous;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-city-fps-drive") < 0) return;
        new GameObject("Temporary city benchmark input").AddComponent<NeonCityPlayerDrive>();
    }
    private void Start()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car == null ? null : car.GetComponent<Rigidbody>();
        var t = typeof(PrototypeCarController); const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
        throttle=t.GetField("throttle",f); steering=t.GetField("steering",f); brake=t.GetField("braking",f); handbrake=t.GetField("handbraking",f);
        if (body == null || throttle == null || steering == null || brake == null || handbrake == null) { Debug.LogError("CITY PLAYER DRIVE: required controller missing"); enabled=false; return; }
        previous=body.position;
        Debug.Log("CITY PLAYER DRIVE START: automated input, normal simulation speed, no teleport; not a manual keyboard test");
    }
    private void LateUpdate()
    {
        if (body == null || segment >= path.Length - 1) return;
        Vector3 world=body.position; var pos=new Vector2(world.x,world.z);
        distance += new Vector2(world.x-previous.x, world.z-previous.z).magnitude; previous=world;
        Vector2 from=path[segment], to=path[segment+1], step=to-from; float length=step.magnitude; Vector2 dir=step/length;
        float progress=Mathf.Clamp(Vector2.Dot(pos-from,dir),0f,length);
        if (segment+2<path.Length && (Vector2.Distance(pos,to)<7.5f || progress>=length-1f))
        { segment++; from=path[segment]; to=path[segment+1]; step=to-from; length=step.magnitude; dir=step/length; progress=Mathf.Clamp(Vector2.Dot(pos-from,dir),0f,length); }
        float distanceToTurn=length-progress, look=Mathf.Clamp(7f+car.SpeedKmh*.1f,9f,15f), ahead=progress+look;
        Vector2 target = ahead<=length || segment+2>=path.Length ? from+dir*Mathf.Min(ahead,length) : to+(path[segment+2]-to).normalized*Mathf.Min(ahead-length,(path[segment+2]-to).magnitude);
        Vector2 delta=target-pos; float heading=Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg;
        float alpha=Mathf.DeltaAngle(body.rotation.eulerAngles.y,heading)*Mathf.Deg2Rad;
        float angle=Mathf.Atan2(2f*2.56f*Mathf.Sin(alpha),Mathf.Max(1f,delta.magnitude))*Mathf.Rad2Deg;
        float limit=car.maximumSteeringAngle/(1f+.00012f*car.SpeedKmh*car.SpeedKmh);
        float turn=Mathf.Clamp(angle/Mathf.Max(1f,limit),-1f,1f);
        float targetSpeed=distanceToTurn<45f && segment+2<path.Length ? 21f : 45f;
        throttle.SetValue(car,car.SpeedKmh<targetSpeed-2f ? .7f : 0f); steering.SetValue(car,turn);
        brake.SetValue(car,car.SpeedKmh>targetSpeed+2f); handbrake.SetValue(car,false);
        if (Time.realtimeSinceStartup >= nextLog) { nextLog=Time.realtimeSinceStartup+10f; Debug.Log($"CITY PLAYER DRIVE progress={distance:F1}m leg={segment+1} position={world.ToString("F1")} speed={car.SpeedKmh:F1}km/h"); }
    }
}
