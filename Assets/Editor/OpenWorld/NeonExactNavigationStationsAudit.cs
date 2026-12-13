#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Called after the real production graph build. This is station/source
// coverage evidence only, never a topology/vehicle/collision acceptance.
public static class NeonExactNavigationStationsAudit
{
    [Serializable] sealed class Row
    {public string sourceId;public double lengthMetres,coveredMetres,minimumPartMetres;public int parts,receivedCuts,coalescedCuts;public bool startBitsPreserved,endBitsPreserved;}
    [Serializable] sealed class Report
    {public string utc;public bool positiveSourcePartitions,physicalVehicleDrive=false;public int sources,nativeSources;public List<Row> rows=new List<Row>();public List<string> failures=new List<string>();}
    public static void Export()
    {
        var report=new Report{utc=DateTime.UtcNow.ToString("o")};
        foreach(var r in NeonEuropeanRoadNetwork.LastStationPartitions)
        {
            report.sources++;if(r.SourceId.StartsWith("map:",StringComparison.Ordinal))report.nativeSources++;
            report.rows.Add(new Row{sourceId=r.SourceId,lengthMetres=r.LengthMetres,coveredMetres=r.CoveredMetres,minimumPartMetres=r.MinimumPartMetres,parts=r.Parts,receivedCuts=r.ReceivedCuts,coalescedCuts=r.CoalescedCuts,startBitsPreserved=r.StartBitsPreserved,endBitsPreserved=r.EndBitsPreserved});
            if(r.Parts<1||r.MinimumPartMetres<=0||!r.StartBitsPreserved||!r.EndBitsPreserved||Math.Abs(r.CoveredMetres-r.LengthMetres)>.0000001)report.failures.Add(r.SourceId+": positive full-source interval/endpoint invariant failed");
        }
        if(NeonMapRebuildMode.Enabled&&NeonReferenceWorldRevision.Enabled)
        {
            var observed=new HashSet<string>(StringComparer.Ordinal);var native=new HashSet<string>(StringComparer.Ordinal);
            foreach(var row in report.rows){if(!observed.Add(row.sourceId))report.failures.Add("Duplicate partition source: "+row.sourceId);if(row.sourceId.StartsWith("map:",StringComparison.Ordinal))native.Add(row.sourceId);}
            try{NeonReferenceRoadSourceInventory.RequireObserved(observed,native);}catch(Exception e){report.failures.Add(e.Message);}
        }
        else if(NeonMapRebuildMode.Enabled&&(report.sources!=291||report.nativeSources!=275))report.failures.Add("Expected all291 actual sources, including275 native originals; no source can silently disappear during partitioning");
        report.positiveSourcePartitions=report.sources>0&&report.failures.Count==0;
        const string folder="Projektmaterial/Strassenausbau/ExakteKarte/Navigation";Directory.CreateDirectory(folder);
        File.WriteAllText(folder+"/Quellstationen-Vollstaendigkeit.json",JsonUtility.ToJson(report,true));
        if(!report.positiveSourcePartitions)throw new InvalidOperationException("Navigation source station coverage failed; see measured partition report");
        Debug.Log("EXACT NAV SOURCE STATIONS PASS sources="+report.sources+" native="+report.nativeSources+"; all positive partitions cover original endpoints; no driving/topology acceptance");
    }
}
#endif
