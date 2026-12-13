Shader "NeonDistrict/MapFacade/Rooms"
{
    Properties
    {
        [MainColor] _BaseColor("Glass transmission tint", Color) = (.88,.93,.97,1)
        [MainTexture] _BaseMap("Ordinary Lit reference", 2D) = "white" {}
        [NoScaleOffset] _RoomAtlas("Rooms: back, side, floor, ceiling", 2D) = "white" {}
        _MetricPanes("Metric glazing UVs", Float) = 0
        _RoomDepth("Virtual room depth in metres", Range(.5,8)) = 2.8
        _RoomFamily("Family: residential 0, office 1, shop 2", Float) = 0
        _Smoothness("Glass smoothness", Range(0,1)) = .68
        _GlassReflectance("Glass reflectance at normal incidence (F0)", Range(0,.5)) = .04
        _ReflectionStrength("PBR reflection multiplier", Range(0,2)) = 1
        _InteriorExposure("Interior ambient exposure", Range(0,2)) = .72
        _ShadowStrength("Exterior shadow influence on room", Range(0,1)) = .22
        _Variation("Room tint variation", Range(0,1)) = .18
        _InteriorDebug("Debug room face/depth", Float) = 0
        [HideInInspector] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" "UniversalMaterialType"="Lit" }
        LOD 250
        HLSLINCLUDE
        // Always use URP's specular workflow: coated glass needs an explicit F0.
        #define _SPECULAR_SETUP 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceData.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
        #include "DistrictIrradiance.hlsl"
        float _NeonOutdoorNight;
        TEXTURE2D(_RoomAtlas);
        SAMPLER(sampler_RoomAtlas);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float4 _BaseMap_ST;
            float4 _RoomAtlas_TexelSize;
            float _RoomDepth;
            float _MetricPanes;
            float _RoomFamily;
            float _Smoothness;
            float _GlassReflectance;
            float _ReflectionStrength;
            float _InteriorExposure;
            float _ShadowStrength;
            float _Variation;
            float _InteriorDebug;
            float _Cull;
        CBUFFER_END
        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            half4 tangentWS : TEXCOORD2;
            float2 uv : TEXCOORD3;
            half fog : TEXCOORD4;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };
        Varyings City50Vertex(Attributes input)
        {
            Varyings output=(Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input,output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            VertexPositionInputs p=GetVertexPositionInputs(input.positionOS.xyz);
            VertexNormalInputs n=GetVertexNormalInputs(input.normalOS,input.tangentOS);
            output.positionCS=p.positionCS;
            output.positionWS=p.positionWS;
            output.normalWS=NormalizeNormalPerVertex(n.normalWS);
            output.tangentWS=half4(n.tangentWS,input.tangentOS.w*GetOddNegativeScale());
            output.uv=input.uv;
            output.fog=ComputeFogFactor(p.positionCS.z);
            return output;
        }
        float PaneHash(float3 value)
        {
            value=frac(value*.1031);
            value+=dot(value,value.yzx+33.33);
            return frac((value.x+value.y)*value.z);
        }
        float3 SafeReciprocal(float3 value)
        {
            return (step(0.0,value)*2.0-1.0)/max(abs(value),1e-5);
        }
        half3 RoomColor(Varyings input,half3 viewWS,half3 normalWS,half3 tangentWS,half3 bitangentWS,out float roomShadow)
        {
            // These derivatives recover each individual pane's physical size
            // and corner even after many differently sized panes are batched.
            float3 px=ddx(input.positionWS),py=ddy(input.positionWS);
            float2 ux=ddx(input.uv),uy=ddy(input.uv);
            float determinant=ux.x*uy.y-ux.y*uy.x;
            float invDet=(determinant>=0?1.0:-1.0)/max(abs(determinant),1e-10);
            float3 dpdu=(px*uy.y-py*ux.y)*invDet;
            float3 dpdv=(py*ux.x-px*uy.x)*invDet;
            float2 paneSize=clamp(float2(length(dpdu),length(dpdv)),.25,14.0);
            // The modern kit maps 1 UV unit to 1.8 metres; large curtain-wall bays
            // can therefore contain multiple offices behind the same glass sheet.
            float2 paneUV = _MetricPanes > .5 ? frac(input.uv) : saturate(input.uv);
            float3 corner=input.positionWS-dpdu*paneUV.x-dpdv*paneUV.y;
            float variation=PaneHash(floor(corner*4.0+.5));
            float row=_RoomFamily<.5?floor(variation*2.0):(_RoomFamily<1.5?2.0:3.0);
            float3 viewTS=float3(dot(viewWS,tangentWS),dot(viewWS,bitangentWS),max(dot(viewWS,normalWS),.0001));
            float depth=max(.5,_RoomDepth)*lerp(.88,1.12,variation);
            float3 ray=-viewTS/float3(paneSize,depth);
            float3 origin=float3(paneUV,.9999);
            // The nearest forward exit of an actual unit box chooses either
            // side wall, floor, ceiling, or rear wall. Camera movement changes
            // this intersection; this is not a view-independent window image.
            float3 exits=(step(0.0,ray)-origin)*SafeReciprocal(ray);
            float distance=min(exits.x,min(exits.y,exits.z));
            float3 hit=saturate(origin+ray*max(distance,0.0));
            float2 faceUV=hit.xy;
            float column=0.0;
            float faceShade=1.0;
            if(exits.x<exits.z && exits.x<=exits.y)
            {
                column=1.0;faceUV=float2(ray.x>0?hit.z:1.0-hit.z,hit.y);faceShade=.83;
            }
            else if(exits.y<exits.z)
            {
                column=ray.y>0?3.0:2.0;
                faceUV=float2(hit.x,ray.y>0?1.0-hit.z:hit.z);
                faceShade=ray.y>0?.92:.72;
            }
            if(variation>.5) faceUV.x=1.0-faceUV.x;
            // Eight-pixel replicated borders and bounded mip selection keep
            // neighbouring room faces from bleeding into each other.
            float2 atlasUV=(float2(column,row)+lerp(.03125,.96875,faceUV))*.25;
            float footprint=max(length(ux),length(uy))*256.0;
            float lod=clamp(log2(max(footprint,1.0)),0.0,3.0);
            half3 room=SAMPLE_TEXTURE2D_LOD(_RoomAtlas,sampler_RoomAtlas,atlasUV,lod).rgb;
            half3 tint=lerp(half3(1.05,.99,.90),half3(.89,.97,1.04),frac(variation*7.13));
            room*=lerp(half3(1,1,1),tint,_Variation)*faceShade;
            float edge=min(min(hit.x,1.0-hit.x),min(hit.y,1.0-hit.y));
            if (_NeonOutdoorNight < .001h)
                edge=min(min(faceUV.x,1.0-faceUV.x),min(faceUV.y,1.0-faceUV.y));
            // Mild contact shading at back-wall junctions gives stable depth
            // without another texture or screen-space pass.
            room*=lerp(.78,1.0,smoothstep(0.0,.09,edge));
            roomShadow=lerp(.84,1.0,variation);
            if(_InteriorDebug>.5) return half3(column/3.0,row/3.0,hit.z);
            return room;
        }
        half4 City50Fragment(Varyings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            half3 N=NormalizeNormalPerPixel(input.normalWS);
            half3 T=normalize(input.tangentWS.xyz-N*dot(N,input.tangentWS.xyz));
            half3 B=cross(N,T)*input.tangentWS.w;
            half3 V=GetWorldSpaceNormalizeViewDir(input.positionWS);
            float roomVariation;
            half3 room=RoomColor(input,V,N,T,B,roomVariation);
            if(_InteriorDebug>.5) return half4(room,1);

            InputData lighting=(InputData)0;
            lighting.positionWS=input.positionWS;
            lighting.positionCS=input.positionCS;
            lighting.normalWS=N;
            lighting.viewDirectionWS=V;
            #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                lighting.shadowCoord=ComputeScreenPos(TransformWorldToHClip(input.positionWS));
            #else
                lighting.shadowCoord=TransformWorldToShadowCoord(input.positionWS);
            #endif
            lighting.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(input.positionCS);
            lighting.bakedGI=SampleSH(N);
            lighting.shadowMask=half4(1,1,1,1);
            SurfaceData surface=(SurfaceData)0;
            surface.albedo=0;
            surface.metallic=0;
            half glassReflectance=lerp(clamp(_GlassReflectance,.035h,.052h),saturate(_GlassReflectance),saturate(_NeonOutdoorNight));
            surface.specular=half3(glassReflectance,glassReflectance,glassReflectance);
            // roomVariation encodes the stable pane hash in the range .84..1.
            // Office panes span just .03 perceptual roughness; other families stay unchanged.
            half paneVariation=saturate((roomVariation-.84)/.16)-.5;
            half officeVariation=(_RoomFamily>.5 && _RoomFamily<1.5)?paneVariation*.03:0;
            surface.smoothness=saturate(_Smoothness+officeVariation);
            surface.normalTS=half3(0,0,1);
            surface.occlusion=1;
            surface.alpha=1;
            // URP's own PBR path supplies main-light specular, probe selection,
            // HDR decode, box projection, shadow receiving and optional SSAO.
            half3 reflection=UniversalFragmentPBR(lighting,surface).rgb;
            Light main=GetMainLight(lighting.shadowCoord,input.positionWS,half4(1,1,1,1));
            half ambient=max(.35,dot(lighting.bakedGI,half3(.25,.60,.15)));
            half roomLighting=lerp(.58,1.0,saturate(ambient));
            roomLighting*=lerp(1.0,main.shadowAttenuation,_ShadowStrength);
            half grazing=1.0-saturate(dot(N,V));
            half grazing2=grazing*grazing;
            half fresnel=glassReflectance+(.76-glassReflectance)*grazing2*grazing2*grazing;
            half3 dayRoom=room*_BaseColor.rgb*_InteriorExposure*roomLighting*roomVariation;
            // Existing derivative-derived WORLD pane hash survives static
            // batching, streaming and camera motion. No additional texture.
            half paneSeed=saturate((roomVariation-.84)/.16);
            if (_NeonOutdoorNight < .001h)
            {
                float2 pane = _MetricPanes > .5 ? frac(input.uv) : saturate(input.uv);
                // A sheer behind the pane slides against the rear wall as the camera passes.
                float2 parallax = float2(dot(V,T),dot(V,B)) / max(.14h,dot(V,N));
                pane -= .085 * parallax;
                half3 incident = NeonDistrictGI(input.positionWS,N,lighting.bakedGI,0);
                dayRoom *= lerp(.83h,1.18h,saturate(dot(incident,half3(.213,.715,.072))*2.6h));
                half curtainWidth = .07h + .23h*frac(paneSeed*17.13h);
                half edge = min(pane.x,1-pane.x);
                half blur = max(.006h,fwidth(pane.x));
                half curtain = (1-smoothstep(curtainWidth-blur,curtainWidth+blur,edge))*step(.25h,paneSeed);
                half folds = .72h+.22h*cos(pane.x*58);
                half exposure=lerp(.68h,1.12h,frac(paneSeed*19.37h));
                dayRoom = lerp(dayRoom*exposure,half3(.15,.129,.107)*folds*roomLighting,curtain);
            }
            half occupancy=_RoomFamily<.5?.56:(_RoomFamily<1.5?.36:.82);
            half occupied=step(1.0-occupancy,paneSeed);
            half coolRoom=step(_RoomFamily<.5?.82:.39,frac(paneSeed*17.71));
            half3 kelvin=lerp(half3(1.38,.91,.51),half3(.68,1.04,1.38),coolRoom);
            half gain=lerp(1.35,2.15,frac(paneSeed*29.17));
            half3 nightRoom=lerp(room*.023,room*kelvin*gain,occupied);
            half3 color=lerp(dayRoom,nightRoom,saturate(_NeonOutdoorNight))*(1.0-fresnel);
            color+=reflection*_ReflectionStrength*lerp(1,1.28h,_NeonOutdoorNight);
            return half4(MixFog(color,input.fog),1);
        }
        half4 City50Depth(Varyings input) : SV_Target { return 0; }
        half4 City50Normals(Varyings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float3 normalWS=NormalizeNormalPerPixel(input.normalWS);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct=PackNormalOctQuadEncode(normalWS)*.5+.5;
                return half4(PackFloat2To888(saturate(oct)),0);
            #else
                return half4(normalWS,0);
            #endif
        }
        ENDHLSL
        Pass
        {
            Name "City50InteriorForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite On ZTest LEqual Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex City50Vertex
            #pragma fragment City50Fragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask 0 Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex City50Vertex
            #pragma fragment City50Depth
            #pragma multi_compile_instancing
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex City50Vertex
            #pragma fragment City50Normals
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            ENDHLSL
        }
    }
    Fallback "Universal Render Pipeline/Lit"
}

