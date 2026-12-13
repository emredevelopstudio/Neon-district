#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UObject=UnityEngine.Object;

// Explicit, isolated Editor proof of the actual production API path. Never a
// benchmark/default-enable/Windows acceptance. Every witness matrix originates
// in current native Sample -> PrepareSurfaceGeometry -> Populate, not a fixture
// distribution. Controlled direct calls are separately labelled from full Draw.
public static class NeonGrassStatePackingValidation
{
    const BindingFlags Hidden=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    const string World="Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    const string Runtime="Assets/Scripts/OpenWorld/NeonInstancedGrass.cs";
    const string ExpectedRuntime="3ab241508df6e7029d1bba6b8a51b54b05feabaf348e00b376c670c0f32e8399";
    const string ShaderPath="Assets/Resources/NeonLandscape/GrassWind.shader";
    const string ExpectedShader="0c8a0bc869475e5ea6d31ed01e0359bb549443dd37389dc23b72856a55708822";
    static readonly Vector2[] Targets={new Vector2(-1500,500),new Vector2(400,-1800),new Vector2(-1200,2700),new Vector2(2800,2200)};
    [Serializable] sealed class Pin{public string path,before,after;public bool unchanged;}
    [Serializable] sealed class TerrainProof{public string name,geometryBefore,geometryAfter;public ulong colliderId;public int vertices,triangles;public bool unchanged;}
    [Serializable] sealed class PatchProof{public int x,z,validTerrainSamples,roots;public bool nativeLawn,unchanged;public string gridBefore,gridAfter,matricesBefore,matricesAfter;}
    [Serializable] sealed class ResourceProof{public string name,path,kind,before,after;public ulong entityId;public bool unchanged;}
    [Serializable] sealed class Case
    {
        public string name,kind,offMultiset,onMultiset,rejection;public bool passed,originalNativeMatricesOnly=true;
        public int offDraws,onDraws,instances,maximumDraw,states,expectedAdmissions,maximum,offBudget,onBudget;
    }
    [Serializable] sealed class Report
    {
        public int schema=1;public string utc,finishedUtc,output,error,runtimeSha256,shaderSha256;
        public string scope="Actual current terrain/road colliders, masks, source meshes/materials; production Sample/Populate/Draw/RenderCulled/Flush/Submit. Full exact instance-state multisets, including fade/bend/shadow/camera and all16 matrix floats. Direct boundary/cancel controls use only genuine sampled roots and are explicitly separate from normal full Draw.";
        public bool passed,completed,cleanupCompleted,sceneSetupRestored,sourceScenesClean,stateRestored,sourceFilesUnchanged;
        public bool nativeApiWitness=true,syntheticRootsUsed=false,normalDefaultFalseVerified,framebufferCaptured=false,WindowsTested=false,FPSMeasured=false,pixelEquivalenceVerified=false,defaultEnableApproved=false;
        public float actualDetailScale,actualWeatherRain;
        public int nativeLawnPatches,meadowPatches,originalSourceRoots,actualFullDrawPairs,directStatePairs,capPairs,nullRejectionPairs,cancelPairs,splitPairs,culledPairs;
        public string[] activeNativeMapStates;
        public List<Pin> files=new List<Pin>();public List<TerrainProof> terrain=new List<TerrainProof>();public List<PatchProof> patches=new List<PatchProof>();
        public List<ResourceProof> resources=new List<ResourceProof>();
        public List<Case> cases=new List<Case>();public List<string> failures=new List<string>();
        public string legacyFixtures="Existing74 lawn and198 forest fixtures/reports are not altered or restamped. The original lawn runtime-source guard requires a separately reviewed explicit rebind after Source changes. This fixture does not stand in for either historical result.";
    }
    sealed class Original{public Vector2Int key;public Array grid;public object patch;public PatchProof proof;}
    sealed class Terrain{public MeshCollider collider;public TerrainProof proof;}
    sealed class Capture
    {
        public readonly Dictionary<string,int> instances=new Dictionary<string,int>(StringComparer.Ordinal);
        public readonly HashSet<string> states=new HashSet<string>(StringComparer.Ordinal);
        public int draws,count,maximum,near,middle,far,farBudget,limited;public long nativeTriangles;
        public string Digest()=>Hash(Encoding.UTF8.GetBytes(string.Join("\n",instances.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>p.Key+":"+p.Value))));
    }
    sealed class State{public Mesh mesh;public Material material;public Vector4 fade;public float radius,bend,extent;public bool shadow;public Matrix4x4[][] roots;public string name;}
    static FieldInfo F(Type t,string n)=>t.GetField(n,Hidden)??throw new InvalidOperationException(t.Name+" field missing: "+n);
    static object Get(object o,string n)=>F(o.GetType(),n).GetValue(o);
    static void Set(object o,string n,object v)=>F(o.GetType(),n).SetValue(o,v);
    static MethodInfo M(string n)=>typeof(NeonInstancedGrass).GetMethod(n,Hidden)??throw new InvalidOperationException("Missing actual runtime method: "+n);
    static bool StaticBool(Type type,string name)=>(bool)(type.GetProperty(name,Hidden)?.GetValue(null)??F(type,name).GetValue(null));
    static void Need(bool v,string s){if(!v)throw new InvalidOperationException(s);}
    static string Hash(byte[] b){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    static string FileHash(string p)=>Hash(File.ReadAllBytes(p));
    static void PinFile(Report r,string p){Need(!string.IsNullOrEmpty(p)&&File.Exists(p),"Current source missing: "+p);if(!r.files.Any(f=>f.path==p))r.files.Add(new Pin{path=p,before=FileHash(p)});}
    static void PinAsset(Report r,UObject o)
    {
        Need(o!=null,"Actual resource missing");string p=AssetDatabase.GetAssetPath(o);Need(!string.IsNullOrEmpty(p),"Resource must be persistent: "+o.name);
        foreach(string d in AssetDatabase.GetDependencies(p,true))if(File.Exists(d)){PinFile(r,d);if(File.Exists(d+".meta"))PinFile(r,d+".meta");}
    }
    static void Drain(IEnumerator work){try{while(work.MoveNext())if(work.Current is IEnumerator nested)Drain(nested);}finally{(work as IDisposable)?.Dispose();}}
    static IEnumerable<Matrix4x4> Flat(Matrix4x4[][] a)=>a==null?Enumerable.Empty<Matrix4x4>():a.SelectMany(b=>b);
    static string MatrixKey(Matrix4x4 m){using(var s=new MemoryStream())using(var w=new BinaryWriter(s)){for(int i=0;i<16;i++)w.Write(m[i]);return Convert.ToBase64String(s.ToArray());}}
    static string StateKey(Mesh mesh,Material mat,Vector4 fade,float bend,bool shadow,Camera camera,MaterialPropertyBlock block)
    {
        using(var s=new MemoryStream())using(var w=new BinaryWriter(s))
        {
            w.Write(EntityId.ToULong(mesh.GetEntityId()));w.Write(EntityId.ToULong(mat.GetEntityId()));w.Write(EntityId.ToULong(camera.GetEntityId()));
            for(int i=0;i<4;i++)w.Write(fade[i]);w.Write(bend);w.Write(shadow);var origin=block.GetVector("_FadeOrigin");for(int i=0;i<4;i++)w.Write(origin[i]);
            // Constants of actual Submit: submesh0, receiveShadows true, layer0,
            // LightProbeUsage.Off. Runtime SHA pins that API contract as well.
            return Convert.ToBase64String(s.ToArray());
        }
    }
    static string MaterialState(Material m)
    {
        // Runtime-created native clones are not AssetDatabase assets. Their
        // exact actual serialized properties/keywords and source assets are bound.
        return Hash(Encoding.UTF8.GetBytes(EditorJsonUtility.ToJson(m)+"\n"+string.Join("|",m.shaderKeywords.OrderBy(v=>v,StringComparer.Ordinal))));
    }
    static string MeshState(Mesh mesh,Matrix4x4 world)
    {
        Need(mesh!=null&&mesh.isReadable,"Actual native mesh must remain readable");
        using(var s=new MemoryStream())using(var w=new BinaryWriter(s))
        {
            foreach(float v in Enumerable.Range(0,16).Select(i=>world[i]))w.Write(v);
            foreach(var v in mesh.vertices){w.Write(v.x);w.Write(v.y);w.Write(v.z);}w.Write(mesh.subMeshCount);
            for(int sub=0;sub<mesh.subMeshCount;sub++){var t=mesh.GetIndices(sub);w.Write(t.Length);foreach(int i in t)w.Write(i);}return Hash(s.ToArray());
        }
    }
    static string GridHash(Array a)
    {
        using(var s=new MemoryStream())using(var w=new BinaryWriter(s))
        {
            foreach(var v in a){w.Write((bool)Get(v,"valid"));w.Write((bool)Get(v,"native"));w.Write((byte)Get(v,"cover"));w.Write((float)Get(v,"height"));var n=(Vector3)Get(v,"normal");w.Write(n.x);w.Write(n.y);w.Write(n.z);w.Write((ulong)Get(v,"sourceId"));w.Write((int)Get(v,"triangle"));}return Hash(s.ToArray());
        }
    }
    static string PatchHash(object p)
    {
        using(var s=new MemoryStream())using(var w=new BinaryWriter(s))
        {
            void Write(Matrix4x4[][] a){w.Write(a==null?-1:a.Length);if(a!=null)foreach(var b in a){w.Write(b.Length);foreach(var m in b)for(int i=0;i<16;i++)w.Write(m[i]);}}
            foreach(var a in (Matrix4x4[][][])Get(p,"plants"))Write(a);foreach(string n in new[]{"distant","lawnMiddle","lawnFar"})Write((Matrix4x4[][])Get(p,n));
            w.Write((bool)Get(p,"lawn"));w.Write((bool)Get(p,"nativeLawn"));w.Write((long)Get(p,"bytes"));w.Write((int)Get(p,"instances"));var b=(Bounds)Get(p,"bounds");w.Write(b.center.x);w.Write(b.center.y);w.Write(b.center.z);w.Write(b.size.x);w.Write(b.size.y);w.Write(b.size.z);return Hash(s.ToArray());
        }
    }
    static Array Sample(NeonInstancedGrass g,Vector2Int key)
    {
        ((IDictionary)Get(g,"frameSamples")).Clear();var m=M("Sample");var a=Array.CreateInstance(m.ReturnType,81);
        for(int i=0;i<81;i++)a.SetValue(m.Invoke(g,new object[]{key.x*16+(i%9)*2f,key.y*16+(i/9)*2f}),i);
        M("PrepareSurfaceGeometry").Invoke(g,new object[]{a});foreach(var v in a){var geo=Get(v,"geometry");if(geo!=null&&Get(geo,"preparation") is Task t)t.GetAwaiter().GetResult();}return a;
    }
    static object Populate(NeonInstancedGrass g,Vector2Int key,Array a)=>M("Populate").Invoke(null,new object[]{key,a,true,true,Get(g,"nativeMask"),Get(g,"nativeRadius"),Get(g,"nativeHeight")});
    static void Masks(NeonInstancedGrass g,object patch)
    {
        var mask=(NeonMapGrassMask)Get(g,"nativeMask");var radii=(float[])Get(g,"nativeRadius");var heights=(float[])Get(g,"nativeHeight");var roots=(Matrix4x4[][][])Get(patch,"plants");
        void Check(Matrix4x4 m,int species){float extent=radii[species]*((Vector3)m.GetColumn(0)).magnitude+heights[species]*Mathf.Sqrt(m.m01*m.m01+m.m21*m.m21)+.55f;Need(mask.Clear(new Vector2(m.m03,m.m23),extent)&&NeonMapGrassSurface.ContainsPhysicalBounds(new Rect(m.m03-extent,m.m23-extent,2*extent,2*extent)),"Genuine root escaped actual mask/source envelope");}
        for(int i=0;i<roots.Length;i++)foreach(var m in Flat(roots[i]))Check(m,i);
        var nativeRoots=new HashSet<Vector3>(Flat(roots[5]).Select(m=>new Vector3(m.m03,m.m13,m.m23)));
        foreach(string n in new[]{"lawnMiddle","lawnFar"})foreach(var m in Flat((Matrix4x4[][])Get(patch,n))){Need(nativeRoots.Contains(new Vector3(m.m03,m.m13,m.m23)),"Native LOD invented a root");Check(m,5);}
    }
    static List<Original> Corpus(Report r,NeonInstancedGrass g)
    {
        var result=new List<Original>();var cache=(IDictionary)Get(g,"patches");
        foreach(var target in Targets)
        {
            int found=0;var centre=new Vector2Int(Mathf.FloorToInt(target.x/16),Mathf.FloorToInt(target.y/16));
            var keys=new List<Vector2Int>();for(int z=-4;z<=4;z++)for(int x=-4;x<=4;x++)keys.Add(new Vector2Int(x,z));
            foreach(var offset in keys.OrderBy(v=>v.x*v.x+v.y*v.y).ThenBy(v=>v.y).ThenBy(v=>v.x))
            {
                if(found>=40)continue;var key=centre+offset;if(cache.Contains(key))continue;var owners=new List<Transform>();
                if(!NeonMapGrassSurface.TileOwners(new Rect(key.x*16-.65f,key.y*16-.65f,17.3f,17.3f),out var owner,owners))continue;
                var a=Sample(g,key);var p=Populate(g,key,a);int count=(int)Get(p,"instances");if(count==0)continue;
                int valid=0;foreach(var v in a)if((bool)Get(v,"valid")){var c=(MeshCollider)Get(v,"collider");Need((bool)Get(v,"native")&&c!=null&&NeonMapGrassSurface.IsTerrainCollider(c)&&(int)Get(v,"triangle")>=0,"Grid witness is not an actual current terrain triangle");valid++;}
                Need(valid>=4,"Vacuous terrain grid");Set(p,"owner",owner);Set(p,"sourceOwners",owners.ToArray());cache.Add(key,p);Masks(g,p);found++;
                var proof=new PatchProof{x=key.x,z=key.y,roots=count,validTerrainSamples=valid,nativeLawn=(bool)Get(p,"nativeLawn"),gridBefore=GridHash(a),matricesBefore=PatchHash(p)};
                r.patches.Add(proof);result.Add(new Original{key=key,grid=a,patch=p,proof=proof});r.originalSourceRoots+=count;if(proof.nativeLawn)r.nativeLawnPatches++;else r.meadowPatches++;
            }
        }
        Need(r.nativeLawnPatches>=4&&r.meadowPatches>=4,"Actual current lawn/meadow corpus unavailable; no fabricated fallback");
        for(int s=0;s<8;s++)Need(result.Where(p=>!p.proof.nativeLawn).Any(p=>Flat(((Matrix4x4[][][])Get(p.patch,"plants"))[s]).Any()),"Actual meadow species missing: "+s);return result;
    }
    static void Packing(NeonInstancedGrass g,bool on)=>M("SetStatePackingForAudit").Invoke(g,new object[]{on});
    static Capture Observe(NeonInstancedGrass g,Camera c,HashSet<string> originals,Action draw)
    {
        var result=new Capture();Need(NeonInstancedGrass.EditorMeadowStateSubmissionObserver==null,"Submission observer already occupied");
        try
        {
            NeonInstancedGrass.EditorMeadowStateSubmissionObserver=(mesh,mat,values,count,fade,bend,shadow,camera)=>
            {
                Need(mesh!=null&&mat!=null&&mat.enableInstancing&&camera==c,"Actual source/API state mismatch");Need(count>0&&count<=1023&&values.Length>=count,"Actual instance split exceeds1023");
                string state=StateKey(mesh,mat,fade,bend,shadow,camera,(MaterialPropertyBlock)Get(g,"block"));result.states.Add(state);result.draws++;result.maximum=Math.Max(count,result.maximum);result.count+=count;
                for(int i=0;i<count;i++){string matrix=MatrixKey(values[i]);Need(originals.Contains(matrix),"API submitted a matrix not present in the genuine sampled cache");string key=state+"/"+matrix;result.instances.TryGetValue(key,out int n);result.instances[key]=n+1;}
            };
            draw();
        }
        finally{NeonInstancedGrass.EditorMeadowStateSubmissionObserver=null;}
        result.near=g.NativeLawnNearInstances;result.middle=g.NativeLawnMiddleInstances;result.far=g.NativeLawnFarInstances;result.farBudget=g.NativeLawnFarBudgetInstances;result.limited=g.NativeLawnBudgetLimited;result.nativeTriangles=g.NativeLawnTriangles;return result;
    }
    static void Compare(Report r,string name,string kind,Capture a,Capture b,int expected=-1,int maximum=0)
    {
        Need(a.count==b.count&&a.instances.Count==b.instances.Count&&a.instances.All(p=>b.instances.TryGetValue(p.Key,out int n)&&p.Value==n),"Actual full instance/state multiset differs: "+name);
        if(expected>=0)Need(a.count==expected,"Independent actual-source admission count differs: "+name);
        Need(a.maximum<=1023&&b.maximum<=1023,"Submission batch limit differs");
        r.cases.Add(new Case{name=name,kind=kind,offMultiset=a.Digest(),onMultiset=b.Digest(),offDraws=a.draws,onDraws=b.draws,instances=a.count,maximumDraw=Math.Max(a.maximum,b.maximum),states=a.states.Count,expectedAdmissions=expected,maximum=maximum,offBudget=a.farBudget,onBudget=b.farBudget,passed=true});
    }
    static Capture Draw(NeonInstancedGrass g,Camera camera,HashSet<string> roots,bool on)
    {
        Packing(g,on);return Observe(g,camera,roots,()=>M("Draw").Invoke(g,new object[]{default(ScriptableRenderContext),camera}));
    }
    static object Batch()=>Activator.CreateInstance(typeof(NeonInstancedGrass).GetNestedType("InstanceDrawBatch",BindingFlags.NonPublic),true);
    static int Admission(Matrix4x4[][] roots,Camera camera,float radius,float extent,float centreHeight=.3f)
    {
        var planes=GeometryUtility.CalculateFrustumPlanes(camera);var eye=camera.transform.position;int n=0;
        foreach(var m in Flat(roots)){float x=m.m03-eye.x,z=m.m23-eye.z;if(x*x+z*z>radius*radius)continue;var p=new Vector3(m.m03,m.m13+centreHeight,m.m23);if(planes.Any(f=>Vector3.Dot(f.normal,p)+f.distance < -extent))continue;n++;}return n;
    }
    static Capture Culled(NeonInstancedGrass g,Camera camera,HashSet<string> roots,State s,bool on)
    {
        Packing(g,on);GeometryUtility.CalculateFrustumPlanes(camera,(Plane[])Get(g,"planes"));object batch=on?Batch():null;
        return Observe(g,camera,roots,()=>
        {
            // Each inner array is an original production tile batch. Joining
            // across those actual boundaries is precisely the changed path.
            foreach(var values in s.roots)M("RenderCulled").Invoke(g,new object[]{s.mesh,s.material,new[]{values},s.fade,s.shadow,camera,s.radius,s.bend,s.extent,batch});
            if(on)M("Flush").Invoke(g,new object[]{s.mesh,s.material,s.fade,s.shadow,camera,batch,s.bend});
            if(on)Need((int)Get(batch,"count")==0,"Flush did not drain actual pending instances");
        });
    }
    static Matrix4x4[][] Roots(List<Original> p,int species,bool lawn=false)=>p.Where(v=>v.proof.nativeLawn==lawn).SelectMany(v=>((Matrix4x4[][][])Get(v.patch,"plants"))[species]).ToArray();
    static void CameraAt(Camera c,Vector2 p,float offset=0){c.transform.SetPositionAndRotation(new Vector3(p.x,NeonExactMapTerrain.SurfaceHeight(p.x,p.y)+1.7f,p.y+offset),Quaternion.LookRotation(new Vector3(0,-.20f,1)));}
    static void CameraAtGenuineRoot(Camera c,Matrix4x4[][] roots,Vector2 target)
    {
        var source=Flat(roots).OrderBy(m=>(m.m03-target.x)*(m.m03-target.x)+(m.m23-target.y)*(m.m23-target.y)).First();
        CameraAt(c,new Vector2(source.m03,source.m23),-2);
    }
    static void DirectCases(Report r,NeonInstancedGrass g,Camera c,List<Original> p,HashSet<string> all)
    {
        var meshes=(Mesh[])Get(g,"meshes");var mats=(Material[])Get(g,"materials");var medium=(Mesh[])Get(g,"medium");var states=new List<State>();float d=NeonInstancedGrass.DetailScale;
        for(int i=0;i<4;i++)states.Add(new State{name="near species"+i,mesh=meshes[i],material=mats[i],roots=Roots(p,i),fade=new Vector4(0,0,5*d,9*d),radius=10*d,extent=1,shadow=true});
        for(int i=0;i<2;i++)states.Add(new State{name="shared medium"+i,mesh=medium[i],material=mats[i],roots=Roots(p,i).Concat(Roots(p,i+2)).ToArray(),fade=new Vector4(5*d,9*d,18,28),radius=29,extent=1});
        states.Add(new State{name="Bermuda bend",mesh=meshes[5],material=mats[5],roots=Roots(p,5),fade=new Vector4(0,0,3*d,5*d),radius=6*d,bend=.065f,extent=1.6f});
        foreach(int i in new[]{4,6,7})states.Add(new State{name="flower/weed"+i,mesh=meshes[i],material=mats[i],roots=Roots(p,i),fade=new Vector4(0,0,18,i==4?30:26),radius=i==4?31:27,extent=1});
        CameraAt(c,Targets[2],-8);
        foreach(var s in states){CameraAtGenuineRoot(c,s.roots,Targets[2]);int expected=Admission(s.roots,c,s.radius,s.extent);Need(expected>0,"Genuine state corpus vacuous: "+s.name);Compare(r,s.name,"actual original meadow roots / actual RenderCulled and Flush",Culled(g,c,all,s,false),Culled(g,c,all,s,true),expected);r.directStatePairs++;}
        // Maintained-city near is unreachable in native-map Draw (nativeLawn
        // has its own unchanged branch). Exercise its actual source state only
        // on genuine native-lawn roots, never relabel this as a live legacy tile.
        var city=(NeonCityGreenBank)Get(g,"cityLawnBank");Need(city!=null,"Actual legacy city source bank required");CameraAt(c,Targets[0],-8);
        var legacy=new State{name="maintained-city state (controlled direct source, not native-map live branch)",mesh=city.lawnNear,material=city.lawnNearMaterial,roots=Roots(p,5,true),fade=new Vector4(0,0,3*d,5*d),radius=6*d,extent=1.6f};
        CameraAtGenuineRoot(c,legacy.roots,Targets[0]);
        int legacyN=Admission(legacy.roots,c,legacy.radius,legacy.extent);Need(legacyN>0,"Controlled city-source state vacuous");Compare(r,legacy.name,"actual native original roots with actual legacy-city source API state",Culled(g,c,all,legacy,false),Culled(g,c,all,legacy,true),legacyN);r.directStatePairs++;
        var split=new State{name="1023-boundary source matrix control",mesh=meshes[5],material=mats[5],roots=Roots(p,5,true),fade=new Vector4(0,0,3*d,5*d),radius=108,extent=1.6f,bend=.065f};
        int n=Admission(split.roots,c,split.radius,split.extent);Need(n>2046,"Real source1023 split corpus unavailable; no root replication fallback");var off=Culled(g,c,all,split,false);var on=Culled(g,c,all,split,true);Compare(r,split.name,"controlled108m admission of genuine roots, exact production batching path; not normal near radius",off,on,n);Need(on.maximum==1023&&on.draws==(n+1022)/1023,"Actual packing did not split at1023");r.splitPairs++;
        var cull=states[0];CameraAtGenuineRoot(c,cull.roots,Targets[2]);int inView=Admission(cull.roots,c,cull.radius,cull.extent);Need(inView>0&&inView<Flat(cull.roots).Count(),"Real cull control lacks both accepted/rejected source roots");Compare(r,"distance+frustum admission","actual RenderCulled distance and real native camera planes",Culled(g,c,all,cull,false),Culled(g,c,all,cull,true),inView);r.culledPairs++;
    }
    static void Caps(Report r,NeonInstancedGrass g,Camera c,List<Original> patches,HashSet<string> roots)
    {
        CameraAt(c,Targets[0],-8);var values=patches.Where(p=>p.proof.nativeLawn).SelectMany(p=>(Matrix4x4[][])Get(p.patch,"lawnFar")).ToArray();var mesh=(Mesh)Get(g,"swardCanopy");var mat=(Material)Get(g,"nativeLawnCanopyMaterial");var fade=new Vector4(28,42,80,105);
        CameraAtGenuineRoot(c,values,Targets[0]);
        foreach(int cap in new[]{0,1,7,17,NeonInstancedGrass.MaximumNativeLawnNear,NeonInstancedGrass.MaximumNativeLawnMiddle,NeonInstancedGrass.MaximumNativeLawnFar})
        {
            Capture One(bool on)
            {
                Packing(g,on);GeometryUtility.CalculateFrustumPlanes(c,(Plane[])Get(g,"planes"));object batch=Batch();Set(g,"nativeLawnFarBudgetUsed",0);object[] args={mesh,mat,values,fade,c,108f,batch,cap,0,true};
                var result=Observe(g,c,roots,()=>{M("RenderNativeLawn").Invoke(g,args);M("Flush").Invoke(g,new object[]{mesh,mat,fade,false,c,batch,0f});});Need(result.count==(int)args[8]&&result.count==g.NativeLawnFarBudgetInstances&&result.count<=cap,"Actual native cap/budget mismatch");return result;
            }
            int expected=Math.Min(cap,Admission(values,c,108,2.4f,.25f));var a=One(false);var b=One(true);Need(cap==0?a.count==0:a.count>0,"Actual native cap corpus vacuous");if(cap<=17)Need(a.count==cap,"Small cap not actually reached");Compare(r,"native unchanged cap"+cap,"actual RenderNativeLawn + Flush, genuine unchanged far roots",a,b,expected,cap);r.capPairs++;
        }
    }
    static void NullAndCancel(Report r,NeonInstancedGrass g,Camera c,List<Original> p,HashSet<string> roots)
    {
        var mesh=((Mesh[])Get(g,"meshes"))[5];var mat=((Material[])Get(g,"materials"))[5];
        foreach(string which in new[]{"null camera","null batches","null inner batch"})
        {
            var captures=new List<Capture>();var errors=new List<string>();
            foreach(bool on in new[]{false,true})
            {
                Packing(g,on);string error=null;var capture=Observe(g,c,roots,()=>{try{M("RenderCulled").Invoke(g,new object[]{mesh,mat,which=="null batches"?null:which=="null inner batch"?new Matrix4x4[][]{null}:Roots(p,5),Vector4.zero,false,which=="null camera"?null:c,6f,0f,1f,on?Batch():null});}catch(TargetInvocationException e){error=e.InnerException?.GetType().FullName;}});
                Need(error==typeof(NullReferenceException).FullName&&capture.count==0,"Unsupported null contract silently submitted or changed: "+which);captures.Add(capture);errors.Add(error);
            }
            Compare(r,which,"actual private-method unchanged rejection; not a supported live Draw",captures[0],captures[1],0);r.cases[r.cases.Count-1].rejection=errors[0];r.nullRejectionPairs++;
        }
        var empty=new State{name="empty actual API",mesh=null,material=null,roots=Array.Empty<Matrix4x4[]>(),fade=Vector4.zero,radius=6,extent=1};Compare(r,empty.name,"empty/null resource batch must never reach native API",Culled(g,c,roots,empty,false),Culled(g,c,roots,empty,true),0);r.nullRejectionPairs++;
        var cache=(IDictionary)Get(g,"patches");var original=new List<DictionaryEntry>();foreach(DictionaryEntry e in cache)original.Add(e);
        void Restore(){cache.Clear();foreach(var e in original)cache.Add(e.Key,e.Value);}
        try
        {
            cache.Clear();Compare(r,"cancelled/empty published cache","actual full Draw resets all pending counters/batches",Draw(g,c,roots,false),Draw(g,c,roots,true),0);r.cancelPairs++;
            Restore();var first=p.First(v=>!v.proof.nativeLawn);cache.Clear();cache.Add(first.key,first.patch);CameraAt(c,new Vector2(first.key.x*16+8,first.key.y*16+8),-8);
            foreach(string which in new[]{"missing owner","inactive actual terrain owner","unready actual source owner"})
            {
                var owner=(Transform)Get(first.patch,"owner");var sources=(Transform[])Get(first.patch,"sourceOwners");bool was=owner.gameObject.activeSelf;
                try
                {
                    if(which=="missing owner")Set(first.patch,"owner",null);else if(which=="inactive actual terrain owner")owner.gameObject.SetActive(false);else Set(first.patch,"sourceOwners",new Transform[]{null});
                    Compare(r,which,"actual DrawPatch owner/cancel guard with genuine unchanged cache",Draw(g,c,roots,false),Draw(g,c,roots,true),0);r.cancelPairs++;
                }
                finally{Set(first.patch,"owner",owner);Set(first.patch,"sourceOwners",sources);owner.gameObject.SetActive(was);Physics.SyncTransforms();}
            }
        }
        finally{Restore();}
    }
    static bool SameScenes(SceneSetup[] a,SceneSetup[] b)=>a!=null&&b!=null&&a.Length==b.Length&&!a.Where((v,i)=>v.path!=b[i].path||v.isActive!=b[i].isActive||v.isLoaded!=b[i].isLoaded).Any();
    static string Output()
    {
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-grass-packing-proof-output");Need(at>=0&&at+1<args.Length&&Path.IsPathRooted(args[at+1]),"Fresh absolute report path required");string p=Path.GetFullPath(args[at+1]);
        string allowed=Path.Combine(Directory.GetParent(Application.dataPath).FullName,"Projektmaterial")+Path.DirectorySeparatorChar;Need(p.StartsWith(allowed,StringComparison.OrdinalIgnoreCase)&&!File.Exists(p),"Fresh project report required");
        for(var d=new DirectoryInfo(Path.GetDirectoryName(p));d!=null;d=d.Parent)if(d.Exists)Need((d.Attributes&FileAttributes.ReparsePoint)==0,"Reparse report output rejected");return p;
    }
    public static void Run(){try{Validate();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static void RunFromSavedScene()
    {
        try{NeonMapEditorProjectGuard.Require();Need(Application.isBatchMode&&!Application.isPlaying,"Cold clean batch only");for(int i=0;i<SceneManager.sceneCount;i++)Need(!SceneManager.GetSceneAt(i).isDirty,"Dirty scene prevents bootstrap");EditorSceneManager.OpenScene(World,OpenSceneMode.Single);Run();}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void Validate()
    {
        var r=new Report{utc=DateTime.UtcNow.ToString("o"),output=Output(),actualDetailScale=NeonInstancedGrass.DetailScale,actualWeatherRain=Shader.GetGlobalFloat("_NeonWeatherRain")};SceneSetup[] scenes=null;bool changed=false,blank=false,force=NeonExactRoadWorld.AuditForce;GameObject owner=null;NeonInstancedGrass grass=null;
        object oldMask=F(typeof(NeonMapGrassMask),"shared").GetValue(null);float detail=NeonInstancedGrass.DetailScale;var oldObserver=NeonInstancedGrass.EditorMeadowStateSubmissionObserver;var oldLawnObserver=NeonInstancedGrass.EditorNativeLawnSubmissionObserver;var terrain=new List<Terrain>();
        try
        {
            NeonMapEditorProjectGuard.Require();Need(!Application.isPlaying,"Editor fixture only");Need(SystemInfo.supportsInstancing&&SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"Native graphics/instancing required; never -nographics");
            Need(oldObserver==null&&oldLawnObserver==null,"Existing observers must not be disturbed");Need(UObject.FindObjectsByType<NeonInstancedGrass>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length==0,"No live meadow may be disturbed");
            Need(((IDictionary)F(typeof(NeonMapGrassSurface),"owners").GetValue(null)).Count==0&&((IDictionary)F(typeof(NeonMapGrassSurface),"groups").GetValue(null)).Count==0,"Existing terrain registration prevents isolated fixture");
            Need(!NeonMapWorldQaIsolation.Requested&&!NeonMapWorldQaIsolation.Active&&!StaticBool(typeof(NeonPerformanceQa),"HideVegetation")&&!StaticBool(typeof(NeonPerformanceQa),"SortGrassPatches")&&!(bool)F(typeof(NeonInstancedGrass),"<DiagnosticHidden>k__BackingField").GetValue(null)&&!(bool)F(typeof(NeonInstancedGrass),"<DiagnosticNoShadows>k__BackingField").GetValue(null),"Unmodified full render paths required");
            foreach(string flag in new[]{"-neon-grass-state-packing","-neon-native-lawn-far-fade-cull-on","-neon-native-lawn-far-fade-cull-off","-neon-map-world-isolate","-neon-performance-qa","-neon-map-green-qa"})Need(Array.IndexOf(Environment.GetCommandLineArgs(),flag)<0,"Fixture owns flag A/B exclusively: "+flag);
            scenes=EditorSceneManager.GetSceneManagerSetup();Need(scenes.Length>0,"Restorable initial setup required");for(int i=0;i<SceneManager.sceneCount;i++)Need(!SceneManager.GetSceneAt(i).isDirty,"Dirty source scene");
            foreach(var s in scenes)if(string.IsNullOrEmpty(s.path)){Need(scenes.Length==1&&s.isLoaded&&s.isActive&&SceneManager.GetActiveScene().rootCount==0,"Only clean empty untitled may restore");blank=true;}else PinFile(r,s.path);
            r.runtimeSha256=FileHash(Runtime);r.shaderSha256=FileHash(ShaderPath);Need(r.runtimeSha256==ExpectedRuntime&&r.shaderSha256==ExpectedShader,"Exact reviewed proposal/unchanged shader required");
            foreach(string p in new[]{Runtime,ShaderPath,"Assets/Editor/CityCompletion20261115/NeonGrassStatePackingValidation.cs","Assets/Scripts/OpenWorld/NeonMapGrassSurface.cs","Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs","Assets/Scripts/OpenWorld/NeonMapWorldQaIsolation.cs","Assets/Resources/NeonMap/MasterPlan.txt"})PinFile(r,p);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);changed=true;NeonExactRoadWorld.AuditForce=true;NeonMapUrbanLayout.Prepare();Need(NeonMapRebuildMode.Enabled,"Actual native map required");
            var bank=Resources.Load<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.ResourcePath);PinAsset(r,bank);foreach(var tile in bank.tiles)foreach(var mesh in new[]{tile.paving,tile.edging,tile.paint})if(mesh!=null)PinAsset(r,mesh);
            PinAsset(r,Resources.Load<NeonMapBuildingVariantsBank>(NeonMapBuildingVariantsBank.ResourcePath));PinAsset(r,Resources.Load<TextAsset>("NeonMap/UrbanLayout"));
            owner=new GameObject("Owned actual grass packing native fixture");var cells=new HashSet<Vector2Int>();
            foreach(var p in Targets)foreach(var offset in new[]{new Vector2(-80,-80),new Vector2(-80,80),new Vector2(80,-80),new Vector2(80,80)})cells.Add(NeonMapGrassSurface.RawCell(p+offset));
            Need(cells.Count<=8,"Bounded native terrain corpus exceeded");foreach(var cell in cells.OrderBy(v=>v.y).ThenBy(v=>v.x)){var node=new GameObject("Current native terrain/roads "+cell);node.transform.SetParent(owner.transform,false);Drain(NeonExactMapTerrain.BuildChunk(node.transform,cell.x,cell.y,true));Drain(NeonExactRoadWorld.Build(node.transform,cell.x,cell.y));}
            Physics.SyncTransforms();foreach(var collider in owner.GetComponentsInChildren<MeshCollider>(true))if(NeonMapGrassSurface.IsTerrainCollider(collider)){var proof=new TerrainProof{name=collider.name,colliderId=EntityId.ToULong(collider.GetEntityId()),vertices=collider.sharedMesh.vertexCount,triangles=(int)collider.sharedMesh.GetIndexCount(0)/3,geometryBefore=MeshState(collider.sharedMesh,collider.transform.localToWorldMatrix)};r.terrain.Add(proof);terrain.Add(new Terrain{collider=collider,proof=proof});}
            Need(terrain.Count>0,"Actual terrain collider corpus missing");grass=owner.AddComponent<NeonInstancedGrass>();if(Get(grass,"block")==null)M("Awake").Invoke(grass,null);M("Start").Invoke(grass,null);Need((bool)Get(grass,"ready")&&!grass.StatePackingEnabled&&Get(grass,"packedStates")==null&&!grass.NativeLawnFarFadeCullEnabled,"Normal default false/resource initialization changed");r.normalDefaultFalseVerified=true;
            var resources=new List<UObject>();for(int i=0;i<8;i++){resources.Add(Resources.Load<Mesh>("NeonNature/Plant"+i));resources.Add(Resources.Load<Material>("NeonNature/Plant"+i));}foreach(string n in new[]{"Medium0","Medium1","DistantGrass","SwardCanopy"}){resources.Add(Resources.Load<Mesh>("NeonNature/"+n));if(n=="DistantGrass"||n=="SwardCanopy")resources.Add(Resources.Load<Material>("NeonNature/"+n));}resources.Add((NeonCityGreenBank)Get(grass,"cityLawnBank"));foreach(var o in resources)PinAsset(r,o);
            var cityBank=(NeonCityGreenBank)Get(grass,"cityLawnBank");var mats=((Material[])Get(grass,"materials")).Concat(new[]{(Material)Get(grass,"farMaterial"),(Material)Get(grass,"swardMaterial"),(Material)Get(grass,"nativeLawnNearMaterial"),(Material)Get(grass,"nativeLawnCanopyMaterial"),cityBank.lawnNearMaterial,cityBank.lawnFarMaterial}).Distinct().ToDictionary(m=>m,MaterialState);
            var sourceMeshes=resources.OfType<Mesh>().Concat(new[]{cityBank.lawnNear,cityBank.lawnFar}).Distinct().ToDictionary(m=>m,m=>MeshState(m,Matrix4x4.identity));
            foreach(var pair in sourceMeshes)r.resources.Add(new ResourceProof{kind="actual source mesh",name=pair.Key.name,path=AssetDatabase.GetAssetPath(pair.Key),entityId=EntityId.ToULong(pair.Key.GetEntityId()),before=pair.Value});
            foreach(var pair in mats)r.resources.Add(new ResourceProof{kind="actual source material or native clone",name=pair.Key.name,path=AssetDatabase.GetAssetPath(pair.Key),entityId=EntityId.ToULong(pair.Key.GetEntityId()),before=pair.Value});
            var patches=Corpus(r,grass);var originals=new HashSet<string>(StringComparer.Ordinal);foreach(var p in patches){foreach(var a in (Matrix4x4[][][])Get(p.patch,"plants"))foreach(var m in Flat(a))originals.Add(MatrixKey(m));foreach(string n in new[]{"distant","lawnMiddle","lawnFar"})foreach(var m in Flat((Matrix4x4[][])Get(p.patch,n)))originals.Add(MatrixKey(m));}
            var cameraObject=new GameObject("Owned actual grass packing game camera");cameraObject.transform.SetParent(owner.transform,false);var c=cameraObject.AddComponent<Camera>();c.enabled=false;c.fieldOfView=100;c.aspect=16f/9;c.nearClipPlane=.01f;c.farClipPlane=250;c.clearFlags=CameraClearFlags.SolidColor;c.backgroundColor=new Color(.06f,.08f,.1f);Need(c.cameraType==CameraType.Game&&!NeonWorldLoading.SuppressCameraRendering(c),"Production Game camera blocked");
            var observedStates=new HashSet<string>(StringComparer.Ordinal);
            foreach(var target in Targets)foreach(float offset in new[]{-3f,-20f,-48f,-90f}){CameraAt(c,target,offset);var a=Draw(grass,c,originals,false);var b=Draw(grass,c,originals,true);Need(a.count>0,"Actual full Draw source corpus vacuous");Compare(r,"full Draw "+target+" offset"+offset,"current native terrain/road/mask sampled original cache",a,b);Need(a.near==b.near&&a.middle==b.middle&&a.far==b.far&&a.farBudget==b.farBudget&&a.limited==b.limited&&a.nativeTriangles==b.nativeTriangles,"Unchanged native cap/triangle accounting differs");foreach(var s in a.states)observedStates.Add(s);r.actualFullDrawPairs++;}
            r.activeNativeMapStates=observedStates.OrderBy(v=>v,StringComparer.Ordinal).ToArray();DirectCases(r,grass,c,patches,originals);Caps(r,grass,c,patches,originals);NullAndCancel(r,grass,c,patches,originals);
            foreach(var p in patches){var a=Sample(grass,p.key);var rebuilt=Populate(grass,p.key,a);p.proof.gridAfter=GridHash(a);p.proof.matricesAfter=PatchHash(rebuilt);p.proof.unchanged=p.proof.gridBefore==p.proof.gridAfter&&p.proof.matricesBefore==p.proof.matricesAfter&&PatchHash(p.patch)==p.proof.matricesBefore;Need(p.proof.unchanged,"Native root/sampling/mask/LOD recipe changed");Masks(grass,rebuilt);}
            foreach(var t in terrain){t.proof.geometryAfter=MeshState(t.collider.sharedMesh,t.collider.transform.localToWorldMatrix);t.proof.unchanged=t.proof.geometryBefore==t.proof.geometryAfter;Need(t.proof.unchanged,"Actual terrain collider geometry mutated");}
            Need(mats.All(p=>MaterialState(p.Key)==p.Value),"Actual material/wind/fade/shader properties mutated");Need(r.actualFullDrawPairs==16&&r.directStatePairs==11&&r.capPairs==7&&r.splitPairs==1&&r.culledPairs==1&&r.nullRejectionPairs==4&&r.cancelPairs==4,"Native controls incomplete");Packing(grass,false);Need(!grass.StatePackingEnabled,"Flag not returned false");r.completed=true;
            foreach(var resource in r.resources){var mesh=sourceMeshes.Keys.FirstOrDefault(v=>EntityId.ToULong(v.GetEntityId())==resource.entityId);var mat=mats.Keys.FirstOrDefault(v=>EntityId.ToULong(v.GetEntityId())==resource.entityId);resource.after=mesh!=null?MeshState(mesh,Matrix4x4.identity):MaterialState(mat);resource.unchanged=resource.before==resource.after;Need(resource.unchanged,"Actual source mesh/material state changed: "+resource.name);}
        }
        catch(Exception e){r.error=(e is TargetInvocationException t&&t.InnerException!=null?t.InnerException:e).ToString();r.failures.Add(r.error);}
        finally
        {
            try
            {
                NeonInstancedGrass.EditorMeadowStateSubmissionObserver=oldObserver;NeonInstancedGrass.EditorNativeLawnSubmissionObserver=oldLawnObserver;
                if(grass!=null){Packing(grass,false);foreach(string n in new[]{"nativeLawnNearMaterial","nativeLawnCanopyMaterial"}){var m=(Material)Get(grass,n);if(m!=null)UObject.DestroyImmediate(m);Set(grass,n,null);}M("OnDestroy").Invoke(grass,null);}
                if(owner!=null){foreach(var t in owner.GetComponentsInChildren<NeonMapGrassSurface>(true))typeof(NeonMapGrassSurface).GetMethod("Unregister",Hidden).Invoke(t,null);var meshes=owner.GetComponentsInChildren<MeshFilter>(true).Select(v=>v.sharedMesh).Concat(owner.GetComponentsInChildren<MeshCollider>(true).Select(v=>v.sharedMesh)).Where(v=>v!=null&&!EditorUtility.IsPersistent(v)).Distinct().ToArray();UObject.DestroyImmediate(owner);foreach(var m in meshes)if(m!=null)UObject.DestroyImmediate(m);}r.cleanupCompleted=true;
            }
            catch(Exception e){r.failures.Add("Owned cleanup: "+e);}
            finally{NeonExactRoadWorld.AuditForce=force;F(typeof(NeonMapGrassMask),"shared").SetValue(null,oldMask);}
            try
            {
                if(changed){EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);if(!blank)EditorSceneManager.RestoreSceneManagerSetup(scenes);}r.sceneSetupRestored=SameScenes(scenes,EditorSceneManager.GetSceneManagerSetup());r.sourceScenesClean=true;for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)r.sourceScenesClean=false;
                r.stateRestored=NeonExactRoadWorld.AuditForce==force&&NeonInstancedGrass.DetailScale.Equals(detail)&&ReferenceEquals(F(typeof(NeonMapGrassMask),"shared").GetValue(null),oldMask)&&NeonInstancedGrass.EditorMeadowStateSubmissionObserver==oldObserver&&NeonInstancedGrass.EditorNativeLawnSubmissionObserver==oldLawnObserver&&((IDictionary)F(typeof(NeonMapGrassSurface),"owners").GetValue(null)).Count==0&&((IDictionary)F(typeof(NeonMapGrassSurface),"groups").GetValue(null)).Count==0;
                foreach(var f in r.files){f.after=FileHash(f.path);f.unchanged=f.before==f.after;}r.sourceFilesUnchanged=r.files.Count>0&&r.files.All(f=>f.unchanged);
            }
            catch(Exception e){r.failures.Add("Restoration: "+e);}
            r.passed=r.completed&&r.cleanupCompleted&&r.sceneSetupRestored&&r.sourceScenesClean&&r.stateRestored&&r.sourceFilesUnchanged&&r.failures.Count==0;r.finishedUtc=DateTime.UtcNow.ToString("o");Directory.CreateDirectory(Path.GetDirectoryName(r.output));File.WriteAllText(r.output,JsonUtility.ToJson(r,true));
        }
        Need(r.passed,"Actual native GrassStatePacking proof failed: "+r.output+" "+r.error);
    }
}
#endif
