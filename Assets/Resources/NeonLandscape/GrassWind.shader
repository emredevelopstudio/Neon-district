Shader "NeonDistrict/Instanced Meadow Wind"
{
    Properties
    {
        [MainTexture] _BaseMap("Poly Haven grass RGBA",2D)="white"{}
        [MainColor] _BaseColor("Blade tint",Color)=(.8,.9,.7,1)
        [Normal] _BumpMap("Photographic plant normal",2D)="bump"{}
        _RoughnessMap("Photographic plant roughness",2D)="white"{}
        _RoughnessChannel("Roughness texture channel",Vector)=(1,0,0,0)
        _NormalStrength("Normal strength",Range(0,1))=.7
        _VolumeNormals("Distant canopy normals",Range(0,1))=0
        _FoliageWrap("Soft foliage normal wrap",Range(0,1))=.25
        _Freshness("Fresh green leaf albedo",Range(0,1))=0
        _SmoothnessScale("Photographic smoothness scale",Range(0,1))=.65
        _Transmission("Backlit leaf transmission",Range(0,.2))=.10
        _Lawn("Fine vertex-coloured lawn blades",Range(0,1))=0
        [HideInInspector] _SwardBend("Small meadow blade arch",Float)=0
        _Cutoff("Alpha cutoff",Range(0,1))=.4
        _Wind("Wind metres",Range(0,.2))=.045
        _Fade("Distance fade in/out",Vector)=(0,0,110,145)
        [HideInInspector] _FadeOrigin("Gameplay camera fade origin",Vector)=(0,0,0,0)
        [HideInInspector] _RootFade("Use object root for woodland LOD",Float)=0
        [HideInInspector] _GroundedSward("Native grass and ground integration",Float)=0
        [HideInInspector] _GroundAlbedoScale("Original grass photographic balance",Float)=1
        [HideInInspector] _GroundCanopy("Rooted native side projections only",Float)=0
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest"}
        Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Assets/Resources/NeonLandscape/DayLandscape.hlsl"
        #if defined(NEON_LOCAL_DAY)
        TEXTURE2D(_NeonLawnRoot);
        #endif
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseColor;
        float4 _RoughnessChannel;
        float _NormalStrength;
        float _VolumeNormals;
        float _FoliageWrap;
        float _Freshness;
        float _SmoothnessScale;
        float _Transmission;
        float _Lawn;
        float _SwardBend;
        float _Cutoff;
        float _Wind;
        float4 _Fade;
        float4 _FadeOrigin;
        float _RootFade;
        float _GroundedSward;
        float _GroundAlbedoScale;
        float _GroundCanopy;
        CBUFFER_END
        TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);SAMPLER(sampler_BumpMap);
        TEXTURE2D(_RoughnessMap);SAMPLER(sampler_RoughnessMap);
        float _NeonWeatherRain, _NeonWeatherWetness, _NeonOutdoorNight, _NeonNightPavementWetness;
        struct A {float4 p:POSITION;float3 n:NORMAL;float4 tangent:TANGENT;float2 uv:TEXCOORD0;half4 color:COLOR;UNITY_VERTEX_INPUT_INSTANCE_ID};
        struct V {float4 p:SV_POSITION;float3 ws:TEXCOORD0;float3 n:TEXCOORD1;float2 uv:TEXCOORD2;half fog:TEXCOORD3;half4 variation:TEXCOORD4;half height:TEXCOORD5;
        #if !defined(NEON_CANOPY_FAST)
        float4 tangent:TEXCOORD6;
        #endif
        half3 vertexLight:TEXCOORD7;float2 root:TEXCOORD8;half3 bladeColor:TEXCOORD9;half4 land:TEXCOORD10;UNITY_VERTEX_INPUT_INSTANCE_ID};
        V GrassVertex(A i,bool lit)
        {
            V o=(V)0;UNITY_SETUP_INSTANCE_ID(i);UNITY_TRANSFER_INSTANCE_ID(i,o);
            float3 local=i.p.xyz;
            float lowTip=saturate(local.y*4);lowTip*=lowTip;
            // A rooted arch breaks the rigid needle-bed silhouette. Random
            // instance rotation supplies the bend direction at no extra vertex
            // trigonometry; tree/wood materials leave this property at zero.
            local.x+=_SwardBend*lowTip;
            float3 p=TransformObjectToWorld(local);
            float3 root=TransformObjectToWorld(float3(0,0,0));
            // Street portraits have a baked crown offset. Their mesh and card
            // share the planted trunk position for colour and distance dithering.
            o.root=_FadeOrigin.w<-.5 ? _FadeOrigin.xz : root.xz;
            UNITY_BRANCH if (_NeonLandDay>.5 && max(_GroundedSward,_Lawn)>.5)
            {
                float3 cover=NeonHabitat(root.xz);
                #if defined(NEON_LOCAL_DAY)
                float shape;
                if(i.color.a<.8h)
                {
                    float seed=frac(sin(dot(root.xz,float2(11.7,27.1)))*4375.8);
                    shape=lerp(.79,1.24,seed)*lerp(.82,1,saturate(cover.r*12));
                    if(lit)o.land=half4(SAMPLE_TEXTURE2D_LOD(_NeonLawnRoot,sampler_LinearClamp,(root.xz+float2(2110,5110))/10240,0).rgb,1);
                }
                else
                {
                    NeonGroundWeights g=NeonWeights(root.xz,cover,0);
                    float tufts=LandNoise(root.xz*.37)+.48*LandNoise(root.xz*.082);
                    shape=lerp(.64,1.26,smoothstep(.29,1.13,tufts))*lerp(1,.59,g.gravel);
                    if(lit)o.land=half4(NeonRootColor(g),1);
                }
                p.y=root.y+(p.y-root.y)*shape;
                p.xz+=float2(.105,-.073)*(p.y-root.y)*(shape-.72);
                p.y+=cover.b;root.y+=cover.b;
                #else
                NeonGroundWeights g=NeonWeights(root.xz,cover,0);
                float tufts=LandNoise(root.xz*.37)+.48*LandNoise(root.xz*.082);
                float shape=lerp(.50,1.26,smoothstep(.29,1.13,tufts));
                shape*=lerp(1,.59,g.gravel);
                p.y=root.y+(p.y-root.y)*shape;
                p.xz+=float2(.105,-.073)*(p.y-root.y)*(shape-.72);
                p.y+=cover.b;root.y+=cover.b;
                if (lit)
                {
                    half3 rootAlbedo;
                    UNITY_BRANCH if (i.color.a<.8h) rootAlbedo=NeonAverageRoot(g);
                    else rootAlbedo=NeonRootColor(g);
                    o.land=half4(rootAlbedo,1);
                }
                #endif
            }
            float strength=saturate(i.p.y)*saturate(i.p.y);
            strength=lerp(strength,lowTip*.4,step(.001,_SwardBend));
            float lawnTip=saturate(i.p.y/.205);
            strength=lerp(strength,lawnTip*lawnTip*.4,_Lawn);
            // A slow travelling gust bends adjacent plants together; the small
            // secondary motion preserves individual fine stems within the gust.
            float wave=sin(_Time.y*.94+dot(o.root,float2(.085,.063)))+
                .27*sin(_Time.y*1.86+dot(p.xz,float2(.43,.19))+(p.y-root.y)*.58);
            strength*=saturate((p.y-root.y)*14);
            p.xz+=float2(1,.4)*wave*_Wind*strength*(1+.55*_NeonWeatherRain);
            o.height=lerp(saturate(i.p.y*2),saturate(i.p.y/.205),_Lawn);o.ws=p;o.p=TransformWorldToHClip(p);o.uv=i.uv;o.bladeColor=i.color.rgb;
            // World-space stem height makes the contact band consistent across
            // the differently scaled original near beds and their canopy LODs.
            if(_GroundedSward>.5)
                o.height=saturate(dot(p-root,normalize(TransformObjectToWorldDir(float3(0,1,0))))/.16);
            o.n=TransformObjectToWorldNormal(i.n);
            // The four tree portraits contain the shape of a crown. Reconstruct
            // a soft volume from that silhouette; a meadow card follows its bank.
            if (_VolumeNormals>=.9999 && _GroundedSward<.5 && _Lawn<.5 && _FoliageWrap>.4)
            {
                float3 side=TransformObjectToWorldDir(float3(1,0,0));
                o.n=normalize(o.n*.46+side*((i.uv.x-.5)*1.25)+float3(0,.52+.75*i.uv.y,0));
            }
            else if (_VolumeNormals>=.9999 && _GroundedSward<.5) o.n=float3(0,1,0);
            #if !defined(NEON_CANOPY_FAST)
            o.tangent=float4(TransformObjectToWorldDir(i.tangent.xyz),i.tangent.w*GetOddNegativeScale());
            #endif
            o.vertexLight=VertexLighting(p,o.n);
            // Broad continuous patches agree across independently rooted tree LODs.
            float2 patch=1-abs(frac(float2(dot(o.root,float2(.042,.018)),
                dot(p.xz,float2(-.064,.072))+(p.y-root.y)*.095))*2-1);
            o.variation.xy=patch;
            o.variation.z=saturate((p.y-root.y)*.88);
            o.variation.w=(_Wind==0 && _VolumeNormals<.5 && _Lawn<.5)
                ? (1-o.variation.z)*max(_NeonWeatherWetness,_NeonNightPavementWetness) : 0;
            o.fog=ComputeFogFactor(o.p.z);return o;
        }
        V Vert(A input) { return GrassVertex(input,false); }
        V ForwardVert(A input) { return GrassVertex(input,true); }
        half3 BladeNormal(V i,half faceSign)
        {
            #if defined(NEON_CANOPY_FAST)
            // The vertex stage supplies a ground or crown normal for these cards.
            return normalize(i.n);
            #else
            // Photographed crowns already have a volume normal. Skip the tangent
            // transform and texture lookup in both colour and depth passes.
            UNITY_BRANCH if (_VolumeNormals >= .9999h) return normalize(i.n);
            UNITY_BRANCH if (_Lawn > .5h) return normalize(lerp(normalize(i.n)*faceSign,half3(0,1,0),.58h));
            half3 n=normalize(i.n),t=normalize(i.tangent.xyz);
            half3 bitangent=cross(n,t)*i.tangent.w;
            half3 normalTS=UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,i.uv),_NormalStrength);
            n=normalize(t*normalTS.x+bitangent*normalTS.y+n*normalTS.z);
            n*=lerp(faceSign,1.0h,_VolumeNormals);
            // Wrap fine two-sided foliage normals upward to soften sunlit leaf edges.
            return normalize(lerp(n,half3(0,1,0),lerp(_FoliageWrap,1.0h,_VolumeNormals)));
            #endif
        }
        half4 Blade(V i)
        {
            // The second atlas half is the horizontal overview photograph.
            // A native short lawn already has continuous photographed ground;
            // retaining this raised plate made every LOD read as a pasted mat.
            // Keep the three original upright blade projections, with the same
            // source footprint, draw budget and shared colour/depth silhouette.
            if(_GroundCanopy>.5)clip(.50001-i.uv.x);
            half4 c=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);
            // Thin the bottom two centimetres into the actual ground instead
            // of leaving an opaque, flat photographic skirt above its surface.
            // Colour, shadows and depth use this same alpha coverage.
            c.a*=lerp(1,smoothstep(0,.14,i.height),_GroundedSward);
            // Retain fine leaf margins in minified alpha atlases. The signed
            // distance is shared by the depth, shadow and multisampled passes.
            half width=max(.001h,fwidth(c.a));
            half edge=c.a-_Cutoff+min(.045h,.15h*width);
            clip(edge);
            c.a=saturate(edge/width+.5h);
            float3 origin=_FadeOrigin.w>.5?_FadeOrigin.xyz:GetCameraPositionWS();
            float d=distance(origin.xz,lerp(i.ws.xz,i.root,saturate(_RootFade)));
            float noise=frac(52.9829189*frac(dot(i.p.xy,float2(.06711056,.00583715))));
            float start=_Fade.y>0?smoothstep(_Fade.x,_Fade.y,d):1;
            float end=1-smoothstep(_Fade.z,_Fade.w,d);
            if(_Fade.y>0)clip(noise-(1-start));
            clip(end-noise);
            return c;
        }
        ENDHLSL
        Pass
        {
            Name "ForwardLit" Tags {"LightMode"="UniversalForwardOnly"}
            AlphaToMask On
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile _ NEON_LOCAL_DAY
            #pragma vertex ForwardVert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ NEON_CANOPY_FAST
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            half3 LeafTransmission(half3 albedo, Light sun, half3 viewDirection)
            {
                half backlight = Pow4(saturate(dot(-sun.direction, viewDirection)));
                return albedo * sun.color * half3(.91,1,.72) *
                    (backlight * _Transmission * (1-_NeonOutdoorNight) * sun.shadowAttenuation);
            }

            half3 LeafPbr(InputData inputData, SurfaceData surface)
            {
                BRDFData brdf;
                InitializeBRDFData(surface, brdf);
                half4 shadowMask = CalculateShadowMask(inputData);
                AmbientOcclusionFactor ao = CreateAmbientOcclusionFactor(inputData, surface);
                Light sun = GetMainLight(inputData, shadowMask, ao);
                surface.emission = LeafTransmission(surface.albedo, sun, inputData.viewDirectionWS);
                MixRealtimeAndBakedGI(sun, inputData.normalWS, inputData.bakedGI);
                LightingData lighting = CreateLightingData(inputData, surface);
                const BRDFData noCoat = (BRDFData)0;
                lighting.giColor = GlobalIllumination(brdf, noCoat, 0, inputData.bakedGI,
                    ao.indirectAmbientOcclusion, inputData.positionWS, inputData.normalWS,
                    inputData.viewDirectionWS, inputData.normalizedScreenSpaceUV);
                lighting.mainLightColor = LightingPhysicallyBased(brdf, sun, inputData.normalWS, inputData.viewDirectionWS);
                #if defined(_ADDITIONAL_LIGHTS)
                    uint pixelLightCount = GetAdditionalLightsCount();
                    #if USE_CLUSTER_LIGHT_LOOP
                        [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex)
                        {
                            CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                            Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, ao);
                            lighting.additionalLightsColor += LightingPhysicallyBased(brdf, light, inputData.normalWS, inputData.viewDirectionWS);
                        }
                    #endif
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, ao);
                        lighting.additionalLightsColor += LightingPhysicallyBased(brdf, light, inputData.normalWS, inputData.viewDirectionWS);
                    LIGHT_LOOP_END
                #endif
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    lighting.vertexLightingColor += inputData.vertexLighting * brdf.diffuse;
                #endif
                return CalculateFinalColor(lighting, surface.alpha).rgb;
            }

            half4 Frag(V i,FRONT_FACE_TYPE facing:FRONT_FACE_SEMANTIC):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);half4 c=Blade(i);
                half3 n=BladeNormal(i,IS_FRONT_VFACE(facing,1.0h,-1.0h));
                InputData data=(InputData)0;data.positionWS=i.ws;data.positionCS=i.p;data.normalWS=n;data.viewDirectionWS=GetWorldSpaceNormalizeViewDir(i.ws);
                data.shadowCoord=TransformWorldToShadowCoord(i.ws);data.bakedGI=SampleSH(n);data.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.p);data.shadowMask=half4(1,1,1,1);data.vertexLighting=i.vertexLight;
                // Preserve the photographed yellow/white flowers and pale seed
                // heads. The fresh green art direction primarily tints foliage.
                half foliage=saturate((c.g-c.r*.82h)*7)*saturate((c.g-c.b*.8h)*5);
                half3 tint=lerp(lerp(half3(1,1,1),_BaseColor.rgb,.3h),_BaseColor.rgb,foliage);
                half3 variation=lerp(half3(.78,.91,.83),half3(1.14,1.04,.79),i.variation.x);
                variation*=lerp(.79h,1.09h,i.variation.y)*lerp(.90h,1.0h,i.variation.z);
                variation=lerp(1.0h.xxx,variation,.32h+.68h*foliage);
                half greenLeaf=saturate((c.g-c.b*1.05h)*8+.25h)*saturate((c.g-c.r*.95h)*12+.4h);
                half luminance=dot(c.rgb,half3(.2126,.7152,.0722));
                // The scanned Bermuda atlas contains very dark winter-green
                // leaves. Lift their diffuse albedo to the requested sunlit
                // spring foliage, while retaining the original photographic
                // detail and leaving seed heads/flowers outside this mask.
                half3 springLeaf=(luminance*1.45h+.017h)*half3(.94h,1.56h,.54h);
                half3 albedo=lerp(c.rgb,springLeaf,_Freshness*greenLeaf);
                if(_GroundedSward>.5)
                {
                    albedo=lerp(dot(albedo,half3(.2126,.7152,.0722)).xxx,albedo,.84h)*_GroundAlbedoScale;
                    variation=lerp(half3(1,1,1),variation,.35h);
                }
                SurfaceData surface=(SurfaceData)0;
                surface.albedo=albedo*tint*variation*lerp(half3(1,1,1),half3(.83,.90,.91),_NeonWeatherWetness);
                UNITY_BRANCH if (_Lawn > .5h) surface.albedo=c.rgb*i.bladeColor*_BaseColor.rgb*variation*lerp(half3(1,1,1),half3(.83,.90,.91),_NeonWeatherWetness);
                // Leaf bases receive little sky even when individual blades share a draw.
                half groundCover=saturate(max(_GroundedSward,_Lawn));
                surface.albedo*=lerp(half3(1,1,1),lerp(half3(.72,.71,.59),half3(1.01,.94,.83),saturate(i.height*2.4h)),groundCover);
                surface.albedo*=1-.28h*i.variation.w-.055h*_NeonOutdoorNight*foliage;
                surface.occlusion=lerp(lerp(.72,.88,_GroundedSward),1,i.height);
                UNITY_BRANCH if (_NeonLandDay>.5)
                {
                    if(i.land.w>.5h)
                    {
                        half base=1-smoothstep(.04h,.99h,i.height);
                        half3 olive=lerp(dot(surface.albedo,half3(.2126,.7152,.0722)).xxx,surface.albedo,.76h)*half3(.95h,.92h,.81h);
                        #if defined(NEON_LOCAL_DAY)
                        olive=lerp(olive,i.land.rgb*half3(1.25h,1.32h,1.03h),.58h*_Lawn);
                        #endif
                        surface.albedo=lerp(olive,i.land.rgb*.78h,base*.92h);
                        surface.occlusion*=1-.30h*base;
                    }
                    else if (_FoliageWrap>.4h)
                    {
                        half shell=saturate(i.variation.y*.55h+.45h*saturate(dot(n,GetMainLight().direction)));
                        surface.albedo*=lerp(half3(.73,.77,.70),half3(1.04,.99,.83),shell);
                        surface.occlusion*=lerp(.73h,1.h,shell);
                    }
                }
                half3 color;
                // Grass and distant crowns use diffuse lighting at this scale.
                #if !defined(NEON_CANOPY_FAST)
                UNITY_BRANCH if (_VolumeNormals >= .9999h || _Lawn > .5h)
                #endif
                {
                    Light sun = GetMainLight();
                    #if defined(_LIGHT_COOKIES)
                    if (_NeonLandDay>.5) sun.color*=SampleMainLightCookie(i.ws);
                    #endif
                    #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                    half shadowFade = GetMainLightShadowFade(i.ws);
                    UNITY_BRANCH if (shadowFade < 1.0h)
                        sun.shadowAttenuation = lerp(MainLightRealtimeShadow(data.shadowCoord), 1.0h, shadowFade);
                    #endif
                    half light = saturate(dot(n,sun.direction))*sun.distanceAttenuation*sun.shadowAttenuation;
                    color = surface.albedo*.96h*(data.bakedGI*surface.occlusion + data.vertexLighting + sun.color*light) +
                        LeafTransmission(surface.albedo, sun, data.viewDirectionWS);
                }
                #if !defined(NEON_CANOPY_FAST)
                else
                {
                    half roughness=dot(SAMPLE_TEXTURE2D(_RoughnessMap,sampler_RoughnessMap,i.uv),_RoughnessChannel);
                    surface.smoothness=lerp((1-saturate(roughness))*_SmoothnessScale,.49h,i.variation.w);
                    surface.alpha=1;
                    surface.normalTS=half3(0,0,1);
                    // The direct light and leaf transmission share one shadow lookup.
                    color=LeafPbr(data,surface);
                }
                #endif
                // Alpha has already passed the cutout threshold. Returning its
                // raw value here applied a second thinning through MSAA A2C,
                // turning distant leaves and grass into a grey sparse stipple.
                if (_NeonLandDay>.5) color=NeonAerial(color,i.ws);
                return half4(MixFog(color,i.fog),c.a);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster" Tags {"LightMode"="ShadowCaster"}
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile _ NEON_LOCAL_DAY
            #pragma vertex ShadowVert
            #pragma fragment Shadow
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ NEON_CANOPY_FAST
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection;
            float3 _LightPosition;
            V ShadowVert(A i)
            {
                V o=Vert(i);
                float3 lightDirection=_LightDirection;
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    lightDirection=normalize(_LightPosition-o.ws);
                #endif
                // The shadow silhouette follows the exact same wind deformation.
                // Use URP's bias and near-plane clamping instead of the camera
                // vertex path, which caused leaf self-shadow acne.
                o.p=ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.ws,normalize(o.n),lightDirection)));
                return o;
            }
            half4 Shadow(V i):SV_Target { UNITY_SETUP_INSTANCE_ID(i);Blade(i);return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags {"LightMode"="DepthOnly"}
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile _ NEON_LOCAL_DAY
            #pragma vertex Vert
            #pragma fragment Depth
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ NEON_CANOPY_FAST
            half4 Depth(V i):SV_Target{UNITY_SETUP_INSTANCE_ID(i);Blade(i);return 0;}
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals" Tags {"LightMode"="DepthNormalsOnly"}
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile _ NEON_LOCAL_DAY
            #pragma vertex Vert
            #pragma fragment Normals
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ NEON_CANOPY_FAST
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 Normals(V i,FRONT_FACE_TYPE facing:FRONT_FACE_SEMANTIC):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);Blade(i);
                half3 n=BladeNormal(i,IS_FRONT_VFACE(facing,1.0h,-1.0h));
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 encoded=PackNormalOctQuadEncode(n);
                    return half4(PackFloat2To888(saturate(encoded*.5+.5)),0);
                #else
                    return half4(n,0);
                #endif
            }
            ENDHLSL
        }
    }
}
