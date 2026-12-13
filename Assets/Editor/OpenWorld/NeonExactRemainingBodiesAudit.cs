#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// A separate scope from the 4,956 registered buildings. This builds the real
// five destinations and the real regional-frontage builder, without saving a
// scene or approving a build. AABB queries only select candidate pairs; every
// obstruction below is a transformed collider or mesh versus a 3D road prism.
public static class NeonExactRemainingBodiesAudit
{
    const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Gebaeude/WeitereBaukoerper";
    const string ScenePath="Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    const BindingFlags HiddenStatic=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags HiddenInstance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const float AsphaltClearance=3.2f,SidewalkClearance=2.2f,SurfaceTolerance=.10f;
    [Serializable] public sealed class SiteRecord
    {
        public string id,name,owner,kind,omissionReason;
        public int cellX,cellZ,colliders,renderMeshes,unsupportedColliders,dynamicColliders;
        public bool built,streamsChunk,centerPlayable;
        public Vector3 origin;
        public long colliderTriangles,renderTriangles,projectionPairs,supportPairs,separateHeightPairs,colliderObstructionPairs,renderObstructionPairs;
    }
    [Serializable] public sealed class Conflict
    {
        public string siteId,ownerPath,geometry,material,roadKind,roadPath;
        public bool active;
        public int occurrences;
        public Vector3 roadWitness,shapeWitness;
        public float roadY,minimumShapeY,maximumShapeY,clearanceHeight;
    }
    [Serializable] public sealed class Report
    {
        public string utc,mapShaBefore,mapShaAfter,sceneShaBefore,sceneShaAfter,roadBindingsShaBefore,roadBindingsShaAfter;
        public string scope="Actual edit-mode production geometry of all five NeonDestinations and all defined regional frontages, including imported service stations and parked regional cars. Actual transformed Box/Mesh/Sphere/Capsule colliders and rendered mesh triangles are checked against 3D clearance prisms over actual canonical/retained road and sidewalk meshes. Bounds only select pairs. Runtime-only showroom exhibits/staff and moving traffic require a separate PlayMode audit.";
        public bool completeStaticGeometryPass,sceneAndMapUnchanged,actualVehicleDrivePassed=false,productionApproval=false;
        public int definedDestinations,definedRegionalFrontages,builtDestinations,builtRegionalFrontages,activeBuiltSites,archivedBuiltSites;
        public int exactSourceRoadLines,roadChunks,roadMeshColliders,asphaltTriangles,sidewalkTriangles,colliders,renderMeshes,unsupportedColliders,dynamicColliders;
        public long colliderTriangles,renderTriangles,projectionPairs,supportPairs,separateHeightPairs,colliderObstructionPairs,renderObstructionPairs;
        public long activeColliderObstructionPairs,activeRenderObstructionPairs,archivedColliderObstructionPairs,archivedRenderObstructionPairs;
        public List<SiteRecord> sites=new List<SiteRecord>();
        public List<Conflict> conflicts=new List<Conflict>();
        public List<string> errors=new List<string>();
    }
    sealed class BodyGroup {public Transform root;public SiteRecord record;}
    sealed class RoadFace
    {
        public Vector3[] p,prism,edges,axes;
        public Rect bounds;
        public string kind,path;
        public float height,minY,maxY;
    }
    static Report report;
    static readonly List<BodyGroup> bodies=new List<BodyGroup>();
    static readonly List<Rect> interests=new List<Rect>();
    static readonly Dictionary<Vector2Int,List<RoadFace>> roadIndex=new Dictionary<Vector2Int,List<RoadFace>>();
    static readonly Dictionary<string,Conflict> groupedConflicts=new Dictionary<string,Conflict>();
    static GameObject auditRoot;
    static Material fallback;
    static NeonWorldStreamer materials;
    static Scene preview;

    public static void Run()
    {
        try{Export();if(Application.isBatchMode)EditorApplication.Exit(report.completeStaticGeometryPass?0:1);}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void Export()
    {
        if(Application.isPlaying)throw new InvalidOperationException("This entry is an isolated edit-mode static geometry audit");
        NeonMapEditorProjectGuard.Require();
        bool building=NeonExactBuildingLayout.AuditForce,poi=NeonExactPoiLayout.AuditForce,road=NeonExactRoadWorld.AuditForce;
        report=new Report{utc=DateTime.UtcNow.ToString("o"),mapShaBefore=Hash("Assets/Resources/NeonMap/MasterPlan.txt"),sceneShaBefore=Hash(ScenePath),roadBindingsShaBefore=Hash("Assets/Resources/NeonMap/ExactRoadBindings.json")};
        Directory.CreateDirectory(Folder);bodies.Clear();interests.Clear();roadIndex.Clear();groupedConflicts.Clear();
        try
        {
            NeonExactBuildingLayout.AuditForce=true;NeonExactPoiLayout.AuditForce=true;NeonExactRoadWorld.AuditForce=true;
            NeonWorldExpansionPlan.PrepareExactBuildings();
            report.exactSourceRoadLines=NeonExactRoadLayout.Shared.Lines.Count;
            preview=EditorSceneManager.OpenPreviewScene(ScenePath);
            foreach(var root in preview.GetRootGameObjects())if(materials==null)materials=root.GetComponentInChildren<NeonWorldStreamer>(true);
            if(materials==null)throw new InvalidOperationException("Production scene streamer/material context missing");
            fallback=new Material(Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard"));
            auditRoot=new GameObject("TEMP remaining static bodies audit");SceneManager.MoveGameObjectToScene(auditRoot,preview);
            BuildBodies();
            foreach(var body in bodies)
            {
                if(!TryBounds(body.root,out var b)){report.errors.Add(body.record.id+": built group has no real renderer/collider geometry");continue;}
                interests.Add(Rect.MinMaxRect(b.min.x-4,b.min.z-4,b.max.x+4,b.max.z+4));
            }
            if(report.definedDestinations!=5||report.builtDestinations!=5)report.errors.Add("Expected all five real destination groups, defined="+report.definedDestinations+", built="+report.builtDestinations);
            // Do not hardcode native road count: authored additions are part of
            // the current shared source and are built by the same World code.
            BuildActualPublicRoads();Physics.SyncTransforms();
            foreach(var group in bodies)
            {
                Inspect(group);Save();
                Debug.Log("REMAINING BODY AUDIT "+group.record.id+" colliders="+group.record.colliders+" colliderPairs="+group.record.colliderObstructionPairs+" renderPairs="+group.record.renderObstructionPairs);
            }
        }
        catch(Exception e){report.errors.Add(e.ToString());throw;}
        finally
        {
            if(auditRoot!=null)UnityEngine.Object.DestroyImmediate(auditRoot);auditRoot=null;
            if(preview.IsValid())EditorSceneManager.ClosePreviewScene(preview);preview=default;materials=null;
            if(fallback!=null)UnityEngine.Object.DestroyImmediate(fallback);fallback=null;
            NeonExactBuildingLayout.AuditForce=building;NeonExactPoiLayout.AuditForce=poi;NeonExactRoadWorld.AuditForce=road;
            report.mapShaAfter=Hash("Assets/Resources/NeonMap/MasterPlan.txt");report.sceneShaAfter=Hash(ScenePath);
            report.roadBindingsShaAfter=Hash("Assets/Resources/NeonMap/ExactRoadBindings.json");
            report.sceneAndMapUnchanged=report.mapShaBefore==report.mapShaAfter&&report.sceneShaBefore==report.sceneShaAfter&&report.roadBindingsShaBefore==report.roadBindingsShaAfter;
            report.completeStaticGeometryPass=report.sceneAndMapUnchanged&&report.errors.Count==0&&report.unsupportedColliders==0&&report.activeColliderObstructionPairs==0&&report.activeRenderObstructionPairs==0;
            Save();bodies.Clear();interests.Clear();roadIndex.Clear();groupedConflicts.Clear();
        }
        Debug.Log("REMAINING STATIC BODIES "+(report.completeStaticGeometryPass?"PASS":"FAIL")+" destinationGroups="+report.builtDestinations+" frontageGroups="+report.builtRegionalFrontages+" activeColliderPairs="+report.activeColliderObstructionPairs+" activeRenderPairs="+report.activeRenderObstructionPairs+" unsupported="+report.unsupportedColliders+"; no vehicle/build approval");
    }
    static Material Or(Material source)=>source!=null?source:fallback;
    static GameObject Child(string name,Transform parent){var go=new GameObject(name);go.transform.SetParent(parent,false);return go;}
    static object Field(object owner,string name)=>owner.GetType().GetField(name,HiddenInstance)?.GetValue(owner)??throw new MissingFieldException(owner.GetType().FullName,name);
    static void BuildBodies()
    {
        var asm=typeof(OpenWorldLandscape).Assembly;
        var destinations=asm.GetType("NeonDestinations",true);
        var all=(IEnumerable)destinations.GetField("All",HiddenStatic).GetValue(null);
        var destinationBuilder=destinations.GetMethod("BuildChunk",HiddenStatic);
        var destinationRoots=new Dictionary<Vector2Int,GameObject>();
        foreach(var site in all)
        {
            string id=(string)Field(site,"Id"),name=(string)Field(site,"Name");var origin=(Vector3)Field(site,"Origin");
            var cell=(Vector2Int)site.GetType().GetProperty("Cell",HiddenInstance).GetValue(site);
            if(!destinationRoots.TryGetValue(cell,out var holder))
            {
                holder=Child("Destinations "+cell,auditRoot.transform);destinationRoots.Add(cell,holder);
                destinationBuilder.Invoke(null,new object[]{holder.transform,cell.x,cell.y});
            }
            var root=holder.transform.Find(name);
            var record=Record("destination:"+id,name,"NeonDestinations.BuildChunk",Field(site,"Use").ToString(),origin,cell,root!=null);
            report.definedDestinations++;if(root==null){report.errors.Add(record.id+": actual destination builder did not create named root");continue;}
            report.builtDestinations++;bodies.Add(new BodyGroup{root=root,record=record});
        }
        var frontageProperty=typeof(OpenWorldLandscape).GetProperty("Frontages",HiddenStatic);
        var frontages=(IEnumerable)frontageProperty.GetValue(null);
        var frontageRoots=new Dictionary<Vector2Int,GameObject>();
        foreach(var site in frontages)
        {
            string name=(string)Field(site,"Name");float x=(float)Field(site,"RoadX"),z=(float)Field(site,"Station"),side=(float)Field(site,"Side");
            var cell=NeonWorldStreamer.Cell(new Vector3(x+side*16,0,z));
            if(!frontageRoots.TryGetValue(cell,out var holder))
            {
                holder=Child("Regional frontage compound "+cell,auditRoot.transform);frontageRoots.Add(cell,holder);
                OpenWorldLandscape.BuildRegionalFrontages(holder.transform,cell.x,cell.y,Or(materials.buildingMaterial),Or(materials.windowMaterial));
            }
            var root=holder.transform.Find(name);
            var record=Record("regional-frontage:"+name,name,"OpenWorldLandscape.BuildRegionalFrontages",Field(site,"Kind").ToString(),new Vector3(x+side*38,0,z),cell,root!=null);
            report.definedRegionalFrontages++;
            if(root==null){record.omissionReason="Existing production ClearForFrontage rejection; no physical compound is emitted";continue;}
            report.builtRegionalFrontages++;bodies.Add(new BodyGroup{root=root,record=record});
        }
        // Housing links, landscaping, road-edge furniture emitted outside a
        // named compound are also measured, never silently lost by grouping.
        foreach(var pair in frontageRoots)
        {
            var extra=Child("Shared frontage geometry",pair.Value.transform);var move=new List<Transform>();
            foreach(Transform child in pair.Value.transform)
            {
                if(child==extra.transform)continue;bool named=false;foreach(var b in bodies)if(b.root==child){named=true;break;}if(!named)move.Add(child);
            }
            foreach(var child in move)child.SetParent(extra.transform,true);
            if(!TryBounds(extra.transform,out var bounds))continue;
            var r=Record("regional-shared:"+pair.Key.x+":"+pair.Key.y,"Regional shared geometry "+pair.Key,"OpenWorldLandscape.BuildRegionalFrontages","Shared links and furniture",bounds.center,pair.Key,true);
            bodies.Add(new BodyGroup{root=extra.transform,record=r});
        }
    }
    static SiteRecord Record(string id,string name,string owner,string kind,Vector3 origin,Vector2Int cell,bool built)
    {
        var r=new SiteRecord{id=id,name=name,owner=owner,kind=kind,origin=origin,cellX=cell.x,cellZ=cell.y,built=built,streamsChunk=NeonWorldBounds.StreamsChunk(cell.x,cell.y),centerPlayable=NeonWorldBounds.Playable(origin)};
        report.sites.Add(r);if(built){if(r.streamsChunk)report.activeBuiltSites++;else report.archivedBuiltSites++;}return r;
    }
    static bool TryBounds(Transform root,out Bounds bounds)
    {
        bool found=false;bounds=default;
        foreach(var r in root.GetComponentsInChildren<Renderer>(true))if(r.gameObject.activeInHierarchy){if(!found)bounds=r.bounds;else bounds.Encapsulate(r.bounds);found=true;}
        foreach(var c in root.GetComponentsInChildren<Collider>(true))if(c.enabled&&c.gameObject.activeInHierarchy&&!c.isTrigger){if(!found)bounds=c.bounds;else bounds.Encapsulate(c.bounds);found=true;}
        return found;
    }
    static void BuildActualPublicRoads()
    {
        var cells=new HashSet<Vector2Int>();foreach(var b in interests)
            for(int z=Coord(b.yMin);z<=Coord(b.yMax);z++)for(int x=Coord(b.xMin);x<=Coord(b.xMax);x++)if(x>=0&&x<10&&z>=0&&z<10)cells.Add(new Vector2Int(x,z));
        var ordered=new List<Vector2Int>(cells);ordered.Sort((a,b)=>a.y!=b.y?a.y.CompareTo(b.y):a.x.CompareTo(b.x));
        var expansionRoad=typeof(OpenWorldLandscape).GetMethod("ExpansionRoad",HiddenStatic);
        foreach(var cell in ordered)
        {
            var holder=Child("Actual public road chunk "+cell,auditRoot.transform);
            try
            {
                NeonOpenWorldRoads.BuildChunk(holder.transform,cell.x,cell.y,NeonRoadSurface.Shared,NeonRoadSurface.WhitePaint);
                if(!NeonMapRebuildMode.Enabled)
                {
                    NeonPhase5A3ResidentialRoads.BuildChunk(holder.transform,cell.x,cell.y,NeonRoadSurface.Shared,Or(materials.cityConcreteMaterial),NeonRoadSurface.WhitePaint);
                    if(cell.x==NeonPhase5AIntegration.ChunkX&&cell.y==NeonPhase5AIntegration.ChunkZ)
                        NeonPhase5ARoadMeshes.Build(NeonPhase5AIntegration.PilotNetwork,holder.transform,NeonRoadSurface.Shared,Or(materials.cityConcreteMaterial),NeonRoadSurface.WhitePaint,true);
                    var work=NeonExactRoadWorld.Build(holder.transform,cell.x,cell.y);try{while(work.MoveNext()){}}finally{(work as IDisposable)?.Dispose();}
                    foreach(var r in NeonWorldExpansionPlan.ForCell(cell.x,cell.y).roads)if(!r.masterPlan)expansionRoad.Invoke(null,new object[]{holder.transform,r});
                }
                NeonExactRoadWorld.OpenLegacySurfaces(holder.transform);
                foreach(var collider in holder.GetComponentsInChildren<MeshCollider>(true))
                {
                    if(!collider.enabled||collider.isTrigger||collider.sharedMesh==null||!collider.gameObject.activeInHierarchy)continue;
                    bool sidewalk=IsSidewalk(collider.name),asphalt=IsAsphalt(collider);
                    if(!asphalt&&!sidewalk)continue;
                    ReadMesh(collider.sharedMesh,collider.transform,out var v,out var t);report.roadMeshColliders++;
                    for(int i=0;i+2<t.Length;i+=3)AddRoad(new[]{v[t[i]],v[t[i+1]],v[t[i+2]]},sidewalk?"sidewalk":"asphalt",PathOf(collider.transform));
                }
                report.roadChunks++;Debug.Log("REMAINING BODY actual road chunk "+cell+"; indexed asphalt="+report.asphaltTriangles+" sidewalk="+report.sidewalkTriangles);
            }
            finally{UnityEngine.Object.DestroyImmediate(holder);}
        }
        if(report.asphaltTriangles==0)report.errors.Add("No actual public asphalt triangles near emitted bodies");
    }
    static int Coord(float value)=>Mathf.FloorToInt((value+5000)/1000);
    static bool IsAsphalt(MeshCollider c)
    {
        if(c.name==NeonExactRoadWorld.AsphaltName||c.name=="Infill asphalt")return true;
        var renderer=c.GetComponent<Renderer>();if(renderer==null)return false;
        foreach(var material in renderer.sharedMaterials)if(material==NeonRoadSurface.Shared)return true;return false;
    }
    static bool IsSidewalk(string n)=>NeonLandscapeSurface.IsPavement(n)||n=="Right sidewalk"||n=="Left sidewalk"||n=="Left sidewalk south"||n=="Left sidewalk north"||n=="City40 Metric jointed sidewalks"||n=="Phase 5A3 residential sidewalks"||n=="Central avenue footways"||n=="Central avenue curb stones"||n=="Infill footways"||n=="Infill kerbs";
    static void AddRoad(Vector3[] p,string kind,string path)
    {
        // A road prism needs an actual area in XZ. Vertical kerb sides are
        // not walkable surface triangles and cannot define a clearance area.
        if(Mathf.Abs(Vector3.Cross(p[1]-p[0],p[2]-p[0]).y)<1e-7f)return;
        var bounds=BoundsXZ(p);bool near=false;foreach(var interest in interests)if(Overlap(bounds,interest)){near=true;break;}if(!near)return;
        var r=new RoadFace{p=p,bounds=bounds,kind=kind,path=path,height=kind=="asphalt"?AsphaltClearance:SidewalkClearance,minY=Mathf.Min(p[0].y,p[1].y,p[2].y),maxY=Mathf.Max(p[0].y,p[1].y,p[2].y)};
        r.prism=new Vector3[6];for(int i=0;i<3;i++){r.prism[i]=p[i]+Vector3.up*SurfaceTolerance;r.prism[i+3]=p[i]+Vector3.up*r.height;}
        r.edges=new[]{p[1]-p[0],p[2]-p[1],p[0]-p[2],Vector3.up};
        r.axes=new[]{Vector3.Cross(r.edges[0],r.edges[1]),Vector3.Cross(r.edges[0],Vector3.up),Vector3.Cross(r.edges[1],Vector3.up),Vector3.Cross(r.edges[2],Vector3.up)};
        foreach(var key in Cells(bounds)){if(!roadIndex.TryGetValue(key,out var list))roadIndex.Add(key,list=new List<RoadFace>());list.Add(r);}
        if(kind=="asphalt")report.asphaltTriangles++;else report.sidewalkTriangles++;
    }
    static void Inspect(BodyGroup group)
    {
        var r=group.record;
        foreach(var c in group.root.GetComponentsInChildren<Collider>(true))
        {
            if(!c.enabled||!c.gameObject.activeInHierarchy||c.isTrigger)continue;r.colliders++;report.colliders++;
            if(c.attachedRigidbody!=null){r.dynamicColliders++;report.dynamicColliders++;}
            if(c is BoxCollider box)
            {
                var p=BoxCorners(box);var edges=new[]{p[1]-p[0],p[2]-p[0],p[4]-p[0]};var faces=new[]{Vector3.Cross(edges[0],edges[1]),Vector3.Cross(edges[0],edges[2]),Vector3.Cross(edges[1],edges[2])};
                TestShape(group,PathOf(c.transform),"BoxCollider","",p,edges,faces,true);
            }
            else if(c is MeshCollider mesh&&mesh.sharedMesh!=null)InspectMesh(group,mesh.sharedMesh,mesh.transform,"MeshCollider",true);
            else if(c is SphereCollider sphere)InspectSphere(group,sphere);
            else if(c is CapsuleCollider capsule)InspectCapsule(group,capsule);
            else{r.unsupportedColliders++;report.unsupportedColliders++;report.errors.Add(r.id+": unsupported actual collider "+c.GetType().Name+" at "+PathOf(c.transform));}
        }
        foreach(var filter in group.root.GetComponentsInChildren<MeshFilter>(true))
        {
            var renderer=filter.GetComponent<Renderer>();if(filter.sharedMesh==null||renderer==null||!renderer.enabled||!filter.gameObject.activeInHierarchy)continue;
            InspectMesh(group,filter.sharedMesh,filter.transform,"Rendered MeshFilter",false);
        }
        foreach(var renderer in group.root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if(!renderer.enabled||!renderer.gameObject.activeInHierarchy||renderer.sharedMesh==null)continue;
            var mesh=new Mesh();try{renderer.BakeMesh(mesh);InspectMesh(group,mesh,renderer.transform,"Rendered baked SkinnedMeshRenderer",false);}finally{UnityEngine.Object.DestroyImmediate(mesh);}
        }
    }
    static void InspectMesh(BodyGroup group,Mesh mesh,Transform transform,string geometry,bool collider)
    {
        ReadMesh(mesh,transform,out var v,out var t);string path=PathOf(transform),material="";var renderer=transform.GetComponent<Renderer>();
        if(renderer!=null){var names=new List<string>();foreach(var m in renderer.sharedMaterials)if(m!=null)names.Add(m.name);material=string.Join(" | ",names);}
        if(!collider){group.record.renderMeshes++;report.renderMeshes++;}
        for(int i=0;i+2<t.Length;i+=3)
        {
            if(collider){group.record.colliderTriangles++;report.colliderTriangles++;}else{group.record.renderTriangles++;report.renderTriangles++;}
            var p=new[]{v[t[i]],v[t[i+1]],v[t[i+2]]};var e=new[]{p[1]-p[0],p[2]-p[1],p[0]-p[2]};
            TestShape(group,path,geometry,material,p,e,new[]{Vector3.Cross(e[0],e[1])},collider);
        }
    }
    static void TestShape(BodyGroup group,string path,string geometry,string material,Vector3[] shape,Vector3[] edges,Vector3[] faceAxes,bool collider)
    {
        var bounds=BoundsXZ(shape);float low=float.PositiveInfinity,high=float.NegativeInfinity;foreach(var p in shape){low=Mathf.Min(low,p.y);high=Mathf.Max(high,p.y);}
        Vector3[] hull=null;
        foreach(var road in Query(bounds))
        {
            if(hull==null)hull=HullXZ(shape);if(!OverlapXZ(road.p,hull))continue;
            group.record.projectionPairs++;report.projectionPairs++;
            if(high<=road.minY+SurfaceTolerance){group.record.supportPairs++;report.supportPairs++;continue;}
            bool separated=low>road.maxY+road.height;
            if(!separated)foreach(var axis in road.axes)if(Separated(road.prism,shape,axis)){separated=true;break;}
            if(!separated)foreach(var axis in faceAxes)if(Separated(road.prism,shape,axis)){separated=true;break;}
            if(!separated)foreach(var a in road.edges){foreach(var b in edges)if(Separated(road.prism,shape,Vector3.Cross(a,b))){separated=true;break;}if(separated)break;}
            if(separated){group.record.separateHeightPairs++;report.separateHeightPairs++;continue;}
            var at=OverlapWitness(road,hull);
            var shapeWitness=shape.Length==3?ClosestTriangle(at+Vector3.up*SurfaceTolerance,shape[0],shape[1],shape[2]):new Vector3(at.x,Mathf.Clamp(at.y+SurfaceTolerance,low,high),at.z);
            Obstruction(group,path,geometry,material,road,at,shapeWitness,low,high,collider);
        }
    }
    static void InspectSphere(BodyGroup group,SphereCollider c)
    {
        var scale=c.transform.lossyScale;float radius=c.radius*Mathf.Max(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z));
        Vector3 center=c.transform.TransformPoint(c.center);TestRound(group,c,center,center,radius,"SphereCollider");
    }
    static void InspectCapsule(BodyGroup group,CapsuleCollider c)
    {
        var scale=c.transform.lossyScale;var axis=c.direction==0?Vector3.right:c.direction==1?Vector3.up:Vector3.forward;
        float axial=Mathf.Abs(c.direction==0?scale.x:c.direction==1?scale.y:scale.z);
        float perpendicular=c.direction==0?Mathf.Max(Mathf.Abs(scale.y),Mathf.Abs(scale.z)):c.direction==1?Mathf.Max(Mathf.Abs(scale.x),Mathf.Abs(scale.z)):Mathf.Max(Mathf.Abs(scale.x),Mathf.Abs(scale.y));
        float radius=c.radius*perpendicular,half=Mathf.Max(0,c.height*axial*.5f-radius);Vector3 center=c.transform.TransformPoint(c.center),delta=c.transform.TransformDirection(axis).normalized*half;
        TestRound(group,c,center-delta,center+delta,radius,"CapsuleCollider");
    }
    static readonly int[] PrismTriangles={0,2,1,3,4,5,0,1,4,0,4,3,1,2,5,1,5,4,2,0,3,2,3,5};
    static void TestRound(BodyGroup group,Collider c,Vector3 a,Vector3 b,float radius,string geometry)
    {
        Rect bounds=Rect.MinMaxRect(Mathf.Min(a.x,b.x)-radius,Mathf.Min(a.z,b.z)-radius,Mathf.Max(a.x,b.x)+radius,Mathf.Max(a.z,b.z)+radius);
        foreach(var road in Query(bounds))
        {
            group.record.projectionPairs++;report.projectionPairs++;float low=Mathf.Min(a.y,b.y)-radius,high=Mathf.Max(a.y,b.y)+radius;
            if(high<=road.minY+SurfaceTolerance){group.record.supportPairs++;report.supportPairs++;continue;}
            float distance=InsidePrism(a,road)||InsidePrism(b,road)?0:float.PositiveInfinity;
            for(int i=0;i<PrismTriangles.Length&&distance>radius*radius;i+=3)
                distance=Mathf.Min(distance,SegmentTriangleDistanceSquared(a,b,road.prism[PrismTriangles[i]],road.prism[PrismTriangles[i+1]],road.prism[PrismTriangles[i+2]]));
            if(distance>radius*radius){group.record.separateHeightPairs++;report.separateHeightPairs++;continue;}
            var at=OverlapWitness(road,new[]{a,b});
            Obstruction(group,PathOf(c.transform),geometry,"",road,at,(a+b)*.5f,low,high,true);
        }
    }
    static bool InsidePrism(Vector3 p,RoadFace road)
    {
        if(!PointTriangleXZ(p,road.p))return false;Vector3 n=Vector3.Cross(road.p[1]-road.p[0],road.p[2]-road.p[0]);if(Mathf.Abs(n.y)<1e-12f)return false;
        float y=road.p[0].y-(n.x*(p.x-road.p[0].x)+n.z*(p.z-road.p[0].z))/n.y;return p.y>=y+SurfaceTolerance&&p.y<=y+road.height;
    }
    static bool PointTriangleXZ(Vector3 p,Vector3[] t)
    {
        float Cross(Vector3 a,Vector3 b,Vector3 q)=>(b.x-a.x)*(q.z-a.z)-(b.z-a.z)*(q.x-a.x);
        float a=Cross(t[0],t[1],p),b=Cross(t[1],t[2],p),c=Cross(t[2],t[0],p);return(a>=0&&b>=0&&c>=0)||(a<=0&&b<=0&&c<=0);
    }
    static float SegmentTriangleDistanceSquared(Vector3 a,Vector3 b,Vector3 p,Vector3 q,Vector3 r)
    {
        Vector3 n=Vector3.Cross(q-p,r-p),d=b-a;float denominator=Vector3.Dot(n,d);
        if(Mathf.Abs(denominator)>1e-10f){float t=Vector3.Dot(n,p-a)/denominator;if(t>=0&&t<=1){Vector3 hit=a+d*t;if((ClosestTriangle(hit,p,q,r)-hit).sqrMagnitude<1e-9f)return 0;}}
        float distance=Mathf.Min((a-ClosestTriangle(a,p,q,r)).sqrMagnitude,(b-ClosestTriangle(b,p,q,r)).sqrMagnitude);
        return Mathf.Min(distance,SegmentSegmentDistanceSquared(a,b,p,q),SegmentSegmentDistanceSquared(a,b,q,r),SegmentSegmentDistanceSquared(a,b,r,p));
    }
    static Vector3 ClosestTriangle(Vector3 p,Vector3 a,Vector3 b,Vector3 c)
    {
        Vector3 ab=b-a,ac=c-a,ap=p-a;float d1=Vector3.Dot(ab,ap),d2=Vector3.Dot(ac,ap);if(d1<=0&&d2<=0)return a;
        Vector3 bp=p-b;float d3=Vector3.Dot(ab,bp),d4=Vector3.Dot(ac,bp);if(d3>=0&&d4<=d3)return b;
        float vc=d1*d4-d3*d2;if(vc<=0&&d1>=0&&d3<=0)return a+ab*(d1/(d1-d3));
        Vector3 cp=p-c;float d5=Vector3.Dot(ab,cp),d6=Vector3.Dot(ac,cp);if(d6>=0&&d5<=d6)return c;
        float vb=d5*d2-d1*d6;if(vb<=0&&d2>=0&&d6<=0)return a+ac*(d2/(d2-d6));
        float va=d3*d6-d5*d4;if(va<=0&&d4-d3>=0&&d5-d6>=0)return b+(c-b)*((d4-d3)/((d4-d3)+(d5-d6)));
        float sum=va+vb+vc;if(Mathf.Abs(sum)<1e-18f)return a;return a+ab*(vb/sum)+ac*(vc/sum);
    }
    static float SegmentSegmentDistanceSquared(Vector3 p1,Vector3 q1,Vector3 p2,Vector3 q2)
    {
        Vector3 d1=q1-p1,d2=q2-p2,r=p1-p2;float a=Vector3.Dot(d1,d1),e=Vector3.Dot(d2,d2),f=Vector3.Dot(d2,r),s,t;
        if(a<=1e-12f&&e<=1e-12f)return r.sqrMagnitude;
        if(a<=1e-12f){s=0;t=Mathf.Clamp01(f/e);}else
        {float c=Vector3.Dot(d1,r);if(e<=1e-12f){t=0;s=Mathf.Clamp01(-c/a);}else{float b=Vector3.Dot(d1,d2),denominator=a*e-b*b;s=denominator!=0?Mathf.Clamp01((b*f-c*e)/denominator):0;t=(b*s+f)/e;if(t<0){t=0;s=Mathf.Clamp01(-c/a);}else if(t>1){t=1;s=Mathf.Clamp01((b-c)/a);}}}
        return(p1+d1*s-p2-d2*t).sqrMagnitude;
    }
    static Vector3 OverlapWitness(RoadFace road,Vector3[] hull)
    {
        var points=new List<Vector3>();
        foreach(var p in hull)if(PointTriangleXZ(p,road.p))points.Add(new Vector3(p.x,0,p.z));
        foreach(var p in road.p)if(InsideConvexXZ(p,hull))points.Add(new Vector3(p.x,0,p.z));
        for(int i=0;i<3;i++)for(int j=0;j<hull.Length;j++)
        {
            var a=road.p[i];var b=road.p[(i+1)%3];var c=hull[j];var d=hull[(j+1)%hull.Length];
            float ux=b.x-a.x,uz=b.z-a.z,vx=d.x-c.x,vz=d.z-c.z,denominator=ux*vz-uz*vx;
            if(Mathf.Abs(denominator)<1e-10f)continue;
            float t=((c.x-a.x)*vz-(c.z-a.z)*vx)/denominator,s=((c.x-a.x)*uz-(c.z-a.z)*ux)/denominator;
            if(t>=-.00001f&&t<=1.00001f&&s>=-.00001f&&s<=1.00001f)points.Add(new Vector3(a.x+ux*Mathf.Clamp01(t),0,a.z+uz*Mathf.Clamp01(t)));
        }
        Vector3 at=Vector3.zero;
        if(points.Count>0){foreach(var p in points)at+=p;at/=points.Count;}
        else
        {
            var a=new Vector3(road.p[0].x,0,road.p[0].z);var b=new Vector3(road.p[1].x,0,road.p[1].z);var c=new Vector3(road.p[2].x,0,road.p[2].z);
            at=ClosestTriangle(new Vector3(hull[0].x,0,hull[0].z),a,b,c);
        }
        Vector3 normal=Vector3.Cross(road.p[1]-road.p[0],road.p[2]-road.p[0]);
        at.y=road.p[0].y-(normal.x*(at.x-road.p[0].x)+normal.z*(at.z-road.p[0].z))/normal.y;return at;
    }
    static bool InsideConvexXZ(Vector3 p,Vector3[] polygon)
    {
        if(polygon.Length==0)return false;
        if(polygon.Length==1)return Mathf.Abs(p.x-polygon[0].x)<.00001f&&Mathf.Abs(p.z-polygon[0].z)<.00001f;
        if(polygon.Length==2)
        {
            Vector2 a=new Vector2(polygon[0].x,polygon[0].z),d=new Vector2(polygon[1].x,polygon[1].z)-a,q=new Vector2(p.x,p.z)-a;
            float t=Vector2.Dot(q,d)/Mathf.Max(1e-12f,d.sqrMagnitude);return t>=0&&t<=1&&(q-d*t).sqrMagnitude<1e-10f;
        }
        bool positive=false,negative=false;for(int i=0;i<polygon.Length;i++)
        {var a=polygon[i];var b=polygon[(i+1)%polygon.Length];float cross=(b.x-a.x)*(p.z-a.z)-(b.z-a.z)*(p.x-a.x);positive|=cross>.00001f;negative|=cross<-.00001f;if(positive&&negative)return false;}return true;
    }
    static void Obstruction(BodyGroup group,string path,string geometry,string material,RoadFace road,Vector3 at,Vector3 witness,float low,float high,bool collider)
    {
        bool active=group.record.streamsChunk&&NeonWorldBounds.Playable(at);
        if(collider){group.record.colliderObstructionPairs++;report.colliderObstructionPairs++;if(active)report.activeColliderObstructionPairs++;else report.archivedColliderObstructionPairs++;}
        else{group.record.renderObstructionPairs++;report.renderObstructionPairs++;if(active)report.activeRenderObstructionPairs++;else report.archivedRenderObstructionPairs++;}
        string key=group.record.id+"\n"+path+"\n"+geometry+"\n"+road.kind+"\n"+road.path+"\n"+active;
        if(!groupedConflicts.TryGetValue(key,out var conflict))
        {
            conflict=new Conflict{siteId=group.record.id,ownerPath=path,geometry=geometry,material=material,roadKind=road.kind,roadPath=road.path,active=active,roadWitness=at,shapeWitness=witness,roadY=at.y,minimumShapeY=low,maximumShapeY=high,clearanceHeight=road.height};
            groupedConflicts.Add(key,conflict);report.conflicts.Add(conflict);
        }
        conflict.occurrences++;
    }
    static bool Overlap(Rect a,Rect b)=>a.xMin<=b.xMax&&a.xMax>=b.xMin&&a.yMin<=b.yMax&&a.yMax>=b.yMin;
    static IEnumerable<Vector2Int> Cells(Rect b){for(int z=Mathf.FloorToInt(b.yMin/32);z<=Mathf.FloorToInt(b.yMax/32);z++)for(int x=Mathf.FloorToInt(b.xMin/32);x<=Mathf.FloorToInt(b.xMax/32);x++)yield return new Vector2Int(x,z);}
    static IEnumerable<RoadFace> Query(Rect b){var seen=new HashSet<RoadFace>();foreach(var cell in Cells(b))if(roadIndex.TryGetValue(cell,out var list))foreach(var road in list)if(Overlap(road.bounds,b)&&seen.Add(road))yield return road;}
    static bool Separated(Vector3[] a,Vector3[] b,Vector3 axis)
    {
        if(axis.sqrMagnitude<1e-14f)return false;axis.Normalize();float amin=float.PositiveInfinity,amax=float.NegativeInfinity,bmin=float.PositiveInfinity,bmax=float.NegativeInfinity;
        foreach(var p in a){float d=Vector3.Dot(p,axis);amin=Mathf.Min(amin,d);amax=Mathf.Max(amax,d);}foreach(var p in b){float d=Vector3.Dot(p,axis);bmin=Mathf.Min(bmin,d);bmax=Mathf.Max(bmax,d);}return amax<bmin-.00001f||bmax<amin-.00001f;
    }
    static bool OverlapXZ(Vector3[] a,Vector3[] b)
    {
        if(a.Length==0||b.Length==0)return false;
        foreach(var poly in new[]{a,b})for(int i=0;i<poly.Length;i++){var edge=poly[(i+1)%poly.Length]-poly[i];if(Separated(a,b,new Vector3(-edge.z,0,edge.x)))return false;}return true;
    }
    static Vector3[] HullXZ(Vector3[] source)
    {
        var sorted=new List<Vector3>();foreach(var p in source)sorted.Add(new Vector3(p.x,0,p.z));sorted.Sort((a,b)=>a.x!=b.x?a.x.CompareTo(b.x):a.z.CompareTo(b.z));
        var unique=new List<Vector3>();foreach(var p in sorted)if(unique.Count==0||p.x!=unique[unique.Count-1].x||p.z!=unique[unique.Count-1].z)unique.Add(p);if(unique.Count<=2)return unique.ToArray();
        float Cross(Vector3 a,Vector3 b,Vector3 c)=>(b.x-a.x)*(c.z-a.z)-(b.z-a.z)*(c.x-a.x);
        var h=new List<Vector3>();foreach(var p in unique){while(h.Count>=2&&Cross(h[h.Count-2],h[h.Count-1],p)<=0)h.RemoveAt(h.Count-1);h.Add(p);}int lower=h.Count;
        for(int i=unique.Count-2;i>=0;i--){var p=unique[i];while(h.Count>lower&&Cross(h[h.Count-2],h[h.Count-1],p)<=0)h.RemoveAt(h.Count-1);h.Add(p);}h.RemoveAt(h.Count-1);return h.ToArray();
    }
    static Vector3[] BoxCorners(BoxCollider box){var p=new Vector3[8];for(int i=0;i<8;i++)p[i]=box.transform.TransformPoint(box.center+Vector3.Scale(box.size*.5f,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));return p;}
    static Rect BoundsXZ(Vector3[] p){float x0=float.PositiveInfinity,z0=x0,x1=float.NegativeInfinity,z1=x1;foreach(var v in p){x0=Mathf.Min(x0,v.x);z0=Mathf.Min(z0,v.z);x1=Mathf.Max(x1,v.x);z1=Mathf.Max(z1,v.z);}return Rect.MinMaxRect(x0,z0,x1,z1);}
    static string PathOf(Transform t){var names=new List<string>();for(;t!=null&&t!=auditRoot?.transform;t=t.parent)names.Add(t.name);names.Reverse();return string.Join("/",names);}
    static void ReadMesh(Mesh mesh,Transform transform,out Vector3[] v,out int[] t)=>NeonExactPoiPlayModeAudit.ReadWorldMesh(mesh,transform,out v,out t);
    static string Hash(string path){using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static void Save()
    {
        File.WriteAllText(Path.Combine(Folder,"Destinations-Regionalfrontagen-Istgeometrie.json"),JsonUtility.ToJson(report,true),new UTF8Encoding(false));
        var text=new StringBuilder();text.AppendLine("Zusätzliche feste Baukörper: tatsächlicher Straßenfreiraum");text.AppendLine("UTC: "+report.utc);
        text.AppendLine("Destinations definiert/gebaut: "+report.definedDestinations+"/"+report.builtDestinations+"; Regionalfrontagen definiert/gebaut: "+report.definedRegionalFrontages+"/"+report.builtRegionalFrontages);
        text.AppendLine("Aktive gebaute Gruppen: "+report.activeBuiltSites+"; archivierte außerhalb spielbarer/gestreamter Bereiche: "+report.archivedBuiltSites);
        text.AppendLine("Echte Straßenchunks: "+report.roadChunks+"; MeshCollider: "+report.roadMeshColliders+"; relevante Asphalt-/Gehwegdreiecke: "+report.asphaltTriangles+"/"+report.sidewalkTriangles);
        text.AppendLine("Objektcollider: "+report.colliders+"; Collidermesh-Dreiecke: "+report.colliderTriangles+"; Rendermeshes/-dreiecke: "+report.renderMeshes+"/"+report.renderTriangles);
        text.AppendLine("Reale 3D-Hindernispaare aktiv Collider/Renderer: "+report.activeColliderObstructionPairs+"/"+report.activeRenderObstructionPairs+"; archiviert: "+report.archivedColliderObstructionPairs+"/"+report.archivedRenderObstructionPairs);
        text.AppendLine("Projektionspaare: "+report.projectionPairs+"; unterhalb Straßenoberfläche: "+report.supportPairs+"; durch echte Höhe/3D-SAT getrennt: "+report.separateHeightPairs+"; ungeprüfte Collidertypen: "+report.unsupportedColliders);
        text.AppendLine("Statische Ist-Geometrie bestanden: "+report.completeStaticGeometryPass+"; Szene/Karte unverändert: "+report.sceneAndMapUnchanged+". Keine Fahr-/Windows-/FPS-Freigabe.");
        text.AppendLine("Editor-Produktionsbuilder: später im Spiel nachgeladene Ausstellungsfahrzeuge, Verkäufer und laufender Verkehr bleiben separat zu prüfen.");
        foreach(var site in report.sites)if(!site.built)text.AppendLine("NICHT EMITTIERT | "+site.id+" | "+site.omissionReason);
        foreach(var c in report.conflicts)text.AppendLine((c.active?"AKTIV":"ARCHIV")+" | "+c.siteId+" | "+c.geometry+" | "+c.ownerPath+" | "+c.roadKind+" | "+c.roadPath+" | Paare "+c.occurrences+" | Straße "+c.roadWitness+" | Objekt "+c.shapeWitness);
        foreach(var e in report.errors)text.AppendLine("FEHLER | "+e);File.WriteAllText(Path.Combine(Folder,"Destinations-Regionalfrontagen-Istgeometrie.txt"),text.ToString(),new UTF8Encoding(false));
    }
}
#endif
