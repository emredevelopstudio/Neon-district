#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// Deterministic parcel infill for the actual newly reviewed modern city.
// It adds no public roads and never substitutes nominal boxes for the
// measured all-LOD source footprint. Existing native face/plant guards decide
// what can be published, independently of these placement proposals.
public static class NeonReferenceFreshFrontages
{
    const string Root="Tools/WorldExpansionDelivery20261116";
    const string Source="Assets/Editor/WorldExpansionDelivery20261116/NeonReferenceFreshFrontages.cs";
    const string ParcelProof="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Karten-Neubau-Bauflaechen-Pruefung.json";
    [Serializable] sealed class Header{public string payloadSha256;}
    [Serializable] sealed class Result
    {
        public string utc,planPath,planSha256,sourceSha256,mapSha256,buildingSha256,error;
        public int placedBuildings,proposals,pavingProposals,parkingProposals,plantedProposals,acceptedFeatures,plants;
        public bool completed,passed,actualRoadFaceReview,published,windowsTested=false,fpsMeasured=false;
        public Dictionary<string,int> rejectionCounts=new Dictionary<string,int>();
    }
    public static void Run()
    {
        try{Bake();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void Bake()
    {
        NeonMapEditorProjectGuard.Require();NeonReferenceRelayoutMigration.RequireFreshUrban();
        bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;var result=new Result{utc=DateTime.UtcNow.ToString("o"),sourceSha256=NeonReferenceRelayoutMigration.Hash(Source)};Directory.CreateDirectory(Root);
        string generation=Root+"/Frontages-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff")+"-"+Guid.NewGuid().ToString("N").Substring(0,8);Directory.CreateDirectory(generation);
        try
        {
            NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;
            var u=NeonMapUrbanLayout.Shared;NeonMapBuildingVariants.Prepare();result.mapSha256=u.MapSha256;result.buildingSha256=u.BuildingSha256;
            var features=new List<NeonMapParcelFrontageBank.Feature>();var occupied=new Dictionary<Vector2Int,List<Vector2[]>>();
            var shrub=Resources.Load<NeonForestBank>("NeonForest/Bank");if(shrub==null||shrub.shrubs==null||shrub.shrubsMiddle==null)throw new InvalidOperationException("Installed actual shrub sources required");
            float shrubRadius=0;foreach(var part in shrub.shrubs.Concat(shrub.shrubsMiddle)){var bounds=NeonMapParcelFrontageBuilder.ActualBounds(part.mesh);shrubRadius=Mathf.Max(shrubRadius,Mathf.Abs(bounds.min.x),Mathf.Abs(bounds.max.x),Mathf.Abs(bounds.min.z),Mathf.Abs(bounds.max.z));}
            const float plantHeight=.38f;float bedWidth=Mathf.Max(2.4f,2*shrubRadius*plantHeight+.4f);
            bool Clear(NeonMapParcelFrontageBank.Feature f)
            {
                var polygon=NeonMapParcelFrontageBuilder.Rectangle(f.center,f.size,f.yaw,.2f);var cell=new Vector2Int(Mathf.FloorToInt(f.center.x/64),Mathf.FloorToInt(f.center.y/64));
                for(int x=cell.x-1;x<=cell.x+1;x++)for(int z=cell.y-1;z<=cell.y+1;z++)if(occupied.TryGetValue(new Vector2Int(x,z),out var old))foreach(var p in old)if(NeonMapParcelFrontageBuilder.Overlap(polygon,p))return false;
                if(NeonMapParcelFrontageBuilder.FootprintClear(u,f.center,f.size,f.yaw,f.parcelId,.22f)!=null)return false;
                if(!occupied.TryGetValue(cell,out var list))occupied.Add(cell,list=new List<Vector2[]>());list.Add(polygon);return true;
            }
            foreach(var b in u.Buildings.Where(v=>v.Placed).OrderBy(v=>v.Id,StringComparer.Ordinal))
            {
                result.placedBuildings++;if(!u.TryGet(b.ParcelId,out var parcel))throw new InvalidOperationException("Current parcel missing");var actual=NeonMapBuildingPhysicalEnvelope.For(b);
                int count=0;bool industrial=parcel.AreaName.Contains("Industrie")||parcel.AreaName.Contains("Hafen")||parcel.AreaName.Contains("Logistik")||parcel.AreaName.Contains("Gewerbe");
                // The first candidates face the same road as the actual
                // building, then try its side/rear yards. Each is wholly free
                // of every actual building, ROW, protected yard and prior bed.
                for(int side=0;side<4&&count<3;side++)
                {
                    Vector2 direction=side==0?actual.Front:side==1?actual.Right:side==2?-actual.Right:-actual.Front;
                    float yaw=b.Yaw+(side==1?90:side==2?-90:side==3?180:0),half=(side==0||side==3?actual.Size.y:actual.Size.x)*.5f;
                    string[] kinds=industrial?new[]{"parking-court","planted-bed","entry-paving"}:new[]{"planted-bed","parking-court","entry-paving"};
                    foreach(string kind in kinds)
                    {
                        Vector2 size=kind=="parking-court"?new Vector2(6,8):kind=="planted-bed"?new Vector2(Mathf.Max(3.2f,bedWidth),bedWidth):new Vector2(3.2f,2.8f);
                        var center=actual.Center+direction*(half+b.FootprintMargin+1.0f+size.y*.5f);
                        var f=new NeonMapParcelFrontageBank.Feature{id=b.Id+"/expanded-city-"+side+"-"+kind,parcelId=b.ParcelId,buildingId=b.Id,quarter=parcel.AreaName,kind=kind,center=center,size=size,yaw=yaw};
                        if(!Clear(f))continue;
                        if(kind=="planted-bed"){f.plants=new[]{new NeonMapParcelFrontageBank.Plant{position=center,height=plantHeight,yaw=(b.PaletteSeed&0x7fffffff)%360}};result.plantedProposals++;}
                        else if(kind=="parking-court")result.parkingProposals++;else result.pavingProposals++;
                        features.Add(f);count++;break;
                    }
                }
            }
            if(features.Count==0||result.plantedProposals==0)throw new InvalidOperationException("No genuinely free native parcel frontage/plant proposals");
            result.proposals=features.Count;result.planPath=NeonReferenceRelayoutMigration.Arg("-neon-parcel-decor-plan")??generation+"/Fresh-Modern-City.UNAPPROVED.plan.json";
            string absolutePlan=Path.GetFullPath(result.planPath),ownedRoot=Path.GetFullPath(Root)+Path.DirectorySeparatorChar;
            if(!absolutePlan.StartsWith(ownedRoot,StringComparison.OrdinalIgnoreCase)||File.Exists(absolutePlan))throw new InvalidOperationException("A fresh plan output within the owned world-expansion directory is required");
            Directory.CreateDirectory(Path.GetDirectoryName(absolutePlan));
            var plan=new NeonMapParcelFrontageBank.Plan{format=1,policyVersion=1,approvedForRuntime=false,features=features.ToArray(),pins=new NeonMapParcelFrontageBank.Pins{urbanFileSha256=NeonReferenceRelayoutMigration.Hash(NeonMapUrbanLayout.ReviewedBakeAsset),urbanPayloadSha256=JsonUtility.FromJson<Header>(File.ReadAllText(NeonMapUrbanLayout.ReviewedBakeAsset)).payloadSha256,parcelAuditSha256=NeonReferenceRelayoutMigration.Hash(ParcelProof),mapSha256=u.MapSha256,parcelGeometrySha256=u.GeometrySha256,buildingSha256=u.BuildingSha256,externalBankSha256=u.ExternalBankSha256,roadBindingsSha256=NeonReferenceRelayoutMigration.Hash("Assets/Resources/NeonMap/ExactRoadBindings.json"),visualReplacementGeometrySha256=NeonMapBuildingVariants.SelectedGeometryHash}};
            File.WriteAllText(result.planPath,JsonUtility.ToJson(plan,true),new UTF8Encoding(false));result.planSha256=NeonReferenceRelayoutMigration.Hash(result.planPath);
            // The unchanged producer requires its explicit CLI plan binding.
            // Split invocation keeps the native generator and face review
            // independently rerunnable without mutating process arguments.
            result.completed=result.passed=true;File.WriteAllText(Root+"/Current-Frontage-Plan.json",JsonUtility.ToJson(result,true),new UTF8Encoding(false));
        }
        catch(Exception e){result.error=e.ToString();throw;}
        finally{NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;File.WriteAllText(generation+"/Generation-Result.json",JsonUtility.ToJson(result,true),new UTF8Encoding(false));}
    }
}
#endif
