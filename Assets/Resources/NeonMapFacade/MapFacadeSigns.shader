Shader "NeonDistrict/MapFacade/Signs"
{
    Properties { _BaseMap("Original drawn glyph atlas",2D)="white"{} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+6" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
            float _NeonOutdoorNight;
            UNITY_INSTANCING_BUFFER_START(NeonSigns)
                UNITY_DEFINE_INSTANCED_PROP(float,_NeonSignLabel)
            UNITY_INSTANCING_BUFFER_END(NeonSigns)
            struct A { float3 positionOS:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS:SV_POSITION;float2 uv:TEXCOORD0;half fog:TEXCOORD1;UNITY_VERTEX_INPUT_INSTANCE_ID };
            V Vert(A i){V o;UNITY_SETUP_INSTANCE_ID(i);UNITY_TRANSFER_INSTANCE_ID(i,o);o.positionCS=TransformObjectToHClip(i.positionOS);o.uv=i.uv;o.fog=ComputeFogFactor(o.positionCS.z);return o;}
            half4 Frag(V i):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float label=floor(UNITY_ACCESS_INSTANCED_PROP(NeonSigns,_NeonSignLabel)+.5);
                half ink=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,float2(i.uv.x,(label+i.uv.y)/8)).r;
                half border=1-smoothstep(.018,.035,min(min(i.uv.x,1-i.uv.x),min(i.uv.y,1-i.uv.y)));
                half night=saturate(_NeonOutdoorNight);
                half3 hue=lerp(half3(.10,1.1,1.25),half3(1.35,.19,.53),step(.5,frac(label*.38197)));
                half3 color=half3(.014,.019,.025)+hue*(ink*lerp(.43,2.7,night)+border*.32*night);
                return half4(MixFog(color,i.fog),1);
            }
            ENDHLSL
        }
    }
}
