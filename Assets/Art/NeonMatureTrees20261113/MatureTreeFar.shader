Shader "Neon/MatureTreeFarSourceProjection"
{
    Properties
    {
        _BaseMap("Source albedo and coverage",2D)="white"{}
        _NormalMap("Object normal XYZ and roughness",2D)="bump"{}
        _Rect("Source metre left/right/bottom/top",Vector)=(-1,1,0,1)
        _CrownOffset("Source root-relative crown centre",Vector)=(0,0,0,0)
        _ViewIndex("Source view45+90n",Float)=0
        _Cutoff("Source projection alpha cutoff",Float)=.5
    }
    SubShader
    {
        Tags{"RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" "RenderType"="TransparentCutout"}
        Pass
        {
            Tags{"LightMode"="UniversalForwardOnly"}
            Cull Off ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            // Actual Evergreen source declares KHR_materials_specular factor0.
            #define _SPECULAR_SETUP 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);TEXTURE2D(_NormalMap);SAMPLER(sampler_NormalMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _Rect,_CrownOffset;float _ViewIndex,_Cutoff;
            CBUFFER_END
            struct A{float4 positionOS:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct V{float4 positionCS:SV_POSITION;float2 uv:TEXCOORD0;float3 positionWS:TEXCOORD1;half fogFactor:TEXCOORD2;UNITY_VERTEX_INPUT_INSTANCE_ID};
            V vert(A input)
            {
                UNITY_SETUP_INSTANCE_ID(input);V output;UNITY_TRANSFER_INSTANCE_ID(input,output);output.uv=input.uv;output.positionWS=0;output.fogFactor=0;
                float3 cameraOS=TransformWorldToObject(GetCameraPositionWS());
                float angle=atan2(-cameraOS.z,-cameraOS.x);float selected=floor(frac(angle/(2*PI)+1)*4);
                if(abs(selected-_ViewIndex)>.25){output.positionCS=float4(3,3,3,1);return output;}
                float4x4 objectToWorld=GetObjectToWorldMatrix();
                float3 origin=mul(objectToWorld,float4(_CrownOffset.xyz,1)).xyz;
                float3 xAxis=mul(objectToWorld,float4(1,0,0,0)).xyz,yAxis=mul(objectToWorld,float4(0,1,0,0)).xyz;
                float3 up=normalize(yAxis),facing=GetCameraPositionWS()-origin;facing-=up*dot(facing,up);
                // Unity camera right for a camera looking from facing toward
                // the root; this is the reflected Blender photo right axis.
                float3 right=normalize(cross(facing,up));
                float x=lerp(_Rect.x,_Rect.y,input.uv.x),y=lerp(_Rect.z,_Rect.w,input.uv.y);
                output.positionWS=origin+right*x*length(xAxis)+up*y*length(yAxis);output.positionCS=TransformWorldToHClip(output.positionWS);output.fogFactor=ComputeFogFactor(output.positionCS.z);return output;
            }
            half4 frag(V input):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);half4 color=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,input.uv);
                // The photograph alpha includes projected subpixel needles.
                // Binary .5 clipping would turn those samples solid/dark.
                // Stable screen-space coverage dithering writes proper depth.
                float noise=frac(52.9829189*frac(dot(floor(input.positionCS.xy),float2(.06711056,.00583715))));
                clip(color.a-max(noise,.00001));color.a=1;
                // Albedo contains no studio lighting. Relight exactly once.
                half4 packed=SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,input.uv);
                half3 blenderNormal=packed.rgb*2-1;
                half3 normalOS=SafeNormalize(half3(-blenderNormal.x,blenderNormal.z,-blenderNormal.y));
                InputData data=(InputData)0;data.positionWS=input.positionWS;data.normalWS=TransformObjectToWorldNormal(normalOS);
                data.viewDirectionWS=GetWorldSpaceNormalizeViewDir(input.positionWS);data.shadowCoord=TransformWorldToShadowCoord(input.positionWS);
                data.bakedGI=SampleSH(data.normalWS);data.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(input.positionCS);data.shadowMask=half4(1,1,1,1);
                SurfaceData surface=(SurfaceData)0;surface.albedo=color.rgb;surface.metallic=0;surface.specular=half3(0,0,0);
                surface.smoothness=1-packed.a;surface.normalTS=half3(0,0,1);surface.occlusion=1;surface.alpha=1;
                half4 result=UniversalFragmentPBR(data,surface);result.rgb=MixFog(result.rgb,input.fogFactor);return result;
            }
            ENDHLSL
        }
    }
}
