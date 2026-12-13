#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Maps real Internet models onto the original map's actual park polygons.
// Candidate centres follow a fixed metre grid; roads are never generated or
// moved. Full source vertex radii, exact park boundaries and actual generated
// road/sidewalk triangles conservatively enclose every accepted instance.
public static class NeonMapNaturalAssetBake
{
    const string Source="Assets/Art/NeonMapCityAssets20261112B/Nature";
    const string Folder="Projektmaterial/Strassenausbau/MapCityAssets20261112B/Nature";
    [Serializable] sealed class RuntimeModel{public string id,sourceId,source,license,path;public int sourceTriangles;public int[] lodTriangles;}
    [Serializable] sealed class Models{public RuntimeModel[] items;}
    [Serializable] sealed class Rejection{public string reason;public int count;}
    [Serializable] sealed class ModelProof{public string id,source,license;public Vector3 size;public float fullVertexRadius;public long[] triangles;public int trunkTriangles;}
    [Serializable] sealed class StreetLeafAppearanceProof
    {
        public string variant,sourceMaterialPath,sourceMaterialGuid,sourceMaterialSha256,sourceAppearanceSha256;
        public long sourceMaterialLocalId;
        public string sourceBaseMapPath,sourceBaseMapGuid,sourceBaseMapSha256,candidateAppearanceSha256;
        public long sourceBaseMapLocalId;
        public Color sourceBaseColor,candidateBaseColor;
        public float sourceFreshness,candidateFreshness,sourceTransmission,candidateTransmission;
        public string policy="Only new candidate-owned street leaf clones: photographed albedo (_Freshness=0), neutral subdued tint and bounded original-tree transmission; all other actual source appearance fields, textures and geometry remain exact.";
    }
    [Serializable] sealed class Report
    {
        public string utc,mapSha256,sourceManifestSha256,geometrySha256,error;
        public bool passed,originalMapUnchanged,actualNativeRoadFaces=true,vehicleDrive=false,FPSMeasured=false;
        public bool sourceAppearanceVerifiedBeforeHash,sourceAppearanceVerifiedAfterSave,sourceAppearanceVerifiedAfterPublication,failedPublishedBankDisabled;
        public int sourceAppearanceClones,postImportAppearanceFieldRepairs;
        public bool authorizedFullMapRebuild,authorizedUrbanRelayout;public string previousMapSha256,previousBuildingSha256,relayoutArchiveFolder,relayoutProofSha256;public int previousPlacementCount;
        public bool approvedStreetLeafCloneAppearanceVerified;
        public string sourceAppearancePolicy="Strict full actual imported-source identity/appearance, except instancing=true and exactly three reported fields on two new candidate-owned street leaf clones. Original CityGreen/source materials, textures, meshes, LOD geometry and placement poses are not modified.";
        public List<StreetLeafAppearanceProof> streetLeafAppearanceOverrides=new List<StreetLeafAppearanceProof>();
        public bool postImportAppearanceRefresh;
        public int parkFills,candidates,trees,shrubs,grass,placements,asphaltFaces,sidewalkFaces,originalForestTrees,roadRejectionControl;
        public int streetTreeCandidates,streetTrees,parkTreePlacements,priorPlacementPoseComparisons;public bool exactPriorPlacementPosesPreserved;
        public int referenceFaces,nativeForestCells,overlayRejectionControl,degenerateTrianglesIgnored,roadChunks;
        public string nativeForestTreeBitsSha256;
        public List<ModelProof> models=new List<ModelProof>();public Dictionary<string,int> rejected=new Dictionary<string,int>();public List<Rejection> rejectionCounts=new List<Rejection>();
        public List<NeonMapNaturalAssetBank.Placement> accepted=new List<NeonMapNaturalAssetBank.Placement>();
        public string scope="Actual original park fill boundaries and generated asphalt/sidewalk faces; full imported source/LOD vertex envelopes and preserved original forest crowns; reproducible metre-grid placement, immutable roads/POIs. PBR models/alpha/LODs offline; existing Bermuda grass mesh reused with its source material. This geometric review does not claim FPS or a full-world completion.";
    }
    sealed class Face{public Vector2 a,b,c;}
    sealed class Park{public int id;public NeonMasterPlan.Fill fill;public readonly List<(Vector2,Vector2)> edges=new List<(Vector2,Vector2)>();}
    sealed class TreeCircle{public Vector2 position;public float radius;}
    static readonly Dictionary<Vector2Int,List<Face>> faces=new Dictionary<Vector2Int,List<Face>>();
    static readonly Dictionary<Vector2Int,List<TreeCircle>> forest=new Dictionary<Vector2Int,List<TreeCircle>>();
    static readonly Dictionary<Material,Material> materials=new Dictionary<Material,Material>();
    static readonly Dictionary<Material,StreetLeafAppearanceProof> streetLeafAppearance=new Dictionary<Material,StreetLeafAppearanceProof>();
    static Report report;static NeonMapNaturalAssetBank candidate;
    static readonly System.Text.StringBuilder nativeForestTreeBits=new System.Text.StringBuilder();
    public static void Run(){try{Bake();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static void Bake()
    {
        bool force=NeonExactRoadWorld.AuditForce;GameObject owner=null;NeonMapNaturalAssetBank published=null;bool publicationStarted=false;NeonReferenceRelayoutMigration.Receipt relayout=null;
        report=new Report{utc=DateTime.UtcNow.ToString("o")};Directory.CreateDirectory(Folder);
        string mapPath="Assets/Resources/NeonMap/MasterPlan.txt",before=Hash(File.ReadAllBytes(mapPath));
        try
        {
            if(Application.isPlaying)throw new InvalidOperationException("Offline map greenery bake required");
            NeonExactRoadWorld.AuditForce=true;NeonMapUrbanLayout.Prepare();var layout=NeonMapUrbanLayout.Shared;var plan=NeonMasterPlan.Load();
            var prior=Resources.Load<NeonMapNaturalAssetBank>(NeonMapNaturalAssetBank.Resource);var priorPlacements=prior!=null?prior.placements:null;
            report.previousMapSha256=prior==null?null:prior.mapSha256;report.previousPlacementCount=priorPlacements==null?0:priorPlacements.Length;
            report.authorizedFullMapRebuild=NeonReferenceWorldRevision.Enabled&&prior!=null&&prior.mapSha256!=before;
            report.previousBuildingSha256=prior==null?null:prior.buildingSha256;
            bool changedCity=NeonReferenceWorldRevision.Enabled&&prior!=null&&prior.mapSha256==before&&prior.buildingSha256!=layout.BuildingSha256;
            if(changedCity&&!string.IsNullOrEmpty(NeonReferenceRelayoutMigration.Arg("-neon-city-relayout-proof")))
            {
                relayout=NeonReferenceRelayoutMigration.Begin("nature",prior,prior.mapSha256,prior.buildingSha256,true);
                report.authorizedUrbanRelayout=true;report.relayoutArchiveFolder=relayout.archiveFolder;report.relayoutProofSha256=relayout.proofSha256;
            }

            candidate=ScriptableObject.CreateInstance<NeonMapNaturalAssetBank>();candidate.mapSha256=before;report.mapSha256=before;
            string manifestPath=Source+"/Runtime-Models.json";report.sourceManifestSha256=Hash(File.ReadAllBytes(manifestPath));candidate.sourceManifestSha256=report.sourceManifestSha256;
            Directory.CreateDirectory(Source+"/Generated");Directory.CreateDirectory("Assets/Resources/NeonMapNaturalAssets");AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            string preview=Source+"/Generated/Bank.candidate-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff")+".asset";
            AssetDatabase.CreateAsset(candidate,preview);materials.Clear();streetLeafAppearance.Clear();faces.Clear();forest.Clear();nativeForestTreeBits.Clear();
            var data=JsonUtility.FromJson<Models>("{\"items\":"+File.ReadAllText(manifestPath)+"}");var species=new List<NeonMapNaturalAssetBank.Species>();
            foreach(var row in data.items)species.Add(ReadModel(row));
            var grassMesh=Resources.Load<Mesh>("NeonNature/Plant5");var grassMaterial=Resources.Load<Material>("NeonNature/Plant5");
            if(grassMesh==null||grassMaterial==null)throw new InvalidOperationException("Existing original Bermuda source bank missing");
            var grassPart=new NeonMapNaturalAssetBank.Part{mesh=grassMesh,materials=new[]{Material(grassMaterial)}};
            var grass=new NeonMapNaturalAssetBank.Species{id="grass_bermuda_01-existing",source="https://polyhaven.com/a/grass_bermuda_01",license="CC0-1.0",near=new[]{grassPart},middle=new[]{grassPart},far=new[]{grassPart},bounds=grassMesh.bounds,actualVertexRadius=Radius(grassMesh.vertices)+.15f,triangles=Enumerable.Repeat((long)grassMesh.GetIndexCount(0)/3,3).ToArray()};species.Add(grass);
            // Preserve all prior model and grass indices, hence all existing
            // park RNG inputs/poses. Only the two street palettes are appended.
            int grassSpecies=species.Count-1;int streetRound=species.Count;species.Add(ExistingStreetTree(0));int streetUpright=species.Count;species.Add(ExistingStreetTree(1));
            candidate.species=species.ToArray();
            foreach(var s in species)report.models.Add(new ModelProof{id=s.id,source=s.source,license=s.license,size=s.bounds.size,fullVertexRadius=s.actualVertexRadius,triangles=s.triangles,trunkTriangles=s.trunk!=null?(int)s.trunk.GetIndexCount(0)/3:0});
            owner=new GameObject("TEMP actual native map greenery road faces");
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)if(NeonWorldBounds.StreamsChunk(x,z))
            {
                var chunk=new GameObject("Actual source "+x+","+z);chunk.transform.SetParent(owner.transform,false);
                var build=NeonExactRoadWorld.Build(chunk.transform,x,z);try{while(build.MoveNext()){}}finally{(build as IDisposable)?.Dispose();}
                foreach(var c in chunk.GetComponentsInChildren<MeshCollider>(true))
                {
                    bool road=c.name==NeonExactRoadWorld.AsphaltName,side=c.name==NeonExactRoadWorld.PavementName;if((!road&&!side)||c.sharedMesh==null)continue;
                    var v=c.sharedMesh.vertices;var t=c.sharedMesh.triangles;
                    for(int i=0;i<t.Length;i+=3){Vector3 a=c.transform.TransformPoint(v[t[i]]),b=c.transform.TransformPoint(v[t[i+1]]),d=c.transform.TransformPoint(v[t[i+2]]);AddFace(new Face{a=new Vector2(a.x,a.z),b=new Vector2(b.x,b.z),c=new Vector2(d.x,d.z)});if(road)report.asphaltFaces++;else report.sidewalkFaces++;}
                }
                var meshes=chunk.GetComponentsInChildren<MeshFilter>(true).Select(f=>f.sharedMesh).Where(m=>m!=null&&!EditorUtility.IsPersistent(m)).Distinct().ToArray();UnityEngine.Object.DestroyImmediate(chunk);
                foreach(var m in meshes)if(m!=null)UnityEngine.Object.DestroyImmediate(m);
                ReadForest(x,z);
                report.roadChunks++;
            }
            foreach(var corridor in NeonMapRoadReferences.VisibleCorridors)
            {
                var p=corridor.WorldCorners;if(p==null||p.Length!=4)throw new InvalidOperationException("Original visible circuit/access quad missing");
                AddFace(new Face{a=new Vector2(p[0].x,p[0].z),b=new Vector2(p[1].x,p[1].z),c=new Vector2(p[2].x,p[2].z)});
                AddFace(new Face{a=new Vector2(p[0].x,p[0].z),b=new Vector2(p[2].x,p[2].z),c=new Vector2(p[3].x,p[3].z)});report.referenceFaces+=2;
            }
            if(report.referenceFaces==0||report.nativeForestCells!=report.roadChunks*16||report.originalForestTrees==0)throw new InvalidOperationException("Actual source references/native forest corpus incomplete");
            report.nativeForestTreeBitsSha256=Hash(System.Text.Encoding.UTF8.GetBytes(nativeForestTreeBits.ToString()));
            // Tiny overlay entirely inside the disk, between the12 old ring
            // samples, must be rejected by the full triangle/disk test.
            var tiny=new[]{new Vector2(.59f,.15f),new Vector2(.61f,.15f),new Vector2(.60f,.17f)};
            if(InTriangle(Vector2.zero,tiny[0],tiny[1],tiny[2]))throw new InvalidOperationException("Overlay control accidentally includes disk centre");
            for(int j=0;j<12;j++){float a=j*Mathf.PI/6;var q=new Vector2(Mathf.Cos(a),Mathf.Sin(a));if(InTriangle(q,tiny[0],tiny[1],tiny[2]))throw new InvalidOperationException("Overlay control accidentally includes sampled ring point");}
            if(!CircleTriangles(Vector2.zero,1,tiny)||InTriangle(Vector2.zero,Vector2.one,Vector2.one,Vector2.one))throw new InvalidOperationException("Tiny-overlay/degenerate rejection control failed");report.overlayRejectionControl=1;
            if(report.asphaltFaces<10000||report.sidewalkFaces<10000)throw new InvalidOperationException("Actual native road/sidewalk review is incomplete");
            foreach(var list in faces.Values)if(list.Count>0){var f=list[0];if(!RoadClear((f.a+f.b+f.c)/3,.1f))report.roadRejectionControl++;break;}
            if(report.roadRejectionControl!=1)throw new InvalidOperationException("Deliberate actual road overlap was not rejected");
            var parks=new List<Park>();for(int i=0;i<plan.Ground.Count;i++)if(plan.Ground[i].color==NeonMasterPlan.Park)parks.Add(ReadPark(i,plan.Ground[i]));report.parkFills=parks.Count;
            int shrub=species.FindIndex(s=>s.id=="shrub_04"),coast=species.FindIndex(s=>s.id=="island_tree_03");var firs=new[]{species.FindIndex(s=>s.id=="fir_sapling_a"),species.FindIndex(s=>s.id=="fir_sapling_b"),species.FindIndex(s=>s.id=="fir_sapling_c")};
            if(shrub<0||coast<0||firs.Any(i=>i<0))throw new InvalidOperationException("Full new real-model palette missing");
            if(species[streetRound].actualVertexRadius>species[coast].actualVertexRadius||species[streetUpright].actualVertexRadius>species[coast].actualVertexRadius)throw new InvalidOperationException("Full real broadleaf LOD/wind envelope exceeds original street placement clearance; retain all original masks");
            void Reject(string reason){if(!report.rejected.ContainsKey(reason))report.rejected[reason]=0;report.rejected[reason]++;}
            void Place(Park park,Vector2 p,int index,string suffix,float yaw)
            {
                report.candidates++;var s=species[index];uint h=unchecked((uint)Mathf.RoundToInt(p.x*10)*374761393u^(uint)Mathf.RoundToInt(p.y*10)*668265263u^(uint)index*2246822519u);h=(h^(h>>13))*1274126177u;h^=h>>16;float scale=.85f+(h&255)/255f*.40f;float radius=s.actualVertexRadius*scale+1;var rect=new Rect(p.x-radius,p.y-radius,2*radius,2*radius);
                string reject=null;
                if(!NeonWorldBounds.Playable(p,radius)||NeonExactMapTerrain.CoverAt(p.x,p.y)!=NeonExactMapTerrain.Cover.Park)reject="outside actual topmost map park";
                else if(!Inside(park.fill.triangles,p)||park.edges.Any(e=>Distance(p,e.Item1,e.Item2)<radius))reject="full source vertex envelope crosses original park boundary";
                else if(!OverlayClear(park,plan,p,radius))reject="complete source envelope crosses later nonpark/water/pier overlay";
                else if(!RoadClear(p,radius+2))reject="actual generated asphalt/sidewalk clearance";
                else if(NeonExactPoiLayout.ConflictsWithReservation(rect,3)||NeonDestinations.Reserves(p.x,p.y,radius+3))reject="protected original POI/driveway";
                else if(layout.Parcels.Any(q=>q.OriginalMapRect.Overlaps(rect)))reject="original map building block";
                else if(ForestConflict(p,radius))reject="existing original forest crown";
                else if(report.accepted.Any(q=>new Vector2(q.position.x-p.x,q.position.z-p.y).magnitude<species[q.species].actualVertexRadius*q.scale+radius+.5f))reject="another accepted real asset";
                float y=NeonExactMapTerrain.SurfaceHeight(p.x,p.y);
                if(reject==null)for(int j=0;j<12;j++){float a=j*Mathf.PI/6;var q=p+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*radius;if(NeonExactMapTerrain.WaterAt(q.x,q.y,out _)||NeonExactMapTerrain.CoverAt(q.x,q.y)!=NeonExactMapTerrain.Cover.Park||Mathf.Abs(NeonExactMapTerrain.SurfaceHeight(q.x,q.y)-y)>.18f){reject="actual water/overlaid fill/ground support";break;}}
                if(reject!=null){Reject(reject);return;}
                var cell=NeonWorldStreamer.Cell(new Vector3(p.x,0,p.y));if(!NeonWorldBounds.StreamsChunk(cell.x,cell.y)){Reject("outside native streamed cells");return;}
                report.accepted.Add(new NeonMapNaturalAssetBank.Placement{id="map:park:"+park.id+"/grid/"+p.x.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+","+p.y.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"/"+suffix,mapFillId="MasterPlan.Ground["+park.id+"]",district=plan.AreaName(p),species=index,chunkX=cell.x,chunkZ=cell.y,position=new Vector3(p.x,y+.012f,p.y),yaw=yaw+(h>>8)%90,scale=scale});
                if(s.tree)report.trees++;else if(index==grassSpecies)report.grass++;else report.shrubs++;
            }
            foreach(var park in parks)
            {
                var b=park.fill.bounds;
                for(float z=Mathf.Ceil(b.yMin/24)*24+7;z<b.yMax;z+=24)for(float x=Mathf.Ceil(b.xMin/24)*24+7;x<b.xMax;x+=24)
                {
                    int gridX=Mathf.RoundToInt(x/24),gridZ=Mathf.RoundToInt(z/24);uint jitter=unchecked((uint)gridX*374761393u^(uint)gridZ*668265263u);jitter=(jitter^(jitter>>13))*1274126177u;var p=new Vector2(x+((jitter&255)/255f-.5f)*5,z+(((jitter>>8)&255)/255f-.5f)*5);int type=(gridX+gridZ)&3;
                    int tree=plan.AreaName(p).Contains("Hafen")||type==0?coast:firs[(Math.Abs(gridX)+Math.Abs(gridZ))%3];
                    Place(park,p,tree,"tree",((gridX+gridZ)%4)*90);
                    Place(park,p+new Vector2(5,3),shrub,"shrub",((gridX-gridZ)%4)*90);
                    for(int i=0;i<4;i++)Place(park,p+new Vector2(-4+i*.9f,4),grassSpecies,"grass"+i,90*i);
                }
            }
            report.parkTreePlacements=report.trees;
            // Existing full PBR source tree, not a new primitive: avenue roots
            // follow only original native roads and actual free urban ground.
            var streetMask=NeonMapGrassMask.Prepare();
            foreach(var segment in NeonExactRoadLayout.Shared.Segments)
            {
                if(segment.Line.Class==NeonMasterPlan.RoadClass.Motorway||segment.Line.Class==NeonMasterPlan.RoadClass.Track||segment.Line.Class==NeonMasterPlan.RoadClass.Service)continue;
                double length=segment.StationEnd-segment.StationStart;if(length<12)continue;
                for(double station=Math.Ceiling((segment.StationStart+6)/38)*38;station<segment.StationEnd-6;station+=38)for(int side=-1;side<=1;side+=2)
                {
                    float t=(float)((station-segment.StationStart)/length);var normal=Vector2.Lerp(segment.NativeNormalA,segment.NativeNormalB,t).normalized;
                    var centre=Vector2.Lerp(segment.A,segment.B,t)+normal*(side*(segment.HalfCorridorWidth+7));report.streetTreeCandidates++;
                    if(NeonExactMapTerrain.CoverAt(centre.x,centre.y)!=NeonExactMapTerrain.Cover.Urban)continue;
                    uint seed=unchecked((uint)Mathf.RoundToInt(centre.x*10)*374761393u^(uint)Mathf.RoundToInt(centre.y*10)*668265263u);seed=(seed^(seed>>13))*1274126177u;
                    float scale=2.0f+(seed&255)/255f*.6f;var source=species[coast];float radius=source.actualVertexRadius*scale+1;
                    if(!NeonWorldBounds.Playable(centre)||!streetMask.Clear(centre,radius)||!RoadClear(centre,radius+2)||ForestConflict(centre,radius))continue;
                    var reserve=new Rect(centre.x-radius,centre.y-radius,2*radius,2*radius);
                    if(NeonExactPoiLayout.ConflictsWithReservation(reserve,3)||NeonDestinations.Reserves(centre.x,centre.y,radius+3))continue;
                    if(report.accepted.Any(p=>Vector2.Distance(centre,new Vector2(p.position.x,p.position.z))<Mathf.Max(14,species[p.species].actualVertexRadius*p.scale+radius+.5f)))continue;
                    float height=NeonExactMapTerrain.SurfaceHeight(centre.x,centre.y);bool supported=true;
                    for(int ring=0;ring<16;ring++){float angle=ring*Mathf.PI/8;var q=centre+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;if(NeonExactMapTerrain.CoverAt(q.x,q.y)!=NeonExactMapTerrain.Cover.Urban||NeonExactMapTerrain.WaterAt(q.x,q.y,out _)||Mathf.Abs(NeonExactMapTerrain.SurfaceHeight(q.x,q.y)-height)>.18f){supported=false;break;}}
                    if(!supported)continue;var cell=NeonWorldStreamer.Cell(new Vector3(centre.x,0,centre.y));if(!NeonWorldBounds.StreamsChunk(cell.x,cell.y))continue;
                    string id="map:street-tree:"+segment.Id+"/"+station.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"/"+side;
                    report.accepted.Add(new NeonMapNaturalAssetBank.Placement{id=id,mapFillId="native-road-verge:"+segment.Id,district=plan.AreaName(centre),species=(seed&256)==0?streetRound:streetUpright,chunkX=cell.x,chunkZ=cell.y,position=new Vector3(centre.x,height+.012f,centre.y),yaw=(seed>>8)%360,scale=scale});report.streetTrees++;report.trees++;
                }
            }
            report.scope="Original map parks, free urban green verges along unchanged native roads, all original native forest crowns retained. Existing full PBR source/LOD vertex envelopes scaled and tested against actual generated asphalt/sidewalk triangles plus actual instanced paving/source-building/door/POI masks. Native terrain planes and reproducible metre-grid/station rules. No FPS or whole-city completion claim.";
            if(report.trees==0||report.shrubs==0||report.grass==0)throw new InvalidOperationException("Nonvacuous original-map nature placement required");
            if(!report.authorizedFullMapRebuild&&!report.authorizedUrbanRelayout&&priorPlacements!=null&&priorPlacements.Any(p=>p.id.StartsWith("map:street-tree:",StringComparison.Ordinal)))
            {
                var byId=report.accepted.ToDictionary(p=>p.id,StringComparer.Ordinal);
                bool Same(float a,float b)=>BitConverter.SingleToInt32Bits(a)==BitConverter.SingleToInt32Bits(b);
                foreach(var old in priorPlacements)
                {
                    if(!byId.TryGetValue(old.id,out var current)||!Same(old.position.x,current.position.x)||!Same(old.position.y,current.position.y)||!Same(old.position.z,current.position.z)||!Same(old.yaw,current.yaw)||!Same(old.scale,current.scale)||old.chunkX!=current.chunkX||old.chunkZ!=current.chunkZ||old.mapFillId!=current.mapFillId||old.district!=current.district||!old.id.StartsWith("map:street-tree:",StringComparison.Ordinal)&&old.species!=current.species)throw new InvalidOperationException("Original nature placement pose changed during appearance-only repair: "+old.id);
                    report.priorPlacementPoseComparisons++;
                }
                if(report.accepted.Count!=priorPlacements.Length)throw new InvalidOperationException("Appearance-only repair changed original accepted nature placement count");report.exactPriorPlacementPosesPreserved=true;
            }
            candidate.placements=report.accepted.ToArray();candidate.scope=report.scope;NeonMapNaturalAssetValidation.BindInputs(candidate);report.sourceManifestSha256=candidate.sourceManifestSha256;
            // SourceInputs import completes the dependency/material callbacks.
            // Refresh only candidate-owned clones from the unchanged originals,
            // then reapply the exact reported street-leaf-only treatment.
            RefreshAllSourceAppearancesAfterImports();
            ValidateAllSourceAppearances();report.sourceAppearanceVerifiedBeforeHash=true;report.sourceAppearanceClones=materials.Count;
            candidate.geometrySha256=BankHash(candidate);report.geometrySha256=candidate.geometrySha256;
            report.originalMapUnchanged=before==Hash(File.ReadAllBytes(mapPath));if(!report.originalMapUnchanged)throw new InvalidOperationException("Original map changed during greenery bake");
            candidate.geometryReviewed=true;EditorUtility.SetDirty(candidate);AssetDatabase.SaveAssets();
            ValidateAllSourceAppearances();report.sourceAppearanceVerifiedAfterSave=true;
            if(BankHash(candidate)!=candidate.geometrySha256)throw new InvalidOperationException("Saved nature source meshes/materials/placements changed after exact source appearance review");
            string runtime="Assets/Resources/"+NeonMapNaturalAssetBank.Resource+".asset";published=AssetDatabase.LoadAssetAtPath<NeonMapNaturalAssetBank>(runtime);
            if(published==null){published=ScriptableObject.CreateInstance<NeonMapNaturalAssetBank>();AssetDatabase.CreateAsset(published,runtime);}publicationStarted=true;EditorUtility.CopySerialized(candidate,published);published.name="Original map licensed natural assets";EditorUtility.SetDirty(published);AssetDatabase.SaveAssets();
            ValidateAllSourceAppearances();report.sourceAppearanceVerifiedAfterPublication=true;NeonMapNaturalAssetValidation.ValidateForBuild();NeonReferenceRelayoutMigration.Complete(relayout,true);report.passed=true;report.placements=report.accepted.Count;
        }
        catch(Exception e)
        {
            if(relayout!=null)NeonReferenceRelayoutMigration.Complete(relayout,false);
            report.error=e.ToString();
            // A failed publication must never leave a reviewed runtime header.
            // Neither prior generations nor original source assets are edited.
            if(candidate!=null){candidate.geometryReviewed=false;EditorUtility.SetDirty(candidate);}
            if(publicationStarted&&published!=null){published.geometryReviewed=false;EditorUtility.SetDirty(published);}
            AssetDatabase.SaveAssets();report.failedPublishedBankDisabled=publicationStarted&&published!=null&&!published.geometryReviewed;throw;
        }
        finally{if(owner!=null)UnityEngine.Object.DestroyImmediate(owner);NeonExactRoadWorld.AuditForce=force;faces.Clear();forest.Clear();materials.Clear();report.rejectionCounts=report.rejected.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>new Rejection{reason=p.Key,count=p.Value}).ToList();File.WriteAllText(Folder+"/Map-Park-Actual-Assets-Placement.json",JsonUtility.ToJson(report,true));}
    }
    static NeonMapNaturalAssetBank.Species ReadModel(RuntimeModel row)
    {
        string path=Source+"/Models/"+row.id+".glb";var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(model==null)throw new InvalidOperationException("New source glTF model not imported: "+path);
        var result=new NeonMapNaturalAssetBank.Species{id=row.id,source=row.source,license=row.license,tree=row.id!="shrub_04",triangles=new long[3]};bool first=true;float radius=0;
        for(int lod=0;lod<3;lod++)
        {
            var parts=new List<NeonMapNaturalAssetBank.Part>();
            // Exact names from the unchanged, SHA-pinned source GLB nodes.
            // Blender retained a .001 suffix on this one specific LOD0 node.
            string lodNodeName=row.id=="island_tree_03"&&lod==0?"island_tree_03_LOD0.001":row.id+"_LOD"+lod.ToString(System.Globalization.CultureInfo.InvariantCulture);
            foreach(var f in model.GetComponentsInChildren<MeshFilter>(true))
            {
                bool belongs=false;for(var t=f.transform;t!=null;t=t.parent)if(string.Equals(t.name,lodNodeName,StringComparison.Ordinal)){belongs=true;break;}if(!belongs)continue;
                var mesh=UnityEngine.Object.Instantiate(f.sharedMesh);mesh.name=row.id+"LOD"+lod+"Part"+parts.Count;var matrix=model.transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
                var v=mesh.vertices;for(int i=0;i<v.Length;i++){v[i]=matrix.MultiplyPoint3x4(v[i]);radius=Mathf.Max(radius,new Vector2(v[i].x,v[i].z).magnitude);}mesh.vertices=v;
                var n=mesh.normals;var normal=matrix.inverse.transpose;for(int i=0;i<n.Length;i++)n[i]=normal.MultiplyVector(n[i]).normalized;mesh.normals=n;
                var tangents=mesh.tangents;for(int i=0;i<tangents.Length;i++){var a=matrix.MultiplyVector(new Vector3(tangents[i].x,tangents[i].y,tangents[i].z)).normalized;tangents[i]=new Vector4(a.x,a.y,a.z,tangents[i].w*(matrix.determinant<0?-1:1));}mesh.tangents=tangents;if(matrix.determinant<0)for(int sub=0;sub<mesh.subMeshCount;sub++){var winding=mesh.GetTriangles(sub);for(int t=0;t<winding.Length;t+=3){int swapped=winding[t+1];winding[t+1]=winding[t+2];winding[t+2]=swapped;}mesh.SetTriangles(winding,sub);}mesh.RecalculateBounds();AssetDatabase.AddObjectToAsset(mesh,candidate);
                if(first){result.bounds=mesh.bounds;first=false;}else result.bounds.Encapsulate(mesh.bounds);
                var mats=f.GetComponent<Renderer>().sharedMaterials.Select(Material).ToArray();parts.Add(new NeonMapNaturalAssetBank.Part{mesh=mesh,materials=mats});for(int s=0;s<mesh.subMeshCount;s++)result.triangles[lod]+=(long)mesh.GetIndexCount(s)/3;
            }
            if(parts.Count==0||result.triangles[lod]==0||row.lodTriangles==null||row.lodTriangles.Length!=3||result.triangles[lod]!=row.lodTriangles[lod])throw new InvalidOperationException("Actual new source LOD missing/differs from original imported triangle count: "+row.id+"/"+lod);
            if(lod==0)result.near=parts.ToArray();else if(lod==1)result.middle=parts.ToArray();else result.far=parts.ToArray();
        }
        result.actualVertexRadius=radius+.05f;
        if(result.tree)
        {
            var vertices=new List<Vector3>();var indices=new List<int>();
            foreach(var part in result.far)
            {
                int offset=vertices.Count;vertices.AddRange(part.mesh.vertices);
                for(int sub=0;sub<part.mesh.subMeshCount;sub++)
                {string name=part.materials[sub].name.ToLowerInvariant();if(name.Contains("leaves")||name.Contains("twigs"))continue;foreach(int i in part.mesh.GetTriangles(sub))indices.Add(offset+i);}
            }
            if(indices.Count==0)throw new InvalidOperationException("Actual source trunk submesh missing: "+row.id);
            var trunk=new Mesh{name=row.id+" actual source wood collision",indexFormat=vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};trunk.SetVertices(vertices);trunk.SetTriangles(indices,0);trunk.RecalculateBounds();AssetDatabase.AddObjectToAsset(trunk,candidate);result.trunk=trunk;
        }
        return result;
    }
    static NeonMapNaturalAssetBank.Species ExistingStreetTree(int type)
    {
        var bank=Resources.Load<NeonCityGreenBank>("NeonCityGreen/Bank");if(bank==null||bank.trees==null||bank.trees.Length!=2)throw new InvalidOperationException("Existing photographic green broadleaf bank missing");
        var source=bank.trees[type];RegisterStreetLeafAppearance(source.leaves,type);float radius=0,nearTop=0;
        for(int l=0;l<3;l++)foreach(var mesh in new[]{source.lods[l].bark,source.lods[l].branches,source.lods[l].leaves})foreach(var p in mesh.vertices){radius=Mathf.Max(radius,new Vector2(p.x,p.z).magnitude);if(l==0)nearTop=Mathf.Max(nearTop,p.y);}
        if(radius<=0||nearTop<=0)throw new InvalidOperationException("Actual green street tree vertex corpus empty");
        // Existing 2.0..2.6 source placement scales stay EXACT. A near tree is
        // 3.5m in bank units, yielding7.0..9.1m; full LOD crown radius <=1.54
        // BEFORE source wind, inside the original island source's1.659m guard.
        float xz=1.54f/radius,vertical=3.5f/nearTop;
        var result=new NeonMapNaturalAssetBank.Species{id=type==0?"tree_small_02-round-existing":"tree_small_02-upright-existing",source="https://polyhaven.com/a/tree_small_02",license="CC0-1.0",tree=true,triangles=new long[3]};bool first=true;float measured=0;
        Mesh Clone(Mesh original,string suffix)
        {
            var mesh=UnityEngine.Object.Instantiate(original);mesh.name=result.id+suffix;var v=mesh.vertices;
            for(int i=0;i<v.Length;i++){v[i]=new Vector3(v[i].x*xz,v[i].y*vertical,v[i].z*xz);measured=Mathf.Max(measured,new Vector2(v[i].x,v[i].z).magnitude);}mesh.vertices=v;
            var n=mesh.normals;for(int i=0;i<n.Length;i++)n[i]=new Vector3(n[i].x/xz,n[i].y/vertical,n[i].z/xz).normalized;mesh.normals=n;
            var t=mesh.tangents;for(int i=0;i<t.Length;i++){var q=new Vector3(t[i].x*xz,t[i].y*vertical,t[i].z*xz).normalized;t[i]=new Vector4(q.x,q.y,q.z,t[i].w);}mesh.tangents=t;mesh.RecalculateBounds();AssetDatabase.AddObjectToAsset(mesh,candidate);
            if(first){result.bounds=mesh.bounds;first=false;}else result.bounds.Encapsulate(mesh.bounds);return mesh;
        }
        for(int lod=0;lod<3;lod++)
        {
            var s=source.lods[lod];var originals=new[]{s.bark,s.branches,s.leaves};var mats=new[]{source.bark,source.branches,source.leaves};var parts=new NeonMapNaturalAssetBank.Part[3];
            for(int part=0;part<3;part++){var mesh=Clone(originals[part],"LOD"+lod+"Part"+part);parts[part]=new NeonMapNaturalAssetBank.Part{mesh=mesh,materials=new[]{Material(mats[part])}};result.triangles[lod]+=(long)mesh.GetIndexCount(0)/3;}
            if(lod==0)result.near=parts;else if(lod==1)result.middle=parts;else result.far=parts;
        }
        float wind=0;foreach(var m in new[]{source.bark,source.branches,source.leaves}){Envelope(m,out float bend,out float gust);if(bend!=0)throw new InvalidOperationException("Street tree has unexpected local blade bend");wind=Mathf.Max(wind,gust);}
        result.actualVertexRadius=measured+wind/2f+.025f;
        // The collider uses actual scaled original wood triangles, including
        // existing branch geometry. No island ground/rock and no proxy cube.
        var vertices=new List<Vector3>();var indices=new List<int>();
        for(int part=0;part<2;part++){var mesh=result.far[part].mesh;int start=vertices.Count;vertices.AddRange(mesh.vertices);foreach(int i in mesh.triangles)indices.Add(start+i);}
        var trunk=new Mesh{name=result.id+" actual original wood collision",indexFormat=vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};trunk.SetVertices(vertices);trunk.SetTriangles(indices,0);trunk.RecalculateBounds();AssetDatabase.AddObjectToAsset(trunk,candidate);result.trunk=trunk;
        return result;
    }
    static void RegisterStreetLeafAppearance(Material source,int type)
    {
        string expected="Assets/Resources/NeonCityGreen/Tree"+type+"Leaves.mat";
        const string texturePath="Assets/NeonNatureSources/tree_small_02/LeavesRGBA.png";
        if(source==null||source.shader==null||source.shader.name!="NeonDistrict/Instanced Meadow Wind"||AssetDatabase.GetAssetPath(source)!=expected||!source.HasProperty("_Freshness")||!source.HasProperty("_BaseColor")||!source.HasProperty("_Transmission")||AssetDatabase.GetAssetPath(source.GetTexture("_BaseMap"))!=texturePath)throw new InvalidOperationException("Actual source street leaf material/photograph identity changed: "+expected);
        if(streetLeafAppearance.ContainsKey(source))throw new InvalidOperationException("Street leaf variants must own distinct actual source materials");
        if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long localId)||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source.GetTexture("_BaseMap"),out string textureGuid,out long textureId))throw new InvalidOperationException("Persistent actual source street leaf identity required");
        var proof=new StreetLeafAppearanceProof{variant=type==0?"tree_small_02-round-existing":"tree_small_02-upright-existing",sourceMaterialPath=expected,sourceMaterialGuid=guid,sourceMaterialLocalId=localId,sourceMaterialSha256=Hash(File.ReadAllBytes(expected)),sourceAppearanceSha256=NeonMapNaturalAssetValidation.MaterialAppearanceHash(source),sourceBaseMapPath=texturePath,sourceBaseMapGuid=textureGuid,sourceBaseMapLocalId=textureId,sourceBaseMapSha256=Hash(File.ReadAllBytes(texturePath)),sourceBaseColor=source.GetColor("_BaseColor"),sourceFreshness=source.GetFloat("_Freshness"),sourceTransmission=source.GetFloat("_Transmission"),candidateBaseColor=new Color(.72f,.72f,.72f,1),candidateFreshness=0,candidateTransmission=.035f};
        if(proof.candidateTransmission<0||proof.candidateTransmission>.04f||proof.candidateTransmission>=proof.sourceTransmission)throw new InvalidOperationException("Street leaf transmission must be a bounded reduction from its actual source");
        streetLeafAppearance.Add(source,proof);report.streetLeafAppearanceOverrides.Add(proof);
    }
    static void ApplyCandidateStreetLeafAppearance(Material source,Material copy)
    {
        if(!streetLeafAppearance.TryGetValue(source,out var proof))return;
        // Transient validation copies are permitted; every persistent target
        // must be a clone inside THIS new candidate, never a source material.
        if(copy==null||copy==source||EditorUtility.IsPersistent(copy)&&AssetDatabase.GetAssetPath(copy)!=AssetDatabase.GetAssetPath(candidate))throw new InvalidOperationException("Street leaf appearance may only target candidate-owned clones");
        if(AssetDatabase.GetAssetPath(source)!=proof.sourceMaterialPath||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long id)||guid!=proof.sourceMaterialGuid||id!=proof.sourceMaterialLocalId||NeonMapNaturalAssetValidation.MaterialAppearanceHash(source)!=proof.sourceAppearanceSha256||Hash(File.ReadAllBytes(proof.sourceMaterialPath))!=proof.sourceMaterialSha256||AssetDatabase.GetAssetPath(source.GetTexture("_BaseMap"))!=proof.sourceBaseMapPath||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source.GetTexture("_BaseMap"),out string textureGuid,out long textureId)||textureGuid!=proof.sourceBaseMapGuid||textureId!=proof.sourceBaseMapLocalId||Hash(File.ReadAllBytes(proof.sourceBaseMapPath))!=proof.sourceBaseMapSha256)throw new InvalidOperationException("Actual street leaf source changed during candidate appearance treatment: "+proof.sourceMaterialPath);
        copy.SetFloat("_Freshness",proof.candidateFreshness);copy.SetColor("_BaseColor",proof.candidateBaseColor);copy.SetFloat("_Transmission",proof.candidateTransmission);
    }
    static readonly string[] SourceAppearanceTags={"RenderPipeline","RenderType","DisableBatching","Queue","IgnoreProjector"};
    static Dictionary<string,string> AppearanceFields(Material material)
    {
        var values=new Dictionary<string,string>(StringComparer.Ordinal);
        string Key(UnityEngine.Object value){if(value==null)return "null";return AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)?guid+"/"+id.ToString(System.Globalization.CultureInfo.InvariantCulture):"nonpersistent:"+value.GetType().Name+":"+value.name;}
        string F(float value)=>value.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+" [0x"+BitConverter.ToUInt32(BitConverter.GetBytes(value),0).ToString("x8")+"]";
        string V(Vector4 value)=>F(value.x)+","+F(value.y)+","+F(value.z)+","+F(value.w);
        if(material==null){values.Add("material","null");return values;}
        values.Add("shader",Key(material.shader));values.Add("shaderName",material.shader!=null?material.shader.name:"");values.Add("enableInstancing",material.enableInstancing.ToString());values.Add("renderQueue",material.renderQueue.ToString());values.Add("globalIlluminationFlags",material.globalIlluminationFlags.ToString());values.Add("doubleSidedGI",material.doubleSidedGI.ToString());values.Add("keywords",string.Join(";",material.shaderKeywords.OrderBy(k=>k,StringComparer.Ordinal)));
        for(int p=0;p<material.passCount;p++){string name=material.GetPassName(p);values.Add("pass/"+p+"/name",name);values.Add("pass/"+p+"/enabled",material.GetShaderPassEnabled(name).ToString());}
        foreach(string tag in SourceAppearanceTags){values.Add("tag/direct/"+tag,material.GetTag(tag,false,""));values.Add("tag/fallback/"+tag,material.GetTag(tag,true,""));}
        var shader=material.shader;if(shader!=null)for(int p=0;p<shader.GetPropertyCount();p++)
        {
            string name=shader.GetPropertyName(p);var type=shader.GetPropertyType(p);values.Add("property/"+p+"/name",name);values.Add("property/"+name+"/type",type.ToString());
            if(type==ShaderPropertyType.Texture){values.Add("property/"+name+"/textureGuidLocalId",Key(material.GetTexture(name)));var scale=material.GetTextureScale(name);var offset=material.GetTextureOffset(name);values.Add("property/"+name+"/scale",F(scale.x)+","+F(scale.y));values.Add("property/"+name+"/offset",F(offset.x)+","+F(offset.y));}
            else if(type==ShaderPropertyType.Color||type==ShaderPropertyType.Vector)values.Add("property/"+name+"/value",V(material.GetVector(name)));else if(type==ShaderPropertyType.Int)values.Add("property/"+name+"/value",material.GetInteger(name).ToString());else values.Add("property/"+name+"/value",F(material.GetFloat(name)));
        }
        return values;
    }
    static int LogAppearanceDifferences(string phase,Material source,Material copy,bool sourceInstancingOverride,bool fatal)
    {
        var expected=AppearanceFields(source);
        if(sourceInstancingOverride&&streetLeafAppearance.ContainsKey(source))
        {
            var approved=new Material(source);
            try{CopySourceAppearance(source,approved);ApplyCandidateStreetLeafAppearance(source,approved);approved.enableInstancing=true;expected=AppearanceFields(approved);}
            finally{UnityEngine.Object.DestroyImmediate(approved);}
        }
        var actual=AppearanceFields(copy);if(sourceInstancingOverride)expected["enableInstancing"]="True";int count=0;
        foreach(string key in expected.Keys.Union(actual.Keys,StringComparer.Ordinal).OrderBy(k=>k,StringComparer.Ordinal))
        {
            string a=expected.TryGetValue(key,out var av)?av:"<missing>",b=actual.TryGetValue(key,out var bv)?bv:"<missing>";if(a==b)continue;count++;
            string message="NATURE SOURCE PBR DIFFERENCE phase="+phase+" source="+(source!=null?source.name:"null")+" sourcePath="+AssetDatabase.GetAssetPath(source)+" copyPath="+AssetDatabase.GetAssetPath(copy)+" field="+key+" expected="+a+" actual="+b;
            if(fatal)Debug.LogError(message);else Debug.LogWarning(message);
        }
        if(count==0&&fatal)Debug.LogError("NATURE SOURCE PBR HASH DIFFERENCE without displayed field mismatch phase="+phase+" source="+(source!=null?source.name:"null"));return count;
    }
    static void RefreshAllSourceAppearancesAfterImports()
    {
        string candidatePath=AssetDatabase.GetAssetPath(candidate);int repaired=0;
        foreach(var pair in materials)
        {
            if(pair.Key==pair.Value||string.IsNullOrEmpty(candidatePath)||AssetDatabase.GetAssetPath(pair.Value)!=candidatePath)throw new InvalidOperationException("Post-import appearance refresh must target only this new candidate's cloned material subassets");
            repaired+=LogAppearanceDifferences("after-input-import-before-refresh",pair.Key,pair.Value,true,false);
            CopySourceAppearance(pair.Key,pair.Value);pair.Value.enableInstancing=true;ApplyCandidateStreetLeafAppearance(pair.Key,pair.Value);EditorUtility.SetDirty(pair.Value);ValidateSourceAppearance(pair.Key,pair.Value);
        }
        report.postImportAppearanceRefresh=true;report.postImportAppearanceFieldRepairs=repaired;
    }
    static void CopySourceAppearance(Material original,Material copy)
    {
        // new Material(original) alone resets ShaderGraph _QueueControl and
        // _AlphaToMask before persistence. Copy the actual imported source
        // explicitly after AddObjectToAsset, then allow only instancing=true.
        copy.CopyPropertiesFromMaterial(original);copy.globalIlluminationFlags=original.globalIlluminationFlags;copy.doubleSidedGI=original.doubleSidedGI;copy.renderQueue=original.renderQueue;copy.shaderKeywords=original.shaderKeywords;copy.enableInstancing=original.enableInstancing;
        for(int p=0;p<original.passCount;p++){string name=original.GetPassName(p);copy.SetShaderPassEnabled(name,original.GetShaderPassEnabled(name));}
        foreach(string tag in SourceAppearanceTags)if(copy.GetTag(tag,false,"")!=original.GetTag(tag,false,""))copy.SetOverrideTag(tag,original.GetTag(tag,false,""));
        if(copy.shader!=original.shader||NeonMapNaturalAssetValidation.MaterialAppearanceHash(copy)!=NeonMapNaturalAssetValidation.MaterialAppearanceHash(original)){LogAppearanceDifferences("strict-copy-before-instancing",original,copy,false,true);throw new InvalidOperationException("Actual imported source PBR changed during nature material copy: "+original.name);}
    }
    static void ValidateSourceAppearance(Material original,Material copy)
    {
        var expected=new Material(original);
        try
        {
            CopySourceAppearance(original,expected);expected.enableInstancing=true;ApplyCandidateStreetLeafAppearance(original,expected);
            if(copy==null||!copy.enableInstancing||copy.shader!=original.shader||NeonMapNaturalAssetValidation.MaterialAppearanceHash(copy)!=NeonMapNaturalAssetValidation.MaterialAppearanceHash(expected)){LogAppearanceDifferences("strict-clone-validation",original,copy,true,true);throw new InvalidOperationException("Nature material differs from actual source beyond instancing and the explicitly reported candidate street leaf treatment: "+original.name);}
        }
        finally{UnityEngine.Object.DestroyImmediate(expected);}
    }
    static void ValidateAllSourceAppearances()
    {
        foreach(var pair in materials)ValidateSourceAppearance(pair.Key,pair.Value);
        if(streetLeafAppearance.Count!=2||report.streetLeafAppearanceOverrides.Count!=2)throw new InvalidOperationException("Both exact street leaf clone treatments must be reported and verified");
        foreach(var pair in streetLeafAppearance){if(!materials.TryGetValue(pair.Key,out var copy))throw new InvalidOperationException("Reported street leaf clone was not published");pair.Value.candidateAppearanceSha256=NeonMapNaturalAssetValidation.MaterialAppearanceHash(copy);}
        report.approvedStreetLeafCloneAppearanceVerified=true;
    }
    static Material Material(Material original)
    {
        if(original==null||original.shader==null||!original.shader.isSupported)throw new InvalidOperationException("New source PBR material/shader missing or unsupported");
        if(materials.TryGetValue(original,out var m))return m;
        m=new Material(original){name=original.name};AssetDatabase.AddObjectToAsset(m,candidate);CopySourceAppearance(original,m);m.enableInstancing=true;ApplyCandidateStreetLeafAppearance(original,m);EditorUtility.SetDirty(m);ValidateSourceAppearance(original,m);materials.Add(original,m);return m;
    }
    static float Radius(IEnumerable<Vector3> vertices){float r=0;foreach(var v in vertices)r=Mathf.Max(r,new Vector2(v.x,v.z).magnitude);return r;}
    static void AddFace(Face f)
    {
        if(Degenerate(f.a,f.b,f.c)){report.degenerateTrianglesIgnored++;return;}
        for(int z=Mathf.FloorToInt(Mathf.Min(f.a.y,Mathf.Min(f.b.y,f.c.y))/32);z<=Mathf.FloorToInt(Mathf.Max(f.a.y,Mathf.Max(f.b.y,f.c.y))/32);z++)
        for(int x=Mathf.FloorToInt(Mathf.Min(f.a.x,Mathf.Min(f.b.x,f.c.x))/32);x<=Mathf.FloorToInt(Mathf.Max(f.a.x,Mathf.Max(f.b.x,f.c.x))/32);x++)
        {var k=new Vector2Int(x,z);if(!faces.TryGetValue(k,out var l))faces.Add(k,l=new List<Face>());l.Add(f);}
    }
    static bool RoadClear(Vector2 p,float r)
    {for(int z=Mathf.FloorToInt((p.y-r)/32);z<=Mathf.FloorToInt((p.y+r)/32);z++)for(int x=Mathf.FloorToInt((p.x-r)/32);x<=Mathf.FloorToInt((p.x+r)/32);x++)if(faces.TryGetValue(new Vector2Int(x,z),out var list))foreach(var f in list)if(InTriangle(p,f.a,f.b,f.c)||Distance(p,f.a,f.b)<=r||Distance(p,f.b,f.c)<=r||Distance(p,f.c,f.a)<=r)return false;return true;}
    static void ReadForest(int x,int z)
    {
        var bank=Resources.Load<NeonForestBank>("NeonForest/Bank");
        if(bank==null||bank.species==null||bank.species.Length==0||bank.billboard==null)throw new InvalidOperationException("Actual native forest bank incomplete");
        NeonForestChunk.Cell[] cells=null;var read=NeonMapVegetation.ReadCellsForEditorAudit(x,z,value=>cells=value);
        try{while(read.MoveNext()){}}finally{(read as IDisposable)?.Dispose();}
        if(cells==null||cells.Length!=16)throw new InvalidOperationException("Actual native recipe did not return16 cells");report.nativeForestCells+=cells.Length;
        var localRadius=new float[bank.species.Length];var localBend=new float[localRadius.Length];var wind=new float[localRadius.Length];
        for(int i=0;i<localRadius.Length;i++)
        {
            var species=bank.species[i];if(species.near==null||species.near.Length==0||species.middle==null||species.middle.Length==0||species.views==null||species.views.Length!=4||!(species.heightFraction>0))throw new InvalidOperationException("Complete native near/middle/four-view source required");
            foreach(var parts in new[]{species.near,species.middle})foreach(var part in parts)
            {
                if(part.mesh==null)throw new InvalidOperationException("Actual native crown mesh missing");
                localRadius[i]=Mathf.Max(localRadius[i],Radius(part.mesh.vertices));Envelope(part.material,out float bend,out float gust);localBend[i]=Mathf.Max(localBend[i],bend);wind[i]=Mathf.Max(wind[i],gust);
            }
            foreach(var material in species.views){Envelope(material,out float bend,out float gust);localBend[i]=Mathf.Max(localBend[i],bend);wind[i]=Mathf.Max(wind[i],gust);}
        }
        var billboard=bank.billboard.vertices;if(billboard.Length==0)throw new InvalidOperationException("Actual native billboard vertices missing");
        foreach(var cell in cells)foreach(var tree in cell.trees)
        {
            if(tree.species<0||tree.species>=bank.species.Length)throw new InvalidOperationException("Native tree species index invalid");
            int i=tree.species;var s=bank.species[i];float scale=tree.height*tree.width;
            float radius=(localRadius[i]+localBend[i])*scale;float height=tree.height/s.heightFraction;
            float offset=new Vector2(s.crownOffset.x,s.crownOffset.z).magnitude*scale;
            foreach(var v in billboard)
            {
                // This encloses every camera-facing orientation used by the
                // actual renderer; vertical baseFraction does not affect XZ.
                float horizontal=v.x*height*s.aspect*tree.width;
                radius=Mathf.Max(radius,Mathf.Sqrt(horizontal*horizontal+v.z*v.z)+offset+localBend[i]*Mathf.Abs(height*s.aspect*tree.width));
            }
            radius+=wind[i]+.02f;
            var item=new TreeCircle{position=new Vector2(tree.position.x,tree.position.z),radius=radius};report.originalForestTrees++;
            nativeForestTreeBits.Append(x).Append('|').Append(z).Append('|').Append(BitConverter.SingleToInt32Bits(tree.position.x)).Append('|').Append(BitConverter.SingleToInt32Bits(tree.position.y)).Append('|').Append(BitConverter.SingleToInt32Bits(tree.position.z)).Append('|').Append(BitConverter.SingleToInt32Bits(tree.height)).Append('|').Append(BitConverter.SingleToInt32Bits(tree.width)).Append('|').Append(BitConverter.SingleToInt32Bits(tree.yaw)).Append('|').Append(tree.species).Append('\n');
            int r=Mathf.CeilToInt(item.radius/32);var centre=new Vector2Int(Mathf.FloorToInt(item.position.x/32),Mathf.FloorToInt(item.position.y/32));
            for(int zz=centre.y-r;zz<=centre.y+r;zz++)for(int xx=centre.x-r;xx<=centre.x+r;xx++){var key=new Vector2Int(xx,zz);if(!forest.TryGetValue(key,out var list))forest.Add(key,list=new List<TreeCircle>());list.Add(item);}
        }
    }
    static void Envelope(Material material,out float localBend,out float worldWind)
    {
        if(material==null)throw new InvalidOperationException("Native crown material missing");
        localBend=material.HasProperty("_SwardBend")?Mathf.Abs(material.GetFloat("_SwardBend")):0;
        float gust=material.HasProperty("_Wind")?Mathf.Abs(material.GetFloat("_Wind")):0;
        if(material.HasProperty("_Lawn")){float lawn=material.GetFloat("_Lawn");if(lawn<0||lawn>1)throw new InvalidOperationException("Native lawn wind envelope outside source policy");}
        // Actual GrassWind: |(1,.4)| * |sin+.24sin| * Wind *
        // strength<=1 * (1+.55*Rain), with Rain in its authored[0,1].
        worldWind=Mathf.Sqrt(1.16f)*1.24f*gust*1.55f;
        if(float.IsNaN(localBend)||float.IsInfinity(localBend)||float.IsNaN(worldWind)||float.IsInfinity(worldWind))throw new InvalidOperationException("Nonfinite native crown displacement");
    }
    static bool OverlayClear(Park park,NeonMasterPlan plan,Vector2 p,float radius)
    {
        // Ground order is the actual TopFill order. Earlier Urban/Hills below
        // this Park do not prohibit it; later nonpark triangles conservatively
        // do. All water/pier records come after Ground in the source contract.
        for(int i=park.id+1;i<plan.Ground.Count;i++)if(plan.Ground[i].color!=NeonMasterPlan.Park&&CircleTriangles(p,radius,plan.Ground[i].triangles))return false;
        foreach(var water in plan.Waters)if(CircleTriangles(p,radius,water.triangles))return false;
        return true;
    }
    static bool CircleTriangles(Vector2 p,float radius,Vector2[] triangles)
    {
        for(int i=0;i+2<triangles.Length;i+=3)
        {
            var a=triangles[i];var b=triangles[i+1];var c=triangles[i+2];if(Degenerate(a,b,c))continue;
            if(InTriangle(p,a,b,c)||Distance(p,a,b)<=radius||Distance(p,b,c)<=radius||Distance(p,c,a)<=radius)return true;
        }return false;
    }
    static bool Degenerate(Vector2 a,Vector2 b,Vector2 c)=>Math.Abs(((double)b.x-a.x)*((double)c.y-a.y)-((double)b.y-a.y)*((double)c.x-a.x))<=1e-10;
    static bool ForestConflict(Vector2 p,float r)
    {for(int z=Mathf.FloorToInt((p.y-r)/32);z<=Mathf.FloorToInt((p.y+r)/32);z++)for(int x=Mathf.FloorToInt((p.x-r)/32);x<=Mathf.FloorToInt((p.x+r)/32);x++)if(forest.TryGetValue(new Vector2Int(x,z),out var list))foreach(var t in list)if((t.position-p).sqrMagnitude<(r+t.radius)*(r+t.radius))return true;return false;}
    static Park ReadPark(int id,NeonMasterPlan.Fill fill)
    {
        var p=new Park{id=id,fill=fill};var map=new Dictionary<string,(Vector2 a,Vector2 b,int n)>();
        string K(Vector2 v)=>BitConverter.SingleToInt32Bits(v.x)+","+BitConverter.SingleToInt32Bits(v.y);
        for(int i=0;i<fill.triangles.Length;i+=3)for(int j=0;j<3;j++){var a=fill.triangles[i+j];var b=fill.triangles[i+(j+1)%3];string aa=K(a),bb=K(b),k=StringComparer.Ordinal.Compare(aa,bb)<0?aa+"|"+bb:bb+"|"+aa;map.TryGetValue(k,out var old);map[k]=(a,b,old.n+1);}
        foreach(var e in map.Values)if(e.n==1)p.edges.Add((e.a,e.b));return p;
    }
    static bool Inside(Vector2[] t,Vector2 p){for(int i=0;i<t.Length;i+=3)if(InTriangle(p,t[i],t[i+1],t[i+2]))return true;return false;}
    static bool InTriangle(Vector2 p,Vector2 a,Vector2 b,Vector2 c)
    {if(Degenerate(a,b,c))return false;double Cross(Vector2 x,Vector2 y,Vector2 q)=>(double)(y.x-x.x)*(q.y-x.y)-(double)(y.y-x.y)*(q.x-x.x);double x=Cross(a,b,p),y=Cross(b,c,p),z=Cross(c,a,p);return x>=0&&y>=0&&z>=0||x<=0&&y<=0&&z<=0;}
    static float Distance(Vector2 p,Vector2 a,Vector2 b){var d=b-a;float t=d.sqrMagnitude>0?Mathf.Clamp01(Vector2.Dot(p-a,d)/d.sqrMagnitude):0;return Vector2.Distance(p,a+d*t);}
    static string BankHash(NeonMapNaturalAssetBank bank)=>NeonMapNaturalAssetValidation.GeometryHash(bank);
    static string Hash(byte[] data){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(data)).Replace("-","").ToLowerInvariant();}
}
#endif
