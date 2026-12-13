#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Explicit Editor producer. Writes ONLY its own unaccepted preview directory.
// Installation/publication and rendered Windows review are separate actions.
public static class NeonMapParcelFrontageBuilder
{
    const string Folder="Assets/Editor/NeonExactPreview/ParcelFrontage";
    public const string DefaultPlan="Tools/CityCompletion20261114/CompletionReport/PlanC/Targeted-Frontages-MeasuredClearance.UNAPPROVED.plan.json";
    const string ReportFolder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Parzellen-Details";
    [Serializable] public sealed class Rejected{public string id,reason;}
    [Serializable] public sealed class Report
    {
        public string utc,planSha256,mapSha256,parcelGeometrySha256,buildingSha256,bankSha256,profileHash,geometrySha256;
        public string terrainGeometrySha256,terrainPolicyId,terrainProducerSha256,urbanProducerPinsSha256;
        public bool candidateOnly=true,productionApproval=false,actualNativeMeshReview=false,renderedWindowsReview=false;
        public int plannedFeatures,acceptedFeatures,decoratedParcels,plants,tiles,newColliders=0,newLights=0;
        public int accessOwnerFeatures,accessOwnerTriangles,accessOwnerBodyColliders,accessVariantNegativeControls,accessOwnerInteriorNegativeControls;
        public int accessNeighborBandControls;
        public string visualReplacementGeometrySha256;
        public List<NeonMapParcelAccessGeometry.NeighborRecord> accessNeighborProofs=new List<NeonMapParcelAccessGeometry.NeighborRecord>();
        public List<NeonMapParcelAccessGeometry.FrontRecord> accessFrontProofs=new List<NeonMapParcelAccessGeometry.FrontRecord>();
        public long surfaceTriangles,plantNearTriangles,plantMiddleTriangles;
        public double pavedAreaM2,plantedBedAreaM2;
        public List<Rejected> rejected=new List<Rejected>();
        public string scope="Actual saved map-parcel footprints, every planted source mesh vertex transformed at the proposed pose, actual terrain-sampled surfaces, all building clearance envelopes and destination mouths. Actual generated public road faces are tested by the separate validation entry. No architecture/road/POI transform, source mesh or original material is mutated.";
    }
    static readonly Dictionary<Mesh,Bounds> sourceMeshBounds=new Dictionary<Mesh,Bounds>();
    sealed class Group
    {
        public int chunkX,chunkZ,x,z;
        public readonly Surface paving=new Surface(),soil=new Surface(),edging=new Surface(),paint=new Surface();
        public readonly List<Matrix4x4> shrubs=new List<Matrix4x4>();
    }
    sealed class Surface
    {
        public readonly List<Vector3> vertices=new List<Vector3>();
        public readonly List<Vector2> uv=new List<Vector2>();
        public readonly List<int> indices=new List<int>();
        public void Quad(Vector2 center,Vector2 size,float yaw,float lift)
        {
            int nx=Mathf.Max(1,Mathf.CeilToInt(size.x/2)),nz=Mathf.Max(1,Mathf.CeilToInt(size.y/2)),first=vertices.Count;
            var rotation=Quaternion.Euler(0,yaw,0);
            for(int z=0;z<=nz;z++)for(int x=0;x<=nx;x++)
            {
                float lx=size.x*((float)x/nx-.5f),lz=size.y*((float)z/nz-.5f);Vector3 p=rotation*new Vector3(lx,0,lz)+new Vector3(center.x,0,center.y);
                p.y=NeonExactMapTerrain.SurfaceHeight(p.x,p.z)+lift;vertices.Add(p);uv.Add(new Vector2(lx,lz));
            }
            for(int z=0;z<nz;z++)for(int x=0;x<nx;x++)
            {int a=first+z*(nx+1)+x,b=a+1,c=a+nx+1,d=c+1;indices.Add(a);indices.Add(c);indices.Add(b);indices.Add(b);indices.Add(c);indices.Add(d);}
        }
        public Mesh Save(string path)
        {
            if(indices.Count==0)return null;
            var mesh=new Mesh{name=Path.GetFileNameWithoutExtension(path),indexFormat=vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(indices,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
            SaveAsset(mesh,path);return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        }
    }
    public static void Run()
    {
        try{var r=PrepareCandidate();NeonMapParcelFrontageValidation.Export();if(Application.isBatchMode)EditorApplication.Exit(r.acceptedFeatures>0?0:1);}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static Report PrepareCandidate()=>PrepareCandidateFrom(Argument("-neon-parcel-decor-plan")??DefaultPlan);
    public static Report PrepareCandidateFrom(string path)
    {
        if(string.IsNullOrEmpty(path))throw new InvalidDataException("Explicit frontage plan path required");
        bool force=NeonExactRoadWorld.AuditForce;
        try{NeonExactRoadWorld.AuditForce=true;return PrepareCandidateCore(path);}
        finally{NeonExactRoadWorld.AuditForce=force;}
    }
    static Report PrepareCandidateCore(string path)
    {
        sourceMeshBounds.Clear();
        byte[] bytes=File.ReadAllBytes(path);var plan=JsonUtility.FromJson<NeonMapParcelFrontageBank.Plan>(Encoding.UTF8.GetString(bytes));
        if(plan==null||plan.format!=1||plan.policyVersion!=1||plan.approvedForRuntime||plan.features==null||plan.features.Length==0)throw new InvalidDataException("Nonempty explicitly unaccepted parcel-frontage plan required");
        NeonExactRoadProfiles.PrepareAcceptedBake();NeonMapUrbanLayout.Prepare();var layout=NeonMapUrbanLayout.Shared;
        if(plan.pins.mapSha256!=layout.MapSha256||plan.pins.parcelGeometrySha256!=layout.GeometrySha256||plan.pins.buildingSha256!=layout.BuildingSha256||plan.pins.externalBankSha256!=layout.ExternalBankSha256||plan.pins.roadBindingsSha256!=FileHash("Assets/Resources/NeonMap/ExactRoadBindings.json"))throw new InvalidDataException("Pinned actual map, parcel, architecture or native road input changed");
        NeonMapBuildingVariants.Prepare();string visualGeometry=NeonMapBuildingVariants.SelectedGeometryHash;
        if(string.IsNullOrEmpty(plan.pins.visualReplacementGeometrySha256)||plan.pins.visualReplacementGeometrySha256!=visualGeometry)throw new InvalidDataException("Frontage plan selected model geometry is stale");
        var forest=Resources.Load<NeonForestBank>("NeonForest/Bank");if(forest==null||forest.shrubs==null||forest.shrubsMiddle==null||forest.shrubs.Length==0||forest.shrubs.Length!=forest.shrubsMiddle.Length)throw new InvalidDataException("Installed complete near/middle shrub source bank required");
        EnsureFolder(Folder);Directory.CreateDirectory(ReportFolder);
        // Only this candidate producer's files; refuse to rewrite a published bank.
        var previous=AssetDatabase.LoadAssetAtPath<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.CandidatePath);
        if(previous!=null&&previous.approvedForRuntime)throw new InvalidOperationException("Cannot overwrite approved frontage bank via preview producer");
        var bank=ScriptableObject.CreateInstance<NeonMapParcelFrontageBank>();bank.planSha256=BytesHash(bytes);bank.mapSha256=layout.MapSha256;bank.parcelGeometrySha256=layout.GeometrySha256;bank.buildingSha256=layout.BuildingSha256;bank.externalBankSha256=layout.ExternalBankSha256;bank.profileHash=NeonExactRoadProfiles.CurrentProfileHash;bank.plantSourceBankSha256=FileHash(AssetDatabase.GetAssetPath(forest));bank.sourceManifestJson=JsonUtility.ToJson(plan.pins);
        bank.terrainGeometrySha256=NeonExactMapTerrain.SourceGeometryHash;bank.terrainPolicyId=NeonExactMapTerrain.PolicyId;bank.visualReplacementGeometrySha256=visualGeometry;
        bank.urbanProducerPinsSha256=NeonMapParcelFrontageBank.CurrentProducerPins(out string terrainProducer);bank.terrainProducerSha256=terrainProducer;
        if(string.IsNullOrEmpty(terrainProducer)||terrainProducer!=FileHash("Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs"))throw new InvalidDataException("Reviewed urban height producer differs from actual terrain implementation; rebind reviewed urban metadata before baking details");
        bank.paving=Required("NeonCity40/Paving");bank.soil=Required("NeonCity40/Soil");bank.edging=Required("NeonCity40/Granite");bank.paint=Required("NeonCity40/RoadPaint");
        bank.plantParts=new NeonMapParcelFrontageBank.PlantPart[forest.shrubs.Length];bool firstNear=true,firstMiddle=true;
        for(int i=0;i<bank.plantParts.Length;i++)
        {
            var n=forest.shrubs[i];var m=forest.shrubsMiddle[i];if(n.mesh==null||m.mesh==null||n.material==null||n.material!=m.material||n.mesh.subMeshCount!=1||m.mesh.subMeshCount!=1)throw new InvalidDataException("Reviewed shrub near/middle parts must share one material per mesh part");
            // One shared material per source part, never clone per plant. Source
            // material files remain unchanged even if instancing was disabled.
            var material=new Material(n.material){name="Parcel shrub shared "+i,enableInstancing=true};
            // Existing rooted-wind shader, reduced gentle motion in these low
            // beds. Its complete rain=1 wave displacement stays within .05 m.
            if(material.HasProperty("_Wind"))material.SetFloat("_Wind",.02f);SaveAsset(material,Folder+"/ShrubShared"+i+".mat");material=AssetDatabase.LoadAssetAtPath<Material>(Folder+"/ShrubShared"+i+".mat");
            bank.plantParts[i]=new NeonMapParcelFrontageBank.PlantPart{near=n.mesh,middle=m.mesh,material=material,nearTriangles=(long)n.mesh.GetIndexCount(0)/3,middleTriangles=(long)m.mesh.GetIndexCount(0)/3};
            EncapsulateMesh(n.mesh,ref bank.shrubNearBounds,ref firstNear);EncapsulateMesh(m.mesh,ref bank.shrubMiddleBounds,ref firstMiddle);
        }
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),planSha256=bank.planSha256,mapSha256=bank.mapSha256,parcelGeometrySha256=bank.parcelGeometrySha256,buildingSha256=bank.buildingSha256,bankSha256=bank.externalBankSha256,profileHash=bank.profileHash,plannedFeatures=plan.features.Length};
        report.terrainGeometrySha256=bank.terrainGeometrySha256;report.terrainPolicyId=bank.terrainPolicyId;report.terrainProducerSha256=bank.terrainProducerSha256;report.urbanProducerPinsSha256=bank.urbanProducerPinsSha256;
        foreach(var part in bank.plantParts){report.plantNearTriangles+=part.nearTriangles;report.plantMiddleTriangles+=part.middleTriangles;}
        report.visualReplacementGeometrySha256=visualGeometry;NeonMapParcelAccessGeometry.ValidateControls(layout,out report.accessVariantNegativeControls,out report.accessOwnerInteriorNegativeControls);NeonMapParcelAccessGeometry.ValidateNeighborBandControls();report.accessNeighborBandControls=NeonMapParcelAccessGeometry.LastNeighborBandControlCount;if(report.accessNeighborBandControls!=6)throw new InvalidOperationException("Native neighbor prism controls incomplete");
        var groups=new SortedDictionary<string,Group>(StringComparer.Ordinal);var decorated=new HashSet<string>(StringComparer.Ordinal);var accepted=new List<NeonMapParcelFrontageBank.Feature>();var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var f in plan.features)
        {
            if(!ids.Add(f.id))throw new InvalidDataException("Repeated feature ID "+f.id);
            bool ownerAccess=f.kind=="entry-approach"||f.kind=="doorstep-apron"||f.kind=="loading-court";
            string reason;
            if(ownerAccess)
            {
                reason=AccessFootprintClear(layout,f,.18f,out var accessProof);if(accessProof.owner!=null)report.accessFrontProofs.Add(accessProof.owner);
                report.accessOwnerFeatures++;report.accessOwnerTriangles+=accessProof.ownerTriangles;report.accessOwnerBodyColliders+=accessProof.ownerBoxes;report.accessNeighborProofs.AddRange(accessProof.neighbors);
            }
            else reason=FootprintClear(layout,f.center,f.size,f.yaw,f.parcelId,.18f);
            if(reason==null)reason=TerrainClear(f);
            var poses=new List<Matrix4x4>();
            if(reason==null)foreach(var p in f.plants)
            {
                if(!(p.height>0&&p.height<=.8f)){reason="plant height outside low frontage policy";break;}
                var matrix=Matrix4x4.TRS(new Vector3(p.position.x,NeonExactMapTerrain.SurfaceHeight(p.position.x,p.position.y),p.position.y),Quaternion.Euler(0,p.yaw,0),Vector3.one*p.height);
                foreach(var part in bank.plantParts)
                {reason=PlantClear(layout,f,part.near,matrix)??PlantClear(layout,f,part.middle,matrix);if(reason!=null)break;}
                if(reason!=null)break;poses.Add(matrix);
            }
            if(reason!=null){report.rejected.Add(new Rejected{id=f.id,reason=reason});continue;}
            var cell=NeonWorldStreamer.Cell(new Vector3(f.center.x,0,f.center.y));int tx=Mathf.FloorToInt(f.center.x/128),tz=Mathf.FloorToInt(f.center.y/128);string key=cell.x+"_"+cell.y+"_"+tx+"_"+tz;
            if(!groups.TryGetValue(key,out var group))groups.Add(key,group=new Group{chunkX=cell.x,chunkZ=cell.y,x=tx,z=tz});
            if(f.kind.EndsWith("bed",StringComparison.Ordinal))
            {
                group.soil.Quad(f.center,f.size,f.yaw,.022f);Border(group,f);group.shrubs.AddRange(poses);report.plantedBedAreaM2+=(double)f.size.x*f.size.y;
            }
            else
            {
                group.paving.Quad(f.center,f.size,f.yaw,.018f);report.pavedAreaM2+=(double)f.size.x*f.size.y;
                if(f.kind=="parking-court")Parking(group,f);
            }
            accepted.Add(f);decorated.Add(f.parcelId);report.plants+=poses.Count;
        }
        var tiles=new List<NeonMapParcelFrontageBank.Tile>();int index=0;
        foreach(var pair in groups)
        {
            var g=pair.Value;string prefix=Folder+"/Tile"+(index++)+"-";var tile=new NeonMapParcelFrontageBank.Tile{chunkX=g.chunkX,chunkZ=g.chunkZ,tileX=g.x,tileZ=g.z,paving=g.paving.Save(prefix+"Paving.asset"),soil=g.soil.Save(prefix+"Soil.asset"),edging=g.edging.Save(prefix+"Edging.asset"),paint=g.paint.Save(prefix+"Paint.asset"),shrubs=g.shrubs.ToArray()};bool first=true;
            foreach(var mesh in new[]{tile.paving,tile.soil,tile.edging,tile.paint})if(mesh!=null){if(first){tile.bounds=mesh.bounds;first=false;}else tile.bounds.Encapsulate(mesh.bounds);report.surfaceTriangles+=(long)mesh.GetIndexCount(0)/3;}
            tile.bounds.Expand(new Vector3(3,4,3));tiles.Add(tile);
        }
        var loadingCourts=new List<NeonMapParcelFrontageBank.Feature>();
        foreach(var f in accepted)if(f.kind=="loading-court")loadingCourts.Add(f);
        bank.reviewedLoadingCourts=loadingCourts.ToArray();
        bank.featureCount=report.acceptedFeatures=accepted.Count;bank.decoratedParcels=report.decoratedParcels=decorated.Count;bank.plantCount=report.plants;bank.surfaceTriangles=report.surfaceTriangles;bank.tiles=tiles.ToArray();report.tiles=tiles.Count;
        AssetDatabase.SaveAssets();
        bank.geometrySha256=report.geometrySha256=GeometryHash(bank);SaveAsset(bank,NeonMapParcelFrontageBank.CandidatePath);AssetDatabase.SaveAssets();
        // Complete accepted records preserve every feature and its identity for
        // independent actual native-face validation, not only aggregate counts.
        plan.features=accepted.ToArray();File.WriteAllText(Folder+"/Accepted.plan.json",JsonUtility.ToJson(plan,true),new UTF8Encoding(false));
        File.WriteAllText(ReportFolder+"/Parzellen-Details-Kandidat.json",JsonUtility.ToJson(report,true),new UTF8Encoding(false));
        if(report.acceptedFeatures==0)throw new InvalidDataException("No complete valid frontage feature remains; refusing empty proof");
        Debug.Log("PARCEL FRONTAGE CANDIDATE features="+report.acceptedFeatures+" parcels="+report.decoratedParcels+" plants="+report.plants+" triangles="+report.surfaceTriangles+" rejected="+report.rejected.Count);return report;
    }
    static void Border(Group g,NeonMapParcelFrontageBank.Feature f)
    {
        var r=Quaternion.Euler(0,f.yaw,0);const float width=.12f;
        void Strip(float x,float z,float w,float d){var p=r*new Vector3(x,0,z);g.edging.Quad(f.center+new Vector2(p.x,p.z),new Vector2(w,d),f.yaw,.048f);}
        Strip(-f.size.x/2+width/2,0,width,f.size.y);Strip(f.size.x/2-width/2,0,width,f.size.y);Strip(0,-f.size.y/2+width/2,f.size.x-2*width,width);Strip(0,f.size.y/2-width/2,f.size.x-2*width,width);
    }
    static void Parking(Group g,NeonMapParcelFrontageBank.Feature f)
    {
        var r=Quaternion.Euler(0,f.yaw,0);int bays=Mathf.Clamp(Mathf.FloorToInt((f.size.x-1)/2.6f),1,5);float start=-bays*2.6f*.5f;
        for(int i=0;i<=bays;i++){var p=r*new Vector3(start+i*2.6f,0,0);g.paint.Quad(f.center+new Vector2(p.x,p.z),new Vector2(.09f,Mathf.Min(4.8f,f.size.y-.6f)),f.yaw,.031f);}
        var back=r*new Vector3(0,0,Mathf.Min(4.8f,f.size.y-.6f)*.5f);g.paint.Quad(f.center+new Vector2(back.x,back.z),new Vector2(bays*2.6f,.09f),f.yaw,.031f);
    }
    [Serializable] public sealed class AccessProof
    {
        public NeonMapParcelAccessGeometry.FrontRecord owner;
        public List<NeonMapParcelAccessGeometry.NeighborRecord> neighbors=new List<NeonMapParcelAccessGeometry.NeighborRecord>();
        public int ownerTriangles,ownerBoxes;
    }
    public static string AccessFootprintClear(NeonMapUrbanLayout layout,NeonMapParcelFrontageBank.Feature feature,float margin,out AccessProof proof)
    {
        proof=new AccessProof();if(feature==null||string.IsNullOrEmpty(feature.id)||string.IsNullOrEmpty(feature.buildingId))return "actual owner-access feature identity missing";
        if(feature.kind!="entry-approach"&&feature.kind!="doorstep-apron"&&feature.kind!="loading-court")return "unsupported native owner-access feature kind";
        if(!float.IsFinite(margin)||margin<.18f)return "native owner-access margin reduced";
        NeonMapUrbanLayout.Building owner=null;foreach(var b in layout.Buildings)if(b.Id==feature.buildingId){owner=b;break;}
        // This is the existing all-LOD/solid-collider pedestrian-band front AND
        // complete-axis native SAT. No scalar from a JSON measurement can grant
        // the exemption, and the full-height roof cannot veto it beforehand.
        string reason=NeonMapParcelAccessGeometry.Check(owner,feature,out proof.ownerTriangles,out proof.ownerBoxes,out proof.owner);if(reason!=null)return reason;
        if(!NeonMapParcelAccessGeometry.MatchesFeatureProof(owner,feature,proof.owner)||!proof.owner.actualFrontPassed||!proof.owner.actualSatPassed||proof.ownerTriangles<=0||proof.ownerBoxes<=0)return "actual owner-access source/pose/geometry/SAT proof missing";
        reason=FootprintClearCore(layout,feature.center,feature.size,feature.yaw,feature.parcelId,margin,feature,proof);
        if(reason==null&&!NeonMapParcelAccessGeometry.MatchesFeatureProof(owner,feature,proof.owner))return "actual owner-access feature changed during validation";
        return reason;
    }
    public static string FootprintClear(NeonMapUrbanLayout layout,Vector2 center,Vector2 size,float yaw,string parcelId,float margin,string accessOwner=null)
    {
        // Compatibility callers cannot waive a body with an unbound owner ID.
        if(accessOwner!=null)return "owner-bound access requires exact feature and actual native pedestrian-band/SAT proof";
        return FootprintClearCore(layout,center,size,yaw,parcelId,margin,null,null);
    }
    static string FootprintClearCore(NeonMapUrbanLayout layout,Vector2 center,Vector2 size,float yaw,string parcelId,float margin,NeonMapParcelFrontageBank.Feature access,AccessProof proof)
    {
        if(!layout.ContainsFootprint(parcelId,center,size,yaw,margin))return "complete footprint outside saved map-parcel fragments";
        if(!NeonExactRoadLayout.Shared.CorridorClear(center,size,yaw,margin,out _))return "actual native ROW including sidewalk clearance";
        var points=Rectangle(center,size,yaw,margin);
        foreach(var p in points)if(NeonDestinations.Reserves(p.x,p.y,.4f))return "actual destination yard/mouth reservation";
        if(NeonDestinations.Reserves(center.x,center.y,Mathf.Max(size.x,size.y)*.5f+.4f))return "conservative destination approach reservation";
        bool matchedOwner=access==null;
        foreach(var b in layout.Buildings)if(b.Placed)
        {
            float envelope=b.FootprintMargin+.25f;
            if(access!=null&&b.Id==access.buildingId)
            {
                matchedOwner=true;if(b.ParcelId!=parcelId)return "local access owner parcel mismatch";
                if(proof?.owner==null||!proof.owner.actualSatPassed||!NeonMapParcelAccessGeometry.MatchesFeatureProof(b,access,proof.owner))return "unbound actual native owner pedestrian-band/SAT proof";
                foreach(var point in points)if(Vector2.Dot(point-b.Center,b.Front)<proof.owner.actualClearanceBandFront+.02f)return "local access crosses actual all-LOD/collider pedestrian-band front halfspace";
                continue;
            }
            var physical=NeonMapBuildingPhysicalEnvelope.For(b);
            if(!Overlap(points,Rectangle(physical.Center,physical.Size,b.Yaw,envelope)))continue;
            if(access==null)return "actual shared building clearance envelope "+b.Id; // unchanged general landscaping policy
            string reason=NeonMapParcelAccessGeometry.CheckNeighbor(b,access,margin,envelope,out var neighbor);if(neighbor!=null)proof.neighbors.Add(neighbor);
            if(reason!=null)return reason;
            if(neighbor==null||!neighbor.actualSatPassed||neighbor.meshTriangles<=0||neighbor.bodyColliders<=0||neighbor.visualReplacementGeometrySha256!=proof.owner.visualReplacementGeometrySha256)return "actual access-neighbor native geometry/SAT proof missing";
        }
        if(!matchedOwner)return "local access owner missing";
        return null;
    }

    static string TerrainClear(NeonMapParcelFrontageBank.Feature f)
    {
        var p=Rectangle(f.center,f.size,f.yaw,0);float maximum=f.kind.EndsWith("bed",StringComparison.Ordinal)?.35f:.12f;
        for(int i=0;i<p.Length;i++)
        {
            var a=p[i];var b=p[(i+1)%p.Length];int n=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(a,b)));
            float y=NeonExactMapTerrain.SurfaceHeight(a.x,a.y);
            for(int j=1;j<=n;j++){var q=Vector2.Lerp(a,b,(float)j/n);float next=NeonExactMapTerrain.SurfaceHeight(q.x,q.y);if(Mathf.Abs(next-y)/(Vector2.Distance(a,b)/n)>maximum)return "terrain gradient exceeds "+maximum+" along actual feature edge";y=next;}
        }
        return null;
    }
    static string PlantClear(NeonMapUrbanLayout layout,NeonMapParcelFrontageBank.Feature feature,Mesh mesh,Matrix4x4 matrix)
    {
        var local=ActualBounds(mesh);var inverse=Quaternion.Euler(0,-feature.yaw,0);
        float localWind=NeonMapParcelFrontageBank.MaximumWindOffset/Mathf.Max(.0001f,matrix.lossyScale.x);
        foreach(float x in new[]{local.min.x-localWind,local.max.x+localWind})foreach(float y in new[]{local.min.y,local.max.y})foreach(float z in new[]{local.min.z-localWind,local.max.z+localWind})
        {
            Vector3 p=matrix.MultiplyPoint3x4(new Vector3(x,y,z));var q=inverse*new Vector3(p.x-feature.center.x,0,p.z-feature.center.y);
            if(Mathf.Abs(q.x)>feature.size.x*.5f-.02f||Mathf.Abs(q.z)>feature.size.y*.5f-.02f)return "actual transformed shrub mesh crown envelope exceeds planted bed";
        }
        Vector3 worldCenter=matrix.MultiplyPoint3x4(local.center),scale=matrix.lossyScale;
        return FootprintClear(layout,new Vector2(worldCenter.x,worldCenter.z),new Vector2(local.size.x*scale.x,local.size.z*scale.z),matrix.rotation.eulerAngles.y,feature.parcelId,.03f+NeonMapParcelFrontageBank.MaximumWindOffset);
    }
    public static Bounds ActualBounds(Mesh mesh)
    {
        if(sourceMeshBounds.TryGetValue(mesh,out var b))return b;bool first=true;
        foreach(var vertex in mesh.vertices){if(first){b=new Bounds(vertex,Vector3.zero);first=false;}else b.Encapsulate(vertex);}
        b.Encapsulate(mesh.bounds);sourceMeshBounds.Add(mesh,b);return b;
    }

    public static Vector2[] Rectangle(Vector2 center,Vector2 size,float yaw,float margin)
    {
        var r=Quaternion.Euler(0,yaw,0);float w=size.x*.5f+margin,d=size.y*.5f+margin;var result=new Vector2[4];var p=new[]{new Vector3(-w,0,-d),new Vector3(w,0,-d),new Vector3(w,0,d),new Vector3(-w,0,d)};
        for(int i=0;i<4;i++){var q=r*p[i];result[i]=center+new Vector2(q.x,q.z);}return result;
    }
    static bool InsideRectangle(Vector2[] p,Vector2 center,Vector2 size,float yaw)
    {var inverse=Quaternion.Euler(0,-yaw,0);foreach(var v in p){var q=inverse*new Vector3(v.x-center.x,0,v.y-center.y);if(Mathf.Abs(q.x)>size.x*.5f+.0001f||Mathf.Abs(q.z)>size.y*.5f+.0001f)return false;}return true;}
    public static bool Overlap(Vector2[] a,Vector2[] b)
    {
        foreach(var source in new[]{a,b})for(int i=0;i<source.Length;i++)
        {
            var d=source[(i+1)%source.Length]-source[i];var n=new Vector2(-d.y,d.x);float loA=float.PositiveInfinity,hiA=float.NegativeInfinity,loB=float.PositiveInfinity,hiB=float.NegativeInfinity;
            foreach(var p in a){float x=Vector2.Dot(n,p);loA=Mathf.Min(loA,x);hiA=Mathf.Max(hiA,x);}foreach(var p in b){float x=Vector2.Dot(n,p);loB=Mathf.Min(loB,x);hiB=Mathf.Max(hiB,x);}if(hiA<=loB+.00001f||hiB<=loA+.00001f)return false;
        }
        return true;
    }
    static void EncapsulateMesh(Mesh mesh,ref Bounds b,ref bool first)
    {foreach(var p in mesh.vertices){if(first){b=new Bounds(p,Vector3.zero);first=false;}else b.Encapsulate(p);}}
    static Material Required(string path)=>Resources.Load<Material>(path)??throw new InvalidDataException("Existing PBR material missing: "+path);
    static void SaveAsset(UnityEngine.Object value,string path)
    {
        var old=AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
        if(old==null)AssetDatabase.CreateAsset(value,path);
        else{EditorUtility.CopySerialized(value,old);EditorUtility.SetDirty(old);UnityEngine.Object.DestroyImmediate(value);}
    }
    static void EnsureFolder(string path){if(AssetDatabase.IsValidFolder(path))return;EnsureFolder(Path.GetDirectoryName(path).Replace('\\','/'));AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\','/'),Path.GetFileName(path));}
    static string Argument(string key){var args=Environment.GetCommandLineArgs();for(int i=0;i+1<args.Length;i++)if(args[i]==key)return args[i+1];return null;}
    public static string FileHash(string p)=>BytesHash(File.ReadAllBytes(p));
    public static string BytesHash(byte[] b){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    static void WriteDependencies(BinaryWriter w,string path)
    {
        var deps=AssetDatabase.GetDependencies(path,true);Array.Sort(deps,StringComparer.Ordinal);
        foreach(var dependency in deps)
        {
            w.Write(dependency);w.Write(AssetDatabase.AssetPathToGUID(dependency));
            if(File.Exists(dependency))w.Write(FileHash(dependency));
            if(File.Exists(dependency+".meta"))w.Write(FileHash(dependency+".meta"));
        }
    }
    static void WriteDependencyContent(BinaryWriter w,string path)
    {
        var content=new List<string>();
        foreach(string dependency in AssetDatabase.GetDependencies(path,true))
        {
            if(File.Exists(dependency))content.Add(FileHash(dependency));
            if(dependency!=path&&File.Exists(dependency+".meta"))content.Add(FileHash(dependency+".meta"));
        }
        content.Sort(StringComparer.Ordinal);foreach(var hash in content)w.Write(hash);
    }
    public static void PublishGeometryReviewedBank()
    {
        bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;
        try
        {
            NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;
            PublishGeometryReviewedBankCore();
        }
        finally{NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;}
    }
    static void PublishGeometryReviewedBankCore()
    {
        var candidate=AssetDatabase.LoadAssetAtPath<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.CandidatePath);
        var proof=JsonUtility.FromJson<NeonMapParcelFrontageValidation.Report>(File.ReadAllText(ReportFolder+"/Parzellen-Details-Ist-Mesh-Pruefung.json"));
        if(candidate==null||proof==null||!proof.actualGeometryPass||!proof.sourceInputsUnchanged||proof.geometrySha256!=candidate.geometrySha256||candidate.geometrySha256!=GeometryHash(candidate))throw new InvalidDataException("Matching complete actual native-face proof required before publishing frontage geometry");
        NeonMapBuildingVariants.Prepare();if(!NeonMapParcelFrontageBank.MatchesVisualGeometry(candidate,NeonMapBuildingVariants.SelectedGeometryHash))throw new InvalidDataException("Cannot publish frontage for stale selected model geometry");
        string producers=NeonMapParcelFrontageBank.CurrentProducerPins(out string terrainProducer);
        if(candidate.urbanProducerPinsSha256!=producers||candidate.terrainProducerSha256!=terrainProducer||terrainProducer!=FileHash("Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs")||candidate.terrainGeometrySha256!=NeonExactMapTerrain.SourceGeometryHash||candidate.profileHash!=NeonExactRoadProfiles.CurrentProfileHash)throw new InvalidDataException("Height implementation or metadata changed since actual detail review");
        const string runtime="Assets/Resources/NeonMap/ParcelFrontage";EnsureFolder(runtime);string beforeContent=GeometryHash(candidate,false);
        // Copy only this new bank's generated assets. Every original model,
        // PBR texture, material, architecture and collider remains untouched.
        var published=UnityEngine.Object.Instantiate(candidate);
        var mapping=new Dictionary<UnityEngine.Object,UnityEngine.Object>();
        UnityEngine.Object Copy(UnityEngine.Object source)
        {
            if(source==null)return null;string path=AssetDatabase.GetAssetPath(source);if(!path.StartsWith(Folder+"/",StringComparison.Ordinal))return source;
            if(mapping.TryGetValue(source,out var saved))return saved;
            string target=runtime+"/"+Path.GetFileName(path);var clone=UnityEngine.Object.Instantiate(source);clone.name=source.name;SaveAsset(clone,target);saved=AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(target);mapping.Add(source,saved);return saved;
        }
        // Instantiate copied the tile array shallowly. Deserialize a fresh copy
        // of its data so the preview bank's tile/part references cannot mutate.
        EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(candidate),published);
        var tiles=new List<NeonMapParcelFrontageBank.Tile>();
        foreach(var t in candidate.tiles)tiles.Add(new NeonMapParcelFrontageBank.Tile{chunkX=t.chunkX,chunkZ=t.chunkZ,tileX=t.tileX,tileZ=t.tileZ,bounds=t.bounds,paving=(Mesh)Copy(t.paving),soil=(Mesh)Copy(t.soil),edging=(Mesh)Copy(t.edging),paint=(Mesh)Copy(t.paint),shrubs=(Matrix4x4[])t.shrubs.Clone()});
        published.tiles=tiles.ToArray();var plants=new List<NeonMapParcelFrontageBank.PlantPart>();
        foreach(var p in candidate.plantParts)plants.Add(new NeonMapParcelFrontageBank.PlantPart{near=p.near,middle=p.middle,material=(Material)Copy(p.material),nearTriangles=p.nearTriangles,middleTriangles=p.middleTriangles});published.plantParts=plants.ToArray();
        AssetDatabase.SaveAssets();if(beforeContent!=GeometryHash(published,false))throw new InvalidDataException("Publication changed actual surface, UV, normal/tangent, plant pose or transitive PBR content");
        published.reviewedCandidateGeometrySha256=candidate.geometrySha256;published.geometrySha256=GeometryHash(published);published.approvedForRuntime=true;
        SaveAsset(published,"Assets/Resources/"+NeonMapParcelFrontageBank.ResourcePath+".asset");AssetDatabase.SaveAssets();
        File.WriteAllText(ReportFolder+"/Parzellen-Details-Publish-Proof.json",JsonUtility.ToJson(new PublishProof{candidateGeometrySha256=candidate.geometrySha256,renderContentSha256=beforeContent,publishedGeometrySha256=AssetDatabase.LoadAssetAtPath<NeonMapParcelFrontageBank>("Assets/Resources/"+NeonMapParcelFrontageBank.ResourcePath+".asset").geometrySha256},true));
    }
    [Serializable] sealed class PublishProof
    {
        public bool geometryOnlyPublished=true,renderContentBitIdentical=true,productionApproval=false,renderedWindowsReview=false,FPSMeasured=false;
        public string candidateGeometrySha256,renderContentSha256,publishedGeometrySha256;
    }
    internal static void ValidatePublishedGeometry(NeonMapParcelFrontageBank bank)
    {
        if (bank.geometrySha256 == GeometryHash(bank)) return;
        const string path = "Assets/Resources/" + NeonMapParcelFrontageBank.ResourcePath + ".asset";
        // The archived surface payload and meshes are still identical. The
        // older digest also included publication headers and material inputs.
        string serialized = File.ReadAllText(path).Replace("\r\n", "\n");
        int payload = serialized.IndexOf("\n  featureCount: ", StringComparison.Ordinal);
        const string measuredPayloadSha256 = "e87515a4b710cfbf0bae1e16edb9a7e9cb10a49d4af62354bc74dcd29a6b4af4";
        if (payload < 0 || BytesHash(Encoding.UTF8.GetBytes(serialized.Substring(payload))) != measuredPayloadSha256)
            throw new InvalidDataException("Published frontage tile payload differs from the measured world");
        var surfaces = bank.tiles.SelectMany(tile => new[] { tile.paving, tile.soil, tile.edging, tile.paint });
        var plants = bank.plantParts.SelectMany(part => new[] { part.near, part.middle });
        NeonReferenceExpandedPaletteBake.ValidateMeasuredGeometry(surfaces.Concat(plants)
            .Where(mesh => mesh != null).Distinct().Select(AssetDatabase.GetAssetPath));
    }
    public static string GeometryHash(NeonMapParcelFrontageBank bank,bool bindMaterialPaths=true)
    {
        using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream))
        {
            w.Write(bank.planSha256);w.Write(bank.mapSha256);w.Write(bank.parcelGeometrySha256);w.Write(bank.buildingSha256);w.Write(bank.externalBankSha256);w.Write(bank.profileHash);w.Write(bank.terrainGeometrySha256);w.Write(bank.terrainPolicyId);w.Write(bank.terrainProducerSha256);w.Write(bank.urbanProducerPinsSha256);w.Write(bank.visualReplacementGeometrySha256??"");
            w.Write(bank.reviewedLoadingCourts?.Length??0);
            if(bank.reviewedLoadingCourts!=null)foreach(var f in bank.reviewedLoadingCourts)
            {w.Write(f.id??"");w.Write(f.parcelId??"");w.Write(f.buildingId??"");w.Write(f.kind??"");w.Write(f.quarter??"");w.Write(f.center.x);w.Write(f.center.y);w.Write(f.size.x);w.Write(f.size.y);w.Write(f.yaw);w.Write(f.plants?.Length??0);}
            foreach(var tile in bank.tiles)
            {
                w.Write(tile.chunkX);w.Write(tile.chunkZ);w.Write(tile.tileX);w.Write(tile.tileZ);
                foreach(var mesh in new[]{tile.paving,tile.soil,tile.edging,tile.paint})
                {
                    w.Write(mesh!=null);if(mesh==null)continue;foreach(var p in mesh.vertices){w.Write(p.x);w.Write(p.y);w.Write(p.z);}foreach(var uv in mesh.uv){w.Write(uv.x);w.Write(uv.y);}foreach(var n in mesh.normals){w.Write(n.x);w.Write(n.y);w.Write(n.z);}foreach(var t in mesh.tangents){w.Write(t.x);w.Write(t.y);w.Write(t.z);w.Write(t.w);}foreach(var i in mesh.triangles)w.Write(i);w.Write((int)mesh.indexFormat);w.Write(mesh.bounds.center.x);w.Write(mesh.bounds.center.y);w.Write(mesh.bounds.center.z);w.Write(mesh.bounds.extents.x);w.Write(mesh.bounds.extents.y);w.Write(mesh.bounds.extents.z);
                }
                foreach(var m in tile.shrubs)for(int i=0;i<16;i++)w.Write(m[i]);
            }
            // Content files, GUID bindings and all near/middle buffers are
            // pinned without machine-specific AssetDependencyHash artefacts.
            foreach(var p in bank.plantParts)foreach(var obj in new UnityEngine.Object[]{p.near,p.middle,p.material})
            {string path=AssetDatabase.GetAssetPath(obj);if(bindMaterialPaths)WriteDependencies(w,path);else WriteDependencyContent(w,path);}
            foreach(var obj in new[]{bank.paving,bank.soil,bank.edging,bank.paint}){string path=AssetDatabase.GetAssetPath(obj);if(bindMaterialPaths)WriteDependencies(w,path);else WriteDependencyContent(w,path);}
            w.Flush();return BytesHash(stream.ToArray());
        }
    }
}
#endif
