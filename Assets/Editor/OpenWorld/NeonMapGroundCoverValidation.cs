#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Explicit native-physics regression proof. It writes only a report and
// destroys every temporary object/mesh it creates. Not a Windows/FPS test.
public static class NeonMapGroundCoverValidation
{
    const string Folder="Projektmaterial/Strassenausbau/CityCompletion20261113/Green";
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic;
    [Serializable] sealed class Witness{public string name,collider,colliderType,cover;public Vector3 point;public int triangle;public bool expected,actual,typedActualMesh;}
    [Serializable] sealed class Report
    {
        public string utc,error,mapSha256;
        public bool passed,actualNativePhysics=true,WindowsRendered=false,FPSMeasured=false;
        public int boundaryPartialTiles,rejectedOutsideTiles,ownerNeighbourControls,suzukaRawCells,nativeLawnLodRoots;
        public int terrainChunks,roadChunks,terrainColliders,positiveNativeGround,roadRejects,sidewalkRejects,roofRejects,spoofRejects,pavingTriangleRejects,waterRejects,populatedPatches,actualRootPoses,rootMaskFailures;
        public List<Witness> witnesses=new List<Witness>();
        public string scope="Actual generated native terrain triangle attributes/colliders, road and sidewalk MeshCollider rejection, real collider roof/name-spoof controls, instanced-paving mesh triangles, native water and actual original-grass/LOD footprint masks. Does not certify all rendered world surfaces, Windows driving, density appearance or FPS.";
    }
    public static void Run()
    {try{Validate();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    static void Drain(IEnumerator work){try{while(work.MoveNext())if(work.Current is IEnumerator nested)Drain(nested);}finally{(work as IDisposable)?.Dispose();}}
    static void Need(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    public static void Validate()
    {
        Need(!Application.isPlaying,"Offline native grass validation required");
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),mapSha256=NeonExactRoadLayout.Shared.SourceMapSha256};Directory.CreateDirectory(Folder);
        bool force=NeonExactRoadWorld.AuditForce;GameObject owner=null;
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonMapUrbanLayout.Prepare();
            owner=new GameObject("C11 owned actual native ground-cover proof");
            var targets=new[]{new Vector2(0,0),new Vector2(-1500,500),new Vector2(400,-1800),new Vector2(0,2800),new Vector2(-8,32),new Vector2(2800,-3000),new Vector2(3000,2900),new Vector2(4800,1400),new Vector2(6500,-1500)};
            var cells=new HashSet<Vector2Int>();var chunkRoots=new Dictionary<Vector2Int,GameObject>();foreach(var p in targets)cells.Add(NeonMapGrassSurface.RawCell(p));
            foreach(var cell in cells)
            {
                var root=new GameObject("Actual native cell "+cell);root.transform.SetParent(owner.transform,false);chunkRoots.Add(cell,root);
                Drain(NeonExactMapTerrain.BuildChunk(root.transform,cell.x,cell.y,true));report.terrainChunks++;
                Drain(NeonExactRoadWorld.Build(root.transform,cell.x,cell.y));report.roadChunks++;
            }
            Physics.SyncTransforms();
            var grass=owner.AddComponent<NeonInstancedGrass>();var sample=typeof(NeonInstancedGrass).GetMethod("Sample",Hidden);Need(sample!=null,"Actual runtime sampler missing");
            typeof(NeonInstancedGrass).GetMethod("Start",Hidden).Invoke(grass,null);
            var surface=sample.ReturnType;var valid=surface.GetField("valid");var isNative=surface.GetField("native");var mask=NeonMapGrassMask.Prepare();
            bool Grows(Vector3 p)=> (bool)valid.GetValue(sample.Invoke(grass,new object[]{p.x,p.z}));
            void Witness(string name,Vector3 p,bool expected,Collider collider=null,int triangle=-1)
            {
                var value=sample.Invoke(grass,new object[]{p.x,p.z});bool actual=(bool)valid.GetValue(value);
                report.witnesses.Add(new Witness{name=name,point=p,expected=expected,actual=actual,collider=collider!=null?collider.name:"none",colliderType=collider!=null?collider.GetType().Name:"none",triangle=triangle,cover=NeonExactMapTerrain.CoverAt(p.x,p.z).ToString(),typedActualMesh=actual&&(bool)isNative.GetValue(value)});
                Need(actual==expected,"Native ground-cover control failed: "+name+" at "+p.ToString("R"));
            }
            var worldTile=typeof(NeonInstancedGrass).GetMethod("WorldTile",Hidden);var sourcesReady=typeof(NeonInstancedGrass).GetMethod("SourcesReady",Hidden);
            bool TileReady(Vector2Int key){var arguments=new object[]{key,null};return (bool)sourcesReady.Invoke(grass,arguments)&&arguments[1] is Transform;}
            Need(NeonMapGrassSurface.RawCell(new Vector2(6500,-1500))==new Vector2Int(11,3),"Suzuka raw source cell was clamped to old grid");
            Need(NeonMapGrassSurface.InPhysicalDomain(new Vector2(6500,-1500))&&NeonMapGrassSurface.TryOwner(new Vector2(6500,-1500),out var suzukaOwner)&&NeonMapGrassSurface.OwnerReady(suzukaOwner),"Actual physical Suzuka raw owner incomplete");report.suzukaRawCells++;
            var partial=new Vector2Int(312,91);Need((bool)worldTile.Invoke(grass,new object[]{partial})&&TileReady(partial),"Partially physical boundary tile must resolve its actual interior source, not outside centre");report.boundaryPartialTiles++;
            var outside=new Vector2Int(313,91);Need(!(bool)worldTile.Invoke(grass,new object[]{outside})&&!NeonMapGrassSurface.InPhysicalDomain(new Vector2(5004,1464)),"Unphysical hills east of5000 must not masquerade as clamped main chunk9");report.rejectedOutsideTiles++;
            Witness("native source outside Hills boundary rejects",new Vector3(5004,0,1464),false);
            var neighbour=new Vector2Int(-1,2);Need(TileReady(neighbour),"Actual adjacent native owners not ready for seam control");report.ownerNeighbourControls++;
            var neighbourRoot=chunkRoots[new Vector2Int(5,5)];neighbourRoot.SetActive(false);Physics.SyncTransforms();Need(!TileReady(neighbour),"Native seam cached readiness ignored an actually disabled neighbour owner");report.ownerNeighbourControls++;
            neighbourRoot.SetActive(true);Physics.SyncTransforms();Need(TileReady(neighbour),"Reenabled actual adjacent source did not restore boundary readiness");report.ownerNeighbourControls++;
            var positives=new List<Vector3>();var positiveKinds=new HashSet<NeonExactMapTerrain.Cover>();
            foreach(var collider in owner.GetComponentsInChildren<MeshCollider>())
            {
                if(collider.TryGetComponent<NeonMapGrassSurface>(out _))report.terrainColliders++;
                var mesh=collider.sharedMesh;if(mesh==null)continue;var vertices=mesh.vertices;var indices=mesh.triangles;
                bool road=collider.name==NeonExactRoadWorld.AsphaltName,walk=collider.name==NeonExactRoadWorld.PavementName;
                for(int i=0;i<indices.Length;i+=3)
                {
                    Vector3 p=collider.transform.TransformPoint((vertices[indices[i]]+vertices[indices[i+1]]+vertices[indices[i+2]])/3);
                    if(road&&report.roadRejects<8){Witness("actual asphalt MeshCollider",p,false,collider,i/3);report.roadRejects++;}
                    if(walk&&report.sidewalkRejects<8){Witness("actual sidewalk MeshCollider",p,false,collider,i/3);report.sidewalkRejects++;}
                    if(!collider.TryGetComponent<NeonMapGrassSurface>(out _)||positiveKinds.Contains(NeonExactMapTerrain.CoverAt(p.x,p.z))||!mask.Clear(new Vector2(p.x,p.z),3)||!Grows(p))continue;
                    Need(collider.GetComponent<Renderer>()==null,"Fixture must exercise collider-only partition, not a material alias");
                    Need(collider.Raycast(new Ray(p+Vector3.up*100,Vector3.down),out var hit,200),"Actual native source triangle ray missing");
                    Need(NeonMapGrassSurface.IsGroundHit(hit,out _),"Actual ray triangle did not resolve original source-cover attribute");
                    Witness("native collider-only ground grows",p,true,collider,hit.triangleIndex);positiveKinds.Add(NeonExactMapTerrain.CoverAt(p.x,p.z));positives.Add(p);report.positiveNativeGround++;
                }
            }
            var boundaryPoint=new Vector3(4994,NeonExactMapTerrain.SurfaceHeight(4994,1464),1464);Witness("actual partial Hills boundary retains interior grass",boundaryPoint,true);positives.Add(boundaryPoint);
            Need(report.terrainColliders>0&&report.positiveNativeGround>=2&&report.roadRejects>0&&report.sidewalkRejects>0,"Native positive/asphalt/sidewalk corpus vacuous");
            var point=positives[0];
            var roof=GameObject.CreatePrimitive(PrimitiveType.Cube);roof.name=NeonExactMapTerrain.TerrainName;roof.transform.SetParent(owner.transform,false);roof.transform.position=point+Vector3.up*20;roof.transform.localScale=new Vector3(8,1,8);Physics.SyncTransforms();
            Witness("actual roof collider20m above ground",point,false,roof.GetComponent<Collider>());report.roofRejects++;UnityEngine.Object.DestroyImmediate(roof);Physics.SyncTransforms();
            var spoof=GameObject.CreatePrimitive(PrimitiveType.Plane);spoof.name=NeonExactMapTerrain.TerrainName;spoof.transform.SetParent(owner.transform,false);spoof.transform.position=point+Vector3.up*.5f;spoof.GetComponent<Renderer>().sharedMaterial=NeonLandscapeSurface.Ground;Physics.SyncTransforms();
            Witness("foreign Meadow-material/name-matching mesh has no native attribute",point,false,spoof.GetComponent<Collider>());report.spoofRejects++;UnityEngine.Object.DestroyImmediate(spoof);Physics.SyncTransforms();
            Witness("actual ground restored after roof/spoof removal",point,true);
            var frontage=Resources.Load<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.ResourcePath);
            foreach(var tile in frontage.tiles)
            {
                if(report.pavingTriangleRejects>=8)break;if(tile.paving==null)continue;var v=tile.paving.vertices;var t=tile.paving.triangles;
                for(int i=0;i<t.Length&&report.pavingTriangleRejects<8;i+=3){var p=(v[t[i]]+v[t[i+1]]+v[t[i+2]])/3;Need(!mask.Clear(new Vector2(p.x,p.z),.01f),"Instanced paving triangle without collider was not rejected");report.pavingTriangleRejects++;}
            }
            foreach(var fill in NeonMasterPlan.Load().Waters)
            {
                if(fill.triangles.Length<3)continue;var p=(fill.triangles[0]+fill.triangles[1]+fill.triangles[2])/3;
                if(NeonExactMapTerrain.CoverAt(p.x,p.y)!=NeonExactMapTerrain.Cover.Water)continue;Witness("actual native water polygon",new Vector3(p.x,0,p.y),false);report.waterRejects++;if(report.waterRejects==3)break;
            }
            Need(report.pavingTriangleRejects>0&&report.waterRejects>0,"Paving/water negative corpus vacuous");
            var populate=typeof(NeonInstancedGrass).GetMethod("Populate",Hidden);var radii=(float[])typeof(NeonInstancedGrass).GetField("nativeRadius",Hidden).GetValue(grass);var heights=(float[])typeof(NeonInstancedGrass).GetField("nativeHeight",Hidden).GetValue(grass);
            foreach(var origin in positives)
            {
                var key=new Vector2Int(Mathf.FloorToInt(origin.x/16),Mathf.FloorToInt(origin.z/16));var grid=Array.CreateInstance(surface,81);
                for(int n=0;n<81;n++)grid.SetValue(sample.Invoke(grass,new object[]{key.x*16+(n%9)*2f,key.y*16+(n/9)*2f}),n);
                var patch=populate.Invoke(null,new object[]{key,grid,true,true,mask,radii,heights});var arrays=(Matrix4x4[][][])patch.GetType().GetField("plants").GetValue(patch);int count=0;
                for(int s=0;s<arrays.Length;s++)foreach(var batch in arrays[s])foreach(var m in batch)
                {
                    float width=((Vector3)m.GetColumn(0)).magnitude,extent=radii[s]*width+heights[s]*Mathf.Sqrt(m.m01*m.m01+m.m21*m.m21)+.55f;
                    if(!mask.Clear(new Vector2(m.m03,m.m23),extent)||!NeonMapGrassSurface.ContainsPhysicalBounds(new Rect(m.m03-extent,m.m23-extent,extent*2,extent*2)))report.rootMaskFailures++;
                    Need(Grows(new Vector3(m.m03,m.m13,m.m23)),"Worker root escaped actual native ground/collider mask");count++;
                }
                if((bool)patch.GetType().GetField("nativeLawn").GetValue(patch))
                {
                    var roots=new HashSet<Vector3>();foreach(var batch in arrays[5])foreach(var m in batch)roots.Add(new Vector3(m.m03,m.m13,m.m23));
                    foreach(string name in new[]{"lawnMiddle","lawnFar"})foreach(var batch in (Matrix4x4[][])patch.GetType().GetField(name).GetValue(patch))foreach(var m in batch)
                    {
                        float extent=radii[5]*((Vector3)m.GetColumn(0)).magnitude+heights[5]*Mathf.Sqrt(m.m01*m.m01+m.m21*m.m21)+.55f;
                        Need(roots.Contains(new Vector3(m.m03,m.m13,m.m23))&&mask.Clear(new Vector2(m.m03,m.m23),extent)&&NeonMapGrassSurface.ContainsPhysicalBounds(new Rect(m.m03-extent,m.m23-extent,extent*2,extent*2)),"Photographic lawn LOD shifted an original root or escaped complete native source/wind exclusion");report.nativeLawnLodRoots++;
                    }
                }
                if(count>0){report.actualRootPoses+=count;report.populatedPatches++;}
            }
            Need(report.populatedPatches>0&&report.actualRootPoses>0&&report.rootMaskFailures==0,"Actual native populated-root validation failed/vacuous");
            report.passed=true;
        }
        catch(Exception e){report.error=e.ToString();throw;}
        finally
        {
            if(owner!=null)
            {
                var meshes=owner.GetComponentsInChildren<MeshFilter>(true).Select(f=>f.sharedMesh).Concat(owner.GetComponentsInChildren<MeshCollider>(true).Select(c=>c.sharedMesh)).Where(m=>m!=null&&!EditorUtility.IsPersistent(m)).Distinct().ToArray();
                UnityEngine.Object.DestroyImmediate(owner);foreach(var mesh in meshes)if(mesh!=null)UnityEngine.Object.DestroyImmediate(mesh);
            }
            NeonExactRoadWorld.AuditForce=force;File.WriteAllText(Folder+"/Actual-Native-Ground-Cover-Proof.json",JsonUtility.ToJson(report,true));
        }
    }
}
#endif
