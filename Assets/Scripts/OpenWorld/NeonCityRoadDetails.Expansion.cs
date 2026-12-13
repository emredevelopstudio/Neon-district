using System.Collections.Generic;
using UnityEngine;

public static partial class NeonCityRoadDetails
{
    // Preserve original pedestrian strips except for the precise new mouths.
    // Old property entrances have already been subtracted by the caller.
    static void AddExpansionFootpath(QuadMesh batch,Rect rect,float height,int first=0)
    {
        if(rect.width<.0001f||rect.height<.0001f)return;
        var mouths=NeonDowntownPlan.PavementMouths;
        for(int i=first;i<mouths.Count;i++)
        {
            var mouth=mouths[i];if(!rect.Overlaps(mouth))continue;
            float x0=Mathf.Max(rect.xMin,mouth.xMin),x1=Mathf.Min(rect.xMax,mouth.xMax),z0=Mathf.Max(rect.yMin,mouth.yMin),z1=Mathf.Min(rect.yMax,mouth.yMax);
            AddExpansionFootpath(batch,Rect.MinMaxRect(rect.xMin,rect.yMin,x0,rect.yMax),height,i+1);
            AddExpansionFootpath(batch,Rect.MinMaxRect(x1,rect.yMin,rect.xMax,rect.yMax),height,i+1);
            AddExpansionFootpath(batch,Rect.MinMaxRect(x0,rect.yMin,x1,z0),height,i+1);
            AddExpansionFootpath(batch,Rect.MinMaxRect(x0,z1,x1,rect.yMax),height,i+1);return;
        }
        batch.Add(rect.xMin,rect.yMin,rect.xMax,rect.yMax,height);
    }
    static void AddExpansionCurbWall(QuadMesh batch,Vector3 a,Vector3 b,float height)
    {
        var cuts=new List<float>{0,1};var mouths=NeonDowntownPlan.PavementMouths;bool vertical=Mathf.Abs(b.z-a.z)>Mathf.Abs(b.x-a.x);
        foreach(var r in mouths)
        {
            if(vertical){if(a.x<r.xMin||a.x>r.xMax)continue;cuts.Add(Mathf.Clamp01((r.yMin-a.z)/(b.z-a.z)));cuts.Add(Mathf.Clamp01((r.yMax-a.z)/(b.z-a.z)));}
            else{if(a.z<r.yMin||a.z>r.yMax)continue;cuts.Add(Mathf.Clamp01((r.xMin-a.x)/(b.x-a.x)));cuts.Add(Mathf.Clamp01((r.xMax-a.x)/(b.x-a.x)));}
        }
        cuts.Sort();for(int i=1;i<cuts.Count;i++)
        {
            if(cuts[i]-cuts[i-1]<.00001f)continue;var middle=Vector3.Lerp(a,b,(cuts[i]+cuts[i-1])*.5f);bool blocked=false;
            foreach(var r in mouths)if(r.Contains(new Vector2(middle.x,middle.z))){blocked=true;break;}
            if(!blocked)batch.AddWall(Vector3.Lerp(a,b,cuts[i-1]),Vector3.Lerp(a,b,cuts[i]),height);
        }
    }
}
