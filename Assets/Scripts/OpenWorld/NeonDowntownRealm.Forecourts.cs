using UnityEngine;

public static partial class NeonDowntownRealm
{
    static void BuildForecourts(Transform owner,NeonDowntownProps props,NeonDowntownPlan.Block block,
        NeonPilotBatch paving,NeonPilotBatch asphalt)
    {
        foreach(var court in block.courts)
        {
            bool axisX=Mathf.Abs(court.front.x)>.5f;
            float width=axisX?court.bounds.height:court.bounds.width;
            ConnectedWalk(court.drive?asphalt:paving,new[]{court.start,court.end},width*.5f,
                court.drive?NeonOpenWorldRoads.RoadHeight:.0935f);
            if(court.drive)continue; // the original pump/vehicle aisles stay clear
            uint seed=NeonRegionalPedestrian.StablePositionHash(new Vector3(court.site.center.x,0,court.site.center.y));
            if(!court.cafe&&seed%5u!=0)continue;
            Vector2 side=new Vector2(-court.front.y,court.front.x);
            float length=Vector2.Distance(court.start,court.end);
            if(length<6f)continue; // furniture must fit wholly on its published court
            float across=width*.5f-2f,forward=Mathf.Min(4.5f,length*.32f);
            float yaw=Quaternion.LookRotation(new Vector3(court.front.x,0,court.front.y)).eulerAngles.y;
            Vector2 seat=court.start+court.front*forward-side*across;
            float y=Height(seat);
            props.Add("painted_wooden_bench",Point(seat,y),yaw,"NeonWorldLife/Prefabs/");
            Vector2 bin=court.start+court.front*(forward+2.3f)-side*across;
            props.Add("MetalBin",Point(bin,Height(bin)),yaw,"NeonStreetAssets/");
            if(court.cafe)
            {
                Vector2 table=court.start+court.front*forward+side*(across-.7f);
                props.Add("outdoor_table_chair_set_01",Point(table,Height(table)),yaw,"NeonWorldLife/Prefabs/");
                NeonCity40Architecture.BuildForecourtSign(owner,court.site,court.label);
            }

            float Height(Vector2 at)
            {
                float t=Mathf.Clamp01(Vector2.Dot(at-court.start,court.front)/Mathf.Max(.01f,length));
                return Mathf.Lerp(Ground(court.start)+.018f,.0935f,t);
            }
        }
    }
}
