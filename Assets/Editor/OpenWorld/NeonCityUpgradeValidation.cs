#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

public static class NeonCityUpgradeValidation
{
    const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Static;
    [Serializable] sealed class Row {public string name;public bool passed;public int renderers,slices,colliderHits,compactWindowRenderers,uv2Triangles;public double maxSliceMs,maxVertexError,firstMoveNextMs;public string slowestSlice;}
    [Serializable] sealed class Report {public string utc,scope;public bool passed;public bool editorOwnerCallbacksExplicitlyInvoked;public bool runtimeOwnerCallbackDeliveryVerified=false;public List<Row> cases=new List<Row>();public List<string> failures=new List<string>();}
    static readonly Type Baseline=typeof(NeonExactRoadReconciliationValidation);
    static readonly Type Visual=typeof(NeonExactPoiPlayModeAudit);
    static object InvokeVisual(string method,params object[] args)=>Visual.GetMethod(method,Hidden).Invoke(null,args);
    static object Invoke(string method,params object[] args)=>Baseline.GetMethod(method,Hidden).Invoke(null,args);
    static string Hash(GameObject root){var state=Invoke("Snapshot",root);return (string)state.GetType().GetField("Hash").GetValue(state);}
    static void Require(bool condition,string reason){if(!condition)throw new InvalidOperationException(reason);}
    static void Drain(IEnumerator work){try{while(work.MoveNext()){}}finally{(work as IDisposable)?.Dispose();}}
    static string Output()
    {var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-upgrade-proof-output");Require(at>=0&&at+1<args.Length&&Path.IsPathRooted(args[at+1]),"Absolute proof output required");Directory.CreateDirectory(args[at+1]);return args[at+1];}
    static void Run(Action<Report> validate,string name,string scope)
    {
        string output=Output();var report=new Report{utc=DateTime.UtcNow.ToString("o"),scope=scope};bool force=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;
        var field=Baseline.GetField("report",Hidden);object saved=field.GetValue(null);field.SetValue(null,Activator.CreateInstance(field.FieldType,true));
        try{NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();NeonMapUrbanLayout.Prepare();validate(report);report.passed=true;}
        catch(Exception e){report.failures.Add(e.ToString());Debug.LogException(e);}
        finally{field.SetValue(null,saved);NeonExactRoadWorld.AuditForce=force;NeonExactPoiLayout.AuditForce=poi;File.WriteAllText(Path.Combine(output,name+".json"),JsonUtility.ToJson(report,true));}
        Debug.Log(name+" "+(report.passed?"PASS":"FAIL")+" cases="+report.cases.Count);if(Application.isBatchMode)EditorApplication.Exit(report.passed?0:1);
    }
    public static void RunRoadBuild()=>Run(ValidateRoadBuild,"Streamed-Road-Build-Proof","Original unchanged canonical Build versus cold-cache scheduled BuildStreamed; complete mesh/attribute/submesh/renderer/collider data, cancellation followed by original synchronous cache recovery. Canonical global source-index initialization is measured separately on the first MoveNext. Editor timing is not Windows FPS acceptance.");
    static void ValidateRoadBuild(Report report)
    {
        string expected55=null;
        for(int x=3;x<=9;x++)for(int z=0;z<=7;z++)
        {
            if(z==0&&x!=8&&x!=9)continue;
            var old=new GameObject("Road proof "+x+","+z);var scheduled=new GameObject(old.name);var row=new Row{name=x+","+z};report.cases.Add(row);
            try
            {
                Drain(NeonExactRoadWorld.Build(old.transform,x,z));string expected=Hash(old);if(x==5&&z==5)expected55=expected;
                NeonExactRoadWorld.ResetCache(); // new actual cold source+chunk, never warmed by the baseline build
                var iterator=NeonExactRoadWorld.BuildStreamed(scheduled.transform,x,z);var timer=new System.Diagnostics.Stopwatch();
                try{while(true){timer.Restart();bool more=iterator.MoveNext();timer.Stop();if(row.slices==0)row.firstMoveNextMs=timer.Elapsed.TotalMilliseconds;if(timer.Elapsed.TotalMilliseconds>row.maxSliceMs){row.maxSliceMs=timer.Elapsed.TotalMilliseconds;row.slowestSlice=iterator.Current as string;}CheckCompleteColliders(scheduled);if(!more)break;row.slices++;}}
                finally{(iterator as IDisposable)?.Dispose();}
                row.renderers=scheduled.GetComponentsInChildren<MeshRenderer>(true).Length;Require(Hash(scheduled)==expected,"Scheduled road geometry differs at "+row.name);Invoke("CheckBindings",old,scheduled);Physics.SyncTransforms();object[] args={old,scheduled,0};InvokeArray("CheckColliderWitnesses",args);row.colliderHits=(int)args[2];row.passed=true;
            }
            finally{DestroyEditorRoadFixture(old,report);DestroyEditorRoadFixture(scheduled,report);}
        }
        Require(report.cases.Count==51,"All main/Ring road cells must be compared");
        foreach(string stop in new[]{"Exact source asphalt partitions","Exact source sidewalk partitions","Exact source marking partitions","Exact asphalt upload and collider","Exact sidewalk upload and collider"})
        {
            NeonExactRoadWorld.ResetCache();
            var known=new HashSet<Mesh>(Resources.FindObjectsOfTypeAll<Mesh>());var root=new GameObject("Cancelled scheduled road");var iterator=NeonExactRoadWorld.BuildStreamed(root.transform,5,5,.001);bool reached=false;
            try{while(iterator.MoveNext()){CheckCompleteColliders(root);if((string)iterator.Current==stop){reached=true;break;}}Require(reached,"Cancellation phase not reached: "+stop);}
            finally{(iterator as IDisposable)?.Dispose();DestroyEditorRoadFixture(root,report);}
            var recovered=new GameObject("Road proof 5,5");
            try{Drain(NeonExactRoadWorld.Build(recovered.transform,5,5));Require(Hash(recovered)==expected55,"Cancellation corrupted the original synchronous partition cache: "+stop);}
            finally{DestroyEditorRoadFixture(recovered,report);}
            foreach(var mesh in Resources.FindObjectsOfTypeAll<Mesh>())Require(known.Contains(mesh),"Cancelled road builder leaked mesh "+mesh.name);
            report.cases.Add(new Row{name="cancel "+stop,passed=true});
        }
    }
    // Non-ExecuteAlways MonoBehaviour lifecycle callbacks are not dispatched
    // reliably by an edit-mode DestroyImmediate. Invoke ONLY the actual mesh
    // owners' unchanged production destructor, preserving detection of unowned
    // mesh leaks. Callback delivery itself must be verified in Play/Windows.
    static void DestroyEditorRoadFixture(GameObject root,Report report)
    {
        if(root==null)return;
        foreach(var owner in root.GetComponentsInChildren<OpenWorldGeneratedMesh>(true))
        {
            var mesh=owner.mesh;var filter=owner.GetComponent<MeshFilter>();
            Require(mesh!=null&&filter!=null&&filter.sharedMesh==mesh,"Road generated mesh lacks its correct production owner");
            foreach(var collider in owner.GetComponents<MeshCollider>())Require(collider.sharedMesh==mesh,"Road collider differs from the owned mesh");
            typeof(OpenWorldGeneratedMesh).GetMethod("OnDestroy",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(owner,null);
            report.editorOwnerCallbacksExplicitlyInvoked=true;
        }
        UnityEngine.Object.DestroyImmediate(root);
    }
    static object InvokeArray(string method,object[] args)=>Baseline.GetMethod(method,Hidden).Invoke(null,args);
    static void CheckCompleteColliders(GameObject root)
    {
        foreach(var collider in root.GetComponentsInChildren<MeshCollider>(true))
        {var filter=collider.GetComponent<MeshFilter>();Require(!collider.enabled||(collider.sharedMesh!=null&&filter!=null&&collider.sharedMesh==filter.sharedMesh),"Partially published road collider");}
    }
    sealed class Draw {public MeshRenderer Renderer;public Mesh Mesh;public object Geometry;public Vector4[] Uv1,Uv2;public int Uv1Dimension,Uv2Dimension;public bool CompactWindows;public int[][] Indices;public Material[] Materials;public Vector3 Position,Scale;public Quaternion Rotation;public bool Far;}
    public static void RunFarBatching()=>Run(ValidateFarBatching,"Native-Far-Batching-Proof","Actual native architecture before/after runtime static batching. Original transforms, collider state, all LOD references, triangle world geometry, UV0/UV1/UV2 with actual per-draw triangle indices/dimensions, normals and material references are checked; nonzero actually batched compact-window UV2 is required; no rendered performance claim.");
    static void ValidateFarBatching(Report report)
    {
        int totalBatched=0,totalCompactWindows=0,totalUv2Triangles=0;
        foreach(var cell in new[]{new Vector2Int(5,5),new Vector2Int(4,5),new Vector2Int(5,4)})
        {
            var root=new GameObject("Native urban batching proof "+cell);var row=new Row{name=cell.ToString()};report.cases.Add(row);
            try
            {
                Drain(NeonMapUrbanLayout.BuildChunk(root.transform,cell.x,cell.y));var urban=root.transform.GetChild(0);
                var lods=new Dictionary<LODGroup,LOD[]>();foreach(var group in root.GetComponentsInChildren<LODGroup>(true))lods[group]=group.GetLODs();
                var colliders=new Dictionary<BoxCollider,(Vector3 center,Vector3 size,Matrix4x4 world,bool enabled)>();foreach(var c in root.GetComponentsInChildren<BoxCollider>(true))colliders[c]=(c.center,c.size,c.transform.localToWorldMatrix,c.enabled);
                var far=new HashSet<Renderer>();foreach(Transform holder in urban)if(holder.Find("Map-native existing district architecture collision")!=null)foreach(var group in holder.GetComponentsInChildren<LODGroup>(true)){var levels=group.GetLODs();if(levels.Length>=3)foreach(var r in levels[levels.Length-1].renderers)far.Add(r);}
                var draws=new List<Draw>();
                foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var filter=renderer.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)continue;
                    var mesh=filter.sharedMesh;var data=InvokeVisual("ReadDrawMesh",mesh,0,mesh.subMeshCount,renderer.localToWorldMatrix);
                    var uv1=Uv(mesh,1,out int dimension1);var uv2=Uv(mesh,2,out int dimension2);
                    bool compact=false;foreach(var material in renderer.sharedMaterials)if(material!=null&&material.shader!=null&&material.shader.name=="NeonDistrict/MapFacade/Compact grid windows")compact=true;
                    if(compact)Require(dimension1==4&&dimension2==4&&uv1.Length==mesh.vertexCount&&uv2.Length==mesh.vertexCount,"Actual compact-window source must contain complete float4 UV1/UV2");
                    draws.Add(new Draw{Renderer=renderer,Mesh=mesh,Geometry=data,Uv1=uv1,Uv2=uv2,Uv1Dimension=dimension1,Uv2Dimension=dimension2,CompactWindows=compact,Indices=Indices(data),Materials=renderer.sharedMaterials,Position=renderer.transform.localPosition,Rotation=renderer.transform.localRotation,Scale=renderer.transform.localScale,Far=far.Contains(renderer)});
                }
                var timer=new System.Diagnostics.Stopwatch();var iterator=NeonUrbanSpatialStaticBatching.Build(urban);
                try{while(true){timer.Restart();bool more=iterator.MoveNext();timer.Stop();row.maxSliceMs=Math.Max(row.maxSliceMs,timer.Elapsed.TotalMilliseconds);if(!more)break;row.slices++;}}
                finally{(iterator as IDisposable)?.Dispose();}
                foreach(var draw in draws)
                {
                    var r=draw.Renderer;Require(r.transform.localPosition.Equals(draw.Position)&&r.transform.localRotation.Equals(draw.Rotation)&&r.transform.localScale.Equals(draw.Scale),"Building transform changed");
                    var materials=r.sharedMaterials;Require(materials.Length==draw.Materials.Length,"Material slot count changed");for(int i=0;i<materials.Length;i++)Require(materials[i]==draw.Materials[i],"Material reference changed");
                    var mesh=r.GetComponent<MeshFilter>().sharedMesh;
                    if(!r.isPartOfStaticBatch){Require(mesh==draw.Mesh,"Unbatched near/prefab mesh changed");if(draw.Far){CheckUv(draw.Uv1,draw.Uv1Dimension,mesh,1,draw.Indices,draw.Indices);CheckUv(draw.Uv2,draw.Uv2Dimension,mesh,2,draw.Indices,draw.Indices);}continue;}
                    Require(draw.Far,"Near facade or external prefab was batched");totalBatched++;row.renderers++;
                    var actual=InvokeVisual("ReadDrawMesh",mesh,r.subMeshStartIndex,draw.Materials.Length,r.localToWorldMatrix);var evidenceType=Visual.GetNestedType("VisualConversion",BindingFlags.NonPublic);var evidence=Activator.CreateInstance(evidenceType,true);
                    Require((bool)InvokeVisual("MatchDrawGeometry",draw.Geometry,actual,evidence),"Actual batched world/UV0/normal triangles differ");
                    row.maxVertexError=Math.Max(row.maxVertexError,(float)evidenceType.GetField("maximumWorldVertexError").GetValue(evidence));
                    var actualIndices=Indices(actual);
                    CheckUv(draw.Uv1,draw.Uv1Dimension,mesh,1,draw.Indices,actualIndices);
                    CheckUv(draw.Uv2,draw.Uv2Dimension,mesh,2,draw.Indices,actualIndices);
                    if(draw.Uv2.Length>0)foreach(var sub in draw.Indices){row.uv2Triangles+=sub.Length/3;totalUv2Triangles+=sub.Length/3;}
                    if(draw.CompactWindows){Require(draw.Uv2Dimension==4&&draw.Uv2.Length>0,"Batched compact-window control lacks source UV2");totalCompactWindows++;row.compactWindowRenderers++;}
                }
                foreach(var pair in lods){var after=pair.Key.GetLODs();Require(after.Length==pair.Value.Length,"LOD count changed");for(int l=0;l<after.Length;l++){Require(after[l].screenRelativeTransitionHeight==pair.Value[l].screenRelativeTransitionHeight&&after[l].renderers.Length==pair.Value[l].renderers.Length,"LOD thresholds/count changed");for(int r=0;r<after[l].renderers.Length;r++)Require(after[l].renderers[r]==pair.Value[l].renderers[r],"LOD renderer reference changed");}}
                foreach(var pair in colliders){var a=pair.Key;var b=pair.Value;Require(a.center.Equals(b.center)&&a.size.Equals(b.size)&&a.enabled==b.enabled&&a.transform.localToWorldMatrix.Equals(b.world),"Physical building collider changed");}
                row.passed=true;
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
        Require(totalBatched>0,"No actual native far renderer was batched");
        Require(totalCompactWindows>0&&totalUv2Triangles>0,"UV2 proof is vacuous: no actual compact-window renderer with indexed UV2 was batched");
    }
    static int[][] Indices(object draw)=>draw==null?throw new InvalidOperationException("Missing readable draw geometry"):(int[][])draw.GetType().GetField("triangles").GetValue(draw);
    static void CheckUv(Vector4[] source,int sourceDimension,Mesh mesh,int channel,int[][] sourceIndices,int[][] actualIndices)
    {
        var values=Uv(mesh,channel,out int dimension);
        // Unity may union an additional stream into a combined mesh whose
        // individual source lacked it; only existing source streams constrain it.
        if(source.Length==0){Require(sourceDimension==0,"Missing source UV stream has a dimension");return;}
        Require(sourceDimension>0&&dimension==sourceDimension&&values.Length==mesh.vertexCount,"UV"+channel+" presence/dimension/vertex coverage changed");
        Require(sourceIndices.Length==actualIndices.Length,"UV"+channel+" submesh range changed");
        for(int sub=0;sub<sourceIndices.Length;sub++)
        {
            Require(sourceIndices[sub].Length==actualIndices[sub].Length,"UV"+channel+" actual draw range differs");
            for(int i=0;i<sourceIndices[sub].Length;i++)
            {
                int before=sourceIndices[sub][i],after=actualIndices[sub][i];
                Require((uint)before<(uint)source.Length&&(uint)after<(uint)values.Length,"UV"+channel+" indexed vertex out of range");
                Require(source[before].Equals(values[after]),"Actual draw-indexed facade UV"+channel+" changed");
            }
        }
    }
    static Vector4[] Uv(Mesh mesh,int channel,out int dimension)
    {
        Require(channel==1||channel==2,"Only actual extra facade UV1/UV2 streams are expected");dimension=0;
        var method=typeof(MeshUtility).GetMethod("AcquireReadOnlyMeshData",BindingFlags.Public|BindingFlags.Static,null,new[]{typeof(Mesh)},null);
        using(var data=method!=null?(Mesh.MeshDataArray)method.Invoke(null,new object[]{mesh}):Mesh.AcquireReadOnlyMeshData(mesh))
        {
            var attribute=(UnityEngine.Rendering.VertexAttribute)((int)UnityEngine.Rendering.VertexAttribute.TexCoord0+channel);
            if(!data[0].HasVertexAttribute(attribute))return Array.Empty<Vector4>();dimension=data[0].GetVertexAttributeDimension(attribute);
            using(var values=new NativeArray<Vector4>(data[0].vertexCount,Allocator.Temp)){data[0].GetUVs(channel,values);return values.ToArray();}
        }
    }
}
#endif
