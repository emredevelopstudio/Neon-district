using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Clips visual paint to the existing road's actual triangle fan.
/// Graded curves are not planar quads: their paint must share the same diagonal.</summary>
public static class NeonRoadPaintProjection
{
    public static void Project(IReadOnlyList<Vector3> paint, IReadOnlyList<Vector3> road,
        float offset, Action<List<Vector3>> emit)
    {
        if(paint.Count<3 || road.Count<3)return;
        for(int triangle=1;triangle+1<road.Count;triangle++)
        {
            Vector3 a=road[0],b=road[triangle],c=road[triangle+1];
            float area=Cross(b-a,c-a);
            if(Mathf.Abs(area)<.000001f)continue;
            float sign=area>0f?1f:-1f;
            var polygon=new List<Vector3>(paint);
            polygon=Clip(polygon,a,b,sign);
            polygon=Clip(polygon,b,c,sign);
            polygon=Clip(polygon,c,a,sign);
            if(polygon.Count<3)continue;
            for(int i=0;i<polygon.Count;i++)
            {
                Vector3 p=polygon[i];
                float wb=Cross(p-a,c-a)/area,wc=Cross(b-a,p-a)/area;
                p.y=a.y+(b.y-a.y)*wb+(c.y-a.y)*wc+offset;
                polygon[i]=p;
            }
            emit(polygon);
        }
    }

    static List<Vector3> Clip(List<Vector3> polygon,Vector3 a,Vector3 b,float sign)
    {
        var result=new List<Vector3>();if(polygon.Count==0)return result;
        Vector3 previous=polygon[polygon.Count-1];
        float previousDistance=Cross(b-a,previous-a)*sign;
        foreach(Vector3 current in polygon)
        {
            float distance=Cross(b-a,current-a)*sign;
            bool inside=distance>=0f,previousInside=previousDistance>=0f;
            if(inside!=previousInside)
                Add(result,Vector3.LerpUnclamped(previous,current,previousDistance/(previousDistance-distance)));
            if(inside)Add(result,current);
            previous=current;previousDistance=distance;
        }
        if(result.Count>1&&(result[0]-result[result.Count-1]).sqrMagnitude<.0000000001f)result.RemoveAt(result.Count-1);
        return result;
    }
    static void Add(List<Vector3> polygon,Vector3 p)
    {if(polygon.Count==0||(polygon[polygon.Count-1]-p).sqrMagnitude>.0000000001f)polygon.Add(p);}
    static float Cross(Vector3 a,Vector3 b)=>a.x*b.z-a.z*b.x;
}
