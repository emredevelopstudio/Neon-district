using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
public static class CheckVariants {
    public static void Run() {
        int count=0,errors=0;
        var paths = new[] {
            "Assets/Resources/NeonMapFacade/MapFacadePbr.shader",
            "Assets/Resources/NeonMapFacade/MapFacadeInterior.shader",
            "Assets/Resources/NeonLandscape/GroundWorld.shader",
            "Assets/Resources/NeonNature/DayCanopy.shader",
            "Assets/Resources/NeonM4ControlledPaint.shader"
        };
        foreach (var path in paths) {
            var sh=AssetDatabase.LoadAssetAtPath<Shader>(path);
            var pass=ShaderUtil.GetShaderData(sh).GetSubshader(0).GetPass(0);
            foreach(var words in new[]{"", "_MAIN_LIGHT_SHADOWS_CASCADE _SHADOWS_SOFT_HIGH _SCREEN_SPACE_OCCLUSION", "_CLUSTER_LIGHT_LOOP _ADDITIONAL_LIGHTS _REFLECTION_PROBE_BLENDING INSTANCING_ON"}) {
                var keys=words.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
                if(path.Contains("MapFacadePbr"))keys=keys.Concat(new[]{"_NORMALMAP","_NEON_FACADE_SCAN"}).ToArray();
                foreach(var stage in new[]{ShaderType.Vertex,ShaderType.Fragment}) {
                    var result=pass.CompileVariant(stage,keys,ShaderCompilerPlatform.D3D11,BuildTarget.StandaloneWindows64);
                    count++;
                    if(!result.Success || result.ShaderData==null || result.ShaderData.Length==0) {
                        errors++;
                        Debug.LogError("COMPILE FAILED "+path+" "+stage+" "+words+" "+string.Join(" | ",result.Messages.Select(m=>m.file+":"+m.line+" "+m.message)));
                    }
                }
            }
        }
        Debug.Log("KERNGRAFIK D3D11 compile variants="+count+" errors="+errors);
        EditorApplication.Exit(count==30 && errors==0?0:1);
    }
}
