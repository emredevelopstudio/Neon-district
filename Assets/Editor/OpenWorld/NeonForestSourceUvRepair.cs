#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using PackageInfo=UnityEditor.PackageManager.PackageInfo;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

// Explicit four-cache UV-only repair; no model/texture/material/alpha/placement bake.
public static class NeonForestSourceUvRepair
{
    public const string SourcePath="Assets/Editor/OpenWorld/NeonForestSourceUvRepair.cs";
    public const string ReceiptPath="Assets/Resources/NeonForestUvRepair/Receipt.json";
    const string Folder="Projektmaterial/Strassenausbau/CityCompletion20261113/ForestUvRepair";
    const string SourceFolder="Assets/Resources/NeonRidgeNature/fir_sapling_medium/";
    const string BankPath="Assets/Resources/NeonForest/Bank.asset";
    const string Node="fir_sapling_medium_a_LOD0";
    const BindingFlags PrivateStatic=BindingFlags.NonPublic|BindingFlags.Static;
    [Serializable] public sealed class Pin{public string path,sha256;public long bytes;}
    [Serializable] public sealed class Row
    {
        public string path,guid,sourcePath,sourceMaterial,sourceMaterialKey,sourceAppearanceHash,cacheAppearanceHash,baseTextureKey,normalTextureKey;
        public string beforeFileSha256,afterFileSha256,geometryWithoutUv0Sha256,rawUvSha256,expectedUvSha256,backupAsset,backupMeta;
        public Vector4 effectiveUnityST;public int vertices,indices,sourceIdentityNegativeControls;
        public bool exactRawSourceIdentity,geometryPreserved,exactExpectedUv,materialPreserved;
        public int currentUvNegativeControls;public bool nativeReloadVerified;
    }
    [Serializable] public sealed class Receipt
    {
        public int format=1;public string utc,unity,error,producerSha256,backupDirectory;
        public bool completed,actualNativeMeshInspection=true,originalSourcesUnchanged,rollbackAttempted,rollbackVerified;
        public string scope="Only UV0 on four existing generated fir branch/dead-branch near/middle meshes. Actual imported source geometry/material effective glTFast ST, exact raw cache identity and idempotence required. Vertex positions/normals/tangents/colours/other UVs/indices/topology/bounds, materials, forest bank and all placements unchanged. No alpha/density/LOD/shader change; no Windows/pixel/FPS approval.";
        public List<Pin> sourcePins=new List<Pin>();public List<Row> rows=new List<Row>();
        public string epoch,historicalReceiptPath,historicalReceiptSha256;
        public bool freshNativeRevalidation,reloadedOutputsUnchanged,historicalBackupsVerified,meshAssetWrites;
        public List<Pin> historicalEvidencePins=new List<Pin>();public List<Transition> reviewedInputTransitions=new List<Transition>();
    }
    sealed class Target
    {
        public int lod,part;public string baseline;
        public string Path=>"Assets/Resources/NeonForest/Tree1"+(lod==0?"Near":"Middle")+"Part"+part+".asset";
        public string Source=>SourceFolder+"fir_sapling_medium_LOD"+(lod==0?"1":"2")+".gltf";
        public string Material=>part==0?"fir_sapling_medium_branches":"fir_sapling_medium_branches_dead";
    }
    static Target[] Targets()=>new[]{
        new Target{lod=0,part=0,baseline="6917a8a99c00f8cbf08cb994b780ead4fcd14065bda3a3a502370907b3c0cffd"},
        new Target{lod=0,part=2,baseline="1f960d7673559779712ef46b938c5b62800ccf59dfb0de44ef5aeb5b9f94c3f6"},
        new Target{lod=1,part=0,baseline="a0a748685109c53eadbe6128d6e324a75d7ae6bf366238690fd0db4f054ccb4a"},
        new Target{lod=1,part=2,baseline="08ea188ea59fa40a02a053d63e9b4a68b42708ef579f23be4aed06296fc38464"}};
    sealed class Work{public Target target;public Mesh cache,raw;public Material sourceMaterial,cacheMaterial;public Vector2[] expected;public Row row;}
    static void Need(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    static string Hash(byte[] bytes){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    static string FileHash(string path)=>Hash(File.ReadAllBytes(path));
    static int Bits(float f)=>BitConverter.SingleToInt32Bits(f);
    static string Key(Object value){Need(value!=null&&AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id),"Actual persistent source identity missing");AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string g,out long n);return g+"/"+n;}
    static void Floats(BinaryWriter w,params float[] values){foreach(float v in values)w.Write(Bits(v));}
    static string UvHash(Vector2[] values)
    {using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)){w.Write(values.Length);foreach(var uv in values)Floats(w,uv.x,uv.y);w.Flush();return Hash(stream.ToArray());}}
    static string GeometryHash(Mesh mesh)
    {
        Need(mesh!=null&&mesh.isReadable&&mesh.blendShapeCount==0&&mesh.bindposes.Length==0&&mesh.boneWeights.Length==0,"Only actual readable static source meshes supported");
        using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream))
        {
            w.Write(mesh.vertexCount);w.Write((int)mesh.indexFormat);w.Write(mesh.subMeshCount);
            var attrs=mesh.GetVertexAttributes();w.Write(attrs.Length);foreach(var a in attrs){w.Write((int)a.attribute);w.Write((int)a.format);w.Write(a.dimension);w.Write(a.stream);}
            foreach(var p in mesh.vertices)Floats(w,p.x,p.y,p.z);w.Write(mesh.normals.Length);foreach(var p in mesh.normals)Floats(w,p.x,p.y,p.z);
            w.Write(mesh.tangents.Length);foreach(var p in mesh.tangents)Floats(w,p.x,p.y,p.z,p.w);w.Write(mesh.colors.Length);foreach(var p in mesh.colors)Floats(w,p.r,p.g,p.b,p.a);
            for(int channel=1;channel<8;channel++){var uv=new List<Vector4>();mesh.GetUVs(channel,uv);w.Write(uv.Count);foreach(var p in uv)Floats(w,p.x,p.y,p.z,p.w);}
            var bounds=mesh.bounds;Floats(w,bounds.center.x,bounds.center.y,bounds.center.z,bounds.extents.x,bounds.extents.y,bounds.extents.z);
            for(int sub=0;sub<mesh.subMeshCount;sub++){w.Write((int)mesh.GetTopology(sub));w.Write(mesh.GetBaseVertex(sub));var data=mesh.GetSubMesh(sub);w.Write(data.firstVertex);w.Write(data.vertexCount);w.Write(data.indexStart);w.Write(data.indexCount);Floats(w,data.bounds.center.x,data.bounds.center.y,data.bounds.center.z,data.bounds.extents.x,data.bounds.extents.y,data.bounds.extents.z);var indices=mesh.GetIndices(sub,false);w.Write(indices.Length);foreach(int index in indices)w.Write(index);}
            w.Flush();return Hash(stream.ToArray());
        }
    }
    static bool Same(Vector4 a,Vector4 b)=>Bits(a.x)==Bits(b.x)&&Bits(a.y)==Bits(b.y)&&Bits(a.z)==Bits(b.z)&&Bits(a.w)==Bits(b.w);
    static Vector4 EffectiveST(Material material,string property)
    {
        Need(material.HasProperty(property)&&material.GetTexture(property)!=null&&material.HasProperty(property+"_ST"),"Actual imported texture/ST missing: "+property);
        Need(!material.HasProperty(property+"_texCoord")||material.GetFloat(property+"_texCoord")==0,"Non-UV0 source is unsupported");
        if(material.HasProperty(property+"_Rotation")){var rotation=material.GetVector(property+"_Rotation");Need(rotation==Vector4.zero,"Texture rotation needs a separately reviewed repair");}
        var st=material.GetVector(property+"_ST");var scale=material.GetTextureScale(property);var offset=material.GetTextureOffset(property);
        Need(Same(st,new Vector4(scale.x,scale.y,offset.x,offset.y)),"Imported effective ST APIs disagree");
        Need(st.x>0&&st.y>0&&!float.IsNaN(st.z)&&!float.IsNaN(st.w)&&!float.IsInfinity(st.x)&&!float.IsInfinity(st.y)&&!float.IsInfinity(st.z)&&!float.IsInfinity(st.w),"Unsupported/nonfinite source texture transform");return st;
    }
    static Transform Specimen(string path)
    {var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);Need(model!=null,"Actual original glTF missing: "+path);var specimen=model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==Node);Need(specimen!=null,"Actual original fir specimen missing");return specimen;}
    static Mesh RawSource(Target t,Vector3 root,float height,out Material material)
    {
        material=null;var combinations=new List<CombineInstance>();
        foreach(var filter in Specimen(t.Source).GetComponentsInChildren<MeshFilter>(true))
        {
            var renderer=filter.GetComponent<Renderer>();Need(renderer!=null&&filter.sharedMesh!=null&&filter.sharedMesh.isReadable,"Actual source primitive unreadable");var mats=renderer.sharedMaterials;
            for(int sub=0;sub<Mathf.Min(mats.Length,filter.sharedMesh.subMeshCount);sub++)if(mats[sub]!=null&&mats[sub].name==t.Material)
            {if(material!=null)Need(material==mats[sub],"Material-name collision across different original source materials");material=mats[sub];combinations.Add(new CombineInstance{mesh=filter.sharedMesh,subMeshIndex=sub,transform=Matrix4x4.Scale(Vector3.one/height)*Matrix4x4.Translate(-root)*filter.transform.localToWorldMatrix});}
        }
        Need(material!=null&&AssetDatabase.GetAssetPath(material)==t.Source&&combinations.Count>0,"Actual source material/mesh pairing absent");
        var raw=new Mesh{indexFormat=IndexFormat.UInt32,name="TEMP exact original fir normalization"};try{raw.CombineMeshes(combinations.ToArray(),true,true);return raw;}catch{Object.DestroyImmediate(raw);throw;}
    }
    static List<string> SourceFiles()
    {
        var paths=new SortedSet<string>(StringComparer.Ordinal);
        void Add(string path){Need(File.Exists(path),"UV repair source pin missing: "+path);paths.Add(path.Replace('\\','/'));}
        foreach(string path in new[]{SourcePath,SourcePath+".meta","Assets/Editor/OpenWorld/NeonForestAssets.cs","Assets/Editor/OpenWorld/NeonMapNaturalAssetValidation.cs","Assets/Editor/OpenWorld/NeonMapUrbanGeometryCacheBake.cs",BankPath,BankPath+".meta","Assets/Scripts/OpenWorld/NeonMapVegetation.cs","Assets/Resources/NeonMap/MasterPlan.txt","Assets/Resources/NeonLandscape/GrassWind.shader","Assets/Resources/NeonLandscape/GrassWind.shader.meta","Packages/manifest.json","Packages/packages-lock.json"})Add(path);
        foreach(var t in Targets())
        {
            foreach(string logical in AssetDatabase.GetDependencies(t.Source,true))
            {
                string path=logical;
                if(logical.StartsWith("Packages/",StringComparison.Ordinal))
                {var owner=PackageInfo.FindForAssetPath(logical);Need(owner!=null,"Actual package dependency missing: "+logical);path=Path.GetRelativePath(Directory.GetCurrentDirectory(),Path.Combine(owner.resolvedPath,logical.Substring(("Packages/"+owner.name+"/").Length)));}
                if(File.Exists(path)){Add(path);if(File.Exists(path+".meta"))Add(path+".meta");}
            }
            string mat=t.Path.Replace(".asset",".mat");Add(mat);Add(mat+".meta");Add(t.Path+".meta");
        }
        var package=PackageInfo.FindForAssetPath("Packages/com.unity.cloud.gltfast");Need(package!=null,"Actual glTFast package source missing");
        foreach(string rel in new[]{"package.json","Runtime/Scripts/Material/MaterialGenerator.cs","Runtime/Scripts/Material/ShaderGraphMaterialGenerator.cs"})Add(Path.GetRelativePath(Directory.GetCurrentDirectory(),Path.Combine(package.resolvedPath,rel)));
        return paths.ToList();
    }
    static List<Pin> Pins()=>SourceFiles().Select(path=>new Pin{path=path,sha256=FileHash(path),bytes=new FileInfo(path).Length}).ToList();
    static void CheckPins(List<Pin> pins)
    {
        var paths=SourceFiles();Need(pins!=null&&paths.Count==pins.Count,"Current UV repair source inventory differs");
        for(int i=0;i<paths.Count;i++)Need(pins[i].path==paths[i]&&pins[i].sha256==FileHash(paths[i])&&pins[i].bytes==new FileInfo(paths[i]).Length,"UV repair original input changed: "+paths[i]);
    }
    static void Backup(string path,string destination)
    {if(File.Exists(destination))Need(FileHash(path)==FileHash(destination),"Immutable UV backup already differs");else File.Copy(path,destination,false);Need(FileHash(path)==FileHash(destination),"UV backup verification failed");}
    public static void Run()
    {try{Repair();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static void Repair()
    {
        Need(!Application.isPlaying&&Path.GetFullPath("Assets")==Path.GetFullPath(Application.dataPath),"Offline actual project required");
        if(File.Exists(ReceiptPath)){ValidateForSourceBinding();Debug.Log("Four-cache fir UV repair already verified; no assets/receipt rewritten");return;}
        var report=new Receipt{utc=DateTime.UtcNow.ToString("o"),unity=Application.unityVersion,producerSha256=FileHash(SourcePath)};var work=new List<Work>();bool writes=false;
        Directory.CreateDirectory(Folder);
        try
        {
            report.sourcePins=Pins();var bank=Resources.Load<NeonForestBank>("NeonForest/Bank");Need(bank!=null&&bank.species.Length==3&&bank.species[1].name=="fir_sapling_medium","Actual existing fir bank identity missing");
            var filters=Specimen(SourceFolder+"fir_sapling_medium_LOD2.gltf").GetComponentsInChildren<MeshFilter>(true);
            var boundsMethod=typeof(NeonForestAssets).GetMethod("BoundsOf",PrivateStatic);var rootMethod=typeof(NeonForestAssets).GetMethod("RootOf",PrivateStatic);Need(boundsMethod!=null&&rootMethod!=null,"Original normalizer implementation unavailable");
            var bounds=(Bounds)boundsMethod.Invoke(null,new object[]{filters});var root=(Vector3)rootMethod.Invoke(null,new object[]{filters,bounds});Need(bounds.size.y>0,"Original source height empty");
            foreach(var t in Targets())
            {
                Need(FileHash(t.Path)==t.baseline,"Unreviewed/nonraw fir cache bytes: "+t.Path);var cache=AssetDatabase.LoadAssetAtPath<Mesh>(t.Path);var part=t.lod==0?bank.species[1].near[t.part]:bank.species[1].middle[t.part];Need(part.mesh==cache&&part.material!=null,"Actual forest bank points at a different cache part");
                var raw=RawSource(t,root,bounds.size.y,out var sourceMaterial);var item=new Work{target=t,cache=cache,raw=raw,sourceMaterial=sourceMaterial,cacheMaterial=part.material};work.Add(item);
                string geometry=GeometryHash(cache);Need(geometry==GeometryHash(raw)&&UvHash(cache.uv)==UvHash(raw.uv),"Cached geometry/raw UV do not match actual original imported source: "+t.Path);
                Need(part.material.GetTexture("_BaseMap")==sourceMaterial.GetTexture("baseColorTexture")&&part.material.GetTexture("_BumpMap")==sourceMaterial.GetTexture("normalTexture"),"Actual original wood textures differ from stored cache");
                var st=EffectiveST(sourceMaterial,"baseColorTexture");Need(Same(st,EffectiveST(sourceMaterial,"normalTexture")),"Original normal/base UV transforms differ");
                if(sourceMaterial.HasProperty("metallicRoughnessTexture")&&sourceMaterial.GetTexture("metallicRoughnessTexture")!=null)Need(Same(st,EffectiveST(sourceMaterial,"metallicRoughnessTexture")),"Original ORM/base transforms differ");
                Need(!Same(st,new Vector4(1,1,0,0)),"This explicit wood target has no original transform to repair");
                item.expected=raw.uv.Select(p=>new Vector2(p.x*st.x+st.z,p.y*st.y+st.w)).ToArray();Need(item.expected.Length==cache.vertexCount&&UvHash(item.expected)!=UvHash(raw.uv),"Native transformed source UV control is vacuous");
                item.row=new Row{path=t.Path,guid=AssetDatabase.AssetPathToGUID(t.Path),sourcePath=t.Source,sourceMaterial=t.Material,sourceMaterialKey=Key(sourceMaterial),sourceAppearanceHash=NeonMapNaturalAssetValidation.MaterialAppearanceHash(sourceMaterial),cacheAppearanceHash=NeonMapNaturalAssetValidation.MaterialAppearanceHash(part.material),baseTextureKey=Key(sourceMaterial.GetTexture("baseColorTexture")),normalTextureKey=Key(sourceMaterial.GetTexture("normalTexture")),beforeFileSha256=FileHash(t.Path),geometryWithoutUv0Sha256=geometry,rawUvSha256=UvHash(raw.uv),expectedUvSha256=UvHash(item.expected),effectiveUnityST=st,vertices=cache.vertexCount,indices=(int)cache.GetIndexCount(0),exactRawSourceIdentity=true};report.rows.Add(item.row);
                // Negative control alters only a temporary copy's original UV.
                var wrong=(Vector2[])cache.uv.Clone();wrong[0].x=BitConverter.Int32BitsToSingle(Bits(wrong[0].x)+1);Need(UvHash(wrong)!=UvHash(raw.uv),"Deliberately corrupted source UV copy was accepted");item.row.sourceIdentityNegativeControls=1;
            }
            CheckPins(report.sourcePins);report.backupDirectory=Folder+"/Backups/"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff");Directory.CreateDirectory(report.backupDirectory);
            foreach(var item in work){var row=item.row;row.backupAsset=report.backupDirectory+"/"+Path.GetFileName(row.path);row.backupMeta=row.backupAsset+".meta";Backup(row.path,row.backupAsset);Backup(row.path+".meta",row.backupMeta);}
            // All four originals and their immutable backups have passed BEFORE
            // the first assignment. Save only these specifically owned assets.
            writes=true;foreach(var item in work){item.cache.uv=item.expected;Need(GeometryHash(item.cache)==item.row.geometryWithoutUv0Sha256,"UV setter changed non-UV geometry");EditorUtility.SetDirty(item.cache);AssetDatabase.SaveAssetIfDirty(item.cache);}
            foreach(var item in work)
            {
                AssetDatabase.ImportAsset(item.row.path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(item.row.path);
                var row=item.row;row.geometryPreserved=GeometryHash(mesh)==row.geometryWithoutUv0Sha256;row.exactExpectedUv=UvHash(mesh.uv)==row.expectedUvSha256;
                row.materialPreserved=item.cacheMaterial.GetTexture("_BaseMap")==item.sourceMaterial.GetTexture("baseColorTexture")&&NeonMapNaturalAssetValidation.MaterialAppearanceHash(item.sourceMaterial)==row.sourceAppearanceHash&&NeonMapNaturalAssetValidation.MaterialAppearanceHash(item.cacheMaterial)==row.cacheAppearanceHash;
                Need(row.geometryPreserved&&row.exactExpectedUv&&row.materialPreserved&&AssetDatabase.AssetPathToGUID(row.path)==row.guid,"Native reloaded UV repair differs: "+row.path);row.afterFileSha256=FileHash(row.path);
            }
            CheckPins(report.sourcePins);report.originalSourcesUnchanged=true;report.completed=true;
            Directory.CreateDirectory(Path.GetDirectoryName(ReceiptPath));File.WriteAllText(ReceiptPath,JsonUtility.ToJson(report,true),new UTF8Encoding(false));AssetDatabase.ImportAsset(ReceiptPath,ImportAssetOptions.ForceSynchronousImport);ValidateForSourceBinding();
            File.WriteAllText(Folder+"/Actual-Fir4Wood-UV-Repair.json",JsonUtility.ToJson(report,true));Debug.Log("Native four-wood fir UV source repair complete; no Windows/forest-density/FPS claim");
        }
        catch(Exception error)
        {
            report.error=error.ToString();report.completed=false;
            if(writes)
            {
                report.rollbackAttempted=true;bool restored=true;
                foreach(var item in work)try{Need(Targets().Any(t=>t.Path==item.row.path),"Rollback target outside four owned caches");File.Copy(item.row.backupAsset,item.row.path,true);File.Copy(item.row.backupMeta,item.row.path+".meta",true);AssetDatabase.ImportAsset(item.row.path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);restored&=FileHash(item.row.path)==item.row.beforeFileSha256;}catch(Exception rollback){restored=false;report.error+="\nROLLBACK: "+rollback;}
                report.rollbackVerified=restored;
            }
            if(File.Exists(ReceiptPath)){File.WriteAllText(ReceiptPath,JsonUtility.ToJson(report,true));AssetDatabase.ImportAsset(ReceiptPath,ImportAssetOptions.ForceSynchronousImport);}
            File.WriteAllText(Folder+"/Actual-Fir4Wood-UV-Repair.FAILED.json",JsonUtility.ToJson(report,true));throw;
        }
        finally{foreach(var item in work)if(item.raw!=null)Object.DestroyImmediate(item.raw);}
    }
    // A new native inspection epoch, not an extension of the historical pass.
    // These are the only three reviewed historical-input transitions. The
    // producer itself is separately rebound to its actual installed bytes.
    const string HistoricalReceiptSha256="c1113b2acf756c53ca5802145b648fa25e70939fa74c6dbf0ab7ff05d426bd3a";
    const string HistoricalProducerSha256="81f6c7228d402b307ea97dc57d9edbca5cf2130e5963b30a838f7d3f6dd7959b";
    const string RevalidationFolder=Folder+"/Revalidation20261115";
    const string HistoricalReceiptPath=RevalidationFolder+"/Historical-Receipt.json";
    const string HistoricalProducerPath="Tools/WorldReference20261115/ForestUvRevalidation01/Inputs/Historical-Producer.cs.txt";
    const string RevalidationEpoch="reference-20261115-fir4-current-v1";
    [Serializable] public sealed class Transition{public string path,historicalSha256,currentSha256;}
    static Transition[] ReviewedInputTransitions()=>new[]{
        new Transition{path="Assets/Editor/OpenWorld/NeonMapUrbanGeometryCacheBake.cs",historicalSha256="2d30371782ccd5ecd95978cf2659af729a4ac87e9f02f2fed4ac9dde8b6b4857",currentSha256="03d61bfb7ac25c8a89dc491eb4d59a22d45054027c319c57669a37a3af98a6da"},
        new Transition{path="Assets/Resources/NeonMap/MasterPlan.txt",historicalSha256="455cb842a2a954a7600d7ef5950b521056b06c5254a70cb82ffc9cc80624278e",currentSha256="238e15204eba332fd8b7ee3737a124333a7457823ac073864460959762ebb34c"},
        new Transition{path="Assets/Scripts/OpenWorld/NeonMapVegetation.cs",historicalSha256="9f07a8d6efc89675f9f7a545904dfa169b7fe692c506e01ee62d02d45d017eab",currentSha256="1a008a814e02e5e429cd4b80a518e8f284e0809f77db90cca041f050a8f263b3"}};
    static Receipt HistoricalReceipt()
    {
        Need(File.Exists(HistoricalReceiptPath)&&FileHash(HistoricalReceiptPath)==HistoricalReceiptSha256,"Immutable historical UV receipt missing/different");
        Need(File.Exists(HistoricalProducerPath)&&FileHash(HistoricalProducerPath)==HistoricalProducerSha256,"Immutable original UV producer missing/different");
        var old=JsonUtility.FromJson<Receipt>(File.ReadAllText(HistoricalReceiptPath));
        Need(old!=null&&old.format==1&&old.completed&&old.actualNativeMeshInspection&&old.originalSourcesUnchanged&&old.producerSha256==HistoricalProducerSha256&&old.rows!=null&&old.rows.Count==4&&old.sourcePins!=null&&old.sourcePins.Count==84,"Historical UV receipt is not the reviewed original native repair");
        var targets=Targets();for(int i=0;i<targets.Length;i++)
        {
            var row=old.rows[i];var t=targets[i];
            Need(row.path==t.Path&&row.sourcePath==t.Source&&row.sourceMaterial==t.Material&&row.beforeFileSha256==t.baseline&&row.exactRawSourceIdentity&&row.geometryPreserved&&row.exactExpectedUv&&row.materialPreserved&&row.sourceIdentityNegativeControls==1,"Historical four-target proof differs");
            Need(row.backupAsset==old.backupDirectory+"/"+Path.GetFileName(t.Path)&&row.backupMeta==row.backupAsset+".meta","Historical backup path differs");
            var meta=old.sourcePins.Single(p=>p.path==t.Path+".meta");
            Need(FileHash(row.backupAsset)==t.baseline&&FileHash(row.backupMeta)==meta.sha256&&new FileInfo(row.backupMeta).Length==meta.bytes,"Historical original mesh/meta backup differs: "+t.Path);
        }
        return old;
    }
    static List<Transition> HistoricalTransition(Receipt old,List<Pin> current)
    {
        Need(current!=null&&current.Count==old.sourcePins.Count,"Historical/current source inventory changed");var result=new List<Transition>();
        var reviewed=ReviewedInputTransitions();
        for(int i=0;i<current.Count;i++)
        {
            var before=old.sourcePins[i];var now=current[i];Need(before.path==now.path,"Historical/current source path inventory changed");
            if(before.path==SourcePath)
            {Need(before.sha256==HistoricalProducerSha256&&now.sha256==FileHash(SourcePath)&&now.sha256!=before.sha256,"Explicit UV reinspection producer transition differs");result.Add(new Transition{path=now.path,historicalSha256=before.sha256,currentSha256=now.sha256});continue;}
            var known=reviewed.SingleOrDefault(x=>x.path==now.path);
            if(known!=null){Need(before.sha256==known.historicalSha256&&now.sha256==known.currentSha256,"Reviewed historical source transition differs: "+now.path);result.Add(new Transition{path=now.path,historicalSha256=before.sha256,currentSha256=now.sha256});}
            else Need(before.sha256==now.sha256&&before.bytes==now.bytes,"Unreviewed historical UV source changed: "+now.path);
        }
        Need(result.Count==4&&reviewed.All(x=>result.Any(y=>y.path==x.path)),"Expected exactly three reviewed inputs plus the reinspection producer");return result;
    }
    static List<Pin> HistoricalEvidence(Receipt old)
    {
        var paths=new SortedSet<string>(StringComparer.Ordinal){HistoricalReceiptPath,HistoricalProducerPath};
        foreach(var row in old.rows){paths.Add(row.backupAsset);paths.Add(row.backupMeta);}
        return paths.Select(p=>new Pin{path=p,sha256=FileHash(p),bytes=new FileInfo(p).Length}).ToList();
    }
    static void SamePins(List<Pin> actual,List<Pin> expected,string context)
    {Need(actual!=null&&actual.Count==expected.Count,context+" inventory differs");for(int i=0;i<expected.Count;i++)Need(actual[i].path==expected[i].path&&actual[i].sha256==expected[i].sha256&&actual[i].bytes==expected[i].bytes,context+" differs: "+expected[i].path);}
    static Vector4 ReinspectAppearance(Target t,Material source,Material cache,Row old)
    {
        Need(source!=null&&cache!=null&&AssetDatabase.GetAssetPath(source)==t.Source&&source.name==t.Material&&AssetDatabase.GetAssetPath(cache)==t.Path.Replace(".asset",".mat"),"Native source/cache material binding differs");
        Need(Key(source)==old.sourceMaterialKey&&NeonMapNaturalAssetValidation.MaterialAppearanceHash(source)==old.sourceAppearanceHash&&NeonMapNaturalAssetValidation.MaterialAppearanceHash(cache)==old.cacheAppearanceHash,"Native historical material appearance differs");
        Need(cache.GetTexture("_BaseMap")==source.GetTexture("baseColorTexture")&&cache.GetTexture("_BumpMap")==source.GetTexture("normalTexture")&&Key(source.GetTexture("baseColorTexture"))==old.baseTextureKey&&Key(source.GetTexture("normalTexture"))==old.normalTextureKey,"Native original source/cache texture identity differs");
        var st=EffectiveST(source,"baseColorTexture");Need(Same(st,old.effectiveUnityST)&&Same(st,EffectiveST(source,"normalTexture"))&&!Same(st,new Vector4(1,1,0,0)),"Native historical effective ST differs");
        if(source.HasProperty("metallicRoughnessTexture")&&source.GetTexture("metallicRoughnessTexture")!=null)Need(Same(st,EffectiveST(source,"metallicRoughnessTexture")),"Native original ORM ST differs");return st;
    }
    public static void RunRevalidateCurrent()
    {try{RevalidateCurrent();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static void RevalidateCurrent()
    {
        Need(!Application.isPlaying&&Path.GetFullPath("Assets")==Path.GetFullPath(Application.dataPath),"Offline actual project required");
        Need(File.Exists(ReceiptPath),"Original four-cache repair receipt required; revalidation never performs a repair");
        var previousReceipt=File.ReadAllBytes(ReceiptPath);Directory.CreateDirectory(RevalidationFolder);
        if(Hash(previousReceipt)==HistoricalReceiptSha256)Backup(ReceiptPath,HistoricalReceiptPath);
        var old=HistoricalReceipt();var pins=Pins();var transitions=HistoricalTransition(old,pins);var evidence=HistoricalEvidence(old);
        var report=new Receipt{format=2,utc=DateTime.UtcNow.ToString("o"),unity=Application.unityVersion,producerSha256=FileHash(SourcePath),backupDirectory=old.backupDirectory,epoch=RevalidationEpoch,historicalReceiptPath=HistoricalReceiptPath,historicalReceiptSha256=HistoricalReceiptSha256,sourcePins=pins,historicalEvidencePins=evidence,reviewedInputTransitions=transitions,
            scope="Fresh native four-cache UV/material reinspection against the immutable original repair, after exactly three pinned map/cache-producer/vegetation input transitions plus this producer. No mesh/material/texture/bank/placement writes. This proves only current original-source normalization, non-UV geometry, effective UV0 and unchanged material/texture identities; it does not certify changed map/vegetation/world geometry, Nature publication, Windows appearance or FPS."};
        var work=new List<Work>();bool receiptWriteAttempted=false;
        try
        {
            var bank=Resources.Load<NeonForestBank>("NeonForest/Bank");Need(bank!=null&&bank.species.Length==3&&bank.species[1].name=="fir_sapling_medium","Actual existing fir bank identity missing");
            var filters=Specimen(SourceFolder+"fir_sapling_medium_LOD2.gltf").GetComponentsInChildren<MeshFilter>(true);
            var boundsMethod=typeof(NeonForestAssets).GetMethod("BoundsOf",PrivateStatic);var rootMethod=typeof(NeonForestAssets).GetMethod("RootOf",PrivateStatic);Need(boundsMethod!=null&&rootMethod!=null,"Original normalizer implementation unavailable");
            var bounds=(Bounds)boundsMethod.Invoke(null,new object[]{filters});var root=(Vector3)rootMethod.Invoke(null,new object[]{filters,bounds});Need(bounds.size.y>0,"Original source height empty");
            var targets=Targets();for(int i=0;i<targets.Length;i++)
            {
                var t=targets[i];var history=old.rows[i];Need(FileHash(t.Path)==history.afterFileSha256,"Current repaired output bytes changed: "+t.Path);
                var cache=AssetDatabase.LoadAssetAtPath<Mesh>(t.Path);var part=t.lod==0?bank.species[1].near[t.part]:bank.species[1].middle[t.part];Need(cache!=null&&part.mesh==cache&&part.material!=null,"Actual bank cache identity differs");
                var raw=RawSource(t,root,bounds.size.y,out var material);var item=new Work{target=t,cache=cache,raw=raw,sourceMaterial=material,cacheMaterial=part.material};work.Add(item);
                var st=ReinspectAppearance(t,material,part.material,history);string geometry=GeometryHash(raw),rawUv=UvHash(raw.uv);
                Need(geometry==history.geometryWithoutUv0Sha256&&GeometryHash(cache)==geometry&&rawUv==history.rawUvSha256,"Fresh native original non-UV geometry/raw UV differs: "+t.Path);
                item.expected=raw.uv.Select(p=>new Vector2(p.x*st.x+st.z,p.y*st.y+st.w)).ToArray();string expected=UvHash(item.expected);
                Need(cache.vertexCount==history.vertices&&cache.subMeshCount==1&&(int)cache.GetIndexCount(0)==history.indices&&item.expected.Length==cache.vertexCount&&expected==history.expectedUvSha256&&UvHash(cache.uv)==expected&&expected!=rawUv&&AssetDatabase.AssetPathToGUID(t.Path)==history.guid,"Fresh native exact effective UV/geometry identity differs: "+t.Path);
                var wrongRaw=(Vector2[])raw.uv.Clone();wrongRaw[0].x=BitConverter.Int32BitsToSingle(Bits(wrongRaw[0].x)+1);Need(UvHash(wrongRaw)!=rawUv,"Corrupt raw-UV negative control was accepted");
                var wrongCurrent=(Vector2[])cache.uv.Clone();wrongCurrent[0].x=BitConverter.Int32BitsToSingle(Bits(wrongCurrent[0].x)+1);Need(UvHash(wrongCurrent)!=expected,"Corrupt current-UV negative control was accepted");
                item.row=new Row{path=t.Path,guid=AssetDatabase.AssetPathToGUID(t.Path),sourcePath=t.Source,sourceMaterial=t.Material,sourceMaterialKey=Key(material),sourceAppearanceHash=NeonMapNaturalAssetValidation.MaterialAppearanceHash(material),cacheAppearanceHash=NeonMapNaturalAssetValidation.MaterialAppearanceHash(part.material),baseTextureKey=Key(material.GetTexture("baseColorTexture")),normalTextureKey=Key(material.GetTexture("normalTexture")),beforeFileSha256=t.baseline,afterFileSha256=FileHash(t.Path),geometryWithoutUv0Sha256=geometry,rawUvSha256=rawUv,expectedUvSha256=expected,backupAsset=history.backupAsset,backupMeta=history.backupMeta,effectiveUnityST=st,vertices=cache.vertexCount,indices=(int)cache.GetIndexCount(0),exactRawSourceIdentity=true,geometryPreserved=true,exactExpectedUv=true,materialPreserved=true,sourceIdentityNegativeControls=1,currentUvNegativeControls=1};report.rows.Add(item.row);
            }
            // Import/reload only. Deliberately no UV assignment, SetDirty or Save.
            foreach(var item in work)
            {
                AssetDatabase.ImportAsset(item.target.Path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(item.target.Path);var row=item.row;
                Need(mesh!=null&&GeometryHash(mesh)==row.geometryWithoutUv0Sha256&&UvHash(mesh.uv)==row.expectedUvSha256&&FileHash(row.path)==row.afterFileSha256&&AssetDatabase.AssetPathToGUID(row.path)==row.guid,"Current output changed during native reload: "+row.path);
                var part=item.target.lod==0?bank.species[1].near[item.target.part]:bank.species[1].middle[item.target.part];Need(part.mesh==mesh,"Reloaded forest-bank mesh reference differs");ReinspectAppearance(item.target,item.sourceMaterial,part.material,row);row.nativeReloadVerified=true;
            }
            CheckPins(pins);HistoricalTransition(HistoricalReceipt(),pins);SamePins(HistoricalEvidence(old),evidence,"Historical evidence after reload");
            report.freshNativeRevalidation=true;report.reloadedOutputsUnchanged=true;report.historicalBackupsVerified=true;report.originalSourcesUnchanged=true;report.completed=true;
            receiptWriteAttempted=true;File.WriteAllText(ReceiptPath,JsonUtility.ToJson(report,true),new UTF8Encoding(false));AssetDatabase.ImportAsset(ReceiptPath,ImportAssetOptions.ForceSynchronousImport);ValidateForSourceBinding();
            File.WriteAllText(RevalidationFolder+"/Actual-Fir4Wood-UV-Current-Revalidation.json",JsonUtility.ToJson(report,true),new UTF8Encoding(false));Debug.Log("Fresh native four-cache UV reinspection passed; all four mesh outputs unchanged; Nature must be freshly rebuilt");
        }
        catch(Exception error)
        {
            report.completed=false;report.error=error.ToString();
            if(receiptWriteAttempted){File.WriteAllBytes(ReceiptPath,previousReceipt);AssetDatabase.ImportAsset(ReceiptPath,ImportAssetOptions.ForceSynchronousImport);Need(FileHash(ReceiptPath)==Hash(previousReceipt),"Prior UV receipt restoration failed");}
            File.WriteAllText(RevalidationFolder+"/Actual-Fir4Wood-UV-Current-Revalidation.FAILED.json",JsonUtility.ToJson(report,true),new UTF8Encoding(false));throw;
        }
        finally{foreach(var item in work)if(item.raw!=null)Object.DestroyImmediate(item.raw);}
    }
    static void ValidateRevalidation(Receipt receipt)
    {
        Need(receipt.format==2&&receipt.epoch==RevalidationEpoch&&receipt.historicalReceiptPath==HistoricalReceiptPath&&receipt.historicalReceiptSha256==HistoricalReceiptSha256&&receipt.actualNativeMeshInspection&&receipt.freshNativeRevalidation&&receipt.reloadedOutputsUnchanged&&receipt.historicalBackupsVerified&&!receipt.meshAssetWrites,"Current UV revalidation evidence missing");
        var old=HistoricalReceipt();var actual=HistoricalTransition(old,receipt.sourcePins);SamePins(receipt.historicalEvidencePins,HistoricalEvidence(old),"Current immutable UV evidence");
        Need(receipt.reviewedInputTransitions!=null&&receipt.reviewedInputTransitions.Count==actual.Count,"Current UV source-transition proof differs");
        for(int i=0;i<actual.Count;i++){var a=actual[i];var r=receipt.reviewedInputTransitions[i];Need(a.path==r.path&&a.historicalSha256==r.historicalSha256&&a.currentSha256==r.currentSha256,"Current UV source-transition proof differs");}
        for(int i=0;i<4;i++)
        {
            var row=receipt.rows[i];var h=old.rows[i];
            Need(row.currentUvNegativeControls==1&&row.nativeReloadVerified&&row.afterFileSha256==h.afterFileSha256&&row.guid==h.guid&&row.sourcePath==h.sourcePath&&row.sourceMaterial==h.sourceMaterial&&row.sourceMaterialKey==h.sourceMaterialKey&&row.sourceAppearanceHash==h.sourceAppearanceHash&&row.cacheAppearanceHash==h.cacheAppearanceHash&&row.baseTextureKey==h.baseTextureKey&&row.normalTextureKey==h.normalTextureKey&&row.geometryWithoutUv0Sha256==h.geometryWithoutUv0Sha256&&row.rawUvSha256==h.rawUvSha256&&row.expectedUvSha256==h.expectedUvSha256&&row.backupAsset==h.backupAsset&&row.backupMeta==h.backupMeta&&row.vertices==h.vertices&&row.indices==h.indices&&Same(row.effectiveUnityST,h.effectiveUnityST),"Current UV revalidation is not bound to the historical four-target identities");
        }
    }

    public static void ValidateForSourceBinding()
    {
        Need(File.Exists(ReceiptPath),"Native four-wood UV receipt required before nature binding");var receipt=JsonUtility.FromJson<Receipt>(File.ReadAllText(ReceiptPath));
        Need(receipt!=null&&(receipt.format==1||receipt.format==2||receipt.format==3)&&receipt.completed&&receipt.originalSourcesUnchanged&&receipt.producerSha256==FileHash(SourcePath)&&receipt.rows!=null&&receipt.rows.Count==4,"UV source receipt missing/incomplete/stale");CheckPins(receipt.sourcePins);
        var expected=Targets();for(int i=0;i<4;i++){var row=receipt.rows[i];Need(row.path==expected[i].Path&&row.beforeFileSha256==expected[i].baseline&&row.afterFileSha256==FileHash(row.path)&&row.guid==AssetDatabase.AssetPathToGUID(row.path)&&row.exactRawSourceIdentity&&row.geometryPreserved&&row.exactExpectedUv&&row.materialPreserved&&row.sourceIdentityNegativeControls==1,"Current UV output differs from native source receipt");}
        if(receipt.format==2)ValidateRevalidation(receipt);
        if(receipt.format==3)NeonForestCurrentUvShaderEpoch.ValidateCurrentReceipt(receipt);
    }
    public static IEnumerable<string> RequiredFiles()
    {ValidateForSourceBinding();yield return ReceiptPath;var receipt=JsonUtility.FromJson<Receipt>(File.ReadAllText(ReceiptPath));foreach(var pin in receipt.sourcePins)yield return pin.path;
        if(receipt.format==2||receipt.format==3){foreach(var pin in receipt.historicalEvidencePins)yield return pin.path;foreach(var row in receipt.rows)yield return row.path;}}
}
#endif
