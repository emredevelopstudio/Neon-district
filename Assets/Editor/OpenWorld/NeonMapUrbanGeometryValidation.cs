#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Actual new-world architecture meshes/colliders, additional to parcel math.
// Native public faces are read from the real cooked World.Build MeshColliders;
// reference faces use the existing circuits' actual physical edge samplers.
public static class NeonMapUrbanGeometryValidation
{
    const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau";
    [Serializable] public sealed class Failure{public string owner,kind,road;public Vector3 at;}
    [Serializable] public sealed class Report
    {
        public string utc,mapShaBefore,mapShaAfter,parcelSha256,buildingSha256,profileHash,visualReplacementGeometrySha256;
        public string scope="Actual mixed district-specific PBR high-rise/office/hall/housing architecture plus instantiated licensed external house prefabs with real native LOD levels against actual native asphalt/sidewalk MeshCollider faces and original physical circuit/access edge quads. Complete transformed BoxCollider volumes and actual original/LOD mesh triangles use3D clearance-prism SAT. Bounds select candidates only. Functional POIs, private access certification, actual vehicle drives and FPS remain separate.";
        public bool actualMeshColliderPass,actualVehicleDrivePassed=false,productionApproval=false;
        public int nativeLines,roadChunks,architectureChunks,plannedBuildings,bodyColliders,unsupportedColliders,renderMeshes,asphaltFaces,sidewalkFaces,referencePhysicalQuads;
        public long actualRenderedTriangles,actualColliderTriangles,projectionPairs,supportPairs,separateHeightPairs,obstructionPairs;
        public List<Failure> failures=new List<Failure>();
    }
    sealed class Face{public Vector3[] p,prism,edges,axes;public Rect bounds;public string id;public float minY,maxY,clearance;}
    static readonly Dictionary<Vector2Int,List<Face>> bins=new Dictionary<Vector2Int,List<Face>>();
    static Report report;
    public static void Run(){try{var r=Export();if(Application.isBatchMode)EditorApplication.Exit(r.actualMeshColliderPass?0:1);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static Report Export()
    {
        bool force=NeonExactRoadWorld.AuditForce;Scene preview=default;GameObject holder=null;
        report=new Report{utc=DateTime.UtcNow.ToString("o"),mapShaBefore=Hash("Assets/Resources/NeonMap/MasterPlan.txt")};Directory.CreateDirectory(Folder);bins.Clear();
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();NeonMapUrbanLayout.Prepare();var layout=NeonMapUrbanLayout.Shared;
            if(Application.isPlaying)throw new InvalidOperationException("Complete source building geometry audit requires EditMode, without the runtime mesh cache");
            NeonMapBuildingVariants.Prepare();report.visualReplacementGeometrySha256=NeonMapBuildingVariants.SelectedGeometryHash;
            report.parcelSha256=layout.GeometrySha256;report.buildingSha256=layout.BuildingSha256;report.profileHash=NeonExactRoadProfiles.CurrentProfileHash;report.nativeLines=layout.NativeLines;
            foreach(var building in layout.Buildings)if(building.Placed)report.plannedBuildings++;
            preview=EditorSceneManager.NewPreviewScene();holder=new GameObject("TEMP new map actual geometry audit");SceneManager.MoveGameObjectToScene(holder,preview);
            // Every actual main/Ring streamed chunk, not just the old four
            // core-city cells. No old public road builder is called here.
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)if(NeonWorldBounds.StreamsChunk(x,z))
            {
                var chunk=new GameObject("Native audit "+x+","+z);chunk.transform.SetParent(holder.transform,false);
                try
                {
                    var work=NeonExactRoadWorld.Build(chunk.transform,x,z);try{while(work.MoveNext()){}}finally{(work as IDisposable)?.Dispose();}Physics.SyncTransforms();
                    foreach(var c in chunk.GetComponentsInChildren<MeshCollider>(true))
                    {
                        bool road=c.name==NeonExactRoadWorld.AsphaltName,sidewalk=c.name==NeonExactRoadWorld.PavementName;if((!road&&!sidewalk)||!c.enabled||c.sharedMesh==null)continue;
                        NeonExactPoiPlayModeAudit.ReadWorldMesh(c.sharedMesh,c.transform,out var vertices,out var triangles);
                        for(int i=0;i+2<triangles.Length;i+=3)Add(new[]{vertices[triangles[i]],vertices[triangles[i+1]],vertices[triangles[i+2]]},"actual native "+x+","+z+" / "+c.name,road?3.2f:2.2f,road,false);
                    }
                    report.roadChunks++;
                }
                finally{UnityEngine.Object.DestroyImmediate(chunk);}
            }
            foreach(var corridor in NeonMapRoadReferences.VisibleCorridors)
            {
                var p=corridor.WorldCorners;if(p==null||p.Length!=4)throw new InvalidOperationException("Actual reference physical quad missing: "+corridor.Id);
                Add(new[]{p[0],p[1],p[2]},"original physical reference "+corridor.Id,3.2f,true,true);Add(new[]{p[0],p[2],p[3]},"original physical reference "+corridor.Id,3.2f,true,true);report.referencePhysicalQuads++;
            }
            if(report.asphaltFaces==0||report.referencePhysicalQuads==0)throw new InvalidOperationException("Actual native/reference road geometry missing");
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)if(NeonWorldBounds.StreamsChunk(x,z)&&NeonMapUrbanLayout.HasSites(x,z))
            {
                var chunk=new GameObject("New map buildings audit "+x+","+z);chunk.transform.SetParent(holder.transform,false);
                try
                {
                    var work=NeonMapUrbanLayout.BuildChunk(chunk.transform,x,z);try{while(work.MoveNext()){}}finally{(work as IDisposable)?.Dispose();}Physics.SyncTransforms();
                    foreach(var c in chunk.GetComponentsInChildren<Collider>(true))
                    {
                        if(!c.enabled||c.isTrigger||!c.gameObject.activeInHierarchy)continue;
                        if(c is BoxCollider box)
                        {
                            report.bodyColliders++;var p=BoxCorners(box);var e=new[]{p[1]-p[0],p[2]-p[0],p[4]-p[0]};
                            Check(PathOf(box.transform),"actual BoxCollider",p,e,new[]{Vector3.Cross(e[0],e[1]),Vector3.Cross(e[0],e[2]),Vector3.Cross(e[1],e[2])});
                        }
                        else if(c is MeshCollider mesh&&mesh.sharedMesh!=null)Mesh(mesh.sharedMesh,mesh.transform,true);
                        else{report.unsupportedColliders++;Fail(PathOf(c.transform),c.GetType().Name,"unsupported collider requires explicit reader",c.bounds.center);}
                    }
                    foreach(var f in chunk.GetComponentsInChildren<MeshFilter>(true))
                    {var r=f.GetComponent<Renderer>();if(f.sharedMesh!=null&&r!=null&&r.enabled&&r.gameObject.activeInHierarchy)Mesh(f.sharedMesh,f.transform,false);}
                    report.architectureChunks++;Save();Debug.Log("NEW MAP ACTUAL MESH chunk "+x+","+z+" bodyColliders="+report.bodyColliders+" obstructionPairs="+report.obstructionPairs);
                }
                finally{UnityEngine.Object.DestroyImmediate(chunk);}
            }
            if(report.bodyColliders!=report.plannedBuildings)Fail("complete new map inventory","collider count","planned="+report.plannedBuildings+" actual="+report.bodyColliders,Vector3.zero);
        }
        catch(Exception e){Fail("audit exception",e.GetType().Name,e.Message,Vector3.zero);throw;}
        finally
        {
            if(holder!=null)UnityEngine.Object.DestroyImmediate(holder);if(preview.IsValid())EditorSceneManager.ClosePreviewScene(preview);bins.Clear();NeonExactRoadWorld.AuditForce=force;
            report.mapShaAfter=Hash("Assets/Resources/NeonMap/MasterPlan.txt");if(report.mapShaAfter!=report.mapShaBefore)Fail("map source","SHA256","map changed during actual geometry audit",Vector3.zero);
            if(report.visualReplacementGeometrySha256!=NeonMapBuildingVariants.SelectedGeometryHash)Fail("visual asset selection","SHA256","Building variant selection changed during actual mesh/collider audit",Vector3.zero);
            report.actualMeshColliderPass=report.failures.Count==0&&report.obstructionPairs==0&&report.unsupportedColliders==0;Save();
        }
        Debug.Log("NEW MAP ACTUAL MESH "+(report.actualMeshColliderPass?"PASS":"FAIL")+" buildings="+report.bodyColliders+" renderedTriangles="+report.actualRenderedTriangles+" obstructionPairs="+report.obstructionPairs+"; no vehicle/FPS/build approval");return report;
    }
    static void Add(Vector3[] p,string id,float height,bool road,bool reference)
    {
        if(Mathf.Abs(Vector3.Cross(p[1]-p[0],p[2]-p[0]).y)<1e-8f)return;
        var f=new Face{p=p,id=id,bounds=BoundsXZ(p),clearance=height,minY=Mathf.Min(p[0].y,p[1].y,p[2].y),maxY=Mathf.Max(p[0].y,p[1].y,p[2].y),prism=new Vector3[6]};
        for(int i=0;i<3;i++){f.prism[i]=p[i]+Vector3.up*.1f;f.prism[i+3]=p[i]+Vector3.up*height;}
        f.edges=new[]{p[1]-p[0],p[2]-p[1],p[0]-p[2],Vector3.up};f.axes=new[]{Vector3.Cross(f.edges[0],f.edges[1]),Vector3.Cross(f.edges[0],Vector3.up),Vector3.Cross(f.edges[1],Vector3.up),Vector3.Cross(f.edges[2],Vector3.up)};
        foreach(var cell in Cells(f.bounds)){if(!bins.TryGetValue(cell,out var list))bins.Add(cell,list=new List<Face>());list.Add(f);}if(!reference){if(road)report.asphaltFaces++;else report.sidewalkFaces++;}
    }
    static void Mesh(Mesh mesh,Transform owner,bool collider)
    {
        NeonExactPoiPlayModeAudit.ReadWorldMesh(mesh,owner,out var v,out var t);if(!collider)report.renderMeshes++;string path=PathOf(owner);
        for(int i=0;i+2<t.Length;i+=3){if(collider)report.actualColliderTriangles++;else report.actualRenderedTriangles++;var p=new[]{v[t[i]],v[t[i+1]],v[t[i+2]]};var e=new[]{p[1]-p[0],p[2]-p[1],p[0]-p[2]};Check(path,collider?"actual MeshCollider triangle":"actual rendered triangle",p,e,new[]{Vector3.Cross(e[0],e[1])});}
    }
    static void Check(string owner,string kind,Vector3[] p,Vector3[] edges,Vector3[] normals)
    {
        var bounds=BoundsXZ(p);Vector3[] hull=null;float low=float.PositiveInfinity,high=float.NegativeInfinity;foreach(var q in p){low=Mathf.Min(low,q.y);high=Mathf.Max(high,q.y);}
        foreach(var face in Query(bounds))
        {
            if(hull==null)hull=HullXZ(p);if(!OverlapXZ(face.p,hull))continue;report.projectionPairs++;
            if(high<=face.minY+.1f){report.supportPairs++;continue;}bool separate=low>face.maxY+face.clearance;
            if(!separate)foreach(var axis in face.axes)if(Separated(p,face.prism,axis)){separate=true;break;}
            if(!separate)foreach(var axis in normals)if(Separated(p,face.prism,axis)){separate=true;break;}
            if(!separate)foreach(var a in edges){foreach(var b in face.edges)if(Separated(p,face.prism,Vector3.Cross(a,b))){separate=true;break;}if(separate)break;}
            if(separate){report.separateHeightPairs++;continue;}report.obstructionPairs++;Fail(owner,kind,face.id,p[0]);
        }
    }
    static void Fail(string owner,string kind,string road,Vector3 at){if(report.failures.Count<1000)report.failures.Add(new Failure{owner=owner,kind=kind,road=road,at=at});}
    static bool Separated(Vector3[] a,Vector3[] b,Vector3 axis)
    {
        if(axis.sqrMagnitude<1e-14f)return false;axis.Normalize();float a0=float.PositiveInfinity,a1=float.NegativeInfinity,b0=float.PositiveInfinity,b1=float.NegativeInfinity;
        foreach(var p in a){float d=Vector3.Dot(p,axis);a0=Mathf.Min(a0,d);a1=Mathf.Max(a1,d);}foreach(var p in b){float d=Vector3.Dot(p,axis);b0=Mathf.Min(b0,d);b1=Mathf.Max(b1,d);}return a1<b0-.00001f||b1<a0-.00001f;
    }
    static bool OverlapXZ(Vector3[] a,Vector3[] b){foreach(var polygon in new[]{a,b})for(int i=0;i<polygon.Length;i++){var d=polygon[(i+1)%polygon.Length]-polygon[i];if(Separated(a,b,new Vector3(-d.z,0,d.x)))return false;}return true;}
    static Vector3[] HullXZ(Vector3[] source)
    {
        var p=new List<Vector3>();foreach(var v in source)p.Add(new Vector3(v.x,0,v.z));p.Sort((a,b)=>a.x!=b.x?a.x.CompareTo(b.x):a.z.CompareTo(b.z));var unique=new List<Vector3>();foreach(var v in p)if(unique.Count==0||v.x!=unique[unique.Count-1].x||v.z!=unique[unique.Count-1].z)unique.Add(v);if(unique.Count<=2)return unique.ToArray();
        float Cross(Vector3 a,Vector3 b,Vector3 c)=>(b.x-a.x)*(c.z-a.z)-(b.z-a.z)*(c.x-a.x);var h=new List<Vector3>();foreach(var v in unique){while(h.Count>=2&&Cross(h[h.Count-2],h[h.Count-1],v)<=0)h.RemoveAt(h.Count-1);h.Add(v);}int lower=h.Count;for(int i=unique.Count-2;i>=0;i--){var v=unique[i];while(h.Count>lower&&Cross(h[h.Count-2],h[h.Count-1],v)<=0)h.RemoveAt(h.Count-1);h.Add(v);}h.RemoveAt(h.Count-1);return h.ToArray();
    }
    static Vector3[] BoxCorners(BoxCollider box){var p=new Vector3[8];for(int i=0;i<8;i++)p[i]=box.transform.TransformPoint(box.center+Vector3.Scale(box.size*.5f,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));return p;}
    static IEnumerable<Vector2Int> Cells(Rect b){for(int z=Mathf.FloorToInt(b.yMin/32);z<=Mathf.FloorToInt(b.yMax/32);z++)for(int x=Mathf.FloorToInt(b.xMin/32);x<=Mathf.FloorToInt(b.xMax/32);x++)yield return new Vector2Int(x,z);}
    static IEnumerable<Face> Query(Rect b){var seen=new HashSet<Face>();foreach(var cell in Cells(b))if(bins.TryGetValue(cell,out var list))foreach(var f in list)if(f.bounds.xMin<=b.xMax&&f.bounds.xMax>=b.xMin&&f.bounds.yMin<=b.yMax&&f.bounds.yMax>=b.yMin&&seen.Add(f))yield return f;}
    static Rect BoundsXZ(Vector3[] p){float x0=float.PositiveInfinity,z0=x0,x1=float.NegativeInfinity,z1=x1;foreach(var v in p){x0=Mathf.Min(x0,v.x);z0=Mathf.Min(z0,v.z);x1=Mathf.Max(x1,v.x);z1=Mathf.Max(z1,v.z);}return Rect.MinMaxRect(x0,z0,x1,z1);}
    static string PathOf(Transform p){string path=p.name;for(p=p.parent;p!=null;p=p.parent)path=p.name+"/"+path;return path;}
    static string Hash(string path){using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static void Save()
    {
        File.WriteAllText(Path.Combine(Folder,"Karten-Neubau-Ist-Mesh-Pruefung.json"),JsonUtility.ToJson(report,true));
        File.WriteAllText(Path.Combine(Folder,"Karten-Neubau-Ist-Mesh-Pruefung.txt"),"Actual new-map geometry PASS="+report.actualMeshColliderPass+"; nativeLines="+report.nativeLines+"; realNativeRoadChunks="+report.roadChunks+"; architectureChunks="+report.architectureChunks+"; plannedBuildings="+report.plannedBuildings+"; actualBodyColliders="+report.bodyColliders+"; renderMeshes="+report.renderMeshes+"; actualRenderedTriangles="+report.actualRenderedTriangles+"; nativeAsphalt/sidewalkFaces="+report.asphaltFaces+"/"+report.sidewalkFaces+"; actualReferencePhysicalQuads="+report.referencePhysicalQuads+"; 3DObstructionPairs="+report.obstructionPairs+"; unsupported="+report.unsupportedColliders+"\nNo vehicle/access/FPS/Windows-build acceptance. Functional POIs require their separate audit. Reference quads are original physical edge-sampler geometry; native faces are read from real generated MeshColliders.\n");
    }
}
#endif
