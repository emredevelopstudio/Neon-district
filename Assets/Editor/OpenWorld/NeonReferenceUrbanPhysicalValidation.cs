#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Fresh direct-palette world guard. Source meshes are read natively once per
// immutable model, and every placed body's actual instantiated solid and pose
// are read separately. No 2595 inventory or former world approval is inherited.
public static class NeonReferenceUrbanPhysicalValidation
{
    const string Source="Assets/Editor/OpenWorld/NeonReferenceUrbanPhysicalValidation.cs";
    public const string DefaultReport="Projektmaterial/WorldReference20261115/UrbanPhysical/Actual-Physical.json";
    [Serializable] public sealed class ModelProof
    {
        public string id,sourceGeometrySha256,actualMeshSha256;
        public int renderParts,renderedTriangles,vertices,solidColliders,lodLevels;
        public bool allSourceLodVerticesInsideActualSolid;
    }
    [Serializable] public sealed class Failure{public string owner,kind,other;public Vector3 at;}
    [Serializable] public sealed class Report
    {
        public string utc,finishedUtc,mapSha256,buildingSha256,parcelSha256,sourceBankSha256,sourceManifestHash,guardSourceSha256,placementPoseSha256,terrainGeometrySha256,terrainProducerSha256,poiProducerSha256,error;
        public bool completed,passed,allCurrentSourcesMeasured,allActualBodyPairsClear,allCurrentParcelMasksClear,allProtectedPoiReservationsClear,allTerrainSupportsMeasured,sourceInputsUnchanged;
        public bool doorsOrInteriorsCertified=false,vehicleDrivePassed=false,fpsMeasured=false,productionApproval=false;
        public int plannedBuildings,bodies,colliders,models,rendererParts,terrainChunks,terrainSupportWitnesses,protectedReservations,controls;
        public long renderedTriangles,broadphaseBodyPairs,actualColliderPairs,actualPoiPrismPairs;
        public float maximumFootingGap,maximumNativeTerrainHeightError;
        public string scope="Actual vertices/indices of all registered source LODs (original three plus an optional separately reviewed fourth far LOD) and one native solid BoxCollider per direct modern source. Native vertices must lie inside that actual convex solid. Every placed source is instantiated at its production pose; every actual oriented solid is checked against other solids and protected POI/access prisms. Five real production terrain MeshCollider rays per body prove support at corners and centre within0.025m of production height. Source floor may sit at most0.035m above actual support. Public-road triangle clearance uses the separate complete urban mesh audit. No door, interior, vehicle, FPS or Windows acceptance.";
        public int nativePoseOracleVersion=1,nativePoseControls,nativePoseInstancesChecked,directEulerBitMismatches;
        public List<PoseWitness> nativePoseWitnesses=new List<PoseWitness>();
        public List<ModelProof> sourceModels=new List<ModelProof>();public List<Failure> failures=new List<Failure>();
    }
    // The production API accepts a Quaternion and stores a native Transform.
    // Comparing the requested Euler components directly with its readback is
    // not an independent oracle for that native conversion. No angular epsilon
    // is used here: the expected native pose takes the same native API path on
    // an unrelated empty reference object, with no source-prefab data.
    [Serializable] public sealed class PoseWitness
    {
        public string owner;public float yaw;public Vector3 actualPosition,expectedPosition,actualScale;
        public Quaternion requestedEuler,actualRotation,expectedNativeRotation;
        public int[] positionBits,requestedBits,actualBits,expectedNativeBits;
        public bool exactXZ,exactUnitScale,directRequestedBits,nativeReadbackBits,nativeOppositeSign,passed;
    }
    sealed class LocalModel{public NeonMapExternalBuildingBank.Entry entry;public Vector3 min,max;public ModelProof proof;}
    sealed class Body{public string id;public Vector3[] solid,edges,normals;public Bounds bounds;}
    sealed class Prism{public string id;public Vector3[] points,edges,normals;public Bounds bounds;}
    static Report report;
    static string Hash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static string Arg(string flag){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,flag);return i>=0&&i+1<a.Length?a[i+1]:null;}
    static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    static void Fail(string id,string kind,string other,Vector3 at){if(report.failures.Count<1000)report.failures.Add(new Failure{owner=id,kind=kind,other=other,at=at});}
    public static void Run(){var r=Export();if(Application.isBatchMode)EditorApplication.Exit(r.passed?0:1);else if(!r.passed)throw new InvalidOperationException(r.error??"Current reference physical guard failed");}
    public static Report Export() => Export(DefaultReport, NeonReferenceModernPaletteBake.ValidateForBuild);
    internal static void PreparePublishedReport()
    {
        if (!NeonReferenceWorldRevision.Enabled || PublishedReportIsCurrent()) return;
        var result = Export(DefaultReport, NeonReferenceModernPaletteBake.ValidatePublishedForBuild, false);
        Require(result.passed, result.error ?? "Native physical inspection of the published world failed. See " + DefaultReport);
    }
    static Report Export(string defaultOutput, Action validatePalette, bool allowOutputOverride = true)
    {
        string output=(allowOutputOverride?Arg("-neon-reference-physical-proof-output"):null)??defaultOutput;bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;Scene scene=default;GameObject holder=null;
        report=new Report{utc=DateTime.UtcNow.ToString("o"),guardSourceSha256=Hash(Source),mapSha256=Hash("Assets/Resources/NeonMap/MasterPlan.txt")};
        try
        {
            Require(!Application.isPlaying&&NeonReferenceWorldRevision.Enabled,"Offline current-reference world required");NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;
            validatePalette();var layout=NeonMapUrbanLayout.Shared;var palette=NeonMapExternalBuildingBank.Load();Require(palette!=null&&palette.Format==3,"Current measured direct palette required");
            report.buildingSha256=layout.BuildingSha256;report.parcelSha256=layout.GeometrySha256;report.sourceBankSha256=palette.BakeHash;report.sourceManifestHash=palette.SourceManifestHash;report.terrainGeometrySha256=NeonExactMapTerrain.SourceGeometryHash;report.terrainProducerSha256=Hash("Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs");report.poiProducerSha256=PoiProducer();report.controls=NeonMapBuildingPhysicalEnvelopeBake.Controls();Require(report.controls==6,"Native solid/triangle SAT controls incomplete");
            foreach(var b in layout.Buildings)if(b.Placed)report.plannedBuildings++;
            scene=EditorSceneManager.NewPreviewScene();holder=new GameObject("TEMP fresh reference all-body physical guard");SceneManager.MoveGameObjectToScene(holder,scene);
            report.nativePoseControls=PoseControls(holder.transform);Require(report.nativePoseControls==6,"Native independent pose oracle controls incomplete");
            var local=new Dictionary<string,LocalModel>(StringComparer.Ordinal);foreach(var e in palette.Entries){var measured=Measure(e,holder.transform);local.Add(e.Id,measured);report.sourceModels.Add(measured.proof);}report.models=local.Count;
            var bodies=new List<Body>();var terrain=new Dictionary<Vector2Int,Transform>();var protectedPrisms=Protected();report.protectedReservations=protectedPrisms.Count;
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
            {
                foreach(var b in layout.Buildings)if(b.Placed)
                {
                    Require(b.ExternalModel&&b.UniformScale==1&&local.TryGetValue(b.SourceAssetId,out _),"Current direct source identity/scale missing: "+b.Id);var model=local[b.SourceAssetId];Transform root=null;
                    try
                    {
                        root=NeonMapUrbanLayout.BuildSourceBuilding(holder.transform,b);Require(root!=null,"Actual production building missing");ValidateInstance(root,model.entry,b);var colliders=root.GetComponentsInChildren<Collider>(true);
                        Require(colliders.Length==1&&colliders[0] is BoxCollider&&colliders[0].enabled&&!colliders[0].isTrigger,"Exactly one actual current solid required: "+b.Id);var box=(BoxCollider)colliders[0];Require(box.transform==root,"Native direct source collider must be root-local");
                        Require(Vector3.Distance(box.center,model.entry.BoundsCenter)<.00001f&&Vector3.Distance(box.size,model.entry.Size)<.00001f,"Actual instantiated source solid changed");
                        var solid=Box(box);var edges=Edges(solid);var body=new Body{id=b.Id,solid=solid,edges=edges,normals=Normals(edges),bounds=BoundsOf(solid)};
                        var shape=NeonMapBuildingPhysicalEnvelope.For(b);if(!layout.ContainsFootprint(b.ParcelId,shape.Center,shape.Size,b.Yaw))Fail(b.Id,"actual source escaped current parcel",b.ParcelId,root.position);
                        foreach(var prism in protectedPrisms)if(body.bounds.Intersects(prism.bounds)){report.actualPoiPrismPairs++;if(Intersects(body.solid,body.edges,body.normals,prism.points,prism.edges,prism.normals))Fail(b.Id,"actual body blocks protected POI/access prism",prism.id,root.position);}
                        var witnesses=new List<Vector2>(shape.Corners()){shape.Center};
                        foreach(var point in witnesses)
                        {
                            float support;try{support=TerrainWitness(point,holder.transform,terrain);}catch(Exception e){Fail(b.Id,"actual native terrain support missing",e.Message,new Vector3(point.x,root.position.y,point.y));continue;}
                            float bottom=root.TransformPoint(new Vector3(model.entry.BoundsCenter.x,model.min.y,model.entry.BoundsCenter.z)).y;float gap=bottom-support;report.maximumFootingGap=Mathf.Max(report.maximumFootingGap,gap);
                            if(gap>.035f||gap<-.025f)Fail(b.Id,"actual source footing floats or is buried beyond source lift",gap.ToString("R",System.Globalization.CultureInfo.InvariantCulture),new Vector3(point.x,bottom,point.y));
                        }
                        writer.Write(b.Id);writer.Write(b.SourceAssetId);foreach(var p in solid){writer.Write(p.x);writer.Write(p.y);writer.Write(p.z);}writer.Write(model.proof.actualMeshSha256);
                        bodies.Add(body);report.bodies++;report.colliders++;report.rendererParts+=model.proof.renderParts;report.renderedTriangles+=model.proof.renderedTriangles;
                    }
                    finally{if(root!=null)UnityEngine.Object.DestroyImmediate(root.gameObject);}
                    if(report.bodies%100==0)Debug.Log("REFERENCE ACTUAL BODY "+report.bodies+" terrainRays="+report.terrainSupportWitnesses+" failures="+report.failures.Count);
                }
                writer.Flush();using(var sha=SHA256.Create())report.placementPoseSha256=BitConverter.ToString(sha.ComputeHash(stream.ToArray())).Replace("-","").ToLowerInvariant();
            }
            // Bounds only enumerate candidates. The rejection uses all complete
            // axes of the real transformed native solid, never renderer AABBs.
            bodies.Sort((a,b)=>a.bounds.min.x.CompareTo(b.bounds.min.x));for(int i=0;i<bodies.Count;i++)for(int j=i+1;j<bodies.Count&&bodies[j].bounds.min.x<=bodies[i].bounds.max.x;j++)if(bodies[i].bounds.Intersects(bodies[j].bounds))
            {
                report.broadphaseBodyPairs++;report.actualColliderPairs++;if(Intersects(bodies[i].solid,bodies[i].edges,bodies[i].normals,bodies[j].solid,bodies[j].edges,bodies[j].normals))Fail(bodies[i].id,"actual solid intersects actual solid",bodies[j].id,bodies[i].bounds.center);
            }
            report.terrainChunks=terrain.Count;report.allCurrentSourcesMeasured=report.bodies==report.plannedBuildings&&report.colliders==report.bodies&&report.models==palette.Entries.Length&&report.bodies>0&&report.nativePoseControls==6&&report.nativePoseInstancesChecked==report.bodies;
            report.allTerrainSupportsMeasured=report.terrainSupportWitnesses==report.bodies*5;
            report.allActualBodyPairsClear=report.allCurrentParcelMasksClear=report.allProtectedPoiReservationsClear=report.failures.Count==0;
            Require(layout.MapSha256==report.mapSha256,"Reference layout map differs");validatePalette();report.sourceInputsUnchanged=Hash(Source)==report.guardSourceSha256&&Hash("Assets/Resources/NeonMap/MasterPlan.txt")==report.mapSha256&&layout.BuildingSha256==report.buildingSha256&&palette.BakeHash==report.sourceBankSha256&&NeonExactMapTerrain.SourceGeometryHash==report.terrainGeometrySha256&&Hash("Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs")==report.terrainProducerSha256&&PoiProducer()==report.poiProducerSha256;
        }
        catch(Exception e){report.error=e.ToString();Fail("guard",e.GetType().Name,e.Message,Vector3.zero);Debug.LogException(e);}
        finally
        {
            if(holder!=null)UnityEngine.Object.DestroyImmediate(holder);if(scene.IsValid())EditorSceneManager.ClosePreviewScene(scene);NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;
            report.completed=true;report.finishedUtc=DateTime.UtcNow.ToString("o");report.passed=report.failures.Count==0&&report.allCurrentSourcesMeasured&&report.allTerrainSupportsMeasured&&report.allActualBodyPairsClear&&report.allCurrentParcelMasksClear&&report.allProtectedPoiReservationsClear&&report.sourceInputsUnchanged;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));File.WriteAllText(output,JsonUtility.ToJson(report,true),new UTF8Encoding(false));
        }
        Debug.Log("REFERENCE ACTUAL PHYSICAL "+(report.passed?"PASS":"FAIL")+" bodies="+report.bodies+" nativeTerrainRays="+report.terrainSupportWitnesses+" actualPairs="+report.actualColliderPairs+" failures="+report.failures.Count);return report;
    }
    static LocalModel Measure(NeonMapExternalBuildingBank.Entry e,Transform holder)
    {
        var root=UnityEngine.Object.Instantiate(e.Prefab,holder,false);root.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);root.transform.localScale=Vector3.one;
        try
        {
            var colliders=root.GetComponentsInChildren<Collider>(true);Require(colliders.Length==1&&colliders[0] is BoxCollider&&colliders[0].enabled&&!colliders[0].isTrigger,"One measured modern source solid required");var box=(BoxCollider)colliders[0];Require(box.transform==root.transform,"Source solid must be root-local");
            var proof=new ModelProof{id=e.Id,sourceGeometrySha256=e.GeometrySha256,solidColliders=1};var model=new LocalModel{entry=e,min=box.center-box.size*.5f,max=box.center+box.size*.5f,proof=proof};var group=root.GetComponent<LODGroup>();Require(group!=null,"Actual source LODGroup required");int levels=group.GetLODs().Length;Require((levels==3||levels==4)&&e.LodTriangles!=null&&e.LodTriangles.Length==levels&&e.LodMeshHashes!=null&&e.LodMeshHashes.Length==levels,"Original three LODs plus optional reviewed far LOD require complete matching source metadata");proof.lodLevels=levels;
            Require(root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length==0,"Animated source unsupported");var seen=new HashSet<Renderer>();
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
            {
                var lods=group.GetLODs();for(int level=0;level<levels;level++)
                {
                    int triangles=0;foreach(var renderer in lods[level].renderers)
                    {
                        Require(renderer!=null&&seen.Add(renderer),"Missing/reused actual LOD source renderer");var filter=renderer.GetComponent<MeshFilter>();Require(filter!=null&&filter.sharedMesh!=null,"Source mesh missing");var matrix=root.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                        var mesh=filter.sharedMesh;writer.Write(level);writer.Write(renderer.name);foreach(var v in mesh.vertices)
                        {
                            var p=matrix.MultiplyPoint3x4(v);Require(float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z),"Nonfinite source mesh");
                            // 10 micrometres absorbs only transform arithmetic,
                            // never authored overhangs; actual source bounds and
                            // the complete every-world-body solid are separate.
                            Require(p.x>=model.min.x-.00001f&&p.x<=model.max.x+.00001f&&p.y>=model.min.y-.00001f&&p.y<=model.max.y+.00001f&&p.z>=model.min.z-.00001f&&p.z<=model.max.z+.00001f,"Actual source mesh extends outside its real collider: "+e.Id);
                            proof.vertices++;writer.Write(p.x);writer.Write(p.y);writer.Write(p.z);
                        }
                        for(int s=0;s<mesh.subMeshCount;s++){Require(mesh.GetTopology(s)==UnityEngine.MeshTopology.Triangles,"Triangle source required");var indices=mesh.GetIndices(s);triangles+=indices.Length/3;foreach(int index in indices)writer.Write(index);}proof.renderParts++;
                    }
                    Require(triangles==e.LodTriangles[level],"Actual source LOD triangle inventory differs");proof.renderedTriangles+=triangles;
                }
                writer.Flush();using(var sha=SHA256.Create())proof.actualMeshSha256=BitConverter.ToString(sha.ComputeHash(stream.ToArray())).Replace("-","").ToLowerInvariant();
            }
            Require(root.GetComponentsInChildren<Renderer>(true).Length==seen.Count,"Source renderer omitted from its registered actual LODs");Require(root.GetComponentsInChildren<MonoBehaviour>(true).Length==0,"Unreviewed source behaviours cannot mutate source geometry");proof.allSourceLodVerticesInsideActualSolid=true;return model;
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
    static float TerrainWitness(Vector2 point,Transform holder,Dictionary<Vector2Int,Transform> terrain)
    {
        var cell=NeonWorldStreamer.Cell(new Vector3(point.x,0,point.y));if(!terrain.TryGetValue(cell,out var root)){var go=new GameObject("TEMP actual native terrain support "+cell);go.transform.SetParent(holder,false);root=go.transform;Drain(NeonExactMapTerrain.BuildChunk(root,cell.x,cell.y,true));Physics.SyncTransforms();terrain.Add(cell,root);}
        float expected=NeonExactMapTerrain.SurfaceHeight(point.x,point.y);var ray=new Ray(new Vector3(point.x,expected+1,point.y),Vector3.down);
        foreach(var collider in root.GetComponentsInChildren<MeshCollider>(true))if(collider.enabled&&NeonMapGrassSurface.IsTerrainCollider(collider)&&collider.Raycast(ray,out var hit,2))
        {
            float error=Mathf.Abs(hit.point.y-expected);if(error>.025f)continue;report.maximumNativeTerrainHeightError=Mathf.Max(report.maximumNativeTerrainHeightError,error);report.terrainSupportWitnesses++;return hit.point.y;
        }
        throw new InvalidOperationException("Actual production terrain support missing within0.025m at "+point);
    }
    static void Drain(IEnumerator task){try{while(task.MoveNext())if(task.Current is IEnumerator nested)Drain(nested);}finally{(task as IDisposable)?.Dispose();}}
    static bool Same(float a,float b)=>BitConverter.SingleToInt32Bits(a)==BitConverter.SingleToInt32Bits(b);
    static bool Same(Vector3 a,Vector3 b)=>Same(a.x,b.x)&&Same(a.y,b.y)&&Same(a.z,b.z);
    static bool Same(Quaternion a,Quaternion b)=>Same(a.x,b.x)&&Same(a.y,b.y)&&Same(a.z,b.z)&&Same(a.w,b.w);
    static void ValidateInstance(Transform root,NeonMapExternalBuildingBank.Entry source,NeonMapUrbanLayout.Building body)
    {
        var requested=Quaternion.Euler(0,body.Yaw,0);
        var expectedPosition=new Vector3(body.Center.x,root.position.y,body.Center.y);
        Quaternion native=IndependentNativeRotation(root.parent,expectedPosition,requested);
        var w=new PoseWitness{owner=body.Id,yaw=body.Yaw,actualPosition=root.position,expectedPosition=expectedPosition,actualScale=root.localScale,requestedEuler=requested,actualRotation=root.rotation,expectedNativeRotation=native};
        w.positionBits=Bits(w.actualPosition);w.requestedBits=Bits(requested);w.actualBits=Bits(w.actualRotation);w.expectedNativeBits=Bits(native);
        w.exactXZ=Same(root.position.x,body.Center.x)&&Same(root.position.z,body.Center.y);w.exactUnitScale=Same(root.localScale,Vector3.one);
        w.directRequestedBits=Same(w.actualRotation,requested);w.nativeReadbackBits=Same(w.actualRotation,native);w.nativeOppositeSign=SameSignedOrientation(w.actualRotation,native);
        w.passed=w.exactXZ&&w.exactUnitScale&&Finite(requested)&&Finite(w.actualRotation)&&Finite(native)&&(w.nativeReadbackBits||w.nativeOppositeSign);
        report.nativePoseInstancesChecked++;if(!w.directRequestedBits)report.directEulerBitMismatches++;
        if(report.nativePoseWitnesses.Count<16||!w.passed)report.nativePoseWitnesses.Add(w);
        Require(w.passed,"Actual production source root pose differs from independent native pose: "+body.Id+" requested="+string.Join(",",w.requestedBits)+" actual="+string.Join(",",w.actualBits)+" native="+string.Join(",",w.expectedNativeBits)+" XZ="+w.exactXZ+" unitScale="+w.exactUnitScale);

        var expected=source.Prefab.GetComponentsInChildren<Transform>(true);var actual=root.GetComponentsInChildren<Transform>(true);Require(expected.Length==actual.Length,"Actual production source hierarchy differs");
        for(int i=1;i<expected.Length;i++)Require(expected[i].name==actual[i].name&&expected[i].gameObject.activeSelf==actual[i].gameObject.activeSelf&&Same(expected[i].localPosition,actual[i].localPosition)&&Same(expected[i].localRotation,actual[i].localRotation)&&Same(expected[i].localScale,actual[i].localScale),"Actual production source child transform changed: "+body.Id);
        var original=source.Prefab.GetComponentsInChildren<MeshFilter>(true);var filters=root.GetComponentsInChildren<MeshFilter>(true);Require(original.Length==filters.Length,"Actual production mesh part inventory changed");for(int i=0;i<filters.Length;i++)Require(ReferenceEquals(original[i].sharedMesh,filters[i].sharedMesh),"Actual production source mesh identity changed");
        Require(root.GetComponentsInChildren<MonoBehaviour>(true).Length==0,"Actual production source acquired unreviewed geometry behaviours");
    }
    static int[] Bits(Quaternion q)=>new[]{BitConverter.SingleToInt32Bits(q.x),BitConverter.SingleToInt32Bits(q.y),BitConverter.SingleToInt32Bits(q.z),BitConverter.SingleToInt32Bits(q.w)};
    static int[] Bits(Vector3 p)=>new[]{BitConverter.SingleToInt32Bits(p.x),BitConverter.SingleToInt32Bits(p.y),BitConverter.SingleToInt32Bits(p.z)};
    static bool Finite(Quaternion q)=>float.IsFinite(q.x)&&float.IsFinite(q.y)&&float.IsFinite(q.z)&&float.IsFinite(q.w);
    // Exact sign reversal represents the same rotation. Ordinary == here only
    // canonicalizes signed zero; there is no numeric/angular tolerance.
    static bool SameSignedOrientation(Quaternion a,Quaternion b)=>Finite(a)&&Finite(b)&&a.x==-b.x&&a.y==-b.y&&a.z==-b.z&&a.w==-b.w;
    static bool SameNativeOrientation(Quaternion a,Quaternion b)=>Same(a,b)||SameSignedOrientation(a,b);
    static Quaternion IndependentNativeRotation(Transform parent,Vector3 position,Quaternion requested)
    {
        GameObject prototype=null,instance=null;
        try
        {
            prototype=new GameObject("TEMP independent native pose prototype");SceneManager.MoveGameObjectToScene(prototype,parent.gameObject.scene);
            instance=UnityEngine.Object.Instantiate(prototype,position,requested,parent);instance.name="TEMP independently requested native pose";
            Require(Same(instance.transform.position.x,position.x)&&Same(instance.transform.position.z,position.z)&&Same(instance.transform.localScale,Vector3.one),"Native independent reference position/scale changed");
            return instance.transform.rotation;
        }
        finally{if(instance!=null)UnityEngine.Object.DestroyImmediate(instance);if(prototype!=null)UnityEngine.Object.DestroyImmediate(prototype);}
    }
    static int PoseControls(Transform parent)
    {
        int n=0;var p=new Vector3(1024.25f,3.5f,-512.125f);var q=IndependentNativeRotation(parent,p,Quaternion.Euler(0,37.125f,0));
        Require(Finite(q),"Native pose control finite");n++;
        Require(Same(q,IndependentNativeRotation(parent,p,Quaternion.Euler(0,37.125f,0))),"Native pose control independent repeatability");n++;
        Require(SameSignedOrientation(q,new Quaternion(-q.x,-q.y,-q.z,-q.w)),"Exact quaternion sign control");n++;
        Require(!SameNativeOrientation(q,IndependentNativeRotation(parent,p,Quaternion.Euler(0,38.125f,0))),"Incorrect requested yaw must be rejected");n++;
        var changed=q;changed.y=BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(q.y)+1);Require(!SameNativeOrientation(q,changed),"One-ULP quaternion error must be rejected");n++;
        Require(!Same(1f,BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(1f)+1))&&!Same(Vector3.one,new Vector3(1,1,2)),"Exact position/scale controls must reject changed bits");n++;
        return n;
    }
    static List<Prism> Protected()
    {
        var list=new List<Prism>();int index=0;foreach(var r in NeonExactPoiLayout.ProposedReservations)list.Add(Reserve("preserved-property-"+(index++),r));
        foreach(var reservation in NeonReferenceWorldReservations.Additional)list.Add(Reserve(reservation.Id,reservation.Bounds));return list;
    }
    static Prism Reserve(string id,Rect r)
    {
        var p=new[]{new Vector2(r.xMin,r.yMin),new Vector2(r.xMax,r.yMin),new Vector2(r.xMax,r.yMax),new Vector2(r.xMin,r.yMax)};float low=float.PositiveInfinity,high=float.NegativeInfinity;
        foreach(var q in p){float y=NeonExactMapTerrain.SurfaceHeight(q.x,q.y);low=Mathf.Min(low,y+.08f);high=Mathf.Max(high,y+4.5f);}var points=new Vector3[8];for(int i=0;i<4;i++){points[i]=new Vector3(p[i].x,low,p[i].y);points[i+4]=new Vector3(p[i].x,high,p[i].y);}var e=new[]{points[1]-points[0],points[3]-points[0],points[4]-points[0]};return new Prism{id=id,points=points,edges=e,normals=Normals(e),bounds=BoundsOf(points)};
    }
    static Vector3[] Box(BoxCollider box){var p=new Vector3[8];for(int i=0;i<8;i++)p[i]=box.transform.TransformPoint(box.center+Vector3.Scale(box.size*.5f,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));return p;}
    static Vector3[] Edges(Vector3[] box)=>new[]{box[1]-box[0],box[2]-box[0],box[4]-box[0]};
    static Vector3[] Normals(Vector3[] e)=>new[]{Vector3.Cross(e[0],e[1]),Vector3.Cross(e[0],e[2]),Vector3.Cross(e[1],e[2])};
    static Bounds BoundsOf(Vector3[] points){var bounds=new Bounds(points[0],Vector3.zero);foreach(var p in points)bounds.Encapsulate(p);return bounds;}
    static bool Intersects(Vector3[] a,Vector3[] ae,Vector3[] an,Vector3[] b,Vector3[] be,Vector3[] bn)=>NeonMapBuildingPhysicalEnvelopeBake.Intersects(a,ae,an,b,be,bn);
    static string PoiProducer()
    {
        var files=new List<string>();foreach(string path in Directory.GetFiles("Assets/Scripts/OpenWorld","*.cs",SearchOption.TopDirectoryOnly))
        {
            string name=Path.GetFileName(path);if(name=="NeonReferenceWorldReservations.cs"||name=="NeonExactPoiLayout.cs"||name=="NeonDestinations.cs"||name.StartsWith("NeonDestinations.",StringComparison.Ordinal)||name=="NeonMapDestinationAccess.cs"||name=="NeonMeditationVilla.cs"||name=="NeonTuningWorkshop.cs"||name=="NeonFontanellesHouse.cs"||name.StartsWith("NeonFontanellesHouse.",StringComparison.Ordinal))files.Add(path.Replace('\\','/'));
        }
        files.Sort(StringComparer.Ordinal);Require(files.Count>=10,"Complete actual POI geometry/access producer inventory required");var text=new StringBuilder();foreach(string path in files)text.Append(path).Append('|').Append(Hash(path)).Append('\n');using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-","").ToLowerInvariant();
    }
    public static void ValidateForBuild()
    {
        ValidatePublishedReport();
        NeonReferenceModernPaletteBake.ValidateForBuild();
    }
    static bool PublishedReportIsCurrent()
    {
        if (!File.Exists(DefaultReport)) return false;
        try { ValidatePublishedReport(); return true; }
        catch (InvalidOperationException) { return false; }
        catch (ArgumentException) { return false; }
    }
    internal static void ValidatePublishedReport()
    {
        if(!NeonReferenceWorldRevision.Enabled)return;Require(File.Exists(DefaultReport),"Fresh reference physical guard report required before build");var p=JsonUtility.FromJson<Report>(File.ReadAllText(DefaultReport));var layout=NeonMapUrbanLayout.Shared;var palette=NeonMapExternalBuildingBank.Load();int placed=0;foreach(var b in layout.Buildings)if(b.Placed)placed++;
        Require(p!=null&&p.completed&&p.passed&&p.failures.Count==0&&p.allCurrentSourcesMeasured&&p.allTerrainSupportsMeasured&&p.allActualBodyPairsClear&&p.allCurrentParcelMasksClear&&p.allProtectedPoiReservationsClear&&p.sourceInputsUnchanged&&p.controls==6&&p.nativePoseOracleVersion==1&&p.nativePoseControls==6&&p.nativePoseInstancesChecked==placed&&p.bodies==placed&&p.plannedBuildings==placed&&p.colliders==placed&&p.terrainSupportWitnesses==placed*5,"Complete current native physical guard must pass");
        Require(p.mapSha256==layout.MapSha256&&p.buildingSha256==layout.BuildingSha256&&p.parcelSha256==layout.GeometrySha256&&p.sourceBankSha256==palette.BakeHash&&p.sourceManifestHash==palette.SourceManifestHash&&p.guardSourceSha256==Hash(Source)&&p.terrainGeometrySha256==NeonExactMapTerrain.SourceGeometryHash&&p.terrainProducerSha256==Hash("Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs")&&p.poiProducerSha256==PoiProducer(),"Native reference physical guard is stale for actual source/map/poses/terrain/POIs");
    }
}
public sealed class NeonReferenceUrbanPhysicalBuildGuard:IPreprocessBuildWithReport
{public int callbackOrder=>-10980;public void OnPreprocessBuild(BuildReport report)=>NeonReferenceUrbanPhysicalValidation.ValidatePublishedReport();}
#endif
