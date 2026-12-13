Shader "NeonDistrict/Civilian Surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Source albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Surface tint", Color) = (1,1,1,1)
        _SpecColor("Atlas paint tint", Color) = (1,1,1,1)
        _DetailAlbedoMap("Surface mask (paint, glass, metal, smoothness)", 2D) = "black" {}
        _DetailAlbedoMapScale("Use atlas mask", Float) = 0
        _Metallic("Metallic", Range(0,1)) = 0
        _Smoothness("Smoothness", Range(0,1)) = 0.5
        _ClearCoatMask("Clear coat", Range(0,1)) = 0
        _ClearCoatSmoothness("Coat smoothness", Range(0,1)) = 0.91
        [Normal] _BumpMap("Source normal", 2D) = "bump" {}
        _BumpScale("Normal strength", Float) = 1
        [HideInInspector] _Surface("Surface", Float) = 0
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _Cutoff("Cutoff", Float) = 0.5
        [HideInInspector] _ZWrite("Depth write", Float) = 1
        [HideInInspector] _AlphaToMask("Alpha to coverage", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "UniversalMaterialType"="ComplexLit" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LitPassVertex
            #pragma fragment LitPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ _NORMALMAP
            #pragma multi_compile_local_fragment _ _CLEARCOAT
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ REFLECTION_PROBE_ROTATION
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float _NeonDaySurface;
            void CivilianSurfaceData(float2 uv, out SurfaceData surface)
            {
                InitializeStandardLitSurfaceData(uv, surface);
                half paint = step(.9h,_ClearCoatMask);
                half glass = step(.4h,_ClearCoatMask) * (1-paint);
                if (_DetailAlbedoMapScale > 0.5h)
                {
                    half4 mask = SAMPLE_TEXTURE2D(_DetailAlbedoMap, sampler_DetailAlbedoMap, uv);
                    paint=mask.r;
                    glass=mask.g;
                    // The photographed E46 panels retain the atlas's original baked shading.
                    half luminance = dot(surface.albedo, half3(0.2126h, 0.7152h, 0.0722h));
                    half shade = clamp(luminance * 3.8h, 0.25h, 1.45h);
                    surface.albedo = lerp(surface.albedo, _SpecColor.rgb * shade, mask.r);
                    // The original window atlas carries seats, pillars and the dash silhouette.
                    half cabin=smoothstep(.012h,.42h,luminance);
                    half3 glazing=lerp(half3(.008h,.014h,.020h),half3(.038h,.052h,.061h),cabin);
                    surface.albedo = lerp(surface.albedo,glazing,mask.g);
                    surface.metallic = mask.b;
                    surface.smoothness = mask.a;
                    surface.clearCoatMask = saturate(mask.r * 0.94h + mask.g * 0.42h);
                }
                if (_NeonDaySurface > .5)
                {
                    surface.albedo *= 1-.50h*glass;
                    surface.metallic = saturate(surface.metallic + .23h*glass);
                    surface.smoothness = lerp(surface.smoothness, .95h, paint);
                    surface.smoothness = lerp(surface.smoothness, .982h, glass);
                    surface.clearCoatMask = lerp(lerp(surface.clearCoatMask,1,paint),.82h,glass);
                    surface.clearCoatSmoothness = lerp(surface.clearCoatSmoothness,.985h,saturate(paint+glass));
                }
            }
            half4 CivilianLighting(InputData lighting, SurfaceData surface)
            {
                half4 colour = UniversalFragmentPBR(lighting,surface);
                #if defined(_CLEARCOAT)
                UNITY_BRANCH if (_NeonDaySurface > .5 && surface.clearCoatMask > .58h)
                {
                    half3 ray = reflect(-lighting.viewDirectionWS,lighting.normalWS);
                    half3 environment = GlossyEnvironmentReflection(ray,lighting.positionWS,
                        .07h,surface.occlusion,lighting.normalizedScreenSpaceUV);
                    half grazing = 1 - saturate(dot(lighting.normalWS,lighting.viewDirectionWS));
                    half weight = surface.clearCoatMask * (.065h + .29h*Pow4(grazing));
                    colour.rgb = lerp(colour.rgb,environment,weight);
                }
                #endif
                return colour;
            }
            #define UniversalFragmentPBR CivilianLighting
            #define InitializeStandardLitSurfaceData CivilianSurfaceData
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Complex Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Complex Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Complex Lit/DepthNormalsOnly"
        UsePass "Universal Render Pipeline/Complex Lit/MotionVectors"
    }
}
