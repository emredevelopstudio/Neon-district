#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Separate optional Editor evidence. Never a production producer or FPS gate.
[InitializeOnLoad]
public static class NeonSupraGlazingValidation
{
    const string Running = "NeonSupraGlazingValidation.Running";
    public const string OutputFlag = "-neon-supra-glazing-output";
    const string SelfPath = "Assets/Editor/CityCompletion20261115/NeonSupraGlazingValidation.cs";
    public const string CurrentRuntime = "Assets/Scripts/OpenWorld/ToyotaSupraA80Visuals.cs";
    public const string BeforeRuntime = "Tools/CityCompletion20261114/NextUpgrade/Root/SourceInstallationModernC2/Before/Assets/Scripts/OpenWorld/ToyotaSupraA80Visuals.cs";
    public const string ModelPath = "Assets/Resources/GarageVehicles/toyota_supra_a80.glb";
    public const string BaselineReport = "Projektmaterial/Strassenausbau/CityCompletion20261115/FleetProductionCameraBaselineC1R2/Fleet-Visual-Budget.json";
    public const string BaselineReceipt = "Tools/CityCompletion20261114/NextUpgrade/Root/C1FixtureR2Baseline/Baseline.json";
    public const string BeforeHash = "9b8c843eb9c2e7229fab4e2b07d042d75301f6d22b963581db04d4dd3d645b9a";
    public const string CurrentHash = "11d0d1195355b82ff9fb6dd50395405bbcb43163255bf9fa7d7dceb403f24756";
    const string BaselineReportHash = "3d0cf2de9e2ecccb09c293b8fb0c62047e0eb6e0a1f1a6cdb73d4692366953c2";
    const string BaselineReceiptHash = "bce90d6dee0cd8d2375db809fe9422ffd636d62a8c367263c370caf89dc6e843";
    static NeonSupraGlazingValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static string Output => SessionState.GetString(Running + ".Output", "");
    public static void Need(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
    public static string Hash(byte[] bytes) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
    public static string FileHash(string path) { using (var file = File.OpenRead(path)) using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant(); }
    public static List<NeonSupraGlazingRunner.Pin> InputPins()
    {
        var paths = new[] { CurrentRuntime, BeforeRuntime, ModelPath, ModelPath + ".meta", BaselineReport, BaselineReceipt,
            "Assets/Scripts/PrototypeFollowCamera.cs", "Assets/Resources/NeonAutomotiveGlazing.mat", SelfPath,
            "Assets/Editor/OpenWorld/NeonFleetVisualBudgetValidation.cs" };
        var pins = new List<NeonSupraGlazingRunner.Pin>();
        foreach (string path in paths) { Need(File.Exists(path), "Required input absent: " + path); pins.Add(new NeonSupraGlazingRunner.Pin { path = path, sha256 = FileHash(path) }); }
        Need(pins[0].sha256 == CurrentHash && pins[1].sha256 == BeforeHash, "Exact reviewed Supra before/current runtime bindings required");
        Need(pins[2].sha256 == "58a4eacc1bea14bf32c327d269fa5a5ea865f721ee684b051ed5e07dc50ca969", "Original canonical Supra GLB changed");
        Need(pins[4].sha256 == BaselineReportHash && pins[5].sha256 == BaselineReceiptHash, "Actual historical production-camera baseline changed");
        Need(pins[6].sha256 == "9c8cba19fb94c4f14f9a15ea3db0ca403011667b845c75a5b178b93d0a4b4478", "Production camera contract changed");
        Need(pins[3].sha256 == "4c4a4ab2ce6f7022975ef7287425f1c5c95bb003c39dc7c8541c091f01993853" && pins[7].sha256 == "0210d4c7610df7bde28fd05568c6fa2003f9501b1187bdde745c89be6a26541a", "Canonical model importer/glazing template changed");
        Need(pins[9].sha256 == "124f09568b4f987b91a292415cde72377b09d48afa00fcbacda43b92d16d9944", "Installed production-camera R2 fixture changed");
        return pins;
    }
    public static void Run()
    {
        try
        {
            NeonMapEditorProjectGuard.Require();
            string[] args = Environment.GetCommandLineArgs();
            Need(Array.IndexOf(args, "-quit") < 0 && Array.IndexOf(args, "-nographics") < 0 && Array.IndexOf(args, NeonCityQaPlayerPrefs.Flag) < 0,
                "Real-graphics asynchronous Supra fixture forbids -quit/-nographics/stock-single-car flags");
            int outputAt = Array.IndexOf(args, OutputFlag), hashAt = Array.IndexOf(args, "-neon-supra-fixture-sha256");
            Need(outputAt >= 0 && outputAt + 1 < args.Length && Path.IsPathRooted(args[outputAt + 1]) && hashAt >= 0 && hashAt + 1 < args.Length,
                "Explicit fresh absolute output and expected reviewed fixture SHA required");
            string output = Path.GetFullPath(args[outputAt + 1]);
            string allowed = Path.GetFullPath(Path.Combine(Application.dataPath, "../Projektmaterial/"));
            Need(output.StartsWith(allowed, StringComparison.OrdinalIgnoreCase) && !Directory.Exists(output), "Fresh MAIN Projektmaterial output required");
            Need(FileHash(SelfPath) == args[hashAt + 1], "Installed fixture differs from the reviewed command pin");
            InputPins();
            Need(Application.isBatchMode && !EditorApplication.isPlayingOrWillChangePlaymode && !SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "Fresh nonplaying isolated batch required");
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                Need(!UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty, "Unsaved scene prevents isolated test");
            NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
            SessionState.SetBool(Running, true); SessionState.SetBool(Running + ".Complete", false); SessionState.SetBool(Running + ".Passed", false);
            Directory.CreateDirectory(output); SessionState.SetString(Running + ".Output", output);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single); EditorApplication.isPlaying = true;
        }
        catch (Exception error) { Debug.LogException(error); if (SessionState.GetBool(Running, false)) NeonPhase5AIsolatedPrefs.End(Running); EditorApplication.Exit(1); }
    }
    static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Owned source-bound Supra glazing A-B fixture").AddComponent<NeonSupraGlazingRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Running);
    }
    public static void Finish(bool pass) { NeonInputBindings.EndValidationInput(); NeonPhase5AIsolatedPrefs.Complete(Running, pass); }
}

public sealed class NeonSupraGlazingTap : MonoBehaviour
{
    public Renderer target;
    public int serial;
    void OnWillRenderObject() { if (target != null && target.enabled && target.gameObject.activeInHierarchy && !target.forceRenderingOff) NeonSupraGlazingRunner.Observe(this, Camera.current); }
}

public sealed class NeonSupraGlazingRunner : MonoBehaviour
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const string Prefix = "toyota_supra_a80(Clone)#0/root#0/GLTF_SceneRootNode#0/Toyota Supra 1997.001_132#1/Interior_0x8751F4B_13.001_131#0/Kilometer_128#0/";
    const string CanonicalPrefix = "root#0/GLTF_SceneRootNode#0/Toyota Supra 1997.001_132#1/Interior_0x8751F4B_13.001_131#0/Kilometer_128#0/";
    static readonly string[] Suffixes = { "Object_228#1", "Object_229#2", "Object_230#3", "Object_232#5" };
    [Serializable] public sealed class Pin { public string path, sha256; }
    [Serializable] public sealed class TextureRow { public string property, name, assetPath, guid, imageContentsHash, graphicsFormat; public long localId; public int width, height, dimension, aniso, filterMode, wrapMode, mipmapCount; public bool sameCanonicalTexture,isSRGB; public Vector2 scale, offset; }
    [Serializable] public sealed class MaterialRow { public string name, shader, shaderPath, properties, keywords, passes,assetPath,guid; public long localId; public string nativeEntityId; public int queue; public bool instancing, doubleSidedGI; public int giFlags; public List<TextureRow> textures = new List<TextureRow>(); }
    [Serializable] public sealed class GaugeRow { public string rendererPath,mesh,meshDescriptorSha256; public bool sameCanonicalMesh,sameCanonicalMaterial; public MaterialRow material; }
    [Serializable] public sealed class Snapshot { public string hierarchyAndPoses, meshDescriptors, rendererStateAndOtherMaterials, physics, canonicalSource, gauges; public MaterialRow cover; public int renderers, uniqueMeshes; public List<GaugeRow> gaugeBindings=new List<GaugeRow>(); }
    [Serializable] public sealed class CameraRow { public Vector3 position, euler, eye; public Quaternion rotation; public float pitch, fov, nearClip; public bool firstPerson, followEnabled; public int frame; }
    [Serializable] public sealed class CaptureRow { public string state, period, path, sha256; public int width=1920,height=1080,frame,beginCallbacks,endCallbacks,selectedCallbacks; public bool positiveObserved, negativeRejected,complete; public List<string> renderedPaths = new List<string>(); public CameraRow camera; public MaterialRow material; public Snapshot before,after; }
    [Serializable] public sealed class Pair { public string period; public CaptureRow A,B; public bool invariantsPassed, sameFrame, sourceCoverStillEnabled, originalGaugeTextureReferences,pixelBytesDiffer; }
    [Serializable] public sealed class Report
    {
        public bool completed, nativeExecuted=true, saveIsolated, historicalR2BaselineValidated, normalSelectorUsed, canonicalBeforeMaterialReferenceUsed;
        public bool coverKeptActive, nativeInvariantsPassed, sourceInputsUnchanged;
        public int boundPoseSteeringChecks, exactCoverMatches;
        public bool actualBoundPoseSteeringPassed;
        public string failure, vehicleId="toyota_supra_a80", sourceAssetGuid, beforeRuntimeSha256, currentRuntimeSha256;
        public string scope="Same-live-car material-only comparison against unchanged canonical source material. Historical real R2 baseline remains pinned, but A is a material restoration in the current cohort, not execution of the old runtime. Four actual full-resolution production-camera images. No dynamic instrument, photoreal, FPS, promotion or whole-world acceptance.";
        public bool oldRuntimeExecuted=false, dynamicInstrumentsAccepted=false, humanPixelReviewPassed=false, visualFixAccepted=false, all17VisualsAccepted=false, fpsAcceptance=false, promotionEligible=false, wholeWorldFinished=false, assetsModified=false;
        public List<Pin> inputPins=new List<Pin>(); public List<Pair> pairs=new List<Pair>(); public List<string> negativeControls=new List<string>();
        public MaterialRow canonicalBeforeMaterial, normalInstalledMaterial; public Snapshot initial,final;
    }
    static Camera activeCamera; static CaptureRow activeCapture; static Transform activeRoot;
    static Renderer positive,negative; static int serial;
    Transform selected, sourceRoot; PrototypeCarController car; PrototypeFollowCamera follow; Camera main;
    Renderer[] liveParts=new Renderer[4], sourceParts=new Renderer[4]; Material installed,canonical;
    readonly Report report=new Report(); readonly List<NeonSupraGlazingTap> taps=new List<NeonSupraGlazingTap>();
    static void Need(bool value,string reason)=>NeonSupraGlazingValidation.Need(value,reason);
    static string Hash(string text)=>NeonSupraGlazingValidation.Hash(Encoding.UTF8.GetBytes(text));
    static string PathOf(Transform root,Transform node)
    {
        string result=""; while(node!=null && node!=root) { result=node.name+"#"+node.GetSiblingIndex()+(result.Length==0?"":"/"+result);node=node.parent; } return result;
    }
    static Renderer Exact(Transform root,string path)
    {
        Renderer result=null;int count=0;foreach(var r in root.GetComponentsInChildren<Renderer>(true))if(PathOf(root,r.transform)==path){result=r;count++;}
        RequireOne(count,path);return result;
    }
    static void RequireOne(int count,string path)=>Need(count==1,"Exact source-prefix selector requires one renderer: "+path+" actual="+count);
    static Mesh MeshOf(Renderer r)
    {
        if(r is SkinnedMeshRenderer skin)return skin.sharedMesh;
        var filter=r.GetComponent<MeshFilter>();return filter!=null?filter.sharedMesh:null;
    }
    static string MeshHash(Mesh mesh)
    {
        Need(mesh!=null && mesh.isReadable,"Complete readable native mesh descriptor required");
        using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream))
        {
            w.Write(mesh.vertexCount);foreach(var d in mesh.GetVertexAttributes()){w.Write((int)d.attribute);w.Write((int)d.format);w.Write(d.dimension);w.Write(d.stream);}
            var vertices=mesh.vertices;w.Write(vertices.Length);foreach(var v in vertices){w.Write(v.x);w.Write(v.y);w.Write(v.z);}
            var normals=mesh.normals;w.Write(normals.Length);foreach(var v in normals){w.Write(v.x);w.Write(v.y);w.Write(v.z);}
            var tangents=mesh.tangents;w.Write(tangents.Length);foreach(var v in tangents){w.Write(v.x);w.Write(v.y);w.Write(v.z);w.Write(v.w);}
            var colors=mesh.colors;w.Write(colors.Length);foreach(var v in colors){w.Write(v.r);w.Write(v.g);w.Write(v.b);w.Write(v.a);}
            for(int channel=0;channel<8;channel++){var values=new List<Vector4>();mesh.GetUVs(channel,values);w.Write(values.Count);foreach(var v in values){w.Write(v.x);w.Write(v.y);w.Write(v.z);w.Write(v.w);}}
            var poses=mesh.bindposes;w.Write(poses.Length);foreach(var m in poses)for(int i=0;i<16;i++)w.Write(m[i]);
            var weights=mesh.boneWeights;w.Write(weights.Length);foreach(var b in weights){w.Write(b.boneIndex0);w.Write(b.boneIndex1);w.Write(b.boneIndex2);w.Write(b.boneIndex3);w.Write(b.weight0);w.Write(b.weight1);w.Write(b.weight2);w.Write(b.weight3);}
            w.Write(mesh.subMeshCount);for(int sub=0;sub<mesh.subMeshCount;sub++){w.Write((int)mesh.GetTopology(sub));w.Write((long)mesh.GetBaseVertex(sub));var indices=mesh.GetIndices(sub,false);w.Write(indices.Length);foreach(int i in indices)w.Write(i);}
            w.Flush();return NeonSupraGlazingValidation.Hash(stream.ToArray());
        }
    }
    static string Numbers(params float[] values) { var b=new StringBuilder();foreach(float v in values)b.Append(BitConverter.SingleToInt32Bits(v).ToString("x8")).Append(',');return b.ToString(); }
    static string V(Vector3 v)=>Numbers(v.x,v.y,v.z);
    static string Q(Quaternion q)=>Numbers(q.x,q.y,q.z,q.w);
    static MaterialRow Describe(Material m,Material canonicalMaterial=null)
    {
        Need(m!=null && m.shader!=null && !m.shader.name.Contains("Error"),"Live material/shader required");
        var row=new MaterialRow{name=m.name,shader=m.shader.name,shaderPath=AssetDatabase.GetAssetPath(m.shader),queue=m.renderQueue,instancing=m.enableInstancing,doubleSidedGI=m.doubleSidedGI,giFlags=(int)m.globalIlluminationFlags};
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(m,out string materialGuid,out long materialLocal);row.assetPath=AssetDatabase.GetAssetPath(m);row.guid=materialGuid;row.localId=materialLocal;row.nativeEntityId=m.GetEntityId().ToString();
        var keys=m.shaderKeywords;Array.Sort(keys,StringComparer.Ordinal);row.keywords=string.Join("|",keys);
        var properties=new List<string>();for(int i=0;i<m.shader.GetPropertyCount();i++)
        {
            string p=m.shader.GetPropertyName(i);var type=m.shader.GetPropertyType(i);
            if(type==ShaderPropertyType.Texture)
            {
                var t=m.GetTexture(p);if(t==null){properties.Add(p+"=null");continue;}
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(t,out string guid,out long local);
                var tr=new TextureRow{property=p,name=t.name,assetPath=AssetDatabase.GetAssetPath(t),guid=guid,localId=local,imageContentsHash=t.imageContentsHash.ToString(),width=t.width,height=t.height,dimension=(int)t.dimension,aniso=t.anisoLevel,filterMode=(int)t.filterMode,wrapMode=(int)t.wrapMode,mipmapCount=t.mipmapCount,scale=m.GetTextureScale(p),offset=m.GetTextureOffset(p),sameCanonicalTexture=canonicalMaterial!=null && canonicalMaterial.HasProperty(p) && ReferenceEquals(t,canonicalMaterial.GetTexture(p)),graphicsFormat=t.graphicsFormat.ToString(),isSRGB=UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsSRGBFormat(t.graphicsFormat)};
                row.textures.Add(tr);properties.Add(p+"="+JsonUtility.ToJson(tr));
            }
            else if(type==ShaderPropertyType.Color){Color c=m.GetColor(p);properties.Add(p+"="+Numbers(c.r,c.g,c.b,c.a));}
            else if(type==ShaderPropertyType.Vector){Vector4 v=m.GetVector(p);properties.Add(p+"="+Numbers(v.x,v.y,v.z,v.w));}
            else if(type==ShaderPropertyType.Int)properties.Add(p+"="+m.GetInteger(p));
            else properties.Add(p+"="+Numbers(m.GetFloat(p)));
        }
        properties.Sort(StringComparer.Ordinal);row.properties=string.Join("\n",properties);
        var passes=new List<string>();for(int i=0;i<m.passCount;i++){string p=m.GetPassName(i);passes.Add(i+":"+p+"="+m.GetShaderPassEnabled(p));}row.passes=string.Join("|",passes);return row;
    }
    static string Physics(PrototypeCarController controller)
    {
        var body=controller.GetComponent<Rigidbody>();
        var rows=new List<string>{JsonUtility.ToJson(controller.CurrentVehicleProfile),EditorJsonUtility.ToJson(body),"controllerEnabled="+controller.enabled,
            "chassis="+V(controller.transform.position)+Q(controller.transform.rotation)+V(controller.transform.lossyScale),"body="+V(body.position)+Q(body.rotation)+V(body.linearVelocity)+V(body.angularVelocity)};
        foreach(var c in controller.GetComponentsInChildren<Collider>(true))rows.Add(PathOf(controller.transform,c.transform)+"|"+c.GetType().FullName+"|"+EditorJsonUtility.ToJson(c));
        return Hash(string.Join("\n",rows));
    }
    static string CanonicalSnapshot(Transform root)
    {
        var rows=new List<string>();
        foreach(var t in root.GetComponentsInChildren<Transform>(true))rows.Add(PathOf(root,t)+"|"+V(t.localPosition)+"|"+Q(t.localRotation)+"|"+V(t.localScale)+"|"+t.gameObject.activeSelf);
        var cache=new Dictionary<Mesh,string>();foreach(var r in root.GetComponentsInChildren<Renderer>(true))
        {
            var mesh=MeshOf(r);Need(mesh!=null,"Canonical rigid Supra renderer has no public mesh");if(!cache.TryGetValue(mesh,out string hash)){hash=MeshHash(mesh);cache.Add(mesh,hash);}
            rows.Add(PathOf(root,r.transform)+"|"+hash+"|"+EditorUtility.IsDirty(mesh)+"|"+EditorUtility.IsDirty(r));
            foreach(var material in r.sharedMaterials)rows.Add(JsonUtility.ToJson(Describe(material))+"|dirty="+EditorUtility.IsDirty(material));
        }return Hash(string.Join("\n",rows));
    }
    Snapshot Take()
    {
        Need(liveParts[3].enabled && liveParts[3].gameObject.activeInHierarchy && !liveParts[3].forceRenderingOff,"Original instrument cover must remain active");
        var s=new Snapshot{cover=Describe(liveParts[3].sharedMaterial),physics=Physics(car),canonicalSource=CanonicalSnapshot(sourceRoot)};
        var nodes=new List<string>();foreach(var t in selected.GetComponentsInChildren<Transform>(true))nodes.Add(PathOf(selected,t)+"|parent="+(t.parent!=null?t.parent.GetEntityId().ToString():"null")+"|id="+t.GetEntityId()+"|"+V(t.localPosition)+"|"+Q(t.localRotation)+"|"+V(t.localScale)+"|active="+t.gameObject.activeSelf);
        s.hierarchyAndPoses=Hash(string.Join("\n",nodes));var meshRows=new List<string>();var rendererRows=new List<string>();var meshes=new Dictionary<Mesh,string>();
        foreach(var r in selected.GetComponentsInChildren<Renderer>(true))
        {
            s.renderers++;var mesh=MeshOf(r);Need(mesh!=null,"Supra renderer has no observable native mesh");if(!meshes.TryGetValue(mesh,out string hash)){hash=MeshHash(mesh);meshes.Add(mesh,hash);}
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(mesh,out string guid,out long local);
            meshRows.Add(PathOf(selected,r.transform)+"|"+mesh.GetEntityId()+"|"+guid+"|"+local+"|"+hash);
            rendererRows.Add(PathOf(selected,r.transform)+"|"+r.enabled+"|"+r.gameObject.activeInHierarchy+"|"+r.forceRenderingOff+"|"+r.shadowCastingMode+"|"+r.receiveShadows+"|"+r.forceMeshLod);
            var slots=r.sharedMaterials;rendererRows.Add("slots="+slots.Length);for(int i=0;i<slots.Length;i++)if(r!=liveParts[3]||i!=0)rendererRows.Add(JsonUtility.ToJson(Describe(slots[i])));
        }
        s.uniqueMeshes=meshes.Count;s.meshDescriptors=Hash(string.Join("\n",meshRows));s.rendererStateAndOtherMaterials=Hash(string.Join("\n",rendererRows));
        var gauges=new List<string>();for(int i=0;i<3;i++)
        {
            Need(ReferenceEquals(liveParts[i].sharedMaterial,sourceParts[i].sharedMaterial),"Original gauge material reference changed");
            Need(ReferenceEquals(MeshOf(liveParts[i]),MeshOf(sourceParts[i])),"Original gauge mesh reference changed");
            Need(liveParts[i].enabled && liveParts[i].gameObject.activeInHierarchy && !liveParts[i].forceRenderingOff,"Original gauge hidden");
            var m=liveParts[i].sharedMaterial;Need(m.HasProperty("baseColorTexture") && m.GetTexture("baseColorTexture")!=null,"Original gauge artwork binding absent");
            var material=Describe(m,sourceParts[i].sharedMaterial);Need(material.textures.Exists(t=>t.property=="baseColorTexture"&&t.sameCanonicalTexture),"Original imported gauge texture reference absent");
            var observed=new GaugeRow{rendererPath=PathOf(selected,liveParts[i].transform),mesh=MeshOf(liveParts[i]).name,meshDescriptorSha256=MeshHash(MeshOf(liveParts[i])),sameCanonicalMesh=ReferenceEquals(MeshOf(liveParts[i]),MeshOf(sourceParts[i])),sameCanonicalMaterial=ReferenceEquals(m,sourceParts[i].sharedMaterial),material=material};
            s.gaugeBindings.Add(observed);gauges.Add(JsonUtility.ToJson(observed));
        }
        Need(ReferenceEquals(sourceParts[0].sharedMaterial.GetTexture("baseColorTexture"),sourceParts[1].sharedMaterial.GetTexture("baseColorTexture"))&&ReferenceEquals(sourceParts[0].sharedMaterial.GetTexture("baseColorTexture"),sourceParts[2].sharedMaterial.GetTexture("baseColorTexture")),"Three genuine original gauges no longer share source texture10");
        s.gauges=Hash(string.Join("\n",gauges));return s;
    }
    static bool Equal(Snapshot a,Snapshot b)=>a.hierarchyAndPoses==b.hierarchyAndPoses&&a.meshDescriptors==b.meshDescriptors&&a.rendererStateAndOtherMaterials==b.rendererStateAndOtherMaterials&&a.physics==b.physics&&a.canonicalSource==b.canonicalSource&&a.gauges==b.gauges&&a.renderers==b.renderers&&a.uniqueMeshes==b.uniqueMeshes;
    static void RequireEqual(Snapshot a,Snapshot b){Need(Equal(a,b),"Geometry/UV/index/pose/non-cover-material/physics/source/gauge invariants changed");}
    static string TemplateSignature(Material material)
    {
        var row=Describe(material);row.name="";row.assetPath="";row.guid="";row.localId=0;row.nativeEntityId="";var kept=new List<string>();foreach(string line in row.properties.Split('\n'))
            if(!line.StartsWith("_BaseColor=",StringComparison.Ordinal)&&!line.StartsWith("_Color=",StringComparison.Ordinal)&&!line.StartsWith("_Cull=",StringComparison.Ordinal))kept.Add(line);
        row.properties=string.Join("\n",kept);return JsonUtility.ToJson(row);
    }
    void Rejects(Action action,string label)
    {
        bool rejected=false;try{action();}catch(InvalidOperationException){rejected=true;}
        Need(rejected,"Negative control was accepted: "+label);report.negativeControls.Add(label);
    }
    static void RequireCamera(CameraRow row)
    {
        Need(row.firstPerson&&row.followEnabled&&Mathf.Abs(row.nearClip-.05f)<.00001f&&Mathf.Abs(row.fov-PrototypeFollowCamera.CockpitFieldOfView)<.01f,"Actual enabled production cockpit camera/clip/lens required");
    }
    static CameraRow CameraState(Camera camera,PrototypeFollowCamera rig)
    {
        return new CameraRow{position=camera.transform.position,rotation=camera.transform.rotation,euler=camera.transform.eulerAngles,eye=rig.DriverEyeLocal,pitch=(float)typeof(PrototypeFollowCamera).GetField("cockpitPitch",Hidden).GetValue(rig),fov=camera.fieldOfView,nearClip=camera.nearClipPlane,firstPerson=rig.IsFirstPerson,followEnabled=rig.isActiveAndEnabled,frame=Time.frameCount};
    }
    public static void Observe(NeonSupraGlazingTap tap,Camera camera)
    {
        if(activeCapture==null||camera!=activeCamera||tap.serial==serial)return;tap.serial=serial;
        if(tap.target==positive){activeCapture.positiveObserved=true;return;}if(tap.target==negative){activeCapture.negativeRejected=false;return;}
        activeCapture.selectedCallbacks++;activeCapture.renderedPaths.Add(PathOf(activeRoot,tap.target.transform));
    }
    static void Begin(ScriptableRenderContext context,Camera camera){if(activeCapture!=null&&camera==activeCamera)activeCapture.beginCallbacks++;}
    static void End(ScriptableRenderContext context,Camera camera){if(activeCapture!=null&&camera==activeCamera)activeCapture.endCallbacks++;}
    CaptureRow Capture(string state,string period)
    {
        var row=new CaptureRow{state=state,period=period,frame=Time.frameCount,negativeRejected=true,path=Path.Combine(NeonSupraGlazingValidation.Output,state+"-"+period+".png"),camera=CameraState(main,follow),material=Describe(liveParts[3].sharedMaterial),before=Take()};
        RequireCamera(row.camera);
        var go=new GameObject("Owned exact production camera snapshot");var camera=go.AddComponent<Camera>();camera.CopyFrom(main);camera.enabled=false;camera.transform.SetPositionAndRotation(main.transform.position,main.transform.rotation);
        var rt=new RenderTexture(1920,1080,24);var pixels=new Texture2D(1920,1080,TextureFormat.RGB24,false);var prior=RenderTexture.active;var probes=new List<GameObject>();
        try
        {
            Need(camera.transform.position==main.transform.position&&Quaternion.Angle(camera.transform.rotation,main.transform.rotation)<.001f&&camera.nearClipPlane==main.nearClipPlane&&camera.fieldOfView==main.fieldOfView,"Camera snapshot diverged from production");
            foreach(bool front in new[]{true,false}){var p=GameObject.CreatePrimitive(PrimitiveType.Cube);DestroyImmediate(p.GetComponent<Collider>());p.transform.position=camera.transform.position+camera.transform.forward*(front?.8f:-100f);p.transform.localScale=Vector3.one*.02f;var r=p.GetComponent<Renderer>();p.AddComponent<NeonSupraGlazingTap>().target=r;if(front)positive=r;else negative=r;probes.Add(p);}
            activeCamera=camera;activeCapture=row;activeRoot=selected;serial++;RenderPipelineManager.beginCameraRendering+=Begin;RenderPipelineManager.endCameraRendering+=End;camera.targetTexture=rt;camera.Render();
            Need(row.positiveObserved&&row.negativeRejected,"Real culling positive/negative controls failed");foreach(var p in probes)p.GetComponent<Renderer>().enabled=false;
            row.renderedPaths.Clear();row.selectedCallbacks=row.beginCallbacks=row.endCallbacks=0;serial++;camera.Render();
            Need(row.selectedCallbacks>0&&row.beginCallbacks>0&&row.endCallbacks>0,"Actual selected renderer/SRP observations absent");
            foreach(string suffix in Suffixes)Need(row.renderedPaths.Contains(Prefix+suffix),"Actual camera did not observe original cover/gauge: "+suffix);
            RenderTexture.active=rt;pixels.ReadPixels(new Rect(0,0,1920,1080),0,0);pixels.Apply();var bytes=pixels.EncodeToPNG();File.WriteAllBytes(row.path,bytes);row.sha256=NeonSupraGlazingValidation.Hash(bytes);
            row.after=Take();RequireEqual(row.before,row.after);Need(JsonUtility.ToJson(row.before.cover)==JsonUtility.ToJson(row.after.cover),"Capture altered its bound cover material");row.complete=true;return row;
        }
        finally
        {
            RenderPipelineManager.beginCameraRendering-=Begin;RenderPipelineManager.endCameraRendering-=End;activeCapture=null;activeCamera=null;activeRoot=null;positive=negative=null;camera.targetTexture=null;RenderTexture.active=prior;
            foreach(var p in probes)DestroyImmediate(p);DestroyImmediate(pixels);DestroyImmediate(rt);DestroyImmediate(go);
        }
    }
    void Save()=>File.WriteAllText(Path.Combine(NeonSupraGlazingValidation.Output,"Supra-Glazing-AB.json"),JsonUtility.ToJson(report,true));
    IEnumerator Start()
    {
        var test=Run();while(true)
        {
            bool more;object current=null;try{more=test.MoveNext();if(more)current=test.Current;}
            catch(Exception error){if(liveParts[3]!=null&&installed!=null)liveParts[3].sharedMaterial=installed;report.failure=error.ToString();Save();Debug.LogException(error);NeonSupraGlazingValidation.Finish(false);yield break;}
            if(!more){Save();NeonSupraGlazingValidation.Finish(report.completed);yield break;}yield return current;
        }
    }
    IEnumerator Run()
    {
        report.inputPins=NeonSupraGlazingValidation.InputPins();report.beforeRuntimeSha256=NeonSupraGlazingValidation.BeforeHash;report.currentRuntimeSha256=NeonSupraGlazingValidation.CurrentHash;
        var history=JsonUtility.FromJson<NeonFleetVisualBudgetRunner.Report>(File.ReadAllText(NeonSupraGlazingValidation.BaselineReport));
        Need(history.completed&&history.nativeExecuted&&history.saveIsolated&&history.actualRoutesCovered&&history.vehicles.Count==17,"Actual historical full17 R2 baseline incomplete");
        int oldImages=0;foreach(var v in history.vehicles){Need(v.actualNormalSelectorUsed&&v.actualBoundPoseSteeringChecksPassed&&v.actualBoundPoseSteeringChecks==8&&v.images.Count==5,"Historical route/rig coverage incomplete");foreach(var i in v.images){Need(i.complete&&File.Exists(i.path)&&NeonSupraGlazingValidation.FileHash(i.path)==i.sha256,"Historical PNG missing/changed");oldImages++;if(i.label.StartsWith("cockpit",StringComparison.Ordinal))Need(i.productionCockpitCameraUsed&&i.productionFirstPersonState&&i.productionFollowEnabled&&Mathf.Abs(i.cameraNearClipPlane-.05f)<.00001f,"Historical camera is not genuine production R2");}}
        Need(oldImages==85,"Historical 85-image cohort absent");report.historicalR2BaselineValidated=true;
        double deadline=Time.realtimeSinceStartupAsDouble+420;while(NeonWorldLoading.IsLoading||FindAnyObjectByType<PrototypeCarController>()==null){Need(Time.realtimeSinceStartupAsDouble<deadline,"World load timeout");yield return null;}
        for(int i=0;i<8;i++)yield return null;
        report.saveIsolated=SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false)&&NeonSaveSystem.IsDiagnosticRun&&NeonAudioOutput.TestMuted;Need(report.saveIsolated,"Save/preferences/audio isolation absent");
        car=FindAnyObjectByType<PrototypeCarController>();var selection=car.GetComponent<VillaVehicleSelection>();main=Camera.main;Need(selection!=null&&main!=null,"Normal selector/main camera absent");follow=main.GetComponent<PrototypeFollowCamera>();Need(follow!=null&&follow.isActiveAndEnabled&&!follow.ShowroomActive,"Actual production follow camera absent");
        car.ClearDriverInput();car.enabled=false;car.GetComponent<Rigidbody>().isKinematic=true;
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);var load=typeof(VillaVehicleSelection).GetMethod("LoadVisualAsset",Hidden);Need(apply!=null&&load!=null,"Normal selector/source loader contract absent");Need((bool)apply.Invoke(selection,new object[]{report.vehicleId,false}),"Normal Supra selector failed");
        for(int i=0;i<8;i++)yield return null;
        selected=car.transform.Find("Selected car - "+report.vehicleId);Need(selected!=null&&selection.ActiveVehicleId==report.vehicleId,"Selected real Supra root absent");report.normalSelectorUsed=true;
        var prefab=load.Invoke(null,new object[]{report.vehicleId}) as GameObject;Need(prefab!=null&&AssetDatabase.GetAssetPath(prefab)==NeonSupraGlazingValidation.ModelPath,"Effective source changed");sourceRoot=prefab.transform;report.sourceAssetGuid=AssetDatabase.AssetPathToGUID(NeonSupraGlazingValidation.ModelPath);Need(report.sourceAssetGuid=="fdcbd595fa16c0b4bbc3bd3d74a30b62","Source GUID changed");
        for(int i=0;i<4;i++){liveParts[i]=Exact(selected,Prefix+Suffixes[i]);sourceParts[i]=Exact(sourceRoot,CanonicalPrefix+Suffixes[i]);Need(liveParts[i].sharedMaterials.Length==1&&sourceParts[i].sharedMaterials.Length==1&&ReferenceEquals(MeshOf(liveParts[i]),MeshOf(sourceParts[i])),"Exact one-slot original mesh binding absent");}
        report.exactCoverMatches=1;Need(MeshOf(liveParts[3]).name=="Object_104","Wrong original cover mesh");canonical=sourceParts[3].sharedMaterial;installed=liveParts[3].sharedMaterial;
        Need(canonical.name=="glass"&&canonical.shader.name=="Shader Graphs/glTF-pbrMetallicRoughness"&&!ReferenceEquals(canonical,installed),"A must be the actual unchanged original source material");
        var template=Resources.Load<Material>("NeonAutomotiveGlazing");Need(template!=null&&installed.name=="Supra A80 instrument glazing"&&installed.shader==template.shader,"B must be the actual normally installed reviewed glazing");
        Need(installed.HasProperty("_BaseColor")&&Vector4.Distance(installed.GetColor("_BaseColor"),new Color(.8f,.8f,.8f,.25f))<.00001f&&installed.GetFloat("_Cull")==0,"Installed narrow tint/cull contract differs");
        if(installed.HasProperty("_Color"))Need(Vector4.Distance(installed.GetColor("_Color"),new Color(.8f,.8f,.8f,.25f))<.00001f,"Legacy tint alias differs");
        Need(TemplateSignature(installed)==TemplateSignature(template),"Non-reviewed glazing property/texture/keyword/pass override");
        report.canonicalBeforeMaterial=Describe(canonical);report.normalInstalledMaterial=Describe(installed);report.canonicalBeforeMaterialReferenceUsed=true;
        var visual=selected.GetComponent<ToyotaSupraA80Visuals>();Need(visual!=null&&visual.BoundWheelCount==4&&car.wheels.Length==4,"Four normal bound wheel rigs required");
        var poses=typeof(ToyotaSupraA80Visuals).GetField("poses",Hidden).GetValue(visual) as IEnumerable;var actual=new List<NeonWheelVisualPose>();foreach(var obj in poses)if(obj is NeonWheelVisualPose p)actual.Add(p);Need(actual.Count==4,"Four actual pose observers absent");
        var distinct=new HashSet<WheelCollider>();foreach(var p in actual){Need(p.Collider!=null&&p.Steering!=null&&p.Rolling!=null&&p.Rolling.GetComponentInChildren<Renderer>()!=null,"Actual bound source wheel geometry absent");distinct.Add(p.Collider);bool own=false;foreach(var w in car.wheels)own|=w.collider==p.Collider;Need(own,"Foreign wheel collider binding");}Need(distinct.Count==4,"Duplicate wheel bindings");
        var steering=typeof(PrototypeCarController).GetField("currentSteeringAngle",Hidden);Need(steering!=null,"Production steering telemetry absent");float priorSteering=(float)steering.GetValue(car);var angles=new float[4];for(int i=0;i<4;i++)angles[i]=car.wheels[i].collider.steerAngle;string physicsBefore=Physics(car);
        try{foreach(int sign in new[]{1,-1}){steering.SetValue(car,4f*sign);foreach(var w in car.wheels)w.collider.steerAngle=w.steering?12f*sign:0;yield return new WaitForSecondsRealtime(.4f);foreach(var p in actual){Need(Quaternion.Angle(p.Steering.localRotation,Quaternion.AngleAxis(p.Collider.steerAngle,Vector3.up))<.1f,"Actual rendered-frame wheel pose did not follow its collider");report.boundPoseSteeringChecks++;}}}
        finally{steering.SetValue(car,priorSteering);for(int i=0;i<4;i++)car.wheels[i].collider.steerAngle=angles[i];}
        for(int i=0;i<4;i++)yield return null;Need(Physics(car)==physicsBefore&&report.boundPoseSteeringChecks==8,"Temporary steering controls were not restored");report.actualBoundPoseSteeringPassed=true;
        foreach(var r in selected.GetComponentsInChildren<Renderer>(true)){Need(r.GetComponents<Renderer>().Length==1,"Exact per-renderer callback ownership required");var tap=r.gameObject.AddComponent<NeonSupraGlazingTap>();tap.target=r;taps.Add(tap);}
        var toggle=typeof(PrototypeFollowCamera).GetMethod("ToggleView",Hidden);Need(toggle!=null,"Production view cycle absent");for(int i=0;!follow.IsFirstPerson&&i<4;i++)toggle.Invoke(follow,null);Need(follow.IsFirstPerson&&!follow.ForceChaseView,"Normal cockpit mode absent");for(int i=0;i<4;i++)yield return null;follow.PrepareAfterWorldLoad();
        report.initial=Take();var lighting=FindAnyObjectByType<NeonCityLighting>();Need(lighting!=null,"Actual world lighting absent");
        foreach(bool night in new[]{false,true})
        {
            lighting.SetNight(night);yield return new WaitForSecondsRealtime(2);Need(lighting.SkyReflectionReady,"Actual day/night reflections not ready");follow.PrepareAfterWorldLoad();
            var pair=new Pair{period=night?"night":"day"};var invariant=Take();
            try
            {
                liveParts[3].sharedMaterial=canonical;Need(ReferenceEquals(liveParts[3].sharedMaterial,sourceParts[3].sharedMaterial),"A is not the canonical original material reference");pair.A=Capture("A-source",pair.period);
                liveParts[3].sharedMaterial=installed;Need(ReferenceEquals(liveParts[3].sharedMaterial,installed),"B is not the actual normal installed material reference");pair.B=Capture("B-glazing",pair.period);
                RequireEqual(invariant,pair.A.before);RequireEqual(pair.A.after,pair.B.before);RequireEqual(pair.B.before,pair.B.after);RequireEqual(invariant,Take());
                Need(JsonUtility.ToJson(pair.A.camera)==JsonUtility.ToJson(pair.B.camera),"A/B production camera/frame changed");pair.sameFrame=pair.A.frame==pair.B.frame;Need(pair.sameFrame,"A/B must render in the same live frame");
                pair.sourceCoverStillEnabled=liveParts[3].enabled&&liveParts[3].gameObject.activeInHierarchy&&!liveParts[3].forceRenderingOff;pair.originalGaugeTextureReferences=true;pair.invariantsPassed=true;
                pair.pixelBytesDiffer=pair.A.sha256!=pair.B.sha256;
            }
            finally{liveParts[3].sharedMaterial=installed;}
            report.pairs.Add(pair);Save();
        }
        // Pure-data negatives: never hide a real renderer or fake a material.
        Rejects(()=>Exact(selected,CanonicalPrefix+Suffixes[3]),"Actual canonical-vs-live wrong-prefix selector rejected");
        Rejects(()=>RequireOne(2,Prefix+Suffixes[3]),"Duplicate-selector count rejected without changing the hierarchy");
        foreach(string field in new[]{"hierarchyAndPoses","meshDescriptors","rendererStateAndOtherMaterials","physics","canonicalSource","gauges"})
        {
            var altered=JsonUtility.FromJson<Snapshot>(JsonUtility.ToJson(report.initial));typeof(Snapshot).GetField(field).SetValue(altered,"deliberately changed control");
            Rejects(()=>RequireEqual(report.initial,altered),"Changed "+field+" descriptor rejected");
        }
        var invalidCamera=CameraState(main,follow);invalidCamera.nearClip=.3f;Rejects(()=>RequireCamera(invalidCamera),"Wrong near-clip metadata rejected without moving the real camera");
        invalidCamera=CameraState(main,follow);invalidCamera.firstPerson=false;Rejects(()=>RequireCamera(invalidCamera),"Non-first-person metadata rejected without changing the real view");
        Rejects(()=>Need(ReferenceEquals(installed,canonical),"not canonical"),"Installed material cannot substitute for actual canonical A reference");
        foreach(var tap in taps)Destroy(tap);report.final=Take();
        // Frame-driven roll/light changes between day/night are outside the
        // pair comparison; each pair separately proved all same-frame invariants.
        report.sourceInputsUnchanged=true;foreach(var pin in report.inputPins)Need(NeonSupraGlazingValidation.FileHash(pin.path)==pin.sha256,"On-disk source/evidence changed: "+pin.path);
        report.coverKeptActive=true;report.nativeInvariantsPassed=report.pairs.Count==2&&report.pairs.TrueForAll(p=>p.invariantsPassed&&p.sameFrame&&p.sourceCoverStillEnabled&&p.originalGaugeTextureReferences);
        report.completed=report.nativeInvariantsPassed&&report.actualBoundPoseSteeringPassed&&report.sourceInputsUnchanged;
    }
}
#endif
