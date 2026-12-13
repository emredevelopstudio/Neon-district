using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

// Run in the isolated shader test project with the same Unity and URP headers.
public static class CheckLandscapeVariants
{
    public static void Run()
    {
        string[] paths={"NeonLandscape/GrassWind","NeonLandscape/GroundWorld","NeonNature/DayCanopy","NeonGraphics/PanoramicSeamless"};
        string[] lighting={
            "", "FOG_LINEAR INSTANCING_ON",
            "_LIGHT_COOKIES _MAIN_LIGHT_SHADOWS_CASCADE _SHADOWS_SOFT_HIGH FOG_LINEAR LOD_FADE_CROSSFADE",
            "_LIGHT_COOKIES _MAIN_LIGHT_SHADOWS_CASCADE _SHADOWS_SOFT_HIGH _ADDITIONAL_LIGHT_SHADOWS _CLUSTER_LIGHT_LOOP _ADDITIONAL_LIGHTS _REFLECTION_PROBE_BLENDING _REFLECTION_PROBE_BOX_PROJECTION _SCREEN_SPACE_OCCLUSION INSTANCING_ON FOG_EXP2",
            "_LIGHT_COOKIES NEON_CANOPY_FAST INSTANCING_ON _MAIN_LIGHT_SHADOWS FOG_LINEAR"
        };
        int count=0,errors=0;
        foreach(var path in paths)
        {
            var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Resources/"+path+".shader");
            var sub=ShaderUtil.GetShaderData(shader).GetSubshader(0);
            int passes=path.StartsWith("NeonLandscape/",StringComparison.Ordinal)?4:1;
            foreach(var flags in path.EndsWith("PanoramicSeamless",StringComparison.Ordinal)?new[]{""}:lighting)
            for(int i=0;i<passes;i++)
            foreach(var stage in new[]{ShaderType.Vertex,ShaderType.Fragment})
            {
                var keys=flags.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
                var result=sub.GetPass(i).CompileVariant(stage,keys,ShaderCompilerPlatform.D3D11,BuildTarget.StandaloneWindows64);
                count++;
                if(result.Success && result.ShaderData!=null && result.ShaderData.Length>0)continue;
                errors++;
                Debug.LogError(path+" pass "+i+" "+stage+" "+flags+" "+
                    string.Join(" | ",result.Messages.Select(m=>m.file+":"+m.line+" "+m.message)));
            }
        }
        Debug.Log("UMGEBUNG D3D11 compile variants="+count+" errors="+errors);
        EditorApplication.Exit(count==92 && errors==0?0:1);
    }
}
