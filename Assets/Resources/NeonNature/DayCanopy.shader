Shader "NeonDistrict/Day Canopy"
{
    Properties
    {
        [MainTexture] _BaseMap("Leaf scan", 2D)="white" {}
        [MainColor] _BaseColor("Tint", Color)=(1,1,1,1)
        [Normal] _BumpMap("Leaf normals", 2D)="bump" {}
        _BumpScale("Relief",Float)=1
        _Cutoff("Coverage",Range(0,1))=.5
        _Cull("Culling",Float)=0
        [HideInInspector] _AlphaToMask("Alpha to coverage",Float)=0
        [HideInInspector] _Surface("Opaque",Float)=0
        [HideInInspector] _ZWrite("Depth write",Float)=1
        _Metallic("Leaf metallic",Range(0,1))=0
        _Smoothness("Cuticle smoothness",Range(0,1))=.25
        [HideInInspector] _MapleLeaf("Maple pigment calibration",Float)=0
        [HideInInspector] _SpecColor("Leaf specular",Color)=(.2,.2,.2,1)
        [HideInInspector] _OcclusionStrength("Occlusion",Range(0,1))=1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Pass
        {
            Name "Day foliage"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull] ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LitPassVertex
            #pragma fragment LitPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #define _ALPHATEST_ON 1
            #define _NORMALMAP 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Resources/NeonMapFacade/DistrictIrradiance.hlsl"

#include "Assets/Resources/NeonLandscape/DayLandscape.hlsl"
            half _MapleLeaf;

            half4 DayLeafLighting(InputData lighting, SurfaceData surface)
            {
                // The waxy dielectric reflection matters even on an unlit needle.
                // Retain the imported normal, roughness and URP's probe/sky BRDF.
                lighting.bakedGI = NeonDistrictGI(lighting.positionWS,lighting.normalWS,lighting.bakedGI,0);
                float3 centre=(unity_RendererBounds_Min.xyz+unity_RendererBounds_Max.xyz)*.5;
                float3 radius=max((unity_RendererBounds_Max.xyz-unity_RendererBounds_Min.xyz)*.5,.25);
                float3 local=(GetAbsolutePositionWS(lighting.positionWS)-centre)/radius;
                half shell=smoothstep(.22h,1.05h,length(local*float3(.98,.85,.98)));
                half facing=saturate(dot(lighting.normalWS,GetMainLight().direction));
                half outer=shell*(.53h+.47h*facing);
                surface.occlusion*=lerp(.53h,1.h,shell);
                half lum=dot(surface.albedo,half3(.2126,.7152,.0722));
                surface.albedo=lerp(lum.xxx,surface.albedo,.86h)*lerp(half3(.72,.76,.68),half3(1.01,.97,.80),outer);
                if(_MapleLeaf>.5h)
                {
                    // Retain the leaf scan's veins when a pale texel is backlit.
                    // Restrict the brightest reflectances to a dry copper/ochre pigment.
                    half pale=smoothstep(.11h,.48h,lum);
                    surface.albedo*=lerp(half3(.97,.90,.80),half3(.76,.42,.20),pale);
                    surface.albedo/=1+max(0,max(surface.albedo.r,max(surface.albedo.g,surface.albedo.b))-.19h)*2.7h;
                    surface.smoothness=min(surface.smoothness,.115h);
                }
                half4 result = UniversalFragmentPBR(lighting,surface);
                Light sun = GetMainLight();
                half towards = saturate(dot(-lighting.viewDirectionWS,sun.direction));
                UNITY_BRANCH if (towards > .15h)
                {
                    half opening = smoothstep(.15h,.80h,towards);
                    half back = saturate(-dot(lighting.normalWS,sun.direction));
                    half thin = saturate(surface.albedo.g*2.8h+.19h);
                    half visibility = lerp(.12h, 1, MainLightRealtimeShadow(lighting.shadowCoord));
                    result.rgb += surface.albedo * sun.color * half3(1.42h,1.25h,.45h)
                        * (lerp(1.04h,.29h,_MapleLeaf) * outer * opening * thin * (.34h+.66h*back) * visibility);
                }
                if(_MapleLeaf>.5h)
                    result.rgb/=1+max(0,dot(result.rgb,half3(.2126,.7152,.0722))-.30h)*1.45h;
                result.rgb=NeonAerial(result.rgb,lighting.positionWS);
                return result;
            }
            #define UniversalFragmentPBR DayLeafLighting
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
        UsePass "Universal Render Pipeline/Lit/MotionVectors"
    }
}
