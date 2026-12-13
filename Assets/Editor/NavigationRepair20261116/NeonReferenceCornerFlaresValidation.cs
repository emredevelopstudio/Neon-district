#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Two actual corner mesh/map/C1 fixtures. Never whole-graph or vehicle acceptance.
public static class NeonReferenceCornerFlaresValidation
{
    const string Inputs="Tools/WorldReference20261116/ReferenceJunctionFlares/Native-Corner-Fixture-Inputs.json";
    [Serializable] sealed class Pin{public string path,sha256;}
    [Serializable] sealed class Case{public string id;public Vector3[] fromPoints,toPoints;public Vector2 joint;public int chunkX,chunkZ;}
    [Serializable] sealed class Input{public Case[] cases;}
    [Serializable] sealed class FlarePoint{public double x,z;}
    [Serializable] sealed class Flare{public string id;public FlarePoint[] asphaltXZ;public double areaSquareMetres;}
    [Serializable] sealed class Flares{public Flare[] corners;}
    [Serializable] sealed class Row
    {
        public string id,curveMethod,pngPath,pngSha256;public bool passed;
        public int chunkX,chunkZ,curvePoints,finalCentreWheelSamples,failedPhysicsSamples,failedMapSamples,gapWitnesses,foregroundPixels;
        public float curveRadius,laneContextRadius;public double requiredArea,nativeMeshFlareArea,sharedMapFlareArea,originalRibbonOverlapArea;
        public Vector3 firstGapWitness;public string scope="Exact rigid endpoint curve on actual production road mesh; native collider rays and actual shared map triangles. Diagnostic unlit native overhead, not gameplay beauty/FPS proof.";
    }
    [Serializable] sealed class Report
    {
        public string utc,unityVersion,error,mapBefore,mapAfter,linePointsBefore,linePointsAfter,sourcePinsDigest;
        public bool completed,passed,masterPlanUnchanged,allOriginalLinePointsUnchanged,allPinsUnchanged,actualVehicleDrive=false,wholeGraphAccepted=false,fpsMeasured=false;
        public string scope="Only2 existing Innenstadt corner flares, production CreateMeshData(4,5)/(5,5), original radius>=4.967m and centre/wheel-row guard, actual shared AppendMapTriangles. No whole-world/graph, obstruction, gameplay drive or FPS acceptance.";
        public int actualChunks,sharedMapTriangles,solverPhysicsQueries;public List<Pin> pins=new List<Pin>();public List<Row> cases=new List<Row>();
    }
    static string Hash(string path){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static string BytesHash(byte[] bytes){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    static void Need(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    static string LineDigest(){using(var stream=new MemoryStream()){using(var w=new BinaryWriter(stream,Encoding.UTF8,true))foreach(var l in NeonExactRoadLayout.Shared.Lines){w.Write(l.Id);foreach(var p in l.PointsXZ){w.Write(p.x);w.Write(p.y);}}return BytesHash(stream.ToArray());}}
    static double Cross(Vector2 a,Vector2 b,Vector2 c)=>((double)b.x-a.x)*(c.y-a.y)-((double)b.y-a.y)*(c.x-a.x);
    static bool Inside(Vector2 p,Vector2 a,Vector2 b,Vector2 c){double x=Cross(a,b,p),y=Cross(b,c,p),z=Cross(c,a,p);return x>=-1e-7&&y>=-1e-7&&z>=-1e-7||x<=1e-7&&y<=1e-7&&z<=1e-7;}
    static bool InMap(Vector2 p,List<Vector2> map){for(int i=0;i+2<map.Count;i+=3)if(Inside(p,map[i],map[i+1],map[i+2]))return true;return false;}
    static double PolygonArea(List<Vector2> p){double area=0;for(int i=1;i+1<p.Count;i++)area+=Cross(p[0],p[i],p[i+1]);return Math.Abs(area)*.5;}
    static double IntersectionArea(List<Vector2> polygon,Vector2[] clip)
    {
        float minX=Mathf.Min(clip[0].x,Mathf.Min(clip[1].x,clip[2].x)),maxX=Mathf.Max(clip[0].x,Mathf.Max(clip[1].x,clip[2].x));
        float minZ=Mathf.Min(clip[0].y,Mathf.Min(clip[1].y,clip[2].y)),maxZ=Mathf.Max(clip[0].y,Mathf.Max(clip[1].y,clip[2].y));
        bool left=true,right=true,below=true,above=true;foreach(var p in polygon){left&=p.x<minX;right&=p.x>maxX;below&=p.y<minZ;above&=p.y>maxZ;}if(left||right||below||above)return 0;
        if(Cross(clip[0],clip[1],clip[2])<0)Array.Reverse(clip);
        for(int i=0;i<3&&polygon.Count>0;i++)
        {
            var next=new List<Vector2>();Vector2 a=clip[i],b=clip[(i+1)%3],previous=polygon[polygon.Count-1];double before=Cross(a,b,previous);
            foreach(var current in polygon){double after=Cross(a,b,current);if((before>=0)!=(after>=0)){double t=before/(before-after);next.Add(new Vector2((float)(previous.x+(current.x-previous.x)*t),(float)(previous.y+(current.y-previous.y)*t)));}if(after>=0)next.Add(current);previous=current;before=after;}polygon=next;
        }
        return PolygonArea(polygon);
    }
    static Material Flat(Color color,List<UnityEngine.Object> cleanup){var shader=Shader.Find("Universal Render Pipeline/Unlit");Need(shader!=null,"URP unlit diagnostic shader required");var m=new Material(shader);m.SetColor("_BaseColor",color);cleanup.Add(m);return m;}
    static Mesh AddSurface(GameObject root,NeonExactRoadWorld.SurfaceData d,Vector3 origin,string name,Material material,bool collide,List<UnityEngine.Object> cleanup)
    {
        var mesh=new Mesh{name=name,indexFormat=IndexFormat.UInt32};mesh.vertices=d.Vertices;mesh.uv=d.UV;mesh.triangles=d.Triangles;mesh.RecalculateNormals();mesh.RecalculateBounds();cleanup.Add(mesh);
        var go=new GameObject(name);go.layer=30;go.transform.SetParent(root.transform,false);go.transform.position=origin;go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=material;if(collide)go.AddComponent<MeshCollider>().sharedMesh=mesh;return mesh;
    }
    public static void Run()
    {try{Validate();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    // Explicit non-exiting API for Root's combined preparation invocation.
    // Returns true only on complete two-corner fixture success; otherwise throws.
    public static bool Validate(string outputFolder=null)
    {
        var args=Environment.GetCommandLineArgs();int argument=Array.IndexOf(args,"-neon-corner-flares-output");string folder=outputFolder??(argument>=0&&argument+1<args.Length?args[argument+1]:"Tools/WorldReference20261116/ReferenceJunctionFlares/NativeFixture01");
        var r=new Report{utc=DateTime.UtcNow.ToString("o"),unityVersion=Application.unityVersion};GameObject root=null;var cleanup=new List<UnityEngine.Object>();bool force=NeonExactRoadWorld.AuditForce,freshOutput=false;
        try
        {
            Directory.CreateDirectory(folder);Need(!File.Exists(Path.Combine(folder,"Report.json")),"Fresh corner fixture output required");freshOutput=true;NeonMapEditorProjectGuard.Require();Need(!Application.isPlaying&&NeonReferenceWorldRevision.Enabled,"Existing reference Edit Mode required");
            var paths=new SortedSet<string>(StringComparer.Ordinal){Inputs,"Assets/Resources/NeonMap/MasterPlan.txt","Assets/Resources/NeonMap/ExactRoadBindings.json","Assets/Resources/NeonMap/ReferenceJunctionFlares.json","Assets/Resources/NeonReferenceWorld/Definition.json","Assets/Scripts/OpenWorld/NeonVehicleTurnGeometry.cs","Assets/Scripts/OpenWorld/NeonEuropeanRoadNetwork.ClosedSeams.cs","Assets/Editor/NavigationRepair20261116/NeonReferenceCornerFlaresValidation.cs"};
            foreach(var p in Directory.GetFiles("Assets/Scripts/OpenWorld","*.cs"))if(Path.GetFileName(p).StartsWith("NeonExactRoad",StringComparison.Ordinal)||Path.GetFileName(p).StartsWith("NeonMasterPlan",StringComparison.Ordinal))paths.Add(p.Replace('\\','/'));
            var pinText=new StringBuilder();foreach(var p in paths){var pin=new Pin{path=p,sha256=Hash(p)};r.pins.Add(pin);pinText.Append(p).Append('|').Append(pin.sha256).Append('\n');}r.sourcePinsDigest=BytesHash(Encoding.UTF8.GetBytes(pinText.ToString()));
            r.mapBefore=Hash("Assets/Resources/NeonMap/MasterPlan.txt");r.linePointsBefore=LineDigest();var input=JsonUtility.FromJson<Input>(File.ReadAllText(Inputs));var flares=JsonUtility.FromJson<Flares>(File.ReadAllText("Assets/Resources/NeonMap/ReferenceJunctionFlares.json"));Need(input.cases.Length==2&&flares.corners.Length==2,"Exactly2 reviewed fixtures/flares required");
            NeonExactRoadWorld.AuditForce=true;NeonExactRoadWorld.ResetCache();root=new GameObject("Actual canonical corner fixtures");var materials=new[]{Flat(new Color(.16f,.18f,.2f),cleanup),Flat(new Color(.42f,.43f,.45f),cleanup),Flat(new Color(.9f,.92f,.87f),cleanup),Flat(new Color(.05f,.95f,.85f),cleanup)};
            var data=new List<NeonExactRoadWorld.RoadMeshData>();var colliders=new List<MeshCollider>();
            foreach(var c in input.cases){var d=NeonExactRoadWorld.CreateMeshData(c.chunkX,c.chunkZ);data.Add(d);AddSurface(root,d.Asphalt,d.Origin,NeonExactRoadWorld.AsphaltName,materials[0],true,cleanup);AddSurface(root,d.Sidewalks,d.Origin,NeonExactRoadWorld.PavementName,materials[1],false,cleanup);AddSurface(root,d.Markings,d.Origin,NeonExactRoadWorld.MarkingsName,materials[2],false,cleanup);r.actualChunks++;}colliders.AddRange(root.GetComponentsInChildren<MeshCollider>());Physics.SyncTransforms();
            Debug.Log("CORNER FIXTURE actual2 production collider chunks built; shared canonical map follows");var map=new List<Vector2>();NeonExactRoadWorld.AppendMapTriangles(map);r.sharedMapTriangles=map.Count/3;
            bool Supported(Vector3 p){foreach(var collider in colliders)if(collider.Raycast(new Ray(p+Vector3.up*2,Vector3.down),out var hit,5)&&Mathf.Abs(hit.point.y-p.y)<.4f)return true;return false;}
            for(int ci=0;ci<2;ci++)
            {
                var c=input.cases[ci];Flare flare=null;foreach(var f in flares.corners)if(f.id==c.id)flare=f;Need(flare!=null,"Exact reviewed flare identity");var clip=new Vector2[3];for(int i=0;i<3;i++)clip[i]=new Vector2((float)flare.asphaltXZ[i].x,(float)flare.asphaltXZ[i].z);var row=new Row{id=c.id,chunkX=c.chunkX,chunkZ=c.chunkZ,requiredArea=flare.areaSquareMetres};r.cases.Add(row);
                var d=data[ci];for(int i=0;i<d.Asphalt.Triangles.Length;i+=3){var poly=new List<Vector2>();for(int k=0;k<3;k++){var v=d.Asphalt.Vertices[d.Asphalt.Triangles[i+k]]+d.Origin;poly.Add(new Vector2(v.x,v.z));}row.nativeMeshFlareArea+=IntersectionArea(poly,clip);}
                for(int i=0;i<map.Count;i+=3)row.sharedMapFlareArea+=IntersectionArea(new List<Vector2>{map[i],map[i+1],map[i+2]},clip);
                foreach(var piece in NeonExactRoadWorld.Pieces())for(int i=1;i<piece.Points.Length;i++){float half=piece.Width*.5f;var a=piece.Points[i-1];var b=piece.Points[i];var na=piece.Normals[i-1]*half;var nb=piece.Normals[i]*half;row.originalRibbonOverlapArea+=IntersectionArea(new List<Vector2>{a+na,b+nb,b-nb,a-na},clip);}
                Need(Math.Abs(row.nativeMeshFlareArea-row.requiredArea)<.0001&&Math.Abs(row.sharedMapFlareArea-row.requiredArea)<.0001&&row.originalRibbonOverlapArea<.0001,"Actual added flare areas must equal exact original gap5.28125m2");
                bool SolverSupport(Vector3 p){r.solverPhysicsQueries++;return Supported(p);}Need(NeonVehicleTurnGeometry.TryCreate(c.fromPoints,c.toPoints,9,9,SolverSupport,NeonExactRoadWorld.Height,out var curve),"Actual native corner curve must fit original support/radius guards");row.curvePoints=curve.Points.Length;row.curveMethod=curve.Method;row.curveRadius=NeonVehicleTurnGeometry.Radius(curve.Points);
                var context=new List<Vector3>{c.fromPoints[c.fromPoints.Length-2]-curve.Points[0],Vector3.zero};for(int i=1;i<curve.Points.Length;i++)context.Add(curve.Points[i]-curve.Points[0]);context.Add(c.toPoints[1]-curve.Points[0]);row.laneContextRadius=NeonVehicleTurnGeometry.Radius(context);Need(row.curveRadius>=NeonVehicleTurnGeometry.MinimumRadius&&row.laneContextRadius>=NeonVehicleTurnGeometry.MinimumRadius,"Unchanged full lane-context minimum radius");
                bool FinalSample(Vector3 p){row.finalCentreWheelSamples++;bool physics=Supported(p),mapped=InMap(new Vector2(p.x,p.z),map);if(!physics)row.failedPhysicsSamples++;if(!mapped)row.failedMapSamples++;if(Inside(new Vector2(p.x,p.z),clip[0],clip[1],clip[2])&&Math.Abs(p.x-c.joint.x)>.0001&&p.z>c.joint.y+.0001){if(row.gapWitnesses++==0)row.firstGapWitness=p;}return physics&&mapped;}
                Need(NeonVehicleTurnGeometry.Supported(curve.Points,FinalSample)&&row.gapWitnesses>0,"Final actual centre/wheel rows must have physical+shared-map support inside former gap");
                var line=new GameObject("Diagnostic actual radius/C1 route");line.layer=30;line.transform.SetParent(root.transform,false);var lr=line.AddComponent<LineRenderer>();lr.sharedMaterial=materials[3];lr.widthMultiplier=.15f;lr.positionCount=curve.Points.Length;var rendered=(Vector3[])curve.Points.Clone();for(int i=0;i<rendered.Length;i++)rendered[i].y+=.06f;lr.SetPositions(rendered);
                var cameraObject=new GameObject("Native overhead proof");cameraObject.transform.SetParent(root.transform,false);var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.cullingMask=1<<30;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.025f,.075f,.04f);camera.orthographic=true;camera.orthographicSize=17;camera.aspect=1;camera.nearClipPlane=.1f;camera.farClipPlane=120;camera.transform.position=new Vector3(c.joint.x,80,c.joint.y);camera.transform.rotation=Quaternion.Euler(90,0,0);cameraObject.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing=false;
                var target=new RenderTexture(1024,1024,24,RenderTextureFormat.ARGB32);target.Create();var previous=RenderTexture.active;var pixels=new Texture2D(1024,1024,TextureFormat.RGBA32,false);try{var request=new UniversalRenderPipeline.SingleCameraRequest{destination=target};Need(RenderPipeline.SupportsRenderRequest(camera,request),"Actual native URP render request supported");RenderPipeline.SubmitRenderRequest(camera,request);RenderTexture.active=target;pixels.ReadPixels(new Rect(0,0,1024,1024),0,0);pixels.Apply();var rgba=pixels.GetPixels32();var background=rgba[0];foreach(var color in rgba)if(Math.Abs(color.r-background.r)+Math.Abs(color.g-background.g)+Math.Abs(color.b-background.b)>25)row.foregroundPixels++;Need(row.foregroundPixels>1000,"Actual overhead framebuffer must show production meshes");row.pngPath=Path.GetFullPath(Path.Combine(folder,c.id+".png"));File.WriteAllBytes(row.pngPath,pixels.EncodeToPNG());row.pngSha256=Hash(row.pngPath);}finally{RenderTexture.active=previous;target.Release();UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(pixels);UnityEngine.Object.DestroyImmediate(cameraObject);}row.passed=true;
                Debug.Log("CORNER FIXTURE "+row.id+" PASS rays="+row.finalCentreWheelSamples+" gapWitnesses="+row.gapWitnesses+" area="+row.nativeMeshFlareArea+" radius="+row.laneContextRadius);
            }
            r.mapAfter=Hash("Assets/Resources/NeonMap/MasterPlan.txt");r.linePointsAfter=LineDigest();r.masterPlanUnchanged=r.mapBefore==r.mapAfter;r.allOriginalLinePointsUnchanged=r.linePointsBefore==r.linePointsAfter;r.allPinsUnchanged=true;foreach(var pin in r.pins)r.allPinsUnchanged&=Hash(pin.path)==pin.sha256;Need(r.masterPlanUnchanged&&r.allOriginalLinePointsUnchanged&&r.allPinsUnchanged,"Original map/centreline/source pins remain unchanged");r.completed=r.passed=true;
        }
        catch(Exception e){r.error=e.ToString();Debug.LogException(e);}
        finally{if(root!=null)UnityEngine.Object.DestroyImmediate(root);foreach(var item in cleanup)if(item!=null)UnityEngine.Object.DestroyImmediate(item);NeonExactRoadWorld.ResetCache();NeonExactRoadWorld.AuditForce=force;if(freshOutput){Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"Report.json"),JsonUtility.ToJson(r,true));}}
        Need(r.passed,r.error);return true;
    }
}
#endif
