Shader "NeonDistrict/Landscape World"
{
    Properties
    {
        [HideInInspector] _NeonGroundKind("Day ground cover",Float)=0
        _WeatherResponse("Outdoor paving weather",Float)=0
        _DryMap("Dry grass / soil albedo",2D)="white"{}
        [Normal] _DryNormal("Dry grass normal",2D)="bump"{}
        _DryMask("Dry grass metallic smoothness",2D)="white"{}
        _VergeBlend("Vertex blend to grass",Float)=0
        _DryAmount("Dry patch amount",Range(0,1))=.65
        [MainTexture] _BaseMap("Photographic ground albedo", 2D) = "white" {}
        [Normal] _BumpMap("Photographic ground normal", 2D) = "bump" {}
        _MetallicGlossMap("PBR mask (R metal / A smoothness)", 2D) = "white" {}
        [MainColor] _BaseColor("Ground colour", Color) = (0.65,0.76,0.5,1)
        _MeadowSurface("Continuous meadow cover",Float)=0
        _MacroStrength("Natural meadow variation",Range(0,1))=.34
        _MeadowPatchMetres("Photographed groundcover metres per repeat",Float)=2.8
        _MeadowPatchBlend("Distant original sward structure",Range(0,1))=.62
        _MeadowCoverTint("Groundcover photographic balance",Vector)=(1,1,1,1)
        _SlopeMap("Photographic stony slope",2D)="white"{}
        [Normal] _SlopeNormal("Stony slope normal",2D)="bump"{}
        _SlopeMask("Stony slope PBR mask",2D)="white"{}
        _SlopeMetresPerTile("Stony slope metres per repeat",Float)=2.4
        _SlopeStrength("Exposed steep slope",Range(0,1))=0
        _MetresPerTile("World metres per repeat", Float) = 6.666667
        _BumpScale("Normal strength", Range(0,2)) = 0.45
        _Smoothness("Mask smoothness multiplier", Range(0,1)) = 0.26
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _WeatherResponse;
            float4 _BaseColor;
            float4 _BaseMap_ST;
            float _MetresPerTile;
            float _BumpScale;
            float _Smoothness;
            float _VergeBlend;
            float _DryAmount;
            float _MeadowSurface;
            float _NeonGroundKind;
            float _MacroStrength;
            float _MeadowPatchMetres;
            float _MeadowPatchBlend;
            float4 _MeadowCoverTint;
            float _SlopeMetresPerTile;
            float _SlopeStrength;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
        TEXTURE2D(_DryMap); SAMPLER(sampler_DryMap);
        TEXTURE2D(_DryNormal); SAMPLER(sampler_DryNormal);
        TEXTURE2D(_DryMask); SAMPLER(sampler_DryMask);
        TEXTURE2D(_SlopeMap);
        TEXTURE2D(_SlopeNormal);
        TEXTURE2D(_SlopeMask);
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile _ NEON_LOCAL_DAY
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
            #include "Assets/Resources/Weather/WeatherWetness.hlsl"
            #include "Assets/Resources/NeonMapFacade/DistrictIrradiance.hlsl"
#include "Assets/Resources/NeonLandscape/DayLandscape.hlsl"
            float _NeonOutdoorNight;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 lightmapUV : TEXCOORD1;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half4 fogAndLight : TEXCOORD2;
                half4 color : TEXCOORD5;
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
                output.color = input.color;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fogAndLight = half4(ComputeFogFactor(position.positionCS.z), VertexLighting(position.positionWS, output.normalWS));
                OUTPUT_LIGHTMAP_UV(input.lightmapUV, unity_LightmapST, output.lightmapUV);
                OUTPUT_SH(output.normalWS, output.vertexSH);
                return output;
            }
            void SampleRoadPlane(float2 uv, float blend, out half3 albedo, out half3 normal, out half2 mask)
            {
                albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
                normal = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv), _BumpScale);
                half4 pbr = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, uv);
                mask = pbr.ra;
                // Paving and unmixed patches do not need a second PBR triplet.
                UNITY_BRANCH if (blend > 0.0001)
                {
                // Both photographs keep their physical metre scale. In
                // particular, leaf litter must not turn into metre-wide leaves
                // when the individual grass meshes fade away.
                float2 coverUV=uv;
                if(_MeadowSurface>.5)
                    coverUV=float2(.798636*uv.x-.601815*uv.y,.601815*uv.x+.798636*uv.y)*_MetresPerTile/max(_MeadowPatchMetres,.1)+float2(.371,.827);
                half3 coverAlbedo=SAMPLE_TEXTURE2D(_DryMap,sampler_DryMap,coverUV).rgb;
                // The second original has a warmer photographic average. Match
                // the live sward palette while retaining its distinct broadleaf
                // pattern, local colour differences and correlated PBR maps.
                if(_MeadowSurface>.5)coverAlbedo*=_MeadowCoverTint.rgb;
                albedo=lerp(albedo,coverAlbedo,blend);
                half3 coverNormal=UnpackNormalScale(SAMPLE_TEXTURE2D(_DryNormal,sampler_DryNormal,coverUV),_BumpScale);
                if(_MeadowSurface>.5)coverNormal.xy=half2(.798636*coverNormal.x+.601815*coverNormal.y,-.601815*coverNormal.x+.798636*coverNormal.y);
                normal=normalize(lerp(normal,coverNormal,blend));
                mask=lerp(mask,SAMPLE_TEXTURE2D(_DryMask,sampler_DryMask,coverUV).ra,blend);
                }
            }
            float RoadPatchHash(float2 cell)
            {
                float3 h = frac(float3(cell.xyx) * 0.1031);
                h += dot(h, h.yzx + 33.33);
                return frac((h.x + h.y) * h.z);
            }
            float RoadPatchNoise(float2 metres, float size)
            {
                float2 p = metres / size;
                float2 cell = floor(p), local = frac(p);
                float2 blend = local * local * (3.0 - 2.0 * local);
                return lerp(lerp(RoadPatchHash(cell), RoadPatchHash(cell + float2(1,0)), blend.x),
                    lerp(RoadPatchHash(cell + float2(0,1)), RoadPatchHash(cell + 1.0), blend.x), blend.y);
            }
            float3 LandscapeReliefNormal(float3 positionWS,float3 normalWS,float height)
            {
                // Screen derivatives filter the same stationary world-space
                // clumps used below. This adds grazing-light relief with no
                // extra PBR texture lookups or camera-dependent UV rescaling.
                float3 dx=ddx(positionWS),dy=ddy(positionWS);
                float3 a=cross(dy,normalWS),b=cross(normalWS,dx);
                float determinant=dot(dx,a);
                float inverse=abs(determinant)>.000001?rcp(determinant):0;
                float3 gradient=(a*ddx(height)+b*ddy(height))*inverse;
                gradient*=min(1,.45/max(length(gradient),.0001));
                return normalize(normalWS-gradient);
            }
            #if defined(NEON_LOCAL_DAY)
            half3 DrySoilLight(InputData inputData,SurfaceData soil,half woodland)
            {
                half4 shadowMask=CalculateShadowMask(inputData);
                AmbientOcclusionFactor ao=CreateAmbientOcclusionFactor(inputData,soil);
                Light sun=GetMainLight(inputData,shadowMask,ao);
                MixRealtimeAndBakedGI(sun,inputData.normalWS,inputData.bakedGI);
                BRDFData brdf;
                InitializeBRDFData(soil,brdf);
                // Only a fraction of rough, interleaved blades and leaf fragments
                // reflects the sky towards the camera at a given time. Retain
                // grazing light on each scan without a continuous silver film.
                half reflection=lerp(.28h,.13h,woodland);
                brdf.specular*=reflection;
                brdf.grazingTerm*=reflection;
                const BRDFData noCoat=(BRDFData)0;
                half3 color=GlobalIllumination(brdf,noCoat,0,inputData.bakedGI,ao.indirectAmbientOcclusion,
                    inputData.positionWS,inputData.normalWS,inputData.viewDirectionWS,inputData.normalizedScreenSpaceUV);
                color+=LightingPhysicallyBased(brdf,sun,inputData.normalWS,inputData.viewDirectionWS);
                // Skylight scattered below hedges and crowns. Soil in full shade keeps
                // a cool, readable tone instead of leaving the display range.
                half shade=1-sun.shadowAttenuation*saturate(dot(inputData.normalWS,sun.direction)*6);
                color+=brdf.diffuse*_NeonDayBounce.rgb*shade;
                half3 extra=inputData.vertexLighting;
                #if defined(_ADDITIONAL_LIGHTS)
                    uint pixelLightCount=GetAdditionalLightsCount();
                    #if USE_CLUSTER_LIGHT_LOOP
                        [loop] for(uint lightIndex=0;lightIndex<min(URP_FP_DIRECTIONAL_LIGHTS_COUNT,MAX_VISIBLE_LIGHTS);++lightIndex)
                        {
                            CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                            Light l=GetAdditionalLight(lightIndex,inputData,shadowMask,ao);
                            extra+=l.color*(saturate(dot(inputData.normalWS,l.direction))*l.distanceAttenuation*l.shadowAttenuation);
                        }
                    #endif
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light l=GetAdditionalLight(lightIndex,inputData,shadowMask,ao);
                        extra+=l.color*(saturate(dot(inputData.normalWS,l.direction))*l.distanceAttenuation*l.shadowAttenuation);
                    LIGHT_LOOP_END
                #endif
                return color+extra*brdf.diffuse;
            }
            #endif
            half4 RoadFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 geometricNormal = normalize(input.normalWS);
                float3 weights = pow(abs(geometricNormal), 4.0);
                // Discard negligible projections continuously. Gentle hills
                // should not pay for three complete PBR projection pairs.
                if(_MeadowSurface>.5)weights=max(weights-.004,0);
                weights /= max(dot(weights, 1.0), 0.0001);
                // Absolute world coordinates provide the same phase and metre scale
                // on both sides of every module/chunk boundary. Mesh UVs and legacy
                // per-object tiling blocks cannot stretch or reset this projection.
                float3 absolutePosition = GetAbsolutePositionWS(input.positionWS);
                float3 p = absolutePosition / max(_MetresPerTile, 0.01);
                float2 landscapeMetres=absolutePosition.xz;
                float cameraDistance=distance(input.positionWS,GetCameraPositionWS());
                UNITY_BRANCH if (_NeonLandDay>.5 && _MeadowSurface>.5 && geometricNormal.y>.80)
                {
                    float3 habitat=NeonHabitat(landscapeMetres);
                    NeonGroundWeights layers=NeonWeights(landscapeMetres,habitat,_NeonGroundKind);
                    half3 diffuse; half2 slopes,finish;
                    #if defined(NEON_LOCAL_DAY)
                    NeonGround(layers,cameraDistance,diffuse,slopes,finish);
                    #else
                    NeonGround(layers,diffuse,slopes,finish);
                    #endif
                    InputData light=(InputData)0;
                    light.positionWS=input.positionWS; light.positionCS=input.positionCS;
                    float2 worldSlope=float2(.891*slopes.x-.454*slopes.y,.454*slopes.x+.891*slopes.y);
                    light.normalWS=normalize(geometricNormal+float3(worldSlope.x,0,worldSlope.y));
                    light.viewDirectionWS=GetWorldSpaceNormalizeViewDir(input.positionWS);
                    light.shadowCoord=TransformWorldToShadowCoord(input.positionWS);
                    light.bakedGI=NeonDistrictGI(input.positionWS,light.normalWS,SAMPLE_GI(input.lightmapUV,input.vertexSH,light.normalWS),0);
                    light.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(input.positionCS);
                    light.shadowMask=SAMPLE_SHADOWMASK(input.lightmapUV);light.vertexLighting=input.fogAndLight.yzw;
                    SurfaceData earth=(SurfaceData)0;
                    earth.albedo=diffuse; earth.normalTS=half3(0,0,1); earth.smoothness=finish.x*.64h;
                    earth.occlusion=(1-.14h*habitat.g)*lerp(.83h,1.h,finish.y);earth.alpha=1;
                    #if defined(NEON_LOCAL_DAY)
                    half4 lit=half4(DrySoilLight(light,earth,saturate(layers.moss+layers.litter)),1);
                    #else
                    half4 lit=UniversalFragmentPBR(light,earth);
                    #endif
                    return half4(MixFog(NeonAerial(lit.rgb,input.positionWS),input.fogAndLight.x),1);
                }
                float surfaceMix=0;
                float farSward=smoothstep(55,185,cameraDistance);
                float ecology=.5;
                float exposure=.5;
                float2 growthMetres=0;
                float clumps=.5;
                // Photographed blades/groundcover, normals and roughness remain
                // resolved after individual plants disappear. Large green noise
                // blobs no longer stand in for that missing vegetation structure.
                UNITY_BRANCH if(_MeadowSurface>.5)
                {
                    growthMetres=float2(.798636*landscapeMetres.x-.601815*landscapeMetres.y,.601815*landscapeMetres.x+.798636*landscapeMetres.y);
                    float2 ecologicalMetres=float2(.83*landscapeMetres.x-.56*landscapeMetres.y,.56*landscapeMetres.x+.83*landscapeMetres.y);
                    ecology=RoadPatchNoise(ecologicalMetres+float2(371,83),32);
                    exposure=RoadPatchNoise(ecologicalMetres*float2(1,.64)+float2(237,571),101);
                    clumps=RoadPatchNoise(growthMetres+float2(37,91),1.7);
                    // The real earth/litter photo is present under the near
                    // blades too, rather than appearing only beyond 55 metres.
                    // One stationary local patch field drives colour, blend
                    // and relief together, without another texture lookup.
                    float soilPatch=smoothstep(.28,.76,clumps);
                    float nearCover=saturate(_DryAmount+soilPatch*(.20+.25*exposure)+(exposure-.5)*.14);
                    float distantCover=saturate(_MeadowPatchBlend*(.62+.22*ecology+.16*exposure));
                    surfaceMix=lerp(nearCover,distantCover,farSward);
                }
                else if(_VergeBlend>.5) surfaceMix=saturate(input.color.r);
                else if(_DryAmount>.001) surfaceMix=smoothstep(.3,.75,RoadPatchNoise(landscapeMetres,9.5))*_DryAmount;
                half3 albedo = 0, mappedNormal = 0;
                half2 mask = 0;
                half3 a, n; half2 m;
                UNITY_BRANCH if (weights.x > 0.0001)
                {
                    SampleRoadPlane(p.zy, surfaceMix, a, n, m);
                    albedo += a * weights.x; mask += m * weights.x;
                    mappedNormal += half3(n.z*geometricNormal.x,n.y+geometricNormal.y,n.x+geometricNormal.z) * weights.x;
                }
                UNITY_BRANCH if (weights.y > 0.0001)
                {
                    SampleRoadPlane(p.xz, surfaceMix, a, n, m);
                    albedo += a * weights.y; mask += m * weights.y;
                    mappedNormal += half3(n.x+geometricNormal.x,n.z*geometricNormal.y,n.y+geometricNormal.z) * weights.y;
                }
                UNITY_BRANCH if (weights.z > 0.0001)
                {
                    SampleRoadPlane(p.xy, surfaceMix, a, n, m);
                    albedo += a * weights.z; mask += m * weights.z;
                    mappedNormal += half3(n.x+geometricNormal.x,n.y+geometricNormal.y,n.z*geometricNormal.z) * weights.z;
                }
                // Metre-sized wear gives the eye fixed ground landmarks between
                // the fine aggregate and long lane stripes. No clock or vehicle
                // input changes their phase; all chunks share the same pattern.
                float2 roadMetres = absolutePosition.xz;
                float footprint = max(length(ddx(roadMetres)), length(ddy(roadMetres)));
                // Remove unresolved frequencies before they shimmer, then fade
                // the added contrast out entirely beyond the nearby road.
                float fineResolved = 1.0 - smoothstep(0.18, 0.65, footprint / 0.85);
                float coarseResolved = 1.0 - smoothstep(0.18, 0.65, footprint / 2.6);
                UNITY_BRANCH if(_MeadowSurface<.5 && cameraDistance<85.0)
                {
                    float nearRoad = (1.0 - smoothstep(20.0,85.0,cameraDistance))*weights.y;
                    float wear = (RoadPatchNoise(roadMetres + float2(19.3,47.1), 2.6) - 0.5) * 0.12 * coarseResolved
                        + (RoadPatchNoise(roadMetres + float2(83.7,11.9), 0.85) - 0.5) * 0.08 * fineResolved;
                    albedo *= 1.0 + wear * nearRoad;
                }
                float reliefHeight=0;
                if(_MeadowSurface>.5){
                    // Small ecological colour changes accompany original PBR
                    // structure; avoid the previous 91 m lime camouflage blobs.
                    float shoulder=smoothstep(.06,.48,1-geometricNormal.y);
                    float maturity=saturate(ecology*.46+exposure*.39+shoulder*.15);
                    half3 tint=lerp(half3(.91,.97,.94),half3(1.06,1.00,.88),maturity);
                    albedo*=lerp(half3(1,1,1),tint,_MacroStrength);
                    float islandResolved=1-smoothstep(.8,3.2,footprint);
                    float islands=RoadPatchNoise(growthMetres*float2(1,.83)+float2(97,31),5.4);
                    albedo*=1+(ecology-.5)*.12+(exposure-.5)*.10+(islands-.5)*.14*islandResolved;
                    // Native terrain supplies its own cover tint. Neutralise
                    // the shared green substrate here so those clones inherit
                    // the same subdued ground palette as the rooted plants.
                    half groundLuminance=dot(albedo,half3(.2126,.7152,.0722));
                    albedo=lerp(groundLuminance.xxx,albedo,.82)*half3(.94,.92,.90);
                    // Restrained lit hummocks support the texture structure;
                    // rotated coordinates avoid aligning relief to the tile grid.
                    half litter=smoothstep(.48h,.76h,clumps*.62h+exposure*.38h);
                    half moss=smoothstep(.55h,.77h,(1-ecology)*.6h+islands*.4h)*(1-litter);
                    albedo*=lerp(half3(1,1,1),half3(1.10,.89,.70),litter*.69h);
                    albedo*=lerp(half3(1,1,1),half3(.76,.90,.65),moss*.72h);
                    mask.y*=1-.24h*litter;
                    reliefHeight=(islands-.5)*.12*islandResolved+(clumps-.5)*.035*coarseResolved;
                }
                half3 surfaceAlbedo=albedo*_BaseColor.rgb;
                // Authored elevated switchbacks can require a steep road cut.
                // Use the original CC0 stony-ground photographs on that exposed
                // surface; gentle meadow slopes retain their full green sward.
                float slopeBlend=_MeadowSurface>.5?
                    (1-smoothstep(.58,.80,geometricNormal.y+(ecology-.5)*.16))*_SlopeStrength:0;
                UNITY_BRANCH if(slopeBlend>.001)
                {
                    float3 sp=absolutePosition/max(_SlopeMetresPerTile,.01);
                    half3 stone=0,stoneNormal=0;half2 stoneMask=0;half3 sn;
                    UNITY_BRANCH if(weights.x>.0001)
                    {
                        stone+=SAMPLE_TEXTURE2D(_SlopeMap,sampler_BaseMap,sp.zy).rgb*weights.x;
                        stoneMask+=SAMPLE_TEXTURE2D(_SlopeMask,sampler_MetallicGlossMap,sp.zy).ra*weights.x;
                        sn=UnpackNormalScale(SAMPLE_TEXTURE2D(_SlopeNormal,sampler_BumpMap,sp.zy),.85);
                        stoneNormal+=half3(sn.z*geometricNormal.x,sn.y+geometricNormal.y,sn.x+geometricNormal.z)*weights.x;
                    }
                    UNITY_BRANCH if(weights.y>.0001)
                    {
                        stone+=SAMPLE_TEXTURE2D(_SlopeMap,sampler_BaseMap,sp.xz).rgb*weights.y;
                        stoneMask+=SAMPLE_TEXTURE2D(_SlopeMask,sampler_MetallicGlossMap,sp.xz).ra*weights.y;
                        sn=UnpackNormalScale(SAMPLE_TEXTURE2D(_SlopeNormal,sampler_BumpMap,sp.xz),.85);
                        stoneNormal+=half3(sn.x+geometricNormal.x,sn.z*geometricNormal.y,sn.y+geometricNormal.z)*weights.y;
                    }
                    UNITY_BRANCH if(weights.z>.0001)
                    {
                        stone+=SAMPLE_TEXTURE2D(_SlopeMap,sampler_BaseMap,sp.xy).rgb*weights.z;
                        stoneMask+=SAMPLE_TEXTURE2D(_SlopeMask,sampler_MetallicGlossMap,sp.xy).ra*weights.z;
                        sn=UnpackNormalScale(SAMPLE_TEXTURE2D(_SlopeNormal,sampler_BumpMap,sp.xy),.85);
                        stoneNormal+=half3(sn.x+geometricNormal.x,sn.y+geometricNormal.y,sn.z*geometricNormal.z)*weights.z;
                    }
                    float2 cutMetres=float2(absolutePosition.x+absolutePosition.z*.73,absolutePosition.y);
                    float erosion=RoadPatchNoise(cutMetres*float2(1,.65),12);
                    float cutFootprint=max(length(ddx(cutMetres)),length(ddy(cutMetres)));
                    float cutResolved=1-smoothstep(.7,3.0,cutFootprint);
                    // Uneven bedding and weathered pockets interrupt the flat
                    // road cut. Both their albedo and their lit relief vary in
                    // metres, with the original gravel PBR photographs retained.
                    float beds=RoadPatchNoise(cutMetres*float2(.45,1.8)+float2(17,81),7.5);
                    float pockets=smoothstep(.24,.76,RoadPatchNoise(cutMetres+float2(63,149),3.4));
                    stone*=lerp(half3(.55,.54,.48),half3(.98,.94,.82),erosion*.6+beds*.4);
                    stone*=lerp(1,lerp(.72,1.16,pockets),cutResolved);
                    surfaceAlbedo=lerp(surfaceAlbedo,stone,slopeBlend);
                    mappedNormal=lerp(mappedNormal,stoneNormal,slopeBlend);mask=lerp(mask,stoneMask,slopeBlend);
                    reliefHeight=lerp(reliefHeight,((beds-.5)*.35+(pockets-.5)*.22)*cutResolved,slopeBlend);
                }
                if(_MeadowSurface>.5)mappedNormal=LandscapeReliefNormal(input.positionWS,normalize(mappedNormal),reliefHeight);
                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                lighting.positionCS = input.positionCS;
                // Retain the normal map Z component instead of flattening relief
                // by adding its XY slopes to an unconditional unit normal.
                lighting.normalWS = normalize(mappedNormal);
                lighting.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                lighting.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                lighting.fogCoord = input.fogAndLight.x;
                lighting.vertexLighting = input.fogAndLight.yzw;
                lighting.bakedGI = SAMPLE_GI(input.lightmapUV, input.vertexSH, lighting.normalWS);
                lighting.bakedGI = NeonDistrictGI(input.positionWS,lighting.normalWS,lighting.bakedGI,saturate(_NeonOutdoorNight));
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = SAMPLE_SHADOWMASK(input.lightmapUV);
                SurfaceData surface = (SurfaceData)0;
                surface.albedo = surfaceAlbedo;
                surface.metallic = mask.x;
                surface.smoothness = saturate(mask.y * _Smoothness);
                surface.normalTS = half3(0,0,1);
                surface.occlusion = 1;
                surface.alpha = 1;
                UNITY_BRANCH if (_WeatherResponse > .5)
                {
                    half joint = 1 - smoothstep(.13h,.31h,dot(albedo,half3(.22h,.66h,.12h)));
                    surface.albedo *= 1.04h-.23h*joint;
                    surface.occlusion *= 1-.13h*joint;
                    NeonApplyWeather(input.positionWS, geometricNormal, surface.albedo, lighting.normalWS, surface.smoothness, surface.occlusion);
                    surface.smoothness = saturate(surface.smoothness+.12h*joint*max(_NeonWeatherWetness,_NeonNightPavementWetness));
                }
                half4 colour = UniversalFragmentPBR(lighting, surface);
                if (_WeatherResponse > .5 && _NeonWeatherReflectionStrength > .01) colour.rgb += NeonWetReflection(lighting.normalWS,lighting.viewDirectionWS,surface.smoothness,lighting.normalizedScreenSpaceUV);
                if (_NeonLandDay>.5 && _MeadowSurface>.5) colour.rgb=NeonAerial(colour.rgb,input.positionWS);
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
            #pragma multi_compile _ NEON_LOCAL_DAY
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
            #pragma multi_compile _ NEON_LOCAL_DAY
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
            #pragma multi_compile _ NEON_LOCAL_DAY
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
