#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Options are tested in an empty scene and an explicitly isolated preference
// store. No player save, imported asset or user's settings are touched.
public static class NeonGraphicsOptionsValidation
{
    struct QualitySnapshot
    {
        public int mip, vsync;
        public AnisotropicFiltering anisotropy;
        public bool reflections;
        public RenderPipelineAsset pipeline;
    }
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const string Prefix = "NeonDistrict.Settings.v1.";
    public static void Run()=>Validate(true);
    public static void ValidateBeforeBuild()=>Validate(false);
    static void Validate(bool exitAfterwards)
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Graphics validation requires a separate batch Editor");
        int count = 0,exitCode = 0;
        int originalQuality=QualitySettings.GetQualityLevel(),originalCap=Application.targetFrameRate;
        float originalGrassDetail=NeonInstancedGrass.DetailScale,originalTreeDetail=NeonNaturePresentation.DetailScale;
        var originalProfiles=new QualitySnapshot[QualitySettings.names.Length];
        for(int i=0;i<originalProfiles.Length;i++)
        {
            QualitySettings.SetQualityLevel(i,false);
            originalProfiles[i]=new QualitySnapshot {mip=QualitySettings.globalTextureMipmapLimit,
                vsync=QualitySettings.vSyncCount,anisotropy=QualitySettings.anisotropicFiltering,
                reflections=QualitySettings.realtimeReflectionProbes,pipeline=QualitySettings.renderPipeline};
        }
        QualitySettings.SetQualityLevel(originalQuality,false);
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
            NeonEditorTestPlayerPrefs.ClearMemory();
            NeonEditorTestPlayerPrefs.SetInt(Prefix + "Initialized", 1);
            NeonEditorTestPlayerPrefs.SetInt(Prefix + "Quality", 5);
            NeonEditorTestPlayerPrefs.SetInt(Prefix + "ShadowDetail", 0);
            NeonEditorTestPlayerPrefs.SetInt(Prefix + "Shadows", 0);
            NeonEditorTestPlayerPrefs.SetInt(Prefix + "TextureQuality", 0);
            NeonEditorTestPlayerPrefs.SetInt(Prefix + "AntiAliasing", 6);
            NeonEditorTestPlayerPrefs.SetInt(Prefix + "VegetationQuality", 0);
            NeonEditorTestPlayerPrefs.SetInt(Prefix + "RenderResolution", 2);
            NeonEditorTestPlayerPrefs.SetInt(Prefix + "Brightness", 125);
            NeonEditorTestPlayerPrefs.SetInt(Prefix + "Gamma", 112);
            NeonEditorTestPlayerPrefs.SetInt(Prefix + "FPS", 3);
            var camera = new GameObject("Unified graphics camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            var sun = new GameObject("Unified graphics sun").AddComponent<Light>();
            sun.type = LightType.Directional; RenderSettings.sun = sun;
            var settings = Create();
            Check((int)Get(settings,"fps")==3,"legacy unlimited FPS index changed",ref count);
            Check((int)Get(settings,"quality")==5,"saved Ultra mode changed",ref count);
            Check((int)Get(settings,"brightness")==125 && (int)Get(settings,"gamma")==112,"display calibration changed on migration",ref count);
            var active = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            Check(active.renderScale==1f && active.msaaSampleCount==NeonGraphicsQuality.ProfileMsaa(5) && NeonGraphicsPresentation.ProfileAntialiasing==NeonGraphicsQuality.ProfileAntialiasing(5),"hidden legacy AA/upscaling weakened Ultra",ref count);
            Check(sun.shadows==LightShadows.Soft && active.shadowCascadeCount==4 && active.mainLightShadowmapResolution==4096 && active.shadowDistance==165f,"hidden legacy shadow preferences weakened Ultra",ref count);
            Check(QualitySettings.globalTextureMipmapLimit==0,"hidden legacy texture preference weakened Ultra",ref count);
            Check(NeonInstancedGrass.DetailScale==1.25f && NeonNaturePresentation.DetailScale==1.25f,"hidden legacy vegetation preference weakened Ultra",ref count);
            var general=(int[])typeof(NeonGameSettings).GetField("GeneralRows",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
            var groups=(int[][])typeof(NeonGameSettings).GetField("GarageGroups",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
            foreach(var rows in new[]{general,groups[0]})
            {
                Check(Array.FindAll(rows,r=>r==0).Length==1,"graphics mode duplicated or missing",ref count);
                foreach(int removed in new[]{9,10,14,32,33,34,35,36,37,38})
                    Check(Array.IndexOf(rows,removed)<0,"removed detail row remains visible: "+removed,ref count);
                foreach(int display in new[]{1,2,3,4,30,31})
                    Check(Array.IndexOf(rows,display)>=0,"display or FPS setting missing: "+display,ref count);
            }
            foreach(int level in new[]{1,2,3,4,5})
            {
                Set(settings,"quality",level);Call(settings,"SetPresetGraphicsDefaults");Call(settings,"Apply",false);
                active=QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
                Check(NeonGraphicsQuality.Premium(level)==(level>=4),"quality rendering tier: "+level,ref count);
                if (level >= 4)
                    Check(active.additionalLightsShadowResolutionTierHigh == (level == 5 ? 2048 : 1024) &&
                        active.additionalLightsShadowmapResolution == (level == 5 ? 4096 : 2048),"spot shadow budget: "+level,ref count);
                Check(Mathf.Approximately(active.renderScale, level == 3 ? .9f : 1f),"preset render scale: "+level,ref count);
                if (level == 3)
                    Check(active.upscalingFilter == UpscalingFilterSelection.STP,"High temporal upscaling",ref count);
                if (level == 3 || level == 5)
                    Check(NeonGraphicsQuality.ProfileAntialiasing(level) == 6,"temporal AA: "+level,ref count);
                Check(active.msaaSampleCount==NeonGraphicsQuality.ProfileMsaa(level),"AA not controlled by mode: "+level,ref count);
                Check(active.shadowCascadeCount==(level==1?1:level==5?4:2),"cascades not controlled by mode: "+level,ref count);
                Check(sun.shadows==(level==1?LightShadows.Hard:LightShadows.Soft),"sun shadows not controlled by mode: "+level,ref count);
                Check(QualitySettings.globalTextureMipmapLimit==(level==1?2:level==2?1:0),"texture quality not controlled by mode: "+level,ref count);
                Call(settings,"Save");UnityEngine.Object.DestroyImmediate(settings.gameObject);settings=Create();
                Check((int)Get(settings,"quality")==level,"mode failed to reload: "+level,ref count);
                Check((int)Get(settings,"brightness")==125 && (int)Get(settings,"gamma")==112,"calibration changed after mode reload",ref count);
            }
            Set(settings,"fps",4);Call(settings,"Apply",false);Call(settings,"Save");
            Check(Application.targetFrameRate==144,"144 FPS display limit failed",ref count);
            UnityEngine.Object.DestroyImmediate(settings.gameObject);settings=Create();
            Check((int)Get(settings,"fps")==4 && (int)Get(settings,"quality")==5,"FPS or Ultra failed to reload",ref count);
            Call(settings,"Change",0,1);
            Check((int)Get(settings,"quality")==1 && sun.shadows==LightShadows.Hard,"mode wrap Ultra to Low failed",ref count);
            Call(settings,"Change",0,-1);
            active=QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            Check((int)Get(settings,"quality")==5 && active.msaaSampleCount==NeonGraphicsQuality.ProfileMsaa(5) && sun.shadows==LightShadows.Soft,"mode wrap Low to Ultra failed",ref count);
            Call(settings,"Change",39,1);
            Check(!NeonGraphicsQuality.Premium(5) && NeonGraphicsQuality.WorldRenderer(5,true)==0,"Ultra performance switch",ref count);
            UnityEngine.Object.DestroyImmediate(settings.gameObject);settings=Create();
            Check(!NeonGraphicsQuality.Premium(5),"saved performance switch",ref count);
            Call(settings,"Change",39,1);
            Check(NeonGraphicsQuality.Premium(5),"Ultra quality switch",ref count);
            var graphics=settings.GetComponent<NeonGraphicsPresentation>();
            Check(Mathf.Abs(graphics.ExposureEV-Mathf.Log(1.25f,2f))<.0001f && Mathf.Abs(graphics.Gamma-1.12f)<.0001f,"calibration no longer matches saved values",ref count);
            UnityEngine.Object.DestroyImmediate(settings.gameObject);UnityEngine.Object.DestroyImmediate(camera.gameObject);
            RenderSettings.sun=null;UnityEngine.Object.DestroyImmediate(sun.gameObject);
            Vector3 eye=new Vector3(0,0,-10),wall=new Vector3(10,10,1);
            Check(NeonInteriorVehicleVisibility.CoversBounds(Matrix4x4.identity,Vector3.zero,wall,eye,new Bounds(new Vector3(0,0,5),Vector3.one*2)),"solid wall did not cover target",ref count);
            Check(!NeonInteriorVehicleVisibility.CoversBounds(Matrix4x4.identity,Vector3.zero,wall,eye,new Bounds(new Vector3(15,0,5),Vector3.one*2)),"partial wall coverage falsely hid target",ref count);
            Check(!NeonInteriorVehicleVisibility.CoversBounds(Matrix4x4.identity,Vector3.zero,wall,eye,new Bounds(new Vector3(0,0,-5),Vector3.one)),"target before wall was hidden",ref count);
            Check(!NeonInteriorVehicleVisibility.CoversBounds(Matrix4x4.identity,Vector3.zero,wall,Vector3.zero,new Bounds(new Vector3(0,0,5),Vector3.one)),"camera inside box falsely hid target",ref count);
            Check(!NeonInteriorVehicleVisibility.CoversBounds(Matrix4x4.identity,Vector3.zero,wall,eye,new Bounds(new Vector3(0,0,.5f),Vector3.one*2)),"target crossing wall was hidden",ref count);
            bool doorLeft=NeonInteriorVehicleVisibility.CoversBounds(Matrix4x4.identity,new Vector3(-3,0,0),new Vector3(2,4,1),eye,new Bounds(new Vector3(0,0,5),Vector3.one));
            bool doorRight=NeonInteriorVehicleVisibility.CoversBounds(Matrix4x4.identity,new Vector3(3,0,0),new Vector3(2,4,1),eye,new Bounds(new Vector3(0,0,5),Vector3.one));
            Check(!doorLeft&&!doorRight,"separate wall pieces incorrectly closed an open doorway",ref count);
            var roofTransform=Matrix4x4.TRS(new Vector3(0,5,0),Quaternion.identity,new Vector3(20,.3f,20)).inverse;
            Check(NeonRoofShadowGuard.CoversDirectionalBounds(roofTransform,Vector3.zero,Vector3.one,Vector3.up,new Bounds(Vector3.zero,new Vector3(2,2,4))),"closed roof failed to cover caster",ref count);
            Check(!NeonRoofShadowGuard.CoversDirectionalBounds(roofTransform,Vector3.zero,Vector3.one,Vector3.up,new Bounds(new Vector3(12,0,0),Vector3.one)),"roof missed an exposed caster",ref count);
            Check(!NeonRoofShadowGuard.CoversDirectionalBounds(roofTransform,Vector3.zero,Vector3.one,Vector3.up,new Bounds(new Vector3(0,6,0),Vector3.one)),"caster above roof was omitted",ref count);
            Check(!NeonRoofShadowGuard.CoversDirectionalBounds(roofTransform,Vector3.zero,Vector3.one,Vector3.right,new Bounds(Vector3.zero,Vector3.one)),"parallel uncovered rays accepted",ref count);
            Check(!NeonRoofShadowGuard.CoversDirectionalBounds(roofTransform,Vector3.zero,Vector3.one,Vector3.up,new Bounds(new Vector3(0,5,0),Vector3.one)),"caster intersecting roof was omitted",ref count);
            Check(!NeonRoofShadowGuard.CoversDirectionalBounds(roofTransform,Vector3.zero,Vector3.one,new Vector3(float.NaN,1,0),new Bounds(Vector3.zero,Vector3.one)),"nonfinite light direction accepted",ref count);
            var edgeCaster=new Bounds(new Vector3(8.8f,0,0),Vector3.one);
            Check(NeonRoofShadowGuard.CoversDirectionalBounds(roofTransform,Vector3.zero,Vector3.one,Vector3.up,edgeCaster),"covered edge caster rejected before filter padding",ref count);
            edgeCaster.Expand(2f);
            Check(!NeonRoofShadowGuard.CoversDirectionalBounds(roofTransform,Vector3.zero,Vector3.one,Vector3.up,edgeCaster),"filter-expanded exposed caster omitted",ref count);
            Debug.Log("NEON GRAPHICS OPTIONS PASS checks="+count+"; one visible graphics mode; five coherent native modes including shadows; stale hidden preferences repaired; display calibration and FPS preserved; all modes reloaded; conservative interior, roof and filter-padding coverage cases");
        }
        catch (Exception error) { Debug.LogException(error); exitCode=1; }
        finally
        {
            for(int i=0;i<originalProfiles.Length;i++)
            {
                QualitySettings.SetQualityLevel(i,false);
                var state=originalProfiles[i];
                QualitySettings.globalTextureMipmapLimit=state.mip;
                QualitySettings.vSyncCount=state.vsync;
                QualitySettings.anisotropicFiltering=state.anisotropy;
                QualitySettings.realtimeReflectionProbes=state.reflections;
                QualitySettings.renderPipeline=state.pipeline;
            }
            QualitySettings.SetQualityLevel(originalQuality,false);Application.targetFrameRate=originalCap;
            NeonInstancedGrass.DetailScale=originalGrassDetail;NeonNaturePresentation.DetailScale=originalTreeDetail;
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);NeonEditorTestPlayerPrefs.ClearMemory();
            Debug.Log("NEON GRAPHICS VALIDATION RESTORED all profile mip/VSync/aniso/reflection/pipeline settings; original quality, frame cap and vegetation settings; empty scene only");
        }
        if(exitAfterwards)EditorApplication.Exit(exitCode);
        else if(exitCode!=0)throw new InvalidOperationException("Unified graphics validation failed before export");
    }
    static NeonGameSettings Create()
    {
        var settings = new GameObject("Graphics settings validation").AddComponent<NeonGameSettings>();
        Call(settings, "Awake"); return settings;
    }
    static object Get(object o, string field) => o.GetType().GetField(field, Private).GetValue(o);
    static void Set(object o, string field, object value) => o.GetType().GetField(field, Private).SetValue(o, value);
    static void Call(object o, string method, params object[] args) => o.GetType().GetMethod(method, Private).Invoke(o, args);
    static void Check(bool condition, string message, ref int count) { if (!condition) throw new InvalidOperationException(message); count++; }
}
#endif
