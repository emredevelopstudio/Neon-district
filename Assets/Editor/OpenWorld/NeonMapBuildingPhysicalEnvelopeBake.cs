#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Editor-only source measurement and independent actual physical guard. No
// player planner, geometry approximation as acceptance, or candidate publishing.
public static class NeonMapBuildingPhysicalEnvelopeBake
{
    [Serializable] public sealed class ReservationInput
    {
        public int format;
        public string policy,originalPlanPath,originalPlanSha256,mapSha256,buildingSha256;
        public bool requireSourceDoorAnchorsForExpandedTargets;
        public NeonMapParcelFrontageBank.Feature[] features;
        public DoorAnchor[] sourceDoorAnchors;
    }
    [Serializable] public sealed class DoorAnchor
    {
        public string buildingId,preparedSourceSha256,meshPath,sourceReviewPath,sourceReviewSha256;
        public int triangle;
        public Vector3 barycentric,outward;
        public float width=1.2f,clearHeight=2.2f;
    }
    [Serializable] public sealed class Report
    {
        public string utc,finishedUtc,bankGeometrySha256,mapSha256,buildingSha256,reservationPlanSha256,error;
        public bool passed,all2595ActualSourcesMeasured,allActualBodyPairsClear,allOriginalParcelMasksClear,allProtectedPoiAndWalkReservationsClear,declaredSourceDoorAnchorsClear,expandedExteriorDoorsRequired;
        public int bodies,rendererParts,renderedTriangles,colliders,broadphaseBodyPairs,actualColliderPairs,actualMeshColliderPairs,actualMeshMeshPairs,actualSolidContainmentPairProofs,protectedReservations,walkFeatures,sourceDoorAnchors,missingSourceDoorAnchors,terrainSupportWitnesses,controls;
        public bool WindowsProven=false,FPSMeasured=false,ordinaryBuildingInteriorsProven=false,allExpandedSourceDoorsProven=false;
        public List<string> failures=new List<string>();
    }
    sealed class Part {public string path;public Vector3[] vertices;public int[] indices;public Bounds bounds;}
    sealed class Body
    {
        public NeonMapUrbanLayout.Building original;public NeonMapBuildingPhysicalEnvelope.Record record;
        public List<Part> parts=new List<Part>();public Vector3[] solid;public Vector3[] solidEdges,solidNormals;public Bounds bounds;
        public float rootY;public bool renderedInsideActualSolid;
    }
    sealed class Prism {public string id;public Vector3[] p,edges,normals;public Bounds bounds;}
    static bool Finite(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);
    static string Hash(string p){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(p))).Replace("-","").ToLowerInvariant();}
    static string BytesHash(byte[] bytes){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    static void Require(bool v,string message){if(!v)throw new InvalidOperationException(message);}
    static Dictionary<string,NeonMapBuildingVariantsBank.Assignment> Assignments(NeonMapBuildingVariantsBank bank)
    {var r=new Dictionary<string,NeonMapBuildingVariantsBank.Assignment>(StringComparer.Ordinal);foreach(var a in bank.Assignments)r.Add(a.BuildingId,a);return r;}
    static Dictionary<string,NeonMapBuildingVariantsBank.Template> Templates(NeonMapBuildingVariantsBank bank)
    {var r=new Dictionary<string,NeonMapBuildingVariantsBank.Template>(StringComparer.Ordinal);foreach(var t in bank.Templates)r.Add(t.Id,t);return r;}
    static NeonMapBuildingVariantsBank.Assignment Original(NeonMapUrbanLayout.Building b,string template,float scale)=>new NeonMapBuildingVariantsBank.Assignment{BuildingId=b.Id,ParcelId=b.ParcelId,SourceAssetId=b.SourceAssetId,DistrictProfile=b.DistrictProfile,TemplateId=template??"",OriginalCenter=b.Center,OriginalSize=b.Size,OriginalFront=b.Front,OriginalYaw=b.Yaw,OriginalHeight=b.Height,OriginalUniformScale=b.UniformScale,Scale=scale,ChunkX=b.ChunkX,ChunkZ=b.ChunkZ};
    static List<NeonMapUrbanLayout.Building> Buildings()
    {var r=new List<NeonMapUrbanLayout.Building>();foreach(var b in NeonMapUrbanLayout.Shared.Buildings)if(b.Placed)r.Add(b);r.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Id,b.Id));Require(r.Count==2595,"Original2595 body inventory changed");return r;}
    public static void PrepareRecords(NeonMapBuildingVariantsBank bank)
    {
        Require(!Application.isPlaying,"Physical source preparation is Edit Mode only");
        var assignments=Assignments(bank);var templates=Templates(bank);var records=new List<NeonMapBuildingPhysicalEnvelope.Record>();
        Scene scene=EditorSceneManager.NewPreviewScene();var holder=new GameObject("TEMP complete actual physical envelope source");SceneManager.MoveGameObjectToScene(holder,scene);
        try
        {
            foreach(var b in Buildings())
            {
                assignments.TryGetValue(b.Id,out var a);var t=a==null?null:templates[a.TemplateId];
                var first=Snapshot(holder.transform,b,t,a,null);var measured=first.record;
                // Grounding depends on actual XZ. Rebuild once using that exact
                // shape, then record the actual final collider/foundation Y too.
                var second=Snapshot(holder.transform,b,t,a,measured);
                Require(SameXZ(measured,second.record),"Actual XZ changed when only grounding changed: "+b.Id);
                records.Add(second.record);
            }
        }
        finally{UnityEngine.Object.DestroyImmediate(holder);EditorSceneManager.ClosePreviewScene(scene);}
        bank.PhysicalEnvelopeSchema=NeonMapBuildingPhysicalEnvelope.Schema;bank.PhysicalEnvelopePolicy=NeonMapBuildingPhysicalEnvelope.Policy;
        bank.PhysicalEnvelopes=records.ToArray();bank.PhysicalEnvelopesReviewed=false;bank.PhysicalEnvelopeProofPath="";bank.PhysicalEnvelopeProofSha256="";
        NeonMapBuildingPhysicalEnvelope.Validate(bank,true);
    }
    static bool SameXZ(NeonMapBuildingPhysicalEnvelope.Record a,NeonMapBuildingPhysicalEnvelope.Record b)=>BitConverter.SingleToInt32Bits(a.Min.x)==BitConverter.SingleToInt32Bits(b.Min.x)&&BitConverter.SingleToInt32Bits(a.Min.z)==BitConverter.SingleToInt32Bits(b.Min.z)&&BitConverter.SingleToInt32Bits(a.Max.x)==BitConverter.SingleToInt32Bits(b.Max.x)&&BitConverter.SingleToInt32Bits(a.Max.z)==BitConverter.SingleToInt32Bits(b.Max.z);
    static Body Snapshot(Transform parent,NeonMapUrbanLayout.Building b,NeonMapBuildingVariantsBank.Template template,NeonMapBuildingVariantsBank.Assignment assignment,NeonMapBuildingPhysicalEnvelope.Record grounding)
    {
        Transform root=null;
        try
        {
            root=NeonMapUrbanLayout.BuildSourceBuildingForPhysicalReview(parent,b,template,assignment,grounding);
            Require(root!=null&&root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length==0,"Actual static source missing or unsupported animated body: "+b.Id);
            var body=new Body{original=b,rootY=root.position.y};bool first=true;Vector3 lo=default,hi=default;
            var record=new NeonMapBuildingPhysicalEnvelope.Record{Original=Original(b,template==null?null:template.Id,assignment==null?b.UniformScale:assignment.Scale),SourceKind=template!=null?"variant":b.ExternalModel?"external":"procedural",SelectedTemplateId=template==null?"":template.Id};body.record=record;
            void Include(Vector3 world){Require(Finite(world),"Nonfinite actual source geometry");var p=Quaternion.Inverse(Quaternion.Euler(0,b.Yaw,0))*(world-root.position);if(first){lo=hi=p;body.bounds=new Bounds(world,Vector3.zero);first=false;}else{lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);body.bounds.Encapsulate(world);}}
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if(filter.GetComponent<Renderer>()==null)continue;Require(filter.sharedMesh!=null,"Actual renderer mesh missing");
                NeonExactPoiPlayModeAudit.ReadWorldMesh(filter.sharedMesh,filter.transform,out var v,out var indices);Require(v.Length>0&&indices.Length>=3&&indices.Length%3==0,"Actual rendered mesh invalid");
                var part=new Part{path=PathOf(root,filter.transform),vertices=v,indices=indices,bounds=new Bounds(v[0],Vector3.zero)};
                foreach(var p in v){Include(p);part.bounds.Encapsulate(p);}body.parts.Add(part);record.RendererParts++;record.RenderedTriangles+=indices.Length/3;
            }
            foreach(var collider in root.GetComponentsInChildren<Collider>(true))
            {
                if(!collider.enabled||collider.isTrigger)continue;
                Require(collider is BoxCollider,"Unsupported actual building solid. Format2 currently authors one real BoxCollider; do not silently approximate another collider: "+b.Id);
                Require(body.solid==null,"Actual body has multiple unsupported solids");body.solid=Box((BoxCollider)collider);foreach(var p in body.solid)Include(p);record.SolidColliders++;
            }
            Require(!first&&record.RendererParts>0&&record.SolidColliders==1,"Incomplete actual all-LOD/collider source");
            body.solidEdges=new[]{body.solid[1]-body.solid[0],body.solid[2]-body.solid[0],body.solid[4]-body.solid[0]};body.solidNormals=Normals(body.solidEdges);
            body.renderedInsideActualSolid=true;
            foreach(var part in body.parts)foreach(var p in part.vertices)foreach(var edge in body.solidEdges)
            {
                var delta=p-body.solid[0];double projection=(double)delta.x*edge.x+(double)delta.y*edge.y+(double)delta.z*edge.z;
                double length=(double)edge.x*edge.x+(double)edge.y*edge.y+(double)edge.z*edge.z;
                if(projection<0||projection>length)body.renderedInsideActualSolid=false;
            }
            record.Min=lo;record.Max=hi;
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
            {
                writer.Write(NeonMapBuildingPhysicalEnvelope.Policy);writer.Write(b.Id);writer.Write(record.SourceKind);writer.Write(record.SelectedTemplateId);writer.Write(record.Original.Scale);
                void V(Vector3 p){writer.Write(p.x);writer.Write(p.y);writer.Write(p.z);}
                // Canonical local geometry, independent of process-local IDs.
                var inverse=Quaternion.Inverse(Quaternion.Euler(0,b.Yaw,0));
                foreach(var part in body.parts){writer.Write(part.path);writer.Write(part.vertices.Length);foreach(var p in part.vertices)V(inverse*(p-root.position));writer.Write(part.indices.Length);foreach(int index in part.indices)writer.Write(index);}
                foreach(var p in body.solid)V(inverse*(p-root.position));writer.Flush();record.ActualGeometrySha256=BytesHash(stream.ToArray());
            }
            return body;
        }
        finally{if(root!=null)UnityEngine.Object.DestroyImmediate(root.gameObject);}
    }
    static string PathOf(Transform root,Transform t){string p="";for(;t!=root;t=t.parent){Require(t!=null,"Foreign source part");p=t.GetSiblingIndex()+":"+t.name+"/"+p;}return p;}
    static Vector3[] Box(BoxCollider b){var r=new Vector3[8];for(int i=0;i<8;i++)r[i]=b.transform.TransformPoint(b.center+Vector3.Scale(b.size*.5f,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));return r;}
    static Vector3[] Normals(Vector3[] e)=>new[]{Vector3.Cross(e[0],e[1]),Vector3.Cross(e[0],e[2]),Vector3.Cross(e[1],e[2])};
    public static bool Intersects(Vector3[] a,Vector3[] ae,Vector3[] an,Vector3[] b,Vector3[] be,Vector3[] bn)
    {
        foreach(var n in an)if(Separate(a,b,n))return false;foreach(var n in bn)if(Separate(a,b,n))return false;
        foreach(var x in ae)foreach(var y in be)if(Separate(a,b,Vector3.Cross(x,y)))return false;return true;
    }
    static bool Separate(Vector3[] a,Vector3[] b,Vector3 n)
    {
        if(n.sqrMagnitude<1e-14f)return false;n.Normalize();double amin=double.PositiveInfinity,amax=double.NegativeInfinity,bmin=amin,bmax=amax;
        double P(Vector3 p)=>(double)p.x*n.x+(double)p.y*n.y+(double)p.z*n.z;
        foreach(var p in a){double q=P(p);amin=Math.Min(amin,q);amax=Math.Max(amax,q);}foreach(var p in b){double q=P(p);bmin=Math.Min(bmin,q);bmax=Math.Max(bmax,q);}return amax<bmin-.00001||bmax<amin-.00001;
    }
    static Vector3[] Edges(Vector3[] t)=>new[]{t[1]-t[0],t[2]-t[1],t[0]-t[2]};
    static Vector3[] TriangleNormals(Vector3[] t){var e=Edges(t);var n=Vector3.Cross(e[0],e[1]);return new[]{n,Vector3.Cross(n,e[0]),Vector3.Cross(n,e[1]),Vector3.Cross(n,e[2])};}
    static IEnumerable<Vector3[]> Triangles(Body b)
    {foreach(var part in b.parts)for(int i=0;i<part.indices.Length;i+=3)yield return new[]{part.vertices[part.indices[i]],part.vertices[part.indices[i+1]],part.vertices[part.indices[i+2]]};}
    static Bounds BoundsOf(Vector3[] p){var b=new Bounds(p[0],Vector3.zero);foreach(var v in p)b.Encapsulate(v);return b;}
    static bool PairClear(Body a,Body b,Report r)
    {
        r.actualColliderPairs++;
        if(Intersects(a.solid,a.solidEdges,a.solidNormals,b.solid,b.solidEdges,b.solidNormals))return false;
        // These are the real solid BoxColliders, not broadphase renderer AABBs.
        // Every actual LOD vertex was separately proven inside the convex solid.
        if(a.renderedInsideActualSolid&&b.renderedInsideActualSolid){r.actualSolidContainmentPairProofs++;return true;}
        foreach(var t in Triangles(a))if(BoundsOf(t).Intersects(BoundsOf(b.solid))){r.actualMeshColliderPairs++;if(Intersects(t,Edges(t),TriangleNormals(t),b.solid,b.solidEdges,b.solidNormals))return false;}
        foreach(var t in Triangles(b))if(BoundsOf(t).Intersects(BoundsOf(a.solid))){r.actualMeshColliderPairs++;if(Intersects(t,Edges(t),TriangleNormals(t),a.solid,a.solidEdges,a.solidNormals))return false;}
        if(a.renderedInsideActualSolid||b.renderedInsideActualSolid){r.actualSolidContainmentPairProofs++;return true;}
        // Collider boxes need not enclose original procedural roof ornaments.
        // Check those real rendered triangles too, including coplanar axes.
        foreach(var pa in a.parts)foreach(var pb in b.parts)if(pa.bounds.Intersects(pb.bounds))
            for(int i=0;i<pa.indices.Length;i+=3)
            {
                var x=new[]{pa.vertices[pa.indices[i]],pa.vertices[pa.indices[i+1]],pa.vertices[pa.indices[i+2]]};var xb=BoundsOf(x);if(!xb.Intersects(pb.bounds))continue;
                for(int j=0;j<pb.indices.Length;j+=3){var y=new[]{pb.vertices[pb.indices[j]],pb.vertices[pb.indices[j+1]],pb.vertices[pb.indices[j+2]]};if(!xb.Intersects(BoundsOf(y)))continue;r.actualMeshMeshPairs++;if(Intersects(x,Edges(x),TriangleNormals(x),y,Edges(y),TriangleNormals(y)))return false;}
            }
        return true;
    }
    static Prism Reservation(string id,Vector2[] polygon,float height)
    {
        Require(polygon!=null&&polygon.Length==4,"Actual rectangle reservation required");float low=float.PositiveInfinity,high=float.NegativeInfinity;
        foreach(var p in polygon){float y=NeonExactMapTerrain.SurfaceHeight(p.x,p.y);low=Mathf.Min(low,y+.08f);high=Mathf.Max(high,y+height);}
        var q=new Vector3[8];for(int i=0;i<4;i++){q[i]=new Vector3(polygon[i].x,low,polygon[i].y);q[i+4]=new Vector3(polygon[i].x,high,polygon[i].y);}
        var e=new[]{q[1]-q[0],q[3]-q[0],q[4]-q[0]};return new Prism{id=id,p=q,edges=e,normals=Normals(e),bounds=BoundsOf(q)};
    }
    static Vector2[] RectCorners(Rect r)=>new[]{new Vector2(r.xMin,r.yMin),new Vector2(r.xMax,r.yMin),new Vector2(r.xMax,r.yMax),new Vector2(r.xMin,r.yMax)};
    static bool ReservationClear(Body b,Prism p)
    {
        if(!b.bounds.Intersects(p.bounds))return true;
        if(Intersects(b.solid,b.solidEdges,b.solidNormals,p.p,p.edges,p.normals))return false;
        foreach(var t in Triangles(b))if(BoundsOf(t).Intersects(p.bounds)&&Intersects(t,Edges(t),TriangleNormals(t),p.p,p.edges,p.normals))return false;return true;
    }
    static List<Prism> Protected()
    {
        var r=new List<Prism>();int i=0;foreach(var rect in NeonExactPoiLayout.ProposedReservations)r.Add(Reservation("protected-functional-property-"+(i++),RectCorners(rect),4.5f));
        foreach(var rect in new[]{NeonExactPoiLayout.HomeAccessReservation,NeonExactPoiLayout.WorkshopAccessReservation,NeonExactPoiLayout.FontanellesAccessReservation,NeonExactPoiLayout.MeditationAccessReservation})r.Add(Reservation("protected-functional-access-"+(i++),RectCorners(rect),4.5f));
        foreach(var site in NeonDestinations.All)
        {
            var rect=site.Yard;rect.position+=new Vector2(site.Origin.x,site.Origin.z);r.Add(Reservation("protected-destination-yard:"+site.Id,RectCorners(rect),4.5f));
            var mouth=Rect.MinMaxRect(site.Origin.x-site.EntryHalfWidth-3,site.Origin.z+4,site.Origin.x+site.EntryHalfWidth+3,site.Origin.z+site.Yard.yMin);r.Add(Reservation("protected-destination-mouth:"+site.Id,RectCorners(mouth),4.5f));
        }
        r.Add(Reservation("protected-driftkai-original-second-mouth",RectCorners(Rect.MinMaxRect(-1606.5f,-3686,-1593.5f,-3670)),4.5f));return r;
    }
    static string GenerationInput(NeonMapBuildingVariantsBank bank,string relative,string expected)
    {
        string p=Path.GetFullPath(Path.Combine(bank.GenerationPath,relative)),root=Path.GetFullPath(bank.GenerationPath)+Path.DirectorySeparatorChar;
        Require(p.StartsWith(root,StringComparison.OrdinalIgnoreCase)&&Hash(p)==expected,"Physical generation input missing/changed");return p;
    }
    static bool PinnedDoorReview(NeonMapBuildingVariantsBank bank,string sha)
    {
        if(string.IsNullOrEmpty(sha)||sha.Length!=64)return false;
        foreach(var pin in bank.InputProofs)if(pin.Role=="actual-source-door-anchor-review"&&pin.Sha256==sha){GenerationInput(bank,pin.RelativePath,pin.Sha256);return true;}return false;
    }
    static float TerrainWitness(Vector2 point,Transform holder,Dictionary<Vector2Int,Transform> terrain,Report report)
    {
        var cell=NeonWorldStreamer.Cell(new Vector3(point.x,0,point.y));
        if(!terrain.TryGetValue(cell,out var root))
        {
            var item=new GameObject("TEMP production terrain support "+cell);item.transform.SetParent(holder,false);root=item.transform;
            Drain(NeonExactMapTerrain.BuildChunk(root,cell.x,cell.y,true));terrain.Add(cell,root);
        }
        float expected=NeonExactMapTerrain.SurfaceHeight(point.x,point.y);var ray=new Ray(new Vector3(point.x,expected+1,point.y),Vector3.down);
        foreach(var collider in root.GetComponentsInChildren<MeshCollider>(true))if(collider.enabled&&NeonMapGrassSurface.IsTerrainCollider(collider)&&collider.Raycast(ray,out var hit,2)&&Mathf.Abs(hit.point.y-expected)<=.025f){report.terrainSupportWitnesses++;return hit.point.y;}
        throw new InvalidOperationException("Actual production terrain MeshCollider support missing within0.025m: "+point);
    }
    static void Drain(IEnumerator task){try{while(task.MoveNext())if(task.Current is IEnumerator nested)Drain(nested);}finally{(task as IDisposable)?.Dispose();}}
    public static Report ValidateActual(NeonMapBuildingVariantsBank bank)
    {
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),bankGeometrySha256=bank.GeometrySha256,mapSha256=bank.MapSha256,buildingSha256=bank.BuildingSha256,reservationPlanSha256=bank.PhysicalReservationPlanSha256};
        Scene scene=EditorSceneManager.NewPreviewScene();var holder=new GameObject("TEMP all2595 actual physical pair guard");SceneManager.MoveGameObjectToScene(holder,scene);
        try
        {
            Require(!Application.isPlaying&&NeonMapBuildingPhysicalEnvelope.Enabled(bank),"Explicit current physical schema required in Edit Mode");report.controls=Controls();
            var layout=NeonMapUrbanLayout.Shared;var records=NeonMapBuildingPhysicalEnvelope.Validate(bank,true);var assignments=Assignments(bank);var templates=Templates(bank);var bodies=new List<Body>();var terrain=new Dictionary<Vector2Int,Transform>();
            foreach(var b in Buildings())
            {
                assignments.TryGetValue(b.Id,out var a);var t=a==null?null:templates[a.TemplateId];var actual=Snapshot(holder.transform,b,t,a,records[b.Id]);
                Require(actual.record.ActualGeometrySha256==records[b.Id].ActualGeometrySha256&&SameXZ(actual.record,records[b.Id]),"Native actual source changed after physical bake: "+b.Id);
                var shape=NeonMapBuildingPhysicalEnvelope.ForRecord(b,actual.record);Require(layout.ContainsFootprint(b.ParcelId,shape.Center,shape.Size,b.Yaw),"Actual full source escaped original clipped parcel: "+b.Id);
                foreach(var point in shape.Corners())
                {
                    float support=TerrainWitness(point,holder.transform,terrain,report);
                    Require(actual.rootY+actual.record.Min.y-support<=.35f&&actual.rootY+actual.record.Max.y>support+1,"Actual source footing floats or is buried; source foundation/grounding needs correction: "+b.Id);
                }
                bodies.Add(actual);report.bodies++;report.rendererParts+=actual.record.RendererParts;report.renderedTriangles+=actual.record.RenderedTriangles;report.colliders+=actual.record.SolidColliders;
            }
            report.all2595ActualSourcesMeasured=report.bodies==2595&&report.colliders==2595;report.allOriginalParcelMasksClear=true;
            bodies.Sort((a,b)=>a.bounds.min.x.CompareTo(b.bounds.min.x));
            for(int i=0;i<bodies.Count;i++)for(int j=i+1;j<bodies.Count&&bodies[j].bounds.min.x<=bodies[i].bounds.max.x;j++)
                if(bodies[i].bounds.Intersects(bodies[j].bounds)){report.broadphaseBodyPairs++;Require(PairClear(bodies[i],bodies[j],report),"Actual body/LOD/collider intersection: "+bodies[i].original.Id+" / "+bodies[j].original.Id);}
            report.allActualBodyPairsClear=true;
            var protectedPrisms=Protected();report.protectedReservations=protectedPrisms.Count;
            foreach(var body in bodies)foreach(var p in protectedPrisms)Require(ReservationClear(body,p),"Actual source obstructs original functional POI/access: "+body.original.Id+" / "+p.id);
            var path=GenerationInput(bank,bank.PhysicalReservationPlanRelativePath,bank.PhysicalReservationPlanSha256);var input=JsonUtility.FromJson<ReservationInput>(File.ReadAllText(path));
            report.expandedExteriorDoorsRequired=input!=null&&input.requireSourceDoorAnchorsForExpandedTargets;
            Require(input!=null&&input.format==1&&input.policy=="actual-physical-walk-reservations-v1"&&input.mapSha256==bank.MapSha256&&input.buildingSha256==bank.BuildingSha256&&input.features!=null,"Explicit complete current physical/access reservation input required");
            string oldPath=GenerationInput(bank,bank.PhysicalOriginalAccessPlanRelativePath,bank.PhysicalOriginalAccessPlanSha256);Require(input.originalPlanSha256==bank.PhysicalOriginalAccessPlanSha256,"Original access identity snapshot differs");
            var original=JsonUtility.FromJson<NeonMapParcelFrontageBank.Plan>(File.ReadAllText(oldPath));var oldFeatures=new Dictionary<string,NeonMapParcelFrontageBank.Feature>(StringComparer.Ordinal);foreach(var f in original.features)if(!f.kind.EndsWith("bed",StringComparison.Ordinal))oldFeatures.Add(f.id,f);
            var current=new Dictionary<string,NeonMapParcelFrontageBank.Feature>(StringComparer.Ordinal);foreach(var f in input.features)
            {
                Require(f!=null&&oldFeatures.TryGetValue(f.id,out var old)&&f.kind==old.kind&&f.parcelId==old.parcelId&&f.buildingId==old.buildingId,"Original walk feature identity/ownership changed");current.Add(f.id,f);
                Require(f.size.x>0&&f.size.y>0&&layout.ContainsFootprint(f.parcelId,f.center,f.size,f.yaw,.18f),"Actual walk footprint escaped original parcel");
                var p=Reservation(f.id,NeonMapParcelFrontageBuilder.Rectangle(f.center,f.size,f.yaw,.04f),f.kind=="parking-court"?4.5f:2.2f);report.walkFeatures++;
                foreach(var point in NeonMapParcelFrontageBuilder.Rectangle(f.center,f.size,f.yaw,0))TerrainWitness(point,holder.transform,terrain,report);
                TerrainWitness(f.center,holder.transform,terrain,report);
                foreach(var body in bodies)Require(ReservationClear(body,p),"Actual source blocks declared walk/parking geometry: "+body.original.Id+" / "+f.id);
                if(f.kind=="doorstep-apron")
                {
                    string reason=NeonMapParcelAccessGeometry.Check(FindBody(f.buildingId,bodies).original,f,out _,out _,out var front);
                    Require(reason==null&&front!=null&&front.actualFrontPassed&&front.actualSatPassed,"Actual all-LOD frontage connection rejected: "+f.id+" / "+reason);
                    float inner=float.PositiveInfinity;foreach(var point in NeonMapParcelFrontageBuilder.Rectangle(f.center,f.size,f.yaw,0))inner=Mathf.Min(inner,Vector2.Dot(point-frontOwner(f.buildingId,bodies).Center,frontOwner(f.buildingId,bodies).Front));
                    Require(inner-front.actualClearanceBandFront<=.35f,"Paving leaves a real gap to actual model front; rebind source frontage, do not keep nominal old dimensions: "+f.id);
                }
            }
            Require(current.Count==oldFeatures.Count,"Every original non-bed walk/parking record must be retained/reviewed");
            // Source anchors are separate from a conservative full-body/frontage
            // envelope. A bound locator must be a real prepared triangle, and
            // its standing prism must clear the actual collider and every LOD.
            var anchored=new HashSet<string>(StringComparer.Ordinal);
            foreach(var door in input.sourceDoorAnchors??Array.Empty<DoorAnchor>())
            {
                var body=FindBody(door.buildingId,bodies);Require(assignments.TryGetValue(door.buildingId,out var a)&&templates[a.TemplateId].SourceSha256==door.preparedSourceSha256&&PinnedDoorReview(bank,door.sourceReviewSha256),"Actual reviewed prepared doorway source changed");
                var part=body.parts.Find(p=>p.path==door.meshPath);Require(part!=null&&door.triangle>=0&&door.triangle<part.indices.Length/3&&door.width>=.8f&&door.clearHeight>=2.1f&&Finite(door.barycentric)&&Mathf.Abs(door.barycentric.x+door.barycentric.y+door.barycentric.z-1)<1e-6f&&door.barycentric.x>=0&&door.barycentric.y>=0&&door.barycentric.z>=0,"Genuine actual door triangle/clearance locator required");
                int i=door.triangle*3;var v0=part.vertices[part.indices[i]];var v1=part.vertices[part.indices[i+1]];var v2=part.vertices[part.indices[i+2]];var point=v0*door.barycentric.x+v1*door.barycentric.y+v2*door.barycentric.z;
                var outward=Quaternion.Euler(0,body.original.Yaw,0)*door.outward;Require(Finite(outward)&&Mathf.Abs(outward.y)<.01f&&Mathf.Abs(outward.magnitude-1)<.001f&&Mathf.Abs(Vector3.Dot(Vector3.Cross(v1-v0,v2-v0).normalized,outward))>.95f,"Actual door-face normal differs from authored outward direction");
                var stand=point+outward*.45f;var right=Vector3.Cross(Vector3.up,outward);Vector2 C=new Vector2(stand.x,stand.z),R=new Vector2(right.x,right.z)*door.width*.5f,F=new Vector2(outward.x,outward.z)*.35f;
                var prism=Reservation("actual-source-door:"+door.buildingId,new[]{C-R-F,C+R-F,C+R+F,C-R+F},door.clearHeight);
                TerrainWitness(C,holder.transform,terrain,report);
                foreach(var other in bodies)Require(ReservationClear(other,prism),"Real door/garage is blocked by an actual collider or LOD (including its owner): "+door.buildingId);
                anchored.Add(door.buildingId);report.sourceDoorAnchors++;
            }
            foreach(var a in bank.Assignments)
            {
                var b=FindBody(a.BuildingId,bodies).original;var s=NeonMapBuildingPhysicalEnvelope.ForRecord(b,records[b.Id]);
                bool expanded=s.Min.x<-b.Size.x*.5f||s.Max.x>b.Size.x*.5f||s.Min.z<-b.Size.y*.5f||s.Max.z>b.Size.y*.5f;
                if(expanded&&!anchored.Contains(b.Id)){report.missingSourceDoorAnchors++;Require(!input.requireSourceDoorAnchorsForExpandedTargets,"Expanded source has no genuinely reviewed clear doorway anchor: "+b.Id);}
            }
            report.declaredSourceDoorAnchorsClear=true;report.allExpandedSourceDoorsProven=report.sourceDoorAnchors>0&&report.missingSourceDoorAnchors==0;report.allProtectedPoiAndWalkReservationsClear=true;
            report.passed=report.all2595ActualSourcesMeasured&&report.allActualBodyPairsClear&&report.allOriginalParcelMasksClear&&report.allProtectedPoiAndWalkReservationsClear&&report.declaredSourceDoorAnchorsClear;
        }
        catch(Exception e){report.error=e.ToString();report.failures.Add(e.Message);report.passed=false;}
        finally{UnityEngine.Object.DestroyImmediate(holder);EditorSceneManager.ClosePreviewScene(scene);report.finishedUtc=DateTime.UtcNow.ToString("o");}
        return report;
    }
    static Body FindBody(string id,List<Body> bodies){var b=bodies.Find(x=>x.original.Id==id);Require(b!=null,"Actual source body missing: "+id);return b;}
    static NeonMapUrbanLayout.Building frontOwner(string id,List<Body> bodies)=>FindBody(id,bodies).original;
    public static int Controls()
    {
        int count=0;Vector3[] Cube(Vector3 c)=>new[]{c+new Vector3(-1,-1,-1),c+new Vector3(1,-1,-1),c+new Vector3(-1,1,-1),c+new Vector3(1,1,-1),c+new Vector3(-1,-1,1),c+new Vector3(1,-1,1),c+new Vector3(-1,1,1),c+new Vector3(1,1,1)};
        var a=Cube(Vector3.zero);var edges=new[]{Vector3.right,Vector3.up,Vector3.forward};var n=Normals(edges);
        Require(Intersects(a,edges,n,Cube(Vector3.one*.5f),edges,n),"Actual solid SAT overlap control");count++;
        Require(!Intersects(a,edges,n,Cube(Vector3.right*3),edges,n),"Actual solid SAT separation control");count++;
        var t=new[]{new Vector3(-2,0,0),new Vector3(2,0,0),new Vector3(0,0,2)};Require(Intersects(t,Edges(t),TriangleNormals(t),a,edges,n),"Actual triangle-vs-solid positive control");count++;
        var far=new[]{t[0]+Vector3.up*3,t[1]+Vector3.up*3,t[2]+Vector3.up*3};Require(!Intersects(far,Edges(far),TriangleNormals(far),a,edges,n),"Actual triangle-vs-solid vertical separation control");count++;
        var coplanar=new[]{new Vector3(1.9f,0,1.9f),new Vector3(2.1f,0,1.9f),new Vector3(2.1f,0,2.1f)};Require(!Intersects(t,Edges(t),TriangleNormals(t),coplanar,Edges(coplanar),TriangleNormals(coplanar)),"Coplanar triangle false-positive control");count++;
        var contained=new[]{new Vector3(0,0,0),new Vector3(.2f,0,0),new Vector3(0,0,.2f)};Require(Intersects(contained,Edges(contained),TriangleNormals(contained),t,Edges(t),TriangleNormals(t)),"Coplanar containment control");return count+1;
    }
}
#endif
