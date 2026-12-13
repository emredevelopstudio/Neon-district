using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// An offline map-park plan, not a runtime scatter/search. Meshes/PBR materials
// are the imported Internet assets; one renderer submits only loaded, visible
// instances. Source LODs, a strict triangle cap and a small solid-trunk pool
// prevent the asset upgrade from creating an unbounded world hierarchy.
public sealed class NeonMapNaturalAssets:MonoBehaviour
{
    public const int MaximumInstances=128,MaximumNearTrees=1,TrunkPoolSize=12;
    public const long TriangleBudget=350000;
    public const float VisibleDistance=180;
    public static int VisibleInstances {get;private set;}
    public static long SubmittedTriangles {get;private set;}
    NeonMapNaturalAssetBank bank;NeonWorldStreamer streamer;Transform player;
    readonly Dictionary<Vector2Int,List<NeonMapNaturalAssetBank.Placement>> bins=new Dictionary<Vector2Int,List<NeonMapNaturalAssetBank.Placement>>();
    readonly List<NeonMapNaturalAssetBank.Placement> candidates=new List<NeonMapNaturalAssetBank.Placement>();
    readonly List<NeonMapNaturalAssetBank.Placement> parkTreeFeet=new List<NeonMapNaturalAssetBank.Placement>(4);
    int bermuda;
    List<Matrix4x4>[][] batches;
    NeonMapNaturalAssetBank.Species[] renderSpecies;
    readonly Dictionary<string,int> matureReplacements=new Dictionary<string,int>(StringComparer.Ordinal);
    int SpeciesIndex(NeonMapNaturalAssetBank.Placement p)=>matureReplacements.TryGetValue(p.id,out int index)?index:p.species;
    readonly Matrix4x4[] matrices=new Matrix4x4[MaximumInstances];readonly Plane[] planes=new Plane[6];
    readonly MeshCollider[] trunks=new MeshCollider[TrunkPoolSize];
    readonly string[] trunkIds=new string[TrunkPoolSize];
    Vector3 eye;float nextTrunks;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(!NeonMapRebuildMode.Enabled||SceneManager.GetActiveScene().path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity")return;
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-map-greenery-off")>=0&&NeonSaveSystem.IsDiagnosticRun)return;
        var source=Resources.Load<NeonMapNaturalAssetBank>(NeonMapNaturalAssetBank.Resource);if(source==null)return;
        var layout=NeonMapUrbanLayout.Shared;
        string producers=NeonMapParcelFrontageBank.CurrentProducerPins(out _);
        var input=Resources.Load<TextAsset>("NeonMapNaturalAssets/SourceInputs");
        if(source.format!=1||!source.geometryReviewed||source.mapSha256!=NeonExactRoadLayout.Shared.SourceMapSha256||
            source.terrainGeometrySha256!=NeonExactMapTerrain.SourceGeometryHash||source.profileHash!=NeonExactRoadProfiles.CurrentProfileHash||
            source.buildingSha256!=layout.BuildingSha256||source.parcelGeometrySha256!=layout.GeometrySha256||source.urbanProducerPinsSha256!=producers||source.poiRevision!=NeonExactPoiLayout.Revision||
            input==null||InputHash(input.bytes)!=source.sourceManifestSha256)
            throw new InvalidOperationException("Map-native Internet greenery bank is stale/unreviewed for actual terrain, profiles, POIs, parcels, producers or source bank");
        var owner=new GameObject("Original-map parks / licensed real3D plants").AddComponent<NeonMapNaturalAssets>();owner.bank=source;
    }
    static string InputHash(byte[] bytes)
    {using(var sha=System.Security.Cryptography.SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    void Start()
    {
        if(!SystemInfo.supportsInstancing){enabled=false;return;}
        streamer=FindAnyObjectByType<NeonWorldStreamer>();var car=FindAnyObjectByType<PrototypeCarController>();if(car!=null)player=car.transform;
        renderSpecies=bank.species;
        if(NeonMatureTreeBank.TryAttach(bank,out var maturePalette,out var overrides)){renderSpecies=maturePalette;foreach(var pair in overrides)matureReplacements.Add(pair.Key,pair.Value);}
        bermuda=Array.FindIndex(renderSpecies,s=>s.id=="grass_bermuda_01-existing");
        batches=new List<Matrix4x4>[renderSpecies.Length][];
        for(int s=0;s<batches.Length;s++){batches[s]=new List<Matrix4x4>[3];for(int l=0;l<3;l++)batches[s][l]=new List<Matrix4x4>(MaximumInstances);}
        foreach(var p in bank.placements)
        {var key=new Vector2Int(Mathf.FloorToInt(p.position.x/64),Mathf.FloorToInt(p.position.z/64));if(!bins.TryGetValue(key,out var list))bins.Add(key,list=new List<NeonMapNaturalAssetBank.Placement>());list.Add(p);}
        for(int i=0;i<trunks.Length;i++){var go=new GameObject("Shared source trunk physics "+i);go.transform.SetParent(transform,false);trunks[i]=go.AddComponent<MeshCollider>();go.SetActive(false);}
        RenderPipelineManager.beginCameraRendering+=Draw;
    }
    bool Loaded(NeonMapNaturalAssetBank.Placement p)=>streamer!=null&&streamer.IsChunkLoaded(new Vector2Int(p.chunkX,p.chunkZ));
    void Query(Vector3 at,float range)
    {
        candidates.Clear();for(int z=Mathf.FloorToInt((at.z-range)/64);z<=Mathf.FloorToInt((at.z+range)/64);z++)for(int x=Mathf.FloorToInt((at.x-range)/64);x<=Mathf.FloorToInt((at.x+range)/64);x++)
            if(bins.TryGetValue(new Vector2Int(x,z),out var list))foreach(var p in list)
            {
                var s=renderSpecies[SpeciesIndex(p)];float limit=s.tree?range:s.id.StartsWith("grass",StringComparison.Ordinal)?Mathf.Min(35,range):Mathf.Min(70,range);
                if(Loaded(p)&&(p.position-at).sqrMagnitude<=limit*limit)candidates.Add(p);
            }
        eye=at;candidates.Sort((a,b)=>{int c=(a.position-eye).sqrMagnitude.CompareTo((b.position-eye).sqrMagnitude);return c!=0?c:StringComparer.Ordinal.Compare(a.id,b.id);});
    }
    void LateUpdate()
    {
        if(bank==null||player==null||Time.unscaledTime<nextTrunks)return;nextTrunks=Time.unscaledTime+.25f;Query(player.position,32);
        int used=0;foreach(var p in candidates)
        {
            var source=renderSpecies[SpeciesIndex(p)];if(source.trunk==null||!source.tree)continue;if(used==trunks.Length)break;
            var c=trunks[used];if(trunkIds[used]==p.id&&c.gameObject.activeSelf){NeonMatureTreeWorkTrace.RecordCollider(source,p.id,c);used++;continue;}
            trunkIds[used++]=p.id;c.gameObject.SetActive(false);c.sharedMesh=source.trunk;c.transform.SetPositionAndRotation(p.position,Quaternion.Euler(0,p.yaw,0));c.transform.localScale=Vector3.one*p.scale;c.gameObject.SetActive(true);NeonMatureTreeWorkTrace.RecordCollider(source,p.id,c);
        }
        for(int i=used;i<trunks.Length;i++)trunks[i].gameObject.SetActive(false);
    }
    void Draw(ScriptableRenderContext context,Camera camera)
    {
        if(bank==null||batches==null||camera.cameraType!=CameraType.Game||NeonWorldLoading.SuppressCameraRendering(camera))return;
        VisibleInstances=0;SubmittedTriangles=0;foreach(var s in batches)foreach(var b in s)b.Clear();Query(camera.transform.position,VisibleDistance);GeometryUtility.CalculateFrustumPlanes(camera,planes);
        int nearTrees=0;
        parkTreeFeet.Clear();
        float footRange=NeonCityLighting.NightActive?10:19;
        foreach(var p in candidates)
        {
            var s=renderSpecies[SpeciesIndex(p)];var bounds=new Bounds(p.Matrix.MultiplyPoint3x4(s.bounds.center),Vector3.one*(s.bounds.size.magnitude*p.scale));if(!GeometryUtility.TestPlanesAABB(planes,bounds))continue;
            float d=(p.position-eye).sqrMagnitude;int lod=d<10*10?0:d<45*45?1:2;lod=NeonMatureTreeBank.SourceLod(s,p.scale,d,lod);
            if(s.tree&&lod==0&&nearTrees>=MaximumNearTrees)lod=1;
            while(lod<3&&SubmittedTriangles+s.triangles[lod]>TriangleBudget){lod++;if(lod==2&&!NeonMatureTreeBank.FarEligible(s,p.scale,d))lod=3;}
            if(lod==3)continue;if(s.tree&&lod==0)nearTrees++;batches[SpeciesIndex(p)][lod].Add(p.Matrix);SubmittedTriangles+=s.triangles[lod];
            if(s.tree && d<footRange*footRange && parkTreeFeet.Count<4 && p.id.StartsWith("map:park:",StringComparison.Ordinal))
                parkTreeFeet.Add(p);
            if(++VisibleInstances>=MaximumInstances)break;
        }
        // Use spare capacity after the authored placements. Tufts stay entirely
        // within the trunk footprint and use the park's existing instanced bed.
        if(bermuda>=0)
        {
            long cost=renderSpecies[bermuda].triangles[1];
            foreach(var p in parkTreeFeet)
            {
                if(VisibleInstances>=MaximumInstances || SubmittedTriangles+cost>TriangleBudget)break;
                float fade=Mathf.Clamp01((footRange-Vector3.Distance(p.position,eye))*.33f);
                var scale=new Vector3(1.65f,.92f*fade,1.48f);
                batches[bermuda][1].Add(Matrix4x4.TRS(p.position-Vector3.up*.015f,Quaternion.Euler(0,p.yaw,0),scale));
                VisibleInstances++;SubmittedTriangles+=cost;
            }
        }
        for(int s=0;s<renderSpecies.Length;s++)for(int lod=0;lod<3;lod++)
        {
            var instances=batches[s][lod];if(instances.Count==0)continue;instances.CopyTo(matrices);var source=renderSpecies[s];var parts=lod==0?source.near:lod==1?source.middle:source.far;
            foreach(var part in parts)
            {
                var mesh = part?.mesh;
                if (!mesh || part.materials == null) continue;
                int slots = Mathf.Min(mesh.subMeshCount, part.materials.Length);
                for (int sub = 0; sub < slots; sub++)
                {
                    var material = part.materials[sub];
                    if (!material) continue;
                    Graphics.DrawMeshInstanced(mesh,sub,material,matrices,instances.Count,null,ShadowCastingMode.Off,true,0,camera,LightProbeUsage.Off);
                    NeonMatureTreeWorkTrace.RecordDraw(source,mesh,material,sub,lod,matrices,instances.Count,camera);
                }
            }
        }
    }
    void OnDisable(){RenderPipelineManager.beginCameraRendering-=Draw;}
}
