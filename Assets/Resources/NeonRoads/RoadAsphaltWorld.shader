Shader "NeonDistrict/Road Asphalt World"
{
    Properties
    {
        _PaintMode("Worn road paint",Float)=0
        _PaintColor("Road marking pigment",Color)=(.64,.635,.62,1)
        _PaintWear("Sparse exposed aggregate",Range(0,1))=.45
        _AlbedoGain("Scan exposure",Range(.5,3))=1.18
        _AlbedoContrast("Aggregate contrast",Range(.5,2))=1.8
        _Saturation("Aggregate colour saturation",Range(0,1))=.12
        _DepthBias("Paint depth bias",Float)=0
        [MainTexture] _BaseMap("Existing fine aggregate albedo", 2D) = "white" {}
        [Normal] _BumpMap("Existing aggregate normal", 2D) = "bump" {}
        _MetallicGlossMap("Existing PBR mask (R metal / A smoothness)", 2D) = "white" {}
        [MainColor] _BaseColor("Shared asphalt tint", Color) = (1,1,1,1)
        _MetresPerTile("World metres per repeat", Float) = 2
        _BumpScale("Normal strength", Range(0,2)) = 1
        _Smoothness("Mask smoothness multiplier", Range(0,1)) = 1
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
            float _PaintMode;
            float4 _PaintColor;
            float _PaintWear;
            float _AlbedoGain;
            float _AlbedoContrast;
            float _Saturation;
            float _DepthBias;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite On Cull Back
            Offset [_DepthBias], [_DepthBias]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex RoadVertex
            #pragma fragment RoadFragment
            #pragma multi_compile_fragment _ NEON_DAY_ROAD
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            // Road meshes span whole chunks. Selecting a local cubemap from
            // their different bounds makes the two halves of one road reflect
            // unrelated rooms/sky captures. Use URP's current sky fallback for
            // this outdoor material, independent of renderer/chunk ownership.
            // Retain URP's roughness mip filtering, HDR decode, Fresnel, direct
            // lights, shadows and AO. Vehicles/interior materials are unaffected.
            #define _REFLECTION_PROBE_BLENDING 0
            #define _REFLECTION_PROBE_BOX_PROJECTION 0
            #define unity_SpecCube0 _GlossyEnvironmentCubeMap
            #define samplerunity_SpecCube0 sampler_GlossyEnvironmentCubeMap
            #if defined(NEON_DAY_ROAD)
            float4 RoadSkyDecode();
            #define unity_SpecCube0_HDR RoadSkyDecode()
            #else
            #define unity_SpecCube0_HDR _GlossyEnvironmentCubeMap_HDR
            #endif
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #undef unity_SpecCube0
            #undef samplerunity_SpecCube0
            #undef unity_SpecCube0_HDR
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
            #include "Assets/Resources/Weather/WeatherWetness.hlsl"

            float _NeonPremiumSurfaces, _NeonDaySurface;
            #if defined(NEON_DAY_ROAD)
            float4 RoadSkyDecode()
            {
                float4 decode = _GlossyEnvironmentCubeMap_HDR;
                // The outdoor probe is exposed for glossy vehicle paint. A rough dry road
                // keeps a weaker sky lobe, with the original exposure restored as it wets.
                if (_NeonDaySurface > .5 && _PaintMode < .5)
                    decode.x *= lerp(.68h, 1, smoothstep(.001h,.22h,_NeonWeatherWetness));
                return decode;
            }
            #endif
            TEXTURE2D(_NeonDayRoadDirections); SAMPLER(sampler_NeonDayRoadDirections);

            TEXTURE2D(_NeonRoadMirror); SAMPLER(sampler_NeonRoadMirror);
            float4x4 _NeonRoadMirrorVP;
            float _NeonRoadMirrorActive, _NeonRoadMirrorHeight;
            float3 _NeonRoadMirrorEye;

            half3 RoadWetReflection(float3 world, float3 normal, float3 view, half smoothness, half puddle, float2 screenUV)
            {
                UNITY_BRANCH if (_NeonPremiumSurfaces < .5 || puddle < .025h)
                    return NeonWetReflection(normal, view, smoothness, screenUV);

                float3 cameraDelta = GetCameraPositionWS() - _NeonRoadMirrorEye;
                UNITY_BRANCH if (_NeonRoadMirrorActive > .5 && dot(cameraDelta,cameraDelta)<.0001)
                {
                    float4 clip = mul(_NeonRoadMirrorVP,float4(world,1));
                    float2 uv = clip.xy / max(.0001,clip.w) * .5 + .5;
                    #if UNITY_UV_STARTS_AT_TOP
                        uv.y = 1 - uv.y;
                    #endif
                    uv += normal.xz * .004 * (1 - .75 * puddle);
                    float2 edgeDistance = min(uv,1-uv);
                    half coverage = saturate(min(edgeDistance.x,edgeDistance.y)*32) *
                        saturate(1-abs(world.y-_NeonRoadMirrorHeight)*1.5) * step(.001,clip.w);
                    UNITY_BRANCH if (coverage > .001h)
                    {
                        half3 reflected = SAMPLE_TEXTURE2D(_NeonRoadMirror,sampler_NeonRoadMirror,uv).rgb;
                        half grazing = 1-saturate(dot(normal,view));
                        half3 water = reflected * lerp(.12h,.86h,Pow4(grazing)) * smoothstep(.016h,.8h,puddle);
                        return lerp(NeonWetReflection(normal,view,smoothness,screenUV),water,coverage);
                    }
                }
                // Sample along elevation, leaving the lateral silhouette of each lamp sharp.
                float3 ray = reflect(-view, normal);
                float3 vertical = float3(0,1,0) - ray * ray.y;
                half grazing = 1 - saturate(dot(normal, view));
                half edge = smoothstep(.035h,.34h,puddle);
                half fresnel = .035h + .965h * Pow4(grazing);
                float3 stepRay = vertical * lerp(.015,.075,grazing) * edge;
                half mip = max(.2h,(1-smoothness)*5);
                half3 radiance = 0;
                [unroll] for (int tap = -2; tap <= 2; ++tap)
                {
                    half4 sampleValue = SAMPLE_TEXTURECUBE_LOD(_NeonWeatherReflection,sampler_NeonWeatherReflection,
                        ray + stepRay * tap,mip);
                    radiance += DecodeHDREnvironment(sampleValue,_NeonWeatherReflection_HDR) * ((3-abs(tap))/9.0h);
                }
                return radiance * fresnel * edge * max(_NeonWeatherWetness,_NeonNightPavementWetness) *
                    _NeonWeatherReflectionStrength;
            }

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
            void SampleRoadPlane(float2 uv, float2 dx, float2 dy, bool horizontal, out half3 albedo, out half3 normal, out half3 mask)
            {
                // Road polygons own the shape of every stripe and crossing.
            #if defined(NEON_DAY_ROAD)
                half paintWear = _NeonDaySurface > .5 ? max(.46h,_PaintWear) : _PaintWear;
            #else
                half paintWear = _NeonDaySurface > .5 ? max(.34h,_PaintWear) : _PaintWear;
            #endif
                UNITY_BRANCH if (_PaintMode > .5h && paintWear <= 0)
                {
                    albedo = _PaintColor.rgb;
                    normal = half3(0,0,1);
                    mask = half3(0,1,.24);
                    return;
                }

                albedo = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, uv, dx, dy).rgb;
                normal = UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_BumpMap, sampler_BumpMap, uv, dx, dy), _BumpScale);
                // The fine scan remains dominant up close. A rotated sample
                // of its normal supplies relief once the fine grains mip out.
                float footprint = max(length(dx), length(dy));
                float coarseWeight = smoothstep(.055,.23,footprint) * (1-smoothstep(.55,1.2,footprint));
                UNITY_BRANCH if (horizontal && _PaintMode < .5h && coarseWeight > .001)
                {
                    const float2x2 rotation = float2x2(.958,-.287,.287,.958);
                    const float scale = .26;
                    float2 detailUV = mul(rotation,uv)*scale+float2(4.67,8.12);
                    half3 coarse = UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_BumpMap,sampler_BumpMap,
                        detailUV,mul(rotation,dx)*scale,mul(rotation,dy)*scale),.50h*coarseWeight);
                    coarse.xy = mul(coarse.xy,rotation);
                    normal = normalize(half3(normal.xy + coarse.xy, normal.z * coarse.z));
                }
                half4 pbr = SAMPLE_TEXTURE2D_GRAD(_MetallicGlossMap, sampler_MetallicGlossMap, uv, dx, dy);
                mask = pbr.rga;
                // One coherent scan: diffuse, normal, AO and roughness share UVs.
                // No second normal or clamped macro layer can flatten its stones.
                half luma=dot(albedo,half3(.2126,.7152,.0722));
                albedo=lerp(luma.xxx,albedo,_Saturation);
                #if defined(UNITY_COLORSPACE_GAMMA)
                    const half midpoint=.22h;
                #else
                    const half midpoint=.0397h;
                #endif
                albedo=max(.001h,(albedo-midpoint)*_AlbedoContrast+midpoint)*_AlbedoGain;
                if(_PaintMode>.5h)
                {
                    // Fine pores follow the actual underlying aggregate. A sparse,
                    // larger sample of the same scan gives centimetre paint chips;
                    // no extra wear texture, mesh UVs or per-chunk phase resets.
                    half pores=1.0h-smoothstep(.67h,.77h,mask.y);
                    half wornAo=SAMPLE_TEXTURE2D_GRAD(_MetallicGlossMap,sampler_MetallicGlossMap,uv*_MetresPerTile/16.0,dx*_MetresPerTile/16.0,dy*_MetresPerTile/16.0).g;
                    half wornEdge=max(.015h,fwidth(wornAo));
                    half worn=1.0h-smoothstep(.72h-wornEdge,.76h+wornEdge,wornAo);
                    half chips=saturate(max(pores*.35h,worn)*paintWear*1.6h);
                    half pigmentVariation=lerp(.94h,1.02h,saturate(luma*2.5h));
                    albedo=lerp(_PaintColor.rgb*pigmentVariation,albedo,chips);
                    normal=normalize(lerp(half3(0,0,1),normal,.40h));
                    mask.x=0;
                    mask.z=lerp(.24h,mask.z,chips);
                    mask.y=lerp(1.0h,mask.y,.25h);
                }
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
                float3 uvDx = ddx(p), uvDy = ddy(p);
                half3 albedo = 0, mappedNormal = 0;
                half3 mask = 0;
                half3 a, n; half3 m;
                UNITY_BRANCH if (weights.x > 0.0001)
                {
                    SampleRoadPlane(p.zy, uvDx.zy, uvDy.zy, false, a, n, m);
                    albedo += a * weights.x; mask += m * weights.x;
                    mappedNormal += half3(n.z*geometricNormal.x,n.y+geometricNormal.y,n.x+geometricNormal.z) * weights.x;
                }
                UNITY_BRANCH if (weights.y > 0.0001)
                {
                    SampleRoadPlane(p.xz, uvDx.xz, uvDy.xz, true, a, n, m);
                    albedo += a * weights.y; mask += m * weights.y;
                    mappedNormal += half3(n.x+geometricNormal.x,n.z*geometricNormal.y,n.y+geometricNormal.z) * weights.y;
                }
                UNITY_BRANCH if (weights.z > 0.0001)
                {
                    SampleRoadPlane(p.xy, uvDx.xy, uvDy.xy, false, a, n, m);
                    albedo += a * weights.z; mask += m * weights.z;
                    mappedNormal += half3(n.x+geometricNormal.x,n.y+geometricNormal.y,n.z*geometricNormal.z) * weights.z;
                }
                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                lighting.positionCS = input.positionCS;
                lighting.normalWS = normalize(mappedNormal);
                lighting.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                lighting.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                lighting.fogCoord = input.fogAndLight.x;
                lighting.vertexLighting = input.fogAndLight.yzw;
                lighting.bakedGI = SAMPLE_GI(input.lightmapUV, input.vertexSH, lighting.normalWS);
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = SAMPLE_SHADOWMASK(input.lightmapUV);
                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo * _BaseColor.rgb;
                // A second, broad scale breaks uniform kilometre-long surfaces.
                // The phase follows world metres, including on chunk boundaries.
                float2 roadMetres = GetAbsolutePositionWS(input.positionWS).xz;
                float2 phase = float2(dot(roadMetres,float2(.030,.020)), dot(roadMetres,float2(-.006,.013)));
                half2 patches = abs(frac(phase) * 2 - 1);
                half aggregateVariation = (patches.x - .5h) * (patches.y - .5h) * 4;
                // Interrupted, metre-wide polished strips. Bend and fade their
                // edges over several metres so they read as wear on unmarked roads too.
                float2 stripPhase = roadMetres * float2(.22, .19) + patches.yx * .78;
                half2 strips = smoothstep(.48h, .94h, abs(frac(stripPhase) * 2 - 1));
                half wear = lerp(strips.x, strips.y, patches.x) * patches.y;
                half pavement = weights.y * (1 - _PaintMode);
                surface.albedo *= 1 + pavement * (.10h * aggregateVariation - .13h * wear);
                surface.metallic = mask.x;
                surface.smoothness = saturate(mask.z * _Smoothness + pavement * (.075h * wear + .025h * aggregateVariation));
                surface.normalTS = half3(0,0,1);
                surface.occlusion = lerp(1.0h,mask.y,.65h);
                surface.alpha = 1;
                UNITY_BRANCH if (_NeonDaySurface > .5 && pavement > .5h)
                {
                    // One lookup gives the signed distance and normal at the nearest
                    // cell centre. Reconstruct the transverse coordinate in metres.
                    float2 grid = (roadMetres - float2(-2304,-4864)) / 8;
                    float4 lane = SAMPLE_TEXTURE2D_LOD(_NeonDayRoadDirections,sampler_NeonDayRoadDirections,grid/1024,0);
                    float code = round(lane.a * 255);
                    float width = fmod(code,64);
                    float lateral = abs((lane.b*255-128)*.2 + dot((frac(grid)-.5)*8,lane.rg*2-1));
                    float laneWidth = width / (width>18 ? 4 : 2);
                    float band = abs(abs(lateral - floor(lateral/max(1,laneWidth))*laneWidth - laneWidth*.5) - .78);
                    float footprint = max(length(uvDx.xz),length(uvDy.xz))*_MetresPerTile;
                    half road = step(1,width)*(1-smoothstep(width*.5-.2,width*.5+.2,lateral));
            #if defined(NEON_DAY_ROAD)
                    half continuity = lerp(.32h,1,smoothstep(.12h,.80h,patches.x*.35h+patches.y*.65h));
                    half rubber = road*(1-smoothstep(.12,.44+min(.3,footprint),band))*(1-smoothstep(.20,.95,footprint))*continuity;
                    half grit = saturate((1-mask.y)*2);
                    half shoulder = step(64,code)*road*smoothstep(width*.5-.78,width*.5-.14,lateral + .26*(grit-.5));
                    half closeGrain = 1 - smoothstep(.045,.22,footprint);
                    surface.albedo *= (1 + .22h*(.5h-grit)*closeGrain) * (1 - rubber*(.14h+.10h*patches.y));
                    surface.albedo = lerp(surface.albedo, surface.albedo*half3(1.50,1.26,.91)+half3(.012,.008,.003), shoulder*.72h);
                    // Dry dielectric: URP evaluates the sun and the roughness-filtered
                    // sky with its energy-conserving Fresnel BRDF. No wet mirror tap.
                    surface.metallic = 0;
                    surface.smoothness = clamp(.30h + .29h*mask.z + .095h*aggregateVariation
                        + rubber*(.12h+.055h*patches.x) - grit*.09h - shoulder*.16h, .10h, .56h);
                    lighting.normalWS = normalize(lerp(geometricNormal, lighting.normalWS, 1 + .34h*closeGrain));
                }
                half puddle = NeonApplyWeather(input.positionWS, geometricNormal, surface.albedo, lighting.normalWS, surface.smoothness, surface.occlusion);
                half4 colour = UniversalFragmentPBR(lighting, surface);
                UNITY_BRANCH if (_NeonDaySurface > .5 && pavement > .5h)
                {
                    // A rough sky lobe from polished mineral grains at grazing angles.
                    // The broad mip footprint stays distinct from a water reflection.
                    half3 ray = reflect(-lighting.viewDirectionWS, lighting.normalWS);
                    half mip = lerp(5.6h, 4.5h, surface.smoothness);
                    half4 sky = SAMPLE_TEXTURECUBE_LOD(_GlossyEnvironmentCubeMap, sampler_GlossyEnvironmentCubeMap, ray, mip);
                    half elevation = saturate(dot(geometricNormal, lighting.viewDirectionWS));
                    half weight = .034h * (1-smoothstep(.025h,.25h,elevation)) * surface.occlusion * (1-saturate(_NeonWeatherWetness));
                    half3 lift = max(0, DecodeHDREnvironment(sky, _GlossyEnvironmentCubeMap_HDR) - colour.rgb) * weight;
                    // Dry grains scatter a broad highlight. Keep dark aggregate and paint
                    // legible even when the HDR sky is several stops brighter than the road.
                    half maxLift = .003h + .22h * Luminance(colour.rgb);
                    colour.rgb += lift * min(1, maxLift / max(.0001h, Luminance(lift)));
                }
            #else
                    half rubber = road*(1-smoothstep(.10,.43+min(.3,footprint),band))*(1-smoothstep(.25,1.2,footprint));
                    half grit = saturate((1-mask.y)*2);
                    half shoulder = step(64,code)*road*smoothstep(width*.5-.78,width*.5-.14,lateral + .26*(grit-.5));
                    surface.albedo *= 1 - rubber*(.065h+.075h*patches.y);
                    surface.albedo = lerp(surface.albedo, surface.albedo*half3(1.50,1.26,.91)+half3(.012,.008,.003), shoulder*.72h);
                    // Dry dielectric: URP evaluates the sun and the roughness-filtered
                    // sky with its energy-conserving Fresnel BRDF. No wet mirror tap.
                    surface.metallic = 0;
                    surface.smoothness = saturate(.27h + .29h*mask.z + .07h*aggregateVariation
                        + rubber*(.105h+.06h*patches.x) - grit*.055h - shoulder*.12h);
                }
                half puddle = NeonApplyWeather(input.positionWS, geometricNormal, surface.albedo, lighting.normalWS, surface.smoothness, surface.occlusion);
                half4 colour = UniversalFragmentPBR(lighting, surface);
            #endif
                if (_NeonWeatherReflectionStrength > .01 || _NeonRoadMirrorActive > .5) colour.rgb += RoadWetReflection(input.positionWS,lighting.normalWS,lighting.viewDirectionWS,surface.smoothness,puddle,lighting.normalizedScreenSpaceUV);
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
