Shader "NeonDistrict/Controlled Vehicle Paint"
{
    Properties
    {
        [MainColor] baseColorFactor("Existing paint colour", Color) = (1,1,1,1)
        metallicFactor("Existing metallic finish", Range(0,1)) = .65
        roughnessFactor("Existing roughness", Range(0,1)) = .5
        _HighlightStrength("Paint reflection strength", Range(0,1)) = .4
        [PerRendererData] _PaintWater("Water film on paint", Range(0,1)) = 0
        // Default Back keeps existing users unchanged; single-surface panels use Off.
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #define _SPECULAR_SETUP 1
        #define _CLEARCOAT 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 baseColorFactor;
            half metallicFactor;
            half roughnessFactor;
            half _HighlightStrength;
            half _PaintWater;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            half4 fogAndLight : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };
        Varyings PaintVertex(Attributes input)
        {
            Varyings output = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
            output.positionCS = position.positionCS;
            output.positionWS = position.positionWS;
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.fogAndLight.x = ComputeFogFactor(position.positionCS.z);
            output.fogAndLight.yzw = VertexLighting(position.positionWS, output.normalWS);
            return output;
        }
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite On Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex PaintVertex
            #pragma fragment PaintFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            half4 PaintFragment(Varyings input, FRONT_FACE_TYPE frontFace : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 pigment = max(baseColorFactor.rgb, 0);
                half metal = saturate(metallicFactor);
                SurfaceData surface = (SurfaceData)0;
                // Retain the pigment with a small diffuse lift, using a fraction
                // of the energy removed from the original specular lobe. Sunlight
                // stays visible without a broad, clipped white reflection.
                surface.specular = lerp(half3(.04,.04,.04), pigment, metal) * _HighlightStrength;
                half retainedDiffuse = max(1 - Max3(surface.specular.r, surface.specular.g, surface.specular.b), .001);
                surface.albedo = pigment * (1.12 * .96 * (1 - metal)) / retainedDiffuse;
                half dryRoughness = clamp(roughnessFactor, .04, 1);
                half wetRoughness = min(dryRoughness, max(.26h, dryRoughness * .72h));
                surface.smoothness = 1 - lerp(dryRoughness, wetRoughness, _PaintWater);
                surface.clearCoatMask = .38h * (1 - smoothstep(.55h, .85h, dryRoughness));
                surface.clearCoatSmoothness = .88h;
                surface.normalTS = half3(0,0,1);
                surface.occlusion = 1;
                surface.alpha = 1;
                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                // Back faces (Cull Off) are lit from their visible side.
                lighting.normalWS = NormalizeNormalPerPixel(input.normalWS) * IS_FRONT_VFACE(frontFace, 1.0, -1.0);
                lighting.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                lighting.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                lighting.bakedGI = SampleSH(lighting.normalWS);
                lighting.vertexLighting = input.fogAndLight.yzw;
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = half4(1,1,1,1);
                half4 colour = UniversalFragmentPBR(lighting, surface);
                colour.rgb = MixFog(colour.rgb, input.fogAndLight.x);
                return colour;
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex PaintShadowVertex
            #pragma fragment PaintDepthFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            Varyings PaintShadowVertex(Attributes input)
            {
                Varyings output = PaintVertex(input);
                float3 lightDirection = _LightDirection;
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    lightDirection = normalize(_LightPosition - output.positionWS);
                #endif
                output.positionCS = TransformWorldToHClip(ApplyShadowBias(output.positionWS, output.normalWS, lightDirection));
                #if UNITY_REVERSED_Z
                    output.positionCS.z = min(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    output.positionCS.z = max(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return output;
            }
            half4 PaintDepthFragment(Varyings input) : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex PaintVertex
            #pragma fragment PaintDepthOnly
            #pragma multi_compile_instancing
            half PaintDepthOnly(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/MotionVectors"
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
