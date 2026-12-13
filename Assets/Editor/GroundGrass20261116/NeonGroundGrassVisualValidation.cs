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
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Small, explicit Editor image fixture. Geometry, sampling, population and GPU
// submissions are the production paths. This is not a Windows or FPS acceptance.
public static class NeonGroundGrassVisualValidation
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    const string DefaultOutput = "WorldRecovery20261116/GroundGrass/Visual";
    [Serializable] sealed class Pin { public string path, before, after; public bool unchanged; }
    [Serializable] sealed class View
    {
        public string name, image, imageSha256, geometryBefore, geometryAfter;
        public Vector3 position, forward;
        public int width=1920, height=1080, patches, sourceInstances, submittedInstances, drawCalls, nearInstances, middleInstances, farInstances;
        public long nativeTriangles;
        public bool geometryUnchanged, productionCameraDrawObserved;
    }
    [Serializable] sealed class Report
    {
        public string startedUtc, finishedUtc, unity, graphicsApi, device, mapSha256, error;
        public string nativeNearMesh,nativeCanopyMesh;public int nearMeshTriangles,canopyMeshTriangles;
        public bool fineBladesWithinOriginalEnvelope;
        public bool existingCityContextIncluded;public int cityContextRenderers;
        public string scope="Native Editor images of actual map terrain/roads, existing source buildings and production sampled/populated/submitted grass at driving height. No trees, Windows driving, FPS or whole-world completion claim. Building reservations remain excluded from grass even where outside the rendered cell.";
        public bool passed, actualNativeGeometry, actualProductionGrass, WindowsTested=false, FPSMeasured=false, cleanupCompleted, sourceFilesUnchanged;
        public List<Pin> files=new List<Pin>();
        public List<View> views=new List<View>();
        public List<string> shaderErrors=new List<string>();
    }
    static void Need(bool value,string message) { if(!value) throw new InvalidOperationException(message); }
    static FieldInfo F(Type type,string name)=>type.GetField(name,Hidden)??throw new MissingFieldException(type.Name,name);
    static object Get(object target,string name)=>F(target.GetType(),name).GetValue(target);
    static void Set(object target,string name,object value)=>F(target.GetType(),name).SetValue(target,value);
    static MethodInfo Method(string name)=>typeof(NeonInstancedGrass).GetMethod(name,Hidden)??throw new MissingMethodException(name);
    static void Drain(IEnumerator work) { try { while(work.MoveNext()) if(work.Current is IEnumerator nested) Drain(nested); } finally { (work as IDisposable)?.Dispose(); } }
    static string Sha(byte[] bytes) { using(var hash=SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant(); }
    static string FileSha(string path)=>Sha(File.ReadAllBytes(path));
    static string Output()
    {
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-ground-grass-output");
        return at>=0&&at+1<args.Length?args[at+1]:DefaultOutput;
    }
    public static void Run()
    {
        try { Validate(); if(Application.isBatchMode) EditorApplication.Exit(0); }
        catch(Exception e) { Debug.LogException(e); if(Application.isBatchMode) EditorApplication.Exit(1); else throw; }
    }
    public static void Validate()
    {
        string output=Output();Directory.CreateDirectory(output);
        Need(!File.Exists(Path.Combine(output,"Native-Visual.json")),"Use a fresh output directory for this actual run");
        var report=new Report { startedUtc=DateTime.UtcNow.ToString("o"),unity=Application.unityVersion,graphicsApi=SystemInfo.graphicsDeviceType.ToString(),device=SystemInfo.graphicsDeviceName };
        SceneSetup[] setup=null;bool changed=false,blank=false;GameObject owner=null;NeonInstancedGrass grass=null;Camera camera=null;
        RenderTexture target=null;Texture2D pixels=null;
        bool force=NeonExactRoadWorld.AuditForce;float rain=Shader.GetGlobalFloat("_NeonWeatherRain");
        try
        {
            NeonMapEditorProjectGuard.Require();Need(!Application.isPlaying,"Explicit Editor-only fixture required");
            Need(SystemInfo.supportsInstancing&&SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"Actual graphics and instancing required; do not use -nographics");
            Need(Object.FindObjectsByType<NeonInstancedGrass>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length==0,"Existing live grass must not be disturbed");
            Need(((IDictionary)F(typeof(NeonMapGrassSurface),"owners").GetValue(null)).Count==0,"Existing native terrain must not be disturbed");
            setup=EditorSceneManager.GetSceneManagerSetup();
            // Fresh command-line Editor sessions legitimately have no opened
            // scene. There is no user scene to preserve in that batch-only case.
            if(setup.Length==0)
            {
                Need(Application.isBatchMode,"Only a fresh batch session may lack a saved scene setup");
                // Unity may expose an empty/default untitled scene slot even
                // though GetSceneManagerSetup is empty. A saved or dirty scene
                // would be user state and must still stop this isolated fixture.
                for(int i=0;i<SceneManager.sceneCount;i++)
                {
                    var initial=SceneManager.GetSceneAt(i);
                    Need(string.IsNullOrEmpty(initial.path)&&!initial.isDirty,"Saved/dirty initial batch scene cannot be discarded: "+initial.path);
                }
                blank=true;
            }
            for(int i=0;i<SceneManager.sceneCount;i++) Need(!SceneManager.GetSceneAt(i).isDirty,"Dirty scene prevents isolated capture");
            foreach(var scene in setup) if(string.IsNullOrEmpty(scene.path)) { Need(setup.Length==1&&SceneManager.GetActiveScene().rootCount==0,"Only clean empty untitled scene may be restored");blank=true; }
            foreach(string path in new[]{"Assets/Scripts/OpenWorld/NeonInstancedGrass.cs","Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs","Assets/Scripts/OpenWorld/NeonMapGrassSurface.cs","Assets/Resources/NeonLandscape/GrassWind.shader","Assets/Resources/NeonLandscape/GroundWorld.shader","Assets/Resources/NeonLandscape/Meadow.mat","Assets/Resources/NeonMap/MasterPlan.txt"})
                report.files.Add(new Pin{path=path,before=FileSha(path)});
            report.mapSha256=NeonExactRoadLayout.Shared.SourceMapSha256;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);changed=true;
            // The numerical regression owns a temporary GameObject, so run it
            // only inside this fixture scene, after recording the initial state.
            NeonGroundGrassSelectionValidation.Validate();
            NeonExactRoadWorld.AuditForce=true;NeonMapUrbanLayout.Prepare();Need(NeonMapRebuildMode.Enabled,"Actual map mode required");
            owner=new GameObject("Owned native ground and grass visual fixture");
            var reference=new Vector2(-1500,500);var cell=NeonMapGrassSurface.RawCell(reference);
            var chunk=new GameObject("Actual mapped terrain and roads "+cell);chunk.transform.SetParent(owner.transform,false);
            Drain(NeonExactMapTerrain.BuildChunk(chunk.transform,cell.x,cell.y,true));Drain(NeonExactRoadWorld.Build(chunk.transform,cell.x,cell.y));Physics.SyncTransforms();
            report.actualNativeGeometry=true;
            int surfaces=owner.GetComponentsInChildren<MeshRenderer>(true).Length;
            Drain(NeonMapUrbanLayout.BuildChunk(chunk.transform,cell.x,cell.y));Physics.SyncTransforms();
            report.cityContextRenderers=owner.GetComponentsInChildren<MeshRenderer>(true).Length-surfaces;
            report.existingCityContextIncluded=report.cityContextRenderers>0;
            Need(report.existingCityContextIncluded,"Existing district buildings were not rendered in the city context");
            grass=owner.AddComponent<NeonInstancedGrass>();if(Get(grass,"block")==null) Method("Awake").Invoke(grass,null);Method("Start").Invoke(grass,null);
            Need(grass.ResourcesReady,"Production grass resources not ready");
            var nativeNear=(Mesh)Get(grass,"nativeLawnNearMesh");var nativeCanopy=(Mesh)Get(grass,"nativeLawnCanopyMesh");
            var lawnBank=(NeonCityGreenBank)Get(grass,"cityLawnBank");
            report.fineBladesWithinOriginalEnvelope=nativeNear==lawnBank.lawnNear&&nativeCanopy==lawnBank.lawnFar;
            Need(report.fineBladesWithinOriginalEnvelope,"Native fine lawn did not fit and activate within the existing source footprint envelope");
            report.nativeNearMesh=nativeNear.name;report.nativeCanopyMesh=nativeCanopy.name;
            report.nearMeshTriangles=(int)nativeNear.GetIndexCount(0)/3;report.canopyMeshTriangles=(int)nativeCanopy.GetIndexCount(0)/3;
            var sample=Method("Sample");var mask=(NeonMapGrassMask)Get(grass,"nativeMask");Need(mask!=null,"Actual native mask missing");
            // Choose an existing positive native point near the fixed district
            // coordinate; never create a flat replacement patch for the image.
            Vector2 spot=reference;bool found=false;
            for(int ring=0;ring<=8&&!found;ring++) for(int z=-ring;z<=ring&&!found;z++) for(int x=-ring;x<=ring&&!found;x++)
            {
                var p=reference+new Vector2(x*8,z*8);var s=sample.Invoke(grass,new object[]{p.x,p.y});
                if((bool)Get(s,"valid")&&(bool)Get(s,"native")&&mask.Clear(p,8)) {spot=p;found=true;}
            }
            Need(found,"No genuine native grass surface near Neo-West reference");
            var centre=new Vector2Int(Mathf.FloorToInt(spot.x/16),Mathf.FloorToInt(spot.y/16));
            var cache=(IDictionary)Get(grass,"patches");
            for(int z=-5;z<=7;z++) for(int x=-6;x<=6;x++)
            {
                var key=centre+new Vector2Int(x,z);var owners=new List<Transform>();
                if(!NeonMapGrassSurface.TileOwners(new Rect(key.x*16-.65f,key.y*16-.65f,17.3f,17.3f),out var actualOwner,owners)) continue;
                var grid=Array.CreateInstance(sample.ReturnType,81);
                for(int i=0;i<81;i++) grid.SetValue(sample.Invoke(grass,new object[]{key.x*16+(i%9)*2f,key.y*16+(i/9)*2f}),i);
                Method("PrepareSurfaceGeometry").Invoke(grass,new object[]{grid});
                foreach(var s in grid) { var geometry=Get(s,"geometry");if(geometry!=null&&Get(geometry,"preparation") is Task work) work.GetAwaiter().GetResult(); }
                var patch=Method("Populate").Invoke(null,new object[]{key,grid,true,true,mask,(float[])Get(grass,"nativeRadius"),(float[])Get(grass,"nativeHeight")});
                Set(patch,"owner",actualOwner);Set(patch,"sourceOwners",owners.ToArray());cache.Add(key,patch);
            }
            Need(cache.Count>0,"No original populated grass patches");
            var lightObject=new GameObject("Fixed native fixture daylight");lightObject.transform.SetParent(owner.transform,false);
            var sun=lightObject.AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.35f;sun.color=new Color(1,.97f,.9f);sun.shadows=LightShadows.Soft;
            lightObject.transform.rotation=Quaternion.Euler(38,-32,0);RenderSettings.sun=sun;RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=new Color(.36f,.43f,.53f);RenderSettings.ambientEquatorColor=new Color(.23f,.27f,.29f);RenderSettings.ambientGroundColor=new Color(.13f,.14f,.12f);RenderSettings.fog=false;
            Shader.SetGlobalFloat("_NeonWeatherRain",0);
            var cameraObject=new GameObject("Actual production Game-camera grass capture");cameraObject.transform.SetParent(owner.transform,false);
            camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=65;camera.aspect=16f/9;camera.nearClipPlane=.1f;camera.farClipPlane=420;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.48f,.63f,.77f);camera.allowHDR=false;camera.allowMSAA=false;
            cameraObject.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing=false;
            target=new RenderTexture(1920,1080,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=1};camera.targetTexture=target;
            pixels=new Texture2D(1920,1080,TextureFormat.RGB24,false,false);
            foreach(var shot in new[]{new {name="Neo-West-driving-height",offset=new Vector2(0,-5),yaw=0f,pitch=5f},new {name="Neo-West-ground-detail",offset=new Vector2(-3,-2),yaw=38f,pitch=16f}})
            {
                var p=spot+shot.offset;float height=NeonExactMapTerrain.SurfaceHeight(p.x,p.y);
                camera.transform.SetPositionAndRotation(new Vector3(p.x,height+1.6f,p.y),Quaternion.Euler(shot.pitch,shot.yaw,0));
                var view=new View{name=shot.name,position=camera.transform.position,forward=camera.transform.forward,patches=cache.Count,geometryBefore=GeometryHash(owner)};
                foreach(DictionaryEntry pair in cache) view.sourceInstances+=(int)Get(pair.Value,"instances");
                CheckShaders(report,owner,grass);camera.Render();camera.Render();CheckShaders(report,owner,grass);
                view.submittedInstances=grass.Instances;view.drawCalls=grass.DrawCalls;view.nearInstances=grass.NativeLawnNearInstances;view.middleInstances=grass.NativeLawnMiddleInstances;view.farInstances=grass.NativeLawnFarInstances;view.nativeTriangles=grass.NativeLawnTriangles;
                view.productionCameraDrawObserved=grass.NativeLawnDrawCamera==camera&&grass.Instances>0&&grass.DrawCalls>0;
                Need(view.productionCameraDrawObserved,"Actual production grass callback did not submit to the rendered camera");
                report.actualProductionGrass=true;
                var previous=RenderTexture.active;
                try {RenderTexture.active=target;pixels.ReadPixels(new Rect(0,0,1920,1080),0,0);pixels.Apply();} finally {RenderTexture.active=previous;}
                view.image=Path.Combine(output,shot.name+".png");File.WriteAllBytes(view.image,pixels.EncodeToPNG());view.imageSha256=FileSha(view.image);
                view.geometryAfter=GeometryHash(owner);view.geometryUnchanged=view.geometryBefore==view.geometryAfter;Need(view.geometryUnchanged,"Render altered native geometry");report.views.Add(view);
            }
            Need(report.views.Count==2&&report.shaderErrors.Count==0,"Native visual capture incomplete");
        }
        catch(Exception e) {report.error=(e is TargetInvocationException invocation&&invocation.InnerException!=null?invocation.InnerException:e).ToString();throw;}
        finally
        {
            try
            {
                if(camera!=null)camera.targetTexture=null;
                if(target!=null){target.Release();Object.DestroyImmediate(target);}if(pixels!=null)Object.DestroyImmediate(pixels);
                if(grass!=null)
                {
                    // OnDestroy uses runtime Destroy; dispose these fixture-only
                    // material clones immediately and clear their fields first.
                    foreach(string name in new[]{"nativeLawnNearMaterial","nativeLawnCanopyMaterial"}) {var material=(Material)Get(grass,name);if(material!=null)Object.DestroyImmediate(material);Set(grass,name,null);}
                    Method("OnDestroy").Invoke(grass,null);
                }
                if(owner!=null)
                {
                    foreach(var surface in owner.GetComponentsInChildren<NeonMapGrassSurface>(true)) surface.GetType().GetMethod("Unregister",Hidden).Invoke(surface,null);
                    var meshes=owner.GetComponentsInChildren<MeshFilter>(true).Select(f=>f.sharedMesh).Concat(owner.GetComponentsInChildren<MeshCollider>(true).Select(c=>c.sharedMesh)).Where(m=>m!=null&&!EditorUtility.IsPersistent(m)).Distinct().ToArray();
                    // Generated-mesh owners normally call runtime Destroy.
                    // Clear them before immediate Editor fixture disposal.
                    foreach(var generated in owner.GetComponentsInChildren<OpenWorldGeneratedMesh>(true)){generated.CompleteCollisionPreparation();generated.mesh=null;}
                    Object.DestroyImmediate(owner);foreach(var mesh in meshes)if(mesh!=null)Object.DestroyImmediate(mesh);
                }
                NeonExactRoadWorld.AuditForce=force;Shader.SetGlobalFloat("_NeonWeatherRain",rain);
                if(changed) {if(blank)EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);else EditorSceneManager.RestoreSceneManagerSetup(setup);}
                report.cleanupCompleted=true;
            }
            catch(Exception cleanup) {report.error=(report.error??"")+"\nCleanup: "+cleanup;}
            foreach(var pin in report.files){pin.after=FileSha(pin.path);pin.unchanged=pin.before==pin.after;}
            report.sourceFilesUnchanged=report.files.Count>0&&report.files.All(p=>p.unchanged);
            report.passed=string.IsNullOrEmpty(report.error)&&report.cleanupCompleted&&report.sourceFilesUnchanged&&report.views.Count==2&&report.views.All(v=>v.geometryUnchanged&&v.productionCameraDrawObserved)&&report.shaderErrors.Count==0;
            report.finishedUtc=DateTime.UtcNow.ToString("o");File.WriteAllText(Path.Combine(output,"Native-Visual.json"),JsonUtility.ToJson(report,true));
            if(!report.passed)throw new InvalidOperationException("Native visual validation/restoration failed: "+report.error);
        }
    }
    static void CheckShaders(Report report,GameObject owner,NeonInstancedGrass grass)
    {
        var shaders=owner.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r=>r.sharedMaterials).Where(m=>m!=null).Select(m=>m.shader)
            .Concat(((Material[])Get(grass,"materials")).Where(m=>m!=null).Select(m=>m.shader))
            .Concat(new[]{((Material)Get(grass,"nativeLawnCanopyMaterial"))?.shader,((Material)Get(grass,"nativeLawnNearMaterial"))?.shader}).Where(s=>s!=null).Distinct();
        foreach(var shader in shaders)
        {
            if(!shader.isSupported||ShaderUtil.ShaderHasError(shader))
            {
                foreach(var message in ShaderUtil.GetShaderMessages(shader)) report.shaderErrors.Add(shader.name+": "+message.message);
                if(report.shaderErrors.Count==0)report.shaderErrors.Add(shader.name+": unsupported shader");
            }
        }
        Need(report.shaderErrors.Count==0,"Native shader errors: "+string.Join("; ",report.shaderErrors));
    }
    static string GeometryHash(GameObject owner)
    {
        using(var bytes=new MemoryStream())using(var writer=new BinaryWriter(bytes))
        {
            foreach(var filter in owner.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh=filter.sharedMesh;if(mesh==null)continue;writer.Write(filter.name);for(int i=0;i<16;i++)writer.Write(filter.transform.localToWorldMatrix[i]);
                var vertices=mesh.vertices;writer.Write(vertices.Length);foreach(var p in vertices){writer.Write(p.x);writer.Write(p.y);writer.Write(p.z);}
                writer.Write(mesh.subMeshCount);for(int sub=0;sub<mesh.subMeshCount;sub++){var indices=mesh.GetIndices(sub);writer.Write(indices.Length);foreach(int index in indices)writer.Write(index);}
            }
            writer.Flush();return Sha(bytes.ToArray());
        }
    }
}
#endif
