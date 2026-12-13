using System;
using System.Collections.Generic;
using UnityEngine;

// Separate opt-in walk-up camera contract. Original street selection/160m
// remains verbatim in RealBuildings.cs; no road or camera is invented for it.
public sealed partial class NeonRealBuildingQaInput
{
    public const string CourtyardKind="native-courtyard";
    public sealed class CourtyardSurface
    {
        public NeonMapParcelFrontageBank bank;
        public NeonMapParcelFrontageBank.Feature feature;
        public Mesh mesh;public int triangle;public Vector3 point;
    }
    public static bool TrySupportedCase(NeonEuropeanRoadNetwork.Network network,NeonMapUrbanLayout.Building b,NeonMapBuildingVariantsBank.Template template,NeonMapBuildingVariantsBank.Assignment assignment,out Case item,out float score)
    {
        if(TryRoadCase(network,b,template,assignment,out item,out score))return true;
        return TryCourtyardCase(network,b,template,assignment,Resources.Load<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.ResourcePath),out item,out score);
    }
    public static bool CurrentCourtyardBank(NeonMapParcelFrontageBank bank)
    {
        if(bank==null||!bank.approvedForRuntime||bank.format!=NeonMapParcelFrontageBank.Format||bank.reviewedLoadingCourts==null||bank.reviewedLoadingCourts.Length==0||bank.paving==null||bank.geometrySha256==null||bank.geometrySha256.Length!=64)return false;
        NeonMapBuildingVariants.Prepare();var layout=NeonMapUrbanLayout.Shared;
        string producers=NeonMapParcelFrontageBank.CurrentProducerPins(out string terrainProducer);
        return NeonMapParcelFrontageBank.MatchesVisualGeometry(bank,NeonMapBuildingVariants.SelectedGeometryHash)&&bank.mapSha256==layout.MapSha256&&bank.parcelGeometrySha256==layout.GeometrySha256&&bank.buildingSha256==layout.BuildingSha256&&bank.externalBankSha256==layout.ExternalBankSha256&&bank.profileHash==NeonExactRoadProfiles.CurrentProfileHash&&bank.terrainGeometrySha256==NeonExactMapTerrain.SourceGeometryHash&&bank.terrainPolicyId==NeonExactMapTerrain.PolicyId&&bank.terrainProducerSha256==terrainProducer&&bank.urbanProducerPinsSha256==producers;
    }
    public static bool TryCourtyardCase(NeonEuropeanRoadNetwork.Network network,NeonMapUrbanLayout.Building b,NeonMapBuildingVariantsBank.Template template,NeonMapBuildingVariantsBank.Assignment assignment,NeonMapParcelFrontageBank bank,out Case item,out float score)
    {
        item=null;score=float.PositiveInfinity;
        if(b==null||template==null||assignment==null||!CurrentCourtyardBank(bank)||!TryCourtyardSurface(bank,b,out var surface))return false;
        if(!TrySameCellStreetSetup(network,b,out var lane,out var roadPoint,out var forward,out float station,out score))return false;
        float ground=Ground(b);
        var facade=new Vector3(b.Center.x,ground,b.Center.y)+Quaternion.Euler(0,b.Yaw,0)*(new Vector3(template.BoundsCenter.x,0,template.BoundsCenter.z)+template.Front*(template.Size.z*.45f))*assignment.Scale;
        item=new Case{buildingId=b.Id,templateId=template.Id,nameDe=template.NameDe,laneId=lane.Id,roadSourceId=lane.Road.SourceId,originalCenter=b.Center,originalSize=b.Size,originalFront=b.Front,originalYaw=b.Yaw,originalHeight=b.Height,originalUniformScale=b.UniformScale,scale=assignment.Scale,originalBits=OriginalBits(b,assignment.Scale),chunkX=b.ChunkX,chunkZ=b.ChunkZ,station=station,roadPoint=roadPoint,roadPointBits=PointBits(roadPoint),roadForward=forward,
            viewKind=CourtyardKind,courtyardFeatureId=surface.feature.id,frontageGeometrySha256=bank.geometrySha256,pavingMeshName=surface.mesh.name,cameraSurfacePoint=surface.point,cameraSurfacePointBits=PointBits(surface.point),cameraEye=surface.point+Vector3.up*1.7f,cameraTarget=facade+Vector3.up*Mathf.Clamp(template.Size.y*assignment.Scale*.28f,2,8),
            // A courtyard camera is explicitly NOT a lane station.
            cameraStation=-1,cameraRoadPoint=Vector3.zero,cameraRoadPointBits=PointBits(Vector3.zero)};
        return true;
    }
    static bool TrySameCellStreetSetup(NeonEuropeanRoadNetwork.Network network,NeonMapUrbanLayout.Building b,out NeonEuropeanRoadNetwork.Lane lane,out Vector3 point,out Vector3 forward,out float station,out float score)
    {
        lane=null;point=forward=Vector3.zero;station=0;score=float.PositiveInfinity;float ground=Ground(b);
        var nativeIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var source in NeonExactRoadLayout.Shared.Lines)if(source.Class!=NeonMasterPlan.RoadClass.Motorway&&source.Class!=NeonMasterPlan.RoadClass.Track&&source.SourceKind!="clover")nativeIds.Add(source.Id);
        foreach(var candidate in network.Lanes)
        {
            if(candidate.Road.Kind!=NeonEuropeanRoadNetwork.RoadKind.Street||!nativeIds.Contains(candidate.Road.SourceId))continue;
            float offset=0;
            for(int i=1;i<candidate.Points.Count;i++)
            {
                var a=candidate.Points[i-1];var d=candidate.Points[i]-a;float length=d.magnitude;if(length<=0)continue;
                var dxz=new Vector2(d.x,d.z);float square=dxz.sqrMagnitude;float t=square>0?Mathf.Clamp01(Vector2.Dot(b.Center-new Vector2(a.x,a.z),dxz)/square):0;
                var p=Vector3.Lerp(a,candidate.Points[i],t);float at=offset+length*t;offset+=length;
                if(at<4||Mathf.Abs(p.y-ground)>6||NeonMapGrassSurface.RawCell(new Vector2(p.x,p.z))!=new Vector2Int(b.ChunkX,b.ChunkZ))continue;
                float distance=(new Vector2(p.x,p.z)-b.Center).sqrMagnitude;
                if(distance>=score)continue;var tangent=d;tangent.y=0;if(tangent.sqrMagnitude<.01f)continue;tangent.Normalize();
                lane=candidate;point=p;forward=tangent;station=at;score=distance;
            }
        }
        return lane!=null;
    }
    public static bool TryCourtyardSurface(NeonMapParcelFrontageBank bank,NeonMapUrbanLayout.Building b,out CourtyardSurface surface)
    {
        surface=null;if(b==null||!CurrentCourtyardBank(bank))return false;
        var features=new List<NeonMapParcelFrontageBank.Feature>(bank.reviewedLoadingCourts);features.Sort((a,z)=>string.CompareOrdinal(a?.id,z?.id));
        foreach(var f in features)
        {
            if(f==null||f.kind!="loading-court"||f.buildingId!=b.Id||f.parcelId!=b.ParcelId||f.id==null||!f.id.StartsWith(b.Id+"/",StringComparison.Ordinal)||f.size.x<2||f.size.y<2||f.plants==null||f.plants.Length!=0||Bits(f.yaw)!=Bits(b.Yaw)||Vector2.Dot(f.center-b.Center,b.Front)<=1)continue;
            foreach(var tile in bank.tiles)
            {
                if(tile.chunkX!=b.ChunkX||tile.chunkZ!=b.ChunkZ||tile.paving==null||!tile.paving.isReadable)continue;
                var vertices=tile.paving.vertices;var triangles=tile.paving.triangles;
                if(!PavingPoint(vertices,triangles,f.center,out var point,out int triangle))continue;
                bool complete=true;
                foreach(var offset in new[]{new Vector2(.32f,0),new Vector2(-.32f,0),new Vector2(0,.32f),new Vector2(0,-.32f)})
                    if(!PavingPoint(vertices,triangles,f.center+offset,out var edge,out _)||Mathf.Abs(edge.y-point.y)>.08f){complete=false;break;}
                if(!complete)continue;
                surface=new CourtyardSurface{bank=bank,feature=f,mesh=tile.paving,triangle=triangle,point=point};return true;
            }
        }
        return false;
    }
    static bool PavingPoint(Vector3[] vertices,int[] triangles,Vector2 point,out Vector3 result,out int triangle)
    {
        result=default;triangle=-1;
        for(int i=0;i+2<triangles.Length;i+=3)
        {
            var a=vertices[triangles[i]];var b=vertices[triangles[i+1]];var c=vertices[triangles[i+2]];
            double bx=(double)b.x-a.x,bz=(double)b.z-a.z,cx=(double)c.x-a.x,cz=(double)c.z-a.z,px=(double)point.x-a.x,pz=(double)point.y-a.z;
            double determinant=bx*cz-bz*cx;if(determinant==0)continue;
            double u=(px*cz-pz*cx)/determinant,v=(bx*pz-bz*px)/determinant;
            if(u<0||v<0||u+v>1||Vector3.Cross(b-a,c-a).y<=0)continue;
            result=new Vector3(point.x,(float)(a.y+((double)b.y-a.y)*u+((double)c.y-a.y)*v),point.y);triangle=i/3;return true;
        }
        return false;
    }
    public static bool TryResolveCourtyard(NeonMapUrbanLayout.Building b,Case item,out CourtyardSurface surface)
    {
        surface=null;var bank=Resources.Load<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.ResourcePath);
        if(item==null||item.viewKind!=CourtyardKind||!TryCourtyardSurface(bank,b,out surface))return false;
        return item.frontageGeometrySha256==bank.geometrySha256&&item.courtyardFeatureId==surface.feature.id&&item.pavingMeshName==surface.mesh.name&&Same(item.cameraSurfacePointBits,PointBits(surface.point))&&Same(PointBits(item.cameraSurfacePoint),PointBits(surface.point));
    }
    public static bool TryTerrainSupport(Vector3 point,Transform actualChunk,out RaycastHit support)
    {
        support=default;
        if(actualChunk==null||!actualChunk.gameObject.activeInHierarchy||NeonExactMapTerrain.CoverAt(point.x,point.z)==NeonExactMapTerrain.Cover.Water||!NeonMapGrassSurface.TryOwner(new Vector2(point.x,point.z),out var owner)||!NeonMapGrassSurface.OwnerReady(owner)||!owner.IsChildOf(actualChunk))return false;
        foreach(var hit in Physics.RaycastAll(point+Vector3.up*.25f,Vector3.down,.55f,~0,QueryTriggerInteraction.Ignore))
        {
            float gap=point.y-hit.point.y;
            if(hit.collider is MeshCollider collider&&NeonMapGrassSurface.IsTerrainCollider(collider)&&collider.enabled&&collider.gameObject.activeInHierarchy&&collider.transform.IsChildOf(owner)&&hit.normal.y>.8f&&gap>=0&&gap<=.025f)
            {support=hit;return true;}
        }
        return false;
    }
    public static bool CourtyardHeadroomClear(Vector3 point)=>!Physics.CheckCapsule(point+Vector3.up*.4f,point+Vector3.up*1.85f,.3f,~0,QueryTriggerInteraction.Ignore);
}
