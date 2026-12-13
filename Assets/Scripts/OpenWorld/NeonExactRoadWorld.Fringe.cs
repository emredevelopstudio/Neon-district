using System.Collections.Generic;
using UnityEngine;

public static partial class NeonExactRoadWorld
{
    // Clip canonical polygons BEFORE terrain tessellation, rather than building
    // a complete extra kilometre chunk merely to recover its outer few metres.
    public static RoadMeshData CreateClippedMeshData(Rect bounds)
    {
        var g=new ChunkPolygons();var source=Canonical;
        void Add(List<List<P>> target,List<List<P>> input)
        {foreach(var polygon in input){var clipped=ClipRect(polygon,bounds);if(clipped.Count>=3)target.Add(clipped);}}
        int x0=ChunkCoord(bounds.xMin),x1=ChunkCoord(bounds.xMax-.0001f),z0=ChunkCoord(bounds.yMin),z1=ChunkCoord(bounds.yMax-.0001f);
        for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
        {var c=source.Chunk(x,z,true);Add(g.Asphalt,c.Asphalt);Add(g.Paving,c.Paving);Add(g.Paint,c.Paint);Add(g.Islands,c.Islands);}
        var origin=new Vector3(bounds.xMin,0,bounds.yMin);
        return new RoadMeshData{Origin=origin,ChunkX=x0,ChunkZ=z0,Asphalt=Surface(g.Asphalt,origin,0),Sidewalks=Surface(g.Paving,origin,.12f),Markings=Surface(g.Paint,origin,.008f),Islands=Surface(g.Islands,origin,.12f),AsphaltPolygonCount=g.Asphalt.Count,SidewalkPolygonCount=g.Paving.Count,MarkingPolygonCount=g.Paint.Count};
    }
}
