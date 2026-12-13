#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Exact existing LodHash byte protocol with only scope-local memoization.
// Callers must keep source assets immutable until Dispose has independently
// re-read every used disk file and unique native mesh/material. No old reader,
// source palette, acceptance threshold or hashing protocol is changed.
public static class NeonVerifiedNativeLodDigest
{
    public const string SourcePath="Assets/Editor/RuntimePerf20261116/NeonVerifiedNativeLodDigest.cs";
    static ReadScope active;
    static readonly MethodInfo relative=Reader("RelativeName"),meshReader=Reader("MeshHash"),materialReader=Reader("MaterialVisualHash"),slowReader=Reader("LodHash"),assetReader=Reader("AssetKey");
    static MethodInfo Reader(string name)
        =>typeof(NeonMapBuildingVariantsBake).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Static)??throw new MissingMethodException("Unchanged native canonical reader missing: "+name);
    static void Need(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    static string Digest(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    static string DiskHash(string path){using(var file=File.OpenRead(path))using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant();}
    static string NativeMesh(Mesh value)=>(string)meshReader.Invoke(null,new object[]{value});
    static string NativeMaterial(Material value)=>(string)materialReader.Invoke(null,new object[]{value});
    [Serializable] public sealed class Field{public string name,value;}
    [Serializable] public sealed class MaterialState
    {
        public string path,name,canonicalSha256,nativeIdentity;
        public List<Field> fields=new List<Field>();
    }
    [Serializable] public sealed class MaterialTransition
    {
        public string phase;public MaterialState before,after;public string[] changedFields;
    }
    [Serializable] public sealed class MaterialEvidence
    {
        public string utc,kind,scope="Exact native material fields read by unchanged private MaterialVisualHash. No material properties are assigned, errors cleared, old hashes rebased or immutable scope failure suppressed.";
        public bool completed,passed,assetsIntentionallyWritten=false,expectedOriginalHashesRebased=false;
        public int prefabs,materials,shaders,dependenciesLoaded;
        public List<MaterialTransition> transitions=new List<MaterialTransition>();
    }
    static string Key(UnityEngine.Object value)=>(string)assetReader.Invoke(null,new object[]{value});
    static string Number(float value)=>BitConverter.SingleToInt32Bits(value).ToString("x8",CultureInfo.InvariantCulture)+" ("+value.ToString("R",CultureInfo.InvariantCulture)+")";
    static string Vector(Vector4 value)=>Number(value.x)+","+Number(value.y)+","+Number(value.z)+","+Number(value.w);
    static MaterialState State(Material material)
    {
        Need(material!=null&&material.shader!=null,"Actual native material/shader missing for state snapshot");
        var s=new MaterialState{path=AssetDatabase.GetAssetPath(material),name=material.name,nativeIdentity=material.GetEntityId().ToString()};
        void Add(string name,string value)=>s.fields.Add(new Field{name=name,value=value});
        var shader=material.shader;Add("shader.name",shader.name);Add("shader.asset",Key(shader));Add("renderQueue",material.renderQueue.ToString(CultureInfo.InvariantCulture));
        Add("enableInstancing",material.enableInstancing.ToString());Add("doubleSidedGI",material.doubleSidedGI.ToString());Add("globalIlluminationFlags",((int)material.globalIlluminationFlags).ToString(CultureInfo.InvariantCulture));
        foreach(string tag in new[]{"RenderPipeline","RenderType","Queue"})Add("tag."+tag,material.GetTag(tag,false,""));
        var keywords=material.enabledKeywords.Select(k=>k.name).OrderBy(k=>k,StringComparer.Ordinal).ToArray();Add("keywords",string.Join("|",keywords));
        Add("passCount",material.passCount.ToString(CultureInfo.InvariantCulture));
        for(int i=0;i<material.passCount;i++){string pass=material.GetPassName(i);Add("pass."+i+".name",pass);Add("pass."+i+".enabled",material.GetShaderPassEnabled(pass).ToString());}
        Add("propertyCount",shader.GetPropertyCount().ToString(CultureInfo.InvariantCulture));
        for(int i=0;i<shader.GetPropertyCount();i++)
        {
            string name=shader.GetPropertyName(i);var type=shader.GetPropertyType(i);Add("property."+i+".name",name);Add(name+".type",((int)type).ToString(CultureInfo.InvariantCulture));
            switch(type)
            {
                case ShaderPropertyType.Color:var c=material.GetColor(name);Add(name,Vector(new Vector4(c.r,c.g,c.b,c.a)));break;
                case ShaderPropertyType.Vector:Add(name,Vector(material.GetVector(name)));break;
                case ShaderPropertyType.Float:case ShaderPropertyType.Range:Add(name,Number(material.GetFloat(name)));break;
                case ShaderPropertyType.Int:Add(name,material.GetInteger(name).ToString(CultureInfo.InvariantCulture));break;
                case ShaderPropertyType.Texture:
                    Add(name+".asset",Key(material.GetTexture(name)));var scale=material.GetTextureScale(name);var offset=material.GetTextureOffset(name);
                    Add(name+".scale",Number(scale.x)+","+Number(scale.y));Add(name+".offset",Number(offset.x)+","+Number(offset.y));break;
                default:throw new InvalidOperationException("Unhandled original PBR property: "+type);
            }
        }
        s.canonicalSha256=NativeMaterial(material);return s;
    }
    static string[] Changed(MaterialState a,MaterialState b)
    {
        var before=a.fields.ToDictionary(f=>f.name,f=>f.value,StringComparer.Ordinal);var after=b.fields.ToDictionary(f=>f.name,f=>f.value,StringComparer.Ordinal);
        return before.Keys.Concat(after.Keys).Distinct(StringComparer.Ordinal).OrderBy(k=>k,StringComparer.Ordinal).Where(k=>!before.TryGetValue(k,out string x)||!after.TryGetValue(k,out string y)||x!=y).ToArray();
    }
    static string Evidence(MaterialEvidence data,string folder=null)
    {
        folder=folder??"Tools/RuntimePerf20261116/MaterialReadDiagnostics";Directory.CreateDirectory(folder);
        string path=folder+"/"+data.kind+"-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff",CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".json";
        File.WriteAllText(path,JsonUtility.ToJson(data,true),new UTF8Encoding(false));return path;
    }
    // All source/dependency loads and shader error checks finish BEFORE the
    // immutable read. This only reads/import-loads actual sources; it never
    // normalizes or overwrites a material or relaxes original expected digests.
    public static string PrewarmSources(IEnumerable<GameObject> prefabs,string evidenceFolder=null)
    {
        Need(!Application.isPlaying&&active==null,"Prewarm must finish before an immutable native read scope");
        var evidence=new MaterialEvidence{utc=DateTime.UtcNow.ToString("o"),kind="Prewarm"};
        try
        {
            var materials=new HashSet<Material>();var dependencies=new HashSet<string>(StringComparer.Ordinal);
            foreach(var prefab in prefabs)
            {
                Need(prefab!=null,"Actual source prefab required for read prewarm");evidence.prefabs++;
                foreach(string path in AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(prefab),true))dependencies.Add(path);
                foreach(var renderer in prefab.GetComponentsInChildren<Renderer>(true))foreach(var material in renderer.sharedMaterials){Need(material!=null,"Actual source material missing");materials.Add(material);}
            }
            var initial=materials.ToDictionary(m=>m,m=>State(m));
            foreach(string path in dependencies.OrderBy(p=>p,StringComparer.Ordinal))
            {
                // Load the complete dependency set, but the measured source
                // materials remain exactly those referenced by real renderers.
                // Embedded unused FBX materials are outside that source set.
                AssetDatabase.LoadAllAssetsAtPath(path);
                evidence.dependenciesLoaded++;
            }
            var shaders=new HashSet<Shader>();foreach(var material in materials){Need(material!=null&&material.shader!=null,"Loaded source material/shader missing");shaders.Add(material.shader);}
            foreach(var shader in shaders)Need(shader.isSupported&&!ShaderUtil.ShaderHasError(shader),"Actual source shader is unsupported or contains errors: "+AssetDatabase.GetAssetPath(shader));
            evidence.shaders=shaders.Count;evidence.materials=materials.Count;
            foreach(var material in materials.OrderBy(m=>AssetDatabase.GetAssetPath(m),StringComparer.Ordinal).ThenBy(m=>m.name,StringComparer.Ordinal))
            {
                var before=State(material);bool stable=false;
                if(initial[material].canonicalSha256!=before.canonicalSha256)evidence.transitions.Add(new MaterialTransition{phase="dependency-load-and-shader-check",before=initial[material],after=before,changedFields=Changed(initial[material],before)});
                for(int attempt=0;attempt<4;attempt++)
                {
                    var after=State(material);
                    if(before.canonicalSha256==after.canonicalSha256){stable=true;break;}
                    evidence.transitions.Add(new MaterialTransition{phase="read-stabilization",before=before,after=after,changedFields=Changed(before,after)});before=after;
                }
                Need(stable,"Source material did not stabilize before immutable scope: "+AssetDatabase.GetAssetPath(material));
            }
            evidence.completed=evidence.passed=true;return Evidence(evidence,evidenceFolder);
        }
        catch{evidence.completed=true;Evidence(evidence,evidenceFolder);throw;}
    }
    public static ReadScope BeginReadScope()
    {
        Need(!Application.isPlaying&&active==null,"One explicit immutable offline native-read scope required");
        return active=new ReadScope();
    }
    public sealed class ReadScope:IDisposable
    {
        readonly Dictionary<Mesh,string> meshes=new Dictionary<Mesh,string>();
        readonly Dictionary<Material,string> materials=new Dictionary<Material,string>();
        readonly Dictionary<Material,MaterialState> materialStates=new Dictionary<Material,MaterialState>();
        readonly Dictionary<string,string> files=new Dictionary<string,string>(StringComparer.Ordinal);
        readonly Dictionary<string,bool> existence=new Dictionary<string,bool>(StringComparer.Ordinal);
        readonly Dictionary<string,string[]> dependencies=new Dictionary<string,string[]>(StringComparer.Ordinal);
        bool disposed;
        public int LodReads{get;internal set;}
        public int UniqueNativeMeshes=>meshes.Count;
        public int UniqueNativeMaterials=>materials.Count;
        public int UniqueDiskFiles=>files.Count;
        public long UniqueDiskBytes{get;private set;}
        public bool IndependentlyRechecked{get;private set;}
        internal ReadScope(){}
        internal string Mesh(Mesh mesh)
        {
            Need(!disposed&&mesh!=null,"Live immutable native mesh required");
            if(!meshes.TryGetValue(mesh,out string value)){value=NativeMesh(mesh);meshes.Add(mesh,value);}return value;
        }
        internal string Material(Material material)
        {
            Need(!disposed&&material!=null,"Live immutable native material required");
            if(!materials.TryGetValue(material,out string value)){var state=State(material);value=state.canonicalSha256;materials.Add(material,value);materialStates.Add(material,state);}return value;
        }
        bool Exists(string path)
        {
            if(!existence.TryGetValue(path,out bool value)){value=File.Exists(path);existence.Add(path,value);}return value;
        }
        string FileDigest(string path)
        {
            if(!files.TryGetValue(path,out string value))
            {Need(Exists(path),"Pinned dependency missing: "+path);value=DiskHash(path);files.Add(path,value);UniqueDiskBytes+=new FileInfo(path).Length;}return value;
        }
        internal void WriteDependencies(BinaryWriter writer,string asset)
        {
            Need(!string.IsNullOrEmpty(asset),"PBR clone is not persistent.");
            if(!dependencies.TryGetValue(asset,out var deps))
            {deps=AssetDatabase.GetDependencies(asset,true);Array.Sort(deps,StringComparer.Ordinal);dependencies.Add(asset,deps);}
            // This is exactly the unchanged private WriteAssetDependencies
            // byte order, strings, material marker and missing-asset branch.
            writer.Write(deps.Length);foreach(string path in deps)
            {
                writer.Write(path);
                if(Exists(path))
                {
                    writer.Write(path==asset?"MATERIAL_PROPERTIES_CANONICALLY_PINNED":FileDigest(path));
                    writer.Write(Exists(path+".meta")?FileDigest(path+".meta"):"");
                }
                else writer.Write("UNITY_BUILTIN_OR_PACKAGE_ASSET");
            }
        }
        public void Dispose()
        {
            if(disposed)return;
            try
            {
                Need(ReferenceEquals(active,this),"Native immutable scope ownership changed");
                // These checks never consume the memoized readers. Any native
                // mutation, added/removed dependency, file or metadata change
                // invalidates the whole scope before it can authorize a bank.
                foreach(var item in meshes)Need(item.Key!=null&&NativeMesh(item.Key)==item.Value,"Actual native mesh changed during canonical read");
                foreach(var item in materials)
                {
                    Need(item.Key!=null,"Actual native material was destroyed during canonical read");var after=State(item.Key);
                    if(after.canonicalSha256!=item.Value)
                    {
                        var before=materialStates[item.Key];var changed=Changed(before,after);var evidence=new MaterialEvidence{utc=DateTime.UtcNow.ToString("o"),kind="IMMUTABLE-MATERIAL-CHANGE",completed=true,passed=false};
                        evidence.transitions.Add(new MaterialTransition{phase="immutable-scope-end",before=before,after=after,changedFields=changed});string proof=Evidence(evidence);
                        throw new InvalidOperationException("Actual native material changed during canonical read: "+after.path+" / "+after.name+"; before="+item.Value+" after="+after.canonicalSha256+"; fields="+string.Join(",",changed)+"; evidence="+proof);
                    }
                }
                foreach(var item in dependencies)
                {var current=AssetDatabase.GetDependencies(item.Key,true);Array.Sort(current,StringComparer.Ordinal);Need(current.SequenceEqual(item.Value),"Native dependency set changed: "+item.Key);}
                foreach(var item in existence)Need(File.Exists(item.Key)==item.Value,"Dependency existence changed: "+item.Key);
                foreach(var item in files)Need(DiskHash(item.Key)==item.Value,"Actual dependency bytes changed during canonical read: "+item.Key);
                IndependentlyRechecked=true;
            }
            finally{disposed=true;if(ReferenceEquals(active,this))active=null;}
        }
    }
    public static string LodHash(Transform root,IReadOnlyList<Renderer> renderers)
    {
        Need(active!=null&&root!=null&&renderers!=null,"Explicit scoped canonical native read required");
        using(var data=new MemoryStream())using(var writer=new BinaryWriter(data))
        {
            writer.Write(renderers.Count);foreach(var renderer in renderers)
            {
                Need(renderer!=null,"LOD renderer missing");
                writer.Write((string)relative.Invoke(null,new object[]{root,renderer.transform}));
                var matrix=root.worldToLocalMatrix*renderer.transform.localToWorldMatrix;for(int i=0;i<16;i++)writer.Write(matrix[i]);
                var filter=renderer.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)throw new InvalidOperationException("LOD mesh missing.");
                writer.Write(active.Mesh(filter.sharedMesh));writer.Write(renderer.enabled);writer.Write((int)renderer.shadowCastingMode);writer.Write(renderer.receiveShadows);writer.Write((int)renderer.lightProbeUsage);writer.Write((int)renderer.reflectionProbeUsage);
                var mats=renderer.sharedMaterials;writer.Write(mats.Length);foreach(var material in mats){writer.Write(active.Material(material));active.WriteDependencies(writer,AssetDatabase.GetAssetPath(material));}
            }
            writer.Flush();active.LodReads++;return Digest(data.ToArray());
        }
    }
    public static string UnchangedSlowLodHashForReview(Transform root,IReadOnlyList<Renderer> renderers)
        =>(string)slowReader.Invoke(null,new object[]{root,renderers});
}
#endif
