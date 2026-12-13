Shader "Hidden/NeonDistrict/LawnAlbedoBake"
{
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A{float4 p:POSITION;half4 color:COLOR;};
            struct V{float4 p:SV_POSITION;half4 color:COLOR;};
            V Vert(A i){V o;o.p=TransformObjectToHClip(i.p.xyz);o.color=half4(i.color.rgb,1);return o;}
            half4 Frag(V i):SV_Target{return i.color;}
            ENDHLSL
        }
    }
}
