#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UObject=UnityEngine.Object;

// Explicit native Editor proof. Real source resources, actual terrain/road
// colliders, Sample/Populate/Draw/RenderNativeLawn/Submit and unchanged shader.
// Controlled affine boundary cases are labelled separately from original roots.
// No assets are saved, shader is not replaced for rendering, no FPS claim.
public static class NeonNativeLawnFarFadeValidation
{
    const BindingFlags Hidden=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    const string World="Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    const string Runtime="Assets/Scripts/OpenWorld/NeonInstancedGrass.cs";
    const string ExpectedRuntime="3ab241508df6e7029d1bba6b8a51b54b05feabaf348e00b376c670c0f32e8399";
    const string ObserverRuntime="Assets/Scripts/OpenWorld/NeonMapWorldQaIsolation.cs";
    const string ExpectedObserver="8fb48208549729eaee16e66919ab7951474c8f0c386a4596c4fd2cbca7b712de";
    const string ShaderPath="Assets/Resources/NeonLandscape/GrassWind.shader";
    const string ExpectedShader="0c8a0bc869475e5ea6d31ed01e0359bb549443dd37389dc23b72856a55708822";
    static readonly Vector4 FarFade=new Vector4(28,42,80,105);
    [Serializable] sealed class FileProof{public string path,before,after;public bool unchanged;}
    [Serializable] sealed class PatchProof{public int x,z,sourceRoots,farRoots;public string before,after,gridBefore,gridAfter;public bool originalMatricesAndMasksUnchanged;}
    [Serializable] sealed class Case
    {
        public string name,kind;public bool passed,culled,completeSourceEnvelopeInside,exactApiMembership;
        public int maximum,offActualSubmissions,onActualSubmissions,offBudget,onBudget,culledInstances;
        public long offTriangles,onTriangles,culledTriangles;
    }
    [Serializable] sealed class Report
    {
        public string utc,finishedUtc,output,error,runtimeSha256,shaderSha256;
        public string scope="Actual native Editor canopy/material and runtime private classifier/submission path; original native terrain/road sampling, population/masks and budget order, plus explicitly controlled affine boundary cases. No native framebuffer/image invariance or Windows/FPS acceptance.";
        public bool passed,completed,cleanupCompleted,sceneSetupRestored,sourceScenesClean,sourceFilesUnchanged,stateRestored;
        public bool actualSourceMeshAndMaterial=true,actualPrivateClassifier=true,actualRuntimeApiCalls=true,WindowsRendered=false,FPSMeasured=false,pixelInvarianceVerified=false;
        public int originalPatches,originalSourceRoots,originalFarRoots,actualDrawCases,capOrderCases,affineBoundaryCases,failOpenCases,totalRemovedInstances;
        public List<FileProof> files=new List<FileProof>();public List<PatchProof> patches=new List<PatchProof>();public List<Case> cases=new List<Case>();public List<string> failures=new List<string>();
    }
    sealed class OriginalPatch{public Vector2Int key;public Array grid;public object patch;public PatchProof proof;}
    sealed class Sent{public Mesh mesh;public Material material;public Vector4 fade;public Matrix4x4 matrix;}
    sealed class Capture{public List<Sent> all=new List<Sent>();public List<Matrix4x4> far=new List<Matrix4x4>();public int actual,budget,culled;public long triangles,culledTriangles;}
    static FieldInfo Field(Type type,string name)=>type.GetField(name,Hidden)??throw new InvalidOperationException(type.Name+" field missing: "+name);
    static object Get(object instance,string name)=>Field(instance.GetType(),name).GetValue(instance);
    static void Set(object instance,string name,object value)=>Field(instance.GetType(),name).SetValue(instance,value);
    static void SetAuto(object instance,string name,object value)=>Set(instance,"<"+name+">k__BackingField",value);
    static MethodInfo Method(string name)=>typeof(NeonInstancedGrass).GetMethod(name,Hidden)??throw new InvalidOperationException("Runtime method missing: "+name);
    static void Need(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    static string Hash(byte[] data){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();}
    static string HashFile(string path)=>Hash(File.ReadAllBytes(path));
    static void Pin(Report report,string path){Need(!string.IsNullOrEmpty(path)&&File.Exists(path),"Actual source pin missing: "+path);if(!report.files.Any(p=>p.path==path))report.files.Add(new FileProof{path=path,before=HashFile(path)});}
    static void PinAsset(Report report,UObject value){Need(value!=null,"Actual resource missing");Pin(report,AssetDatabase.GetAssetPath(value));}
    static void Drain(IEnumerator work){try{while(work.MoveNext())if(work.Current is IEnumerator nested)Drain(nested);}finally{(work as IDisposable)?.Dispose();}}
    static bool MatrixBits(Matrix4x4 a,Matrix4x4 b){for(int i=0;i<16;i++)if(NeonExactRoadLayout.Bits(a[i])!=NeonExactRoadLayout.Bits(b[i]))return false;return true;}
    static bool MatricesEqual(IList<Matrix4x4> a,IList<Matrix4x4> b)=>a.Count==b.Count&&!a.Where((m,i)=>!MatrixBits(m,b[i])).Any();
    static IEnumerable<Matrix4x4> Flatten(Matrix4x4[][] values)=>values==null?Enumerable.Empty<Matrix4x4>():values.SelectMany(v=>v);
    static bool IsFar(Sent sent,Mesh mesh,Material material)=>sent.mesh==mesh&&sent.material==material&&sent.fade.Equals(FarFade);
    static bool SameScenes(SceneSetup[] a,SceneSetup[] b)=>a!=null&&b!=null&&a.Length==b.Length&&!a.Where((v,i)=>v.path!=b[i].path||v.isLoaded!=b[i].isLoaded||v.isActive!=b[i].isActive).Any();
    static string Output()
    {
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-lawn-fade-proof-output");
        Need(at>=0&&at+1<args.Length&&Path.IsPathRooted(args[at+1]),"Absolute explicit lawn proof output required");
        string path=Path.GetFullPath(args[at+1]);string allowed=Path.Combine(Directory.GetParent(Application.dataPath).FullName,"Projektmaterial")+Path.DirectorySeparatorChar;
        Need(path.StartsWith(allowed,StringComparison.OrdinalIgnoreCase),"Proof must remain in actual project reports");return path;
    }
    public static void Run(){try{Validate();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    // Clean cold batches can start with no SceneManager setup at all. Establish
    // the authoritative saved scene before Validate snapshots its restorable
    // baseline, while retaining every original Validate guard and cleanup check.
    public static void RunFromSavedScene()
    {
        try
        {
            NeonMapEditorProjectGuard.Require();Need(Application.isBatchMode&&!Application.isPlaying,"Explicit cold-batch bootstrap only");
            for(int i=0;i<SceneManager.sceneCount;i++)Need(!SceneManager.GetSceneAt(i).isDirty,"Dirty scene prevents saved-scene bootstrap");
            EditorSceneManager.OpenScene(World,OpenSceneMode.Single);Run();
        }
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void Validate()
    {
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),output=Output()};SceneSetup[] scenes=null;bool changed=false,blank=false,force=NeonExactRoadWorld.AuditForce;
        float rain=Shader.GetGlobalFloat("_NeonWeatherRain");object maskBefore=Field(typeof(NeonMapGrassMask),"shared").GetValue(null);
        var oldObserver=NeonInstancedGrass.EditorNativeLawnSubmissionObserver;GameObject owner=null;NeonInstancedGrass grass=null;Camera camera=null;
        try
        {
            NeonMapEditorProjectGuard.Require();Need(!Application.isPlaying,"Editor-only explicit fixture required");Need(oldObserver==null,"Existing submission observer must not be disturbed");
            Need(SystemInfo.supportsInstancing&&SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"Actual native instanced graphics API required; do not use -nographics");
            Need(UObject.FindObjectsByType<NeonInstancedGrass>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length==0,"Live grass instance must not be disturbed");
            Need(((IDictionary)Field(typeof(NeonMapGrassSurface),"owners").GetValue(null)).Count==0&&((IDictionary)Field(typeof(NeonMapGrassSurface),"groups").GetValue(null)).Count==0,"Existing live terrain registrations must not be disturbed");
            scenes=EditorSceneManager.GetSceneManagerSetup();Need(scenes.Length>0,"Restorable initial scene setup required");
            for(int i=0;i<SceneManager.sceneCount;i++)Need(!SceneManager.GetSceneAt(i).isDirty,"Dirty source scene: nothing opened");
            foreach(var s in scenes){if(string.IsNullOrEmpty(s.path)){Need(scenes.Length==1&&s.isLoaded&&s.isActive&&SceneManager.GetActiveScene().rootCount==0,"Only clean empty untitled scene may be restored");blank=true;}else Pin(report,s.path);}
            report.runtimeSha256=HashFile(Runtime);report.shaderSha256=HashFile(ShaderPath);
            Need(report.runtimeSha256==ExpectedRuntime&&report.shaderSha256==ExpectedShader,"Exact reviewed runtime and unchanged shader required");
            Need(Array.IndexOf(Environment.GetCommandLineArgs(),NeonMapWorldQaIsolation.Flag)<0&&!NeonMapWorldQaIsolation.Requested&&!NeonMapWorldQaIsolation.Active,"Unflagged physical lawn fixture required; opt-in isolation is a separate diagnostic");
            Need(HashFile(ObserverRuntime)==ExpectedObserver,"Exact reviewed inactive observer required");Pin(report,ObserverRuntime);
            Pin(report,Runtime);Pin(report,ShaderPath);Pin(report,"Assets/Scripts/OpenWorld/NeonMapGrassSurface.cs");Pin(report,"Assets/Resources/NeonMap/MasterPlan.txt");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);changed=true;
            Need(((IDictionary)Field(typeof(NeonMapGrassSurface),"owners").GetValue(null)).Count==0&&((IDictionary)Field(typeof(NeonMapGrassSurface),"groups").GetValue(null)).Count==0,"Existing terrain registrations must not be disturbed");
            NeonExactRoadWorld.AuditForce=true;NeonMapUrbanLayout.Prepare();Need(NeonMapRebuildMode.Enabled,"Actual map mode required");
            var frontage=Resources.Load<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.ResourcePath);PinAsset(report,frontage);
            foreach(var tile in frontage.tiles)foreach(var source in new[]{tile.paving,tile.edging,tile.paint})if(source!=null)PinAsset(report,source);
            PinAsset(report,Resources.Load<NeonMapBuildingVariantsBank>(NeonMapBuildingVariantsBank.ResourcePath));
            PinAsset(report,Resources.Load<TextAsset>("NeonMap/UrbanLayout"));
            owner=new GameObject("Owned actual native lawn far-fade proof");
            var targets=new[]{new Vector2(-1500,500),new Vector2(400,-1800),new Vector2(200,200)};
            foreach(var cell in targets.Select(NeonMapGrassSurface.RawCell).Distinct())
            {
                var chunk=new GameObject("Unchanged native terrain/roads "+cell);chunk.transform.SetParent(owner.transform,false);
                Drain(NeonExactMapTerrain.BuildChunk(chunk.transform,cell.x,cell.y,true));Drain(NeonExactRoadWorld.Build(chunk.transform,cell.x,cell.y));
            }
            Physics.SyncTransforms();grass=owner.AddComponent<NeonInstancedGrass>();if(Get(grass,"block")==null)Method("Awake").Invoke(grass,null);Method("Start").Invoke(grass,null);
            var mesh=(Mesh)Get(grass,"swardCanopy");var material=(Material)Get(grass,"nativeLawnCanopyMaterial");
            Need(mesh==Resources.Load<Mesh>("NeonNature/SwardCanopy")&&material!=null&&material.shader==Resources.Load<Material>("NeonNature/SwardCanopy").shader,"Actual source mesh and native material clone required");
            PinAsset(report,mesh);PinAsset(report,Resources.Load<Material>("NeonNature/SwardCanopy"));PinAsset(report,Resources.Load<Mesh>("NeonNature/Plant5"));PinAsset(report,Resources.Load<Material>("NeonNature/Plant5"));
            Need(mesh.isReadable&&mesh.GetIndexCount(0)==24&&material.enableInstancing,"Actual8-triangle instanced canopy source missing");
            var mask=(NeonMapGrassMask)Get(grass,"nativeMask");var patches=ReadOriginalPatches(report,grass,targets,mask);
            Need(patches.Count>=4&&report.originalSourceRoots>0&&report.originalFarRoots>0,"Original native lawn corpus is vacuous");
            var cameraObject=new GameObject("Owned native lawn fixture camera");cameraObject.transform.SetParent(owner.transform,false);camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=100;camera.aspect=16f/9;camera.nearClipPlane=.01f;camera.farClipPlane=250;
            Need(camera.cameraType==CameraType.Game&&!NeonWorldLoading.SuppressCameraRendering(camera),"Production Game-camera draw must not be suppressed");
            foreach(var target in targets)
            {
                camera.transform.SetPositionAndRotation(new Vector3(target.x,NeonExactMapTerrain.SurfaceHeight(target.x,target.y)+2.6f,target.y-20),Quaternion.LookRotation(new Vector3(0,-.15f,1)));
                Shader.SetGlobalFloat("_NeonWeatherRain",0);var off=Draw(grass,camera,mesh,material,false);var on=Draw(grass,camera,mesh,material,true);
                Compare(report,grass,mesh,material,camera,off,on,"actual native camera "+target,"original placement full Draw",NeonInstancedGrass.MaximumNativeLawnFar);report.actualDrawCases++;
            }
            Need(report.totalRemovedInstances>0,"Actual Draw proof is vacuous: no fully faded actual far source instance removed");
            // Small explicit caps exercise the same production method's admission
            // order on genuine original matrices; no roots are invented/repeated.
            var values=patches.SelectMany(p=>Flatten((Matrix4x4[][])Get(p.patch,"lawnFar"))).ToArray();
            camera.transform.SetPositionAndRotation(new Vector3(targets[0].x,NeonExactMapTerrain.SurfaceHeight(targets[0].x,targets[0].y)+2.6f,targets[0].y-20),Quaternion.LookRotation(new Vector3(0,-.15f,1)));
            foreach(int cap in new[]{1,7,17,NeonInstancedGrass.MaximumNativeLawnFar})
            {
                var off=DrawFar(grass,camera,mesh,material,values,cap,false);var on=DrawFar(grass,camera,mesh,material,values,cap,true);
                var expected=OriginalAdmission(values,camera,cap);if(cap<=17)Need(expected.Count==cap,"Small-cap control is vacuous: insufficient actual accepted source matrices");Need(MatricesEqual(off.far,expected),"OFF differs from original distance/frustum/first-cap admission");
                Compare(report,grass,mesh,material,camera,off,on,"actual root cap "+cap,"original matrix private submission path",cap);report.capOrderCases++;
            }
            RecheckOriginalPatches(report,grass,patches,mask);
            BoundaryCases(report,grass,mesh,material);FailOpenCases(report,grass,material);
            Need(report.affineBoundaryCases>50&&report.failOpenCases>=6&&report.actualDrawCases==3&&report.capOrderCases==4,"Native case corpus incomplete");report.completed=true;
        }
        catch(Exception e){report.error=(e is TargetInvocationException t&&t.InnerException!=null?t.InnerException:e).ToString();report.failures.Add(report.error);throw;}
        finally
        {
            try
            {
                NeonInstancedGrass.EditorNativeLawnSubmissionObserver=oldObserver;Shader.SetGlobalFloat("_NeonWeatherRain",rain);
                if(grass!=null)
                {
                    foreach(string name in new[]{"nativeLawnNearMaterial","nativeLawnCanopyMaterial"}){var m=(Material)Get(grass,name);if(m!=null)UObject.DestroyImmediate(m);Set(grass,name,null);}
                    Method("OnDestroy").Invoke(grass,null);
                }
                if(owner!=null)
                {
                    foreach(var tag in owner.GetComponentsInChildren<NeonMapGrassSurface>(true))typeof(NeonMapGrassSurface).GetMethod("Unregister",Hidden).Invoke(tag,null);
                    var meshes=owner.GetComponentsInChildren<MeshFilter>(true).Select(v=>v.sharedMesh).Concat(owner.GetComponentsInChildren<MeshCollider>(true).Select(v=>v.sharedMesh)).Where(v=>v!=null&&!EditorUtility.IsPersistent(v)).Distinct().ToArray();
                    UObject.DestroyImmediate(owner);foreach(var m in meshes)if(m!=null)UObject.DestroyImmediate(m);
                }
                report.cleanupCompleted=true;
            }
            catch(Exception e){report.failures.Add("Owned cleanup: "+e);}
            finally{NeonExactRoadWorld.AuditForce=force;Field(typeof(NeonMapGrassMask),"shared").SetValue(null,maskBefore);}
            try
            {
                if(changed){EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);if(!blank)EditorSceneManager.RestoreSceneManagerSetup(scenes);}
                report.sceneSetupRestored=SameScenes(scenes,EditorSceneManager.GetSceneManagerSetup());report.sourceScenesClean=true;
                for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)report.sourceScenesClean=false;
                report.stateRestored=NeonExactRoadWorld.AuditForce==force&&Shader.GetGlobalFloat("_NeonWeatherRain").Equals(rain)&&NeonInstancedGrass.EditorNativeLawnSubmissionObserver==oldObserver&&ReferenceEquals(Field(typeof(NeonMapGrassMask),"shared").GetValue(null),maskBefore)&&((IDictionary)Field(typeof(NeonMapGrassSurface),"owners").GetValue(null)).Count==0&&((IDictionary)Field(typeof(NeonMapGrassSurface),"groups").GetValue(null)).Count==0;
                foreach(var file in report.files){file.after=HashFile(file.path);file.unchanged=file.before==file.after;}report.sourceFilesUnchanged=report.files.Count>0&&report.files.All(v=>v.unchanged);
            }
            catch(Exception e){report.failures.Add("Restoration verification: "+e);}
            report.passed=report.completed&&report.cleanupCompleted&&report.sceneSetupRestored&&report.sourceScenesClean&&report.stateRestored&&report.sourceFilesUnchanged&&report.failures.Count==0;
            report.finishedUtc=DateTime.UtcNow.ToString("o");Directory.CreateDirectory(Path.GetDirectoryName(report.output));File.WriteAllText(report.output,JsonUtility.ToJson(report,true));
            if(!report.passed&&string.IsNullOrEmpty(report.error))throw new InvalidOperationException("Native lawn proof/restoration incomplete: "+report.output);
        }
    }
    static Array SampleGrid(NeonInstancedGrass grass,Vector2Int key)
    {
        var sample=Method("Sample");var grid=Array.CreateInstance(sample.ReturnType,81);
        for(int i=0;i<81;i++)grid.SetValue(sample.Invoke(grass,new object[]{key.x*16+(i%9)*2f,key.y*16+(i/9)*2f}),i);
        Method("PrepareSurfaceGeometry").Invoke(grass,new object[]{grid});
        foreach(var surface in grid){var geometry=Get(surface,"geometry");if(geometry!=null&&Get(geometry,"preparation") is Task task)task.GetAwaiter().GetResult();}return grid;
    }
    static object Populate(NeonInstancedGrass grass,Vector2Int key,Array grid,NeonMapGrassMask mask)=>Method("Populate").Invoke(null,new object[]{key,grid,true,true,mask,(float[])Get(grass,"nativeRadius"),(float[])Get(grass,"nativeHeight")});
    static string GridHash(Array grid)
    {
        using(var bytes=new MemoryStream())using(var writer=new BinaryWriter(bytes)){foreach(var s in grid){writer.Write((bool)Get(s,"valid"));writer.Write((bool)Get(s,"native"));writer.Write((byte)Get(s,"cover"));writer.Write((float)Get(s,"height"));var n=(Vector3)Get(s,"normal");writer.Write(n.x);writer.Write(n.y);writer.Write(n.z);writer.Write((ulong)Get(s,"sourceId"));writer.Write((int)Get(s,"triangle"));}writer.Flush();return Hash(bytes.ToArray());}
    }
    static string PatchHash(object patch)
    {
        using(var bytes=new MemoryStream())using(var writer=new BinaryWriter(bytes))
        {
            void Write(Matrix4x4[][] values){writer.Write(values==null?-1:values.Length);if(values!=null)foreach(var batch in values){writer.Write(batch.Length);foreach(var m in batch)for(int i=0;i<16;i++)writer.Write(m[i]);}}
            foreach(var values in (Matrix4x4[][][])Get(patch,"plants"))Write(values);Write((Matrix4x4[][])Get(patch,"distant"));Write((Matrix4x4[][])Get(patch,"lawnMiddle"));Write((Matrix4x4[][])Get(patch,"lawnFar"));
            writer.Write((bool)Get(patch,"nativeLawn"));writer.Write((bool)Get(patch,"lawn"));writer.Write((long)Get(patch,"bytes"));writer.Flush();return Hash(bytes.ToArray());
        }
    }
    static List<OriginalPatch> ReadOriginalPatches(Report report,NeonInstancedGrass grass,Vector2[] targets,NeonMapGrassMask mask)
    {
        var result=new List<OriginalPatch>();var cache=(IDictionary)Get(grass,"patches");
        foreach(var target in targets)
        {
            int found=0;var centre=new Vector2Int(Mathf.FloorToInt(target.x/16),Mathf.FloorToInt(target.y/16));
            for(int z=-4;z<=4;z++)for(int x=-4;x<=4;x++)
            {
                if(found>=40)continue;var key=centre+new Vector2Int(x,z);var owners=new List<Transform>();
                if(!NeonMapGrassSurface.TileOwners(new Rect(key.x*16-.65f,key.y*16-.65f,17.3f,17.3f),out var actualOwner,owners))continue;
                var grid=SampleGrid(grass,key);var patch=Populate(grass,key,grid,mask);if(!(bool)Get(patch,"nativeLawn")||!Flatten((Matrix4x4[][])Get(patch,"lawnFar")).Any())continue;
                Set(patch,"owner",actualOwner);Set(patch,"sourceOwners",owners.ToArray());cache.Add(key,patch);found++;
                var proof=new PatchProof{x=key.x,z=key.y,before=PatchHash(patch),gridBefore=GridHash(grid),sourceRoots=Flatten(((Matrix4x4[][][])Get(patch,"plants"))[5]).Count(),farRoots=Flatten((Matrix4x4[][])Get(patch,"lawnFar")).Count()};
                report.patches.Add(proof);report.originalSourceRoots+=proof.sourceRoots;report.originalFarRoots+=proof.farRoots;result.Add(new OriginalPatch{key=key,grid=grid,patch=patch,proof=proof});ValidateMasks(grass,patch,mask);
            }
        }
        report.originalPatches=result.Count;return result;
    }
    static void ValidateMasks(NeonInstancedGrass grass,object patch,NeonMapGrassMask mask)
    {
        var radii=(float[])Get(grass,"nativeRadius");var heights=(float[])Get(grass,"nativeHeight");var species=(Matrix4x4[][][])Get(patch,"plants");var roots=new HashSet<Vector3>(Flatten(species[5]).Select(m=>new Vector3(m.m03,m.m13,m.m23)));
        void Check(Matrix4x4 m,int s){float extent=radii[s]*((Vector3)m.GetColumn(0)).magnitude+heights[s]*Mathf.Sqrt(m.m01*m.m01+m.m21*m.m21)+.55f;Need(mask.Clear(new Vector2(m.m03,m.m23),extent)&&NeonMapGrassSurface.ContainsPhysicalBounds(new Rect(m.m03-extent,m.m23-extent,extent*2,extent*2)),"Original source matrix escaped unchanged mask/domain");}
        for(int s=0;s<species.Length;s++)foreach(var m in Flatten(species[s]))Check(m,s);
        foreach(string name in new[]{"lawnMiddle","lawnFar"})foreach(var m in Flatten((Matrix4x4[][])Get(patch,name))){Need(roots.Contains(new Vector3(m.m03,m.m13,m.m23)),"LOD shifted an original source root");Check(m,5);}
    }
    static void RecheckOriginalPatches(Report report,NeonInstancedGrass grass,List<OriginalPatch> patches,NeonMapGrassMask mask)
    {
        foreach(var p in patches){var grid=SampleGrid(grass,p.key);var rebuilt=Populate(grass,p.key,grid,mask);p.proof.after=PatchHash(rebuilt);p.proof.gridAfter=GridHash(grid);p.proof.originalMatricesAndMasksUnchanged=p.proof.before==p.proof.after&&p.proof.gridBefore==p.proof.gridAfter&&PatchHash(p.patch)==p.proof.before;Need(p.proof.originalMatricesAndMasksUnchanged,"Culling changed original sampling/population/LOD matrices");ValidateMasks(grass,rebuilt,mask);}
    }
    static Capture Observe(NeonInstancedGrass grass,Mesh mesh,Material material,Action draw)
    {
        var capture=new Capture();var previous=NeonInstancedGrass.EditorNativeLawnSubmissionObserver;Need(previous==null,"Fixture capture already active");
        try{NeonInstancedGrass.EditorNativeLawnSubmissionObserver=(m,mat,values,count,fade,camera)=>{for(int i=0;i<count;i++){var sent=new Sent{mesh=m,material=mat,matrix=values[i],fade=fade};capture.all.Add(sent);if(IsFar(sent,mesh,material))capture.far.Add(values[i]);}};draw();}
        finally{NeonInstancedGrass.EditorNativeLawnSubmissionObserver=previous;}
        capture.actual=grass.NativeLawnFarInstances;capture.budget=grass.NativeLawnFarBudgetInstances;capture.culled=grass.NativeLawnFarFadeCulledInstances;capture.triangles=grass.NativeLawnTriangles;capture.culledTriangles=grass.NativeLawnFarFadeCulledTriangles;return capture;
    }
    static Capture Draw(NeonInstancedGrass grass,Camera camera,Mesh mesh,Material material,bool enabled)
    {
        Set(grass,"nativeLawnFarFadeCullEnabled",enabled);var c=Observe(grass,mesh,material,()=>Method("Draw").Invoke(grass,new object[]{default(ScriptableRenderContext),camera}));
        Need(c.actual==c.far.Count,"Public actual far counter differs from real API submissions");return c;
    }
    static Capture DrawFar(NeonInstancedGrass grass,Camera camera,Mesh mesh,Material material,Matrix4x4[] values,int cap,bool enabled)
    {
        Set(grass,"nativeLawnFarFadeCullEnabled",enabled);Method("PrepareNativeLawnFarFadeCull").Invoke(grass,null);GeometryUtility.CalculateFrustumPlanes(camera,(Plane[])Get(grass,"planes"));
        Set(grass,"nativeLawnFarBudgetUsed",0);SetAuto(grass,"NativeLawnFarFadeCulledInstances",0);SetAuto(grass,"NativeLawnFarFadeCulledTriangles",0L);SetAuto(grass,"NativeLawnTriangles",0L);
        var batch=Activator.CreateInstance(typeof(NeonInstancedGrass).GetNestedType("InstanceDrawBatch",BindingFlags.NonPublic),true);object[] args={mesh,material,new[]{values},FarFade,camera,108f,batch,cap,0,true};
        var capture=Observe(grass,mesh,material,()=>{Method("RenderNativeLawn").Invoke(grass,args);Method("Flush").Invoke(grass,new object[]{mesh,material,FarFade,false,camera,batch,0f});});
        capture.actual=(int)args[8];Need(capture.actual==capture.far.Count,"Private submission ref count differs from actual API arrays");return capture;
    }
    static List<Matrix4x4> OriginalAdmission(Matrix4x4[] values,Camera camera,int cap)
    {
        var result=new List<Matrix4x4>();var eye=camera.transform.position;var planes=GeometryUtility.CalculateFrustumPlanes(camera);
        foreach(var m in values){float x=m.m03-eye.x,z=m.m23-eye.z;if(x*x+z*z>108f*108f)continue;var c=new Vector3(m.m03,m.m13+.25f,m.m23);if(planes.Any(p=>Vector3.Dot(p.normal,c)+p.distance < -2.4f))continue;if(result.Count>=cap)break;result.Add(m);}return result;
    }
    static bool Classified(NeonInstancedGrass grass,Matrix4x4 m,Vector3 eye)=>(bool)Method("NativeLawnFarFullyFaded").Invoke(grass,new object[]{m,eye,FarFade});
    static bool CompleteActualEnvelopeInside(Mesh mesh,Matrix4x4 matrix,Vector3 eye,float wind)
    {
        var points=new List<Vector3>(mesh.vertices);var b=mesh.bounds;for(int i=0;i<8;i++)points.Add(new Vector3((i&1)==0?b.min.x:b.max.x,(i&2)==0?b.min.y:b.max.y,(i&4)==0?b.min.z:b.max.z));
        foreach(var v in points)foreach(float wave in new[]{-1.24f,1.24f})foreach(float rain in new[]{0f,1f})
        {var p=matrix.MultiplyPoint3x4(v);float offset=wave*wind*(1+.55f*rain);p.x+=offset;p.z+=offset*.4f;double dx=(double)p.x-eye.x,dz=(double)p.z-eye.z;if(dx*dx+dz*dz>=28*28)return false;}return true;
    }
    static void Compare(Report report,NeonInstancedGrass grass,Mesh mesh,Material material,Camera camera,Capture off,Capture on,string name,string kind,int maximum)
    {
        var expected=off.far.Where(m=>!Classified(grass,m,camera.transform.position)).ToList();var removed=off.far.Where(m=>Classified(grass,m,camera.transform.position)).ToList();
        Need(MatricesEqual(on.far,expected),"Actual API matrix/order differs beyond wholly faded cards: "+name);Need(removed.All(m=>CompleteActualEnvelopeInside(mesh,m,camera.transform.position,material.GetFloat("_Wind"))),"Removed actual source vertex/wind envelope reaches fade boundary");
        Need(off.culled==0&&off.actual==off.budget&&on.actual+on.culled==on.budget&&off.budget==on.budget&&on.culled==removed.Count,"Actual submissions/budget/removed accounting differs");
        Need(off.triangles-on.triangles==on.culledTriangles&&on.culledTriangles==removed.Count*(long)mesh.GetIndexCount(0)/3,"Actual source triangle subtraction differs");
        var a=off.all.Where(s=>!IsFar(s,mesh,material)).ToArray();var b=on.all.Where(s=>!IsFar(s,mesh,material)).ToArray();Need(a.Length==b.Length&&!a.Where((s,i)=>s.mesh!=b[i].mesh||s.material!=b[i].material||!s.fade.Equals(b[i].fade)||!MatrixBits(s.matrix,b[i].matrix)).Any(),"Nonfar API submissions changed");
        report.cases.Add(new Case{name=name,kind=kind,maximum=maximum,offActualSubmissions=off.actual,onActualSubmissions=on.actual,offBudget=off.budget,onBudget=on.budget,culledInstances=on.culled,offTriangles=off.triangles,onTriangles=on.triangles,culledTriangles=on.culledTriangles,exactApiMembership=true,completeSourceEnvelopeInside=true,passed=true});report.totalRemovedInstances+=removed.Count;
    }
    static void BoundaryCases(Report report,NeonInstancedGrass grass,Mesh mesh,Material material)
    {
        Set(grass,"nativeLawnFarFadeCullEnabled",true);int removed=0,retained=0;
        foreach(float rain in new[]{0f,1f})foreach(var scale in new[]{new Vector3(1,1,1),new Vector3(3.2f,1,3.2f),new Vector3(-3.2f,2,.8f)})foreach(var angles in new[]{Vector3.zero,new Vector3(47,71,-31)})foreach(float distance in new[]{2f,24f,27.8f,28f,28.001f})
        {
            Shader.SetGlobalFloat("_NeonWeatherRain",rain);Method("PrepareNativeLawnFarFadeCull").Invoke(grass,null);Need(grass.NativeLawnFarFadeCullReady,"Actual clone unexpectedly ineligible");
            var eye=new Vector3(4300,20,-3200);var matrix=Matrix4x4.TRS(eye+Vector3.right*distance,Quaternion.Euler(angles),scale);bool culled=Classified(grass,matrix,eye),inside=CompleteActualEnvelopeInside(mesh,matrix,eye,material.GetFloat("_Wind"));
            Need(!culled||inside,"Production classifier clipped actual transformed source/wind geometry");if(distance>=27.8f&&scale==new Vector3(3.2f,1,3.2f)&&angles==Vector3.zero)Need(!culled,"Root-only boundary clipping regression");
            if(culled)removed++;else retained++;report.cases.Add(new Case{name="affine d="+distance+" scale="+scale+" angles="+angles+" rain="+rain,kind="controlled actual-source affine classifier",culled=culled,completeSourceEnvelopeInside=inside,passed=true});report.affineBoundaryCases++;
        }
        Need(removed>0&&retained>0,"Classifier corpus must contain both decisions");
    }
    static void FailOpenCases(Report report,NeonInstancedGrass grass,Material material)
    {
        var shader=material.shader;float wind=material.GetFloat("_Wind"),root=material.GetFloat("_RootFade"),lawn=material.GetFloat("_Lawn");var matrix=Matrix4x4.TRS(Vector3.right*2,Quaternion.identity,Vector3.one);
        void Check(string name,Action change)
        {
            material.shader=shader;material.SetFloat("_Wind",wind);material.SetFloat("_RootFade",root);material.SetFloat("_Lawn",lawn);Shader.SetGlobalFloat("_NeonWeatherRain",0);Set(grass,"nativeLawnFarFadeCullEnabled",true);change();Method("PrepareNativeLawnFarFadeCull").Invoke(grass,null);
            Need(!grass.NativeLawnFarFadeCullReady&&!Classified(grass,matrix,Vector3.zero),"Unknown state did not fail open: "+name);report.cases.Add(new Case{name=name,kind="actual private prepare/classifier fail-open",passed=true});report.failOpenCases++;
        }
        try
        {
            Check("protected OFF state",()=>Set(grass,"nativeLawnFarFadeCullEnabled",false));Check("root fade differs",()=>material.SetFloat("_RootFade",.5f));Check("lawn mode differs",()=>material.SetFloat("_Lawn",1));
            Check("nonfinite material wind",()=>material.SetFloat("_Wind",float.NaN));Check("nonfinite global rain",()=>Shader.SetGlobalFloat("_NeonWeatherRain",float.PositiveInfinity));Check("rain outside authored bound",()=>Shader.SetGlobalFloat("_NeonWeatherRain",1.1f));
            Check("other actual source shader",()=>material.shader=NeonLandscapeSurface.Ground.shader);
        }
        finally{material.shader=shader;material.SetFloat("_Wind",wind);material.SetFloat("_RootFade",root);material.SetFloat("_Lawn",lawn);Shader.SetGlobalFloat("_NeonWeatherRain",0);}
    }
}
#endif
