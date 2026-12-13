#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Offline serialization of the existing, reviewed buildings. No simplified or
// substitute geometry is created. Source and reloaded prefab geometry, UVs,
// normals, materials, collider settings and LOD references must hash identically.
public static class NeonMapUrbanGeometryCacheBake
{
    public const string Folder="Projektmaterial/Strassenausbau/Stadtfortsetzung20261112B/UrbanGeometryCache";
    const string Art="Assets/Art/NeonUrbanGeometryCache20261112B";
    [Serializable] public sealed class CellProof {public int x,z,buildings,meshes,renderers,colliders,lodGroups;public long triangles;public string hash;}
    [Serializable] public sealed class Proof
    {
        public string utc,finishedUtc,mapSha256,buildingSha256,urbanPayloadSha256,producerSha256,error;
        public string generationPath,state,visualReplacementGeometrySha256;
        public bool passed,sourcePrefabGeometryBitIdentical,originalPlacementUnchanged,vehicleDrive=false,FPSMeasured=false;
        public bool allDraftCellsValidated,publicationCompleted,publicationRolledBack,previousGeometryAssetsUnchanged;
        public int sourceBuildings,cachedBuildings,externalPrefabBuildings,reusedBuildings,publishedCells;
        public double seconds;
        public List<CellProof> cells=new List<CellProof>();
    }
    static string currentGeneration;
    sealed class Draft
    {
        public int x,z;public string resourcePath;public NeonMapUrbanGeometryBank bank;
        public List<NeonMapUrbanLayout.Building> sites;
        public NeonMapUrbanGeometryBank previous,rollback;public bool touched;
    }
    static readonly Dictionary<Material,Material> savedMaterials=new Dictionary<Material,Material>();
    public static void Run()
    {
        try{Bake();if(Application.isBatchMode)EditorApplication.Exit(0);}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static Proof Bake()
    {
        bool force=NeonExactRoadWorld.AuditForce,bypass=NeonMapFacadeTreatment.AuditBypass;
        var clock=System.Diagnostics.Stopwatch.StartNew();var proof=new Proof{utc=DateTime.UtcNow.ToString("o"),state="DRAFT"};
        var drafts=new List<Draft>();var previousGeometry=new Dictionary<GameObject,string>();bool publishing=false;
        Scene preview=default;GameObject holder=null;Directory.CreateDirectory(Folder);
        string urbanBefore=FileHash(NeonMapUrbanLayout.ReviewedBakeAsset);
        try
        {
            if(Application.isPlaying)throw new InvalidOperationException("Urban geometry cache must be baked offline");
            NeonExactRoadWorld.AuditForce=true;NeonMapFacadeTreatment.AuditBypass=true;
            NeonMapUrbanBakeBuilder.ValidateCurrentResourceForBuild();NeonMapUrbanLayout.Prepare();var layout=NeonMapUrbanLayout.Shared;
            NeonMapBuildingVariants.Prepare();
            var document=NeonMapUrbanLayout.ValidateReviewedBakeDocument(File.ReadAllText(NeonMapUrbanLayout.ReviewedBakeAsset));
            proof.mapSha256=layout.MapSha256;proof.buildingSha256=layout.BuildingSha256;proof.urbanPayloadSha256=document.payloadSha256;proof.producerSha256=document.producerPinsSha256;
            proof.visualReplacementGeometrySha256=NeonMapBuildingVariants.SelectedGeometryHash;
            string identity=Sha(Encoding.UTF8.GetBytes(proof.producerSha256+"|"+proof.urbanPayloadSha256+"|"+proof.visualReplacementGeometrySha256));
            currentGeneration=Art+"/Generations/"+identity.Substring(0,12)+"-"+Guid.NewGuid().ToString("N").Substring(0,8);proof.generationPath=currentGeneration;
            if(Directory.Exists(currentGeneration))throw new InvalidOperationException("Refusing to overwrite an existing cache generation");
            Directory.CreateDirectory(currentGeneration+"/Prefabs");Directory.CreateDirectory(currentGeneration+"/Materials");Directory.CreateDirectory(currentGeneration+"/Cells");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);savedMaterials.Clear();
            preview=EditorSceneManager.NewPreviewScene();holder=new GameObject("TEMP exact existing urban mesh cache bake");SceneManager.MoveGameObjectToScene(holder,preview);
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)
            {
                var sites=layout.Buildings.Where(v=>v.Placed&&v.ChunkX==x&&v.ChunkZ==z).ToList();if(sites.Count==0)continue;
                string bankPath="Assets/Resources/"+NeonMapUrbanGeometryBank.Resource(x,z)+".asset";
                // Existing Resource headers/entries and all referenced geometry
                // are read-only throughout construction and complete validation.
                var previous=AssetDatabase.LoadAssetAtPath<NeonMapUrbanGeometryBank>(bankPath);
                var bank=ScriptableObject.CreateInstance<NeonMapUrbanGeometryBank>();
                string draftPath=currentGeneration+"/Cells/Cell"+x+"_"+z+".asset";
                if(AssetDatabase.LoadMainAssetAtPath(draftPath)!=null)throw new InvalidOperationException("Draft cache path already exists");
                AssetDatabase.CreateAsset(bank,draftPath);
                bank.actualGeometryReviewed=false;bank.format=NeonMapUrbanGeometryBank.CurrentFormat;bank.x=x;bank.z=z;
                bank.mapSha256=proof.mapSha256;bank.parcelSha256=layout.GeometrySha256;bank.buildingSha256=proof.buildingSha256;
                bank.urbanPayloadSha256=proof.urbanPayloadSha256;bank.producerSha256=proof.producerSha256;bank.visualReplacementGeometrySha256=proof.visualReplacementGeometrySha256;
                var draft=new Draft{x=x,z=z,resourcePath=bankPath,bank=bank,previous=previous,sites=sites};drafts.Add(draft);
                var cp=new CellProof{x=x,z=z};var entries=new List<NeonMapUrbanGeometryBank.Entry>();
                var previousEntries=new Dictionary<string,NeonMapUrbanGeometryBank.Entry>(StringComparer.Ordinal);
                if(previous!=null)foreach(var e in previous.entries)if(e!=null&&!string.IsNullOrEmpty(e.id))
                {previousEntries[e.id]=e;if(e.prefab!=null&&!previousGeometry.ContainsKey(e.prefab))previousGeometry.Add(e.prefab,GeometryHash(e.prefab.transform));}
                foreach(var building in sites)
                {
                    proof.sourceBuildings++;
                    if(building.ExternalModel){proof.externalPrefabBuildings++;continue;}
                    var source=NeonMapUrbanLayout.BuildSourceBuilding(holder.transform,building);GameObject check=null;
                    try
                    {
                        string sourceHash=GeometryHash(source);var filters=source.GetComponentsInChildren<MeshFilter>(true);
                        // Reuse only after constructing today's real source and
                        // proving the old immutable prefab matches every bit.
                        if(previousEntries.TryGetValue(building.Id,out var old)&&old.prefab!=null&&old.sourceRootName==source.name&&old.geometrySha256==sourceHash&&PersistedPrefabGeometryHash(old)==sourceHash)
                        {
                            entries.Add(CopyEntry(old));proof.cachedBuildings++;proof.reusedBuildings++;cp.buildings++;cp.renderers+=old.renderers;cp.colliders+=old.colliders;cp.lodGroups+=old.lodGroups;cp.triangles+=old.triangles;continue;
                        }
                        var copies=new Dictionary<Mesh,Mesh>();
                        foreach(var filter in filters)
                        {
                            var original=filter.sharedMesh;if(original==null||EditorUtility.IsPersistent(original))continue;
                            if(!copies.TryGetValue(original,out var copy)){copy=UnityEngine.Object.Instantiate(original);copy.name="B"+entries.Count+"_"+copies.Count+"_"+original.name;AssetDatabase.AddObjectToAsset(copy,bank);copies.Add(original,copy);}
                            filter.sharedMesh=copy;
                        }
                        foreach(var renderer in source.GetComponentsInChildren<Renderer>(true))
                        {
                            var mats=renderer.sharedMaterials;for(int m=0;m<mats.Length;m++)if(mats[m]!=null&&!EditorUtility.IsPersistent(mats[m]))mats[m]=SaveMaterial(mats[m]);renderer.sharedMaterials=mats;
                        }
                        foreach(var owner in source.GetComponentsInChildren<OpenWorldGeneratedMesh>(true))UnityEngine.Object.DestroyImmediate(owner);
                        foreach(var temporary in copies.Keys)if(temporary!=null&&!EditorUtility.IsPersistent(temporary))UnityEngine.Object.DestroyImmediate(temporary);
                        if(GeometryHash(source)!=sourceHash)throw new InvalidOperationException("Mesh asset persistence changed source geometry: "+building.Id);
                        string prefabPath=currentGeneration+"/Prefabs/Cell"+x+"_"+z+"_B"+entries.Count+".prefab";
                        if(AssetDatabase.LoadMainAssetAtPath(prefabPath)!=null)throw new InvalidOperationException("Refusing to overwrite immutable prefab");
                        var prefab=PrefabUtility.SaveAsPrefabAsset(source.gameObject,prefabPath);if(prefab==null)throw new InvalidOperationException("Existing building prefab save failed: "+building.Id);
                        check=UnityEngine.Object.Instantiate(prefab,holder.transform,false);check.name=source.name;
                        if(check.GetComponentsInChildren<OpenWorldGeneratedMesh>(true).Length!=0)throw new InvalidOperationException("Persistent cache mesh has a runtime-generated owner");
                        if(GeometryHash(check.transform)!=sourceHash)throw new InvalidOperationException("Reloaded existing building differs at bit level: "+building.Id);
                        long tris=0;foreach(var f in check.GetComponentsInChildren<MeshFilter>(true))if(f.sharedMesh!=null)for(int sub=0;sub<f.sharedMesh.subMeshCount;sub++)tris+=(long)f.sharedMesh.GetIndexCount(sub)/3;
                        var entry=new NeonMapUrbanGeometryBank.Entry{id=building.Id,sourceRootName=source.name,prefab=prefab,geometrySha256=sourceHash,renderers=check.GetComponentsInChildren<Renderer>(true).Length,meshFilters=filters.Length,colliders=check.GetComponentsInChildren<Collider>(true).Length,lodGroups=check.GetComponentsInChildren<LODGroup>(true).Length,triangles=tris};
                        entries.Add(entry);proof.cachedBuildings++;cp.buildings++;cp.meshes+=copies.Count;cp.renderers+=entry.renderers;cp.colliders+=entry.colliders;cp.lodGroups+=entry.lodGroups;cp.triangles+=tris;
                    }
                    finally{if(check!=null)UnityEngine.Object.DestroyImmediate(check);if(source!=null)DestroySource(source.gameObject);}
                }
                bank.entries=entries.ToArray();bank.geometrySha256=CellHash(bank);EditorUtility.SetDirty(bank);AssetDatabase.SaveAssets();cp.hash=bank.geometrySha256;proof.cells.Add(cp);Save(proof);
            }
            int expectedSource=0,expectedExternal=0;foreach(var b in layout.Buildings)if(b.Placed){expectedSource++;if(b.ExternalModel)expectedExternal++;}
            if(proof.sourceBuildings!=expectedSource||proof.externalPrefabBuildings!=expectedExternal||proof.cachedBuildings!=expectedSource-expectedExternal)throw new InvalidOperationException("Complete current reviewed urban inventory differs");
            proof.originalPlacementUnchanged=FileHash(NeonMapUrbanLayout.ReviewedBakeAsset)==urbanBefore;
            if(!proof.originalPlacementUnchanged||NeonMapBuildingVariants.SelectedGeometryHash!=proof.visualReplacementGeometrySha256)throw new InvalidOperationException("Urban placement or selected visual geometry changed during mesh caching");
            // Mark only private drafts, and verify ALL cells before touching ANY
            // Resource header. Interrupted/failed drafts are never live assets.
            foreach(var draft in drafts){draft.bank.actualGeometryReviewed=true;EditorUtility.SetDirty(draft.bank);}AssetDatabase.SaveAssets();
            foreach(var draft in drafts)ValidateCell(draft.bank,draft.x,draft.z,layout,draft.sites,document.producerPinsSha256,document.payloadSha256,proof.visualReplacementGeometrySha256);
            foreach(var old in previousGeometry)if(old.Key==null||GeometryHash(old.Key.transform)!=old.Value)throw new InvalidOperationException("Previously published geometry changed during draft construction");
            proof.sourcePrefabGeometryBitIdentical=proof.allDraftCellsValidated=true;proof.state="ALL_CELLS_VALIDATED";Save(proof);
            File.WriteAllText(currentGeneration+"/Generation-Proof.json",JsonUtility.ToJson(proof,true),new UTF8Encoding(false));
            Directory.CreateDirectory("Assets/Resources/NeonMapUrbanGeometry");AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            // Hold same-session copies of old HEADERS only for publication
            // rollback. Neither their prefab nor mesh/material assets are edited.
            foreach(var draft in drafts)if(draft.previous!=null){draft.rollback=UnityEngine.Object.Instantiate(draft.previous);draft.rollback.name=draft.previous.name;}
            publishing=true;proof.state="PUBLISHING_VALIDATED_HEADERS";
            foreach(var draft in drafts)
            {
                var live=draft.previous;
                draft.touched=true;
                if(live==null){live=ScriptableObject.CreateInstance<NeonMapUrbanGeometryBank>();AssetDatabase.CreateAsset(live,draft.resourcePath);}
                EditorUtility.CopySerialized(draft.bank,live);live.name="Cell"+draft.x+"_"+draft.z;EditorUtility.SetDirty(live);proof.publishedCells++;
            }
            AssetDatabase.SaveAssets();ValidateForBuild();
            foreach(var old in previousGeometry)if(old.Key==null||GeometryHash(old.Key.transform)!=old.Value)throw new InvalidOperationException("Resource header publication changed immutable previous geometry");
            proof.previousGeometryAssetsUnchanged=true;
            if(FileHash(NeonMapUrbanLayout.ReviewedBakeAsset)!=urbanBefore)throw new InvalidOperationException("Urban document changed during publication");
            proof.publicationCompleted=true;proof.passed=true;proof.state="PUBLISHED_ALL_CELLS_VALIDATED";Save(proof);
            File.WriteAllText(currentGeneration+"/Generation-Proof.json",JsonUtility.ToJson(proof,true),new UTF8Encoding(false));publishing=false;
        }
        catch(Exception e)
        {
            proof.passed=false;proof.error=e.ToString();
            if(publishing)
            {
                bool restored=true;
                foreach(var draft in drafts)if(draft.touched)
                {
                    try
                    {
                        if(draft.rollback!=null){var live=AssetDatabase.LoadAssetAtPath<NeonMapUrbanGeometryBank>(draft.resourcePath);if(live==null)throw new InvalidOperationException("Original header disappeared during rollback");EditorUtility.CopySerialized(draft.rollback,live);EditorUtility.SetDirty(live);}
                        else if(AssetDatabase.LoadMainAssetAtPath(draft.resourcePath)!=null&&!AssetDatabase.DeleteAsset(draft.resourcePath))throw new InvalidOperationException("New header rollback failed");
                    }
                    catch(Exception rollbackError){restored=false;proof.error+="\nROLLBACK: "+rollbackError;}
                }
                AssetDatabase.SaveAssets();proof.publicationRolledBack=restored;proof.publicationCompleted=false;proof.state=restored?"FAILED_ROLLED_BACK_HEADERS":"FAILED_ROLLBACK_INCOMPLETE";
            }
            else proof.state="FAILED_DRAFT_NO_RESOURCE_WRITES";
            throw;
        }
        finally
        {
            foreach(var draft in drafts)if(draft.rollback!=null)UnityEngine.Object.DestroyImmediate(draft.rollback);
            if(holder!=null)DestroySource(holder);if(preview.IsValid())EditorSceneManager.ClosePreviewScene(preview);
            NeonExactRoadWorld.AuditForce=force;NeonMapFacadeTreatment.AuditBypass=bypass;savedMaterials.Clear();currentGeneration=null;
            proof.finishedUtc=DateTime.UtcNow.ToString("o");proof.seconds=clock.Elapsed.TotalSeconds;Save(proof);
        }
        return proof;
    }
    static NeonMapUrbanGeometryBank.Entry CopyEntry(NeonMapUrbanGeometryBank.Entry e)=>new NeonMapUrbanGeometryBank.Entry{id=e.id,sourceRootName=e.sourceRootName,prefab=e.prefab,geometrySha256=e.geometrySha256,renderers=e.renderers,meshFilters=e.meshFilters,colliders=e.colliders,lodGroups=e.lodGroups,triangles=e.triangles};
    static void DestroySource(GameObject root)
    {
        // In Edit Mode, do not assume a runtime-only OnDestroy will be delivered.
        var meshes=new HashSet<Mesh>();foreach(var owner in root.GetComponentsInChildren<OpenWorldGeneratedMesh>(true))if(owner.mesh!=null&&!EditorUtility.IsPersistent(owner.mesh))meshes.Add(owner.mesh);
        UnityEngine.Object.DestroyImmediate(root);foreach(var mesh in meshes)if(mesh!=null)UnityEngine.Object.DestroyImmediate(mesh);
    }
    static Material SaveMaterial(Material source)
    {
        if(savedMaterials.TryGetValue(source,out var saved))return saved;
        string hash=MaterialHash(source),path=currentGeneration+"/Materials/"+hash.Substring(0,20)+".mat";
        saved=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(saved==null){saved=new Material(source){name=source.name,hideFlags=HideFlags.None};AssetDatabase.CreateAsset(saved,path);}
        if(MaterialHash(saved)!=hash)throw new InvalidOperationException("Serialized shared material differs from source");
        savedMaterials.Add(source,saved);return saved;
    }
    public static void ValidateForBuild()
    {
        if(!NeonMapRebuildMode.Enabled)return;
        NeonMapBuildingVariants.Prepare();
        var layout=NeonMapUrbanLayout.Shared;
        var doc=NeonMapUrbanLayout.ValidateReviewedBakeDocument(File.ReadAllText(NeonMapUrbanLayout.ReviewedBakeAsset));
        int count=0;
        for(int z=0;z<10;z++)for(int x=0;x<10;x++)
        {
            var sites=layout.Buildings.Where(b=>b.Placed&&b.ChunkX==x&&b.ChunkZ==z).ToList();if(sites.Count==0)continue;
            var bank=AssetDatabase.LoadAssetAtPath<NeonMapUrbanGeometryBank>("Assets/Resources/"+NeonMapUrbanGeometryBank.Resource(x,z)+".asset");
            ValidateCell(bank,x,z,layout,sites,doc.producerPinsSha256,doc.payloadSha256,NeonMapBuildingVariants.SelectedGeometryHash);
            count+=bank.entries.Length;
        }
        int expected=0;foreach(var b in layout.Buildings)if(b.Placed&&!b.ExternalModel)expected++;if(count!=expected)throw new BuildFailedException("Incomplete current reviewed geometry cache");
    }
    static void ValidateCell(NeonMapUrbanGeometryBank bank,int x,int z,NeonMapUrbanLayout layout,IReadOnlyList<NeonMapUrbanLayout.Building> sites,string producer,string payload,string visual)
    {
        NeonMapBuildingVariants.Prepare();NeonMapUrbanGeometryCache.RequireCurrent(bank,x,z,layout,sites);
        if(bank.producerSha256!=producer||bank.urbanPayloadSha256!=payload||bank.visualReplacementGeometrySha256!=visual||bank.geometrySha256!=CellHash(bank))throw new BuildFailedException("Existing mesh cache has stale source/visual geometry provenance");
        foreach(var entry in bank.entries)
        {
            if(PersistedPrefabGeometryHash(entry)!=entry.geometrySha256||entry.prefab.GetComponentsInChildren<OpenWorldGeneratedMesh>(true).Length!=0)throw new BuildFailedException("Existing cached prefab geometry/mesh lifetime differs: "+entry.id);
            foreach(var filter in entry.prefab.GetComponentsInChildren<MeshFilter>(true))if(filter.sharedMesh!=null&&!EditorUtility.IsPersistent(filter.sharedMesh))throw new BuildFailedException("Nonpersistent prefab mesh");
        }
    }
    // Unity normalizes the persistent prefab root to its asset filename.
    // Compare through an ordinary scene-owned instance using the explicitly
    // stored original source name. Every GeometryHash field stays unchanged.
    // The original asset root label is checked, never mutated or ignored.
    public static string PersistedPrefabGeometryHash(NeonMapUrbanGeometryBank.Entry entry)
    {
        if(entry==null||entry.prefab==null||string.IsNullOrEmpty(entry.sourceRootName))throw new BuildFailedException("Cached source root name missing");
        string path=AssetDatabase.GetAssetPath(entry.prefab);
        if(!EditorUtility.IsPersistent(entry.prefab)||!PrefabUtility.IsPartOfPrefabAsset(entry.prefab)||string.IsNullOrEmpty(path)||!string.Equals(entry.prefab.name,Path.GetFileNameWithoutExtension(path),StringComparison.Ordinal))
            throw new BuildFailedException("Persistent cached prefab root does not match its actual asset filename: "+entry.id);
        Scene preview=default;GameObject check=null;
        try
        {
            preview=EditorSceneManager.NewPreviewScene();
            check=UnityEngine.Object.Instantiate(entry.prefab);
            SceneManager.MoveGameObjectToScene(check,preview);
            check.name=entry.sourceRootName;
            return GeometryHash(check.transform);
        }
        finally{if(check!=null)UnityEngine.Object.DestroyImmediate(check);if(preview.IsValid())EditorSceneManager.ClosePreviewScene(preview);}
    }
    static string CellHash(NeonMapUrbanGeometryBank bank)=>Sha(Encoding.UTF8.GetBytes(bank.format+"|"+bank.x+"|"+bank.z+"|"+bank.mapSha256+"|"+bank.parcelSha256+"|"+bank.buildingSha256+"|"+bank.urbanPayloadSha256+"|"+bank.producerSha256+"|"+bank.visualReplacementGeometrySha256+"|"+string.Join("\n",bank.entries.Select(e=>e.id+"|"+e.sourceRootName+"|"+e.geometrySha256))));
    public static string GeometryHash(Transform root)
    {
        using(var data=new MemoryStream())using(var w=new BinaryWriter(data))
        {
            void V(Vector3 v){w.Write(v.x);w.Write(v.y);w.Write(v.z);}void Q(Quaternion q){w.Write(q.x);w.Write(q.y);w.Write(q.z);w.Write(q.w);}
            string PathOf(Transform t){string p=t.GetSiblingIndex()+":"+t.name;while(t.parent!=null&&t!=root&&t.parent!=root){t=t.parent;p=t.GetSiblingIndex()+":"+t.name+"/"+p;}return t==root?"root":p;}
            foreach(var t in root.GetComponentsInChildren<Transform>(true))
            {
                w.Write(PathOf(t));w.Write(t==root?root.name:t.name);V(t.localPosition);Q(t.localRotation);V(t.localScale);w.Write(t.gameObject.activeSelf);w.Write(t.gameObject.layer);
                var f=t.GetComponent<MeshFilter>();w.Write(f!=null);if(f!=null)WriteMesh(w,f.sharedMesh);
                var r=t.GetComponent<MeshRenderer>();w.Write(r!=null);if(r!=null)
                {
                    w.Write(r.enabled);w.Write(r.forceRenderingOff);w.Write((int)r.shadowCastingMode);w.Write(r.receiveShadows);w.Write((int)r.lightProbeUsage);w.Write((int)r.reflectionProbeUsage);w.Write(r.renderingLayerMask);w.Write(r.lightmapIndex);w.Write(r.sharedMaterials.Length);foreach(var m in r.sharedMaterials)w.Write(MaterialHash(m));
                }
                var colliders=t.GetComponents<Collider>();w.Write(colliders.Length);
                foreach(var c in colliders)
                {
                    w.Write(c.GetType().FullName);w.Write(c.enabled);w.Write(c.isTrigger);w.Write(c.contactOffset);
                    if(c is BoxCollider b){V(b.center);V(b.size);}else throw new InvalidOperationException("Unsupported existing building collider in cache: "+c.GetType());
                    w.Write(c.sharedMaterial!=null?AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(c.sharedMaterial)):"");
                }
                var group=t.GetComponent<LODGroup>();w.Write(group!=null);if(group!=null)
                {w.Write(group.enabled);V(group.localReferencePoint);w.Write(group.size);w.Write((int)group.fadeMode);w.Write(group.animateCrossFading);var lods=group.GetLODs();w.Write(lods.Length);foreach(var l in lods){w.Write(l.screenRelativeTransitionHeight);w.Write(l.fadeTransitionWidth);w.Write(l.renderers.Length);foreach(var rr in l.renderers)w.Write(rr!=null?PathOf(rr.transform):"null");}}
                foreach(var behaviour in t.GetComponents<MonoBehaviour>())if(!(behaviour is OpenWorldGeneratedMesh))throw new InvalidOperationException("Unreviewed behaviour in existing mesh prefab: "+behaviour.GetType());
            }
            w.Flush();return Sha(data.ToArray());
        }
    }
    static void WriteMesh(BinaryWriter w,Mesh m)
    {
        w.Write(m!=null);if(m==null)return;w.Write(m.vertexCount);
        foreach(var p in m.vertices){w.Write(p.x);w.Write(p.y);w.Write(p.z);}foreach(var p in m.normals){w.Write(p.x);w.Write(p.y);w.Write(p.z);}
        foreach(var p in m.tangents){w.Write(p.x);w.Write(p.y);w.Write(p.z);w.Write(p.w);}
        foreach(var p in m.colors32){w.Write(p.r);w.Write(p.g);w.Write(p.b);w.Write(p.a);}
        var uv=new List<Vector4>();for(int i=0;i<8;i++){m.GetUVs(i,uv);w.Write(m.HasVertexAttribute((VertexAttribute)((int)VertexAttribute.TexCoord0+i))?m.GetVertexAttributeDimension((VertexAttribute)((int)VertexAttribute.TexCoord0+i)):0);w.Write(uv.Count);foreach(var p in uv){w.Write(p.x);w.Write(p.y);w.Write(p.z);w.Write(p.w);}}
        w.Write(m.subMeshCount);for(int i=0;i<m.subMeshCount;i++){w.Write((int)m.GetTopology(i));var a=m.GetIndices(i);w.Write(a.Length);foreach(var n in a)w.Write(n);}
        var b=m.bounds;w.Write(b.center.x);w.Write(b.center.y);w.Write(b.center.z);w.Write(b.size.x);w.Write(b.size.y);w.Write(b.size.z);
    }
    public static string MaterialHash(Material m)
    {
        if(m==null)return "null";
        using(var data=new MemoryStream())using(var w=new BinaryWriter(data))
        {
            w.Write(m.shader!=null?m.shader.name:"");w.Write(m.renderQueue);w.Write(m.enableInstancing);w.Write(m.doubleSidedGI);w.Write((int)m.globalIlluminationFlags);
            var keys=m.shaderKeywords;Array.Sort(keys,StringComparer.Ordinal);foreach(var key in keys)w.Write(key);
            if(m.shader!=null)for(int i=0;i<m.shader.GetPropertyCount();i++)
            {
                string name=m.shader.GetPropertyName(i);var type=m.shader.GetPropertyType(i);w.Write(name);w.Write((int)type);
                if(type==ShaderPropertyType.Texture){var t=m.GetTexture(name);w.Write(t!=null?AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(t)):"");var s=m.GetTextureScale(name);var o=m.GetTextureOffset(name);w.Write(s.x);w.Write(s.y);w.Write(o.x);w.Write(o.y);}
                else if(type==ShaderPropertyType.Color||type==ShaderPropertyType.Vector){var v=m.GetVector(name);w.Write(v.x);w.Write(v.y);w.Write(v.z);w.Write(v.w);}
                else if(type==ShaderPropertyType.Int)w.Write(m.GetInteger(name));else w.Write(m.GetFloat(name));
            }
            w.Flush();return Sha(data.ToArray());
        }
    }
    static string FileHash(string path)=>Sha(File.ReadAllBytes(path));
    static string Sha(byte[] data){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();}
    static void Save(Proof p)=>File.WriteAllText(Folder+"/Existing-Urban-Geometry-Cache.json",JsonUtility.ToJson(p,true),new UTF8Encoding(false));
}
public sealed class NeonMapUrbanGeometryCacheBuildGuard:IPreprocessBuildWithReport
{
    public int callbackOrder=>-10500;
    public void OnPreprocessBuild(BuildReport report)=>NeonMapUrbanGeometryCacheBake.ValidateForBuild();
}
#endif
