// Sun shafts for NeonSunShafts.cs: bright sky around the sun (from the depth buffer) is
// blurred radially towards the sun at quarter resolution and added to the camera colour.
// Shipped in the asset bundle StreamingAssets/NeonStreet/neonshaders (built by
// Assets/Editor/NeonGraphics/NeonShaderBundleBuild.cs), not part of the player build.
Shader "Hidden/NeonSunShafts"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        float4 _NeonSunScreen;    // xy sun position in texture uv, z visibility 0..1, w aspect (width / height)
        float4 _NeonShaftParams;  // x intensity, y decay per sample, z ray length (uv), w brightness threshold
        float4 _NeonShaftTint;
        TEXTURE2D_X(_NeonShaftTex);
        ENDHLSL

        Pass // 0: bright sky near the sun
        {
            Name "Mask"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float depth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    half sky = depth <= 0.000001 ? 1 : 0;
                #else
                    half sky = depth >= 0.999999 ? 1 : 0;
                #endif
                half3 colour = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                // Invalid pixels (NaN/Inf) would be smeared into black streaks by the radial blur.
                uint3 bits = asuint((float3)colour);
                colour = any((bits & 0x7F800000u) == 0x7F800000u) ? half3(0, 0, 0) : clamp(colour, 0, 64);
                half luma = dot(colour, half3(0.2126, 0.7152, 0.0722));
                float2 d = uv - _NeonSunScreen.xy; d.x *= _NeonSunScreen.w;
                half falloff = saturate(1.0 - length(d) * 1.35);
                half bright = max(0, luma - _NeonShaftParams.w);
                return half4(colour * (bright / max(luma, 0.001)) * sky * falloff * falloff, 1);
            }
            ENDHLSL
        }

        Pass // 1: radial blur towards the sun
        {
            Name "Blur"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float2 step = (_NeonSunScreen.xy - uv) * (_NeonShaftParams.z / 14.0);
                half3 sum = 0; half weight = 1, total = 0;
                [unroll] for (int k = 0; k < 14; k++)
                {
                    sum += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb * weight;
                    total += weight; weight *= _NeonShaftParams.y; uv += step;
                }
                return half4(sum / total, 1);
            }
            ENDHLSL
        }

        Pass // 2: add the shafts onto the camera colour (additive, no copy of the picture)
        {
            Name "Composite"
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings input) : SV_Target
            {
                half3 shafts = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord).rgb;
                // Bit test instead of isnan(): fast maths may drop isnan, never an integer test.
                uint3 bits = asuint((float3)shafts);
                shafts = any((bits & 0x7F800000u) == 0x7F800000u) ? half3(0, 0, 0) : max(shafts, 0);
                return half4(shafts * _NeonShaftTint.rgb * (_NeonShaftParams.x * _NeonSunScreen.z), 0);
            }
            ENDHLSL
        }
    }
}
