Shader "NeonDistrict/Asphalt Audit Candidate"
{
    Properties
    {
        _WearStrength("Measured photographic macro variation",Range(0,1))=.6
        _WearNormal("Original aerial scan normal",2D)="bump"{}
        _WearMask("Aerial scan PBR mask",2D)="white"{}
        _HeightMap("Original scan height",2D)="gray"{}
        _HeightMetres("Full encoded height range in metres",Float)=.08
        _HeightCenter("Scan height zero",Float)=.44
        _PaintMode("Worn road paint",Float)=0
        _WearMap("Photographed large-scale wear",2D)="gray"{}
        [MainTexture] _BaseMap("Existing fine aggregate albedo", 2D) = "white" {}
        [Normal] _BumpMap("Existing aggregate normal", 2D) = "bump" {}
        _MetallicGlossMap("Existing PBR mask (R metal / A smoothness)", 2D) = "white" {}
        [MainColor] _BaseColor("Shared Autobahn asphalt colour", Color) = (0.24,0.25,0.26,1)
        _MetresPerTile("World metres per repeat", Float) = 6.666667
        _BumpScale("Normal strength", Range(0,2)) = 0.45
        _Smoothness("Mask smoothness multiplier", Range(0,1)) = 0.26
        _AggregateMap("Photographed aggregate detail",2D)="gray"{}
        [Normal] _AggregateNormal("Photographed aggregate normal",2D)="bump"{}
        _AggregateMetres("Aggregate world repeat",Float)=2.4
        _AggregateStrength("Visible aggregate contrast",Range(0,1))=.7
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float4 _BaseMap_ST;
            float _MetresPerTile;
            float _BumpScale;
            float _Smoothness;
            float _AggregateMetres;
            float _AggregateStrength;
            float _PaintMode;
            float _WearStrength;
            float _HeightMetres;
            float _HeightCenter;
        CBUFFER_END
        TEXTURE2D(_WearNormal);SAMPLER(sampler_WearNormal);
        TEXTURE2D(_WearMask);SAMPLER(sampler_WearMask);
        TEXTURE2D(_HeightMap);SAMPLER(sampler_HeightMap);
        TEXTURE2D(_WearMap); SAMPLER(sampler_WearMap);
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
        TEXTURE2D(_AggregateMap); SAMPLER(sampler_AggregateMap);
        TEXTURE2D(_AggregateNormal); SAMPLER(sampler_AggregateNormal);
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex RoadVertex
            #pragma fragment RoadFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 lightmapUV : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half4 fogAndLight : TEXCOORD2;
                DECLARE_LIGHTMAP_OR_SH(lightmapUV, vertexSH, 3);
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings RoadVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fogAndLight = half4(ComputeFogFactor(position.positionCS.z), VertexLighting(position.positionWS, output.normalWS));
                OUTPUT_LIGHTMAP_UV(input.lightmapUV, unity_LightmapST, output.lightmapUV);
                OUTPUT_SH(output.normalWS, output.vertexSH);
                return output;
            }
            void SampleRoadPlane(float2 uv, out half3 albedo, out half3 normal, out half3 mask)
            {
                albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
                normal = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv), _BumpScale);
                half4 pbr = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, uv);
                mask = pbr.rga;
                float2 detailUV=uv*_MetresPerTile/max(.1,_AggregateMetres);
                half aggregate=SAMPLE_TEXTURE2D(_AggregateMap,sampler_AggregateMap,detailUV).r;
                aggregate=clamp((aggregate-.5h)*3.2h+1.0h,.40h,1.85h);
                albedo*=lerp(1.0h,aggregate,_AggregateStrength);
                half3 detailNormal=UnpackNormalScale(SAMPLE_TEXTURE2D(_AggregateNormal,sampler_AggregateNormal,detailUV),1.1h);
                normal=normalize(half3(normal.xy+detailNormal.xy*_AggregateStrength,normal.z*lerp(1.0h,detailNormal.z,_AggregateStrength)));
            }
            half4 RoadFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 geometricNormal = normalize(input.normalWS);
                float3 weights = pow(abs(geometricNormal), 4.0);
                weights /= max(dot(weights, 1.0), 0.0001);
                // Absolute world coordinates provide the same phase and metre scale
                // on both sides of every module/chunk boundary. Mesh UVs and legacy
                // per-object tiling blocks cannot stretch or reset this projection.
                float3 p = GetAbsolutePositionWS(input.positionWS) / max(_MetresPerTile, 0.01);
                half3 albedo = 0, perturbation = 0;
                half3 mask = 0;
                half3 a, n; half3 m;
                UNITY_BRANCH if (weights.x > 0.0001)
                {
                    SampleRoadPlane(p.zy, a, n, m);
                    albedo += a * weights.x; mask += m * weights.x;
                    perturbation += half3(0, n.y, n.x)/max(n.z,.1h) * weights.x;
                }
                UNITY_BRANCH if (weights.y > 0.0001)
                {
                    float2 uv=p.xz;
                    // Measured scan relief, limited to a few millimetres for the
                    // actual encoded range. Fade the extra samples beyond 12m.
                    float3 view=GetWorldSpaceNormalizeViewDir(input.positionWS);
                    float nearWeight=1-smoothstep(5,12,distance(GetCameraPositionWS(),input.positionWS));
                    if(_HeightMetres>0 && nearWeight>.001){
                        float2 dx=ddx(uv),dy=ddy(uv),offset=0;
                        float2 slope=view.xz/max(abs(view.y),.18)*(_HeightMetres/max(_MetresPerTile,.01))*nearWeight;
                        [unroll]for(int k=0;k<3;k++){float h=SAMPLE_TEXTURE2D_GRAD(_HeightMap,sampler_HeightMap,uv+offset,dx,dy).r;offset=(h-_HeightCenter)*slope;}
                        uv+=offset;
                    }
                    SampleRoadPlane(uv, a, n, m);
                    albedo += a * weights.y; mask += m * weights.y;
                    perturbation += half3(n.x, 0, n.y)/max(n.z,.1h) * weights.y;
                }
                UNITY_BRANCH if (weights.z > 0.0001)
                {
                    SampleRoadPlane(p.xy, a, n, m);
                    albedo += a * weights.z; mask += m * weights.z;
                    perturbation += half3(n.x, n.y, 0)/max(n.z,.1h) * weights.z;
                }
                // Photographed wear is subtle; no procedural cloud/noise layer.
                float2 roadMetres=GetAbsolutePositionWS(input.positionWS).xz;
                half3 macro=SAMPLE_TEXTURE2D(_WearMap,sampler_WearMap,roadMetres/30.0).rgb;
                half macroLuma=dot(macro,half3(.2126,.7152,.0722));
                // Ratios must be formed in linear reflectance even when the
                // surrounding legacy project still renders in Gamma. Previously
                // 99.86% of this map hit the same upper clamp in Gamma.
                half3 macroLinear=macro;
                half3 baseLinear=albedo;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    macroLinear=SRGBToLinear(macroLinear);
                    baseLinear=SRGBToLinear(baseLinear);
                #endif
                half measuredLuma=dot(macroLinear,half3(.2126,.7152,.0722));
                half wear=_WearStrength*weights.y;
                baseLinear*=lerp(1.0h,clamp(measuredLuma/.13386h,.30h,1.8h),wear);
                #if defined(UNITY_COLORSPACE_GAMMA)
                    albedo=LinearToSRGB(baseLinear);
                #else
                    albedo=baseLinear;
                #endif
                half3 wearN=UnpackNormalScale(SAMPLE_TEXTURE2D(_WearNormal,sampler_WearNormal,roadMetres/30.0),1);
                perturbation+=half3(wearN.x,0,wearN.y)/max(wearN.z,.1h)*wear;
                half4 wearPbr=SAMPLE_TEXTURE2D(_WearMask,sampler_WearMask,roadMetres/30.0);
                mask.y*=lerp(1.0h,wearPbr.g,wear);
                mask.z=lerp(mask.z,wearPbr.a,wear*.35h);
                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                lighting.positionCS = input.positionCS;
                lighting.normalWS = normalize(geometricNormal + perturbation);
                lighting.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                lighting.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                lighting.fogCoord = input.fogAndLight.x;
                lighting.vertexLighting = input.fogAndLight.yzw;
                lighting.bakedGI = SAMPLE_GI(input.lightmapUV, input.vertexSH, lighting.normalWS);
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = SAMPLE_SHADOWMASK(input.lightmapUV);
                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo * _BaseColor.rgb;
                if(_PaintMode>.5){
                    half grain=SAMPLE_TEXTURE2D(_AggregateMap,sampler_AggregateMap,roadMetres/1.3).r;
                    half damage=max(saturate((.49-grain)*8),saturate((.105-macroLuma)*12));
                    surface.albedo=lerp(_BaseColor.rgb*(.78+grain*.35),albedo*.42,damage*.75);
                }
                surface.metallic = mask.x;
                surface.smoothness = saturate(mask.z * _Smoothness);
                surface.normalTS = half3(0,0,1);
                surface.occlusion = mask.y;
                surface.alpha = 1;
                half4 colour = UniversalFragmentPBR(lighting, surface);
                colour.rgb = MixFog(colour.rgb, lighting.fogCoord);
                return colour;
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Back
            HLSLPROGRAM
            #pragma vertex ShadowVertex
            #pragma fragment EmptyFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            struct ShadowInput { float4 positionOS:POSITION; float3 normalOS:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 ShadowVertex(ShadowInput input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float3 lightDirection = _LightDirection;
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                lightDirection = normalize(_LightPosition - positionWS);
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirection));
                #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE * positionCS.w);
                #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE * positionCS.w);
                #endif
                return positionCS;
            }
            half4 EmptyFragment() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R Cull Back
            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            #pragma multi_compile_instancing
            struct DepthInput { float4 positionOS:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 DepthVertex(DepthInput input) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(input); return TransformObjectToHClip(input.positionOS.xyz); }
            half4 DepthFragment() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma vertex NormalVertex
            #pragma fragment NormalFragment
            #pragma multi_compile_instancing
            struct NormalInput { float4 positionOS:POSITION; float3 normalOS:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct NormalOutput { float4 positionCS:SV_POSITION; float3 normalWS:TEXCOORD0; };
            NormalOutput NormalVertex(NormalInput input) { UNITY_SETUP_INSTANCE_ID(input); NormalOutput output; output.positionCS=TransformObjectToHClip(input.positionOS.xyz); output.normalWS=TransformObjectToWorldNormal(input.normalOS); return output; }
            half4 NormalFragment(NormalOutput input) : SV_Target { return half4(normalize(input.normalWS),0); }
            ENDHLSL
        }
    }
    Fallback Off
}
