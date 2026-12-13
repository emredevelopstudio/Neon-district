Shader "Neon District/Yard light mist"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha One
            Cull Off ZWrite Off ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            struct Attributes { float4 vertex:POSITION; float2 corner:TEXCOORD0; float2 radius:TEXCOORD1; half4 tint:COLOR; };
            struct Varyings { float4 clip:SV_POSITION; float2 corner:TEXCOORD0; float depth:TEXCOORD1; half4 tint:COLOR; };
            Varyings Vert(Attributes a)
            {
                Varyings o;
                float3 pos = TransformWorldToView(TransformObjectToWorld(a.vertex.xyz));
                pos.xy += a.corner * a.radius;
                o.clip = mul(UNITY_MATRIX_P,float4(pos,1));
                o.depth = -pos.z;
                o.corner = a.corner;
                o.tint = a.tint;
                o.tint.a *= 1-smoothstep(72,135,o.depth);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float depth = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.clip)),_ZBufferParams);
                half radius = dot(i.corner,i.corner);
                half feather = saturate(exp2(-6*radius)-.016h);
                return half4(i.tint.rgb,i.tint.a*feather*saturate((depth-i.depth)*1.3));
            }
            ENDHLSL
        }
    }
}
