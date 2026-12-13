#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

// The dedicated weather player always selects Exp2 or fog-off before rendering.
// General project builds retain all configured fog variants unchanged.
public sealed class NeonWeatherFogVariants : IPreprocessShaders
{
    public int callbackOrder => int.MaxValue;
    public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
    {
        if (!NeonWeatherBuild.IsBuildingWeather) return;
        for (int i = data.Count-1; i >= 0; i--)
        {
            foreach (var keyword in data[i].shaderKeywordSet.GetShaderKeywords())
                if (keyword.name == "FOG_LINEAR" || keyword.name == "FOG_EXP") { data.RemoveAt(i); break; }
        }
    }
}
#endif
