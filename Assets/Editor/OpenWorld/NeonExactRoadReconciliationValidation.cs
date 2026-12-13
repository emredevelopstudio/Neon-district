#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Real production builders and frozen authored scene meshes are inputs. The
// unchanged synchronous public API is the independent old implementation.
public static class NeonExactRoadReconciliationValidation
{
    const string ScenePath="Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    [Serializable] sealed class Row
    {
        public string name,scope,beforeSha256,synchronousSha256,incrementalSha256;
        public int filters,changedMeshes,legacyChangedMeshes,newPavementChangedMeshes,slices,cancellationChecks,colliderWitnesses,colliderRayHits;
        public long triangles;
        public double synchronousMilliseconds,maximumMoveNextMilliseconds,maximumMeshCommitMilliseconds,maximumColliderCommitMilliseconds;
        public double legacyPlanAreaRemoved,newPavementPlanAreaRemoved;
        public bool bitIdentical,materialsAndLodsIdentical,cancellationApplicable,cancellationLifetimePassed;
    }
    [Serializable] sealed class Report
    {
        public string utc,mapShaBefore,mapShaAfter,sceneShaBefore,sceneShaAfter,oldRoadSourceSha256;
        public bool passed,actualVehicleDrivePassed=false,fpsApproved=false,productionAcceptance=false;
        public int maxInputMaterialSlots,maxInputUvChannels,inputUInt16Meshes,inputUInt32Meshes;
        public string scope="Editor comparison of real late-streamed native/urban/destination/house meshes and separately labelled authored legacy conflict meshes. Original synchronous implementation versus cooperative implementation; every stored vertex/attribute/index, renderer/material/LOD binding, collider/transform and targeted collider ray is compared. Does not certify rendered-player FPS or approve a build.";
        public List<Row> cases=new List<Row>();public List<string> failures=new List<string>();
    }
    static Report report;static string output;static int cancelSerial;
    public static void Run()
    {
        bool force=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;Scene preview=default,authored=default;GameObject holder=null;
        report=new Report{utc=DateTime.UtcNow.ToString("o"),mapShaBefore=FileHash("Assets/Resources/NeonMap/MasterPlan.txt"),sceneShaBefore=FileHash(ScenePath),oldRoadSourceSha256=FileHash("Assets/Scripts/OpenWorld/NeonExactRoadWorld.cs")};
        try
        {
            var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-reconciliation-output");
            if(at<0||at+1>=args.Length||!Path.IsPathRooted(args[at+1]))throw new InvalidOperationException("Explicit absolute diagnostic output required");
            output=args[at+1];Directory.CreateDirectory(output);
            NeonExactRoadWorld.AuditForce=true;NeonExactPoiLayout.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();NeonMapUrbanLayout.Prepare();
            preview=EditorSceneManager.NewPreviewScene();holder=new GameObject("TEMP reconciliation validation");SceneManager.MoveGameObjectToScene(holder,preview);
            var destinations=typeof(NeonExactPrivateAccess).Assembly.GetType("NeonDestinations",true).GetMethod("BuildChunk",BindingFlags.Static|BindingFlags.NonPublic);
            foreach(var cell in new[]{new Vector2Int(5,5),new Vector2Int(5,4),new Vector2Int(5,3),new Vector2Int(4,5),new Vector2Int(3,1),new Vector2Int(3,5),new Vector2Int(5,6),new Vector2Int(6,3),new Vector2Int(7,2)})
            {
                var root=new GameObject("Actual chunk "+cell.x+","+cell.y);root.transform.SetParent(holder.transform,false);
                try
                {
                    Drain(NeonExactRoadWorld.Build(root.transform,cell.x,cell.y));
                    Drain(NeonMapUrbanLayout.BuildChunk(root.transform,cell.x,cell.y));
                    destinations.Invoke(null,new object[]{root.transform,cell.x,cell.y});NeonFontanellesHouse.BuildChunk(root.transform,cell.x,cell.y);
                    CheckCase(root,"production late chunk "+cell,"Production native roads, actual persisted urban prefab/PBR meshes, actual destinations and functional house builder.",true);
                }
                finally{UnityEngine.Object.DestroyImmediate(root);}
            }
            authored=EditorSceneManager.OpenPreviewScene(ScenePath);
            var regression=new GameObject("Actual authored source conflict regression");regression.transform.SetParent(holder.transform,false);
            try
            {
                Drain(NeonExactRoadWorld.Build(regression.transform,5,5));
                var copyRoot=new GameObject("Copied authored roots");copyRoot.transform.SetParent(regression.transform,false);
                var transforms=new Dictionary<Transform,Transform>();MeshFilter first=null;int copied=0;
                foreach(var sourceRoot in authored.GetRootGameObjects())foreach(var source in sourceRoot.GetComponentsInChildren<MeshFilter>(true))
                {
                    if(!Selected(source.name)||source.sharedMesh==null||!source.sharedMesh.isReadable)continue;
                    CopySource(source,copyRoot.transform,transforms);first=first??source;copied++;
                }
                Require(copied>0,"Authored source regression has no genuine selected meshes");
                CheckCase(regression,"authored scene road/paving conflicts","Unmoved authored road/sidewalk source meshes intentionally retained only in this regression fixture, against real native road bands. Not a new production road.",true);
                if(first!=null)
                {
                    var variant=new GameObject("Actual source attribute variant");variant.transform.SetParent(regression.transform,false);
                    variant.transform.SetPositionAndRotation(first.transform.position,first.transform.rotation);variant.transform.localScale=first.transform.lossyScale;
                    var mesh=UnityEngine.Object.Instantiate(first.sharedMesh);mesh.name=first.sharedMesh.name+" explicit attribute regression";mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
                    var all=mesh.triangles;var a=new List<int>();var b=new List<int>();for(int i=0;i+2<all.Length;i+=3){var list=(i/3)%2==0?a:b;list.Add(all[i]);list.Add(all[i+1]);list.Add(all[i+2]);}
                    mesh.subMeshCount=2;mesh.SetTriangles(a,0);mesh.SetTriangles(b,1);
                    var colors=new Color[mesh.vertexCount];var uv1=new Vector2[mesh.vertexCount];for(int i=0;i<colors.Length;i++){colors[i]=new Color((i%7)/7f,.31f,.73f,1);uv1[i]=new Vector2(i*.017f,i*.031f);}mesh.colors=colors;mesh.uv2=uv1;
                    variant.name=first.name;variant.AddComponent<MeshFilter>().sharedMesh=mesh;variant.AddComponent<MeshRenderer>().sharedMaterials=new[]{NeonRoadSurface.Shared,NeonLandscapeSurface.Paving};variant.AddComponent<MeshCollider>().sharedMesh=mesh;variant.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;
                    CheckCase(regression,"authored source attribute/index variant","Same actual authored source geometry, explicit regression-only two-submesh/two-material, UV1/colors/UInt32 input variant. Baseline and sliced APIs receive identical inputs; no production asset is modified.",true);
                }
            }
            finally{UnityEngine.Object.DestroyImmediate(regression);}
            double legacy=0,paving=0;int cancellations=0,rayHits=0;foreach(var row in report.cases){legacy+=row.legacyPlanAreaRemoved;paving+=row.newPavementPlanAreaRemoved;cancellations+=row.cancellationChecks;rayHits+=row.colliderRayHits;}
            Require(legacy>.001&&paving>.001,"Comparison must actually remove positive-area legacy AND new-pavement faces; not a vacuous unchanged-mesh test");
            Require(report.maxInputMaterialSlots>=2&&report.maxInputUvChannels>=2&&report.inputUInt16Meshes>0&&report.inputUInt32Meshes>0,"Actual/explicit attribute fixture input coverage is incomplete");
            Require(cancellations>=2&&rayHits>0,"Cancellation and physical collider witnesses must be nonempty");
            report.mapShaAfter=FileHash("Assets/Resources/NeonMap/MasterPlan.txt");report.sceneShaAfter=FileHash(ScenePath);
            Require(report.mapShaBefore==report.mapShaAfter&&report.sceneShaBefore==report.sceneShaAfter,"Validation modified stored map or scene");report.passed=true;
        }
        catch(Exception e){report.failures.Add(e.ToString());Debug.LogException(e);}
        finally
        {
            if(holder!=null)UnityEngine.Object.DestroyImmediate(holder);
            if(authored.IsValid())EditorSceneManager.ClosePreviewScene(authored);
            if(preview.IsValid())EditorSceneManager.ClosePreviewScene(preview);
            NeonExactRoadWorld.AuditForce=force;NeonExactPoiLayout.AuditForce=poi;
            if(output!=null)File.WriteAllText(Path.Combine(output,"Incremental-Reconciliation-Actual-Comparison.json"),JsonUtility.ToJson(report,true));
        }
        Debug.Log("RECONCILIATION ACTUAL COMPARISON "+(report.passed?"PASS":"FAIL")+" cases="+report.cases.Count);
        if(Application.isBatchMode)EditorApplication.Exit(report.passed?0:1);
    }
    static void Drain(IEnumerator work){try{while(work.MoveNext()){}}finally{(work as IDisposable)?.Dispose();}}
    static void Require(bool value,string why){if(!value)throw new InvalidOperationException(why);}
    static string FileHash(string path){using(var sha=SHA256.Create())return Hex(sha.ComputeHash(File.ReadAllBytes(path)));}
    static string Hex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
    static bool Selected(string name)
    {
        var type=typeof(NeonExactRoadWorld);var flags=BindingFlags.Static|BindingFlags.NonPublic;
        return (bool)type.GetMethod("LegacyPavement",flags).Invoke(null,new object[]{name})||(bool)type.GetMethod("LegacyAsphalt",flags).Invoke(null,new object[]{name});
    }
    static Transform CopyTransform(Transform source,Transform root,Dictionary<Transform,Transform> copies)
    {
        if(copies.TryGetValue(source,out var found))return found;
        var parent=source.parent!=null?CopyTransform(source.parent,root,copies):root;
        var node=new GameObject(source.name).transform;node.SetParent(parent,false);node.localPosition=source.localPosition;node.localRotation=source.localRotation;node.localScale=source.localScale;copies.Add(source,node);return node;
    }
    static void CopySource(MeshFilter source,Transform root,Dictionary<Transform,Transform> copies)
    {
        var node=CopyTransform(source.transform,root,copies);var filter=node.gameObject.AddComponent<MeshFilter>();filter.sharedMesh=source.sharedMesh;
        var original=source.GetComponent<Renderer>();if(original!=null){var renderer=node.gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterials=original.sharedMaterials;renderer.enabled=original.enabled;renderer.shadowCastingMode=original.shadowCastingMode;renderer.receiveShadows=original.receiveShadows;}
        foreach(var c in source.GetComponents<Collider>())
        {
            Collider target=null;if(c is MeshCollider mc){var t=node.gameObject.AddComponent<MeshCollider>();t.sharedMesh=mc.sharedMesh;t.convex=mc.convex;t.cookingOptions=mc.cookingOptions;target=t;}
            else if(c is BoxCollider box){var t=node.gameObject.AddComponent<BoxCollider>();t.center=box.center;t.size=box.size;target=t;}
            if(target!=null){target.enabled=c.enabled;target.isTrigger=c.isTrigger;target.sharedMaterial=c.sharedMaterial;}
        }
    }
    static GameObject Clone(GameObject source)
    {
        var clone=UnityEngine.Object.Instantiate(source,source.transform.parent);clone.name=source.name;
        // Input meshes are shared with the fixture template; clones must never
        // destroy them. New completed replacements receive their own owner.
        foreach(var owner in clone.GetComponentsInChildren<OpenWorldGeneratedMesh>(true))owner.mesh=null;
        return clone;
    }
    static void CheckCase(GameObject template,string name,string scope,bool cancel)
    {
        var row=new Row{name=name,scope=scope};report.cases.Add(row);var before=Snapshot(template);row.beforeSha256=before.Hash;row.filters=before.Filters;row.triangles=before.Triangles;
        var old=Clone(template);var sliced=Clone(template);
        try
        {
            var timer=System.Diagnostics.Stopwatch.StartNew();row.changedMeshes=NeonExactRoadWorld.OpenLegacySurfaces(old.transform);timer.Stop();row.synchronousMilliseconds=timer.Elapsed.TotalMilliseconds;
            var expected=Snapshot(old);row.synchronousSha256=expected.Hash;
            var stats=new NeonExactRoadWorld.ReconciliationStatistics();var work=NeonExactRoadWorld.OpenLegacySurfacesIncremental(sliced.transform,2.0,stats);var watched=Watch(sliced,before);
            try{while(true){timer.Restart();bool more=work.MoveNext();timer.Stop();row.maximumMoveNextMilliseconds=Math.Max(row.maximumMoveNextMilliseconds,timer.Elapsed.TotalMilliseconds);CheckNoPartialHoles(watched);if(!more)break;row.slices++;}}
            finally{(work as IDisposable)?.Dispose();}
            Require(stats.Completed,"Iterator did not finish");Require(stats.ChangedMeshes==row.changedMeshes,"Different changed-mesh counts");
            var actual=Snapshot(sliced);row.incrementalSha256=actual.Hash;row.bitIdentical=expected.Hash==actual.Hash;Require(row.bitIdentical,"Actual mesh/collider/LOD output differs in "+name);
            CheckBindings(old,sliced);row.materialsAndLodsIdentical=true;
            foreach(var pair in expected.Meshes)
            {
                var source=before.Meshes[pair.Key];if(source.Hash==pair.Value.Hash)continue;
                if(pair.Value.Name==NeonExactRoadWorld.PavementName){row.newPavementChangedMeshes++;row.newPavementPlanAreaRemoved+=source.PlanArea-pair.Value.PlanArea;}
                else{row.legacyChangedMeshes++;row.legacyPlanAreaRemoved+=source.PlanArea-pair.Value.PlanArea;}
            }
            Physics.SyncTransforms();row.colliderWitnesses=CheckColliderWitnesses(old,sliced,out row.colliderRayHits);
            row.maximumMeshCommitMilliseconds=stats.MaximumMeshCommitMilliseconds;row.maximumColliderCommitMilliseconds=stats.MaximumColliderCommitMilliseconds;
            if(cancel&&row.changedMeshes>0){row.cancellationApplicable=true;Cancel(template,before,expected,row,"triangle clipping");Cancel(template,before,expected,row,"replacement vertex buffers");row.cancellationLifetimePassed=true;}
        }
        finally{UnityEngine.Object.DestroyImmediate(old);UnityEngine.Object.DestroyImmediate(sliced);}
    }
    sealed class MeshState{public string Name,Hash;public double PlanArea;public bool HadCollider,Nonempty,Relevant;}
    sealed class State{public string Hash;public int Filters;public long Triangles;public Dictionary<string,MeshState> Meshes=new Dictionary<string,MeshState>();}
    static State Snapshot(GameObject root)
    {
        var state=new State();using(var bytes=new MemoryStream())using(var w=new BinaryWriter(bytes))
        {
            foreach(var t in root.GetComponentsInChildren<Transform>(true)){w.Write(PathOf(t,root.transform));Vec(w,t.localPosition);Quat(w,t.localRotation);Vec(w,t.localScale);}
            foreach(var f in root.GetComponentsInChildren<MeshFilter>(true))
            {
                string key=PathOf(f.transform,root.transform);using(var data=new MemoryStream())using(var mw=new BinaryWriter(data)){WriteMesh(mw,f.sharedMesh);mw.Flush();string hash;using(var sha=SHA256.Create())hash=Hex(sha.ComputeHash(data.ToArray()));
                    bool coll=false;foreach(var c in f.GetComponents<Collider>())if(c.enabled&&!c.isTrigger)coll=true;
                    state.Meshes.Add(key,new MeshState{Name=f.name,Hash=hash,PlanArea=PlanArea(f),HadCollider=coll,Relevant=f.name==NeonExactRoadWorld.PavementName||Selected(f.name),Nonempty=f.sharedMesh!=null&&f.sharedMesh.vertexCount>0&&f.sharedMesh.triangles.Length>0});w.Write(key);w.Write(hash);}
                state.Filters++;if(f.sharedMesh!=null)state.Triangles+=f.sharedMesh.triangles.Length/3;
                var renderer=f.GetComponent<Renderer>();if(renderer!=null){report.maxInputMaterialSlots=Math.Max(report.maxInputMaterialSlots,renderer.sharedMaterials.Length);w.Write(renderer.enabled);w.Write((int)renderer.shadowCastingMode);w.Write(renderer.receiveShadows);foreach(var material in renderer.sharedMaterials)w.Write(MaterialKey(material));}
            }
            foreach(var c in root.GetComponentsInChildren<Collider>(true))
            {w.Write(PathOf(c.transform,root.transform));w.Write(c.GetType().FullName);w.Write(c.enabled);w.Write(c.isTrigger);w.Write(c.sharedMaterial!=null?c.sharedMaterial.name:"");if(c is MeshCollider mc){WriteMesh(w,mc.sharedMesh);w.Write(mc.convex);w.Write((int)mc.cookingOptions);}else if(c is BoxCollider box){Vec(w,box.center);Vec(w,box.size);}else if(c is SphereCollider sphere){Vec(w,sphere.center);w.Write(sphere.radius);}else if(c is CapsuleCollider capsule){Vec(w,capsule.center);w.Write(capsule.radius);w.Write(capsule.height);w.Write(capsule.direction);}}
            foreach(var group in root.GetComponentsInChildren<LODGroup>(true)){w.Write(PathOf(group.transform,root.transform));w.Write(group.enabled);w.Write(group.size);Vec(w,group.localReferencePoint);w.Write((int)group.fadeMode);foreach(var lod in group.GetLODs()){w.Write(lod.screenRelativeTransitionHeight);w.Write(lod.fadeTransitionWidth);foreach(var renderer in lod.renderers)w.Write(renderer!=null?PathOf(renderer.transform,root.transform):"NULL");}}
            w.Flush();using(var sha=SHA256.Create())state.Hash=Hex(sha.ComputeHash(bytes.ToArray()));
        }
        return state;
    }
    static string PathOf(Transform t,Transform root){string p=t==root?t.name:t.name+"["+t.GetSiblingIndex()+"]";while(t!=root&&t.parent!=null){t=t.parent;p=(t==root?t.name:t.name+"["+t.GetSiblingIndex()+"]")+"/"+p;}return p;}
    static string MaterialKey(Material m)=>m==null?"NULL":AssetDatabase.GetAssetPath(m)+"|"+m.name+"|"+(m.shader!=null?m.shader.name:"");
    static void Vec(BinaryWriter w,Vector3 v){w.Write(v.x);w.Write(v.y);w.Write(v.z);}static void Quat(BinaryWriter w,Quaternion q){w.Write(q.x);w.Write(q.y);w.Write(q.z);w.Write(q.w);}
    static void WriteMesh(BinaryWriter w,Mesh mesh)
    {
        w.Write(mesh!=null);if(mesh==null)return;w.Write(mesh.name);w.Write((int)mesh.indexFormat);Vec(w,mesh.bounds.center);Vec(w,mesh.bounds.extents);
        var v=mesh.vertices;w.Write(v.Length);foreach(var p in v)Vec(w,p);var n=mesh.normals;w.Write(n.Length);foreach(var p in n)Vec(w,p);
        var t=mesh.tangents;w.Write(t.Length);foreach(var p in t){w.Write(p.x);w.Write(p.y);w.Write(p.z);w.Write(p.w);}var colors=mesh.colors;w.Write(colors.Length);foreach(var p in colors){w.Write(p.r);w.Write(p.g);w.Write(p.b);w.Write(p.a);}
        int uvCount=0;for(int channel=0;channel<8;channel++){var uv=new List<Vector4>();mesh.GetUVs(channel,uv);if(uv.Count>0)uvCount++;w.Write(uv.Count);foreach(var p in uv){w.Write(p.x);w.Write(p.y);w.Write(p.z);w.Write(p.w);}}report.maxInputUvChannels=Math.Max(report.maxInputUvChannels,uvCount);
        if(mesh.indexFormat==UnityEngine.Rendering.IndexFormat.UInt32)report.inputUInt32Meshes++;else report.inputUInt16Meshes++;
        w.Write(mesh.subMeshCount);for(int sub=0;sub<mesh.subMeshCount;sub++){w.Write((int)mesh.GetTopology(sub));var indices=mesh.GetIndices(sub,true);w.Write(indices.Length);foreach(int index in indices)w.Write(index);}
    }
    static double PlanArea(MeshFilter filter)
    {
        var mesh=filter.sharedMesh;if(mesh==null||!mesh.isReadable)return 0;var vertices=mesh.vertices;var indices=mesh.triangles;double area=0;
        for(int i=0;i+2<indices.Length;i+=3){var a=filter.transform.TransformPoint(vertices[indices[i]]);var b=filter.transform.TransformPoint(vertices[indices[i+1]]);var c=filter.transform.TransformPoint(vertices[indices[i+2]]);double y=((double)b.z-a.z)*((double)c.x-a.x)-((double)b.x-a.x)*((double)c.z-a.z);if(y>0)area+=y*.5;}return area;
    }
    static void CheckBindings(GameObject a,GameObject b)
    {var left=a.GetComponentsInChildren<Renderer>(true);var right=b.GetComponentsInChildren<Renderer>(true);Require(left.Length==right.Length,"Renderer count changed");for(int i=0;i<left.Length;i++){var lm=left[i].sharedMaterials;var rm=right[i].sharedMaterials;Require(lm.Length==rm.Length,"Material slot count changed");for(int j=0;j<lm.Length;j++)Require(lm[j]==rm[j],"Material reference changed");}}
    sealed class Watcher{public MeshFilter Filter;public Mesh LastMesh;public bool Nonempty;}
    static List<Watcher> Watch(GameObject root,State before)
    {var result=new List<Watcher>();foreach(var f in root.GetComponentsInChildren<MeshFilter>(true)){var state=before.Meshes[PathOf(f.transform,root.transform)];if(state.Relevant&&state.HadCollider)result.Add(new Watcher{Filter=f,LastMesh=f.sharedMesh,Nonempty=state.Nonempty});}return result;}
    static void CheckNoPartialHoles(List<Watcher> watched)
    {foreach(var item in watched){var f=item.Filter;if(f.sharedMesh!=item.LastMesh){item.LastMesh=f.sharedMesh;item.Nonempty=f.sharedMesh!=null&&f.sharedMesh.triangles.Length>0;}if(!item.Nonempty)continue;bool active=false;foreach(var c in f.GetComponents<Collider>())if(c.enabled&&!c.isTrigger&&(!(c is MeshCollider mc)||mc.sharedMesh!=null))active=true;Require(active,"Nonempty surface has no complete collider at a yield: "+f.name);}}
    static int CheckColliderWitnesses(GameObject a,GameObject b,out int hits)
    {var left=a.GetComponentsInChildren<MeshCollider>(true);var right=b.GetComponentsInChildren<MeshCollider>(true);Require(left.Length==right.Length,"MeshCollider count differs");int witnesses=0;hits=0;for(int i=0;i<left.Length;i++){if(!left[i].enabled||left[i].sharedMesh==null||!left[i].sharedMesh.isReadable)continue;var vertices=left[i].sharedMesh.vertices;var indices=left[i].sharedMesh.triangles;int stride=Math.Max(3,indices.Length/24/3*3);for(int j=0;j+2<indices.Length;j+=stride){var p=left[i].transform.TransformPoint((vertices[indices[j]]+vertices[indices[j+1]]+vertices[indices[j+2]])/3);var ray=new Ray(p+Vector3.up,Vector3.down);bool x=left[i].Raycast(ray,out var hx,2),y=right[i].Raycast(ray,out var hy,2);Require(x==y&&(!x||(hx.point-hy.point).sqrMagnitude<1e-8f),"Collider ray differs");witnesses++;if(x)hits++;}}return witnesses;}
    static void Cancel(GameObject template,State before,State final,Row row,string target)
    {
        var known=new HashSet<Mesh>(Resources.FindObjectsOfTypeAll<Mesh>());var clone=Clone(template);var work=NeonExactRoadWorld.OpenLegacySurfacesIncremental(clone.transform,.000001);bool reached=false;int steps=0;var watched=Watch(clone,before);
        try{while(work.MoveNext()){steps++;CheckNoPartialHoles(watched);if((string)work.Current==target){reached=true;break;}if(steps>2000000)throw new InvalidOperationException("Cancellation fixture runaway");}}
        finally{(work as IDisposable)?.Dispose();}
        try
        {
            var stopped=Snapshot(clone);foreach(var pair in stopped.Meshes)Require(pair.Value.Hash==before.Meshes[pair.Key].Hash||pair.Value.Hash==final.Meshes[pair.Key].Hash,"Cancellation published a partial mesh");
            // Chunks with no clipping have no replacement-buffer checkpoint.
            if(reached)row.cancellationChecks++;
        }
        finally{UnityEngine.Object.DestroyImmediate(clone);}
        foreach(var mesh in Resources.FindObjectsOfTypeAll<Mesh>())Require(known.Contains(mesh),"Cancelled chunk leaked a newly allocated native Mesh");cancelSerial++;
    }
}
#endif
