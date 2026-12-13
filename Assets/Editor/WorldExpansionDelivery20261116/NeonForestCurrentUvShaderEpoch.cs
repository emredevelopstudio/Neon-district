#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

// A new measured shader/UV epoch; never relabels the immutable format1 repair.
public static class NeonForestCurrentUvShaderEpoch
{
    public const string Self="Assets/Editor/WorldExpansionDelivery20261116/NeonForestCurrentUvShaderEpoch.cs";
    const string Root="Tools/WorldPipelineReview20261116/ForestUvShaderEpoch";
    const string Baseline=Root+"/Inputs/Baseline-Receipt.json",Producer=Root+"/Inputs/Baseline-Producer.cs.txt";
    const string BaselineSha="a9cbf7a6dfae0c8638eb20ad01943b6ce55a39860cca197176e08831281a1aeb";
    const string ProducerSha="ecfe2cee85aba589dab81a618ff93da9b97dd6f1b547695a2043d0cc97e19978";
    const string Shader="Assets/Resources/NeonLandscape/GrassWind.shader",OldShader="WorldRecovery20261116/GroundGrass/Backup/GrassWind.shader";
    const string OldShaderSha="0c8a0bc869475e5ea6d31ed01e0359bb549443dd37389dc23b72856a55708822",NewShaderSha="fc66ca1eabfdbf514c2f0d70ef03dacca44789d65f86e70940112387e992bac5";
    const string GpuSource="Assets/Editor/ForestShader20261116/NeonForestShaderCompatibilityValidation.cs",Epoch="reference-20261116-fir4-shader-default-v1";
    const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Static;
    [Serializable] public sealed class Proof
    {
        public string utc,error,gpuReport,gpuReportSha256;
        public bool completed,passed,actualNativeInspection,sourceInputsUnchanged,meshAssetWrites=false;
        public bool reusedActualGpuProof;
        public bool worldAccepted=false,windowsTested=false,fpsMeasured=false;
        public int rows,rawUvNegativeControls,currentUvNegativeControls,nonUvNegativeControls;
        public string scope="Actual current84-input closed transition, four original-source normalized meshes, all nonUV/indices/bounds and exact effectiveUV/ST/texture/GUID identities. Native old/current shader default branch comparison is separately pinned. No mesh/material/texture writes; no Nature/world/Windows/FPS acceptance.";
        public List<NeonForestSourceUvRepair.Pin> pins=new List<NeonForestSourceUvRepair.Pin>();
    }
    [Serializable] public sealed class MaterialIdentity
    {
        public string phase,cachePath,sourcePath,expectedName,actualName,actualPath,expectedKey,actualKey,expectedAppearance,actualAppearance,expectedBase,actualBase,expectedNormal,actualNormal,shaderName,shaderKey,materialHash,serialized;
        public bool sourceKeyExact,sourceAppearanceExact,baseKeyExact,normalKeyExact,cacheBaseReferenceExact,cacheNormalReferenceExact;
        public int passCount,renderQueue;public string[] keywords;public List<string> passes=new List<string>(),tags=new List<string>(),properties=new List<string>();
    }
    [Serializable] public sealed class MaterialDiagnostics
    {
        public string activeColorSpace=QualitySettings.activeColorSpace.ToString(),playerColorSpace=PlayerSettings.colorSpace.ToString(),activeRenderPipeline=UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline==null?"NULL":UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.name;
        public List<MaterialIdentity> rows=new List<MaterialIdentity>();
    }
    static MaterialIdentity InspectMaterial(string phase,NeonForestSourceUvRepair.Row row,Material material,Material cache)
    {
        var d=new MaterialIdentity{phase=phase,cachePath=row.path,sourcePath=row.sourcePath,expectedName=row.sourceMaterial,actualName=material.name,actualPath=AssetDatabase.GetAssetPath(material),expectedKey=row.sourceMaterialKey,actualKey=Key(material),expectedAppearance=row.sourceAppearanceHash,actualAppearance=NeonMapNaturalAssetValidation.MaterialAppearanceHash(material),expectedBase=row.baseTextureKey,actualBase=Key(material.GetTexture("baseColorTexture")),expectedNormal=row.normalTextureKey,actualNormal=Key(material.GetTexture("normalTexture")),shaderName=material.shader.name,shaderKey=Key(material.shader),materialHash=NeonMapUrbanGeometryCacheBake.MaterialHash(material),passCount=material.passCount,renderQueue=material.renderQueue,keywords=material.shaderKeywords,serialized=EditorJsonUtility.ToJson(material,true)};
        d.sourceKeyExact=d.expectedKey==d.actualKey;d.sourceAppearanceExact=d.expectedAppearance==d.actualAppearance;d.baseKeyExact=d.expectedBase==d.actualBase;d.normalKeyExact=d.expectedNormal==d.actualNormal;d.cacheBaseReferenceExact=cache.GetTexture("_BaseMap")==material.GetTexture("baseColorTexture");d.cacheNormalReferenceExact=cache.GetTexture("_BumpMap")==material.GetTexture("normalTexture");
        for(int p=0;p<material.passCount;p++){string n=material.GetPassName(p);d.passes.Add(n+"="+material.GetShaderPassEnabled(n));}
        foreach(string n in new[]{"RenderPipeline","RenderType","DisableBatching","Queue","IgnoreProjector"})d.tags.Add(n+"="+material.GetTag(n,false,"")+"/"+material.GetTag(n,true,""));
        string F(float f)=>BitConverter.SingleToInt32Bits(f).ToString("x8");
        for(int p=0;p<material.shader.GetPropertyCount();p++)
        {
            string n=material.shader.GetPropertyName(p);var t=material.shader.GetPropertyType(p);string value;
            if(t==UnityEngine.Rendering.ShaderPropertyType.Texture){var tex=material.GetTexture(n);var s=material.GetTextureScale(n);var o=material.GetTextureOffset(n);value=(tex==null?"NULL":Key(tex))+"/"+F(s.x)+"/"+F(s.y)+"/"+F(o.x)+"/"+F(o.y);}
            else if(t==UnityEngine.Rendering.ShaderPropertyType.Vector||t==UnityEngine.Rendering.ShaderPropertyType.Color){var v=material.GetVector(n);value=F(v.x)+"/"+F(v.y)+"/"+F(v.z)+"/"+F(v.w);}
            else if(t==UnityEngine.Rendering.ShaderPropertyType.Int)value=material.GetInteger(n).ToString();else value=F(material.GetFloat(n));
            d.properties.Add(n+"/"+t+"="+value);
        }
        return d;
    }
    static void Need(bool b,string m){if(!b)throw new InvalidOperationException(m);}
    static string Hash(string p){using(var s=File.OpenRead(p))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(s)).Replace("-","").ToLowerInvariant();}
    static MethodInfo Method(string n)=>typeof(NeonForestSourceUvRepair).GetMethod(n,Hidden)??throw new MissingMethodException(n);
    static T Call<T>(string n,params object[] a)=>(T)Method(n).Invoke(null,a);
    static string Geometry(Mesh m)=>Call<string>("GeometryHash",m);
    static string Uv(Vector2[] p)=>Call<string>("UvHash",new object[]{p});
    static string Key(Object o)=>Call<string>("Key",o);
    static bool Same(Vector4 a,Vector4 b)=>Enumerable.Range(0,4).All(i=>BitConverter.SingleToInt32Bits(a[i])==BitConverter.SingleToInt32Bits(b[i]));
    static string Property(object t,string n)=>(string)t.GetType().GetProperty(n).GetValue(t);
    static int Field(object t,string n)=>(int)t.GetType().GetField(n).GetValue(t);
    static NeonForestSourceUvRepair.Receipt Old()
    {
        Need(Hash(Baseline)==BaselineSha&&Hash(Producer)==ProducerSha&&Hash(OldShader)==OldShaderSha,"Immutable actual Nov16 baseline differs");
        var r=JsonUtility.FromJson<NeonForestSourceUvRepair.Receipt>(File.ReadAllText(Baseline));
        Need(r.format==1&&r.completed&&r.actualNativeMeshInspection&&r.originalSourcesUnchanged&&r.producerSha256==ProducerSha&&r.rows.Count==4&&r.sourcePins.Count==84,"Actual baseline is not the complete current repair");return r;
    }
    static List<NeonForestSourceUvRepair.Transition> Transitions(NeonForestSourceUvRepair.Receipt old,List<NeonForestSourceUvRepair.Pin> now)
    {
        Need(now.Count==84&&now.Count==old.sourcePins.Count,"Exact original84-source inventory required");var changes=new List<NeonForestSourceUvRepair.Transition>();
        for(int i=0;i<now.Count;i++)
        {
            var a=old.sourcePins[i];var b=now[i];Need(a.path==b.path,"Source path inventory changed");
            if(a.path==Shader)Need(a.sha256==OldShaderSha&&b.sha256==NewShaderSha,"Only the exact reviewed ground-shader transition is allowed");
            else if(a.path==NeonForestSourceUvRepair.SourcePath)Need(a.sha256==ProducerSha&&b.sha256==Hash(NeonForestSourceUvRepair.SourcePath)&&b.sha256!=a.sha256,"Only this measured Editor UV producer extension is allowed");
            else {Need(a.sha256==b.sha256&&a.bytes==b.bytes,"Unreviewed original input changed: "+a.path);continue;}
            changes.Add(new NeonForestSourceUvRepair.Transition{path=b.path,historicalSha256=a.sha256,currentSha256=b.sha256});
        }
        Need(changes.Count==2,"Only shader plus own Editor producer may transition");return changes;
    }
    static void PinsUnchanged(IEnumerable<NeonForestSourceUvRepair.Pin> pins)
    {foreach(var p in pins)Need(File.Exists(p.path)&&new FileInfo(p.path).Length==p.bytes&&Hash(p.path)==p.sha256,"Closed native UV evidence changed: "+p.path);}
    static void Add(List<NeonForestSourceUvRepair.Pin> p,string path)
    {if(!p.Any(x=>x.path==path))p.Add(new NeonForestSourceUvRepair.Pin{path=path,sha256=Hash(path),bytes=new FileInfo(path).Length});}
    static byte[] PngRgba(string path)
    {
        var image=new Texture2D(2,2,TextureFormat.RGBA32,false,false);
        try
        {
            Need(image.LoadImage(File.ReadAllBytes(path),false)&&image.width==512&&image.height==512,"Actual retained shader PNG missing/wrong size: "+path);
            var p=image.GetPixels32();var b=new byte[p.Length*4];for(int i=0;i<p.Length;i++){b[i*4]=p[i].r;b[i*4+1]=p[i].g;b[i*4+2]=p[i].b;b[i*4+3]=p[i].a;}return b;
        }
        finally{Object.DestroyImmediate(image);}
    }
    static string BytesHash(byte[] b){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    static int Different(byte[] a,byte[] b){Need(a.Length==b.Length,"Actual retained shader RGBA length differs");int n=0;for(int i=0;i<a.Length;i+=4)if(a[i]!=b[i]||a[i+1]!=b[i+1]||a[i+2]!=b[i+2]||a[i+3]!=b[i+3])n++;return n;}
    static NeonForestShaderCompatibilityValidation.Report RetainedGpuProof(string path,string sha,List<NeonForestSourceUvRepair.Pin> pins)
    {
        Need(!string.IsNullOrEmpty(sha)&&Hash(path)==sha,"Explicit actual GPU report SHA does not match");var r=JsonUtility.FromJson<NeonForestShaderCompatibilityValidation.Report>(File.ReadAllText(path));
        Need(r.completed&&r.passed&&r.sourceFilesUnchanged&&r.shaderPropertySetsExact&&r.temporaryShaderOnly&&!r.originalAssetWrites&&r.oldShaderSha256==OldShaderSha&&r.currentShaderSha256==NewShaderSha&&r.rows.Count==4,"Retained actual GPU comparison did not pass the reviewed source transition");
        foreach(var p in r.pins){Need(File.Exists(p.path)&&Hash(p.path)==p.sha256,"Actual retained GPU source changed: "+p.path);Add(pins,p.path);}Add(pins,path);
        Need(r.pins.Any(p=>p.path==GpuSource)&&r.pins.Any(p=>p.path==Shader)&&r.pins.Any(p=>p.path==OldShader),"Retained shader native source closure incomplete");
        foreach(var row in r.rows)
        {
            Need(row.passed&&row.defaultsMeasured&&row.commonPropertiesExact&&row.exactPixels&&row.repeatExact&&row.positiveControl&&row.groundedSward==0&&row.groundAlbedoScale==1&&row.groundCanopy==0,"Retained actual material/default/positive controls incomplete");
            foreach(string p in new[]{row.oldPng,row.currentPng,row.repeatPng,row.activatedPng,row.positivePng})Add(pins,p);
            var old=PngRgba(row.oldPng);var current=PngRgba(row.currentPng);var repeat=PngRgba(row.repeatPng);var activated=PngRgba(row.activatedPng);var positive=PngRgba(row.positivePng);
            Need(BytesHash(old)==row.oldRgbaSha256&&BytesHash(current)==row.currentRgbaSha256&&BytesHash(repeat)==row.repeatRgbaSha256,"Actual retained PNG RGBA differs from native report");
            Need(Different(current,old)==0&&Different(current,repeat)==0&&Different(current,positive)==row.positiveTintDifferentPixels&&row.positiveTintDifferentPixels>100&&Different(current,activated)==row.activatedGroundFlagsDifferentPixels,"Actual retained shader pixels/positive-control counts differ");
            int foreground=0;for(int i=0;i<current.Length;i+=4)if(current[i]!=current[0]||current[i+1]!=current[1]||current[i+2]!=current[2]||current[i+3]!=current[3])foreground++;
            Need(foreground==row.foregroundPixels&&foreground>100,"Retained actual source mesh was not visibly rendered");
        }
        return r;
    }
    static void RowIdentity(NeonForestSourceUvRepair.Row r,NeonForestSourceUvRepair.Row old)
    {
        Need(r.path==old.path&&r.guid==old.guid&&r.sourcePath==old.sourcePath&&r.sourceMaterial==old.sourceMaterial&&r.sourceMaterialKey==old.sourceMaterialKey&&r.sourceAppearanceHash==old.sourceAppearanceHash&&r.baseTextureKey==old.baseTextureKey&&r.normalTextureKey==old.normalTextureKey&&r.beforeFileSha256==old.beforeFileSha256&&r.afterFileSha256==old.afterFileSha256&&r.geometryWithoutUv0Sha256==old.geometryWithoutUv0Sha256&&r.rawUvSha256==old.rawUvSha256&&r.expectedUvSha256==old.expectedUvSha256&&Same(r.effectiveUnityST,old.effectiveUnityST)&&r.vertices==old.vertices&&r.indices==old.indices&&r.backupAsset==old.backupAsset&&r.backupMeta==old.backupMeta,"Original source/mesh/effectiveUV identity differs: "+r.path);
    }
    public static void ValidateCurrentReceipt(NeonForestSourceUvRepair.Receipt r)
    {
        Need(r.format==3&&r.epoch==Epoch&&r.historicalReceiptPath==Baseline&&r.historicalReceiptSha256==BaselineSha&&r.freshNativeRevalidation&&r.reloadedOutputsUnchanged&&r.historicalBackupsVerified&&!r.meshAssetWrites,"Current shader-specific UV epoch missing");
        var old=Old();var transitions=Transitions(old,Call<List<NeonForestSourceUvRepair.Pin>>("Pins"));
        Need(r.reviewedInputTransitions.Count==2,"Closed UV transitions differ");for(int i=0;i<2;i++){var a=transitions[i];var b=r.reviewedInputTransitions[i];Need(a.path==b.path&&a.historicalSha256==b.historicalSha256&&a.currentSha256==b.currentSha256,"UV transition proof differs");}
        PinsUnchanged(r.historicalEvidencePins);
        Need(r.historicalEvidencePins.Any(p=>p.path==Self)&&r.historicalEvidencePins.Any(p=>p.path==GpuSource),"Actual inspection source closure missing");
        var gpuPin=r.historicalEvidencePins.Single(p=>p.path.EndsWith("/ShaderComparison/Report.json",StringComparison.Ordinal));
        var gpu=JsonUtility.FromJson<NeonForestShaderCompatibilityValidation.Report>(File.ReadAllText(gpuPin.path));
        Need(gpu.completed&&gpu.passed&&gpu.sourceFilesUnchanged&&gpu.shaderPropertySetsExact&&!gpu.originalAssetWrites&&gpu.oldShaderSha256==OldShaderSha&&gpu.currentShaderSha256==NewShaderSha&&gpu.rows.Count==4,"Actual native default-branch shader proof missing");
        for(int i=0;i<4;i++)
        {
            var row=r.rows[i];RowIdentity(row,old.rows[i]);var g=gpu.rows.Single(p=>p.mesh==row.path);
            Need(g.passed&&g.defaultsMeasured&&g.commonPropertiesExact&&g.exactPixels&&g.repeatExact&&g.positiveControl,"Actual shader common properties/defaults/pixels not certified");
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(row.path);var mat=AssetDatabase.LoadAssetAtPath<Material>(row.path.Replace(".asset",".mat"));
            Need(Geometry(mesh)==row.geometryWithoutUv0Sha256&&Uv(mesh.uv)==row.expectedUvSha256&&NeonMapNaturalAssetValidation.MaterialAppearanceHash(mat)==row.cacheAppearanceHash&&row.currentUvNegativeControls==1&&row.nativeReloadVerified,"Current repaired cache/appearance differs");
        }
    }
    public static void Run()
    {try{Reinspect();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static void Reinspect()
    {
        Need(!Application.isPlaying,"Offline actual native UV inspection only");var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"-neon-forest-uv-epoch-output");
        string output=index>=0?args[index+1]:Root+"/Native01";Need(!File.Exists(output+"/Proof.json"),"Retain prior native epoch evidence");Directory.CreateDirectory(output);
        var proof=new Proof{utc=DateTime.UtcNow.ToString("o")};var diagnostics=new MaterialDiagnostics();var rawMeshes=new List<Mesh>();byte[] previous=File.ReadAllBytes(NeonForestSourceUvRepair.ReceiptPath);bool wrote=false;
        try
        {
            Need(Hash(NeonForestSourceUvRepair.ReceiptPath)==BaselineSha,"Exact actually failed current format1 receipt required");
            var old=Old();var pins=Call<List<NeonForestSourceUvRepair.Pin>>("Pins");var transitions=Transitions(old,pins);proof.pins.AddRange(pins);
            foreach(var row in old.rows)
            {
                Add(proof.pins,row.path);Add(proof.pins,row.backupAsset);Add(proof.pins,row.backupMeta);
                var meta=old.sourcePins.Single(p=>p.path==row.path+".meta");
                Need(Hash(row.path)==row.afterFileSha256&&Hash(row.backupAsset)==row.beforeFileSha256&&Hash(row.backupMeta)==meta.sha256,"Actual repaired output/original immutable backup bytes changed");
            }
            foreach(string p in new[]{Self,Self+".meta",Baseline,Producer,OldShader,GpuSource,GpuSource+".meta"})Add(proof.pins,p);
            foreach(var h in old.rows)
            {
                var specimen=Call<Transform>("Specimen",h.sourcePath);var materials=specimen.GetComponentsInChildren<Renderer>(true).SelectMany(p=>p.sharedMaterials).Where(p=>p!=null&&p.name==h.sourceMaterial).Distinct().ToArray();Need(materials.Length==1,"Exact source material diagnostic lookup differs");
                diagnostics.rows.Add(InspectMaterial("before-native-GPU",h,materials[0],AssetDatabase.LoadAssetAtPath<Material>(h.path.Replace(".asset",".mat"))));
            }
            File.WriteAllText(output+"/Source-Material-Identities.json",JsonUtility.ToJson(diagnostics,true),new UTF8Encoding(false));
            int retained=Array.IndexOf(args,"-neon-forest-shader-proof"),retainedSha=Array.IndexOf(args,"-neon-forest-shader-proof-sha256");
            NeonForestShaderCompatibilityValidation.Report gpu;
            if(retained>=0)
            {
                Need(retained+1<args.Length&&retainedSha>=0&&retainedSha+1<args.Length,"Retained actual GPU proof requires explicit path and SHA256");proof.gpuReport=args[retained+1].Replace('\\','/');
                gpu=RetainedGpuProof(proof.gpuReport,args[retainedSha+1],proof.pins);proof.reusedActualGpuProof=true;
            }
            else {gpu=NeonForestShaderCompatibilityValidation.Validate(output+"/ShaderComparison");proof.gpuReport=output+"/ShaderComparison/Report.json";}
            Need(gpu.passed,"Native old/current forest shader comparison failed");
            proof.gpuReportSha256=Hash(proof.gpuReport);Add(proof.pins,proof.gpuReport);foreach(var p in gpu.pins)Add(proof.pins,p.path);
            var result=new NeonForestSourceUvRepair.Receipt{format=3,utc=DateTime.UtcNow.ToString("o"),unity=Application.unityVersion,producerSha256=Hash(NeonForestSourceUvRepair.SourcePath),backupDirectory=old.backupDirectory,epoch=Epoch,historicalReceiptPath=Baseline,historicalReceiptSha256=BaselineSha,sourcePins=pins,reviewedInputTransitions=transitions,
                scope="Fresh current Nov16 receipt epoch after ONLY exact GrassWind shader and own Editor producer transitions. Four mesh bytes/GUIDs/nonUV/effectiveUV/texture identities unchanged. Actual old/current shader common properties/defaults0,1,0/RGBA independently measured. Current cache appearance hashes newly measured with added shader properties, NOT relabeled historical appearance. No mesh/material/texture/placement writes, no Nature/world/Windows/FPS approval."};
            var bank=Resources.Load<NeonForestBank>("NeonForest/Bank");Need(bank!=null&&bank.species.Length==3&&bank.species[1].name=="fir_sapling_medium","Actual fir bank identity missing");
            var targets=(Array)Method("Targets").Invoke(null,null);var filters=Call<Transform>("Specimen","Assets/Resources/NeonRidgeNature/fir_sapling_medium/fir_sapling_medium_LOD2.gltf").GetComponentsInChildren<MeshFilter>(true);
            var bounds=(Bounds)typeof(NeonForestAssets).GetMethod("BoundsOf",Hidden).Invoke(null,new object[]{filters});var root=(Vector3)typeof(NeonForestAssets).GetMethod("RootOf",Hidden).Invoke(null,new object[]{filters,bounds});
            for(int i=0;i<4;i++)
            {
                object t=targets.GetValue(i);var h=old.rows[i];string path=Property(t,"Path");int lod=Field(t,"lod"),partIndex=Field(t,"part");var cache=AssetDatabase.LoadAssetAtPath<Mesh>(path);var part=lod==0?bank.species[1].near[partIndex]:bank.species[1].middle[partIndex];Need(part.mesh==cache&&AssetDatabase.AssetPathToGUID(path)==h.guid,"Actual bank/cache/GUID pairing differs");
                var call=new object[]{t,root,bounds.size.y,null};var raw=(Mesh)Method("RawSource").Invoke(null,call);rawMeshes.Add(raw);var material=(Material)call[3];
                var st=Call<Vector4>("EffectiveST",material,"baseColorTexture");Need(Same(st,h.effectiveUnityST)&&Same(st,Call<Vector4>("EffectiveST",material,"normalTexture")),"Actual source effective ST changed");
                if(material.HasProperty("metallicRoughnessTexture")&&material.GetTexture("metallicRoughnessTexture")!=null)Need(Same(st,Call<Vector4>("EffectiveST",material,"metallicRoughnessTexture")),"Original ORM/base ST differs");
                var expected=raw.uv.Select(p=>new Vector2(p.x*st.x+st.z,p.y*st.y+st.w)).ToArray();
                Need(Geometry(raw)==h.geometryWithoutUv0Sha256&&Geometry(cache)==h.geometryWithoutUv0Sha256&&Uv(raw.uv)==h.rawUvSha256&&Uv(expected)==h.expectedUvSha256&&Uv(cache.uv)==h.expectedUvSha256&&cache.vertexCount==h.vertices&&cache.GetIndexCount(0)==(uint)h.indices,"Actual original/cache geometry or exact effective UV differs");
                var identity=InspectMaterial(proof.reusedActualGpuProof?"fresh-native-UV-with-retained-GPU-proof":"after-native-GPU",h,material,part.material);diagnostics.rows.Add(identity);File.WriteAllText(output+"/Source-Material-Identities.json",JsonUtility.ToJson(diagnostics,true),new UTF8Encoding(false));
                Need(identity.sourceKeyExact&&identity.sourceAppearanceExact&&identity.baseKeyExact&&identity.normalKeyExact&&identity.cacheBaseReferenceExact&&identity.cacheNormalReferenceExact,"Actual original source material/texture identities differ: "+JsonUtility.ToJson(identity));
                var bad=(Vector2[])raw.uv.Clone();bad[0].x=BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(bad[0].x)+1);Need(Uv(bad)!=h.rawUvSha256,"Corrupt raw UV negative control accepted");proof.rawUvNegativeControls++;
                bad=(Vector2[])cache.uv.Clone();bad[0].x=BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(bad[0].x)+1);Need(Uv(bad)!=h.expectedUvSha256,"Corrupt current UV negative control accepted");proof.currentUvNegativeControls++;
                var wrong=Object.Instantiate(raw);try{var v=wrong.vertices;v[0].x=BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(v[0].x)+1);wrong.vertices=v;Need(Geometry(wrong)!=h.geometryWithoutUv0Sha256,"Corrupt native geometry control accepted");proof.nonUvNegativeControls++;}finally{Object.DestroyImmediate(wrong);}
                var row=JsonUtility.FromJson<NeonForestSourceUvRepair.Row>(JsonUtility.ToJson(h));row.cacheAppearanceHash=NeonMapNaturalAssetValidation.MaterialAppearanceHash(part.material);row.currentUvNegativeControls=1;
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);cache=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                Need(Geometry(cache)==h.geometryWithoutUv0Sha256&&Uv(cache.uv)==h.expectedUvSha256&&Hash(path)==h.afterFileSha256&&AssetDatabase.AssetPathToGUID(path)==h.guid,"Actual mesh reload changed output");row.nativeReloadVerified=true;result.rows.Add(row);proof.rows++;
            }
            Add(proof.pins,output+"/Source-Material-Identities.json");PinsUnchanged(proof.pins);Transitions(Old(),Call<List<NeonForestSourceUvRepair.Pin>>("Pins"));
            Need(proof.rows==4&&proof.rawUvNegativeControls==4&&proof.currentUvNegativeControls==4&&proof.nonUvNegativeControls==4,"Actual four-cache native controls incomplete");
            PinsUnchanged(proof.pins);Transitions(old,Call<List<NeonForestSourceUvRepair.Pin>>("Pins"));
            result.historicalEvidencePins=proof.pins.Where(p=>!pins.Any(s=>s.path==p.path)).OrderBy(p=>p.path,StringComparer.Ordinal).ToList();
            result.completed=true;result.originalSourcesUnchanged=true;result.freshNativeRevalidation=true;result.reloadedOutputsUnchanged=true;result.historicalBackupsVerified=true;
            proof.completed=true;proof.passed=true;proof.actualNativeInspection=true;proof.sourceInputsUnchanged=true;
            File.WriteAllText(output+"/Proof.json",JsonUtility.ToJson(proof,true),new UTF8Encoding(false));Add(result.historicalEvidencePins,output+"/Proof.json");
            ValidateCurrentReceipt(result);wrote=true;File.WriteAllText(NeonForestSourceUvRepair.ReceiptPath,JsonUtility.ToJson(result,true),new UTF8Encoding(false));AssetDatabase.ImportAsset(NeonForestSourceUvRepair.ReceiptPath,ImportAssetOptions.ForceSynchronousImport);NeonForestSourceUvRepair.ValidateForSourceBinding();
        }
        catch(Exception error){proof.completed=true;proof.passed=false;proof.error=error.ToString();File.WriteAllText(output+"/Proof.FAILED.json",JsonUtility.ToJson(proof,true),new UTF8Encoding(false));if(wrote){File.WriteAllBytes(NeonForestSourceUvRepair.ReceiptPath,previous);AssetDatabase.ImportAsset(NeonForestSourceUvRepair.ReceiptPath,ImportAssetOptions.ForceSynchronousImport);}throw;}
        finally{foreach(var mesh in rawMeshes)if(mesh!=null)Object.DestroyImmediate(mesh);}
    }
}
#endif
