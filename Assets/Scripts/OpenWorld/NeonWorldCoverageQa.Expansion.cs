using System;
using System.Collections;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public sealed partial class NeonWorldCoverageQa
{
    readonly StringBuilder expansionCoverage=new StringBuilder("cellX;cellZ;roads;plots;roadProbes;missingRoad;driveProbes;missingDrive;reference\n");
    readonly StringBuilder expansionFindings=new StringBuilder("id;x;y;z;contacts\n");
    IEnumerator ReviewTurningHead(PrototypeCarController car,Rigidbody body)
    {
        var head=NeonMotorsportTurningHead.Road;anchor.position=NeonMotorsportTurningHead.Center;
        body.position=anchor.position+Vector3.up*.82f;car.transform.position=body.position;
        double deadline=Time.realtimeSinceStartupAsDouble+90;
        while(!NeonWorldMap.NeighborhoodReady(streamer,anchor.position))
        {if(Time.realtimeSinceStartupAsDouble>deadline)throw new TimeoutException("Turning head neighbourhood");yield return null;}
        Physics.SyncTransforms();int tested=0,missing=0;
        var p=head.Centerline;Vector3 f=(p[0]-p[1]).normalized,r=new Vector3(f.z,0,-f.x).normalized;
        var path=NeonMotorsportTurningHead.TurnPath(p[0]+r*3.5f,p[0]-r*3.5f);
        if(NeonMotorsportTurningHead.Enabled)for(int i=0;i<path.Length;i++)
        {
            Vector3 d=path[Mathf.Min(path.Length-1,i+1)]-path[Mathf.Max(0,i-1)],side=new Vector3(d.z,0,-d.x).normalized;
            foreach(float offset in new[]{-1.2f,0,1.2f}){tested++;if(!ExpansionSupport(path[i]+side*offset,true,"Wendeplatz"))missing++;}
        }
        Vector3[] positions={new Vector3(2406.129f,.845f,-3987.536f),NeonMotorsportTurningHead.Tie+Vector3.up*.82f,NeonMotorsportTurningHead.Center+NeonMotorsportTurningHead.Right*10+Vector3.up*.82f};
        Vector3[] directions={new Vector3(-.982f,0,.189f),NeonMotorsportTurningHead.Forward,-NeonMotorsportTurningHead.Forward};
        for(int i=0;i<positions.Length;i++)
        {
            Vector3 supported=positions[i];float height=float.NegativeInfinity;
            int count=Physics.RaycastNonAlloc(supported+Vector3.up*2,Vector3.down,hits,5,~0,QueryTriggerInteraction.Ignore);
            for(int hit=0;hit<count;hit++)if(hits[hit].rigidbody==null&&hits[hit].normal.y>.8f)height=Mathf.Max(height,hits[hit].point.y);
            if(float.IsFinite(height))supported.y=height+.82f;
            body.position=supported;body.rotation=Quaternion.LookRotation(directions[i]);car.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
            Pose(positions[i]+Vector3.up*2.2f-directions[i]*6,positions[i]+Vector3.up*.5f+directions[i]*9);
            for(int frame=0;frame<20;frame++)yield return null;yield return endFrame;Capture("Wendeplatz-Fahrerblick-"+i);
        }
        Pose(NeonMotorsportTurningHead.Center+new Vector3(30,75,-60),NeonMotorsportTurningHead.Center);
        yield return endFrame;Capture("Wendeplatz-Uebersicht");
        File.WriteAllText(Path.Combine(output,"Wendeplatz-Kontakte.txt"),$"Samples={tested}\nMissing={missing}\nReference={!NeonMotorsportTurningHead.Enabled}\n");
        var signState=new System.Text.StringBuilder();
        foreach(var renderer in streamer.GetComponentsInChildren<MeshRenderer>(true))
            if(renderer.name=="Turning head sign board"||renderer.name=="Wendeplatz Schild")
                signState.AppendLine($"{renderer.name}: active={renderer.gameObject.activeInHierarchy}; enabled={renderer.enabled}; forcedOff={renderer.forceRenderingOff}; bounds={renderer.bounds}; material={renderer.sharedMaterial?.name}; shader={renderer.sharedMaterial?.shader?.name}");
        File.WriteAllText(Path.Combine(output,"Wendeplatz-Schild.txt"),signState.ToString());
        File.WriteAllText(Path.Combine(output,"Ausbau-Befunde.csv"),expansionFindings.ToString());
    }
    Dictionary<Vector2Int,Sample> referencePoses;
    Sample ExpansionReferencePose(Vector2Int cell,Sample fallback)
    {
        string[] args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"-neon-world-coverage-pose-reference");
        if(index<0)return fallback;
        if(referencePoses==null)
        {
            referencePoses=new Dictionary<Vector2Int,Sample>();
            foreach(var line in File.ReadAllLines(args[index+1]))
            {
                var v=line.Split(';');if(v[0]=="cellX")continue;
                float F(int i)=>float.Parse(v[i],CultureInfo.InvariantCulture);
                Vector3 p=new Vector3(F(3),F(4),F(5)),eye=new Vector3(F(6),F(7),F(8));
                referencePoses.Add(new Vector2Int(int.Parse(v[0]),int.Parse(v[1])),new Sample(v[2],p-Vector3.up*.82f,false,(p+Vector3.up*2.2f-eye).normalized));
            }
        }
        return referencePoses.TryGetValue(cell,out var pose)?pose:throw new InvalidOperationException("Reference pose missing "+cell);
    }
    IEnumerator InspectExpansion(Transform root,int x,int z,PrototypeCarController car,Rigidbody body)
    {
        Vector3 oldPosition=body.position;Quaternion oldRotation=body.rotation;
        var cell=NeonWorldExpansionPlan.ForCell(x,z);int probes=0,missing=0,driveProbes=0,driveMissing=0;
        bool fast=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-district-coverage-fast")>=0;
        foreach(var road in cell.roads)
        {
            if(NeonWorldExpansionPlan.Enabled)
            for(int i=1;i<road.points.Length;i++)
            {
                Vector3 a=road.points[i-1],b=road.points[i],d=b-a,right=new Vector3(d.z,0,-d.x).normalized;
                int steps=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(a,b)/2));
                for(int step=0;step<=steps;step++)foreach(float side in new[]{-.43f,-.25f,0,.25f,.43f})
                {
                    Vector3 p=Vector3.Lerp(a,b,step/(float)steps)+right*(road.width*side);
                    probes++;if(!ExpansionSupport(p,true,road.id))missing++;
                }
            }
            if(fast)continue;
            Vector3 point=road.points[road.points.Length/2],heading=road.points[road.points.Length/2+2]-point;heading.y=0;heading.Normalize();
            body.position=ExpansionPhotoCar(point+Vector3.up*.82f);body.rotation=Quaternion.LookRotation(heading);car.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
            Pose(body.position-heading*6.2f+Vector3.up*2.2f,body.position+heading*13+Vector3.up*.4f);
            for(int f=0;f<8;f++)yield return null;yield return endFrame;Capture($"Ausbau-Strasse-{x:D2}-{z:D2}-{cell.roads.IndexOf(road)}");
        }
        foreach(var plot in cell.plots)
        {
            Vector3 end=NeonWorldExpansionPlan.DriveEnd(plot);
            Vector3 d=end-plot.entry;var right=new Vector3(d.z,0,-d.x).normalized;
            if(NeonWorldExpansionPlan.Enabled)for(int i=0;i<=12;i++)foreach(float offset in new[]{-2.3f,-.9f,0,.9f,2.3f})
            {
                Vector3 q=Vector3.Lerp(plot.entry,end,i/12f)+Vector3.up*.014f+right*offset;
                q.y+=Vector3.Dot(right*offset,plot.roadTangent)*plot.roadGradient*(1-i/12f);
                driveProbes++;if(!ExpansionSupport(q,false,plot.id))driveMissing++;
            }
        }
        if(cell.plots.Count>0&&!fast)
        {
            var p=cell.plots[0];var forward=Quaternion.Euler(0,p.yaw,0)*Vector3.forward;
            Vector3 heading=(p.center-p.entry);heading.y=0;heading.Normalize();
            Vector3 driver=p.entry-heading*4+Vector3.up*.82f;
            body.position=ExpansionPhotoCar(driver);body.rotation=Quaternion.LookRotation(heading);car.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
            Pose(driver-heading*6+Vector3.up*2.2f,p.center+Vector3.up*2.8f);
            for(int f=0;f<8;f++)yield return null;yield return endFrame;Capture($"Ausbau-Grundstueck-{x:D2}-{z:D2}");
        }
        expansionCoverage.AppendLine($"{x};{z};{cell.roads.Count};{cell.plots.Count};{probes};{missing};{driveProbes};{driveMissing};{!NeonWorldExpansionPlan.Enabled}");
        File.WriteAllText(Path.Combine(output,"Ausbau-Pruefung.csv"),expansionCoverage.ToString());
        File.WriteAllText(Path.Combine(output,"Ausbau-Befunde.csv"),expansionFindings.ToString());
        body.position=oldPosition;body.rotation=oldRotation;car.transform.SetPositionAndRotation(oldPosition,oldRotation);Physics.SyncTransforms();
    }
    Vector3 ExpansionPhotoCar(Vector3 ideal)
    {
        if(NeonWorldExpansionPlan.Enabled)return ideal;
        // Keep the reference camera fixed, but seat the car on the surface
        // that really exists before the new road, rather than floating over it.
        int count=Physics.RaycastNonAlloc(ideal+Vector3.up*3,Vector3.down,hits,12,~0,QueryTriggerInteraction.Ignore);
        float height=float.NegativeInfinity;
        for(int i=0;i<count;i++)if(hits[i].rigidbody==null&&hits[i].normal.y>.8f)height=Mathf.Max(height,hits[i].point.y);
        if(float.IsFinite(height))ideal.y=height+.82f;
        return ideal;
    }
    bool ExpansionSupport(Vector3 p,bool publicRoad,string id)
    {
        int count=Physics.RaycastNonAlloc(p+Vector3.up*.55f,Vector3.down,hits,1f,~0,QueryTriggerInteraction.Ignore);
        bool blocked=false,supported=false;
        for(int i=0;i<count;i++)if(hits[i].rigidbody==null&&hits[i].normal.y>.8f&&hits[i].point.y>p.y+.045f)blocked=true;
        for(int i=0;i<count;i++)
        {
            var hit=hits[i];if(hit.rigidbody!=null||hit.normal.y<.8f||Mathf.Abs(hit.point.y-p.y)>.045f)continue;
            if(publicRoad?NeonRoadFastTravel.IsRoadSurface(hit.collider):hit.collider.name=="Infill driveway"||hit.collider.name=="Infill entrance paving")supported=true;
        }
        if(supported&&!blocked)return true;
        expansionFindings.Append(FormattableString.Invariant($"{id};{p.x:F3};{p.y:F3};{p.z:F3};"));
        for(int i=0;i<count;i++)if(hits[i].rigidbody==null)expansionFindings.Append(FormattableString.Invariant($"{hits[i].collider.name}:{hits[i].point.y:F3}|"));
        expansionFindings.AppendLine();return false;
    }
}
