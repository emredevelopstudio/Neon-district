using System.Collections.Generic;
using UnityEngine;

public sealed partial class NeonWorldMap
{
    readonly List<Vector2> referenceBuildingTriangles=new List<Vector2>();
    readonly List<Vector2> referenceMotorwayTriangles=new List<Vector2>();
    bool referenceMapPrepared;
    void PrepareReferenceMap()
    {
        if(referenceMapPrepared)return;
        foreach(var b in NeonMapUrbanLayout.Shared.Buildings)
            if(b.Placed)
            {
                var p=NeonMapBuildingPhysicalEnvelope.For(b).Corners();
                referenceBuildingTriangles.Add(p[0]);referenceBuildingTriangles.Add(p[1]);referenceBuildingTriangles.Add(p[2]);
                referenceBuildingTriangles.Add(p[0]);referenceBuildingTriangles.Add(p[2]);referenceBuildingTriangles.Add(p[3]);
            }
        NeonExactRoadWorld.AppendClassMapTriangles(referenceMotorwayTriangles,NeonMasterPlan.RoadClass.Motorway);
        referenceMapPrepared=true;
    }
    // Both map sizes draw the same final asphalt union as the actual road
    // MeshColliders, including private approaches and preserved circuits.
    // Decorative source rectangles are never shown as existing buildings.
    void DrawReferenceWorld(Rect viewport,Vector2 mapCenter,float span,bool large,Rect world)
    {
        PrepareReferenceMap();
        var look=MapStyle;
        if(large){GL.Color(look.outside);DrawWorldRect(world,viewport,mapCenter,span,true,world);}
        GL.Color(look.land);DrawWorldRect(NeonMasterPlan.Frame,viewport,mapCenter,span,large,world);
        foreach(var fill in plan.Ground)PlanFill(fill,viewport,mapCenter,span,large,world);
        foreach(var fill in plan.Waters)PlanFill(fill,viewport,mapCenter,span,large,world);
        GL.Color(look.Zone(null).building);
        DrawIndexedMapTriangles(referenceBuildingTriangles,viewport,mapCenter,span,large,world);
        GL.Color(look.main.fill);
        DrawIndexedMapTriangles(geometry.Triangles,viewport,mapCenter,span,large,world);
        GL.Color(look.motorway.fill);
        DrawIndexedMapTriangles(referenceMotorwayTriangles,viewport,mapCenter,span,large,world);
    }
}
