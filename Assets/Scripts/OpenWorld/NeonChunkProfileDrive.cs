using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

// Chunk timing test: one setup teleport, then real controller/WheelCollider
// motion. Only installed under the explicit benchmark flag.
[DefaultExecutionOrder(10000)]
public sealed class NeonChunkProfileDrive : MonoBehaviour
{
    private PrototypeCarController car; private Rigidbody body;
    private FieldInfo throttle,steering,brake,handbrake;
    private bool active;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-chunk-profile")<0) return;
        new GameObject("Temporary chunk crossing benchmark").AddComponent<NeonChunkProfileDrive>();
    }
    private IEnumerator Start()
    {
        car=FindFirstObjectByType<PrototypeCarController>(); body=car==null?null:car.GetComponent<Rigidbody>();
        var t=typeof(PrototypeCarController); const BindingFlags f=BindingFlags.Instance|BindingFlags.NonPublic;
        throttle=t.GetField("throttle",f); steering=t.GetField("steering",f); brake=t.GetField("braking",f); handbrake=t.GetField("handbraking",f);
        if(body==null || throttle==null || steering==null || brake==null || handbrake==null) {Debug.LogError("CHUNK BENCHMARK: missing car/controller"); yield break;}
        var old=body.constraints; body.constraints=RigidbodyConstraints.FreezeAll; body.linearVelocity=Vector3.zero; body.angularVelocity=Vector3.zero;
        body.position=new Vector3(100f,.8f,750f); body.rotation=Quaternion.Euler(0,-90,0); Physics.SyncTransforms();
        Debug.Log("CHUNK BENCHMARK: one setup teleport to (100,750), waiting for streamed sections; drive west across x=0 using actual wheel physics and automated input.");
        yield return new WaitForSecondsRealtime(3f); body.constraints=old; body.WakeUp(); active=true;
    }
    private void LateUpdate()
    {
        if(!active || body==null) return;
        throttle.SetValue(car,car.SpeedKmh<40f?.7f:0f); steering.SetValue(car,Mathf.Clamp((750f-body.position.z)*.04f,-.3f,.3f));
        brake.SetValue(car,car.SpeedKmh>45f); handbrake.SetValue(car,false);
    }
}
