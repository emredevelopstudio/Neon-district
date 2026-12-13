#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public static class NeonMapRoadReferenceAudit
{
    [Serializable] sealed class ReferenceRecord
    {public string id,source;public bool hasDrawClip;public float clipMinX,roadWidth;public int originalPoints,visibleSegments;public Vector3[] points;}
    [Serializable] sealed class Failure{public string id,reason;public Vector3 at;}
    [Serializable] sealed class Report
    {
        public string utc,mapSha256;public int allRecords,visibleRecords,corridors,nativeSources,referenceSources,privateSources,referencePorts,supportRays,supportFailures;
        public bool graphContainsOnlyAllowedSources,actualReferenceColliderSupport,physicalVehicleDrive=false,interchangeAccepted=false;
        public List<ReferenceRecord> references=new List<ReferenceRecord>();public List<Failure> failures=new List<Failure>();
        public string scope="Nine original reference records with the original map clip retained, four actually visible physical facilities/links, original pit/private POI infrastructure only. Actual original circuit/access collider support; no replacement road, fabricated reference or interchange acceptance.";
    }
    // Pass the already built real Ring/Suzuka collider hierarchy; this method
    // does not instantiate replacement test roads or invoke source builders.
    public static void Export(NeonEuropeanRoadNetwork.Network network,Transform actualReferenceRoot)
    {
        if(network==null||actualReferenceRoot==null||!NeonMapRebuildMode.Enabled)throw new InvalidOperationException("Rebuilt network and actual original reference collider roots required");
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),mapSha256=NeonExactRoadLayout.Shared.SourceMapSha256};
        var allowedNative=new HashSet<string>();foreach(var line in NeonExactRoadLayout.Shared.Lines)allowedNative.Add(line.Id);
        var allowedReference=new HashSet<string>();foreach(var reference in NeonMapRoadReferences.Visible)allowedReference.Add(reference.Id);
        var allowedPrivate=new HashSet<string>{"private:reference:neon-ring:pit","private:reference:suzuka:pit","access:home","access:workshop","access:fontanelles","access:meditation","access:raceway"};
        foreach(var site in NeonDestinations.All)allowedPrivate.Add(site.RoadId);
        var native=new HashSet<string>();var references=new HashSet<string>();var privates=new HashSet<string>();
        foreach(var road in network.Roads)
        {
            if(allowedNative.Contains(road.SourceId))native.Add(road.SourceId);
            else if(allowedReference.Contains(road.SourceId))references.Add(road.SourceId);
            else if(allowedPrivate.Contains(road.SourceId))privates.Add(road.SourceId);
            else report.failures.Add(new Failure{id=road.SourceId,reason="Source is absent from the original map/visible references/actual private infrastructure"});
        }
        report.nativeSources=native.Count;report.referenceSources=references.Count;report.privateSources=privates.Count;
        foreach(string source in allowedPrivate)if(!privates.Contains(source))report.failures.Add(new Failure{id=source,reason="Original private facility source is missing from the rebuilt network"});
        if(NeonReferenceWorldRevision.Enabled)
        {
            foreach(string source in allowedNative)if(!native.Contains(source))report.failures.Add(new Failure{id=source,reason="Current authored native source missing"});
            foreach(string source in allowedReference)if(!references.Contains(source))report.failures.Add(new Failure{id=source,reason="Preserved reference source missing"});
            report.graphContainsOnlyAllowedSources=report.failures.Count==0&&native.SetEquals(allowedNative)&&references.SetEquals(allowedReference)&&privates.SetEquals(allowedPrivate);
        }
        else report.graphContainsOnlyAllowedSources=report.failures.Count==0&&native.Count==275&&references.Count==4&&privates.Count==allowedPrivate.Count;
        report.allRecords=NeonMapRoadReferences.All.Count;report.visibleRecords=NeonMapRoadReferences.Visible.Count;report.corridors=NeonMapRoadReferences.VisibleCorridors.Count;
        foreach(var reference in NeonMapRoadReferences.All)
        {
            var points=new Vector3[reference.Points.Count];for(int i=0;i<points.Length;i++)points[i]=reference.Points[i];
            report.references.Add(new ReferenceRecord{id=reference.Id,source=reference.Source,hasDrawClip=reference.HasDrawClip,clipMinX=reference.DrawClipMinX,roadWidth=reference.RoadWidth,originalPoints=points.Length,visibleSegments=reference.VisibleSegments,points=points});
            if(reference.VisibleSegments==0)continue;
            string colliderName=reference.Id=="existing:neon-ring:centerline"?"Continuous Ring road collider":reference.Id=="existing:neon-ring:access"?"Ring access road":reference.Id=="existing:suzuka:centerline"?"Suzuka continuous road collider":"Suzuka access road";
            var colliders=new List<Collider>();foreach(var c in actualReferenceRoot.GetComponentsInChildren<Collider>())if(c.name==colliderName&&c.enabled&&!c.isTrigger)colliders.Add(c);
            if(colliders.Count==0){report.failures.Add(new Failure{id=reference.Id,reason="Actual original collider missing: "+colliderName});continue;}
            for(int i=0;i<points.Length;i+=4)
            {
                report.supportRays++;bool found=false;
                foreach(var c in colliders)if(c.Raycast(new Ray(points[i]+Vector3.up*2,Vector3.down),out var hit,4)&&Mathf.Abs(hit.point.y-points[i].y)<=.035f){found=true;break;}
                if(!found){report.supportFailures++;if(report.failures.Count<1000)report.failures.Add(new Failure{id=reference.Id,reason="Original centerline lacks its actual matching road collider at measured source height",at=points[i]});}
            }
        }
        report.referencePorts=NeonEuropeanRoadNetwork.OriginalReferencePorts.Count;
        foreach(var port in NeonEuropeanRoadNetwork.OriginalReferencePorts)if(port.Gap>.03f)report.failures.Add(new Failure{id=port.FromSource+">"+port.ToSource,reason="Original physical reference endpoint gap >3cm",at=port.Endpoint});
        report.actualReferenceColliderSupport=report.supportRays>0&&report.supportFailures==0&&report.failures.Count==0;
        Directory.CreateDirectory("Projektmaterial/Strassenausbau/ExakteKarte/Navigation");
        File.WriteAllText("Projektmaterial/Strassenausbau/ExakteKarte/Navigation/Neue-Welt-Originalreferenzen-Pruefung.json",JsonUtility.ToJson(report,true));
        Debug.Log("MAP REBUILD REFERENCE "+(report.graphContainsOnlyAllowedSources&&report.actualReferenceColliderSupport?"GEOMETRY/SOURCE PASS":"FAIL")+" originalRecords="+report.allRecords+" visible="+report.visibleRecords+" nativeSources="+report.nativeSources+" rays="+report.supportRays+" failures="+report.failures.Count+"; no drive/interchange acceptance");
    }
}
#endif
