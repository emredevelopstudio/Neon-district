#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

// Explicit native source compatibility, not a forest/world/FPS acceptance.
// The old shader exists only in memory under a different name. Original tree
// materials, geometry, UVs, textures and all source files remain untouched.
public static class NeonForestShaderCompatibilityValidation
{
    const string Self="Assets/Editor/ForestShader20261116/NeonForestShaderCompatibilityValidation.cs";
    const string Old="WorldRecovery20261116/GroundGrass/Backup/GrassWind.shader";
    const string Current="Assets/Resources/NeonLandscape/GrassWind.shader";
    const string Bank="Assets/Resources/NeonForest/Bank.asset";
    const string OldSha="0c8a0bc869475e5ea6d31ed01e0359bb549443dd37389dc23b72856a55708822";
    const string CurrentSha="fc66ca1eabfdbf514c2f0d70ef03dacca44789d65f86e70940112387e992bac5";
    const int Pixels=512;
    static readonly string[] Added={"_GroundedSward","_GroundAlbedoScale","_GroundCanopy"};
    [Serializable] public sealed class Pin{public string path,sha256;}
    [Serializable] public sealed class Row
    {
        public string id,mesh,material,commonPropertySha256,oldPng,currentPng,repeatPng,activatedPng,positivePng;
        public string oldRgbaSha256,currentRgbaSha256,repeatRgbaSha256;
        public int vertices,triangles,foregroundPixels,differentPixels,repeatDifferentPixels,activatedGroundFlagsDifferentPixels,positiveTintDifferentPixels,compiledPasses;
        public bool defaultsMeasured,commonPropertiesExact,exactPixels,repeatExact,positiveControl,passed;
        public float groundedSward,groundAlbedoScale,groundCanopy;
    }
    [Serializable] public sealed class Report
    {
        public string utc,finishedUtc,unity,graphicsApi,device,error,oldShaderSha256,currentShaderSha256;
        public string scope="Four actual repaired fir branch/dead-branch near/middle cache meshes/materials. All original shader properties, textures, UV transforms and render state compared; actual defaults0/1/0 measured. Graphics-enabled native URP old shader (temporary alias) versus current shader, same actual meshes/camera/light, clone-only wind0, no MSAA/post/fog/shadows. Exact RGBA bytes and repeated-current/positive-tint controls. Activated ground flags are reported separately, not treated as the legacy tree state. Not whole-world, driving, density, Windows or FPS acceptance.";
        public bool completed,passed,sourceFilesUnchanged,shaderPropertySetsExact,temporaryShaderOnly=true,originalAssetWrites=false,worldAccepted=false,windowsTested=false,fpsMeasured=false;
        public List<Pin> pins=new List<Pin>();public List<Row> rows=new List<Row>();
    }
    static void Need(bool b,string m){if(!b)throw new InvalidOperationException(m);}
    static string Digest(byte[] data){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(data)).Replace("-","").ToLowerInvariant();}
    static string Hash(string p)=>Digest(File.ReadAllBytes(p));
    static int Bits(float f)=>BitConverter.SingleToInt32Bits(f);
    static string Key(Object o){if(o==null)return "NULL";Need(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out string guid,out long id),"Persistent texture identity required");return guid+"/"+id;}
    static string Common(Material m,Shader oldShader)
    {
        using(var s=new MemoryStream())using(var w=new BinaryWriter(s))
        {
            w.Write(m.renderQueue);w.Write(m.enableInstancing);w.Write(m.doubleSidedGI);w.Write((int)m.globalIlluminationFlags);
            foreach(string tag in new[]{"RenderPipeline","RenderType","Queue"})w.Write(m.GetTag(tag,false,""));
            var keywords=m.shaderKeywords.OrderBy(x=>x,StringComparer.Ordinal).ToArray();w.Write(keywords.Length);foreach(string k in keywords)w.Write(k);
            w.Write(m.passCount);for(int p=0;p<m.passCount;p++){string name=m.GetPassName(p);w.Write(name);w.Write(m.GetShaderPassEnabled(name));}
            w.Write(oldShader.GetPropertyCount());
            for(int p=0;p<oldShader.GetPropertyCount();p++)
            {
                string name=oldShader.GetPropertyName(p);var type=oldShader.GetPropertyType(p);Need(m.HasProperty(name),"Original shader property missing: "+name);w.Write(name);w.Write((int)type);
                void F(float f)=>w.Write(Bits(f));
                switch(type)
                {
                    case ShaderPropertyType.Color:var c=m.GetColor(name);F(c.r);F(c.g);F(c.b);F(c.a);break;
                    case ShaderPropertyType.Vector:var v=m.GetVector(name);F(v.x);F(v.y);F(v.z);F(v.w);break;
                    case ShaderPropertyType.Float:case ShaderPropertyType.Range:F(m.GetFloat(name));break;
                    case ShaderPropertyType.Int:w.Write(m.GetInteger(name));break;
                    case ShaderPropertyType.Texture:w.Write(Key(m.GetTexture(name)));var scale=m.GetTextureScale(name);var offset=m.GetTextureOffset(name);F(scale.x);F(scale.y);F(offset.x);F(offset.y);break;
                    default:throw new InvalidOperationException("Unsupported actual source shader property");
                }
            }
            w.Flush();return Digest(s.ToArray());
        }
    }
    static Material Clone(Material source,Shader shader)
    {
        var m=new Material(shader){name="Owned compatibility clone"};m.CopyPropertiesFromMaterial(source);m.shader=shader;
        m.shaderKeywords=source.shaderKeywords;m.renderQueue=source.renderQueue;m.enableInstancing=source.enableInstancing;m.doubleSidedGI=source.doubleSidedGI;m.globalIlluminationFlags=source.globalIlluminationFlags;
        for(int p=0;p<source.passCount;p++){string name=source.GetPassName(p);m.SetShaderPassEnabled(name,source.GetShaderPassEnabled(name));}
        return m;
    }
    static int Compile(Material m)
    {for(int p=0;p<m.passCount;p++)ShaderUtil.CompilePass(m,p,true);Need(m.shader.isSupported&&!ShaderUtil.ShaderHasError(m.shader),"Actual source shader compilation failed: "+m.shader.name);return m.passCount;}
    static Color32[] Capture(Camera camera,Renderer renderer,Material m,RenderTexture rt,string path)
    {
        renderer.sharedMaterial=m;camera.targetTexture=rt;camera.Render();camera.Render();
        var image=new Texture2D(Pixels,Pixels,TextureFormat.RGBA32,false,false);var previous=RenderTexture.active;
        try{RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,Pixels,Pixels),0,0);image.Apply();File.WriteAllBytes(path,image.EncodeToPNG());return image.GetPixels32();}
        finally{RenderTexture.active=previous;Object.DestroyImmediate(image);}
    }
    static int Different(Color32[] a,Color32[] b)
    {Need(a.Length==b.Length,"Actual capture dimensions differ");int n=0;for(int i=0;i<a.Length;i++)if(!a[i].Equals(b[i]))n++;return n;}
    static string PixelHash(Color32[] p){var b=new byte[p.Length*4];for(int i=0;i<p.Length;i++){b[i*4]=p[i].r;b[i*4+1]=p[i].g;b[i*4+2]=p[i].b;b[i*4+3]=p[i].a;}return Digest(b);}
    public static void Run()
    {
        string[] a=Environment.GetCommandLineArgs();int p=Array.IndexOf(a,"-neon-forest-shader-output");string folder=p>=0&&p+1<a.Length?a[p+1]:"Tools/ForestShader20261116/Native01";
        try{Validate(folder);if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static Report Validate(string outputFolder)
    {
        Need(!Application.isPlaying&&SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"Graphics-enabled isolated native Editor required");
        Need(!string.IsNullOrEmpty(outputFolder),"Explicit fresh shader proof output required");Directory.CreateDirectory(outputFolder);string reportPath=Path.Combine(outputFolder,"Report.json");Need(!File.Exists(reportPath),"Retain previous shader evidence; use a fresh output folder");
        var r=new Report{utc=DateTime.UtcNow.ToString("o"),unity=Application.unityVersion,graphicsApi=SystemInfo.graphicsDeviceType.ToString(),device=SystemInfo.graphicsDeviceName,oldShaderSha256=Hash(Old),currentShaderSha256=Hash(Current)};
        Shader oldShader=null;GameObject root=null;Scene scene=default;RenderTexture rt=null;var clones=new List<Material>();
        bool async=ShaderUtil.allowAsyncCompilation,fog=RenderSettings.fog;var ambient=RenderSettings.ambientMode;var ambientColor=RenderSettings.ambientLight;float rain=Shader.GetGlobalFloat("_NeonWeatherRain"),wet=Shader.GetGlobalFloat("_NeonWeatherWetness");
        try
        {
            NeonMapEditorProjectGuard.Require();Need(r.oldShaderSha256==OldSha&&r.currentShaderSha256==CurrentSha,"Exact reviewed shader source transition differs");
            var pins=new SortedDictionary<string,string>(StringComparer.Ordinal);
            void Pin(string p){if(File.Exists(p)){pins[p]=Hash(p);if(File.Exists(p+".meta"))pins[p+".meta"]=Hash(p+".meta");}}
            foreach(string p in new[]{Self,Old,Current,Bank,"Packages/manifest.json","Packages/packages-lock.json","ProjectSettings/GraphicsSettings.asset","ProjectSettings/QualitySettings.asset"})Pin(p);
            var bank=AssetDatabase.LoadAssetAtPath<NeonForestBank>(Bank);Need(bank!=null&&bank.species.Length==3&&bank.species[1].name=="fir_sapling_medium","Actual installed fir source bank required");
            var selected=new[]{bank.species[1].near[0],bank.species[1].near[2],bank.species[1].middle[0],bank.species[1].middle[2]};
            foreach(var part in selected){Need(part.mesh!=null&&part.material!=null,"Actual four repaired mesh/material parts required");Pin(AssetDatabase.GetAssetPath(part.mesh));foreach(string p in AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(part.material),true))Pin(p);}
            foreach(var p in pins)r.pins.Add(new Pin{path=p.Key,sha256=p.Value});
            ShaderUtil.allowAsyncCompilation=false;
            string oldSource=File.ReadAllText(Old),declaration="Shader \"NeonDistrict/Instanced Meadow Wind\"";Need(oldSource.Contains(declaration),"Reviewed original shader declaration missing");
            oldShader=ShaderUtil.CreateShaderAsset(oldSource.Replace(declaration,"Shader \"Hidden/NeonDistrict/ForestLegacyCompatibility20261116\""),false);Need(oldShader!=null&&!ShaderUtil.ShaderHasError(oldShader),"Temporary actual legacy shader failed");
            var current=AssetDatabase.LoadAssetAtPath<Shader>(Current);Need(current!=null&&current.isSupported,"Current actual forest shader unavailable");
            var oldProperties=Enumerable.Range(0,oldShader.GetPropertyCount()).Select(oldShader.GetPropertyName).ToHashSet(StringComparer.Ordinal);var properties=Enumerable.Range(0,current.GetPropertyCount()).Select(current.GetPropertyName).ToHashSet(StringComparer.Ordinal);
            r.shaderPropertySetsExact=properties.Except(oldProperties).OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(Added.OrderBy(x=>x,StringComparer.Ordinal))&&oldProperties.All(properties.Contains);Need(r.shaderPropertySetsExact,"Only the three reviewed shader properties may be added");
            scene=EditorSceneManager.NewPreviewScene();root=new GameObject("Owned native legacy fir shader comparison");SceneManager.MoveGameObjectToScene(root,scene);
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.52f,.54f,.57f);RenderSettings.fog=false;Shader.SetGlobalFloat("_NeonWeatherRain",0);Shader.SetGlobalFloat("_NeonWeatherWetness",0);
            var lightGo=new GameObject("Fixed neutral sun");lightGo.transform.SetParent(root.transform,false);var sun=lightGo.AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.3f;sun.shadows=LightShadows.None;lightGo.transform.rotation=Quaternion.Euler(38,-30,0);
            var cameraGo=new GameObject("Actual native leaf shader camera");cameraGo.transform.SetParent(root.transform,false);var camera=cameraGo.AddComponent<Camera>();camera.enabled=false;camera.scene=scene;camera.overrideSceneCullingMask=EditorSceneManager.GetSceneCullingMask(scene);camera.cameraType=CameraType.Preview;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.12f,.15f,.19f,1);camera.orthographic=true;camera.aspect=1;camera.nearClipPlane=.01f;camera.farClipPlane=100;camera.allowHDR=false;var data=camera.GetUniversalAdditionalCameraData();data.renderPostProcessing=false;data.renderShadows=false;
            rt=new RenderTexture(Pixels,Pixels,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=1};
            var subject=new GameObject("Actual fir cache part");subject.transform.SetParent(root.transform,false);var filter=subject.AddComponent<MeshFilter>();var renderer=subject.AddComponent<MeshRenderer>();renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            for(int i=0;i<selected.Length;i++)
            {
                var part=selected[i];var row=new Row{id=i<2?"near-"+(i==0?"branches":"dead-branches"):"middle-"+(i==2?"branches":"dead-branches"),mesh=AssetDatabase.GetAssetPath(part.mesh),material=AssetDatabase.GetAssetPath(part.material),vertices=part.mesh.vertexCount};r.rows.Add(row);for(int s=0;s<part.mesh.subMeshCount;s++)row.triangles+=(int)part.mesh.GetIndexCount(s)/3;
                Need(part.material.shader==current&&part.mesh.subMeshCount==1,"Actual four-part source shader/topology differs");
                row.groundedSward=part.material.GetFloat(Added[0]);row.groundAlbedoScale=part.material.GetFloat(Added[1]);row.groundCanopy=part.material.GetFloat(Added[2]);row.defaultsMeasured=Bits(row.groundedSward)==Bits(0)&&Bits(row.groundAlbedoScale)==Bits(1)&&Bits(row.groundCanopy)==Bits(0);Need(row.defaultsMeasured,"An actual tree material enables the grass-only branch");
                var a=Clone(part.material,oldShader);var b=Clone(part.material,current);clones.Add(a);clones.Add(b);row.compiledPasses=Compile(a)+Compile(b);
                row.commonPropertySha256=Common(part.material,oldShader);row.commonPropertiesExact=Common(a,oldShader)==row.commonPropertySha256&&Common(b,oldShader)==row.commonPropertySha256;Need(row.commonPropertiesExact,"Original actual material properties, keywords, textures or render state changed on clones");
                a.SetFloat("_Wind",0);b.SetFloat("_Wind",0);filter.sharedMesh=part.mesh;
                var bounds=part.mesh.bounds;float extent=Mathf.Max(bounds.size.magnitude,.1f);camera.transform.position=bounds.center+new Vector3(.45f,.08f,1).normalized*extent*3;camera.transform.LookAt(bounds.center);camera.orthographicSize=extent*.59f;
                // Alternate both actual shader variants before the recorded set.
                renderer.sharedMaterial=a;camera.targetTexture=rt;for(int warm=0;warm<4;warm++){renderer.sharedMaterial=(warm&1)==0?a:b;camera.Render();}
                string prefix=Path.Combine(outputFolder,row.id);row.currentPng=prefix+"-CURRENT.png";row.oldPng=prefix+"-LEGACY.png";row.repeatPng=prefix+"-CURRENT-REPEAT.png";row.activatedPng=prefix+"-GROUND-FLAGS-POSITIVE.png";row.positivePng=prefix+"-TINT-POSITIVE.png";
                var currentPixels=Capture(camera,renderer,b,rt,row.currentPng);var oldPixels=Capture(camera,renderer,a,rt,row.oldPng);var repeat=Capture(camera,renderer,b,rt,row.repeatPng);
                row.currentRgbaSha256=PixelHash(currentPixels);row.oldRgbaSha256=PixelHash(oldPixels);row.repeatRgbaSha256=PixelHash(repeat);row.differentPixels=Different(currentPixels,oldPixels);row.repeatDifferentPixels=Different(currentPixels,repeat);row.exactPixels=row.differentPixels==0;row.repeatExact=row.repeatDifferentPixels==0;
                Color32 background=currentPixels[0];row.foregroundPixels=currentPixels.Count(p=>!p.Equals(background));
                b.SetFloat("_GroundedSward",1);b.SetFloat("_GroundCanopy",1);var activated=Capture(camera,renderer,b,rt,row.activatedPng);row.activatedGroundFlagsDifferentPixels=Different(currentPixels,activated);b.SetFloat("_GroundedSward",0);b.SetFloat("_GroundCanopy",0);
                b.SetColor("_BaseColor",new Color(1,.01f,1,1));var positive=Capture(camera,renderer,b,rt,row.positivePng);row.positiveTintDifferentPixels=Different(currentPixels,positive);row.positiveControl=row.positiveTintDifferentPixels>100;
                row.passed=row.defaultsMeasured&&row.commonPropertiesExact&&row.exactPixels&&row.repeatExact&&row.foregroundPixels>100&&row.positiveControl;
                Need(row.passed,"Actual legacy/default forest RGBA comparison failed: "+row.id+" differences="+row.differentPixels+" repeat="+row.repeatDifferentPixels+" foreground="+row.foregroundPixels+" positive="+row.positiveTintDifferentPixels);
            }
            r.sourceFilesUnchanged=r.pins.All(p=>File.Exists(p.path)&&Hash(p.path)==p.sha256);Need(r.sourceFilesUnchanged,"Original source bytes changed during actual shader comparison");r.passed=true;
        }
        catch(Exception e){r.error=e.ToString();throw;}
        finally
        {
            ShaderUtil.allowAsyncCompilation=async;RenderSettings.fog=fog;RenderSettings.ambientMode=ambient;RenderSettings.ambientLight=ambientColor;Shader.SetGlobalFloat("_NeonWeatherRain",rain);Shader.SetGlobalFloat("_NeonWeatherWetness",wet);
            if(root!=null)Object.DestroyImmediate(root);if(scene.IsValid())EditorSceneManager.ClosePreviewScene(scene);foreach(var m in clones)if(m!=null)Object.DestroyImmediate(m);if(oldShader!=null)Object.DestroyImmediate(oldShader);if(rt!=null){rt.Release();Object.DestroyImmediate(rt);}
            r.completed=true;r.finishedUtc=DateTime.UtcNow.ToString("o");if(r.pins.Count>0)r.sourceFilesUnchanged=r.pins.All(p=>File.Exists(p.path)&&Hash(p.path)==p.sha256);r.passed&=r.sourceFilesUnchanged;File.WriteAllText(reportPath,JsonUtility.ToJson(r,true),new UTF8Encoding(false));
        }
        return r;
    }
}
#endif
