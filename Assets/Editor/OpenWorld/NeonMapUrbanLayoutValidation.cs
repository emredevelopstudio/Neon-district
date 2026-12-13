#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

// Parcel/source validation only. Real mesh/collider, vehicle and FPS tests are
// deliberately separate; this report cannot approve a production build.
public static class NeonMapUrbanLayoutValidation
{
    const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau";
    [Serializable] public sealed class Shape {public Vector2[] points;}
    [Serializable] public sealed class Parcel
    {
        public string id,area;public Rect originalMapRect;public int chunkX,chunkZ;public bool playable,streamsChunk;
        public double originalArea,urbanArea,buildableArea;public List<Shape> buildableParts=new List<Shape>();public List<string> exclusions=new List<string>();
    }
    [Serializable] public sealed class Building
    {public string id,parcelId,sourceAssetId,unplacedReason,districtProfile;public Vector2 center,size,front;public float yaw,height;public int chunkX,chunkZ;public bool placed,externalModel;}
    [Serializable] public sealed class Report
    {
        public string utc,mapShaBefore,mapShaAfter,geometrySha256,profileHash,externalBankSha256,externalSourceManifestHash;
        public string scope="Existing map Blocks intersected with actual urban triangles minus native ROW, original map water/river/pier masks, four functional properties, visible original circuit/access corridors and prior map painter ownership. Mixed district-specific City40/50 PBR high-rises/offices/halls/housing plus a targeted licensed external residential/infill share, retaining original external meshes/UVs and3LODs. Up to two bodies per exact map rectangle with measured separation; no old250m/1km placements. Source/parcel validation only; actual mesh/collider, access/vehicle and FPS remain separate.";
        public bool sourceAndParcelPass,actualMeshColliderPass=false,actualVehicleDrivePassed=false,productionApproval=false;
        public int nativeLines,sourceReferences,visibleReferences,urbanAreas,rawMapBlocks,usableParcels,excludedParcels,fragments,plannedBuildings,unplacedBuildings,sourceRectsMoved,legacyPublicSites,externalModels,districtPbrModels,tallModels,industrialModels;
        public double rawArea,urbanArea,buildableArea;
        public List<Parcel> parcels=new List<Parcel>();public List<Building> buildings=new List<Building>();public List<string> failures=new List<string>();
    }
    public static void Run(){try{var report=Export();if(Application.isBatchMode)EditorApplication.Exit(report.sourceAndParcelPass?0:1);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static Report Export()
    {
        bool force=NeonExactRoadWorld.AuditForce;var report=new Report{utc=DateTime.UtcNow.ToString("o"),mapShaBefore=Hash("Assets/Resources/NeonMap/MasterPlan.txt")};Directory.CreateDirectory(Folder);
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();NeonMapUrbanLayout.Prepare();var layout=NeonMapUrbanLayout.Shared;var plan=NeonMasterPlan.Load();
            if(NeonReferenceWorldRevision.Enabled)report.scope="Reference-world v3: current map parcels clipped against actual roads, sidewalks, waters, protected POIs and original track corridors. Up to six full-scale modern source models per parcel, finite per-family budgets and spacing. All instances reference measured three-LOD real assets. No old same-ID placement approval is inherited. Actual mesh/collider, vehicle and FPS checks remain separate.";
            report.geometrySha256=layout.GeometrySha256;report.profileHash=NeonExactRoadProfiles.CurrentProfileHash;report.nativeLines=layout.NativeLines;report.sourceReferences=NeonMapRoadReferences.All.Count;report.visibleReferences=NeonMapRoadReferences.Visible.Count;report.externalBankSha256=layout.ExternalBankSha256;report.externalSourceManifestHash=layout.ExternalSourceManifestHash;
            report.urbanAreas=layout.UrbanFills;report.rawMapBlocks=layout.RawBlockCount;report.usableParcels=layout.UsableParcels;report.excludedParcels=layout.ExcludedParcels;report.fragments=layout.FragmentCount;report.rawArea=layout.RawBlockArea;report.urbanArea=layout.UrbanClippedArea;report.buildableArea=layout.BuildableArea;
            if(NeonExactBuildingLayout.Enabled)report.failures.Add("Legacy building reconciler is enabled in map rebuild mode");
            if(report.nativeLines!=plan.Lines.Count)report.failures.Add("Native source components were omitted or extra road components appeared");
            if(report.sourceReferences!=9||report.visibleReferences!=4)report.failures.Add("Original large-map reference visibility differs from nine sources/four visible records");
            for(int z=4;z<=5;z++)for(int x=4;x<=5;x++)report.legacyPublicSites+=NeonCityBuildings.GetSites(x,z).Count;
            if(report.legacyPublicSites!=0)report.failures.Add("Old250m public city sites still emit in map mode");
            foreach(var p in layout.Parcels)
            {
                var raw=plan.Blocks[p.MapCell][p.SourceIndex];if(raw.rect!=p.OriginalMapRect)report.sourceRectsMoved++;
                var item=new Parcel{id=p.Id,area=p.AreaName,originalMapRect=p.OriginalMapRect,chunkX=p.ChunkX,chunkZ=p.ChunkZ,playable=p.Playable,streamsChunk=p.StreamsChunk,originalArea=p.OriginalArea,urbanArea=p.UrbanArea,buildableArea=p.BuildableArea};
                foreach(var polygon in p.BuildableParts)
                {
                    item.buildableParts.Add(new Shape{points=polygon});foreach(var v in polygon)
                        if(v.x<p.OriginalMapRect.xMin-.002f||v.x>p.OriginalMapRect.xMax+.002f||v.y<p.OriginalMapRect.yMin-.002f||v.y>p.OriginalMapRect.yMax+.002f)report.failures.Add(p.Id+": cut fragment escaped its exact map rectangle");
                }
                foreach(string reason in p.ExclusionSources)item.exclusions.Add(reason);report.parcels.Add(item);
            }
            foreach(var b in layout.Buildings)
            {
                report.buildings.Add(new Building{id=b.Id,parcelId=b.ParcelId,sourceAssetId=b.SourceAssetId,center=b.Center,size=b.Size,front=b.Front,yaw=b.Yaw,height=b.Height,chunkX=b.ChunkX,chunkZ=b.ChunkZ,placed=b.Placed,unplacedReason=b.UnplacedReason,districtProfile=b.DistrictProfile,externalModel=b.ExternalModel});
                if(!b.Placed){report.unplacedBuildings++;continue;}report.plannedBuildings++;
                if(b.ExternalModel)report.externalModels++;else report.districtPbrModels++;if(b.Height>=45)report.tallModels++;if(b.DistrictProfile!=null&&b.DistrictProfile.StartsWith("industry",StringComparison.Ordinal))report.industrialModels++;
                if(string.IsNullOrEmpty(b.SourceAssetId))report.failures.Add(b.Id+": existing asset/style provenance missing");
                if(NeonReferenceWorldRevision.Enabled&&(!b.ExternalModel||b.SourceAssetId=="old_european_house"||b.SourceAssetId=="compact_factory_freepoly"||b.UniformScale!=1))report.failures.Add(b.Id+": reference policy requires a full-scale modern source model");
                if(!layout.ContainsFootprint(b.ParcelId,b.Center,b.Size,b.Yaw,b.FootprintMargin-.001f))report.failures.Add(b.Id+": original metadata footprint plus separation margin escaped the real cut parcel");
                var actual=NeonMapBuildingPhysicalEnvelope.For(b);if(actual.Shared&&!layout.ContainsFootprint(b.ParcelId,actual.Center,actual.Size,b.Yaw))report.failures.Add(b.Id+": complete actual physical source escaped the original clipped parcel");
            }
            if(report.sourceRectsMoved!=0)report.failures.Add("Existing map rectangles moved: "+report.sourceRectsMoved);
            if(NeonMapExternalBuildingBank.Load()==null||layout.PaletteSize<3)report.failures.Add("Real licensed external building bank incomplete");
        }
        finally
        {
            NeonExactRoadWorld.AuditForce=force;report.mapShaAfter=Hash("Assets/Resources/NeonMap/MasterPlan.txt");if(report.mapShaAfter!=report.mapShaBefore)report.failures.Add("Map source changed during parcel inventory");
            report.sourceAndParcelPass=report.failures.Count==0;
            File.WriteAllText(Path.Combine(Folder,"Karten-Neubau-Bauflaechen-Pruefung.json"),JsonUtility.ToJson(report,true),new UTF8Encoding(false));
            var text=new StringBuilder();text.AppendLine("Kartenbasierter Welt-Neuaufbau: Quellen und Bauflächen");text.AppendLine("UTC: "+report.utc);text.AppendLine("Originalstraßen: "+report.nativeLines+"; Referenzen Quelle/sichtbar: "+report.sourceReferences+"/"+report.visibleReferences+"; urban-Flächen: "+report.urbanAreas);
            text.AppendLine("Bestehende Karten-Rects: "+report.rawMapBlocks+"; unverändert/verschoben: "+(report.rawMapBlocks-report.sourceRectsMoved)+"/"+report.sourceRectsMoved+"; nutzbare/vollständig maskierte Parzellen: "+report.usableParcels+"/"+report.excludedParcels+"; echte freie Teilflächen: "+report.fragments);
            text.AppendLine("Kartenrohfläche/urban beschnitten/verbleibend m²: "+report.rawArea+"/"+report.urbanArea+"/"+report.buildableArea+"; geplante echte lizenzierte Gebäudemodelle: "+report.plannedBuildings+"; vollständig maskierte/zu schmale offene Restflächen explizit: "+report.unplacedBuildings);
            text.AppendLine("Alter250m-Standortbestand als öffentliche GetSites: "+report.legacyPublicSites+". Reale externe Modellbank: "+report.externalBankSha256+"; gezielter Wohn-/Innenstadtanteil zusätzlich zur differenzierten PBR-Stadt-/Industriepalette; keine eigenen Straßen.");text.AppendLine("Quellen/Parzellenprüfung bestanden: "+report.sourceAndParcelPass+". Tatsächliche Mesh-/Collider-, Zufahrts-/Fahr- und FPS-Prüfung separat; keine Buildfreigabe.");foreach(string failure in report.failures)text.AppendLine("FEHLER | "+failure);
            text.AppendLine("Mischung: lizenzierte externe Modelle "+report.externalModels+"; differenzierte PBR-Bestandsarchitektur "+report.districtPbrModels+"; Hochhäuser>=45m "+report.tallModels+"; Industrieprofile "+report.industrialModels+".");
            File.WriteAllText(Path.Combine(Folder,"Karten-Neubau-Bauflaechen-Pruefung.txt"),text.ToString(),new UTF8Encoding(false));
        }
        Debug.Log("MAP URBAN PARCEL "+(report.sourceAndParcelPass?"PASS":"FAIL")+" mapRects="+report.rawMapBlocks+" usable="+report.usableParcels+" planned="+report.plannedBuildings+" unplaced="+report.unplacedBuildings+"; actual mesh/vehicle/FPS still separate");return report;
    }
    static string Hash(string path){using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
}
#endif
