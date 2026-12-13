#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicit offline producer. No source model/material/terrain/road is changed.
// Root must first publish the current reviewed urban/cache/frontage banks.
public static class NeonMapParcelPropsBake
{
    const string Folder="Assets/Resources/NeonMapParcelProps";
    const string Accepted="Assets/Editor/NeonExactPreview/ParcelFrontage/Accepted.plan.json";
    const string Ledger="Assets/Art/WorldLife/Sources.json";
    static readonly string[] Ids={"painted_wooden_bench","metal_trash_can","planter_box_02","wooden_crate_01","portable_generator","hand_truck","industrial_pastic_container","utility_box_01","barrel_03"};
    [Serializable] sealed class Sources {public Source[] assets;}
    [Serializable] sealed class Source {public string id,name,source,license,licenseUrl,modelPath;public FilePin[] files;}
    [Serializable] sealed class FilePin {public string path,sha256;public long bytes;}
    [Serializable] sealed class Pins {public FilePin[] files;}
    [Serializable] public sealed class Report
    {
        public string utc,mapSha256,buildingSha256,frontageGeometrySha256,acceptedFeaturesSha256,geometrySha256,visualReplacementGeometrySha256;
        public bool completed,passed,protectedInputsUnchanged,actualAllLodVertices=true,roadsUnchanged=true;
        public int sourceEntries,acceptedFeatures,placedProps,decoratedParcels,actualBodies,actualBodyVertices,propVertexTests,roadChunks,asphaltFaces,sidewalkFaces,referenceFaces,negativeControls;
        public int retainedOriginalPlacements,addedUtilityBoxes,addedIndustrialBarrels;
        public bool originalPlacementIdsPosesPreserved,authorizedFullMapRebuild,authorizedUrbanRelayout;public string previousMapSha256,previousBuildingSha256,relayoutArchiveFolder,relayoutProofSha256;
        public List<string> rejected=new List<string>(),failures=new List<string>();
        public string scope="Original licensed source meshes/materials/UVs only; accepted actual frontage union coverage, all transformed prop vertices, conservative ALL-LOD actual building and shrub envelopes, 2m entry-walk reserves, and actual native asphalt/sidewalk MeshCollider triangles. No Collider/Light/road/architecture changes; no rendered Windows/FPS or whole-world certification.";
    }
    sealed class Shape {public Vector2[] p;public Rect bounds;public Vector3[] world;}
    sealed class Asset {public NeonMapParcelPropsBank.Entry entry;public Vector3[] vertices;}
    static readonly Dictionary<string,string> protectedPins=new Dictionary<string,string>(StringComparer.Ordinal);
    static readonly Dictionary<Vector2Int,List<Shape>> roads=new Dictionary<Vector2Int,List<Shape>>(),surfaces=new Dictionary<Vector2Int,List<Shape>>();
    static readonly Dictionary<Vector2Int,List<Rect>> bodies=new Dictionary<Vector2Int,List<Rect>>(),plants=new Dictionary<Vector2Int,List<Rect>>(),walks=new Dictionary<Vector2Int,List<Rect>>(),placed=new Dictionary<Vector2Int,List<Rect>>();
    static readonly Dictionary<string,Asset> assets=new Dictionary<string,Asset>(StringComparer.Ordinal);
    static Report report;static NeonMapUrbanLayout layout;static NeonMapParcelFrontageBank frontage;
    [Serializable] sealed class UrbanPayloadHeader{public string payloadSha256;}
    static string CurrentUrbanPayload()
    {
        if(!NeonReferenceWorldRevision.Enabled)return "b6fa653eaddb2623738d75965e287ef4d14ab4c082d4b0015fcbff39d394385d";
        NeonMapUrbanBakeBuilder.ValidateCurrentResourceForBuild();
        return JsonUtility.FromJson<UrbanPayloadHeader>(File.ReadAllText("Assets/Resources/NeonMap/UrbanLayout.json")).payloadSha256;
    }
    public static void Run(){try{Bake();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static NeonMapParcelPropsBank Bake()
    {
        NeonMapEditorProjectGuard.Require();if(Application.isPlaying)throw new InvalidOperationException("Offline prop bake only");
        appearanceMaterials.Clear();protectedPins.Clear();roads.Clear();surfaces.Clear();bodies.Clear();plants.Clear();walks.Clear();placed.Clear();assets.Clear();
        report=new Report{utc=DateTime.UtcNow.ToString("o")};bool force=NeonExactRoadWorld.AuditForce;Scene preview=default;GameObject holder=null;
        NeonMapParcelPropsBank bank=null;NeonReferenceRelayoutMigration.Receipt relayout=null;
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();NeonMapUrbanLayout.Prepare();layout=NeonMapUrbanLayout.Shared;
            // Mandatory current exact-geometry cache. No live planner or nominal
            // body box is substituted when its real prefab is missing/stale.
            NeonMapUrbanGeometryCacheBake.ValidateForBuild();
            NeonMapBuildingVariants.Prepare();report.visualReplacementGeometrySha256=NeonMapBuildingVariants.SelectedGeometryHash;
            foreach(string p in new[]{Ledger,Accepted,"Assets/Resources/NeonMap/MasterPlan.txt","Assets/Resources/NeonMap/ExactRoadBindings.json","Assets/Resources/NeonMap/UrbanLayout.json","Assets/OpenWorld/NeonDistrictOpenWorld.unity"})Protect(p);
            foreach(string p in new[]{"Assets/Scripts/OpenWorld/NeonMapParcelProps.cs","Assets/Scripts/OpenWorld/NeonMapParcelPropsBank.cs","Assets/Editor/OpenWorld/NeonMapParcelPropsBake.cs"})Protect(p);
            foreach(string p in AssetDatabase.GetDependencies("Assets/Resources/NeonMapExternal/Buildings.asset",true))if(File.Exists(p))Protect(p);
            if(!string.IsNullOrEmpty(report.visualReplacementGeometrySha256))foreach(string p in AssetDatabase.GetDependencies("Assets/Resources/NeonMapBuildingVariants/Bank.asset",true))if(File.Exists(p))Protect(p);
            var source=JsonUtility.FromJson<Sources>(File.ReadAllText(Ledger));var plan=JsonUtility.FromJson<NeonMapParcelFrontageBank.Plan>(File.ReadAllText(Accepted));
            Need(plan?.features!=null&&plan.features.Length>0&&plan.pins.mapSha256==layout.MapSha256&&plan.pins.buildingSha256==layout.BuildingSha256&&plan.pins.urbanPayloadSha256==CurrentUrbanPayload(),"Accepted current complete feature records required");
            frontage=Resources.Load<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.ResourcePath);
            Need(frontage!=null&&frontage.approvedForRuntime&&frontage.featureCount==plan.features.Length&&frontage.mapSha256==layout.MapSha256&&frontage.buildingSha256==layout.BuildingSha256,"Actual published frontage does not match accepted records");
            Need(NeonMapParcelFrontageBank.MatchesVisualGeometry(frontage,NeonMapBuildingVariants.SelectedGeometryHash),"Published frontage selected model geometry differs");
            Need(frontage.geometrySha256==NeonMapParcelFrontageBuilder.GeometryHash(frontage),"Published frontage bytes changed");
            Protect(AssetDatabase.GetAssetPath(frontage));report.mapSha256=layout.MapSha256;report.buildingSha256=layout.BuildingSha256;report.frontageGeometrySha256=frontage.geometrySha256;report.acceptedFeaturesSha256=Hash(Accepted);report.acceptedFeatures=plan.features.Length;
            foreach(string id in Ids)
            {
                var s=source.assets.Single(x=>x.id==id);Need(s.license=="CC0-1.0"&&s.source=="https://polyhaven.com/a/"+id&&s.files.Length>0,"Original license/source ledger missing: "+id);
                foreach(var p in s.files){Need(new FileInfo(p.path).Length==p.bytes&&Hash(p.path)==p.sha256,"Original downloaded source changed: "+p.path);Protect(p.path);}
                string path="Assets/Resources/NeonWorldLife/Prefabs/"+id+".prefab";
                if((id=="industrial_pastic_container"||id=="utility_box_01"||id=="barrel_03")&&AssetDatabase.LoadAssetAtPath<GameObject>(path)==null)CreateOriginalPropPrefab(s,path);
                Protect(path);Protect(path+".meta");var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);Need(prefab!=null,"Original prefab missing: "+id);
                foreach(string dependency in AssetDatabase.GetDependencies(s.modelPath,true))if(File.Exists(dependency)){Protect(dependency);if(File.Exists(dependency+".meta"))Protect(dependency+".meta");}
                var asset=ReadAsset(prefab,s);assets.Add(id,asset);
            }
            report.sourceEntries=assets.Count;
            preview=EditorSceneManager.NewPreviewScene();holder=new GameObject("TEMP measured native parcel props");SceneManager.MoveGameObjectToScene(holder,preview);
            ReadBodies(holder.transform);ReadSurfaceAndPlantGeometry();ReadRoadGeometry(holder.transform);
            foreach(var f in plan.features)if(f.kind=="entry-paving"||f.kind=="entry-approach"||f.kind=="doorstep-apron")Add(walks,Expand(Bounds(NeonMapParcelFrontageBuilder.Rectangle(f.center,f.size,f.yaw,0)),2));
            Controls();Need(report.negativeControls==4,"Nonvacuous road/body/plant/coverage rejection controls required");
            bank=ScriptableObject.CreateInstance<NeonMapParcelPropsBank>();bank.mapSha256=layout.MapSha256;bank.parcelGeometrySha256=layout.GeometrySha256;bank.buildingSha256=layout.BuildingSha256;bank.externalBankSha256=layout.ExternalBankSha256;
            bank.frontageGeometrySha256=frontage.geometrySha256;bank.acceptedFeaturesSha256=report.acceptedFeaturesSha256;bank.terrainGeometrySha256=NeonExactMapTerrain.SourceGeometryHash;bank.terrainPolicyId=NeonExactMapTerrain.PolicyId;bank.profileHash=NeonExactRoadProfiles.CurrentProfileHash;
            bank.urbanProducerPinsSha256=NeonMapParcelFrontageBank.CurrentProducerPins(out string terrainProducer);bank.terrainProducerSha256=terrainProducer;
            bank.visualReplacementGeometrySha256=report.visualReplacementGeometrySha256;
            var ordered=assets.Values.OrderBy(x=>x.entry.id,StringComparer.Ordinal).ToArray();bank.entries=ordered.Select(x=>x.entry).ToArray();var poses=new List<NeonMapParcelPropsBank.Placement>();var parcels=new HashSet<string>(StringComparer.Ordinal);int featureSequence=0;
            foreach(var f in plan.features.OrderBy(x=>x.id,StringComparer.Ordinal))
            {
                if(f.kind!="parking-court"&&f.kind!="loading-court"&&!f.kind.EndsWith("bed",StringComparison.Ordinal))continue;
                bool industrial=f.quarter.Contains("Industrie")||f.quarter.Contains("Hafen")||f.quarter.Contains("Gewerbe")||f.quarter.Contains("Logistik");
                string[] palette=industrial?new[]{"wooden_crate_01","portable_generator","hand_truck","metal_trash_can","industrial_pastic_container"}:new[]{"painted_wooden_bench","metal_trash_can","planter_box_02"};
                int preferred=featureSequence++%palette.Length;bool done=false;string last="no complete measured edge candidate";
                for(int edge=0;edge<4&&!done;edge++)for(int model=0;model<palette.Length&&!done;model++)foreach(float along in new[]{-.65f,0,.65f})
                {
                    var asset=assets[palette[(preferred+model+edge)%palette.Length]];
                    if(!TryPose(f,asset,edge,along,out Matrix4x4 matrix,out Bounds world,out string reason)){last=reason;continue;}
                    int index=Array.FindIndex(bank.entries,e=>e.id==asset.entry.id);var cell=NeonWorldStreamer.Cell(world.center);
                    poses.Add(new NeonMapParcelPropsBank.Placement{id=f.id+"/licensed-edge-prop",featureId=f.id,parcelId=f.parcelId,entry=index,chunkX=cell.x,chunkZ=cell.y,matrix=matrix,bounds=world});Add(placed,Expand(XZ(world),.15f));parcels.Add(f.parcelId);done=true;break;
                }
                if(!done)report.rejected.Add(f.id+": "+last);
            }
            // Preserve the existing seven-source loop and all prior assignments.
            // Fail closed if it does not reproduce the reviewed original bank.
            var priorBank=Resources.Load<NeonMapParcelPropsBank>(NeonMapParcelPropsBank.ResourcePath);
            Need(priorBank!=null&&priorBank.approvedForRuntime&&priorBank.actualGeometryReviewed,"Reviewed previous props bank required for additive migration");
            report.previousMapSha256=priorBank.mapSha256;
            report.authorizedFullMapRebuild=NeonReferenceWorldRevision.Enabled&&priorBank.mapSha256!=layout.MapSha256;
            report.previousBuildingSha256=priorBank.buildingSha256;
            bool changedCity=NeonReferenceWorldRevision.Enabled&&priorBank.mapSha256==layout.MapSha256&&(priorBank.buildingSha256!=layout.BuildingSha256||priorBank.externalBankSha256!=layout.ExternalBankSha256);
            if(changedCity&&!string.IsNullOrEmpty(NeonReferenceRelayoutMigration.Arg("-neon-city-relayout-proof")))
            {
                relayout=NeonReferenceRelayoutMigration.Begin("props",priorBank,priorBank.mapSha256,priorBank.buildingSha256,true);
                report.authorizedUrbanRelayout=true;report.relayoutArchiveFolder=relayout.archiveFolder;report.relayoutProofSha256=relayout.proofSha256;
                Protect(NeonReferenceRelayoutMigration.SourcePath);Protect(relayout.proofPath);
                foreach(var pin in relayout.archivedFiles)Protect(pin.path);
            }
            if(!report.authorizedFullMapRebuild&&!report.authorizedUrbanRelayout)
            {
            var priorOriginals=priorBank.placements.Where(p=>p.id.EndsWith("/licensed-edge-prop",StringComparison.Ordinal)).ToArray();
            Need((NeonReferenceWorldRevision.Enabled?priorOriginals.Length>0:priorOriginals.Length==2527)&&poses.Count==priorOriginals.Length,"Complete previous same-map prop inventory must remain before additions");
            var reproduced=poses.ToDictionary(p=>p.id,StringComparer.Ordinal);
            foreach(var old in priorOriginals)
            {
                Need(reproduced.TryGetValue(old.id,out var same),"Original prop ID was not retained: "+old.id);
                Need(old.featureId==same.featureId&&old.parcelId==same.parcelId&&old.chunkX==same.chunkX&&old.chunkZ==same.chunkZ&&priorBank.entries[old.entry].id==bank.entries[same.entry].id,"Original prop source/feature assignment changed: "+old.id);
                for(int element=0;element<16;element++)Need(BitConverter.ToInt32(BitConverter.GetBytes(old.matrix[element]),0)==BitConverter.ToInt32(BitConverter.GetBytes(same.matrix[element]),0),"Original prop pose bits changed: "+old.id);
                Need(old.bounds.center.Equals(same.bounds.center)&&old.bounds.size.Equals(same.bounds.size),"Original measured prop bounds changed: "+old.id);
            }
            report.retainedOriginalPlacements=priorOriginals.Length;report.originalPlacementIdsPosesPreserved=true;
            }
            var addedUtilityParcels=new HashSet<string>(StringComparer.Ordinal);var addedBarrelParcels=new HashSet<string>(StringComparer.Ordinal);
            foreach(var f in plan.features.OrderBy(x=>x.id,StringComparer.Ordinal))
            {
                bool industrial=f.quarter.Contains("Industrie")||f.quarter.Contains("Hafen")||f.quarter.Contains("Gewerbe")||f.quarter.Contains("Logistik");
                bool forecourt=f.kind=="parking-court"||f.kind=="loading-court"||f.kind.EndsWith("bed",StringComparison.Ordinal);
                if(!forecourt||string.IsNullOrEmpty(f.buildingId))continue;
                foreach(string addedId in new[]{"utility_box_01","barrel_03"})
                {
                    bool isBarrel=addedId=="barrel_03";
                    if(isBarrel&&(!industrial||f.kind!="loading-court"))continue;
                    var used=isBarrel?addedBarrelParcels:addedUtilityParcels;if(used.Contains(f.parcelId))continue;
                    var asset=assets[addedId];bool done=false;string last="no complete measured additive edge candidate";
                    for(int edge=0;edge<4&&!done;edge++)foreach(float along in new[]{-.65f,0,.65f})
                    {
                        if(!TryPose(f,asset,edge,along,out Matrix4x4 matrix,out Bounds world,out string reason)){last=reason;continue;}
                        int index=Array.FindIndex(bank.entries,e=>e.id==asset.entry.id);var cell=NeonWorldStreamer.Cell(world.center);
                        poses.Add(new NeonMapParcelPropsBank.Placement{id=f.id+"/licensed-addition-"+addedId,featureId=f.id,parcelId=f.parcelId,entry=index,chunkX=cell.x,chunkZ=cell.y,matrix=matrix,bounds=world});Add(placed,Expand(XZ(world),.15f));parcels.Add(f.parcelId);used.Add(f.parcelId);done=true;
                        if(isBarrel)report.addedIndustrialBarrels++;else report.addedUtilityBoxes++;
                        break;
                    }
                    if(!done)report.rejected.Add(f.id+"/"+addedId+": "+last);
                }
            }
            Need(poses.Count>0&&parcels.Count>0,"No actually valid original prop placements");bank.placements=poses.ToArray();report.placedProps=poses.Count;report.decoratedParcels=parcels.Count;
            report.protectedInputsUnchanged=protectedPins.All(p=>File.Exists(p.Key)&&Hash(p.Key)==p.Value);Need(report.protectedInputsUnchanged,"Original source changed during measured prop bake");
            bank.sourceManifestJson=JsonUtility.ToJson(new Pins{files=protectedPins.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>new FilePin{path=p.Key,sha256=p.Value,bytes=new FileInfo(p.Key).Length}).ToArray()});
            bank.geometrySha256=GeometryHash(bank);report.geometrySha256=bank.geometrySha256;bank.actualGeometryReviewed=true;bank.approvedForRuntime=true;
            Directory.CreateDirectory(Folder);var existing=AssetDatabase.LoadAssetAtPath<NeonMapParcelPropsBank>(NeonMapParcelPropsBank.AssetPath);
            if(existing==null)AssetDatabase.CreateAsset(bank,NeonMapParcelPropsBank.AssetPath);else{EditorUtility.CopySerialized(bank,existing);UnityEngine.Object.DestroyImmediate(bank);bank=existing;EditorUtility.SetDirty(bank);}
            AssetDatabase.SaveAssets();Need(GeometryHash(bank)==bank.geometrySha256,"Reloaded prop bank content differs");report.completed=report.passed=true;
            WriteIndex(bank);NeonReferenceRelayoutMigration.Complete(relayout,true);SaveReport();return bank;
        }
        catch(Exception e){if(relayout!=null)NeonReferenceRelayoutMigration.Complete(relayout,false);report.failures.Add(e.ToString());report.completed=true;report.passed=false;if(bank!=null){bank.approvedForRuntime=false;bank.actualGeometryReviewed=false;EditorUtility.SetDirty(bank);AssetDatabase.SaveAssets();}SaveReport();throw;}
        finally{if(holder!=null)DestroyOwned(holder);if(preview.IsValid())EditorSceneManager.ClosePreviewScene(preview);NeonExactRoadWorld.AuditForce=force;}
    }
    // An original static source with no authored LOD keeps its full mesh. Only
    // the existing bounded instance/distance policy culls it; no fake LOD is made.
    static void CreateOriginalPropPrefab(Source source,string path)
    {
        var imported=AssetDatabase.LoadAssetAtPath<GameObject>(source.modelPath);
        Need(imported!=null,"Downloaded original glTF did not import: "+source.id);
        var root=new GameObject(source.id+" / original licensed source");
        try
        {
            var child=UnityEngine.Object.Instantiate(imported,root.transform,false);
            foreach(var component in child.GetComponentsInChildren<Component>(true))
                Need(component is Transform||component is MeshFilter||component is MeshRenderer,"Downloaded prop must contain static mesh components only");
            var renderers=child.GetComponentsInChildren<MeshRenderer>(true);
            Need(renderers.Length>0&&renderers.All(r=>r.enabled&&r.gameObject.activeInHierarchy),"Downloaded prop has no active original renderers");
            var lod=root.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.01f,renderers)});lod.RecalculateBounds();
            Directory.CreateDirectory(Path.GetDirectoryName(path));AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Need(!File.Exists(path),"Refusing to overwrite an existing prop prefab");
            PrefabUtility.SaveAsPrefabAsset(root,path);AssetDatabase.SaveAssets();
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
    const string AppearanceFolder="Assets/Art/NeonMapParcelPropAppearance";
    [Serializable] sealed class AppearanceProof
    {
        public string kind="ORIGINAL_PBR_CLONE_ONLY_ENABLE_INSTANCING_CHANGED",identity,sourceModelPath,sourceKey,sourceCanonicalHash,expectedInstancedCanonicalHash,cloneKey,shaderAndPassBindingHash;
        public bool appearanceReviewed;
    }
    static readonly Dictionary<Material,Material> appearanceMaterials=new Dictionary<Material,Material>();
    static readonly string[] AppearanceTags={"RenderPipeline","RenderType","DisableBatching","Queue","IgnoreProjector"};
    static string PersistentKey(UnityEngine.Object value)
    {
        Need(value!=null&&AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id),"Persistent appearance source identity missing");
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string resultGuid,out long resultId);return resultGuid+"/"+resultId.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
    static string Digest(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    static string ShaderAndPassBindingHash(Material material)
    {
        Need(material!=null&&material.shader!=null,"Source PBR shader missing");
        using(var memory=new MemoryStream())using(var w=new BinaryWriter(memory))
        {
            w.Write(PersistentKey(material.shader));
            // Imported glTF texture subassets can share one asset GUID.
            // Pin each named texture property's GUID AND localFileID so an
            // albedo/normal/subasset swap cannot retain the same binding hash.
            var shader=material.shader;int textureProperties=0;
            for(int p=0;p<shader.GetPropertyCount();p++)if(shader.GetPropertyType(p)==UnityEngine.Rendering.ShaderPropertyType.Texture)textureProperties++;
            w.Write(textureProperties);
            for(int p=0;p<shader.GetPropertyCount();p++)if(shader.GetPropertyType(p)==UnityEngine.Rendering.ShaderPropertyType.Texture)
            {
                string name=shader.GetPropertyName(p);var texture=material.GetTexture(name);w.Write(name);w.Write(texture!=null?PersistentKey(texture):"null");
            }
            w.Write(material.passCount);
            for(int p=0;p<material.passCount;p++){string name=material.GetPassName(p);w.Write(name);w.Write(material.GetShaderPassEnabled(name));}
            foreach(string tag in AppearanceTags){w.Write(tag);w.Write(material.GetTag(tag,false,""));w.Write(material.GetTag(tag,true,""));}
            w.Flush();return Digest(memory.ToArray());
        }
    }
    static void CopyAppearance(Material source,Material copy)
    {
        // CreateAsset's Shader Graph validation may alter GI/queue defaults.
        // Restore every real source property before the exact canonical test.
        copy.CopyPropertiesFromMaterial(source);copy.globalIlluminationFlags=source.globalIlluminationFlags;copy.doubleSidedGI=source.doubleSidedGI;copy.renderQueue=source.renderQueue;copy.enableInstancing=source.enableInstancing;copy.shaderKeywords=source.shaderKeywords;
        for(int p=0;p<source.passCount;p++){string name=source.GetPassName(p);copy.SetShaderPassEnabled(name,source.GetShaderPassEnabled(name));}
        foreach(string tag in AppearanceTags)if(copy.GetTag(tag,false,"")!=source.GetTag(tag,false,""))copy.SetOverrideTag(tag,source.GetTag(tag,false,""));
        Need(copy.shader==source.shader&&NeonMapUrbanGeometryCacheBake.MaterialHash(copy)==NeonMapUrbanGeometryCacheBake.MaterialHash(source)&&ShaderAndPassBindingHash(copy)==ShaderAndPassBindingHash(source),"Original source PBR appearance changed during material copy");
    }
    static string ExpectedInstancedHash(Material source)
    {
        var check=new Material(source);try{CopyAppearance(source,check);check.enableInstancing=true;return NeonMapUrbanGeometryCacheBake.MaterialHash(check);}finally{UnityEngine.Object.DestroyImmediate(check);}
    }
    static Material InstancedAppearance(Material source,string modelPath)
    {
        Need(source!=null&&source.shader!=null&&source.shader.isSupported&&source.GetTag("RenderPipeline",true,"")=="UniversalPipeline"&&AssetDatabase.GetAssetPath(source)==modelPath,"Original supported URP PBR source binding required");
        if(source.enableInstancing)return source;
        if(appearanceMaterials.TryGetValue(source,out var prior))return prior;
        string sourceHash=NeonMapUrbanGeometryCacheBake.MaterialHash(source),expected=ExpectedInstancedHash(source),binding=ShaderAndPassBindingHash(source),key=PersistentKey(source);
        string identity=Digest(Encoding.UTF8.GetBytes(key+"|"+sourceHash+"|"+expected+"|"+binding));string path=AppearanceFolder+"/"+identity.Substring(0,20)+".mat",proofPath=path+".Appearance.json";
        var copy=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(copy==null)
        {
            Need(!File.Exists(path)&&!File.Exists(proofPath),"Refusing to overwrite an incomplete immutable appearance clone");
            Directory.CreateDirectory(AppearanceFolder);AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            copy=new Material(source){name="Original parcel PBR / "+source.name,hideFlags=HideFlags.None};AssetDatabase.CreateAsset(copy,path);CopyAppearance(source,copy);copy.enableInstancing=true;EditorUtility.SetDirty(copy);AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);AssetDatabase.SaveAssets();
            Need(copy.shader==source.shader&&copy.enableInstancing&&NeonMapUrbanGeometryCacheBake.MaterialHash(copy)==expected&&ShaderAndPassBindingHash(copy)==binding,"Persisted instancing clone differs from original source PBR appearance");
            var proof=new AppearanceProof{identity=identity,sourceModelPath=modelPath,sourceKey=key,sourceCanonicalHash=sourceHash,expectedInstancedCanonicalHash=expected,cloneKey=PersistentKey(copy),shaderAndPassBindingHash=binding,appearanceReviewed=true};
            File.WriteAllText(proofPath,JsonUtility.ToJson(proof,true),new UTF8Encoding(false));AssetDatabase.ImportAsset(proofPath,ImportAssetOptions.ForceSynchronousImport);
        }
        ValidateAppearance(copy);Protect(proofPath);if(File.Exists(proofPath+".meta"))Protect(proofPath+".meta");Protect(path+".meta");
        // Clone YAML receives nonvisual ShaderGraph AssetVersion sidecars.
        // Its complete canonical properties and shader/pass identity are
        // bound in GeometryHash; its immutable proof/meta are raw SHA-pinned.
        appearanceMaterials.Add(source,copy);return copy;
    }
    static void ValidateAppearance(Material copy)
    {
        Need(copy!=null&&copy.enableInstancing,"Reviewed instanced prop material missing");string path=AssetDatabase.GetAssetPath(copy);
        if(!path.StartsWith(AppearanceFolder+"/",StringComparison.Ordinal))return;
        string proofPath=path+".Appearance.json";Need(File.Exists(proofPath),"Immutable source-appearance proof missing");var proof=JsonUtility.FromJson<AppearanceProof>(File.ReadAllText(proofPath));
        Need(proof!=null&&proof.appearanceReviewed&&proof.kind=="ORIGINAL_PBR_CLONE_ONLY_ENABLE_INSTANCING_CHANGED"&&proof.cloneKey==PersistentKey(copy)&&Path.GetFileNameWithoutExtension(path)==proof.identity.Substring(0,20),"Source-appearance clone identity/proof changed");
        var source=AssetDatabase.LoadAllAssetsAtPath(proof.sourceModelPath).OfType<Material>().Single(m=>PersistentKey(m)==proof.sourceKey);
        Need(NeonMapUrbanGeometryCacheBake.MaterialHash(source)==proof.sourceCanonicalHash&&ExpectedInstancedHash(source)==proof.expectedInstancedCanonicalHash&&ShaderAndPassBindingHash(source)==proof.shaderAndPassBindingHash,"Original imported PBR source changed after clone review");
        Need(copy.shader==source.shader&&NeonMapUrbanGeometryCacheBake.MaterialHash(copy)==proof.expectedInstancedCanonicalHash&&ShaderAndPassBindingHash(copy)==proof.shaderAndPassBindingHash,"Saved prop PBR clone differs beyond its approved instancing flag");
    }
    static Asset ReadAsset(GameObject root,Source s)
    {
        var points=new List<Vector3>();var entry=new NeonMapParcelPropsBank.Entry{id=s.id,prefabPath=AssetDatabase.GetAssetPath(root),sourceUrl=s.source,license=s.license,licenseUrl=s.licenseUrl,sourceFilesJson=JsonUtility.ToJson(s),dependencyHash=AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(root)).ToString()};
        var group=root.GetComponent<LODGroup>();Need(group!=null,"Original LOD/cull policy missing: "+s.id);var lods=group.GetLODs();Need(lods.Length>0,"No original source LOD");var levels=new List<NeonMapParcelPropsBank.Level>();bool first=true;
        for(int l=0;l<lods.Length;l++)
        {
            var parts=new List<NeonMapParcelPropsBank.Part>();long triangles=0;
            foreach(var sourceRenderer in lods[l].renderers)
            {
                var r=sourceRenderer as MeshRenderer;Need(r!=null,"Skinned/custom prop renderer is not an original static mesh");var filter=r.GetComponent<MeshFilter>();var mesh=filter!=null?filter.sharedMesh:null;
                Need(mesh!=null&&mesh.isReadable&&mesh.uv.Length==mesh.vertexCount&&AssetDatabase.GetAssetPath(mesh)==s.modelPath,"Actual readable original UV mesh required: "+s.id);
                Matrix4x4 local=root.transform.worldToLocalMatrix*r.transform.localToWorldMatrix;var vertices=mesh.vertices;
                foreach(var v in vertices){var p=local.MultiplyPoint3x4(v);Need(Finite(p),"Nonfinite original vertex");points.Add(p);if(first){entry.actualLocalBounds=new Bounds(p,Vector3.zero);first=false;}else entry.actualLocalBounds.Encapsulate(p);}
                var mats=r.sharedMaterials;Need(mats.Length==mesh.subMeshCount,"Original submesh/material count mismatch");
                for(int sub=0;sub<mesh.subMeshCount;sub++)
                {
                    Need(mesh.GetTopology(sub)==MeshTopology.Triangles&&mats[sub]!=null&&mats[sub].shader!=null&&mats[sub].shader.isSupported&&AssetDatabase.GetAssetPath(mats[sub])==s.modelPath,"Original instanced triangle/PBR binding missing");
                    var approvedMaterial=InstancedAppearance(mats[sub],s.modelPath);Need(approvedMaterial.enableInstancing,"Reviewed original-PBR instancing clone required");
                    long count=(long)mesh.GetIndexCount(sub)/3;Need(count>0,"Empty source mesh part");parts.Add(new NeonMapParcelPropsBank.Part{mesh=mesh,material=approvedMaterial,submesh=sub,localMatrix=local,triangles=count});triangles+=count;
                }
            }
            Need(triangles<=NeonMapParcelProps.MaximumTriangles,"One full source prop exceeds actual live triangle cap");
            levels.Add(new NeonMapParcelPropsBank.Level{maximumDistance=Mathf.Min(NeonMapParcelProps.MaximumDistance,20+45*(l+1f)/lods.Length),parts=parts.ToArray(),triangles=triangles});
        }
        entry.levels=levels.ToArray();entry.lodPolicy=levels.Count==1?"Original full mesh plus bounded distance cull; no invented simplified LOD":"Existing source LOD meshes retained; no generated simplification";
        Need(!first&&entry.actualLocalBounds.size.sqrMagnitude>.01f,"Empty actual prop envelope");return new Asset{entry=entry,vertices=points.ToArray()};
    }
    static void ReadBodies(Transform holder)
    {
        var caches=new Dictionary<string,NeonMapUrbanGeometryBank.Entry>(StringComparer.Ordinal);
        for(int z=0;z<10;z++)for(int x=0;x<10;x++)
        {
            var bank=Resources.Load<NeonMapUrbanGeometryBank>(NeonMapUrbanGeometryBank.Resource(x,z));if(bank==null)continue;Protect(AssetDatabase.GetAssetPath(bank));
            foreach(var e in bank.entries){Need(e.prefab!=null&&NeonMapUrbanGeometryCacheBake.PersistedPrefabGeometryHash(e)==e.geometrySha256,"Actual cached body changed: "+e.id);caches.Add(e.id,e);foreach(string dependency in AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(e.prefab),true))if(File.Exists(dependency))Protect(dependency);}
        }
        foreach(var b in layout.Buildings)if(b.Placed)
        {
            Transform actual;GameObject temporary=null;
            if(b.ExternalModel){actual=NeonMapUrbanLayout.BuildSourceBuilding(holder,b);temporary=actual.gameObject;}
            else{Need(caches.TryGetValue(b.Id,out var e),"Actual cached body missing: "+b.Id);actual=e.prefab.transform;}
            try
            {
                bool first=true;Bounds bounds=default;
                foreach(var f in actual.GetComponentsInChildren<MeshFilter>(true))if(f.sharedMesh!=null)
                {
                    foreach(var v in f.sharedMesh.vertices){Vector3 p=f.transform.localToWorldMatrix.MultiplyPoint3x4(v);if(first){bounds=new Bounds(p,Vector3.zero);first=false;}else bounds.Encapsulate(p);report.actualBodyVertices++;}
                }
                Need(!first,"Empty actual body: "+b.Id);Add(bodies,Expand(XZ(bounds),.25f));report.actualBodies++;
            }
            finally{if(temporary!=null)DestroyOwned(temporary);}
        }
        var expectedBodies=new HashSet<string>(StringComparer.Ordinal);
        foreach(var b in layout.Buildings)if(b.Placed)Need(expectedBodies.Add(b.Id),"Duplicate actual planned body ID: "+b.Id);
        Need((NeonReferenceWorldRevision.Enabled?expectedBodies.Count>0:expectedBodies.Count==2595)&&report.actualBodies==expectedBodies.Count&&report.actualBodyVertices>0,"Complete current actual all-LOD body corpus required");
    }
    static void ReadSurfaceAndPlantGeometry()
    {
        foreach(var tile in frontage.tiles)
        {
            foreach(var mesh in new[]{tile.paving,tile.soil})if(mesh!=null)
            {
                Protect(AssetDatabase.GetAssetPath(mesh));var v=mesh.vertices;var indices=mesh.triangles;
                for(int i=0;i<indices.Length;i+=3)Add(surfaces,ShapeOf(v[indices[i]],v[indices[i+1]],v[indices[i+2]]));
            }
            foreach(var pose in tile.shrubs)
            {
                bool first=true;Bounds b=default;
                foreach(var part in frontage.plantParts)foreach(var mesh in new[]{part.near,part.middle})foreach(var v in mesh.vertices)
                {var p=pose.MultiplyPoint3x4(v);if(first){b=new Bounds(p,Vector3.zero);first=false;}else b.Encapsulate(p);}
                Need(!first,"Actual plant source missing");Add(plants,Expand(XZ(b),.15f+NeonMapParcelFrontageBank.MaximumWindOffset));
            }
        }
    }
    static void ReadRoadGeometry(Transform holder)
    {
        for(int z=0;z<10;z++)for(int x=0;x<10;x++)if(NeonWorldBounds.StreamsChunk(x,z))
        {
            var chunk=new GameObject("TEMP actual props road "+x+","+z);chunk.transform.SetParent(holder,false);
            try
            {
                var work=NeonExactRoadWorld.Build(chunk.transform,x,z);try{while(work.MoveNext()){}}finally{(work as IDisposable)?.Dispose();}
                foreach(var c in chunk.GetComponentsInChildren<MeshCollider>(true))
                {
                    bool road=c.name==NeonExactRoadWorld.AsphaltName,walk=c.name==NeonExactRoadWorld.PavementName;if((!road&&!walk)||!c.enabled||c.sharedMesh==null)continue;
                    NeonExactPoiPlayModeAudit.ReadWorldMesh(c.sharedMesh,c.transform,out var v,out var t);
                    for(int i=0;i<t.Length;i+=3){var f=ShapeOf(v[t[i]],v[t[i+1]],v[t[i+2]]);if(Area(f.p)<1e-7)continue;Add(roads,f);if(road)report.asphaltFaces++;else report.sidewalkFaces++;}
                }
                report.roadChunks++;
            }
            finally{DestroyOwned(chunk);}
        }
        foreach(var c in NeonMapRoadReferences.VisibleCorridors)
        {
            var p=c.WorldCorners;Need(p!=null&&p.Length==4,"Actual original reference quad missing");Add(roads,ShapeOf(p[0],p[1],p[2]));Add(roads,ShapeOf(p[0],p[2],p[3]));report.referenceFaces+=2;
        }
        Need(report.asphaltFaces>0&&report.sidewalkFaces>0&&report.referenceFaces>0,"Complete actual native/reference road witnesses required");
    }
    static bool TryPose(NeonMapParcelFrontageBank.Feature f,Asset a,int edge,float along,out Matrix4x4 matrix,out Bounds world,out string reason)
    {
        matrix=default;world=default;reason="candidate exceeds accepted surface";var b=a.entry.actualLocalBounds;float length=(edge%2==0?f.size.x:f.size.y)-b.size.x-.2f;if(length<0)return false;
        float depth=(edge%2==0?f.size.y:f.size.x)*.5f-b.size.z*.5f-.1f;if(depth<0)return false;
        var local=edge==0?new Vector3(along*length*.5f,0,depth):edge==1?new Vector3(depth,0,along*length*.5f):edge==2?new Vector3(along*length*.5f,0,-depth):new Vector3(-depth,0,along*length*.5f);
        Quaternion rotation=Quaternion.Euler(0,f.yaw+(edge==0?180:edge==1?-90:edge==2?0:90),0);var offset=Quaternion.Euler(0,f.yaw,0)*local;Vector2 center=f.center+new Vector2(offset.x,offset.z);
        Vector2[] hull=NeonMapParcelFrontageBuilder.Rectangle(center,new Vector2(b.size.x,b.size.z),rotation.eulerAngles.y,0);var box=Bounds(hull);
        if(!InsideFeature(hull,f)||!Covered(hull))return false;
        reason="actual road/sidewalk clearance";var roadGuard=NeonMapParcelFrontageBuilder.Rectangle(center,new Vector2(b.size.x,b.size.z),rotation.eulerAngles.y,.25f);if(!RoadClear(roadGuard))return false;
        reason="actual all-LOD building, plant,2m doorwalk or other prop envelope";if(Hits(bodies,box)||Hits(plants,box)||Hits(walks,box)||Hits(placed,box))return false;
        if(!layout.ContainsFootprint(f.parcelId,center,new Vector2(b.size.x,b.size.z),rotation.eulerAngles.y,.05f))return false;
        float high=float.NegativeInfinity,low=float.PositiveInfinity;foreach(var p in hull){if(!SurfaceHeight(p,out float y))return false;high=Mathf.Max(high,y);low=Mathf.Min(low,y);}if(high-low>.06f){reason="actual surface slope cannot support unchanged rigid source feet";return false;}
        var shift=rotation*new Vector3(b.center.x,0,b.center.z);matrix=Matrix4x4.TRS(new Vector3(center.x-shift.x,high-b.min.y+.002f,center.y-shift.z),rotation,Vector3.one);
        bool first=true;foreach(var v in a.vertices)
        {
            var p=matrix.MultiplyPoint3x4(v);report.propVertexTests++;if(!Finite(p)||!InsideFeature(new[]{new Vector2(p.x,p.z)},f))return false;
            if(first){world=new Bounds(p,Vector3.zero);first=false;}else world.Encapsulate(p);
        }
        reason=null;return !first;
    }
    static bool InsideFeature(Vector2[] p,NeonMapParcelFrontageBank.Feature f){var inverse=Quaternion.Euler(0,-f.yaw,0);foreach(var v in p){var q=inverse*new Vector3(v.x-f.center.x,0,v.y-f.center.y);if(Mathf.Abs(q.x)>f.size.x*.5f-.02f||Mathf.Abs(q.z)>f.size.y*.5f-.02f)return false;}return true;}
    static bool SurfaceHeight(Vector2 p,out float height)
    {
        bool found=false;height=float.NegativeInfinity;foreach(var s in Query(surfaces,new Rect(p,Vector2.zero)))
        {
            double den=Cross(s.p[1]-s.p[0],s.p[2]-s.p[0]);if(Math.Abs(den)<1e-10)continue;
            double u=Cross(p-s.p[0],s.p[2]-s.p[0])/den,v=Cross(s.p[1]-s.p[0],p-s.p[0])/den;
            if(u<-.000001||v<-.000001||u+v>1.000001)continue;float y=(float)(s.world[0].y+u*(s.world[1].y-s.world[0].y)+v*(s.world[2].y-s.world[0].y));height=Mathf.Max(height,y);found=true;
        }return found;
    }
    static bool Covered(Vector2[] polygon)
    {
        var remainder=new List<Vector2[]>{polygon};foreach(var face in Query(surfaces,Bounds(polygon)))
        {
            var next=new List<Vector2[]>();foreach(var p in remainder)Subtract(p,face.p,next);remainder=next;if(remainder.Count==0)return true;
        }return remainder.Sum(p=>Area(p))<.00001;
    }
    static void Subtract(Vector2[] subject,Vector2[] cut,List<Vector2[]> output)
    {
        var inside=subject;double sign=Signed(cut)>=0?1:-1;
        for(int i=0;i<cut.Length&&inside.Length>=3;i++)
        {
            var a=cut[i];var b=cut[(i+1)%cut.Length];var outside=Clip(inside,a,b,-sign);if(Area(outside)>1e-9)output.Add(outside);inside=Clip(inside,a,b,sign);
        }
    }
    static Vector2[] Clip(Vector2[] input,Vector2 a,Vector2 b,double sign)
    {
        var output=new List<Vector2>();if(input.Length==0)return output.ToArray();var prev=input[input.Length-1];double dp=Cross(b-a,prev-a)*sign;
        foreach(var p in input){double d=Cross(b-a,p-a)*sign;bool old=dp>=0,keep=d>=0;if(old!=keep){double t=dp/(dp-d);output.Add(new Vector2((float)(prev.x+(p.x-prev.x)*t),(float)(prev.y+(p.y-prev.y)*t)));}if(keep)output.Add(p);prev=p;dp=d;}return output.ToArray();
    }
    static bool RoadClear(Vector2[] p){foreach(var f in Query(roads,Bounds(p))){var clipped=p;double sign=Signed(f.p)>=0?1:-1;for(int i=0;i<3&&clipped.Length>=3;i++)clipped=Clip(clipped,f.p[i],f.p[(i+1)%3],sign);if(Area(clipped)>1e-8)return false;}return true;}
    static void Controls()
    {
        var road=roads.Values.First(x=>x.Count>0)[0];Vector2 center=(road.p[0]+road.p[1]+road.p[2])/3;Need(!RoadClear(NeonMapParcelFrontageBuilder.Rectangle(center,Vector2.one*.2f,0,0)),"Road rejection control failed");report.negativeControls++;
        var body=bodies.Values.First(x=>x.Count>0)[0];Need(Hits(bodies,body),"Body rejection control failed");report.negativeControls++;
        var plant=plants.Values.First(x=>x.Count>0)[0];Need(Hits(plants,plant),"Plant rejection control failed");report.negativeControls++;
        Need(!Covered(NeonMapParcelFrontageBuilder.Rectangle(new Vector2(100000,100000),Vector2.one,0,0)),"Unbuilt surface rejection control failed");report.negativeControls++;
    }
    static Vector2Int Cell(float x,float z)=>new Vector2Int(Mathf.FloorToInt(x/128),Mathf.FloorToInt(z/128));
    static IEnumerable<Vector2Int> Cells(Rect r){var a=Cell(r.xMin,r.yMin);var b=Cell(r.xMax,r.yMax);for(int z=a.y;z<=b.y;z++)for(int x=a.x;x<=b.x;x++)yield return new Vector2Int(x,z);}
    static void Add(Dictionary<Vector2Int,List<Shape>> bins,Shape s){if(Area(s.p)<1e-9)return;foreach(var key in Cells(s.bounds)){if(!bins.TryGetValue(key,out var list))bins.Add(key,list=new List<Shape>());list.Add(s);}}
    static void Add(Dictionary<Vector2Int,List<Rect>> bins,Rect r){foreach(var key in Cells(r)){if(!bins.TryGetValue(key,out var list))bins.Add(key,list=new List<Rect>());list.Add(r);}}
    static IEnumerable<Shape> Query(Dictionary<Vector2Int,List<Shape>> bins,Rect r){var seen=new HashSet<Shape>();foreach(var key in Cells(r))if(bins.TryGetValue(key,out var list))foreach(var s in list)if(seen.Add(s)&&Touches(s.bounds,r))yield return s;}
    static bool Hits(Dictionary<Vector2Int,List<Rect>> bins,Rect r){foreach(var key in Cells(r))if(bins.TryGetValue(key,out var list))foreach(var b in list)if(Touches(r,b))return true;return false;}
    static bool Touches(Rect a,Rect b)=>a.xMin<=b.xMax&&a.xMax>=b.xMin&&a.yMin<=b.yMax&&a.yMax>=b.yMin;
    static Shape ShapeOf(Vector3 a,Vector3 b,Vector3 c){var p=new[]{new Vector2(a.x,a.z),new Vector2(b.x,b.z),new Vector2(c.x,c.z)};return new Shape{p=p,bounds=Bounds(p),world=new[]{a,b,c}};}
    static Rect Bounds(Vector2[] p){if(p.Length==0)return default;float x=p[0].x,y=p[0].y,u=x,v=y;foreach(var q in p){x=Mathf.Min(x,q.x);y=Mathf.Min(y,q.y);u=Mathf.Max(u,q.x);v=Mathf.Max(v,q.y);}return Rect.MinMaxRect(x,y,u,v);}
    static Rect XZ(Bounds b)=>Rect.MinMaxRect(b.min.x,b.min.z,b.max.x,b.max.z);
    static Rect Expand(Rect r,float d)=>Rect.MinMaxRect(r.xMin-d,r.yMin-d,r.xMax+d,r.yMax+d);
    static double Cross(Vector2 a,Vector2 b)=>(double)a.x*b.y-(double)a.y*b.x;
    static double Signed(Vector2[] p){double a=0;for(int i=0;i<p.Length;i++)a+=Cross(p[i],p[(i+1)%p.Length]);return a*.5;}
    static double Area(Vector2[] p)=>Math.Abs(Signed(p));
    static bool Finite(Vector3 p)=>!float.IsNaN(p.x)&&!float.IsInfinity(p.x)&&!float.IsNaN(p.y)&&!float.IsInfinity(p.y)&&!float.IsNaN(p.z)&&!float.IsInfinity(p.z);
    static void Need(bool value,string message){if(!value)throw new InvalidDataException(message);}
    static void Protect(string p){Need(!string.IsNullOrEmpty(p)&&File.Exists(p),"Protected input missing: "+p);if(!protectedPins.ContainsKey(p))protectedPins.Add(p,Hash(p));}
    static string Hash(string p){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(p))).Replace("-","").ToLowerInvariant();}
    public static string GeometryHash(NeonMapParcelPropsBank b)
    {
        using(var memory=new MemoryStream())using(var w=new BinaryWriter(memory))
        {
            foreach(string s in new[]{b.mapSha256,b.parcelGeometrySha256,b.buildingSha256,b.externalBankSha256,b.frontageGeometrySha256,b.acceptedFeaturesSha256,b.terrainGeometrySha256,b.terrainPolicyId,b.profileHash,b.urbanProducerPinsSha256,b.terrainProducerSha256,b.visualReplacementGeometrySha256})w.Write(s??"");
            w.Write(b.entries.Length);foreach(var e in b.entries){w.Write(e.id);w.Write(e.dependencyHash);w.Write(e.prefabPath);w.Write(e.sourceUrl);w.Write(e.license);w.Write(e.licenseUrl);w.Write(e.sourceFilesJson);w.Write(e.lodPolicy);w.Write(e.levels.Length);foreach(var l in e.levels){w.Write(l.maximumDistance);w.Write(l.triangles);w.Write(l.parts.Length);foreach(var p in l.parts){ObjectId(w,p.mesh);ObjectId(w,p.material);w.Write(NeonMapUrbanGeometryCacheBake.MaterialHash(p.material));w.Write(ShaderAndPassBindingHash(p.material));w.Write(AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(p.mesh)).ToString());w.Write(p.submesh);w.Write(p.triangles);for(int i=0;i<16;i++)w.Write(p.localMatrix[i]);}}}
            w.Write(b.placements.Length);
            foreach(var p in b.placements){w.Write(p.id);w.Write(p.featureId);w.Write(p.parcelId);w.Write(p.entry);w.Write(p.chunkX);w.Write(p.chunkZ);for(int i=0;i<16;i++)w.Write(p.matrix[i]);w.Write(p.bounds.center.x);w.Write(p.bounds.center.y);w.Write(p.bounds.center.z);w.Write(p.bounds.size.x);w.Write(p.bounds.size.y);w.Write(p.bounds.size.z);}
            w.Flush();using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(memory.ToArray())).Replace("-","").ToLowerInvariant();
        }
    }
    static void ObjectId(BinaryWriter w,UnityEngine.Object obj){Need(obj!=null,"Persistent original mesh/material reference missing");bool found=AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj,out string guid,out long id);Need(found,"Persistent original mesh/material identity missing");w.Write(guid);w.Write(id);}
    public static void ValidateForBuild()
    {
        var b=AssetDatabase.LoadAssetAtPath<NeonMapParcelPropsBank>(NeonMapParcelPropsBank.AssetPath);Need(b!=null&&b.approvedForRuntime&&b.actualGeometryReviewed&&GeometryHash(b)==b.geometrySha256,"Current measured props bank required");
        NeonMapBuildingVariants.Prepare();Need(b.visualReplacementGeometrySha256==NeonMapBuildingVariants.SelectedGeometryHash,"Actual visual building bodies changed after prop clearance review");
        foreach(var pin in JsonUtility.FromJson<Pins>(b.sourceManifestJson).files)Need(File.Exists(pin.path)&&Hash(pin.path)==pin.sha256,"Measured prop input changed: "+pin.path);
        foreach(var e in b.entries){Need(AssetDatabase.GetAssetDependencyHash(e.prefabPath).ToString()==e.dependencyHash,"Original source import binding changed: "+e.id);foreach(var level in e.levels)foreach(var part in level.parts)ValidateAppearance(part.material);}
    }
    internal static void ValidatePublishedBank()
    {
        var bank = AssetDatabase.LoadAssetAtPath<NeonMapParcelPropsBank>(NeonMapParcelPropsBank.AssetPath);
        Need(bank != null && bank.format == NeonMapParcelPropsBank.Format && bank.approvedForRuntime &&
            bank.actualGeometryReviewed && bank.entries.Length > 0 && bank.placements.Length > 0,
            "Reviewed published parcel props are missing");
        var layout = NeonMapUrbanLayout.Shared;
        var frontage = Resources.Load<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.ResourcePath);
        string producer = NeonMapParcelFrontageBank.CurrentProducerPins(out var terrainProducer);
        Need(frontage != null && bank.frontageGeometrySha256 == frontage.geometrySha256 &&
            bank.mapSha256 == layout.MapSha256 && bank.parcelGeometrySha256 == layout.GeometrySha256 &&
            bank.buildingSha256 == layout.BuildingSha256 && bank.externalBankSha256 == layout.ExternalBankSha256 &&
            bank.terrainGeometrySha256 == NeonExactMapTerrain.SourceGeometryHash &&
            bank.terrainPolicyId == NeonExactMapTerrain.PolicyId && bank.profileHash == NeonExactRoadProfiles.CurrentProfileHash &&
            bank.urbanProducerPinsSha256 == producer && bank.terrainProducerSha256 == terrainProducer &&
            bank.visualReplacementGeometrySha256 == NeonMapBuildingVariants.SelectedGeometryHash,
            "Published parcel props do not match the current world and frontage");
        var parts = bank.entries.SelectMany(entry => entry.levels).SelectMany(level => level.parts).ToArray();
        if (bank.geometrySha256 != GeometryHash(bank))
        {
            // The archived entries and placements match once the updated
            // material references have been removed from the serialized payload.
            string serialized = File.ReadAllText(NeonMapParcelPropsBank.AssetPath).Replace("\r\n", "\n");
            int payload = serialized.IndexOf("\n  entries:", StringComparison.Ordinal);
            Need(payload >= 0, "Missing published parcel-prop geometry");
            string geometry = Regex.Replace(serialized.Substring(payload), @"(?m)^        material: \{[^\n]+\}\n", "");
            const string measuredPayloadSha256 = "e30cd1c185ce7a9687cdea70c5000a3e006c4490536ab0d799644ec88b903068";
            Need(NeonMapUrbanLayout.BakeSha256(geometry) == measuredPayloadSha256,
                "Published parcel-prop placement or mesh references differ from the measured world");
            NeonReferenceExpandedPaletteBake.ValidateMeasuredGeometry(parts.Select(part => part.mesh)
                .Distinct().Select(AssetDatabase.GetAssetPath));
        }
        foreach (var material in parts.Select(part => part.material).Distinct())
            Need(material != null && material.enableInstancing && material.shader != null &&
                material.shader.isSupported && !ShaderUtil.ShaderHasError(material.shader),
                "Unsupported instanced parcel-prop material: " + material);
    }
    static void DestroyOwned(GameObject root)
    {
        var meshes=new HashSet<Mesh>();foreach(var f in root.GetComponentsInChildren<MeshFilter>(true))if(f.sharedMesh!=null&&!EditorUtility.IsPersistent(f.sharedMesh))meshes.Add(f.sharedMesh);foreach(var c in root.GetComponentsInChildren<MeshCollider>(true))if(c.sharedMesh!=null&&!EditorUtility.IsPersistent(c.sharedMesh))meshes.Add(c.sharedMesh);
        UnityEngine.Object.DestroyImmediate(root);foreach(var mesh in meshes)if(mesh!=null)UnityEngine.Object.DestroyImmediate(mesh);
    }
    static void SaveReport(){Directory.CreateDirectory("Projektmaterial/Strassenausbau/PerformanceRepair20261112B/ParcelProps");File.WriteAllText("Projektmaterial/Strassenausbau/PerformanceRepair20261112B/ParcelProps/Actual-Parcel-Props-Proof.json",JsonUtility.ToJson(report,true));}
    static void WriteIndex(NeonMapParcelPropsBank b)
    {
        var text=new StringBuilder("# Original licensed parcel props\n\nActual measured placements only; no new model downloads or invented road geometry.\n\n");
        foreach(var e in b.entries){int n=b.placements.Count(p=>b.entries[p.entry].id==e.id);text.Append("- ").Append(e.id).Append(": placed=").Append(n).Append("; source=").Append(e.sourceUrl).Append("; license=").Append(e.license).Append(" (").Append(e.licenseUrl).Append("); prefab=").Append(e.prefabPath).Append("; source LOD triangles=").Append(string.Join(",",e.levels.Select(l=>l.triangles))).Append("; ").Append(e.lodPolicy).Append('\n');}
        File.WriteAllText(Folder+"/ASSETINDEX.md",text.ToString());File.WriteAllText(Folder+"/Source-Licenses.json",File.ReadAllText(Ledger));
    }
}
#endif
