#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

// Staged source, not installed. Explicit same-ID first-cohort migration.
// This safe bridge deliberately retains literal original XZ containment. The
// audit's larger parcel-envelope candidates require the shared-footprint phase.
// It replaces explicitly named inappropriate visuals, never deletes a body,
// silently rescores a retained assignment, caps original metadata height, or
// scales the new physical source to squeeze it onto a lot.
public static class NeonModernArchitectureSelection
{
    const string Resource="Assets/Resources/NeonMapBuildingVariants/Bank.asset";
    const string Urban="Assets/Resources/NeonMap/UrbanLayout.json";
    [Serializable] public sealed class ModelPin
    {
        public string id,preparedSha256,originalSha256;
        public bool modernStyleApproved;
    }
    [Serializable] public sealed class Target
    {
        public string previousActiveFamily,newTemplateId;
        public NeonMapBuildingVariantsBank.Assignment original;
    }
    [Serializable] public sealed class Plan
    {
        public int format;
        public string policy,previousBankSha256,previousGeometrySha256,previousProducerSha256,urbanSha256,mapSha256,parcelSha256,buildingSha256;
        public bool allowExpandedFootprints;
        public string physicalReservationPlanPath,physicalReservationPlanSha256;
        public ModelPin[] approvedModernModels;
        public Target[] targets;
    }
    public static bool Expanded(Plan p)=>p!=null&&p.policy=="modern-architecture-same-id-original-parcel-v1"&&p.allowExpandedFootprints;
    public sealed class Input
    {
        public Plan Plan;
        public string Path,Sha256;
        public NeonMapBuildingVariantsBank Previous;
    }
    static string Hash(string path)
    {using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static bool Same(float a,float b)=>BitConverter.SingleToInt32Bits(a)==BitConverter.SingleToInt32Bits(b);
    static bool Same(Vector3 a,Vector3 b)=>Same(a.x,b.x)&&Same(a.y,b.y)&&Same(a.z,b.z);
    public static Input Read(string path,string expectedSha256)
    {
        if(EditorApplication.isPlaying||string.IsNullOrEmpty(path)||string.IsNullOrEmpty(expectedSha256)||expectedSha256.Length!=64||Hash(path)!=expectedSha256)
            throw new InvalidOperationException("Explicit immutable modern migration plan required in Edit Mode.");
        var plan=JsonUtility.FromJson<Plan>(File.ReadAllText(path));
        if(plan==null||plan.format!=1||(!Expanded(plan)&&(plan.policy!="modern-architecture-same-id-literal-slot-v1"||plan.allowExpandedFootprints))||plan.approvedModernModels==null||plan.approvedModernModels.Length==0||plan.targets==null||plan.targets.Length==0||Hash(Resource)!=plan.previousBankSha256||Hash(Urban)!=plan.urbanSha256)
            throw new InvalidOperationException("Modern plan/source changed, or expanded footprints requested before their shared-consumer migration.");
        if(Expanded(plan)&&(string.IsNullOrEmpty(plan.physicalReservationPlanPath)||string.IsNullOrEmpty(plan.physicalReservationPlanSha256)||Hash(plan.physicalReservationPlanPath)!=plan.physicalReservationPlanSha256))throw new InvalidOperationException("Expanded physical geometry requires a complete immutable original/current walk-reservation input.");
        var old=AssetDatabase.LoadAssetAtPath<NeonMapBuildingVariantsBank>(Resource);
        if(old==null||old.GeometrySha256!=plan.previousGeometrySha256||old.SourceProducerSha256!=plan.previousProducerSha256)
            throw new InvalidOperationException("Exact previous visual bank not found. Its old producer is provenance only, never restamped or accepted as the new producer.");
        var layout=NeonMapUrbanLayout.Shared;
        if(layout.MapSha256!=plan.mapSha256||layout.GeometrySha256!=plan.parcelSha256||layout.BuildingSha256!=plan.buildingSha256)
            throw new InvalidOperationException("Original map, parcel, or building metadata changed.");
        return new Input{Plan=plan,Path=System.IO.Path.GetFullPath(path),Sha256=expectedSha256,Previous=old};
    }
    static string ActiveFamily(NeonMapUrbanLayout.Building b,Dictionary<string,NeonMapBuildingVariantsBank.Assignment> old)
    {
        if(old.TryGetValue(b.Id,out var a))return a.TemplateId;
        if(b.ExternalModel)return b.SourceAssetId;
        switch(b.SourceStyle.kind)
        {
            case NeonCityBuildings.BuildingKind.Office:case NeonCityBuildings.BuildingKind.Tower:return "procedural:CurtainWall";
            case NeonCityBuildings.BuildingKind.Workshop:case NeonCityBuildings.BuildingKind.Warehouse:return "procedural:IndustrialHall";
            case NeonCityBuildings.BuildingKind.ParkingGarage:return "procedural:ParkingGarage";
            case NeonCityBuildings.BuildingKind.Apartments:return "procedural:"+new[]{"BrickLoft","BrickArcade","Townhouse"}[unchecked((uint)b.PaletteSeed)%3];
            default:return "procedural:"+((b.PaletteSeed&1)==0?"BrickArcade":"Townhouse");
        }
    }
    static void RequireLiteralNativeEnvelope(NeonMapBuildingVariantsBank.Template t,NeonMapUrbanLayout.Building b,bool expanded)
    {
        var group=t.Prefab==null?null:t.Prefab.GetComponent<LODGroup>();
        if(group==null||group.GetLODs().Length!=3)throw new InvalidOperationException("Three actual source LODs required: "+t.Id);
        var first=true;Vector3 lo=default,hi=default;var visited=new HashSet<Renderer>();
        foreach(var lod in group.GetLODs())foreach(var renderer in lod.renderers)
        {
            if(renderer==null)throw new InvalidOperationException("Actual modern LOD renderer missing.");
            if(!visited.Add(renderer))continue;
            var filter=renderer.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)throw new InvalidOperationException("Modern source has no real mesh.");
            NeonExactPoiPlayModeAudit.ReadWorldMesh(filter.sharedMesh,filter.transform,out var vertices,out var triangles);
            if(vertices.Length==0||triangles.Length<3)throw new InvalidOperationException("Empty modern source mesh.");
            foreach(var world in vertices)
            {
                var p=t.Prefab.transform.InverseTransformPoint(world);
                if(!float.IsFinite(p.x)||!float.IsFinite(p.y)||!float.IsFinite(p.z))throw new InvalidOperationException("Nonfinite modern vertex.");
                if(first){lo=hi=p;first=false;}else{lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);}
            }
        }
        var colliders=t.Prefab.GetComponentsInChildren<Collider>(true);
        if(colliders.Length!=1||!(colliders[0] is BoxCollider box)||box.isTrigger)throw new InvalidOperationException("The complete imported source must own its actual solid body BoxCollider.");
        for(int i=0;i<8;i++)
        {
            var p=t.Prefab.transform.InverseTransformPoint(box.transform.TransformPoint(box.center+Vector3.Scale(box.size*.5f,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));
            lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);
        }
        // Exact authored scale=1. No 0.95 shrink, source-height stretch/cap, or
        // guessed gallery dimensions. The native all-LOD/collider hull wins.
        if(first||lo.y<0||(!expanded&&(Mathf.Max(Mathf.Abs(lo.x),Mathf.Abs(hi.x))>b.Size.x*.5f||Mathf.Max(Mathf.Abs(lo.z),Mathf.Abs(hi.z))>b.Size.y*.5f)))
            throw new InvalidOperationException("Full-scale modern source escapes this literal original slot: "+b.Id+" / "+t.Id);
        var center=(lo+hi)*.5f;var size=hi-lo;
        if(Vector3.Distance(center,t.BoundsCenter)>.003f||Vector3.Distance(size,t.Size)>.003f)throw new InvalidOperationException("Actual complete LOD/collider envelope differs from imported template metadata.");
        var layout=NeonMapUrbanLayout.Shared;
        var rotation=Quaternion.Euler(0,b.Yaw,0);var offset=rotation*center;var actualCenter=b.Center+new Vector2(offset.x,offset.z);var actualSize=new Vector2(size.x,size.z);
        if(expanded)
        {
            if(!layout.ContainsFootprint(b.ParcelId,actualCenter,actualSize,b.Yaw)||!NeonExactRoadLayout.Shared.CorridorClear(actualCenter,actualSize,b.Yaw,0,out _))throw new InvalidOperationException("Full actual source escapes original clipped parcel/ROW: "+b.Id);
        }
        else if(!layout.ContainsFootprint(b.ParcelId,b.Center,b.Size,b.Yaw)||!NeonExactRoadLayout.Shared.CorridorClear(b.Center,b.Size,b.Yaw,2,out _))throw new InvalidOperationException("Original parcel/road geometry rejected modern target: "+b.Id);
    }
    public static NeonMapBuildingVariantsBank.Assignment[] Select(Input input,IReadOnlyList<NeonMapBuildingVariantsBank.Template> templates)
    {
        if(input==null||Hash(input.Path)!=input.Sha256||Hash(Resource)!=input.Plan.previousBankSha256||Hash(Urban)!=input.Plan.urbanSha256)throw new InvalidOperationException("Modern migration inputs changed during native preparation.");
        var layout=NeonMapUrbanLayout.Shared;var bodies=new Dictionary<string,NeonMapUrbanLayout.Building>(StringComparer.Ordinal);
        foreach(var b in layout.Buildings)if(b.Placed)bodies.Add(b.Id,b);
        if(bodies.Count!=2595)throw new InvalidOperationException("Original 2595 map bodies changed.");
        var nextTemplates=new Dictionary<string,NeonMapBuildingVariantsBank.Template>(StringComparer.Ordinal);foreach(var t in templates)nextTemplates.Add(t.Id,t);
        var oldTemplates=new Dictionary<string,NeonMapBuildingVariantsBank.Template>(StringComparer.Ordinal);foreach(var t in input.Previous.Templates)oldTemplates.Add(t.Id,t);
        var approved=new Dictionary<string,ModelPin>(StringComparer.Ordinal);
        foreach(var p in input.Plan.approvedModernModels)
        {
            if(p==null||!p.modernStyleApproved||!nextTemplates.TryGetValue(p.id,out var t)||t.SourceSha256!=p.preparedSha256||t.OriginalSha256!=p.originalSha256)throw new InvalidOperationException("Modern source style/prepared-byte pin is missing.");
            approved.Add(p.id,p);
        }
        var prior=new Dictionary<string,NeonMapBuildingVariantsBank.Assignment>(StringComparer.Ordinal);
        foreach(var a in input.Previous.Assignments)
        {
            if(!bodies.TryGetValue(a.BuildingId,out var b)||!NeonMapBuildingVariants.Matches(a,b))throw new InvalidOperationException("Previous assignment lost its original exact pose.");
            prior.Add(a.BuildingId,a);
        }
        var result=new Dictionary<string,NeonMapBuildingVariantsBank.Assignment>(prior,StringComparer.Ordinal);var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var target in input.Plan.targets)
        {
            var a=target==null?null:target.original;
            if(a==null||!bodies.TryGetValue(a.BuildingId,out var b)||!seen.Add(a.BuildingId)||!NeonMapBuildingVariants.Matches(a,b)||!Same(a.Scale,1)||a.TemplateId!=target.newTemplateId||!approved.ContainsKey(target.newTemplateId)||!nextTemplates.TryGetValue(target.newTemplateId,out var t)||Array.IndexOf(t.Profiles,b.DistrictProfile)<0||ActiveFamily(b,prior)!=target.previousActiveFamily)
                throw new InvalidOperationException("Modern target, previous render family, approved profile or original pose changed.");
            RequireLiteralNativeEnvelope(t,b,Expanded(input.Plan));result[b.Id]=a;
        }
        var uses=new Dictionary<string,List<Vector2>>(StringComparer.Ordinal);foreach(var t in templates)uses.Add(t.Id,new List<Vector2>());
        var ordered=new List<NeonMapBuildingVariantsBank.Assignment>(result.Values);ordered.Sort((a,b)=>StringComparer.Ordinal.Compare(a.BuildingId,b.BuildingId));
        foreach(var a in ordered)
        {
            if(!nextTemplates.TryGetValue(a.TemplateId,out var t))throw new InvalidOperationException("Retained assignment template removed before a real replacement exists.");
            if(!seen.Contains(a.BuildingId))
            {
                // Existing assignments are copied unchanged, but their new
                // generation must still use the exact same prepared source.
                var old=oldTemplates[a.TemplateId];
                if(old.SourceSha256!=t.SourceSha256||old.OriginalSha256!=t.OriginalSha256||!Same(old.Size,t.Size)||!Same(old.BoundsCenter,t.BoundsCenter))throw new InvalidOperationException("Untargeted previous visual source changed.");
            }
            var b=bodies[a.BuildingId];var positions=uses[t.Id];if(positions.Count>=t.MaxInstances)throw new InvalidOperationException("Actual modern/retained family budget exceeded.");
            foreach(var p in positions)if((p-b.Center).sqrMagnitude<t.MinimumSameTypeDistance*t.MinimumSameTypeDistance)throw new InvalidOperationException("Actual family spacing failed.");
            positions.Add(b.Center);
        }
        return ordered.ToArray();
    }
}
#endif
