Shader "NeonDistrict/TyreRubber"
{
 Properties { _BaseMap("Rubber transfer",2D)="white"{} _RetireTime("Pool retirement",Float)=-1 }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" }
  Pass
  {
   Tags { "LightMode"="UniversalForward" }
   Blend Zero OneMinusSrcAlpha, Zero One
   ZWrite Off Cull Off Offset -1,-1
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma multi_compile_fog
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
   CBUFFER_START(UnityPerMaterial) float _RetireTime; CBUFFER_END
   struct A { float4 p:POSITION; half4 c:COLOR; float2 uv:TEXCOORD0; float2 time:TEXCOORD1; };
   struct V { float4 p:SV_POSITION; half4 c:COLOR; float2 uv:TEXCOORD0; float born:TEXCOORD1; half fog:TEXCOORD2; float2 world:TEXCOORD3; float patch:TEXCOORD4; };
   V Vert(A v) { V o; VertexPositionInputs p=GetVertexPositionInputs(v.p.xyz); o.p=p.positionCS; o.c=v.c; o.uv=v.uv; o.born=v.time.x; o.patch=v.time.y; o.fog=ComputeFogFactor(p.positionCS.z); o.world=p.positionWS.xz; return o; }
   half4 Frag(V i):SV_Target
   {
    half rubber=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,float2(i.uv.x,frac(i.uv.y))).r;
    half detail=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,frac(i.world*.173+float2(.31,.17))).g;
    half edge=smoothstep(0,.09,i.uv.x)*smoothstep(0,.09,1-i.uv.x);
    half age=1-smoothstep(190,240,_Time.y-i.born);
    half retire=_RetireTime<0?1:1-smoothstep(0,5,_Time.y-_RetireTime);
    half coverage=saturate(rubber*1.5h)*lerp(.94h,1.0h,detail);
    half opacity=coverage*i.c.a*edge*age*retire;
    opacity*=i.patch<0?1:smoothstep(0,.25,i.patch)*smoothstep(0,.25,1-i.patch);
    opacity=MixFogColor(opacity.xxx,half3(0,0,0),i.fog).r;
    return half4(0,0,0,opacity);
   }
   ENDHLSL
  }
 }
}
