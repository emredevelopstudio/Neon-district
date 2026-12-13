Shader "NeonDistrict/Night light geometry"
{
    Properties { [HideInInspector] _WetCaptureEye("Wet probe eye", Vector) = (0,0,0,0) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One One
            Cull Off ZWrite Off ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _WetCaptureEye;
            CBUFFER_END
            struct Attributes { float3 positionOS:POSITION; float3 normalOS:NORMAL; float4 color:COLOR; };
            struct Varyings { float4 positionCS:SV_POSITION; half3 light:TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(world);
                half weight = input.color.a;
                if (_WetCaptureEye.w > 0)
                {
                    // Unity may render cubemap faces internally without a Game camera callback.
                    // Only the six faces sharing this capture origin see the larger emitters.
                    float3 offset = GetCameraPositionWS() - _WetCaptureEye.xyz;
                    if (dot(offset,offset) > .01) o.positionCS = float4(2,2,2,1);
                }
                else
                {
                    float3 eye = GetCameraPositionWS()-world;
                    float distanceToEye = max(.01,length(eye));
                    half facing = abs(dot(TransformObjectToWorldNormal(input.normalOS),eye/distanceToEye));
                    weight *= smoothstep(.04h,.85h,facing) * (1-smoothstep(34,68,distanceToEye));
                }
                o.light = input.color.rgb * weight;
                return o;
            }
            half4 Frag(Varyings input):SV_Target { return half4(input.light,0); }
            ENDHLSL
        }
    }
}
