#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

public static class NeonExactRoadEdgeSupportValidation
{
    [Serializable] public sealed class Chunk
    {public int x,z,sideTriangles,colliderRays,topSupportRays,mathematicalRays,occludedFaces;public bool topBitIdentical;public NeonExactRoadWorld.EdgeSupportReport edges;}
    [Serializable] public sealed class Report
    {public bool passed,isProductionReady,sourceXZChanged;public int nativeLines,actualPrivateColliders,triangles,rays,topSupportRays,mathematicalRays,occludedFaces;public List<Chunk> chunks=new List<Chunk>();public List<string> errors=new List<string>();public List<BoundaryEvidence> boundaryEvidence=new List<BoundaryEvidence>();public List<LateralEvidence> lateralEvidence=new List<LateralEvidence>();}
    public static void Run()
    {
        bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;
        try{NeonExactRoadWorld.AuditForce=true;NeonExactPoiLayout.AuditForce=true;Validate();if(Application.isBatchMode)EditorApplication.Exit(0);}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
        finally{NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;}
    }
    public static void Validate()
    {
        if(!NeonMapRebuildMode.Enabled)throw new InvalidOperationException("Fresh map review mode required");
        var root=new GameObject("Exact road edge support review");var report=new Report{nativeLines=NeonExactRoadLayout.Shared.NativeLineCount};
        try
        {
            // Build the actual current four POI ribbons and five destination
            // builders. These meshes, rather than broad reservations, are the
            // supplied same-level union neighbours for open driveway mouths.
            NeonExactPrivateAccess.Build(root.transform);
            const BindingFlags hidden=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
            var type=typeof(NeonExactPrivateAccess).Assembly.GetType("NeonDestinations",true);var build=type.GetMethod("BuildChunk",hidden);var done=new HashSet<Vector2Int>();
            foreach(var site in (IEnumerable)type.GetField("All",hidden).GetValue(null))
            {var cell=(Vector2Int)site.GetType().GetProperty("Cell",hidden).GetValue(site);if(done.Add(cell))build.Invoke(null,new object[]{root.transform,cell.x,cell.y});}
            var neighbours=new List<Collider>();
            foreach(var collider in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude,FindObjectsSortMode.None))
                if(NeonExactRoadWorld.IsEdgeSupportPrivateSurface(collider))neighbours.Add(collider);
            report.actualPrivateColliders=neighbours.Count;Require(neighbours.Count>=14,"Four real POI ribbons and five real destination entrance/forecourt pairs are present");
            var cells=new HashSet<Vector2Int>();foreach(var segment in NeonExactRoadLayout.Shared.Segments)
                for(int z=Coord(segment.Bounds.yMin);z<=Coord(segment.Bounds.yMax);z++)for(int x=Coord(segment.Bounds.xMin);x<=Coord(segment.Bounds.xMax);x++)cells.Add(new Vector2Int(x,z));
            var ordered=new List<Vector2Int>(cells);ordered.Sort((a,b)=>{int z=a.y.CompareTo(b.y);return z!=0?z:a.x.CompareTo(b.x);});
            foreach(var cell in ordered)
            {
                string before=TopHash(NeonExactRoadWorld.CreateMeshData(cell.x,cell.y));var data=NeonExactRoadWorld.CreateEdgeSupportData(cell.x,cell.y,neighbours);string after=TopHash(NeonExactRoadWorld.CreateMeshData(cell.x,cell.y));
                var row=new Chunk{x=cell.x,z=cell.y,topBitIdentical=before==after,sideTriangles=data.Surface.Triangles.Length/3,edges=data.Report};report.chunks.Add(row);Require(row.topBitIdentical,"Support producer changed existing top geometry in "+cell);
                if(data.Surface.Triangles.Length==0)continue;
                var mesh=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};var owner=new GameObject("Actual edge support collision "+cell);owner.transform.SetParent(root.transform,false);owner.transform.position=data.Origin;
                try
                {
                    mesh.vertices=data.Surface.Vertices;mesh.triangles=data.Surface.Triangles;var collider=owner.AddComponent<MeshCollider>();collider.sharedMesh=mesh;
                    var reference=new SideReference(data.Surface);var tops=NeonExactRoadWorld.CreateMeshData(cell.x,cell.y);var topMeshes=new[]{MakeTopReference(tops,false),MakeTopReference(tops,true)};var topReferences=new[]{new SideReference(new NeonExactRoadWorld.SurfaceData{Vertices=topMeshes[0].vertices,Triangles=topMeshes[0].triangles}),new SideReference(new NeonExactRoadWorld.SurfaceData{Vertices=topMeshes[1].vertices,Triangles=topMeshes[1].triangles})};var topOwners=new GameObject[2];var topColliders=new MeshCollider[2];
                    for(int layer=0;layer<2;layer++){topOwners[layer]=new GameObject("Original top support reference "+layer);topOwners[layer].transform.SetParent(owner.transform,false);if(topMeshes[layer].vertexCount>0){topColliders[layer]=topOwners[layer].AddComponent<MeshCollider>();topColliders[layer].sharedMesh=topMeshes[layer];}}
                    Physics.SyncTransforms();
                    try
                    {
                    int step=Math.Max(3,data.Surface.Triangles.Length/96/3*3);
                    for(int i=0;i+2<data.Surface.Triangles.Length;i+=3)
                    {
                        var a=data.Surface.Vertices[data.Surface.Triangles[i]];var b=data.Surface.Vertices[data.Surface.Triangles[i+1]];var c=data.Surface.Vertices[data.Surface.Triangles[i+2]];var n=Vector3.Cross(b-a,c-a);
                        Require(n.y==0,"A side support must not add or widen a horizontal driving surface");if(n.sqrMagnitude<1e-12f)continue;
                        var p=(a+b+c)/3+data.Origin;float expectedTop=ExpectedSupportTop(a+data.Origin,b+data.Origin,c+data.Origin,p,out bool raised);var topCollider=topColliders[raised?1:0];RaycastHit topHit=default;
                        bool topFound=topCollider!=null&&topCollider.Raycast(new Ray(new Vector3(p.x,expectedTop+2,p.z),Vector3.down),out topHit,4);
                        if(!topFound||Mathf.Abs(topHit.point.y-expectedTop)>=.012f)
                        {
                            var evidence=new BoundaryEvidence{x=cell.x,z=cell.y,sideFace=i/3,sidePoint=p,bound=WorldRepresentationBound(p,data.Origin)};report.boundaryEvidence.Add(evidence);
                            bool attached=topReferences[raised?1:0].NearestXZ(p-data.Origin,out double attachment,out int topFace,out var nearest,out var center,out var vertex);
                            evidence.distance=(float)attachment;evidence.topFace=topFace;evidence.topPoint=nearest+data.Origin;
                            if(attached&&attachment<=evidence.bound&&Mathf.Abs(evidence.topPoint.y-expectedTop)<.012f&&topCollider!=null)
                                evidence.physicsVerified=VerifyTopInterior(topCollider,data.Origin,center,vertex,out evidence.physicsProbe);
                            if(!evidence.physicsVerified)report.errors.Add("Unresolved top attachment "+cell+" source="+(i/3)+" expected="+expectedTop+" attached="+attached+" xzDistance="+attachment+" floatBound="+evidence.bound+" topFace="+topFace+" interiorPhysics="+evidence.physicsVerified+" p="+p.ToString("F9"));
                        }
                        row.topSupportRays++;
                        var normal=n/Mathf.Sqrt(n.sqrMagnitude);var ray=new Ray(p+normal*.5f,-normal);row.mathematicalRays++;
                        bool adapted=false;LateralEvidence lateral=null;
                        if(!reference.First(ray.origin-data.Origin,ray.direction,.6,out double expectedDistance,out int expectedFace))
                        {
                            adapted=true;bool represented=false;var axis=Mathf.Abs(normal.x)>=Mathf.Abs(normal.z)?new Vector3(Mathf.Sign(normal.x),0,0):new Vector3(0,0,Mathf.Sign(normal.z));var corners=new[]{a,b,c};
                            lateral=new LateralEvidence{x=cell.x,z=cell.y,sideFace=i/3,originalPoint=p,bound=WorldRepresentationBound(p,data.Origin)};report.lateralEvidence.Add(lateral);
                            for(int corner=0;corner<3;corner++)
                            {
                                var first=corners[corner];var second=corners[(corner+1)%3];
                                if(first.x!=second.x||first.z!=second.z)continue;
                                // The midpoint of the triangle's literal
                                // vertical edge is on the original face. Its
                                // XZ is exactly representable; a .5 axis offset
                                // does not introduce a diagonal float drift.
                                var target=(first+second)*.5f+data.Origin;float shift=new Vector2(target.x-p.x,target.z-p.z).magnitude;
                                if(shift>lateral.bound)continue;
                                var candidate=new Ray(target+axis*.5f,-axis);
                                if(reference.First(candidate.origin-data.Origin,candidate.direction,.6,out expectedDistance,out expectedFace))
                                {ray=candidate;represented=true;lateral.surfacePoint=target;lateral.shiftXZ=shift;lateral.probeOrigin=ray.origin;lateral.direction=ray.direction;lateral.visibleFace=expectedFace;break;}
                            }
                            if(!represented){report.errors.Add("No exact representable side-face probe "+cell+" source="+(i/3)+" p="+p.ToString("F9")+" floatBound="+lateral.bound);continue;}
                        }
                        var expectedPoint=ray.GetPoint((float)expectedDistance);
                        if(Vector3.Distance(p,expectedPoint)>=.012f)row.occludedFaces++;
                        if(i%step!=0&&!adapted)continue;
                        bool physical=collider.Raycast(ray,out var hit,.6f)&&Vector3.Distance(expectedPoint,hit.point)<.012f;if(lateral!=null)lateral.physicsVerified=physical;
                        if(!physical)report.errors.Add("Actual side collider differs from nearest visible mesh plane "+cell+" sourceFace="+(i/3)+" p="+p.ToString("F9")+" expectedFace="+expectedFace+" expected="+expectedPoint.ToString("F9")+" expectedDistance="+expectedDistance+" hit="+hit.point.ToString("F9")+" distance="+hit.distance+" hitFace="+hit.triangleIndex+" normal="+normal.ToString("F9"));
                        row.colliderRays++;
                    }
                    }
                    finally{for(int layer=0;layer<2;layer++){UnityEngine.Object.DestroyImmediate(topOwners[layer]);UnityEngine.Object.DestroyImmediate(topMeshes[layer]);}}
                }
                finally{UnityEngine.Object.DestroyImmediate(owner);UnityEngine.Object.DestroyImmediate(mesh);}
                report.triangles+=row.sideTriangles;report.rays+=row.colliderRays;report.topSupportRays+=row.topSupportRays;report.mathematicalRays+=row.mathematicalRays;report.occludedFaces+=row.occludedFaces;
            }
            Require(report.nativeLines==(NeonReferenceWorldRevision.Enabled?NeonMasterPlan.Load().Lines.Count:275),"Every source-map component has actual edge support inventory");report.passed=report.errors.Count==0;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);const string folder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau";Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"Strassen-Unterbau-Pruefung.json"),JsonUtility.ToJson(report,true));
        }
        if(!report.passed)throw new InvalidOperationException("Full road-support sweep failed "+report.errors.Count+" cases; all chunks/face probes recorded in Strassen-Unterbau-Pruefung.json; first="+report.errors[0]);
        Debug.Log("EXACT ROAD EDGE SUPPORT PASS native="+report.nativeLines+" chunks="+report.chunks.Count+" verticalTriangles="+report.triangles+" actualRays="+report.rays+"; original top meshes bit-identical. Wet-crossing support/structural decisions remain explicit, no vehicle/FPS approval.");
    }
    sealed class SideReference
    {
        readonly NeonExactRoadWorld.SurfaceData data;
        readonly Dictionary<Vector2Int,List<int>> cells=new Dictionary<Vector2Int,List<int>>();
        readonly HashSet<int> visited=new HashSet<int>();
        public SideReference(NeonExactRoadWorld.SurfaceData data)
        {
            this.data=data;
            for(int i=0;i+2<data.Triangles.Length;i+=3)
            {
                var a=data.Vertices[data.Triangles[i]];var b=data.Vertices[data.Triangles[i+1]];var c=data.Vertices[data.Triangles[i+2]];
                for(int z=Cell(Mathf.Min(a.z,b.z,c.z));z<=Cell(Mathf.Max(a.z,b.z,c.z));z++)for(int x=Cell(Mathf.Min(a.x,b.x,c.x));x<=Cell(Mathf.Max(a.x,b.x,c.x));x++)
                {var key=new Vector2Int(x,z);if(!cells.TryGetValue(key,out var list))cells.Add(key,list=new List<int>());list.Add(i);}
            }
        }
        static int Cell(float value)=>Mathf.FloorToInt(value/16);
        public bool First(Vector3 origin,Vector3 direction,double maximum,out double distance,out int triangle)
        {
            distance=maximum;triangle=-1;visited.Clear();var end=origin+direction*(float)maximum;
            for(int z=Cell(Mathf.Min(origin.z,end.z));z<=Cell(Mathf.Max(origin.z,end.z));z++)for(int x=Cell(Mathf.Min(origin.x,end.x));x<=Cell(Mathf.Max(origin.x,end.x));x++)
                if(cells.TryGetValue(new Vector2Int(x,z),out var list))foreach(int i in list)if(visited.Add(i)&&Ray(origin,direction,data.Vertices[data.Triangles[i]],data.Vertices[data.Triangles[i+1]],data.Vertices[data.Triangles[i+2]],out double hit)&&hit<=distance)
                {distance=hit;triangle=i/3;}
            return triangle>=0;
        }
        public bool NearestXZ(Vector3 point,out double distance,out int triangle,out Vector3 closest,out Vector3 center,out Vector3 vertex)
        {
            double best=double.PositiveInfinity;int bestTriangle=-1;Vector3 bestPoint=default,bestCenter=default,bestVertex=default;visited.Clear();
            for(int z=Cell(point.z)-1;z<=Cell(point.z)+1;z++)for(int x=Cell(point.x)-1;x<=Cell(point.x)+1;x++)
                if(cells.TryGetValue(new Vector2Int(x,z),out var list))foreach(int i in list)if(visited.Add(i))
                {
                    var a=data.Vertices[data.Triangles[i]];var b=data.Vertices[data.Triangles[i+1]];var c=data.Vertices[data.Triangles[i+2]];
                    double abx=(double)b.x-a.x,abz=(double)b.z-a.z,acx=(double)c.x-a.x,acz=(double)c.z-a.z,px=(double)point.x-a.x,pz=(double)point.z-a.z,det=abx*acz-abz*acx;
                    if(det==0)continue;double u=(px*acz-pz*acx)/det,v=(abx*pz-abz*px)/det;
                    if(u>=0&&v>=0&&u+v<=1)Accept(0,new Vector3(point.x,(float)(a.y+u*(b.y-a.y)+v*(c.y-a.y)),point.z));
                    else{Edge(a,b);Edge(b,c);Edge(c,a);}
                    void Edge(Vector3 p,Vector3 q)
                    {
                        double dx=(double)q.x-p.x,dz=(double)q.z-p.z,den=dx*dx+dz*dz,t=den==0?0:Math.Max(0,Math.Min(1,(((double)point.x-p.x)*dx+((double)point.z-p.z)*dz)/den));
                        double x=p.x+t*dx,z=p.z+t*dz,d=(x-point.x)*(x-point.x)+(z-point.z)*(z-point.z);Accept(d,new Vector3((float)x,(float)(p.y+t*(q.y-p.y)),(float)z));
                    }
                    void Accept(double d,Vector3 at)
                    {if(d>=best)return;best=d;bestTriangle=i/3;bestPoint=at;bestCenter=(a+b+c)/3;bestVertex=a;}
                }
            distance=Math.Sqrt(best);triangle=bestTriangle;closest=bestPoint;center=bestCenter;vertex=bestVertex;return triangle>=0;
        }

        static bool Ray(Vector3 o,Vector3 d,Vector3 a,Vector3 b,Vector3 c,out double distance)
        {
            distance=0;
            double e1x=(double)b.x-a.x,e1y=(double)b.y-a.y,e1z=(double)b.z-a.z,e2x=(double)c.x-a.x,e2y=(double)c.y-a.y,e2z=(double)c.z-a.z;
            double hx=d.y*e2z-d.z*e2y,hy=d.z*e2x-d.x*e2z,hz=d.x*e2y-d.y*e2x,det=e1x*hx+e1y*hy+e1z*hz;if(det<=1e-12)return false;
            double sx=(double)o.x-a.x,sy=(double)o.y-a.y,sz=(double)o.z-a.z,u=(sx*hx+sy*hy+sz*hz)/det;if(u<0||u>1)return false;
            double qx=sy*e1z-sz*e1y,qy=sz*e1x-sx*e1z,qz=sx*e1y-sy*e1x,v=(d.x*qx+d.y*qy+d.z*qz)/det;if(v<0||u+v>1)return false;
            distance=(e2x*qx+e2y*qy+e2z*qz)/det;return distance>=0;
        }
    }
    static Mesh MakeTopReference(NeonExactRoadWorld.RoadMeshData data,bool raised)
    {
        var v=new List<Vector3>();var t=new List<int>();foreach(var surface in raised?new[]{data.Sidewalks,data.Islands}:new[]{data.Asphalt})
        {int offset=v.Count;v.AddRange(surface.Vertices);foreach(int index in surface.Triangles)t.Add(offset+index);}
        var mesh=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.SetVertices(v);mesh.SetTriangles(t,0);return mesh;
    }
    static float ExpectedSupportTop(Vector3 a,Vector3 b,Vector3 c,Vector3 p,out bool raised)
    {
        raised=false;
        foreach(var vertex in new[]{a,b,c})if(Mathf.Abs(vertex.y-(NeonExactRoadWorld.Height(new Vector2(vertex.x,vertex.z))+.12f))<.0001f)raised=true;
        return NeonExactRoadWorld.Height(new Vector2(p.x,p.z))+(raised ? .12f : 0);
    }

    [Serializable] public sealed class BoundaryEvidence
    {public int x,z,sideFace,topFace;public float distance,bound;public Vector3 sidePoint,topPoint,physicsProbe;public bool physicsVerified;}
    [Serializable] public sealed class LateralEvidence
    {public int x,z,sideFace,visibleFace;public float shiftXZ,bound;public Vector3 originalPoint,surfacePoint,probeOrigin,direction;public bool physicsVerified;}
    static float WorldRepresentationBound(Vector3 p,Vector3 origin)
    {
        float Ulp(float v){v=Mathf.Abs(v);int bits=NeonExactRoadLayout.Bits(v);float next=BitConverter.ToSingle(BitConverter.GetBytes(bits+1),0);return next-v;}
        // Mesh-local subtraction and world reconstruction each round once;
        // near world zero, the local coordinate can have the larger ULP.
        var local=p-origin;float x=Ulp(p.x)+Ulp(local.x),z=Ulp(p.z)+Ulp(local.z);return 2*Mathf.Sqrt(x*x+z*z);
    }
    static bool VerifyTopInterior(MeshCollider collider,Vector3 origin,Vector3 center,Vector3 vertex,out Vector3 probe)
    {
        foreach(var local in new[]{center,vertex})
        {
            probe=local+origin;
            if(collider.Raycast(new Ray(probe+Vector3.up*2,Vector3.down),out var hit,4)&&Mathf.Abs(hit.point.y-probe.y)<.012f)return true;
        }
        probe=default;return false;
    }

    static int Coord(float value)=>Mathf.FloorToInt((value+5000)/1000);
    static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    static string TopHash(NeonExactRoadWorld.RoadMeshData data)
    {
        using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
        {
            foreach(var surface in new[]{data.Asphalt,data.Sidewalks,data.Islands,data.Markings})
            {writer.Write(surface.Vertices.Length);foreach(var p in surface.Vertices){writer.Write(NeonExactRoadLayout.Bits(p.x));writer.Write(NeonExactRoadLayout.Bits(p.y));writer.Write(NeonExactRoadLayout.Bits(p.z));}writer.Write(surface.UV.Length);foreach(var p in surface.UV){writer.Write(NeonExactRoadLayout.Bits(p.x));writer.Write(NeonExactRoadLayout.Bits(p.y));}writer.Write(surface.Triangles.Length);foreach(int index in surface.Triangles)writer.Write(index);}
            writer.Flush();using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(stream.ToArray())).Replace("-","");
        }
    }
}
#endif
