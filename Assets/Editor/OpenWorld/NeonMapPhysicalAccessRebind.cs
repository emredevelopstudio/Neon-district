#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

// Actual all-LOD pedestrian-band measurements and a deterministic exterior
// paving proposal. Body/road/POI transforms and feature identity/outer junction
// remain fixed. This only writes a fresh Tools report, never a bank or plan.
public static class NeonMapPhysicalAccessRebind
{
    [Serializable] public sealed class Row
    {
        public string id,buildingId,error;
        public bool measured,rebindRequired,proposalValid;
        public NeonMapParcelAccessGeometry.FrontRecord actual;
        public NeonMapParcelFrontageBuilder.AccessProof actualProposedClearance;
        public NeonMapParcelFrontageBank.Feature original,proposed;
    }
    [Serializable] public sealed class Report
    {
        public string utc,finishedUtc,candidatePath,candidateGeometrySha256,originalAccessPath,originalAccessSha256,error;
        public bool completed,validMeasurements,protectedInputsUnchanged,bankWrites=false,pavingAcceptance=false,WindowsOrInteriorsProven=false;
        public int measuredOwners,proposedRebinds,unavailableProposals;
        public List<Row> rows=new List<Row>();
    }
    static string Hash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static string Argument(string flag){var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,flag);return i<0||i+1>=args.Length?null:args[i+1];}
    public static void Run()
    {
        string candidate=Argument("-neon-physical-access-candidate"),output=Argument("-neon-physical-access-measure-output");
        if(EditorApplication.isPlaying||string.IsNullOrEmpty(candidate)||string.IsNullOrEmpty(output))throw new InvalidOperationException("Explicit candidate and fresh Tools measurement path required in Edit Mode");
        candidate=candidate.Replace('\\','/');output=Path.GetFullPath(output);string tools=Path.GetFullPath("Tools")+Path.DirectorySeparatorChar;
        if(!candidate.StartsWith("Assets/Art/NeonMapBuildingVariants/RealisticFormat2/Generations/",StringComparison.Ordinal)||!candidate.EndsWith("/Generated/Candidate.asset",StringComparison.Ordinal)||!output.StartsWith(tools,StringComparison.OrdinalIgnoreCase)||File.Exists(output))throw new InvalidOperationException("Actual immutable candidate and fresh Tools-only report required");
        var bank=AssetDatabase.LoadAssetAtPath<NeonMapBuildingVariantsBank>(candidate);NeonMapBuildingVariantsBake.ValidatePhysicalMeasurementCandidate(bank);
        string original=Path.GetFullPath(Path.Combine(bank.GenerationPath,bank.PhysicalOriginalAccessPlanRelativePath));
        if(Hash(original)!=bank.PhysicalOriginalAccessPlanSha256)throw new InvalidOperationException("Original complete walk plan changed");
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),candidatePath=candidate,candidateGeometrySha256=bank.GeometrySha256,originalAccessPath=original,originalAccessSha256=Hash(original)};
        var protectedFiles=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var path in new[]{candidate,original,"Assets/Resources/NeonMapBuildingVariants/Bank.asset","Assets/Resources/NeonMap/UrbanLayout.json","Assets/Resources/NeonMap/MasterPlan.txt"})protectedFiles.Add(path,Hash(path));
        try
        {
            var source=JsonUtility.FromJson<NeonMapParcelFrontageBank.Plan>(File.ReadAllText(original));
            using(NeonMapBuildingVariants.UseAuditCandidate(bank))
            {
                var bodies=new Dictionary<string,NeonMapUrbanLayout.Building>(StringComparer.Ordinal);foreach(var b in NeonMapUrbanLayout.Shared.Buildings)if(b.Placed)bodies.Add(b.Id,b);
                foreach(var feature in source.features)
                {
                    if(feature.kind!="doorstep-apron")continue;
                    var row=new Row{id=feature.id,buildingId=feature.buildingId,original=feature};report.rows.Add(row);
                    if(!bodies.TryGetValue(feature.buildingId,out var owner)||owner.ParcelId!=feature.parcelId)throw new InvalidOperationException("Original frontage owner missing: "+feature.id);
                    row.error=NeonMapParcelAccessGeometry.MeasurePhysicalFront(owner,feature,out var front);row.actual=front;
                    row.measured=front!=null&&float.IsFinite(front.actualClearanceBandFront)&&front.clearanceBandWitnessVertices>0;
                    if(!row.measured)throw new InvalidOperationException("Actual complete model-front measurement unavailable: "+feature.id+" / "+row.error);
                    report.measuredOwners++;float inner=Vector2.Dot(feature.center-owner.Center,owner.Front)-feature.size.y*.5f;
                    float minimum=front.actualClearanceBandFront+.22f;row.rebindRequired=inner<minimum||inner-front.actualClearanceBandFront>.35f;
                    var proposed=JsonUtility.FromJson<NeonMapParcelFrontageBank.Feature>(JsonUtility.ToJson(feature));
                    if(row.rebindRequired)
                    {
                        var right=new Vector2(owner.Front.y,-owner.Front.x);float outer=Vector2.Dot(feature.center-owner.Center,owner.Front)+feature.size.y*.5f;
                        float lateral=Vector2.Dot(feature.center-owner.Center,right);float depth=outer-minimum;
                        if(!float.IsFinite(depth)||depth<.5f||Mathf.Abs(feature.yaw-owner.Yaw)>.0001f){row.error="Actual source reaches the fixed outer walk junction, or original feature is not owner-aligned; no automatic paving solution";report.unavailableProposals++;continue;}
                        proposed.size=new Vector2(feature.size.x,depth);proposed.center=owner.Center+right*lateral+owner.Front*((outer+minimum)*.5f);
                    }
                    row.proposed=proposed;
                    row.error=NeonMapParcelFrontageBuilder.AccessFootprintClear(NeonMapUrbanLayout.Shared,proposed,.18f,out var proposedClearance);row.actualProposedClearance=proposedClearance;
                    row.proposalValid=row.error==null;
                    if(row.proposalValid&&row.rebindRequired)report.proposedRebinds++;
                    if(!row.proposalValid)report.unavailableProposals++;
                }
            }
            report.completed=true;report.validMeasurements=report.rows.Count>0&&report.measuredOwners==report.rows.Count;
        }
        catch(Exception error){report.error=error.ToString();report.completed=false;report.validMeasurements=false;Debug.LogException(error);}
        finally
        {
            report.protectedInputsUnchanged=true;foreach(var p in protectedFiles)if(Hash(p.Key)!=p.Value)report.protectedInputsUnchanged=false;
            try{NeonMapBuildingVariantsBake.ValidatePhysicalMeasurementCandidate(bank);}catch(Exception error){report.protectedInputsUnchanged=false;report.error=(report.error??"")+error;}
            report.validMeasurements&=report.protectedInputsUnchanged;report.finishedUtc=DateTime.UtcNow.ToString("o");Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,JsonUtility.ToJson(report,true));
        }
        // A real missing paving solution remains recorded and fails; the source
        // model/road is never moved to make the test look successful.
        bool passed=report.completed&&report.validMeasurements&&report.unavailableProposals==0;
        if(Application.isBatchMode)EditorApplication.Exit(passed?0:1);else if(!passed)throw new InvalidOperationException(report.error??"One or more actual frontages need an explicitly authored solution");
    }
}
#endif
