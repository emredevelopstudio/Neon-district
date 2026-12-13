#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonM5WheelPositionAudit
{
    const string Key="NeonM5WheelPositionAudit.Running";
    static NeonM5WheelPositionAudit(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run()
    {
        try{NeonPhase5AIsolatedPrefs.Begin(Key);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}
        catch(Exception e){Debug.LogError("M5 WHEEL AUDIT START FAIL "+e);if(SessionState.GetBool(Key,false))NeonPhase5AIsolatedPrefs.End(Key);EditorApplication.Exit(1);}
    }
    static void Changed(PlayModeStateChange s)
    {
        if(!SessionState.GetBool(Key,false))return;
        if(s==PlayModeStateChange.EnteredPlayMode)new GameObject("M5 wheel position audit").AddComponent<NeonM5WheelPositionRunner>();
        else if(s==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    public static void Finish(bool pass)=>NeonPhase5AIsolatedPrefs.Complete(Key,pass);
}
public sealed class NeonM5WheelPositionRunner:MonoBehaviour
{
    const string Output="Projektmaterial/M5-Radachsen-Audit";
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Check(bool ok,string text){if(!ok)throw new InvalidOperationException(text);}
    IEnumerator Start()
    {
        var run=Execute();while(true){bool next=false;Exception error=null;try{next=run.MoveNext();}catch(Exception e){error=e;}
            if(error!=null){Time.timeScale=1;NeonInputBindings.EndValidationInput();Debug.LogError("M5 WHEEL AUDIT FAIL "+error);NeonM5WheelPositionAudit.Finish(false);yield break;}
            if(!next)yield break;yield return run.Current;}
    }
    IEnumerator Execute()
    {
        Directory.CreateDirectory(Output);yield return null;yield return null;yield return new WaitForFixedUpdate();
        var car=FindFirstObjectByType<PrototypeCarController>();Check(car!=null,"Car missing");
        var selection=car.GetComponent<VillaVehicleSelection>();var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);
        Check(selection!=null&&apply!=null,"Selection missing");
        var body=car.GetComponent<Rigidbody>();body.isKinematic=true;Check((bool)apply.Invoke(selection,new object[]{"bmw_m5_f90",false}),"Could not select M5");
        car.EngineRunning=true;yield return null;yield return null;
        var model=car.transform.Find("Selected car - bmw_m5_f90");var adapter=model!=null?model.GetComponent<M5OutpistonVisuals>():null;
        Check(adapter!=null&&adapter.ConnectedWheelCount==4,"Wheel binding missing");
        body.isKinematic=false;body.linearVelocity=body.angularVelocity=Vector3.zero;body.position=new Vector3(0,.8f,200);body.rotation=Quaternion.identity;Physics.SyncTransforms();car.ClearDriverInput();
        Time.timeScale=2;yield return new WaitForSeconds(4);Time.timeScale=1;yield return null;
        Debug.Log("M5 WHEEL STATE body="+body.position+" speed="+car.SpeedKmh);
        for(int i=0;i<car.wheels.Length;i++)
        {
            var wc=car.wheels[i].collider;var pivot=model.Find("M5 original wheel steer "+i);
            Check(pivot!=null,"Missing wheel steering pivot "+i);
            Renderer tyre=null;foreach(var r in pivot.GetComponentsInChildren<MeshRenderer>(true))if(r.sharedMaterial!=null&&r.sharedMaterial.name.Contains("mm_tyre"))tyre=r;
            Check(tyre!=null,"Tyre missing "+i);wc.GetWorldPose(out var worldCenter,out _);bool grounded=wc.GetGroundHit(out var hit);
            Vector3 delta=tyre.bounds.center-worldCenter;
            Debug.Log("M5 WHEEL "+i+" grounded="+grounded+" collider="+worldCenter.ToString("F5")+" tyre="+tyre.bounds.center.ToString("F5")+" tyreExtents="+tyre.bounds.extents.ToString("F5")+" delta="+delta.ToString("F5")+" ground="+(grounded?hit.point.y:float.NaN)+" tyreBottom="+tyre.bounds.min.y+" pivot="+pivot.position.ToString("F5"));
            Check(grounded,"Wheel not grounded "+i);
            Check(Mathf.Abs(tyre.bounds.min.y-hit.point.y)<.012f,"Tyre not contacting road "+i);
            Check(delta.magnitude<.004f,"Tyre centre not aligned with axle "+i);
            Vector3 actual=car.transform.InverseTransformPoint(tyre.bounds.center);
            float expectedZ=car.wheels[i].steering?1.6075f:-1.3675f;
            Check(Mathf.Abs(actual.z-expectedZ)<.012f && Mathf.Abs(Mathf.Abs(actual.x)-.81174f)<.012f,"Tyre is off the authored wheel-arch centre "+i+" local="+actual.ToString("F4"));
        }
        var camera=new GameObject("M5 wheel audit camera").AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=36;camera.nearClipPlane=.03f;camera.farClipPlane=100;
        Capture(camera,car.transform,"seitenansicht.png",new Vector3(6,1f,0),new Vector3(0,-.2f,0));
        Capture(camera,car.transform,"vorne.png",new Vector3(0,1f,7),new Vector3(0,-.15f,0));
        Capture(camera,car.transform,"hinten.png",new Vector3(0,1f,-7),new Vector3(0,-.15f,0));
        var values=(IEnumerable)typeof(M5OutpistonVisuals).GetField("wheels",Hidden).GetValue(adapter);var poses=new List<NeonWheelVisualPose>();
        foreach(var value in values){var pose=value.GetType().GetField("pose").GetValue(value) as NeonWheelVisualPose;if(pose!=null)poses.Add(pose);}
        Check(poses.Count==4,"Four wheel poses not ready");
        var hubs=new Vector3[4];var axes=new Vector3[4];var initial=new Quaternion[4];var calipers=new List<Transform>();var caliperRest=new List<Quaternion>();
        for(int i=0;i<4;i++)
        {
            var pose=poses[i];Check(pose.GeometryMeasured,"Tyre spin axis not measured "+i);
            Check(NeonWheelSpinGeometry.TryMeasure(pose.Rolling,pose.Steering,out var axis,out var center,out _),"Tyre geometry unavailable "+i);
            hubs[i]=pose.Rolling.InverseTransformPoint(pose.Steering.TransformPoint(center));axes[i]=pose.Rolling.InverseTransformDirection(pose.Steering.TransformDirection(axis));initial[i]=pose.Rolling.localRotation;
            foreach(Transform part in pose.Steering)
            {
                var partRenderer=part.GetComponent<MeshRenderer>();
                if(partRenderer!=null&&partRenderer.sharedMaterial!=null&&partRenderer.sharedMaterial.name.Contains("mm_misc"))
                {calipers.Add(part);caliperRest.Add(part.localRotation);}
            }
        }
        Check(calipers.Count==4,"Original brake calipers not attached to steering pivots");
        NeonInputBindings.BeginValidationInput();NeonInputBindings.SetValidationKeys(KeyCode.W);yield return new WaitForSeconds(2.5f);
        NeonInputBindings.SetValidationKeys(KeyCode.W,KeyCode.D);float until=Time.time+2.5f,maxSteer=0,maxSpin=0,maxRunout=0,maxAxisError=0,maxCaliperSpin=0;
        while(Time.time<until)
        {
            yield return null;
            for(int i=0;i<4;i++)
            {
                var pose=poses[i];maxSteer=Mathf.Max(maxSteer,Mathf.Abs(pose.Collider.steerAngle));maxSpin=Mathf.Max(maxSpin,Quaternion.Angle(initial[i],pose.Rolling.localRotation));
                maxRunout=Mathf.Max(maxRunout,Vector3.Distance(pose.Rolling.TransformPoint(hubs[i]),pose.Steering.position));
                maxAxisError=Mathf.Max(maxAxisError,Vector3.Angle(pose.Rolling.TransformDirection(axes[i]),pose.Steering.TransformDirection(pose.SpinAxis)));
            }
            for(int i=0;i<calipers.Count;i++)maxCaliperSpin=Mathf.Max(maxCaliperSpin,Quaternion.Angle(calipers[i].localRotation,caliperRest[i]));
        }
        NeonInputBindings.EndValidationInput();Debug.Log($"M5 WHEEL MOTION speed={car.SpeedKmh:F1} steer={maxSteer:F2} spin={maxSpin:F2} runout={maxRunout:F5} axis={maxAxisError:F4} caliper={maxCaliperSpin:F4}");
        Check(maxSteer>1f&&maxSpin>5f,"Wheel steering or rotation did not respond");
        Check(maxRunout<.004f&&maxAxisError<.2f&&maxCaliperSpin<.05f,"Wheel or brake caliper wobbles during driving");
        Debug.Log("M5 WHEEL AUDIT PASS");NeonM5WheelPositionAudit.Finish(true);
    }
    static void Capture(Camera c,Transform t,string name,Vector3 eye,Vector3 look)
    {
        c.transform.position=t.TransformPoint(eye);c.transform.LookAt(t.TransformPoint(look));var rt=new RenderTexture(1280,720,24);c.targetTexture=rt;c.Render();RenderTexture.active=rt;
        var tex=new Texture2D(1280,720,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(Output,name),tex.EncodeToPNG());
        RenderTexture.active=null;c.targetTexture=null;Destroy(tex);Destroy(rt);
    }
}
#endif
