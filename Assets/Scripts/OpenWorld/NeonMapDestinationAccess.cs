using System;
using System.Collections.Generic;
using UnityEngine;

// Existing property asphalt routes. Does not move a property/public source,
// build asphalt, change POI IDs or claim measured vehicle-turn acceptance.
public static class NeonMapDestinationAccess
{
    public sealed class Definition
    {
        public string Id,SurfaceOwner;
        public Vector3[] Points;
        public NeonExactRoadLayout.Footpoint? StartPort,EndPort;
        public bool ExistingAsphaltOnly,ReplacePrivateGeometry,ActualMovementAuditPending=true;
    }
    public static Definition Get(string id,Vector3 originalStart,Vector3 originalEnd)
    {
        var result=new Definition{Id=id,Points=new[]{originalStart,originalEnd},SurfaceOwner="Original property entrance/forecourt"};
        if(!NeonMapRebuildMode.Enabled)return result;
        var layout=NeonExactRoadLayout.Shared;
        if(id=="driftkai")
        {
            // Bind the literal original service endpoint, not a projection at
            // the private target's z. The latter leaves a 3m native dead-end.
            var south=new Vector2(-1600f,-3950f);var north=new Vector2(-1600f,-3580f);
            var port=layout.Nearest(south);
            if(port.Line.Id!="map:road:9895eff380f4/line"||port.Line.Class!=NeonMasterPlan.RoadClass.Service||port.Line.PointCount!=2||
               Vector2.Distance(port.Line.PointsXZ[0],south)>.002f||Vector2.Distance(port.Line.PointsXZ[1],north)>.002f||
               port.DistanceMetres>.002f||Vector2.Distance(port.PositionXZ,south)>.002f||
               Mathf.Abs(originalStart.x+1700f)>.002f||Mathf.Abs(originalStart.z+4000f)>.002f||
               Mathf.Abs(originalEnd.x+1700f)>.002f||Mathf.Abs(originalEnd.z+3947f)>.002f)
                throw new InvalidOperationException("Original Driftkai service endpoint/property coordinates changed");
            var point=NeonExactRoadWorld.Point(port.PositionXZ);
            if(Mathf.Abs(point.y-originalEnd.y)>.03f||Mathf.Abs(originalStart.y-originalEnd.y)>.002f)
                throw new InvalidOperationException("Original Driftkai native service/private asphalt common level changed");
            // Existing continuous slab bounds: X[-1811,-1572],Z[-3982,-3676].
            // The old target/ID is retained; only its unused old-axis approach
            // is replaced by this real internal forecourt route. This removes
            // only the source stub; a certified north-gate route is still pending.
            foreach(var p in new[]{point,originalEnd})if(p.x< -1811||p.x> -1572||p.z< -3982||p.z> -3676)
                throw new InvalidOperationException("Driftkai route left its actual original continuous asphalt");
            result.Points=new[]{point,originalEnd};result.StartPort=port;result.ExistingAsphaltOnly=true;
            result.SurfaceOwner="NeonDestinations.BuildHarbor / Driftkai continuous asphalt";
        }
        else if(id=="westbogen")
        {
            const string sourceId="map:road:0586f9ffc863/line";
            NeonExactRoadLayout.Line source=null;foreach(var line in layout.Lines)if(line.Id==sourceId){source=line;break;}
            if(source==null)throw new InvalidOperationException("Original Westbogen main road missing");
            Vector2 crossing=default;int matches=0;
            for(int i=1;i<source.PointCount;i++)
            {
                var a=source.PointsXZ[i-1];var b=source.PointsXZ[i];float dx=b.x-a.x;if(Mathf.Abs(dx)<.00001f)continue;
                float t=(originalStart.x-a.x)/dx;if(t<0||t>1)continue;var q=Vector2.LerpUnclamped(a,b,t);
                if(q.y<=originalStart.z||q.y>=originalEnd.z)continue;crossing=q;matches++;
            }
            if(matches!=1)throw new InvalidOperationException("Westbogen requires exactly one real original main/private centreline intersection");
            var port=layout.Nearest(crossing);
            if(port.Line.Id!=sourceId||port.DistanceMetres>.002f||crossing.y<6.98f||crossing.y>14f)
                throw new InvalidOperationException("Westbogen original existing entrance/native asphalt overlap changed");
            // The old z0 approach referred to a removed legacy public axis.
            // Keep only the real original entrance/forecourt from the native
            // intersection (z11.66672046) to the unchanged property target.
            result.Points=new[]{NeonExactRoadWorld.Point(port.PositionXZ),originalEnd};result.StartPort=port;result.ExistingAsphaltOnly=true;
            result.SurfaceOwner="NeonDestinations.BuildEntrance original z6.98+ apron / native Main overlap";
        }
        else if(id=="stadtblick")
        {
            // Literal original Entrance starts at local z6.98. Its old z0
            // navigation stem had no asphalt. Trim only that private phantom;
            // the fixed map/POI anchor, meshes, target and isolation stay real.
            var start=originalStart;start.z+=6.98f;
            result.Points=new[]{start,originalEnd};result.ExistingAsphaltOnly=true;result.ReplacePrivateGeometry=true;
            result.SurfaceOwner="NeonDestinations.BuildEntrance original z6.98+ apron; no public native port exists";
            if(NeonReferenceWorldRevision.Enabled)
            {
                // Road04 builds this real public approach first. Preserve the
                // original private apron coordinates; bind its actual overlap,
                // never the former unsupported z1000 phantom approach.
                const string sourceId="map:road:wr20261115-stadtblick-entry/line";
                var port=layout.Nearest(new Vector2(start.x,start.z));
                if(port.Line.Id!=sourceId||port.Line.Class!=NeonMasterPlan.RoadClass.Service||port.DistanceMetres>.002f||Mathf.Abs(port.PositionXZ.x-start.x)>.002f||Mathf.Abs(port.PositionXZ.y-start.z)>.002f)
                    throw new InvalidOperationException("Stadtblick requires its actual Road04 service/asphalt overlap; no phantom navigation link is allowed");
                if(Mathf.Abs(NeonExactRoadWorld.Point(port.PositionXZ).y-start.y)>.03f)
                    throw new InvalidOperationException("Stadtblick public/private physical overlap changed level");
                result.StartPort=port;
                result.SurfaceOwner="Road04 native Stadtblick service approach overlapping unchanged BuildEntrance apron";
            }
        }
        else if(id=="motortreff"||id=="osttor")
        {
            var port=layout.Nearest(new Vector2(originalEnd.x,originalEnd.z));
            if(port.DistanceMetres>.55f)throw new InvalidOperationException("Measured native road/property asphalt overlap changed: "+id);
            result.EndPort=port;result.ExistingAsphaltOnly=true;
            // Both original endpoints stay unchanged. The native station is
            // a separate physical junction anchor; no endpoint snap is used.
        }
        return result;
    }
}
