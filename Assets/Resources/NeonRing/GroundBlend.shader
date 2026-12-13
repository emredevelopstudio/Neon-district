Shader "NeonDistrict/Ring Ground Blend"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo",2D)="white"{}
        [MainColor] _BaseColor("Base colour",Color)=(1,1,1,1)
        _BumpMap("Normal",2D)="bump"{}
        _BumpScale("Normal strength",Float)=1
        _MetallicGlossMap("Metallic smoothness",2D)="white"{}
        _Metallic("Metallic",Range(0,1))=0
        _Smoothness("Smoothness",Range(0,1))=0.25
        _OcclusionMap("Occlusion",2D)="white"{}
        _OcclusionStrength("Occlusion strength",Range(0,1))=1
        _EmissionMap("Emission",2D)="white"{}
        _EmissionColor("Emission colour",Color)=(0,0,0,1)
        _SpecColor("Specular",Color)=(.2,.2,.2,1)
        _Cutoff("Alpha cutoff",Range(0,1))=.5
        [HideInInspector] _Cull("Cull",Float)=2
        [HideInInspector] _Surface("Surface",Float)=0
        [HideInInspector] _AlphaClip("Alpha clip",Float)=0
        [HideInInspector] _ZWrite("ZWrite",Float)=1
    }
    SubShader
    {
        Tags {"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry"}
        Pass
        {
            Name "ForwardLit"
            Tags {"LightMode"="UniversalForward"}
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex RingVertex
            #pragma fragment RingFragment
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _OCCLUSIONMAP
            #pragma shader_feature_local_fragment _EMISSION
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct RingAttributes
            {
                float4 positionOS:POSITION;float3 normalOS:NORMAL;float4 tangentOS:TANGENT;
                float2 uv:TEXCOORD0;half4 color:COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct RingVaryings
            {
                float4 positionCS:SV_POSITION;float2 uv:TEXCOORD0;float3 positionWS:TEXCOORD1;
                half3 normalWS:TEXCOORD2;half4 tangentWS:TEXCOORD3;half4 fogAndVertexLight:TEXCOORD4;
                half weight:TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };
            RingVaryings RingVertex(RingAttributes input)
            {
                RingVaryings output=(RingVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);UNITY_TRANSFER_INSTANCE_ID(input,output);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs position=GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normals=GetVertexNormalInputs(input.normalOS,input.tangentOS);
                output.positionCS=position.positionCS;output.positionWS=position.positionWS;
                output.normalWS=normals.normalWS;output.tangentWS=half4(normals.tangentWS,input.tangentOS.w*GetOddNegativeScale());
                output.uv=TRANSFORM_TEX(input.uv,_BaseMap);output.weight=input.color.r;
                output.fogAndVertexLight=half4(ComputeFogFactor(position.positionCS.z),VertexLighting(position.positionWS,normals.normalWS));
                return output;
            }
            half4 RingFragment(RingVaryings input):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                SurfaceData surface;InitializeStandardLitSurfaceData(input.uv,surface);
                // Retain the source's texture variation and normal map. A smooth
                // vertex mask desaturates only the motorsport grounds toward olive.
                half luminance=dot(surface.albedo,half3(.2126h,.7152h,.0722h));
                half3 meadow=luminance*half3(.72h,.84h,.52h);
                surface.albedo=lerp(surface.albedo,meadow,saturate(input.weight)*.78h);
                half3 tangent=normalize(input.tangentWS.xyz),normal=normalize(input.normalWS);
                half3 bitangent=input.tangentWS.w*cross(normal,tangent);
                InputData data=(InputData)0;data.positionWS=input.positionWS;data.positionCS=input.positionCS;
                data.normalWS=NormalizeNormalPerPixel(TransformTangentToWorld(surface.normalTS,half3x3(tangent,bitangent,normal)));
                data.viewDirectionWS=GetWorldSpaceNormalizeViewDir(input.positionWS);data.shadowCoord=TransformWorldToShadowCoord(input.positionWS);
                data.fogCoord=input.fogAndVertexLight.x;data.vertexLighting=input.fogAndVertexLight.yzw;data.bakedGI=SampleSH(data.normalWS);
                data.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(input.positionCS);data.shadowMask=half4(1,1,1,1);
                half4 result=UniversalFragmentPBR(data,surface);result.rgb=MixFog(result.rgb,data.fogCoord);result.a=1;return result;
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    FallBack "Universal Render Pipeline/Lit"
}
