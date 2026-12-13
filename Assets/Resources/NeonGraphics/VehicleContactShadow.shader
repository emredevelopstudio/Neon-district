Shader "NeonDistrict/Vehicle Contact Shadow"
{
    // Soft ambient-occlusion footprint under parked and exhibited vehicles.
    // Darkens the floor with standard alpha blending, after opaque geometry.
    Properties
    {
        _MainTex("Footprint falloff (alpha)", 2D) = "white" {}
        _Strength("Darkening", Range(0,1)) = .75
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-50" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "ContactShadow"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            float _Strength;
            CBUFFER_END
            float _NeonDaySurface;
            struct A { float4 p : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 p : SV_POSITION; float2 uv : TEXCOORD0; };
            V Vert(A i) { V o; o.p = TransformObjectToHClip(i.p.xyz); o.uv = i.uv; return o; }
            half4 Frag(V i) : SV_Target
            {
                half alpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a * _Strength;
                if (_NeonDaySurface > .5)
                {
                    half2 q = abs(i.uv * 2 - 1);
                    half2 toTyre = (q-half2(.76,.60))*half2(4.7,6.0);
                    half contact = 1-smoothstep(.34h,1.0h,dot(toTyre,toTyre));
                    alpha = saturate(alpha+(1-alpha)*(1.28h*alpha+.97h*contact));
                }
                return half4(0,0,0,alpha);
            }
            ENDHLSL
        }
    }
}
