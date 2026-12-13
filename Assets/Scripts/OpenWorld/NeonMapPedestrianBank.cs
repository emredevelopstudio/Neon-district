using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Only the explicit offline editor baker publishes this resource. Routes
// refer to final cooked sidewalk meshes, never an old workshop/raster plan.
public sealed class NeonMapPedestrianBank:ScriptableObject
{
    public const int Format=1,PolicyVersion=1;
    public const string ResourcePath="NeonMap/PedestrianBank";
    public const string RuntimeAsset="Assets/Resources/NeonMap/PedestrianBank.asset";
    public const string SourceResource="GarageCharacter/sam-locomotion";
    public int format=Format,policyVersion=PolicyVersion,sourceRenderParts;
    public string sourceInputsSha256,urbanPlacementSha256,actorSourceSha256,producerPinsSha256,bankSha256,utc;
    public bool actualSidewalkColliderReviewed,actualWalkingPassed=false,fpsMeasured=false,productionApproval=false;
    public GameObject sourceActor;
    public Route[] routes=Array.Empty<Route>();
    public VisualPart[] visuals=Array.Empty<VisualPart>();
    public SourcePin[] producerPins=Array.Empty<SourcePin>();
    [Serializable] public sealed class SourcePin {public string path,sha256;}
    [Serializable] public sealed class Route
    {
        public string id,lineId,sidewalkMeshSha256;public int side,chunkX,chunkZ;
        public double stationStart,stationEnd;public Vector3[] points;
        public bool actualMeshColliderAudited,crossesAsphalt;
    }
    [Serializable] public sealed class VisualPart
    {
        public string id,vertexAndSkinSha256;public Mesh source,near,middle,far;
        public int nearTriangles,middleTriangles,farTriangles;
    }
    public bool MatchesPreparedWorld()=>format==Format&&policyVersion==PolicyVersion&&actualSidewalkColliderReviewed
        &&sourceActor!=null&&sourceActor==Resources.Load<GameObject>(SourceResource)&&routes!=null&&routes.Length>0&&visuals!=null&&visuals.Length>0
        &&sourceInputsSha256==NeonMapUrbanLayout.ReviewedBakeSourceInputsSha256()&&urbanPlacementSha256==NeonMapUrbanLayout.Shared.BuildingSha256;
    public static string SurfaceSha256(Mesh mesh)
    {
        if(mesh==null||!mesh.isReadable)throw new InvalidOperationException("Readable actual native sidewalk mesh required");
        return SurfaceSha256(mesh.vertices,mesh.triangles);
    }
    public static string SurfaceSha256(Vector3[] vertices,int[] triangles)
    {
        var text=new System.Text.StringBuilder();foreach(var p in vertices)text.Append(NeonExactRoadLayout.Bits(p.x)).Append(',').Append(NeonExactRoadLayout.Bits(p.y)).Append(',').Append(NeonExactRoadLayout.Bits(p.z)).Append(';');
        foreach(int index in triangles)text.Append(index).Append(',');return NeonMapUrbanLayout.BakeSha256(text.ToString());
    }
    // The imported near model, skin, armature, clips, materials and UVs remain
    // intact. The two extra renderers share the same bones and original vertex
    // streams; only their baked triangle index sets differ.
    public LODGroup ApplyVisualLods(Transform actor)
    {
        var lookup=new Dictionary<Mesh,VisualPart>();foreach(var part in visuals)lookup.Add(part.source,part);
        var near=new List<Renderer>();var middle=new List<Renderer>();var far=new List<Renderer>();
        foreach(var renderer in actor.GetComponentsInChildren<Renderer>(true))
        {
            if(!renderer.enabled||!renderer.gameObject.activeSelf)continue;
            Mesh mesh=renderer is SkinnedMeshRenderer skin?skin.sharedMesh:renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if(mesh==null||!lookup.TryGetValue(mesh,out var part))continue;
            if(renderer is SkinnedMeshRenderer skinned)
            {
                skinned.sharedMesh=part.near;skinned.updateWhenOffscreen=false;near.Add(skinned);
                middle.Add(SkinnedLod(skinned,part.middle,"native pedestrian middle index LOD"));far.Add(SkinnedLod(skinned,part.far,"native pedestrian far index LOD"));
            }
            else if(renderer is MeshRenderer plain)
            {
                plain.GetComponent<MeshFilter>().sharedMesh=part.near;near.Add(plain);
                middle.Add(StaticLod(plain,part.middle,"native pedestrian middle index LOD"));far.Add(StaticLod(plain,part.far,"native pedestrian far index LOD"));
            }
        }
        if(near.Count!=sourceRenderParts||middle.Count!=near.Count||far.Count!=near.Count)throw new InvalidOperationException("Imported pedestrian visual parts do not match the baked source bank");
        foreach(var r in near){r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=true;}
        if (actor.TryGetComponent<NeonDistrict.LivingCity.CityPedestrian>(out var pedestrian))
        {
            pedestrian.IndexFinishes();
            if (pedestrian.Contact) { near.Add(pedestrian.Contact); middle.Add(pedestrian.Contact); }
        }
        var lod=actor.gameObject.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.060f,near.ToArray()),new LOD(.027f,middle.ToArray()),new LOD(.011f,far.ToArray())});
        lod.fadeMode=LODFadeMode.None;lod.RecalculateBounds();return lod;
    }
    static GameObject LodObject(Renderer source,string name)
    {
        var go=new GameObject(name);go.transform.SetParent(source.transform.parent,false);go.transform.localPosition=source.transform.localPosition;go.transform.localRotation=source.transform.localRotation;go.transform.localScale=source.transform.localScale;return go;
    }
    static SkinnedMeshRenderer SkinnedLod(SkinnedMeshRenderer source,Mesh mesh,string name)
    {
        var r=LodObject(source,name).AddComponent<SkinnedMeshRenderer>();r.sharedMesh=mesh;r.sharedMaterials=source.sharedMaterials;r.rootBone=source.rootBone;r.bones=source.bones;r.localBounds=source.localBounds;r.quality=source.quality;r.updateWhenOffscreen=false;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=true;
        for(int i=0;i<mesh.blendShapeCount;i++)r.SetBlendShapeWeight(i,source.GetBlendShapeWeight(i));return r;
    }
    static MeshRenderer StaticLod(MeshRenderer source,Mesh mesh,string name)
    {
        var go=LodObject(source,name);go.AddComponent<MeshFilter>().sharedMesh=mesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterials=source.sharedMaterials;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=true;return r;
    }
}
