#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UObject=UnityEngine.Object;

// Actual current-map Editor control. Original C1 reference has ONLY its class
// identifier renamed; both recipes use real current terrain/ROW/POI/parcel
// queries. No synthetic masks, roots, waiting clock or ground plane is accepted.
public static class NeonVegetationCellSlicesValidation
{
    const BindingFlags Hidden=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    const string World="Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    const string Runtime="Assets/Scripts/OpenWorld/NeonMapVegetation.cs";
    const string ExpectedRuntime="1a008a814e02e5e429cd4b80a518e8f284e0809f77db90cca041f050a8f263b3";
    const string Reference="Assets/Editor/CityCompletion20261115/NeonMapVegetationC1Reference.cs";
    const string ExpectedReference="372a144e4810538f69bc832780212fb79e273b63e6eb5e52af0f24bb7ca655f9";
    const string Original="Tools/CityCompletion20261114/NextUpgrade/Root/SourceInstallationModernC2/Before/Assets/Scripts/OpenWorld/NeonMapVegetation.cs";
    const string ExpectedOriginal="9f07a8d6efc89675f9f7a545904dfa169b7fe692c506e01ee62d02d45d017eab";
    const string PriorFailure="Projektmaterial/Strassenausbau/CityCompletion20261115/VegetationCellNative02/Actual-Cells.json";
    const string ExpectedPriorFailure="0731f2cf3bf5f919cec493e55bfef1dfe8e810287ca6e419000382cb8c485243";
    const string VariantResourceFile="Assets/Resources/NeonMapBuildingVariants/Bank.asset";
    const string PriorGroundFailure="Projektmaterial/Strassenausbau/CityCompletion20261115/VegetationDomainNative03/Actual-Cells.json";
    const string ExpectedPriorGroundFailure="f9f835896846ea7ba88b4b7d2de9cc5b3345901a094ecd95c3f68e434bc55a35";
    const string Ground04="Projektmaterial/Strassenausbau/CityCompletion20261115/VegetationGroundDiagnostic04/Actual-Cells.json";
    const string ExpectedGround04="d03fd7781aa95d8a11b4ffb7219517ef619dc1e4667707de2c100e3c323724cb";
    const string GroundCorpus="Tools/CityCompletion20261115/Performance/NativeGroundCover05/Historical-Ground04-Corpus.json";
    const string ExpectedGroundCorpus="64970d70166d2f810dfea978c6997cf93bce7ece0a63e04fb29d72d8c6fe4625";
    const string ExpectedTerrain="b79095782949b3c666e7db638f20307753b46d0b92dba915f62665a6b75a005f";
    static readonly Vector2Int[] Chunks={new Vector2Int(3,7),new Vector2Int(7,7),new Vector2Int(9,6),new Vector2Int(5,5)};
    static readonly string[] Metrics={"MaximumCandidateSliceMilliseconds","MaximumCandidateQueryMilliseconds","MaximumStemBuildMilliseconds","MaximumStemAttachMilliseconds","CandidateSlices"};
    [Serializable] sealed class Pin{public string path,before,after;public bool unchanged;}
    [Serializable] sealed class CellProof{public int chunkX,chunkZ,cell,trees;public string oldHash,currentHash,correctedReferenceHash;public int originalTrees,removedOriginalRoots;public bool rawHistoricalHashMatches,exactPoseSpeciesMatrixAndOrder;}
    [Serializable] sealed class GroundProof{public Vector3 root,hit;public int species,triangle;public ulong terrainColliderId;public float verticalError;public bool actualNativeTerrainTriangle;}
    [Serializable] sealed class StemProof{public int cell,trees,vertices,triangles;public ulong colliderId;public string correctedReferenceMeshHash,actualMeshHash;public bool actualProductionBuildChunk,exact;}
    [Serializable] sealed class ColliderHit
    {
        public string name,path,meshName,registrationProblem;public ulong colliderId,meshId,tagRootId;
        public int triangle,sourceTriangleCount,rawRegisteredCover=255,coversLength,registeredKeys,cookingOptions;
        public float distance,verticalError,trianglePointHeightDelta;public Vector3 point,normal,barycentric,triangleA,triangleB,triangleC,reconstructedTrianglePoint;
        public Bounds bounds,meshBounds;public Matrix4x4 localToWorld;
        public bool eligibleOriginalTerrainCollider,tagExists,tagSourceMatches,tagMeshMatches,coverIndexValid,isGroundHitResult,tagRootActive,tagActive,colliderEnabled,colliderActive,ownerReady,tagInEveryRegisteredBucket;
        public long groupExpected,groupActual;
    }
    [Serializable] sealed class GroundDiagnostic
    {
        public int index,species,nativePointCover,nearestRegisteredCover=255;public Vector3 root;public float nativePointHeight,verticalError;
        public bool physicalDomain,currentCanPlant,referenceCanPlant,nearestEligibleHit,nearestOwnedHit,pointCoverAndHitCoverDiffer;
        public bool missingHitFailure,registrationFailure,wrongCoverFailure,heightFailure,domainFailure,reservationFailure,diagnosticExceptionFailure,passed;
        public string failureKinds,exception;public ColliderHit nearestOriginal,nearestAnyOwned;
        public int testedOriginalColliders,testedOwnedColliders;public List<ColliderHit> actualOwnedHits=new List<ColliderHit>();
    }
    [Serializable] sealed class TerrainProof{public string name,before,after;public ulong colliderId;public bool unchanged;}
    [Serializable] sealed class UnsupportedRoot{public Vector3 root;public int species,rawX,rawZ;public string reason;}
    [Serializable] sealed class RemovedRoot{public int chunkX,chunkZ,cell,originalIndex,species,rawX,rawZ;public Vector3 root;public float height,width,yaw;public Matrix4x4 matrix;public bool matchesHistorical25,outsideActualPhysicalDomain;}
    [Serializable] sealed class BadCoverRoot{public Vector3 root,triangleA,triangleB,triangleC;public int species,pointCover,registeredCover,triangle;public ulong colliderId;public string colliderName,colliderPath;}
    [Serializable] sealed class Ground04Corpus{public string sourcePath,sourceSha256;public int actualRoots,actualGood,actualWrongCover;public List<BadCoverRoot> badRoots=new List<BadCoverRoot>();public List<TerrainProof> terrain=new List<TerrainProof>();public List<SupportChunk> supportChunks=new List<SupportChunk>();}
    [Serializable] sealed class CoverRemovedRoot{public RemovedRoot original;public int mask;public bool noDryFacet,mixedHardSeam,historical191;}
    [Serializable] sealed class CoverProof{public Vector2 point;public string purpose;public int numericMask,nativeTriangleMask,nativeWaterbedMask,pointCover,nearestCover=255;public bool numericalGreen,actualNearestHit,numericKindsProvedByNative,conservativeHardSeamProved,passed;public string failure;public ulong colliderId;public int triangle;}
    [Serializable] sealed class SupportChunk{public int x,z,terrainColliderParts;public bool recipeChunk;public string source="actual production native terrain/roads";}
    [Serializable] sealed class Report
    {
        public int schema=6;public string utc,finishedUtc,output,error,runtimeSha256,referenceSha256,originalSha256;
        public string referenceMode,priorFailedReportSha256,variantBankSha256,variantGeometrySha256,urbanInputSha256;
        public int physicalEnvelopeSchema,originalTrees,correctedReferenceTrees,historical25Matches,rawHistoricalMatchingCells,queryDomainRejects,oldQueryAccepts;
        public bool historicalFailurePreserved,immutableC1AlgorithmOnSameCurrentInputs=true;
        public bool groundScanCompleted,groundPassed,nativeNonGroundChecksCompleted,priorGroundFailurePreserved;
        public int groundFailures,missingHitFailures,registrationFailures,wrongCoverFailures,heightFailures,domainFailures,reservationFailures,diagnosticExceptionFailures;
        public string priorGroundFailureSha256;
        public List<GroundDiagnostic> groundDiagnostics=new List<GroundDiagnostic>();
        public List<CoverRemovedRoot> coverRemovedRoots=new List<CoverRemovedRoot>();public List<CoverProof> coverProofs=new List<CoverProof>();
        public int historical191Matches,additionalCoverRejectedRoots,exclusiveHardSeamRejections,noDryFacetRejections,cacheEvictionChunkControls,physicalDomainEdgeControls;
        public bool nativeClassifierProved,terrainMatchesActual04,cacheClassifierStable,cover191ProvenancePreserved;
        public long coverQueries,coverCacheHits,coverCacheMisses,coverCacheEvictions;public int coverCachedChunks,coverCachedTiles;public double maximumCoverTileBuildMs;
        public List<string> classifierFailures=new List<string>();
        public int nativeDryFaces,nativeWaterbedFaces,oracleNeighborSupportChunks;
        public string previousClassifierProofSha256,activeExternalBankPath,activeExternalBankSha256;
        public List<RemovedRoot> removedOriginalRoots=new List<RemovedRoot>();
        public string scope="Actual Editor current native-map terrain/road/POI/parcel queries; immutable C1 synchronous algorithm on the same current inputs versus installed incremental recipe with physical-domain AND native emitted-ground cover guards; historical191 cover exclusions and any additional hard seams are reported separately. Raw C1 hashes are preserved separately; only out-of-domain roots are removed in a stable reference copy, never from current output. All64 recipe cells/4recipe chunks; additional actual terrain-support chunks derived from genuine accepted roots crossing recipe seams, ordered pose/species/matrix bits, original actual canopy/stem bank; all produced roots are raycast against the original eligible native terrain collider set, with additional owned-collider hit/registration/cover/triangle diagnostics. Every failure is retained; no root is filtered to obtain Ground PASS. One real production BuildChunk validates attached synchronous stem collider meshes against the explicitly corrected same-input C1 reference. Diagnostic collection completion is separate from Ground/overall acceptance; any failed Ground row keeps passed/completed false. No rendering/FPS/Windows acceptance.";
        public bool passed,completed,cleanupCompleted,sceneSetupRestored,sourceScenesClean,sourceFilesUnchanged,stateRestored;
        public bool actualNativeQueries=true,apiDoublesUsed=false,syntheticRootsUsed=false,asynchronousColliderPolicyChanged=false,WindowsTested=false,framebufferCaptured=false,FPSMeasured=false;
        public int recipeChunks=4,terrainSupportChunks,additionalSupportChunks;
        public List<UnsupportedRoot> unsupportedRoots=new List<UnsupportedRoot>();public List<SupportChunk> supportChunks=new List<SupportChunk>();
        public int exactCells,trees,queryComparisons,queryAccepts,queryRejects,currentYields,referenceYields,cacheCopiesChecked,cancelAtRealYieldCases,actualStemColliderCells;
        public double observedMaximumCandidateSliceMs,observedMaximumCandidateQueryMs,observedMaximumStemBuildMs,observedMaximumStemAttachMs;
        public int observedCandidateSlices;public float maximumGroundError;
        public List<Pin> files=new List<Pin>();public List<CellProof> cells=new List<CellProof>();public List<GroundProof> ground=new List<GroundProof>();public List<StemProof> stems=new List<StemProof>();public List<TerrainProof> terrain=new List<TerrainProof>();public List<string> failures=new List<string>();
        public string limits="Timing counters describe this native fixture, not measured driving/FPS. Ground proof covers original native terrain/roads and current reservation queries; any CURRENT root outside physical domain remains an unsupported failure; removed original-reference roots are explicit intended domain corrections, never synthetic terrain; historical25/8491 are a four-chunk C1-bank check only, not global or C2-mask counts; it is not a full streamed-world obstacle, vegetation-render,74-lawn or198-forest acceptance. Individual synchronous queries/cooking may exceed2ms. Cancel proof uses a real yielded PrepareCells boundary; no artificial delay is injected.";
    }
    sealed class Terrain{public MeshCollider collider;public TerrainProof proof;}
    sealed class NumericalState
    {
        readonly Type type;readonly Dictionary<string,DictionaryEntry[]> maps=new Dictionary<string,DictionaryEntry[]>();readonly Vector2Int[] order;readonly bool ready;readonly Dictionary<FieldInfo,object> metrics=new Dictionary<FieldInfo,object>();
        public NumericalState(Type t)
        {
            type=t;foreach(string name in new[]{"cache","references"}){var d=(IDictionary)F(t,name).GetValue(null);var a=new DictionaryEntry[d.Count];d.CopyTo(a,0);maps.Add(name,a);}order=((Queue<Vector2Int>)F(t,"order").GetValue(null)).ToArray();ready=(bool)F(t,"referencesReady").GetValue(null);
            if(t==typeof(NeonMapVegetation))foreach(string name in Metrics){var f=F(t,"<"+name+">k__BackingField");metrics.Add(f,f.GetValue(null));}
        }
        public void ClearForFreshNativeQueries(){foreach(string n in maps.Keys)((IDictionary)F(type,n).GetValue(null)).Clear();((Queue<Vector2Int>)F(type,"order").GetValue(null)).Clear();F(type,"referencesReady").SetValue(null,false);foreach(var p in metrics)p.Key.SetValue(null,p.Key.FieldType==typeof(int)?(object)0:0d);}
        public void Restore(){foreach(var p in maps){var d=(IDictionary)F(type,p.Key).GetValue(null);d.Clear();foreach(var e in p.Value)d.Add(e.Key,e.Value);}var q=(Queue<Vector2Int>)F(type,"order").GetValue(null);q.Clear();foreach(var v in order)q.Enqueue(v);F(type,"referencesReady").SetValue(null,ready);foreach(var p in metrics)p.Key.SetValue(null,p.Value);}
        public bool Same()
        {
            foreach(var p in maps){var d=(IDictionary)F(type,p.Key).GetValue(null);if(d.Count!=p.Value.Length)return false;foreach(var e in p.Value)if(!d.Contains(e.Key)||!ReferenceEquals(d[e.Key],e.Value))return false;}
            return ((Queue<Vector2Int>)F(type,"order").GetValue(null)).SequenceEqual(order)&&(bool)F(type,"referencesReady").GetValue(null)==ready&&metrics.All(p=>Equals(p.Key.GetValue(null),p.Value));
        }
    }
    static FieldInfo F(Type t,string n)=>t.GetField(n,Hidden)??throw new InvalidOperationException(t.Name+" missing field "+n);
    static void Need(bool b,string s){if(!b)throw new InvalidOperationException(s);}
    static string Hash(byte[] b){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    static string HashFile(string p)=>Hash(File.ReadAllBytes(p));
    static void PinFile(Report r,string p){Need(File.Exists(p),"Actual source missing: "+p);if(!r.files.Any(v=>v.path==p))r.files.Add(new Pin{path=p,before=HashFile(p)});}
    static void PinAsset(Report r,UObject value){Need(value!=null,"Actual source asset missing");string p=AssetDatabase.GetAssetPath(value);Need(!string.IsNullOrEmpty(p),"Actual persistent source required");foreach(var d in AssetDatabase.GetDependencies(p,true))if(File.Exists(d)){PinFile(r,d);if(File.Exists(d+".meta"))PinFile(r,d+".meta");}}
    static int Drain(IEnumerator work){int yields=0;try{while(work.MoveNext()){yields++;if(work.Current is IEnumerator nested)yields+=Drain(nested);}}finally{(work as IDisposable)?.Dispose();}return yields;}
    static void V(BinaryWriter w,Vector3 p){w.Write(p.x);w.Write(p.y);w.Write(p.z);}
    static string CellHash(NeonForestChunk.Cell cell)
    {
        Need(cell!=null&&cell.trees!=null,"Native cell missing");using(var b=new MemoryStream())using(var w=new BinaryWriter(b))
        {
            V(w,cell.bounds.center);V(w,cell.bounds.size);w.Write(cell.trees.Length);foreach(var t in cell.trees){V(w,t.position);w.Write(t.height);w.Write(t.width);w.Write(t.yaw);w.Write(t.species);var m=t.Matrix;for(int i=0;i<16;i++)w.Write(m[i]);}
            foreach(var a in new[]{cell.shrubs,cell.ferns,cell.nettles,cell.wildflowers}){Need(a!=null,"Native secondary array missing");w.Write(a.Length);foreach(var m in a)for(int i=0;i<16;i++)w.Write(m[i]);}return Hash(b.ToArray());
        }
    }
    static string MeshHash(Mesh m,Matrix4x4 matrix)
    {
        Need(m!=null&&m.isReadable,"Native source mesh unreadable");using(var b=new MemoryStream())using(var w=new BinaryWriter(b))
        {for(int i=0;i<16;i++)w.Write(matrix[i]);V(w,m.bounds.center);V(w,m.bounds.size);w.Write(m.vertexCount);foreach(var v in m.vertices)V(w,v);w.Write(m.subMeshCount);for(int s=0;s<m.subMeshCount;s++){var a=m.GetIndices(s);w.Write(a.Length);foreach(var t in a)w.Write(t);}return Hash(b.ToArray());}
    }
    static uint CandidateHash(int x,int z){unchecked{uint h=(uint)x*374761393u+(uint)z*668265263u+2246822519u;return(h^(h>>13))*1274126177u^(((h^(h>>13))*1274126177u)>>16);}}
    static string Mode()
    {
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-vegetation-domain-reference-mode");
        Need(at>=0&&at+1<args.Length,"Explicit historical-c1-bank or current-inputs reference mode required");string value=args[at+1];
        Need(value=="historical-c1-bank"||value=="current-inputs","Unknown reference mode");return value;
    }
    static string RootKey(Vector3 p,int species)=>BitConverter.SingleToInt32Bits(p.x).ToString("x8")+":"+BitConverter.SingleToInt32Bits(p.y).ToString("x8")+":"+BitConverter.SingleToInt32Bits(p.z).ToString("x8")+":"+species;
    static NeonForestChunk.Cell[] CorrectedReference(Report r,Report prior,Ground04Corpus corpus,Vector2Int chunk,NeonForestChunk.Cell[] raw,HashSet<string> removed,List<NeonForestLayout.Tree> coverRejected)
    {
        var approved=new Dictionary<string,UnsupportedRoot>();foreach(var old in prior.unsupportedRoots)approved.Add(RootKey(old.root,old.species),old);
        var result=new NeonForestChunk.Cell[16];
        for(int cell=0;cell<16;cell++)
        {
            var original=raw[cell];string rawHash=CellHash(original);var previous=prior.cells.Single(p=>p.chunkX==chunk.x&&p.chunkZ==chunk.y&&p.cell==cell);
            bool same=rawHash==previous.oldHash;r.rawHistoricalMatchingCells+=same?1:0;
            if(r.referenceMode=="historical-c1-bank")Need(same&&previous.oldHash==previous.currentHash&&previous.exactPoseSpeciesMatrixAndOrder,"Historical C1-bank raw cell changed");
            var keep=new List<NeonForestLayout.Tree>();r.originalTrees+=original.trees.Length;
            for(int index=0;index<original.trees.Length;index++)
            {
                var tree=original.trees[index];var p=new Vector2(tree.position.x,tree.position.z);
                if(NeonMapGrassSurface.InPhysicalDomain(p))
                {
                    if(NeonExactMapTerrain.NativeGroundIsGreen(p,out int mask)){keep.Add(tree);continue;}
                    string coverId=RootKey(tree.position,tree.species);bool historicalCover=corpus.badRoots.Any(v=>RootKey(v.root,v.species)==coverId);
                    bool mixed=(mask&7)!=0&&(mask&~7)!=0;var coverCell=NeonMapGrassSurface.RawCell(p);
                    r.coverRemovedRoots.Add(new CoverRemovedRoot{original=new RemovedRoot{chunkX=chunk.x,chunkZ=chunk.y,cell=cell,originalIndex=index,root=tree.position,height=tree.height,width=tree.width,yaw=tree.yaw,species=tree.species,matrix=tree.Matrix,rawX=coverCell.x,rawZ=coverCell.y},mask=mask,noDryFacet=mask==0,mixedHardSeam=mixed,historical191=historicalCover});coverRejected.Add(tree);
                    if(historicalCover)r.historical191Matches++;else r.additionalCoverRejectedRoots++;
                    if(mixed)r.exclusiveHardSeamRejections++;if(mask==0)r.noDryFacetRejections++;continue;
                }
                string id=RootKey(tree.position,tree.species);bool historical=approved.TryGetValue(id,out var proof);var rawCell=NeonMapGrassSurface.RawCell(p);
                if(r.referenceMode=="historical-c1-bank")Need(historical&&proof.rawX==rawCell.x&&proof.rawZ==rawCell.y,"Undeclared historical out-of-domain root");
                Need(removed.Add(id),"Duplicate removed original root identity");
                r.removedOriginalRoots.Add(new RemovedRoot{chunkX=chunk.x,chunkZ=chunk.y,cell=cell,originalIndex=index,root=tree.position,height=tree.height,width=tree.width,yaw=tree.yaw,species=tree.species,matrix=tree.Matrix,rawX=rawCell.x,rawZ=rawCell.y,matchesHistorical25=historical,outsideActualPhysicalDomain=true});
                if(historical)r.historical25Matches++;
            }
            // Preserve exact bounds, non-tree arrays and surviving tree bits/order.
            // Never mutate frozen C1 cells, and never filter CURRENT cells.
            result[cell]=new NeonForestChunk.Cell{bounds=original.bounds,trees=keep.ToArray(),shrubs=original.shrubs,ferns=original.ferns,nettles=original.nettles,wildflowers=original.wildflowers};
            r.correctedReferenceTrees+=keep.Count;
        }
        return result;
    }
    static void QueryComparisons(Report r)
    {
        foreach(var key in Chunks)for(int cz=0;cz<4;cz++)for(int cx=0;cx<4;cx++)
        {
            float x0=-5000+key.x*1000,z0=-5000+key.y*1000;
            for(float z=z0+cz*250+8;z<z0+(cz+1)*250;z+=16)for(float x=x0+cx*250+8;x<x0+(cx+1)*250;x+=16)
            {
                uint h=CandidateHash(Mathf.RoundToInt(x),Mathf.RoundToInt(z));var p=new Vector2(x+((h&255)/255f-.5f)*6,z+(((h>>8)&255)/255f-.5f)*6);
                bool old=NeonMapVegetationC1Reference.CanPlant(p,7),domain=NeonMapGrassSurface.InPhysicalDomain(p),current=NeonMapVegetation.CanPlant(p,7);Need(current==(old&&domain&&NeonExactMapTerrain.NativeGroundIsGreen(p,out _)),"Actual same-input reservation/ROW policy changed beyond declared domain/emitted-cover guards at "+p);r.queryComparisons++;if(old)r.oldQueryAccepts++;if(old&&!domain)r.queryDomainRejects++;if(current)r.queryAccepts++;else r.queryRejects++;
            }
        }
        Need(r.queryAccepts>0&&r.queryRejects>0,"Native query controls require genuine acceptance and exclusion");
    }
    static void Cancel(Report r,Vector2Int key)
    {
        var cache=(IDictionary)F(typeof(NeonMapVegetation),"cache").GetValue(null);Need(!cache.Contains(key),"Fresh native cancellation key required");bool published=false;var work=NeonMapVegetation.ReadCellsForEditorAudit(key.x,key.y,value=>published=true);
        try{Need(work.MoveNext(),"Actual PrepareCells did not yield");Need(!published&&!cache.Contains(key),"Incomplete native chunk/cell was published before a real yield");}
        finally{(work as IDisposable)?.Dispose();}
        Need(!published&&!cache.Contains(key),"Disposed native preparation published a partial result");r.cancelAtRealYieldCases++;
    }
    static void AddTerrainSupport(Report r,Transform owner,Vector2Int key,HashSet<Vector2Int> built,List<Terrain> terrain)
    {
        if(!built.Add(key))return;Need(built.Count<=16,"Bounded actual terrain-support corpus exceeded");
        var node=new GameObject("Current original-map terrain/roads "+key);node.transform.SetParent(owner,false);
        Drain(NeonExactMapTerrain.BuildChunk(node.transform,key.x,key.y,true));Drain(NeonExactRoadWorld.Build(node.transform,key.x,key.y));
        var support=new SupportChunk{x=key.x,z=key.y,recipeChunk=Chunks.Contains(key)};
        foreach(var c in node.GetComponentsInChildren<MeshCollider>(true))if(NeonMapGrassSurface.IsTerrainCollider(c)){var p=new TerrainProof{name=c.name,colliderId=EntityId.ToULong(c.GetEntityId()),before=MeshHash(c.sharedMesh,c.transform.localToWorldMatrix)};terrain.Add(new Terrain{collider=c,proof=p});r.terrain.Add(p);support.terrainColliderParts++;}
        Need(support.terrainColliderParts>0,"Actual declared support cell produced no native terrain collider: "+key);r.supportChunks.Add(support);r.terrainSupportChunks=built.Count;if(!support.recipeChunk)r.additionalSupportChunks++;
    }
    sealed class CoverCacheState
    {
        readonly IDictionary chunks;readonly DictionaryEntry[] entries;readonly Vector2Int[] order;readonly Dictionary<FieldInfo,object> metrics=new Dictionary<FieldInfo,object>();
        public CoverCacheState()
        {
            chunks=(IDictionary)F(typeof(NeonExactMapTerrain),"groundCoverChunks").GetValue(null);entries=new DictionaryEntry[chunks.Count];chunks.CopyTo(entries,0);order=((Queue<Vector2Int>)F(typeof(NeonExactMapTerrain),"groundCoverOrder").GetValue(null)).ToArray();
            foreach(string n in new[]{"groundCoverTiles","groundCoverQueries","groundCoverHits","groundCoverMisses","groundCoverEvictions","maximumGroundCoverTileBuildMs"}){var f=F(typeof(NeonExactMapTerrain),n);metrics.Add(f,f.GetValue(null));}
        }
        public void Restore(){chunks.Clear();foreach(var e in entries)chunks.Add(e.Key,e.Value);var q=(Queue<Vector2Int>)F(typeof(NeonExactMapTerrain),"groundCoverOrder").GetValue(null);q.Clear();foreach(var v in order)q.Enqueue(v);foreach(var m in metrics)m.Key.SetValue(null,m.Value);}
        public bool Same(){var q=(Queue<Vector2Int>)F(typeof(NeonExactMapTerrain),"groundCoverOrder").GetValue(null);return chunks.Count==entries.Length&&entries.All(e=>chunks.Contains(e.Key)&&ReferenceEquals(chunks[e.Key],e.Value))&&q.SequenceEqual(order)&&metrics.All(m=>Equals(m.Key.GetValue(null),m.Value));}
    }
    static CoverCacheState CaptureCoverCache()=>new CoverCacheState();
    static void ClearCoverCache()=>typeof(NeonExactMapTerrain).GetMethod("ResetGroundCoverCache",Hidden).Invoke(null,null);
    static void EvictCoverTilesKeepingCounters()
    {
        var values=new Dictionary<FieldInfo,object>();foreach(string name in new[]{"groundCoverQueries","groundCoverHits","groundCoverMisses","groundCoverEvictions","maximumGroundCoverTileBuildMs"}){var f=F(typeof(NeonExactMapTerrain),name);values.Add(f,f.GetValue(null));}
        ClearCoverCache();foreach(var pair in values)pair.Key.SetValue(null,pair.Value);
    }
    sealed class NativeFace{public Vector2 a,b,c;public int cover;public bool waterbed;}
    static double Cross2(Vector2 a,Vector2 b,Vector2 p)=>((double)b.x-a.x)*((double)p.y-a.y)-((double)b.y-a.y)*((double)p.x-a.x);
    static bool FaceContains(NativeFace f,Vector2 p)=>Cross2(f.a,f.b,p)<=0&&Cross2(f.b,f.c,p)<=0&&Cross2(f.c,f.a,p)<=0;
    static Dictionary<Vector2Int,List<NativeFace>> BuildNativeFaceIndex(Report r,List<Terrain> terrain)
    {
        var result=new Dictionary<Vector2Int,List<NativeFace>>();r.nativeDryFaces=r.nativeWaterbedFaces=0;
        foreach(var item in terrain)
        {
            var collider=item.collider;var tag=collider.GetComponent<NeonMapGrassSurface>();var covers=(byte[])F(typeof(NeonMapGrassSurface),"covers").GetValue(tag);var mesh=collider.sharedMesh;var vertices=mesh.vertices;var indices=mesh.triangles;
            Need(covers.Length==indices.Length/3,"Actual native triangle/cover map count changed");
            for(int i=0;i<indices.Length;i+=3)
            {
                var a=collider.transform.TransformPoint(vertices[indices[i]]);var b=collider.transform.TransformPoint(vertices[indices[i+1]]);var c=collider.transform.TransformPoint(vertices[indices[i+2]]);
                var face=new NativeFace{a=new Vector2(a.x,a.z),b=new Vector2(b.x,b.z),c=new Vector2(c.x,c.z),cover=covers[i/3]};if(Cross2(face.a,face.b,face.c)>=0)continue;
                // Independent native semantic split: every bed vertex is below
                // production WaterLevel; dry ground is above it. Shore walls
                // have zero projected area and were excluded above. Never use
                // the queried numerical classifier to label the native oracle.
                bool belowA=a.y<NeonExactMapTerrain.WaterLevel,belowB=b.y<NeonExactMapTerrain.WaterLevel,belowC=c.y<NeonExactMapTerrain.WaterLevel;
                Need(belowA==belowB&&belowB==belowC,"Projected nonzero native triangle straddles dry/waterbed height domains; explicit source-kind metadata is required");
                face.waterbed=belowA;if(face.waterbed){Need(face.cover==0,"Submerged hardscape/source material cannot be relabelled as a waterbed");r.nativeWaterbedFaces++;}else r.nativeDryFaces++;
                int x0=Mathf.FloorToInt(Mathf.Min(a.x,b.x,c.x)/20),x1=Mathf.FloorToInt(Mathf.Max(a.x,b.x,c.x)/20),z0=Mathf.FloorToInt(Mathf.Min(a.z,b.z,c.z)/20),z1=Mathf.FloorToInt(Mathf.Max(a.z,b.z,c.z)/20);
                for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++){var key=new Vector2Int(x,z);if(!result.TryGetValue(key,out var list))result.Add(key,list=new List<NativeFace>());list.Add(face);}
            }
        }return result;
    }
    static float Next(float f,int direction)
    {if(f==0)return direction>0?BitConverter.Int32BitsToSingle(1):-BitConverter.Int32BitsToSingle(1);int bits=BitConverter.SingleToInt32Bits(f);return BitConverter.Int32BitsToSingle(bits+((f>0)==(direction>0)?1:-1));}
    static void ProveCover(Report r,Vector2 p,string purpose,List<Terrain> terrain,Dictionary<Vector2Int,List<NativeFace>> index,bool? expectedGreen,Transform owner,HashSet<Vector2Int> builtSupport)
    {
        // A closed control on a 1000m boundary requires BOTH actual native
        // chunk owners. The runtime numeric classifier is independent of which
        // chunks happened to be loaded by the original four recipe cases.
        int cx=Mathf.FloorToInt((p.x+5000)/1000),cz=Mathf.FloorToInt((p.y+5000)/1000);
        int firstX=p.x==-5000+cx*1000?cx-1:cx,firstZ=p.y==-5000+cz*1000?cz-1:cz,oldCount=terrain.Count;
        for(int z=firstZ;z<=cz;z++)for(int x=firstX;x<=cx;x++)
        {
            var key=new Vector2Int(x,z);var centre=new Vector2(-4500+x*1000,-4500+z*1000);
            if(!builtSupport.Contains(key)&&NeonMapGrassSurface.InPhysicalDomain(centre)){AddTerrainSupport(r,owner,key,builtSupport,terrain);r.oracleNeighborSupportChunks++;}
        }
        if(terrain.Count!=oldCount){Physics.SyncTransforms();var complete=BuildNativeFaceIndex(r,terrain);index.Clear();foreach(var pair in complete)index.Add(pair.Key,pair.Value);}
        var row=new CoverProof{point=p,purpose=purpose,pointCover=(int)NeonExactMapTerrain.CoverAt(p.x,p.y)};row.numericalGreen=NeonExactMapTerrain.NativeGroundIsGreen(p,out row.numericMask);
        if(index.TryGetValue(new Vector2Int(Mathf.FloorToInt(p.x/20),Mathf.FloorToInt(p.y/20)),out var faces))foreach(var f in faces)if(FaceContains(f,p)){if(f.waterbed)row.nativeWaterbedMask|=1<<f.cover;else row.nativeTriangleMask|=1<<f.cover;}
        // Native waterbeds and vertical shores are material0. Original water-point
        // exclusion remains independent and may not be relabelled green by a bed tag.
        bool water=row.pointCover==(int)NeonExactMapTerrain.Cover.Water;
        row.numericKindsProvedByNative=water?row.numericMask==(1<<(int)NeonExactMapTerrain.Cover.Water)&&!row.numericalGreen:
            row.numericMask==0?row.nativeTriangleMask==0:(row.numericMask&~row.nativeTriangleMask)==0&&(row.numericMask&~7)==(row.nativeTriangleMask&~7);
        row.conservativeHardSeamProved=!row.numericalGreen||(row.nativeTriangleMask&~7)==0;
        var ray=new Ray(new Vector3(p.x,512,p.y),Vector3.down);float distance=float.PositiveInfinity;
        foreach(var item in terrain)if(item.collider.Raycast(ray,out var hit,1024)&&hit.distance<distance){distance=hit.distance;row.actualNearestHit=true;NeonMapGrassSurface.IsGroundHit(hit,out byte cover);row.nearestCover=cover;row.colliderId=EntityId.ToULong(item.collider.GetEntityId());row.triangle=hit.triangleIndex;}
        bool matchedExpectation=!expectedGreen.HasValue||row.numericalGreen==expectedGreen.Value;
        bool nativePermission=!expectedGreen.HasValue||!expectedGreen.Value||row.actualNearestHit&&(row.nearestCover==0||row.nearestCover==1||row.nearestCover==2);
        row.passed=row.numericKindsProvedByNative&&row.conservativeHardSeamProved&&matchedExpectation&&nativePermission;
        if(!row.passed){row.failure="Native emitted-triangle numeric-mask/permission mismatch at "+p+" numeric="+row.numericMask+" actual="+row.nativeTriangleMask+" nearest="+row.nearestCover;r.classifierFailures.Add(row.failure);}r.coverProofs.Add(row);
    }
    sealed class MeshRead
    {
        public Vector3[] vertices;public int[] triangles;
        public MeshRead(Mesh mesh){vertices=mesh.vertices;triangles=mesh.triangles;}
    }
    static string OwnedPath(Transform node,Transform owner)
    {string path=node.name;for(var p=node.parent;p!=null&&p!=owner;p=p.parent)path=p.name+"/"+path;return path;}
    static ColliderHit DescribeHit(MeshCollider collider,RaycastHit hit,Vector3 root,Transform owner,HashSet<MeshCollider> eligible,Dictionary<Mesh,MeshRead> meshes)
    {
        var mesh=collider.sharedMesh;var row=new ColliderHit{name=collider.name,path=OwnedPath(collider.transform,owner),colliderId=EntityId.ToULong(collider.GetEntityId()),
            meshName=mesh!=null?mesh.name:"",meshId=mesh!=null?EntityId.ToULong(mesh.GetEntityId()):0,triangle=hit.triangleIndex,distance=hit.distance,point=hit.point,normal=hit.normal,barycentric=hit.barycentricCoordinate,
            verticalError=Mathf.Abs(hit.point.y-root.y),bounds=collider.bounds,meshBounds=mesh!=null?mesh.bounds:default,localToWorld=collider.transform.localToWorldMatrix,cookingOptions=(int)collider.cookingOptions,
            eligibleOriginalTerrainCollider=eligible.Contains(collider),colliderEnabled=collider.enabled,colliderActive=collider.gameObject.activeInHierarchy};
        row.isGroundHitResult=NeonMapGrassSurface.IsGroundHit(hit,out byte officialCover);row.rawRegisteredCover=officialCover;
        var tag=collider.GetComponent<NeonMapGrassSurface>();row.tagExists=tag!=null;
        if(tag!=null)
        {
            var taggedSource=(MeshCollider)F(typeof(NeonMapGrassSurface),"source").GetValue(tag);var taggedMesh=(Mesh)F(typeof(NeonMapGrassSurface),"mesh").GetValue(tag);
            var covers=(byte[])F(typeof(NeonMapGrassSurface),"covers").GetValue(tag);var taggedRoot=(Transform)F(typeof(NeonMapGrassSurface),"root").GetValue(tag);
            var keys=(IList)F(typeof(NeonMapGrassSurface),"keys").GetValue(tag);var owners=(IDictionary)F(typeof(NeonMapGrassSurface),"owners").GetValue(null);var groups=(IDictionary)F(typeof(NeonMapGrassSurface),"groups").GetValue(null);
            row.tagSourceMatches=taggedSource==collider;row.tagMeshMatches=taggedMesh==mesh;row.coversLength=covers!=null?covers.Length:0;
            row.coverIndexValid=covers!=null&&hit.triangleIndex>=0&&hit.triangleIndex<covers.Length;if(row.coverIndexValid)row.rawRegisteredCover=covers[hit.triangleIndex];
            row.registeredKeys=keys!=null?keys.Count:0;row.tagActive=tag.isActiveAndEnabled;row.tagRootActive=taggedRoot!=null&&taggedRoot.gameObject.activeInHierarchy;row.tagRootId=taggedRoot!=null?EntityId.ToULong(taggedRoot.GetEntityId()):0;
            row.ownerReady=NeonMapGrassSurface.OwnerReady(taggedRoot);row.tagInEveryRegisteredBucket=row.registeredKeys>0;
            if(keys!=null)foreach(var key in keys){var bucket=owners.Contains(key)?owners[key] as IList:null;if(bucket==null||!bucket.Contains(tag))row.tagInEveryRegisteredBucket=false;}
            if(taggedRoot!=null&&groups.Contains(taggedRoot)){var group=groups[taggedRoot];row.groupExpected=(long)F(group.GetType(),"expected").GetValue(group);row.groupActual=(long)F(group.GetType(),"actual").GetValue(group);}
        }
        var problems=new List<string>();if(!row.tagExists)problems.Add("no-tag");else
        {if(!row.tagSourceMatches)problems.Add("source-ref-mismatch");if(!row.tagMeshMatches)problems.Add("mesh-ref-mismatch");if(!row.coverIndexValid)problems.Add("triangle-cover-index-invalid");if(!row.tagActive||!row.tagRootActive)problems.Add("inactive-tag-or-root");if(!row.tagInEveryRegisteredBucket)problems.Add("not-registered-in-owner-buckets");if(!row.ownerReady)problems.Add("owner-triangle-group-incomplete");}
        row.registrationProblem=string.Join("|",problems);
        if(mesh!=null&&mesh.isReadable)
        {
            if(!meshes.TryGetValue(mesh,out var data)){data=new MeshRead(mesh);meshes.Add(mesh,data);}row.sourceTriangleCount=data.triangles.Length/3;
            int index=hit.triangleIndex*3;if(index>=0&&index+2<data.triangles.Length)
            {
                row.triangleA=collider.transform.TransformPoint(data.vertices[data.triangles[index]]);row.triangleB=collider.transform.TransformPoint(data.vertices[data.triangles[index+1]]);row.triangleC=collider.transform.TransformPoint(data.vertices[data.triangles[index+2]]);
                row.reconstructedTrianglePoint=row.triangleA*hit.barycentricCoordinate.x+row.triangleB*hit.barycentricCoordinate.y+row.triangleC*hit.barycentricCoordinate.z;row.trianglePointHeightDelta=row.reconstructedTrianglePoint.y-hit.point.y;
            }
        }
        return row;
    }
    static void Ground(Report r,NeonForestLayout.Tree tree,List<Terrain> terrain,MeshCollider[] allOwned,Transform owner,Dictionary<Mesh,MeshRead> meshes)
    {
        var row=new GroundDiagnostic{index=r.groundDiagnostics.Count,root=tree.position,species=tree.species,testedOriginalColliders=terrain.Count,testedOwnedColliders=allOwned.Length};
        try
        {
            var p=new Vector2(tree.position.x,tree.position.z);row.physicalDomain=NeonMapGrassSurface.InPhysicalDomain(p);row.currentCanPlant=NeonMapVegetation.CanPlant(p,7);row.referenceCanPlant=NeonMapVegetationC1Reference.CanPlant(p,7);
            row.nativePointCover=(int)NeonExactMapTerrain.CoverAt(p.x,p.y);row.nativePointHeight=NeonExactMapTerrain.SurfaceHeight(p.x,p.y);row.domainFailure=!row.physicalDomain;row.reservationFailure=!row.currentCanPlant||!row.referenceCanPlant;
            var ray=new Ray(new Vector3(tree.position.x,512,tree.position.z),Vector3.down);RaycastHit best=default;MeshCollider nearest=null;float distance=float.PositiveInfinity;
            var eligible=new HashSet<MeshCollider>();foreach(var t in terrain)
            {
                eligible.Add(t.collider);
                // EXACT original Ground oracle: same collider set/order and strict nearest comparison.
                if(t.collider.Raycast(ray,out var hit,1024)&&hit.distance<distance){distance=hit.distance;best=hit;nearest=t.collider;}
            }
            row.nearestEligibleHit=nearest!=null;row.missingHitFailure=nearest==null;
            float anyDistance=float.PositiveInfinity;
            foreach(var collider in allOwned)if(collider!=null&&collider.Raycast(ray,out var hit,1024))
            {
                var detail=DescribeHit(collider,hit,tree.position,owner,eligible,meshes);row.actualOwnedHits.Add(detail);
                if(hit.distance<anyDistance){anyDistance=hit.distance;row.nearestAnyOwned=detail;row.nearestOwnedHit=true;}
            }
            if(nearest!=null)
            {
                row.nearestOriginal=DescribeHit(nearest,best,tree.position,owner,eligible,meshes);row.nearestRegisteredCover=row.nearestOriginal.rawRegisteredCover;
                // Pier returns false from IsGroundHit WITH a valid raw cover4; do not mislabel it as missing registration.
                row.registrationFailure=!row.nearestOriginal.tagExists||!row.nearestOriginal.tagSourceMatches||!row.nearestOriginal.tagMeshMatches||!row.nearestOriginal.coverIndexValid||!row.nearestOriginal.tagActive||!row.nearestOriginal.tagRootActive||!row.nearestOriginal.tagInEveryRegisteredBucket||!row.nearestOriginal.ownerReady;
                row.wrongCoverFailure=row.nearestRegisteredCover==(byte)NeonExactMapTerrain.Cover.Water||row.nearestRegisteredCover==(byte)NeonExactMapTerrain.Cover.Pier||row.nearestRegisteredCover==(byte)NeonExactMapTerrain.Cover.Urban;
                if(!row.nearestOriginal.isGroundHitResult&&!row.wrongCoverFailure)row.registrationFailure=true;
                row.verticalError=Mathf.Abs(best.point.y-tree.position.y);row.heightFailure=row.verticalError>.025f;r.maximumGroundError=Mathf.Max(r.maximumGroundError,row.verticalError);
                row.pointCoverAndHitCoverDiffer=row.nativePointCover!=row.nearestRegisteredCover;
            }
        }
        catch(Exception error){row.diagnosticExceptionFailure=true;row.exception=error.ToString();}
        var failures=new List<string>();if(row.domainFailure){failures.Add("outside-physical-domain");r.domainFailures++;}if(row.reservationFailure){failures.Add("source-reservation");r.reservationFailures++;}
        if(row.missingHitFailure){failures.Add("missing-eligible-hit");r.missingHitFailures++;}if(row.registrationFailure){failures.Add("registration-or-cover-map");r.registrationFailures++;}if(row.wrongCoverFailure){failures.Add("wrong-registered-cover");r.wrongCoverFailures++;}if(row.heightFailure){failures.Add("height");r.heightFailures++;}if(row.diagnosticExceptionFailure){failures.Add("diagnostic-exception");r.diagnosticExceptionFailures++;}
        row.failureKinds=string.Join("|",failures);row.passed=failures.Count==0;r.groundDiagnostics.Add(row);
        if(row.passed){var h=row.nearestOriginal;r.ground.Add(new GroundProof{root=tree.position,hit=h.point,verticalError=row.verticalError,species=tree.species,triangle=h.triangle,terrainColliderId=h.colliderId,actualNativeTerrainTriangle=true});}
        else r.groundFailures++;
    }
    static void CacheCopy(Report r,Vector2Int key,NeonForestChunk.Cell[] expected)
    {
        NeonForestChunk.Cell[] copy=null;Drain(NeonMapVegetation.ReadCellsForEditorAudit(key.x,key.y,value=>copy=value));Need(copy!=null&&copy.Length==16,"Actual cache-copy path failed");
        var cached=(NeonForestChunk.Cell[])((IDictionary)F(typeof(NeonMapVegetation),"cache").GetValue(null))[key];
        for(int i=0;i<16;i++){Need(CellHash(copy[i])==CellHash(expected[i])&&!ReferenceEquals(copy[i],cached[i])&&!ReferenceEquals(copy[i].trees,cached[i].trees),"Editor audit returned mutable original cache arrays");r.cacheCopiesChecked++;}
    }
    static void Stems(Report r,Transform parent,Vector2Int key,NeonForestChunk.Cell[] reference,NeonForestBank bank)
    {
        Drain(NeonMapVegetation.BuildChunk(parent,key.x,key.y));var forest=parent.GetComponentsInChildren<NeonForestChunk>(true).Single();Need(forest.bank==bank&&forest.cells.Length==16,"Actual BuildChunk did not retain real source bank/cells");
        for(int i=0;i<16;i++)
        {
            Need(CellHash(forest.cells[i])==CellHash(reference[i]),"Actual built forest differs from corrected same-input C1 reference cell");var child=forest.transform.Find("Map native solid stems "+i);
            if(reference[i].trees.Length==0){Need(child==null,"Actual empty cell created a stem collider");continue;}
            Need(child!=null,"Actual production stem attachment missing");var collider=child.GetComponent<MeshCollider>();var generated=child.GetComponent<OpenWorldGeneratedMesh>();Need(collider!=null&&collider.enabled&&!collider.convex&&collider.sharedMesh!=null&&generated!=null&&generated.mesh==collider.sharedMesh,"Actual synchronous production stem collider/source ownership differs");Mesh old=null;
            try{old=NeonForestCollisionMesh.Build(reference[i].trees,bank);string a=MeshHash(old,Matrix4x4.identity),b=MeshHash(collider.sharedMesh,child.localToWorldMatrix);Need(a==b,"Actual attached stem topology/positions differ from corrected C1 reference trees");r.stems.Add(new StemProof{cell=i,trees=reference[i].trees.Length,vertices=old.vertexCount,triangles=(int)old.GetIndexCount(0)/3,colliderId=EntityId.ToULong(collider.GetEntityId()),correctedReferenceMeshHash=a,actualMeshHash=b,actualProductionBuildChunk=true,exact=true});r.actualStemColliderCells++;}
            finally{if(old!=null)UObject.DestroyImmediate(old);}
        }
        Need(r.actualStemColliderCells>0,"Actual production stem proof is vacuous");
    }
    static string Output()
    {
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-vegetation-cell-proof-output");Need(at>=0&&at+1<args.Length&&Path.IsPathRooted(args[at+1]),"Fresh absolute native report required");string p=Path.GetFullPath(args[at+1]);string allowed=Path.Combine(Directory.GetParent(Application.dataPath).FullName,"Projektmaterial")+Path.DirectorySeparatorChar;Need(p.StartsWith(allowed,StringComparison.OrdinalIgnoreCase)&&!File.Exists(p),"Fresh project report required");for(var d=new DirectoryInfo(Path.GetDirectoryName(p));d!=null;d=d.Parent)if(d.Exists)Need((d.Attributes&FileAttributes.ReparsePoint)==0,"Reparse output rejected");return p;
    }
    static bool SameScenes(SceneSetup[] a,SceneSetup[] b)=>a!=null&&b!=null&&a.Length==b.Length&&!a.Where((v,i)=>v.path!=b[i].path||v.isActive!=b[i].isActive||v.isLoaded!=b[i].isLoaded).Any();
    public static void Run(){try{Validate();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static void RunFromSavedScene()
    {
        try{NeonMapEditorProjectGuard.Require();Need(Application.isBatchMode&&!Application.isPlaying,"Cold clean Editor batch required");for(int i=0;i<SceneManager.sceneCount;i++)Need(!SceneManager.GetSceneAt(i).isDirty,"Dirty scene prevents bootstrap");EditorSceneManager.OpenScene(World,OpenSceneMode.Single);Run();}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void Validate()
    {
        var r=new Report{utc=DateTime.UtcNow.ToString("o"),output=Output(),referenceMode=Mode()};SceneSetup[] scenes=null;bool changed=false,blank=false,force=NeonExactRoadWorld.AuditForce;GameObject owner=null;NumericalState current=null,reference=null;CoverCacheState priorCache=null;var terrain=new List<Terrain>();
        try
        {
            NeonMapEditorProjectGuard.Require();Need(!Application.isPlaying,"Editor native-cell fixture only");Need(F(typeof(NeonForestRenderer),"active").GetValue(null)==null&&((IList)F(typeof(NeonForestRenderer),"chunks").GetValue(null)).Count==0,"Existing live forest must not be disturbed");Need(!NeonMapWorldQaIsolation.Requested&&!NeonMapWorldQaIsolation.Active,"No isolation diagnostic may supply native terrain/query proof");
            Need(((IDictionary)F(typeof(NeonMapGrassSurface),"owners").GetValue(null)).Count==0&&((IDictionary)F(typeof(NeonMapGrassSurface),"groups").GetValue(null)).Count==0,"Existing registered terrain must not be disturbed");
            scenes=EditorSceneManager.GetSceneManagerSetup();Need(scenes.Length>0,"Restorable saved initial scene required");for(int i=0;i<SceneManager.sceneCount;i++)Need(!SceneManager.GetSceneAt(i).isDirty,"Dirty source scene");foreach(var s in scenes)if(string.IsNullOrEmpty(s.path)){Need(scenes.Length==1&&s.isLoaded&&s.isActive&&SceneManager.GetActiveScene().rootCount==0,"Only clean empty untitled may restore");blank=true;}else PinFile(r,s.path);
            r.runtimeSha256=HashFile(Runtime);r.referenceSha256=HashFile(Reference);r.originalSha256=HashFile(Original);Need(r.runtimeSha256==ExpectedRuntime&&r.referenceSha256==ExpectedReference&&r.originalSha256==ExpectedOriginal,"Exact current incremental source and immutable C1 original/reference required");
            Need(File.ReadAllText(Reference).Replace("public static class NeonMapVegetationC1Reference","public static class NeonMapVegetation")==File.ReadAllText(Original),"Reference contains changes beyond class identifier");
            foreach(string p in new[]{Runtime,Reference,Original,"Assets/Editor/CityCompletion20261115/NeonVegetationCellSlicesValidation.cs","Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs","Assets/Scripts/OpenWorld/NeonForestCollisionMesh.cs","Assets/Scripts/OpenWorld/NeonMapUrbanLayout.Buildings.cs","Assets/Scripts/OpenWorld/NeonMapGrassSurface.cs","Assets/Resources/NeonMap/MasterPlan.txt"})PinFile(r,p);
            PinFile(r,PriorFailure);Need(HashFile(PriorFailure)==ExpectedPriorFailure,"Historical failed report changed");
            var prior=JsonUtility.FromJson<Report>(File.ReadAllText(PriorFailure));Need(!prior.completed&&!prior.passed&&prior.exactCells==64&&prior.trees==8516&&prior.unsupportedRoots.Count==25&&prior.ground.Count==0&&prior.stems.Count==0,"Expected actual Native02 failure corpus required");
            Need(prior.unsupportedRoots.Select(v=>RootKey(v.root,v.species)).Distinct().Count()==25,"Historical roots are not unique");r.priorFailedReportSha256=ExpectedPriorFailure;r.historicalFailurePreserved=true;
            PinFile(r,PriorGroundFailure);Need(HashFile(PriorGroundFailure)==ExpectedPriorGroundFailure,"Actual prior Ground03 failure changed");
            var priorGround=JsonUtility.FromJson<Report>(File.ReadAllText(PriorGroundFailure));Need(!priorGround.completed&&!priorGround.passed&&priorGround.trees==8491&&priorGround.removedOriginalRoots.Count==25&&priorGround.exactCells==64&&priorGround.queryComparisons==16384&&priorGround.cacheCopiesChecked==64&&priorGround.cancelAtRealYieldCases==1&&priorGround.ground.Count==275&&priorGround.stems.Count==0,"Expected actual Ground03 failure provenance absent");
            r.priorGroundFailureSha256=ExpectedPriorGroundFailure;r.priorGroundFailurePreserved=true;
            PinFile(r,Ground04);PinFile(r,GroundCorpus);Need(HashFile(Ground04)==ExpectedGround04&&HashFile(GroundCorpus)==ExpectedGroundCorpus,"Actual Ground04/191 provenance changed");
            Need(HashFile("Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs")==ExpectedTerrain,"Exact shared native cover source required");
            var corpus=JsonUtility.FromJson<Ground04Corpus>(File.ReadAllText(GroundCorpus));Need(corpus.sourceSha256==ExpectedGround04&&corpus.actualRoots==8491&&corpus.actualGood==8300&&corpus.actualWrongCover==191&&corpus.badRoots.Count==191,"Actual191 cover corpus incomplete");r.cover191ProvenancePreserved=true;
            const string priorClassifier="Projektmaterial/Strassenausbau/WorldReference20261115/NativeGroundCover05/Actual-Cells.json";PinFile(r,priorClassifier);Need(HashFile(priorClassifier)=="8480a04730aa7367d51723a99150a1119b34714c9d5b23c402c4e3b60a8b21de","Native05 failed classifier proof changed");r.previousClassifierProofSha256=HashFile(priorClassifier);
            priorCache=CaptureCoverCache();ClearCoverCache();
            current=new NumericalState(typeof(NeonMapVegetation));reference=new NumericalState(typeof(NeonMapVegetationC1Reference));current.ClearForFreshNativeQueries();reference.ClearForFreshNativeQueries();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);changed=true;NeonExactRoadWorld.AuditForce=true;NeonMapUrbanLayout.Prepare();Need(NeonMapRebuildMode.Enabled,"Actual native map required");
            PinAsset(r,Resources.Load<NeonMapBuildingVariantsBank>(NeonMapBuildingVariantsBank.ResourcePath));
            var activeExternal=NeonMapExternalBuildingBank.Load();PinAsset(r,activeExternal);r.activeExternalBankPath=AssetDatabase.GetAssetPath(activeExternal);r.activeExternalBankSha256=HashFile(r.activeExternalBankPath);
            if(NeonReferenceWorldRevision.Enabled)PinAsset(r,Resources.Load<TextAsset>("NeonReferenceWorld/Definition"));
            PinAsset(r,Resources.Load<TextAsset>("NeonMap/UrbanLayout"));PinAsset(r,Resources.Load<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.ResourcePath));var bank=Resources.Load<NeonForestBank>("NeonForest/Bank");PinAsset(r,bank);
            var variants=Resources.Load<NeonMapBuildingVariantsBank>(NeonMapBuildingVariantsBank.ResourcePath);Need(variants!=null,"Current variant input absent");r.variantBankSha256=HashFile(VariantResourceFile);r.variantGeometrySha256=variants.GeometrySha256;r.physicalEnvelopeSchema=variants.PhysicalEnvelopeSchema;r.urbanInputSha256=HashFile("Assets/Resources/NeonMap/UrbanLayout.json");
            if(r.referenceMode=="historical-c1-bank")Need(r.variantBankSha256=="9b72a084b4f87399e54624ac66ead6abe758440c8cee7139c4b19369d3ff3766"&&r.variantGeometrySha256=="d25506324edb5c0d784d001263e964dff1ff09f5a7b5c0d58ef08078285b941e"&&r.physicalEnvelopeSchema==0&&r.urbanInputSha256=="21f47db5cd6ffc324680f364ed4b2082f2f5c771b8907b3c42aa2741ab999aa5","Historical mode requires exact same C1 Resourcebank/geometry/inputs; use explicit current-inputs after C2 changes");
            owner=new GameObject("Owned actual vegetation cell-slice control");var builtSupport=new HashSet<Vector2Int>();foreach(var key in Chunks)AddTerrainSupport(r,owner.transform,key,builtSupport,terrain);
            Physics.SyncTransforms();Need(terrain.Count>0,"Real native terrain missing");
            Cancel(r,Chunks[0]);QueryComparisons(r);var oldCells=new Dictionary<Vector2Int,NeonForestChunk.Cell[]>();var removed=new HashSet<string>();var coverRejected=new List<NeonForestLayout.Tree>();var species=new HashSet<int>();var genuineTrees=new List<NeonForestLayout.Tree>();
            foreach(var key in Chunks)
            {
                NeonForestChunk.Cell[] old=null,now=null;r.referenceYields+=Drain(NeonMapVegetationC1Reference.ReadCellsForEditorAudit(key.x,key.y,value=>old=value));r.currentYields+=Drain(NeonMapVegetation.ReadCellsForEditorAudit(key.x,key.y,value=>now=value));Need(old!=null&&now!=null&&old.Length==16&&now.Length==16,"Actual complete chunk cells unavailable");var corrected=CorrectedReference(r,prior,corpus,key,old,removed,coverRejected);oldCells.Add(key,corrected);
                for(int i=0;i<16;i++){string a=CellHash(old[i]),clean=CellHash(corrected[i]),b=CellHash(now[i]);Need(clean==b,"Corrected same-input C1/current native ordered recipe bits differ at "+key+" cell"+i);r.cells.Add(new CellProof{chunkX=key.x,chunkZ=key.y,cell=i,trees=now[i].trees.Length,originalTrees=old[i].trees.Length,removedOriginalRoots=old[i].trees.Length-corrected[i].trees.Length,oldHash=a,correctedReferenceHash=clean,currentHash=b,rawHistoricalHashMatches=prior.cells.Single(p=>p.chunkX==key.x&&p.chunkZ==key.y&&p.cell==i).oldHash==a,exactPoseSpeciesMatrixAndOrder=true});r.exactCells++;foreach(var t in now[i].trees){genuineTrees.Add(t);species.Add(t.species);r.trees++;}}
                CacheCopy(r,key,corrected);
            }
            Need(r.originalTrees-r.removedOriginalRoots.Count-r.coverRemovedRoots.Count==r.correctedReferenceTrees&&r.correctedReferenceTrees==r.trees,"Exact stable domain correction accounting failed");
            if(r.referenceMode=="historical-c1-bank")Need(r.originalTrees==8516&&r.trees+r.coverRemovedRoots.Count==8491&&r.removedOriginalRoots.Count==25&&r.historical25Matches==25&&r.rawHistoricalMatchingCells==64&&removed.SetEquals(prior.unsupportedRoots.Select(v=>RootKey(v.root,v.species))),"Historical exact25 domain correction corpus incomplete");
            if(r.referenceMode=="historical-c1-bank")Need(r.historical191Matches==191&&r.coverRemovedRoots.Count==191+r.additionalCoverRejectedRoots,"All actual191 cover-bad roots must be excluded; extra seams are separate");
            foreach(var tree in genuineTrees)
            {
                var p=new Vector2(tree.position.x,tree.position.z);var key=NeonMapGrassSurface.RawCell(p);
                if(!NeonMapGrassSurface.InPhysicalDomain(p)){r.unsupportedRoots.Add(new UnsupportedRoot{root=tree.position,species=tree.species,rawX=key.x,rawZ=key.y,reason="CURRENT runtime emitted an out-of-domain root after its required guard; do not filter or synthesize support"});continue;}
                AddTerrainSupport(r,owner.transform,key,builtSupport,terrain);
            }
            // Build the exact historical terrain-support corpus as well, so
            // removed roots cannot silently remove the physical oracle.
            if(r.referenceMode=="historical-c1-bank")foreach(var support in corpus.supportChunks)AddTerrainSupport(r,owner.transform,new Vector2Int(support.x,support.z),builtSupport,terrain);
            foreach(var rejected in coverRejected)AddTerrainSupport(r,owner.transform,NeonMapGrassSurface.RawCell(new Vector2(rejected.position.x,rejected.position.z)),builtSupport,terrain);
            Physics.SyncTransforms();
            if(r.referenceMode=="historical-c1-bank")
            {
                var before=corpus.terrain.Select(v=>v.before).OrderBy(v=>v,StringComparer.Ordinal).ToArray();var now=terrain.Select(v=>v.proof.before).OrderBy(v=>v,StringComparer.Ordinal).ToArray();
                Need(before.SequenceEqual(now),"Actual terrain collider vertex/index/world-transform multiset changed from native04");r.terrainMatchesActual04=true;
            }
            // Genuine circuit-extension terrain controls are additions, never a
            // replacement for the already matched historical9-chunk multiset.
            foreach(var extension in new[]{new Vector2Int(9,0),new Vector2Int(11,3)})AddTerrainSupport(r,owner.transform,extension,builtSupport,terrain);
            Physics.SyncTransforms();var nativeFaces=BuildNativeFaceIndex(r,terrain);
            foreach(var t in genuineTrees)ProveCover(r,new Vector2(t.position.x,t.position.z),"accepted-current-root",terrain,nativeFaces,true,owner.transform,builtSupport);
            foreach(var t in coverRejected)
            {
                ProveCover(r,new Vector2(t.position.x,t.position.z),"cover-rejected-original-root",terrain,nativeFaces,false,owner.transform,builtSupport);
                var historical=corpus.badRoots.FirstOrDefault(v=>RootKey(v.root,v.species)==RootKey(t.position,t.species));
                if(historical!=null&&r.referenceMode=="historical-c1-bank")
                {
                    var proof=r.coverProofs[r.coverProofs.Count-1];if(!proof.actualNearestHit||proof.nearestCover!=historical.registeredCover){proof.passed=false;proof.failure="Historical191 native nearest registered cover changed at "+proof.point;r.classifierFailures.Add(proof.failure);}
                }
            }
            var edgePoints=new HashSet<string>();
            foreach(var bad in corpus.badRoots)foreach(var p in new[]{bad.triangleA,bad.triangleB,bad.triangleC,(bad.triangleA+bad.triangleB)*.5f,(bad.triangleB+bad.triangleC)*.5f,(bad.triangleC+bad.triangleA)*.5f})
            foreach(var q in new[]{new Vector2(p.x,p.z),new Vector2(Next(p.x,-1),p.z),new Vector2(Next(p.x,1),p.z),new Vector2(p.x,Next(p.z,-1)),new Vector2(p.x,Next(p.z,1))})
                if(NeonMapGrassSurface.InPhysicalDomain(q)&&edgePoints.Add(RootKey(new Vector3(q.x,0,q.y),0)))ProveCover(r,q,"historical-native-triangle-edge-and-nextfloat",terrain,nativeFaces,null,owner.transform,builtSupport);
            foreach(var face in nativeFaces.Values.SelectMany(v=>v).Distinct().Where(f=>f.a.x/20!=Mathf.Floor(f.a.x/20)||f.a.y/20!=Mathf.Floor(f.a.y/20)||f.b.x/20!=Mathf.Floor(f.b.x/20)||f.b.y/20!=Mathf.Floor(f.b.y/20)).Take(192).ToArray())
            foreach(var p in new[]{face.a,face.b,face.c,(face.a+face.b)*.5f})foreach(var q in new[]{p,new Vector2(Next(p.x,-1),p.y),new Vector2(Next(p.x,1),p.y),new Vector2(p.x,Next(p.y,-1)),new Vector2(p.x,Next(p.y,1))})
                if(NeonMapGrassSurface.InPhysicalDomain(q)&&edgePoints.Add(RootKey(new Vector3(q.x,0,q.y),0)))ProveCover(r,q,"actual-clipped-shoreline-or-sector-vertex-and-nextfloat",terrain,nativeFaces,null,owner.transform,builtSupport);
            foreach(var chunk in Chunks)foreach(var p in new[]{new Vector2(-5000+chunk.x*1000+120,-5000+chunk.y*1000+120),new Vector2(-5000+chunk.x*1000+130,-5000+chunk.y*1000+130),new Vector2(-5000+chunk.x*1000+128,-5000+chunk.y*1000+128)})
            foreach(var q in new[]{p,new Vector2(Next(p.x,-1),p.y),new Vector2(Next(p.x,1),p.y),new Vector2(p.x,Next(p.y,-1)),new Vector2(p.x,Next(p.y,1))})ProveCover(r,q,"actual20m-grid-diagonal-and128m-sector-control",terrain,nativeFaces,null,owner.transform,builtSupport);
            foreach(var p in new[]{new Vector2(4500,-4500),new Vector2(6500,-1500)}){Need(NeonMapGrassSurface.InPhysicalDomain(p),"Original Ring/Suzuka domain extension lost");ProveCover(r,p,"original-ring-suzuka-native-domain",terrain,nativeFaces,null,owner.transform,builtSupport);}
            foreach(var p in new[]{new Vector2(0,3000),new Vector2(8000,-1500),new Vector2(-2001,0),new Vector2(4500,-5001)}){Need(!NeonMapGrassSurface.InPhysicalDomain(p)&&NeonExactMapTerrain.NativeGroundCoverMask(p)==0,"Outside physical frame received native ground permission");r.physicalDomainEdgeControls++;}
            Need(r.coverProofs.Count>=r.trees+coverRejected.Count,"Actual classifier corpus incomplete");r.nativeClassifierProved=r.classifierFailures.Count==0;
            // Deterministic cache clear/replay and bounded eviction may never alter numerical masks.
            var repeat=r.coverProofs.Take(64).ToArray();var masks=repeat.Select(v=>NeonExactMapTerrain.NativeGroundCoverMask(v.point)).ToArray();EvictCoverTilesKeepingCounters();
            for(int i=0;i<repeat.Length;i++)Need(NeonExactMapTerrain.NativeGroundCoverMask(repeat[i].point)==masks[i],"Classifier cache clear/replay changed a mask");
            long evictionsBefore=NeonExactMapTerrain.GroundCoverCacheEvictions;
            for(int z=1;z<=7&&r.cacheEvictionChunkControls<17;z++)for(int x=3;x<=9&&r.cacheEvictionChunkControls<17;x++)
            {
                bool cached=false;for(int tile=0;tile<50&&!cached;tile++)
                {var p=new Vector2(-5000+x*1000+tile*20+7,-5000+z*1000+17);if(NeonMapGrassSurface.InPhysicalDomain(p)&&NeonExactMapTerrain.CoverAt(p.x,p.y)!=NeonExactMapTerrain.Cover.Water){NeonExactMapTerrain.NativeGroundCoverMask(p);cached=true;}}
                if(cached)r.cacheEvictionChunkControls++;
            }
            Need(r.cacheEvictionChunkControls==17&&NeonExactMapTerrain.GroundCoverCacheEvictions>evictionsBefore,"Actual pure-query cache eviction controls incomplete");
            for(int i=0;i<repeat.Length;i++)Need(NeonExactMapTerrain.NativeGroundCoverMask(repeat[i].point)==masks[i],"Bounded FIFO eviction altered a mask");
            r.cacheClassifierStable=true;Need(NeonExactMapTerrain.GroundCoverCachedChunks<=16&&NeonExactMapTerrain.GroundCoverCachedTiles<=40000,"Numerical cover cache exceeded explicit bounds");
            // Diagnostics add no colliders/roots and never substitute a hit. The original eligible terrain set remains the acceptance oracle.
            var allOwned=owner.GetComponentsInChildren<MeshCollider>(true);var meshReads=new Dictionary<Mesh,MeshRead>();
            foreach(var tree in genuineTrees)Ground(r,tree,terrain,allOwned,owner.transform,meshReads);
            r.groundScanCompleted=r.groundDiagnostics.Count==r.trees;r.groundPassed=r.groundScanCompleted&&r.groundFailures==0&&r.ground.Count==r.trees&&r.unsupportedRoots.Count==0;
            if(r.groundFailures>0)r.failures.Add("Actual Ground failures retained: "+r.groundFailures+" / "+r.trees+"; see EVERY groundDiagnostics row; no roots removed or acceptance waiver");
            Need(r.trees>0&&species.SetEquals(new[]{0,1,2}),"Actual native tree/species corpus incomplete");var stems=new GameObject("Actual production BuildChunk unchanged stem path");stems.transform.SetParent(owner.transform,false);Stems(r,stems.transform,Chunks[0],oldCells[Chunks[0]],bank);
            foreach(var t in terrain){t.proof.after=MeshHash(t.collider.sharedMesh,t.collider.transform.localToWorldMatrix);t.proof.unchanged=t.proof.before==t.proof.after;Need(t.proof.unchanged,"Actual native terrain changed");}
            r.observedMaximumCandidateSliceMs=NeonMapVegetation.MaximumCandidateSliceMilliseconds;r.observedMaximumCandidateQueryMs=NeonMapVegetation.MaximumCandidateQueryMilliseconds;r.observedMaximumStemBuildMs=NeonMapVegetation.MaximumStemBuildMilliseconds;r.observedMaximumStemAttachMs=NeonMapVegetation.MaximumStemAttachMilliseconds;r.observedCandidateSlices=NeonMapVegetation.CandidateSlices;
            Need(r.recipeChunks==4&&r.queryComparisons==16384&&r.exactCells==64&&r.cacheCopiesChecked==64&&r.cancelAtRealYieldCases==1&&r.currentYields>=64&&r.referenceYields>=64&&r.groundDiagnostics.Count==r.trees,"Native cell/query/cache/terrain diagnostic controls incomplete");r.nativeNonGroundChecksCompleted=true;
            r.coverQueries=NeonExactMapTerrain.GroundCoverQueries;r.coverCacheHits=NeonExactMapTerrain.GroundCoverCacheHits;r.coverCacheMisses=NeonExactMapTerrain.GroundCoverCacheMisses;r.coverCacheEvictions=NeonExactMapTerrain.GroundCoverCacheEvictions;r.coverCachedChunks=NeonExactMapTerrain.GroundCoverCachedChunks;r.coverCachedTiles=NeonExactMapTerrain.GroundCoverCachedTiles;r.maximumCoverTileBuildMs=NeonExactMapTerrain.MaximumGroundCoverTileBuildMilliseconds;
            if(!r.nativeClassifierProved)r.failures.Add("Numerical classifier/native actual triangle mismatches: "+r.classifierFailures.Count);
            r.completed=r.groundPassed&&r.nativeClassifierProved&&r.cacheClassifierStable;
        }
        catch(Exception e){r.error=(e is TargetInvocationException t&&t.InnerException!=null?t.InnerException:e).ToString();r.failures.Add(r.error);}
        finally
        {
            try
            {
                if(owner!=null){foreach(var t in owner.GetComponentsInChildren<NeonMapGrassSurface>(true))typeof(NeonMapGrassSurface).GetMethod("Unregister",Hidden).Invoke(t,null);var meshes=owner.GetComponentsInChildren<MeshFilter>(true).Select(v=>v.sharedMesh).Concat(owner.GetComponentsInChildren<MeshCollider>(true).Select(v=>v.sharedMesh)).Where(v=>v!=null&&!EditorUtility.IsPersistent(v)).Distinct().ToArray();UObject.DestroyImmediate(owner);foreach(var m in meshes)if(m!=null)UObject.DestroyImmediate(m);}current?.Restore();reference?.Restore();priorCache?.Restore();r.cleanupCompleted=true;
            }
            catch(Exception e){r.failures.Add("Owned cleanup: "+e);}
            finally{NeonExactRoadWorld.AuditForce=force;}
            try
            {
                if(changed){EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);if(!blank)EditorSceneManager.RestoreSceneManagerSetup(scenes);}r.sceneSetupRestored=SameScenes(scenes,EditorSceneManager.GetSceneManagerSetup());r.sourceScenesClean=true;for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)r.sourceScenesClean=false;
                r.stateRestored=current!=null&&reference!=null&&current.Same()&&reference.Same()&&priorCache!=null&&priorCache.Same()&&NeonExactRoadWorld.AuditForce==force&&F(typeof(NeonForestRenderer),"active").GetValue(null)==null&&((IList)F(typeof(NeonForestRenderer),"chunks").GetValue(null)).Count==0&&((IDictionary)F(typeof(NeonMapGrassSurface),"owners").GetValue(null)).Count==0&&((IDictionary)F(typeof(NeonMapGrassSurface),"groups").GetValue(null)).Count==0;
                foreach(var p in r.files){p.after=HashFile(p.path);p.unchanged=p.before==p.after;}r.sourceFilesUnchanged=r.files.Count>0&&r.files.All(p=>p.unchanged);
            }
            catch(Exception e){r.failures.Add("Restoration: "+e);}
            r.passed=r.completed&&r.cleanupCompleted&&r.sceneSetupRestored&&r.sourceScenesClean&&r.sourceFilesUnchanged&&r.stateRestored&&r.failures.Count==0;r.finishedUtc=DateTime.UtcNow.ToString("o");Directory.CreateDirectory(Path.GetDirectoryName(r.output));File.WriteAllText(r.output,JsonUtility.ToJson(r,true));
        }
        Need(r.passed,"Native vegetation-cell equality failed: "+r.output+" "+r.error);
    }
}
#endif
