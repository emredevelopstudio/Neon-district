using System.Collections.Generic;
using UnityEngine;

public static partial class NeonCityRoadDetails
{
    public static bool HasDowntownFootway(float roadAxis,float along)
    {
        foreach(int axis in Axes)
            if(Mathf.Abs(axis-roadAxis)<.01f)return !NearJunction(false,axis,along,19f);
        return false;
    }
    private struct DowntownLampHead
    {
        public Vector3 position;
        public float axis,along;
        public bool vertical;
    }
    private static DowntownLampHead[] downtownLampHeads;

    public static void WarmupDowntownLampHeads()
    {
        if(downtownLampHeads!=null)return;
        var heads=new List<DowntownLampHead>(600);
        // Same owner-chunk limits, 80m station spacing, junction rejection and
        // housing inset as AddAxis. These are actual lens positions, not a
        // second placement pattern or queries against the live scene hierarchy.
        foreach(int axis in Axes)
        for(int orientation=0;orientation<2;orientation++)
        for(int half=0;half<2;half++)
        {
            bool vertical=orientation==0;
            float min=half==0?-1000f:0f,max=min+1000f;
            for(float t=Mathf.Ceil(min/80f)*80f+40f;t<max;t+=80f)
            {
                if(NearJunction(vertical,axis,t,24f))continue;
                for(int side=-1;side<=1;side+=2)
                {
                    float across=axis+side*(Half(axis)+3f-.55f);
                    Vector3 p=vertical?new Vector3(across,4.95f,t):new Vector3(t,4.95f,across);
                    heads.Add(new DowntownLampHead{position=p,vertical=vertical,axis=axis,along=t});
                }
            }
        }
        downtownLampHeads=heads.ToArray();
    }

    public static bool TryDowntownLampPair(Vector3 player,out Vector3 first,out Vector3 second,out int count)
    {
        first=second=default;count=0;
        if(Mathf.Abs(player.x)>=1000f||Mathf.Abs(player.z)>=1000f||player.y>9f)return false;
        WarmupDowntownLampHeads();
        float nearest=float.PositiveInfinity,next=float.PositiveInfinity;
        for(int i=0;i<downtownLampHeads.Length;i++)
        {
            var head=downtownLampHeads[i];
            float cross=head.vertical?player.x:player.z,along=head.vertical?player.z:player.x;
            if(Mathf.Abs(cross-head.axis)>35f||Mathf.Abs(along-head.along)>55f)continue;
            float dx=player.x-head.position.x,dz=player.z-head.position.z,distance=dx*dx+dz*dz;
            if(distance<nearest)
            {
                next=nearest;second=first;nearest=distance;first=head.position;
                count=Mathf.Min(2,count+1);
            }
            else if(distance<next)
            {
                next=distance;second=head.position;count=2;
            }
        }
        return count>0;
    }
}
