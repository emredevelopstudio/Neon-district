#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Explicit offline route + source-actor LOD producer. No original model,
// animation, material, prefab or scene is saved or altered.
public static class NeonMapPedestrianBakeBuilder
{
    const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Fussgaenger";
    const string UrbanProof="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Karten-Neubau-Ist-Mesh-Pruefung.json";
    [Serializable] sealed class Rejection {public string route,reason;public Vector3 at;}
    [Serializable] sealed class Report
    {
        public string utc,sourceInputsSha256,urbanPlacementSha256,actorSourceSha256,bankSha256;
        public bool actualSidewalkColliderPass,originalVertexSkinUvPreserved,actualWalkingPassed=false,fpsMeasured=false,productionApproval=false;
        public int nativeLines,roadChunks,actualSidewalkTriangles,candidateRoutes,acceptedRoutes,rejectedRoutes,cookedRaycasts,failedRaycasts,maximumActors=NeonMapPedestrianPopulation.MaximumActors,sourceRenderParts;
        public long sourceTriangles,middleTriangles,farTriangles;
        public List<Rejection> rejections=new List<Rejection>();
    }
    public static void PrepareValidateAndPublish()
    {
        if(Application.isPlaying)throw new InvalidOperationException("Native pedestrian bank is prepared explicitly outside PlayMode");
        bool force=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;Scene scene=default;GameObject holder=null;NeonMapPedestrianBank bank=null;bool saved=false;
        var owned=new List<Mesh>();var report=new Report{utc=DateTime.UtcNow.ToString("o")};Directory.CreateDirectory(Folder);
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonExactPoiLayout.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();NeonMapUrbanLayout.Prepare();
            var urban=NeonMapUrbanLayout.Shared;var proof=JsonUtility.FromJson<NeonMapUrbanGeometryValidation.Report>(File.ReadAllText(UrbanProof));
            if(proof==null||!proof.actualMeshColliderPass||proof.unsupportedColliders!=0||proof.obstructionPairs!=0||proof.parcelSha256!=urban.GeometrySha256||proof.buildingSha256!=urban.BuildingSha256||proof.profileHash!=NeonExactRoadProfiles.CurrentProfileHash)
                throw new InvalidOperationException("Current actual 2.2m public sidewalk/urban-body clearance proof is required before population bake");
            report.sourceInputsSha256=NeonMapUrbanLayout.ReviewedBakeSourceInputsSha256();report.urbanPlacementSha256=urban.BuildingSha256;
            scene=EditorSceneManager.NewPreviewScene();holder=new GameObject("TEMP actual native pedestrian walkway audit");SceneManager.MoveGameObjectToScene(holder,scene);
            var sourceData=new List<NeonExactRoadWorld.RoadMeshData>();var colliders=new Dictionary<Vector2Int,MeshCollider>();
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)if(NeonWorldBounds.StreamsChunk(x,z))
            {
                var root=new GameObject("Actual native pedestrian support "+x+","+z);root.transform.SetParent(holder.transform,false);
                var work=NeonExactRoadWorld.Build(root.transform,x,z);try{while(work.MoveNext()){}}finally{(work as IDisposable)?.Dispose();}
                MeshCollider sidewalk=null;foreach(var c in root.GetComponentsInChildren<MeshCollider>(true))if(c.name==NeonExactRoadWorld.PavementName&&c.enabled&&c.sharedMesh!=null){if(sidewalk!=null)throw new InvalidOperationException("Duplicate actual chunk sidewalk collider");sidewalk=c;}
                report.roadChunks++;if(sidewalk==null)continue;var mesh=sidewalk.sharedMesh;
                sourceData.Add(new NeonExactRoadWorld.RoadMeshData{ChunkX=x,ChunkZ=z,Origin=sidewalk.transform.position,Sidewalks=new NeonExactRoadWorld.SurfaceData{Vertices=mesh.vertices,Triangles=mesh.triangles,UV=mesh.uv}});
                colliders.Add(new Vector2Int(x,z),sidewalk);
            }
            Physics.SyncTransforms();var plan=NeonMapSidewalkRoutePlanner.Create(NeonExactRoadLayout.Shared,sourceData);report.nativeLines=plan.nativeLines;report.actualSidewalkTriangles=plan.actualSidewalkTriangles;report.candidateRoutes=plan.routes.Count;
            var accepted=new List<NeonMapPedestrianBank.Route>();
            foreach(var route in plan.routes)
            {
                var collider=colliders[new Vector2Int(route.chunkX,route.chunkZ)];bool valid=true;Vector3 witness=Vector3.zero;
                for(int i=0;i+1<route.points.Length&&valid;i++)
                {
                    var a=route.points[i];var b=route.points[i+1];int count=Math.Max(1,Mathf.CeilToInt(Vector3.Distance(a,b)/.5f));
                    for(int n=0;n<=count&&valid;n++)
                    {
                        var at=Vector3.LerpUnclamped(a,b,n/(float)count);
                        for(int ring=-1;ring<8;ring++)
                        {
                            var delta=ring<0?Vector3.zero:new Vector3(Mathf.Cos(ring*Mathf.PI*.25f),0,Mathf.Sin(ring*Mathf.PI*.25f))*.35f;
                            var origin=at+delta+Vector3.up;report.cookedRaycasts++;
                            if(!collider.Raycast(new Ray(origin,Vector3.down),out var hit,2)||hit.normal.y<.93f||Mathf.Abs(hit.point.y-at.y)>.09f)
                            {valid=false;witness=at+delta;report.failedRaycasts++;break;}
                        }
                    }
                }
                if(!valid){report.rejectedRoutes++;report.rejections.Add(new Rejection{route=route.id,reason="Actual cooked sidewalk support/normal/height probe failed; route excluded",at=witness});continue;}
                accepted.Add(new NeonMapPedestrianBank.Route{id=route.id,lineId=route.lineId,side=route.side,chunkX=route.chunkX,chunkZ=route.chunkZ,stationStart=route.stationStart,stationEnd=route.stationEnd,
                    points=route.points,sidewalkMeshSha256=route.actualSidewalkSha256,actualMeshColliderAudited=true,crossesAsphalt=false});
            }
            report.acceptedRoutes=accepted.Count;if(accepted.Count<NeonMapPedestrianPopulation.MaximumActors)throw new InvalidOperationException("Insufficient real reviewed sidewalk routes for a populated city: "+accepted.Count);
            bank=ScriptableObject.CreateInstance<NeonMapPedestrianBank>();bank.name="Native reviewed sidewalk routes and original animated NPC LODs";
            bank.sourceInputsSha256=report.sourceInputsSha256;bank.urbanPlacementSha256=report.urbanPlacementSha256;bank.utc=report.utc;bank.routes=accepted.ToArray();
            bank.sourceActor=Resources.Load<GameObject>(NeonMapPedestrianBank.SourceResource)??throw new InvalidOperationException("Original licensed animated Sam actor missing");
            var animation=bank.sourceActor.GetComponentInChildren<Animation>(true);
            if(animation==null||animation["Idle_Standing"]==null||animation["Walk_Relaxed"]==null)throw new InvalidOperationException("Original licensed actor is missing its actual idle/walk animation clips");
            string sourcePath=AssetDatabase.GetAssetPath(bank.sourceActor);bank.actorSourceSha256=Hash(sourcePath);report.actorSourceSha256=bank.actorSourceSha256;
            var parts=new List<NeonMapPedestrianBank.VisualPart>();var seen=new HashSet<Mesh>();
            foreach(var renderer in bank.sourceActor.GetComponentsInChildren<Renderer>(true))
            {
                if(!renderer.enabled||!renderer.gameObject.activeSelf)continue;
                var mesh=renderer is SkinnedMeshRenderer skin?skin.sharedMesh:renderer.GetComponent<MeshFilter>()?.sharedMesh;if(mesh==null)continue;report.sourceRenderParts++;if(!seen.Add(mesh))continue;
                if(!mesh.isReadable)throw new InvalidOperationException("Original animated source must remain CPU-readable for index-only LOD verification: "+mesh.name);
                string vertexHash=VertexSkinHash(mesh);var work=UnityEngine.Object.Instantiate(mesh);Mesh middle=null,far=null;
                try
                {
                    MeshLodUtility.GenerateMeshLods(work,5);
                    if(VertexSkinHash(work)!=vertexHash)throw new InvalidOperationException("Native LOD generation changed original vertex/skin/UV data: "+mesh.name);
                    middle=IndexLevel(mesh,work,2);middle.name="Native pedestrian middle / "+mesh.name;owned.Add(middle);
                    far=IndexLevel(mesh,work,4);far.name="Native pedestrian far / "+mesh.name;owned.Add(far);
                    if(VertexSkinHash(middle)!=vertexHash||VertexSkinHash(far)!=vertexHash)throw new InvalidOperationException("Baked NPC LOD did not preserve original vertices, UVs, skin weights, bindposes or morphs");
                    var part=new NeonMapPedestrianBank.VisualPart{id=mesh.name,source=mesh,near=mesh,middle=middle,far=far,vertexAndSkinSha256=vertexHash,nearTriangles=Triangles(mesh),middleTriangles=Triangles(middle),farTriangles=Triangles(far)};
                    report.sourceTriangles+=part.nearTriangles;report.middleTriangles+=part.middleTriangles;report.farTriangles+=part.farTriangles;parts.Add(part);
                }
                finally{UnityEngine.Object.DestroyImmediate(work);}
            }
            if(parts.Count==0||report.farTriangles>=report.sourceTriangles*.6||report.middleTriangles>=report.sourceTriangles*.85)throw new InvalidOperationException("Original NPC body supplied insufficient actual reduced index LOD geometry");
            bank.sourceRenderParts=report.sourceRenderParts;bank.visuals=parts.ToArray();bank.actualSidewalkColliderReviewed=true;bank.producerPins=SourcePins();bank.producerPinsSha256=PinsHash(bank.producerPins);
            bank.bankSha256=BankDigest(bank);report.bankSha256=bank.bankSha256;report.actualSidewalkColliderPass=true;report.originalVertexSkinUvPreserved=true;
            SaveBank(bank,owned);saved=true;Debug.Log("NATIVE PEDESTRIAN STATIC BANK PASS routes="+accepted.Count+" source/middle/far triangles="+report.sourceTriangles+"/"+report.middleTriangles+"/"+report.farTriangles+" poolLimit="+NeonMapPedestrianPopulation.MaximumActors+"; actual walking/FPS pending");
        }
        finally
        {
            File.WriteAllText(Folder+"/Native-Fussgaenger-Bake-Pruefung.json",JsonUtility.ToJson(report,true),new UTF8Encoding(false));
            if(!saved)foreach(var mesh in owned)if(mesh!=null)UnityEngine.Object.DestroyImmediate(mesh);
            if(bank!=null&&!AssetDatabase.Contains(bank))UnityEngine.Object.DestroyImmediate(bank);
            if(holder!=null)UnityEngine.Object.DestroyImmediate(holder);if(scene.IsValid())EditorSceneManager.ClosePreviewScene(scene);
            NeonExactRoadWorld.AuditForce=force;NeonExactPoiLayout.AuditForce=poi;
        }
    }
    static Mesh IndexLevel(Mesh original,Mesh generated,int requested)
    {
        // Clone the complete original, including skin/morph channels. Never
        // collapse its vertices or substitute a static cube/impostor actor.
        var result=UnityEngine.Object.Instantiate(original);
        for(int sub=0;sub<original.subMeshCount;sub++)
        {
            var ranges=new List<MeshLodRange>();generated.GetLods(ranges,sub);int level=Math.Min(requested,Math.Max(0,ranges.Count-1));
            result.SetIndices(generated.GetIndices(sub,level,true),MeshTopology.Triangles,sub,false,0);
        }
        result.bounds=original.bounds;return result;
    }
    static string VertexSkinHash(Mesh mesh)
    {
        using(var data=Mesh.AcquireReadOnlyMeshData(mesh))using(var sha=SHA256.Create())
        {
            for(int stream=0;stream<data[0].vertexBufferCount;stream++){var bytes=data[0].GetVertexData<byte>(stream).ToArray();sha.TransformBlock(bytes,0,bytes.Length,bytes,0);}
            var text=new StringBuilder();foreach(var matrix in mesh.bindposes)for(int i=0;i<16;i++)text.Append(NeonExactRoadLayout.Bits(matrix[i])).Append(',');
            using(var bones=mesh.GetBonesPerVertex())foreach(byte count in bones)text.Append("n").Append(count);
            using(var weights=mesh.GetAllBoneWeights())foreach(var weight in weights)text.Append("w").Append(weight.boneIndex).Append(',').Append(NeonExactRoadLayout.Bits(weight.weight));
            text.Append("morphs:").Append(mesh.blendShapeCount);var delta=new Vector3[mesh.vertexCount];var normal=new Vector3[mesh.vertexCount];var tangent=new Vector3[mesh.vertexCount];
            for(int shape=0;shape<mesh.blendShapeCount;shape++)for(int frame=0;frame<mesh.GetBlendShapeFrameCount(shape);frame++)
            {text.Append(mesh.GetBlendShapeName(shape)).Append('|').Append(NeonExactRoadLayout.Bits(mesh.GetBlendShapeFrameWeight(shape,frame)));mesh.GetBlendShapeFrameVertices(shape,frame,delta,normal,tangent);foreach(var stream in new[]{delta,normal,tangent})foreach(var v in stream)text.Append(NeonExactRoadLayout.Bits(v.x)).Append(',').Append(NeonExactRoadLayout.Bits(v.y)).Append(',').Append(NeonExactRoadLayout.Bits(v.z)).Append(';');}
            var suffix=Encoding.UTF8.GetBytes(text.ToString());sha.TransformFinalBlock(suffix,0,suffix.Length);return BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();
        }
    }
    static int Triangles(Mesh mesh){long n=0;for(int sub=0;sub<mesh.subMeshCount;sub++)n+=mesh.GetIndexCount(sub);return checked((int)(n/3));}
    static void SaveBank(NeonMapPedestrianBank source,List<Mesh> owned)
    {
        string path=NeonMapPedestrianBank.RuntimeAsset;Directory.CreateDirectory(Path.GetDirectoryName(path));var target=AssetDatabase.LoadAssetAtPath<NeonMapPedestrianBank>(path);
        if(target==null){target=source;AssetDatabase.CreateAsset(target,path);}
        else
        {
            File.Copy(path,Folder+"/PedestrianBank.previous-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff")+".asset",false);
            foreach(var old in AssetDatabase.LoadAllAssetsAtPath(path))if(old is Mesh&&old.name.StartsWith("Native pedestrian ",StringComparison.Ordinal))UnityEngine.Object.DestroyImmediate(old,true);
        }
        foreach(var mesh in owned)AssetDatabase.AddObjectToAsset(mesh,target);if(target!=source)EditorUtility.CopySerialized(source,target);EditorUtility.SetDirty(target);AssetDatabase.SaveAssets();
    }
    public static void ValidateCurrentBankForBuild()
    {
        var bank = ValidatePublishedBank();
        if (bank.producerPinsSha256 != PinsHash(SourcePins()))
            throw new BuildFailedException("Native pedestrian route/model bank is missing or stale; explicit current sidewalk/NPC bake required");
    }
    internal static NeonMapPedestrianBank ValidatePublishedBank()
    {
        var bank = AssetDatabase.LoadAssetAtPath<NeonMapPedestrianBank>(NeonMapPedestrianBank.RuntimeAsset);
        if (bank == null || !bank.MatchesPreparedWorld() ||
            bank.actorSourceSha256 != Hash(AssetDatabase.GetAssetPath(bank.sourceActor)) ||
            bank.producerPinsSha256 != PinsHash(bank.producerPins) || bank.bankSha256 != BankDigest(bank))
            throw new BuildFailedException("Published pedestrian bank differs from the current sidewalks or actor");
        return bank;
    }
    static string BankDigest(NeonMapPedestrianBank bank)
    {
        var digest=new StringBuilder(bank.sourceInputsSha256).Append('|').Append(bank.urbanPlacementSha256).Append('|').Append(bank.actorSourceSha256).Append('|').Append(bank.producerPinsSha256);
        foreach(var route in bank.routes){digest.Append('|').Append(route.id).Append('|').Append(route.sidewalkMeshSha256);foreach(var point in route.points)digest.Append('|').Append(NeonExactRoadLayout.Bits(point.x)).Append(',').Append(NeonExactRoadLayout.Bits(point.y)).Append(',').Append(NeonExactRoadLayout.Bits(point.z));}
        foreach(var part in bank.visuals){digest.Append('|').Append(part.id).Append('|').Append(part.vertexAndSkinSha256);foreach(var mesh in new[]{part.near,part.middle,part.far})foreach(int index in mesh.triangles)digest.Append(',').Append(index);}
        return NeonMapUrbanLayout.BakeSha256(digest.ToString());
    }
    static NeonMapPedestrianBank.SourcePin[] SourcePins()
    {
        NeonStaticWorldProducerScope.RequireCurrentRoles();
        var paths=new List<string>();foreach(string path in Directory.GetFiles("Assets/Scripts/OpenWorld","*.cs",SearchOption.TopDirectoryOnly))if(NeonStaticWorldProducerScope.Includes(path))paths.Add(path.Replace('\\','/'));
        paths.Add("Assets/Scripts/LivingCity/CityPedestrian.cs");paths.Add("Assets/Scripts/LivingCity/CitySimulation.cs");paths.Add("Assets/Editor/OpenWorld/NeonMapPedestrianBakeBuilder.cs");paths.Sort(StringComparer.Ordinal);
        var pins=new List<NeonMapPedestrianBank.SourcePin>();foreach(string path in paths)pins.Add(new NeonMapPedestrianBank.SourcePin{path=path,sha256=Hash(path)});return pins.ToArray();
    }
    static string PinsHash(NeonMapPedestrianBank.SourcePin[] pins){var s=new StringBuilder();foreach(var pin in pins)s.Append(pin.path).Append('|').Append(pin.sha256).Append('\n');return NeonMapUrbanLayout.BakeSha256(s.ToString());}
    static string Hash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
}
public sealed class NeonMapPedestrianBuildGuard:IPreprocessBuildWithReport
{
    public int callbackOrder=>-10900;
    public void OnPreprocessBuild(BuildReport report){if(NeonMapRebuildMode.Enabled)NeonMapPedestrianBakeBuilder.ValidatePublishedBank();}
}
#endif
