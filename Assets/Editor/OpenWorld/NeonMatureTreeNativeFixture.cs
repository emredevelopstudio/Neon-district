#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Actual editor-import correspondence and source-attribute cases. This never
// certifies Windows visibility, gameplay rendering, driving or FPS.
public static class NeonMatureTreeNativeFixture
{
    [Serializable] sealed class Attributes{public int POSITION=-1,NORMAL=-1,TEXCOORD_0=-1,TEXCOORD_1=-1,TANGENT=-1,COLOR_0=-1,COLOR_1=-1;}
    [Serializable] sealed class Primitive{public Attributes attributes;public int indices,material;}
    [Serializable] sealed class ModelMesh{public Primitive[] primitives;}
    [Serializable] sealed class Accessor{public int bufferView,byteOffset,componentType,count;public string type;}
    [Serializable] sealed class BufferView{public int byteOffset,byteLength,byteStride;}
    [Serializable] sealed class Image{public int bufferView;}
    [Serializable] sealed class MaterialDeclaration{public string name,alphaMode;public float alphaCutoff=.5f;}
    [Serializable] sealed class Gltf{public ModelMesh[] meshes;public Accessor[] accessors;public BufferView[] bufferViews;public Image[] images;public MaterialDeclaration[] materials;}
    [Serializable] sealed class Case
    {
        public string sourceId,lod,glbSha256,sidecarSha256;
        public int indexedTriangles,rawAttributes,coreNativeTriangles,alphaZero,alphaOpaque,colliderTriangles;
        public bool rawGlbSidecarExact,allIndexedCoreImportCorrespondence,nativeWorldBasisIdentity,uv1Retained,bothColorsRetained,tangentSignRetained,sourcePbrCloneExact,sourceAlphaRestored,colliderSourceBounded,actualColliderRaycastPassed;
    }
    [Serializable] sealed class Result
    {
        public string utc,producer,scope,geometrySha256,sourceInputsSha256,basePoseSha256;
        public bool passed;public string error;public List<Case> cases=new List<Case>();public string reviewPath;public RuntimeAttachmentResult runtimeAttachment;
    }
    sealed class Core{public Gltf json;public byte[] bin;}
    sealed class RawPart{public int material;public byte[] indices;public Dictionary<string,(int,byte[])> attributes=new Dictionary<string,(int,byte[])>();}
    static void Need(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    static string Hash(byte[] data)=>NeonMatureTreeBank.Hash(data);
    static Core ReadCore(string path)
    {
        using(var r=new BinaryReader(File.OpenRead(path))){Need(r.ReadUInt32()==0x46546c67&&r.ReadInt32()==2,"Core GLB2 required");int total=r.ReadInt32(),length=r.ReadInt32();Need(r.ReadUInt32()==0x4e4f534a,"GLB JSON chunk required");var json=JsonUtility.FromJson<Gltf>(Encoding.UTF8.GetString(r.ReadBytes(length)));int bytes=r.ReadInt32();Need(r.ReadUInt32()==0x004e4942,"Core GLB binary chunk required");var bin=r.ReadBytes(bytes);Need(r.BaseStream.Position==total,"GLB length mismatch");return new Core{json=json,bin=bin};}
    }
    static byte[] Access(Core core,int index)
    {
        var a=core.json.accessors[index];int comp=a.type=="SCALAR"?1:a.type=="VEC2"?2:a.type=="VEC3"?3:4;Need(a.componentType==5126||a.componentType==5125,"Only explicit float/u32 core accessors accepted");var view=core.json.bufferViews[a.bufferView];Need(view.byteStride==0||view.byteStride==comp*4,"Unexpected strided candidate");var result=new byte[a.count*comp*4];Buffer.BlockCopy(core.bin,view.byteOffset+a.byteOffset,result,0,result.Length);return result;
    }
    static List<RawPart> ReadRaw(string path)
    {
        var parts=new List<RawPart>();using(var r=new BinaryReader(File.OpenRead(path))){Need(Encoding.ASCII.GetString(r.ReadBytes(4))=="NMT1"&&r.ReadInt32()==1,"Sidecar header");int count=r.ReadInt32();for(int p=0;p<count;p++){var part=new RawPart{material=r.ReadInt32()};int indices=r.ReadInt32(),attrs=r.ReadInt32();part.indices=r.ReadBytes(indices*4);for(int a=0;a<attrs;a++){int n=r.ReadInt32();string name=Encoding.UTF8.GetString(r.ReadBytes(n));int c=r.ReadInt32(),bytes=r.ReadInt32();part.attributes.Add(name,(c,r.ReadBytes(bytes)));}parts.Add(part);}Need(r.BaseStream.Position==r.BaseStream.Length,"Sidecar trailing bytes");}return parts;
    }
    static int AttributeIndex(Attributes a,string semantic)
    {return (int)typeof(Attributes).GetField(semantic).GetValue(a);}
    static string TriangleKey(string a,string b,string c)
    {string x=a+b+c,y=b+c+a,z=c+a+b;return new[]{x,y,z}.OrderBy(v=>v,StringComparer.Ordinal).First();}
    static Dictionary<string,int> TriangleKeys(Mesh mesh,int sub,bool sidecar,int renderUv,bool tangent,bool color,bool uv1)
    {
        var p=mesh.vertices;var n=mesh.normals;var t=mesh.tangents;var c=mesh.colors;var uv0=new List<Vector2>();mesh.GetUVs(sidecar?2:0,uv0);var second=new List<Vector2>();mesh.GetUVs(1,second);
        Need(n.Length==p.Length&&uv0.Count==p.Length&&(!uv1||second.Count==p.Length)&&(!tangent||t.Length==p.Length)&&(!color||c.Length==p.Length),"Actual imported source channels missing");
        var vertex=new string[p.Length];for(int i=0;i<p.Length;i++)using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)){w.Write(p[i].x);w.Write(p[i].y);w.Write(p[i].z);w.Write(n[i].x);w.Write(n[i].y);w.Write(n[i].z);w.Write(uv0[i].x);w.Write(uv0[i].y);if(uv1){w.Write(second[i].x);w.Write(second[i].y);}if(tangent){w.Write(t[i].x);w.Write(t[i].y);w.Write(t[i].z);w.Write(t[i].w);}if(color){w.Write(c[i].r);w.Write(c[i].g);w.Write(c[i].b);w.Write(c[i].a);}w.Flush();vertex[i]=Hash(stream.ToArray());}
        var result=new Dictionary<string,int>(StringComparer.Ordinal);var indices=mesh.GetTriangles(sub);for(int i=0;i<indices.Length;i+=3){string key=TriangleKey(vertex[indices[i]],vertex[indices[i+1]],vertex[indices[i+2]]);result.TryGetValue(key,out int count);result[key]=count+1;}return result;
    }
    static void CompareCorePrefab(string path,NeonMapNaturalAssetBank.Part[] parts,NeonMatureTreeBake.Model model,Case record)
    {
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);Need(prefab!=null,"Native core GLB prefab not imported");
        for(int part=0;part<parts.Length;part++)
        {
            var expected=parts[part].mesh;var expectedKeys=TriangleKeys(expected,0,true,model.renderUv,expected.tangents.Length>0,expected.colors.Length>0,model.renderUv==1);var actualKeys=new Dictionary<string,int>(StringComparer.Ordinal);int found=0;
            foreach(var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                Need(filter.transform.localToWorldMatrix.Equals(Matrix4x4.identity),"Actual native imported source world basis is not the explicit identity normalized root");record.nativeWorldBasisIdentity=true;
                var renderer=filter.GetComponent<MeshRenderer>();if(renderer==null)continue;
                for(int sub=0;sub<filter.sharedMesh.subMeshCount;sub++)if(sub<renderer.sharedMaterials.Length&&renderer.sharedMaterials[sub].name==model.materialNames[part])
                {foreach(var pair in TriangleKeys(filter.sharedMesh,sub,false,model.renderUv,expected.tangents.Length>0,expected.colors.Length>0,model.renderUv==1)){actualKeys.TryGetValue(pair.Key,out int count);actualKeys[pair.Key]=count+pair.Value;}found++;}
            }
            Need(found>0&&expectedKeys.Count==actualKeys.Count&&expectedKeys.All(p=>actualKeys.TryGetValue(p.Key,out int n)&&n==p.Value),"Actual native GLB indexed position/normal/UV/tangent/color/winding correspondence differs for "+model.id+" "+model.materialNames[part]);record.coreNativeTriangles+=(int)expected.GetIndexCount(0)/3;
        }record.allIndexedCoreImportCorrespondence=true;
    }
    static void VerifyRawAndPreserved(Core core,List<RawPart> raw,NeonMapNaturalAssetBank.Part[] meshes,Case record)
    {
        Need(raw.Count==core.json.meshes[0].primitives.Length&&raw.Count==meshes.Length,"Primitive count");
        for(int p=0;p<raw.Count;p++)
        {
            var primitive=core.json.meshes[0].primitives[p];Need(Hash(raw[p].indices)==Hash(Access(core,primitive.indices)),"Indexed source topology changed");record.indexedTriangles+=raw[p].indices.Length/12;
            foreach(var attribute in raw[p].attributes)
            {
                int index=AttributeIndex(primitive.attributes,attribute.Key);Need(index>=0&&Hash(attribute.Value.Item2)==Hash(Access(core,index)),"Core GLB/source sidecar attribute differs: "+attribute.Key);record.rawAttributes++;
                var mesh=meshes[p].mesh;var f=new float[attribute.Value.Item2.Length/4];Buffer.BlockCopy(attribute.Value.Item2,0,f,0,attribute.Value.Item2.Length);int comp=attribute.Value.Item1;
                if(attribute.Key=="COLOR_1"){var uv=new List<Vector4>();mesh.GetUVs(7,uv);Need(uv.Count==f.Length/comp,"COLOR_1 storage missing");for(int i=0;i<uv.Count;i++)Need(uv[i].Equals(new Vector4(f[comp*i],f[comp*i+1],f[comp*i+2],comp==4?f[comp*i+3]:1)),"COLOR_1 indexed value changed");record.bothColorsRetained=true;}
                if(attribute.Key=="TEXCOORD_1")record.uv1Retained=true;if(attribute.Key=="TANGENT")record.tangentSignRetained=true;
            }
        }record.rawGlbSidecarExact=true;
    }
    static void Alpha(Core core,NeonMatureTreeBake.Model model,NeonMapNaturalAssetBank.Species species,Case record)
    {
        var declaration=core.json.materials[model.leafMaterial];Need(declaration.alphaMode=="MASK"&&Mathf.Abs(declaration.alphaCutoff-.5f)<1e-7f,"Restored leaf coverage must explicitly be MASK0.5");var view=core.json.bufferViews[core.json.images[model.leafImage].bufferView];var png=new byte[view.byteLength];Buffer.BlockCopy(core.bin,view.byteOffset,png,0,png.Length);
        var image=new Texture2D(2,2,TextureFormat.RGBA32,false,true);try{Need(ImageConversion.LoadImage(image,png,false),"Actual embedded leaf PNG decode failed");var pixels=image.GetPixels32();var alpha=new byte[pixels.Length];for(int y=0;y<image.height;y++)for(int x=0;x<image.width;x++){byte a=pixels[(image.height-1-y)*image.width+x].a;alpha[y*image.width+x]=a;if(a==0)record.alphaZero++;if(a==255)record.alphaOpaque++;}Need(Hash(alpha)==model.alphaSha256&&record.alphaZero>0&&record.alphaOpaque>0,"Embedded candidate alpha differs from exact original-author proof");}finally{UnityEngine.Object.DestroyImmediate(image);}
        var material=species.near[model.leafMaterial].materials[0];Need(material.HasProperty("alphaCutoff")&&Mathf.Abs(material.GetFloat("alphaCutoff")-.5f)<1e-7f&&material.GetTag("RenderType",false,"")=="TransparentCutout"&&material.GetTexture("baseColorTexture")!=null,"Actual native restored leaf PBR is not alpha-clipped/bound");record.sourceAlphaRestored=true;
    }
    public static void RunValidateCandidate()=>ValidateCandidate(true);
    public static void RunBakeValidateApprove()
    {
        bool postApproval=false;lastRuntimeAttachment=null;
        try
        {
            NeonMatureTreeBake.Bake();ValidateCandidate(false);
            postApproval=true;NeonMatureTreeBake.ApproveWithReview(Path.GetFullPath("Tools/CityCompletion20261113/Green/MatureNativeFixture/Native-Review.json"));
            var attachment=ValidateSerializedRuntimeAttachment();
            string path="Tools/CityCompletion20261113/Green/MatureNativeFixture/Cases.json";
            var result=JsonUtility.FromJson<Result>(File.ReadAllText(path));
            Need(result!=null&&result.passed&&result.cases.Count==6&&attachment.passed&&!attachment.diagnosticOnly,"Complete source cases and actual serialized runtime attachment required");
            Need(result.geometrySha256==attachment.geometrySha256&&result.sourceInputsSha256==attachment.sourceInputsSha256&&result.basePoseSha256==attachment.basePoseSha256,"Runtime attachment belongs to another actual native source bank");
            result.runtimeAttachment=attachment;File.WriteAllText(path,JsonUtility.ToJson(result,true)+"\n");
            Debug.Log("MATURE_SERIALIZED_RUNTIME_ATTACHMENT_PASS "+JsonUtility.ToJson(attachment));
            if(Application.isBatchMode)EditorApplication.Exit(0);
        }
        catch(Exception e)
        {
            string error=e.ToString();
            if(postApproval)try{DeapproveRuntimeAttachmentFailure();}catch(Exception cleanup){error+="\nDeapproval failure: "+cleanup;}
            string path="Tools/CityCompletion20261113/Green/MatureNativeFixture/Cases.json";Result result=null;
            try{if(File.Exists(path))result=JsonUtility.FromJson<Result>(File.ReadAllText(path));}catch(Exception previous){error+="\nPrevious case report read: "+previous;}
            if(result==null)result=new Result{utc=DateTime.UtcNow.ToString("o"),producer="NeonMatureTreeNativeFixture.RunValidateCandidate"};
            result.passed=false;result.error=error;result.runtimeAttachment=lastRuntimeAttachment;
            Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,JsonUtility.ToJson(result,true)+"\n");
            Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;
        }
    }

    [Serializable] public sealed class RuntimeAttachmentNegative
    {public string name,rejection;public bool passed,actualTryAttachInvoked;}
    [Serializable] public sealed class RuntimeAttachmentResult
    {
        public string producer="NeonMatureTreeNativeFixture.ValidateSerializedRuntimeAttachment";
        public string method="Actual reloaded approved Resources bank -> unchanged production TryAttach, plus three actual rejection controls";
        public bool passed,serializedReloaded,originalPoseUnchanged,sourceBankFileRestored,staticStateRestored,positiveTryAttachInvoked,nativeOnly=true;
        public bool diagnosticOnly,nativeClearanceCertified;
        public int positiveReplacementCount,positiveSpeciesCount,positiveMatureFamilyCount,expectedOverrideCount,originalSpeciesCount,matchedUniqueReplacementCount;
        public string bankAssetPath,originalBankAssetPath,inputAssetPath,bankFileShaBefore,bankFileShaAfter,originalBankFileShaBefore,originalBankFileShaAfter,inputFileSha256;
        public string geometrySha256,sourceInputsSha256,basePoseSha256,baseGeometrySha256,headerSha256,sourceFixtureSha256,error,utc,finishedUtc;
        public List<RuntimeAttachmentNegative> negativeControls=new List<RuntimeAttachmentNegative>();
    }
    sealed class AttachmentStaticField
    {
        public FieldInfo field;public object value;
        public System.Collections.DictionaryEntry[] dictionary;public object[] list;
    }
    const string AttachmentBankPath="Assets/Resources/NeonMatureTrees/Bank.asset";
    const string AttachmentOriginalPath="Assets/Resources/NeonMapNaturalAssets/Bank.asset";
    const string AttachmentInputPath="Assets/Resources/NeonMatureTrees/SourceInputs.json";
    static RuntimeAttachmentResult lastRuntimeAttachment;
    static string AttachmentFileHash(string path)=>Hash(File.ReadAllBytes(path));
    static bool AttachmentSame(object a,object b)
    {return a is UnityEngine.Object||b is UnityEngine.Object?ReferenceEquals(a,b):Equals(a,b);}
    static System.Collections.DictionaryEntry[] AttachmentDictionaryRows(System.Collections.IDictionary dictionary)
    {
        var rows=new List<System.Collections.DictionaryEntry>();var iterator=dictionary.GetEnumerator();
        try{while(iterator.MoveNext())rows.Add(iterator.Entry);}finally{(iterator as IDisposable)?.Dispose();}
        return rows.ToArray();
    }
    static List<AttachmentStaticField> CaptureAttachmentStatics()
    {
        var result=new List<AttachmentStaticField>();
        foreach(var type in new[]{typeof(NeonMatureTreeBank),typeof(NeonMatureTreeWorkTrace)})
        foreach(var field in type.GetFields(BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly).Where(f=>!f.IsLiteral).OrderBy(f=>f.Name,StringComparer.Ordinal))
        {
            var state=new AttachmentStaticField{field=field,value=field.GetValue(null)};
            if(state.value is System.Collections.IDictionary dictionary)state.dictionary=AttachmentDictionaryRows(dictionary);
            else if(state.value is System.Collections.IList list)state.list=list.Cast<object>().ToArray();
            else Need(state.value==null||state.value is string||state.value is ValueType||state.value is UnityEngine.Object,"Unhandled mutable runtime static field: "+type.FullName+"."+field.Name);
            result.Add(state);
        }
        Need(result.Any(s=>s.field.DeclaringType==typeof(NeonMatureTreeBank)&&s.field.Name=="farStarts")&&result.Any(s=>s.field.DeclaringType==typeof(NeonMatureTreeWorkTrace)&&s.field.Name=="selected"),"Actual runtime static inventory missing");
        return result;
    }
    static void RestoreAttachmentStatic(AttachmentStaticField state)
    {
        object current=state.field.GetValue(null);
        if(!ReferenceEquals(current,state.value)&&!(state.value is ValueType)&&!(state.value is string))
        {Need(!state.field.IsInitOnly,"Readonly runtime static reference changed: "+state.field.Name);state.field.SetValue(null,state.value);}
        if(state.dictionary!=null)
        {
            var dictionary=(System.Collections.IDictionary)state.value;dictionary.Clear();
            foreach(var pair in state.dictionary)dictionary.Add(pair.Key,pair.Value);
        }
        else if(state.list!=null)
        {
            var list=(System.Collections.IList)state.value;
            if(list.IsFixedSize){Need(list.Count==state.list.Length,"Fixed-size runtime static changed");for(int i=0;i<state.list.Length;i++)list[i]=state.list[i];}
            else{list.Clear();foreach(var value in state.list)list.Add(value);}
        }
        else if(!AttachmentSame(state.field.GetValue(null),state.value))
        {Need(!state.field.IsInitOnly,"Readonly scalar runtime static changed: "+state.field.Name);state.field.SetValue(null,state.value);}
    }
    static bool AttachmentStaticMatches(AttachmentStaticField state)
    {
        object current=state.field.GetValue(null);
        if(state.dictionary!=null)
        {
            if(!ReferenceEquals(current,state.value))return false;
            var rows=AttachmentDictionaryRows((System.Collections.IDictionary)current);
            return rows.Length==state.dictionary.Length&&rows.Select((v,i)=>AttachmentSame(v.Key,state.dictionary[i].Key)&&AttachmentSame(v.Value,state.dictionary[i].Value)).All(v=>v);
        }
        if(state.list!=null)
        {
            if(!ReferenceEquals(current,state.value))return false;var list=(System.Collections.IList)current;
            return list.Count==state.list.Length&&Enumerable.Range(0,list.Count).All(i=>AttachmentSame(list[i],state.list[i]));
        }
        return AttachmentSame(current,state.value);
    }
    static string AttachmentHeaderHash(NeonMatureTreeBank bank)
    {
        var values=new[]{bank.format.ToString(System.Globalization.CultureInfo.InvariantCulture),bank.approvedForRuntime?"1":"0",bank.baseGeometrySha256??"",bank.basePoseSha256??"",bank.sourceInputsSha256??"",bank.geometrySha256??"",bank.mapSha256??"",bank.terrainGeometrySha256??"",bank.profileHash??"",bank.buildingSha256??"",bank.parcelGeometrySha256??"",bank.urbanProducerPinsSha256??"",bank.poiRevision.ToString(System.Globalization.CultureInfo.InvariantCulture)};
        return Hash(Encoding.UTF8.GetBytes(string.Join("\n",values)+"\n"));
    }
    static void RequireAttachmentHeaders(NeonMatureTreeBank bank,NeonMapNaturalAssetBank original,TextAsset inputs)
    {
        Need(bank!=null&&original!=null&&inputs!=null&&bank.format==1&&bank.approvedForRuntime&&original.geometryReviewed,"Actual approved serialized mature/original Resources banks required");
        Need(bank.baseGeometrySha256==original.geometrySha256&&bank.basePoseSha256==NeonMatureTreeBank.PoseHash(original.placements),"Serialized original geometry/pose identity differs");
        Need(bank.sourceInputsSha256==Hash(inputs.bytes)&&bank.sourceInputsSha256==AttachmentFileHash(AttachmentInputPath),"Serialized actual Resources/file source-input identity differs");
        Need(bank.mapSha256==original.mapSha256&&bank.terrainGeometrySha256==original.terrainGeometrySha256&&bank.profileHash==original.profileHash&&bank.buildingSha256==original.buildingSha256&&bank.parcelGeometrySha256==original.parcelGeometrySha256&&bank.urbanProducerPinsSha256==original.urbanProducerPinsSha256&&bank.poiRevision==original.poiRevision,"Serialized runtime header recipe differs");
        Need(!string.IsNullOrEmpty(bank.geometrySha256)&&bank.geometrySha256.Length==64&&bank.species!=null&&bank.species.Length==2&&bank.species.All(s=>s!=null)&&bank.species.Select(s=>s.id).Distinct(StringComparer.Ordinal).Count()==2&&bank.overrides!=null&&bank.overrides.Length>0&&bank.overrides.All(o=>o!=null),"Two nonempty serialized mature families/overrides required");
    }
    static void RejectAttachmentCase(RuntimeAttachmentResult result,string name,NeonMapNaturalAssetBank original)
    {
        var control=new RuntimeAttachmentNegative{name=name};result.negativeControls.Add(control);
        control.actualTryAttachInvoked=true;
        bool accepted=NeonMatureTreeBank.TryAttach(original,out var palette,out var replacements);
        control.rejection=NeonMatureTreeBank.LastAttachRejection;
        control.passed=!accepted&&replacements!=null&&replacements.Count==0&&ReferenceEquals(palette,original.species)&&!string.IsNullOrEmpty(control.rejection);
        Need(control.passed,"Actual runtime negative control did not reject cleanly: "+name+"; "+control.rejection);
    }
    public static RuntimeAttachmentResult ValidateSerializedRuntimeAttachment()=>ValidateRuntimeAttachment(false);
    public static void RunValidateRuntimeAttachment()
    {try{ValidateSerializedRuntimeAttachment();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static void RunAttachmentPolicySmoke()
    {try{ValidateRuntimeAttachment(true);if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    static RuntimeAttachmentResult ValidateRuntimeAttachment(bool diagnosticOnly)
    {
        var result=new RuntimeAttachmentResult{utc=DateTime.UtcNow.ToString("o"),diagnosticOnly=diagnosticOnly,bankAssetPath=AttachmentBankPath,originalBankAssetPath=AttachmentOriginalPath,inputAssetPath=AttachmentInputPath};
        if(diagnosticOnly){result.producer="NeonMatureTreeNativeFixture.RunAttachmentPolicySmoke";result.method="Diagnostic runtime guard logic only: serialized old bank, required radii in memory, actual TryAttach positive/negative calls, exact restoration; no current-source/clearance/native approval";}
        lastRuntimeAttachment=result;
        var states=new List<AttachmentStaticField>();Exception failure=null;
        NeonMatureTreeBank bank=null;NeonMapNaturalAssetBank original=null;NeonMapNaturalAssetBank stale=null;float[] radii=null;string poseBefore=null;
        string output="Tools/CityCompletion20261113/Green/MatureNativeFixture/"+(diagnosticOnly?"Runtime-Attachment-Policy-Smoke.json":"Runtime-Attachment-Cases.json");
        try
        {
            Need(Application.isBatchMode&&!Application.isPlaying,"Fresh nonplaying owned batch required for serialized runtime attachment fixture");
            result.bankFileShaBefore=AttachmentFileHash(AttachmentBankPath);result.originalBankFileShaBefore=AttachmentFileHash(AttachmentOriginalPath);result.inputFileSha256=AttachmentFileHash(AttachmentInputPath);
            result.sourceFixtureSha256=AttachmentFileHash("Assets/Editor/OpenWorld/NeonMatureTreeNativeFixture.cs");
            states=CaptureAttachmentStatics();
            var selected=typeof(NeonMatureTreeWorkTrace).GetField("selected",BindingFlags.Static|BindingFlags.NonPublic);
            Need(selected!=null&&ReferenceEquals(selected.GetValue(null),null),"Cannot unload bank with a preexisting selected trace reference; require a fresh batch");
            var oldBank=Resources.Load<NeonMatureTreeBank>(NeonMatureTreeBank.Resource);var oldOriginal=Resources.Load<NeonMapNaturalAssetBank>(NeonMapNaturalAssetBank.Resource);var oldInputs=Resources.Load<TextAsset>("NeonMatureTrees/SourceInputs");
            Need(oldBank!=null&&oldOriginal!=null&&oldInputs!=null,"Actual Resources banks/input missing before reload");
            Need(AssetDatabase.GetAssetPath(oldBank)==AttachmentBankPath&&AssetDatabase.GetAssetPath(oldOriginal)==AttachmentOriginalPath&&AssetDatabase.GetAssetPath(oldInputs)==AttachmentInputPath,"Unexpected actual Resources bank/input paths");
            poseBefore=NeonMatureTreeBank.PoseHash(oldOriginal.placements);
            Resources.UnloadAsset(oldBank);Resources.UnloadAsset(oldOriginal);Resources.UnloadAsset(oldInputs);
            foreach(string path in new[]{AttachmentOriginalPath,AttachmentBankPath,AttachmentInputPath})AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            bank=Resources.Load<NeonMatureTreeBank>(NeonMatureTreeBank.Resource);original=Resources.Load<NeonMapNaturalAssetBank>(NeonMapNaturalAssetBank.Resource);var inputs=Resources.Load<TextAsset>("NeonMatureTrees/SourceInputs");
            result.serializedReloaded=bank!=null&&original!=null&&inputs!=null&&!ReferenceEquals(oldBank,bank)&&!ReferenceEquals(oldOriginal,original)&&!ReferenceEquals(oldInputs,inputs);
            Need(result.serializedReloaded,"Actual banks/input were not unloaded and reloaded");
            RequireAttachmentHeaders(bank,original,inputs);
            if(!diagnosticOnly)Need(NeonMatureTreeBake.CurrentInputsSha256()==bank.sourceInputsSha256,"Current actual producer/source input closure differs");
            result.geometrySha256=bank.geometrySha256;result.sourceInputsSha256=bank.sourceInputsSha256;result.basePoseSha256=bank.basePoseSha256;result.baseGeometrySha256=bank.baseGeometrySha256;result.headerSha256=AttachmentHeaderHash(bank);
            result.expectedOverrideCount=bank.overrides.Length;result.originalSpeciesCount=original.species.Length;
            radii=bank.overrides.Select(o=>o.clearanceRadius).ToArray();var placements=original.placements.ToDictionary(p=>p.id,StringComparer.Ordinal);
            if(diagnosticOnly)foreach(var item in bank.overrides){Need(placements.TryGetValue(item.placementId,out var placement)&&item.species>=0&&item.species<bank.species.Length,"Diagnostic override source missing");item.clearanceRadius=NeonMatureTreeBank.RequiredClearanceRadius(bank.species[item.species].actualVertexRadius,placement.scale);}
            result.positiveTryAttachInvoked=true;
            bool attached=NeonMatureTreeBank.TryAttach(original,out var palette,out var replacements);
            Need(attached,"Actual approved serialized runtime bank rejected: "+NeonMatureTreeBank.LastAttachRejection);
            Need(palette!=null&&palette.Length==original.species.Length+2&&replacements!=null&&replacements.Count==bank.overrides.Length,"Actual runtime palette/replacement count differs");
            Need(Enumerable.Range(0,original.species.Length).All(i=>ReferenceEquals(palette[i],original.species[i]))&&Enumerable.Range(0,2).All(i=>ReferenceEquals(palette[original.species.Length+i],bank.species[i])),"Actual runtime palette contains wrong source references");
            var familyCounts=new int[2];
            foreach(var item in bank.overrides){Need(replacements.TryGetValue(item.placementId,out int index)&&index==original.species.Length+item.species,"Runtime replacement differs from serialized original-root/source assignment");familyCounts[item.species]++;}
            result.positiveReplacementCount=replacements.Count;result.positiveSpeciesCount=palette.Length;result.positiveMatureFamilyCount=familyCounts.Count(n=>n>0);result.matchedUniqueReplacementCount=bank.overrides.Select(o=>o.placementId).Distinct(StringComparer.Ordinal).Count();
            Need(result.positiveSpeciesCount==result.originalSpeciesCount+2&&result.positiveMatureFamilyCount==2&&result.matchedUniqueReplacementCount==bank.overrides.Length,"Full actual palette, both mature families and unique original roots required");
            var trace=NeonMatureTreeWorkTrace.Capture();
            Need(trace.selectedMatureBank&&trace.bankGeometrySha256==bank.geometrySha256&&trace.sourceInputsSha256==bank.sourceInputsSha256&&trace.basePoseSha256==bank.basePoseSha256&&trace.families.Length==2&&trace.submissions.Length==0&&trace.colliders.Length==0,"Actual TryAttach Bind state missing or falsely contains draw/collider evidence");
            for(int i=0;i<2;i++)Need(trace.families.Any(f=>f.sourceId==bank.species[i].id&&f.assigned==familyCounts[i]),"Actual Bind family assignment differs");
            stale=UnityEngine.Object.Instantiate(original);stale.poiRevision=unchecked(original.poiRevision+1);
            RejectAttachmentCase(result,"stale-poi",stale);
            UnityEngine.Object.DestroyImmediate(stale);stale=null;
            var first=bank.overrides[0];var source=placements[first.placementId];float required=NeonMatureTreeBank.RequiredClearanceRadius(bank.species[first.species].actualVertexRadius,source.scale);
            Need(required>0&&!float.IsNaN(required)&&!float.IsInfinity(required),"Finite positive shared required radius missing");
            float savedRadius=first.clearanceRadius;
            try{first.clearanceRadius=BitConverter.ToSingle(BitConverter.GetBytes(BitConverter.ToInt32(BitConverter.GetBytes(required),0)-1),0);Need(first.clearanceRadius<required,"Actual previous-float clearance control was not below shared requirement");RejectAttachmentCase(result,"undersized-clearance",original);}
            finally{first.clearanceRadius=savedRadius;}
            Mesh trunk=bank.species[0].trunk;
            try{bank.species[0].trunk=null;RejectAttachmentCase(result,"missing-trunk",original);}
            finally{bank.species[0].trunk=trunk;}
            Need(result.negativeControls.Count==3&&result.negativeControls.All(c=>c.passed&&c.actualTryAttachInvoked),"All three actual runtime rejection controls required");
            Need(AttachmentHeaderHash(bank)==result.headerSha256,"Runtime header changed during attachment controls");
        }
        catch(Exception error){failure=error;result.error=error.ToString();}
        finally
        {
            try{if(stale!=null)UnityEngine.Object.DestroyImmediate(stale);if(bank!=null&&radii!=null){Need(bank.overrides.Length==radii.Length,"Override array changed during diagnostic");for(int i=0;i<radii.Length;i++)bank.overrides[i].clearanceRadius=radii[i];}}
            catch(Exception error){failure=failure??error;result.error=(result.error??"")+"\nMemory restoration: "+error;}
            var restorationErrors=new List<string>();
            foreach(var state in states)try{RestoreAttachmentStatic(state);}catch(Exception error){restorationErrors.Add(state.field.Name+": "+error);}
            try{result.staticStateRestored=states.Count>0&&restorationErrors.Count==0&&states.All(AttachmentStaticMatches);Need(result.staticStateRestored,"Runtime Bank/WorkTrace static state not exactly restored: "+string.Join("; ",restorationErrors));}
            catch(Exception error){failure=failure??error;result.error=(result.error??"")+"\nStatic restoration: "+error;}
            try
            {
                result.bankFileShaAfter=AttachmentFileHash(AttachmentBankPath);result.originalBankFileShaAfter=AttachmentFileHash(AttachmentOriginalPath);
                result.sourceBankFileRestored=result.bankFileShaAfter==result.bankFileShaBefore&&result.originalBankFileShaAfter==result.originalBankFileShaBefore&&AttachmentFileHash(AttachmentInputPath)==result.inputFileSha256;
                result.originalPoseUnchanged=original!=null&&poseBefore!=null&&NeonMatureTreeBank.PoseHash(original.placements)==poseBefore;
                Need(result.sourceBankFileRestored&&result.originalPoseUnchanged,"Actual serialized bank/original/input bytes or original poses changed");
            }
            catch(Exception error){failure=failure??error;result.error=(result.error??"")+"\nFile/pose restoration: "+error;}
            result.passed=failure==null&&result.serializedReloaded&&result.positiveTryAttachInvoked&&result.positiveSpeciesCount==result.originalSpeciesCount+2&&result.positiveMatureFamilyCount==2&&result.positiveReplacementCount==result.expectedOverrideCount&&result.matchedUniqueReplacementCount==result.expectedOverrideCount&&result.negativeControls.Count==3&&result.negativeControls.All(c=>c.passed&&c.actualTryAttachInvoked)&&result.sourceBankFileRestored&&result.originalPoseUnchanged&&result.staticStateRestored;
            result.nativeClearanceCertified=result.passed&&!diagnosticOnly;result.finishedUtc=DateTime.UtcNow.ToString("o");
            Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,JsonUtility.ToJson(result,true)+"\n");
        }
        if(!result.passed)throw new InvalidOperationException("Actual serialized runtime attachment fixture failed; "+result.error,failure);
        return result;
    }
    static void DeapproveRuntimeAttachmentFailure()
    {
        var current=Resources.Load<NeonMatureTreeBank>(NeonMatureTreeBank.Resource);if(current!=null)Resources.UnloadAsset(current);
        AssetDatabase.ImportAsset(AttachmentBankPath,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
        var bank=Resources.Load<NeonMatureTreeBank>(NeonMatureTreeBank.Resource);Need(bank!=null,"Failed attachment bank could not be reloaded for deapproval");
        bank.approvedForRuntime=false;EditorUtility.SetDirty(bank);AssetDatabase.SaveAssets();
    }

    static void ValidateCandidate(bool exit)
    {
        string folder="Tools/CityCompletion20261113/Green/MatureNativeFixture";Directory.CreateDirectory(folder);var result=new Result{utc=DateTime.UtcNow.ToString("o"),producer="NeonMatureTreeNativeFixture.RunValidateCandidate",scope="Actual native core-GLB versus retained-array mesh/PBR/alpha/collider/unchanged-park cases plus exact reviewed CPU source views. Native framebuffer/Windows visibility and FPS remain separate."};
        try
        {
            var bank=Resources.Load<NeonMatureTreeBank>(NeonMatureTreeBank.Resource);var original=Resources.Load<NeonMapNaturalAssetBank>(NeonMapNaturalAssetBank.Resource);Need(bank!=null&&original!=null&&!bank.approvedForRuntime,"Fresh separate unapproved candidate required");Need(bank.baseGeometrySha256==original.geometrySha256&&bank.basePoseSha256==NeonMatureTreeBank.PoseHash(original.placements),"Final Nature geometry/poses changed");
            Need(NeonMatureTreeBake.CurrentInputsSha256()==bank.sourceInputsSha256,"Current source/producer input closure changed");
            Need(NeonMatureTreeBake.GeometryHash(bank)==bank.geometrySha256,"Actual native bank geometry/PBR/proof digest differs");var models=JsonUtility.FromJson<NeonMatureTreeBake.Models>(File.ReadAllText(NeonMatureTreeBake.Source+"/ModelSources.json"));Need(models.models.Length==bank.species.Length,"Source family count");var screenshots=new List<string>();var screenshotHashes=new List<string>();
            for(int i=0;i<models.models.Length;i++)
            {
                var row=models.models[i];var species=bank.species[i];Need(species.id==row.id&&bank.overrides.Any(o=>o.species==i),"Every enabled family needs actual assigned unchanged park roots");string source=NeonMatureTreeBake.Source+"/"+row.path;
                foreach(var lod in new[]{"Near","Middle"})
                {
                    var mesh=lod=="Near"?species.near:species.middle;var record=new Case{sourceId=row.id,lod=lod,glbSha256=Hash(File.ReadAllBytes(source+"/"+lod+".glb")),sidecarSha256=Hash(File.ReadAllBytes(source+"/"+lod+".nmt.bytes"))};var core=ReadCore(source+"/"+lod+".glb");VerifyRawAndPreserved(core,ReadRaw(source+"/"+lod+".nmt.bytes"),mesh,record);CompareCorePrefab(source+"/"+lod+".glb",mesh,row,record);Alpha(core,row,species,record);
                    var imported=AssetDatabase.LoadAllAssetsAtPath(source+"/Near.glb").OfType<Material>().ToArray();for(int m=0;m<row.materialNames.Length;m++){var material=imported.Single(p=>p.name==row.materialNames[m]);var expected=new Material(material){name=material.name};try{expected.CopyPropertiesFromMaterial(material);expected.shaderKeywords=material.shaderKeywords;expected.renderQueue=material.renderQueue;expected.doubleSidedGI=material.doubleSidedGI;expected.globalIlluminationFlags=material.globalIlluminationFlags;expected.enableInstancing=true;Need(NeonMapNaturalAssetValidation.MaterialAppearanceHash(expected)==NeonMapNaturalAssetValidation.MaterialAppearanceHash(mesh[m].materials[0]),"Actual source PBR clone changed");}finally{UnityEngine.Object.DestroyImmediate(expected);}}
                    record.sourcePbrCloneExact=true;record.colliderTriangles=(int)species.trunk.GetIndexCount(0)/3;Need(record.colliderTriangles==row.colliderTriangles&&species.trunk.bounds.size.y<=2.801f&&species.trunk.vertices.Max(v=>new Vector2(v.x,v.z).magnitude)<.5f,"Stable actual narrow lower-stem collider exceeds source-reviewed envelope");record.colliderSourceBounded=true;
                    var collisionCore=ReadCore(source+"/StemCollider.glb");var collisionRaw=ReadRaw(source+"/StemCollider.nmt.bytes");Need(collisionRaw.Count==1&&Hash(collisionRaw[0].indices)==Hash(Access(collisionCore,collisionCore.json.meshes[0].primitives[0].indices))&&Hash(collisionRaw[0].attributes["POSITION"].Item2)==Hash(Access(collisionCore,collisionCore.json.meshes[0].primitives[0].attributes.POSITION)),"Actual stem GLB/source-array correspondence differs");
                    var physicsObject=new GameObject("TEMP actual mature source collider case");try{physicsObject.transform.position=new Vector3(20000,100,20000);var collider=physicsObject.AddComponent<MeshCollider>();collider.sharedMesh=species.trunk;Physics.SyncTransforms();var origin=physicsObject.transform.position+new Vector3(0,.5f,2);Need(collider.sharedMesh==species.trunk&&collider.Raycast(new Ray(origin,Vector3.back),out var hit,4)&&hit.triangleIndex>=0,"Actual mature source stem physics positive ray failed");Need(!collider.Raycast(new Ray(origin+Vector3.right*2,Vector3.back),out _,4),"Narrow stem negative ray hit a horizontal branch barrier");record.actualColliderRaycastPassed=true;}finally{UnityEngine.Object.DestroyImmediate(physicsObject);}
                    result.cases.Add(record);
                    if(lod=="Middle"){var farRecord=new Case{sourceId=row.id,lod="Far",glbSha256=Hash(File.ReadAllBytes(source+"/Far.glb")),sidecarSha256=Hash(File.ReadAllBytes(source+"/Far.nmt.bytes"))};VerifyRawAndPreserved(ReadCore(source+"/Far.glb"),ReadRaw(source+"/Far.nmt.bytes"),species.far,farRecord);if(row.farMode=="AUTHORED_LOD3")CompareCorePrefab(source+"/Far.glb",species.far,row,farRecord);result.cases.Add(farRecord);}
                    var views=row.cpuViews.Where(v=>v.lod==lod).OrderBy(v=>v.view).ToArray();Need(views.Length==4&&views.Select(v=>v.view).Distinct().Count()==4,"Four actual matched source CPU views required for each near/middle");foreach(var view in views){Need(view.sourceGlbSha256==record.glbSha256&&Hash(File.ReadAllBytes(view.path))==view.sha256,"Reviewed actual CPU source view pin differs");screenshots.Add(view.path);screenshotHashes.Add(view.sha256);}
                }
            }
            var gpuViews=NeonMatureTreeFarNativeFixture.Validate(bank,models.models);foreach(var file in gpuViews){screenshots.Add(file);screenshotHashes.Add(Hash(File.ReadAllBytes(file)));}
            result.geometrySha256=bank.geometrySha256;result.sourceInputsSha256=bank.sourceInputsSha256;result.basePoseSha256=bank.basePoseSha256;result.passed=true;result.reviewPath=Path.GetFullPath(folder+"/Native-Review.json");
            var review=new NeonMatureTreeBake.Review{nativeFixturePassed=true,farGpuProjectionPassed=true,sourceViewsReviewed=true,sourceAlphaCoveragePassed=true,geometrySha256=bank.geometrySha256,sourceInputsSha256=bank.sourceInputsSha256,basePoseSha256=bank.basePoseSha256,screenshotPaths=screenshots.ToArray(),screenshotSha256=screenshotHashes.ToArray(),fixtureProducer=result.producer};File.WriteAllText(result.reviewPath,JsonUtility.ToJson(review,true)+"\n");
            File.WriteAllText(folder+"/Cases.json",JsonUtility.ToJson(result,true)+"\n");Debug.Log("MATURE_NATIVE_CASES_PASS "+JsonUtility.ToJson(result));if(exit&&Application.isBatchMode)EditorApplication.Exit(0);
        }
        catch(Exception e){result.error=e.ToString();File.WriteAllText(folder+"/Cases.json",JsonUtility.ToJson(result,true)+"\n");Debug.LogException(e);if(exit&&Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
}
#endif


