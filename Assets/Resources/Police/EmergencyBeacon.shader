Shader "NeonDistrict/Police/Emergency Beacon"
{
    Properties
    {
        [HDR] _BeaconColor ("Beacon Color", Color) = (1,1,1,1)
        _BeaconWidth ("Beacon Radius in Metres", Float) = 0.40
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Name "Beacon"
            Cull Off
            ZWrite Off
            ColorMask RGB
            Blend One One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BeaconColor;
                float _BeaconWidth;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 fromCenter : TEXCOORD0;
            };

            Varyings Vert(float3 corner : POSITION)
            {
                Varyings output;
                float3 center = TransformWorldToView(TransformObjectToWorld(float3(0,0,0)));
                output.fromCenter = corner.xy;
                float radius = max(_BeaconWidth, min(0.75, -center.z * 0.009));
                center.xy += corner.xy * radius;
                output.positionCS = TransformWViewToHClip(center);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float r = length(input.fromCenter);
                half halo = pow(saturate(1.0 - r), 2.5) * 1.25;
                half core = 1.0 - smoothstep(0.015, 0.26, r);
                return half4(_BeaconColor.rgb * halo + lerp(_BeaconColor.rgb, half3(1,1,1), 0.42) * core * 2.5, 0);
            }
            ENDHLSL
        }
    }
}
