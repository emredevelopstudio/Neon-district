#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Actual unmodified native GPU pixel pairs. Human/Root appearance acceptance is
// a separate pinned receipt; capture success is never a style/quality pass.
public static class NeonReferenceFarGallery
{
    public const string Source="Assets/Art/NeonMapBuildingVariants/RealisticFormat2/Generations/f5b888f62aeacb1cd5fb/Generated/Candidate.asset";
    public const string SourceSha="f2b84fbdd025c5937acb77737396594d3c3f4d910ebdfa893efb14bf2867cbdb";
    public static readonly string[] Families={"compact_modern_villa","mini_office_glass","modern_apartment_realproject","modern_house","residential_highrise_17floor","small_modern_house","small_warehouse_office"};
    const int Pixels=1024;
    public const string CapturePolicy="isolated-selected-renderers-warmed-srp-exact-rgba-v1";
    [Serializable] public sealed class Side
    {public string path,sha256,prefab,rgbaSha256;public int selectedLod,rendererCallbacks,beginCallbacks,endCallbacks,nonBackgroundPixels,warmupSubmissions,shaderPassesCompiled;public string[] warmupRgbaSha256;public bool actualPixels;public Vector3 cameraPosition,target;public Quaternion cameraRotation;public float orthographicSize;}
    [Serializable] public sealed class Pair
    {public string id,view,path,sha256,error;public Side original,candidate;public bool completed,exactPixelsRequired,exactPixelsEqual;public int differingPixels;public string left="original source LOD2",right="candidate far LOD3";}
    [Serializable] public sealed class ExactPixelControl
    {public string sourceId="modern_house",policy="isolated-selected-renderers-warmed-srp-exact-rgba-v1";public Side original,candidate,originalRepeat,movedCamera;public bool passed,exactSameCameraRgba,sourceRepeatRgba,oneMetreCameraNegativeRejected;public int exactDifferingPixels,sourceRepeatDifferingPixels,movedCameraDifferingPixels;public float negativeCameraShiftMetres=1;}
    [Serializable] public sealed class Report
    {
        public int format=2,expectedPairs=21,completedPairs;public string capturePolicy=CapturePolicy;public string utc,candidateReportPath,candidateReportSha256,error;
        public bool completed,actualNativePixels,positiveControlPassed,sourceDependenciesUnchanged,appearanceApproved=false,worldPhysicalApproval=false,fpsMeasured=false;
        public Side positiveControl;public ExactPixelControl exactPixelControl;public bool exactPixelPositiveControlPassed,negativePixelControlPassed,synchronousShaderCompilation;
        public List<NeonReferenceFarLodV3.Pin> sourcePins=new List<NeonReferenceFarLodV3.Pin>();public List<Pair> pairs=new List<Pair>();
        public string scope="Controlled actual graphics-enabled native preview: original source LOD2 versus new far LOD3, same camera/light/background.21 side-by-side comparisons without resizing or retouching;42raw sides retained. Orthographic diagnostic views, not a normal driving camera or FPS acceptance.";
    }
    static Camera activeCamera;static HashSet<Renderer> expected;static int callbacks,begins,ends;
    public static void Observe(Renderer renderer){if(Camera.current==activeCamera&&expected!=null&&expected.Contains(renderer))callbacks++;}
    static void Begin(ScriptableRenderContext context,Camera camera){if(camera==activeCamera)begins++;}
    static void End(ScriptableRenderContext context,Camera camera){if(camera==activeCamera)ends++;}
    public static void Run(){try{var r=Capture();if(Application.isBatchMode)EditorApplication.Exit(r.completed?0:1);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static Report Capture()
    {
        if(Application.isPlaying||!NeonReferenceWorldRevision.Enabled||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)throw new InvalidOperationException("Real graphics-enabled reference EditMode required");
        string reportPath=Argument("-neon-reference-far-report"),reportSha=Argument("-neon-reference-far-report-sha"),folder=Argument("-neon-reference-far-gallery");
        RequireHash(reportPath,reportSha);RequireFolder(folder,true);if(Hash(Source)!=SourceSha)throw new InvalidOperationException("Original immutable source changed");
        var input=JsonUtility.FromJson<NeonReferenceFarLodV3.Report>(File.ReadAllText(reportPath));if(input==null||input.sourceSha256!=SourceSha||input.models==null||input.models.Count!=7||!input.sourceDependenciesUnchanged)throw new InvalidOperationException("Actual seven-family source candidate report required; incomplete geometry rows remain unavailable");
        NeonReferenceFarLodV3.ValidateReportPolicy(input);
        foreach(var pin in input.sourcePins)RequireHash(pin.path,pin.sha256);
        foreach(string required in new[]{"Assets/Editor/OpenWorld/NeonReferenceFarLodV3.cs","Assets/Editor/OpenWorld/NeonReferenceFacadeEnvelopeV3.cs","Assets/Editor/OpenWorld/NeonMapExternalPlanarLod.cs"}){var producer=input.sourcePins.Find(p=>p.path==required);if(producer==null)throw new InvalidOperationException("Complete actual candidate producer dependency pin required: "+required);RequireHash(producer.path,producer.sha256);}
        var result=new Report{utc=DateTime.UtcNow.ToString("o"),candidateReportPath=reportPath,candidateReportSha256=reportSha};var pins=new SortedDictionary<string,string>(StringComparer.Ordinal);
        void Pin(string p){p=p.Replace('\\','/');pins[p]=Hash(p);if(File.Exists(p+".meta"))pins[p+".meta"]=Hash(p+".meta");}
        Pin(Source);Pin(reportPath);Pin("Assets/Editor/OpenWorld/NeonReferenceFarGallery.cs");foreach(var pin in input.sourcePins)Pin(pin.path);
        foreach(var model in input.models){if(model.representationMode=="exact-source-lod2-current-epoch"){NeonReferenceFarLodV3.ValidateCurrentEquivalenceProof(model);Pin(model.currentSourceEquivalenceEvidencePath);}if(model.completed&&model.geometryPassed&&File.Exists(model.candidatePrefab))foreach(string p in AssetDatabase.GetDependencies(model.candidatePrefab,true))if(File.Exists(p))Pin(p);}
        foreach(var p in pins)result.sourcePins.Add(new NeonReferenceFarLodV3.Pin{path=p.Key,sha256=p.Value});
        Directory.CreateDirectory(folder);var scene=EditorSceneManager.NewPreviewScene();GameObject root=null;Texture2D left=null,right=null;var priorAmbient=RenderSettings.ambientLight;var priorMode=RenderSettings.ambientMode;var priorFog=RenderSettings.fog;float night=Shader.GetGlobalFloat("_NeonOutdoorNight");bool priorAsync=ShaderUtil.allowAsyncCompilation;
        try
        {
            ShaderUtil.allowAsyncCompilation=false;result.synchronousShaderCompilation=true;
            root=new GameObject("Owned native source-far comparison scene");SceneManager.MoveGameObjectToScene(root,scene);RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.55f,.57f,.60f);RenderSettings.fog=false;Shader.SetGlobalFloat("_NeonOutdoorNight",0);
            var key=new GameObject("Neutral daylight key");key.transform.SetParent(root.transform,false);key.transform.rotation=Quaternion.Euler(45,-35,0);var light=key.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.4f;light.shadows=LightShadows.None;
            var fill=new GameObject("Neutral daylight fill");fill.transform.SetParent(root.transform,false);fill.transform.rotation=Quaternion.Euler(65,145,0);var fl=fill.AddComponent<Light>();fl.type=LightType.Directional;fl.intensity=.5f;fl.shadows=LightShadows.None;
            var cameraObject=new GameObject("Actual native comparison camera");cameraObject.transform.SetParent(root.transform,false);var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.scene=scene;camera.overrideSceneCullingMask=EditorSceneManager.GetSceneCullingMask(scene);camera.cameraType=CameraType.Preview;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.10f,.13f,.17f,1);camera.orthographic=true;camera.aspect=1;camera.nearClipPlane=.05f;camera.farClipPlane=2000;camera.allowHDR=false;camera.GetUniversalAdditionalCameraData().renderPostProcessing=false;
            RenderPipelineManager.beginCameraRendering+=Begin;RenderPipelineManager.endCameraRendering+=End;
            var control=GameObject.CreatePrimitive(PrimitiveType.Cube);control.transform.SetParent(root.transform,false);UnityEngine.Object.DestroyImmediate(control.GetComponent<Collider>());var controlMaterial=new Material(Shader.Find("Universal Render Pipeline/Unlit"));controlMaterial.SetColor("_BaseColor",Color.white);control.GetComponent<Renderer>().sharedMaterial=controlMaterial;control.AddComponent<NeonReferenceFarGalleryTap>().target=control.GetComponent<Renderer>();camera.transform.position=new Vector3(0,0,4);camera.transform.LookAt(Vector3.zero);camera.orthographicSize=1.2f;
            try{var positive=SideCapture(camera,new[]{control.GetComponent<Renderer>()},folder+"/Positive-Control.png","owned actual white cube",0,Vector3.zero);result.positiveControl=positive.Row;result.positiveControlPassed=positive.Row.actualPixels&&positive.Row.nonBackgroundPixels>10000;UnityEngine.Object.DestroyImmediate(positive.Image);if(!result.positiveControlPassed)throw new InvalidOperationException("Real preview GPU positive control failed");}
            finally{UnityEngine.Object.DestroyImmediate(control);UnityEngine.Object.DestroyImmediate(controlMaterial);}
            var bank=AssetDatabase.LoadAssetAtPath<NeonMapBuildingVariantsBank>(Source);
            RunExactPixelControl(camera,root.transform,bank,input,folder,result);
            foreach(string id in Families)
            {
                var model=input.models.Find(q=>q.id==id);var t=Array.Find(bank.Templates,q=>q.Id==id);if(model==null||t==null)throw new InvalidOperationException("Candidate family/source missing");
                for(int view=0;view<3;view++)
                {
                    string label=view==0?"front-three-quarter":view==1?"rear-three-quarter":"elevated-roof";var pair=new Pair{id=id,view=label,path=folder+"/"+id+"-"+label+"-COMPARISON.png"};result.pairs.Add(pair);GameObject a=null,b=null;
                    try
                    {
                        if(!model.completed||!model.geometryPassed||string.IsNullOrEmpty(model.candidatePrefab)||!File.Exists(model.candidatePrefab))throw new InvalidOperationException("Actual far candidate unavailable: "+model.error);
                        a=UnityEngine.Object.Instantiate(t.Prefab,root.transform);b=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(model.candidatePrefab),root.transform);a.SetActive(false);b.SetActive(false);
                        var bounds=new Bounds(t.BoundsCenter,t.Size);SetComparisonCamera(camera,bounds,view);var sourceSelected=IsolateLod(a,2);var candidateSelected=IsolateLod(b,3);
                        a.SetActive(true);Attach(sourceSelected);var first=SideCapture(camera,sourceSelected,folder+"/"+id+"-"+label+"-SOURCE-LOD2.png",AssetDatabase.GetAssetPath(t.Prefab),2,bounds.center);left=first.Image;pair.original=first.Row;a.SetActive(false);
                        b.SetActive(true);Attach(candidateSelected);var second=SideCapture(camera,candidateSelected,folder+"/"+id+"-"+label+"-CANDIDATE-LOD3.png",model.candidatePrefab,3,bounds.center);right=second.Image;pair.candidate=second.Row;
                        pair.exactPixelsRequired=id=="modern_house";if(pair.exactPixelsRequired){pair.differingPixels=DifferentPixels(left,right);pair.exactPixelsEqual=pair.differingPixels==0;if(!pair.exactPixelsEqual)throw new InvalidOperationException("Actual exact sourceLOD2/copyLOD3 RGBA differs for modern_house/"+label+": "+pair.differingPixels+"pixels");}
                        var l=left.GetPixels32();var r=right.GetPixels32();var joined=new Color32[Pixels*2*Pixels];for(int y=0;y<Pixels;y++){Array.Copy(l,y*Pixels,joined,y*Pixels*2,Pixels);Array.Copy(r,y*Pixels,joined,y*Pixels*2+Pixels,Pixels);}var sheet=new Texture2D(Pixels*2,Pixels,TextureFormat.RGBA32,false,false);try{sheet.SetPixels32(joined);sheet.Apply();File.WriteAllBytes(pair.path,sheet.EncodeToPNG());}finally{UnityEngine.Object.DestroyImmediate(sheet);}pair.sha256=Hash(pair.path);pair.completed=true;result.completedPairs++;
                    }
                    catch(Exception e){pair.error=e.ToString();Debug.LogException(e);}
                    finally{if(a!=null)UnityEngine.Object.DestroyImmediate(a);if(b!=null)UnityEngine.Object.DestroyImmediate(b);if(left!=null)UnityEngine.Object.DestroyImmediate(left);if(right!=null)UnityEngine.Object.DestroyImmediate(right);left=right=null;File.WriteAllText(folder+"/Gallery.json",JsonUtility.ToJson(result,true));}
                }
            }
            result.actualNativePixels=result.completed=result.completedPairs==21&&result.exactPixelPositiveControlPassed&&result.negativePixelControlPassed;
        }
        catch(Exception e){result.error=e.ToString();throw;}
        finally
        {
            RenderPipelineManager.beginCameraRendering-=Begin;RenderPipelineManager.endCameraRendering-=End;activeCamera=null;expected=null;ShaderUtil.allowAsyncCompilation=priorAsync;RenderSettings.ambientLight=priorAmbient;RenderSettings.ambientMode=priorMode;RenderSettings.fog=priorFog;Shader.SetGlobalFloat("_NeonOutdoorNight",night);if(root!=null)UnityEngine.Object.DestroyImmediate(root);EditorSceneManager.ClosePreviewScene(scene);
            bool same=true;foreach(var p in result.sourcePins)if(!File.Exists(p.path)||Hash(p.path)!=p.sha256)same=false;result.sourceDependenciesUnchanged=same;if(!same){result.completed=result.actualNativePixels=false;result.error=(result.error??"")+"\nSource/candidate dependency changed during capture";}File.WriteAllText(folder+"/Gallery.json",JsonUtility.ToJson(result,true));
        }
        return result;
    }
    static void SetComparisonCamera(Camera camera,Bounds bounds,int view)
    {float yaw=view==0?30:view==1?210:315,elevation=view==2?35:12;var direction=Quaternion.Euler(-elevation,yaw,0)*Vector3.forward;camera.transform.position=bounds.center+direction*Mathf.Max(100,bounds.size.magnitude*3);camera.transform.LookAt(bounds.center);camera.orthographicSize=Mathf.Max(bounds.size.y,bounds.size.magnitude*.7f)*.60f;}
    static Renderer[] IsolateLod(GameObject root,int index)
    {
        var group=root.GetComponent<LODGroup>();if(group==null||group.GetLODs().Length<=index)throw new InvalidOperationException("Actual selected LOD missing");var selected=group.GetLODs()[index].renderers;var selectedSet=new HashSet<Renderer>(selected);if(selectedSet.Count==0||selectedSet.Contains(null))throw new InvalidOperationException("Actual selected renderer set missing");
        var all=root.GetComponentsInChildren<Renderer>(true);var enabled=new Dictionary<Renderer,bool>();var forceOff=new Dictionary<Renderer,bool>();foreach(var r in all){enabled.Add(r,r.enabled);forceOff.Add(r,r.forceRenderingOff);}
        // Disabling LODGroup enables its renderers. Override only owned clone
        // visibility afterward; mesh/material/UV/transforms remain untouched.
        foreach(var g in root.GetComponentsInChildren<LODGroup>(true))g.enabled=false;
        foreach(var r in all){bool keep=selectedSet.Contains(r);r.enabled=keep&&enabled[r];r.forceRenderingOff=keep?forceOff[r]:true;}
        foreach(var r in selected)if(!enabled.ContainsKey(r))throw new InvalidOperationException("Selected renderer escapes owned clone");return selected;
    }
    static void RunExactPixelControl(Camera camera,Transform parent,NeonMapBuildingVariantsBank bank,NeonReferenceFarLodV3.Report input,string folder,Report result)
    {
        var model=input.models.Find(q=>q.id=="modern_house");var source=Array.Find(bank.Templates,q=>q.Id=="modern_house");if(source==null||model==null||!model.completed||!model.geometryPassed||!model.exactSourceLod2RendererEquivalence)throw new InvalidOperationException("Actual native modern_house exact-equivalence candidate required for GPU pixel control");
        var control=new ExactPixelControl();result.exactPixelControl=control;GameObject a=null,b=null;Texture2D first=null,second=null,repeat=null,negative=null;
        try
        {
            a=UnityEngine.Object.Instantiate(source.Prefab,parent);b=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(model.candidatePrefab),parent);a.SetActive(false);b.SetActive(false);var original=IsolateLod(a,2);var candidate=IsolateLod(b,3);Attach(original);Attach(candidate);var bounds=new Bounds(source.BoundsCenter,source.Size);SetComparisonCamera(camera,bounds,0);
            a.SetActive(true);var s=SideCapture(camera,original,folder+"/Exact-Control-modern_house-SOURCE-LOD2.png",AssetDatabase.GetAssetPath(source.Prefab),2,bounds.center);first=s.Image;control.original=s.Row;a.SetActive(false);
            b.SetActive(true);s=SideCapture(camera,candidate,folder+"/Exact-Control-modern_house-COPY-LOD3.png",model.candidatePrefab,3,bounds.center);second=s.Image;control.candidate=s.Row;b.SetActive(false);
            a.SetActive(true);s=SideCapture(camera,original,folder+"/Exact-Control-modern_house-SOURCE-REPEAT.png",AssetDatabase.GetAssetPath(source.Prefab),2,bounds.center);repeat=s.Image;control.originalRepeat=s.Row;a.SetActive(false);
            control.exactDifferingPixels=DifferentPixels(first,second);control.sourceRepeatDifferingPixels=DifferentPixels(first,repeat);control.exactSameCameraRgba=control.exactDifferingPixels==0;control.sourceRepeatRgba=control.sourceRepeatDifferingPixels==0;
            b.SetActive(true);Vector3 position=camera.transform.position,shift=camera.transform.right;camera.transform.position=position+shift;s=SideCapture(camera,candidate,folder+"/Exact-Control-modern_house-NEGATIVE-CAMERA-1M.png",model.candidatePrefab,3,bounds.center+shift);negative=s.Image;control.movedCamera=s.Row;camera.transform.position=position;control.movedCameraDifferingPixels=DifferentPixels(first,negative);control.oneMetreCameraNegativeRejected=control.movedCameraDifferingPixels>0;
            foreach(var side in new[]{control.original,control.candidate,control.originalRepeat,control.movedCamera})result.sourcePins.Add(new NeonReferenceFarLodV3.Pin{path=side.path,sha256=side.sha256});
            result.exactPixelPositiveControlPassed=control.exactSameCameraRgba&&control.sourceRepeatRgba;result.negativePixelControlPassed=control.oneMetreCameraNegativeRejected;control.passed=result.exactPixelPositiveControlPassed&&result.negativePixelControlPassed;
            if(!control.passed)throw new InvalidOperationException("Actual modern_house exact GPU RGBA control failed: source/copy="+control.exactDifferingPixels+", source/repeat="+control.sourceRepeatDifferingPixels+", moved1m="+control.movedCameraDifferingPixels);
        }
        finally{foreach(var image in new[]{first,second,repeat,negative})if(image!=null)UnityEngine.Object.DestroyImmediate(image);if(a!=null)UnityEngine.Object.DestroyImmediate(a);if(b!=null)UnityEngine.Object.DestroyImmediate(b);}
    }
    static int DifferentPixels(Texture2D first,Texture2D second)
    {var a=first.GetPixels32();var b=second.GetPixels32();if(a.Length!=Pixels*Pixels||b.Length!=a.Length)throw new InvalidOperationException("Exact native RGBA inventory differs");int count=0;for(int i=0;i<a.Length;i++)if(a[i].r!=b[i].r||a[i].g!=b[i].g||a[i].b!=b[i].b||a[i].a!=b[i].a)count++;return count;}
    static string RgbaHash(Color32[] pixels)
    {var bytes=new byte[pixels.Length*4];for(int i=0;i<pixels.Length;i++){bytes[i*4]=pixels[i].r;bytes[i*4+1]=pixels[i].g;bytes[i*4+2]=pixels[i].b;bytes[i*4+3]=pixels[i].a;}using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    static int CompileSelectedMaterials(Renderer[] selected)
    {var materials=new HashSet<Material>();foreach(var r in selected)foreach(var m in r.sharedMaterials){if(m==null||m.shader==null||!m.shader.isSupported)throw new InvalidOperationException("Actual supported selected material required");materials.Add(m);}int count=0;foreach(var m in materials){for(int pass=0;pass<m.passCount;pass++){ShaderUtil.CompilePass(m,pass,true);count++;}if(ShaderUtil.ShaderHasError(m.shader))throw new InvalidOperationException("Selected shader compile error: "+m.shader.name);}return count;}
    static void Attach(Renderer[] selected){foreach(var r in selected){var tap=r.gameObject.AddComponent<NeonReferenceFarGalleryTap>();tap.target=r;}}
    sealed class PixelsResult{public Texture2D Image;public Side Row;}
    static PixelsResult SideCapture(Camera camera,Renderer[] selected,string path,string prefab,int lod,Vector3 target)
    {
        var row=new Side{path=path,prefab=prefab,selectedLod=lod,cameraPosition=camera.transform.position,cameraRotation=camera.transform.rotation,target=target,orthographicSize=camera.orthographicSize};var previous=RenderTexture.active;var rt=RenderTexture.GetTemporary(Pixels,Pixels,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);var image=new Texture2D(Pixels,Pixels,TextureFormat.RGBA32,false,false);
        try
        {
            row.shaderPassesCompiled=CompileSelectedMaterials(selected);row.warmupSubmissions=2;row.warmupRgbaSha256=new string[2];activeCamera=camera;expected=new HashSet<Renderer>(selected);
            // Two real SRP submissions with GPU readback before the persisted
            // third capture. ReadPixels synchronizes each actual warm render.
            for(int sample=0;sample<3;sample++)
            {
                callbacks=begins=ends=0;RenderPipeline.SubmitRenderRequest(camera,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,Pixels,Pixels),0,0,false);image.Apply();
                if(callbacks<=0||begins<=0||ends<=0)throw new InvalidOperationException("Selected renderer/SRP witness absent during warm/final submission");
                if(sample<2)row.warmupRgbaSha256[sample]=RgbaHash(image.GetPixels32());
            }
            row.rendererCallbacks=callbacks;row.beginCallbacks=begins;row.endCallbacks=ends;var colors=image.GetPixels32();row.rgbaSha256=RgbaHash(colors);var background=colors[0];foreach(var c in colors)if(Math.Abs(c.r-background.r)+Math.Abs(c.g-background.g)+Math.Abs(c.b-background.b)>12)row.nonBackgroundPixels++;row.actualPixels=row.rendererCallbacks>0&&row.beginCallbacks>0&&row.endCallbacks>0&&row.nonBackgroundPixels>100;if(!row.actualPixels)throw new InvalidOperationException("Actual selected renderer/SRP/pixel witness missing for "+prefab+" LOD"+lod);File.WriteAllBytes(path,image.EncodeToPNG());row.sha256=Hash(path);return new PixelsResult{Image=image,Row=row};
        }
        catch{UnityEngine.Object.DestroyImmediate(image);throw;}
        finally{activeCamera=null;expected=null;RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);}
    }
    public static void RequireFolder(string path,bool fresh){string prefix=Path.GetFullPath("Projektmaterial/WorldReference20261115").TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;if(string.IsNullOrEmpty(path)||!Path.GetFullPath(path).StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||(fresh&&(Directory.Exists(path)||File.Exists(path))))throw new InvalidOperationException("Owned fresh WorldReference20261115 folder required");}
    public static void RequireHash(string path,string expected){if(string.IsNullOrEmpty(expected)||expected.Length!=64||!File.Exists(path)||Hash(path)!=expected)throw new InvalidOperationException("Exact actual file pin differs: "+path);}
    public static string Hash(string path){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    public static string Argument(string key){var a=Environment.GetCommandLineArgs();for(int i=0;i+1<a.Length;i++)if(a[i]==key)return a[i+1];return null;}
}
[ExecuteAlways] public sealed class NeonReferenceFarGalleryTap:MonoBehaviour
{public Renderer target;void OnWillRenderObject(){if(target!=null)NeonReferenceFarGallery.Observe(target);}}
#endif
