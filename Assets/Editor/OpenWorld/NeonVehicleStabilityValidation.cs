#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using NeonDistrict.LivingCity;

// Native PhysX contact regression, deliberately NOT a gameplay input test.
// Uses the serialized production chassis/wheels and shared stock profiles.
// Initial velocities define reproducible impacts; no pose/velocity writes after release.
public static class NeonVehicleStabilityValidation
{
    const string Folder = "Projektmaterial/Fahrstabilitaet-20261104";
    [Serializable] public class Result
    {
        public string vehicle, scenario;
        public float speedKmh, maxRise, maxTilt, maxPitchRate, maxRollRate, maxUpSpeed, finalTilt, finalSpeed;
        public int vehicleWheelHits, airborneSteps, invertedSteps;
        public Vector3 inertia;
    }
    [Serializable] class Report { public bool revised; public List<Result> results = new List<Result>(); }
    static PrototypeCarController template;
    static bool revised;
    public static void Run()
    {
        SimulationMode previousSimulation = Physics.simulationMode;
        revised = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-stability-revised") >= 0;
        Directory.CreateDirectory(Folder);
        try
        {
            EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
            template = UnityEngine.Object.FindFirstObjectByType<PrototypeCarController>();
            if (template == null) throw new Exception("Production controller missing");
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects()) root.SetActive(false);
            Physics.simulationMode = SimulationMode.Script;
            bool comparison=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-stability-comparison")>=0;
            foreach (bool variant in comparison ? new[]{false,true} : new[]{revised})
            {
            revised=variant;
            var report = new Report { revised = revised };
            foreach (string id in new[] {"bmw", "bmw_m4_f82", "bmw_m4_g82", "c63_coupe", "bugatti_chiron", "lamborghini_svj", "porsche_911_turbo_s"})
            foreach (string scenario in new[] {"head_on", "offset", "side", "crest", "banked_crest", "sharp_crest", "landing"})
                report.results.Add(Trial(id, scenario));
            File.WriteAllText(Folder + (revised ? "/after.json" : "/before.json"), JsonUtility.ToJson(report, true));
            if (revised) foreach (var r in report.results)
            {
                if (r.invertedSteps != 0 || r.vehicleWheelHits != 0 || r.finalTilt > 20f ||
                    (!r.scenario.Contains("crest") && r.scenario != "landing" && r.maxRise > 1.1f))
                    throw new Exception("Contact acceptance failed: " + r.vehicle + " " + r.scenario);
            }
            Debug.Log("STABILITY CONTACT " + (revised ? "MATRIX PASS" : "BASELINE RECORDED") + " cases=" + report.results.Count);
            }
            Physics.simulationMode = previousSimulation;
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Physics.simulationMode = previousSimulation; Debug.LogException(e); EditorApplication.Exit(1); }
    }
    static Result Trial(string id, string scenario)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        var physics = scene.GetPhysicsScene();
        Mesh mesh = null;
        try
        {
            bool crest = scenario.Contains("crest");
            var ground = new GameObject("Regression road"); SceneManager.MoveGameObjectToScene(ground, scene);
            if (crest)
            {
                mesh = Road(scenario == "banked_crest", scenario == "sharp_crest"); ground.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
            else { var box = ground.AddComponent<BoxCollider>(); box.size = new Vector3(400, 1, 900); box.center = new Vector3(0,-.5f,200); }
            var body = Player(scene, id);
            var wheels = body.GetComponentsInChildren<WheelCollider>();
            Rigidbody other = null;
            if (scenario == "head_on" || scenario == "offset" || scenario == "side")
            {
                var go = new GameObject("Actual traffic motor"); SceneManager.MoveGameObjectToScene(go, scene);
                var motor = go.AddComponent<CityNpcMotor>(); motor.Initialize(CityVehicleConfiguration.For(scenario == "side" ? 2 : 0));
                other = motor.Body;
                other.position = new Vector3(scenario == "offset" ? 1.25f : 0f, 1, 18);
                other.rotation = Quaternion.Euler(0, scenario == "side" ? 90 : 180, 0);
            }
            Configure(body); if (other != null) Configure(other);
            Physics.SyncTransforms();
            for (int n=0;n<250;n++) { Step(body); if(other!=null)Step(other); physics.Simulate(.01f); }
            float startY = body.position.y;
            if (scenario == "landing") { body.position += Vector3.up * 1.5f; body.rotation = Quaternion.Euler(-8,0,12); }
            float speed = crest ? 200 : scenario == "landing" ? 100 : 100;
            body.linearVelocity = Vector3.forward * (speed/3.6f);
            if (scenario == "head_on") other.linearVelocity = Vector3.back * (40f/3.6f);
            var r = new Result { vehicle=id,scenario=scenario,speedKmh=speed,inertia=body.inertiaTensor };
            for (int n=0;n<700;n++)
            {
                Step(body); if(other!=null)Step(other); physics.Simulate(.01f);
                var omega = Quaternion.Inverse(body.rotation) * body.angularVelocity;
                float tilt = Vector3.Angle(body.rotation * Vector3.up, Vector3.up);
                r.maxRise = Mathf.Max(r.maxRise, body.position.y-startY);
                r.maxTilt = Mathf.Max(r.maxTilt, tilt); if(tilt>90)r.invertedSteps++;
                r.maxPitchRate = Mathf.Max(r.maxPitchRate,Mathf.Abs(omega.x)*Mathf.Rad2Deg);
                r.maxRollRate = Mathf.Max(r.maxRollRate,Mathf.Abs(omega.z)*Mathf.Rad2Deg);
                r.maxUpSpeed = Mathf.Max(r.maxUpSpeed,body.linearVelocity.y);
                int contacts=0; foreach(var w in wheels)if(w.GetGroundHit(out var hit))
                { contacts++; if(hit.collider.attachedRigidbody!=null && hit.collider.attachedRigidbody!=body)r.vehicleWheelHits++; }
                if(contacts==0)r.airborneSteps++;
            }
            r.finalTilt=Vector3.Angle(body.rotation*Vector3.up,Vector3.up);r.finalSpeed=body.linearVelocity.magnitude*3.6f;
            Debug.Log($"STABILITY {id} {scenario}: rise={r.maxRise:F2} tilt={r.maxTilt:F1} inverted={r.invertedSteps} vehicleWheelHits={r.vehicleWheelHits}");
            return r;
        }
        finally { EditorSceneManager.CloseScene(scene,true); if(mesh!=null)UnityEngine.Object.DestroyImmediate(mesh); }
    }
    static Rigidbody Player(Scene scene,string id)
    {
        var go = new GameObject("Production physics " + id); SceneManager.MoveGameObjectToScene(go,scene);
        var source = template.GetComponent<Rigidbody>(); var body=go.AddComponent<Rigidbody>(); EditorUtility.CopySerialized(source,body);
        var box=go.AddComponent<BoxCollider>();EditorUtility.CopySerialized(template.GetComponent<BoxCollider>(),box);
        var p=PrototypeCarController.ProfileForVehicle(id);
        body.mass=NeonVehiclePerformance.Evaluate(NeonVehiclePerformance.StockBuild(id)).MassKg;
        body.centerOfMass=template.centerOfMass+Vector3.forward*(p.axleCenterZ+p.centerZ);
        foreach(var wheel in template.wheels)
        {
            var wgo=new GameObject("Production wheel");wgo.transform.SetParent(go.transform,false);
            var pos=template.transform.InverseTransformPoint(wheel.collider.transform.position);
            pos.x=Mathf.Sign(pos.x)*(wheel.steering?p.frontTrack:p.rearTrack)*.5f;
            pos.z=p.axleCenterZ+(wheel.steering?1:-1)*p.wheelbase*.5f;wgo.transform.localPosition=pos;
            var w=wgo.AddComponent<WheelCollider>();EditorUtility.CopySerialized(wheel.collider,w);
            w.radius=p.wheelRadius;w.forceAppPointDistance=.08f;
            var spring=w.suspensionSpring;float scale=wheel.steering?p.frontSpring:p.rearSpring;
            spring.spring*=scale;spring.damper*=Mathf.Sqrt(scale*body.mass/1350);w.suspensionSpring=spring;
            w.motorTorque=w.brakeTorque=w.steerAngle=0;w.ConfigureVehicleSubsteps(5,12,6);
        }
        body.position=new Vector3(0,1,0);return body;
    }
    static void Configure(Rigidbody body)
    {
        if (revised) { NeonVehicleContactStability.Attach(body); return; }
        // Frozen pre-change configuration for repeatable before/after comparisons.
        // NPC.Initialize now attaches the shared component too.
        var component=body.GetComponent<NeonVehicleContactStability>();
        if(component!=null)UnityEngine.Object.DestroyImmediate(component);
        body.solverIterations=Physics.defaultSolverIterations;
        body.solverVelocityIterations=Physics.defaultSolverVelocityIterations;
        body.maxDepenetrationVelocity=Physics.defaultMaxDepenetrationVelocity;
        foreach(var c in body.GetComponentsInChildren<Collider>())
        {
            if(c is WheelCollider) c.excludeLayers &= ~(1 << LayerMask.NameToLayer(NeonVehicleContactStability.BodyLayerName));
            else {c.gameObject.layer=0;c.sharedMaterial=null;}
        }
    }
    static void Step(Rigidbody body)
    {
        if(!revised)return;
        body.GetComponent<NeonVehicleContactStability>().Step(.01f);
    }
    static Mesh Road(bool bank,bool sharp)
    {
        var verts=new List<Vector3>();var indices=new List<int>();
        for(int z=-50;z<=500;z++)
        {
            float t=Mathf.Clamp01((z-15)/(sharp?45f:90f));float y=6*(1-Mathf.Cos(t*2*Mathf.PI))*.5f;
            float cross=bank ? Mathf.Sin(t*Mathf.PI)*.06f : 0;
            verts.Add(new Vector3(-30,y-30*cross,z));verts.Add(new Vector3(30,y+30*cross,z));
            if(z==-50)continue;int i=verts.Count-4;
            indices.AddRange(new[]{i,i+2,i+1,i+1,i+2,i+3});
        }
        var mesh=new Mesh();mesh.SetVertices(verts);mesh.SetTriangles(indices,0);mesh.RecalculateNormals();return mesh;
    }
}
#endif
