Shader "NeonDistrict/F82 Phase2 Metallic Clearcoat"
{
    Properties
    {
        [MainColor] baseColorFactor("Existing paint colour", Color) = (1,1,1,1)
        metallicFactor("Existing metallic finish", Range(0,1)) = .65
        roughnessFactor("Existing roughness", Range(0,1)) = .5
        clearcoatFactor("Dielectric clearcoat", Range(0,1)) = .78
        clearcoatRoughnessFactor("Clearcoat roughness", Range(0,1)) = .085
        [NoScaleOffset] _FlakeNormal("Filtered aluminium microflake normals", 2D) = "bump" {}
        _FlakeTiling("Microflake tiles per metre", Float) = 32
        _FlakeStrength("Microflake slope strength", Range(0,1)) = .12
        _EnvironmentVisibility("Local sky visibility", Range(0,1)) = 1
        [PerRendererData] _PaintWater("Water film on paint", Range(0,1)) = 0
        // Default Back keeps existing users unchanged; single-surface panels use Off.
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #define _CLEARCOAT 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 baseColorFactor;
            half metallicFactor;
            half roughnessFactor;
            half clearcoatFactor;
            half clearcoatRoughnessFactor;
            float _FlakeTiling;
            half _FlakeStrength;
            half _EnvironmentVisibility;
            half _PaintWater;
        CBUFFER_END
        TEXTURE2D(_FlakeNormal); SAMPLER(sampler_FlakeNormal);
        struct PaintAttributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct PaintVaryings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            half4 fogAndLight : TEXCOORD2;
            float3 metricPositionOS : TEXCOORD3;
            half3 normalOS : TEXCOORD4;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };
        PaintVaryings PaintVertex(PaintAttributes input)
        {
            PaintVaryings output = (PaintVaryings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
            output.positionCS = position.positionCS;
            output.positionWS = position.positionWS;
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            float4x4 objectMatrix = GetObjectToWorldMatrix();
            float3 objectScale = float3(length(objectMatrix._m00_m10_m20), length(objectMatrix._m01_m11_m21), length(objectMatrix._m02_m12_m22));
            output.metricPositionOS = input.positionOS.xyz * objectScale;
            output.normalOS = input.normalOS;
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
            half4 PaintFragment(PaintVaryings input, FRONT_FACE_TYPE frontFace : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 pigment = max(baseColorFactor.rgb, 0);
                half metal = saturate(metallicFactor);
                SurfaceData surface = (SurfaceData)0;
                surface.albedo = pigment;
                surface.metallic = metal;
                surface.specular = half3(.04,.04,.04);
                half dryRoughness = clamp(roughnessFactor, .04, 1);
                half wetRoughness = min(dryRoughness, max(.26h, dryRoughness * .72h));
                surface.smoothness = 1 - lerp(dryRoughness, wetRoughness, _PaintWater);
                surface.clearCoatMask = saturate(clearcoatFactor);
                surface.clearCoatSmoothness = 1 - clamp(clearcoatRoughnessFactor,.045h,.5h);
                surface.normalTS = half3(0,0,1);
                surface.occlusion = saturate(_EnvironmentVisibility);
                surface.alpha = 1;
                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                // Object-attached triplanar microstructure: no world-locked
                // glitter and no UV-atlas stretching. Derivatives remove flakes
                // before they become subpixel specular noise at normal distance.
                float3 p = input.metricPositionOS * _FlakeTiling;
                half3 n = normalize(input.normalOS);
                float3 dx = ddx(p), dy = ddy(p);
                float footprint = max(max(length(dx),length(dy)),.000001);
                half fade = 1 - smoothstep(.006,.04,footprint);
                half3 detailNormalWS = input.normalWS;
                // Coherent distance branch: do not perform three texture
                // fetches after the physical flakes are already subpixel.
                [branch] if (fade > .001h && metal > .05h)
                {
                    half3 weights = pow(abs(n),4); weights /= max(dot(weights,half3(1,1,1)),.0001h);
                    half3 a = SAMPLE_TEXTURE2D_GRAD(_FlakeNormal,sampler_FlakeNormal,p.yz,dx.yz,dy.yz).xyz * 2 - 1;
                    half3 b = SAMPLE_TEXTURE2D_GRAD(_FlakeNormal,sampler_FlakeNormal,p.xz,dx.xz,dy.xz).xyz * 2 - 1;
                    half3 c = SAMPLE_TEXTURE2D_GRAD(_FlakeNormal,sampler_FlakeNormal,p.xy,dx.xy,dy.xy).xyz * 2 - 1;
                    half3 perturb = weights.x * half3(0,a.x,a.y) + weights.y * half3(b.x,0,b.y) + weights.z * half3(c.x,c.y,0);
                    detailNormalWS = TransformObjectToWorldNormal(normalize(n + perturb * (_FlakeStrength * fade)));
                }
                lighting.normalWS = NormalizeNormalPerPixel(detailNormalWS) * IS_FRONT_VFACE(frontFace, 1.0, -1.0);
                float variance = dot(ddx(lighting.normalWS),ddx(lighting.normalWS)) + dot(ddy(lighting.normalWS),ddy(lighting.normalWS));
                surface.smoothness = 1 - sqrt(saturate(pow(1-surface.smoothness,2) + min(.06,variance*.35)));
                surface.clearCoatSmoothness = 1 - sqrt(saturate(pow(1-surface.clearCoatSmoothness,2) + min(.03,variance*.20)));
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
            PaintVaryings PaintShadowVertex(PaintAttributes input)
            {
                PaintVaryings output = PaintVertex(input);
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
            half4 PaintDepthFragment(PaintVaryings input) : SV_Target { return 0; }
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
            half PaintDepthOnly(PaintVaryings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }
        // All passes share this shader's UnityPerMaterial layout. Borrowing
        // Lit passes imports a different constant-buffer layout and prevents
        // the SRP batcher from handling the paint.
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            ZWrite On Cull [_Cull]
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PaintVertex
            #pragma fragment PaintNormals
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_fragment _ _WRITE_RENDERING_LAYERS
            void PaintNormals(PaintVaryings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC,
                out half4 outNormal : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outLayers : SV_Target1
                #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 n = NormalizeNormalPerPixel(input.normalWS) * IS_FRONT_VFACE(face,1.0,-1.0);
                #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = saturate(PackNormalOctQuadEncode(n) * .5 + .5);
                outNormal = half4(PackFloat2To888(oct),0);
                #else
                outNormal = half4(n,0);
                #endif
                #ifdef _WRITE_RENDERING_LAYERS
                outLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode"="MotionVectors" }
            ColorMask RG Cull [_Cull]
            HLSLPROGRAM
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ObjectMotionVectors.hlsl"
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
