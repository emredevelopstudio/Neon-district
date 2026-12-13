Shader "NeonDistrict/Pool Basin"
{
 Properties { _Tint("Ceramic tile",Color)=(0.32,0.62,0.65,1) }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
  Pass
  {
   Tags { "LightMode"="UniversalForward" }
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   CBUFFER_START(UnityPerMaterial) half4 _Tint; CBUFFER_END
   struct Attributes { float4 positionOS:POSITION;float3 normalOS:NORMAL;float2 uv:TEXCOORD0; };
   struct Varyings { float4 positionCS:SV_POSITION;float3 positionWS:TEXCOORD0;half3 normalWS:TEXCOORD1; };
   Varyings Vert(Attributes v){Varyings o;o.positionWS=TransformObjectToWorld(v.positionOS.xyz);o.positionCS=TransformWorldToHClip(o.positionWS);o.normalWS=TransformObjectToWorldNormal(v.normalOS);return o;}
   half4 Frag(Varyings i):SV_Target
   {
    float2 p=abs(i.normalWS.y)>.5?i.positionWS.xz:float2(i.positionWS.x+i.positionWS.z,i.positionWS.y);
    float2 cell=abs(frac(p*5)-.5);half grout=smoothstep(.46,.49,max(cell.x,cell.y));
    Light sun=GetMainLight();half light=.52+.48*saturate(dot(normalize(i.normalWS),sun.direction));
    return half4(lerp(_Tint.rgb,_Tint.rgb*.63,grout)*light,1);
   }
   ENDHLSL
  }
 }
}
