#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
public static class NeonAutobahnMainIntegration
{
    const string Folder="Projektmaterial/Autobahn20-Hauptintegration";
    static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException("Autobahn main: "+message);}
    public static void BuildWindows()
    {
        Run();NeonOpenWorldEditor.BuildWindows();
        Debug.Log("AUTOBAHN20 MAIN WINDOWS BUILD PASS: regular product identity; Builds/OpenWorldWindows");
    }
    public static void Diagnose()
    {
        var n=NeonEuropeanRoadNetwork.Shared;
        foreach(var lane in n.Lanes)if(lane.Road.SourceId.StartsWith("autobahn20:terminal:")&&lane.Road.SourceId.EndsWith(":entry"))
        {
            Debug.Log("TERMINAL "+lane.Id+" node="+lane.End+" tangent="+NeonEuropeanRoadNetwork.Tangent(lane.Points,true));
            foreach(var to in n.Lanes)if(to.Start==lane.End)Debug.Log("NEXT "+to.Id+" index="+to.Index+" tangent="+NeonEuropeanRoadNetwork.Tangent(to.Points,false)+" dot="+Vector3.Dot(NeonEuropeanRoadNetwork.Tangent(lane.Points,true),NeonEuropeanRoadNetwork.Tangent(to.Points,false)));
        }
        var gps=new NeonGpsRoute();
        foreach(int side in new[]{-1,1})foreach(int index in new[]{0,1})
        {
            var point=NeonPhase5A3Highway.LanePoint(0,side,index);
            Debug.Log("GPS DIAG side="+side+" lane="+index+" result="+gps.Calculate(new Vector3(3.5f,.025f,80),new Vector2(point.x,point.z),NeonGpsRoute.TargetLevel.Upper)+" ambiguous="+gps.DestinationAmbiguous+" distance="+gps.Distance);
        }
    }
    public static void BuildAfterDriverUpdate()
    {
        UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
        var owner=new GameObject("Temporary acceptance route survey");
        try
        {
            var driver=owner.AddComponent<NeonAutobahn20DriveTest>();var type=typeof(NeonAutobahn20DriveTest);const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            type.GetField("mainSafe",flags).SetValue(driver,true);type.GetMethod("BuildCases",flags).Invoke(driver,null);
            var cases=(System.Collections.IList)type.GetField("cases",flags).GetValue(driver);var test=cases[1];
            var path=(System.Collections.Generic.List<Vector3>)test.GetType().GetField("Path").GetValue(test);float nearest=float.PositiveInfinity;
            foreach(var point in path)nearest=Mathf.Min(nearest,Vector2.Distance(new Vector2(point.x,point.z),new Vector2(0,100)));
            Require(nearest>150f,"road acceptance path still uses occupied pilot junction: "+nearest);
            Directory.CreateDirectory(Folder);var csv=new System.Text.StringBuilder("x,y,z\n");foreach(var point in path)csv.AppendLine(point.x.ToString(System.Globalization.CultureInfo.InvariantCulture)+","+point.y.ToString(System.Globalization.CultureInfo.InvariantCulture)+","+point.z.ToString(System.Globalization.CultureInfo.InvariantCulture));
            File.WriteAllText(Folder+"/Werkstatt-Pruefroute.csv",csv.ToString());
            CheckDriverSurface(path);
            Debug.Log("AUTOBAHN20 MAIN DRIVER ROUTE PASS: explicit eastern approach; pilot junction minimum distance="+nearest+"; real traffic retained");
        }
        finally{UnityEngine.Object.DestroyImmediate(owner);}
        NeonOpenWorldEditor.BuildWindows();
    }
    static void CheckDriverSurface(System.Collections.Generic.List<Vector3> path)
    {
        var root=new GameObject("Temporary actual GPS road survey");var material=new Material(Shader.Find("Universal Render Pipeline/Lit"));int samples=0,missing=0;
        try
        {
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)NeonOpenWorldRoads.BuildChunk(root.transform,x,z,material,material);
            NeonPhase5ARoadMeshes.Build(NeonPhase5AIntegration.PilotNetwork,root.transform,material,material,material,true);
            NeonPhase5A3ResidentialRoads.BuildChunk(root.transform,3,6,material,material,material);
            var original=GameObject.CreatePrimitive(PrimitiveType.Cube);original.transform.SetParent(root.transform,false);original.transform.position=new Vector3(0,NeonOpenWorldRoads.RoadHeight-.05f,5);original.transform.localScale=new Vector3(16,.1f,130);
            var workshopObject=new GameObject("Existing workshop survey source");workshopObject.transform.SetParent(root.transform,false);var workshop=workshopObject.AddComponent<NeonTuningWorkshop>();typeof(NeonTuningWorkshop).GetMethod("Build",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(workshop,null);
            Physics.SyncTransforms();foreach(var box in workshop.GetComponentsInChildren<BoxCollider>())if(box.name=="Driveway apron")NeonAutobahnPublicConnection.Ensure(root.transform,box,material);
            for(int i=1;i<path.Count;i++)
            {
                Vector3 a=path[i-1],b=path[i];int count=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(a,b)));Vector3 right=NeonEuropeanRoadNetwork.Right(b-a);
                for(int j=0;j<=count;j++)foreach(float side in new[]{-.75f,0f,.75f})
                {
                    Vector3 point=Vector3.Lerp(a,b,j/(float)count)+right*side;bool support=false;samples++;
                    foreach(var hit in Physics.RaycastAll(point+Vector3.up*.2f,Vector3.down,.5f))if(!hit.collider.isTrigger&&hit.collider.attachedRigidbody==null&&hit.normal.y>.95f&&Mathf.Abs(hit.point.y-point.y)<.045f){support=true;break;}
                    if(!support){if(missing<20)Debug.LogError("ACTUAL MAIN GPS SURFACE GAP "+point);missing++;}
                }
            }
            Require(missing==0,"actual driver route has "+missing+" unsupported track samples");
            File.WriteAllText(Folder+"/Pruefroute-Fahrbahn.txt","PASS: actual main GPS route and measured workshop access; "+samples+" centre/wheel-track height probes at <=1 m intervals; no unsupported samples.\n");
            Debug.Log("AUTOBAHN20 MAIN ACTUAL GPS SURFACE PASS samples="+samples);
        }
        finally{UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(material);}
    }
    public static void Run()
    {
        Directory.CreateDirectory(Folder);RefreshRing();
        NeonAutobahn20Validation.Run();
        PublicConnection();SharedGps();
        NeonEuropeanIntegrationValidation.RunExistingMapChecks();
        NeonEuropeanTrafficValidation.Run();
        File.WriteAllText(Folder+"/Editor-Pruefung.txt","PASS: physical motorway/ramp sampling, duplicate reload guard, public workshop metre, shared directed lane/GPS routing and existing traffic/map regression. Runtime driving reported separately.\n");
        Debug.Log("AUTOBAHN20 MAIN INTEGRATION PASS");
    }
    static void SharedGps()
    {
        var gps=new NeonGpsRoute();
        Vector3 motorway=NeonPhase5A3Highway.LanePoint(3200,-1,1);
        foreach(Vector3 start in new[]{new Vector3(-8.3f,.83f,2),NeonTuningWorkshop.BayCenter+Vector3.up*.8f})
        {Require(gps.Calculate(start,new Vector2(motorway.x,motorway.z),NeonGpsRoute.TargetLevel.Upper),"outbound shared GPS "+start);Debug.Log("AUTOBAHN20 MAIN GPS PASS outbound "+start+" metres="+gps.Distance);}
        Require(gps.Calculate(motorway+Vector3.up*.8f,new Vector2(3996.5f,-4650),NeonGpsRoute.TargetLevel.Ground),"east terminal to race region");
        Require(gps.Distance>7000,"race region must use public roads");
        var west=NeonPhase5A3Highway.LanePoint(-1000,1,1);
        Require(gps.Calculate(west+Vector3.up*.8f,new Vector2(-3.5f,2),NeonGpsRoute.TargetLevel.Ground),"west motorway return to city");
        Require(gps.Calculate(NeonPhase5A3Highway.LanePoint(1000,-1,0)+Vector3.up*.8f,new Vector2(1000,2000),NeonGpsRoute.TargetLevel.Ground)&&gps.Distance>800,"no vertical bridge shortcut");
        var pit=NeonRingCircuit.PitPoint(120);
        Require(gps.Calculate(motorway+Vector3.up*.8f,new Vector2(pit.x,pit.z),NeonGpsRoute.TargetLevel.Upper),"motorway to existing Neon Ring pit");
        int samples=0;var network=NeonEuropeanRoadNetwork.Shared;
        foreach(var lane in network.Lanes)if(lane.Road.Kind==NeonEuropeanRoadNetwork.RoadKind.Motorway)
        {
            int side=lane.Road.SourceId.EndsWith("east",StringComparison.Ordinal)?-1:1;
            // Provider index zero is the inner lane, one the outer lane.
            Require(Mathf.Abs(lane.Road.LaneWidth-3.75f)<.001f,"motorway lane width");
            foreach(var point in lane.Points){var actual=NeonPhase5A3Highway.LanePoint(point.x,side,lane.Index);Require(Vector3.Distance(point,actual)<.12f,"shared lane not on actual marking "+point+" expected "+actual);samples++;}
        }
        Debug.Log("AUTOBAHN20 MAIN SHARED GPS PASS: Villa/workshop to motorway, both directions, ground exit, retained Ring pit, bridge separation; actual lane samples="+samples);
    }
    static void PublicConnection()
    {
        var root=new GameObject("Temporary public connector validation");var material=new Material(Shader.Find("Universal Render Pipeline/Lit"));
        try
        {
            var road=new GameObject("Roads 4,4");road.transform.SetParent(root.transform,false);
            var slab=GameObject.CreatePrimitive(PrimitiveType.Cube);slab.transform.SetParent(root.transform,false);slab.transform.position=new Vector3(0,NeonOpenWorldRoads.RoadHeight-.1f,-75);slab.transform.localScale=new Vector3(14,.2f,20);
            var apron=GameObject.CreatePrimitive(PrimitiveType.Cube);apron.name="Driveway apron";apron.transform.SetParent(root.transform,false);apron.transform.position=new Vector3(-11.5f,-.01f,-75);apron.transform.localScale=new Vector3(7,.2f,9);
            Physics.SyncTransforms();var box=apron.GetComponent<BoxCollider>();var before=box.bounds;
            Require(NeonAutobahnPublicConnection.Ensure(road.transform,box,material),"public connector not created");
            Require(NeonAutobahnPublicConnection.Ensure(road.transform,box,material),"public connector not idempotent");
            Require(road.transform.childCount==1&&box.bounds==before,"private apron changed or duplicate connector");
            for(int i=1;i<20;i++)
            {
                float t=i/20f;var point=new Vector3(Mathf.Lerp(-8,-7,t),Mathf.Lerp(.09f,NeonOpenWorldRoads.RoadHeight,t),-75);
                Require(Physics.Raycast(point+Vector3.up*.2f,Vector3.down,out var hit,.3f)&&Mathf.Abs(hit.point.y-point.y)<.003f,"public slope support");
            }
        }
        finally{UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(material);}
        Debug.Log("AUTOBAHN20 MAIN PUBLIC CONNECTION PASS: measured one metre, 19 height probes, no private changes or duplicates");
    }
    [Serializable] sealed class Manifest{public int version;public string sourceHash;public string[] meshHashes;}
    static void RefreshRing()
    {
        const string path="Assets/Resources/NeonRingTerrain/Manifest.json";
        if(!File.Exists(path))return;
        string raw=File.ReadAllText(path);var data=JsonUtility.FromJson<Manifest>(raw);string current=NeonRingTerrainCache.ComputeSourceHash();
        if(data.sourceHash!=current)
        {
            var type=typeof(NeonRingTerrainBake);var generate=type.GetMethod("Generate",BindingFlags.Static|BindingFlags.NonPublic);var hash=type.GetMethod("MeshHash",BindingFlags.Static|BindingFlags.NonPublic);
            Require(data.meshHashes!=null&&data.meshHashes.Length==3,"Ring manifest shape");
            for(int z=0;z<3;z++)
            {
                var old=AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/NeonRingTerrain/Chunk9_"+z+".asset");var generated=(Mesh)generate.Invoke(null,new object[]{z});
                try{Require(old!=null&&(string)hash.Invoke(null,new object[]{old})==data.meshHashes[z],"existing Ring mesh differs "+z);Require((string)hash.Invoke(null,new object[]{generated})==data.meshHashes[z],"new road changes Ring terrain "+z);}
                finally{UnityEngine.Object.DestroyImmediate(generated);}
            }
            if(!File.Exists(Folder+"/Ring-Manifest-vorher.json"))File.WriteAllText(Folder+"/Ring-Manifest-vorher.json",raw);
            File.WriteAllText(path,raw.Replace(data.sourceHash,current));AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("AUTOBAHN20 MAIN RING TERRAIN PRESERVED: three bit-identical meshes; source hash refreshed only");
        }
        typeof(NeonRingTerrainBake).GetMethod("ValidateCore",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
    }
}
#endif
