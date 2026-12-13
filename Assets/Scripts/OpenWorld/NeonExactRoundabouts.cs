using System.Collections.Generic;
using UnityEngine;

/// <summary>Semantic intersection envelopes derived from the twelve authored
/// round records. Source centerlines and their original vertices stay intact;
/// the center of a junction is an island, not a shortcut through that island.</summary>
public static class NeonExactRoundabouts
{
    public sealed class Definition
    {
        public NeonExactRoadLayout.Line Line;
        public Vector2 Center;
        public Vector2[] CenterPolygon,InnerPolygon;
        public Rect Reserve;
    }
    static List<Definition> definitions;
    public static IReadOnlyList<Definition> Definitions
    {
        get
        {
            if(definitions!=null)return definitions;
            definitions=new List<Definition>();
            foreach(var line in NeonExactRoadLayout.Shared.Lines)if(line.SourceKind=="round")
            {
                int count=line.PointCount-1;var d=new Definition{Line=line,CenterPolygon=new Vector2[count],InnerPolygon=new Vector2[count]};
                Vector2 lo=line.PointsXZ[0],hi=lo;
                for(int i=0;i<count;i++)
                {
                    Vector2 p=line.PointsXZ[i];d.Center+=p/count;d.CenterPolygon[i]=p;
                    lo=Vector2.Min(lo,p);hi=Vector2.Max(hi,p);
                }
                // The parser's CCW circles have LEFT normals pointing inward.
                // Determine that direction from the actual native geometry,
                // rather than assuming the map normal points outward.
                for(int i=0;i<count;i++)
                {
                    Vector2 p=line.PointsXZ[i],n=line.NormalsXZ[i];
                    float inward=Vector2.Dot(n,d.Center-p)>=0f?1f:-1f;
                    d.InnerPolygon[i]=p+n*(inward*(line.Width*.5f+.35f));
                }
                float margin=line.Width*.5f+5f;
                d.Reserve=Rect.MinMaxRect(lo.x-margin,lo.y-margin,hi.x+margin,hi.y+margin);
                definitions.Add(d);
            }
            return definitions;
        }
    }
    public static bool Contains(Vector2[] polygon,Vector2 point)
    {
        bool inside=false;
        for(int i=0,j=polygon.Length-1;i<polygon.Length;j=i++)
        {
            Vector2 a=polygon[i],b=polygon[j];
            if((a.y>point.y)!=(b.y>point.y)&&point.x<(b.x-a.x)*(point.y-a.y)/(b.y-a.y)+a.x)inside=!inside;
        }
        return inside;
    }
    public static bool IsInterior(IReadOnlyList<Vector3> path)
    {
        if(path.Count<2)return false;
        Vector3 sample=NeonEuropeanRoadNetwork.Sample(path,NeonEuropeanRoadNetwork.Length(path)*.5f);
        foreach(var d in Definitions)if(Contains(d.CenterPolygon,new Vector2(sample.x,sample.z)))return true;
        return false;
    }
}
