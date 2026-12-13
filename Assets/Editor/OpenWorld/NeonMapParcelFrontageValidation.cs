#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Independent output test against generated public MeshCollider triangles.
// XZ disjointness is stronger than a height-dependent no-collision claim.
public static class NeonMapParcelFrontageValidation
{
    const string ReportFolder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Parzellen-Details";
    [Serializable] public sealed class Failure{public string feature,source;public Vector2 at;}
    [Serializable] public sealed class Report
    {
        public string utc,planSha256,geometrySha256,mapSha256,buildingSha256,profileHash;
        public string terrainGeometrySha256,terrainPolicyId,terrainProducerSha256,urbanProducerPinsSha256;
        public bool actualGeometryPass,sourceInputsUnchanged,productionApproval=false,renderedWindowsReview=false,vehicleDriveCertified=false;
        public int roadChunks,asphaltFaces,sidewalkFaces,referenceFaces,tiles,surfaceMeshes,plants,surfaceFaces,projectedPairs,intersections,nonvacuousControlOverlaps;
        public long actualShrubSourceVertices;
        public double measuredSurfaceAreaM2;
        public List<Failure> failures=new List<Failure>();
        public string method="Every baked surface triangle is projected and polygon-clipped against actual native asphalt/sidewalk MeshCollider faces and the four existing circuit/reference physical quads. For plants, ALL actual near+middle source vertices establish a conservative oriented crown envelope; every placed envelope is checked against actual public faces. Bounds only select spatial candidates. Whole original source files and original building/map hashes remain pinned. Positive crossing controls ensure the road test is not vacuous. No claim of rendered appearance, vehicle accessibility or FPS.";
    }
    sealed class Face{public Vector2[] p;public Rect bounds;public string id;}
    static readonly Dictionary<Vector2Int,List<Face>> bins=new Dictionary<Vector2Int,List<Face>>();
    static Report report;
    public static void Run()
    {
        try{var r=Export();if(Application.isBatchMode)EditorApplication.Exit(r.actualGeometryPass?0:1);}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static Report Export()
    {
        string[] sourcePaths={"Assets/Resources/NeonMap/MasterPlan.txt","Assets/Resources/NeonMap/ExactRoadBindings.json","Assets/Resources/NeonMap/UrbanLayout.json","Assets/Resources/NeonForest/Bank.asset","Assets/OpenWorld/NeonDistrictOpenWorld.unity"};
        var before=new Dictionary<string,string>();foreach(var path in sourcePaths)before.Add(path,NeonMapParcelFrontageBuilder.FileHash(path));
        var bank=AssetDatabase.LoadAssetAtPath<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.CandidatePath);if(bank==null||bank.approvedForRuntime||bank.featureCount<=0||bank.plantCount<=0)throw new InvalidDataException("Nonempty unaccepted frontage/plant candidate required");
        var layout=NeonMapUrbanLayout.Shared;
        if(bank.geometrySha256!=NeonMapParcelFrontageBuilder.GeometryHash(bank)||bank.buildingSha256!=layout.BuildingSha256||bank.parcelGeometrySha256!=layout.GeometrySha256)throw new InvalidDataException("Candidate or source geometry hash changed before actual-face test");
        report=new Report{utc=DateTime.UtcNow.ToString("o"),planSha256=bank.planSha256,geometrySha256=bank.geometrySha256,mapSha256=bank.mapSha256,buildingSha256=bank.buildingSha256,profileHash=bank.profileHash};
        report.terrainGeometrySha256=bank.terrainGeometrySha256;report.terrainPolicyId=bank.terrainPolicyId;report.terrainProducerSha256=bank.terrainProducerSha256;report.urbanProducerPinsSha256=bank.urbanProducerPinsSha256;
        var measuredMeshes=new HashSet<Mesh>();
        bool completed=false;
        bool force=NeonExactRoadWorld.AuditForce;Scene scene=default;GameObject holder=null;bins.Clear();
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();
            scene=EditorSceneManager.NewPreviewScene();holder=new GameObject("TEMP actual native parcel-decoration proof");SceneManager.MoveGameObjectToScene(holder,scene);
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)if(NeonWorldBounds.StreamsChunk(x,z))
            {
                var chunk=new GameObject("actual native source "+x+","+z);chunk.transform.SetParent(holder.transform,false);
                try
                {
                    var work=NeonExactRoadWorld.Build(chunk.transform,x,z);try{while(work.MoveNext()){}}finally{(work as IDisposable)?.Dispose();}
                    foreach(var c in chunk.GetComponentsInChildren<MeshCollider>(true))
                    {
                        bool asphalt=c.name==NeonExactRoadWorld.AsphaltName,sidewalk=c.name==NeonExactRoadWorld.PavementName;
                        if((!asphalt&&!sidewalk)||!c.enabled||c.sharedMesh==null)continue;
                        NeonExactPoiPlayModeAudit.ReadWorldMesh(c.sharedMesh,c.transform,out var vertices,out var triangles);
                        for(int i=0;i+2<triangles.Length;i+=3)
                        {
                            var p=new[]{XZ(vertices[triangles[i]]),XZ(vertices[triangles[i+1]]),XZ(vertices[triangles[i+2]])};
                            if(Area(p)<.000001)continue;Add(p,c.name+" / "+x+","+z);if(asphalt)report.asphaltFaces++;else report.sidewalkFaces++;
                        }
                    }
                    report.roadChunks++;
                }
                finally{UnityEngine.Object.DestroyImmediate(chunk);}
            }
            foreach(var corridor in NeonMapRoadReferences.VisibleCorridors)
            {
                var p=corridor.WorldCorners;if(p==null||p.Length!=4)throw new InvalidDataException("Reference physical quad missing");
                Add(new[]{XZ(p[0]),XZ(p[1]),XZ(p[2])},corridor.Id);Add(new[]{XZ(p[0]),XZ(p[2]),XZ(p[3])},corridor.Id);report.referenceFaces+=2;
            }
            if(report.asphaltFaces==0||report.sidewalkFaces==0||report.referenceFaces==0)throw new InvalidDataException("Incomplete actual native/reference road witness");
            var testedControls=new HashSet<string>();
            foreach(var list in bins.Values)foreach(var face in list)if(testedControls.Count<3&&testedControls.Add(face.id))
            {
                Vector2 center=(face.p[0]+face.p[1]+face.p[2])/3;
                var cross=NeonMapParcelFrontageBuilder.Rectangle(center,new Vector2(.25f,.25f),0,0);
                if(IntersectionArea(cross,face.p)>.0000001)report.nonvacuousControlOverlaps++;
            }
            foreach(var tile in bank.tiles)
            {
                report.tiles++;
                foreach(var mesh in new[]{tile.paving,tile.soil,tile.edging,tile.paint})if(mesh!=null)
                {
                    report.surfaceMeshes++;var vertices=mesh.vertices;var triangles=mesh.triangles;
                    for(int i=0;i+2<triangles.Length;i+=3)
                    {
                        var p=new[]{XZ(vertices[triangles[i]]),XZ(vertices[triangles[i+1]]),XZ(vertices[triangles[i+2]])};report.surfaceFaces++;report.measuredSurfaceAreaM2+=Area(p);Check(p,mesh.name);
                    }
                }
                foreach(var matrix in tile.shrubs)
                {
                    report.plants++;
                    foreach(var part in bank.plantParts)foreach(var mesh in new[]{part.near,part.middle})
                    {
                        if(measuredMeshes.Add(mesh))report.actualShrubSourceVertices+=mesh.vertexCount;
                        Bounds b=NeonMapParcelFrontageBuilder.ActualBounds(mesh);
                        var corners=new[]{new Vector3(b.min.x,0,b.min.z),new Vector3(b.max.x,0,b.min.z),new Vector3(b.max.x,0,b.max.z),new Vector3(b.min.x,0,b.max.z)};
                        var p=NeonMapParcelFrontageBuilder.Rectangle(XZ(matrix.MultiplyPoint3x4(b.center)),new Vector2(b.size.x*matrix.lossyScale.x,b.size.z*matrix.lossyScale.z),matrix.rotation.eulerAngles.y,NeonMapParcelFrontageBank.MaximumWindOffset);Check(p,"actual "+mesh.name+" crown at "+matrix.GetColumn(3));
                    }
                }
            }
            completed=true;
        }
        finally
        {
            if(holder!=null)UnityEngine.Object.DestroyImmediate(holder);if(scene.IsValid())EditorSceneManager.ClosePreviewScene(scene);NeonExactRoadWorld.AuditForce=force;
            report.sourceInputsUnchanged=true;foreach(var path in sourcePaths)if(before[path]!=NeonMapParcelFrontageBuilder.FileHash(path)){report.sourceInputsUnchanged=false;report.failures.Add(new Failure{feature=path,source="original source changed during candidate review"});}
            report.actualGeometryPass=completed&&report.failures.Count==0&&report.sourceInputsUnchanged&&report.surfaceMeshes>0&&report.surfaceFaces>0&&report.plants==bank.plantCount&&report.nonvacuousControlOverlaps>=3;
            Directory.CreateDirectory(ReportFolder);File.WriteAllText(ReportFolder+"/Parzellen-Details-Ist-Mesh-Pruefung.json",JsonUtility.ToJson(report,true));bins.Clear();
        }
        if(!report.actualGeometryPass)throw new InvalidDataException("Parcel decoration actual native-face review failed: "+report.failures.Count+" conflicts / "+report.nonvacuousControlOverlaps+" positive controls");
        Debug.Log("PARCEL FRONTAGE ACTUAL MESH PASS surfaces="+report.surfaceFaces+" plants="+report.plants+" pairs="+report.projectedPairs);return report;
    }
    static Vector2 XZ(Vector3 v)=>new Vector2(v.x,v.z);
    static Rect BoundsOf(Vector2[] p){float x=p[0].x,z=p[0].y,r=x,t=z;foreach(var q in p){x=Mathf.Min(x,q.x);r=Mathf.Max(r,q.x);z=Mathf.Min(z,q.y);t=Mathf.Max(t,q.y);}return Rect.MinMaxRect(x,z,r,t);}
    static IEnumerable<Vector2Int> Cells(Rect b){for(int z=Mathf.FloorToInt(b.yMin/64);z<=Mathf.FloorToInt(b.yMax/64);z++)for(int x=Mathf.FloorToInt(b.xMin/64);x<=Mathf.FloorToInt(b.xMax/64);x++)yield return new Vector2Int(x,z);}
    static void Add(Vector2[] p,string id)
    {
        var f=new Face{p=p,id=id,bounds=BoundsOf(p)};
        foreach(var key in Cells(f.bounds)){if(!bins.TryGetValue(key,out var list))bins.Add(key,list=new List<Face>());list.Add(f);}
    }
    static void Check(Vector2[] p,string id)
    {
        var seen=new HashSet<Face>();var b=BoundsOf(p);
        foreach(var key in Cells(b))if(bins.TryGetValue(key,out var list))foreach(var f in list)
        {
            if(!seen.Add(f)||!b.Overlaps(f.bounds))continue;report.projectedPairs++;
            if(IntersectionArea(p,f.p)<=.00001)continue;report.intersections++;
            if(report.failures.Count<100)report.failures.Add(new Failure{feature=id,source=f.id,at=b.center});
        }
    }
    static double Cross(Vector2 a,Vector2 b,Vector2 c)=>(double)(b.x-a.x)*(c.y-a.y)-(double)(b.y-a.y)*(c.x-a.x);
    static double SignedArea(IReadOnlyList<Vector2> p){double a=0;for(int i=0;i<p.Count;i++){var q=p[i];var r=p[(i+1)%p.Count];a+=(double)q.x*r.y-(double)r.x*q.y;}return a*.5;}
    static double Area(IReadOnlyList<Vector2> p)=>Math.Abs(SignedArea(p));
    static double IntersectionArea(Vector2[] a,Vector2[] b)
    {
        var output=new List<Vector2>(a);double orient=SignedArea(b)>=0?1:-1;
        for(int edge=0;edge<b.Length&&output.Count>0;edge++)
        {
            var first=b[edge];var second=b[(edge+1)%b.Length];var input=output;output=new List<Vector2>();var previous=input[input.Count-1];double pv=Cross(first,second,previous)*orient;
            foreach(var current in input)
            {
                double cv=Cross(first,second,current)*orient;
                if((cv>=0)!=(pv>=0)){double t=pv/(pv-cv);output.Add(new Vector2((float)(previous.x+(current.x-previous.x)*t),(float)(previous.y+(current.y-previous.y)*t)));}
                if(cv>=0)output.Add(current);previous=current;pv=cv;
            }
        }
        return output.Count>=3?Area(output):0;
    }
}
#endif
