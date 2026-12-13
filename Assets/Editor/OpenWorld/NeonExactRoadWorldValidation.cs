#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Tests the realized polygon union and actual MeshCollider support.
public static class NeonExactRoadWorldValidation
{
    [MenuItem("Neon District/Test/Exact road union and colliders")]
    public static void Run()
    {
        try { Validate(); if(Application.isBatchMode)EditorApplication.Exit(0); }
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void Validate()
    {
        ValidateSyntheticUnionAndLegacyOpening();
        ValidateRoundIslandGeometry();
        int rays=0,planes=0,sourceRays=0;float maxPlaneError=0;var provenLines=new HashSet<string>();
        var cells=new List<Vector2Int>();var seenCells=new HashSet<Vector2Int>();
        foreach(var segment in NeonExactRoadLayout.Shared.Segments)
            for(int z=Coord(segment.Bounds.yMin);z<=Coord(segment.Bounds.yMax);z++)for(int x=Coord(segment.Bounds.xMin);x<=Coord(segment.Bounds.xMax);x++)
                if(seenCells.Add(new Vector2Int(x,z)))cells.Add(new Vector2Int(x,z));
        cells.Sort((a,b)=>a.y!=b.y?a.y.CompareTo(b.y):a.x.CompareTo(b.x));
        foreach(var cell in cells)
        {
            var root=new GameObject("Exact road collider validation "+cell);
            try
            {
                var work=NeonExactRoadWorld.Build(root.transform,cell.x,cell.y);while(work.MoveNext()){}
                Physics.SyncTransforms();
                var data=NeonExactRoadWorld.CreateMeshData(cell.x,cell.y);
                CheckData(data.Asphalt,data.Origin,0,ref planes,ref maxPlaneError);
                CheckData(data.Sidewalks,data.Origin,.12f,ref planes,ref maxPlaneError);
                CheckData(data.Islands,data.Origin,.12f,ref planes,ref maxPlaneError);
                MeshCollider asphaltCollider=null;
                foreach(var collider in root.GetComponentsInChildren<MeshCollider>())
                {
                    var mesh=collider.sharedMesh;if(mesh==null||collider.name!=NeonExactRoadWorld.AsphaltName)continue;
                    asphaltCollider=collider;
                    var v=mesh.vertices;var t=mesh.triangles;int stride=Mathf.Max(3,(t.Length/600/3)*3);
                    for(int at=0;at+2<t.Length;at+=stride)
                    {
                        var p=collider.transform.TransformPoint((v[t[at]]+v[t[at+1]]+v[t[at+2]])/3f);
                        var ray=new Ray(p+Vector3.up*10,Vector3.down);
                        Require(collider.Raycast(ray,out var hit,20),"Actual generated asphalt MeshCollider supports a face sample");
                        Require(Mathf.Abs(hit.point.y-NeonExactRoadWorld.Height(new Vector2(p.x,p.z)))<.006f,"Collider agrees with common terrain-triangle height");rays++;
                    }
                }
                foreach(var segment in NeonExactRoadLayout.Shared.Segments)
                {
                    int steps=Mathf.Max(1,Mathf.CeilToInt((float)(segment.StationEnd-segment.StationStart)/12.5f));
                    for(int k=0;k<steps;k++)foreach(int side in new[]{-1,0,1})
                    {
                        float t=(k+.5f)/steps;Vector2 center=Vector2.LerpUnclamped(segment.A,segment.B,t);
                        Vector2 normal=Vector2.LerpUnclamped(segment.NativeNormalA,segment.NativeNormalB,t);
                        Vector2 p=center+normal*(segment.HalfWidth*.8f*side);
                        if(Coord(p.x)!=cell.x||Coord(p.y)!=cell.y||InsideIsland(p))continue;
                        Require(asphaltCollider!=null,"Every source lane has a physical asphalt owner chunk");
                        var origin=NeonExactRoadWorld.Point(p)+Vector3.up*4;
                        Require(asphaltCollider.Raycast(new Ray(origin,Vector3.down),out var hit,8),"Actual native-source lane sample has a continuous collider: "+segment.Id+" t="+t+" side="+side+" point="+p);
                        Require(Mathf.Abs(hit.point.y-NeonExactRoadWorld.Height(p))<.006f,"Native lane collider matches shared road height");
                        sourceRays++;provenLines.Add(segment.Line.Id);
                    }
                }
                Debug.Log("EXACT ROAD CHUNK PASS "+cell+" sourceRays="+sourceRays+" planeError="+maxPlaneError);
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
        var missing=new List<string>();foreach(var line in NeonExactRoadLayout.Shared.Lines)if(!provenLines.Contains(line.Id))missing.Add(line.Id);
        Require(missing.Count==0,"All "+NeonExactRoadLayout.Shared.Lines.Count+" original authored components have real lane support; missing="+string.Join(",",missing));
        var map=new List<Vector2>();NeonExactRoadWorld.AppendMapTriangles(map);
        foreach(var round in NeonExactRoundabouts.Definitions)
        {
            bool covered=false;for(int i=0;i+2<map.Count;i+=3)if(Contains(map[i],map[i+1],map[i+2],round.Center)){covered=true;break;}
            Require(!covered,"All twelve roundabout islands are absent from drivable map asphalt");
        }
        Debug.Log("EXACT ROAD WORLD PASS chunks="+cells.Count+" provenLines="+provenLines.Count+" sourceLaneRays="+sourceRays+" realColliderRays="+rays+" planarSamples="+planes+" maxPlaneError="+maxPlaneError+
            "; synthetic crossing/duplicate union area, sidewalk union, explicit legacy cuts, building isolation and twelve roundabout holes verified. Full-world vehicle, grade, route and FPS acceptance remains separate.");
    }
    static int Coord(float value)=>Mathf.FloorToInt((value+5000f)/1000f);
    static void ValidateRoundIslandGeometry()
    {
        Require(NeonExactRoundabouts.Definitions.Count==12,"Exactly twelve native round source records");
        foreach(var round in NeonExactRoundabouts.Definitions)
        {
            for(int i=0;i<round.Line.PointCount-1;i++)
            {
                Vector2 original=round.Line.PointsXZ[i];
                Require((round.InnerPolygon[i]-round.Center).sqrMagnitude<(original-round.Center).sqrMagnitude,"Derived island is radially inward: "+round.Line.Id);
                Require(!NeonExactRoundabouts.Contains(round.InnerPolygon,original),"Original native round point remains outside island: "+round.Line.Id);
                Vector2 next=round.Line.PointsXZ[i+1],normal=(round.Line.NormalsXZ[i]+round.Line.NormalsXZ[i+1])*.5f;
                foreach(int side in new[]{-1,0,1})
                {
                    Vector2 lane=(original+next)*.5f+normal*(round.Line.Width*.4f*side);
                    Require(!NeonExactRoundabouts.Contains(round.InnerPolygon,lane),"All original round lanes remain outside their island: "+round.Line.Id+" segment="+i+" side="+side);
                }
            }
        }
    }
    static bool InsideIsland(Vector2 p)
    {foreach(var round in NeonExactRoundabouts.Definitions)if(NeonExactRoundabouts.Contains(round.InnerPolygon,p))return true;return false;}
    static void ValidateSyntheticUnionAndLegacyOpening()
    {
        var root=new GameObject("Exact synthetic union validation");
        try
        {
            var legacy=GameObject.CreatePrimitive(PrimitiveType.Cube);legacy.name="Left sidewalk";legacy.transform.SetParent(root.transform,false);
            legacy.transform.position=new Vector3(50,.1f,57);legacy.transform.localScale=new Vector3(20,.3f,4);
            var removed=GameObject.CreatePrimitive(PrimitiveType.Cube);removed.name="Right sidewalk";removed.transform.SetParent(root.transform,false);
            removed.transform.position=new Vector3(50,.1f,50);removed.transform.localScale=new Vector3(2,.2f,2);
            var building=GameObject.CreatePrimitive(PrimitiveType.Cube);building.name="Residential facade";building.transform.SetParent(root.transform,false);
            building.transform.position=new Vector3(50,3,50);var buildingMesh=building.GetComponent<MeshFilter>().sharedMesh;
            var a=new NeonExactRoadWorld.Piece{Id="fixture:a",Points=new[]{new Vector2(0,50),new Vector2(100,50)},Normals=new[]{Vector2.up,Vector2.up},Width=10,Sidewalk=2};
            var b=new NeonExactRoadWorld.Piece{Id="fixture:b",Points=new[]{new Vector2(50,0),new Vector2(50,100)},Normals=new[]{Vector2.left,Vector2.left},Width=10,Sidewalk=2};
            var duplicate=new NeonExactRoadWorld.Piece{Id="fixture:duplicate",Points=a.Points,Normals=a.Normals,Width=10,Sidewalk=2};
            var work=NeonExactRoadWorld.Build(root.transform,5,5,new[]{a,b,duplicate});while(work.MoveNext()){}Physics.SyncTransforms();
            double asphalt=0,paving=0;
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                if(filter.name==NeonExactRoadWorld.AsphaltName)asphalt+=PlanarArea(filter.sharedMesh);
                if(filter.name==NeonExactRoadWorld.PavementName)paving+=PlanarArea(filter.sharedMesh);
            }
            Require(Math.Abs(asphalt-1900)<.02,"Crossing asphalt union area is1900m2 despite a full duplicate road; actual="+asphalt);
            Require(Math.Abs(paving-704)<.02,"Sidewalks are disjoint and exclude every asphalt intersection; actual="+paving);
            Require(legacy.GetComponent<MeshFilter>().sharedMesh.name.StartsWith("Exact opened:"),"Named old sidewalk mesh opened");
            Require(!legacy.GetComponent<BoxCollider>().enabled,"Old solid box collider disabled");
            var cut=legacy.GetComponent<MeshCollider>();Require(cut!=null,"Replacement exact sidewalk collider exists");
            Require(!cut.Raycast(new Ray(new Vector3(50,10,57),Vector3.down),out _,20),"Legacy curb has a real collision opening");
            Require(cut.Raycast(new Ray(new Vector3(42,10,57),Vector3.down),out _,20),"Unconflicted legacy pavement remains collidable");
            foreach(var collider in removed.GetComponents<Collider>())Require(!collider.enabled,"Fully removed pavement has no remaining solid collider");
            Require(ReferenceEquals(building.GetComponent<MeshFilter>().sharedMesh,buildingMesh)&&building.GetComponent<BoxCollider>().enabled,"Building geometry and collider untouched");
            var retainedRoad=GameObject.CreatePrimitive(PrimitiveType.Cube);retainedRoad.name="Roads retained connection fixture";retainedRoad.transform.SetParent(root.transform,false);
            retainedRoad.transform.position=new Vector3(75,.015f,65);retainedRoad.transform.localScale=new Vector3(10,.02f,40);
            Require(NeonExactRoadWorld.OpenNewPavementsAtLegacyRoads(root.transform)>0,"New sidewalk opens at retained ground-road approach");Physics.SyncTransforms();
            MeshCollider newWalk=null;
            foreach(var collider in root.GetComponentsInChildren<MeshCollider>())if(collider.name==NeonExactRoadWorld.PavementName)newWalk=collider;
            Require(newWalk!=null,"New sidewalk collider remains present");
            Require(!newWalk.Raycast(new Ray(new Vector3(75,5,56),Vector3.down),out _,10),"No12cm new-sidewalk collision barrier across retained road");
            Require(newWalk.Raycast(new Ray(new Vector3(65,5,56),Vector3.down),out _,10),"New sidewalk outside retained approach remains collidable");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
    static void CheckData(NeonExactRoadWorld.SurfaceData data,Vector3 origin,float lift,ref int count,ref float maximum)
    {
        if(data==null)return;int stride=Mathf.Max(3,(data.Triangles.Length/450/3)*3);
        for(int i=0;i+2<data.Triangles.Length;i+=stride)
        {
            Vector3 a=data.Vertices[data.Triangles[i]]+origin,b=data.Vertices[data.Triangles[i+1]]+origin,c=data.Vertices[data.Triangles[i+2]]+origin;
            Vector3 p=a*.19f+b*.37f+c*.44f;float error=Mathf.Abs(p.y-NeonExactRoadWorld.Height(new Vector2(p.x,p.z))-lift);
            maximum=Mathf.Max(maximum,error);Require(error<.006f,"Every surface face follows a single actual coarse/refined terrain plane");count++;
        }
    }
    static double PlanarArea(Mesh mesh)
    {
        var v=mesh.vertices;var t=mesh.triangles;double area=0;
        for(int i=0;i<t.Length;i+=3){var a=v[t[i]];var b=v[t[i+1]];var c=v[t[i+2]];area+=Math.Abs(((double)b.x-a.x)*((double)c.z-a.z)-((double)b.z-a.z)*((double)c.x-a.x))*.5;}
        return area;
    }
    static bool Contains(Vector2 a,Vector2 b,Vector2 c,Vector2 p)
    {
        double x=Cross(a,b,p),y=Cross(b,c,p),z=Cross(c,a,p);return(x>=0&&y>=0&&z>=0)||(x<=0&&y<=0&&z<=0);
    }
    static double Cross(Vector2 a,Vector2 b,Vector2 p)=>((double)b.x-a.x)*((double)p.y-a.y)-((double)b.y-a.y)*((double)p.x-a.x);
    static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException("EXACT ROAD WORLD FAIL: "+message);}
}
#endif
