#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UObject=UnityEngine.Object;

// Explicit native Editor control: real runtime selection, queues and draw calls
// with unchanged native recipe roots and the actual imported forest bank.
// Does not enter Play Mode, save assets, render acceptance pixels or measure FPS.
public static class NeonForestMiddleDedupValidation
{
    const string World="Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    const string Runtime="Assets/Scripts/OpenWorld/NeonForestChunk.cs";
    const string ExpectedRuntime="74e2088bca9b8fce17f6e561eb99f8e0b94314cc5d67ea83fd47f52ec9ec0841";
    const string ObserverRuntime="Assets/Scripts/OpenWorld/NeonMapWorldQaIsolation.cs";
    const string ExpectedObserver="8fb48208549729eaee16e66919ab7951474c8f0c386a4596c4fd2cbca7b712de";
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
    [Serializable] sealed class SceneState{public string path;public bool isLoaded,isActive;}
    [Serializable] sealed class FileProof{public string path,before,after;public bool unchanged;}
    [Serializable] sealed class RootProof{public int chunkX,chunkZ,cellIndex,species;public string speciesName;public Vector3 position;public float height,width,yaw;public long nearTriangles,middleTriangles;public bool nativeHigh;}
    [Serializable] sealed class Case
    {
        public string name;public bool native,nativeHigh,passed,exactMatrixMembership;
        public int species,nearMatrices,middleMatrices,photoMatrices,photoShadows,fallbackMatrices,fallbackShadows,drawCalls;
        public float detail,requestedDistance,actualDistance;
        public long modelCharge,expectedCharge,submittedTriangles,expectedSubmittedTriangles;
    }
    [Serializable] sealed class Report
    {
        public string utc,finishedUtc,error,runtimeSha256,bankAssetPath,output;
        public string scope="Native Editor runtime SelectNativeModels and Draw invocation, original native ReadCellsForEditorAudit roots, real bank meshes/materials, actual instance queue membership and source triangle charges. No synthetic meshes, no changed placements, no native pixel/Windows/FPS certification.";
        public bool passed,completed,cleanupCompleted,sceneSetupRestored,sourceScenesClean,sourceFilesUnchanged,stateRestored;
        public bool actualNativeRoots=true,actualRuntimeSelection=true,actualRuntimeDrawQueues=true,actualDrawCommands=true,WindowsRendered=false,FPSMeasured=false;
        public int nativeDedupCases,nativeHighControlCases,nonNativeControlCases;
        public List<RootProof> roots=new List<RootProof>();public List<Case> cases=new List<Case>();
        public List<FileProof> files=new List<FileProof>();public List<string> failures=new List<string>();
        public SceneState[] initialScenes;
    }
    sealed class Selected{public NeonForestChunk.Cell cell;public NeonForestLayout.Tree tree;public RootProof proof;}
    static FieldInfo Field(Type type,string name)=>type.GetField(name,Hidden)??throw new InvalidOperationException(type.Name+" field missing: "+name);
    static MethodInfo Method(string name)=>typeof(NeonForestRenderer).GetMethod(name,Hidden)??throw new InvalidOperationException("Actual forest method missing: "+name);
    static object Get(NeonForestRenderer renderer,string name)=>Field(typeof(NeonForestRenderer),name).GetValue(renderer);
    static void Need(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    static string Hash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static void Drain(IEnumerator steps){try{while(steps.MoveNext())if(steps.Current is IEnumerator nested)Drain(nested);}finally{(steps as IDisposable)?.Dispose();}}
    static long Cost(NeonForestBank.Part[] parts){Need(parts!=null&&parts.Length>0,"Actual forest source parts missing");long value=0;foreach(var p in parts){Need(p!=null&&p.mesh!=null&&p.material!=null&&p.mesh.subMeshCount==1&&p.material.enableInstancing,"Actual single-submesh instanced source missing");value+=(long)p.mesh.GetIndexCount(0)/3;}return value;}
    static bool MatrixBits(Matrix4x4 a,Matrix4x4 b){for(int i=0;i<16;i++)if(NeonExactRoadLayout.Bits(a[i])!=NeonExactRoadLayout.Bits(b[i]))return false;return true;}
    static SceneState[] SceneStates()=>EditorSceneManager.GetSceneManagerSetup().Select(s=>new SceneState{path=s.path,isLoaded=s.isLoaded,isActive=s.isActive}).ToArray();
    static bool SameScenes(SceneState[] a,SceneState[] b)=>a!=null&&b!=null&&a.Length==b.Length&&!a.Where((s,i)=>s.path!=b[i].path||s.isLoaded!=b[i].isLoaded||s.isActive!=b[i].isActive).Any();
    static void FileInput(Report report,string path){if(!report.files.Any(p=>p.path==path))report.files.Add(new FileProof{path=path,before=Hash(path)});}
    static string Output()
    {
        string project=Directory.GetParent(Application.dataPath).FullName;
        string path=Path.Combine(project,"Projektmaterial/Strassenausbau/CityCompletion20261113/Performance/Actual-Native-Forest-Dedup-Proof.json");
        var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"-neon-forest-dedup-report");if(index>=0){Need(index+1<args.Length,"Report argument missing");path=Path.GetFullPath(args[index+1]);}
        string allowed=Path.Combine(project,"Projektmaterial")+Path.DirectorySeparatorChar;Need(path.StartsWith(allowed,StringComparison.OrdinalIgnoreCase),"Report must remain inside this project's Projektmaterial");return path;
    }
    public static void Run()
    {try{Validate();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    // Explicit cold-batch bootstrap. Initial saved/empty scenes are captured by
    // Run AFTER opening the known clean world, matching the established fixture.
    public static void RunFromSavedScene()
    {
        try{NeonMapEditorProjectGuard.Require();Need(!Application.isPlaying,"Offline native control required");for(int i=0;i<SceneManager.sceneCount;i++)Need(!SceneManager.GetSceneAt(i).isDirty,"Dirty scene prevents explicit bootstrap");EditorSceneManager.OpenScene(World,OpenSceneMode.Single);Run();}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void Validate()
    {
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),output=Output()};
        SceneSetup[] setup=null;bool blank=false,changedScene=false,ownedRuntime=false;GameObject owner=null,cameraObject=null;NeonForestRenderer renderer=null;
        var chunks=(List<NeonForestChunk>)Field(typeof(NeonForestRenderer),"chunks").GetValue(null);
        var statics=new Dictionary<FieldInfo,object>();
        bool previousForce=NeonExactRoadWorld.AuditForce,previousHidden=NeonForestRenderer.HideForBenchmark;float previousDetail=NeonNaturePresentation.DetailScale;
        var mapState=new NumericalMapState();
        try
        {
            NeonMapEditorProjectGuard.Require();Need(!Application.isPlaying,"Offline native control required");
            Need(Field(typeof(NeonForestRenderer),"active").GetValue(null)==null&&chunks.Count==0,"Existing live forest renderer/chunks must not be disturbed");
            Need(!(bool)Field(typeof(NeonPerformanceQa),"<HideVegetation>k__BackingField").GetValue(null),"Hidden-vegetation diagnostic is not this fixture");
            report.runtimeSha256=Hash(Runtime);Need(report.runtimeSha256==ExpectedRuntime,"Install the exact reviewed dedup runtime before this fixture");
            Need(Array.IndexOf(Environment.GetCommandLineArgs(),NeonMapWorldQaIsolation.Flag)<0&&!NeonMapWorldQaIsolation.Requested&&!NeonMapWorldQaIsolation.Active,"Unflagged physical forest fixture required; opt-in isolation is a separate diagnostic");
            Need(Hash(ObserverRuntime)==ExpectedObserver,"Exact reviewed inactive observer required");FileInput(report,ObserverRuntime);
            setup=EditorSceneManager.GetSceneManagerSetup();report.initialScenes=SceneStates();Need(setup.Length>0,"Restorable initial scenes required");
            for(int i=0;i<SceneManager.sceneCount;i++)Need(!SceneManager.GetSceneAt(i).isDirty,"Unsaved scene changes: nothing opened");
            foreach(var s in setup)
            {
                if(string.IsNullOrEmpty(s.path)){var active=SceneManager.GetActiveScene();Need(setup.Length==1&&s.isActive&&s.isLoaded&&active.rootCount==0&&!active.isDirty,"Only a clean empty untitled scene can be reconstructed");blank=true;}
                else FileInput(report,s.path);
            }
            FileInput(report,World);FileInput(report,Runtime);
            foreach(string name in new[]{"VisibleTrees","VisibleNettles","VisibleWildflowers","DrawCalls","Triangles","CpuMs","NativeModelTriangles","NativeModelTrees","NativeBillboardFallbackTrees"}){var f=Field(typeof(NeonForestRenderer),"<"+name+">k__BackingField");statics.Add(f,f.GetValue(null));}
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);changedScene=true;
            var nonNativeScene=SceneManager.GetActiveScene();var nativeScene=EditorSceneManager.OpenScene(World,OpenSceneMode.Additive);
            NeonExactRoadWorld.AuditForce=true;NeonForestRenderer.HideForBenchmark=false;Need(NeonMapRebuildMode.Enabled,"Exact native mode failed");NeonMapUrbanLayout.Prepare();
            var bank=Resources.Load<NeonForestBank>("NeonForest/Bank");Need(bank!=null&&bank.species!=null&&bank.species.Length==3,"Actual three-species forest bank missing");
            report.bankAssetPath=AssetDatabase.GetAssetPath(bank);FileInput(report,report.bankAssetPath);
            var selected=ReadActualRoots(bank);Need(selected.Length==2,"Both actual native controls required");foreach(var s in selected)report.roots.Add(s.proof);
            foreach(var s in selected)foreach(var part in bank.species[s.tree.species].near.Concat(bank.species[s.tree.species].middle))FileInput(report,AssetDatabase.GetAssetPath(part.mesh));
            owner=new GameObject("Owned actual forest dedup control");SceneManager.MoveGameObjectToScene(owner,nativeScene);
            ownedRuntime=true;renderer=owner.AddComponent<NeonForestRenderer>();if(Get(renderer,"block")==null)Method("Awake").Invoke(renderer,null);
            var chunkObject=new GameObject("Unchanged native recipe root subset");chunkObject.transform.SetParent(owner.transform,false);var chunk=chunkObject.AddComponent<NeonForestChunk>();chunk.bank=bank;chunks.Add(chunk);
            cameraObject=new GameObject("Owned forest boundary camera");SceneManager.MoveGameObjectToScene(cameraObject,nativeScene);cameraObject.transform.SetParent(owner.transform,false);var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=60;camera.aspect=16f/9;camera.nearClipPlane=.01f;camera.farClipPlane=1200;
            foreach(var choice in selected)foreach(float detail in new[]{.5f,1f,1.5f})
            {
                NeonNaturePresentation.DetailScale=detail;
                var distances=new List<float>{2,12.5f*detail,57.5f*detail};
                foreach(float boundary in new[]{10*detail-.25f,10*detail,15*detail,15*detail+.25f,50*detail,65*detail,65*detail+.25f})foreach(float delta in new[]{-.02f,0,.02f})distances.Add(boundary+delta);
                foreach(float distance in distances)Exercise(report,renderer,chunk,camera,choice,bank,detail,distance,true);
            }
            // Same real fir root and bank, but the camera's scene is genuinely
            // nonnative. The actual Draw method chooses its original branch.
            cameraObject.transform.SetParent(null,false);SceneManager.MoveGameObjectToScene(cameraObject,nonNativeScene);
            var fir=selected.First(s=>!s.proof.nativeHigh);
            foreach(float detail in new[]{.5f,1f,1.5f}){NeonNaturePresentation.DetailScale=detail;foreach(float boundary in new[]{10,12,15,18,24,34})foreach(float delta in new[]{-.02f,0,.02f})Exercise(report,renderer,chunk,camera,fir,bank,detail,boundary*detail+delta,false);}
            UObject.DestroyImmediate(cameraObject);
            Need(report.nativeDedupCases==72&&report.nativeHighControlCases==72&&report.nonNativeControlCases==54&&report.cases.Count==198&&report.cases.All(c=>c.passed),"Actual runtime boundary/control corpus incomplete");report.completed=true;
        }
        catch(Exception e){report.error=(e is TargetInvocationException invoke&&invoke.InnerException!=null?invoke.InnerException:e).ToString();report.failures.Add(report.error);throw;}
        finally
        {
            bool cleaned=true;
            try{if(renderer!=null)Method("OnDestroy").Invoke(renderer,null);if(cameraObject!=null)UObject.DestroyImmediate(cameraObject);if(owner!=null)UObject.DestroyImmediate(owner);if(ownedRuntime)chunks.Clear();mapState.Restore();report.cleanupCompleted=true;}
            catch(Exception e){cleaned=false;report.failures.Add("Owned cleanup: "+e);}
            finally{NeonExactRoadWorld.AuditForce=previousForce;NeonForestRenderer.HideForBenchmark=previousHidden;NeonNaturePresentation.DetailScale=previousDetail;foreach(var s in statics)s.Key.SetValue(null,s.Value);}
            try
            {
                if(changedScene){EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);if(!blank)EditorSceneManager.RestoreSceneManagerSetup(setup);}
                report.sceneSetupRestored=setup!=null&&SameScenes(report.initialScenes,SceneStates());
                report.sourceScenesClean=true;for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)report.sourceScenesClean=false;
                report.stateRestored=NeonExactRoadWorld.AuditForce==previousForce&&NeonForestRenderer.HideForBenchmark==previousHidden&&NeonNaturePresentation.DetailScale==previousDetail&&chunks.Count==0&&Field(typeof(NeonForestRenderer),"active").GetValue(null)==null&&statics.All(s=>Equals(s.Key.GetValue(null),s.Value));
                foreach(var f in report.files){f.after=Hash(f.path);f.unchanged=f.before==f.after;}report.sourceFilesUnchanged=report.files.Count>0&&report.files.All(f=>f.unchanged);
                if(!report.sceneSetupRestored||!report.sourceScenesClean||!report.stateRestored||!report.sourceFilesUnchanged)report.failures.Add("Scene/state/source restoration check failed");
            }
            catch(Exception e){report.failures.Add("Restoration verification: "+e);}
            report.passed=report.completed&&cleaned&&report.cleanupCompleted&&report.sceneSetupRestored&&report.sourceScenesClean&&report.stateRestored&&report.sourceFilesUnchanged&&report.failures.Count==0;report.finishedUtc=DateTime.UtcNow.ToString("o");Directory.CreateDirectory(Path.GetDirectoryName(report.output));File.WriteAllText(report.output,JsonUtility.ToJson(report,true));
            if(!report.passed&&string.IsNullOrEmpty(report.error))throw new InvalidOperationException("Actual forest dedup fixture or its restoration failed; see "+report.output);
        }
    }
    static Selected[] ReadActualRoots(NeonForestBank bank)
    {
        Selected fir=null,high=null;
        foreach(var key in new[]{new Vector2Int(9,7),new Vector2Int(6,7),new Vector2Int(3,7)})
        {
            Need(NeonWorldBounds.StreamsChunk(key.x,key.y),"Control must be in an original streamed chunk");NeonForestChunk.Cell[] cells=null;Drain(NeonMapVegetation.ReadCellsForEditorAudit(key.x,key.y,value=>cells=value));Need(cells!=null,"Actual native recipe missing");
            for(int i=0;i<cells.Length;i++)foreach(var tree in cells[i].trees)
            {
                int species=tree.species;long near=Cost(bank.species[species].near),middle=Cost(bank.species[species].middle);bool realHigh=species!=1&&near<=65000;
                if(middle<=0||middle>NeonForestRenderer.MaximumNativeModelTriangles||NeonVegetationReservations.Occupies(tree.position.x,tree.position.z,7))continue;
                if((realHigh&&high!=null)||(!realHigh&&fir!=null))continue;
                var item=new Selected{cell=cells[i],tree=tree,proof=new RootProof{chunkX=key.x,chunkZ=key.y,cellIndex=i,species=species,speciesName=bank.species[species].name,position=tree.position,height=tree.height,width=tree.width,yaw=tree.yaw,nearTriangles=near,middleTriangles=middle,nativeHigh=realHigh}};
                if(realHigh)high=item;else fir=item;if(fir!=null&&high!=null)return new[]{fir,high};
            }
        }
        throw new InvalidOperationException("Actual unchanged native fir and distinct-near roots not found; no invented fixture root permitted");
    }
    static void Exercise(Report report,NeonForestRenderer renderer,NeonForestChunk chunk,Camera camera,Selected source,NeonForestBank bank,float detail,float requested,bool native)
    {
        var tree=source.tree;int species=tree.species;var c=new Case{name=(native?source.proof.nativeHigh?"native distinct near":"native identical middle":"nonnative original control")+" d="+requested.ToString("R")+" detail="+detail.ToString("R"),native=native,nativeHigh=source.proof.nativeHigh,species=species,detail=detail,requestedDistance=requested};report.cases.Add(c);
        chunk.cells=new[]{new NeonForestChunk.Cell{bounds=source.cell.bounds,trees=new[]{tree},shrubs=Array.Empty<Matrix4x4>(),ferns=Array.Empty<Matrix4x4>(),nettles=Array.Empty<Matrix4x4>(),wildflowers=Array.Empty<Matrix4x4>()}};
        camera.transform.position=tree.position+new Vector3(0,tree.height*.5f,-requested);camera.transform.rotation=Quaternion.identity;c.actualDistance=Mathf.Abs(camera.transform.position.z-tree.position.z);Need(Mathf.Abs(c.actualDistance-requested)<.002f,"Camera boundary lost native coordinate precision");
        Need(camera.cameraType==CameraType.Game&&!NeonWorldLoading.SuppressCameraRendering(camera),"Actual Game camera draw must not be suppressed");
        var near=native?new Vector4(0,0,10*detail,15*detail):new Vector4(0,0,12*detail,18*detail);var middle=native?new Vector4(10*detail,15*detail,50*detail,65*detail):new Vector4(12*detail,18*detail,24*detail,34*detail);
        long selectedCharge=0;bool selected=false;
        if(native)
        {
            GeometryUtility.CalculateFrustumPlanes(camera,(Plane[])Get(renderer,"planes"));Method("SelectNativeModels").Invoke(renderer,new object[]{camera.transform.position,near,middle});
            selectedCharge=NeonForestRenderer.NativeModelTriangles;selected=((HashSet<Vector3>)Get(renderer,"nativeModels")).Contains(tree.position);Need(((bool[])Get(renderer,"nativeHigh"))[species]==source.proof.nativeHigh,"Actual runtime source classification differs");
        }
        Method("Draw").Invoke(renderer,new object[]{default(ScriptableRenderContext),camera});
        var queues=(List<Matrix4x4>[,])Get(renderer,"trees");c.nearMatrices=queues[species,0].Count;c.middleMatrices=queues[species,1].Count;
        var shadows=(List<Matrix4x4>[,])Get(renderer,"farShadows");var fallback=(List<Matrix4x4>[,])Get(renderer,"nativeFallback");var fallbackShadows=(List<Matrix4x4>[,])Get(renderer,"nativeFallbackShadows");
        for(int view=0;view<4;view++){c.photoMatrices+=queues[species,view+2].Count;c.photoShadows+=shadows[species,view].Count;c.fallbackMatrices+=fallback[species,view].Count;c.fallbackShadows+=fallbackShadows[species,view].Count;}
        Need(NeonForestRenderer.VisibleTrees==1,"Actual source tree was not visible to runtime queue logic");
        float distance=c.actualDistance;bool admitted=native&&distance<middle.w+.25f;
        int nearCount,middleCount;
        if(native&&!source.proof.nativeHigh){nearCount=0;middleCount=admitted?1:0;c.expectedCharge=middleCount*source.proof.middleTriangles;}
        else{nearCount=(!native||admitted)&&distance<near.w+.25f?1:0;middleCount=(!native||admitted)&&distance>middle.x-.25f&&distance<middle.w+.25f?1:0;c.expectedCharge=native?nearCount*source.proof.nearTriangles+middleCount*source.proof.middleTriangles:0;}
        c.modelCharge=NeonForestRenderer.NativeModelTriangles;Need(c.nearMatrices==nearCount&&c.middleMatrices==middleCount,"Actual runtime near/middle membership differs at "+c.name);
        Need(c.modelCharge==c.expectedCharge&&c.modelCharge<=NeonForestRenderer.MaximumNativeModelTriangles,"Actual source model charge differs at "+c.name);
        if(native)Need(selected==admitted&&selectedCharge==c.modelCharge&&NeonForestRenderer.NativeModelTrees==(admitted?1:0),"Direct selection and normal Draw selection differ");
        else Need(NeonForestRenderer.NativeModelTrees==0&&NeonForestRenderer.NativeBillboardFallbackTrees==0,"Nonnative path changed model-budget state");
        c.exactMatrixMembership=true;for(int s=0;s<3;s++)for(int lod=0;lod<2;lod++)foreach(var matrix in queues[s,lod]){Need(s==species&&MatrixBits(matrix,tree.Matrix),"Queued source matrix changed an original root");}
        float farStart=native?50*detail:24*detail;int photo=distance>farStart-.25f?1:0;
        Need(c.photoMatrices==photo&&c.photoShadows==(photo==1&&distance<110?1:0)&&c.fallbackMatrices==0&&c.fallbackShadows==0,"Unchanged far/photo/fallback queue predicate differs");
        long nativeNearCost=native?(source.proof.nativeHigh?source.proof.nearTriangles:source.proof.middleTriangles):species==1?source.proof.middleTriangles:source.proof.nearTriangles;
        c.expectedSubmittedTriangles=nearCount*nativeNearCost+middleCount*source.proof.middleTriangles+(c.photoMatrices+c.photoShadows)*(long)bank.billboard.GetIndexCount(0)/3;c.submittedTriangles=NeonForestRenderer.Triangles;c.drawCalls=NeonForestRenderer.DrawCalls;
        Need(c.expectedSubmittedTriangles==c.submittedTriangles&&c.drawCalls>0,"Actual normal source draw command accounting differs");c.passed=true;
        if(!native)report.nonNativeControlCases++;else if(source.proof.nativeHigh)report.nativeHighControlCases++;else report.nativeDedupCases++;
    }
    // Only this fixture's numerical recipe-cache effects are rolled back;
    // immutable prepared source/layout caches may be initialized by normal APIs.
    sealed class NumericalMapState
    {
        readonly List<KeyValuePair<IDictionary,DictionaryEntry[]>> maps=new List<KeyValuePair<IDictionary,DictionaryEntry[]>>();readonly Vector2Int[] order;readonly bool referencesReady;
        public NumericalMapState(){foreach(string name in new[]{"cache","references"}){var map=(IDictionary)Field(typeof(NeonMapVegetation),name).GetValue(null);var copy=new DictionaryEntry[map.Count];map.CopyTo(copy,0);maps.Add(new KeyValuePair<IDictionary,DictionaryEntry[]>(map,copy));}order=((Queue<Vector2Int>)Field(typeof(NeonMapVegetation),"order").GetValue(null)).ToArray();referencesReady=(bool)Field(typeof(NeonMapVegetation),"referencesReady").GetValue(null);}
        public void Restore(){foreach(var item in maps){item.Key.Clear();foreach(var entry in item.Value)item.Key.Add(entry.Key,entry.Value);}var queue=(Queue<Vector2Int>)Field(typeof(NeonMapVegetation),"order").GetValue(null);queue.Clear();foreach(var key in order)queue.Enqueue(key);Field(typeof(NeonMapVegetation),"referencesReady").SetValue(null,referencesReady);}
    }
}
#endif
