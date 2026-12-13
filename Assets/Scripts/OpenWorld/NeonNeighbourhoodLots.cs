using System.Collections.Generic;
using UnityEngine;

// Small courts stay between the original building and its actual perimeter
// street. The original 250m block layout and full road width are authoritative.
internal static class NeonNeighbourhoodLots
{
    static List<Rect> roads;
    internal static void Build(Transform parent,NeonCityBuildings.BuildingSite site)
    {
        if(site.kind==NeonCityBuildings.BuildingKind.FuelStation)return;
        roads ??= NeonOpenWorldRoads.GetMapRoadSurfaces();
        bool axisX=Mathf.Abs(site.front.x)>.5f;
        float half=(axisX?site.width:site.depth)*.5f;
        Vector2 face=site.center+site.front*half;
        float distance=float.MaxValue;
        foreach(Rect road in roads)
        {
            if(axisX && face.y>road.yMin+.5f && face.y<road.yMax-.5f)
            {
                float d=(site.front.x>0?road.xMin-face.x:face.x-road.xMax);
                if(d>3f)distance=Mathf.Min(distance,d);
            }
            else if(!axisX && face.x>road.xMin+.5f && face.x<road.xMax-.5f)
            {
                float d=(site.front.y>0?road.yMin-face.y:face.y-road.yMax);
                if(d>3f)distance=Mathf.Min(distance,d);
            }
        }
        float width=Mathf.Min(17.6f,(axisX?site.depth:site.width)-4f);
        bool exactEnd=false,walkAtEnd=false;
        if(NeonExactBuildingLayout.Enabled&&NeonExactBuildingLayout.TryFrontage(face,site.front,width*.5f+3.5f,42f,out float exactDistance,out bool exactWalk)&&exactDistance<distance)
        {distance=exactDistance-.002f;exactEnd=true;walkAtEnd=exactWalk;}
        if(distance<(exactEnd?3.5f:7f) || distance>42f)return;
        if(width<9f)return;
        var root=new GameObject("Neighbourhood serviced court").transform;root.SetParent(parent,false);
        root.position=new Vector3(site.center.x,0,site.center.y);
        var asphalt=new NeonPilotBatch(root,"Neighbourhood shared main-road asphalt",NeonRoadSurface.Shared);
        var paving=new NeonPilotBatch(root,"Neighbourhood entrance walk",NeonLandscapeSurface.Paving);
        var kerb=new NeonPilotBatch(root,"Neighbourhood granite edges",NeonCity40.Material("StoneCool"));
        var metal=new NeonPilotBatch(root,"Neighbourhood parking fittings",NeonCity40.Material("MetalDark"));
        var paint=new NeonPilotBatch(root,"Neighbourhood visitor parking",NeonRoadSurface.WhitePaint);
        Vector2 tangent=new Vector2(-site.front.y,site.front.x);
        float ground=OpenWorldLandscape.GroundHeight(site.center.x,site.center.y)-.08f;
        // The grade closes at the existing main-road surface with no raised lip.
        for(int i=0;i<12;i++)
        {
            float a=Mathf.Lerp(.8f,distance,i/12f),b=Mathf.Lerp(.8f,distance,(i+1)/12f);
            asphalt.UpQuad(P(-width*.5f,a),P(-width*.5f,b),P(width*.5f,b),P(width*.5f,a));
        }
        // Keep a 2.4m clear entrance walk. Parking and fittings lie beside it.
        if(exactEnd)
        {
            Vector3 WalkEnd(float across)
            {
                Vector2 start=face+tangent*across;float d=distance;bool hasWalk=walkAtEnd;
                if(NeonExactBuildingLayout.TryFrontage(start,site.front,.0001f,42f,out float exact,out bool sidewalk)){d=exact-.0005f;hasWalk=sidewalk;}
                Vector2 point=start+site.front*d;return new Vector3(point.x,NeonExactRoadWorld.Height(point)+(hasWalk?.12f:0f),point.y);
            }
            paving.UpQuad(P(-1.2f,.72f,.012f),WalkEnd(-1.2f),WalkEnd(1.2f),P(1.2f,.72f,.012f));
        }
        else paving.UpQuad(P(-1.2f,.72f,.012f),P(-1.2f,distance-1f,.012f),P(1.2f,distance-1f,.012f),P(1.2f,.72f,.012f));
        for(int edge=-1;edge<=1;edge+=2)
        {
            for(int i=0;i<10;i++)
            {
                float d=Mathf.Lerp(1f,distance-1.5f,(i+.5f)/10f);
                kerb.Box(P(edge*(width*.5f+.07f),d,.04f),Size(.14f,.10f,(distance-2.5f)/10f));
            }
            // Two short stays per side, 2.7 x 5.3m each, with an open aisle.
            if(distance>=14f)
            {
                float across=edge*4.55f;
                for(int bay=0;bay<2;bay++)
                {
                    float d=4.1f+bay*2.85f;
                    Paint(across-2.65f,across+2.65f,d);
                }
                Paint(across-2.65f,across+2.65f,9.8f);
            }
            // Protective posts stand beside the door, clear of the path.
            metal.Cylinder(P(edge*1.8f,1.3f),P(edge*1.8f,1.3f)+Vector3.up*.72f,.055f,.055f);
        }
        var drive=asphalt.Finish(false);
        if(drive!=null)drive.gameObject.AddComponent<MeshCollider>().sharedMesh=drive.GetComponent<MeshFilter>().sharedMesh;
        var entranceWalk=paving.Finish(false);
        if(exactEnd&&entranceWalk!=null)entranceWalk.gameObject.AddComponent<MeshCollider>().sharedMesh=entranceWalk.GetComponent<MeshFilter>().sharedMesh;
        kerb.Finish(false);metal.Finish(false);paint.Finish(false);
        // A bounded pilot around the two central blocks. Each garden sits in
        // the unused private strip beside the court, not on its entrance walk.
        Vector2 styleOrigin=NeonCityBuildings.StyleCenter(site);
        if(NeonWorldQualityPackage.Enabled && Mathf.Abs(styleOrigin.x)<250f && Mathf.Abs(styleOrigin.y)<250f)
        {
            new GameObject("Paket1 planted private court").transform.SetParent(root,false);
            var gardenStone=new NeonPilotBatch(root,"Neighbourhood garden limestone",NeonCity40.Material("StoneWarm"));
            var soil=new NeonPilotBatch(root,"Neighbourhood planted beds",NeonCity40.Material("Soil"));
            var gardenWood=new NeonPilotBatch(root,"Neighbourhood entrance seating",NeonCity40.Material("Wood"));
            var gardenMetal=new NeonPilotBatch(root,"Neighbourhood entrance rails",NeonCity40.Material("MetalDark"));
            float gardenEnd=Mathf.Min(distance-4.5f,11f);
            foreach(int side in new[]{-1,1})
            {
                float across=side*(width*.5f+.95f);
                float begin=2f;
                if(gardenEnd<=begin+1.5f)continue;
                float length=gardenEnd-begin;
                soil.UpQuad(P(across-.48f,begin,.018f),P(across-.48f,gardenEnd,.018f),P(across+.48f,gardenEnd,.018f),P(across+.48f,begin,.018f));
                foreach(float edge in new[]{-.56f,.56f})
                    gardenStone.Box(P(across+edge,(begin+gardenEnd)*.5f,.11f),Size(.12f,.22f,length+.16f));
                foreach(float forward in new[]{begin,gardenEnd})
                    gardenStone.Box(P(across,forward,.11f),Size(1.2f,.22f,.12f));
                // One LOD group per continuous bed, with the existing bounded
                // mixed-leaf generator; the central block is effectively level.
                Vector3 a=P(across,begin+.5f),b=P(across,gardenEnd-.5f);
                NeonCity50UrbanLots.Hedge(root,new Vector2(a.x,a.z),new Vector2(b.x,b.z),(a.y+b.y)*.5f,.62f,
                    Mathf.RoundToInt(styleOrigin.x*17f+styleOrigin.y*3f)+side);
                if(width>14f && distance>18f)
                {
                    Vector3 seat=P(side*(width*.5f-1.25f),distance-4f,.02f);
                    float yaw=Quaternion.LookRotation(new Vector3(site.front.x,0,site.front.y)).eulerAngles.y;
                    NeonCity40Landscape.AddUrbanBench(gardenWood,gardenMetal,seat,yaw);
                }
            }
            var rims=gardenStone.Finish(true);var seats=gardenWood.Finish(true);
            foreach(var physical in new[]{rims,seats})if(physical!=null)
                physical.gameObject.AddComponent<MeshCollider>().sharedMesh=physical.GetComponent<MeshFilter>().sharedMesh;
            soil.Finish(false);gardenMetal.Finish(true);
        }

        Vector3 P(float across,float forward,float lift=0f)
        {
            Vector2 at=face+site.front*forward+tangent*across;
            float end=exactEnd?NeonExactRoadWorld.Height(face+site.front*distance)+(walkAtEnd?.12f:0f):NeonOpenWorldRoads.RoadHeight;
            return new Vector3(at.x,Mathf.Lerp(ground+.022f,end,Mathf.InverseLerp(.8f,distance,forward))+lift,at.y);
        }
        Vector3 Size(float across,float y,float forward)=>axisX?new Vector3(forward,y,across):new Vector3(across,y,forward);
        void Paint(float a,float b,float d)=>paint.UpQuad(P(a,d,.006f),P(a,d+.09f,.006f),P(b,d+.09f,.006f),P(b,d,.006f));
    }
}
