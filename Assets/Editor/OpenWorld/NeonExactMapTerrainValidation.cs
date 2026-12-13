#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class NeonExactMapTerrainValidation
{
    [Serializable] sealed class Result
    {
        public int format=2,nativeFills,nativeFillPointCoordinates,nativeOutlines,visibleReferences,chunks,groundFaces,waterFaces,colliderRays,sourceRoadSamples,waterRoadCrossings,boundaryRepresentabilityCases,colliderParts,mainWorldChunks,extensionChunks,physicalRuntimeChunks,visualOnlyChunks;
        public long exactColliderVertexChecks;
        public bool passed,isProductionReady=false,sourceXZChanged=false;
        public string terrainPolicy,geometryHash;
        public float maximumPlaneError,maximumSourceReferenceGrade,minimumWaterRoadClearance=float.PositiveInfinity;
        public Vector2 maximumGradeAt;
        public List<CollisionChunkCount> collisionChunks=new List<CollisionChunkCount>();
    }
    [Serializable] sealed class CollisionChunkCount
    {public int x,z,renderTriangles,collisionTriangles,colliders,originAdjustedParts;public float maximumLocalAxis;public bool wetDomain,runtimePhysical;}
    public static void Run()
    {
        try{Validate();if(Application.isBatchMode)EditorApplication.Exit(0);}
        catch(Exception error){Debug.LogException(error);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void Validate()
    {
        nativeBoundaries=null;
        if(!NeonMapRebuildMode.Enabled)throw new InvalidOperationException("Explicit fresh-map audit mode required.");
        var result=new Result{terrainPolicy=NeonExactMapTerrain.PolicyId,geometryHash=NeonExactMapTerrain.SourceGeometryHash};var native=NeonMasterPlan.Load();
        var expected=new List<int>();
        foreach(var group in new[]{native.Ground,native.Waters})foreach(var fill in group){result.nativeFills++;foreach(var p in fill.triangles){expected.Add(NeonExactRoadLayout.Bits(p.x));expected.Add(NeonExactRoadLayout.Bits(p.y));}}
        var actual=NeonExactMapTerrain.SourceFillPointBits;Require(expected.Count==actual.Count,"Native terrain coordinate count unchanged");for(int i=0;i<expected.Count;i++)Require(expected[i]==actual[i],"Native terrain fill coordinate bit unchanged at "+i);
        result.nativeFillPointCoordinates=actual.Count;result.nativeOutlines=native.Outlines.Count;Require(NeonExactMapTerrain.SourceOutlineCount==native.Outlines.Count,"Original district and contour outlines preserved as source data");
        result.visibleReferences=NeonMapRoadReferences.Visible.Count;Require(result.visibleReferences==4,"Only four actually visible circuit/access references support fresh terrain");
        Require(NeonExactMapTerrain.GroundHeight(5000,1500)>NeonExactMapTerrain.LandY+1,"Mapped eastern hills cross old kilometre axes without a raster dam");
        Require(Mathf.Abs(NeonExactMapTerrain.RoadReferenceHeight(3402.2231445f,2614.6933594f)-.025f)<.00001f,"Former 313-percent old-axis wall is absent from fresh native terrain");
        foreach(var line in NeonExactRoadLayout.Shared.Lines)
        {
            Vector2 previous=default;float last=0;bool first=true;
            for(int i=0;i+1<line.PointCount;i++)
            {
                int count=Math.Max(1,(int)Math.Ceiling((line.StationAtPoint(i+1)-line.StationAtPoint(i))/5));
                for(int k=0;k<=count;k++)
                {
                    var p=NeonExactRoadProfiles.Point(line,i,k/(double)count);float y=NeonExactMapTerrain.RoadReferenceHeight(p.x,p.y);result.sourceRoadSamples++;
                    if(!first&&Vector2.Distance(p,previous)>0){float grade=Mathf.Abs(y-last)/Vector2.Distance(p,previous);if(grade>result.maximumSourceReferenceGrade){result.maximumSourceReferenceGrade=grade;result.maximumGradeAt=p;}}first=false;previous=p;last=y;
                    if(NeonExactMapTerrain.WaterAt(p.x,p.y,out float water)){result.waterRoadCrossings++;result.minimumWaterRoadClearance=Mathf.Min(result.minimumWaterRoadClearance,y-water);Require(y-water>.3f,"Native road reference remains dry above mapped water "+line.Id+" "+p);}
                }
            }
        }
        foreach(var cell in AllGeneratedCells())
        {
            bool runtimePhysical=RuntimePhysical(cell);if(NeonWorldBounds.StreamsChunk(cell.x,cell.y))result.mainWorldChunks++;else result.extensionChunks++;if(runtimePhysical)result.physicalRuntimeChunks++;else result.visualOnlyChunks++;
            var data=NeonExactMapTerrain.CreateChunkData(cell.x,cell.y);var root=new GameObject("Native map terrain collider audit "+cell);var meshes=new List<Mesh>();
            try
            {
                var indices=new List<int>();foreach(var list in data.Ground.Triangles)indices.AddRange(list);
                var colliders=new List<Tuple<NeonExactMapTerrain.CollisionPart,MeshCollider>>();
                var collisionCount=new CollisionChunkCount{x=cell.x,z=cell.y,renderTriangles=indices.Count/3,runtimePhysical=runtimePhysical,wetDomain=NeonExactMapTerrain.NeedsShoreCollisionPartition(data.Ground)};
                var sourceCoverage=new bool[indices.Count/3];
                foreach(var part in NeonExactMapTerrain.CreateCollisionParts(data.Ground,data.Origin))
                {
                    collisionCount.colliders++;if(part.OriginAxesReset!=0)collisionCount.originAdjustedParts++;foreach(var p in part.Vertices)collisionCount.maximumLocalAxis=Mathf.Max(collisionCount.maximumLocalAxis,Mathf.Abs(p.x),Mathf.Abs(p.z));collisionCount.collisionTriangles+=part.Triangles.Length/3;
                    Require(part.Triangles.Length/3==part.SourceTriangles.Length,"Every collision triangle preserves one original render triangle identity");
                    for(int face=0;face<part.SourceTriangles.Length;face++)
                    {
                        int source=part.SourceTriangles[face];Require(source>=0&&source<sourceCoverage.Length&&!sourceCoverage[source],"Every original terrain triangle occurs exactly once in collision parts");sourceCoverage[source]=true;
                        for(int corner=0;corner<3;corner++)
                        {
                            result.exactColliderVertexChecks++;var original=data.Ground.Vertices[indices[source*3+corner]]+data.Origin;var restored=part.Vertices[part.Triangles[face*3+corner]]+part.Origin;
                            Require(NeonExactRoadLayout.Bits(original.x)==NeonExactRoadLayout.Bits(restored.x)&&NeonExactRoadLayout.Bits(original.y)==NeonExactRoadLayout.Bits(restored.y)&&NeonExactRoadLayout.Bits(original.z)==NeonExactRoadLayout.Bits(restored.z),"Actual collision and rendered world vertices remain binary32 identical");
                        }
                    }
                    var mesh=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.vertices=part.Vertices;mesh.triangles=part.Triangles;meshes.Add(mesh);
                    var owner=new GameObject("Actual terrain collision part");owner.transform.SetParent(root.transform,false);owner.transform.position=part.Origin;
                    var collider=owner.AddComponent<MeshCollider>();collider.cookingOptions=NeonExactMapTerrain.ColliderCooking;collider.sharedMesh=mesh;colliders.Add(Tuple.Create(part,collider));result.colliderParts++;
                }
                foreach(bool covered in sourceCoverage)Require(covered,"Original terrain render triangle missing from collision");
                Require(collisionCount.collisionTriangles==collisionCount.renderTriangles,"Collision retains the complete final render triangle multiset");
                Require(collisionCount.wetDomain||collisionCount.colliders==1,"Truly dry continuous terrain uses exactly one collider");result.collisionChunks.Add(collisionCount);
                Physics.SyncTransforms();
                int stride=Math.Max(3,indices.Count/450/3*3);
                for(int i=0;i+2<indices.Count;i+=3)
                {
                    var a=data.Ground.Vertices[indices[i]]+data.Origin;var b=data.Ground.Vertices[indices[i+1]]+data.Origin;var c=data.Ground.Vertices[indices[i+2]]+data.Origin;var normal=Vector3.Cross(b-a,c-a);if(Mathf.Abs(normal.y)<.000001f)continue;result.groundFaces++;
                    if(i%stride!=0)continue;var p=(a+b+c)/3;float expectedY=NeonExactMapTerrain.SurfaceHeight(p.x,p.z),error=Mathf.Abs(expectedY-p.y);
                    // The stored mesh has binary32 vertices. A centroid within
                    // 2mm of a native wet/dry domain edge can round to the other
                    // side of its vertical bank; never treat that as a Y plane.
                    if(error>.012f&&DomainBoundaryNear(native,new Vector2(p.x,p.z),.002f)){result.boundaryRepresentabilityCases++;continue;}
                    result.maximumPlaneError=Mathf.Max(result.maximumPlaneError,error);Require(error<.012f,"Actual terrain face matches common fresh-map surface plane at "+p+" error="+error);
                    if(DomainBoundaryNear(native,new Vector2(p.x,p.z),.002f)){result.boundaryRepresentabilityCases++;continue;}
                    var ray=new Ray(p+Vector3.up*20,Vector3.down);bool found=false;RaycastHit hit=default;int hitSource=-1;
                    foreach(var pair in colliders)
                    {
                        var bounds=pair.Item1.BoundsXZ;
                        if(p.x<bounds.xMin-.01f||p.x>bounds.xMax+.01f||p.z<bounds.yMin-.01f||p.z>bounds.yMax+.01f)continue;
                        if(pair.Item2.Raycast(ray,out var candidate,40)&&(!found||candidate.distance<hit.distance))
                        {found=true;hit=candidate;hitSource=candidate.triangleIndex>=0&&candidate.triangleIndex<pair.Item1.SourceTriangles.Length?pair.Item1.SourceTriangles[candidate.triangleIndex]:-1;}
                    }
                    Require(found,"Fresh native-map terrain MeshCollider supports face "+i+" at "+p+" in "+cell);
                    if(Mathf.Abs(hit.point.y-p.y)>=.012f)
                    {
                        string Face(int triangle)
                        {
                            if(triangle<0||triangle*3+2>=indices.Count)return "unavailable";
                            return (data.Ground.Vertices[indices[triangle*3]]+data.Origin).ToString("F9")+" / "+(data.Ground.Vertices[indices[triangle*3+1]]+data.Origin).ToString("F9")+" / "+(data.Ground.Vertices[indices[triangle*3+2]]+data.Origin).ToString("F9");
                        }
                        throw new InvalidOperationException("Actual terrain collision matches rendered plane: chunk="+cell+" face="+(i/3)+" centroid="+p.ToString("F6")+" hit="+hit.point.ToString("F6")+" hitFace="+hitSource+" expectedY="+expectedY+" normal="+normal.ToString("F9")+" sourceVertices="+Face(i/3)+" hitVertices="+Face(hitSource));
                    }
                    result.colliderRays++;
                }
                foreach(var triangles in data.Water.Triangles)for(int i=0;i+2<triangles.Length;i+=3)
                {
                    var p=(data.Water.Vertices[triangles[i]]+data.Water.Vertices[triangles[i+1]]+data.Water.Vertices[triangles[i+2]])/3+data.Origin;
                    Require(Mathf.Abs(p.y-NeonExactMapTerrain.WaterLevel)<.00001f,"Water retains one explicit source-bound level");Require(NeonExactMapTerrain.WaterAt(p.x,p.z,out _)||DomainBoundaryNear(native,new Vector2(p.x,p.z),.002f),"Water mesh remains inside original native water/pier domains");result.waterFaces++;
                }
                result.chunks++;
            }
            finally{UnityEngine.Object.DestroyImmediate(root);foreach(var mesh in meshes)UnityEngine.Object.DestroyImmediate(mesh);}
        }
        var after=NeonExactMapTerrain.SourceFillPointBits;for(int i=0;i<actual.Count;i++)Require(actual[i]==after[i],"Building terrain never changes native source coordinates");
        result.passed=true;const string folder="Projektmaterial/Strassenausbau/ExakteKarte/Hoehenanalyse";Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"NeueKarte-Terrain-Pruefung.json"),JsonUtility.ToJson(result,true),new UTF8Encoding(false));
        Debug.Log("EXACT MAP TERRAIN PASS fills="+result.nativeFills+" originalCoordinates="+result.nativeFillPointCoordinates+" outlines="+result.nativeOutlines+" chunks="+result.chunks+" colliderParts="+result.colliderParts+" colliderRays="+result.colliderRays+" waterFaces="+result.waterFaces+" maxPlaneError="+result.maximumPlaneError+" referenceGrade="+result.maximumSourceReferenceGrade+" policy="+result.terrainPolicy);
    }
    static List<Tuple<Vector2,Vector2>> nativeBoundaries;
    static bool DomainBoundaryNear(NeonMasterPlan native,Vector2 p,float tolerance)
    {
        if(nativeBoundaries==null)
        {
            nativeBoundaries=new List<Tuple<Vector2,Vector2>>();
            foreach(var fill in native.Waters)
            {
                var edges=new Dictionary<string,Tuple<int,Vector2,Vector2>>(StringComparer.Ordinal);
                for(int i=0;i+2<fill.triangles.Length;i+=3)for(int k=0;k<3;k++)
                {var a=fill.triangles[i+k];var b=fill.triangles[i+(k+1)%3];string ka=NeonExactRoadLayout.Bits(a.x)+":"+NeonExactRoadLayout.Bits(a.y),kb=NeonExactRoadLayout.Bits(b.x)+":"+NeonExactRoadLayout.Bits(b.y),key=StringComparer.Ordinal.Compare(ka,kb)<=0?ka+"|"+kb:kb+"|"+ka;if(edges.TryGetValue(key,out var e))edges[key]=Tuple.Create(e.Item1+1,e.Item2,e.Item3);else edges.Add(key,Tuple.Create(1,a,b));}
                foreach(var e in edges.Values)if(e.Item1==1)nativeBoundaries.Add(Tuple.Create(e.Item2,e.Item3));
            }
        }
        foreach(var edge in nativeBoundaries){var d=edge.Item2-edge.Item1;float t=d.sqrMagnitude>0?Mathf.Clamp01(Vector2.Dot(p-edge.Item1,d)/d.sqrMagnitude):0;if(Vector2.Distance(p,edge.Item1+d*t)<=tolerance)return true;}return false;
    }
    // Same main-world and remaining-frame enumeration as the production
    // streamer + NeonMapExtensionTerrain.Start. Visual-only terrain is tested
    // too, but recorded separately from physically collidable runtime tiles.
    static IEnumerable<Vector2Int> AllGeneratedCells()
    {
        Rect frame=NeonMasterPlan.Frame;
        int x0=Mathf.FloorToInt((frame.xMin+5000)/1000),x1=Mathf.CeilToInt((frame.xMax+5000)/1000)-1;
        int z0=Mathf.FloorToInt((frame.yMin+5000)/1000),z1=Mathf.CeilToInt((frame.yMax+5000)/1000)-1;
        for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)yield return new Vector2Int(x,z);
    }
    static bool RuntimePhysical(Vector2Int cell)
    {
        if(NeonWorldBounds.StreamsChunk(cell.x,cell.y))return true;
        Rect site=NeonSuzukaSite.Bounds;site=Rect.MinMaxRect(site.xMin-200,site.yMin-200,site.xMax+200,site.yMax+200);
        return new Rect(-5000+cell.x*1000,-5000+cell.y*1000,1000,1000).Overlaps(site);
    }
    static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
}
#endif
