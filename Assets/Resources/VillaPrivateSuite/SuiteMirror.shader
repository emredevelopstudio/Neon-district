Shader "NeonDistrict/Suite Mirror"
{
 Properties { _Reflection("Reflection",2D)="gray"{} }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
  Pass
  {
   Tags { "LightMode"="UniversalForward" }
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   TEXTURE2D(_Reflection);SAMPLER(sampler_Reflection);
   struct A{float4 positionOS:POSITION;};struct V{float4 positionCS:SV_POSITION;float4 screen:TEXCOORD0;};
   V Vert(A v){V o;o.positionCS=TransformObjectToHClip(v.positionOS.xyz);o.screen=ComputeScreenPos(o.positionCS);return o;}
   half4 Frag(V i):SV_Target{float2 uv=i.screen.xy/i.screen.w;return half4(SAMPLE_TEXTURE2D(_Reflection,sampler_Reflection,uv).rgb*.94h,1);}
   ENDHLSL
  }
 }
}
